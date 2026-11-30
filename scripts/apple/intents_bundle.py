#!/usr/bin/env python3
"""Checks the finished iOS bundle so iOS can run the Siri queries in the App Intents extension.

Used by scripts/apple/release-ios.sh after the Xcode-built bundles are copied into the .NET app.
Standard library only, so the unit tests (scripts/apple/test_intents_bundle.py) run on any runner.

Two things decide whether iOS runs a query in the extension instead of cold-starting the app:

- The extension must be registered as one. Every embedded extension bundle (PlugIns/ and
  ExtensionKit's Extensions/) has to declare CFBundlePackageType XPC!, as Xcode's templates do.
  Build 1.14.0 shipped the App Intents extension without the key (XcodeGen writes none for an
  extensionkit-extension target) and Siri still launched the app.
- The extension's intents must be the ones the app's App Shortcuts name: iOS pairs them by the
  action identifier in each bundle's Metadata.appintents/extract.actionsdata.

Commands:

  check <App.app> --extension NAME.appex
      Fail with a readable message unless both hold for the extension under Extensions/.
"""

from __future__ import annotations

import argparse
import json
import plistlib
import sys
from pathlib import Path

EXTENSION_PACKAGE_TYPE = "XPC!"
ACTIONS_FILE = Path("Metadata.appintents") / "extract.actionsdata"


class BundleError(Exception):
    pass


def embedded_extensions(app: Path) -> list[Path]:
    """Every extension bundle directly embedded in the app, PlugIns/ and Extensions/."""
    return sorted(p for folder in ("PlugIns", "Extensions") for p in (app / folder).glob("*.appex") if p.is_dir())


def package_type_problems(app: Path) -> list[str]:
    problems = []
    for appex in embedded_extensions(app):
        with (appex / "Info.plist").open("rb") as f:
            package_type = plistlib.load(f).get("CFBundlePackageType")
        if package_type != EXTENSION_PACKAGE_TYPE:
            problems.append(
                f"{appex.parent.name}/{appex.name} has CFBundlePackageType {package_type!r}, "
                f"not {EXTENSION_PACKAGE_TYPE!r} - iOS does not register it as an extension"
            )
    return problems


def action_identifiers(bundle: Path) -> set[str]:
    path = bundle / ACTIONS_FILE
    if not path.is_file():
        raise BundleError(f"{bundle.name} has no {ACTIONS_FILE}")
    actions = json.loads(path.read_text(encoding="utf-8")).get("actions", {})
    return {action.get("identifier", key) for key, action in actions.items()}


def shortcut_action_identifiers(app: Path) -> set[str]:
    data = json.loads((app / ACTIONS_FILE).read_text(encoding="utf-8"))
    return {shortcut["actionIdentifier"] for shortcut in data.get("autoShortcuts", [])}


def routing_problems(app: Path, extension: Path) -> list[str]:
    in_extension = action_identifiers(extension)
    if not in_extension:
        return [f"{extension.name} declares no intents"]
    problems = []
    missing_in_app = sorted(in_extension - action_identifiers(app))
    if missing_in_app:
        problems.append(f"{extension.name} declares intents the app does not: {', '.join(missing_in_app)}")
    not_shortcuts = sorted(in_extension - shortcut_action_identifiers(app))
    if not_shortcuts:
        problems.append(f"no App Shortcut of the app names {', '.join(not_shortcuts)} from {extension.name}")
    return problems


def check(app: Path, extension_name: str) -> None:
    extension = app / "Extensions" / extension_name
    if not extension.is_dir():
        raise BundleError(f"{extension_name} is not embedded under Extensions/")
    problems = package_type_problems(app) + routing_problems(app, extension)
    if problems:
        raise BundleError("; ".join(problems))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    check_cmd = sub.add_parser("check")
    check_cmd.add_argument("app", type=Path)
    check_cmd.add_argument("--extension", required=True)
    args = parser.parse_args(argv)
    try:
        check(args.app, args.extension)
    except BundleError as error:
        print(f"::error::{error}", file=sys.stderr)
        return 1
    print(f"OK: {args.extension} is registered as an extension and runs the app's App Shortcut intents.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

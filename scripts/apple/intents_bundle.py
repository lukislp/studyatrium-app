#!/usr/bin/env python3
"""Checks the finished iOS bundle so Siri can run the App Shortcuts with the app closed.

Used by scripts/apple/release-ios.sh after the Xcode-built bundles are copied into the .NET app.
Standard library only, so the unit tests (scripts/apple/test_intents_bundle.py) run on any runner.

When Siri runs an App Shortcut while the app is not running, iOS launches the App Intents extension
and asks it for its App Shortcuts. With the provider in the app only, the device log said
"linkd: Attempted to fetch Auto Shortcuts, but couldn't find the AppShortcutsProvider" and the
shortcut failed (2026-12-02). So the extension is the one owner of the shortcuts:

- Every embedded extension bundle (PlugIns/ and ExtensionKit's Extensions/) declares
  CFBundlePackageType XPC!, as Xcode's templates do. Build 1.14.0 shipped the App Intents extension
  without the key (XcodeGen writes none for an extensionkit-extension target) and iOS did not use it.
- The extension's Metadata.appintents/extract.actionsdata lists App Shortcuts ("autoShortcuts"), and
  each of them names one of the extension's own intents ("actions").
- The app's metadata lists no App Shortcut.
- No intent (action identifier) is declared by both the app and the extension: one owner per type.

Commands:

  check <App.app> --extension NAME.appex [--shortcut ACTION ...]
      Fail with a readable message unless all of the above hold for the extension under
      Extensions/ and, with --shortcut, the extension's App Shortcuts name exactly these intents.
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


def metadata(bundle: Path) -> dict:
    path = bundle / ACTIONS_FILE
    if not path.is_file():
        raise BundleError(f"{bundle.name} has no {ACTIONS_FILE}")
    return json.loads(path.read_text(encoding="utf-8"))


def action_identifiers(bundle: Path) -> set[str]:
    actions = metadata(bundle).get("actions", {})
    return {action.get("identifier", key) for key, action in actions.items()}


def shortcut_action_identifiers(bundle: Path) -> list[str]:
    """The intents the bundle's App Shortcuts name, in their order (one entry per shortcut)."""
    return [shortcut["actionIdentifier"] for shortcut in metadata(bundle).get("autoShortcuts", [])]


def routing_problems(app: Path, extension: Path, expected_shortcuts: list[str] | None = None) -> list[str]:
    problems = []
    in_extension = action_identifiers(extension)
    shortcuts = shortcut_action_identifiers(extension)
    if not shortcuts:
        problems.append(
            f"{extension.name} declares no App Shortcuts - iOS launches it for a shortcut and finds no "
            "AppShortcutsProvider"
        )
    not_own = sorted(set(shortcuts) - in_extension)
    if not_own:
        problems.append(f"App Shortcuts of {extension.name} name intents it does not declare: {', '.join(not_own)}")
    if expected_shortcuts is not None and sorted(shortcuts) != sorted(expected_shortcuts):
        problems.append(
            f"App Shortcuts of {extension.name} are {', '.join(sorted(shortcuts)) or 'none'}, "
            f"expected {', '.join(sorted(expected_shortcuts))}"
        )
    in_app_shortcuts = shortcut_action_identifiers(app)
    if in_app_shortcuts:
        problems.append(
            f"{app.name} declares App Shortcuts ({', '.join(sorted(set(in_app_shortcuts)))}) - they belong to "
            f"{extension.name} only"
        )
    both = sorted(in_extension & action_identifiers(app))
    if both:
        problems.append(f"{app.name} and {extension.name} both declare {', '.join(both)} - one owner per intent")
    return problems


def check(app: Path, extension_name: str, expected_shortcuts: list[str] | None = None) -> None:
    extension = app / "Extensions" / extension_name
    if not extension.is_dir():
        raise BundleError(f"{extension_name} is not embedded under Extensions/")
    problems = package_type_problems(app) + routing_problems(app, extension, expected_shortcuts)
    if problems:
        raise BundleError("; ".join(problems))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    check_cmd = sub.add_parser("check")
    check_cmd.add_argument("app", type=Path)
    check_cmd.add_argument("--extension", required=True)
    check_cmd.add_argument("--shortcut", action="append", dest="shortcuts", metavar="ACTION")
    args = parser.parse_args(argv)
    try:
        check(args.app, args.extension, args.shortcuts)
    except BundleError as error:
        print(f"::error::{error}", file=sys.stderr)
        return 1
    print(f"OK: {args.extension} is registered as an extension and owns the app's App Shortcuts.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

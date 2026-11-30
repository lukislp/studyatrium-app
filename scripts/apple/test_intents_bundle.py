"""Tests for intents_bundle.py - run with `python3 -m unittest discover -s scripts/apple`.

The fixtures mirror what test-ios found in the 1.14.0 bundle: the Xcode-built App Intents
extension without CFBundlePackageType, next to widget/share extensions that declare XPC!.
"""

import json
import plistlib
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import intents_bundle  # noqa: E402

QUERIES = ("StudyLifeStreakQueryIntent", "StudyLifeTodayQueryIntent", "StudyLifeWeekQueryIntent")
FOCUS = "StudyLifeOpenFocusIntent"
EXTENSION = "StudyLifeIntentsShell.appex"


def write_bundle(path: Path, info: dict, actions: tuple[str, ...] = (), shortcuts: tuple[str, ...] | None = None):
    path.mkdir(parents=True)
    with (path / "Info.plist").open("wb") as f:
        plistlib.dump(info, f, fmt=plistlib.FMT_BINARY)
    if actions or shortcuts is not None:
        metadata = path / "Metadata.appintents"
        metadata.mkdir()
        data = {
            "actions": {a: {"identifier": a, "fullyQualifiedTypeName": f"{path.stem}.{a}"} for a in actions},
            "autoShortcuts": [{"actionIdentifier": a} for a in (shortcuts or ())],
        }
        (metadata / "extract.actionsdata").write_text(json.dumps(data), encoding="utf-8")


class BundleFixture(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.app = Path(self.tmp.name) / "StudyLife.App.app"
        all_intents = (FOCUS,) + QUERIES
        write_bundle(self.app, {"CFBundlePackageType": "APPL"}, all_intents, all_intents)
        write_bundle(self.app / "PlugIns" / "StudyLifeWidgetsShell.appex", {"CFBundlePackageType": "XPC!"}, (FOCUS,), ())

    def add_extension(self, info=None, actions=QUERIES):
        write_bundle(self.app / "Extensions" / EXTENSION,
                     {"CFBundlePackageType": "XPC!"} if info is None else info, actions, ())


class PackageTypeTests(BundleFixture):
    def test_the_1_14_0_extension_without_a_package_type_fails(self):
        self.add_extension(info={"EXAppExtensionAttributes": {"EXExtensionPointIdentifier": "com.apple.appintents-extension"}})
        problems = intents_bundle.package_type_problems(self.app)
        self.assertEqual(len(problems), 1)
        self.assertIn(f"Extensions/{EXTENSION} has CFBundlePackageType None", problems[0])
        with self.assertRaises(intents_bundle.BundleError):
            intents_bundle.check(self.app, EXTENSION)

    def test_every_embedded_extension_is_checked(self):
        self.add_extension()
        write_bundle(self.app / "PlugIns" / "StudyLifeShareShell.appex", {"CFBundlePackageType": "BNDL"})
        problems = intents_bundle.package_type_problems(self.app)
        self.assertEqual(len(problems), 1)
        self.assertIn("PlugIns/StudyLifeShareShell.appex", problems[0])

    def test_xpc_everywhere_passes(self):
        self.add_extension()
        self.assertEqual(intents_bundle.package_type_problems(self.app), [])
        intents_bundle.check(self.app, EXTENSION)


class RoutingTests(BundleFixture):
    def test_extension_intents_must_exist_in_the_app_and_back_a_shortcut(self):
        self.add_extension(actions=QUERIES + ("StudyLifeOtherIntent",))
        problems = intents_bundle.routing_problems(self.app, self.app / "Extensions" / EXTENSION)
        self.assertEqual(len(problems), 2)
        self.assertIn("the app does not: StudyLifeOtherIntent", problems[0])
        self.assertIn("names StudyLifeOtherIntent", problems[1])

    def test_matching_is_by_action_identifier_not_module(self):
        # The modules differ (StudyLifeLiveActivity in the app, StudyLifeIntentsShell in the
        # extension), the identifiers are equal - as in an Xcode app with an App Intents extension.
        self.add_extension()
        self.assertEqual(intents_bundle.routing_problems(self.app, self.app / "Extensions" / EXTENSION), [])

    def test_an_extension_without_intents_fails(self):
        self.add_extension(actions=())
        with self.assertRaisesRegex(intents_bundle.BundleError, "declares no intents"):
            intents_bundle.check(self.app, EXTENSION)

    def test_missing_metadata_or_extension_fails(self):
        with self.assertRaisesRegex(intents_bundle.BundleError, "not embedded"):
            intents_bundle.check(self.app, EXTENSION)
        write_bundle(self.app / "Extensions" / EXTENSION, {"CFBundlePackageType": "XPC!"})
        with self.assertRaisesRegex(intents_bundle.BundleError, "has no Metadata.appintents"):
            intents_bundle.check(self.app, EXTENSION)


class CommandLineTests(BundleFixture):
    def test_exit_codes(self):
        self.add_extension(info={})
        self.assertEqual(intents_bundle.main(["check", str(self.app), "--extension", EXTENSION]), 1)

    def test_ok(self):
        self.add_extension()
        self.assertEqual(intents_bundle.main(["check", str(self.app), "--extension", EXTENSION]), 0)


if __name__ == "__main__":
    unittest.main()

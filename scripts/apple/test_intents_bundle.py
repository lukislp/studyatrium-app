"""Tests for intents_bundle.py - run with `python3 -m unittest discover -s scripts/apple`.

The fixtures mirror the assembled bundle: the .NET app with the Live Activity intents only, the
widget extension that compiles the same Live Activity intents for its buttons, and the Xcode-built
App Intents extension that owns the App Shortcuts. The failing cases are the layouts that broke
Siri on a device: the 1.14.0 extension without CFBundlePackageType, and the provider in the app
("linkd: Attempted to fetch Auto Shortcuts, but couldn't find the AppShortcutsProvider").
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
FOCUS = "StudyLifeOpenFocusShortcutIntent"
SHORTCUTS = (FOCUS,) + QUERIES
LIVE_ACTIVITY = ("StudyLifeTimerToggleIntent", "StudyLifeTimerResetIntent")
# "Open focus timer" hands over to this intent; the system runs it in the app (openAppWhenRun).
HAND_OVER = "StudyLifeOpenFocusInAppIntent"
EXTENSION = "StudyLifeIntentsShell.appex"


def write_bundle(
    path: Path,
    info: dict,
    actions: tuple[str, ...] = (),
    shortcuts: tuple[str, ...] | None = None,
    opens_app: dict[str, bool] | None = None,
):
    path.mkdir(parents=True)
    with (path / "Info.plist").open("wb") as f:
        plistlib.dump(info, f, fmt=plistlib.FMT_BINARY)
    if actions or shortcuts is not None:
        metadata = path / "Metadata.appintents"
        metadata.mkdir()
        data = {
            "actions": {
                a: {"identifier": a, "fullyQualifiedTypeName": f"{path.stem}.{a}"}
                | ({"openAppWhenRun": opens_app[a]} if opens_app and a in opens_app else {})
                for a in actions
            },
            "autoShortcuts": [{"actionIdentifier": a} for a in (shortcuts or ())],
        }
        (metadata / "extract.actionsdata").write_text(json.dumps(data), encoding="utf-8")


class BundleFixture(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.app = Path(self.tmp.name) / "StudyLife.App.app"
        self.extension = self.app / "Extensions" / EXTENSION

    def make_app(self, actions=LIVE_ACTIVITY, shortcuts=(), opens_app=None):
        write_bundle(self.app, {"CFBundlePackageType": "APPL"}, actions, shortcuts, opens_app)
        write_bundle(self.app / "PlugIns" / "StudyLifeWidgetsShell.appex", {"CFBundlePackageType": "XPC!"}, LIVE_ACTIVITY, ())

    def add_extension(self, info=None, actions=SHORTCUTS, shortcuts=SHORTCUTS, opens_app=None):
        write_bundle(self.extension, {"CFBundlePackageType": "XPC!"} if info is None else info, actions, shortcuts, opens_app)

    def problems(self, expected=None, hand_over=None):
        return intents_bundle.routing_problems(self.app, self.extension, expected, hand_over)


class PackageTypeTests(BundleFixture):
    def setUp(self):
        super().setUp()
        self.make_app()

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


class OwnershipTests(BundleFixture):
    def test_the_extension_owning_every_shortcut_passes(self):
        self.make_app()
        self.add_extension()
        self.assertEqual(self.problems(), [])
        self.assertEqual(self.problems(list(SHORTCUTS)), [])

    def test_the_provider_in_the_app_fails(self):
        # The layout before this fix: provider and intents in the app, the queries duplicated in
        # the extension, which iOS launched and found without an AppShortcutsProvider.
        self.make_app(actions=LIVE_ACTIVITY + ("StudyLifeOpenFocusIntent",) + QUERIES,
                      shortcuts=("StudyLifeOpenFocusIntent",) + QUERIES)
        self.add_extension(actions=QUERIES, shortcuts=())
        problems = " | ".join(self.problems())
        self.assertIn(f"{EXTENSION} declares no App Shortcuts", problems)
        self.assertIn("finds no AppShortcutsProvider", problems)
        self.assertIn("StudyLife.App.app declares App Shortcuts", problems)
        self.assertIn("both declare StudyLifeStreakQueryIntent, StudyLifeTodayQueryIntent, StudyLifeWeekQueryIntent", problems)

    def test_an_extension_without_shortcuts_fails(self):
        self.make_app()
        self.add_extension(shortcuts=())
        with self.assertRaisesRegex(intents_bundle.BundleError, "declares no App Shortcuts"):
            intents_bundle.check(self.app, EXTENSION)

    def test_a_shortcut_must_name_an_intent_of_the_extension(self):
        self.make_app()
        self.add_extension(actions=QUERIES, shortcuts=SHORTCUTS)
        self.assertEqual(self.problems(), [f"App Shortcuts of {EXTENSION} name intents it does not declare: {FOCUS}"])

    def test_the_app_declares_no_shortcut(self):
        self.make_app(shortcuts=LIVE_ACTIVITY[:1])
        self.add_extension()
        self.assertEqual(len(self.problems()), 1)
        self.assertIn("StudyLife.App.app declares App Shortcuts (StudyLifeTimerToggleIntent)", self.problems()[0])

    def test_no_intent_is_declared_by_both(self):
        self.make_app(actions=LIVE_ACTIVITY + (QUERIES[0],))
        self.add_extension()
        self.assertEqual(self.problems(), [f"StudyLife.App.app and {EXTENSION} both declare {QUERIES[0]} - one owner per intent"])

    def test_matching_is_by_action_identifier_not_module(self):
        # Same identifier, different modules (StudyLifeLiveActivity in the app, StudyLifeIntentsShell in
        # the extension): still the same intent declared twice.
        self.make_app(actions=LIVE_ACTIVITY + (FOCUS,))
        self.add_extension()
        self.assertTrue(any("both declare" in p for p in self.problems()))

    def test_the_expected_shortcuts_must_all_be_there(self):
        # A shortcut that the metadata lost would show up here.
        self.make_app()
        self.add_extension(shortcuts=QUERIES)
        self.assertEqual(
            self.problems(list(SHORTCUTS)),
            [f"App Shortcuts of {EXTENSION} are {', '.join(sorted(QUERIES))}, expected {', '.join(sorted(SHORTCUTS))}"],
        )

    def test_the_live_activity_intents_may_stay_in_the_widgets_and_the_app(self):
        # Not the App Intents extension: the widget extension compiles the Live Activity intents for its
        # buttons, and LiveActivityIntent always runs in the app.
        self.make_app()
        self.add_extension()
        self.assertEqual(intents_bundle.action_identifiers(self.app / "PlugIns" / "StudyLifeWidgetsShell.appex"), set(LIVE_ACTIVITY))
        intents_bundle.check(self.app, EXTENSION, list(SHORTCUTS))

    def test_missing_metadata_or_extension_fails(self):
        self.make_app()
        with self.assertRaisesRegex(intents_bundle.BundleError, "not embedded"):
            intents_bundle.check(self.app, EXTENSION)
        write_bundle(self.extension, {"CFBundlePackageType": "XPC!"})
        with self.assertRaisesRegex(intents_bundle.BundleError, "has no Metadata.appintents"):
            intents_bundle.check(self.app, EXTENSION)


class HandOverTests(BundleFixture):
    """The extension's "Open focus timer" returns HAND_OVER through .result(opensIntent:); the system runs it
    in the app. Device test round 21: OpenURLIntent(studylife://shortcut/focus) failed with "The provided URL
    scheme studylife is unsupported, launch is prohibited"."""

    def test_declared_by_both_and_opening_the_app_passes(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,), opens_app={HAND_OVER: True})
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,), opens_app={HAND_OVER: True})
        self.assertEqual(self.problems(list(SHORTCUTS), [HAND_OVER]), [])
        intents_bundle.check(self.app, EXTENSION, list(SHORTCUTS), [HAND_OVER])

    def test_metadata_without_the_flag_passes(self):
        # Not every metadata format names openAppWhenRun; only an explicit false fails.
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,))
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,))
        self.assertEqual(self.problems(list(SHORTCUTS), [HAND_OVER]), [])

    def test_without_the_hand_over_option_it_is_a_double_declaration(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,))
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,))
        self.assertEqual(self.problems(), [f"StudyLife.App.app and {EXTENSION} both declare {HAND_OVER} - one owner per intent"])

    def test_the_hand_over_allows_no_other_double_declaration(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER, QUERIES[0]))
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,))
        self.assertEqual(
            self.problems(hand_over=[HAND_OVER]),
            [f"StudyLife.App.app and {EXTENSION} both declare {QUERIES[0]} - one owner per intent"],
        )

    def test_missing_in_the_app_fails(self):
        # Nothing for the system to run in the app: the shortcut would answer and the app stay closed.
        self.make_app()
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,))
        self.assertEqual(
            self.problems(hand_over=[HAND_OVER]),
            [f"StudyLife.App.app does not declare the hand-over intent {HAND_OVER} - the system has nothing to run in the app"],
        )

    def test_missing_in_the_extension_fails(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,))
        self.add_extension()
        self.assertEqual(
            self.problems(hand_over=[HAND_OVER]),
            [f"{EXTENSION} does not declare the hand-over intent {HAND_OVER} - its shortcut cannot return it"],
        )

    def test_not_opening_the_app_fails(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,), opens_app={HAND_OVER: False})
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,), opens_app={HAND_OVER: True})
        self.assertEqual(
            self.problems(hand_over=[HAND_OVER]),
            [f"StudyLife.App.app declares the hand-over intent {HAND_OVER} with openAppWhenRun false"],
        )

    def test_the_hand_over_is_no_app_shortcut(self):
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,))
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,), shortcuts=SHORTCUTS + (HAND_OVER,))
        self.assertIn(
            f"the hand-over intent {HAND_OVER} is an App Shortcut itself - Siri would run it in {EXTENSION}",
            self.problems(hand_over=[HAND_OVER]),
        )


class CommandLineTests(BundleFixture):
    def setUp(self):
        super().setUp()
        self.make_app()

    def test_exit_codes(self):
        self.add_extension(info={})
        self.assertEqual(intents_bundle.main(["check", str(self.app), "--extension", EXTENSION]), 1)

    def test_ok(self):
        self.add_extension()
        self.assertEqual(intents_bundle.main(["check", str(self.app), "--extension", EXTENSION]), 0)

    def test_expected_shortcuts_from_the_command_line(self):
        self.add_extension()
        args = ["check", str(self.app), "--extension", EXTENSION]
        for name in SHORTCUTS:
            args += ["--shortcut", name]
        self.assertEqual(intents_bundle.main(args), 0)
        self.assertEqual(intents_bundle.main(args[:-2]), 1)

    def test_hand_over_from_the_command_line(self):
        # The release call: release-ios.sh passes --hand-over StudyLifeOpenFocusInAppIntent.
        tmp = Path(self.tmp.name) / "second"
        self.app = tmp / "StudyLife.App.app"
        self.extension = self.app / "Extensions" / EXTENSION
        self.make_app(actions=LIVE_ACTIVITY + (HAND_OVER,))
        self.add_extension(actions=SHORTCUTS + (HAND_OVER,))
        args = ["check", str(self.app), "--extension", EXTENSION]
        self.assertEqual(intents_bundle.main(args), 1)
        self.assertEqual(intents_bundle.main(args + ["--hand-over", HAND_OVER]), 0)


if __name__ == "__main__":
    unittest.main()

"""Wiring of the App Intents extension - run with `python3 -m unittest discover -s scripts/apple`.

Siri's read-only queries (streak, today, this week) must work with the app closed. For a
background intent iOS cold-starts the main app unless an App Intents extension carries the intent,
and the .NET app starts too slowly for Siri (device test 2026-11-29). So the queries are compiled
into a pure Swift App Intents extension as well, and these checks keep that wiring complete:
target, App Group, embedding, signing and the release secret. Swift itself cannot be compiled
here; test-ios (ci-cd.yml) builds the extension and release-ios.sh checks the finished bundle.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / "native"
PROJECT = NATIVE / "ios-signing" / "project.yml"
QUERY_FILE = NATIVE / "ios-intents" / "StudyStatsQueryIntents.swift"
EXTENSION_MAIN = NATIVE / "ios-intents" / "StudyLifeIntentsExtension.swift"
SHORTCUTS_FILE = NATIVE / "ios-liveactivity" / "StudyLifeAppShortcuts.swift"
FOCUS_FILE = NATIVE / "ios-liveactivity" / "TimerControlIntent.swift"

BUNDLE_ID = "app.studylife.mobile.intents"
APP_GROUP = "group.app.studylife.mobile"
SECRET = "APPLE_PROFILE_IOS_INTENTS_BASE64"
QUERY_INTENTS = ("StudyLifeStreakQueryIntent", "StudyLifeTodayQueryIntent", "StudyLifeWeekQueryIntent")


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def targets() -> dict[str, str]:
    """project.yml's targets as name -> the raw YAML block (two-space indented keys under `targets:`)."""
    text = read(PROJECT).split("\ntargets:\n", 1)[1]
    blocks, name = {}, None
    for line in text.splitlines():
        m = re.match(r"^  (\w+):\s*$", line)
        if m:
            name = m.group(1)
            blocks[name] = ""
        elif name and not re.match(r"^\S", line):
            blocks[name] += line + "\n"
        elif re.match(r"^\S", line):
            break
    return blocks


def sources(block: str) -> list[str]:
    return re.findall(r"^\s+- path: (\S+)\s*$", block.split("\n    sources:\n", 1)[1].split("\n    info:", 1)[0], re.M)


def swift_without_comments(path: Path) -> str:
    return "\n".join(line.split("//")[0] for line in read(path).splitlines())


class ExtensionTargetTests(unittest.TestCase):
    def setUp(self):
        self.all = targets()
        self.assertIn("StudyLifeIntentsShell", self.all, "project.yml lost the App Intents extension target")
        self.block = self.all["StudyLifeIntentsShell"]

    def test_is_an_app_intents_extension_under_the_app_id(self):
        self.assertRegex(self.block, r"(?m)^    type: extensionkit-extension$")
        self.assertRegex(self.block, r"(?m)^    platform: iOS$")
        self.assertRegex(self.block, r"EXExtensionPointIdentifier: com\.apple\.appintents-extension\n")
        self.assertRegex(self.block, rf"PRODUCT_BUNDLE_IDENTIFIER: {re.escape(BUNDLE_ID)}\n")

    def test_shares_the_widget_app_group(self):
        groups = re.findall(r"com\.apple\.security\.application-groups:\n((?:\s+- \S+\n)+)", self.block)
        self.assertEqual(len(groups), 1)
        self.assertEqual(re.findall(r"- (\S+)", groups[0]), [APP_GROUP])
        # The same group the widgets read the snapshot from, and the one the queries open.
        self.assertIn(f"- {APP_GROUP}", self.all["StudyLifeWidgetsShell"])
        self.assertIn(f'forSecurityApplicationGroupIdentifier: "{APP_GROUP}"', read(QUERY_FILE))

    def test_declares_the_extension_package_type(self):
        # XcodeGen writes no CFBundlePackageType for an extensionkit-extension; 1.14.0 shipped the
        # extension without it and iOS kept cold-starting the app for the Siri queries.
        self.assertIn("CFBundlePackageType: $(PRODUCT_BUNDLE_PACKAGE_TYPE)", self.block)

    def test_carries_its_version_from_the_app(self):
        self.assertIn("CFBundleVersion: $(CURRENT_PROJECT_VERSION)", self.block)
        self.assertIn("CFBundleShortVersionString: $(MARKETING_VERSION)", self.block)

    def test_is_embedded_in_the_app(self):
        app = self.all["StudyLifeShell"]
        self.assertRegex(app, r"- target: StudyLifeIntentsShell\n\s+embed: true\n")

    def test_compiles_only_the_queries_and_its_entry_point(self):
        self.assertEqual(
            sorted(sources(self.block)),
            ["../ios-intents/Localizable.xcstrings", "../ios-intents/StudyLifeIntentsExtension.swift",
             "../ios-intents/StudyStatsQueryIntents.swift"],
        )


class IntentPlacementTests(unittest.TestCase):
    """Where each intent and the one App Shortcuts provider live (Apple: openAppWhenRun is an error
    in an app extension; an app has one AppShortcutsProvider)."""

    def test_the_queries_are_in_the_shared_file_and_need_no_app(self):
        code = swift_without_comments(QUERY_FILE)
        for intent in QUERY_INTENTS:
            with self.subTest(intent=intent):
                self.assertRegex(code, rf"public struct {intent}: AppIntent \{{")
        self.assertNotIn("openAppWhenRun", code)
        self.assertNotIn("supportedModes", code)
        self.assertNotIn("StudyLifeTimerIntentHub", code)
        self.assertNotIn("AppShortcutsProvider", code)

    def test_the_extension_has_an_entry_point_and_nothing_else(self):
        code = swift_without_comments(EXTENSION_MAIN)
        self.assertRegex(code, r"@main\s+struct \w+: AppIntentsExtension \{\}")

    def test_open_focus_stays_in_the_app_and_opens_it(self):
        code = swift_without_comments(FOCUS_FILE)
        self.assertRegex(code, r"public struct StudyLifeOpenFocusIntent: AppIntent")
        self.assertIn("openAppWhenRun: Bool = true", code)
        for intent in QUERY_INTENTS:
            self.assertNotIn(intent, code)

    def test_exactly_one_provider_and_only_in_the_app(self):
        providers = [p for p in NATIVE.rglob("*.swift") if ": AppShortcutsProvider" in swift_without_comments(p)]
        self.assertEqual(providers, [SHORTCUTS_FILE])
        compiled_by_extensions = {
            src for name, block in targets().items() if name != "StudyLifeShell" for src in sources(block)
        }
        self.assertFalse({s for s in compiled_by_extensions if s.endswith("StudyLifeAppShortcuts.swift")})

    def test_the_provider_lists_all_four_shortcuts(self):
        listed = re.findall(r"AppShortcut\(intent: (\w+)\(\)", read(SHORTCUTS_FILE))
        self.assertEqual(sorted(listed), sorted(("StudyLifeOpenFocusIntent",) + QUERY_INTENTS))

    def test_the_app_library_compiles_the_provider_and_the_queries(self):
        # build.sh (static lib swiftc) and build-ios-ipa.sh (appintentsmetadataprocessor file list):
        # without both, the app's Metadata.appintents lacks the shortcuts.
        build = read(NATIVE / "ios-liveactivity" / "build.sh")
        ipa = read(ROOT / "scripts" / "build-ios-ipa.sh")
        for text in (build, ipa):
            self.assertIn("StudyLifeAppShortcuts.swift", text)
            self.assertIn("StudyStatsQueryIntents.swift", text)


class ReleaseWiringTests(unittest.TestCase):
    def test_release_script_embeds_checks_and_signs_the_extension(self):
        script = read(ROOT / "scripts" / "apple" / "release-ios.sh")
        self.assertIn('cp -R "$SHELL_APP/Extensions" "$APP/Extensions"', script)
        self.assertIn("StudyLifeIntentsShell.appex", script)
        self.assertIn("Metadata.appintents", script)
        # The assembled bundle is checked for package types and intent pairing (intents_bundle.py).
        self.assertIn('scripts/apple/intents_bundle.py" check "$APP" --extension StudyLifeIntentsShell.appex', script)
        self.assertIn('find "$APP/Extensions" -maxdepth 1 -name "*.appex" -type d', script)
        self.assertRegex(script, r'"\$APP_ID\.intents"[^)]*\)\s*\n\s*echo "\$ROOT/scripts/apple/entitlements/ios-extension\.plist"')

    def test_extension_entitlements_are_the_app_group_only(self):
        plist = read(ROOT / "scripts" / "apple" / "entitlements" / "ios-extension.plist")
        self.assertEqual(re.findall(r"<key>([^<]+)</key>", plist), ["com.apple.security.application-groups"])
        self.assertIn(f"<string>{APP_GROUP}</string>", plist)

    def test_the_profile_secret_is_required_and_installed(self):
        keychain = read(ROOT / "scripts" / "apple" / "keychain.sh")
        ios_line = re.search(r"^\s+ios\) echo \"(.*)\" ;;$", keychain, re.M).group(1)
        self.assertIn(SECRET, ios_line.split())
        self.assertIn(f"install_profile {SECRET} intents.mobileprovision", keychain)

    def test_the_testflight_job_passes_the_secret_to_both_steps(self):
        workflow = read(ROOT / ".github" / "workflows" / "apple-testflight.yml")
        self.assertEqual(workflow.count(f"{SECRET}: ${{{{ secrets.{SECRET} }}}}"), 2)

    def test_the_local_device_pipeline_signs_it_too(self):
        script = read(ROOT / "scripts" / "sign-and-install.sh")
        self.assertIn('"$APP/Extensions"/*.appex', script)

    def test_the_readme_names_the_owner_steps(self):
        readme = read(ROOT / "README.md")
        self.assertIn(f"`{BUNDLE_ID}`", readme)
        self.assertIn(f"`{SECRET}`", readme)


if __name__ == "__main__":
    unittest.main()

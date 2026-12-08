"""Wiring of the App Intents extension - run with `python3 -m unittest discover -s scripts/apple`.

Siri's App Shortcuts must work with the app closed. Then iOS launches the App Intents extension and
asks it for its App Shortcuts; with the provider in the app only, the device log said
"linkd: Attempted to fetch Auto Shortcuts, but couldn't find the AppShortcutsProvider" (2026-12-02),
and cold-starting the .NET app instead is slower than Siri waits (device test 2026-11-29). So the
extension is the one owner of the provider, of every intent it names and of the phrases, and these
checks keep that wiring complete: sources, App Group, the shared snapshot reader, embedding, signing
and the release secret. Swift itself cannot be compiled here; test-ios (ci-cd.yml) builds the
extension and release-ios.sh checks the finished bundle (intents_bundle.py).
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / "native"
INTENTS_DIR = NATIVE / "ios-intents"
PROJECT = NATIVE / "ios-signing" / "project.yml"
QUERY_FILE = INTENTS_DIR / "StudyStatsQueryIntents.swift"
FOCUS_FILE = INTENTS_DIR / "OpenFocusShortcutIntent.swift"
EXTENSION_MAIN = INTENTS_DIR / "StudyLifeIntentsExtension.swift"
SHORTCUTS_FILE = INTENTS_DIR / "StudyLifeAppShortcuts.swift"
LIVE_ACTIVITY_INTENTS = NATIVE / "ios-liveactivity" / "TimerControlIntent.swift"
SNAPSHOT_READER = NATIVE / "shared" / "Sources" / "StudySnapshot" / "StudySnapshotStore.swift"
SNAPSHOT_SOURCE = "../shared/Sources/StudySnapshot/StudySnapshotStore.swift"
SNAPSHOT_CONTRACT = ROOT / "src" / "StudyLife.App.Core" / "StudySnapshotContract.cs"
OPEN_IN_APP_FILE = NATIVE / "shared" / "Sources" / "OpenInAppIntents" / "OpenInAppIntents.swift"
OPEN_IN_APP_SOURCE = "../shared/Sources/OpenInAppIntents/OpenInAppIntents.swift"
NAVIGATION_REQUEST = ROOT / "src" / "StudyLife.App.Core" / "AppNavigationRequest.cs"
NATIVE_NAVIGATION = ROOT / "src" / "StudyLife.App" / "Services" / "NativeNavigation.cs"
APP_DELEGATE = ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS" / "AppDelegate.cs"
SCENE_DELEGATE = ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS" / "SceneDelegate.cs"
ENTRY_HANDLER = ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS" / "AppEntryHandler.cs"
ENTRY_ROUTER = ROOT / "src" / "StudyLife.App.Core" / "AppEntryRouter.cs"
BRIDGE = NATIVE / "ios-liveactivity" / "LiveActivityBridge.swift"

BUNDLE_ID = "app.studylife.mobile.intents"
APP_GROUP = "group.app.studylife.mobile"
SECRET = "APPLE_PROFILE_IOS_INTENTS_BASE64"
QUERY_INTENTS = ("StudyLifeStreakQueryIntent", "StudyLifeTodayQueryIntent", "StudyLifeWeekQueryIntent")
FOCUS_INTENT = "StudyLifeOpenFocusShortcutIntent"
SHORTCUT_INTENTS = (FOCUS_INTENT,) + QUERY_INTENTS
# The intent "Open focus timer" hands over to: declared by the app and the extension, run in the app.
HAND_OVER_INTENT = "StudyLifeOpenFocusInAppIntent"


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
        # The same group the widgets read the snapshot from, and the one the shared reader opens.
        self.assertIn(f"- {APP_GROUP}", self.all["StudyLifeWidgetsShell"])
        self.assertIn(f'static let appGroupId = "{APP_GROUP}"', read(SNAPSHOT_READER))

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

    def test_compiles_its_folder_the_shared_snapshot_reader_and_the_hand_over_intent(self):
        # The whole folder: provider, intents, catalog and the <lang>.lproj phrase files, so a new file
        # there cannot be forgotten in the extension. Plus the snapshot reader it shares with the widgets
        # and the intent "Open focus timer" hands over to, which it shares with the app.
        self.assertEqual(sorted(sources(self.block)), sorted(["../ios-intents", SNAPSHOT_SOURCE, OPEN_IN_APP_SOURCE]))

    def test_the_widgets_read_the_snapshot_with_the_same_file(self):
        self.assertIn(SNAPSHOT_SOURCE, sources(self.all["StudyLifeWidgetsShell"]))


class IntentPlacementTests(unittest.TestCase):
    """One owner per intent type and the one App Shortcuts provider in the extension (Apple: App
    Shortcuts in an App Intents extension run without launching the app; openAppWhenRun is not
    available in an app extension; an app has one AppShortcutsProvider)."""

    def test_the_queries_need_no_app(self):
        code = swift_without_comments(QUERY_FILE)
        for intent in QUERY_INTENTS:
            with self.subTest(intent=intent):
                self.assertRegex(code, rf"public struct {intent}: AppIntent \{{")
        self.assertNotIn("openAppWhenRun", code)
        self.assertNotIn("supportedModes", code)
        self.assertNotIn("StudyLifeTimerIntentHub", code)
        self.assertNotIn("AppShortcutsProvider", code)

    def test_the_queries_read_through_the_shared_reader(self):
        code = swift_without_comments(QUERY_FILE)
        self.assertEqual(code.count("StudySnapshotStore.load(now: Date())"), 3)
        for private_copy in ("containerURL", "JSONDecoder", "widget-snapshot.json", "DateFormatter"):
            self.assertNotIn(private_copy, code)

    def test_the_extension_has_an_entry_point_and_nothing_else(self):
        code = swift_without_comments(EXTENSION_MAIN)
        self.assertRegex(code, r"@main\s+struct \w+: AppIntentsExtension \{\}")

    def test_open_focus_declares_that_it_opens_an_intent(self):
        # Without OpensIntent in the declared type the system speaks the dialog and ignores the intent
        # passed to .result(opensIntent:dialog:) (device test 2026-12-02, iOS 27: the app stayed closed).
        code = swift_without_comments(FOCUS_FILE)
        self.assertIn("func perform() async throws -> some IntentResult & ProvidesDialog & OpensIntent {", code)

    def test_open_focus_hands_over_to_the_app_on_ios_18(self):
        code = swift_without_comments(FOCUS_FILE)
        # Registered on every system: the intent itself is not limited to iOS 18.
        self.assertIn(f"public struct {FOCUS_INTENT}: AppIntent {{", code)
        self.assertNotRegex(code, rf"@available\([^)]*\)\s*public struct {FOCUS_INTENT}")
        self.assertRegex(
            code,
            rf"if #available\(iOS 18\.0, \*\) \{{\s*return \.result\(\s*opensIntent: {HAND_OVER_INTENT}\(\),",
        )
        # The extension itself never opens the app: openAppWhenRun fails in an extension.
        self.assertNotIn("openAppWhenRun", code)
        self.assertNotIn("StudyLifeTimerIntentHub", code)

    def test_open_focus_does_not_open_the_custom_scheme(self):
        # Device test round 21 (iOS 27, app 1.17.0): OpenURLIntent(studylife://shortcut/focus) failed with
        # "The provided URL scheme studylife is unsupported, launch is prohibited". OpenURLIntent opens
        # universal links, which a self-hosted app does not have.
        for path in (FOCUS_FILE, OPEN_IN_APP_FILE):
            code = swift_without_comments(path)
            with self.subTest(path=path.name):
                self.assertNotIn("OpenURLIntent", code)
                self.assertNotIn("studylife://", code)

    def test_open_focus_answers_with_a_hint_before_ios_18(self):
        # `.result(opensIntent:dialog:)` is only available from iOS 18.2 (CI 2026-12-02), so the old systems
        # get a dialog-only result that still fits the one declared type.
        code = swift_without_comments(FOCUS_FILE)
        self.assertRegex(code, r"\} else \{\s*return FocusHintResult\(\)\s*\}")
        self.assertRegex(
            code,
            r"private struct FocusHintResult: IntentResult, ProvidesDialog, OpensIntent \{[\s\S]*?"
            r'var dialog: IntentDialog \{ "Open StudyAtrium to start the focus timer\." \}',
        )
        # The only `.result(opensIntent:dialog:)` call is the iOS 18 one.
        self.assertEqual(1, code.count(".result("))

    def test_the_widget_focus_link_still_routes_through_the_core(self):
        # The widget's focus button (widgetURL) keeps the custom scheme: widget links may open it. The scene
        # delegate hands every opened URL to AppEntryHandler, which asks the core's router.
        self.assertIn("AppEntryHandler.Open(context.Url)", read(SCENE_DELEGATE))
        self.assertIn("AppEntryRouter.FromUrl(url.IsFileUrl, url.Scheme, url.Host, url.Path)", read(ENTRY_HANDLER))
        self.assertIn("AppNavigationRequest.FromShortcutUri(scheme, host, path)", read(ENTRY_ROUTER))
        self.assertIn("<string>studylife</string>", read(ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS" / "Info.plist"))

    def test_exactly_one_provider_and_only_in_the_extension(self):
        providers = [p for p in NATIVE.rglob("*.swift") if ": AppShortcutsProvider" in swift_without_comments(p)]
        self.assertEqual(providers, [SHORTCUTS_FILE])
        others = {
            src
            for name, block in targets().items()
            if name != "StudyLifeIntentsShell" and "\n    sources:\n" in block
            for src in sources(block)
        }
        self.assertFalse({s for s in others if s.startswith("../ios-intents")})

    def test_the_provider_lists_all_four_shortcuts(self):
        listed = re.findall(r"AppShortcut\(intent: (\w+)\(\)", read(SHORTCUTS_FILE))
        self.assertEqual(sorted(listed), sorted(SHORTCUT_INTENTS))

    def test_the_provider_list_is_static(self):
        # An `if #available` in the AppShortcutsProvider does not build with this SDK (CI 2026-12-02:
        # "cannot pass array of type '[AppShortcut]' as variadic arguments") and is reported to crash or
        # lose phrases at runtime. The focus intent checks the system version itself.
        code = swift_without_comments(SHORTCUTS_FILE)
        self.assertNotIn("#available", code)
        self.assertNotIn("@available", code)

    def test_every_shortcut_intent_is_declared_in_the_extension_folder_only(self):
        for intent in SHORTCUT_INTENTS:
            declared = [p for p in NATIVE.rglob("*.swift") if re.search(rf"struct {intent}\b", swift_without_comments(p))]
            with self.subTest(intent=intent):
                self.assertEqual(len(declared), 1)
                self.assertEqual(declared[0].parent, INTENTS_DIR)

    def test_the_old_app_focus_intent_is_gone(self):
        # Siri was its only caller; one owner per intent: the extension's StudyLifeOpenFocusShortcutIntent.
        for path in list(NATIVE.rglob("*.swift")) + list((ROOT / "src").rglob("*.cs")) + list((ROOT / "src").rglob("*.razor")):
            text = read(path)
            with self.subTest(path=str(path.relative_to(ROOT))):
                self.assertNotIn("StudyLifeOpenFocusIntent", text)
                self.assertNotIn("slla_set_open_focus_handler", text)

    def test_the_app_library_compiles_no_shortcut(self):
        # build.sh (static lib swiftc) and build-ios-ipa.sh (appintentsmetadataprocessor file list): the
        # app's Metadata.appintents lists the Live Activity intents only.
        build = read(NATIVE / "ios-liveactivity" / "build.sh")
        ipa = read(ROOT / "scripts" / "build-ios-ipa.sh")
        for text in (build, ipa):
            code = "\n".join(line for line in text.splitlines() if not line.lstrip().startswith("#"))
            self.assertNotIn("ios-intents", code)
            self.assertNotIn("StudyLifeAppShortcuts.swift", code)
            self.assertNotIn("StudyStatsQueryIntents.swift", code)
            self.assertIn("TimerControlIntent.swift", code)
            # ... and the hand-over intent, so the app declares it and the system can run it there.
            self.assertIn("OpenInAppIntents.swift", code)
        self.assertNotIn("AppShortcutsProvider", swift_without_comments(LIVE_ACTIVITY_INTENTS))

    def test_the_phrase_files_are_not_bundled_into_the_app(self):
        project = read(ROOT / "src" / "StudyLife.App" / "StudyLife.App.csproj")
        self.assertNotRegex(project, r'<BundleResource [^>]*AppShortcuts\.strings')
        self.assertEqual([], list((ROOT / "src" / "StudyLife.App").rglob("AppShortcuts.strings")))


class HandOverTests(unittest.TestCase):
    """"Open focus timer" with the app swiped away: the extension returns StudyLifeOpenFocusInAppIntent through
    .result(opensIntent:), the system runs it in the app (openAppWhenRun, foreground, cold start included), and
    its destination reaches DeepLinkService through the Swift bridge. The hub's buffering is tested with
    `swift test --package-path native/shared` (OpenInAppIntentsTests), the routes in the C# core tests."""

    def test_the_intent_opens_the_app_and_hands_over_the_focus_page(self):
        code = swift_without_comments(OPEN_IN_APP_FILE)
        self.assertIn(f"public struct {HAND_OVER_INTENT}: AppIntent {{", code)
        self.assertIn("public static var openAppWhenRun: Bool = true", code)
        # Not a Shortcuts action of its own; only the extension's shortcut hands over to it.
        self.assertIn("public static var isDiscoverable: Bool = false", code)
        self.assertIn('static let destination = "focus"', code)
        self.assertRegex(code, r"@MainActor\s+public func perform\(\) async throws -> some IntentResult \{\s*"
                         r"StudyLifeNavigationHub\.request\(Self\.destination\)")

    def test_it_is_no_app_shortcut(self):
        # Siri must run the shortcut in the extension (app closed); the hand-over is only its result.
        self.assertNotIn(HAND_OVER_INTENT, read(SHORTCUTS_FILE))
        self.assertNotIn("AppShortcutsProvider", swift_without_comments(OPEN_IN_APP_FILE))

    def test_the_app_and_the_extension_compile_the_same_file(self):
        self.assertIn(OPEN_IN_APP_SOURCE, sources(targets()["StudyLifeIntentsShell"]))
        for name, block in targets().items():
            if name != "StudyLifeIntentsShell" and "\n    sources:\n" in block:
                with self.subTest(target=name):
                    self.assertNotIn(OPEN_IN_APP_SOURCE, sources(block))
        build = read(NATIVE / "ios-liveactivity" / "build.sh")
        self.assertIn('OPEN_IN_APP="$(cd ../shared/Sources/OpenInAppIntents && pwd)/OpenInAppIntents.swift"', build)
        self.assertIn('"$OPEN_IN_APP"', build)
        ipa = read(ROOT / "scripts" / "build-ios-ipa.sh")
        self.assertIn('OPEN_IN_APP_DIR="$(cd ../../native/shared/Sources/OpenInAppIntents && pwd)"', ipa)
        self.assertIn('"$OPEN_IN_APP_DIR/OpenInAppIntents.swift"', ipa)

    def test_one_declaration_of_the_intent(self):
        declared = [p for p in NATIVE.rglob("*.swift") if re.search(rf"struct {HAND_OVER_INTENT}\b", swift_without_comments(p))]
        self.assertEqual(declared, [OPEN_IN_APP_FILE])

    def test_the_bridge_and_dotnet_agree_on_the_callback(self):
        bridge = swift_without_comments(BRIDGE)
        self.assertIn('@_cdecl("slla_set_navigation_handler")', bridge)
        self.assertIn("StudyLifeNavigationHub.register(handler)", bridge)
        native = read(NATIVE_NAVIGATION)
        self.assertIn("slla_set_navigation_handler(delegate* unmanaged<byte*, void> handler);", native)
        self.assertIn("AppNavigationRequest.FromDestination(name)", native)
        # Registered as soon as the app has launched, before Blazor: DeepLinkService buffers until it is ready.
        self.assertIn("NativeNavigation.Register(deepLinks);", read(APP_DELEGATE))

    def test_swift_and_the_core_name_the_same_destination(self):
        destination = re.search(r'static let destination = "(\w+)"', read(OPEN_IN_APP_FILE)).group(1)
        core = read(NAVIGATION_REQUEST)
        self.assertIn(f'public const string Focus = "{destination}";', core)
        self.assertIn('[Focus] = "/focus",', core)

    def test_the_release_checks_the_hand_over(self):
        script = read(ROOT / "scripts" / "apple" / "release-ios.sh")
        self.assertIn(f"--hand-over {HAND_OVER_INTENT}", script)

    def test_the_swift_tests_cover_it(self):
        package = read(NATIVE / "shared" / "Package.swift")
        self.assertIn('.target(name: "OpenInAppIntents")', package)
        self.assertIn('.testTarget(name: "OpenInAppIntentsTests", dependencies: ["OpenInAppIntents"])', package)


class SnapshotContractTests(unittest.TestCase):
    """The Swift reader and the C# writer name the same container and file."""

    def test_the_reader_and_the_writer_agree_on_the_location(self):
        reader = read(SNAPSHOT_READER)
        contract = read(SNAPSHOT_CONTRACT)
        for name in (APP_GROUP, "widget-snapshot.json"):
            with self.subTest(value=name):
                self.assertIn(f'"{name}"', reader)
                self.assertIn(f'"{name}"', contract)

    def test_the_widget_has_no_private_copy_of_the_reader(self):
        widget = swift_without_comments(NATIVE / "ios-liveactivity" / "Widget" / "StudyTodayWidget.swift")
        self.assertNotIn("struct StudySnapshot", widget)
        self.assertNotIn("containerURL", widget)
        self.assertIn("StudySnapshotStore.load(now: now)", widget)

    def test_the_swift_tests_run_in_ci(self):
        workflow = read(ROOT / ".github" / "workflows" / "ci-cd.yml")
        self.assertIn("swift test --package-path native/shared", workflow)


class ReleaseWiringTests(unittest.TestCase):
    def test_release_script_embeds_checks_and_signs_the_extension(self):
        script = read(ROOT / "scripts" / "apple" / "release-ios.sh")
        self.assertIn('cp -R "$SHELL_APP/Extensions" "$APP/Extensions"', script)
        self.assertIn("StudyLifeIntentsShell.appex", script)
        self.assertIn("Metadata.appintents", script)
        # The assembled bundle is checked for package types and intent pairing (intents_bundle.py).
        self.assertIn('scripts/apple/intents_bundle.py" check "$APP" --extension StudyLifeIntentsShell.appex', script)
        # ... with all four App Shortcuts owned by the extension, and the phrases in its bundle.
        for intent in SHORTCUT_INTENTS:
            self.assertIn(f"--shortcut {intent}", script)
        self.assertIn('"$INTENTS_APPEX/$lang.lproj/AppShortcuts.strings"', script)
        self.assertIn("for lang in da de es fi fr it nl pt ru sv zh-Hans; do", script)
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

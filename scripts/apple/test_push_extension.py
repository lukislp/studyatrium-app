"""Wiring of the notification service extension - run with `python3 -m unittest discover -s scripts/apple`.

The iOS app embeds a notification service extension (app.studylife.mobile.push). It decrypts the
end-to-end encrypted content of an alert sent through the push relay and replaces the neutral
fallback text; on any failure the notification stays as it arrived. These checks keep the wiring
complete (target, extension point, principal class, embedding, entitlements, release secret,
privacy policy, the Swift package and its CI job) and keep the Swift code inside its boundary: the
bundle reads one keychain item and uses CryptoKit, and has no network, no log, no file or
UserDefaults access, no write to the keychain and no force unwrap. What the code does is tested
where it runs: `swift test` (CI job test-swift) runs the device-independent part against the
contract vectors, test-ios (ci-cd.yml) builds the extension and release-ios.sh checks the bundle.
"""

import re
import tomllib
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / "native"
PROJECT = NATIVE / "ios-signing" / "project.yml"
SOURCE_DIR = NATIVE / "ios-push"
SERVICE_FILE = SOURCE_DIR / "NotificationService.swift"
STORE_FILE = SOURCE_DIR / "ContentKeyStore.swift"
PACKAGE_FILE = SOURCE_DIR / "Package.swift"
# The device-independent part: a Swift package target for `swift test`, and the same folder is a
# source of the Xcode target.
PURE_DIR = SOURCE_DIR / "Sources" / "RelayContent"
PURE_FILES = ["AlertContent.swift", "ContentKey.swift", "StrictBase64Url.swift", "StrictJSON.swift"]
TEST_DIR = SOURCE_DIR / "Tests" / "RelayContentTests"

TARGET = "StudyLifePushShell"
BUNDLE_ID = "app.studylife.mobile.push"
APP_GROUP = "group.app.studylife.mobile"
SECRET = "APPLE_PROFILE_IOS_PUSH_BASE64"
EXTENSION_POINT = "com.apple.usernotifications.service"

# The storage contract between the app (writes the content key) and the extension (reads it):
# one generic password item, shared through the App Group as keychain access group.
KEYCHAIN_SERVICE = "app.studylife.mobile.relay"
KEYCHAIN_ACCOUNT = "content-key"
# The app id of the relay profile (profiles/studyatrium.json in the push relay's repository).
RELAY_APP_ID = "studyatrium"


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


def swift_without_comments(path: Path) -> str:
    return "\n".join(line.split("//")[0] for line in read(path).splitlines())


def bundle_files() -> list[Path]:
    """Every Swift file compiled into the extension: the two files of the bundle and the tested module."""
    return [SERVICE_FILE, STORE_FILE] + [PURE_DIR / name for name in PURE_FILES]


def imports(code: str) -> list[str]:
    return sorted(re.findall(r"(?m)^(?:@testable )?import (\w+)", code))


class ExtensionTargetTests(unittest.TestCase):
    def setUp(self):
        self.all = targets()
        self.assertIn(TARGET, self.all, "project.yml lost the notification service extension target")
        self.block = self.all[TARGET]

    def test_is_a_notification_service_extension_under_the_app_id(self):
        self.assertRegex(self.block, r"(?m)^    type: app-extension$")
        self.assertRegex(self.block, r"(?m)^    platform: iOS$")
        self.assertRegex(self.block, rf"NSExtensionPointIdentifier: {re.escape(EXTENSION_POINT)}\n")
        self.assertRegex(self.block, rf"PRODUCT_BUNDLE_IDENTIFIER: {re.escape(BUNDLE_ID)}\n")

    def test_the_principal_class_is_the_swift_class(self):
        principal = re.search(r"NSExtensionPrincipalClass: \$\(PRODUCT_MODULE_NAME\)\.(\w+)\n", self.block)
        self.assertIsNotNone(principal, "NSExtensionPrincipalClass must be $(PRODUCT_MODULE_NAME).<class>")
        declared = re.findall(r"class (\w+): UNNotificationServiceExtension\b", swift_without_comments(SERVICE_FILE))
        self.assertEqual(declared, [principal.group(1)])

    def test_has_the_deployment_target_of_the_app(self):
        wanted = re.search(r'(?m)^    deploymentTarget: "([\d.]+)"$', self.all["StudyLifeShell"]).group(1)
        self.assertRegex(self.block, rf'(?m)^    deploymentTarget: "{re.escape(wanted)}"$')

    def test_declares_the_app_group_only(self):
        entitlements = self.block.split("\n    entitlements:\n", 1)[1].split("\n    settings:", 1)[0]
        keys = re.findall(r"(?m)^        ([\w.-]+):", entitlements)
        self.assertEqual(keys, ["com.apple.security.application-groups"])
        self.assertEqual(re.findall(r"(?m)^          - (\S+)$", entitlements), [APP_GROUP])

    def test_carries_its_version_from_the_app(self):
        self.assertIn("CFBundleVersion: $(CURRENT_PROJECT_VERSION)", self.block)
        self.assertIn("CFBundleShortVersionString: $(MARKETING_VERSION)", self.block)

    def test_is_embedded_in_the_app(self):
        self.assertRegex(self.all["StudyLifeShell"], rf"- target: {TARGET}\n\s+embed: true\n")

    def test_compiles_its_two_files_and_the_tested_module(self):
        sources = re.findall(
            r"^\s+- path: (\S+)\s*$", self.block.split("\n    sources:\n", 1)[1].split("\n    info:", 1)[0], re.M)
        self.assertEqual(sources, [
            "../ios-push/NotificationService.swift",
            "../ios-push/ContentKeyStore.swift",
            "../ios-push/Sources/RelayContent",
        ])
        # Nothing else lies around: a new file is either compiled into the bundle or a test.
        # (.build is the output of a local `swift test`, ignored by git.)
        self.assertEqual(
            sorted(p.name for p in SOURCE_DIR.iterdir() if p.name != ".build"),
            ["ContentKeyStore.swift", "NotificationService.swift", "Package.swift", "Sources", "Tests"])
        self.assertEqual([p.name for p in (SOURCE_DIR / "Sources").iterdir()], ["RelayContent"])
        self.assertEqual(sorted(p.name for p in PURE_DIR.iterdir()), PURE_FILES)


class SwiftPackageTests(unittest.TestCase):
    """The tested module is the folder the Xcode target compiles: one copy of the code, run by `swift test`."""

    def setUp(self):
        self.package = swift_without_comments(PACKAGE_FILE)

    def test_the_package_has_the_module_and_its_tests(self):
        self.assertIn('.target(name: "RelayContent")', self.package)
        self.assertIn('.testTarget(name: "RelayContentTests", dependencies: ["RelayContent"])', self.package)
        self.assertEqual([p.name for p in (SOURCE_DIR / "Tests").iterdir()], ["RelayContentTests"])
        self.assertTrue(any(TEST_DIR.glob("*Tests.swift")))

    def test_the_package_fetches_nothing(self):
        # No dependency: `swift test` needs no network, and nothing third-party runs in the job.
        self.assertNotIn(".package(", self.package)
        self.assertNotIn("url:", self.package)

    def test_the_tests_read_the_pinned_vectors_and_keep_no_copy(self):
        self.assertEqual(sorted(p.suffix for p in TEST_DIR.iterdir()), [".swift"] * len(list(TEST_DIR.iterdir())))
        helper = read(TEST_DIR / "Vectors.swift")
        for part in ("tests", "StudyLife.App.Core.Tests", "Relay", "Vectors"):
            with self.subTest(part=part):
                self.assertIn(f'.appendingPathComponent("{part}")', helper)
        pinned = ROOT / "tests" / "StudyLife.App.Core.Tests" / "Relay" / "Vectors"
        for name in ("content.json", "keys.json", "SOURCE.json"):
            with self.subTest(name=name):
                self.assertTrue((pinned / name).is_file())

    def test_ci_runs_the_package_on_a_mac(self):
        workflow = read(ROOT / ".github" / "workflows" / "ci-cd.yml")
        job = workflow.split("\n  test-swift:\n", 1)[1].split("\n  test-", 1)[0]
        self.assertRegex(job, r"(?m)^    runs-on: xcode-27$")
        self.assertIn("swift test --package-path native/ios-push", job)
        self.assertRegex(job, r"(?m)^    if: github\.event_name != 'workflow_dispatch'$")


class DecryptionBoundaryTests(unittest.TestCase):
    """What the bundle may touch. It decrypts, so it reads one key and uses CryptoKit; nothing else changed."""

    def setUp(self):
        self.service = swift_without_comments(SERVICE_FILE)
        self.store = swift_without_comments(STORE_FILE)
        self.pure = {name: swift_without_comments(PURE_DIR / name) for name in PURE_FILES}
        self.everything = "\n".join(swift_without_comments(path) for path in bundle_files())

    def test_overrides_both_entry_points(self):
        self.assertRegex(self.service, r"override func didReceive\(\s*_ request: UNNotificationRequest,")
        self.assertIn("override func serviceExtensionTimeWillExpire()", self.service)

    def test_each_part_imports_only_what_it_is_for(self):
        # The extension class: notifications. The store: the keychain. The tested module: CryptoKit.
        self.assertEqual(imports(self.service), ["Foundation", "UserNotifications"])
        self.assertEqual(imports(self.store), ["Foundation", "Security"])
        for name, code in self.pure.items():
            with self.subTest(name=name):
                self.assertLessEqual(set(imports(code)), {"CryptoKit", "Foundation"})
        self.assertEqual([name for name, code in self.pure.items() if "CryptoKit" in imports(code)],
                         ["AlertContent.swift"])

    def test_the_tested_module_knows_no_notification_and_no_keychain(self):
        for name, code in self.pure.items():
            for word in ("UserNotifications", "UNNotification", "Security", "SecItem", "kSec"):
                with self.subTest(name=name, word=word):
                    self.assertNotIn(word, code)

    def test_the_only_keychain_call_is_the_read_in_the_store(self):
        self.assertEqual(re.findall(r"\bSecItem\w*", self.everything), ["SecItemCopyMatching"])
        self.assertEqual(re.findall(r"\bSecItem\w*", self.store), ["SecItemCopyMatching"])
        for word in ("SecItemAdd", "SecItemUpdate", "SecItemDelete", "SecKey", "SecAccessControl"):
            with self.subTest(word=word):
                self.assertNotIn(word, self.everything)
        # Decryption only: the bundle never seals and never makes a key.
        self.assertEqual(re.findall(r"\bAES\.GCM\.(\w+)", self.everything), ["Nonce", "SealedBox", "open"])
        self.assertNotIn("SymmetricKey(size", self.everything)

    def test_the_store_reads_the_item_of_the_storage_contract(self):
        self.assertEqual(sorted(set(re.findall(r"\bkSec\w+", self.store))), [
            "kSecAttrAccessGroup", "kSecAttrAccount", "kSecAttrService", "kSecAttrSynchronizable",
            "kSecClass", "kSecClassGenericPassword", "kSecMatchLimit", "kSecMatchLimitOne", "kSecReturnData",
        ])
        for line in ("kSecClass as String: kSecClassGenericPassword",
                     "kSecAttrService as String: ContentKeyStorage.service",
                     "kSecAttrAccount as String: ContentKeyStorage.account",
                     "kSecAttrAccessGroup as String: ContentKeyStorage.accessGroup",
                     "kSecAttrSynchronizable as String: false"):
            with self.subTest(line=line):
                self.assertIn(line, self.store)
        # No literal of its own: the values come from the one place the tests pin.
        self.assertNotIn('"', self.store)

    def test_the_storage_constants_are_the_ones_of_the_storage_contract(self):
        code = self.pure["ContentKey.swift"]
        for name, value in (("service", KEYCHAIN_SERVICE), ("account", KEYCHAIN_ACCOUNT), ("accessGroup", APP_GROUP)):
            with self.subTest(name=name):
                self.assertEqual(re.findall(rf'static let {name} = "([^"]*)"', code), [value])
        self.assertEqual(re.findall(r"static let formatVersion: UInt8 = (\w+)", code), ["0x01"])
        # The app id of the relay profile, in one place of the Swift sources.
        self.assertEqual(re.findall(r'static let id = "([^"]*)"', code), [RELAY_APP_ID])
        self.assertEqual(self.everything.count(f'"{RELAY_APP_ID}"'), 1)
        for value in (KEYCHAIN_SERVICE, KEYCHAIN_ACCOUNT, APP_GROUP):
            with self.subTest(value=value):
                self.assertEqual(self.everything.count(f'"{value}"'), 1)

    def test_touches_no_network_log_file_or_defaults(self):
        forbidden = ("URLSession", "URLRequest", "URL(", "NWConnection", "CFNetwork", "FileManager", "FileHandle",
                     "UserDefaults", "containerURL", "Data(contentsOf", "String(contentsOf", "write(to",
                     "print(", "debugPrint(", "dump(", "NSLog", "os_log", "OSLog", "Logger", "Pasteboard")
        for path in bundle_files():
            code = swift_without_comments(path)
            for name in forbidden:
                with self.subTest(file=path.name, name=name):
                    self.assertNotIn(name, code)

    def test_changes_the_title_and_the_body_adds_the_destination_and_nothing_else(self):
        # Sound, badge, thread id and interruption level stay as they arrived. The user info stays too, with
        # one addition: the destination name of the content under the key "dest" (the app decides what it opens).
        self.assertEqual(
            sorted(re.findall(r"\bcontent\.(\w+)\s*=[^=]", self.service)), ["body", "title", "userInfo"])
        self.assertEqual(re.findall(r"\buserInfo\[([^\]]*)\]\s*=[^=]", self.service), ['"dest"'])
        self.assertIn("var userInfo = content.userInfo", self.service)

    def test_the_handler_is_called_in_one_place_and_once(self):
        # One call site, behind a lock that takes the handler away: a second delivery finds none.
        self.assertEqual(re.findall(r"\b\w*[Hh]andler\(", self.service), ["handler("])
        self.assertIn("NSLock()", self.service)
        self.assertRegex(self.service, r"pendingHandler = nil\n\s+arrived = nil\n\s+lock\.unlock\(\)")

    def test_running_out_of_time_delivers_the_notification_as_it_arrived(self):
        self.assertRegex(
            self.service, r"override func serviceExtensionTimeWillExpire\(\) \{\s*deliver\(nil\)\s*\}")
        self.assertIn("handler(replaced ?? fallback)", self.service)

    def test_has_no_force_unwrap_or_forced_cast(self):
        for path in bundle_files():
            code = swift_without_comments(path)
            with self.subTest(file=path.name):
                self.assertNotRegex(code, r"\w[)\]]?!(?!=)")
                self.assertNotIn("as!", code)
                self.assertNotIn("try!", code)
                self.assertNotIn("fatalError", code)
                self.assertNotIn("precondition", code)


class ReleaseWiringTests(unittest.TestCase):
    def test_release_script_checks_and_signs_the_extension(self):
        script = read(ROOT / "scripts" / "apple" / "release-ios.sh")
        self.assertIn(f"PlugIns/{TARGET}.appex", script)
        self.assertIn(EXTENSION_POINT, script)
        self.assertIn('cp -R "$SHELL_APP/PlugIns" "$APP/PlugIns"', script)
        self.assertIn('find "$APP/PlugIns" -maxdepth 1 -name "*.appex" -type d', script)
        self.assertRegex(script, r'"\$APP_ID\.push"[^)]*\)\s*\n\s*echo "\$ROOT/scripts/apple/entitlements/ios-extension\.plist"')

    def test_extension_entitlements_are_the_app_group_only(self):
        plist = read(ROOT / "scripts" / "apple" / "entitlements" / "ios-extension.plist")
        self.assertEqual(re.findall(r"<key>([^<]+)</key>", plist), ["com.apple.security.application-groups"])
        self.assertIn(f"<string>{APP_GROUP}</string>", plist)
        self.assertIn(".push", plist.split("<plist", 1)[0], "the comment lists the bundles signed with this file")

    def test_the_profile_secret_is_required_and_installed(self):
        keychain = read(ROOT / "scripts" / "apple" / "keychain.sh")
        ios_line = re.search(r"^\s+ios\) echo \"(.*)\" ;;$", keychain, re.M).group(1)
        self.assertIn(SECRET, ios_line.split())
        self.assertIn(f"install_profile {SECRET} push.mobileprovision", keychain)
        self.assertRegex(keychain, rf"(?m)^#\s+{SECRET}\b")

    def test_the_testflight_job_passes_the_secret_to_both_steps(self):
        workflow = read(ROOT / ".github" / "workflows" / "apple-testflight.yml")
        self.assertEqual(workflow.count(f"{SECRET}: ${{{{ secrets.{SECRET} }}}}"), 2)

    def test_the_local_device_pipeline_signs_every_plugin(self):
        # sign-and-install.sh takes PlugIns/ as a whole from the Xcode build and signs each .appex
        # with the profile of its own bundle id, so the new bundle needs no entry of its own there.
        script = read(ROOT / "scripts" / "sign-and-install.sh")
        self.assertIn('cp -R "$XCODE_PLUGINS/." "$APP/PlugIns/"', script)
        self.assertIn('"$APP/PlugIns"/*.appex', script)

    def test_the_privacy_policy_knows_the_bundle(self):
        policy = tomllib.loads(read(ROOT / "scripts" / "privacy" / "policy.toml"))
        bundles = [b for b in policy["bundle"] if b["name"] == "push"]
        self.assertEqual(len(bundles), 1)
        self.assertEqual(bundles[0]["sources"], ["native/ios-push/*.swift", "native/ios-push/Sources/**/*.swift"])
        self.assertEqual(bundles[0]["manifest"], "", "no manifest: the code uses no required reason API")
        # The globs reach every file compiled into the bundle (and no test).
        scanned = {p for pattern in bundles[0]["sources"] for p in ROOT.glob(pattern)}
        self.assertLessEqual(set(bundle_files()), scanned)
        self.assertFalse(any(TEST_DIR in p.parents for p in scanned))

    def test_the_readme_names_the_bundle_and_the_secret(self):
        readme = read(ROOT / "README.md")
        self.assertIn(f"`{BUNDLE_ID}`", readme)
        self.assertIn(f"`{SECRET}`", readme)

    def test_the_readme_states_the_storage_contract(self):
        section = read(ROOT / "README.md").split("\n### Notification service extension\n", 1)[1].split("\n## ", 1)[0]
        for value in (KEYCHAIN_SERVICE, KEYCHAIN_ACCOUNT, APP_GROUP, RELAY_APP_ID,
                      "kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly", "test-swift"):
            with self.subTest(value=value):
                self.assertIn(f"`{value}`", section)


MAC_SECRET = "APPLE_PROFILE_MAC_PUSH_BASE64"


class MacCatalystWiringTests(unittest.TestCase):
    """The Mac App Store app embeds the same extension, built for Mac Catalyst; push and the extension ship together."""

    def setUp(self):
        self.script = read(ROOT / "scripts" / "apple" / "release-maccatalyst.sh")

    def test_the_target_is_also_built_for_mac_catalyst(self):
        block = targets()[TARGET]
        self.assertRegex(block, r"(?m)^        SUPPORTS_MACCATALYST: YES$")
        self.assertRegex(block, r"(?m)^        DERIVE_MACCATALYST_PRODUCT_BUNDLE_IDENTIFIER: NO$")

    def test_the_release_script_builds_checks_and_embeds_it(self):
        self.assertIn(f"-target {TARGET}", self.script)
        self.assertIn("-sdk macosx SDK_VARIANT=iosmac SUPPORTS_MACCATALYST=YES", self.script)
        self.assertNotIn("-scheme", self.script)
        self.assertIn(EXTENSION_POINT, self.script)
        self.assertIn('PUSH_APP_ID="$APP_ID.push"', self.script)
        self.assertIn('ditto "$BUILT_PUSH_APPEX" "$BUILT_APP/Contents/PlugIns/$PUSH_APPEX_NAME"', self.script)
        self.assertIn(f'PUSH_APPEX_NAME="{TARGET}.appex"', self.script)

    def test_the_extension_is_signed_before_the_app_with_its_own_profile(self):
        self.assertIn('find-profile "$PROFILE_DIR" --bundle-id "$PUSH_APP_ID" --team "$APPLE_TEAM_ID" --platform maccatalyst',
                      self.script)
        store = self.script.index('sign_push_extension "$MAS_APP" "$DISTRIBUTION_IDENTITY"')
        adhoc = self.script.index('sign_push_extension "$MAS_APP" -')
        self.assertLess(store, self.script.index('sign_app "$MAS_APP" "$DISTRIBUTION_IDENTITY"'))
        self.assertLess(adhoc, self.script.index('sign_app "$MAS_APP" - '))

    def test_the_app_signing_leaves_the_extension_alone(self):
        body = self.script.split("sign_app() {", 1)[1].split("\n}\n", 1)[0]
        self.assertIn('! -path "*.appex/*"', body)
        self.assertNotIn('-name "*.appex"', body)

    def test_a_missing_profile_fails_the_release_by_name(self):
        self.assertIn("no Mac Catalyst App Store provisioning profile for $PUSH_APP_ID", self.script)
        self.assertIn(MAC_SECRET, self.script)
        self.assertIn("never released with push entitlements and without this extension", self.script)

    def test_the_guard_checks_the_bundle_before_the_signing(self):
        guard = self.script.index("check-push-bundle")
        self.assertLess(guard, self.script.index('sign_push_extension "$MAS_APP" "$DISTRIBUTION_IDENTITY"'))

    def test_the_developer_id_zip_drops_the_plugins_before_it_is_signed(self):
        zip_part = self.script.split('ZIP_APP="$(copy_app direct)"', 1)[1]
        self.assertLess(zip_part.index('rm -rf "$ZIP_APP/Contents/PlugIns"'), zip_part.index("sign_app"))

    def test_the_extension_entitlements(self):
        sandbox = read(ROOT / "scripts" / "apple" / "entitlements" / "maccatalyst-extension.plist")
        group = read(ROOT / "scripts" / "apple" / "entitlements" / "maccatalyst-group.plist")
        self.assertEqual(re.findall(r"<key>([^<]+)</key>", sandbox), ["com.apple.security.app-sandbox"])
        self.assertEqual(re.findall(r"<key>([^<]+)</key>", group), ["com.apple.security.application-groups"])
        self.assertIn(f"<string>{APP_GROUP}</string>", group)
        self.assertNotIn(f"<string>{APP_GROUP}</string>", sandbox, "the group needs a profile: ad-hoc builds must not carry it")

    def test_the_profile_secret_is_optional_in_the_keychain_script_and_passed_by_the_testflight_job(self):
        keychain = read(ROOT / "scripts" / "apple" / "keychain.sh")
        self.assertIn(f"install_profile {MAC_SECRET} mac-push.provisionprofile", keychain)
        macos_line = re.search(r"^\s+macos\) echo \"(.*)\" ;;$", keychain, re.M).group(1)
        self.assertNotIn(MAC_SECRET, macos_line.split(), "required only when the build needs the extension, and then by name")
        workflow = read(ROOT / ".github" / "workflows" / "apple-testflight.yml")
        self.assertEqual(workflow.count(f"{MAC_SECRET}: ${{{{ secrets.{MAC_SECRET} }}}}"), 2)

    def test_every_job_that_runs_the_mac_release_script_installs_xcodegen(self):
        for name in ("ci-cd.yml", "release.yml", "apple-testflight.yml"):
            text = read(ROOT / ".github" / "workflows" / name)
            for job in re.split(r"(?m)^  (?=[\w-]+:\n)", text):
                if "run: bash scripts/apple/release-maccatalyst.sh" in job:
                    with self.subTest(workflow=name, job=job.split(":", 1)[0]):
                        self.assertIn("install-xcodegen.sh", job)


if __name__ == "__main__":
    unittest.main()

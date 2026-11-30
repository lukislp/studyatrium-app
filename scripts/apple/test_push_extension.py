"""Wiring of the notification service extension - run with `python3 -m unittest discover -s scripts/apple`.

The iOS app embeds a notification service extension (app.studylife.mobile.push). Today it is a
pass-through: it hands every notification back unchanged. It is shipped so that a later change can
decrypt notification content on the device. These checks keep the wiring complete (target,
extension point, principal class, embedding, entitlements, release secret, privacy policy) and keep
the Swift code a pass-through until that change. Swift itself cannot be compiled here; test-ios
(ci-cd.yml) builds the extension and release-ios.sh checks the finished bundle.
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

TARGET = "StudyLifePushShell"
BUNDLE_ID = "app.studylife.mobile.push"
APP_GROUP = "group.app.studylife.mobile"
SECRET = "APPLE_PROFILE_IOS_PUSH_BASE64"
EXTENSION_POINT = "com.apple.usernotifications.service"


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

    def test_compiles_only_its_own_source(self):
        sources = re.findall(
            r"^\s+- path: (\S+)\s*$", self.block.split("\n    sources:\n", 1)[1].split("\n    info:", 1)[0], re.M)
        self.assertEqual(sources, ["../ios-push/NotificationService.swift"])
        self.assertEqual(sorted(p.name for p in SOURCE_DIR.iterdir()), ["NotificationService.swift"])


class PassThroughTests(unittest.TestCase):
    """The extension changes nothing yet. A change that adds behaviour replaces these checks on purpose."""

    def setUp(self):
        self.code = swift_without_comments(SERVICE_FILE)

    def test_overrides_both_entry_points(self):
        self.assertRegex(self.code, r"override func didReceive\(\s*_ request: UNNotificationRequest,")
        self.assertIn("override func serviceExtensionTimeWillExpire()", self.code)

    def test_imports_user_notifications_only(self):
        self.assertEqual(re.findall(r"(?m)^import (\w+)", self.code), ["UserNotifications"])

    def test_touches_no_storage_network_log_or_key(self):
        forbidden = ("URLSession", "URLRequest", "FileManager", "UserDefaults", "SecItem", "Keychain",
                     "print(", "NSLog", "os_log", "Logger", "containerURL", "CryptoKit")
        for name in forbidden:
            with self.subTest(name=name):
                self.assertNotIn(name, self.code)

    def test_changes_no_field_of_the_content(self):
        # No assignment to a property of the content (title, body, userInfo, ...).
        self.assertNotRegex(self.code, r"\bcontent\.\w+\s*=[^=]")

    def test_has_no_force_unwrap_or_forced_cast(self):
        self.assertNotRegex(self.code, r"\w[)\]]?!(?!=)")
        self.assertNotIn("as!", self.code)
        self.assertNotIn("try!", self.code)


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
        self.assertEqual(bundles[0]["sources"], ["native/ios-push/*.swift"])
        self.assertEqual(bundles[0]["manifest"], "", "no manifest: the code uses no required reason API")

    def test_the_readme_names_the_bundle_and_the_secret(self):
        readme = read(ROOT / "README.md")
        self.assertIn(f"`{BUNDLE_ID}`", readme)
        self.assertIn(f"`{SECRET}`", readme)


if __name__ == "__main__":
    unittest.main()

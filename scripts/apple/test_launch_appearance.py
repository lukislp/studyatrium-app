"""Source pins for the launch screen and the boot placeholder following the appearance - run with
`python3 -m unittest discover -s scripts/apple`.

The real iOS and Android builds happen in CI, so these checks keep what a compiler would not:

* iOS, iPadOS and Mac Catalyst use their own launch screen (the UILaunchScreen dictionary in both Info.plists,
  naming a colour and an image of an asset catalog with an Any and a Dark appearance; no storyboard, whose
  compiled named colour would carry the light value as a fallback) and MAUI's one-colour splash is not
  generated there,
* Android's splash theme takes its background from a day/night colour (values and values-night) and its mark
  from a day/night drawable, with the same two values as StudyLife.App.Core.ShellColors,
* the boot placeholder reads the appearance chosen in the app (the client's settings mirror in localStorage)
  with a file script in <head> before the first stylesheet (the page's CSP allows no inline script), and
  native-shell.css has the light and the dark rules keyed on the same data-theme attribute the client sets.

No Xcode and no Android SDK are needed.
"""

import json
import re
import struct
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src" / "StudyLife.App"
CORE = ROOT / "src" / "StudyLife.App.Core"
LAUNCH = APP / "Resources"
ANDROID_RES = APP / "Platforms" / "Android" / "Resources"
ANDROID_NS = "{http://schemas.android.com/apk/res/android}"


def read(path):
    return path.read_text(encoding="utf-8")


def shell_colours():
    core = read(CORE / "ShellColors.cs")
    dark = re.search(r"Dark \{ get; \} = new\(0x(..), 0x(..), 0x(..)\)", core).groups()
    light = re.search(r"Light \{ get; \} = new\(0x(..), 0x(..), 0x(..)\)", core).groups()
    return "#" + "".join(dark).lower(), "#" + "".join(light).lower()


def android_colour(folder):
    root = ET.parse(ANDROID_RES / folder / "colors.xml").getroot()
    return next(c.text.strip().lower() for c in root if c.get("name") == "studylife_splash_background")


class IosLaunchScreenTests(unittest.TestCase):
    def colorset(self):
        data = json.loads(read(LAUNCH / "Launch.xcassets" / "LaunchBackground.colorset" / "Contents.json"))
        by_appearance = {}
        for entry in data["colors"]:
            appearances = [a["value"] for a in entry.get("appearances", [])]
            parts = entry["color"]["components"]
            by_appearance["dark" if appearances == ["dark"] else "any"] = "#" + "".join(
                parts[c][2:] for c in ("red", "green", "blue")
            ).lower()
        return by_appearance

    def test_the_background_has_an_any_and_a_dark_appearance_with_the_shell_colours(self):
        dark, light = shell_colours()
        self.assertEqual({"any": light, "dark": dark}, self.colorset())

    def test_the_mark_has_an_any_and_a_dark_image(self):
        folder = LAUNCH / "Launch.xcassets" / "LaunchLogo.imageset"
        data = json.loads(read(folder / "Contents.json"))
        files = {
            ("dark" if entry.get("appearances") else "any"): entry["filename"] for entry in data["images"]
        }
        self.assertEqual(["any", "dark"], sorted(files))
        for name in files.values():
            self.assertTrue((folder / name).is_file(), name)

    def test_the_mark_images_are_sized_for_128_points(self):
        folder = LAUNCH / "Launch.xcassets" / "LaunchLogo.imageset"
        data = json.loads(read(folder / "Contents.json"))
        for entry in data["images"]:
            scale = int(entry["scale"].rstrip("x"))
            header = (folder / entry["filename"]).read_bytes()[16:24]
            width, height = struct.unpack(">II", header)
            self.assertEqual((128 * scale, 128 * scale), (width, height), entry["filename"])
        self.assertEqual(
            [("any", "2x"), ("any", "3x"), ("dark", "2x"), ("dark", "3x")],
            sorted(("dark" if e.get("appearances") else "any", e["scale"]) for e in data["images"]),
        )

    def test_there_is_no_launch_storyboard(self):
        self.assertFalse((LAUNCH / "LaunchScreen.storyboard").exists())
        self.assertNotIn("LaunchScreen.storyboard", read(APP / "StudyLife.App.csproj"))
        self.assertNotIn("InterfaceDefinition", read(APP / "StudyLife.App.csproj"))

    def test_both_info_plists_name_the_colour_and_the_image_and_no_storyboard(self):
        for platform in ("iOS", "MacCatalyst"):
            plist = read(APP / "Platforms" / platform / "Info.plist")
            self.assertRegex(
                plist,
                r"<key>UILaunchScreen</key>\s*<dict>\s*<key>UIColorName</key>\s*<string>LaunchBackground</string>"
                r"\s*<key>UIImageName</key>\s*<string>LaunchLogo</string>",
                platform,
            )
            self.assertNotIn("UILaunchStoryboardName", plist, platform)

    def test_the_release_check_asserts_the_names_and_the_dark_appearance(self):
        script = read(ROOT / "scripts" / "apple" / "release-ios.sh")
        self.assertIn("UILaunchScreen.UIColorName", script)
        self.assertIn("UILaunchScreen.UIImageName", script)
        self.assertIn("UILaunchStoryboardName", script)
        self.assertIn('"dark" in str(e.get("Appearance"', script)

    def test_the_maui_splash_is_not_generated_on_apple_platforms(self):
        csproj = read(APP / "StudyLife.App.csproj")
        splash = re.search(r"<MauiSplashScreen [^>]*/>", csproj).group(0)
        self.assertIn("!= 'ios'", splash)
        self.assertIn("!= 'maccatalyst'", splash)
        self.assertNotIn("EnableBlankMauiSplashScreen>true", csproj)


class AndroidSplashTests(unittest.TestCase):
    def test_the_background_has_a_light_and_a_night_value_with_the_shell_colours(self):
        dark, light = shell_colours()
        self.assertEqual(light, android_colour("values"))
        self.assertEqual(dark, android_colour("values-night"))

    def test_the_mark_has_a_day_and_a_night_image(self):
        for folder in ("drawable-xxhdpi", "drawable-night-xxhdpi"):
            self.assertTrue((ANDROID_RES / folder / "studylife_splash_mark.png").is_file(), folder)

    def test_the_splash_theme_uses_them_and_the_activity_uses_the_theme(self):
        root = ET.parse(ANDROID_RES / "values" / "styles.xml").getroot()
        style = next(s for s in root if s.get("name") == "StudyLife.SplashTheme")
        self.assertEqual("Maui.SplashTheme", style.get("parent"))
        items = {i.get("name"): i.text.strip() for i in style}
        self.assertEqual("@drawable/studylife_splash", items["android:windowBackground"])
        self.assertEqual("@color/studylife_splash_background", items["android:windowSplashScreenBackground"])
        self.assertEqual("@drawable/studylife_splash_mark", items["android:windowSplashScreenAnimatedIcon"])
        self.assertIn('Theme = "@style/StudyLife.SplashTheme"', read(APP / "Platforms" / "Android" / "MainActivity.cs"))

    def test_the_window_background_drawable_layers_the_colour_and_the_mark(self):
        root = ET.parse(ANDROID_RES / "drawable" / "studylife_splash.xml").getroot()
        self.assertEqual("layer-list", root.tag)
        self.assertEqual("@color/studylife_splash_background", root[0].get(ANDROID_NS + "drawable"))
        self.assertEqual("@drawable/studylife_splash_mark", root[1][0].get(ANDROID_NS + "src"))


class BootPlaceholderTests(unittest.TestCase):
    INDEX = read(APP / "wwwroot" / "index.html")
    SCRIPT = read(APP / "wwwroot" / "js" / "boot-theme.js")
    CSS = read(APP / "wwwroot" / "css" / "native-shell.css")

    def test_the_script_is_a_synchronous_file_in_head_before_the_stylesheets_and_the_body(self):
        tag = '<script src="js/boot-theme.js"></script>'
        self.assertIn(tag, self.INDEX)
        position = self.INDEX.index(tag)
        self.assertLess(position, self.INDEX.index('<link rel="stylesheet"'))
        self.assertLess(position, self.INDEX.index("</head>"))
        self.assertLess(position, self.INDEX.index("<body"))
        self.assertNotRegex(self.INDEX, r"<script(?![^>]*\bsrc=)")

    def test_the_script_reads_the_clients_settings_mirror_and_sets_the_clients_attribute(self):
        self.assertIn("'studylife-current-user-id'", self.SCRIPT)
        self.assertIn("'studylife-cache-settings-v2:'", self.SCRIPT)
        self.assertIn("setAttribute('data-theme', theme)", self.SCRIPT)
        self.assertIn("theme === 'dark' || theme === 'light'", self.SCRIPT)
        self.assertRegex(self.SCRIPT, re.compile(r"try \{.*\} catch \(e\)", re.S))

    def test_the_stylesheet_has_the_light_and_the_dark_rules_keyed_on_the_attribute(self):
        dark, light = shell_colours()
        self.assertRegex(self.CSS, rf"\.native-boot \{{[^}}]*background: {light};")
        self.assertRegex(
            self.CSS,
            rf'prefers-color-scheme: dark\) \{{\s*:root:not\(\[data-theme="light"\]\) \.native-boot \{{ background: {dark};',
        )
        self.assertIn(f':root[data-theme="dark"] .native-boot {{ background: {dark};', self.CSS)


if __name__ == "__main__":
    unittest.main()

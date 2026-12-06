"""Tests for the accessibility of the Android widget, the Android font size and the iOS share extension -
run with `python3 -m unittest discover -s scripts/apple`.

* the home screen widget (layout/widget_study_today.xml, StudyTodayWidgetProvider.cs) is one tap target with a
  composed, localised content description; its texts are hidden from TalkBack, none is limited to one line, and
  every colour comes from values/colors.xml,
* the muted widget text reaches 4.5:1 on the card (WCAG 1.4.3), matching the iOS widgets' #8f8c86,
* the WebView's text zoom is pinned at 100 and the system font size is reported to the page (WebViewTextScale,
  AndroidTextScale in StudyLife.App.Core), and the activity handles a font scale change itself instead of
  restarting Blazor,
* the share extension tells the user when the inbox is full instead of silently dropping the text.

No Android SDK or Xcode is needed.
"""

import re
import unittest
import xml.etree.ElementTree as ET

import test_localization as loc

ROOT = loc.ROOT
APP = ROOT / "src" / "StudyLife.App"
ANDROID = APP / "Platforms" / "Android"
RES = ANDROID / "Resources"
LAYOUT = RES / "layout" / "widget_study_today.xml"
COLORS = RES / "values" / "colors.xml"
BACKGROUND = RES / "drawable" / "widget_background.xml"
PROVIDER = ANDROID / "StudyTodayWidgetProvider.cs"
MAIN_ACTIVITY = ANDROID / "MainActivity.cs"
MAUI_PROGRAM = APP / "MauiProgram.cs"
SHARE = loc.NATIVE / "ios-share" / "ShareViewController.swift"

NS = "{http://schemas.android.com/apk/res/android}"
HEX = re.compile(r"#[0-9a-fA-F]{3,8}\b")


def luminance(hex_colour: str) -> float:
    value = hex_colour.lstrip("#")
    channels = [int(value[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    linear = [c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4 for c in channels]
    return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2]


def contrast(foreground: str, background: str) -> float:
    a, b = sorted((luminance(foreground), luminance(background)), reverse=True)
    return (a + 0.05) / (b + 0.05)


def colours() -> dict[str, str]:
    return {c.get("name"): c.text.strip() for c in ET.parse(COLORS).getroot().iter("color")}


def widget_views() -> dict[str, ET.Element]:
    root = ET.parse(LAYOUT).getroot()
    return {v.get(NS + "id").split("/")[-1]: v for v in root.iter() if v.get(NS + "id")} | {"__root__": root}


class WidgetLayoutTests(unittest.TestCase):
    def test_the_card_is_the_one_accessible_element_and_the_texts_are_hidden(self):
        views = widget_views()
        self.assertEqual("@+id/widget_root", views["__root__"].get(NS + "id"))
        self.assertEqual("yes", views["__root__"].get(NS + "importantForAccessibility"))
        for name in ("widget_header", "widget_chrono", "widget_value", "widget_subtitle", "widget_footer"):
            with self.subTest(view=name):
                self.assertEqual("no", views[name].get(NS + "importantForAccessibility"))

    def test_no_text_is_limited_to_one_line(self):
        # maxLines=1 cut the 30 sp value off at a large system font; the texts wrap instead.
        for name, view in widget_views().items():
            with self.subTest(view=name):
                self.assertIsNone(view.get(NS + "maxLines"))
                self.assertIsNone(view.get(NS + "singleLine"))
                self.assertNotEqual("end", view.get(NS + "ellipsize"))

    def test_the_text_sizes_are_in_sp_so_they_follow_the_font_size(self):
        for name, view in widget_views().items():
            size = view.get(NS + "textSize")
            if size:
                with self.subTest(view=name):
                    self.assertTrue(size.endswith("sp"), size)

    def test_the_layout_and_the_card_use_colour_tokens_only(self):
        for source in (LAYOUT, BACKGROUND):
            text = source.read_text(encoding="utf-8")
            code = re.sub(r"<!--.*?-->", "", text, flags=re.S)  # a comment may name a colour
            with self.subTest(source=source.name):
                self.assertEqual([], HEX.findall(code))
        for name, view in widget_views().items():
            colour = view.get(NS + "textColor")
            if colour:
                with self.subTest(view=name):
                    self.assertRegex(colour, r"^@color/widget_")

    def test_every_colour_the_layout_names_is_defined(self):
        defined = set(colours())
        used = set(re.findall(r"@color/(\w+)", LAYOUT.read_text(encoding="utf-8") + BACKGROUND.read_text(encoding="utf-8")))
        self.assertTrue(used)
        self.assertLessEqual(used, defined)


class WidgetContrastTests(unittest.TestCase):
    def test_every_widget_text_colour_reaches_4_5_to_1_on_the_card(self):
        palette = colours()
        card = palette["widget_background"]
        for name in ("widget_text_muted", "widget_text_accent", "widget_text_primary"):
            with self.subTest(colour=name):
                self.assertGreaterEqual(contrast(palette[name], card), 4.5)

    def test_the_muted_text_is_the_ios_muted_colour(self):
        self.assertEqual("#8f8c86", colours()["widget_text_muted"].lower())

    def test_the_old_muted_colour_was_below_the_bar(self):
        # Documents why the token changed: #6b6965 on the card is about 3.5:1.
        self.assertLess(contrast("#6b6965", colours()["widget_background"]), 4.5)

    def test_the_card_is_the_apps_background(self):
        self.assertEqual("#0e0e0f", colours()["widget_background"].lower())


class NoGlyphsInStringsTests(unittest.TestCase):
    """A symbol inside a translated string is read aloud by name; it belongs in a view TalkBack ignores."""

    GLYPHS = re.compile("[\u2726\u2615\u25b6\u2192\u2713\U0001F525\U0001F44D]")

    def test_no_android_string_resource_carries_a_glyph(self):
        files = sorted(RES.glob("values*/*.xml"))
        self.assertGreater(len(files), 26)
        for source in files:
            with self.subTest(source=f"{source.parent.name}/{source.name}"):
                text = re.sub(r"<!--.*?-->", "", source.read_text(encoding="utf-8"), flags=re.S)
                self.assertEqual([], self.GLYPHS.findall(text))

    def test_the_product_name_header_of_the_empty_widget_has_no_glyph(self):
        self.assertIn('SetTextViewText(Resource.Id.widget_header, "StudyAtrium")', PROVIDER.read_text(encoding="utf-8"))


class WidgetProviderTests(unittest.TestCase):
    def setUp(self):
        self.source = PROVIDER.read_text(encoding="utf-8")

    def test_only_the_card_has_a_click_target(self):
        clicks = re.findall(r"SetOnClickPendingIntent\(\s*Resource\.Id\.(\w+)", self.source)
        self.assertEqual(["widget_root"], clicks)

    def test_every_state_sets_the_content_description_from_the_localised_texts(self):
        descriptions = re.findall(r"SetContentDescription\(\s*Resource\.Id\.widget_root,\s*(WidgetDescription\.Compose\()", self.source)
        # The empty state (no snapshot yet) and the snapshot states (one assignment after the branches).
        self.assertEqual(2, len(descriptions))
        self.assertNotRegex(self.source, r'SetContentDescription\([^;]*"[A-Za-z ]{4,}"\s*\)')

    def test_the_glyphs_are_not_part_of_the_description(self):
        # The description goes through WidgetDescription (App.Core), which drops the glyphs; the provider
        # itself never hands a glyph text to the content description directly.
        self.assertNotRegex(self.source, r"SetContentDescription\([^;]*[\u2726\u25b6\u2615\U0001F525]")
        core = (ROOT / "src" / "StudyLife.App.Core" / "WidgetDescription.cs").read_text(encoding="utf-8")
        self.assertIn("UnicodeCategory.OtherSymbol", core)


class TextZoomTests(unittest.TestCase):
    ADAPTER = ANDROID / "WebViewTextScale.cs"

    def test_the_activity_handles_a_font_scale_change_itself_and_reports_the_scale(self):
        text = MAIN_ACTIVITY.read_text(encoding="utf-8")
        self.assertIn("ConfigChanges.FontScale", text)
        self.assertRegex(text, r"override void OnConfigurationChanged\([^)]*\)")
        self.assertIn("WebViewTextScale.Apply(WebViewTextScale.For(newConfig))", text)

    def test_the_webview_text_zoom_is_pinned_at_100_so_the_page_scales_itself(self):
        adapter = self.ADAPTER.read_text(encoding="utf-8")
        self.assertIn("Settings.TextZoom = AndroidTextScale.WebViewTextZoomPercent", adapter)
        core = (ROOT / "src" / "StudyLife.App.Core" / "AndroidTextScale.cs").read_text(encoding="utf-8")
        self.assertIn("public const int WebViewTextZoomPercent = 100;", core)
        program = MAUI_PROGRAM.read_text(encoding="utf-8")
        self.assertIn("WebViewTextScale.Install(handler.PlatformView);", program)
        # the old mechanism (text zoom from the font scale) must not come back: it grew text but not layout
        for path in APP.rglob("*.cs"):
            self.assertNotIn("ApplyTextZoom", path.read_text(encoding="utf-8"), path.name)

    def test_the_scale_is_measured_as_scaled_body_text_and_reported_through_the_core_script(self):
        adapter = self.ADAPTER.read_text(encoding="utf-8")
        self.assertIn("TypedValue.ApplyDimension(ComplexUnitType.Sp", adapter)
        self.assertIn("AndroidTextScale.FromSizes(scaled, unscaled)", adapter)
        self.assertIn("DynamicTypeScale.ScriptFor(factor)", adapter)
        root = (APP / "Components" / "AppRoot.razor").read_text(encoding="utf-8")
        self.assertRegex(root, r"#if IOS \|\| ANDROID\s+try \{ await JS\.InvokeVoidAsync\(\"setSystemTextScale\", WebViewTextScale\.Current\)")

    def test_the_mapping_itself_lives_in_the_core_library(self):
        core = (ROOT / "src" / "StudyLife.App.Core" / "AndroidTextScale.cs").read_text(encoding="utf-8")
        self.assertIn("public static double FromSizes(double scaledPixels, double unscaledPixels)", core)
        self.assertNotRegex(core, r"(?m)^using (Android|Microsoft\.Maui)")  # a pure function, no platform code


class ShareInboxFullTests(unittest.TestCase):
    def setUp(self):
        self.source = SHARE.read_text(encoding="utf-8")

    def confirm_body(self) -> str:
        start = self.source.index("private func confirm(")
        return self.source[start:self.source.index("private func showInboxFull", start)]

    def test_a_full_inbox_shows_an_error_before_the_confirmation(self):
        body = self.confirm_body()
        self.assertIn("guard hasRoomInInbox() else {", body)
        self.assertLess(body.index("showInboxFull()"), body.index("UIAlertController("))

    def test_a_failed_save_is_not_reported_as_success(self):
        body = self.confirm_body()
        self.assertIn("if self.appendToInbox(text) {", body)
        self.assertRegex(body, r"\} else \{\s*self\.showInboxFull\(\)")

    def test_the_inbox_capacity_is_still_the_cores_limit(self):
        self.assertIn("private let maxPendingEntries = 20", self.source)
        core = (ROOT / "src" / "StudyLife.App.Core" / "IntakeLimits.cs").read_text(encoding="utf-8")
        self.assertIn("MaxPendingSharedTexts = 20", core)

    def test_the_error_alert_closes_the_extension_and_uses_catalog_texts(self):
        start = self.source.index("private func showInboxFull")
        body = self.source[start:self.source.index("private func finish", start)]
        for key in ("Inbox full", "OK"):
            self.assertIn(f'String(localized: "{key}")', body)
        self.assertIn("String(localized: \"StudyAtrium has not picked up", body)
        self.assertIn("self?.finish()", body)


if __name__ == "__main__":
    unittest.main()

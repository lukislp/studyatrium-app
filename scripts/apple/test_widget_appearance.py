"""The home screen widgets follow the system appearance (light and dark) - run with
`python3 -m unittest discover -s scripts/apple`.

`native/shared/AccessiblePresentation.swift` defines every colour of the native palette once, as a named
light/dark pair (`StudyColorPair`), and `studyPalette()` resolves the pair for the appearance of the place it is
called. These checks read those pairs and keep what a compiler would not:

* every text/background pair of the widgets reaches WCAG 2.2 AA in BOTH appearances, for the standard palette and
  the Increase Contrast one: 4.5:1 for text (the small captions as much as the large numerals, which are held to
  the text rule as well), 3:1 for the non-text parts that carry meaning (the course progress bar),
* the light values are the app's light theme and the dark values its dark theme (the page background is
  StudyLife.App.Core.ShellColors, as for the launch screen),
* the home screen widgets resolve the palette from the appearance, while the Live Activity card, the Dynamic
  Island and StandBy, whose background is not the widget's, keep the dark palette,
* the tinted / clear / vibrant modes keep their one recoloured palette (no regression of the rendering modes).

No Xcode is needed; `swift test --package-path native/shared` checks the resolution itself.
"""

import re
import unittest

import test_accessible_presentation as ap
import test_launch_appearance as launch

WIDGET_DIR = ap.WIDGET_DIR
TODAY = WIDGET_DIR / "StudyTodayWidget.swift"
LIVE_ACTIVITY = ap.WIDGETS_VIEW

TEXT = 4.5  # WCAG 2.2 SC 1.4.3, normal text
NON_TEXT = 3.0  # WCAG 2.2 SC 1.4.11, graphical objects and UI components

# (foreground, background, minimum, where it is drawn) for the standard palette ...
STANDARD_PAIRS = [
    ("foreground", "background", TEXT, "values and course names"),
    ("muted", "background", TEXT, "labels (Today, studied, this week), hours, placeholder"),
    ("accent", "background", TEXT, "the numerals, the course progress header numbers"),
    ("accent", "accentTint", TEXT, "the Start focus button text on its fill"),
    ("accent", "background", NON_TEXT, "the course progress bar"),
]
# ... and for Increase Contrast, where the same places take the stronger values.
INCREASED_PAIRS = [
    ("foregroundIncreased", "background", TEXT, "values and course names"),
    ("mutedIncreased", "background", TEXT, "labels, hours, placeholder"),
    ("accentLifted", "background", TEXT, "the numerals"),
    ("accentLifted", "accentTint", TEXT, "the Start focus button text on its fill"),
    ("accentLifted", "background", NON_TEXT, "the course progress bar"),
]


def ratio_table() -> list[tuple[str, str, str, float]]:
    """(appearance, foreground, background, ratio) of every checked pair: the table of the pull request."""
    pairs = ap.color_pairs()
    rows = []
    for appearance in ap.APPEARANCES:
        for fg, bg, _, _ in STANDARD_PAIRS + INCREASED_PAIRS:
            rows.append((appearance, fg, bg, ap.contrast(pairs[fg][appearance], pairs[bg][appearance])))
    return rows


class ColourPairTests(unittest.TestCase):
    def test_every_palette_colour_is_a_light_dark_pair(self):
        text = ap.code(ap.SHARED)
        enum = text[text.index("enum StudyColorValue"):text.index("extension Color")]
        self.assertNotRegex(enum, r": UInt32 = 0x", "a colour with only one appearance")
        self.assertEqual(
            {"background", "foreground", "accent", "muted", "accentTint", "mutedIncreased",
             "foregroundIncreased", "accentLifted"},
            set(ap.color_pairs()),
        )

    def test_light_and_dark_differ(self):
        for name, pair in ap.color_pairs().items():
            with self.subTest(colour=name):
                self.assertNotEqual(pair["light"], pair["dark"])

    def test_the_background_is_the_apps_page_background(self):
        dark, light = launch.shell_colours()
        background = ap.color_pairs()["background"]
        self.assertEqual(light, "#%06x" % background["light"])
        self.assertEqual(dark, "#%06x" % background["dark"])

    def test_the_light_text_tones_are_the_apps_light_theme(self):
        # The client's light --text and --text2 (css/base.css), which the boot placeholder repeats.
        shell = launch.read(launch.APP / "wwwroot" / "css" / "native-shell.css")
        pairs = ap.color_pairs()
        light_block = shell[shell.index(".native-boot {"):shell.index("@media")]
        self.assertIn("color: #%06x;" % pairs["foreground"]["light"], light_block)
        self.assertIn("color: #%06x;" % pairs["muted"]["light"], light_block)


class ContrastTests(unittest.TestCase):
    def check(self, pairs):
        values = ap.color_pairs()
        for appearance in ap.APPEARANCES:
            for fg, bg, minimum, where in pairs:
                ratio = ap.contrast(values[fg][appearance], values[bg][appearance])
                with self.subTest(appearance=appearance, fg=fg, bg=bg, where=where):
                    self.assertGreaterEqual(ratio, minimum, f"{fg} on {bg} in {appearance}: {ratio:.2f}:1")

    def test_the_standard_palette_reaches_aa_in_both_appearances(self):
        self.check(STANDARD_PAIRS)

    def test_increase_contrast_reaches_aa_in_both_appearances(self):
        self.check(INCREASED_PAIRS)

    def test_increase_contrast_is_stronger_than_the_standard_palette(self):
        values = ap.color_pairs()
        for appearance in ap.APPEARANCES:
            for standard, increased in (("muted", "mutedIncreased"), ("foreground", "foregroundIncreased"),
                                        ("accent", "accentLifted")):
                with self.subTest(appearance=appearance, colour=standard):
                    background = values["background"][appearance]
                    self.assertGreater(ap.contrast(values[increased][appearance], background),
                                       ap.contrast(values[standard][appearance], background))

    def test_the_contrast_helper_knows_the_reference_values(self):
        self.assertAlmostEqual(21.0, ap.contrast(0x000000, 0xFFFFFF), places=2)
        self.assertAlmostEqual(1.0, ap.contrast(0x777777, 0x777777), places=2)
        self.assertEqual(len(ap.APPEARANCES) * len(STANDARD_PAIRS + INCREASED_PAIRS), len(ratio_table()))


class ResolutionTests(unittest.TestCase):
    def test_the_palette_is_resolved_from_the_appearance(self):
        text = ap.code(ap.SHARED)
        modifier = text[text.index("private struct StudyPaletteModifier"):text.index("struct PaletteScope")]
        self.assertIn("@Environment(\\.colorScheme)", modifier)
        self.assertIn("colorScheme: fixedScheme ?? colorScheme", modifier)
        self.assertIn("static func standard(_ scheme: ColorScheme)", text)
        self.assertIn("static func increasedContrast(_ scheme: ColorScheme)", text)

    def test_the_rendering_modes_keep_their_one_recoloured_palette(self):
        text = ap.code(ap.SHARED)
        self.assertIn("if renderingMode != .fullColor { return .recoloured }", text)
        self.assertIn("static let recoloured = StudyPalette(", text)

    def test_the_home_screen_widgets_follow_the_appearance(self):
        text = ap.code(TODAY)
        for widget in ("StudyTodayView(entry: entry)", "CourseProgressView(entry: entry)"):
            with self.subTest(widget=widget):
                self.assertRegex(text, re.escape(widget) + r"\s*\.studyPalette\(\)")
        # The card background is the palette's, so it turns light with the text.
        self.assertIn(".widgetBackground(isAccessory ? Color.clear : palette.background)", text)
        self.assertIn(".widgetBackground(palette.background)", text)

    def test_the_live_activity_and_the_dynamic_island_stay_dark(self):
        text = ap.code(LIVE_ACTIVITY)
        self.assertEqual(2, text.count(".studyPalette(fixed: .dark)"))
        self.assertNotIn(".studyPalette()", text)
        self.assertEqual(2, text.count(".activityBackgroundTint(StudyPalette.standard(.dark).background)"))
        scope = ap.code(ap.SHARED)
        scope = scope[scope.index("struct PaletteScope"):scope.index("extension View {", scope.index("struct PaletteScope"))]
        self.assertIn("colorScheme: .dark", scope)

    def test_standby_draws_with_the_dark_palette(self):
        text = ap.code(TODAY)
        self.assertRegex(text, r"StandByTodayView\(snapshot: snapshot\)\s*\.studyPalette\(fixed: \.dark\)")

    def test_the_button_fill_is_a_palette_colour_not_an_opacity(self):
        text = ap.code(TODAY)
        self.assertIn(".background(palette.accentTint, in: Capsule())", text)
        self.assertNotRegex(text, r"palette\.accent\.opacity\(")


if __name__ == "__main__":
    unittest.main()

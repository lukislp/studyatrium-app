"""Tests of the accessibility presentation of the Live Activity, the widgets, the watch app and the
complications - run with `python3 -m unittest discover -s scripts/apple`.

`native/shared/AccessiblePresentation.swift` is the one place for how these surfaces present themselves to
assistive technology. Swift cannot be compiled here (test-ios and test-swift in ci-cd.yml do that), so these
checks pin what has to stay true of the sources:

* the shared file is compiled into the widget, watch and complication targets (and into no other),
* the palette keeps its contrast (muted text 4.5:1, Increase Contrast 7:1) and knows the tinted/clear modes,
* no view carries a fixed font size, a colour value or a glyph inside a localised string, and every glyph
  that is left in a view is hidden from VoiceOver,
* the icon-only controls (pause/resume, reset, the watch list, the emoji rating) are labelled and 44 pt,
* progress indicators have a name, durations are spoken in words, the watch announces a phase change.

No Xcode is needed.
"""

import json
import re
import unittest

import test_localization as loc

NATIVE = loc.NATIVE
SHARED = NATIVE / "shared" / "AccessiblePresentation.swift"
PACKAGE = NATIVE / "shared" / "Package.swift"
PROJECT_YML = NATIVE / "ios-signing" / "project.yml"
SOURCE_LINE = "- path: ../shared/AccessiblePresentation.swift"

WIDGET_DIR = NATIVE / "ios-liveactivity" / "Widget"
WATCH_DIR = NATIVE / "watchos-app"
# Every view source of the three surfaces. The shared file is not among them: it is the one place that may
# build fonts, colours and glyphs.
VIEW_SOURCES = sorted(WIDGET_DIR.glob("*.swift")) + sorted(WATCH_DIR.glob("*.swift")) + sorted(
    (WATCH_DIR / "Widgets").glob("*.swift")
)
CATALOGS = [
    WIDGET_DIR / "Localizable.xcstrings",
    WATCH_DIR / "Localizable.xcstrings",
    WATCH_DIR / "Widgets" / "Localizable.xcstrings",
]
WIDGETS_VIEW = WIDGET_DIR / "StudyLifeWidgets.swift"
WATCH_CONTENT = WATCH_DIR / "ContentView.swift"
WATCH_APP = WATCH_DIR / "StudyLifeWatchApp.swift"
WATCH_RATING = WATCH_DIR / "RatingPromptView.swift"


def code(path) -> str:
    """The file without // comments, so a rule is not satisfied (or broken) by a comment."""
    return "\n".join(line.split("//")[0] for line in path.read_text(encoding="utf-8").splitlines())


def is_glyph(char: str) -> bool:
    """Arrows, shapes, dingbats, symbols and emoji: what VoiceOver reads as "four-pointed star" (the em dash,
    the middle dot and the ellipsis are punctuation, not glyphs)."""
    point = ord(char)
    return (
        0x2190 <= point <= 0x21FF
        or 0x2300 <= point <= 0x23FF
        or 0x25A0 <= point <= 0x27BF
        or 0x2B00 <= point <= 0x2BFF
        or point >= 0x1F000
        or point in (0xFE0F, 0x200D)
    )


def has_glyph(text: str) -> bool:
    return any(is_glyph(char) for char in text)


def target_block(name: str) -> str:
    project = PROJECT_YML.read_text(encoding="utf-8")
    return re.search(r"^  " + name + r":\n(.*?)(?=^  \w+:\n|\Z)", project, re.S | re.M).group(1)


APPEARANCES = ("light", "dark")


def color_pairs() -> dict[str, dict[str, int]]:
    """Every named colour of the palette: {"background": {"light": 0xF4F2EE, "dark": 0x0E0E0F}, ...}."""
    text = SHARED.read_text(encoding="utf-8")
    pattern = r"static let (\w+) = StudyColorPair\(light: 0x([0-9A-Fa-f]{6}), dark: 0x([0-9A-Fa-f]{6})\)"
    return {name: {"light": int(light, 16), "dark": int(dark, 16)} for name, light, dark in re.findall(pattern, text)}


def color_values(appearance: str = "dark") -> dict[str, int]:
    """The palette's colours in one appearance."""
    return {name: pair[appearance] for name, pair in color_pairs().items()}


def luminance(rgb: int) -> float:
    def channel(shift: int) -> float:
        value = ((rgb >> shift) & 0xFF) / 255
        return value / 12.92 if value <= 0.03928 else ((value + 0.055) / 1.055) ** 2.4

    return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)


def contrast(a: int, b: int) -> float:
    high, low = max(luminance(a), luminance(b)), min(luminance(a), luminance(b))
    return (high + 0.05) / (low + 0.05)


class SharedFileTests(unittest.TestCase):
    def test_the_shared_file_is_compiled_into_the_widget_watch_and_complication_targets(self):
        for target in ("StudyLifeWidgetsShell", "StudyLifeWatchShell", "StudyLifeWatchWidgetsShell"):
            with self.subTest(target=target):
                self.assertIn(SOURCE_LINE, target_block(target))

    def test_no_other_target_compiles_it(self):
        for target in ("StudyLifeIntentsShell", "StudyLifeShareShell", "StudyLifePushShell"):
            with self.subTest(target=target):
                self.assertNotIn("AccessiblePresentation.swift", target_block(target))

    def test_the_swift_package_builds_the_file_for_swift_test(self):
        text = PACKAGE.read_text(encoding="utf-8")
        self.assertIn('name: "AccessiblePresentation"', text)
        self.assertIn('sources: ["AccessiblePresentation.swift"]', text)
        self.assertIn('.testTarget(name: "AccessiblePresentationTests"', text)
        tests = NATIVE / "shared" / "Tests" / "AccessiblePresentationTests"
        self.assertTrue(any("SpokenDuration" in f.read_text(encoding="utf-8") for f in tests.glob("*.swift")))

    def test_the_helpers_of_the_audit_are_all_there(self):
        text = code(SHARED)
        for helper in (
            "struct StudyPalette", "func decorativeGlyph()", "struct GlyphLabel", "func labeledIconButton(",
            "func minimumTapTarget()", "func scaledFont(", "func statRowAccessibility(", "func labeledProgress(",
            "enum SpokenDuration", "enum ShownDuration", "DateComponentsFormatter", "style: .full", "style: .abbreviated",
            "func postAccessibilityAnnouncement(", "AccessibilityNotification.Announcement", "@ScaledMetric",
        ):
            with self.subTest(helper=helper):
                self.assertIn(helper, text)

    def test_the_shared_file_has_no_german_text_and_no_bom(self):
        raw = SHARED.read_bytes()
        self.assertLess(raw[0], 0x80, "the first byte must be ASCII (no BOM)")
        self.assertIsNone(loc.GERMAN.search(code(SHARED)))


class PaletteTests(unittest.TestCase):
    def test_muted_text_has_at_least_4_5_to_1_on_the_background(self):
        for appearance in APPEARANCES:
            values = color_values(appearance)
            with self.subTest(appearance=appearance):
                self.assertGreaterEqual(contrast(values["muted"], values["background"]), 4.5)
        # What it replaced was 3.5:1.
        self.assertGreaterEqual(color_values("dark")["muted"], 0x8F8C86)

    def test_increase_contrast_is_at_least_7_to_1(self):
        for appearance in APPEARANCES:
            values = color_values(appearance)
            with self.subTest(appearance=appearance):
                self.assertGreaterEqual(contrast(values["mutedIncreased"], values["background"]), 7)
                self.assertGreaterEqual(contrast(values["foregroundIncreased"], values["background"]), 7)

    def test_the_accent_is_readable_as_text_in_every_variant(self):
        for appearance in APPEARANCES:
            values = color_values(appearance)
            for name in ("accent", "accentLifted"):
                with self.subTest(appearance=appearance, color=name):
                    self.assertGreaterEqual(contrast(values[name], values["background"]), 4.5)

    def test_the_palette_answers_to_increase_contrast_and_the_rendering_modes(self):
        text = code(SHARED)
        self.assertIn("colorSchemeContrast", text)
        self.assertIn("== .increased", text)
        self.assertIn("widgetRenderingMode", text)
        self.assertIn("widgetAccentable()", text)

    def test_the_old_muted_grey_is_gone(self):
        for source in VIEW_SOURCES + [SHARED]:
            with self.subTest(source=source.name):
                self.assertNotIn("107 / 255", code(source))
                self.assertNotIn("6B6965", code(source).upper())

    def test_the_views_carry_no_colour_values_of_their_own(self):
        for source in VIEW_SOURCES:
            with self.subTest(source=source.name):
                self.assertNotRegex(code(source), r"Color\(\s*(red|hex|white|rgb)")
                self.assertNotRegex(code(source), r"0x[0-9A-Fa-f]{6}\b")
        self.assertEqual(1, code(SHARED).count("static func standard(_ scheme: ColorScheme) -> StudyPalette"))

    def test_the_views_do_not_each_keep_a_copy_of_the_course_colour_parser(self):
        for source in VIEW_SOURCES:
            with self.subTest(source=source.name):
                self.assertNotIn("scanHexInt64", code(source))
        self.assertIn("scanHexInt64", code(SHARED))

    def test_every_surface_resolves_the_palette(self):
        sources = {
            "widgets": (WIDGET_DIR / "StudyTodayWidget.swift", ".studyPalette()"),
            "live activity": (WIDGETS_VIEW, ".studyPalette(fixed: .dark)"),
            "watch": (WATCH_APP, ".studyPalette()"),
        }
        for name, (path, call) in sources.items():
            with self.subTest(surface=name):
                self.assertIn(call, code(path))


class ScaledTypeTests(unittest.TestCase):
    def test_no_view_sets_a_fixed_font_size(self):
        for source in VIEW_SOURCES:
            for number, line in enumerate(code(source).splitlines(), 1):
                with self.subTest(source=source.name, line=number):
                    self.assertNotIn(".font(.system(size:", line, line.strip())
                    self.assertNotRegex(line, r"Font\.system\(size:|\.system\(size:")

    def test_the_scaled_helper_grows_with_dynamic_type_and_never_clips(self):
        text = code(SHARED)
        self.assertIn("@ScaledMetric private var size", text)
        self.assertIn(".minimumScaleFactor(minimumScale)", text)
        self.assertIn(".lineLimit(1)", text)

    def test_the_big_numerals_use_the_scaled_helper(self):
        for source in (WIDGETS_VIEW, WIDGET_DIR / "StudyTodayWidget.swift", WATCH_CONTENT):
            with self.subTest(source=source.name):
                self.assertIn(".scaledFont(", code(source))


class GlyphTests(unittest.TestCase):
    def test_no_glyph_or_emoji_is_in_a_localised_string(self):
        for catalog in CATALOGS:
            strings = json.loads(catalog.read_text(encoding="utf-8"))["strings"]
            for key, entry in strings.items():
                with self.subTest(catalog=catalog.parent.name, key=key):
                    self.assertFalse(has_glyph(key), f"glyph in the key {key!r}")
                    for language, localization in entry.get("localizations", {}).items():
                        for value in loc.variant_values(localization):
                            self.assertFalse(has_glyph(value), f"glyph in {language}: {value!r}")

    def test_the_detector_knows_what_it_is_looking_for(self):
        for glyph in ("✦", "☕", "▶", "→", "✓", "🔥", "👍"):
            self.assertTrue(has_glyph(glyph), glyph)
        for punctuation in ("Phase over — open app", "%@ · until %@", "Wait…", "Pause"):
            self.assertFalse(has_glyph(punctuation), punctuation)

    def test_every_glyph_left_in_a_view_is_hidden_from_voiceover(self):
        for source in VIEW_SOURCES:
            for number, line in enumerate(code(source).splitlines(), 1):
                if has_glyph(line):
                    with self.subTest(source=source.name, line=number):
                        self.assertTrue(
                            "GlyphLabel(" in line or ".decorativeGlyph()" in line,
                            f"a glyph that VoiceOver would read: {line.strip()}",
                        )

    def test_glyphs_are_never_part_of_a_text_that_is_localised(self):
        for source in VIEW_SOURCES:
            for match in re.finditer(r'(?:String\(localized: |\bText\()' + loc.SWIFT_LITERAL, code(source)):
                with self.subTest(source=source.name, text=match.group(1)):
                    self.assertFalse(has_glyph(match.group(1)))

    def test_the_glyph_label_hides_its_glyph_and_decorative_symbols_are_hidden_too(self):
        text = code(SHARED)
        label = text[text.index("struct GlyphLabel"):text.index("enum AccessibleMetrics")]
        self.assertEqual(2, label.count(".decorativeGlyph()"))
        self.assertIn("Text(verbatim: glyph)", label)
        # The SF Symbols that stand in for a glyph in a row are hidden as well.
        for source in (WIDGET_DIR / "StudyTodayWidget.swift", WATCH_CONTENT):
            with self.subTest(source=source.name):
                self.assertRegex(code(source), r'Image\(systemName: "flame\.fill"\)[^}]*?\.decorativeGlyph\(\)')


class IconButtonTests(unittest.TestCase):
    def test_a_target_is_at_least_44_points(self):
        text = code(SHARED)
        self.assertIn("static let minimumTarget: CGFloat = 44", text)
        self.assertIn("minWidth: AccessibleMetrics.minimumTarget, minHeight: AccessibleMetrics.minimumTarget", text)
        self.assertIn("labelStyle(.iconOnly)", text)

    def test_the_play_pause_buttons_use_the_labelled_style(self):
        text = code(WIDGETS_VIEW)
        buttons = re.findall(r"Button\(intent: StudyLifeTimerToggleIntent\(\)\) \{(.*?)\n\s*\}\n\s*\.buttonStyle", text, re.S)
        self.assertEqual(2, len(buttons), "the lock screen card and the expanded island")
        for body in buttons:
            self.assertIn("Label(toggleTitle(", body)
            self.assertIn(".labeledIconButton(tint:", body)

    def test_the_toggle_is_spoken_as_pause_timer_or_resume_timer(self):
        text = code(WIDGETS_VIEW)
        function = text[text.index("private func toggleTitle("):]
        self.assertIn('String(localized: "Resume timer")', function)
        self.assertIn('String(localized: "Pause timer")', function)
        catalog = loc.load_catalog(loc.WIDGETS)
        for key in ("Pause timer", "Resume timer", "Reset focus timer"):
            self.assertIn(key, catalog)

    def test_reset_and_toggle_have_no_loose_symbol_without_a_name(self):
        text = code(WIDGETS_VIEW)
        for symbol in ("arrow.counterclockwise", "toggleSymbol("):
            for match in re.finditer(re.escape(symbol), text):
                with self.subTest(symbol=symbol, at=match.start()):
                    before = text[max(0, match.start() - 120):match.start()]
                    self.assertTrue("Label(" in before or before.endswith("private func "), before)

    def test_the_watch_list_icon_is_a_labelled_icon_button(self):
        text = code(WATCH_CONTENT)
        link = text[text.index("NavigationLink(destination: ModePickerView"):]
        link = link[:link.index("\n            }\n")]
        self.assertIn('Label(String(localized: "Mode"), systemImage: "list.bullet")', link)
        self.assertIn(".labeledIconButton(", link)
        self.assertNotIn(".frame(width: 36)", link)

    def test_the_emoji_rating_has_a_name_input_labels_and_a_44_point_target(self):
        text = code(WATCH_RATING)
        self.assertIn(".accessibilityLabel(name)", text)
        self.assertIn(".accessibilityInputLabels([name])", text)
        self.assertIn(".minimumTapTarget()", text)
        for key in ("Not good", "Okay", "Good"):
            self.assertIn(f'String(localized: "{key}")', text)


class RowAndProgressTests(unittest.TestCase):
    def test_every_surface_reads_its_rows_as_one_element(self):
        for source in (WIDGET_DIR / "StudyTodayWidget.swift", WATCH_CONTENT, WATCH_DIR / "StatsView.swift"):
            with self.subTest(source=source.name):
                self.assertIn(".statRowAccessibility(", code(source))
        self.assertIn("accessibilityElement(children: .combine)", code(SHARED))

    def test_every_progress_indicator_has_a_name(self):
        for source in (WIDGETS_VIEW, WIDGET_DIR / "StudyTodayWidget.swift", WATCH_DIR / "StatsView.swift"):
            text = code(source)
            for match in re.finditer(r"\bProgressView\(", text):
                with self.subTest(source=source.name, at=match.start()):
                    self.assertIn(".labeledProgress(", text[match.start():match.start() + 400])

    def test_the_week_ring_is_not_an_unlabelled_gauge(self):
        text = code(WATCH_CONTENT)
        gauge = text[text.index("Gauge(value: ring.fill)"):]
        gauge = gauge[:gauge.index(".padding(.trailing, 2)")]
        self.assertNotIn("EmptyView()", gauge)
        self.assertIn('Text("Week")', gauge)
        self.assertIn(".labeledProgress(", text[text.index("Gauge(value: ring.fill)"):])


class SpokenDurationTests(unittest.TestCase):
    def test_the_formatter_is_the_one_in_the_shared_file(self):
        text = code(SHARED)
        self.assertEqual(1, text.count("DateComponentsFormatter()"))
        self.assertIn("formatter.unitsStyle = style", text)
        self.assertIn("calendar.locale = locale", text)

    def test_durations_shown_as_clock_times_are_also_spoken_in_words(self):
        for source in (WIDGET_DIR / "StudyTodayWidget.swift", WATCH_CONTENT, WATCH_DIR / "StatsView.swift",
                       WATCH_DIR / "Widgets" / "StudyLifeWatchWidgets.swift"):
            with self.subTest(source=source.name):
                self.assertRegex(code(source), r"SpokenDuration\.string\(|\.spokenDuration\(|widgetSpokenDuration\(")
    def test_shown_durations_on_the_watch_use_the_system_units(self):
        sources = (WATCH_CONTENT, WATCH_DIR / "StatsView.swift", WATCH_DIR / "WatchSnapshot.swift",
                   WATCH_DIR / "Widgets" / "StudyLifeWatchWidgets.swift")
        for source in sources:
            with self.subTest(source=source.name):
                text = code(source)
                self.assertNotRegex(text, r'"[^"\n]*(%d:%02d|%\.1f ?h|\\\(minutes\) min)')
                self.assertNotIn("formatWatchMinutes", text)
        self.assertIn("ShownDuration.string(", code(WATCH_CONTENT))
        self.assertIn("ShownDuration.string(hours:", code(WATCH_DIR / "StatsView.swift"))


    def test_no_view_formats_a_duration_for_speech_by_hand(self):
        for source in VIEW_SOURCES:
            with self.subTest(source=source.name):
                text = code(source)
                for match in re.finditer(r"accessibility(?:Label|Value)\(([^\n]*)", text):
                    self.assertNotIn("String(format:", match.group(1))


class WatchAnnouncementTests(unittest.TestCase):
    def test_a_phase_change_is_announced_next_to_the_haptic(self):
        text = code(WATCH_APP)
        function = text[text.index("private static func playTransitionHaptic"):]
        function = function[:function.index("private static func postLocalNotification")]
        self.assertEqual(2, function.count("postAccessibilityAnnouncement("))
        self.assertLess(function.index("WKInterfaceDevice.current().play(current"), function.index("postAccessibilityAnnouncement("))
        self.assertIn('String(localized: "Timer stopped")', function)

    def test_the_announcement_waits_for_the_os_that_has_it(self):
        text = code(SHARED)
        self.assertIn("#available(iOS 17.0, watchOS 10.0, macOS 14.0, *)", text)


class NoAnimationTests(unittest.TestCase):
    def test_nothing_in_this_change_animates(self):
        for source in VIEW_SOURCES + [SHARED]:
            with self.subTest(source=source.name):
                self.assertNotRegex(code(source), r"withAnimation|\.animation\(|\.transition\(|symbolEffect|contentTransition")


if __name__ == "__main__":
    unittest.main()

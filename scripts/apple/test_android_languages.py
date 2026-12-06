"""Tests that the Android app shortcuts, the focus timer notification and the notification channels speak all 27
app languages - run with `python3 -m unittest discover -s scripts/apple`.

Everything the Android shell shows outside the WebView is an Android string resource in
`Platforms/Android/Resources/values*/strings.xml` (the home screen widget has its own `widget_strings.xml`, see
test_widget_languages.py):

* there is one `strings.xml` per app language, `values/` being English, and each has the same names as English,
  no empty text, the placeholders of its English text and its apostrophes escaped for aapt,
* the app shortcuts (`xml/shortcuts.xml`) take every label from those resources, and the labels fit a launcher,
* the C# code that shows the notification and creates the channels reads resources that exist and keeps no
  German or English text of its own,
* the words the notification shares with the Live Activity (focus, break, paused, round, the button names, the
  phase end and the minutes left) are the ones of the Live Activity catalog, so the lock screens of both platforms
  say the same.

No Android SDK is needed.
"""

import re
import unittest
import xml.etree.ElementTree as ET

import test_localization as loc
import test_widget_languages as wl

ANDROID_RES = wl.ANDROID_RES
SHORTCUTS = ANDROID_RES / "xml" / "shortcuts.xml"
SERVICES = loc.ROOT / "src" / "StudyLife.App" / "Services"
# The C# files that read string resources of strings.xml.
ANDROID = loc.ROOT / "src" / "StudyLife.App" / "Platforms" / "Android"
CODE = [ANDROID / "NotificationTimerCard.cs", ANDROID / "ExactAlarmPermission.cs", SERVICES / "NativeBridge.cs"]
# The languages whose native texts are translated (a declared language with pending texts shows English).
LANGUAGES = wl.native_text_languages()
ANDROID_NS = "{http://schemas.android.com/apk/res/android}"

# What a launcher shows of a shortcut: it truncates, so a label has to be short (Android recommends about 10
# characters for the short and 25 for the long one; the bounds here allow the languages with long words).
MAX_SHORT_LABEL = 16
MAX_LONG_LABEL = 40

# The names of the resources the app needs, by use.
SHORTCUT_NAMES = {
    f"shortcut_{shortcut}_{size}"
    for shortcut in ("focus", "note", "calendar", "stats", "weekplan")
    for size in ("short", "long")
}
TIMER_NAMES = {
    "timer_phase_focus", "timer_phase_break", "timer_phase_paused", "timer_round", "timer_remaining",
    "timer_channel_name", "timer_channel_description",
    "timer_action_pause", "timer_action_resume", "timer_action_reset", "timer_until", "timer_minutes",
}
CHANNEL_NAMES = {"notification_channel_description"}
# The one-time question for the "Alarms & reminders" permission (ExactAlarmPermission.cs).
EXACT_ALARM_NAMES = {"exact_alarm_title", "exact_alarm_message", "exact_alarm_open", "exact_alarm_not_now"}
ALL_NAMES = SHORTCUT_NAMES | TIMER_NAMES | CHANNEL_NAMES | EXACT_ALARM_NAMES

# What the code used to type into the notification and the channels.
OLD_LITERALS = ("Pausiert", "Fokus", "Runde", "noch ", "Sperrbildschirm", "Benachrichtigungen")


def folders() -> dict[str, str]:
    return {"en": "values", **{code: wl.android_values_folder(code) for code in LANGUAGES if code != "en"}}


def parse(language: str) -> dict[str, str]:
    root = ET.parse(ANDROID_RES / folders()[language] / "strings.xml").getroot()
    return {e.get("name"): e.text or "" for e in root.findall("string")}


def widget_catalog_text(key: str, language: str) -> str:
    if language == "en":
        return key
    return loc.variant_values(loc.load_catalog(loc.WIDGETS)[key]["localizations"][language])[0]


class AndroidStringsTests(unittest.TestCase):
    def test_there_is_one_strings_file_per_app_language(self):
        self.assertEqual(27, len(LANGUAGES))
        for language, folder in folders().items():
            with self.subTest(language=language):
                self.assertTrue((ANDROID_RES / folder / "strings.xml").is_file())

    def test_the_resource_folders_are_exactly_the_app_languages(self):
        found = {p.parent.name for p in ANDROID_RES.glob("values-*/strings.xml")}
        self.assertEqual({wl.android_values_folder(code) for code in LANGUAGES if code != "en"}, found)

    def test_every_language_has_the_names_the_app_needs_and_no_others(self):
        for language in folders():
            with self.subTest(language=language):
                self.assertEqual(ALL_NAMES, set(parse(language)))

    def test_every_text_has_words_in_it(self):
        for language in folders():
            for name, value in parse(language).items():
                with self.subTest(language=language, name=name):
                    self.assertTrue(value.strip())
                    self.assertTrue(re.search(r"[^\W\d_]", wl.BRACES.sub("", value)))

    def test_placeholders_and_escaping_are_the_same_in_every_language(self):
        english = parse("en")
        for language in folders():
            for name, value in parse(language).items():
                with self.subTest(language=language, name=name):
                    self.assertEqual(wl.BRACES.findall(english[name]), wl.BRACES.findall(value))
                    self.assertNotRegex(value, r"(?<!\\)'", "an apostrophe must be escaped for aapt")
                    self.assertNotRegex(value, r"%", "string.Format placeholders only, no Android format specifiers")

    def test_the_counted_texts_have_the_placeholders_the_code_fills_in(self):
        for language in folders():
            strings = parse(language)
            with self.subTest(language=language):
                self.assertEqual(["{0}", "{1}"], wl.BRACES.findall(strings["timer_round"]))
                self.assertEqual(["{0}"], wl.BRACES.findall(strings["timer_remaining"]))

    def test_the_default_resources_are_english_and_not_a_copy_of_another_language(self):
        english = parse("en")
        self.assertEqual("Start focus", english["shortcut_focus_long"])
        self.assertEqual("New note", english["shortcut_note_long"])
        for name in ("shortcut_note_long", "shortcut_stats_long", "timer_channel_description", "notification_channel_description"):
            same = [lang for lang in LANGUAGES if lang != "en" and parse(lang)[name] == english[name]]
            with self.subTest(name=name):
                self.assertEqual([], same)


class AndroidExactAlarmPromptTests(unittest.TestCase):
    def test_the_question_is_translated_and_short_enough_for_a_dialog(self):
        english = parse("en")
        for language in folders():
            strings = parse(language)
            with self.subTest(language=language):
                self.assertLessEqual(len(strings["exact_alarm_title"]), 45)
                self.assertLessEqual(len(strings["exact_alarm_open"]), 40)
                self.assertLessEqual(len(strings["exact_alarm_not_now"]), 25)
                self.assertLessEqual(len(strings["exact_alarm_message"]), 400)
                if language != "en":
                    for name in EXACT_ALARM_NAMES:
                        self.assertNotEqual(english[name], strings[name], name)

    def test_the_message_names_the_app_and_the_setting(self):
        for language in folders():
            with self.subTest(language=language):
                self.assertIn("StudyAtrium", parse(language)["exact_alarm_message"])


class AndroidShortcutTests(unittest.TestCase):
    @staticmethod
    def shortcuts():
        return ET.parse(SHORTCUTS).getroot().findall("shortcut")

    def test_the_five_shortcuts_take_both_labels_from_the_resources(self):
        shortcuts = self.shortcuts()
        self.assertEqual(5, len(shortcuts))
        used = set()
        for shortcut in shortcuts:
            for attribute in ("shortcutShortLabel", "shortcutLongLabel"):
                value = shortcut.get(ANDROID_NS + attribute)
                with self.subTest(shortcut=shortcut.get(ANDROID_NS + "shortcutId"), attribute=attribute):
                    self.assertRegex(value or "", r"^@string/shortcut_\w+$", "a label typed into the manifest is not translated")
                    used.add(value.removeprefix("@string/"))
        self.assertEqual(SHORTCUT_NAMES, used)

    def test_the_labels_fit_a_launcher_in_every_language(self):
        for language in folders():
            strings = parse(language)
            for name in SHORTCUT_NAMES:
                limit = MAX_SHORT_LABEL if name.endswith("_short") else MAX_LONG_LABEL
                with self.subTest(language=language, name=name):
                    self.assertLessEqual(len(strings[name]), limit, strings[name])

    def test_a_short_label_is_never_longer_than_its_long_label(self):
        for language in folders():
            strings = parse(language)
            for shortcut in ("focus", "note", "calendar", "stats", "weekplan"):
                with self.subTest(language=language, shortcut=shortcut):
                    self.assertLessEqual(len(strings[f"shortcut_{shortcut}_short"]), len(strings[f"shortcut_{shortcut}_long"]))


class AndroidCodeTests(unittest.TestCase):
    def test_the_code_reads_only_resources_that_exist(self):
        english = parse("en")
        for source in CODE:
            used = set(re.findall(r"Resource\.String\.(\w+)", source.read_text(encoding="utf-8")))
            for name in used:
                with self.subTest(source=source.name, name=name):
                    self.assertIn(name, english)

    def test_every_notification_and_channel_text_is_used_by_the_code(self):
        used = set()
        for source in CODE:
            used |= set(re.findall(r"Resource\.String\.(\w+)", source.read_text(encoding="utf-8")))
        self.assertEqual(TIMER_NAMES | CHANNEL_NAMES | EXACT_ALARM_NAMES, used)

    def test_the_code_keeps_no_text_of_its_own(self):
        for source in CODE:
            text = source.read_text(encoding="utf-8")
            for literal in OLD_LITERALS:
                with self.subTest(source=source.name, literal=literal):
                    self.assertNotIn('"' + literal, text)
                    self.assertNotRegex(text, r'\$"[^"\n]*' + re.escape(literal))

    def test_the_notification_says_the_same_as_the_live_activity(self):
        for language in folders():
            strings = parse(language)
            with self.subTest(language=language):
                self.assertEqual(widget_catalog_text("Focus", language), strings["timer_phase_focus"].replace("\\'", "'"))
                self.assertEqual(widget_catalog_text("Break", language), strings["timer_phase_break"].replace("\\'", "'"))
                self.assertEqual(widget_catalog_text("Paused", language), strings["timer_phase_paused"].replace("\\'", "'"))
                round_text = widget_catalog_text("Round %lld of %lld", language).replace("%lld", "{#}")
                numbered = iter(range(2))
                round_text = re.sub(r"\{#\}", lambda m: "{%d}" % next(numbered), round_text)
                self.assertEqual(round_text, strings["timer_round"].replace("\\'", "'"))

    def test_the_buttons_and_times_use_the_live_activity_words(self):
        # The notification's buttons say what the Live Activity's buttons say (their spoken names on iOS), and
        # the phase end and the minutes left read like the iOS widgets.
        pairs = {
            "timer_action_pause": "Pause timer",
            "timer_action_resume": "Resume timer",
            "timer_action_reset": "Reset focus timer",
            "timer_until": "until %@",
            "timer_minutes": "%lld min",
        }
        for language in folders():
            strings = parse(language)
            for name, key in pairs.items():
                with self.subTest(language=language, name=name):
                    expected = widget_catalog_text(key, language).replace("%@", "{0}").replace("%lld", "{0}")
                    self.assertEqual(expected, strings[name].replace("\\'", "'").replace("&amp;", "&"))

    def test_the_widget_phase_end_uses_the_live_activity_words(self):
        for language in folders():
            root = ET.parse(ANDROID_RES / folders()[language] / "widget_strings.xml").getroot()
            strings = {e.get("name"): e.text or "" for e in root.findall("string")}
            with self.subTest(language=language):
                expected = widget_catalog_text("until %@", language).replace("%@", "{0}")
                self.assertEqual(expected, strings["widget_until"].replace("\\'", "'"))

    def test_the_focus_shortcut_uses_the_live_activity_words(self):
        for language in folders():
            strings = parse(language)
            with self.subTest(language=language):
                self.assertEqual(widget_catalog_text("Focus", language), strings["shortcut_focus_short"].replace("\\'", "'"))
                self.assertEqual(widget_catalog_text("Start focus", language), strings["shortcut_focus_long"].replace("\\'", "'"))


class AndroidUpcomingSessionCardTests(unittest.TestCase):
    """The "next session starts soon" notification (NotificationUpcomingSessionCard.cs) speaks the app's languages
    with the iOS Live Activity's words: its label and its channel name are the catalog's "Next session"."""

    CARD = ANDROID / "NotificationUpcomingSessionCard.cs"

    @staticmethod
    def widget_strings(language: str) -> dict[str, str]:
        root = ET.parse(ANDROID_RES / folders()[language] / "widget_strings.xml").getroot()
        return {e.get("name"): e.text or "" for e in root.findall("string")}

    def test_the_label_and_the_channel_name_are_the_live_activitys_words_in_every_language(self):
        for language in folders():
            with self.subTest(language=language):
                text = self.widget_strings(language)["widget_next_session"].replace("\\'", "'")
                self.assertEqual(widget_catalog_text("Next session", language), text)

    def test_the_card_reads_only_resources_that_exist_and_keeps_no_text_of_its_own(self):
        text = self.CARD.read_text(encoding="utf-8")
        english = self.widget_strings("en") | parse("en")
        for name in set(re.findall(r"Resource\.String\.(\w+)", text)):
            with self.subTest(name=name):
                self.assertIn(name, english)
        # Every user-visible text is a resource; the only literals are ids, the middle dot and the extra name.
        code = "\n".join(line.split("//")[0] for line in text.splitlines() if not line.lstrip().startswith("///"))
        literals = [lit for lit in re.findall(r'"([^"\n]*)"', code) if re.search(r"[^\W\d_]{3,}", lit)]
        allowed = {"studylife-upcoming", "studylife_upcoming_card", "title", "startsAt", "android.requestPromotedOngoing",
                   "appicon", "mipmap", "android36.0"}
        self.assertEqual([], [lit for lit in literals if lit not in allowed and not lit.startswith("{label}")])

    def test_the_card_uses_the_same_lead_and_start_rules_as_the_plan(self):
        text = self.CARD.read_text(encoding="utf-8")
        self.assertIn("UpcomingSessionPlan.IsDue(", text)
        self.assertIn("UpcomingSessionPlan.SecondsUntil(", text)


if __name__ == "__main__":
    unittest.main()

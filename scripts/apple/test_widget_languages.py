"""Tests that the home screen widgets speak all 27 app languages - run with
`python3 -m unittest discover -s scripts/apple`.

Both widgets show the app's language (the snapshot's `language`), and every text they show has a
translation in each of the app's 27 languages:

* iOS: the keys of `StudyTodayWidget.swift` in `native/ios-liveactivity/Widget/Localizable.xcstrings`,
  with the plural variants the language needs ("1 day", "2 days", "5 days"),
* Android: `Resources/values*/widget_strings.xml`, one folder per language, with the same plural variants.

The language list comes from the app itself (`CFBundleLocalizations`), so a language added to the app
fails here until the widgets have it too. No Xcode or Android SDK is needed.
"""

import plistlib
import re
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

import test_localization as loc

ROOT = loc.ROOT
APP_PLIST = ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS" / "Info.plist"
LOCALES_CONFIG = ROOT / "src" / "StudyLife.App" / "Platforms" / "Android" / "Resources" / "xml" / "locales_config.xml"
ANDROID_RES = ROOT / "src" / "StudyLife.App" / "Platforms" / "Android" / "Resources"
PROVIDER = ROOT / "src" / "StudyLife.App" / "Platforms" / "Android" / "StudyTodayWidgetProvider.cs"
COURSES_PROVIDER = ROOT / "src" / "StudyLife.App" / "Platforms" / "Android" / "CourseProgressWidgetProvider.cs"
UPCOMING_CARD = ROOT / "src" / "StudyLife.App" / "Platforms" / "Android" / "NotificationUpcomingSessionCard.cs"
WIDGET_LAYOUTS = [ANDROID_RES / "layout" / name for name in
                  ("widget_study_today.xml", "widget_study_today_medium.xml", "widget_course_progress.xml")]
PROJECT_YML = loc.NATIVE / "ios-signing" / "project.yml"
WIDGET_SOURCE = loc.NATIVE / "ios-liveactivity" / "Widget" / "StudyTodayWidget.swift"

# The plural categories (CLDR) each language needs for whole numbers; a catalog or a plurals resource may
# carry more, never fewer.
PLURALS = {
    **dict.fromkeys(["en", "de", "nl", "da", "sv", "fi", "el", "hu", "et", "bg"], {"one", "other"}),
    **dict.fromkeys(["es", "fr", "it", "pt"], {"one", "many", "other"}),
    **dict.fromkeys(["pl", "cs", "sk", "ru", "uk", "lt"], {"one", "few", "many", "other"}),
    **dict.fromkeys(["ro", "hr"], {"one", "few", "other"}),
    "sl": {"one", "two", "few", "other"},
    "lv": {"zero", "one", "other"},
    "mt": {"one", "two", "few", "many", "other"},
    "ga": {"one", "two", "few", "many", "other"},
    "zh-Hans": {"other"},
}

# The widget texts that take a count and so need the plural variants of each language.
PLURAL_KEYS = {"%lld days", "%lld days in a row"}

# Texts of the views that are not translated on purpose: the product name and the ECTS unit.
UNTRANSLATED = {"StudyAtrium", "%@ / %@ ECTS"}
VIEW_LITERAL = re.compile(
    r"(?:\bText\(|String\(localized: |configurationDisplayName\(|\.description\()" + loc.SWIFT_LITERAL
)
BRACES = re.compile(r"\{\d(?::\d+)?\}")


def android_values_folder(code: str) -> str:
    """The Android resource folder of a language: `values-<code>`, Simplified Chinese being the script-tagged
    `values-b+zh+Hans` (the BCP 47 form of the `zh-Hans` the locales_config.xml declares)."""
    return "values-b+" + code.replace("-", "+") if "-" in code else f"values-{code}"


def app_languages() -> list[str]:
    """Every language the app declares (CFBundleLocalizations), translated native texts or not."""
    with APP_PLIST.open("rb") as handle:
        return plistlib.load(handle)["CFBundleLocalizations"]


def native_text_languages() -> list[str]:
    """The declared languages whose native texts are translated (all except loc.NATIVE_TEXTS_PENDING)."""
    return [language for language in app_languages() if language not in loc.NATIVE_TEXTS_PENDING]


def swift_keys() -> set[str]:
    """The keys the widget views use, as the Swift source spells them (every placeholder %@): every
    Text / String(localized:) / display name literal with words in it, except the ones that stay as they are."""
    keys = set()
    for match in VIEW_LITERAL.finditer(WIDGET_SOURCE.read_text(encoding="utf-8")):
        key = loc.swift_key(match.group(1))
        if key in UNTRANSLATED or not re.search(r"[^\W\d_]", loc.PLACEHOLDER.sub("", key)):
            continue
        keys.add(key)
    return keys


def widget_keys() -> set[str]:
    """The same keys as the catalog spells them (%lld for an Int, %@ for text)."""
    catalog = loc.load_catalog(loc.WIDGETS)
    by_shape = {loc.normalise(key): key for key in catalog}
    return {by_shape[loc.normalise(key)] for key in swift_keys() if loc.normalise(key) in by_shape}


def catalog_key(catalog: dict, key: str) -> str:
    return key


class IosWidgetCatalogTests(unittest.TestCase):
    catalog = loc.load_catalog(loc.WIDGETS)

    def test_the_app_has_27_languages_all_with_native_texts(self):
        self.assertEqual(27, len(app_languages()))
        self.assertEqual(27, len(native_text_languages()))
        self.assertEqual(set(PLURALS), set(native_text_languages()))

    def test_the_widget_uses_texts_from_the_catalog(self):
        keys = swift_keys()
        self.assertGreater(len(keys), 20)
        self.assertEqual(len(keys), len(widget_keys()), "a text of the widget views is not in the catalog")

    def test_every_widget_text_is_translated_into_every_language(self):
        for key in widget_keys():
            entry = self.catalog[catalog_key(self.catalog, key)]
            for language in native_text_languages():
                if language == "en" and key not in PLURAL_KEYS:
                    continue  # English is the key itself
                with self.subTest(key=key, language=language):
                    self.assertIn(language, entry["localizations"])
                    localization = entry["localizations"][language]
                    plural = localization.get("variations", {}).get("plural")
                    units = [v["stringUnit"] for v in plural.values()] if plural else [localization["stringUnit"]]
                    for unit in units:
                        self.assertEqual("translated", unit["state"])
                        self.assertTrue(unit["value"].strip())

    def test_the_english_texts_only_have_entries_where_a_plural_needs_them(self):
        for key in widget_keys():
            entry = self.catalog[catalog_key(self.catalog, key)]
            with self.subTest(key=key):
                self.assertEqual(key in PLURAL_KEYS, "en" in entry["localizations"])

    def test_plural_texts_have_the_variants_each_language_needs(self):
        self.assertLessEqual(PLURAL_KEYS, widget_keys())
        for key in PLURAL_KEYS:
            entry = self.catalog[key]
            for language in native_text_languages():
                with self.subTest(key=key, language=language):
                    variants = entry["localizations"][language]["variations"]["plural"]
                    self.assertLessEqual(PLURALS[language], set(variants))

    def test_every_translation_keeps_the_placeholders_of_its_key(self):
        for key in widget_keys():
            entry = self.catalog[catalog_key(self.catalog, key)]
            for language, localization in entry["localizations"].items():
                for value in loc.variant_values(localization):
                    with self.subTest(key=key, language=language):
                        self.assertEqual(loc.PLACEHOLDER.findall(key), loc.PLACEHOLDER.findall(value))

    def test_no_translation_is_left_in_english_by_mistake(self):
        # A copy of the English key is fine for names the app spells the same everywhere (checked by
        # hand); texts with a sentence in them must differ in most languages.
        entries = {key: self.catalog[catalog_key(self.catalog, key)] for key in widget_keys()}
        for key in ("Start focus", "Course progress", "No active courses with study time yet"):
            same = [
                language for language in native_text_languages()
                if language != "en" and loc.variant_values(entries[key]["localizations"][language]) == [key]
            ]
            with self.subTest(key=key):
                self.assertLessEqual(len(same), 2, same)

    def test_the_extension_declares_the_same_languages_as_the_app(self):
        project = PROJECT_YML.read_text(encoding="utf-8")
        declared = re.search(r"CFBundleLocalizations: \[([^\]]*)\]", project)
        self.assertIsNotNone(declared, "project.yml: the widget extension has no CFBundleLocalizations")
        self.assertEqual(app_languages(), [code.strip() for code in declared.group(1).split(",")])

    def test_the_widget_code_knows_the_same_languages(self):
        text = WIDGET_SOURCE.read_text(encoding="utf-8")
        block = re.search(r"widgetLanguages: Set<String> = \[(.*?)\]", text, re.S).group(1)
        # A language with pending native texts is not in the set: the widget shows English for it.
        self.assertEqual(set(native_text_languages()), set(re.findall(r'"([A-Za-z-]+)"', block)))


class AndroidWidgetStringsTests(unittest.TestCase):
    @staticmethod
    def parse(folder: str):
        root = ET.parse(ANDROID_RES / folder / "widget_strings.xml").getroot()
        strings = {e.get("name"): e.text or "" for e in root.findall("string")}
        plurals = {e.get("name"): {i.get("quantity"): i.text or "" for i in e.findall("item")}
                   for e in root.findall("plurals")}
        return strings, plurals

    def folders(self):
        return {"en": "values", **{code: android_values_folder(code) for code in native_text_languages() if code != "en"}}

    def test_there_is_one_resource_folder_per_app_language(self):
        for language, folder in self.folders().items():
            with self.subTest(language=language):
                self.assertTrue((ANDROID_RES / folder / "widget_strings.xml").is_file())
        locales = set(re.findall(r'android:name="([A-Za-z-]+)"', LOCALES_CONFIG.read_text(encoding="utf-8")))
        self.assertEqual(set(app_languages()), locales)

    def test_every_language_has_every_string_and_plural(self):
        default_strings, default_plurals = self.parse("values")
        self.assertGreaterEqual(len(default_strings), 10)
        for language, folder in self.folders().items():
            strings, plurals = self.parse(folder)
            with self.subTest(language=language):
                self.assertEqual(set(default_strings), set(strings))
                self.assertEqual(set(default_plurals), set(plurals))
                for name, value in strings.items():
                    self.assertTrue(value.strip(), name)
                for name, items in plurals.items():
                    self.assertLessEqual(PLURALS[language], set(items), name)
                    for value in items.values():
                        self.assertTrue(value.strip(), name)

    def test_placeholders_and_escaping_are_the_same_in_every_language(self):
        default_strings, default_plurals = self.parse("values")
        for language, folder in self.folders().items():
            strings, plurals = self.parse(folder)
            texts = [(n, v, default_strings[n]) for n, v in strings.items()]
            texts += [(f"{n}/{q}", v, default_plurals[n]["other"]) for n, items in plurals.items() for q, v in items.items()]
            for name, value, english in texts:
                with self.subTest(language=language, name=name):
                    self.assertEqual(BRACES.findall(english), BRACES.findall(value))
                    self.assertNotRegex(value, r"(?<!\\)'", "an apostrophe must be escaped for aapt")
                    self.assertNotIn("%", value, "string.Format placeholders only, no Java format specifiers")

    def test_android_says_the_same_as_the_ios_catalog(self):
        catalog = loc.load_catalog(loc.WIDGETS)

        def ios(key, language):
            return catalog[key]["localizations"][language]

        for language, folder in self.folders().items():
            strings, plurals = self.parse(folder)
            strings = {name: value.replace("\\'", "'") for name, value in strings.items()}
            with self.subTest(language=language):
                if language != "en":
                    today = ios("Today", language)["stringUnit"]["value"]
                    self.assertEqual(today, strings["widget_header_today"])
                    self.assertEqual(
                        ios("%@ studied today", language)["stringUnit"]["value"].replace("%@", "{0}"),
                        strings["widget_studied_today"],
                    )
                    self.assertEqual(
                        ios("Study time until %@", language)["stringUnit"]["value"].replace("%@", "{0}"),
                        strings["widget_study_until"],
                    )
                    self.assertEqual(
                        ios("Open StudyAtrium\nto load data", language)["stringUnit"]["value"].replace("\n", " "),
                        strings["widget_open_app"],
                    )
                    self.assertEqual(ios("studied", language)["stringUnit"]["value"], strings["widget_studied"])
                    self.assertEqual(
                        ios("Study progress", language)["stringUnit"]["value"], strings["widget_label"]
                    )
                    days = ios("%lld days", language)["variations"]["plural"]
                else:
                    days = ios("%lld days", "en")["variations"]["plural"]
                self.assertEqual(
                    {q: v["stringUnit"]["value"].replace("%lld", "{0}") for q, v in days.items()},
                    {q: v.replace("\\'", "'") for q, v in plurals["widget_days"].items()},
                )

    # The texts the medium Today card, the course progress card, the widget picker and the upcoming session
    # notification added: each is the iOS catalog's text of that key, in every language.
    NEW_TEXTS = {
        "widget_label_courses": "Course progress",
        "widget_courses_empty": "No active courses with study time yet",
        "widget_course_hours": "%@ h",
        "widget_start_focus": "Start focus",
        "widget_this_week": "this week",
        "widget_next_session": "Next session",
        "widget_description_today": "Today's study time, streak and next session.",
        "widget_description_courses": "ECTS progress and most-studied courses.",
        "widget_so_far_today": "%@ so far today",
    }

    def test_the_new_widget_texts_are_the_ios_catalog_texts(self):
        catalog = loc.load_catalog(loc.WIDGETS)
        for language, folder in self.folders().items():
            strings, plurals = self.parse(folder)
            strings = {name: value.replace("\\'", "'").replace("&amp;", "&") for name, value in strings.items()}
            for name, key in self.NEW_TEXTS.items():
                with self.subTest(language=language, name=name):
                    expected = key if language == "en" else catalog[key]["localizations"][language]["stringUnit"]["value"]
                    self.assertEqual(expected.replace("%@", "{0}"), strings[name])
            with self.subTest(language=language, name="widget_streak"):
                plural = catalog["%lld days in a row"]["localizations"][language]
                if language == "en":
                    plural = catalog["%lld days in a row"]["localizations"]["en"]
                streak = plural["variations"]["plural"]
                self.assertEqual(
                    {q: v["stringUnit"]["value"].replace("%lld", "{0}") for q, v in streak.items()},
                    {q: v.replace("\\'", "'") for q, v in plurals["widget_streak"].items()},
                )

    def test_the_streak_texts_take_the_count_and_the_removed_week_text_is_gone(self):
        for language, folder in self.folders().items():
            strings, plurals = self.parse(folder)
            with self.subTest(language=language):
                self.assertNotIn("widget_week", strings)
                self.assertIn("widget_streak", plurals)
                for value in plurals["widget_streak"].values():
                    self.assertEqual(["{0}"], BRACES.findall(value))

    @staticmethod
    def timer_strings():
        root = ET.parse(ANDROID_RES / "values" / "strings.xml").getroot()
        return {e.get("name"): e.text or "" for e in root.findall("string")}

    def test_the_providers_and_the_notification_use_only_resources_that_exist(self):
        strings, plurals = self.parse("values")
        known = {**strings, **self.timer_strings()}
        for source in (PROVIDER, COURSES_PROVIDER, UPCOMING_CARD):
            text = source.read_text(encoding="utf-8")
            for name in set(re.findall(r"Resource\.String\.(\w+)", text)):
                with self.subTest(source=source.name, name=name):
                    self.assertIn(name, known)
            for name in set(re.findall(r"Resource\.Plurals\.(\w+)", text)):
                with self.subTest(source=source.name, plural=name):
                    self.assertIn(name, plurals)

    def test_the_course_widget_shows_the_app_language_and_has_no_text_of_its_own(self):
        text = COURSES_PROVIDER.read_text(encoding="utf-8")
        for fragment in ("WidgetTexts.LocalizedContext(context, data.Language)", 'Label = "@string/widget_label_courses"'):
            with self.subTest(fragment=fragment):
                self.assertIn(fragment, text)
        code = "\n".join(line.split("//")[0] for line in text.splitlines() if not line.lstrip().startswith("///"))
        for number, line in enumerate(code.splitlines(), 1):
            with self.subTest(line=number):
                self.assertIsNone(
                    re.search(r'"[^"\n]*\b(Lernfortschritt|Kurse?|Stunden|Fokus|App öffnen|heute)\b[^"\n]*"', line),
                    line.strip(),
                )

    def test_the_provider_uses_the_resources_and_the_app_language(self):
        text = PROVIDER.read_text(encoding="utf-8")
        for fragment in ("Resource.Plurals.widget_days", "LocalizedContext(context, s.Language)",
                         'GetString("language")', 'Label = "@string/widget_label"'):
            with self.subTest(fragment=fragment):
                self.assertIn(fragment, text)
        code = "\n".join(line.split("//")[0] for line in text.splitlines() if not line.lstrip().startswith("///"))
        for number, line in enumerate(code.splitlines(), 1):
            with self.subTest(line=number):
                self.assertIsNone(
                    re.search(r'"[^"\n]*\b(heute|gelernt|Tage?|Woche|Lernzeit|Fokus|Pause|App öffnen)\b[^"\n]*"', line),
                    line.strip(),
                )

    def test_the_layouts_have_no_hard_coded_text(self):
        for path in WIDGET_LAYOUTS:
            layout = path.read_text(encoding="utf-8")
            for value in re.findall(r'android:text="([^"]*)"', layout):
                with self.subTest(layout=path.name, text=value):
                    self.assertTrue(value.startswith("@string/"), value)


if __name__ == "__main__":
    unittest.main()

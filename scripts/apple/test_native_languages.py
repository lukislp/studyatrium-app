"""Tests that the Live Activity, the Apple Watch app, Siri and the share extension speak all 27 app languages - run with
`python3 -m unittest discover -s scripts/apple` (the home screen widgets are test_widget_languages.py).

* every text of the Live Activity (the shared widget catalog), the watch app, the watch complications and the
  App Intents extension has a translation in each of the 27 languages, with the placeholders of its key, and
  the watch's counted text has the plural variants each language needs,
* the app process's copy of the Live Activity button texts (`<lang>.lproj/Localizable.strings`) says the same as
  the catalogs,
* the extensions and the watch declare the same languages as the app (`CFBundleLocalizations`),
* the spoken Siri trigger phrases (`native/ios-intents/<lang>.lproj/AppShortcuts.strings`, in the App Intents
  extension that owns the App Shortcuts) exist for the languages Siri supports for App Shortcuts, name the app
  exactly once, and their keys are exactly the English phrases written inline in the provider (a key that is no
  inline phrase never matches, an inline phrase without a key stays untranslated in the Shortcuts app).

No Xcode is needed.
"""

import re
import unittest

import test_localization as loc
import test_widget_languages as wl

ROOT = loc.ROOT
IOS = loc.IOS_PLATFORM
# The languages whose native texts are translated (a declared language with pending texts shows English).
LANGUAGES = wl.native_text_languages()

# The Live Activity views and the intents of the Live Activity (the shared widget catalog), the watch app and
# the watch complications, the Siri queries: catalog and the sources whose texts it must hold.
LIVE_ACTIVITY_SOURCES = [
    loc.INTENT_FILE,
    loc.NATIVE / "ios-liveactivity" / "Widget" / "StudyLifeWidgets.swift",
]
CATALOGS = {
    "live activity": (loc.WIDGETS, LIVE_ACTIVITY_SOURCES),
    "share extension": loc.TARGETS["share extension"],
    "watch app": loc.TARGETS["watch app"],
    "watch widgets": loc.TARGETS["watch widgets"],
    "siri queries": loc.TARGETS["intents extension"],
}
# Texts that stay as they are in every language: the product name and the ECTS unit.
UNTRANSLATED = wl.UNTRANSLATED | {"%@/%@ ECTS", "StudyAtrium"}
# Counted texts of the watch and the plural categories each language needs (CLDR).
WATCH_PLURAL_KEYS = {"%lld days in a row"}
APP_SHORTCUTS = loc.SHORTCUTS_FILE
# The phrase files live next to the provider, in the bundle that owns the App Shortcuts.
PHRASES_DIR = loc.NATIVE / "ios-intents"

# The languages Siri understands for App Shortcuts, within the app's 27 (Apple's Siri language list: Arabic,
# Cantonese, Danish, Dutch, English, Finnish, French, German, Hebrew, Italian, Japanese, Korean, Malay, Mandarin,
# Norwegian, Portuguese, Russian, Spanish, Swedish, Thai, Turkish, Vietnamese). English (the development
# language) is written inline in the provider, every other one has an AppShortcuts.strings file.
SIRI_LANGUAGES = {"en", "de", "fr", "es", "it", "pt", "nl", "da", "sv", "fi", "ru", "zh-Hans"}
SIRI_FILE_LANGUAGES = SIRI_LANGUAGES - {"en"}
APP_NAME = "${applicationName}"
ENGLISH_PHRASE = re.compile(r"^(start|begin|launch|open|what|how|check|show|my|today|this|study)\b", re.I)


def catalog_keys_used(sources) -> set[str]:
    """The catalog spelling of every localised literal of the sources: String(localized:), App Intent texts and
    the view literals (Text, Label, ...) with words in them."""
    keys = set()
    for source in sources:
        text = source.read_text(encoding="utf-8")
        literals = loc.localized_literals(source) + [
            loc.swift_key(m.group(1)) for m in wl.VIEW_LITERAL.finditer(text)
        ]
        for key in literals:
            if key in UNTRANSLATED or not re.search(r"[^\W\d_]", loc.PLACEHOLDER.sub("", key)):
                continue
            keys.add(loc.normalise(key))
    return keys


def entries(catalog) -> dict:
    return loc.load_catalog(catalog)


class CatalogLanguageTests(unittest.TestCase):
    def test_the_app_has_27_languages_with_native_texts(self):
        self.assertEqual(27, len(LANGUAGES))

    def test_every_text_the_views_use_is_in_the_catalog(self):
        for name, (catalog, sources) in CATALOGS.items():
            in_catalog = {loc.normalise(k) for k in entries(catalog)}
            for key in catalog_keys_used(sources):
                with self.subTest(target=name, key=key):
                    self.assertIn(key, in_catalog)

    def test_every_entry_is_translated_into_every_language(self):
        for name, (catalog, _) in CATALOGS.items():
            for key, entry in entries(catalog).items():
                for language in LANGUAGES:
                    if language == "en" and "en" not in entry["localizations"]:
                        continue  # English is the key itself, except where a plural needs variants
                    with self.subTest(target=name, key=key, language=language):
                        self.assertIn(language, entry["localizations"])
                        localization = entry["localizations"][language]
                        plural = localization.get("variations", {}).get("plural")
                        units = [v["stringUnit"] for v in plural.values()] if plural else [localization["stringUnit"]]
                        for unit in units:
                            self.assertEqual("translated", unit["state"])
                            self.assertTrue(unit["value"].strip())

    def test_the_catalogs_carry_no_language_the_app_does_not_have(self):
        for name, (catalog, _) in CATALOGS.items():
            for key, entry in entries(catalog).items():
                with self.subTest(target=name, key=key):
                    self.assertLessEqual(set(entry["localizations"]), set(LANGUAGES))

    def test_every_translation_keeps_the_placeholders_of_its_key(self):
        for name, (catalog, _) in CATALOGS.items():
            for key, entry in entries(catalog).items():
                for language, localization in entry["localizations"].items():
                    for value in loc.variant_values(localization):
                        with self.subTest(target=name, key=key, language=language):
                            self.assertEqual(loc.PLACEHOLDER.findall(key), loc.PLACEHOLDER.findall(value))

    def test_a_line_break_in_a_key_is_kept_in_every_translation(self):
        for name, (catalog, _) in CATALOGS.items():
            for key, entry in entries(catalog).items():
                if "\n" not in key:
                    continue
                for language, localization in entry["localizations"].items():
                    with self.subTest(target=name, key=key, language=language):
                        for value in loc.variant_values(localization):
                            self.assertIn("\n", value)

    def test_the_names_stay_in_every_translation(self):
        for name, (catalog, _) in CATALOGS.items():
            for key, entry in entries(catalog).items():
                if "StudyAtrium" not in key:
                    continue
                for language, localization in entry["localizations"].items():
                    with self.subTest(target=name, key=key, language=language):
                        for value in loc.variant_values(localization):
                            self.assertIn("StudyAtrium", value)

    def test_the_watch_s_counted_text_has_the_plural_variants_each_language_needs(self):
        catalog = entries(CATALOGS["watch app"][0])
        for key in WATCH_PLURAL_KEYS:
            for language in LANGUAGES:
                with self.subTest(key=key, language=language):
                    variants = catalog[key]["localizations"][language]["variations"]["plural"]
                    self.assertLessEqual(wl.PLURALS[language], set(variants))

    def test_the_watch_says_the_same_as_the_widgets_and_the_live_activity(self):
        widgets = entries(loc.WIDGETS)
        watch = entries(loc.TARGETS["watch app"][0])
        complications = entries(loc.TARGETS["watch widgets"][0])
        for language in LANGUAGES:
            if language in ("en", "de"):
                continue
            with self.subTest(language=language):
                for key in ("Break", "Focus", "Course progress", "Today", "until %@", "Focus running"):
                    self.assertEqual(
                        loc.variant_values(widgets[key]["localizations"][language]),
                        loc.variant_values(watch[key]["localizations"][language]),
                        key,
                    )
                for key in ("Break", "Focus", "ends in ", "today", "Focus running"):
                    self.assertEqual(
                        loc.variant_values(widgets[key]["localizations"][language]),
                        loc.variant_values(complications[key]["localizations"][language]),
                        key,
                    )
                self.assertEqual(
                    watch["%lld days in a row"]["localizations"][language],
                    widgets["%lld days in a row"]["localizations"][language],
                )
                # A language with no singular (Chinese) has the one variant "other" for every count.
                plural = widgets["%lld days in a row"]["localizations"][language]["variations"]["plural"]
                one = plural.get("one", plural["other"])
                self.assertEqual(
                    watch["1 day streak"]["localizations"][language]["stringUnit"]["value"],
                    one["stringUnit"]["value"].replace("%lld", "1"),
                )

    def test_the_siri_durations_use_the_widgets_unit_abbreviations(self):
        widgets = entries(loc.WIDGETS)
        queries = entries(loc.INTENTS)
        for language in LANGUAGES:
            if language in ("en", "de"):
                continue
            minutes = widgets["%lld min"]["localizations"][language]["stringUnit"]["value"]
            hours = widgets["%@ h"]["localizations"][language]["stringUnit"]["value"].replace("%@", "%lld")
            with self.subTest(language=language):
                self.assertEqual(minutes, queries["%lld minutes"]["localizations"][language]["stringUnit"]["value"])
                self.assertEqual(
                    f"{hours} {minutes}",
                    queries["%lld hours and %lld minutes"]["localizations"][language]["stringUnit"]["value"],
                )

    def test_no_translation_is_left_in_english_by_mistake(self):
        for name, key in (("siri queries", "I could not fetch your data right now. Open StudyAtrium once and it will be up to date."),
                          ("watch app", "How did the session go?"), ("live activity", "Pause or resume focus timer")):
            entry = entries(CATALOGS[name][0])[key]
            same = [l for l in LANGUAGES if l != "en" and loc.variant_values(entry["localizations"][l]) == [key]]
            with self.subTest(key=key):
                self.assertEqual([], same)


class DeclaredLanguageTests(unittest.TestCase):
    def declared(self, target: str) -> list[str]:
        project = wl.PROJECT_YML.read_text(encoding="utf-8")
        block = re.search(r"^  " + target + r":\n(.*?)(?=^  \w+:\n|\Z)", project, re.S | re.M).group(1)
        found = re.search(r"CFBundleLocalizations: \[([^\]]*)\]", block)
        self.assertIsNotNone(found, f"project.yml: {target} has no CFBundleLocalizations")
        return [code.strip() for code in found.group(1).split(",")]

    def test_every_target_with_a_catalog_declares_the_apps_languages(self):
        for target in ("StudyLifeWidgetsShell", "StudyLifeIntentsShell", "StudyLifeShareShell", "StudyLifeWatchShell",
                       "StudyLifeWatchWidgetsShell"):
            with self.subTest(target=target):
                self.assertEqual(wl.app_languages(), self.declared(target))

    def test_the_catalogs_are_compiled_into_their_targets(self):
        project = wl.PROJECT_YML.read_text(encoding="utf-8")
        for catalog in ("ios-liveactivity/Widget", "ios-share", "watchos-app", "watchos-app/Widgets"):
            with self.subTest(catalog=catalog):
                self.assertIn(f"- path: ../{catalog}/Localizable.xcstrings", project)
        # The App Intents extension compiles its whole folder: catalog and phrase files included.
        self.assertIn("      - path: ../ios-intents\n", project)
        self.assertTrue(loc.INTENTS.exists())


class AppProcessSiriStringsTests(unittest.TestCase):
    """The App Intents that run in the app process (the Live Activity buttons) read `Localizable.strings` of the
    main bundle."""

    def test_every_language_has_the_same_answers_as_the_catalogs(self):
        catalog = {**loc.load_catalog(loc.WIDGETS), **loc.load_catalog(loc.INTENTS)}
        german = loc.intent_strings(loc.APP_STRINGS)
        for language in LANGUAGES:
            if language == "en":
                continue
            path = IOS / f"{language}.lproj" / "Localizable.strings"
            with self.subTest(language=language):
                app = loc.intent_strings(path)
                self.assertEqual(set(german), set(app))
                for key, value in app.items():
                    self.assertEqual(catalog[key]["localizations"][language]["stringUnit"]["value"], value, key)
                    self.assertEqual(loc.PLACEHOLDER.findall(key), loc.PLACEHOLDER.findall(value), key)

    def test_english_needs_no_intent_strings(self):
        self.assertEqual({}, loc.intent_strings(IOS / "en.lproj" / "Localizable.strings"))


class ShareExtensionTests(unittest.TestCase):
    """The share sheet alert: English keys in `native/ios-share/Localizable.xcstrings`, all 27 languages."""

    def test_the_alerts_have_exactly_the_texts_the_view_controller_uses(self):
        # The confirmation (title, Cancel, Save) and the full-inbox error (title, message, OK).
        self.assertEqual(
            {
                "Save as note?", "Cancel", "Save",
                "Inbox full",
                "StudyAtrium has not picked up your earlier shares yet. Open the app first, then share again.",
                "OK",
            },
            set(entries(loc.TARGETS["share extension"][0])),
        )

    def test_the_title_is_translated_and_stays_a_question(self):
        # The question mark is the language's own (Greek writes ";", Chinese "？"); the title never stays the English key.
        catalog = entries(loc.TARGETS["share extension"][0])
        for language in LANGUAGES:
            if language == "en":
                continue
            with self.subTest(language=language):
                title = catalog["Save as note?"]["localizations"][language]["stringUnit"]["value"]
                self.assertRegex(title, r"[?;？]$", "the title is a question")
                self.assertNotEqual("Save as note?", title)


class SpotlightStringsTests(unittest.TestCase):
    """SpotlightIndexer.cs reads two texts of the app's own `Localizable.strings` (a note without a title, a
    course): they exist in every language, English included, and the code keeps no text of its own."""

    SOURCE = ROOT / "src" / "StudyLife.App" / "Services" / "SpotlightIndexer.cs"

    def test_every_language_has_both_texts(self):
        for language in LANGUAGES:
            strings = loc.strings_file(IOS / f"{language}.lproj" / "Localizable.strings")
            for key in loc.SPOTLIGHT_KEYS:
                with self.subTest(language=language, key=key):
                    self.assertTrue(strings.get(key, "").strip())

    def test_the_other_languages_are_not_left_in_english(self):
        # "Note" is the same word in French and Danish, so only the course text must differ everywhere.
        english = loc.strings_file(IOS / "en.lproj" / "Localizable.strings")
        key = "spotlight.course.description"
        same = [
            language for language in LANGUAGES
            if language != "en" and loc.strings_file(IOS / f"{language}.lproj" / "Localizable.strings")[key] == english[key]
        ]
        self.assertEqual([], same)

    def test_the_course_text_names_the_app(self):
        for language in LANGUAGES:
            strings = loc.strings_file(IOS / f"{language}.lproj" / "Localizable.strings")
            with self.subTest(language=language):
                self.assertIn("StudyAtrium", strings["spotlight.course.description"])

    def test_the_indexer_reads_these_keys_and_types_no_text(self):
        text = self.SOURCE.read_text(encoding="utf-8")
        used = re.findall(r'Localized\("([^"]+)"\)', text)
        self.assertEqual(sorted(loc.SPOTLIGHT_KEYS), sorted(used))
        for literal in ('"Notiz"', '"StudyAtrium-Kurs"'):
            self.assertNotIn(literal, text)


class SiriPhraseLanguageTests(unittest.TestCase):
    """`<lang>.lproj/AppShortcuts.strings`: key = the English phrase of the provider with `${applicationName}`,
    value = the phrase to say in that language."""

    LINE = re.compile("^" + loc.SWIFT_LITERAL + r"\s*=\s*" + loc.SWIFT_LITERAL + r";\s*$", re.M)

    @staticmethod
    def provider() -> dict[str, list[str]]:
        """Every phrase written inline in the provider, per shortcut, with `${applicationName}`."""
        return {
            intent: [p.replace(loc.BACKSLASH + "(.applicationName)", APP_NAME) for p in re.findall(loc.SWIFT_LITERAL, body)]
            for intent, body in loc.SiriPhraseTests.SHORTCUT.findall(APP_SHORTCUTS.read_text(encoding="utf-8"))
        }

    def phrases(self, language: str) -> dict[str, str]:
        text = (PHRASES_DIR / f"{language}.lproj" / "AppShortcuts.strings").read_text(encoding="utf-8")
        return {loc.unescape(m.group(1)): loc.unescape(m.group(2)) for m in self.LINE.finditer(text)}

    def test_siri_languages_are_a_subset_of_the_app_languages(self):
        self.assertLessEqual(SIRI_LANGUAGES, set(LANGUAGES))
        self.assertEqual(12, len(SIRI_LANGUAGES))

    def test_exactly_the_siri_languages_have_a_phrase_file(self):
        have = {
            folder.name.removesuffix(".lproj")
            for folder in PHRASES_DIR.glob("*.lproj")
            if (folder / "AppShortcuts.strings").exists()
        }
        self.assertEqual(SIRI_FILE_LANGUAGES, have)
        # And none left in the app bundle, where iOS does not look for the extension's phrases.
        self.assertEqual([], list(IOS.glob("*.lproj/AppShortcuts.strings")))

    def test_the_provider_has_only_the_english_phrases_the_files_translate(self):
        provider = self.provider()
        self.assertEqual(4, len(provider))
        self.assertEqual([8, 8, 8, 9], sorted(len(p) for p in provider.values()))
        # The inline phrases are the development language: a German (or any other) phrase written inline has no
        # translation in the Shortcuts app of another language, it stays as it is whatever the Siri language is.
        for intent, phrases in provider.items():
            for phrase in phrases:
                with self.subTest(intent=intent, phrase=phrase):
                    self.assertRegex(phrase, ENGLISH_PHRASE)

    def test_every_language_file_has_exactly_the_inline_phrases_as_keys(self):
        # Regression test (device 2026-12-02): a phrase file key that is not an inline phrase matches nothing,
        # and an inline phrase without a key stays in English in that language.
        inline = sorted(p for phrases in self.provider().values() for p in phrases)
        self.assertEqual(len(inline), len(set(inline)))
        for language in SIRI_FILE_LANGUAGES:
            keys = self.phrases(language)
            with self.subTest(language=language):
                self.assertEqual([], sorted(set(keys) - set(inline)), "keys that are not inline phrases")
                self.assertEqual([], sorted(set(inline) - set(keys)), "inline phrases without a translation")
                self.assertEqual(sorted(inline), sorted(keys))

    def test_every_language_file_is_a_complete_set_of_lines(self):
        # Every entry line is parsed (a typo would silently drop a phrase from `phrases()`).
        for language in SIRI_FILE_LANGUAGES:
            text = (PHRASES_DIR / f"{language}.lproj" / "AppShortcuts.strings").read_text(encoding="utf-8")
            lines = [line for line in text.splitlines() if line.startswith('"')]
            with self.subTest(language=language):
                self.assertEqual(len(lines), len(self.phrases(language)))

    def test_every_phrase_names_the_app_exactly_once(self):
        for language in SIRI_FILE_LANGUAGES:
            for key, value in self.phrases(language).items():
                with self.subTest(language=language, phrase=value):
                    self.assertEqual(1, value.count(APP_NAME))
                    self.assertEqual(1, key.count(APP_NAME))
                    self.assertNotIn("%", value)
                    self.assertEqual(1, value.count("$"), "the only placeholder is the app name")
                    self.assertTrue(value.replace(APP_NAME, "").strip())

    def test_no_phrase_is_left_in_english_or_listed_twice(self):
        provider = self.provider()
        for language in SIRI_FILE_LANGUAGES:
            phrases = self.phrases(language)
            seen = {}
            for intent, keys in provider.items():
                for key in keys:
                    value = phrases[key].lower()
                    with self.subTest(language=language, phrase=value):
                        self.assertNotEqual(key.lower(), value)
                        self.assertNotIn(value, seen, f"also used by {seen.get(value)}")
                    seen[value] = intent

    def test_the_phrase_files_are_bundled_into_the_extension_not_the_app(self):
        # project.yml compiles the whole native/ios-intents folder into StudyLifeIntentsShell.
        self.assertIn("      - path: ../ios-intents\n", wl.PROJECT_YML.read_text(encoding="utf-8"))
        project = (ROOT / "src" / "StudyLife.App" / "StudyLife.App.csproj").read_text(encoding="utf-8")
        self.assertNotRegex(project, r'<BundleResource [^>]*AppShortcuts\.strings')

    def test_the_phrase_files_name_the_provider_they_translate(self):
        for language in SIRI_FILE_LANGUAGES:
            text = (PHRASES_DIR / f"{language}.lproj" / "AppShortcuts.strings").read_text(encoding="utf-8")
            with self.subTest(language=language):
                self.assertIn("native/ios-intents/StudyLifeAppShortcuts.swift", text)

    def test_english_stays_inline_and_german_is_a_phrase_file(self):
        text = APP_SHORTCUTS.read_text(encoding="utf-8")
        self.assertIn('"Start focus timer in \\(.applicationName)"', text)
        self.assertNotIn("Starte Fokus-Timer", text)
        german = self.phrases("de")
        self.assertEqual("Starte Fokus-Timer in " + APP_NAME, german["Start focus timer in " + APP_NAME])


if __name__ == "__main__":
    unittest.main()

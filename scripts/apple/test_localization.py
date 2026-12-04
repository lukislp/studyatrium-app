"""Tests for the native surfaces' localisation - run with `python3 -m unittest discover -s scripts/apple`.

The Swift sources use English text as the key (`Text("Today")`, `String(localized: "Break")`), and the
string catalogs (`Localizable.xcstrings`) carry the translations. These checks need no Xcode:

* every catalog is valid, English is the source language and every entry has a German translation
  (a string or its plural variants) with the same placeholders as its key,
* every `String(localized: "...")` literal in a target's sources, and every title, description and
  answer of an App Intent, has an entry in that target's catalog,
* the main app's `de.lproj/Localizable.strings` (the App Intents that run in the app process: the Live
  Activity buttons) says the same as the widget catalog, which holds the same intents for the widgets, and
  carries nothing of the Siri shortcuts, which belong to the App Intents extension,
* no German text is left in the views,
* the two symbolic push fallback keys and the four Live Activity phase announcement keys exist, with text, in
  every declared language's Localizable.strings; the phase bodies carry exactly `%1$@`, `%2$@`, `%3$@`.
"""

import json
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / "native"

WIDGETS = NATIVE / "ios-liveactivity" / "Widget" / "Localizable.xcstrings"
# The Live Activity button intents: compiled into the widget extension and the app (they run in the app).
INTENT_FILE = NATIVE / "ios-liveactivity" / "TimerControlIntent.swift"
# The Siri shortcut intents: the App Intents extension only.
QUERY_FILE = NATIVE / "ios-intents" / "StudyStatsQueryIntents.swift"
FOCUS_SHORTCUT_FILE = NATIVE / "ios-intents" / "OpenFocusShortcutIntent.swift"
INTENT_FILES = (INTENT_FILE, QUERY_FILE, FOCUS_SHORTCUT_FILE)
INTENTS = NATIVE / "ios-intents" / "Localizable.xcstrings"
# The app's one App Shortcuts provider (Siri phrases), compiled into the App Intents extension only.
SHORTCUTS_FILE = NATIVE / "ios-intents" / "StudyLifeAppShortcuts.swift"
TARGETS = {
    "widgets": (
        WIDGETS,
        [INTENT_FILE] + sorted((NATIVE / "ios-liveactivity" / "Widget").glob("*.swift")),
    ),
    "intents extension": (
        INTENTS,
        sorted((NATIVE / "ios-intents").glob("*.swift")),
    ),
    "share extension": (
        NATIVE / "ios-share" / "Localizable.xcstrings",
        sorted((NATIVE / "ios-share").glob("*.swift")),
    ),
    "watch app": (
        NATIVE / "watchos-app" / "Localizable.xcstrings",
        sorted((NATIVE / "watchos-app").glob("*.swift")),
    ),
    "watch widgets": (
        NATIVE / "watchos-app" / "Widgets" / "Localizable.xcstrings",
        sorted((NATIVE / "watchos-app" / "Widgets").glob("*.swift")),
    ),
}
IOS_PLATFORM = ROOT / "src" / "StudyLife.App" / "Platforms" / "iOS"
APP_STRINGS = IOS_PLATFORM / "de.lproj" / "Localizable.strings"
INFO_PLISTS = (IOS_PLATFORM / "Info.plist", ROOT / "src" / "StudyLife.App" / "Platforms" / "MacCatalyst" / "Info.plist")
# The two symbolic keys of the fallback text of a push notification the app could not decrypt. The system
# looks them up in the main bundle's Localizable.strings, so they are app-only keys: not English sentences,
# not part of any extension catalog.
PUSH_KEYS = ("push.fallback.title", "push.fallback.body")
# The four symbolic keys of a Live Activity phase announcement (a focus phase or a break begins). The push
# relay sends only these keys with three numeric string arguments (1 round, 2 total rounds, 3 minutes); iOS
# resolves them in the same main bundle table. The titles take no argument.
PHASE_TITLE_KEYS = ("liveactivity.phase.focus.title", "liveactivity.phase.break.title")
PHASE_BODY_KEYS = ("liveactivity.phase.focus.body", "liveactivity.phase.break.body")
PHASE_KEYS = PHASE_TITLE_KEYS + PHASE_BODY_KEYS
# The two symbolic keys of the Spotlight index (SpotlightIndexer.cs): a note without a title and the description
# of a course. The app process looks them up in its own main bundle, so they are app-only keys as well.
SPOTLIGHT_KEYS = ("spotlight.note.untitled", "spotlight.course.description")
PHASE_SPECIFIERS = ("%1$@", "%2$@", "%3$@")
# Everything that is a symbolic app-only key rather than an App Intents translation.
APP_ONLY_KEYS = PUSH_KEYS + PHASE_KEYS + SPOTLIGHT_KEYS

PLACEHOLDER = re.compile(r"%(?:\d+\$)?(?:lld|@|d|f)")
BACKSLASH = chr(92)
SWIFT_LITERAL = r'"((?:' + BACKSLASH * 2 + r'.|[^"' + BACKSLASH * 2 + r'])*)"'
LOCALIZED_CALL = re.compile(r"String\(localized: " + SWIFT_LITERAL)
# Titles, descriptions and spoken answers of an App Intent are localised through their literal.
INTENT_LITERAL = re.compile(
    r"(?:LocalizedStringResource = |IntentDescription\(|dialog: |IntentDialog =\s*)" + SWIFT_LITERAL
)
STRINGS_LINE = re.compile("^" + SWIFT_LITERAL + r"\s*=\s*" + SWIFT_LITERAL + r";\s*$", re.M)
GERMAN = re.compile("[äöüÄÖÜß]")


def load_catalog(path: Path) -> dict:
    data = json.loads(path.read_text(encoding="utf-8"))
    assert data["sourceLanguage"] == "en", f"{path}: English must be the source language"
    return data["strings"]


def variant_values(localization: dict) -> list[str]:
    """The texts of one language's entry: its one string, or every plural variant of it."""
    if "stringUnit" in localization:
        return [localization["stringUnit"]["value"]]
    return [variant["stringUnit"]["value"] for variant in localization["variations"]["plural"].values()]


def normalise(text: str) -> str:
    return PLACEHOLDER.sub("%@", text)


def swift_key(literal: str) -> str:
    """A Swift string literal's key as the catalog spells it: each interpolation becomes a placeholder."""
    out, i = [], 0
    while i < len(literal):
        if literal.startswith(BACKSLASH + "(", i):
            depth, j = 1, i + 2
            while j < len(literal) and depth:
                depth += {"(": 1, ")": -1}.get(literal[j], 0)
                j += 1
            out.append("%@")
            i = j
        elif literal.startswith(BACKSLASH + "n", i):
            out.append("\n")
            i += 2
        else:
            out.append(literal[i])
            i += 1
    return "".join(out)


def localized_literals(path: Path) -> list[str]:
    text = path.read_text(encoding="utf-8")
    patterns = [LOCALIZED_CALL] + ([INTENT_LITERAL] if path in INTENT_FILES else [])
    return [swift_key(m.group(1)) for pattern in patterns for m in pattern.finditer(text)]


def unescape(text: str) -> str:
    return text.replace(BACKSLASH + '"', '"').replace(BACKSLASH + "n", "\n").replace(BACKSLASH * 2, BACKSLASH)


def strings_file(path: Path) -> dict[str, str]:
    text = path.read_text(encoding="utf-8")
    return {unescape(m.group(1)): unescape(m.group(2)) for m in STRINGS_LINE.finditer(text)}


def intent_strings(path: Path) -> dict[str, str]:
    """The App Intents translations of a Localizable.strings file: everything except the app-only symbolic keys."""
    return {key: value for key, value in strings_file(path).items() if key not in APP_ONLY_KEYS}


# Languages the app declares (so the system offers them in its per-app language setting and the shared UI shows
# them) whose native texts - widgets, Live Activity, watch, Siri, share extension, Android resources, the main
# bundle's Localizable.strings - are not translated yet. The native surfaces show English for them (the
# development region), the WebView UI is fully translated. A newly declared language goes in here until its
# native texts exist (Simplified Chinese did from studylife 4.16.0 (#704) until its native texts came); remove
# it once they do, and every test below then asks for them.
NATIVE_TEXTS_PENDING: tuple[str, ...] = ()


def declared_languages(plist: Path) -> list[str]:
    """The languages an Info.plist lists in CFBundleLocalizations."""
    block = re.search(r"<key>CFBundleLocalizations</key>\s*<array>(.*?)</array>", plist.read_text(encoding="utf-8"), re.S)
    assert block, f"{plist}: no CFBundleLocalizations"
    return re.findall(r"<string>([^<]+)</string>", block.group(1))


def translated_languages(plist: Path) -> list[str]:
    """The declared languages whose native texts are translated: all except NATIVE_TEXTS_PENDING."""
    return [language for language in declared_languages(plist) if language not in NATIVE_TEXTS_PENDING]


class CatalogTests(unittest.TestCase):
    def test_every_entry_has_a_german_translation_with_the_same_placeholders(self):
        for name, (catalog, _) in TARGETS.items():
            for key, entry in load_catalog(catalog).items():
                with self.subTest(target=name, key=key):
                    german = entry["localizations"]["de"]
                    for value in variant_values(german):
                        self.assertTrue(value.strip())
                        self.assertEqual(PLACEHOLDER.findall(key), PLACEHOLDER.findall(value))

    def test_every_localized_literal_in_the_sources_has_a_catalog_entry(self):
        for name, (catalog, sources) in TARGETS.items():
            keys = {normalise(k) for k in load_catalog(catalog)}
            found = 0
            for source in sources:
                for literal in localized_literals(source):
                    found += 1
                    with self.subTest(target=name, source=source.name, key=literal):
                        self.assertIn(normalise(literal), keys)
            self.assertGreater(found, 0, f"{name}: the scan found no localised literal at all")

    def test_no_german_text_is_left_in_the_views(self):
        for _, (_, sources) in TARGETS.items():
            for source in sources:
                # The Siri trigger phrases in the provider are German and English on purpose.
                if source == SHORTCUTS_FILE:
                    continue
                for number, line in enumerate(source.read_text(encoding="utf-8").splitlines(), 1):
                    if GERMAN.search(line.split("//")[0]):
                        self.fail(f"{source.relative_to(ROOT)}:{number}: German text in code: {line.strip()}")


class AppIntentStringsTests(unittest.TestCase):
    def test_the_app_translations_match_the_widget_catalog(self):
        # The app process runs the Live Activity button intents (widget catalog) and nothing else: the
        # Siri shortcuts run in the App Intents extension with its own catalog.
        catalog = load_catalog(WIDGETS)
        app = intent_strings(APP_STRINGS)
        self.assertTrue(app, "de.lproj/Localizable.strings has no entries")
        for key, value in app.items():
            with self.subTest(key=key):
                self.assertIn(key, catalog)
                self.assertEqual(catalog[key]["localizations"]["de"]["stringUnit"]["value"], value)

    def test_the_app_translates_exactly_its_own_intents(self):
        own = {normalise(lit) for lit in localized_literals(INTENT_FILE)}
        self.assertTrue(own)
        self.assertEqual(own, {normalise(k) for k in intent_strings(APP_STRINGS)})

    def test_the_siri_texts_are_not_in_the_app(self):
        siri = {normalise(lit) for path in (QUERY_FILE, FOCUS_SHORTCUT_FILE) for lit in localized_literals(path)}
        self.assertTrue(siri)
        self.assertFalse(siri & {normalise(k) for k in intent_strings(APP_STRINGS)})


class PushFallbackStringsTests(unittest.TestCase):
    """Until the notification extension decrypts a push (and whenever that fails), iOS shows the fallback text
    from `push.fallback.title` / `push.fallback.body` in the main bundle's Localizable.strings. Every declared
    language needs both, English included (a symbolic key has no English sentence to fall back to)."""

    def language_files(self) -> dict[str, Path]:
        return {
            folder.name.removesuffix(".lproj"): folder / "Localizable.strings"
            for folder in IOS_PLATFORM.glob("*.lproj")
            if (folder / "Localizable.strings").exists()
        }

    def test_a_language_with_pending_native_texts_is_declared_and_has_no_half_translation(self):
        # Pending means English everywhere native, not a mix: no main bundle strings of its own yet.
        for language in NATIVE_TEXTS_PENDING:
            with self.subTest(language=language):
                self.assertIn(language, declared_languages(INFO_PLISTS[0]))
                self.assertFalse((IOS_PLATFORM / f"{language}.lproj").exists())

    def test_both_apple_targets_declare_the_same_languages(self):
        declared = [sorted(declared_languages(plist)) for plist in INFO_PLISTS]
        self.assertEqual(declared[0], declared[1])
        self.assertEqual(len(declared[0]), len(set(declared[0])))

    def test_every_declared_language_has_both_push_keys_with_text(self):
        for language in translated_languages(INFO_PLISTS[0]):
            path = IOS_PLATFORM / f"{language}.lproj" / "Localizable.strings"
            with self.subTest(language=language):
                self.assertTrue(path.exists(), f"{language}.lproj/Localizable.strings is missing")
                strings = strings_file(path)
                for key in PUSH_KEYS:
                    self.assertTrue(strings.get(key, "").strip(), f"{language}: {key} is missing or empty")

    def test_no_undeclared_language_carries_the_push_keys(self):
        declared = set(declared_languages(INFO_PLISTS[0]))
        for language, path in self.language_files().items():
            if any(key in strings_file(path) for key in PUSH_KEYS):
                with self.subTest(language=language):
                    self.assertIn(language, declared)

    def test_the_title_is_the_untranslated_app_name(self):
        for language in translated_languages(INFO_PLISTS[0]):
            with self.subTest(language=language):
                path = IOS_PLATFORM / f"{language}.lproj" / "Localizable.strings"
                self.assertEqual(strings_file(path).get("push.fallback.title"), "StudyAtrium")

    def test_the_push_keys_are_not_extension_catalog_entries(self):
        for name, (catalog, _) in TARGETS.items():
            with self.subTest(target=name):
                self.assertFalse(set(PUSH_KEYS) & set(load_catalog(catalog)))


class LiveActivityPhaseStringsTests(unittest.TestCase):
    """The announcement of a new Live Activity phase: `liveactivity.phase.{focus,break}.{title,body}` in the main
    bundle's Localizable.strings, English included. The relay passes the same three arguments, as strings, to
    title and body: so the bodies use the positional object specifiers `%1$@` (round), `%2$@` (total rounds) and
    `%3$@` (minutes) and the titles none; `%d`/`%lld` would read a string as a number."""

    def texts(self, key: str) -> dict[str, str]:
        out = {}
        for language in translated_languages(INFO_PLISTS[0]):
            path = IOS_PLATFORM / f"{language}.lproj" / "Localizable.strings"
            out[language] = strings_file(path).get(key, "")
        return out

    def test_every_declared_language_has_all_four_keys_with_text(self):
        for key in PHASE_KEYS:
            for language, text in self.texts(key).items():
                with self.subTest(language=language, key=key):
                    self.assertTrue(text.strip(), f"{language}: {key} is missing or empty")

    def test_no_undeclared_language_carries_the_phase_keys(self):
        declared = set(declared_languages(INFO_PLISTS[0]))
        for folder in IOS_PLATFORM.glob("*.lproj"):
            path = folder / "Localizable.strings"
            language = folder.name.removesuffix(".lproj")
            if path.exists() and any(key in strings_file(path) for key in PHASE_KEYS):
                with self.subTest(language=language):
                    self.assertIn(language, declared)

    def test_each_body_has_the_three_positional_specifiers_once_and_nothing_else(self):
        for key in PHASE_BODY_KEYS:
            for language, text in self.texts(key).items():
                with self.subTest(language=language, key=key):
                    for specifier in PHASE_SPECIFIERS:
                        self.assertEqual(text.count(specifier), 1, f"{language}: {key} needs {specifier} exactly once: {text}")
                    # Every percent sign must belong to one of the three specifiers: no %d, %lld, %@, %%, stray %.
                    rest = text
                    for specifier in PHASE_SPECIFIERS:
                        rest = rest.replace(specifier, "")
                    self.assertNotIn("%", rest, f"{language}: {key} has another format specifier or a stray %: {text}")

    def test_the_titles_have_no_specifier_and_no_percent_sign(self):
        for key in PHASE_TITLE_KEYS:
            for language, text in self.texts(key).items():
                with self.subTest(language=language, key=key):
                    self.assertNotIn("%", text, f"{language}: {key} must not contain a specifier or %: {text}")

    def test_the_phase_keys_are_not_extension_catalog_entries(self):
        for name, (catalog, _) in TARGETS.items():
            with self.subTest(target=name):
                self.assertFalse(set(PHASE_KEYS) & set(load_catalog(catalog)))


class AppLanguageTests(unittest.TestCase):
    """The home screen widgets run in their own process with the phone's language; they show the app's
    (the snapshot's `language`, see HomeWidgetSnapshot.cs), so nothing may be hard-wired in either language."""

    WIDGET_SOURCE = NATIVE / "ios-liveactivity" / "Widget" / "StudyTodayWidget.swift"
    # German words that used to be typed into the views ("heute", "gelernt", "1 Tag", "Lernzeit bis").
    GERMAN_WORDS = re.compile(r'"[^"\n]*\b(heute|gelernt|Tage?|Lernzeit|bis)\b[^"\n]*"')

    def test_no_german_words_are_hard_coded_in_the_widget_views(self):
        for number, line in enumerate(self.WIDGET_SOURCE.read_text(encoding="utf-8").splitlines(), 1):
            code = line.split("//")[0]
            if code.lstrip().startswith("///"):
                continue
            with self.subTest(line=number):
                self.assertIsNone(self.GERMAN_WORDS.search(code), f"{number}: {line.strip()}")

    def test_code_built_texts_follow_the_app_language(self):
        text = self.WIDGET_SOURCE.read_text(encoding="utf-8")
        calls = re.findall(r"String\(localized: " + SWIFT_LITERAL + r"([^)]*)\)", text)
        self.assertTrue(calls)
        for literal, rest in calls:
            with self.subTest(key=literal):
                self.assertIn("bundle: bundle", rest)

    def test_plural_texts_use_the_app_language_s_plural_rules(self):
        text = self.WIDGET_SOURCE.read_text(encoding="utf-8")
        for literal in ("\\(days) days", "\\(days) days in a row"):
            with self.subTest(key=literal):
                self.assertRegex(
                    text,
                    r"String\(localized: \"" + re.escape(literal) + r"\", bundle: bundle, locale: locale\)",
                )

    def test_the_snapshot_carries_the_app_language(self):
        source = (ROOT / "src" / "StudyLife.App" / "Services" / "HomeWidgetSnapshot.cs").read_text(encoding="utf-8")
        self.assertIn('json.WriteString("language", LocalDate.Language);', source)
        reader = NATIVE / "shared" / "Sources" / "StudySnapshot" / "StudySnapshotStore.swift"
        self.assertIn("var language: String?", reader.read_text(encoding="utf-8"))


class SiriPhraseTests(unittest.TestCase):
    """The spoken trigger phrases of the App Shortcuts (English, inline in the provider; the other languages are
    `<lang>.lproj/AppShortcuts.strings`)."""

    SHORTCUT = re.compile(r"AppShortcut\(intent: (\w+)\(\), phrases: \[(.*?)\]\)", re.S)
    APP_NAME = BACKSLASH + "(.applicationName)"

    def shortcuts(self) -> dict:
        found = {
            intent: re.findall(SWIFT_LITERAL, body)
            for intent, body in self.SHORTCUT.findall(SHORTCUTS_FILE.read_text(encoding="utf-8"))
        }
        self.assertEqual(len(found), 4, "expected the four App Shortcuts")
        return found

    def test_every_phrase_names_the_app_exactly_once(self):
        for intent, phrases in self.shortcuts().items():
            for phrase in phrases:
                with self.subTest(intent=intent, phrase=phrase):
                    self.assertEqual(phrase.count(self.APP_NAME), 1)

    def test_no_phrase_is_listed_twice_or_shared_between_shortcuts(self):
        seen = {}
        for intent, phrases in self.shortcuts().items():
            for phrase in phrases:
                with self.subTest(intent=intent, phrase=phrase):
                    self.assertNotIn(phrase.lower(), seen, f"also used by {seen.get(phrase.lower())}")
                seen[phrase.lower()] = intent

    def test_every_shortcut_has_several_english_variants_and_no_german_inline(self):
        english = re.compile(r"^(start|begin|launch|open|what|how|check|show|my|today|this|study)\b", re.I)
        for intent, phrases in self.shortcuts().items():
            with self.subTest(intent=intent):
                self.assertGreaterEqual(len(phrases), 8)
                self.assertEqual([], [p for p in phrases if not english.match(p)])


class LiveActivityFormatTests(unittest.TestCase):
    """A paused timer shows the frozen remainder in the shape Text(timerInterval:) uses while it runs."""

    def test_the_paused_remainder_switches_to_hours_like_the_running_countdown(self):
        source = (NATIVE / "ios-liveactivity" / "Widget" / "StudyLifeWidgets.swift").read_text(encoding="utf-8")
        self.assertIn('String(format: "%d:%02d:%02d", total / 3600', source)
        self.assertIn("if total >= 3600", source)


if __name__ == "__main__":
    unittest.main()

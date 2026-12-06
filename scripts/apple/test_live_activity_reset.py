"""Wiring of the Reset button on the focus timer's Live Activity - run with
`python3 -m unittest discover -s scripts/apple`.

Reset is a second LiveActivityIntent next to pause/resume. It runs in the app process, reaches
the .NET TimerService through the intent hub and a C callback, and must do what Reset does on the
focus page. Swift cannot be compiled here (test-ios in ci-cd.yml builds it), so these checks pin
the pieces that have to stay connected: intent, hub, bridge function, P/Invoke, coordinator,
the two places in the views, the accessibility label and the strings.
"""

import re
import unittest

import test_localization as loc

NATIVE = loc.NATIVE
ROOT = loc.ROOT
INTENT_FILE = loc.INTENT_FILE
BRIDGE = NATIVE / "ios-liveactivity" / "LiveActivityBridge.swift"
VIEWS = NATIVE / "ios-liveactivity" / "Widget" / "StudyLifeWidgets.swift"
FACADE = ROOT / "src" / "StudyLife.App" / "Services" / "TimerLiveActivity.cs"
KEY = "Reset focus timer"


def read(path):
    return path.read_text(encoding="utf-8")


def code(path):
    """The file without // comments (so the wiring is not satisfied by a comment)."""
    return "\n".join(line.split("//")[0] for line in read(path).splitlines())


def block(text, start, end):
    """The slice of text from the first `start` to the next `end` after it."""
    first = text.index(start)
    return text[first:text.index(end, first)]


class IntentTests(unittest.TestCase):
    def test_reset_is_a_live_activity_intent_that_calls_the_hub(self):
        text = code(INTENT_FILE)
        intent = block(text, "struct StudyLifeTimerResetIntent", "\n}")
        self.assertIn(": LiveActivityIntent", intent)
        self.assertIn("StudyLifeTimerIntentHub.invokeReset()", intent)
        self.assertIn("isDiscoverable: Bool = false", intent)
        self.assertIn(f'LocalizedStringResource = "{KEY}"', intent)

    def test_toggle_intent_is_untouched(self):
        toggle = block(code(INTENT_FILE), "struct StudyLifeTimerToggleIntent", "\n}")
        self.assertIn("StudyLifeTimerIntentHub.invokeToggle()", toggle)
        self.assertNotIn("invokeReset", toggle)

    def test_hub_buffers_a_press_that_arrives_before_dotnet_registered(self):
        text = code(INTENT_FILE)
        self.assertIn("static var resetHandler: (@convention(c) () -> Void)?", text)
        self.assertIn("static var pendingReset = false", text)
        self.assertRegex(text, r"if let handler = resetHandler \{ handler\(\) \} else \{ pendingReset = true \}")


class BridgeTests(unittest.TestCase):
    def test_the_c_function_registers_the_handler_and_replays_a_buffered_press(self):
        text = code(BRIDGE)
        function = block(text, '@_cdecl("slla_set_reset_handler")', "\n}")
        self.assertIn("StudyLifeTimerIntentHub.resetHandler = handler", function)
        self.assertIn("pendingReset", function)
        self.assertIn("handler?()", function)


class DotNetWiringTests(unittest.TestCase):
    def setUp(self):
        self.text = code(FACADE)

    def test_pinvoke_matches_the_swift_function(self):
        self.assertIn('private static extern unsafe void slla_set_reset_handler(delegate* unmanaged<void> handler);', self.text)
        self.assertIn("slla_set_reset_handler(&OnNativeReset)", self.text)
        self.assertIn("private static void OnNativeReset() => ResetRequested?.Invoke();", self.text)

    def test_the_coordinator_subscribes_and_unsubscribes(self):
        # The Live Activity adapter registers the native callback and forwards its event; the coordinator
        # subscribes to the port (ITimerLiveCard), the same for the Android notification.
        adapter = block(self.text, "public sealed class LiveActivityTimerCard", "public static class TimerLiveCards")
        self.assertIn("TimerLiveActivity.RegisterResetHandler();", adapter)
        self.assertIn("add => TimerLiveActivity.ResetRequested += value;", adapter)
        self.assertIn("remove => TimerLiveActivity.ResetRequested -= value;", adapter)
        self.assertIn("_card.ResetRequested += HandleResetRequested;", self.text)
        self.assertIn("_card.ResetRequested -= HandleResetRequested;", self.text)

    def test_reset_reuses_the_timer_service_reset_and_has_no_second_implementation(self):
        handler = block(self.text, "private void HandleResetRequested()", "private void HandleTick")
        self.assertIn("_timer.Reset();", handler)
        # Without a loaded timer the card and the server token are cleaned up directly.
        self.assertIn("_card.End();", handler)
        self.assertIn("DeleteTokenOnServer();", handler)
        # No own state handling: that is TimerService's job (the focus page calls the same method).
        for forbidden in (".Stop()", ".Pause()", ".Start()", "PutAsJsonAsync"):
            self.assertNotIn(forbidden, handler)


class ViewTests(unittest.TestCase):
    def setUp(self):
        self.text = code(VIEWS)

    def test_both_the_lock_screen_and_the_expanded_island_have_the_button_before_the_toggle(self):
        lock = block(self.text, "private struct LockScreenView", "private struct CountdownText")
        expanded = block(self.text, "DynamicIslandExpandedRegion(.bottom)", "} compactLeading:")
        for name, part in (("lock screen", lock), ("expanded Dynamic Island", expanded)):
            with self.subTest(view=name):
                reset = part.index("Button(intent: StudyLifeTimerResetIntent())")
                self.assertLess(reset, part.index("Button(intent: StudyLifeTimerToggleIntent())"))
                self.assertEqual(part.count("StudyLifeTimerResetIntent()"), 1)
                # An icon-only control: the Label's title is the spoken name (see test_accessible_presentation.py).
                self.assertIn('Label(String(localized: "Reset focus timer"), systemImage: "arrow.counterclockwise")', part)

    def test_the_button_is_not_in_the_compact_or_minimal_island(self):
        # The timer's activity is the last dynamicIsland in the file's first half; its compact and minimal
        # views follow its expanded bottom region, up to the PhaseProgress helper.
        timer = block(self.text, "struct StudyLifeTimerLiveActivity", "private struct PhaseProgress")
        compact = timer[timer.index("} compactLeading:"):]
        self.assertNotIn("StudyLifeTimerResetIntent", compact)

    def test_the_button_is_only_offered_on_ios_17(self):
        for match in re.finditer(r"Button\(intent: StudyLifeTimerResetIntent\(\)\)", self.text):
            self.assertIn("#available(iOS 17.0, *)", self.text[max(0, match.start() - 120):match.start()])

    def test_the_lock_screen_hides_it_with_the_stale_card(self):
        lock = block(self.text, "private struct LockScreenView", "private struct CountdownText")
        self.assertLess(lock.index("if isStale"), lock.index("StudyLifeTimerResetIntent"))


class StringTests(unittest.TestCase):
    def test_the_label_is_translated_into_every_app_language(self):
        entry = loc.load_catalog(loc.WIDGETS)[KEY]["localizations"]
        languages = set(loc.translated_languages(loc.INFO_PLISTS[0])) - {"en"}
        self.assertEqual(languages - set(entry), set(), "languages without a translation")
        for language in languages:
            with self.subTest(language=language):
                self.assertTrue(loc.variant_values(entry[language])[0].strip())

    def test_the_app_process_has_the_german_intent_title(self):
        self.assertIn(KEY, loc.intent_strings(loc.APP_STRINGS))


if __name__ == "__main__":
    unittest.main()

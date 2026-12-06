"""Source pins for the accessibility of the app shell - run with `python3 -m unittest discover -s scripts/apple`.

The shell's iOS code cannot be compiled here (the iOS jobs in ci-cd.yml do that), so these checks keep the
wiring that the unit tests of StudyLife.App.Core cannot see:

* index.html loads the client's js/text-size.js in <head> before the first stylesheet (the client's contract),
  and the iOS web view reports Dynamic Type through DynamicTypeScale; Android reports its own scale the same way
  (AndroidTextScale, with the WebView's TextZoom pinned at 100 so the two cannot add up),
* the hardware arrow keys are handed to HardwareArrowKeys together with the VoiceOver / Switch Control state,
* the error bar is a role=alert region with a real, named Dismiss button and a visible focus style,
* the first-run server field has no aria-label next to its visible label, and a role=status line,
* the shell background is theme aware everywhere it is set, with the same two values as ShellColors.

No Xcode is needed.
"""

import re
import unittest

import test_localization as loc

ROOT = loc.ROOT
APP = ROOT / "src" / "StudyLife.App"
CORE = ROOT / "src" / "StudyLife.App.Core"


def read(path):
    return path.read_text(encoding="utf-8")


INDEX = read(APP / "wwwroot" / "index.html")
SHELL_CSS = read(APP / "wwwroot" / "css" / "native-shell.css")
MAUI_PROGRAM = read(APP / "MauiProgram.cs")
APP_ROOT = read(APP / "Components" / "AppRoot.razor")


class TextSizeTests(unittest.TestCase):
    def test_text_size_script_comes_before_the_stylesheets(self):
        script = INDEX.index('<script src="js/text-size.js"></script>')
        self.assertLess(script, INDEX.index('<link rel="stylesheet"'))
        self.assertLess(script, INDEX.index("</head>"))

    def test_ios_reports_dynamic_type_through_the_table_in_core(self):
        handler = read(APP / "Platforms" / "iOS" / "WebViewTextScale.cs")
        self.assertIn("DynamicTypeScale.ScriptFor(Current)", handler)
        self.assertIn("UIApplication.ContentSizeCategoryChangedNotification", handler)
        self.assertRegex(MAUI_PROGRAM, r"WebViewTextScale\.Install\(handler\.PlatformView\)")
        self.assertIn("WebViewTextScale.Current", APP_ROOT)

    def test_android_reports_its_scale_like_ios_and_pins_the_webview_zoom(self):
        adapter = read(APP / "Platforms" / "Android" / "WebViewTextScale.cs")
        self.assertIn("Settings.TextZoom = AndroidTextScale.WebViewTextZoomPercent", adapter)
        self.assertIn("DynamicTypeScale.ScriptFor(factor)", adapter)
        self.assertIn("WebViewTextScale.Install(handler.PlatformView);", MAUI_PROGRAM)
        self.assertNotIn("setSystemTextScale", read(APP / "wwwroot" / "js" / "native-bridge.js"))

    def test_only_the_platform_adapters_and_the_root_component_call_the_client(self):
        for path in APP.rglob("*.cs"):
            if path.name == "WebViewTextScale.cs": continue  # the iOS and Android adapters name the client function
            code = read(path)
            self.assertNotIn("setSystemTextScale", code.replace("WebViewTextScale", ""), path.name)


class SystemTextSizeOnlyTests(unittest.TestCase):
    """The text size is the system's alone in the iOS and Android apps: no in-app picker, no stored choice."""

    def test_the_platform_tells_the_client_to_hide_the_picker_through_the_core_policy(self):
        platform = read(APP / "Services" / "AppClientPlatform.cs")
        self.assertIn("public bool TextSizeFromSystem => TextSizePolicy.FromSystem(Name);", platform)
        policy = read(CORE / "TextSizePolicy.cs")
        self.assertIn('platformName is "ios" or "android"', policy)

    def test_a_stored_choice_is_cleared_at_start_before_the_system_scale_is_reported(self):
        self.assertIn('JS.InvokeVoidAsync("applyTextSize", TextSizePolicy.SystemKey)', APP_ROOT)
        self.assertLess(APP_ROOT.index("await ClearStoredTextSizeAsync();"),
                        APP_ROOT.index("await ApplySystemTextScaleAsync();"))
        self.assertIn('SystemKey = "system"', read(CORE / "TextSizePolicy.cs"))

    def test_the_shell_never_hides_the_picker_with_css(self):
        self.assertNotIn("text-size", SHELL_CSS)

    def test_the_cap_is_the_clients_200_percent_on_both_platforms(self):
        self.assertIn("public const double Maximum = 2.0;", read(CORE / "DynamicTypeScale.cs"))
        self.assertIn("public const double Maximum = DynamicTypeScale.Maximum;", read(CORE / "AndroidTextScale.cs"))


class NoZoomTests(unittest.TestCase):
    def test_index_html_carries_the_viewport_of_the_core_policy(self):
        content = re.search(r'public const string Content = "([^"]+)";', read(CORE / "ViewportPolicy.cs")).group(1)
        metas = re.findall(r'<meta name="viewport" content="([^"]*)"', INDEX)
        self.assertEqual([content], metas)
        self.assertIn("user-scalable=no", content)
        self.assertIn("maximum-scale=1.0", content)

    def test_ios_fixes_the_scroll_view_zoom_and_keeps_the_viewport_limits(self):
        self.assertIn("ScrollView.MinimumZoomScale = (nfloat)ViewportPolicy.FixedZoomScale", MAUI_PROGRAM)
        self.assertIn("ScrollView.MaximumZoomScale = (nfloat)ViewportPolicy.FixedZoomScale", MAUI_PROGRAM)
        # pinchGestureRecognizer is nil once min == max zoom scale: never dereference it unconditionally
        # (the 1.18.0 launch crash).
        self.assertNotIn("PinchGestureRecognizer!", MAUI_PROGRAM)
        self.assertIn("PinchGestureRecognizer is { } pinch", MAUI_PROGRAM)
        for path in APP.rglob("*.cs"):
            self.assertNotIn("IgnoresViewportScaleLimits = true", read(path), path.name)

    def test_android_turns_support_zoom_off(self):
        bridge = read(APP / "Services" / "NativeBridge.cs")
        self.assertIn("Settings.SetSupportZoom(false)", bridge)
        self.assertIn("Settings.BuiltInZoomControls = false", bridge)
        self.assertRegex(MAUI_PROGRAM, r"NativeBridge\.DisableZoom\(\);")


class ArrowKeyTests(unittest.TestCase):
    def test_the_application_tells_the_decision_whether_assistive_technology_runs(self):
        text = read(APP / "Platforms" / "iOS" / "StudyAtriumApplication.cs")
        self.assertIn("ArrowKeys.Decide(presses, AssistiveTechActive)", text)
        self.assertIn("UIAccessibility.IsVoiceOverRunning", text)
        self.assertIn("UIAccessibility.IsSwitchControlRunning", text)


class ErrorBarTests(unittest.TestCase):
    def test_the_bar_is_an_alert_with_a_named_dismiss_button(self):
        bar = re.search(r'<div id="blazor-error-ui"[^>]*>.*?</div>', INDEX, re.S)
        self.assertIsNotNone(bar)
        self.assertIn('role="alert"', bar.group(0))
        self.assertRegex(bar.group(0), r'<button type="button" class="dismiss" aria-label="[^"]+">')
        self.assertNotIn('<a class="dismiss"', INDEX)

    def test_both_controls_have_a_focus_style(self):
        self.assertIn("#blazor-error-ui a:focus-visible", SHELL_CSS)
        self.assertIn("#blazor-error-ui .dismiss:focus-visible", SHELL_CSS)
        self.assertIn('href="css/native-shell.css"', INDEX)


class ServerFieldTests(unittest.TestCase):
    def test_the_visible_label_is_the_accessible_name(self):
        field = re.search(r'<input id="server-url".*?/>', APP_ROOT, re.S).group(0)
        self.assertNotIn("aria-label", field)
        self.assertRegex(APP_ROOT, r'<label class="ss-label" for="server-url">@T\.ServerUrlLabel</label>')

    def test_the_busy_state_has_a_status_line(self):
        self.assertRegex(APP_ROOT, r'role="status"[^>]*>@\(_checking \? T\.CheckingConnection : null\)')


class ThemeTests(unittest.TestCase):
    def hexes(self):
        core = read(CORE / "ShellColors.cs")
        dark = re.search(r"Dark \{ get; \} = new\(0x(..), 0x(..), 0x(..)\)", core).groups()
        light = re.search(r"Light \{ get; \} = new\(0x(..), 0x(..), 0x(..)\)", core).groups()
        return "#" + "".join(dark).lower(), "#" + "".join(light).lower()

    def test_every_place_that_sets_the_background_follows_the_appearance(self):
        dark, light = self.hexes()
        self.assertIn(f"{{AppThemeBinding Light={light}, Dark={dark}}}", read(APP / "MainPage.xaml"))
        helper = read(APP / "AppleShellBackground.cs")
        self.assertIn("UIColor.FromDynamicProvider", helper)
        self.assertIn("ShellColors.For(", helper)
        self.assertNotIn("FromRGB(0x0e, 0x0e, 0x0f)", helper + MAUI_PROGRAM)
        # One dynamic colour for every native surface: the web view takes it from the helper and never reads a
        # trait collection itself while it is built (no window yet: Unspecified, i.e. the light colour baked in).
        self.assertIn("AppleShellBackground.Dynamic", MAUI_PROGRAM)
        self.assertNotIn("ShellColors.For(", MAUI_PROGRAM)
        self.assertNotIn("traits.UserInterfaceStyle", MAUI_PROGRAM)
        self.assertIn("AppleShellBackground.Install()", MAUI_PROGRAM)
        # The UIWindow and the MainPage view are painted with it as soon as they exist.
        self.assertRegex(helper, r"WindowHandler\.Mapper\.AppendToMapping\([^)]*\(handler, window\)")
        self.assertRegex(helper, r"platformWindow\.BackgroundColor = Dynamic;")
        self.assertRegex(helper, r"PageHandler\.Mapper\.AppendToMapping\(")
        self.assertRegex(helper, r"platformView\.BackgroundColor = Dynamic;")
        self.assertIn(f'content="{light}" media="(prefers-color-scheme: light)"', INDEX)
        self.assertIn(f'content="{dark}" media="(prefers-color-scheme: dark)"', INDEX)
        self.assertRegex(SHELL_CSS, rf"\.native-boot \{{[^}}]*background: {light};")
        self.assertRegex(
            SHELL_CSS,
            rf'prefers-color-scheme: dark\) \{{\s*:root:not\(\[data-theme="light"\]\) \.native-boot \{{ background: {dark};',
        )
        self.assertIn(f':root[data-theme="dark"] .native-boot {{ background: {dark};', SHELL_CSS)

    def test_the_boot_placeholder_has_no_fixed_dark_inline_style(self):
        self.assertNotIn("background:#0e0e0f", INDEX)

    def test_the_values_are_the_clients_page_backgrounds(self):
        dark, light = self.hexes()
        self.assertEqual(("#0e0e0f", "#f4f2ee"), (dark, light))


if __name__ == "__main__":
    unittest.main()
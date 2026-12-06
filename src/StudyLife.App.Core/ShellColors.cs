namespace StudyLife.App.Core;

/// <summary>One colour as the three bytes the platforms want.</summary>
public readonly record struct ShellRgb(byte R, byte G, byte B)
{
    /// <summary>The colour as "#rrggbb", the form XAML, CSS and Android resources use.</summary>
    public string Hex => $"#{R:x2}{G:x2}{B:x2}";
}

/// <summary>
/// The background of everything the app draws itself before, around and under the web page: the
/// web view and its scroll view (visible before the first HTML frame and as overscroll), the page behind
/// it (MainPage.xaml) and the boot placeholder (wwwroot/index.html, css/native-shell.css). It follows the
/// system appearance, as the page does: the same two values as the client's <c>--bg</c> (css/base.css),
/// so no dark flash or dark bands show in light mode and no light ones in dark mode. The launch screen
/// follows the system appearance with the same two values: Resources (iOS, iPadOS, Mac Catalyst:
/// UILaunchScreen in the Info.plists and Launch.xcassets) and Platforms/Android/Resources (values and values-night
/// studylife_splash_background). The boot placeholder follows the appearance chosen in the app when there is
/// one (wwwroot/js/boot-theme.js sets html[data-theme]), else the system. scripts/apple tests keep every
/// place that repeats these values in step.
/// </summary>
public static class ShellColors
{
    /// <summary>The page background in dark mode (the client's dark <c>--bg</c>).</summary>
    public static ShellRgb Dark { get; } = new(0x0e, 0x0e, 0x0f);

    /// <summary>The page background in light mode (the client's light <c>--bg</c>).</summary>
    public static ShellRgb Light { get; } = new(0xf4, 0xf2, 0xee);

    /// <summary>The background for an appearance.</summary>
    public static ShellRgb For(bool dark) => dark ? Dark : Light;
}
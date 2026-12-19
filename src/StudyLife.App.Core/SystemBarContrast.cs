namespace StudyLife.App.Core;

/// <summary>
/// Which way the system bars (status bar, navigation bar) must draw their icons so they can be seen on the page
/// behind them. The page is edge to edge, so the bars sit on the page's own background, and that background is the
/// appearance the user chose in the app (Setup, Theme: System, Light or Dark; System follows the OS), not the OS
/// setting alone. The page is the one place that knows the effective appearance (wwwroot/js/system-bars.js reads
/// html[data-theme] and prefers-color-scheme) and reports it as the word "dark" or "light", together with the
/// choice ("dark", "light" or "system"); this type turns the reports into the decisions, so the platform code only
/// applies them.
/// </summary>
public static class SystemBarContrast
{
    /// <summary>Android: true when the bar icons must be dark (the page is light), false when they must be light
    /// (the page is dark), null when the report is not one of the two words (the bars are then left as they
    /// are).</summary>
    public static bool? DarkIconsFor(string? reportedAppearance) => reportedAppearance switch
    {
        "light" => true,
        "dark" => false,
        _ => null,
    };

    /// <summary>The page background of the light and dark appearance (css/base.css --bg; MainPage.xaml uses the same
    /// two values for the OS appearance).</summary>
    public const string LightPageBackground = "#f4f2ee";
    public const string DarkPageBackground = "#0e0e0f";

    /// <summary>Android: the colour of the native page behind the WebView. Since the WebView stays out of the
    /// navigation bar, that strip shows the native page, whose own background follows the OS appearance; it must
    /// follow the appearance the page reports instead. Null when the report is not one of the two words.</summary>
    public static string? PageBackgroundFor(string? reportedAppearance) => reportedAppearance switch
    {
        "light" => LightPageBackground,
        "dark" => DarkPageBackground,
        _ => null,
    };

    /// <summary>iOS: the status bar has no setting of its own that an existing MAUI page controller can be given,
    /// it takes its style from the window's appearance. True when the window must be dark, false when it must be
    /// light, null when it must follow the system again (the choice is "system", or not a known word). Only an
    /// explicit choice is forced: with "system" the window follows the OS, so the page's prefers-color-scheme
    /// keeps reporting the OS and an OS change reaches the page.</summary>
    public static bool? ForcedDarkWindowFor(string? chosenAppearance) => chosenAppearance switch
    {
        "dark" => true,
        "light" => false,
        _ => null,
    };
}

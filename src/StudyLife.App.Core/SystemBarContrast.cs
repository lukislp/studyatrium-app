namespace StudyLife.App.Core;

/// <summary>
/// Which way the system bars (status bar, navigation bar) must draw their icons so they can be seen on the page
/// behind them. The page is edge to edge, so the bars sit on the page's own background, and that background is the
/// appearance the user chose in the app (Setup, Theme: System, Light or Dark; System follows the OS), not the OS
/// setting alone. The page is the one place that knows the effective appearance (wwwroot/js/system-bars.js reads
/// html[data-theme] and prefers-color-scheme) and reports it as the word "dark" or "light"; this type turns the
/// report into the decision, so the platform code only applies it.
/// </summary>
public static class SystemBarContrast
{
    /// <summary>True when the bar icons must be dark (the page is light), false when they must be light (the page
    /// is dark), null when the report is not one of the two words (the bars are then left as they are).</summary>
    public static bool? DarkIconsFor(string? reportedAppearance) => reportedAppearance switch
    {
        "light" => true,
        "dark" => false,
        _ => null,
    };
}

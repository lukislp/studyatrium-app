namespace StudyLife.App.Core;

/// <summary>
/// Where a chart's text summary goes in the shared client (ChartFigure, studylife). Android's TalkBack
/// skips the cells of the hidden data table when a second hidden text sits next to it, so on Android the
/// summary moves into the table caption and TalkBack reads "Title. Summary" and then the cells. iOS keeps
/// the separate figcaption, so VoiceOver output is exactly as before; Mac Catalyst and Windows keep it too.
/// </summary>
public static class ChartTextPolicy
{
    /// <summary>True when the chart summary belongs into the table caption on this platform (the platform
    /// name of IClientPlatform: "ios", "android", "maccatalyst", "windows", "web"). Android only.</summary>
    public static bool SummaryInTableCaption(string platformName) => platformName == "android";
}

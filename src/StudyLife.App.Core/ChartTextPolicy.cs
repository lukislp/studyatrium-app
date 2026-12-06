namespace StudyLife.App.Core;

/// <summary>
/// Where a chart's text summary goes in the shared client (ChartFigure, studylife). On every platform except
/// Apple's the summary moves into the table caption: Android's TalkBack skips the cells of the hidden data
/// table when a second hidden text sits next to it, so it reads "Title. Summary" and then the cells. iOS and
/// Mac Catalyst keep the separate figcaption, so VoiceOver output is exactly as before.
/// </summary>
public static class ChartTextPolicy
{
    /// <summary>True when the chart summary belongs into the table caption on this platform (the platform
    /// name of IClientPlatform: "ios", "android", "maccatalyst", "windows", "web"). Every platform except
    /// the Apple ones ("ios", "maccatalyst").</summary>
    public static bool SummaryInTableCaption(string platformName) => platformName is not ("ios" or "maccatalyst");
}

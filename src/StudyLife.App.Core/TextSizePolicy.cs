namespace StudyLife.App.Core;

/// <summary>
/// Who decides the text size in the app. In the iOS and Android apps it is the system alone: Dynamic Type
/// on iOS (<see cref="DynamicTypeScale"/>) and the system font size on Android (<see cref="AndroidTextScale"/>).
/// There is no in-app picker: the shared client hides its "Text size" card when the platform says
/// <c>TextSizeFromSystem</c> (IClientPlatform, studylife), and the shell clears a choice an earlier version
/// stored, so the system size applies at once and cannot be overridden by something the user can no longer
/// see. The web keeps the picker; Mac Catalyst and Windows have no system text size to follow and keep it too.
/// </summary>
public static class TextSizePolicy
{
    /// <summary>The client's name for "no in-app choice" (js/text-size.js, <c>applyTextSize(key)</c>).</summary>
    public const string SystemKey = "system";

    /// <summary>True when the system alone decides the text size on this platform (the platform name of
    /// IClientPlatform: "ios", "android", "maccatalyst", "windows", "web").</summary>
    public static bool FromSystem(string platformName) => platformName is "ios" or "android";
}

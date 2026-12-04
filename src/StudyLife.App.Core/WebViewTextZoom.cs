namespace StudyLife.App.Core;

/// <summary>
/// The Android WebView's text zoom for the system font size. Android hands the user's font size over as
/// <c>Configuration.fontScale</c> (1.0 = normal); the WebView's own <c>Settings.TextZoom</c> is a percentage
/// (100 = normal). Setting it explicitly from the font scale makes "larger text" in the system settings reach
/// the Blazor UI the same way on every WebView version instead of depending on implicit behaviour.
/// Applied by the Android BlazorWebView mapper and again when the font scale changes while the app is open
/// (MainActivity handles that configuration change itself, so Blazor is not restarted).
/// This is Android's one mechanism for the system text size: the shell never calls the client's
/// setSystemTextScale there (iOS only, <see cref="DynamicTypeScale"/>), so the two cannot add up.
/// </summary>
public static class WebViewTextZoom
{
    /// <summary>Normal size, the WebView default.</summary>
    public const int Normal = 100;

    /// <summary>Smallest zoom applied: the system's own font scale does not go below 0.85, this is a safety net.</summary>
    public const int Minimum = 50;

    /// <summary>Largest zoom applied: 200 %, the same cap as the client's setSystemTextScale (studylife #705, see
    /// <see cref="DynamicTypeScale.Maximum"/>). The system offers up to 2.0, accessibility tools can go further;
    /// the layouts are built to reflow up to 200 % and no further.</summary>
    public const int Maximum = 200;

    /// <summary>The WebView text zoom in percent for a system font scale. An unusable value (zero, negative,
    /// NaN, infinity) leaves the text at normal size.</summary>
    public static int FromFontScale(float fontScale)
    {
        if (!float.IsFinite(fontScale) || fontScale <= 0f) return Normal;
        var percent = (int)Math.Round(fontScale * 100f, MidpointRounding.AwayFromZero);
        return Math.Clamp(percent, Minimum, Maximum);
    }
}
namespace StudyLife.App.Core;

/// <summary>
/// The Android system font size for the page, the counterpart of <see cref="DynamicTypeScale"/> on iOS.
/// Like iOS, Android reports the size to the shared client (<c>setSystemTextScale(factor)</c>, js/text-size.js),
/// which scales its rem based layout, so text and layout widths (calendar hour column, sidebar) grow together.
/// The WebView's own text zoom is therefore pinned at <see cref="WebViewTextZoomPercent"/> (100): left at its
/// default (system font scale) it would enlarge only the text, not the layout, and the text would overflow
/// (cut-off hour labels, a brand wider than the sidebar), or be scaled twice.
/// The factor is the ratio of a scaled to an unscaled body text size, which also covers the non-linear font
/// scaling of Android 14+ (where <c>Configuration.fontScale</c> alone no longer tells the size of body text).
/// </summary>
public static class AndroidTextScale
{
    /// <summary>The WebView text zoom in percent: always normal, the page scales itself.</summary>
    public const int WebViewTextZoomPercent = 100;

    /// <summary>The factor of the default size, and of anything unusable.</summary>
    public const double Normal = 1.0;

    /// <summary>Smallest factor reported: the client's lower limit (0.75).</summary>
    public const double Minimum = 0.75;

    /// <summary>Largest factor reported: the client's 200 % (<see cref="DynamicTypeScale.Maximum"/>), the same on iOS.</summary>
    public const double Maximum = DynamicTypeScale.Maximum;

    /// <summary>The factor from a text size in pixels as the system scales it (sp to px) and the same size
    /// unscaled (dp to px). Unusable values leave the text at normal size; the result stays in
    /// <see cref="Minimum"/> .. <see cref="Maximum"/>.</summary>
    public static double FromSizes(double scaledPixels, double unscaledPixels)
    {
        if (!double.IsFinite(scaledPixels) || !double.IsFinite(unscaledPixels)
            || scaledPixels <= 0 || unscaledPixels <= 0) return Normal;
        return Clamp(scaledPixels / unscaledPixels);
    }

    /// <summary>The factor from <c>Configuration.fontScale</c>, for a platform that cannot measure body text.</summary>
    public static double FromFontScale(double fontScale) =>
        double.IsFinite(fontScale) && fontScale > 0 ? Clamp(fontScale) : Normal;

    private static double Clamp(double factor) => Math.Round(Math.Clamp(factor, Minimum, Maximum), 3);
}

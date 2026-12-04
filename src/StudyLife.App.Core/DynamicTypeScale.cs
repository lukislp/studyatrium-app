using System.Globalization;

namespace StudyLife.App.Core;

/// <summary>
/// The iOS "preferred content size" the user chose (Settings > Display &amp; Brightness > Text Size, or
/// Accessibility > Display &amp; Text Size > Larger Text), in the order UIKit lists them. The platform maps
/// UIContentSizeCategory onto this one-to-one; <see cref="Unspecified"/> is what UIKit reports when it does
/// not know.
/// </summary>
public enum ContentSizeCategory
{
    Unspecified,
    ExtraSmall,
    Small,
    Medium,
    Large,
    ExtraLarge,
    ExtraExtraLarge,
    ExtraExtraExtraLarge,
    AccessibilityMedium,
    AccessibilityLarge,
    AccessibilityExtraLarge,
    AccessibilityExtraExtraLarge,
    AccessibilityExtraExtraExtraLarge,
}

/// <summary>
/// Dynamic Type for the WebView. A WKWebView ignores the system text size, so the iOS shell reports it
/// to the page through the shared client's contract (studylife js/text-size.js, "Text size" in its
/// docs/ARCHITECTURE.md): <c>setSystemTextScale(factor)</c> sets <c>--text-scale-system</c> on &lt;html&gt;,
/// and the page's root font size is 93.75 % times that factor. The factor is relative to the "Large"
/// category (the iOS default), which is 1. The client clamps whatever it receives to 0.75 .. 2 (200 %,
/// the largest size its layouts are built to reflow at). The app offers no in-app text size picker: the
/// system size is the only one, and a choice stored by an earlier version is cleared at start
/// (<see cref="TextSizePolicy"/>).
///
/// The factors are the ratios of Apple's "body" text style sizes (UIFont.TextStyle.body, in points:
/// 14, 15, 16, 17, 19, 21, 23, 28, 33, 40, 47, 53) to the Large size of 17, rounded to two places, so
/// text in the page grows in step with text in native iOS screens. Everything from AX3 up (2.35, 2.76,
/// 3.12 by that ratio) is held at the client's upper limit of 2.
///
/// <code>
/// category                          body pt  factor
/// ExtraSmall                           14     0.82
/// Small                                15     0.88
/// Medium                               16     0.94
/// Large (default)                      17     1.00
/// ExtraLarge                           19     1.12
/// ExtraExtraLarge                      21     1.24
/// ExtraExtraExtraLarge                 23     1.35
/// AccessibilityMedium  (AX1)           28     1.65
/// AccessibilityLarge   (AX2)           33     1.94
/// AccessibilityExtraLarge (AX3)        40     2.00 (2.35 clamped)
/// AccessibilityExtraExtraLarge (AX4)   47     2.00 (2.76 clamped)
/// AccessibilityExtraExtraExtraLarge (AX5) 53  2.00 (3.12 clamped)
/// </code>
///
/// Android does not use this: its WebView follows the system font size through Settings.TextZoom
/// (<see cref="WebViewTextZoom"/>), and the shell never calls setSystemTextScale there, so the two
/// mechanisms cannot add up.
/// </summary>
public static class DynamicTypeScale
{
    /// <summary>The factor of the default category, and of anything not known.</summary>
    public const double Normal = 1.0;

    /// <summary>The largest factor the client accepts (it clamps to this, studylife #705).</summary>
    public const double Maximum = 2.0;

    /// <summary>The page's text scale for a content size category. An unknown or unspecified category
    /// leaves the text at normal size.</summary>
    public static double FactorFor(ContentSizeCategory category) => category switch
    {
        ContentSizeCategory.ExtraSmall => 0.82,
        ContentSizeCategory.Small => 0.88,
        ContentSizeCategory.Medium => 0.94,
        ContentSizeCategory.Large => 1.00,
        ContentSizeCategory.ExtraLarge => 1.12,
        ContentSizeCategory.ExtraExtraLarge => 1.24,
        ContentSizeCategory.ExtraExtraExtraLarge => 1.35,
        ContentSizeCategory.AccessibilityMedium => 1.65,
        ContentSizeCategory.AccessibilityLarge => 1.94,
        ContentSizeCategory.AccessibilityExtraLarge => Maximum,
        ContentSizeCategory.AccessibilityExtraExtraLarge => Maximum,
        ContentSizeCategory.AccessibilityExtraExtraExtraLarge => Maximum,
        _ => Normal,
    };

    /// <summary>The category named by what UIKit reports. The platform hands over the string form of
    /// <c>UIApplication.PreferredContentSizeCategory</c>, which is either UIKit's own identifier
    /// ("UICTContentSizeCategoryXL", "UICTContentSizeCategoryAccessibilityM") or the .NET enum member name
    /// ("ExtraLarge", "AccessibilityMedium"); both are understood, case-insensitively. Anything else is
    /// <see cref="ContentSizeCategory.Unspecified"/>.</summary>
    public static ContentSizeCategory Parse(string? name)
    {
        const string UiKitPrefix = "UICTContentSizeCategory";
        var key = (name ?? "").Trim();
        if (key.StartsWith(UiKitPrefix, StringComparison.OrdinalIgnoreCase)) key = key[UiKitPrefix.Length..];
        return key.ToLowerInvariant() switch
        {
            "xs" or "extrasmall" => ContentSizeCategory.ExtraSmall,
            "s" or "small" => ContentSizeCategory.Small,
            "m" or "medium" => ContentSizeCategory.Medium,
            "l" or "large" => ContentSizeCategory.Large,
            "xl" or "extralarge" => ContentSizeCategory.ExtraLarge,
            "xxl" or "extraextralarge" => ContentSizeCategory.ExtraExtraLarge,
            "xxxl" or "extraextraextralarge" => ContentSizeCategory.ExtraExtraExtraLarge,
            "accessibilitym" or "accessibilitymedium" => ContentSizeCategory.AccessibilityMedium,
            "accessibilityl" or "accessibilitylarge" => ContentSizeCategory.AccessibilityLarge,
            "accessibilityxl" or "accessibilityextralarge" => ContentSizeCategory.AccessibilityExtraLarge,
            "accessibilityxxl" or "accessibilityextraextralarge" => ContentSizeCategory.AccessibilityExtraExtraLarge,
            "accessibilityxxxl" or "accessibilityextraextraextralarge" => ContentSizeCategory.AccessibilityExtraExtraExtraLarge,
            _ => ContentSizeCategory.Unspecified,
        };
    }

    /// <summary>The script that reports a factor to the page. It does nothing when the page has not loaded
    /// js/text-size.js (yet), so it is safe at any moment. The number is written with the invariant
    /// culture (a decimal point, whatever the device's region), and an unusable factor is reported as
    /// the normal one, which the client treats as a reset to its default.</summary>
    public static string ScriptFor(double factor)
    {
        var usable = double.IsFinite(factor) && factor > 0 ? factor : Normal;
        var number = usable.ToString("0.###", CultureInfo.InvariantCulture);
        return $"typeof setSystemTextScale === 'function' && setSystemTextScale({number});";
    }

    /// <summary>The script for a category: <see cref="ScriptFor(double)"/> of its <see cref="FactorFor"/>.</summary>
    public static string ScriptFor(ContentSizeCategory category) => ScriptFor(FactorFor(category));
}
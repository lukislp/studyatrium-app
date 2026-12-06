using Android.Content;
using Android.Content.Res;
using Android.Util;
using AndroidWebView = Android.Webkit.WebView;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// The system font size for the WebView (Android), the counterpart of the iOS WebViewTextScale. The WebView's
/// own text zoom is pinned at 100 % and the size is reported to the page instead: <c>setSystemTextScale(factor)</c>
/// of the shared client (js/text-size.js), which scales its rem based layout, so layout widths grow with the text.
/// With the WebView's default zoom (system font scale) only the text grew and overflowed its columns.
/// How the factor is measured and capped is decided in StudyLife.App.Core.AndroidTextScale.
///
/// The factor reaches the page when the web view is created (usually before the page has loaded, so that call
/// finds no function and does nothing), at the start of the root component (AppRoot, via <see cref="Current"/>,
/// also after every reload) and whenever the font size changes while the app is open (MainActivity handles
/// that configuration change itself, so Blazor is not restarted).
/// </summary>
internal static class WebViewTextScale
{
    private const float ProbeSp = 16f;
    private static WeakReference<AndroidWebView>? _webView;

    /// <summary>The page's text scale for the font size set right now.</summary>
    public static double Current => For(global::Android.App.Application.Context);

    /// <summary>The scale in the given configuration (the one that just changed).</summary>
    public static double For(Configuration configuration) =>
        global::Android.App.Application.Context is { } context
            ? For(context.CreateConfigurationContext(configuration))
            : AndroidTextScale.Normal;

    private static double For(Context? context)
    {
        var metrics = context?.Resources?.DisplayMetrics;
        if (metrics is null) return AndroidTextScale.Normal;
        // 16 sp as the system scales it (Android 14+ non-linearly) against 16 dp, the unscaled size.
        var scaled = TypedValue.ApplyDimension(ComplexUnitType.Sp, ProbeSp, metrics);
        var unscaled = TypedValue.ApplyDimension(ComplexUnitType.Dip, ProbeSp, metrics);
        return AndroidTextScale.FromSizes(scaled, unscaled);
    }

    /// <summary>Remembers the web view, pins its text zoom at 100 % and reports the current scale.</summary>
    public static void Install(AndroidWebView webView)
    {
        _webView = new WeakReference<AndroidWebView>(webView);
        if (webView.Settings is not null) webView.Settings.TextZoom = AndroidTextScale.WebViewTextZoomPercent;
        Apply(Current);
    }

    /// <summary>Reports a scale to the page (safe at any moment: a page without text-size.js ignores it).</summary>
    public static void Apply(double factor) => Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_webView is null || !_webView.TryGetTarget(out var webView)) return;
        webView.EvaluateJavascript(DynamicTypeScale.ScriptFor(factor), null);
    });
}

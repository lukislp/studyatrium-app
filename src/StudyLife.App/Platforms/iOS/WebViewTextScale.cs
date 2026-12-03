using Foundation;
using StudyLife.App.Core;
using StudyLife.App.Services;
using UIKit;
using WebKit;

namespace StudyLife.App;

/// <summary>
/// Dynamic Type for the WebView (iOS). A WKWebView does not follow the system text size, so this reports
/// it to the page: <c>setSystemTextScale(factor)</c> of the shared client (js/text-size.js), which sets
/// <c>--text-scale-system</c> on &lt;html&gt;. The in-app text size choice (<c>html[data-text-size]</c>) wins
/// over it inside the client; this class never reads or writes that choice. Which category gives which
/// factor is decided in StudyLife.App.Core.DynamicTypeScale; this class only asks UIKit and calls the page.
///
/// The factor reaches the page at three moments: when the web view is created (<see cref="Install"/>,
/// usually before the page has loaded, so that call finds no function and does nothing), at the start of
/// the root component (AppRoot, via <see cref="Current"/>, after the page's head script has run and again
/// after every reload), and live whenever the user changes the text size while the app is open
/// (UIApplication.ContentSizeCategoryChangedNotification), without a restart.
/// https://developer.apple.com/documentation/uikit/uicontentsizecategory/didchangenotification
/// </summary>
internal static class WebViewTextScale
{
    private static WeakReference<WKWebView>? _webView;
    private static NSObject? _observer;

    /// <summary>The page's text scale for the size the user has chosen right now.</summary>
    public static double Current => DynamicTypeScale.FactorFor(CurrentCategory);

    private static ContentSizeCategory CurrentCategory =>
        DynamicTypeScale.Parse(UIApplication.SharedApplication.PreferredContentSizeCategory.ToString());

    /// <summary>Remembers the web view and keeps it up to date from now on (once per process, however
    /// often the mapper runs).</summary>
    public static void Install(WKWebView webView)
    {
        _webView = new WeakReference<WKWebView>(webView);
        _observer ??= NSNotificationCenter.DefaultCenter.AddObserver(
            UIApplication.ContentSizeCategoryChangedNotification, _ => Apply());
        Apply();
    }

    private static void Apply() => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_webView is null || !_webView.TryGetTarget(out var webView)) return;
        webView.EvaluateJavaScript(DynamicTypeScale.ScriptFor(Current), (_, error) =>
        {
            if (error != null)
                DeveloperDiagnostics.Error("text_scale", "apply_failed", error.LocalizedDescription);
        });
    });
}
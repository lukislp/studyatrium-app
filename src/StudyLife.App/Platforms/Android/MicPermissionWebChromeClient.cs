using Android.Graphics;
using Android.OS;
using Android.Webkit;
using StudyLife.App.Core;
using AndroidView = Android.Views.View;
using AndroidWebView = Android.Webkit.WebView;

namespace StudyLife.App;

/// <summary>
/// Android's WebView denies every getUserMedia() request unless the app's WebChromeClient grants the web
/// view's PermissionRequest - needed for Notes' voice dictation (interop.js: startDictationRecording), the
/// counterpart of MicPermissionUIDelegate on iOS. MAUI's BlazorWebView already installs its own
/// WebChromeClient (internal BlazorWebChromeClient: opens target=_blank links outside the app, shows the
/// file chooser), so replacing it outright would silently break those. Instead this wraps it, the pattern
/// Microsoft's MAUI samples use for BlazorWebView permissions: only the permission callbacks are handled
/// here, every other callback is forwarded to the client that was installed before.
/// </summary>
internal sealed class MicPermissionWebChromeClient(WebChromeClient inner) : WebChromeClient
{
    /// <summary>The decision is MediaCapturePolicy's (only the microphone, only for the app's own page). When it
    /// allows the request, Android's runtime permission RECORD_AUDIO is asked for first (the system prompt, at most
    /// once per app run); if the user declines, the page gets a denial and shows its own message.</summary>
    public override void OnPermissionRequest(PermissionRequest? request)
    {
        if (request is null) return;
        var grant = MediaCapturePolicy.AndroidResourcesToGrant(
            request.Origin?.Scheme, request.Origin?.Host, request.GetResources() ?? []);
        if (grant.Count == 0)
        {
            Answer(request, null);
            return;
        }
        _ = GrantAfterRuntimePermissionAsync(request, [.. grant]);
    }

    // Set once the user declined the RECORD_AUDIO prompt in this app run (MediaCapturePolicy.AndroidMayAskForRuntimePermission).
    private static bool _declinedThisRun;

    private static async Task GrantAfterRuntimePermissionAsync(PermissionRequest request, string[] grant)
    {
        PermissionStatus status;
        try
        {
            Func<Task<PermissionStatus>> query = MediaCapturePolicy.AndroidMayAskForRuntimePermission(_declinedThisRun)
                ? Permissions.RequestAsync<Permissions.Microphone>
                : Permissions.CheckStatusAsync<Permissions.Microphone>;
            status = await MainThread.InvokeOnMainThreadAsync(query);
        }
        catch (Exception)
        {
            // No activity to show the prompt on, or the permission missing from the manifest: deny, never crash.
            status = PermissionStatus.Unknown;
        }
        var granted = status == PermissionStatus.Granted;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!granted) _declinedThisRun = true;
            Answer(request, granted ? grant : null);
        });
    }

    /// <summary>Grants <paramref name="grant"/>, or denies when it is null. The page may have cancelled the
    /// request while the system prompt was open (navigation, the dialog closed): answering it then is a no-op at
    /// best and throws at worst, so a failure here is ignored.</summary>
    private static void Answer(PermissionRequest request, string[]? grant)
    {
        try
        {
            if (grant is null) request.Deny();
            else request.Grant(grant);
        }
        catch (Java.Lang.Exception)
        {
        }
    }

    // Everything else: MAUI's own client (or whatever was installed before) keeps its behaviour.

    public override bool OnCreateWindow(AndroidWebView? view, bool isDialog, bool isUserGesture, Message? resultMsg) =>
        inner.OnCreateWindow(view, isDialog, isUserGesture, resultMsg);

    public override void OnCloseWindow(AndroidWebView? window) => inner.OnCloseWindow(window);

    public override bool OnShowFileChooser(AndroidWebView? webView, IValueCallback? filePathCallback,
        FileChooserParams? fileChooserParams) =>
        inner.OnShowFileChooser(webView, filePathCallback, fileChooserParams);

    public override bool OnJsAlert(AndroidWebView? view, string? url, string? message, JsResult? result) =>
        inner.OnJsAlert(view, url, message, result);

    public override bool OnJsConfirm(AndroidWebView? view, string? url, string? message, JsResult? result) =>
        inner.OnJsConfirm(view, url, message, result);

    public override bool OnJsPrompt(AndroidWebView? view, string? url, string? message, string? defaultValue,
        JsPromptResult? result) =>
        inner.OnJsPrompt(view, url, message, defaultValue, result);

    public override bool OnJsBeforeUnload(AndroidWebView? view, string? url, string? message, JsResult? result) =>
        inner.OnJsBeforeUnload(view, url, message, result);

    public override bool OnConsoleMessage(ConsoleMessage? consoleMessage) => inner.OnConsoleMessage(consoleMessage);

    public override void OnProgressChanged(AndroidWebView? view, int newProgress) =>
        inner.OnProgressChanged(view, newProgress);

    public override void OnReceivedTitle(AndroidWebView? view, string? title) => inner.OnReceivedTitle(view, title);

    public override void OnReceivedIcon(AndroidWebView? view, Bitmap? icon) => inner.OnReceivedIcon(view, icon);

    public override void OnRequestFocus(AndroidWebView? view) => inner.OnRequestFocus(view);

    public override void OnShowCustomView(AndroidView? view, ICustomViewCallback? callback) =>
        inner.OnShowCustomView(view, callback);

    public override void OnHideCustomView() => inner.OnHideCustomView();

    public override void OnGeolocationPermissionsShowPrompt(string? origin, GeolocationPermissions.ICallback? callback) =>
        inner.OnGeolocationPermissionsShowPrompt(origin, callback);

    public override void OnGeolocationPermissionsHidePrompt() => inner.OnGeolocationPermissionsHidePrompt();

    public override Bitmap? DefaultVideoPoster => inner.DefaultVideoPoster;

    public override AndroidView? VideoLoadingProgressView => inner.VideoLoadingProgressView;

    /// <summary>
    /// Wraps the web view's current WebChromeClient (MAUI's, set when the handler creates the platform view, so
    /// it is in place by the time the handler mapping in MauiProgram runs). Reading the current client needs
    /// Android 8 (API 26); on Android 7 the client is left alone, so dictation stays unavailable there rather
    /// than losing MAUI's file chooser and link handling.
    /// </summary>
    public static void Install(AndroidWebView webView)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        var current = webView.WebChromeClient;
        if (current is MicPermissionWebChromeClient) return;
        webView.SetWebChromeClient(new MicPermissionWebChromeClient(current ?? new WebChromeClient()));
    }
}

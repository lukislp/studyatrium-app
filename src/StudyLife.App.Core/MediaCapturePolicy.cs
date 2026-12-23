namespace StudyLife.App.Core;

/// <summary>
/// Who may use the microphone inside the app's web view. Only the app's own page, in its top frame, gets
/// it (Notes' voice dictation): an iframe or any other origin the web view may show (an embedded page, a
/// link that navigated inside the view) is denied without asking. Pure, so it is unit-tested; the
/// platform adapters (the Apple WKUIDelegate, the Android WebChromeClient) only pass the request's origin
/// and, where the platform has them, its frame and the requested resources in.
/// </summary>
public static class MediaCapturePolicy
{
    /// <summary>The origin BlazorWebView serves the app from on iOS and Mac Catalyst (app://0.0.0.1).</summary>
    public const string AppleAppScheme = "app";

    /// <summary>The origin BlazorWebView serves the app from on Android (https://0.0.0.1). MAUI only switches
    /// to 0.0.0.0 behind the AppContext switch BlazorWebView.AppHostAddressAlways0000, which the app does not
    /// set, so that host is denied like any other.</summary>
    public const string AndroidAppScheme = "https";

    public const string AppHost = "0.0.0.1";

    /// <summary>Android WebView's name of the microphone resource (PermissionRequest.RESOURCE_AUDIO_CAPTURE).
    /// A constant of the Android SDK, repeated here so the policy stays free of platform types.</summary>
    public const string AndroidAudioCaptureResource = "android.webkit.resource.AUDIO_CAPTURE";

    /// <summary>Apple: the request's origin and whether it comes from the top frame.</summary>
    public static bool MayCapture(string? scheme, string? host, bool isMainFrame) =>
        isMainFrame && IsAppOrigin(AppleAppScheme, scheme, host);

    /// <summary>
    /// Android: which of the requested web view resources to grant. Only the microphone, and only to the app's
    /// own origin (Android's PermissionRequest carries the requesting frame's origin, no frame flag). Every other
    /// resource (camera, protected media, MIDI) is left out, and an empty result means the request is denied.
    /// The Android runtime permission RECORD_AUDIO is asked for on top, by the platform adapter.
    /// </summary>
    public static IReadOnlyList<string> AndroidResourcesToGrant(string? scheme, string? host,
        IEnumerable<string?>? requestedResources) =>
        IsAppOrigin(AndroidAppScheme, scheme, host)
        && requestedResources is not null
        && requestedResources.Any(r => string.Equals(r, AndroidAudioCaptureResource, StringComparison.Ordinal))
            ? [AndroidAudioCaptureResource]
            : [];

    /// <summary>
    /// Android: whether the RECORD_AUDIO system prompt may be shown for a granted-by-policy request, or only the
    /// current state be read. At most once per app run, like the single prompt on iOS: when the user declined it,
    /// the page immediately tries its second way to listen (the browser's own speech recognition), which would
    /// otherwise put the same prompt up again right away. After a decline, the microphone comes back through the
    /// app's settings (or on the next app start).
    /// </summary>
    public static bool AndroidMayAskForRuntimePermission(bool declinedEarlierThisRun) => !declinedEarlierThisRun;

    private static bool IsAppOrigin(string appScheme, string? scheme, string? host) =>
        string.Equals(scheme, appScheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(host, AppHost, StringComparison.OrdinalIgnoreCase);
}

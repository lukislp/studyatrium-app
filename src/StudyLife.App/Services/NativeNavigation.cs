using System.Runtime.InteropServices;
using StudyLife.App.Core;

namespace StudyLife.App.Services;

/// <summary>
/// Receives the page an App Intent opened the app on (iOS): Siri's "Open focus timer" hands over from the
/// App Intents extension to <c>StudyLifeOpenFocusInAppIntent</c> (native/shared/Sources/OpenInAppIntents),
/// which the system runs in the app and which passes its destination name ("focus") through the Swift
/// bridge. The Swift side keeps a request that arrives before <see cref="Register"/> (cold start) and replays
/// it then. Which route a name leads to is <see cref="AppNavigationRequest"/>'s decision; this class only
/// carries it to <see cref="DeepLinkService"/>, which buffers it until Blazor is ready. Without the Swift
/// library (LIVE_ACTIVITY define missing, every other platform) it is a no-op.
/// </summary>
public static class NativeNavigation
{
#if LIVE_ACTIVITY && IOS
    private static DeepLinkService? _deepLinks;
#endif

    /// <summary>Registers the native callback - once, at app start (AppRoot).</summary>
    public static void Register(DeepLinkService deepLinks)
    {
#if LIVE_ACTIVITY && IOS
        _deepLinks = deepLinks;
        unsafe
        {
            try { slla_set_navigation_handler(&OnNativeNavigation); }
            catch { /* bridge unavailable - Siri's "Open focus timer" only opens the app */ }
        }
#endif
    }

#if LIVE_ACTIVITY && IOS
    [UnmanagedCallersOnly]
    private static unsafe void OnNativeNavigation(byte* destination)
    {
        var name = Marshal.PtrToStringUTF8((IntPtr)destination);
        if (AppNavigationRequest.FromDestination(name) is { } request)
            _deepLinks?.Dispatch(request.Route);
    }

    [DllImport("__Internal")]
    private static extern unsafe void slla_set_navigation_handler(delegate* unmanaged<byte*, void> handler);
#endif
}

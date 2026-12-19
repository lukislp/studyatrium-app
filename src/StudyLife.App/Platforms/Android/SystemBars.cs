using AndroidX.Core.View;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Colours the status bar and navigation bar icons so they can be seen on the page behind them. The page is edge to
/// edge and the icons default to white, which vanishes on a light page: the server and sign-in screens, and every
/// screen once the user chose Light in the app (the OS setting can say dark). The page reports its effective
/// appearance (wwwroot/js/system-bars.js -> NativeBridge.NativeSetSystemBars); the decision is
/// <see cref="SystemBarContrast"/>.
/// </summary>
internal static class SystemBars
{
    /// <summary>Applies a reported appearance ("dark" or "light") to the current activity's window. Anything else
    /// is ignored.</summary>
    public static void Apply(string? reportedAppearance)
    {
        if (SystemBarContrast.DarkIconsFor(reportedAppearance) is not { } darkIcons) return;
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is not { Window: { } window }) return;
            if (window.DecorView is not { } decor) return;
            var controller = WindowCompat.GetInsetsController(window, decor);
            if (controller is null) return;
            controller.AppearanceLightStatusBars = darkIcons;
            controller.AppearanceLightNavigationBars = darkIcons;
        });
    }
}

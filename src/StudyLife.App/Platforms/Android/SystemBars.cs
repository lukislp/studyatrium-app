using AndroidX.Core.View;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Colours the status bar and navigation bar icons so they can be seen on the page behind them, and the native page
/// behind the navigation bar to match the page. The page is edge to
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
            // Three-button navigation otherwise gets a light system scrim that ignores the icon colour set above.
            if (OperatingSystem.IsAndroidVersionAtLeast(29)) window.NavigationBarContrastEnforced = false;

            // The navigation bar strip shows the native page (the WebView stays out of it), whose background
            // otherwise follows the OS appearance, not the one chosen in the app.
            if (SystemBarContrast.PageBackgroundFor(reportedAppearance) is { } background
                && Microsoft.Maui.Controls.Application.Current?.Windows is { Count: > 0 } windows
                && windows[0].Page is { } page)
                page.BackgroundColor = Microsoft.Maui.Graphics.Color.FromArgb(background);
        });
    }
}

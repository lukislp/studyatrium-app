using StudyLife.App.Core;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// Colours the iPhone and iPad status bar so it can be seen on the page behind it. The page is edge to edge and the
/// status bar takes its content colour from the appearance of the window, which follows the OS: with the in-app
/// theme Light under a dark iOS appearance the clock and icons were white on the light page. The page reports what
/// the user chose (wwwroot/js/system-bars.js -> NativeBridge.NativeSetSystemBars); an explicit choice is forced on
/// the windows as their appearance, "system" gives them back to the OS (<see cref="SystemBarContrast"/>).
///
/// Side effect, by design: everything iOS draws for the window (keyboard, system alerts, share sheet, the dynamic
/// shell background of <see cref="AppleShellBackground"/>) follows the in-app theme too, as the page does.
/// </summary>
internal static class SystemBars
{
    /// <summary>Applies the choice ("dark", "light" or "system") to every window of the app.</summary>
    public static void Apply(string? chosenAppearance)
    {
        var style = SystemBarContrast.ForcedDarkWindowFor(chosenAppearance) switch
        {
            true => UIUserInterfaceStyle.Dark,
            false => UIUserInterfaceStyle.Light,
            null => UIUserInterfaceStyle.Unspecified,
        };
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            foreach (var scene in UIApplication.SharedApplication.ConnectedScenes)
                if (scene is UIWindowScene windowScene)
                    foreach (var window in windowScene.Windows)
                        window.OverrideUserInterfaceStyle = style;
        });
    }
}

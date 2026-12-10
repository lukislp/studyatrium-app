using CoreGraphics;
using StudyLife.App.Services;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// Mac part of the store screenshot mode (StoreScreenshotSession, README "App Store screenshots"): sets the window's
/// content to the size of the launch argument <c>--window WIDTHxHEIGHT</c>, so that the whole window has the 16:10
/// shape of the Mac App Store screenshots. A window scene only resizes through its size restrictions on Mac Catalyst,
/// so minimum and maximum are both set to the wanted size. Without a store screenshot plan (every other build and
/// start) this does nothing.
/// </summary>
internal static class MacStoreScreenshotWindow
{
    public static void Apply(Window window)
    {
        if (StoreScreenshotSession.Plan?.Window is not { } size)
            return;
        // The scene exists once the window is created; MAUI maps its own minimum size when the handler connects,
        // so the size is set again when the window is activated.
        window.Created += (_, _) => Resize(window, size);
        window.Activated += (_, _) => Resize(window, size);
    }

    private static void Resize(Window window, Core.StoreScreenshotWindow size)
    {
        if ((window.Handler?.PlatformView as UIWindow)?.WindowScene?.SizeRestrictions is not { } restrictions)
            return;
        var target = new CGSize(size.Width, size.Height);
        restrictions.MinimumSize = target;
        restrictions.MaximumSize = target;
    }
}

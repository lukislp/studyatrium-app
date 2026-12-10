using CoreGraphics;
using StudyLife.App.Services;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// Mac part of the store screenshot mode (StoreScreenshotSession, README "App Store screenshots"): sets the window's
/// content to the size of the launch argument <c>--window WIDTHxHEIGHT</c>, so that the whole window has the 16:10
/// shape of the Mac App Store screenshots, and puts it into the interface style of <c>--appearance dark|light</c>
/// (the title bar and the web view follow the window's style, not only the page). A window scene only resizes
/// through its size restrictions on Mac Catalyst, so minimum and maximum are both set to the wanted size. Without a store screenshot plan (every other build and
/// start) this does nothing.
/// </summary>
internal static class MacStoreScreenshotWindow
{
    public static void Apply(Window window)
    {
        if (StoreScreenshotSession.Plan is not { } plan || (plan.Window is null && plan.Dark is null))
            return;
        // The scene exists once the window is created; MAUI maps its own minimum size when the handler connects,
        // so the size is set again when the window is activated.
        window.Created += (_, _) => Configure(window, plan);
        window.Activated += (_, _) => Configure(window, plan);
    }

    private static void Configure(Window window, Core.StoreScreenshotPlan plan)
    {
        if (window.Handler?.PlatformView is not UIWindow platformWindow)
            return;
        if (plan.Dark is { } dark)
            platformWindow.OverrideUserInterfaceStyle = dark ? UIUserInterfaceStyle.Dark : UIUserInterfaceStyle.Light;
        if (plan.Window is { } size && platformWindow.WindowScene?.SizeRestrictions is { } restrictions)
        {
            var target = new CGSize(size.Width, size.Height);
            restrictions.MinimumSize = target;
            restrictions.MaximumSize = target;
        }
    }
}

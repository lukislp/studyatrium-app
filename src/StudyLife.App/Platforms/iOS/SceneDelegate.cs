using Foundation;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// The app's window scene delegate (Info.plist UIApplicationSceneManifest names it). Apps built with the iOS 27
/// SDK must use the scene life cycle or they are terminated at launch; MAUI's base class creates the window and
/// forwards the scene events to MAUI's lifecycle. This subclass adds the app's own entry points, all through
/// <see cref="AppEntryHandler"/>, which decides nothing itself either (StudyLife.App.Core.AppEntryRouter):
/// <list type="bullet">
/// <item>cold start: the URLs, user activities and the quick action in the connection options;</item>
/// <item>while running: opened URLs, continued user activities and quick actions.</item>
/// </list>
/// Anything that is not the app's goes on to MAUI's base implementation.
/// https://developer.apple.com/documentation/technotes/tn3187-migrating-to-the-uikit-scene-based-life-cycle
/// </summary>
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        // The window first, then the entry: DeepLinkService buffers the route until Blazor is ready.
        base.WillConnect(scene, session, connectionOptions);
        AppEntryHandler.Connect(connectionOptions);
    }

    public override bool OpenUrl(UIScene scene, NSSet<UIOpenUrlContext> urlContexts)
    {
        var handled = false;
        var others = new List<UIOpenUrlContext>();
        foreach (var context in urlContexts)
        {
            if (AppEntryHandler.Open(context.Url))
                handled = true;
            else
                others.Add(context);
        }

        // Only the URLs that are not the app's reach MAUI's handlers (the sign-in return among them).
        if (others.Count > 0)
            handled = base.OpenUrl(scene, new NSSet<UIOpenUrlContext>(others.ToArray())) || handled;
        return handled;
    }

    public override bool ContinueUserActivity(UIScene scene, NSUserActivity userActivity) =>
        AppEntryHandler.Continue(userActivity) || base.ContinueUserActivity(scene, userActivity);

    /// <summary>A quick action while the app runs (on a cold start it is in the connection options instead).
    /// MAUI 10.0.20, which the current workload set brings, has no such method on MauiUISceneDelegate; from MAUI
    /// 10.0.110 on the base class exports this selector as the virtual <c>PerformAction</c>, and this method
    /// becomes an override of it with the workload raise.</summary>
    [Export("windowScene:performActionForShortcutItem:completionHandler:")]
    public void PerformActionForShortcutItem(UIWindowScene windowScene, UIApplicationShortcutItem shortcutItem, Action<bool> completionHandler) =>
        completionHandler(AppEntryHandler.PerformQuickAction(shortcutItem));
}

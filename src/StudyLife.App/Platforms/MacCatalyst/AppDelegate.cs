using Foundation;
using StudyLife.App.Services;
using UIKit;

namespace StudyLife.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken)
        => ApnsTokenStore.SetToken(Convert.ToHexString(deviceToken.ToArray()).ToLowerInvariant());

    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void FailedToRegisterForRemoteNotifications(UIApplication application, NSError error)
        => ApnsTokenStore.SetFailed();
}

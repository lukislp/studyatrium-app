using CoreSpotlight;
using Foundation;
using StudyLife.App.Core;
using StudyLife.App.Services;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// The one iOS handler for what the system hands the app at an entry point: opened URLs (calendar files,
/// widget links), continued user activities (Spotlight) and home screen quick actions. SceneDelegate calls
/// it on a cold start (<see cref="Connect"/>, the scene's connection options) and while the app runs (its
/// callbacks); the decision is StudyLife.App.Core.AppEntryRouter's, this class only unpacks UIKit's types and
/// carries out the result. A false return means "not ours": the caller hands it on to MAUI.
/// <para>
/// With the scene life cycle (Info.plist UIApplicationSceneManifest, required for apps built with the iOS 27
/// SDK) UIKit no longer calls the app delegate for any of these, so the app delegate has no handler for them.
/// https://developer.apple.com/documentation/technotes/tn3187-migrating-to-the-uikit-scene-based-life-cycle
/// </para>
/// </summary>
internal static class AppEntryHandler
{
    /// <summary>Cold start: the URLs, user activities and the quick action the app was launched with. UIKit
    /// delivers them here only, not again through the scene delegate's callbacks. DeepLinkService keeps the
    /// route until Blazor is ready.</summary>
    public static void Connect(UISceneConnectionOptions options)
    {
        if (options.UrlContexts is { } urlContexts)
        {
            foreach (var context in urlContexts)
                Open(context.Url);
        }

        if (options.UserActivities is { } activities)
        {
            foreach (var activity in activities)
                Continue(activity);
        }

        if (options.ShortcutItem is { } shortcutItem)
            PerformQuickAction(shortcutItem);
    }

    /// <summary>An opened URL: a calendar file ("Open with StudyAtrium") or a widget link
    /// (<c>studylife://shortcut/&lt;destination&gt;</c>). Everything else, <c>studylife://auth</c> (the
    /// sign-in return) included, is not handled here.</summary>
    public static bool Open(NSUrl url) =>
        AppEntryRouter.FromUrl(url.IsFileUrl, url.Scheme, url.Host, url.Path) switch
        {
            AppEntryAction.ImportIcsFile file => ImportIcs(url, file.Path),
            AppEntryAction.Navigate navigate => Navigate(navigate.Route),
            _ => false,
        };

    /// <summary>A continued user activity: a tapped Spotlight item (SpotlightIndexer). Other activities are
    /// not handled here.</summary>
    public static bool Continue(NSUserActivity activity)
    {
        if (activity.ActivityType != CSSearchableItem.ActionType)
            return false;
        var identifier = activity.UserInfo?[CSSearchableItem.ActivityIdentifier] as NSString;
        return AppEntryRouter.FromSpotlightItem(identifier?.ToString()) is AppEntryAction.Navigate navigate
            && Navigate(navigate.Route);
    }

    /// <summary>A home screen quick action (Info.plist UIApplicationShortcutItems).</summary>
    public static bool PerformQuickAction(UIApplicationShortcutItem shortcutItem) =>
        AppEntryRouter.FromQuickAction(shortcutItem.Type) is AppEntryAction.Navigate navigate
        && Navigate(navigate.Route);

    /// <summary>A tap on a remote notification (UNNotificationDefaultActionIdentifier only): the destination
    /// name the notification service extension copied into the user info (<c>dest</c>). A notification without a
    /// known name, a local one (focus timer) included, leaves the app as it opens anyway.</summary>
    public static bool NotificationTap(string? destination) =>
        AppEntryRouter.FromNotificationTap(destination) is AppEntryAction.Navigate navigate
        && Navigate(navigate.Route);

    private static bool Navigate(string route)
    {
        DeepLinks?.Dispatch(route);
        return true;
    }

    /// <summary>Reads the file (a copy iOS handed the app, LSSupportsOpeningDocumentsInPlace is NO) once into
    /// the ICS intake and opens the calendar page, which starts the import review. A file over the calendar
    /// page's own upload limit is never read and counts as handled; an unreadable one is left to MAUI rather
    /// than crashing the app.</summary>
    private static bool ImportIcs(NSUrl url, string path)
    {
        try
        {
            var scoped = url.StartAccessingSecurityScopedResource();
            try
            {
                if (!IntakeLimits.FitsIcs(new System.IO.FileInfo(path).Length))
                    return true;
                NativeIcsIntake.SetPending(System.IO.Path.GetFileName(path), System.IO.File.ReadAllBytes(path));
            }
            finally
            {
                if (scoped) url.StopAccessingSecurityScopedResource();
            }
        }
        catch
        {
            return false;
        }

        return Navigate(AppEntryRouter.IcsImportRoute);
    }

    private static DeepLinkService? DeepLinks =>
        IPlatformApplication.Current?.Services.GetService<DeepLinkService>();
}

namespace StudyLife.App.Core;

/// <summary>
/// Decides what the app does with what the system hands it on iOS: an opened URL, a continued user activity
/// (Spotlight), a home screen quick action or a tap on a remote notification. The platform code (Platforms/iOS/AppEntryHandler.cs) only
/// unpacks UIKit's types into these plain values, carries out the <see cref="AppEntryAction"/> and hands
/// anything that yields null on to MAUI (for example <c>studylife://auth</c>, the sign-in return).
/// <para>
/// The same decision applies on a cold start (the scene's connection options) and while the app runs (the
/// scene delegate's callbacks), so both paths share it. Which page a destination name leads to stays with
/// <see cref="AppNavigationRequest"/>.
/// </para>
/// </summary>
public static class AppEntryRouter
{
    /// <summary>The page that picks up an opened calendar file.</summary>
    public const string IcsImportRoute = "/calendar";

    /// <summary>The list a tapped Spotlight course opens.</summary>
    public const string SpotlightCourseRoute = "/setup";

    /// <summary>The notes page: a tapped Spotlight note opens it with <c>?note=&lt;id&gt;</c>, any other item of
    /// the app without.</summary>
    public const string SpotlightNoteRoute = "/notes";

    private const string IcsExtension = ".ics";

    /// <summary>
    /// A URL the app was asked to open, given as its parts (NSUrl splits it this way):
    /// <list type="bullet">
    /// <item>a local <c>.ics</c> file ("Open with StudyAtrium" from Files, Mail or Safari; CFBundleDocumentTypes)
    /// → <see cref="AppEntryAction.ImportIcsFile"/>;</item>
    /// <item><c>studylife://shortcut/&lt;destination&gt;</c> (widget links) → <see cref="AppEntryAction.Navigate"/>;</item>
    /// <item>anything else → null.</item>
    /// </list>
    /// </summary>
    public static AppEntryAction? FromUrl(bool isFileUrl, string? scheme, string? host, string? path)
    {
        if (isFileUrl)
        {
            return path is not null && path.EndsWith(IcsExtension, StringComparison.OrdinalIgnoreCase)
                ? new AppEntryAction.ImportIcsFile(path)
                : null;
        }

        return AppNavigationRequest.FromShortcutUri(scheme, host, path) is { } request
            ? new AppEntryAction.Navigate(request.Route)
            : null;
    }

    /// <summary>A tapped Spotlight item, by its identifier (<see cref="SpotlightItemId"/>): a course opens the
    /// course list, a note opens that note (<c>/notes?note=&lt;id&gt;</c>, which the notes page selects), everything
    /// else the notes list. Null without an identifier.</summary>
    public static AppEntryAction? FromSpotlightItem(string? identifier)
    {
        if (identifier is null)
            return null;
        if (identifier.StartsWith(SpotlightItemId.CoursePrefix, StringComparison.Ordinal))
            return new AppEntryAction.Navigate(SpotlightCourseRoute);
        return new AppEntryAction.Navigate(SpotlightItemId.NoteIdOf(identifier) is { } noteId
            ? $"{SpotlightNoteRoute}?note={noteId}"
            : SpotlightNoteRoute);
    }

    /// <summary>A tap on a remote notification, by the destination name the alert carried (relay.v1, section 9:
    /// the notification service extension copies <c>dest</c> into the user info). Exact match against the
    /// names of <see cref="AppNavigationRequest"/>, so a URL, another case or an unknown name yields null and the
    /// app just opens as it does without a destination. Opening a page never starts anything on it.</summary>
    public static AppEntryAction? FromNotificationTap(string? destination) =>
        AppNavigationRequest.FromDestination(destination) is { } request
            ? new AppEntryAction.Navigate(request.Route)
            : null;

    /// <summary>A home screen quick action, by its type (Info.plist UIApplicationShortcutItems).</summary>
    public static AppEntryAction? FromQuickAction(string? type) =>
        AppNavigationRequest.FromQuickAction(type) is { } request
            ? new AppEntryAction.Navigate(request.Route)
            : null;
}

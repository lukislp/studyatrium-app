namespace StudyLife.App.Core;

/// <summary>
/// A native entry point's wish to show one page of the app, as the Blazor route to navigate to. The one
/// place that knows which destinations exist and where they lead; the platform code only hands in what
/// it received and passes <see cref="Route"/> on to DeepLinkService, which buffers it until the web view
/// is ready (cold start).
/// <list type="bullet">
/// <item>Siri "Open focus timer" (iOS): the App Intents extension hands over to
/// <c>StudyLifeOpenFocusInAppIntent</c>, which runs in the app and passes the destination name
/// ("focus") through the Swift bridge (<see cref="FromDestination"/>).</item>
/// <item>Widget links and Android launcher shortcuts: <c>studylife://shortcut/&lt;destination&gt;</c>
/// (<see cref="FromShortcutUri"/>).</item>
/// <item>iOS home screen quick actions: <c>app.studylife.mobile.&lt;destination&gt;</c>
/// (<see cref="FromQuickAction"/>).</item>
/// </list>
/// Anything unknown yields null: the caller then does nothing (or hands the URL to the next handler).
/// </summary>
public sealed record AppNavigationRequest
{
    public const string Scheme = "studylife";
    public const string ShortcutHost = "shortcut";
    public const string QuickActionPrefix = "app.studylife.mobile.";

    /// <summary>The destination name the Siri hand-over intent passes (native/shared/Sources/OpenInAppIntents/OpenInAppIntents.swift).</summary>
    public const string Focus = "focus";

    private static readonly Dictionary<string, string> Routes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Focus] = "/focus",
        ["newnote"] = "/notes?new=1",
        // The iOS link handler accepted studylife://shortcut/notes for a new note before; kept.
        ["notes"] = "/notes?new=1",
        ["calendar"] = "/calendar",
        ["stats"] = "/auswertung",
        ["weekplan"] = "/weekplan",
        // The course progress widget (iOS): the course list, the page a Spotlight course opens too.
        ["courses"] = "/setup",
    };

    private AppNavigationRequest(string destination, string route)
    {
        Destination = destination;
        Route = route;
    }

    /// <summary>The destination name, e.g. "focus".</summary>
    public string Destination { get; }

    /// <summary>The Blazor route to navigate to, e.g. "/focus". Opening a page never starts anything on it.</summary>
    public string Route { get; }

    /// <summary>The destination names the app knows.</summary>
    public static IReadOnlyCollection<string> Destinations => Routes.Keys;

    /// <summary>A destination name as such ("focus"). Exact match: the names are written by our own code.</summary>
    public static AppNavigationRequest? FromDestination(string? destination) =>
        destination is not null && Routes.TryGetValue(destination, out var route)
            ? new AppNavigationRequest(destination, route)
            : null;

    /// <summary><c>studylife://shortcut/&lt;destination&gt;</c>, given as its parts (iOS NSUrl and Android Uri
    /// both split it this way). Scheme and host are case-insensitive like in a URL; the path is the destination
    /// with one leading slash.</summary>
    public static AppNavigationRequest? FromShortcutUri(string? scheme, string? host, string? path)
    {
        if (!string.Equals(scheme, Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(host, ShortcutHost, StringComparison.OrdinalIgnoreCase)
            || path is null || !path.StartsWith('/'))
            return null;
        return FromDestination(path[1..]);
    }

    /// <summary>An iOS quick action type, <c>app.studylife.mobile.&lt;destination&gt;</c> (Info.plist
    /// UIApplicationShortcutItems).</summary>
    public static AppNavigationRequest? FromQuickAction(string? type) =>
        type is not null && type.StartsWith(QuickActionPrefix, StringComparison.Ordinal)
            ? FromDestination(type[QuickActionPrefix.Length..])
            : null;
}

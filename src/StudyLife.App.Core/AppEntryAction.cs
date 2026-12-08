namespace StudyLife.App.Core;

/// <summary>
/// What the app does with something the system hands it at an entry point (a URL, a Spotlight hit, a home
/// screen quick action), as decided by <see cref="AppEntryRouter"/>. The platform code carries it out; it
/// never decides itself.
/// </summary>
public abstract record AppEntryAction
{
    private AppEntryAction()
    {
    }

    /// <summary>Show one page of the app: <paramref name="Route"/> goes to DeepLinkService, which buffers it
    /// until the web view is ready (cold start).</summary>
    public sealed record Navigate(string Route) : AppEntryAction;

    /// <summary>Read the calendar file at <paramref name="Path"/> into the ICS intake (at most
    /// <see cref="IntakeLimits.MaxIcsBytes"/>) and show <see cref="AppEntryRouter.IcsImportRoute"/>, whose page
    /// picks it up and starts the import review.</summary>
    public sealed record ImportIcsFile(string Path) : AppEntryAction;
}

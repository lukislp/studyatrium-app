namespace StudyLife.App.Core;

/// <summary>
/// Finds the UI text tables inside an app bundle that keeps its web assets in a resources folder of its own, as
/// a Mac Catalyst app does (<c>StudyAtrium.app/Contents/Resources/wwwroot/_content/i18ntext</c>), while the .NET
/// base directory is another folder (<c>Contents/MonoBundle</c>). Toolbelt.Blazor.I18nText reads its tables as
/// plain files from <c>AppContext.BaseDirectory/wwwroot/_content/i18ntext</c> (see <see cref="BundledTextTables"/>),
/// so the base directory it should see is the resources folder itself: the tables are already files there and
/// need no copy (release 1.26.0 showed the keys instead of the texts on the Mac).
/// </summary>
public static class BundleTextTableLocator
{
    /// <summary>
    /// The value for the app's base directory (with a trailing separator, as the runtime reports it) that makes the
    /// library find the tables below <paramref name="resourcesPath"/>, or <c>null</c> when that folder holds no
    /// table file; the base directory is then better left alone than pointed at nothing.
    /// </summary>
    public static string? BaseDirectoryFor(string? resourcesPath)
    {
        if (string.IsNullOrWhiteSpace(resourcesPath)) return null;

        var folder = Path.Combine(BundledTextTables.WebRootOf(resourcesPath), BundledTextTables.RelativeFolder);
        if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder, "*.json").Any()) return null;

        return Path.TrimEndingDirectorySeparator(resourcesPath) + Path.DirectorySeparatorChar;
    }
}

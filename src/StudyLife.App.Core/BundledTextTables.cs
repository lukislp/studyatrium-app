namespace StudyLife.App.Core;

/// <summary>
/// The UI text tables (Toolbelt.Blazor.I18nText, one JSON file per text class and language) as a folder of real
/// files. The library reads them outside a browser from <c>AppContext.BaseDirectory/wwwroot/_content/i18ntext</c>
/// with plain file access (its server-side text map reader). On iOS the flat bundle is such a folder. On Mac
/// Catalyst the tables are files too, but in the bundle's resources folder, not below the base directory (see
/// <see cref="BundleTextTableLocator"/>).
/// An Android APK is not: the app's web assets are packed inside it and have no path, so the library found no
/// file and the whole UI showed its keys ("Quote5", "TodaySessionsLabel"; release 1.19.5). The Android app
/// therefore copies the tables out of the package once per build (<see cref="Sync"/>) and points the base
/// directory at the folder it copied them to (<see cref="WebRootOf"/>).
/// </summary>
public static class BundledTextTables
{
    /// <summary>Where the tables sit below the web root, in the package as well as in the folder copied from it: the
    /// path the library requests them under.</summary>
    public const string RelativeFolder = "_content/i18ntext";

    /// <summary>The marker written last: a folder without it, or with another stamp, is copied again.</summary>
    public const string StampFileName = ".stamp";

    /// <summary>The web root inside <paramref name="baseDirectory"/>, where the library looks for the tables.</summary>
    public static string WebRootOf(string baseDirectory) => Path.Combine(baseDirectory, "wwwroot");

    /// <summary>
    /// Makes <c>WebRootOf(baseDirectory)/_content/i18ntext</c> hold exactly <paramref name="names"/>, read through
    /// <paramref name="open"/>. Nothing happens when the folder already carries <paramref name="stamp"/> (the app
    /// build) and every file; otherwise each table is rewritten and files no longer in the package are removed.
    /// Returns the number of files written.
    /// </summary>
    public static int Sync(string baseDirectory, string stamp, IReadOnlyCollection<string> names, Func<string, Stream> open)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(stamp);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(open);
        if (names.Count == 0)
            throw new InvalidOperationException("The package holds no text tables, the UI would show its keys.");
        foreach (var name in names)
            if (name != Path.GetFileName(name))
                throw new ArgumentException($"'{name}' is not a plain file name.", nameof(names));

        var folder = Path.Combine(WebRootOf(baseDirectory), RelativeFolder);
        var stampFile = Path.Combine(folder, StampFileName);
        if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp && names.All(n => File.Exists(Path.Combine(folder, n))))
            return 0;

        Directory.CreateDirectory(folder);
        if (File.Exists(stampFile)) File.Delete(stampFile);
        var wanted = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var stale in Directory.EnumerateFiles(folder).Where(f => !wanted.Contains(Path.GetFileName(f))))
            File.Delete(stale);

        foreach (var name in wanted)
        {
            using var source = open(name);
            using var target = File.Create(Path.Combine(folder, name));
            source.CopyTo(target);
        }
        File.WriteAllText(stampFile, stamp);
        return wanted.Count;
    }
}

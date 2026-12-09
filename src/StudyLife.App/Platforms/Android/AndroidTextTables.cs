using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Makes the UI text tables readable on Android. Toolbelt.Blazor.I18nText outside a browser reads them as files
/// below <c>AppContext.BaseDirectory/wwwroot</c>; the APK keeps them as assets, which are no files, so every
/// text fell back to its key (release 1.19.5). The tables are copied once per build to a folder of the app's own
/// storage and the base directory is pointed there, before the I18nText service is first used. See
/// <see cref="BundledTextTables"/>. iOS needs none of this: its flat bundle already is that folder.
/// Mac Catalyst keeps the tables in the bundle's resources folder and points the base directory there, see
/// <see cref="MacTextTables"/>.
/// </summary>
internal static class AndroidTextTables
{
    private const string AssetFolder = "wwwroot/" + BundledTextTables.RelativeFolder;

    /// <summary>Call before the service provider is built. A failure leaves the UI showing keys, as before, rather than
    /// stopping the app; it is written to the system log.</summary>
    public static void Install()
    {
        try
        {
            var context = Android.App.Application.Context;
            var assets = context.Assets ?? throw new InvalidOperationException("No asset manager.");
            // Not backed up and not cleared by the system, unlike the cache: a folder to rebuild from the package at will.
            var baseDirectory = Path.Combine(context.NoBackupFilesDir!.AbsolutePath, "text-tables");
            var names = assets.List(AssetFolder) ?? [];
            var stamp = $"{AppInfo.Current.VersionString}+{AppInfo.Current.BuildString}";

            BundledTextTables.Sync(baseDirectory, stamp, names, name => assets.Open(AssetFolder + "/" + name));

            // The library builds its web root from AppDomain.CurrentDomain.BaseDirectory when it is first resolved.
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", baseDirectory + Path.DirectorySeparatorChar);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("StudyAtrium", "UI texts could not be prepared: " + ex);
        }
    }
}

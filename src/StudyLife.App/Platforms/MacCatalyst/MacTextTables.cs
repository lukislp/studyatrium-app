using Foundation;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Makes the UI text tables readable on Mac Catalyst. Toolbelt.Blazor.I18nText outside a browser reads them as files
/// below <c>AppContext.BaseDirectory/wwwroot</c>. The base directory of a Mac Catalyst app is
/// <c>Contents/MonoBundle</c>, but the tables ship in <c>Contents/Resources/wwwroot/_content/i18ntext</c>, so every
/// text fell back to its key (release 1.26.0). The base directory is pointed at the bundle's resources folder, before
/// the I18nText service is first used; the tables are real files there, so nothing is copied. The path logic is
/// <see cref="BundleTextTableLocator"/>.
/// </summary>
internal static class MacTextTables
{
    /// <summary>Call before the service provider is built. A failure leaves the UI showing keys, as before, rather than
    /// stopping the app; it is written to the system log.</summary>
    public static void Install()
    {
        try
        {
            var resources = NSBundle.MainBundle.ResourcePath;
            var baseDirectory = BundleTextTableLocator.BaseDirectoryFor(resources);
            if (baseDirectory is null)
            {
                Log($"StudyAtrium: no UI text tables found below '{resources}'.");
                return;
            }

            // The library builds its web root from AppDomain.CurrentDomain.BaseDirectory when it is first resolved.
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", baseDirectory);
        }
        catch (Exception ex)
        {
            Log("StudyAtrium: UI texts could not be prepared: " + ex);
        }
    }

    private static void Log(string message) => Console.Error.WriteLine(message);
}

using Android.App;
using Android.Appwidget;
using Android.Content;

namespace StudyLife.App;

/// <summary>
/// What the Android home screen widgets (StudyTodayWidgetProvider, CourseProgressWidgetProvider and their medium/large
/// picker entries) and the "next session starts soon" notification share: the resources in the app's language, the
/// tap targets and the snapshot file. The texts live in Resources/values*/widget_strings.xml (the app's 27 languages).
/// </summary>
internal static class WidgetTexts
{
    private const int LaunchRequestCode = 4712;
    private const int FocusRequestCode = 4715;
    private const string FocusLink = "studylife://shortcut/focus";

    /// <summary>The snapshot file the app writes (HomeWidgetSnapshot) and the widgets read.</summary>
    internal static string SnapshotPath =>
        Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, StudyLife.App.Services.HomeWidgetSnapshot.SnapshotFileName);

    /// <summary>A context whose resources are in the app's language from the snapshot ("de", "pt-BR", ...),
    /// the way the iOS widgets pick it. Without one (an older snapshot) the context is returned as it is:
    /// the system / per-app language; a language without widget strings shows the English default.</summary>
    internal static Context LocalizedContext(Context context, string? language)
    {
        if (string.IsNullOrEmpty(language) || language.Length < 2) return context;
        try
        {
            var configuration = new global::Android.Content.Res.Configuration(context.Resources!.Configuration);
            // The client's one Chinese table ("zh") is the resource folder values-b+zh+Hans (Simplified Chinese).
            var tag = language.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-Hans" : language[..2].ToLowerInvariant();
            configuration.SetLocale(Java.Util.Locale.ForLanguageTag(tag));
            return context.CreateConfigurationContext(configuration) ?? context;
        }
        catch
        {
            return context;
        }
    }

    /// <summary>The culture for weekday names and decimal separators; the app language when .NET knows it, else the
    /// current one.</summary>
    internal static System.Globalization.CultureInfo CultureFor(string? language)
    {
        try
        {
            return string.IsNullOrEmpty(language)
                ? System.Globalization.CultureInfo.CurrentCulture
                : System.Globalization.CultureInfo.GetCultureInfo(language);
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return System.Globalization.CultureInfo.CurrentCulture;
        }
    }

    /// <summary>Opens the app, like tapping a widget on iOS.</summary>
    internal static PendingIntent? LaunchApp(Context context)
    {
        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (launchIntent is null) return null;
        launchIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        return PendingIntent.GetActivity(context, LaunchRequestCode, launchIntent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
    }

    /// <summary>Opens the focus page: the studylife://shortcut/focus link of the iOS widgets and the launcher
    /// shortcut (MainActivity.DispatchShortcut). Starting the timer happens on that page.</summary>
    internal static PendingIntent FocusPage(Context context)
    {
        var intent = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(FocusLink));
        intent.SetClassName(context, "app.studylife.mobile.MainActivity");
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        return PendingIntent.GetActivity(context, FocusRequestCode, intent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    /// <summary>The widget's box in dp from the options the launcher reports: the narrower width and the lower height
    /// of the two orientations, so a widget never gets a layout that is too large for either. Before Android 12 the
    /// providers pick their layout from it; <paramref name="fallback"/> is the picker entry's default size.</summary>
    internal static StudyLife.App.Core.WidgetBox Box(AppWidgetManager manager, int appWidgetId, StudyLife.App.Core.WidgetBox fallback) =>
        new(Option(manager, appWidgetId, AppWidgetManager.OptionAppwidgetMinWidth, fallback.WidthDp),
            Option(manager, appWidgetId, AppWidgetManager.OptionAppwidgetMinHeight, fallback.HeightDp));

    /// <summary>Redraws every card of one provider (one picker entry) through its own OnUpdate.</summary>
    internal static void UpdateAll<TProvider>(Context context) where TProvider : AppWidgetProvider, new()
    {
        var manager = AppWidgetManager.GetInstance(context);
        if (manager is null) return;
        var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(TProvider)));
        var ids = manager.GetAppWidgetIds(component);
        if (ids is { Length: > 0 })
            new TProvider().OnUpdate(context, manager, ids);
    }

    private static double Option(AppWidgetManager manager, int appWidgetId, string key, double fallback)
    {
        try
        {
            var value = manager.GetAppWidgetOptions(appWidgetId)?.GetInt(key, 0) ?? 0;
            return value > 0 ? value : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>The system font scale; the widgets drop their secondary rows from a large one.</summary>
    internal static double FontScale(Context context) => context.Resources?.Configuration?.FontScale ?? 1.0;
}

/// <summary>Redraws every home screen widget of the app; called by HomeWidgetSnapshot after the snapshot changed.</summary>
internal static class AndroidHomeWidgets
{
    internal static void UpdateAll(Context context)
    {
        StudyTodayWidgetProvider.UpdateAll(context);
        CourseProgressWidgetProvider.UpdateAll(context);
    }
}

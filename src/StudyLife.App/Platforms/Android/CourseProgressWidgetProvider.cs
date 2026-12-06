using System.Globalization;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.Res;
using Android.OS;
using Android.Widget;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Home screen widget "Course progress" - Android counterpart to CourseProgressWidget in StudyTodayWidget.swift:
/// the ECTS earned out of the total with a bar, and the most-studied active courses with their hours. It reads
/// the same snapshot (ectsEarned, ectsTotal, courses) the iOS widget reads - no server call of its own - and
/// shows the app's language from it. Two sizes like the iOS families: medium (2 courses) and large (4); the
/// rows are in one layout (widget_course_progress) and CourseWidgetPlan (App.Core, unit tested) says how many
/// are shown. From Android 12 the launcher picks the size from the widget's real size (RemoteViews with a size
/// map), before that the widget's height does. Nothing counts live here, so there is no alarm: HomeWidgetSnapshot
/// redraws it after every snapshot write, like the iOS timeline reload.
/// The card is one element for TalkBack with one composed description; the bars and dots are decoration.
/// </summary>
[BroadcastReceiver(Label = "@string/widget_label_courses", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_courses_widget_info")]
public class CourseProgressWidgetProvider : AppWidgetProvider
{
    /// <summary>The sizes (dp) a 2-row and a 4-row widget are laid out for (the size map of Android 12+).</summary>
    private const float WidthDp = 250, MediumHeightDp = 110, LargeHeightDp = 250;

    private static readonly int[] RowIds =
        [Resource.Id.widget_course_row_0, Resource.Id.widget_course_row_1, Resource.Id.widget_course_row_2, Resource.Id.widget_course_row_3];
    private static readonly int[] DotIds =
        [Resource.Id.widget_course_dot_0, Resource.Id.widget_course_dot_1, Resource.Id.widget_course_dot_2, Resource.Id.widget_course_dot_3];
    private static readonly int[] NameIds =
        [Resource.Id.widget_course_name_0, Resource.Id.widget_course_name_1, Resource.Id.widget_course_name_2, Resource.Id.widget_course_name_3];
    private static readonly int[] BarIds =
        [Resource.Id.widget_course_bar_0, Resource.Id.widget_course_bar_1, Resource.Id.widget_course_bar_2, Resource.Id.widget_course_bar_3];
    private static readonly int[] HoursIds =
        [Resource.Id.widget_course_hours_0, Resource.Id.widget_course_hours_1, Resource.Id.widget_course_hours_2, Resource.Id.widget_course_hours_3];

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;
        foreach (var id in appWidgetIds) Update(context, appWidgetManager, id);
    }

    /// <summary>The widget was resized: before Android 12 the layout follows the height.</summary>
    public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
    {
        base.OnAppWidgetOptionsChanged(context, appWidgetManager, appWidgetId, newOptions);
        if (context is null || appWidgetManager is null) return;
        Update(context, appWidgetManager, appWidgetId);
    }

    /// <summary>Called by HomeWidgetSnapshot after every snapshot write.</summary>
    public static void UpdateAll(Context context)
    {
        var manager = AppWidgetManager.GetInstance(context);
        if (manager is null) return;
        var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(CourseProgressWidgetProvider)));
        var ids = manager.GetAppWidgetIds(component);
        if (ids is { Length: > 0 })
            new CourseProgressWidgetProvider().OnUpdate(context, manager, ids);
    }

    private static void Update(Context context, AppWidgetManager manager, int id)
    {
        try { manager.UpdateAppWidget(id, ViewsFor(context, manager, id)); }
        catch { /* Widget rendering is best effort - never crash the app/the receiver */ }
    }

    private static RemoteViews ViewsFor(Context context, AppWidgetManager manager, int id)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) return Responsive(context);
        return BuildViews(context, CourseWidgetPlan.SizeFor(WidgetTexts.MinHeightDp(manager, id, MediumHeightDp)));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static RemoteViews Responsive(Context context)
    {
        var sizes = new Dictionary<global::Android.Util.SizeF, RemoteViews>
        {
            [new global::Android.Util.SizeF(WidthDp, MediumHeightDp)] = BuildViews(context, CourseWidgetSize.Medium),
            [new global::Android.Util.SizeF(WidthDp, LargeHeightDp)] = BuildViews(context, CourseWidgetSize.Large),
        };
        return new RemoteViews(sizes);
    }

    private static CourseProgress? Load()
    {
        try
        {
            var path = WidgetTexts.SnapshotPath;
            return File.Exists(path) ? CourseWidgetPlan.Read(File.ReadAllBytes(path)) : null;
        }
        catch
        {
            return null;
        }
    }

    private static RemoteViews BuildViews(Context context, CourseWidgetSize size)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_course_progress);
        // Tapping opens the app (like the iOS widget); one tap target for the whole card.
        if (WidgetTexts.LaunchApp(context) is { } pending)
            views.SetOnClickPendingIntent(Resource.Id.widget_root, pending);

        var data = Load();
        if (data is null)
        {
            // No snapshot or no ECTS total yet: the iOS card shows "Open StudyAtrium to load data".
            var openApp = context.GetString(Resource.String.widget_open_app);
            views.SetTextViewText(Resource.Id.widget_course_title, "StudyAtrium");
            views.SetTextViewText(Resource.Id.widget_course_ects, "");
            views.SetViewVisibility(Resource.Id.widget_course_progress, global::Android.Views.ViewStates.Gone);
            views.SetTextViewText(Resource.Id.widget_course_empty, openApp);
            views.SetViewVisibility(Resource.Id.widget_course_empty, global::Android.Views.ViewStates.Visible);
            foreach (var row in RowIds) views.SetViewVisibility(row, global::Android.Views.ViewStates.Gone);
            views.SetContentDescription(Resource.Id.widget_root, WidgetDescription.Compose("StudyAtrium", openApp));
            return views;
        }

        var texts = WidgetTexts.LocalizedContext(context, data.Language);
        var culture = WidgetTexts.CultureFor(data.Language);
        var title = texts.GetString(Resource.String.widget_label_courses);
        var ects = $"{CourseWidgetPlan.EctsLabel(data.EctsEarned)} / {CourseWidgetPlan.EctsLabel(data.EctsTotal)} ECTS";
        views.SetTextViewText(Resource.Id.widget_course_title, title);
        views.SetTextViewText(Resource.Id.widget_course_ects, ects);
        views.SetViewVisibility(Resource.Id.widget_course_progress, global::Android.Views.ViewStates.Visible);
        views.SetProgressBar(Resource.Id.widget_course_progress, 100, CourseWidgetPlan.Percent(data.EctsEarned, data.EctsTotal), false);

        var spoken = new List<string?> { title, ects };
        var shown = data.Courses.Take(CourseWidgetPlan.MaxCourses(size, TodayWidgetPlan.IsLargeText(WidgetTexts.FontScale(context)))).ToList();
        var maxHours = data.Courses.Count == 0 ? 1 : data.Courses.Max(c => c.Hours);
        if (shown.Count == 0)
        {
            var empty = texts.GetString(Resource.String.widget_courses_empty);
            views.SetTextViewText(Resource.Id.widget_course_empty, empty);
            views.SetViewVisibility(Resource.Id.widget_course_empty, global::Android.Views.ViewStates.Visible);
            spoken.Add(empty);
        }
        else
        {
            views.SetViewVisibility(Resource.Id.widget_course_empty, global::Android.Views.ViewStates.Gone);
        }

        for (var i = 0; i < RowIds.Length; i++)
        {
            if (i >= shown.Count)
            {
                views.SetViewVisibility(RowIds[i], global::Android.Views.ViewStates.Gone);
                continue;
            }
            var course = shown[i];
            var hours = string.Format(texts.GetString(Resource.String.widget_course_hours)!, CourseWidgetPlan.HoursLabel(course.Hours, culture));
            views.SetViewVisibility(RowIds[i], global::Android.Views.ViewStates.Visible);
            views.SetTextViewText(NameIds[i], course.Name);
            views.SetTextViewText(HoursIds[i], hours);
            views.SetProgressBar(BarIds[i], 100, (int)Math.Round(CourseWidgetPlan.BarFraction(course.Hours, maxHours) * 100), false);
            if (CourseWidgetPlan.ArgbOf(course.Color) is { } argb)
            {
                // The course's own colour on the dot (and on the bar from Android 12): decoration, the name says which course.
                views.SetInt(DotIds[i], "setColorFilter", argb);
                if (OperatingSystem.IsAndroidVersionAtLeast(31)) TintBar(views, BarIds[i], argb);
            }
            spoken.Add($"{course.Name}, {hours}");
        }

        views.SetContentDescription(Resource.Id.widget_root, WidgetDescription.Compose([.. spoken]));
        return views;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static void TintBar(RemoteViews views, int barId, int argb) =>
        views.SetColorStateList(barId, "setProgressTintList", ColorStateList.ValueOf(new global::Android.Graphics.Color(argb)));
}

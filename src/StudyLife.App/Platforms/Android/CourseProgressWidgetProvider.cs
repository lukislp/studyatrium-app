using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.Res;
using Android.OS;
using Android.Util;
using Android.Widget;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Home screen widget "Course progress" - Android counterpart to CourseProgressWidget in StudyTodayWidget.swift:
/// the ECTS earned out of the total with a bar, and the most-studied active courses with their hours. It reads
/// the same snapshot (ectsEarned, ectsTotal, courses) the iOS widget reads - no server call of its own - and
/// shows the app's language from it. Two picker entries like the iOS families: this provider adds the card at 4 x 2
/// cells (systemMedium, 2 courses), <see cref="CourseProgressLargeWidgetProvider"/> at 4 x 4 (systemLarge, 4). Both
/// can be resized and draw the same way: the box decides the layout (CourseWidgetPlan.LayoutFor, App.Core, unit
/// tested) and how much the text grows; the rows are in one layout (widget_course_progress) and
/// CourseWidgetPlan.MaxCourses says how many are shown. From Android 12 the launcher applies the layout for the real
/// size itself (RemoteViews with a size map over ResponsiveWidget.Grid), before that the provider picks it from the
/// size the launcher reports. Nothing counts live here, so there is no alarm: HomeWidgetSnapshot redraws it after
/// every snapshot write, like the iOS timeline reload.
/// The card is one element for TalkBack with one composed description; the bars and dots are decoration.
/// </summary>
[BroadcastReceiver(Label = "@string/widget_label_courses", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_courses_widget_info")]
public class CourseProgressWidgetProvider : AppWidgetProvider
{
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

    /// <summary>The picker entry this provider stands for (its default size before Android 12 knows the real one).</summary>
    protected virtual HomeWidgetEntry Entry => HomeWidgetCatalog.All[2];

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;
        foreach (var id in appWidgetIds) Update(context, appWidgetManager, id, Entry);
    }

    /// <summary>The widget was resized: before Android 12 the layout follows the size.</summary>
    public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
    {
        base.OnAppWidgetOptionsChanged(context, appWidgetManager, appWidgetId, newOptions);
        if (context is null || appWidgetManager is null) return;
        Update(context, appWidgetManager, appWidgetId, Entry);
    }

    /// <summary>Called by HomeWidgetSnapshot after every snapshot write: redraws the cards of both picker entries.</summary>
    public static void UpdateAll(Context context)
    {
        WidgetTexts.UpdateAll<CourseProgressWidgetProvider>(context);
        WidgetTexts.UpdateAll<CourseProgressLargeWidgetProvider>(context);
    }

    private static void Update(Context context, AppWidgetManager manager, int id, HomeWidgetEntry entry)
    {
        try { manager.UpdateAppWidget(id, ViewsFor(context, manager, id, entry)); }
        catch { /* Widget rendering is best effort - never crash the app/the receiver */ }
    }

    private static RemoteViews ViewsFor(Context context, AppWidgetManager manager, int id, HomeWidgetEntry entry)
    {
        // The snapshot is read once; every layout below only draws it.
        var data = Load();
        var fontScale = WidgetTexts.FontScale(context);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) return Responsive(context, data, fontScale);
        var box = WidgetTexts.Box(manager, id, new WidgetBox(entry.MinWidthDp, entry.MinHeightDp));
        return BuildViews(context, data, CourseWidgetPlan.LayoutFor(box, fontScale), fontScale);
    }

    /// <summary>One layout per box of the grid; the launcher applies the one for the widget's real size and switches
    /// on a resize without asking the app.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static RemoteViews Responsive(Context context, CourseProgress? data, double fontScale)
    {
        var sizes = new Dictionary<global::Android.Util.SizeF, RemoteViews>();
        foreach (var box in ResponsiveWidget.Grid)
            sizes[new global::Android.Util.SizeF((float)box.WidthDp, (float)box.HeightDp)] =
                BuildViews(context, data, CourseWidgetPlan.LayoutFor(box, fontScale), fontScale);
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

    private static RemoteViews BuildViews(Context context, CourseProgress? data, CourseWidgetLayout layout, double fontScale)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_course_progress);
        // Tapping opens the app (like the iOS widget); one tap target for the whole card.
        if (WidgetTexts.LaunchApp(context) is { } pending)
            views.SetOnClickPendingIntent(Resource.Id.widget_root, pending);
        ApplyScale(views, layout);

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
        var shown = data.Courses.Take(CourseWidgetPlan.MaxCourses(layout.Size, TodayWidgetPlan.IsLargeText(fontScale))).ToList();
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

    /// <summary>The text sizes of the layout: the base size of the layout file times the layout's scale, so the card
    /// fills a larger box instead of staying a small card in it.</summary>
    private static void ApplyScale(RemoteViews views, CourseWidgetLayout layout)
    {
        var size = (float)(CourseWidgetPlan.TextSp * layout.Scale);
        int[] texts = [Resource.Id.widget_course_title, Resource.Id.widget_course_ects, Resource.Id.widget_course_empty, .. NameIds, .. HoursIds];
        foreach (var id in texts) views.SetTextViewTextSize(id, (int)ComplexUnitType.Sp, size);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static void TintBar(RemoteViews views, int barId, int argb) =>
        views.SetColorStateList(barId, "setProgressTintList", ColorStateList.ValueOf(new global::Android.Graphics.Color(argb)));
}

/// <summary>The second picker entry of the "Course progress" widget: the same card, added at 4 x 4 cells like the iOS
/// systemLarge family (four courses). Only the default size differs (xml/studylife_courses_large_widget_info.xml); the
/// drawing is the base class's.</summary>
[BroadcastReceiver(Label = "@string/widget_label_courses", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_courses_large_widget_info")]
public class CourseProgressLargeWidgetProvider : CourseProgressWidgetProvider
{
    protected override HomeWidgetEntry Entry => HomeWidgetCatalog.All[3];
}

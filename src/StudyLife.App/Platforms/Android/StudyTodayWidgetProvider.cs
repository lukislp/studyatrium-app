using System.Text.Json;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Util;
using Android.Widget;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// Home screen widget "Study Progress" - Android counterpart to StudyTodayWidget.swift.
/// Runs in the app process (AppWidgetProvider is a BroadcastReceiver), so it reads the
/// snapshot from HomeWidgetSnapshot directly and recomputes it to "now" the same way the
/// Swift side does (day/week rollover, elapsed portion of ongoing study sessions, dropping
/// expired data). Live counting is handled by the system Chronometer (same principle as the
/// timer notification): countdown while a focus timer is running, counting up the day's study
/// time during an ongoing study session - both keep ticking without the app being awake.
/// There is no precomputed timeline as on iOS; instead the snapshot carries the timer's round
/// and phase lengths, the widget works out the phase that runs now (TimerCardSchedule) and an
/// alarm at the phase end (TimerPhaseAlarm) redraws it, so it switches to the break, the next
/// round or the finished state without the app and never counts below zero.
/// Two picker entries like the two home screen families of the iOS widget: this provider adds the card at 2 x 2 cells
/// (systemSmall), <see cref="StudyTodayMediumWidgetProvider"/> at 4 x 2 (systemMedium). Both can be resized freely and
/// draw the same way: the box decides the layout (TodayWidgetPlan.LayoutFor, App.Core, unit tested) - the small one
/// (widget_study_today) or the medium one with the "Start focus" button, the week, the streak and the running or next
/// session (widget_study_today_medium) - and how much the text grows with the box. From Android 12 the launcher
/// applies the layout for the real size itself (RemoteViews with a size map over ResponsiveWidget.Grid), before that
/// the provider picks it from the size the launcher reports. Which rows a size shows is TodayWidgetPlan.Rows.
/// The texts live in Resources/values*/widget_strings.xml (the app's 27 languages). The widget shows the
/// app's language like the iOS widgets do: the snapshot carries it ("language"), see WidgetTexts.LocalizedContext.
/// </summary>
[BroadcastReceiver(Label = "@string/widget_label", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_widget_info")]
public class StudyTodayWidgetProvider : AppWidgetProvider
{
    /// <summary>The picker entry this provider stands for (its default size before Android 12 knows the real one).</summary>
    protected virtual HomeWidgetEntry Entry => HomeWidgetCatalog.All[0];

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
        WidgetTexts.UpdateAll<StudyTodayWidgetProvider>(context);
        WidgetTexts.UpdateAll<StudyTodayMediumWidgetProvider>(context);
    }

    private static void Update(Context context, AppWidgetManager manager, int id, HomeWidgetEntry entry)
    {
        try { manager.UpdateAppWidget(id, ViewsFor(context, manager, id, entry)); }
        catch { /* Widget rendering is best effort - never crash the app/the receiver */ }
    }

    private static RemoteViews ViewsFor(Context context, AppWidgetManager manager, int id, HomeWidgetEntry entry)
    {
        // The snapshot is read and the phase end alarm set once; every layout below only draws it.
        var content = Resolve(context);
        var fontScale = WidgetTexts.FontScale(context);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) return Responsive(context, content, fontScale);
        var box = WidgetTexts.Box(manager, id, new WidgetBox(entry.MinWidthDp, entry.MinHeightDp));
        return BuildViews(context, content, TodayWidgetPlan.LayoutFor(box, fontScale), fontScale);
    }

    /// <summary>One layout per box of the grid; the launcher applies the one for the widget's real size and switches
    /// on a resize without asking the app.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static RemoteViews Responsive(Context context, TodayContent content, double fontScale)
    {
        var sizes = new Dictionary<global::Android.Util.SizeF, RemoteViews>();
        foreach (var box in ResponsiveWidget.Grid)
            sizes[new global::Android.Util.SizeF((float)box.WidthDp, (float)box.HeightDp)] =
                BuildViews(context, content, TodayWidgetPlan.LayoutFor(box, fontScale), fontScale);
        return new RemoteViews(sizes);
    }

    /// <summary>What every layout of one update shows: the snapshot recomputed to now and the phase of the focus
    /// timer that runs now (null: none), with whether its end alarm rings on time.</summary>
    private sealed record TodayContent(BakedSnapshot? Snapshot, TimerCardState? Timer, bool TimerOnTime, DateTimeOffset Now);

    private static TodayContent Resolve(Context context)
    {
        var now = DateTimeOffset.Now;
        var snapshot = LoadBakedSnapshot();
        // The phase that runs now: the snapshot holds the phase of the last write, the schedule steps on to
        // the following phases (focus, break, next round) or to the end of the timer (null).
        var timer = snapshot?.Timer is { } stored ? TimerCardSchedule.At(stored, now) : null;
        if (timer is null)
        {
            // No snapshot (signed out, first start) or no timer: no phase end alarm.
            TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Widget);
            return new TodayContent(snapshot, null, false, now);
        }
        // An alarm at the phase end draws the next phase, also while the app sleeps.
        var onTime = TimerPhaseAlarm.Schedule(context, TimerPhaseAlarm.Target.Widget, timer.EndsAt);
        return new TodayContent(snapshot, timer, onTime, now);
    }

    private static RemoteViews BuildViews(Context context, TodayContent content, TodayWidgetLayout layout, double fontScale)
    {
        var medium = layout.Size == TodayWidgetSize.Medium;
        var views = new RemoteViews(context.PackageName,
            medium ? Resource.Layout.widget_study_today_medium : Resource.Layout.widget_study_today);

        // Small: one tap goes straight to the focus page. Medium: the tap opens the app and the explicit
        // "Start focus" button opens the focus page (the same split as the iOS widget). One tap target for
        // the whole card (TalkBack: one stop), not one per text; the medium button is its own control.
        var pending = medium ? WidgetTexts.LaunchApp(context) : WidgetTexts.FocusPage(context);
        if (pending is not null) views.SetOnClickPendingIntent(Resource.Id.widget_root, pending);
        ApplyScale(views, layout);

        var snapshot = content.Snapshot;
        if (snapshot is null)
        {
            views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Gone);
            views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Gone);
            views.SetViewVisibility(Resource.Id.widget_footer, global::Android.Views.ViewStates.Gone);
            if (medium) HideMediumRows(views);
            var openApp = context.GetString(Resource.String.widget_open_app);
            views.SetTextViewText(Resource.Id.widget_header, "StudyAtrium");
            views.SetTextViewText(Resource.Id.widget_subtitle, openApp);
            views.SetContentDescription(Resource.Id.widget_root, WidgetDescription.Compose("StudyAtrium", openApp));
            return views;
        }

        var s = snapshot.Value;
        var texts = WidgetTexts.LocalizedContext(context, s.Language);
        var now = content.Now;
        var sessionRunning = s.CurrentTitle is not null && s.CurrentEndsAt is { } runningEnd && runningEnd > now;
        var hasNext = s.NextTitle is not null && s.NextStartsAt is { } nextAt && nextAt > now;
        var rows = TodayWidgetPlan.Rows(layout.Size, sessionRunning, hasNext, TodayWidgetPlan.IsLargeText(fontScale));

        // What TalkBack reads for the whole card (set once at the end): the texts the branch shows, in order.
        // The ticking Chronometer is left out - a value that changes every second would only be noise.
        string? spokenHeader, spokenValue = null, spokenSubtitle;

        var timer = content.Timer;
        if (timer is not null)
        {
            // Focus timer is running. When the phase end alarm rings on time, the system Chronometer counts the
            // phase down itself (SetChronometerCountDown from API 24 - our minimum is above that); when Android may
            // deliver it minutes late (no exact alarm permission), the widget shows the phase end as a time of day
            // instead - a chronometer would count into negative values meanwhile.
            var onTime = content.TimerOnTime;
            spokenHeader = texts.GetString(timer.IsBreak ? Resource.String.widget_header_break : Resource.String.widget_header_focus);
            views.SetTextViewText(Resource.Id.widget_header, spokenHeader);
            if (onTime)
            {
                views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Gone);
                views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Visible);
                views.SetChronometerCountDown(Resource.Id.widget_chrono, true);
                views.SetChronometer(Resource.Id.widget_chrono,
                    SystemClock.ElapsedRealtime() + (long)(timer.EndsAt - now).TotalMilliseconds, null, true);
            }
            else
            {
                spokenValue = string.Format(texts.GetString(Resource.String.widget_until)!, timer.EndsAt.ToLocalTime().ToString("HH:mm"));
                views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Gone);
                views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Visible);
                views.SetTextViewText(Resource.Id.widget_value, spokenValue);
            }
            // "45 min so far today", the iOS card's line under the running countdown.
            spokenSubtitle = string.Format(texts.GetString(Resource.String.widget_so_far_today)!, FormatMinutes(texts, s.TodayMinutes));
            views.SetTextViewText(Resource.Id.widget_subtitle, spokenSubtitle);
        }
        else if (sessionRunning)
        {
            // Planned study session is running: the day's study time counts up live (the
            // Chronometer base is shifted into the past by the time already studied). Keeps
            // counting after the session ends until the next update - an accepted Android limitation.
            spokenHeader = $"▶ {s.CurrentTitle}";
            views.SetTextViewText(Resource.Id.widget_header, spokenHeader);
            views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Gone);
            views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Visible);
            views.SetChronometerCountDown(Resource.Id.widget_chrono, false);
            views.SetChronometer(Resource.Id.widget_chrono,
                SystemClock.ElapsedRealtime() - (long)TimeSpan.FromMinutes(s.TodayMinutes).TotalMilliseconds,
                null, true);
            spokenSubtitle = string.Format(texts.GetString(Resource.String.widget_study_until)!, s.CurrentEndsAt!.Value.ToLocalTime().ToString("HH:mm"));
            views.SetTextViewText(Resource.Id.widget_subtitle, spokenSubtitle);
        }
        else
        {
            spokenHeader = texts.GetString(Resource.String.widget_header_today);
            spokenValue = FormatMinutes(texts, s.TodayMinutes);
            spokenSubtitle = texts.GetString(Resource.String.widget_studied);
            views.SetTextViewText(Resource.Id.widget_header, spokenHeader);
            views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Gone);
            views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Visible);
            views.SetTextViewText(Resource.Id.widget_value, spokenValue);
            views.SetTextViewText(Resource.Id.widget_subtitle, spokenSubtitle);
        }

        var spokenRows = new List<string>();
        if (medium)
            spokenRows.AddRange(FillMediumRows(views, texts, context, s, rows, now));
        else
            spokenRows.AddRange(FillSmallRow(views, texts, s, rows));
        views.SetContentDescription(Resource.Id.widget_root,
            WidgetDescription.Compose([spokenHeader, spokenValue, spokenSubtitle, .. spokenRows]));
        return views;
    }

    /// <summary>The text sizes of the layout: the base sizes of the layout files times the layout's scale, so the card
    /// fills a larger box instead of staying a small card in it.</summary>
    private static void ApplyScale(RemoteViews views, TodayWidgetLayout layout)
    {
        var value = (float)(TodayWidgetPlan.ValueTextSp * layout.Scale);
        var caption = (float)(TodayWidgetPlan.CaptionTextSp * layout.Scale);
        views.SetTextViewTextSize(Resource.Id.widget_value, (int)ComplexUnitType.Sp, value);
        views.SetTextViewTextSize(Resource.Id.widget_chrono, (int)ComplexUnitType.Sp, value);
        int[] captions = layout.Size == TodayWidgetSize.Medium
            ? [Resource.Id.widget_header, Resource.Id.widget_subtitle, Resource.Id.widget_footer, Resource.Id.widget_start_focus,
               Resource.Id.widget_row_week, Resource.Id.widget_row_streak, Resource.Id.widget_row_session]
            : [Resource.Id.widget_header, Resource.Id.widget_subtitle, Resource.Id.widget_footer];
        foreach (var id in captions) views.SetTextViewTextSize(id, (int)ComplexUnitType.Sp, caption);
    }

    /// <summary>The small card's row: the streak ("5 days"), shown at zero too like on iOS.</summary>
    private static IEnumerable<string> FillSmallRow(RemoteViews views, Context texts, BakedSnapshot s, IReadOnlyList<TodayRow> rows)
    {
        if (!rows.Contains(TodayRow.Streak))
        {
            views.SetViewVisibility(Resource.Id.widget_footer, global::Android.Views.ViewStates.Gone);
            yield break;
        }
        var streak = $"🔥 {Days(texts, s.StreakDays)}";
        views.SetViewVisibility(Resource.Id.widget_footer, global::Android.Views.ViewStates.Visible);
        views.SetTextViewText(Resource.Id.widget_footer, streak);
        yield return streak;
    }

    /// <summary>The medium card: the "Start focus" button and the rows the plan names. Rows the plan leaves out
    /// are gone; the button is a control of its own, so it also stays with a large font.</summary>
    private static IEnumerable<string> FillMediumRows(RemoteViews views, Context texts, Context context, BakedSnapshot s,
        IReadOnlyList<TodayRow> rows, DateTimeOffset now)
    {
        var startFocus = texts.GetString(Resource.String.widget_start_focus);
        views.SetTextViewText(Resource.Id.widget_start_focus, startFocus);
        views.SetContentDescription(Resource.Id.widget_start_focus, startFocus);
        views.SetOnClickPendingIntent(Resource.Id.widget_start_focus, WidgetTexts.FocusPage(context));
        views.SetViewVisibility(Resource.Id.widget_start_focus, global::Android.Views.ViewStates.Visible);

        var spoken = new List<string>();
        string? Show(int viewId, TodayRow row, Func<string> text)
        {
            if (!rows.Contains(row))
            {
                views.SetViewVisibility(viewId, global::Android.Views.ViewStates.Gone);
                return null;
            }
            var value = text();
            views.SetTextViewText(viewId, value);
            views.SetViewVisibility(viewId, global::Android.Views.ViewStates.Visible);
            return value;
        }

        if (Show(Resource.Id.widget_row_week, TodayRow.Week,
                () => $"{FormatMinutes(texts, s.WeekMinutes)} {texts.GetString(Resource.String.widget_this_week)}") is { } week)
            spoken.Add(week);
        if (Show(Resource.Id.widget_row_streak, TodayRow.Streak, () => $"🔥 {Streak(texts, s.StreakDays)}") is { } streak)
            spoken.Add(streak);
        // The running session takes the place of the next one in the same row.
        var sessionRow = rows.Contains(TodayRow.CurrentSession) ? TodayRow.CurrentSession : TodayRow.NextSession;
        if (Show(Resource.Id.widget_row_session, sessionRow, () => sessionRow == TodayRow.CurrentSession
                ? $"▶ {s.CurrentTitle} · {string.Format(texts.GetString(Resource.String.widget_until)!, s.CurrentEndsAt!.Value.ToLocalTime().ToString("HH:mm"))}"
                : $"→ {FormatNext(s.NextStartsAt!.Value, now, s.Language)} {s.NextTitle}") is { } session)
            spoken.Add(session);
        return spoken;
    }

    private static void HideMediumRows(RemoteViews views)
    {
        foreach (var id in new[] { Resource.Id.widget_start_focus, Resource.Id.widget_row_week, Resource.Id.widget_row_streak, Resource.Id.widget_row_session })
            views.SetViewVisibility(id, global::Android.Views.ViewStates.Gone);
    }

    private readonly record struct BakedSnapshot(
        int TodayMinutes, int WeekMinutes, int StreakDays,
        string? NextTitle, DateTimeOffset? NextStartsAt,
        string? CurrentTitle, DateTimeOffset? CurrentEndsAt,
        TimerCardState? Timer,
        string? Language);

    /// <summary>Counterpart to loadSnapshot+baked in StudyTodayWidget.swift: read the raw JSON,
    /// zero out on rollover, add in the elapsed portion of the ongoing study session.</summary>
    private static BakedSnapshot? LoadBakedSnapshot()
    {
        try
        {
            var path = WidgetTexts.SnapshotPath;
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;

            int GetInt(string name) => root.TryGetProperty(name, out var p) ? p.GetInt32() : 0;
            string? GetString(string name) => root.TryGetProperty(name, out var p) ? p.GetString() : null;
            DateTimeOffset? GetEpoch(string name) => root.TryGetProperty(name, out var p)
                ? DateTimeOffset.FromUnixTimeSeconds(p.GetInt64()) : null;

            var now = DateTimeOffset.Now;
            var today = DateTime.Now.Date;
            var todayMinutes = GetInt("todayMinutes");
            var weekMinutes = GetInt("weekMinutes");

            // Day/week rollover (week starts on Monday, like StudyMetrics.WeekStartOf).
            if (DateTime.TryParse(GetString("day"), out var snapshotDay) && snapshotDay.Date != today)
            {
                todayMinutes = 0;
                var offset = ((int)today.DayOfWeek + 6) % 7;
                if (snapshotDay.Date < today.AddDays(-offset)) weekMinutes = 0;
            }

            var currentStart = GetEpoch("currentStartsAt");
            var currentEnd = GetEpoch("currentEndsAt");
            if (currentStart is { } start && currentEnd is { } end)
            {
                var accrued = (int)(((currentEnd < now ? end : now) - start).TotalMinutes);
                if (accrued > 0) { todayMinutes += accrued; weekMinutes += accrued; }
            }

            return new BakedSnapshot(
                todayMinutes, weekMinutes, GetInt("streakDays"),
                GetString("nextTitle"), GetEpoch("nextStartsAt"),
                currentEnd is { } ce && ce > now ? GetString("currentTitle") : null, currentEnd,
                TimerCardSchedule.FromWidgetSnapshot(
                    root.TryGetProperty("timerRunning", out var tr) && tr.GetBoolean(),
                    root.TryGetProperty("timerIsBreak", out var tb) && tb.GetBoolean(),
                    GetEpoch("timerEndsAt"), GetInt("timerRound"), GetInt("timerRounds"),
                    GetInt("timerFocusSeconds"), GetInt("timerBreakSeconds")),
                GetString("language"));
        }
        catch
        {
            return null;
        }
    }

    internal static string FormatMinutes(Context texts, int minutes) =>
        minutes >= 60
            ? string.Format(texts.GetString(Resource.String.widget_hours)!, minutes / 60, minutes % 60)
            : string.Format(texts.GetString(Resource.String.widget_minutes)!, minutes);

    /// <summary>"1 day" / "5 days" with the plural rules of the language (widget_days).</summary>
    private static string Days(Context texts, int days) =>
        string.Format(texts.Resources!.GetQuantityString(Resource.Plurals.widget_days, days), days);

    /// <summary>"1 day in a row" / "5 days in a row" (widget_streak), likewise.</summary>
    private static string Streak(Context texts, int days) =>
        string.Format(texts.Resources!.GetQuantityString(Resource.Plurals.widget_streak, days), days);

    private static string FormatNext(DateTimeOffset start, DateTimeOffset now, string? language)
    {
        var local = start.ToLocalTime();
        return TodayWidgetPlan.NextIsToday(start, now)
            ? local.ToString("HH:mm")
            : local.ToString("ddd HH:mm", WidgetTexts.CultureFor(language));
    }
}

/// <summary>The second picker entry of the "Study progress" widget: the same card, added at 4 x 2 cells like the iOS
/// systemMedium family. Only the default size differs (xml/studylife_widget_medium_info.xml); the drawing is the base
/// class's, so a card of either entry looks the same at the same size.</summary>
[BroadcastReceiver(Label = "@string/widget_label", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_widget_medium_info")]
public class StudyTodayMediumWidgetProvider : StudyTodayWidgetProvider
{
    protected override HomeWidgetEntry Entry => HomeWidgetCatalog.All[1];
}

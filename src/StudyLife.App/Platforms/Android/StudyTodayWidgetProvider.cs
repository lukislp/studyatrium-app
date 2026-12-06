using System.Globalization;
using System.Text.Json;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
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
/// The texts live in Resources/values*/widget_strings.xml (the app's 26 languages). The widget shows the
/// app's language like the iOS widgets do: the snapshot carries it ("language"), see LocalizedContext.
/// </summary>
[BroadcastReceiver(Label = "@string/widget_label", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/studylife_widget_info")]
public class StudyTodayWidgetProvider : AppWidgetProvider
{
    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;
        foreach (var id in appWidgetIds)
        {
            try { appWidgetManager.UpdateAppWidget(id, BuildViews(context)); }
            catch { /* Widget rendering is best effort - never crash the app/the receiver */ }
        }
    }

    /// <summary>Called by HomeWidgetSnapshot after every snapshot write.</summary>
    public static void UpdateAll(Context context)
    {
        var manager = AppWidgetManager.GetInstance(context);
        if (manager is null) return;
        var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(StudyTodayWidgetProvider)));
        var ids = manager.GetAppWidgetIds(component);
        if (ids is { Length: > 0 })
            new StudyTodayWidgetProvider().OnUpdate(context, manager, ids);
    }

    private static RemoteViews BuildViews(Context context)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_study_today);

        // Tapping opens the app (like the iOS widget).
        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (launchIntent is not null)
        {
            launchIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
            var pending = PendingIntent.GetActivity(context, 4712, launchIntent,
                PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            // One tap target for the whole card (TalkBack: one stop), not one per text.
            views.SetOnClickPendingIntent(Resource.Id.widget_root, pending);
        }

        var snapshot = LoadBakedSnapshot();
        if (snapshot is null)
        {
            // No snapshot (signed out, first start): no timer either, so no phase end alarm.
            TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Widget);
            views.SetViewVisibility(Resource.Id.widget_chrono, global::Android.Views.ViewStates.Gone);
            views.SetViewVisibility(Resource.Id.widget_value, global::Android.Views.ViewStates.Gone);
            var openApp = context.GetString(Resource.String.widget_open_app);
            views.SetTextViewText(Resource.Id.widget_header, "StudyAtrium");
            views.SetTextViewText(Resource.Id.widget_subtitle, openApp);
            views.SetTextViewText(Resource.Id.widget_footer, "");
            views.SetContentDescription(Resource.Id.widget_root, WidgetDescription.Compose("StudyAtrium", openApp));
            return views;
        }

        var s = snapshot.Value;
        var texts = LocalizedContext(context, s.Language);
        var now = DateTimeOffset.Now;
        var week = string.Format(texts.GetString(Resource.String.widget_week)!, FormatMinutes(texts, s.WeekMinutes));
        var footer = s.StreakDays > 0
            ? $"🔥 {Days(texts, s.StreakDays)} · {week}"
            : week;

        // What TalkBack reads for the whole card (set once at the end): the texts the branch shows, in order.
        // The ticking Chronometer is left out - a value that changes every second would only be noise.
        string? spokenHeader, spokenValue = null, spokenSubtitle;

        // The phase that runs now: the snapshot holds the phase of the last write, the schedule steps on to
        // the following phases (focus, break, next round) or to the end of the timer (null).
        var timer = s.Timer is { } stored ? TimerCardSchedule.At(stored, now) : null;
        if (timer is null) TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Widget);

        if (timer is not null)
        {
            // Focus timer is running. An alarm at the phase end draws the next phase, also while the app sleeps.
            // When it rings on time, the system Chronometer counts the phase down itself (SetChronometerCountDown
            // from API 24 - our minimum is above that); when Android may deliver it minutes late (no exact alarm
            // permission), the widget shows the phase end as a time of day instead - a chronometer would count
            // into negative values meanwhile.
            var onTime = TimerPhaseAlarm.Schedule(context, TimerPhaseAlarm.Target.Widget, timer.EndsAt);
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
            spokenSubtitle = StudiedToday(texts, s.TodayMinutes);
            views.SetTextViewText(Resource.Id.widget_subtitle, spokenSubtitle);
        }
        else if (s.CurrentTitle is not null && s.CurrentEndsAt is { } currentEnd && currentEnd > now)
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
            spokenSubtitle = string.Format(texts.GetString(Resource.String.widget_study_until)!, currentEnd.ToLocalTime().ToString("HH:mm"));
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
            if (s.NextTitle is not null && s.NextStartsAt is { } nextStart && nextStart > now)
                footer += $" · → {FormatNext(nextStart, s.Language)} {s.NextTitle}";
        }
        views.SetTextViewText(Resource.Id.widget_footer, footer);
        views.SetContentDescription(Resource.Id.widget_root,
            WidgetDescription.Compose(spokenHeader, spokenValue, spokenSubtitle, footer));
        return views;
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
            var path = Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory,
                StudyLife.App.Services.HomeWidgetSnapshot.SnapshotFileName);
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

    /// <summary>A context whose resources are in the app's language from the snapshot ("de", "pt-BR", ...),
    /// the way the iOS widgets pick it. Without one (an older snapshot) the context is returned as it is:
    /// the system / per-app language; a language without widget strings shows the English default.</summary>
    private static Context LocalizedContext(Context context, string? language)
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

    private static string FormatMinutes(Context texts, int minutes) =>
        minutes >= 60
            ? string.Format(texts.GetString(Resource.String.widget_hours)!, minutes / 60, minutes % 60)
            : string.Format(texts.GetString(Resource.String.widget_minutes)!, minutes);

    private static string StudiedToday(Context texts, int minutes) =>
        string.Format(texts.GetString(Resource.String.widget_studied_today)!, FormatMinutes(texts, minutes));

    /// <summary>"1 day" / "5 days" with the plural rules of the language (widget_days).</summary>
    private static string Days(Context texts, int days) =>
        string.Format(texts.Resources!.GetQuantityString(Resource.Plurals.widget_days, days), days);

    private static string FormatNext(DateTimeOffset start, string? language)
    {
        var local = start.ToLocalTime();
        return local.Date == DateTime.Now.Date
            ? local.ToString("HH:mm")
            : local.ToString("ddd HH:mm", CultureFor(language));
    }

    /// <summary>The culture for the weekday names; the app language when .NET knows it, else the current one.</summary>
    private static CultureInfo CultureFor(string? language)
    {
        try
        {
            return string.IsNullOrEmpty(language) ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.CurrentCulture;
        }
    }
}

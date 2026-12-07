using System.Text.Json;
using StudyLife.App.Core;
using StudyLife.Client.Models;
using StudyLife.Client.Services;
using StudyLife.Shared;

namespace StudyLife.App.Services;

/// <summary>
/// Writes the data snapshot for the home screen widgets and the Siri queries of the App Intents
/// extension to the App Group container and then triggers the timeline reload. Both read it with
/// one Swift reader (native/shared/Sources/StudySnapshot/StudySnapshotStore.swift); the location and
/// the four counters every reader needs are <see cref="StudySnapshotContract"/>. The readers
/// deliberately make no network calls of their own (no session token outside the app process) - they
/// show the state as of the last app contact; day/week rollover is zeroed out on the Swift side.
/// Metric semantics match the dashboard exactly: "studied" = StudyMetrics.IsStudied,
/// streak = StudyMetrics.CalcStreak.
/// </summary>
public static class HomeWidgetSnapshot
{
    public const string AppGroupId = StudySnapshotContract.AppGroupId;
    public const string SnapshotFileName = StudySnapshotContract.FileName;
    private const int UpcomingActivityLeadMinutes = 15;

#if IOS
    /// <summary>Which planned session the "next session starts soon" Live Activity currently
    /// shows (null = none) - a plain static field is enough since UpdateAsync is called fresh
    /// from several AppRoot.razor call sites and this only needs to de-dup repeat calls for the
    /// SAME session, not persist across app restarts (ActivityKit itself already survives those).</summary>
    private static DateTime? _upcomingActivityStartsAt;
#endif

    /// <summary>
    /// Wipes what the app keeps about the user outside the web view's own storage when they sign
    /// out (any sign-out, see SignOutLocalCopies) or delete their account: the snapshot behind the home
    /// screen widget (iOS App Group container / Android app data), the copy relayed to a paired
    /// Apple Watch, and the "next session starts soon" Live Activity. A signed-out or deleted
    /// account must not keep showing its courses and sessions on the lock screen. Best effort like <see cref="UpdateAsync"/>.
    /// </summary>
    public static async Task ClearAsync()
    {
#if IOS || ANDROID
        try
        {
#if IOS
            var container = Foundation.NSFileManager.DefaultManager.GetContainerUrl(AppGroupId);
            if (container?.Path is string dir)
            {
                var path = Path.Combine(dir, SnapshotFileName);
                if (File.Exists(path)) File.Delete(path);
            }
            TimerLiveActivity.ReloadHomeWidgets();
            WatchBridge.PushSnapshot(EmptySnapshot());
            if (_upcomingActivityStartsAt != null)
            {
                UpcomingSessionActivity.End();
                _upcomingActivityStartsAt = null;
            }
#else
            var path = Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, SnapshotFileName);
            if (File.Exists(path)) File.Delete(path);
            AndroidHomeWidgets.UpdateAll(global::Android.App.Application.Context);
            AndroidUpcomingSession.End();
#endif
        }
        catch { /* best effort - see the summary */ }
#endif
        await Task.CompletedTask;
    }

#if IOS
    /// <summary>A snapshot with every number at zero and every list empty, so a Watch that still
    /// holds the last real one replaces it (the Watch has no "delete" message, only contexts).</summary>
    private static byte[] EmptySnapshot()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            StudySnapshotContract.WriteCounters(json, DateTime.Now, todayMinutes: 0, weekMinutes: 0, streakDays: 0);
            foreach (var name in new[]
            {
                "weeklyGoalMinutes", "ectsEarned", "ectsTotal", "weekMinutesPrevious", "allTimeHours",
            })
                json.WriteNumber(name, 0);
            foreach (var name in new[] { "modes", "recentSessions", "courses", "upcomingSessions", "dailyMinutes" })
            {
                json.WriteStartArray(name);
                json.WriteEndArray();
            }
            json.WriteEndObject();
        }
        return stream.ToArray();
    }
#endif

    /// <summary>Writes the snapshot for the widgets and the paired Watch (see <see cref="BuildAsync"/>). <paramref name="clock"/>
    /// is the app's clock (the store screenshot mode pins it); null is the system clock.</summary>
    public static async Task UpdateAsync(AppStateService state, TimerService? timer = null, bool justCompleted = false, bool standNudge = false,
        TimeProvider? clock = null)
    {
#if IOS || ANDROID
        try
        {
            var snapshot = await BuildAsync(state, clock ?? TimeProvider.System, timer, justCompleted, standNudge);
            // Fire-and-forget: a missed/delayed celebration notification must never hold up
            // the widget snapshot write.
            _ = StreakMilestones.CheckAndCelebrateAsync(snapshot.StreakDays);
#if IOS
            var now = snapshot.Now;
            var next = snapshot.Next;
            // iOS: widget runs as its own extension process - handed over via App Group.
            var container = Foundation.NSFileManager.DefaultManager.GetContainerUrl(AppGroupId);
            if (container?.Path is not string dir) return; // Entitlement missing (e.g. simulator without a profile)
            await File.WriteAllBytesAsync(Path.Combine(dir, SnapshotFileName), snapshot.Json);
            TimerLiveActivity.ReloadHomeWidgets();
            // Same payload, relayed to a paired Apple Watch (if any) - see WatchBridge.cs.
            WatchBridge.PushSnapshot(snapshot.Json);

            // "Next session starts soon" Live Activity: skipped while a focus timer is
            // actively running - a countdown to a session you're already mid-way through
            // studying would just be noise on top of the timer's own Live Activity.
            var timerActive = timer is { IsRunning: true };
            if (!timerActive && next != null && next.StartTime <= now.AddMinutes(UpcomingActivityLeadMinutes))
            {
                if (_upcomingActivityStartsAt != next.StartTime)
                {
                    var upcomingTitle = string.IsNullOrWhiteSpace(next.Topic) ? next.CourseName : next.Topic!;
                    UpcomingSessionActivity.Start(upcomingTitle, new DateTimeOffset(next.StartTime));
                    _upcomingActivityStartsAt = next.StartTime;
                }
            }
            else if (_upcomingActivityStartsAt != null)
            {
                UpcomingSessionActivity.End();
                _upcomingActivityStartsAt = null;
            }
#else
            // Android: the AppWidgetProvider runs in the app process - the normal app data
            // directory is enough; afterwards re-render all widget instances directly.
            var dir = Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
            await File.WriteAllBytesAsync(Path.Combine(dir, SnapshotFileName), snapshot.Json);
            AndroidHomeWidgets.UpdateAll(global::Android.App.Application.Context);

            // "Next session starts soon" card (the Android counterpart of the Live Activity above, same lead and
            // same skip while a focus timer runs - UpcomingSessionPlan): a notification, scheduled by an alarm
            // when the session is further ahead than the lead so it appears while the app sleeps.
            var upcoming = snapshot.Next is { } nextSession
                ? new StudyLife.App.Core.UpcomingSession(
                    string.IsNullOrWhiteSpace(nextSession.Topic) ? nextSession.CourseName : nextSession.Topic!,
                    new DateTimeOffset(nextSession.StartTime))
                : null;
            AndroidUpcomingSession.Apply(upcoming, timer is { IsRunning: true }, new DateTimeOffset(snapshot.Now));
#endif
        }
        catch { /* Widget update is best effort - app functionality doesn't depend on it */ }
#else
        await Task.CompletedTask;
#endif
    }

    /// <summary>The snapshot's JSON (the bytes the widgets read and the Watch receives) plus what the caller
    /// needs besides: the streak (milestone notifications), the next planned session (Live Activity) and the
    /// moment it was computed for.</summary>
    public sealed record Snapshot(byte[] Json, int StreakDays, StudySession? Next, DateTime Now);

    /// <summary>Computes the snapshot for the moment <paramref name="clock"/> reads. No side effects: it only
    /// reads through <paramref name="state"/>; <see cref="UpdateAsync"/> writes it, the store screenshot mode
    /// hands it to the Watch simulator.</summary>
    public static async Task<Snapshot> BuildAsync(AppStateService state, TimeProvider clock, TimerService? timer = null,
        bool justCompleted = false, bool standNudge = false)
    {
        var sessions = await state.GetSessionsAsync();
        var now = clock.GetLocalNow().DateTime;
        var today = now.Date;
        var weekStart = StudyMetrics.WeekStartOf(now);

        // IsStudied operates on the DTO - here the same formula is applied to the client model.
        // Deliberately ONLY completed/finished sessions: the elapsed portion of the study
        // session CURRENTLY in progress is added by the Swift side itself, minute by minute
        // (baked(_:at:) in StudyTodayWidget.swift, fed from currentStartsAt/-EndsAt)
        // - counting it here as well would double it.
        var studied = sessions.Where(s => s.IsCompleted || s.EndTime <= now).ToList();
        var todayMinutes = (int)studied
            .Where(s => s.StartTime.Date == today)
            .Sum(s => (s.EndTime - s.StartTime).TotalMinutes);
        var weekMinutes = (int)studied
            .Where(s => s.StartTime.Date >= weekStart)
            .Sum(s => (s.EndTime - s.StartTime).TotalMinutes);
        // Streak needs a much longer look-back than GetSessionsAsync() provides (api/sessions
        // only covers -7d/+90d, see SessionsController.GetAll) - a real streak longer than a
        // week would silently truncate to whatever fits in that window. Same long-range query
        // and HistoryDays as Index.razor.cs's own streak calculation, so both agree.
        var streakHistory = await state.GetJsonCachedAsync<List<StudySessionDto>>(
            "api/sessions/history?days=400&onlyCompleted=false") ?? new();
        var streak = StudyMetrics.CalcStreak(
            streakHistory.Where(s => StudyMetrics.IsStudied(s, now)).Select(s => s.StartTime), today);
        var next = sessions
            .Where(s => !s.IsCompleted && s.StartTime > now)
            .OrderBy(s => s.StartTime)
            .FirstOrDefault();
        // Currently running planned study session (calendar session): the widget shows it
        // in the stats view as the "Now" line (takes priority over "next session").
        var current = sessions
            .Where(s => !s.IsCompleted && s.StartTime <= now && s.EndTime > now)
            .OrderBy(s => s.EndTime)
            .FirstOrDefault();
        // Watch stats view "plan for the rest of the week": every remaining planned
        // session through the end of the current week (not just the single nearest
        // "next" one) - sessions' -7d/+90d window comfortably covers this.
        var weekEnd = weekStart.AddDays(7);
        var upcomingSessions = sessions
            .Where(s => !s.IsCompleted && s.StartTime > now && s.StartTime.Date < weekEnd)
            .OrderBy(s => s.StartTime)
            .ToList();
        // Watch mode picker (Phase "alles ausser Siri"): same built-in + custom combination
        // Focus.razor uses, so picking a mode on the Watch offers exactly the same choices
        // as picking one on the phone.
        var settings = await state.GetSettingsAsync();
        var modes = CustomTimerModes.Combined(settings.CustomTimerModes);
        // Weekly goal ring: completes at the MINIMUM of the weekly target range (owner decision
        // 2026-11-29: reaching the minimum is "on target", the same threshold the dashboard's
        // quota tile, the weekly plan and the metrics API use). weekMinutes above is studied time
        // only, so planned sessions never fill the ring. Without a minimum the ring falls back to
        // the maximum, and is hidden (0) when no goal is configured.
        var weeklyGoalHours = settings.WeeklyGoalMinHours > 0 ? settings.WeeklyGoalMinHours : settings.WeeklyGoalMaxHours;
        var weeklyGoalMinutes = weeklyGoalHours * 60;
        // Watch recent-sessions list: the near-term GetSessionsAsync() window (-7d/+90d) is
        // plenty for "recent" (unlike streak, which genuinely needs the long-range query above).
        var recentSessions = studied.OrderByDescending(s => s.StartTime).Take(5).ToList();

        // Course progress widget: same overall-completion metric as the Dashboard
        // (CourseCatalog.CalcTotalEcts/CalcEctsEarned), plus per-course all-time hours
        // (streakHistory's long-range window, not the narrow recentSessions one) for the
        // active (non-completed) courses studied the most.
        var allCourses = await state.GetCoursesAsync();
        var groupQuotas = await state.GetActiveGroupQuotasAsync();
        var ectsTotal = CourseCatalog.CalcTotalEcts(allCourses, groupQuotas);
        var ectsEarned = CourseCatalog.CalcEctsEarned(allCourses, settings.CompletedCourseIds, groupQuotas);
        var courseHours = streakHistory
            .Where(s => StudyMetrics.IsStudied(s, now) && !settings.CompletedCourseIds.Contains(s.CourseId))
            .GroupBy(s => s.CourseId)
            .Select(g => (CourseId: g.Key, Hours: g.Sum(s => (s.EndTime - s.StartTime).TotalHours)))
            .OrderByDescending(g => g.Hours)
            .Take(4)
            .Join(allCourses, g => g.CourseId, c => c.Id, (g, c) => (c.Name, c.Color, g.Hours))
            .ToList();

        // Watch stats view weekly bar chart: last 7 days' totals (oldest first), same
        // "completed sessions only" rule as todayMinutes/weekMinutes above - `studied`'s
        // -7d/+90d window already fully covers this range, no need for streakHistory here.
        var dailyMinutes = Enumerable.Range(-6, 7)
            .Select(offset => today.AddDays(offset))
            .Select(day => (Day: day, Minutes: (int)studied
                .Where(s => s.StartTime.Date == day)
                .Sum(s => (s.EndTime - s.StartTime).TotalMinutes)))
            .ToList();
        // Watch stats view "vs. last week" comparison: needs streakHistory (the 7d/90d
        // `sessions` window only reaches 7 days back, not the 7-14-days-ago range).
        var weekMinutesPrevious = (int)streakHistory
            .Where(s => StudyMetrics.IsStudied(s, now)
                && s.StartTime.Date >= weekStart.AddDays(-7) && s.StartTime.Date < weekStart)
            .Sum(s => (s.EndTime - s.StartTime).TotalMinutes);
        // Watch stats view "insgesamt gelernt": all-time total across every studied
        // session in streakHistory's window, not just the top-4 active courses above.
        var allTimeHours = streakHistory
            .Where(s => StudyMetrics.IsStudied(s, now))
            .Sum(s => (s.EndTime - s.StartTime).TotalHours);

        // Utf8JsonWriter instead of JsonSerializer<T>: reflection-free and therefore immune to
        // the IL trimming of the iOS release build (same lesson as the capabilities
        // query in Setup.razor).
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            // day, todayMinutes, weekMinutes, streakDays: what the widgets and the Siri queries need.
            StudySnapshotContract.WriteCounters(json, now, todayMinutes, weekMinutes, streak);
            // The app's UI language: the widgets (their own process, with the phone's language) show
            // this one, so the widget never mixes the app's language with the system's.
            json.WriteString("language", LocalDate.Language);
            json.WriteNumber("weeklyGoalMinutes", weeklyGoalMinutes);
            json.WriteNumber("ectsEarned", ectsEarned);
            json.WriteNumber("ectsTotal", ectsTotal);
            json.WriteNumber("weekMinutesPrevious", weekMinutesPrevious);
            json.WriteNumber("allTimeHours", Math.Round(allTimeHours, 1));
            // Watch rating prompt: an unambiguous "a focus round just completed" signal -
            // unlike the running/not-running diff (which can't tell completed apart from
            // paused/stopped), this only ever gets a fresh value from HandleSessionCompleteForWidget.
            if (justCompleted)
                json.WriteNumber("sessionCompletedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            // Stand/stretch nudge for long focus rounds (>=45min, every 45min) - same
            // unambiguous one-shot-timestamp pattern as sessionCompletedAt, so the Watch
            // can diff it and fire a haptic/notification exactly once per nudge.
            if (standNudge)
                json.WriteNumber("standNudgeAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (next is not null)
            {
                var title = string.IsNullOrWhiteSpace(next.Topic) ? next.CourseName : next.Topic!;
                json.WriteString("nextTitle", title);
                json.WriteNumber("nextStartsAt",
                    new DateTimeOffset(next.StartTime).ToUnixTimeSeconds());
            }
            if (current is not null)
            {
                var title = string.IsNullOrWhiteSpace(current.Topic) ? current.CourseName : current.Topic!;
                json.WriteString("currentTitle", title);
                json.WriteNumber("currentStartsAt",
                    new DateTimeOffset(current.StartTime).ToUnixTimeSeconds());
                json.WriteNumber("currentEndsAt",
                    new DateTimeOffset(current.EndTime).ToUnixTimeSeconds());
            }
            // Running timer (not paused): phase end derived from SecondsLeft -
            // the wall-clock-based TimerService keeps the value exact. The widget then
            // counts down on its own via Text(timerInterval:).
            if (timer is { IsRunning: true })
            {
                json.WriteBoolean("timerRunning", true);
                json.WriteBoolean("timerIsBreak", timer.IsBreak);
                json.WriteNumber("timerEndsAt",
                    DateTimeOffset.UtcNow.AddSeconds(timer.SecondsLeft).ToUnixTimeSeconds());
                // Round and phase lengths: the Android widget works out the following phases itself when
                // an alarm wakes it at the phase end (TimerCardSchedule.FromWidgetSnapshot).
                if (timer.CurrentMode is { } timerMode)
                {
                    json.WriteNumber("timerRound", timer.CurrentRound);
                    json.WriteNumber("timerRounds", timerMode.Rounds);
                    json.WriteNumber("timerFocusSeconds", timerMode.FocusMinutes * 60);
                    json.WriteNumber("timerBreakSeconds", timerMode.BreakMinutes * 60);
                }
            }
            json.WriteStartArray("modes");
            foreach (var mode in modes)
            {
                json.WriteStartObject();
                json.WriteNumber("id", mode.Id);
                json.WriteString("name", mode.Name);
                json.WriteString("emoji", mode.Emoji);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("recentSessions");
            foreach (var session in recentSessions)
            {
                var title = string.IsNullOrWhiteSpace(session.Topic) ? session.CourseName : session.Topic!;
                json.WriteStartObject();
                json.WriteString("title", title);
                json.WriteNumber("startsAt", new DateTimeOffset(session.StartTime).ToUnixTimeSeconds());
                json.WriteNumber("minutes", (int)(session.EndTime - session.StartTime).TotalMinutes);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("courses");
            foreach (var course in courseHours)
            {
                json.WriteStartObject();
                json.WriteString("name", course.Name);
                json.WriteString("color", course.Color);
                json.WriteNumber("hours", Math.Round(course.Hours, 1));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("upcomingSessions");
            foreach (var session in upcomingSessions)
            {
                var title = string.IsNullOrWhiteSpace(session.Topic) ? session.CourseName : session.Topic!;
                json.WriteStartObject();
                json.WriteString("title", title);
                json.WriteNumber("startsAt", new DateTimeOffset(session.StartTime).ToUnixTimeSeconds());
                json.WriteNumber("minutes", (int)(session.EndTime - session.StartTime).TotalMinutes);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("dailyMinutes");
            foreach (var d in dailyMinutes)
            {
                json.WriteStartObject();
                json.WriteString("day", d.Day.ToString("yyyy-MM-dd"));
                json.WriteNumber("minutes", d.Minutes);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return new Snapshot(stream.ToArray(), streak, next, now);
    }
}

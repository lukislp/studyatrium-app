using Android.App;
using Android.Content;

namespace StudyLife.App;

/// <summary>
/// The alarm at a focus timer phase end: it wakes the app's process (or starts it) so the timer
/// notification and the home screen widget switch to the next phase while the app sleeps or was swiped
/// away. Exact when the app may schedule exact alarms (Android 12 and 13 grant that by default, from
/// Android 14 the user grants "Alarms and reminders" in the app's settings); otherwise an inexact alarm in
/// a window, which Android may deliver some minutes late - the card and the widget are drawn so that they
/// never count below zero meanwhile (NotificationTimerCard, StudyTodayWidgetProvider).
/// </summary>
internal static class TimerPhaseAlarm
{
    /// <summary>The two independent alarms (each rings at its own phase end and draws its own surface).</summary>
    internal enum Target
    {
        Notification = 4720,
        Widget = 4721,
        /// <summary>The alarm that shows the "next session starts soon" notification at its lead time
        /// (NotificationUpcomingSessionCard): the same wake-up mechanism, a different moment.</summary>
        Upcoming = 4722,
    }

    /// <summary>The window of an inexact alarm. Android 12+ stretches it to its own minimum (10 minutes) for
    /// apps without the exact alarm permission; older versions keep it.</summary>
    private const long InexactWindowMs = 60_000;

    /// <summary>Whether an alarm set now would ring on time.</summary>
    internal static bool CanRingOnTime(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return true;
        var manager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        return manager?.CanScheduleExactAlarms() == true;
    }

    /// <summary>Sets (or moves) the alarm of <paramref name="target"/> to <paramref name="at"/>. Returns
    /// whether it rings on time (exact). Best effort: a failure leaves the surface as it is until the app
    /// draws it again.</summary>
    internal static bool Schedule(Context context, Target target, DateTimeOffset at)
    {
        try
        {
            var manager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
            if (manager is null) return false;
            var pending = PendingFor(context, target);
            var triggerAt = at.ToUnixTimeMilliseconds();
            if (CanRingOnTime(context))
            {
                manager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
                return true;
            }
            manager.SetWindow(AlarmType.RtcWakeup, triggerAt, InexactWindowMs, pending);
            return false;
        }
        catch (Java.Lang.SecurityException)
        {
            return false;
        }
    }

    internal static void Cancel(Context context, Target target)
    {
        try
        {
            var manager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
            manager?.Cancel(PendingFor(context, target));
        }
        catch { /* nothing scheduled or the service is gone - nothing to cancel */ }
    }

    private static PendingIntent PendingFor(Context context, Target target)
    {
        var intent = new Intent(context, typeof(TimerCardReceiver));
        intent.SetAction(target switch
        {
            Target.Widget => TimerCardReceiver.ActionWidgetPhaseEnd,
            Target.Upcoming => TimerCardReceiver.ActionUpcomingSession,
            _ => TimerCardReceiver.ActionPhaseEnd,
        });
        return PendingIntent.GetBroadcast(context, (int)target, intent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }
}

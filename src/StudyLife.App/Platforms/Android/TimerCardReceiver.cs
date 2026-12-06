using Android.Content;

namespace StudyLife.App;

/// <summary>
/// The buttons of the timer notification, the phase end alarms and the alarm ahead of an upcoming session
/// (TimerPhaseAlarm) arrive here: the
/// Android counterpart of the Live Activity's App Intents (StudyLifeTimerToggleIntent,
/// StudyLifeTimerResetIntent), which run in the app's process too. Not exported: only the app's own
/// PendingIntents (notification actions, alarms) reach it.
/// </summary>
[BroadcastReceiver(Exported = false)]
public class TimerCardReceiver : BroadcastReceiver
{
    internal const string ActionToggle = "studylife.timer.TOGGLE";
    internal const string ActionReset = "studylife.timer.RESET";
    internal const string ActionPhaseEnd = "studylife.timer.PHASE_END";
    internal const string ActionWidgetPhaseEnd = "studylife.timer.WIDGET_PHASE_END";
    internal const string ActionUpcomingSession = "studylife.upcoming.SHOW";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        try
        {
            switch (intent?.Action)
            {
                case ActionToggle:
                    NotificationTimerCard.Instance.OnToggleButton(context);
                    break;
                case ActionReset:
                    NotificationTimerCard.Instance.OnResetButton(context);
                    break;
                case ActionPhaseEnd:
                    NotificationTimerCard.Instance.OnPhaseEnd(context);
                    break;
                case ActionWidgetPhaseEnd:
                    AndroidHomeWidgets.UpdateAll(context);
                    break;
                case ActionUpcomingSession:
                    NotificationUpcomingSessionCard.Instance.OnAlarm(context);
                    break;
            }
        }
        catch { /* best effort, like the widget: never crash the receiver */ }
    }
}

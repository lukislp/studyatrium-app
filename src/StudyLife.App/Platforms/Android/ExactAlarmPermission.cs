using Android.App;
using Android.Content;
using Android.Provider;
using StudyLife.App.Core;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace StudyLife.App;

/// <summary>
/// The Android adapter of <see cref="IExactAlarmPermission"/>: asks whether the app may set exact alarms
/// (AlarmManager.CanScheduleExactAlarms, Android 12+), keeps the "asked once" flag in the app preferences
/// and shows the explanation as a native dialog, the same mechanism as SharedTextConfirmation. "Open
/// settings" starts the system screen "Alarms and reminders" of this app (ACTION_REQUEST_SCHEDULE_EXACT_ALARM);
/// "Not now" just closes it. The answer is never asked for again; a later grant is noticed when the app
/// resumes (<see cref="NotificationTimerCard.OnAppResumed"/>).
/// </summary>
public sealed class ExactAlarmPermission : IExactAlarmPermission
{
    public static ExactAlarmPermission Instance { get; } = new();

    internal const string AskedKey = "exact_alarm_asked";

    private ExactAlarmPermission() { }

    public bool IsApplicable => OperatingSystem.IsAndroidVersionAtLeast(31);

    public bool IsGranted => TimerPhaseAlarm.CanRingOnTime(Android.App.Application.Context);

    public bool WasAsked => Preferences.Default.Get(AskedKey, false);

    public void Ask()
    {
        if (Platform.CurrentActivity is not Activity activity) return; // no screen: stay unasked, try at the next start
        Preferences.Default.Set(AskedKey, true);
        activity.RunOnUiThread(() =>
        {
            try
            {
                var builder = new AlertDialog.Builder(activity);
                builder.SetTitle(Resource.String.exact_alarm_title);
                builder.SetMessage(Resource.String.exact_alarm_message);
                builder.SetCancelable(true);
                builder.SetNegativeButton(Resource.String.exact_alarm_not_now, (_, _) => { });
                builder.SetPositiveButton(Resource.String.exact_alarm_open, (_, _) => OpenSettings(activity));
                builder.Show();
            }
            catch { /* the activity is going away - the timer simply keeps its inexact alarm */ }
        });
    }

    private static void OpenSettings(Activity activity)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return;

        try
        {
            var intent = new Intent(Settings.ActionRequestScheduleExactAlarm,
                Android.Net.Uri.Parse("package:" + activity.PackageName));
            activity.StartActivity(intent);
        }
        catch { /* no settings screen on this device - nothing more to offer */ }
    }
}
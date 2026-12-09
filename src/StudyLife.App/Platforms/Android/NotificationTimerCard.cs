using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// The Android adapter of the timer card port (<see cref="ITimerLiveCard"/>), the counterpart of the iOS
/// Live Activity: the running focus timer as an ongoing notification with the timer's name, the phase
/// (focus, break, paused), "Round x of y", the system chronometer counting the phase down (it keeps counting
/// while Android freezes the app, like Text(timerInterval:) on iOS) and the buttons Pause/Resume and Reset.
/// On Android 16 it asks to be promoted to a Live Update (status bar chip, lock screen) and shows the rounds
/// as a segmented progress bar (Notification.ProgressStyle); before that it is a normal ongoing notification.
///
/// iOS learns the next phase from the server's push while the app sleeps. Here an alarm at the phase end
/// (TimerPhaseAlarm) wakes the app's receiver, which works the next phase out of the stored state
/// (TimerCardSchedule, the same steps as the timer) and draws it, also after the app was swiped away. The
/// notification additionally times out at the phase end, so it never counts below zero even when Android
/// delivers the alarm late (no exact alarm permission): it is then gone until the alarm draws the next
/// phase or the app is opened.
///
/// Silent: its own low-importance channel, alerted once. It is shown only while notifications are allowed
/// (the POST_NOTIFICATIONS permission the app asks for its reminders, and the channel switched on).
/// </summary>
public sealed class NotificationTimerCard : ITimerLiveCard
{
    public static NotificationTimerCard Instance { get; } = new();

    internal const string ChannelId = "studylife-timer";
    internal const int NotificationId = 4711;
    private const int ContentRequestCode = 1;
    private const int ToggleRequestCode = 4713;
    private const int ResetRequestCode = 4714;
    private const string StoreName = "studylife_timer_card";
    private const string StoreKey = "state";
    /// <summary>The extra of Notification.EXTRA_REQUEST_PROMOTED_ONGOING (Android 16), by its value: the
    /// bindings of this SDK do not have the constant yet. Ignored by older versions.</summary>
    private const string RequestPromotedOngoing = "android.requestPromotedOngoing";

    private readonly object _gate = new();

    private NotificationTimerCard() { }

    public event Action? ToggleRequested;
    public event Action? ResetRequested;

    private static Context AppContext => Android.App.Application.Context;

    public bool IsSupported
    {
        get
        {
            try
            {
                var context = AppContext;
                if (!NotificationManagerCompat.From(context)!.AreNotificationsEnabled()) return false;
                if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return true;
                EnsureChannel(context);
                var channel = Manager(context)?.GetNotificationChannel(ChannelId);
                return channel is null || channel.Importance != NotificationImportance.None;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Show(TimerCardState state)
    {
        lock (_gate)
        {
            var context = AppContext;
            Save(context, state);
            // A Show comes from the coordinator, so the timer lives in this process and the button works.
            Draw(context, state, withToggle: true);
        }
    }

    public void End()
    {
        lock (_gate) EndLocked(AppContext);
    }

    public bool HasActive
    {
        get
        {
            try
            {
                return Manager(AppContext)?.GetActiveNotifications()?.Any(n => n.Id == NotificationId) == true;
            }
            catch
            {
                return false;
            }
        }
    }

    public string LastError => "";

    /// <summary>Pause/Resume on the notification. With the app's timer in this process the coordinator
    /// pauses or resumes it (the normal flow then redraws the card). Without one (the app was swiped away
    /// and Android started the process only for this broadcast) there is no timer to pause - the same as a
    /// Live Activity button without the app on iOS - so the card is redrawn without the button instead of
    /// keeping a button that does nothing.</summary>
    internal void OnToggleButton(Context context)
    {
        var handler = ToggleRequested;
        if (handler is not null)
        {
            handler();
            return;
        }
        Redraw(context);
    }

    /// <summary>Reset on the notification: the coordinator resets the timer (its idle tick ends the card);
    /// without a timer in this process the card is ended right here, like HandleResetRequested on iOS.</summary>
    internal void OnResetButton(Context context)
    {
        var handler = ResetRequested;
        if (handler is not null)
        {
            handler();
            return;
        }
        lock (_gate) EndLocked(context);
    }

    /// <summary>The phase end alarm: draws the phase that runs now (or ends the card when the timer has
    /// finished), whether or not the app's timer is alive in this process.</summary>
    internal void OnPhaseEnd(Context context) => Redraw(context);

    /// <summary>The app came to the foreground: if the user granted "Alarms and reminders" meanwhile, the
    /// pending phase alarm is set again, now exact. Without the permission nothing changes.</summary>
    internal void OnAppResumed(Context context)
    {
        lock (_gate)
        {
            if (!TimerPhaseAlarm.CanRingOnTime(context)) return;
            var stored = TimerCardStore.Deserialize(Store(context).GetString(StoreKey, null));
            if (stored is null || stored.IsPaused || stored.EndsAt <= DateTimeOffset.Now) return;
            TimerPhaseAlarm.Schedule(context, TimerPhaseAlarm.Target.Notification, stored.EndsAt);
        }
    }

    private void Redraw(Context context)
    {
        lock (_gate)
        {
            var stored = TimerCardStore.Deserialize(Store(context).GetString(StoreKey, null));
            if (stored is null)
            {
                EndLocked(context);
                return;
            }
            var now = TimerCardSchedule.At(stored, DateTimeOffset.Now);
            if (now is null)
            {
                EndLocked(context);
                return;
            }
            Save(context, now);
            Draw(context, now, withToggle: ToggleRequested is not null);
        }
    }

    private static void EndLocked(Context context)
    {
        TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Notification);
        try { Store(context).Edit()!.Remove(StoreKey)!.Apply(); }
        catch { /* nothing stored */ }
        try { NotificationManagerCompat.From(context)!.Cancel(NotificationId); }
        catch { /* nothing shown */ }
    }

    private static void Save(Context context, TimerCardState state)
    {
        try { Store(context).Edit()!.PutString(StoreKey, TimerCardStore.Serialize(state))!.Apply(); }
        catch { /* the card still shows; only a redraw without the app would miss it */ }
    }

    private static void Draw(Context context, TimerCardState state, bool withToggle)
    {
        try
        {
            EnsureChannel(context);
            if (state.IsPaused) TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Notification);
            else TimerPhaseAlarm.Schedule(context, TimerPhaseAlarm.Target.Notification, state.EndsAt);
            Manager(context)?.Notify(NotificationId, Build(context, state, withToggle, DateTimeOffset.Now));
        }
        catch { /* no permission or similar - the timer keeps running without the card */ }
    }

    private static Notification Build(Context context, TimerCardState state, bool withToggle, DateTimeOffset now)
    {
        // The texts are Android string resources (Resources/values*/strings.xml, the app's 27 languages); the
        // context resolves them in the app's language, like the widget does. The words are the Live Activity's.
        var phase = context.GetString(state.IsPaused ? Resource.String.timer_phase_paused
            : state.IsBreak ? Resource.String.timer_phase_break : Resource.String.timer_phase_focus)!;
        var round = string.Format(context.GetString(Resource.String.timer_round)!, state.Round, state.TotalRounds);
        var secondsLeft = state.IsPaused ? Math.Max(0, state.SecondsLeft) : TimerCardSchedule.SecondsLeft(state.EndsAt, now);

        var builder = NewBuilder(context);
        builder.SetContentTitle(state.Title);
        builder.SetSmallIcon(SmallIcon(context));
        builder.SetOngoing(true);
        builder.SetOnlyAlertOnce(true);
        // Private: on a secure lock screen the system shows only that the app has a notification;
        // the timer's title and round stay hidden until unlock (or the user allows details there).
        builder.SetVisibility(NotificationVisibility.Private);
        builder.SetCategory(Notification.CategoryProgress);
        builder.SetShowWhen(false);
        if (ContentIntent(context) is { } contentIntent) builder.SetContentIntent(contentIntent);

        if (state.IsPaused)
        {
            // A frozen remainder instead of the chronometer while the timer stands still.
            var left = string.Format(context.GetString(Resource.String.timer_remaining)!, TimerCardSchedule.Clock(secondsLeft));
            builder.SetContentText($"{phase} · {round} · {left}");
            builder.SetUsesChronometer(false);
        }
        else
        {
            // The chronometer counts down to the phase end; the end as a time of day stays true however long
            // the notification sits there (and is what TalkBack reads in words while exploring the shade).
            var until = string.Format(context.GetString(Resource.String.timer_until)!,
                Android.Text.Format.DateFormat.GetTimeFormat(context)!.Format(new Java.Util.Date(state.EndsAt.ToUnixTimeMilliseconds())));
            builder.SetContentText($"{phase} · {round} · {until}");
            builder.SetWhen(state.EndsAt.ToUnixTimeMilliseconds());
            builder.SetUsesChronometer(true);
            builder.SetChronometerCountDown(true);
            // Never below zero: gone at the phase end unless the alarm has drawn the next phase by then.
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                builder.SetTimeoutAfter(Math.Max(1L, (long)secondsLeft * 1000));
        }

        // What TalkBack announces for the card: name, phase, round and the time left in words.
        var minutes = string.Format(context.GetString(Resource.String.timer_minutes)!, TimerCardSchedule.MinutesLeft(secondsLeft));
        builder.SetTicker(TimerCardSchedule.Spoken(state.Title, phase, round,
            string.Format(context.GetString(Resource.String.timer_remaining)!, minutes)));

        if (withToggle)
        {
            builder.AddAction(Action(context, state.IsPaused ? global::Android.Resource.Drawable.IcMediaPlay : global::Android.Resource.Drawable.IcMediaPause,
                context.GetString(state.IsPaused ? Resource.String.timer_action_resume : Resource.String.timer_action_pause)!,
                TimerCardReceiver.ActionToggle, ToggleRequestCode));
        }
        builder.AddAction(Action(context, global::Android.Resource.Drawable.IcMenuRevert,
            context.GetString(Resource.String.timer_action_reset)!, TimerCardReceiver.ActionReset, ResetRequestCode));

        if (OperatingSystem.IsAndroidVersionAtLeast(36)) PromoteAsLiveUpdate(context, builder, state, secondsLeft);
        return builder.Build()!;
    }

    /// <summary>Android 16: ask for the Live Update treatment (an ongoing, non-colorized notification with a
    /// title and a standard or progress style qualifies; the user can switch it off per app) and show the
    /// rounds as segments, focus in the accent colour and breaks muted, filled up to now. The chip in the
    /// status bar shows the counting chronometer; while paused it shows the frozen remainder.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android36.0")]
    private static void PromoteAsLiveUpdate(Context context, Notification.Builder builder, TimerCardState state, int secondsLeft)
    {
        var extras = new Bundle();
        extras.PutBoolean(RequestPromotedOngoing, true);
        builder.AddExtras(extras);
        if (state.IsPaused) builder.SetShortCriticalText(TimerCardSchedule.Clock(secondsLeft));

        try
        {
            // The card's own colours (values / values-night), not the widget's: light or dark with the system.
            var accent = new Android.Graphics.Color(context.GetColor(Resource.Color.timer_card_focus_segment));
            var muted = new Android.Graphics.Color(context.GetColor(Resource.Color.timer_card_break_segment));
            var style = new Notification.ProgressStyle();
            var position = 0;
            var progress = 0;
            for (var r = 1; r <= state.TotalRounds; r++)
            {
                if (state.FocusSeconds > 0)
                {
                    if (r == state.Round && !state.IsBreak) progress = position + Math.Max(0, state.FocusSeconds - secondsLeft);
                    style.AddProgressSegment(new Notification.ProgressStyle.Segment(state.FocusSeconds).SetColor(accent));
                    position += state.FocusSeconds;
                }
                if (state.BreakSeconds > 0)
                {
                    if (r == state.Round && state.IsBreak) progress = position + Math.Max(0, state.BreakSeconds - secondsLeft);
                    style.AddProgressSegment(new Notification.ProgressStyle.Segment(state.BreakSeconds).SetColor(muted));
                    position += state.BreakSeconds;
                }
            }
            if (position == 0) return;
            style.SetProgress(Math.Clamp(progress, 0, position));
            builder.SetStyle(style);
        }
        catch { /* no progress bar: the promoted standard notification still shows everything */ }
    }

    private static Notification.Builder NewBuilder(Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) return new Notification.Builder(context, ChannelId);
#pragma warning disable CA1422, CS0618 // before Android 8 there are no channels: the builder without one is the only one
        return new Notification.Builder(context);
#pragma warning restore CA1422, CS0618
    }

    private static Notification.Action Action(Context context, int icon, string title, string action, int requestCode)
    {
        var intent = new Intent(context, typeof(TimerCardReceiver));
        intent.SetAction(action);
        var pending = PendingIntent.GetBroadcast(context, requestCode, intent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
#pragma warning disable CA1422, CS0618 // the icon id overload exists on every supported version; the Icon one needs API 23 objects for a framework drawable
        return new Notification.Action.Builder(icon, title, pending).Build()!;
#pragma warning restore CA1422, CS0618
    }

    private static PendingIntent? ContentIntent(Context context)
    {
        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (launchIntent is null) return null;
        launchIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        return PendingIntent.GetActivity(context, ContentRequestCode, launchIntent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
    }

    private static int SmallIcon(Context context)
    {
        var iconId = context.Resources!.GetIdentifier("appicon", "mipmap", context.PackageName);
        return iconId != 0 ? iconId : global::Android.Resource.Drawable.IcDialogInfo;
    }

    private static NotificationManager? Manager(Context context) =>
        (NotificationManager?)context.GetSystemService(Context.NotificationService);

    private static ISharedPreferences Store(Context context) =>
        context.GetSharedPreferences(StoreName, FileCreationMode.Private)!;

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        // Low importance: no sound, no vibration, no heads-up for any update. Creating a channel that exists
        // only updates its name and description, so a language change reaches it.
        var channel = new NotificationChannel(ChannelId, context.GetString(Resource.String.timer_channel_name), NotificationImportance.Low)
        {
            Description = context.GetString(Resource.String.timer_channel_description),
        };
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        channel.SetShowBadge(false);
        Manager(context)?.CreateNotificationChannel(channel);
    }
}

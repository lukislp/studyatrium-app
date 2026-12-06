using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using StudyLife.App.Core;

namespace StudyLife.App;

/// <summary>
/// The Android adapter of the upcoming session port (<see cref="IUpcomingSessionCard"/>), the counterpart of the
/// iOS "next session starts soon" Live Activity (UpcomingSessionActivity.swift): an ongoing notification with
/// the session's title, "Next session" and the start time, the system chronometer counting down to the start
/// (it keeps counting while Android freezes the app, like Text(timerInterval:) on iOS), tap opens the app.
/// It is up from <see cref="UpcomingSessionPlan.LeadMinutes"/> before the start, the lead the iOS side uses, and
/// removes itself at the start (the notification times out then); <see cref="UpcomingSessionPlan"/> ends it when
/// a focus timer runs or the session is cancelled or moved.
///
/// iOS can only start its card while the app is awake. Here an alarm (TimerPhaseAlarm, target Upcoming) shows the
/// card at the lead although the app sleeps or was swiped away, from the session the card stored. After a reboot
/// the alarm is gone until the app is opened and plans again.
///
/// Silent like the Live Activity: its own low-importance channel, no sound, no vibration, no heads-up. The
/// session's title stays hidden on a secure lock screen (Private visibility), like privacySensitive on iOS. Shown
/// only while notifications are allowed (POST_NOTIFICATIONS, channel switched on). Its texts are the widget's
/// ("Next session", Resources/values*/widget_strings.xml).
/// </summary>
public sealed class NotificationUpcomingSessionCard : IUpcomingSessionCard
{
    public static NotificationUpcomingSessionCard Instance { get; } = new();

    internal const string ChannelId = "studylife-upcoming";
    internal const int NotificationId = 4730;
    private const string StoreName = "studylife_upcoming_card";
    private const string TitleKey = "title";
    private const string StartsAtKey = "startsAt";
    /// <summary>The extra of Notification.EXTRA_REQUEST_PROMOTED_ONGOING (Android 16), by its value: the
    /// bindings of this SDK do not have the constant yet. Ignored by older versions.</summary>
    private const string RequestPromotedOngoing = "android.requestPromotedOngoing";

    private readonly object _gate = new();

    private NotificationUpcomingSessionCard() { }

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

    public void Show(UpcomingSession session)
    {
        lock (_gate)
        {
            var context = AppContext;
            Save(context, session);
            // Shown now: no alarm needed for this session any more.
            TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Upcoming);
            Draw(context, session);
        }
    }

    public void Schedule(UpcomingSession session, DateTimeOffset showAt)
    {
        lock (_gate)
        {
            var context = AppContext;
            Save(context, session);
            // A card of an earlier session is gone; the new one appears with the alarm.
            try { NotificationManagerCompat.From(context)!.Cancel(NotificationId); }
            catch { /* nothing shown */ }
            TimerPhaseAlarm.Schedule(context, TimerPhaseAlarm.Target.Upcoming, showAt);
        }
    }

    public void End()
    {
        lock (_gate) EndLocked(AppContext);
    }

    /// <summary>The alarm at the lead: draws the stored session when it is due, also without the app's process
    /// having planned it (the app was swiped away). Not while the focus timer's own card is up - a countdown to
    /// a session you are already studying would only be noise on top of it.</summary>
    internal void OnAlarm(Context context)
    {
        lock (_gate)
        {
            var stored = Load(context);
            if (stored is null)
            {
                EndLocked(context);
                return;
            }
            var now = DateTimeOffset.Now;
            if (stored.StartsAt <= now)
            {
                EndLocked(context);
                return;
            }
            if (NotificationTimerCard.Instance.HasActive || !UpcomingSessionPlan.IsDue(stored, now)) return;
            Draw(context, stored);
        }
    }

    private static void EndLocked(Context context)
    {
        TimerPhaseAlarm.Cancel(context, TimerPhaseAlarm.Target.Upcoming);
        try { Store(context).Edit()!.Clear()!.Apply(); }
        catch { /* nothing stored */ }
        try { NotificationManagerCompat.From(context)!.Cancel(NotificationId); }
        catch { /* nothing shown */ }
    }

    private static void Save(Context context, UpcomingSession session)
    {
        try
        {
            Store(context).Edit()!
                .PutString(TitleKey, session.Title)!
                .PutLong(StartsAtKey, session.StartsAt.ToUnixTimeMilliseconds())!
                .Apply();
        }
        catch { /* the card still shows; only an alarm without the app would miss it */ }
    }

    private static UpcomingSession? Load(Context context)
    {
        try
        {
            var store = Store(context);
            var title = store.GetString(TitleKey, null);
            var startsAt = store.GetLong(StartsAtKey, 0);
            return string.IsNullOrEmpty(title) || startsAt <= 0
                ? null
                : new UpcomingSession(title, DateTimeOffset.FromUnixTimeMilliseconds(startsAt));
        }
        catch
        {
            return null;
        }
    }

    private static void Draw(Context context, UpcomingSession session)
    {
        try
        {
            EnsureChannel(context);
            Manager(context)?.Notify(NotificationId, Build(context, session, DateTimeOffset.Now));
        }
        catch { /* no permission or similar - the session simply starts without the card */ }
    }

    private static Notification Build(Context context, UpcomingSession session, DateTimeOffset now)
    {
        var label = context.GetString(Resource.String.widget_next_session)!;
        var clock = Android.Text.Format.DateFormat.GetTimeFormat(context)!.Format(new Java.Util.Date(session.StartsAt.ToUnixTimeMilliseconds()));

        var builder = NewBuilder(context);
        builder.SetContentTitle(session.Title);
        builder.SetContentText($"{label} · {clock}");
        builder.SetSmallIcon(SmallIcon(context));
        builder.SetOngoing(true);
        builder.SetOnlyAlertOnce(true);
        builder.SetVisibility(NotificationVisibility.Private);
        builder.SetCategory(Notification.CategoryEvent);
        // The chronometer counts down to the start; the start as a time of day stays true however long the
        // notification sits there.
        builder.SetShowWhen(true);
        builder.SetWhen(session.StartsAt.ToUnixTimeMilliseconds());
        builder.SetUsesChronometer(true);
        builder.SetChronometerCountDown(true);
        // Gone at the start: a card that counted below zero would be wrong, and the session itself shows in the app.
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            builder.SetTimeoutAfter(Math.Max(1L, (long)UpcomingSessionPlan.SecondsUntil(session, now) * 1000));
        if (WidgetTexts.LaunchApp(context) is { } contentIntent) builder.SetContentIntent(contentIntent);
        // What TalkBack announces for the card: "Next session", the title and the start.
        builder.SetTicker(WidgetDescription.Compose(label, session.Title, clock));

        if (OperatingSystem.IsAndroidVersionAtLeast(36)) RequestLiveUpdate(builder);
        return builder.Build()!;
    }

    /// <summary>Android 16: ask for the Live Update treatment (an ongoing notification with a title and the
    /// countdown qualifies; the user can switch it off per app). Ignored by older versions.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android36.0")]
    private static void RequestLiveUpdate(Notification.Builder builder)
    {
        var extras = new Bundle();
        extras.PutBoolean(RequestPromotedOngoing, true);
        builder.AddExtras(extras);
    }

    private static Notification.Builder NewBuilder(Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) return new Notification.Builder(context, ChannelId);
#pragma warning disable CA1422, CS0618 // before Android 8 there are no channels: the builder without one is the only one
        return new Notification.Builder(context);
#pragma warning restore CA1422, CS0618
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
        // Low importance: no sound, no vibration, no heads-up, like the Live Activity. Creating a channel that
        // exists only updates its name, so a language change reaches it.
        var channel = new NotificationChannel(ChannelId, context.GetString(Resource.String.widget_next_session), NotificationImportance.Low);
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        channel.SetShowBadge(false);
        Manager(context)?.CreateNotificationChannel(channel);
    }
}

/// <summary>
/// The "next session starts soon" card of this device for the shell: the platform-neutral coordinator
/// (<see cref="UpcomingSessionCoordinator"/>) on top of the notification adapter. HomeWidgetSnapshot hands it the
/// next planned session after every snapshot write; the iOS Live Activity keeps its own bridge call there.
/// </summary>
internal static class AndroidUpcomingSession
{
    private static readonly UpcomingSessionCoordinator Coordinator = new(NotificationUpcomingSessionCard.Instance);

    internal static void Apply(UpcomingSession? next, bool timerActive, DateTimeOffset now) =>
        Coordinator.Apply(next, timerActive, now);

    internal static void End() => Coordinator.End();
}

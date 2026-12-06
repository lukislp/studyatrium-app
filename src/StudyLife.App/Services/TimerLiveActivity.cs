using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using StudyLife.App.Core;
using StudyLife.Client.Services;

namespace StudyLife.App.Services;

/// <summary>
/// Facade over the Swift Live Activity bridge (native/ios-liveactivity): shows the running
/// focus timer as a lock screen card/Dynamic Island. The P/Invokes only exist if the static
/// library was present at build time (LIVE_ACTIVITY define, see csproj) - Windows/Android
/// builds and Mac builds without a prior native/ios-liveactivity/build.sh are automatically
/// no-ops. Local Live Activities need no entitlement (works on the free tier);
/// only NSSupportsLiveActivities in the Info.plist.
/// </summary>
public static class TimerLiveActivity
{
    public static bool IsSupported
    {
        get
        {
#if LIVE_ACTIVITY && IOS
            try { return slla_is_supported() != 0; }
            catch { return false; }
#else
            return false;
#endif
        }
    }

    public static void Update(string title, DateTimeOffset endsAt, bool isBreak, bool isPaused, int secondsLeft, int phaseTotalSeconds, int round, int totalRounds)
    {
#if LIVE_ACTIVITY && IOS
        try { slla_update(title, endsAt.ToUnixTimeMilliseconds() / 1000.0, isBreak ? 1 : 0, isPaused ? 1 : 0, secondsLeft, phaseTotalSeconds, round, totalRounds); }
        catch { /* bridge unavailable - timer keeps running without the lock screen card */ }
#endif
    }

    public static void End()
    {
#if LIVE_ACTIVITY && IOS
        try { slla_end(); }
        catch { /* see Update */ }
#endif
    }

    /// <summary>Removes the focus timer's lock screen card of this device, whatever the platform (the
    /// card of <see cref="TimerLiveCards.ForThisDevice"/>): the iOS Live Activity (every activity of the
    /// type, also one that survived an app restart) or Android's ongoing timer notification. Part of the
    /// local wipe on sign-out (NativeLocalCopies); the server-side push token goes separately
    /// (BeforeSignOutHandler, and the server drops it with the session).</summary>
    public static void EndOnThisDevice() => TimerLiveCards.ForThisDevice.End();

    /// <summary>Fires when the pause/resume button on the Live Activity card was pressed
    /// (StudyLifeTimerToggleIntent runs in the app process and calls back here through the
    /// registered C callback). Arrives from a non-UI thread.</summary>
    // CS0067: the only raise site is OnNativeToggle, which only exists in
    // LIVE_ACTIVITY && IOS builds - the subscription in TimerLiveActivityCoordinator below
    // stays unconditional on purpose (harmless no-op elsewhere), so the compiler correctly
    // sees "never raised" on every other build target.
#pragma warning disable CS0067
    public static event Action? ToggleRequested;
#pragma warning restore CS0067

    /// <summary>Registers the native callback - once, at coordinator startup.</summary>
    public static void RegisterToggleHandler()
    {
#if LIVE_ACTIVITY && IOS
        unsafe
        {
            try { slla_set_toggle_handler(&OnNativeToggle); }
            catch { /* bridge unavailable - button stays inert */ }
        }
#endif
    }

#if LIVE_ACTIVITY && IOS
    [UnmanagedCallersOnly]
    private static void OnNativeToggle() => ToggleRequested?.Invoke();
#endif

    /// <summary>Fires when the Reset button on the Live Activity card was pressed
    /// (StudyLifeTimerResetIntent, same route as <see cref="ToggleRequested"/>). Arrives from a non-UI thread.</summary>
    // CS0067: see ToggleRequested above - only raised in LIVE_ACTIVITY && IOS builds.
#pragma warning disable CS0067
    public static event Action? ResetRequested;
#pragma warning restore CS0067

    /// <summary>Registers the native callback - once, at coordinator startup.</summary>
    public static void RegisterResetHandler()
    {
#if LIVE_ACTIVITY && IOS
        unsafe
        {
            try { slla_set_reset_handler(&OnNativeReset); }
            catch { /* bridge unavailable - button stays inert */ }
        }
#endif
    }

#if LIVE_ACTIVITY && IOS
    [UnmanagedCallersOnly]
    private static void OnNativeReset() => ResetRequested?.Invoke();
#endif

    /// <summary>Fires when ActivityKit has issued a new push token for the running Live
    /// Activity (step D). Arrives from a non-UI thread.</summary>
    // CS0067: see ToggleRequested above - only raised in LIVE_ACTIVITY && IOS builds.
#pragma warning disable CS0067
    public static event Action<string>? PushTokenReceived;
#pragma warning restore CS0067

    /// <summary>Registers the native callback - once, at coordinator startup; only makes
    /// sense with the push entitlement (paid profile) - free signing never gets a token.</summary>
    public static void RegisterPushTokenHandler()
    {
#if LIVE_ACTIVITY && IOS
        unsafe
        {
            try { slla_set_push_token_handler(&OnNativePushToken); }
            catch { /* bridge unavailable - no Live Activity push, local card keeps running */ }
        }
#endif
    }

#if LIVE_ACTIVITY && IOS
    [UnmanagedCallersOnly]
    private static unsafe void OnNativePushToken(byte* token)
    {
        var value = Marshal.PtrToStringUTF8((IntPtr)token);
        if (value is { Length: > 0 }) PushTokenReceived?.Invoke(value);
    }
#endif

    /// <summary>Self-check: is an activity actually active after an update?</summary>
    public static bool HasActive
    {
        get
        {
#if LIVE_ACTIVITY && IOS
            try { return slla_has_active() != 0; }
            catch { return false; }
#else
            return false;
#endif
        }
    }

    /// <summary>Reload home screen widget timelines after HomeWidgetSnapshot has written
    /// the app group snapshot (WidgetCenter lives in the same Swift lib).</summary>
    public static void ReloadHomeWidgets()
    {
#if LIVE_ACTIVITY && IOS
        try { slla_reload_widgets(); }
        catch { /* bridge unavailable - widget updates itself on the next timeline refresh */ }
#endif
    }

    /// <summary>Self-check: last error from Activity.request ("" = none).</summary>
    public static string LastError
    {
        get
        {
#if LIVE_ACTIVITY && IOS
            try { return Marshal.PtrToStringUTF8(slla_last_error()) ?? ""; }
            catch { return ""; }
#else
            return "";
#endif
        }
    }

#if LIVE_ACTIVITY && IOS
    [DllImport("__Internal")]
    private static extern int slla_is_supported();

    [DllImport("__Internal")]
    private static extern void slla_update(string title, double endsAtEpoch, int isBreak, int isPaused, int secondsLeft, int phaseTotalSeconds, int round, int totalRounds);

    [DllImport("__Internal")]
    private static extern void slla_end();

    [DllImport("__Internal")]
    private static extern int slla_has_active();

    [DllImport("__Internal")]
    private static extern IntPtr slla_last_error();

    [DllImport("__Internal")]
    private static extern unsafe void slla_set_toggle_handler(delegate* unmanaged<void> handler);

    [DllImport("__Internal")]
    private static extern unsafe void slla_set_reset_handler(delegate* unmanaged<void> handler);

    [DllImport("__Internal")]
    private static extern void slla_reload_widgets();

    [DllImport("__Internal")]
    private static extern unsafe void slla_set_push_token_handler(delegate* unmanaged<byte*, void> handler);
#endif
}

/// <summary>
/// The iOS adapter of the timer card port: the Live Activity through the Swift bridge
/// (<see cref="TimerLiveActivity"/>). On every build without the bridge (Windows, Mac Catalyst,
/// a Mac build without native/ios-liveactivity/build.sh) <see cref="IsSupported"/> is false and
/// everything is a no-op.
/// </summary>
public sealed class LiveActivityTimerCard : ITimerLiveCard
{
    public static LiveActivityTimerCard Instance { get; } = new();

    private LiveActivityTimerCard()
    {
        TimerLiveActivity.RegisterToggleHandler();
        TimerLiveActivity.RegisterResetHandler();
    }

    public bool IsSupported => TimerLiveActivity.IsSupported;

    public void Show(TimerCardState state) =>
        TimerLiveActivity.Update(state.Title, state.EndsAt, state.IsBreak, state.IsPaused, state.SecondsLeft,
            state.PhaseTotalSeconds, state.Round, state.TotalRounds);

    public void End() => TimerLiveActivity.End();

    public bool HasActive => TimerLiveActivity.HasActive;

    public string LastError => TimerLiveActivity.LastError;

    public event Action? ToggleRequested
    {
        add => TimerLiveActivity.ToggleRequested += value;
        remove => TimerLiveActivity.ToggleRequested -= value;
    }

    public event Action? ResetRequested
    {
        add => TimerLiveActivity.ResetRequested += value;
        remove => TimerLiveActivity.ResetRequested -= value;
    }
}

/// <summary>The composition root of the timer card: the one place that picks this platform's adapter
/// of <see cref="ITimerLiveCard"/> (Android: the ongoing notification, everywhere else: the Live
/// Activity adapter, a no-op where there is no bridge).</summary>
public static class TimerLiveCards
{
    /// <summary>The "Alarms and reminders" permission of this device: only Android has one; null elsewhere
    /// (iOS keeps its path unchanged).</summary>
#if ANDROID
    public static IExactAlarmPermission? ExactAlarmsForThisDevice => StudyLife.App.ExactAlarmPermission.Instance;
#else
    public static IExactAlarmPermission? ExactAlarmsForThisDevice => null;
#endif

#if ANDROID
    public static ITimerLiveCard ForThisDevice => StudyLife.App.NotificationTimerCard.Instance;
#else
    public static ITimerLiveCard ForThisDevice => LiveActivityTimerCard.Instance;
#endif
}

/// <summary>
/// Translates TimerService events into calls of the timer card port (<see cref="ITimerLiveCard"/>:
/// the iOS Live Activity or the Android ongoing notification). OnTick fires every second -
/// but an update only happens on state changes (phase/round/pause) or when the computed
/// phase end drifts (>3s), since the countdown on the lock screen counts on its own.
/// "Idle" (reset/LoadMode base state: not running, round 1, full focus time)
/// ends the card.
/// </summary>
public sealed class TimerLiveActivityCoordinator : IDisposable
{
    private readonly TimerService _timer;
    private readonly ITimerLiveCard _card;
    private readonly IExactAlarmPermission? _exactAlarms;
    private readonly HttpClient? _http;
    private readonly Func<bool> _isSignedIn;
    private LiveActivityShown? _shown;
    private bool _selfCheckDone;
    private int _tokenRegistered;

    /// <param name="card">The card of this device; null = <see cref="TimerLiveCards.ForThisDevice"/>.</param>
    /// <param name="isSignedIn">Whether a session is signed in. Signed out, the card stays off even if
    /// the local timer keeps ticking (LiveActivityPlan); the sign-out wipe itself ends a shown card
    /// right away (NativeLocalCopies). Null = always signed in.</param>
    public TimerLiveActivityCoordinator(TimerService timer, HttpClient? http = null, Func<bool>? isSignedIn = null, ITimerLiveCard? card = null, IExactAlarmPermission? exactAlarms = null)
    {
        _timer = timer;
        _card = card ?? TimerLiveCards.ForThisDevice;
        _exactAlarms = exactAlarms ?? (card is null ? TimerLiveCards.ExactAlarmsForThisDevice : null);
        _http = http;
        _isSignedIn = isSignedIn ?? (() => true);
        _timer.OnTick += HandleTick;
        _timer.OnSessionComplete += HandleComplete;
        // LoadMode (mode switch, also the automatic one when the focus page opens) stops a running
        // timer WITHOUT firing OnTick - without this the card of the stopped timer stays forever.
        _timer.OnModeChanged += HandleModeChanged;
        _card.ToggleRequested += HandleToggleRequested;
        _card.ResetRequested += HandleResetRequested;

        // The Live Activity push token is an iOS matter of the paid profile (free signing never gets
        // a token from ActivityKit, other platforms have no Live Activity): without the entitlement
        // the handler would stay inert anyway.
        if (AppleSigningInfo.HasPushEntitlement)
        {
            TimerLiveActivity.RegisterPushTokenHandler();
            TimerLiveActivity.PushTokenReceived += HandlePushTokenReceived;
        }
    }

    public void Dispose()
    {
        _timer.OnTick -= HandleTick;
        _timer.OnSessionComplete -= HandleComplete;
        _timer.OnModeChanged -= HandleModeChanged;
        _card.ToggleRequested -= HandleToggleRequested;
        _card.ResetRequested -= HandleResetRequested;
        TimerLiveActivity.PushTokenReceived -= HandlePushTokenReceived;
    }

    /// <summary>Registers the ActivityKit push token with the server (PUT api/timerstate/
    /// liveactivity-token) - best-effort like NativePush.RegisterAsync: no network/server
    /// offline must not disturb the app, the local card update keeps running independently.</summary>
    private void HandlePushTokenReceived(string token)
    {
        if (_http == null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await _http.PutAsJsonAsync(LiveActivityToken.Path, new { Token = token });
                Volatile.Write(ref _tokenRegistered, 1);
            }
            catch { /* offline - next token refresh or app restart tries again */ }
        });
    }

    /// <summary>Deletes the registered token on the server (DELETE api/timerstate/liveactivity-token) once
    /// the activity is over, so the server does not keep a token for a finished card. Best effort and
    /// silent towards the user: failures are only logged, an older server without the endpoint (404/405)
    /// is not even logged. Only runs if a token was registered in this process (idle ticks call it too;
    /// never on Android, which registers no token).</summary>
    private void DeleteRegisteredToken()
    {
        if (_http == null || Interlocked.Exchange(ref _tokenRegistered, 0) == 0) return;
        DeleteTokenOnServer();
    }

    private void DeleteTokenOnServer()
    {
        if (_http == null) return;
        _ = Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(BeforeSignOutHandler.Timeout);
            var outcome = await LiveActivityToken.DeleteAsync(_http, timeout.Token);
            if (outcome == LiveActivityTokenDeletion.Failed)
                System.Diagnostics.Debug.WriteLine("LiveActivity: deleting the push token on the server failed (ignored)");
        });
    }

    /// <summary>Pause/resume from the card's button: same semantics as the buttons on
    /// the focus page. TimerService is thread-safe; the events then update the card
    /// and UI via the normal OnTick/OnPaused flow.</summary>
    private void HandleToggleRequested()
    {
        if (_timer.IsRunning) _timer.Pause();
        else if (_timer.CurrentMode != null && _timer.SecondsLeft > 0) _timer.Start();
    }

    /// <summary>Reset from the card's button: the same <see cref="TimerService.Reset"/> as the Reset
    /// button on the focus page (idle tick ends the card and deletes the token, and a running timer
    /// pushes its idle state for THIS device's session to the server). No timer loaded in this process
    /// (iOS launched the app only for the intent): there is nothing to reset, so the card is ended
    /// directly and a server-side token dropped, so no push brings it back.</summary>
    private void HandleResetRequested()
    {
        if (_timer.CurrentMode != null)
        {
            _timer.Reset();
            return;
        }
        _shown = null;
        if (!_card.IsSupported) return;
        _card.End();
        if (Interlocked.Exchange(ref _tokenRegistered, 0) != 0 || AppleSigningInfo.HasPushEntitlement)
            DeleteTokenOnServer();
    }

    private void HandleTick(int secondsLeft, bool isBreak, int round, bool isRunning)
    {
        var mode = _timer.CurrentMode;
        if (mode == null) return;

        var signedIn = _isSignedIn();
        var step = LiveActivityPlan.OnTick(isRunning, isBreak, round, secondsLeft, mode.FocusMinutes, _shown, DateTimeOffset.Now, signedIn);
        if (step.Action == LiveActivityAction.None)
        {
            _shown = step.Shown;
            return;
        }
        // Not supported (no Live Activities on this device or switched off, notifications not allowed on
        // Android, or a build without the Swift bridge) is a normal state, not an error: the timer simply
        // runs without a lock screen card, and nothing is shown or reported. Asked only when something
        // changes, not on every tick.
        if (!_card.IsSupported)
        {
            _shown = null;
            return;
        }
        var starting = _shown is null;
        _shown = step.Shown;
        if (step.Action == LiveActivityAction.End)
        {
            if (signedIn) EndCard();
            else EndCardAfterSignOut();
            return;
        }

        _card.Show(new TimerCardState(mode.Name, step.EndsAt, isBreak, step.IsPaused, secondsLeft, round, mode.Rounds,
            mode.FocusMinutes * 60, mode.BreakMinutes * 60));
        if (step.IsPaused) return;

        // The first card of a timer: ask once for the exact alarm permission (Android only, see ExactAlarmPromptRule).
        if (starting) ExactAlarmPromptFlow.OnTimerStarting(_exactAlarms);

        // One-time self-check per app run - only reports REAL failures (the card fails to come
        // up although the platform said it is supported); the success case stays silent.
        if (!_selfCheckDone)
        {
            _selfCheckDone = true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                if (_card.HasActive) return;
                var error = _card.LastError;
                DeveloperDiagnostics.Error("LiveActivity", "live_activity_failed",
                    error.Length > 0
                        ? $"request error: {error}"
                        : "Live Activity did not come up (no error reported)");
            });
        }
    }

    private void HandleComplete() => EndCard();

    private void HandleModeChanged(StudyLife.Client.Models.TimerMode _) => EndCard();

    /// <summary>Ends the card (reset/idle, complete, mode switch, stop). Always called, even when
    /// nothing was shown from this process: a card that survived an app restart is cleaned up too
    /// (the Swift side ends every activity of the type, Android cancels its notification and alarm).
    /// Deletes the server-side push token.</summary>
    public void EndCard()
    {
        _shown = null;
        _card.End();
        DeleteRegisteredToken();
    }

    /// <summary>Ends a card the local timer would still show after a sign-out, WITHOUT the token
    /// deletion: the session is gone (the request could only fail), and the server already dropped
    /// the token - before the sign-out (BeforeSignOutHandler) or with the revoked session.</summary>
    private void EndCardAfterSignOut()
    {
        _shown = null;
        Volatile.Write(ref _tokenRegistered, 0);
        _card.End();
    }
}

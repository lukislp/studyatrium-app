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

    /// <summary>Removes the focus timer's lock screen card of this device, whatever the platform: the
    /// iOS Live Activity (every activity of the type, also one that survived an app restart) or
    /// Android's ongoing timer notification. Part of the local wipe on sign-out (NativeLocalCopies);
    /// the server-side push token goes separately (BeforeSignOutHandler, and the server drops it with
    /// the session).</summary>
    public static void EndOnThisDevice()
    {
#if ANDROID
        AndroidTimerNotification.End();
#else
        End();
#endif
    }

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

    /// <summary>Fires on "Open Focus" from Siri/Shortcuts (StudyLifeOpenFocusIntent runs
    /// after the app is opened, in the app process). Arrives from a non-UI thread.</summary>
    // CS0067: see ToggleRequested above - only raised in LIVE_ACTIVITY && IOS builds.
#pragma warning disable CS0067
    public static event Action? OpenFocusRequested;
#pragma warning restore CS0067

    /// <summary>Registers the native callback — once, at app startup (AppRoot).</summary>
    public static void RegisterOpenFocusHandler()
    {
#if LIVE_ACTIVITY && IOS
        unsafe
        {
            try { slla_set_open_focus_handler(&OnNativeOpenFocus); }
            catch { /* bridge unavailable - Siri shortcut then just opens the app */ }
        }
#endif
    }

#if LIVE_ACTIVITY && IOS
    [UnmanagedCallersOnly]
    private static void OnNativeOpenFocus() => OpenFocusRequested?.Invoke();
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
    private static extern unsafe void slla_set_open_focus_handler(delegate* unmanaged<void> handler);

    [DllImport("__Internal")]
    private static extern unsafe void slla_set_push_token_handler(delegate* unmanaged<byte*, void> handler);
#endif
}

/// <summary>
/// Translates TimerService events into Live Activity calls. OnTick fires every second -
/// but an update only happens on state changes (phase/round/pause) or when the computed
/// phase end drifts (>3s), since the countdown on the lock screen counts on its own.
/// "Idle" (reset/LoadMode base state: not running, round 1, full focus time)
/// ends the card.
/// </summary>
public sealed class TimerLiveActivityCoordinator : IDisposable
{
    private readonly TimerService _timer;
    private readonly HttpClient? _http;
    private readonly Func<bool> _isSignedIn;
    private LiveActivityShown? _shown;
    private bool _selfCheckDone;
    private int _tokenRegistered;

    /// <param name="isSignedIn">Whether a session is signed in. Signed out, the card stays off even if
    /// the local timer keeps ticking (LiveActivityPlan); the sign-out wipe itself ends a shown card
    /// right away (NativeLocalCopies). Null = always signed in.</param>
    public TimerLiveActivityCoordinator(TimerService timer, HttpClient? http = null, Func<bool>? isSignedIn = null)
    {
        _timer = timer;
        _http = http;
        _isSignedIn = isSignedIn ?? (() => true);
        _timer.OnTick += HandleTick;
        _timer.OnSessionComplete += HandleComplete;
        // LoadMode (mode switch, also the automatic one when the focus page opens) stops a running
        // timer WITHOUT firing OnTick - without this the card of the stopped timer stays forever.
        _timer.OnModeChanged += HandleModeChanged;
        TimerLiveActivity.RegisterToggleHandler();
        TimerLiveActivity.ToggleRequested += HandleToggleRequested;
        TimerLiveActivity.RegisterResetHandler();
        TimerLiveActivity.ResetRequested += HandleResetRequested;

        // Only makes sense with the push entitlement (paid profile) - free signing never gets
        // a token from ActivityKit, so the handler would stay inert anyway.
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
        TimerLiveActivity.ToggleRequested -= HandleToggleRequested;
        TimerLiveActivity.ResetRequested -= HandleResetRequested;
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
    /// is not even logged. Only runs if a token was registered in this process (idle ticks call it too).</summary>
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

    /// <summary>Pause/resume from the Live Activity button: same semantics as the buttons on
    /// the focus page. TimerService is thread-safe; the events then update the card
    /// and UI via the normal OnTick/OnPaused flow.</summary>
    private void HandleToggleRequested()
    {
        if (_timer.IsRunning) _timer.Pause();
        else if (_timer.CurrentMode != null && _timer.SecondsLeft > 0) _timer.Start();
    }

    /// <summary>Reset from the Live Activity button: the same <see cref="TimerService.Reset"/> as the Reset
    /// button on the focus page (idle tick ends the card and deletes the token, and a running timer
    /// pushes its idle state for THIS device's session to the server). No timer loaded in this process
    /// (app was swiped away, iOS launched it only for the intent): there is nothing to reset, so the
    /// card is ended directly and the server-side token dropped, so no push brings it back.</summary>
    private void HandleResetRequested()
    {
        if (_timer.CurrentMode != null)
        {
            _timer.Reset();
            return;
        }
        _shown = null;
        if (!TimerLiveActivity.IsSupported) return;
        TimerLiveActivity.End();
        Volatile.Write(ref _tokenRegistered, 0);
        DeleteTokenOnServer();
    }

    private void HandleTick(int secondsLeft, bool isBreak, int round, bool isRunning)
    {
#if ANDROID
        HandleTickAndroid(secondsLeft, isBreak, round, isRunning);
#else
        // Not supported (Mac Catalyst, iPad, iOS 15, Live Activities switched off in Settings,
        // or a build without the Swift bridge) is a normal state, not an error: the timer simply
        // runs without a lock screen card, and nothing is shown or reported.
        if (!TimerLiveActivity.IsSupported) return;
        var mode = _timer.CurrentMode;
        if (mode == null) return;

        var signedIn = _isSignedIn();
        var step = LiveActivityPlan.OnTick(isRunning, isBreak, round, secondsLeft, mode.FocusMinutes, _shown, DateTimeOffset.Now, signedIn);
        _shown = step.Shown;
        switch (step.Action)
        {
            case LiveActivityAction.End:
                if (signedIn) EndCard();
                else EndCardAfterSignOut();
                return;
            case LiveActivityAction.None:
                return;
        }

        TimerLiveActivity.Update(mode.Name, step.EndsAt, isBreak, step.IsPaused, secondsLeft, PhaseTotalSeconds(mode, isBreak), round, mode.Rounds);
        if (step.IsPaused) return;

        // One-time self-check per app run - only reports REAL failures (activity fails to come
        // up although the platform said it is supported); the success case stays silent.
        if (!_selfCheckDone)
        {
            _selfCheckDone = true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                if (TimerLiveActivity.HasActive) return;
                var error = TimerLiveActivity.LastError;
                DeveloperDiagnostics.Error("LiveActivity", "live_activity_failed",
                    error.Length > 0
                        ? $"request error: {error}"
                        : "Live Activity did not come up (no error reported)");
            });
        }
#endif
    }

    private static int PhaseTotalSeconds(StudyLife.Client.Models.TimerMode mode, bool isBreak)
        => (isBreak ? mode.BreakMinutes : mode.FocusMinutes) * 60;

    private void HandleComplete() => EndCard();

    private void HandleModeChanged(StudyLife.Client.Models.TimerMode _) => EndCard();

    /// <summary>Ends the card (reset/idle, complete, mode switch, stop). Always called, even when
    /// nothing was shown from this process: a card that survived an app restart is cleaned up too
    /// (the Swift side ends every activity of the type). Deletes the server-side push token.</summary>
    public void EndCard()
    {
        _shown = null;
#if ANDROID
        AndroidTimerNotification.End();
#else
        if (!TimerLiveActivity.IsSupported) return;
        TimerLiveActivity.End();
        DeleteRegisteredToken();
#endif
    }

    /// <summary>Ends a card the local timer would still show after a sign-out, WITHOUT the token
    /// deletion: the session is gone (the request could only fail), and the server already dropped
    /// the token - before the sign-out (BeforeSignOutHandler) or with the revoked session.</summary>
    private void EndCardAfterSignOut()
    {
        _shown = null;
        Volatile.Write(ref _tokenRegistered, 0);
        TimerLiveActivity.EndOnThisDevice();
    }

#if ANDROID
    /// <summary>Same state logic as the iOS branch, target is the chronometer notification.</summary>
    private void HandleTickAndroid(int secondsLeft, bool isBreak, int round, bool isRunning)
    {
        var mode = _timer.CurrentMode;
        if (mode == null) return;

        var step = LiveActivityPlan.OnTick(isRunning, isBreak, round, secondsLeft, mode.FocusMinutes, _shown, DateTimeOffset.Now, _isSignedIn());
        _shown = step.Shown;
        switch (step.Action)
        {
            case LiveActivityAction.End:
                AndroidTimerNotification.End();
                return;
            case LiveActivityAction.None:
                return;
        }

        AndroidTimerNotification.Update(mode.Name, step.EndsAt, isBreak, step.IsPaused, secondsLeft, round, mode.Rounds);
    }
#endif
}

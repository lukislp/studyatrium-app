using System.Net.Http.Json;
using StudyLife.App.Core.Relay;
using StudyLife.Client.Services;

namespace StudyLife.App.Services;

/// <summary>
/// Push registration for the app (counterpart to INativePush in the client). iOS and Mac pushes reach the device
/// through the push relay only: this class fetches the device token from the OS (AppDelegate delivers it
/// via ApnsTokenStore) and starts <see cref="RelayEnrollment"/>, which registers with the relay behind the
/// server's signal and hands the result to the server. The token itself is not sent to the server any more
/// (no <c>api/push/subscribe-apns</c>). Only active if the app is signed with the aps-environment
/// entitlement (paid developer profile, AppleSigningInfo.HasPushEntitlement) - with free signing,
/// IsAvailable stays false and NotificationService behaves like on the web (subscribePush returns null
/// there, see js/native-interop.js).
/// </summary>
public sealed class NativePush : INativePush
{
    private readonly HttpClient _http;
    private readonly ServerUrlStore _urls;
    private readonly IServiceProvider _services;

    public NativePush(HttpClient http, ServerUrlStore urls, IServiceProvider services)
    {
        _http = http;
        _urls = urls;
        _services = services;
    }

    /// <summary>The direct subscription older app versions created. Nothing creates one any more; it is only
    /// deleted, so an install that still has a row on its server leaves nothing behind.</summary>
    private const string LegacyUnsubscribePath = "api/push/unsubscribe-apns";

    public bool IsAvailable => _urls.IsConfigured && CanUsePush;

    private static bool CanUsePush =>
        (DeviceInfo.Platform == DevicePlatform.iOS || DeviceInfo.Platform == DevicePlatform.MacCatalyst) && AppleSigningInfo.HasPushEntitlement;

    /// <summary>Cleanup of a legacy direct subscription, sent right before a plain sign-out
    /// (BeforeSignOutHandler, wired in MauiProgram): the client's logged-out hook runs only after the server
    /// ended the session, too late for an authenticated request. Built from the token this process already
    /// holds, never by asking APNs for one, so signing out is not held up; without a token there is nothing
    /// to remove. An unknown row is a no-op on the server.</summary>
    public static Task<HttpRequestMessage?> CreateSignOutUnregistration(Uri baseUri)
    {
        if (!CanUsePush || ApnsTokenStore.CachedToken is not { } token)
            return Task.FromResult<HttpRequestMessage?>(null);
        return Task.FromResult<HttpRequestMessage?>(new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, LegacyUnsubscribePath))
        {
            Content = JsonContent.Create(UnsubscribeBody(token)),
        });
    }

    private static object UnsubscribeBody(string token) => new
    {
        Token = token,
#if IOS || MACCATALYST
        DeviceName = DeviceLabel.Current,
#else
        DeviceName = DeviceInfo.Current.Name,
#endif
    };

    /// <summary>Fetches the device token from the OS and starts the relay registration. True when the device
    /// has a token (the registration then runs in the background); false without permission, network or
    /// token. Nothing is sent to the server here: the server learns of this device through the relay
    /// hand-over only.</summary>
    public async Task<bool> RegisterAsync()
    {
        var token = await ApnsTokenStore.GetTokenAsync();
        if (token == null) return false;

        StartRelayRegistration();
        return true;
    }

    /// <summary>
    /// The push relay registration behind the server's signal (<see cref="RelayEnrollment"/> in the Core
    /// decides whether, for what and what each outcome means). Started off the caller's path and not
    /// awaited, so neither the shared client's start-up nor its result waits for it; bounded by
    /// <see cref="RelayEnrollment.TimeLimit"/>, it never throws and shows nothing. Registered on iOS and the Mac
    /// (<c>RelayRegistrationServices</c>): on every other platform <c>GetService</c> returns null and nothing
    /// happens.
    /// </summary>
    private void StartRelayRegistration()
    {
        if (!CanUsePush || _services.GetService(typeof(RelayEnrollment)) is not RelayEnrollment enrollment)
            return;
        _ = Task.Run(() => enrollment.RunAsync());
    }

    /// <summary>Removes a legacy direct subscription of this device from the server
    /// (api/push/unsubscribe-apns), used when the user leaves the server. Best effort: no token, no push
    /// entitlement or a failing request all report false, and the caller carries on. The relay registration
    /// is deleted by <see cref="RelayLeaving"/> (the sign-out chain and the local wipe).</summary>
    public async Task<bool> UnregisterAsync()
    {
        if (!IsAvailable) return false;
        var token = await ApnsTokenStore.GetTokenAsync();
        if (token == null) return false;
        try
        {
            var response = await _http.PostAsJsonAsync(LegacyUnsubscribePath, UnsubscribeBody(token));
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    /// <summary>No direct subscription is created any more, so there is no server row this device could be
    /// marked by: the documented "no token" answer (null), which makes the device list mark no device. This
    /// does not ask the OS for a token.</summary>
    public Task<string?> GetEndpointHashAsync() => Task.FromResult<string?>(null);

    /// <summary>
    /// Where this device stands with the relay, for the "Connected services" card. Read-only: it reads what
    /// the last run of this process and the stored hand-over marker say, and never starts a registration.
    /// The rules are <see cref="RelayDeviceStatusRules"/> in the Core.
    /// </summary>
    public Task<NativeRelayStatus> GetRelayStatusAsync()
    {
        var runs = _services.GetService(typeof(RelayRuns)) as RelayRuns;
        var markers = _services.GetService(typeof(IRelayHandOverMarkerStore)) as IRelayHandOverMarkerStore;

        string? marker = null;
        DateTimeOffset? confirmedAt = null;
        try
        {
            marker = markers?.Load();
            confirmedAt = markers?.LoadConfirmedAt();
        }
        catch (Exception)
        {
            // Preferences that cannot be read: report from the last run alone.
        }

        var status = RelayDeviceStatusRules.Of(CanUsePush, runs?.LastResult, marker, confirmedAt, runs?.LastFailure);
        return Task.FromResult(new NativeRelayStatus(ToNative(status.State), status.Since, status.Detail));
    }

    private static NativeRelayState ToNative(RelayDeviceState state) => state switch
    {
        RelayDeviceState.NotOffered => NativeRelayState.NotOffered,
        RelayDeviceState.DeviceNotSupported => NativeRelayState.DeviceNotSupported,
        RelayDeviceState.Registered => NativeRelayState.Registered,
        RelayDeviceState.Failed => NativeRelayState.Failed,
        _ => NativeRelayState.Pending,
    };
}

/// <summary>
/// Handoff point between AppDelegate (delivers the APNs token via a delegate callback) and
/// NativePush (needs it as an awaitable result). RegisterForRemoteNotifications is triggered
/// lazily on the first GetTokenAsync call; the token stays cached for the process lifetime
/// (Apple delivers it stably per launch).
/// </summary>
public static class ApnsTokenStore
{
    private static readonly object Lock = new();
    private static TaskCompletionSource<string?>? _pending;
    private static string? _token;

    /// <summary>The token delivered in this process, without registering for one.</summary>
    public static string? CachedToken
    {
        get { lock (Lock) return _token; }
    }

    public static Task<string?> GetTokenAsync()
    {
#if IOS || MACCATALYST
        TaskCompletionSource<string?> pending;
        lock (Lock)
        {
            if (_token != null) return Task.FromResult<string?>(_token);
            if (_pending != null) return _pending.Task;
            pending = _pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        MainThread.BeginInvokeOnMainThread(() =>
            UIKit.UIApplication.SharedApplication.RegisterForRemoteNotifications());

        // 30s timeout: without network/Apple reachability neither a success nor a failure
        // callback ever arrives. IMPORTANT: the lambda below must use "pending" (captured
        // locally), NOT the static field "_pending" - SetToken/SetFailed set "_pending = null"
        // as soon as the APNs response arrives, and that can happen exactly between the
        // WhenAny completion and the ContinueWith execution. With the static field this crashed
        // live with a NullReferenceException (_pending.Task on an already-null field) -
        // unhandled all the way into the Blazor renderer, because GetTokenAsync runs from
        // MainLayout.OnInitializedAsync via NotificationService.InitializeAsync on EVERY
        // authenticated cold start.
        return Task.WhenAny(pending.Task, Task.Delay(TimeSpan.FromSeconds(30)))
            .ContinueWith(t => t.Result == pending.Task ? pending.Task.Result : null);
#else
        return Task.FromResult<string?>(null);
#endif
    }

    /// <summary>Called by AppDelegate on successful registration (token as hex).</summary>
    public static void SetToken(string tokenHex)
    {
        lock (Lock)
        {
            _token = tokenHex;
            _pending?.TrySetResult(tokenHex);
            _pending = null;
        }
    }

    /// <summary>Called by AppDelegate on failed registration.</summary>
    public static void SetFailed()
    {
        lock (Lock)
        {
            _pending?.TrySetResult(null);
            _pending = null;
        }
    }
}

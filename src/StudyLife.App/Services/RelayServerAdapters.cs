#if IOS || MACCATALYST
using System.Net.Http.Json;
using StudyLife.App.Core.Relay;
using StudyLife.Client.Services;
using StudyLife.Shared;

namespace StudyLife.App.Services;

/// <summary>
/// <see cref="IRelayOfferSource"/>: the <c>pushRelay</c> block of <c>GET api/system/capabilities</c> on the
/// user's server, through the session client, read fresh (the shared client keeps no copy the app could
/// use). Copied as it is; every check is <see cref="RelayOfferRules"/> in the Core. An older server has no
/// block; a failed request is "no block" too.
/// </summary>
public sealed class ServerRelayOffers(HttpClient http) : IRelayOfferSource
{
    public async Task<RelayOffer?> GetAsync(CancellationToken cancellationToken)
    {
        var capabilities = await http.GetFromJsonAsync<SystemCapabilitiesResponseDto>(
            $"api/system/capabilities?nocache={DateTime.UtcNow.Ticks}", StudyLifeJson.Options, cancellationToken);
        return capabilities?.PushRelay is { } block
            ? new RelayOffer(block.Enabled, block.AppId, block.Contract, block.ServerId, block.Types)
            : null;
    }
}

/// <summary>
/// <see cref="IServerRelayRegistration"/>: <c>PUT api/push/relay-registration</c> on the user's server through
/// the session client (the registration belongs to this device's sign-in session). The body's values come
/// from <see cref="RelayRegistrationBody"/> in the Core; the device name is the device's own
/// (<see cref="DeviceLabel"/>), left out when it is longer than the server takes.
/// </summary>
public sealed class ServerRelayRegistration(HttpClient http) : IServerRelayRegistration
{
    public async Task<bool> SetAsync(RelayHandOver handOver, CancellationToken cancellationToken)
    {
        var body = RelayRegistrationBody.From(handOver);
        var name = DeviceLabel.Current;
        using var response = await http.PutAsJsonAsync(RelayLeaving.Path, new RelayRegistrationDto
        {
            Ticket = body.Ticket,
            TicketExpiresAt = body.TicketExpiresAt,
            ContentKey = body.ContentKey,
            ContentKeyId = body.ContentKeyId,
            DeviceRef = body.DeviceRef,
            DeviceName = name is { Length: > 0 and <= RelayRegistrationLimits.MaxDeviceNameLength } ? name : null,
        }, StudyLifeJson.Options, cancellationToken);
        return response.IsSuccessStatusCode;
    }
}

/// <summary><see cref="IPushTokenSource"/>: the APNs token this process already holds (<see cref="NativePush.RegisterAsync"/>
/// fetched it just before); never asks APNs again.</summary>
public sealed class ApnsPushTokenSource : IPushTokenSource
{
    public Task<string?> GetTokenAsync(CancellationToken cancellationToken) => Task.FromResult(ApnsTokenStore.CachedToken);
}

/// <summary>
/// <see cref="IRelayHandOverMarkerStore"/> in the app's own preferences (MAUI <c>Preferences</c>, read and
/// written by the app only: the privacy manifest's existing <c>CA92.1</c>). The marker is a digest, not a
/// secret (<see cref="RelayHandOverMarker"/>). Unlike the keychain, preferences go with the app when it is
/// deleted, so a reinstall hands its registration over again.
/// </summary>
public sealed class PreferencesHandOverMarkerStore : IRelayHandOverMarkerStore
{
    private const string Key = "relay.handover.marker";
    private const string ConfirmedAtKey = "relay.handover.confirmed-at";

    public string? Load() => Preferences.Default.Get<string?>(Key, null);

    public void Save(string marker) => Preferences.Default.Set(Key, marker);

    /// <summary>Unix seconds of the confirmed hand-over; none or an out-of-range value reads as none.</summary>
    public DateTimeOffset? LoadConfirmedAt() =>
        Preferences.Default.Get(ConfirmedAtKey, -1L) is var seconds and >= 0 and <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    public void SaveConfirmedAt(DateTimeOffset confirmedAt) =>
        Preferences.Default.Set(ConfirmedAtKey, confirmedAt.ToUnixTimeSeconds());

    /// <summary>The marker and its confirmation time go together.</summary>
    public void Clear()
    {
        Preferences.Default.Remove(Key);
        Preferences.Default.Remove(ConfirmedAtKey);
    }
}
#endif

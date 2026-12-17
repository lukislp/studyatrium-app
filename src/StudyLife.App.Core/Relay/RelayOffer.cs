namespace StudyLife.App.Core.Relay;

/// <summary>
/// The <c>pushRelay</c> block of the server's <c>GET api/system/capabilities</c>, as the server wrote it and
/// before anything is checked. The app adapter copies it from the shared DTO; null members are what a server
/// left out. A server never names a relay host here: the relay is compiled into the app.
/// </summary>
public sealed record RelayOffer(bool Enabled, string? AppId, string? Contract, string? ServerId, IReadOnlyList<string>? Types);

/// <summary>What the device registers for when a server's offer passes every gate.</summary>
public sealed record RelayPlan(RelayPlatform Platform, ServerId ServerId, IReadOnlyList<PushType> Types);

/// <summary>
/// Whether the app takes a server's relay offer, and for what (owner decisions 2026-11-30: the relay host and
/// app id are compiled in, a server supplies only its <c>server_id</c>). Pure.
/// <list type="bullet">
/// <item>No block (an older server, a self-hosted server without the integration), or <c>enabled</c> false:
/// nothing.</item>
/// <item>A <c>contract</c> other than <see cref="KnownContract"/>: nothing (the app does not know it).</item>
/// <item>An <c>appId</c> other than the compiled-in one, compared byte for byte: nothing.</item>
/// <item>A <c>serverId</c> that is not 43 characters of base64url of 32 bytes: nothing.</item>
/// <item>A <c>types</c> list without <c>alert</c>: nothing. The device registers for <c>alert</c>, and for
/// <c>liveactivity</c> when the server lists it. Never for <c>background</c>: the app has no handler for a
/// background push. Names the app does not know are ignored. Types the platform does not allow
/// (<see cref="RelayNames.Allows"/>) are left out: the Mac never asks for <c>liveactivity</c>.</item>
/// </list>
/// </summary>
public static class RelayOfferRules
{
    /// <summary>The one relay contract this build implements.</summary>
    public const string KnownContract = "relay.v1";

    public static RelayPlan? Plan(RelayOffer? offer, RelayEndpoint relay, RelayPlatform platform)
    {
        if (offer is not { Enabled: true })
            return null;
        if (!string.Equals(offer.Contract, KnownContract, StringComparison.Ordinal))
            return null;
        if (!string.Equals(offer.AppId, relay.AppId, StringComparison.Ordinal))
            return null;
        if (ServerId.Parse(offer.ServerId) is not { } serverId)
            return null;

        var listed = offer.Types ?? [];
        if (!listed.Contains(PushType.Alert.WireName(), StringComparer.Ordinal))
            return null;
        List<PushType> types = [PushType.Alert];
        if (platform.Allows(PushType.LiveActivity) && listed.Contains(PushType.LiveActivity.WireName(), StringComparer.Ordinal))
            types.Add(PushType.LiveActivity);
        return new RelayPlan(platform, serverId, types);
    }
}

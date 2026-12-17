namespace StudyLife.App.Core.Relay;

/// <summary>What the app wants registered: its server, this device's push token and the push types.</summary>
public sealed record DeviceRegistrationRequest(
    RelayPlatform Platform,
    ServerId ServerId,
    PushToken PushToken,
    PushEnvironment Environment,
    IReadOnlyList<PushType> Types)
{
    public override string ToString() => "DeviceRegistrationRequest(redacted)";
}

/// <summary>
/// What the device holds after a registration, kept by <see cref="IRelayRegistrationStore"/>: the ticket
/// with its expiry, when it was obtained (by this device's clock; the half-life is counted from it), the
/// device reference the relay gave, the handle of the attested key, and what the ticket was asked for.
/// </summary>
public sealed record DeviceRegistrationState(
    Ticket Ticket,
    DateTimeOffset ExpiresAt,
    DateTimeOffset ObtainedAt,
    string DeviceRef,
    string KeyHandle,
    ServerId ServerId,
    PushToken PushToken,
    PushEnvironment Environment,
    IReadOnlyList<PushType> Types)
{
    /// <summary>True when the ticket was asked for exactly what <paramref name="request"/> asks for.</summary>
    public bool Covers(DeviceRegistrationRequest request) =>
        ServerId == request.ServerId
        && PushToken == request.PushToken
        && Environment == request.Environment
        && Types.Count == request.Types.Count
        && !Types.Except(request.Types).Any();

    public override string ToString() => "DeviceRegistrationState(redacted)";
}

/// <summary>
/// What the app hands to its own server after a registration or renewal (ADR 0001 of the relay, section
/// 5): the ticket with its expiry, the device reference, and the content key with its key id. A plain
/// value: how it reaches the server is not decided here. Never printed.
/// </summary>
public sealed class RelayHandOver(Ticket ticket, DateTimeOffset expiresAt, string deviceRef, ContentKey contentKey)
{
    public Ticket Ticket { get; } = ticket;

    public DateTimeOffset ExpiresAt { get; } = expiresAt;

    /// <summary>A hint for "this device" that can change at any renewal; a server never keys its rows by it.</summary>
    public string DeviceRef { get; } = deviceRef;

    public ContentKey ContentKey { get; } = contentKey;

    public override string ToString() => "RelayHandOver(redacted)";
}

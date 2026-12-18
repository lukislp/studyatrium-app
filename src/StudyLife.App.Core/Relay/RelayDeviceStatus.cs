namespace StudyLife.App.Core.Relay;

/// <summary>Where this device stands with the push relay, as the "Connected services" card shows it. The app
/// maps each value onto the shared client's <c>NativeRelayState</c> of the same name.</summary>
public enum RelayDeviceState
{
    /// <summary>The server offers no relay this app takes.</summary>
    NotOffered,

    /// <summary>This device cannot register (no attestation, a simulator, a build without push).</summary>
    DeviceNotSupported,

    /// <summary>Not registered yet, or the server does not hold the registration yet; the app keeps trying.</summary>
    Pending,

    /// <summary>The server holds this device's registration.</summary>
    Registered,

    /// <summary>The relay did not register this device; the app tries again later.</summary>
    Failed,
}

/// <summary>The state, and for <see cref="RelayDeviceState.Registered"/> the time of the hand-over the server
/// confirmed (null when none was stored, for example a marker from before the time was kept). <paramref name="Detail"/>
/// is the short support code of why the device is not registered (see <see cref="RelayFailureCode"/>), only
/// where the last run failed or stopped short of the relay; never for a registered device.</summary>
public readonly record struct RelayDeviceStatus(RelayDeviceState State, DateTimeOffset? Since = null, string? Detail = null);

/// <summary>
/// The pure rules behind the status report (the table in studylife's docs/ARCHITECTURE.md, "Connected
/// services"): <c>HandedOver</c> and <c>AlreadyHandedOver</c> are Registered; <c>HandOverFailed</c>,
/// <c>NoToken</c>, <c>Busy</c>, <c>Stopped</c> and no run yet are Pending; <c>NotRegistered</c> and
/// <c>Paused</c> are Failed; <c>NotOffered</c> is NotOffered; <c>DeviceNotSupported</c> and a device without
/// the push entitlement are DeviceNotSupported. The support code of the last failure goes with Failed, and
/// with the two Pending results that are not "just wait" (<c>HandOverFailed</c>, <c>NoToken</c>).
/// <para>With no run in this process yet, a confirmed stored marker (<see cref="RelayHandOverMarker.IsConfirmed"/>)
/// means the server holds the registration from an earlier run: Registered with the stored time.</para>
/// </summary>
public static class RelayDeviceStatusRules
{
    public static RelayDeviceStatus Of(
        bool canUsePush,
        RelayEnrollmentResult? lastRun,
        string? storedMarker,
        DateTimeOffset? confirmedAt,
        RelayFailureCode? lastFailure = null)
    {
        if (!canUsePush)
            return new RelayDeviceStatus(RelayDeviceState.DeviceNotSupported);

        return lastRun switch
        {
            null when RelayHandOverMarker.IsConfirmed(storedMarker) => new(RelayDeviceState.Registered, confirmedAt),
            null => new(RelayDeviceState.Pending),
            RelayEnrollmentResult.HandedOver or RelayEnrollmentResult.AlreadyHandedOver => new(RelayDeviceState.Registered, confirmedAt),
            RelayEnrollmentResult.NotRegistered or RelayEnrollmentResult.Paused => new(RelayDeviceState.Failed, Detail: lastFailure?.Value),
            RelayEnrollmentResult.HandOverFailed or RelayEnrollmentResult.NoToken => new(RelayDeviceState.Pending, Detail: lastFailure?.Value),
            RelayEnrollmentResult.NotOffered => new(RelayDeviceState.NotOffered),
            RelayEnrollmentResult.DeviceNotSupported => new(RelayDeviceState.DeviceNotSupported),
            _ => new(RelayDeviceState.Pending), // HandOverFailed, NoToken, Busy, Stopped
        };
    }
}

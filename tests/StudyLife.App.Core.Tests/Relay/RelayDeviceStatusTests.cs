using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The status report's rules, one case per row of the table in studylife's docs/ARCHITECTURE.md
/// ("Connected services"), plus the restart case and the push-capability gate.</summary>
public class RelayDeviceStatusTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private const string Confirmed = RelayHandOverMarker.Version + "abc";
    private static readonly string Pending = RelayHandOverMarker.Pending(Confirmed);

    [Theory]
    [InlineData(RelayEnrollmentResult.HandedOver, RelayDeviceState.Registered)]
    [InlineData(RelayEnrollmentResult.AlreadyHandedOver, RelayDeviceState.Registered)]
    [InlineData(RelayEnrollmentResult.HandOverFailed, RelayDeviceState.Pending)]
    [InlineData(RelayEnrollmentResult.NoToken, RelayDeviceState.Pending)]
    [InlineData(RelayEnrollmentResult.Busy, RelayDeviceState.Pending)]
    [InlineData(RelayEnrollmentResult.Stopped, RelayDeviceState.Pending)]
    [InlineData(RelayEnrollmentResult.NotRegistered, RelayDeviceState.Failed)]
    [InlineData(RelayEnrollmentResult.Paused, RelayDeviceState.Failed)]
    [InlineData(RelayEnrollmentResult.NotOffered, RelayDeviceState.NotOffered)]
    [InlineData(RelayEnrollmentResult.DeviceNotSupported, RelayDeviceState.DeviceNotSupported)]
    public void EveryRunResult_MapsToItsState(RelayEnrollmentResult result, RelayDeviceState expected) =>
        Assert.Equal(expected, RelayDeviceStatusRules.Of(true, result, null, null).State);

    [Fact]
    public void TheTableCoversEveryResult() =>
        Assert.Equal(10, Enum.GetValues<RelayEnrollmentResult>().Length);

    [Theory]
    [InlineData(RelayEnrollmentResult.HandedOver)]
    [InlineData(RelayEnrollmentResult.AlreadyHandedOver)]
    public void Registered_CarriesTheStoredHandOverTime(RelayEnrollmentResult result) =>
        Assert.Equal(new RelayDeviceStatus(RelayDeviceState.Registered, At),
            RelayDeviceStatusRules.Of(true, result, Confirmed, At));

    [Fact]
    public void Registered_WithoutAStoredTime_HasNoSince() =>
        Assert.Null(RelayDeviceStatusRules.Of(true, RelayEnrollmentResult.AlreadyHandedOver, Confirmed, null).Since);

    [Theory]
    [InlineData(RelayEnrollmentResult.HandOverFailed)]
    [InlineData(RelayEnrollmentResult.NotRegistered)]
    [InlineData(RelayEnrollmentResult.NotOffered)]
    public void OtherStates_CarryNoTime(RelayEnrollmentResult result) =>
        Assert.Null(RelayDeviceStatusRules.Of(true, result, Confirmed, At).Since);

    [Fact]
    public void NoRunYet_WithoutAMarker_IsPending() =>
        Assert.Equal(new RelayDeviceStatus(RelayDeviceState.Pending), RelayDeviceStatusRules.Of(true, null, null, null));

    [Fact]
    public void NoRunYet_WithAPendingMarker_IsPending() =>
        Assert.Equal(new RelayDeviceStatus(RelayDeviceState.Pending), RelayDeviceStatusRules.Of(true, null, Pending, At));

    [Fact]
    public void NoRunYet_WithAConfirmedMarker_IsRegisteredSinceTheStoredTime() =>
        Assert.Equal(new RelayDeviceStatus(RelayDeviceState.Registered, At), RelayDeviceStatusRules.Of(true, null, Confirmed, At));

    [Theory]
    [InlineData(null)]
    [InlineData(RelayEnrollmentResult.HandedOver)]
    [InlineData(RelayEnrollmentResult.NotOffered)]
    [InlineData(RelayEnrollmentResult.Busy)]
    public void WithoutThePushEntitlement_IsDeviceNotSupported(RelayEnrollmentResult? result) =>
        Assert.Equal(new RelayDeviceStatus(RelayDeviceState.DeviceNotSupported),
            RelayDeviceStatusRules.Of(false, result, Confirmed, At));

    [Theory]
    [InlineData(RelayEnrollmentResult.NotRegistered, RelayDeviceState.Failed, "rejected:bad_attestation")]
    [InlineData(RelayEnrollmentResult.Paused, RelayDeviceState.Failed, "rejected:bad_attestation")]
    [InlineData(RelayEnrollmentResult.HandOverFailed, RelayDeviceState.Pending, "rejected:bad_attestation")]
    [InlineData(RelayEnrollmentResult.NoToken, RelayDeviceState.Pending, "rejected:bad_attestation")]
    public void TheLastFailuresCode_GoesWithTheStatesThatNeedIt(RelayEnrollmentResult result, RelayDeviceState state, string code) =>
        Assert.Equal(new RelayDeviceStatus(state, Detail: code),
            RelayDeviceStatusRules.Of(true, result, null, null, RelayFailureCode.Rejected(RejectionReason.BadAttestation)));

    [Theory]
    [InlineData(null)]
    [InlineData(RelayEnrollmentResult.HandedOver)]
    [InlineData(RelayEnrollmentResult.AlreadyHandedOver)]
    [InlineData(RelayEnrollmentResult.NotOffered)]
    [InlineData(RelayEnrollmentResult.DeviceNotSupported)]
    [InlineData(RelayEnrollmentResult.Busy)]
    [InlineData(RelayEnrollmentResult.Stopped)]
    public void OtherStates_NeverCarryACode(RelayEnrollmentResult? result) =>
        Assert.Null(RelayDeviceStatusRules.Of(true, result, Confirmed, At, RelayFailureCode.Relay).Detail);

    [Fact]
    public void WithoutThePushEntitlement_NoCodeIsShown() =>
        Assert.Null(RelayDeviceStatusRules.Of(false, RelayEnrollmentResult.NotRegistered, null, null, RelayFailureCode.Relay).Detail);

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("pending.h1.abc", false)]
    [InlineData("h1.abc", true)]
    public void OnlyAVersionedMarker_IsConfirmed(string? marker, bool expected) =>
        Assert.Equal(expected, RelayHandOverMarker.IsConfirmed(marker));
}

using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

public class RenewalRuleTests
{
    private static readonly DateTimeOffset Obtained = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expires = Obtained.AddDays(30);
    private static readonly ServerId ServerA = ServerId.Parse("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE")!;
    private static readonly ServerId ServerB = ServerId.Parse("y4J1wmb7-jxobk1feAYQ1P_jpbv4C65Wqxmc61UiDfk")!;
    private static readonly PushToken Token = PushToken.Parse(new string('a', 64))!;

    private static readonly DeviceRegistrationRequest Request =
        new(RelayPlatform.Ios, ServerA, Token, PushEnvironment.Production, [PushType.Alert, PushType.Background]);

    private static readonly DeviceRegistrationState State = new(
        Ticket.Parse("t1.k1.AAAA")!, Expires, Obtained, FakeRelay.DeviceRef, "key-1",
        ServerA, Token, PushEnvironment.Production, [PushType.Background, PushType.Alert]);

    private static RegistrationStep Decide(
        DateTimeOffset now,
        RegistrationOccasion occasion = RegistrationOccasion.Check,
        DeviceRegistrationState? state = null,
        DeviceRegistrationRequest? request = null,
        bool hasContentKey = true) =>
        RenewalRule.Decide(state ?? State, hasContentKey, request ?? Request, occasion, now);

    [Fact]
    public void WithoutATicket_TheDeviceAttests()
    {
        foreach (var occasion in Enum.GetValues<RegistrationOccasion>())
            Assert.Equal(RegistrationStep.Attest, RenewalRule.Decide(null, true, Request, occasion, Obtained));
    }

    [Theory]
    [InlineData(RegistrationOccasion.AppStart)]
    [InlineData(RegistrationOccasion.SignIn)]
    public void AtAppStartAndAtSignIn_TheTicketIsRenewedHoweverFreshItIs(RegistrationOccasion occasion) =>
        Assert.Equal(RegistrationStep.Renew, Decide(Obtained.AddSeconds(1), occasion));

    [Fact]
    public void InBetween_TheTicketIsRenewedFromItsHalfLifeOn()
    {
        Assert.Equal(Obtained.AddDays(15), RenewalRule.HalfLife(State));
        Assert.Equal(RegistrationStep.Nothing, Decide(Obtained));
        Assert.Equal(RegistrationStep.Nothing, Decide(Obtained.AddDays(15).AddSeconds(-1)));
        Assert.Equal(RegistrationStep.Renew, Decide(Obtained.AddDays(15)));
        Assert.Equal(RegistrationStep.Renew, Decide(Expires.AddSeconds(-1)));
    }

    [Fact]
    public void AClockSetBack_LeavesAFreshTicketAlone() =>
        Assert.Equal(RegistrationStep.Nothing, Decide(Obtained.AddDays(-3)));

    [Fact]
    public void AnExpiredTicket_IsRenewedForLessThan60Days_ThenTheDeviceAttestsAgain()
    {
        foreach (var occasion in Enum.GetValues<RegistrationOccasion>())
        {
            Assert.Equal(RegistrationStep.Renew, Decide(Expires, occasion));
            Assert.Equal(RegistrationStep.Renew, Decide(Expires.AddDays(59), occasion));
            Assert.Equal(RegistrationStep.Renew, Decide(Expires.AddDays(60).AddSeconds(-1), occasion));
            Assert.Equal(RegistrationStep.Attest, Decide(Expires.AddDays(60), occasion));
            Assert.Equal(RegistrationStep.Attest, Decide(Expires.AddDays(61), occasion));
        }
    }

    [Fact]
    public void AnotherTokenServerOrTypeList_IsARenewalAtOnce()
    {
        var now = Obtained.AddHours(1);

        Assert.Equal(RegistrationStep.Renew, Decide(now, request: Request with { PushToken = PushToken.Parse(new string('b', 64))! }));
        Assert.Equal(RegistrationStep.Renew, Decide(now, request: Request with { ServerId = ServerB }));
        Assert.Equal(RegistrationStep.Renew, Decide(now, request: Request with { Types = [PushType.Alert] }));
        Assert.Equal(RegistrationStep.Renew, Decide(now, request: Request with { Types = [PushType.Alert, PushType.Background, PushType.LiveActivity] }));
        Assert.Equal(RegistrationStep.Nothing, Decide(now, request: Request with { Types = [PushType.Background, PushType.Alert] }));
    }

    [Fact]
    public void AnotherEnvironment_NeedsANewAttestation() =>
        Assert.Equal(RegistrationStep.Attest, Decide(Obtained.AddHours(1), request: Request with { Environment = PushEnvironment.Development }));

    [Fact]
    public void AMissingContentKey_IsARenewal() =>
        Assert.Equal(RegistrationStep.Renew, Decide(Obtained.AddHours(1), hasContentKey: false));

    [Fact]
    public void ATicketThatExpiredBeforeTheDeviceGotIt_IsDueAtOnce()
    {
        var odd = State with { ExpiresAt = Obtained.AddDays(-1) };

        Assert.Equal(Obtained, RenewalRule.HalfLife(odd));
        Assert.Equal(RegistrationStep.Renew, Decide(Obtained, state: odd));
    }

    [Fact]
    public void AnExpiryAtTheEndOfTheCalendar_DoesNotOverflow()
    {
        var far = State with { ExpiresAt = DateTimeOffset.MaxValue };

        Assert.Equal(RegistrationStep.Nothing, Decide(Obtained.AddDays(1), state: far));
    }

    [Fact]
    public void AfterLeavingAServer_NothingIsStored_SoTheNextRunRegistersFromTheStartWithANewContentKey()
    {
        foreach (var occasion in Enum.GetValues<RegistrationOccasion>())
        {
            Assert.Equal(RegistrationStep.Attest, RenewalRule.Decide(null, false, Request, occasion, Obtained));
            Assert.True(RenewalRule.NeedsNewContentKey(null, false, Request, occasion));
        }
    }

    [Fact]
    public void ANewContentKey_IsDueOnInstallOnAServerSwitchAndOnSignIn()
    {
        bool New(DeviceRegistrationState? state, bool hasKey, RegistrationOccasion occasion, ServerId? server = null) =>
            RenewalRule.NeedsNewContentKey(state, hasKey, Request with { ServerId = server ?? ServerA }, occasion);

        Assert.True(New(null, false, RegistrationOccasion.AppStart));
        Assert.True(New(State, false, RegistrationOccasion.Check));
        Assert.True(New(State, true, RegistrationOccasion.SignIn));
        Assert.True(New(State, true, RegistrationOccasion.AppStart, ServerB));
        Assert.True(New(null, true, RegistrationOccasion.AppStart));
        Assert.False(New(State, true, RegistrationOccasion.AppStart));
        Assert.False(New(State, true, RegistrationOccasion.Check));
    }
}

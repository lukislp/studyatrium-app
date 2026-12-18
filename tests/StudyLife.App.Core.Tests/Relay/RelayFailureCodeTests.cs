using System.Text.RegularExpressions;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The support codes: one per outcome, closed, short, and without anything that identifies a user or a device.</summary>
public partial class RelayFailureCodeTests
{
    [GeneratedRegex("^[a-z0-9_:.]{1,48}$")]
    private static partial Regex WellFormed();

    private static IEnumerable<RelayFailureCode> Fixed() =>
    [
        RelayFailureCode.RequestForm, RelayFailureCode.ProofSize, RelayFailureCode.DeviceProof, RelayFailureCode.RateLimited,
        RelayFailureCode.Relay, RelayFailureCode.Unavailable, RelayFailureCode.UnexpectedResult, RelayFailureCode.ClockSkew,
        RelayFailureCode.BadExpiry, RelayFailureCode.Attestation, RelayFailureCode.Storage, RelayFailureCode.NoToken,
        RelayFailureCode.HandOverFailed,
        RelayFailureCode.NoAnswer(RelayStage.Challenge), RelayFailureCode.NoAnswer(RelayStage.Register),
        RelayFailureCode.Unreadable(RelayStage.Challenge, 404), RelayFailureCode.Unreadable(RelayStage.Register, 599),
    ];

    [Fact]
    public void EveryCode_IsShortAndMadeOfASmallAlphabet()
    {
        var all = Fixed().Concat(Enum.GetValues<RejectionReason>().Select(RelayFailureCode.Rejected));

        foreach (var code in all)
        {
            Assert.Matches(WellFormed(), code.Value);
            Assert.Equal(code.Value, code.ToString());
        }
    }

    [Fact]
    public void EveryRejectionReason_HasItsOwnWireName()
    {
        var codes = Enum.GetValues<RejectionReason>().Select(r => RelayFailureCode.Rejected(r).Value).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.DoesNotContain("rejected:other", codes);
        Assert.Contains("rejected:bad_attestation", codes);
        Assert.Contains("rejected:bad_assertion", codes);
        Assert.Contains("rejected:challenge_expired", codes);
        Assert.Contains("rejected:malformed", codes);
    }

    [Theory]
    [InlineData(404, "retry:register_unreadable:404")]
    [InlineData(100, "retry:register_unreadable:100")]
    [InlineData(599, "retry:register_unreadable:599")]
    [InlineData(99, "retry:register_unreadable:0")]
    [InlineData(600, "retry:register_unreadable:0")]
    [InlineData(-1, "retry:register_unreadable:0")]
    [InlineData(int.MaxValue, "retry:register_unreadable:0")]
    public void AnUnreadableAnswer_KeepsOnlyAWellFormedStatusNumber(int status, string expected) =>
        Assert.Equal(expected, RelayFailureCode.Unreadable(RelayStage.Register, status).Value);

    [Fact]
    public void TheDefaultCodeOfAnOutcome_FollowsItsClassOrCause()
    {
        Assert.Equal("refused:request_form", new RegistrationOutcome.Refused(RefusalClass.Request).Detail.Value);
        Assert.Equal("refused:device_proof", new RegistrationOutcome.Refused(RefusalClass.DeviceProof).Detail.Value);
        Assert.Equal("retry:relay", new RegistrationOutcome.RetryLater(RetryCause.Relay).Detail.Value);
        Assert.Equal("rate_limited", new RegistrationOutcome.RetryLater(RetryCause.RateLimited).Detail.Value);
        Assert.Equal("retry:attestation", new RegistrationOutcome.RetryLater(RetryCause.Attestation).Detail.Value);
        Assert.Equal("retry:storage", new RegistrationOutcome.RetryLater(RetryCause.Storage).Detail.Value);
    }

    [Fact]
    public void TheDeviceCannotMakeACodeFromFreeText()
    {
        // The only way to build one is through the members above: no public constructor, no parse.
        Assert.Empty(typeof(RelayFailureCode).GetConstructors());
        Assert.DoesNotContain(typeof(RelayFailureCode).GetMethods(), m => m.IsStatic && m.Name is "Parse" or "From" or "Create");
    }
}

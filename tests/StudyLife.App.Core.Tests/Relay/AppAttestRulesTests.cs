using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>What an error of Apple's App Attest service means for the registration: the whole table.</summary>
public class AppAttestRulesTests
{
    [Theory]
    // featureUnsupported: this device does not attest, whatever was asked.
    [InlineData(AppAttestCall.GenerateKey, 1L, ProofStatus.NotSupported)]
    [InlineData(AppAttestCall.AttestKey, 1L, ProofStatus.NotSupported)]
    [InlineData(AppAttestCall.GenerateAssertion, 1L, ProofStatus.NotSupported)]
    // invalidKey: lost only when a stored key was asked for.
    [InlineData(AppAttestCall.GenerateAssertion, 3L, ProofStatus.KeyLost)]
    [InlineData(AppAttestCall.AttestKey, 3L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.GenerateKey, 3L, ProofStatus.TryLater)]
    // serverUnavailable
    [InlineData(AppAttestCall.GenerateKey, 4L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.AttestKey, 4L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.GenerateAssertion, 4L, ProofStatus.TryLater)]
    // unknownSystemFailure
    [InlineData(AppAttestCall.GenerateKey, 0L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.AttestKey, 0L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.GenerateAssertion, 0L, ProofStatus.TryLater)]
    // invalidInput
    [InlineData(AppAttestCall.GenerateKey, 2L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.AttestKey, 2L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.GenerateAssertion, 2L, ProofStatus.TryLater)]
    // codes the table does not know
    [InlineData(AppAttestCall.GenerateAssertion, 5L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.GenerateAssertion, -1L, ProofStatus.TryLater)]
    [InlineData(AppAttestCall.AttestKey, long.MaxValue, ProofStatus.TryLater)]
    public void AnAppAttestError_IsReadByTheTable(AppAttestCall call, long code, ProofStatus expected)
    {
        Assert.Equal(expected, AppAttestRules.StatusOf(call, isAppAttestError: true, code));
    }

    [Theory]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, 0L, ProofStatus.KeyLost)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateKey, 0L, ProofStatus.TryLater)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.AttestKey, 0L, ProofStatus.TryLater)]
    [InlineData(RelayPlatform.Ios, AppAttestCall.GenerateAssertion, 0L, ProofStatus.TryLater)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, 3L, ProofStatus.KeyLost)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, 1L, ProofStatus.NotSupported)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, 4L, ProofStatus.TryLater)]
    [InlineData(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, 2L, ProofStatus.TryLater)]
    public void OnTheMac_AnAssertionThatFailsWithUnknownSystemFailure_IsAKeyThatIsLost(
        RelayPlatform platform, AppAttestCall call, long code, ProofStatus expected)
    {
        Assert.Equal(expected, AppAttestRules.StatusOf(platform, call, isAppAttestError: true, code));
    }

    [Fact]
    public void TheIosOverload_IsTheTableOfIos()
    {
        foreach (var call in Enum.GetValues<AppAttestCall>())
        {
            for (long code = -3; code <= 6; code++)
            {
                Assert.Equal(
                    AppAttestRules.StatusOf(RelayPlatform.Ios, call, true, code),
                    AppAttestRules.StatusOf(call, true, code));
            }
        }
    }

    [Fact]
    public void OnTheMac_AnErrorOfAnotherFramework_IsStillTryLater()
    {
        Assert.Equal(ProofStatus.TryLater, AppAttestRules.StatusOf(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, isAppAttestError: false, 0));
    }

    [Fact]
    public void TheCodes_AreTheOnesOfDCError()
    {
        Assert.Equal(0, AppAttestRules.UnknownSystemFailure);
        Assert.Equal(1, AppAttestRules.FeatureUnsupported);
        Assert.Equal(2, AppAttestRules.InvalidInput);
        Assert.Equal(3, AppAttestRules.InvalidKey);
        Assert.Equal(4, AppAttestRules.ServerUnavailable);
    }

    [Fact]
    public void AnErrorOfAnotherFramework_IsTryLater_WhateverItsCode()
    {
        foreach (var call in Enum.GetValues<AppAttestCall>())
        {
            for (long code = -2; code <= 6; code++)
                Assert.Equal(ProofStatus.TryLater, AppAttestRules.StatusOf(call, isAppAttestError: false, code));
            // NSURLErrorNotConnectedToInternet, as an example of a network error.
            Assert.Equal(ProofStatus.TryLater, AppAttestRules.StatusOf(call, isAppAttestError: false, -1009));
        }
    }

    [Fact]
    public void NoError_IsEverReadAsAProof_AndAKeyIsLostOnlyOnAnAssertion()
    {
        foreach (var call in Enum.GetValues<AppAttestCall>())
        {
            foreach (var isAppAttestError in new[] { true, false })
            {
                for (long code = -10; code <= 10; code++)
                {
                    var status = AppAttestRules.StatusOf(call, isAppAttestError, code);

                    Assert.NotEqual(ProofStatus.Made, status);
                    if (status == ProofStatus.KeyLost)
                        Assert.True(call == AppAttestCall.GenerateAssertion && isAppAttestError && code == AppAttestRules.InvalidKey);
                }
            }
        }
    }

    [Fact]
    public void TheHash_IsThe32BytesTheCoreMakes()
    {
        var challenge = Challenge.Parse(FakeRelay.Challenge1)!;

        Assert.True(AppAttestRules.IsHash(RegistrationDocument.AttestationHash(challenge, "{}"u8)));
        Assert.True(AppAttestRules.IsHash(new byte[32]));
        Assert.False(AppAttestRules.IsHash([]));
        Assert.False(AppAttestRules.IsHash(new byte[31]));
        Assert.False(AppAttestRules.IsHash(new byte[33]));
        Assert.False(AppAttestRules.IsHash(new byte[64]));
    }

    [Theory]
    [InlineData("q83vEjRWeJCrze8SNFZ4kKvN7xI0VniQq83vEjRWeJA=", true)] // what generateKey returns: base64 of a SHA-256
    [InlineData("key-1", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("a key", false)]
    [InlineData("key\n", false)]
    public void AKeyHandle_IsOneTheStoreCouldHaveWritten(string? keyHandle, bool expected)
    {
        Assert.Equal(expected, AppAttestRules.IsKeyHandle(keyHandle));
    }
}

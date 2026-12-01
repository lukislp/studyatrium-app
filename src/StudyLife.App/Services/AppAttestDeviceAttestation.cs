#if IOS
using DeviceCheck;
using Foundation;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Services;

/// <summary>
/// <see cref="IDeviceAttestation"/> over Apple's App Attest service (<c>DCAppAttestService</c>, DeviceCheck
/// framework). iOS only: Apple documents that the service is not available to a Mac Catalyst app, and the
/// Mac app does not use the relay (owner decision 2026-11-30), so this type does not exist there.
/// <list type="bullet">
/// <item><b>The hash.</b> The 32 bytes the Core hands in
/// (<c>SHA-256(challenge || 0x0A || registration bytes)</c>, <see cref="RegistrationDocument.AttestationHash(Challenge)"/>)
/// go to both calls as <c>clientDataHash</c>, as they are and without hashing them again: the relay
/// verifies the attestation and the assertion over exactly these bytes (<c>docs/adapters/appattest.md</c>
/// in <c>lukislp/push-relay</c>, "How the relay uses it").</item>
/// <item><b>The key handle</b> is the key identifier <c>generateKey</c> returns. The key itself stays in the
/// Secure Enclave; the identifier is how the service finds it again. It is kept with the ticket and is
/// never sent anywhere.</item>
/// <item><b>Errors</b> are read by <see cref="AppAttestRules.StatusOf"/>; nothing here throws for them.
/// Only the caller's own cancellation throws (a call to Apple that has started cannot be stopped; the
/// cancellation is noticed before and between the calls).</item>
/// <item><b>Supported</b> means: a real device, a build whose signature carries the App Attest
/// entitlement (<see cref="AppleSigningInfo.HasAppAttestEntitlement"/>), and the service's own flag.</item>
/// </list>
/// Not verified on a device: none of this has run. Nothing calls it yet.
/// </summary>
public sealed class AppAttestDeviceAttestation : IDeviceAttestation
{
    public bool IsSupported =>
        ObjCRuntime.Runtime.Arch != ObjCRuntime.Arch.SIMULATOR
        && AppleSigningInfo.HasAppAttestEntitlement
        && DCAppAttestService.SharedService.Supported;

    public async Task<KeyAttestation> AttestNewKeyAsync(ReadOnlyMemory<byte> hash, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var call = AppAttestCall.GenerateKey;
        try
        {
            if (!IsSupported)
                return KeyAttestation.Failed(ProofStatus.NotSupported);
            if (!AppAttestRules.IsHash(hash.Span))
                return KeyAttestation.Failed(ProofStatus.TryLater);

            var service = DCAppAttestService.SharedService;
            var keyId = await service.GenerateKeyAsync();
            cancellationToken.ThrowIfCancellationRequested();

            call = AppAttestCall.AttestKey;
            using var clientDataHash = NSData.FromArray(hash.ToArray());
            using var attestation = await service.AttestKeyAsync(keyId, clientDataHash);
            // A key identifier the store could not keep, or no attestation: nothing to register with.
            if (!AppAttestRules.IsKeyHandle(keyId) || attestation is null || attestation.Length == 0)
                return KeyAttestation.Failed(ProofStatus.TryLater);
            return KeyAttestation.Made(keyId, attestation.ToArray());
        }
        catch (NSErrorException failure)
        {
            return KeyAttestation.Failed(StatusOf(call, failure.Error));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return KeyAttestation.Failed(ProofStatus.TryLater);
        }
    }

    public async Task<KeyAssertion> AssertAsync(string keyHandle, ReadOnlyMemory<byte> hash, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (!IsSupported)
                return KeyAssertion.Failed(ProofStatus.NotSupported);
            if (!AppAttestRules.IsHash(hash.Span))
                return KeyAssertion.Failed(ProofStatus.TryLater);
            // A handle the store could not have written names no key: a new one is needed.
            if (!AppAttestRules.IsKeyHandle(keyHandle))
                return KeyAssertion.Failed(ProofStatus.KeyLost);

            using var clientDataHash = NSData.FromArray(hash.ToArray());
            using var assertion = await DCAppAttestService.SharedService.GenerateAssertionAsync(keyHandle, clientDataHash);
            if (assertion is null || assertion.Length == 0)
                return KeyAssertion.Failed(ProofStatus.TryLater);
            return KeyAssertion.Made(assertion.ToArray());
        }
        catch (NSErrorException failure)
        {
            return KeyAssertion.Failed(StatusOf(AppAttestCall.GenerateAssertion, failure.Error));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return KeyAssertion.Failed(ProofStatus.TryLater);
        }
    }

    /// <summary>Hands the error's plain values to the table in the Core: whether it is an error of the
    /// DeviceCheck framework (by its domain) and its code.</summary>
    private static ProofStatus StatusOf(AppAttestCall call, NSError error) =>
        AppAttestRules.StatusOf(
            call,
            isAppAttestError: string.Equals(error.Domain, DCError.InvalidKey.GetDomain()?.ToString(), StringComparison.Ordinal),
            (long)error.Code);
}
#endif

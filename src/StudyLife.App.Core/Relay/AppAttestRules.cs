namespace StudyLife.App.Core.Relay;

/// <summary>The three calls of Apple's App Attest service the app makes.</summary>
public enum AppAttestCall
{
    /// <summary><c>generateKey</c>: a new key on this device.</summary>
    GenerateKey,

    /// <summary><c>attestKey</c>: Apple attests the new key.</summary>
    AttestKey,

    /// <summary><c>generateAssertion</c>: a signature with a key attested earlier.</summary>
    GenerateAssertion,
}

/// <summary>
/// What an error of Apple's App Attest service means for the registration (<see cref="ProofStatus"/>).
/// The codes are those of <c>DCError</c> in Apple's DeviceCheck framework; the app passes the code of the
/// error it got and whether the error is one of that framework at all.
/// <list type="table">
/// <listheader><term>Error</term><description>Status</description></listheader>
/// <item><term><c>featureUnsupported</c> (1), any call</term><description><see cref="ProofStatus.NotSupported"/></description></item>
/// <item><term><c>invalidKey</c> (3) on an assertion</term><description><see cref="ProofStatus.KeyLost"/>: the
/// service does not know the key identifier any more (a restore to another device, a reinstall)</description></item>
/// <item><term><c>invalidKey</c> (3) on <c>generateKey</c> or <c>attestKey</c></term><description><see cref="ProofStatus.TryLater"/>:
/// the key was made in the same call, and the next call makes a new one</description></item>
/// <item><term><c>serverUnavailable</c> (4)</term><description><see cref="ProofStatus.TryLater"/></description></item>
/// <item><term><c>unknownSystemFailure</c> (0)</term><description><see cref="ProofStatus.TryLater"/>; on macOS
/// <see cref="ProofStatus.KeyLost"/> for an assertion (a key from before a reboot, macOS 27.2.1)</description></item>
/// <item><term><c>invalidInput</c> (2)</term><description><see cref="ProofStatus.TryLater"/>: the app checks the
/// hash and the key handle before it calls, so this is not expected; it is never guessed to be a lost key</description></item>
/// <item><term>a code this table does not know, or an error of another framework</term><description><see cref="ProofStatus.TryLater"/></description></item>
/// </list>
/// A key is only ever given up on Apple's explicit word: a wrong <see cref="ProofStatus.KeyLost"/> makes the
/// device attest a new key, and Apple asks apps to do that rarely.
/// </summary>
public static class AppAttestRules
{
    /// <summary><c>DCError.unknownSystemFailure</c>.</summary>
    public const long UnknownSystemFailure = 0;

    /// <summary><c>DCError.featureUnsupported</c>.</summary>
    public const long FeatureUnsupported = 1;

    /// <summary><c>DCError.invalidInput</c>.</summary>
    public const long InvalidInput = 2;

    /// <summary><c>DCError.invalidKey</c>.</summary>
    public const long InvalidKey = 3;

    /// <summary><c>DCError.serverUnavailable</c>.</summary>
    public const long ServerUnavailable = 4;

    /// <summary>The length of the hash both proofs cover: a SHA-256.</summary>
    public const int HashBytes = 32;

    /// <summary>The status of a failed call. Never <see cref="ProofStatus.Made"/>.</summary>
    /// <param name="call">The call that failed.</param>
    /// <param name="isAppAttestError">True when the error's domain is the DeviceCheck framework's.</param>
    /// <param name="code">The error's code.</param>
    public static ProofStatus StatusOf(AppAttestCall call, bool isAppAttestError, long code) =>
        StatusOf(RelayPlatform.Ios, call, isAppAttestError, code);

    /// <summary>
    /// The status of a failed call on a platform. On macOS 27.2.1 a key made before a reboot cannot sign any
    /// more: <c>generateAssertion</c> fails with <c>unknownSystemFailure</c> (0), so there that is
    /// <see cref="ProofStatus.KeyLost"/> and the device attests a fresh key (once per run,
    /// <see cref="DeviceRegistration"/>). On iOS the same code stays <see cref="ProofStatus.TryLater"/>.
    /// </summary>
    public static ProofStatus StatusOf(RelayPlatform platform, AppAttestCall call, bool isAppAttestError, long code)
    {
        if (!isAppAttestError)
            return ProofStatus.TryLater;
        return code switch
        {
            FeatureUnsupported => ProofStatus.NotSupported,
            InvalidKey when call == AppAttestCall.GenerateAssertion => ProofStatus.KeyLost,
            UnknownSystemFailure when call == AppAttestCall.GenerateAssertion && platform == RelayPlatform.MacOs => ProofStatus.KeyLost,
            _ => ProofStatus.TryLater,
        };
    }

    /// <summary>True when the hash is one App Attest takes as <c>clientDataHash</c>: 32 bytes.</summary>
    public static bool IsHash(ReadOnlySpan<byte> hash) => hash.Length == HashBytes;

    /// <summary>
    /// What to do with a stored key handle before asking for an assertion: a handle the store could not
    /// have written (<see cref="RegistrationStateItem.IsKeyHandle"/>) names no key, so the key counts as
    /// lost without a call.
    /// </summary>
    public static bool IsKeyHandle(string? keyHandle) => RegistrationStateItem.IsKeyHandle(keyHandle);
}

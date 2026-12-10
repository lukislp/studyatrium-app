namespace StudyLife.App.Core.Relay;

/// <summary>How an attempt to prove the device ended.</summary>
public enum ProofStatus
{
    /// <summary>The proof was made.</summary>
    Made,

    /// <summary>This device cannot prove itself at all (a simulator, a Mac that fails the key policy): it does not register.</summary>
    NotSupported,

    /// <summary>Not now (the attestation service could not be reached, the device is busy): try again later.</summary>
    TryLater,

    /// <summary>The attested key is gone from this device (a restore, a reinstall): a new one is needed.</summary>
    KeyLost,
}

/// <summary>A new key of this install together with the attestation that proves it. The handle is how
/// the device finds the key again; it is kept with the ticket and never leaves the app.</summary>
public sealed class KeyAttestation
{
    private KeyAttestation(ProofStatus status, string keyHandle, ReadOnlyMemory<byte> attestation)
    {
        Status = status;
        KeyHandle = keyHandle;
        Attestation = attestation;
    }

    public ProofStatus Status { get; }
    public string KeyHandle { get; }
    public ReadOnlyMemory<byte> Attestation { get; }

    public static KeyAttestation Made(string keyHandle, ReadOnlyMemory<byte> attestation) =>
        new(ProofStatus.Made, keyHandle, attestation);

    public static KeyAttestation Failed(ProofStatus status) =>
        new(status == ProofStatus.Made ? ProofStatus.TryLater : status, "", default);
}

/// <summary>An assertion made with an attested key.</summary>
public sealed class KeyAssertion
{
    private KeyAssertion(ProofStatus status, ReadOnlyMemory<byte> assertion)
    {
        Status = status;
        Assertion = assertion;
    }

    public ProofStatus Status { get; }
    public ReadOnlyMemory<byte> Assertion { get; }

    public static KeyAssertion Made(ReadOnlyMemory<byte> assertion) => new(ProofStatus.Made, assertion);

    public static KeyAssertion Failed(ProofStatus status) =>
        new(status == ProofStatus.Made ? ProofStatus.TryLater : status, default);
}

/// <summary>
/// Proves that this is a genuine install of the app; implemented by the app on the platforms that can.
/// Both proofs cover one 32-byte hash (<see cref="RegistrationDocument.AttestationHash(Challenge)"/>),
/// handed to the platform as it is.
/// </summary>
public interface IDeviceAttestation
{
    /// <summary>False where the device cannot attest; nothing else is called then.</summary>
    bool IsSupported { get; }

    /// <summary>Creates a new key on this device and attests it over <paramref name="hash"/>. A key is
    /// attested once; every call makes a new one.</summary>
    Task<KeyAttestation> AttestNewKeyAsync(ReadOnlyMemory<byte> hash, CancellationToken cancellationToken);

    /// <summary>Makes an assertion over <paramref name="hash"/> with the key behind <paramref name="keyHandle"/>.</summary>
    Task<KeyAssertion> AssertAsync(string keyHandle, ReadOnlyMemory<byte> hash, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps the ticket and what belongs to it (<see cref="DeviceRegistrationState"/>) in the device's secure
/// store, readable by the app only. Implemented by the app.
/// </summary>
public interface IRelayRegistrationStore
{
    /// <summary>Null when nothing is stored, or what is stored cannot be read as a registration.</summary>
    Task<DeviceRegistrationState?> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(DeviceRegistrationState state, CancellationToken cancellationToken);

    /// <summary>Deletes the stored registration. Nothing stored is not an error.</summary>
    Task ClearAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Keeps the content key and its key id in the device's secure store, where the part of the app that
/// shows a notification can read it too. Implemented by the app.
/// </summary>
public interface IRelayContentKeyStore
{
    /// <summary>Null when nothing is stored, or what is stored is no content key.</summary>
    Task<ContentKey?> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(ContentKey key, CancellationToken cancellationToken);

    /// <summary>Deletes the stored key. Nothing stored is not an error.</summary>
    Task ClearAsync(CancellationToken cancellationToken);
}

/// <summary>One <c>POST</c> to the relay. The address is built by <see cref="RelayEndpoint"/> from the
/// host compiled into the app; the body is sent as it is, with the content type below.</summary>
public sealed record RelayRequest(Uri Address, ReadOnlyMemory<byte> Body, int MaxResponseBytes)
{
    public const string ContentType = "application/json";
}

/// <summary>Sends a request to the relay; implemented by the app.</summary>
public interface IRelayTransport
{
    /// <summary>
    /// Posts the body to the address and returns the status with the body. Null is "no answer": no
    /// connection, a timeout, or a body longer than <see cref="RelayRequest.MaxResponseBytes"/> (it is
    /// not read past that). Redirects are not followed.
    /// </summary>
    Task<RelayResponse?> PostAsync(RelayRequest request, CancellationToken cancellationToken);
}

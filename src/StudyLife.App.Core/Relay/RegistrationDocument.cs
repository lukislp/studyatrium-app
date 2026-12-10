using System.Security.Cryptography;
using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// The registration document of relay.v1, section 4.1, as the exact bytes the device proves and sends.
/// The proof covers these bytes and nothing is ever serialised a second time, so the document is built
/// once and kept as bytes. Members are written compactly in ascending order of their names (<c>app</c>,
/// <c>env</c>, <c>platform</c>, <c>server_id</c>, <c>ticket</c>, <c>token</c>, <c>types</c>), as the
/// contract's vectors write them. Every value is checked to its syntax first, and none of those syntaxes
/// has a character JSON would escape.
/// </summary>
public sealed class RegistrationDocument
{
    public const int MaxBytes = 4096;

    private readonly byte[] _bytes;

    private RegistrationDocument(byte[] bytes, bool isRenewal)
    {
        _bytes = bytes;
        IsRenewal = isRenewal;
    }

    /// <summary>The bytes to prove and to send. They contain the push token and, on a renewal, the ticket.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>True when the document carries a previous ticket: the proof is then an assertion.</summary>
    public bool IsRenewal { get; }

    /// <summary>Null when the values do not make a registration of the contract: an app id of another
    /// syntax, an unknown platform, no type, more than three, a type twice, an unknown one or one the platform
    /// does not allow (<see cref="RelayNames.Allows"/>), or a document over 4096 bytes.</summary>
    public static RegistrationDocument? Create(
        string appId,
        RelayPlatform platform,
        PushEnvironment environment,
        PushToken token,
        IReadOnlyList<PushType> types,
        ServerId serverId,
        Ticket? previousTicket = null)
    {
        if (!RelayNames.IsAppId(appId) || platform.WireName() is not { } platformName
            || environment.WireName() is not { } env || TypeList(platform, types) is not { } typeList)
            return null;

        var json = new StringBuilder()
            .Append("{\"app\":\"").Append(appId)
            .Append("\",\"env\":\"").Append(env)
            .Append("\",\"platform\":\"").Append(platformName)
            .Append("\",\"server_id\":\"").Append(serverId.Value);
        if (previousTicket is not null)
            json.Append("\",\"ticket\":\"").Append(previousTicket.Value);
        json.Append("\",\"token\":\"").Append(token.Value)
            .Append("\",\"types\":[").Append(typeList).Append("]}");

        var bytes = Encoding.ASCII.GetBytes(json.ToString());
        return bytes.Length <= MaxBytes ? new RegistrationDocument(bytes, previousTicket is not null) : null;
    }

    /// <summary>
    /// What the attestation or the assertion covers (relay.v1, section 4.2):
    /// <c>SHA-256(challenge string bytes || 0x0A || exact registration bytes)</c>.
    /// </summary>
    public byte[] AttestationHash(Challenge challenge) => AttestationHash(challenge, _bytes);

    /// <summary>The same hash over any registration bytes, exactly as they are.</summary>
    public static byte[] AttestationHash(Challenge challenge, ReadOnlySpan<byte> registrationBytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.ASCII.GetBytes(challenge.Value));
        hash.AppendData([0x0A]);
        hash.AppendData(registrationBytes);
        return hash.GetHashAndReset();
    }

    private static string? TypeList(RelayPlatform platform, IReadOnlyList<PushType> types)
    {
        if (types.Count is < 1 or > 3 || types.Distinct().Count() != types.Count)
            return null;
        var names = new List<string>(types.Count);
        foreach (var type in types)
        {
            if (type.WireName() is not { } name || !platform.Allows(type))
                return null;
            names.Add('"' + name + '"');
        }
        return string.Join(',', names);
    }
}

/// <summary>
/// The body of <c>POST /v1/register</c> (relay.v1, section 4.1): the challenge, the registration as the
/// <c>b64</c> of its exact bytes, and the device's proof. The proof is named by the registration it
/// belongs to (<c>assertion</c> with a previous ticket, <c>attestation</c> without), so a wrapper with
/// both, none or the wrong one cannot be built.
/// </summary>
public static class RegisterWrapper
{
    public const int MaxBytes = 16384;
    public const int MaxAttestationBytes = 8192;
    public const int MaxAssertionBytes = 2048;

    /// <summary>The largest proof the contract takes: an assertion on a renewal, else an attestation.</summary>
    public static int MaxProofBytes(bool isRenewal) => isRenewal ? MaxAssertionBytes : MaxAttestationBytes;

    /// <summary>Null when the proof is empty or over its limit, or the wrapper is over 16384 bytes.</summary>
    public static byte[]? Build(Challenge challenge, RegistrationDocument registration, ReadOnlySpan<byte> proof) =>
        Build(challenge, registration.Bytes.Span, registration.IsRenewal, proof);

    /// <summary>
    /// The wrapper around registration bytes exactly as they are (1 to 4096 bytes).
    /// <paramref name="isRenewal"/> says whether those bytes carry a previous ticket.
    /// </summary>
    public static byte[]? Build(Challenge challenge, ReadOnlySpan<byte> registrationBytes, bool isRenewal, ReadOnlySpan<byte> proof)
    {
        if (registrationBytes.Length is < 1 or > RegistrationDocument.MaxBytes)
            return null;
        if (proof.Length < 1 || proof.Length > MaxProofBytes(isRenewal))
            return null;

        var json = new StringBuilder()
            .Append("{\"challenge\":\"").Append(challenge.Value)
            .Append("\",\"request\":\"").Append(StrictBase64Url.Encode(registrationBytes))
            .Append(isRenewal ? "\",\"assertion\":\"" : "\",\"attestation\":\"")
            .Append(StrictBase64Url.Encode(proof))
            .Append("\"}");

        var bytes = Encoding.ASCII.GetBytes(json.ToString());
        return bytes.Length <= MaxBytes ? bytes : null;
    }
}

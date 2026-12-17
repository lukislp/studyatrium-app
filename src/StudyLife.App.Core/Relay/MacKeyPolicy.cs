using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// The key policy of a macOS attestation: Apple writes the state of the Mac (System Integrity Protection on,
/// Full Security) into the leaf certificate as the extension <see cref="AclBlobOid"/>, and the Mac registers
/// with the relay only when that value is Apple's constant. Anything else (no extension, a second one, another
/// value, a value that is not the expected DER) fails the policy. The relay decides finally; this is the
/// app's own pre-check, so a Mac that cannot pass never sends a registration (the app then shows the
/// generic "this device" hint).
/// <para>The comparison lives in <see cref="Matches"/> and the extension's layout in
/// <see cref="BlobOf"/>: a real fixture that shows another byte form or tagging changes those two members only.</para>
/// </summary>
public static class MacKeyPolicy
{
    /// <summary>The extension of the leaf certificate that carries the access-control blob.</summary>
    public const string AclBlobOid = "1.2.840.113635.100.8.6";

    /// <summary>Apple's constant (SIP and Full Security), base64. Apple: it should never change across macOS versions.</summary>
    public const string ExpectedBlobBase64 =
        "MEAMAjExMDowCQwCb2uhAwEB/zAJDAJvYaEDAQH/MAsMBG9kZWyhAwEB/zAVDARvc2duoAYMBHJzZWMwBaYDAgEB";

    private static readonly Asn1Tag BlobTag = new(TagClass.ContextSpecific, 3);

    private static readonly byte[] ExpectedBlob = Convert.FromBase64String(ExpectedBlobBase64);

    /// <summary>True only when the attestation's leaf certificate has the extension exactly once and its
    /// value is Apple's constant. Never throws: an object or certificate that cannot be read is false.</summary>
    public static bool Satisfied(ReadOnlySpan<byte> attestationObject)
    {
        try
        {
            using var leaf = X509CertificateLoader.LoadCertificate(AttestationObject.LeafCertificate(attestationObject));
            byte[]? value = null;
            foreach (var extension in leaf.Extensions)
            {
                if (extension.Oid?.Value != AclBlobOid)
                    continue;
                if (value is not null)
                    return false;
                value = extension.RawData;
            }
            return value is not null && BlobOf(value) is { } blob && Matches(blob);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or AsnContentException)
        {
            return false;
        }
    }

    /// <summary>The comparison with Apple's constant, byte for byte.</summary>
    internal static bool Matches(ReadOnlySpan<byte> blob) => blob.SequenceEqual(ExpectedBlob);

    /// <summary>The blob inside the extension's value, as a real macOS attestation writes it: a DER SEQUENCE
    /// holding exactly one explicit <c>[3]</c> element that holds exactly one OCTET STRING, nothing else and
    /// nothing after it. Null when the value is not of that form.</summary>
    internal static byte[]? BlobOf(ReadOnlyMemory<byte> extensionValue)
    {
        try
        {
            var outer = new AsnReader(extensionValue, AsnEncodingRules.DER);
            var sequence = outer.ReadSequence();
            outer.ThrowIfNotEmpty();
            var tagged = sequence.ReadSequence(BlobTag);
            sequence.ThrowIfNotEmpty();
            var blob = tagged.ReadOctetString();
            tagged.ThrowIfNotEmpty();
            return blob;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }
}

/// <summary>Whether an attestation may be sent for a platform: the one place the app asks.</summary>
public static class AttestationPolicy
{
    /// <summary>iOS has no pre-check (the relay rejects what it must). The Mac needs <see cref="MacKeyPolicy"/>.</summary>
    public static bool Allows(RelayPlatform platform, ReadOnlySpan<byte> attestationObject) => platform switch
    {
        RelayPlatform.Ios => true,
        RelayPlatform.MacOs => MacKeyPolicy.Satisfied(attestationObject),
        _ => false,
    };
}

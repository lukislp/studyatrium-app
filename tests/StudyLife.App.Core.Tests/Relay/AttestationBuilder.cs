using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>Synthetic attestation objects for the key-policy tests: a CBOR object around a self-signed leaf
/// certificate with the extensions the test asks for. Nothing here is a real attestation.</summary>
internal static class AttestationBuilder
{
    /// <summary>The extension value as macOS writes it: SEQUENCE { [3] EXPLICIT { OCTET STRING } }.</summary>
    public static byte[] ExtensionValue(byte[] blob)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3)))
            writer.WriteOctetString(blob);
        return writer.Encode();
    }

    public static readonly byte[] AppleBlob = Convert.FromBase64String(MacKeyPolicy.ExpectedBlobBase64);

    /// <summary>An attestation object whose leaf has Apple's blob once.</summary>
    public static byte[] Passing() => Object(Leaf((MacKeyPolicy.AclBlobOid, ExtensionValue(AppleBlob))));

    /// <summary>An attestation object whose leaf has the given extensions (oid, raw value).</summary>
    public static byte[] Object(byte[] leaf) => Object("apple-appattest", AuthData(), [leaf, Leaf()]);

    public static byte[] Leaf(params (string Oid, byte[] Value)[] extensions)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256);
        foreach (var (oid, value) in extensions)
            request.CertificateExtensions.Add(new X509Extension(new Oid(oid), value, critical: false));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return certificate.RawData;
    }

    /// <summary>A leaf that carries <paramref name="oid"/> twice: .NET refuses to build that, so a second
    /// extension with the neighbouring OID (last arc + 1) is written and its OID bytes are changed to match.
    /// The signature no longer fits, which nothing in the policy looks at.</summary>
    public static byte[] LeafWithTheExtensionTwice(string oid, byte[] value)
    {
        var arcs = oid.Split('.');
        var neighbour = string.Join('.', arcs[..^1]) + "." + (int.Parse(arcs[^1], System.Globalization.CultureInfo.InvariantCulture) + 1);
        var certificate = Leaf((oid, value), (neighbour, value));
        var from = EncodedOid(neighbour);
        var to = EncodedOid(oid);
        var at = certificate.AsSpan().IndexOf(from);
        Assert.True(at > 0, "the neighbouring OID is in the certificate");
        to.CopyTo(certificate, at);
        return certificate;
    }

    private static byte[] EncodedOid(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        return writer.Encode();
    }

    public static byte[] AuthData() => new byte[37 + 16 + 2 + 4];

    /// <summary>A small CBOR encoder for the attestation object's shape.</summary>
    public static byte[] Object(string format, byte[] authData, byte[][] certificates)
    {
        var output = new List<byte>();
        Head(output, 5, 3);
        Text(output, "fmt"); Text(output, format);
        Text(output, "attStmt");
        Head(output, 5, 2);
        Text(output, "x5c");
        Head(output, 4, certificates.Length);
        foreach (var certificate in certificates)
            Bytes(output, certificate);
        Text(output, "receipt"); Bytes(output, [9, 9, 9]);
        Text(output, "authData"); Bytes(output, authData);
        return [.. output];
    }

    private static void Text(List<byte> output, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Head(output, 3, bytes.Length);
        output.AddRange(bytes);
    }

    private static void Bytes(List<byte> output, byte[] value)
    {
        Head(output, 2, value.Length);
        output.AddRange(value);
    }

    private static void Head(List<byte> output, int major, int length)
    {
        var type = (byte)(major << 5);
        if (length < 24) output.Add((byte)(type | length));
        else if (length < 256) { output.Add((byte)(type | 24)); output.Add((byte)length); }
        else { output.Add((byte)(type | 25)); output.Add((byte)(length >> 8)); output.Add((byte)length); }
    }
}

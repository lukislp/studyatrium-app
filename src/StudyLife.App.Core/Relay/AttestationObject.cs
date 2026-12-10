using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>How an attestation's AAGUID reads: the string Apple puts there names the App Attest environment.</summary>
public enum AaguidKind
{
    /// <summary><c>appattest</c> followed by seven zero bytes: the production environment.</summary>
    Production,

    /// <summary><c>appattestdevelop</c>: the development environment.</summary>
    Development,

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>What the Mac Catalyst App Attest test reads out of an attestation object. Nothing here is secret.</summary>
/// <param name="ObjectBytes">The size of the whole CBOR attestation object.</param>
/// <param name="Format">The <c>fmt</c> value (<c>apple-appattest</c> on a genuine one).</param>
/// <param name="CertificateCount">The length of <c>attStmt.x5c</c>.</param>
/// <param name="HasAclBlob">True when the leaf certificate has the extension <see cref="AttestationObject.AclBlobOid"/>.</param>
/// <param name="AclBlobHex">The extension's value as lower-case hex; null when there is none.</param>
/// <param name="Aaguid">The 16 AAGUID bytes of the authenticator data as text (printable bytes as characters,
/// the rest as <c>\0</c> or <c>\xNN</c>).</param>
/// <param name="AaguidKind">Production, development or other.</param>
public sealed record AttestationFacts(
    int ObjectBytes,
    string Format,
    int CertificateCount,
    bool HasAclBlob,
    string? AclBlobHex,
    string Aaguid,
    AaguidKind AaguidKind);

/// <summary>
/// Reads the three facts the test needs from an App Attest attestation object, without checking anything
/// cryptographically (the relay does that; this is a diagnostic). The object is CBOR:
/// <c>{ "fmt": text, "attStmt": { "x5c": [leaf, intermediate], "receipt": bytes }, "authData": bytes }</c>,
/// and <c>authData</c> is <c>rpIdHash(32) flags(1) signCount(4) aaguid(16) ...</c>.
/// </summary>
public static class AttestationObject
{
    /// <summary>The extension that carries the access-control blob in the leaf certificate of a macOS
    /// attestation (WWDC26 session 201).</summary>
    public const string AclBlobOid = "1.2.840.113635.100.8.6";

    private const int AaguidOffset = 37;
    private const int AaguidLength = 16;
    private const int MaxDepth = 8;

    private static readonly byte[] ProductionAaguid = [.. "appattest"u8, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] DevelopmentAaguid = "appattestdevelop"u8.ToArray();

    /// <summary>Parses the object.</summary>
    /// <exception cref="FormatException">The bytes are not an attestation object of the expected shape.</exception>
    public static AttestationFacts Parse(ReadOnlySpan<byte> attestation)
    {
        var position = 0;
        object? root;
        try
        {
            root = ReadItem(attestation, ref position, depth: 0);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new FormatException("The attestation object is cut off.", ex);
        }

        if (root is not Dictionary<string, object?> top)
            throw new FormatException("The attestation object is not a CBOR map.");
        var format = top.GetValueOrDefault("fmt") as string ?? "";
        if (top.GetValueOrDefault("authData") is not byte[] authData || authData.Length < AaguidOffset + AaguidLength)
            throw new FormatException("authData is missing or too short.");
        if (top.GetValueOrDefault("attStmt") is not Dictionary<string, object?> statement
            || statement.GetValueOrDefault("x5c") is not List<object?> chain
            || chain.Count == 0
            || chain[0] is not byte[] leafBytes)
            throw new FormatException("attStmt.x5c is missing or empty.");

        var aaguid = authData.AsSpan(AaguidOffset, AaguidLength);
        string? blob = null;
        try
        {
            using var leaf = X509CertificateLoader.LoadCertificate(leafBytes);
            foreach (var extension in leaf.Extensions)
            {
                if (extension.Oid?.Value == AclBlobOid)
                {
                    blob = Convert.ToHexStringLower(extension.RawData);
                    break;
                }
            }
        }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            throw new FormatException("The leaf certificate cannot be read.", ex);
        }

        return new AttestationFacts(
            attestation.Length,
            format,
            chain.Count,
            blob is not null,
            blob,
            AaguidText(aaguid),
            aaguid.SequenceEqual(ProductionAaguid) ? AaguidKind.Production
                : aaguid.SequenceEqual(DevelopmentAaguid) ? AaguidKind.Development
                : AaguidKind.Other);
    }

    private static string AaguidText(ReadOnlySpan<byte> aaguid)
    {
        var text = new StringBuilder(AaguidLength);
        foreach (var b in aaguid)
        {
            if (b == 0) text.Append("\\0");
            else if (b is >= 0x20 and < 0x7F) text.Append((char)b);
            else text.Append("\\x").Append(b.ToString("x2"));
        }
        return text.ToString();
    }

    // A reader for the part of CBOR (RFC 8949) an attestation object uses: definite lengths only.
    // Maps become dictionaries with text keys (an integer key is written as its decimal text).
    private static object? ReadItem(ReadOnlySpan<byte> data, ref int position, int depth)
    {
        if (depth > MaxDepth)
            throw new FormatException("The CBOR nests too deeply.");
        var initial = data[position++];
        var major = initial >> 5;
        var info = initial & 0x1F;
        if (major == 7)
        {
            // false, true, null, undefined carry no payload; floats are not used here.
            return info is 20 or 21 or 22 or 23 ? null : throw new FormatException("Unsupported CBOR simple value.");
        }

        var argument = ReadArgument(data, ref position, info);
        return major switch
        {
            0 => argument,
            1 => -1 - argument,
            2 => ReadBytes(data, ref position, argument),
            3 => Encoding.UTF8.GetString(ReadBytes(data, ref position, argument)),
            4 => ReadArray(data, ref position, argument, depth),
            5 => ReadMap(data, ref position, argument, depth),
            // Tags (6) are not part of an attestation object.
            _ => throw new FormatException("Unsupported CBOR item."),
        };
    }

    private static byte[] ReadBytes(ReadOnlySpan<byte> data, ref int position, long argument)
    {
        var length = CheckedLength(argument, data.Length - position);
        var bytes = data.Slice(position, length).ToArray();
        position += length;
        return bytes;
    }

    private static List<object?> ReadArray(ReadOnlySpan<byte> data, ref int position, long argument, int depth)
    {
        var count = CheckedLength(argument, data.Length - position);
        var items = new List<object?>(count);
        for (var i = 0; i < count; i++)
            items.Add(ReadItem(data, ref position, depth + 1));
        return items;
    }

    private static Dictionary<string, object?> ReadMap(ReadOnlySpan<byte> data, ref int position, long argument, int depth)
    {
        var count = CheckedLength(argument, (data.Length - position) / 2);
        var map = new Dictionary<string, object?>(count, StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var key = ReadItem(data, ref position, depth + 1);
            var name = key as string ?? Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            map[name] = ReadItem(data, ref position, depth + 1);
        }
        return map;
    }

    private static long ReadArgument(ReadOnlySpan<byte> data, ref int position, int info)
    {
        if (info < 24)
            return info;
        var width = info switch
        {
            24 => 1,
            25 => 2,
            26 => 4,
            27 => 8,
            _ => throw new FormatException("Unsupported CBOR length (indefinite)."),
        };
        if (data.Length - position < width)
            throw new FormatException("The attestation object is cut off.");
        ulong value = 0;
        for (var i = 0; i < width; i++)
            value = (value << 8) | data[position++];
        return value > long.MaxValue ? throw new FormatException("A CBOR number is too large.") : (long)value;
    }

    private static int CheckedLength(long length, int available) =>
        length < 0 || length > available ? throw new FormatException("The attestation object is cut off.") : (int)length;
}

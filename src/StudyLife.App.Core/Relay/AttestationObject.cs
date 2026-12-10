using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// Reads the leaf certificate out of an App Attest attestation object, without checking anything
/// cryptographically (the relay does that). The object is CBOR:
/// <c>{ "fmt": text, "attStmt": { "x5c": [leaf, intermediate], "receipt": bytes }, "authData": bytes }</c>.
/// Definite lengths only, as Apple writes it.
/// </summary>
public static class AttestationObject
{
    private const int MaxDepth = 8;

    /// <summary>The first certificate of <c>attStmt.x5c</c>: the one Apple issued for the attested key.</summary>
    /// <exception cref="FormatException">The bytes are not an attestation object of the expected shape.</exception>
    public static byte[] LeafCertificate(ReadOnlySpan<byte> attestation)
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
        if (top.GetValueOrDefault("attStmt") is not Dictionary<string, object?> statement
            || statement.GetValueOrDefault("x5c") is not List<object?> chain
            || chain.Count == 0
            || chain[0] is not byte[] leaf)
            throw new FormatException("attStmt.x5c is missing or empty.");
        return leaf;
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

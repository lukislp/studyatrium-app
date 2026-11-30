namespace StudyLife.App.Core.Relay;

/// <summary>
/// The <c>b64</c> of the relay contract (relay.v1, section 1): base64url without padding, where one
/// byte sequence has exactly one spelling. The decoder refuses <c>=</c>, <c>+</c>, <c>/</c>, whitespace,
/// line breaks and a last character whose unused bits are not zero. The decoders of the class library
/// skip some of these silently, which is why this one exists.
/// </summary>
public static class StrictBase64Url
{
    public static string Encode(ReadOnlySpan<byte> bytes) => System.Buffers.Text.Base64Url.EncodeToString(bytes);

    /// <summary>False for anything that is not the one spelling of some byte sequence. An empty text is
    /// the empty sequence; callers check the length they need.</summary>
    public static bool TryDecode(ReadOnlySpan<char> text, out byte[] bytes)
    {
        bytes = [];
        var rest = text.Length % 4;
        if (rest == 1)
            return false;

        var decoded = new byte[text.Length / 4 * 3 + (rest == 0 ? 0 : rest - 1)];
        var pending = 0;
        var pendingBits = 0;
        var at = 0;
        foreach (var character in text)
        {
            var sextet = Sextet(character);
            if (sextet < 0)
                return false;
            pending = (pending << 6) | sextet;
            pendingBits += 6;
            if (pendingBits < 8)
                continue;
            pendingBits -= 8;
            decoded[at++] = (byte)(pending >> pendingBits);
            pending &= (1 << pendingBits) - 1;
        }

        // What is left are the unused bits of the last character: a second spelling when not zero.
        if (pending != 0)
            return false;
        bytes = decoded;
        return true;
    }

    /// <summary>Decodes a text that must hold exactly <paramref name="length"/> bytes.</summary>
    public static bool TryDecodeExact(ReadOnlySpan<char> text, int length, out byte[] bytes) =>
        TryDecode(text, out bytes) && bytes.Length == length;

    private static int Sextet(char character) => character switch
    {
        >= 'A' and <= 'Z' => character - 'A',
        >= 'a' and <= 'z' => character - 'a' + 26,
        >= '0' and <= '9' => character - '0' + 52,
        '-' => 62,
        '_' => 63,
        _ => -1,
    };
}

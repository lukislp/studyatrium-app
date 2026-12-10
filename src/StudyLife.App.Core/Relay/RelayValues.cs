using System.Security.Cryptography;

namespace StudyLife.App.Core.Relay;

/// <summary>The push types a device can ask for (relay.v1, section 4.1).</summary>
public enum PushType
{
    Alert,
    Background,
    LiveActivity,
}

/// <summary>The environment of the device's push token (relay.v1, section 4.1).</summary>
public enum PushEnvironment
{
    Production,
    Development,
}

/// <summary>The platforms of the relay contract: the <c>platform</c> member of a registration.</summary>
public enum RelayPlatform
{
    /// <summary>iPhone and iPad.</summary>
    Ios,

    /// <summary>The Mac (the app runs there as Mac Catalyst).</summary>
    MacOs,
}

/// <summary>The names the contract writes for the app's own terms.</summary>
public static class RelayNames
{
    public static string? WireName(this RelayPlatform platform) => platform switch
    {
        RelayPlatform.Ios => "ios",
        RelayPlatform.MacOs => "macos",
        _ => null,
    };

    /// <summary>
    /// True when a device of this platform may ask for this push type. Live Activities exist on iOS only; the
    /// Mac never asks for them. An unknown platform allows nothing.
    /// </summary>
    public static bool Allows(this RelayPlatform platform, PushType type) => platform switch
    {
        RelayPlatform.Ios => true,
        RelayPlatform.MacOs => type != PushType.LiveActivity,
        _ => false,
    };

    public static string? WireName(this PushType type) => type switch
    {
        PushType.Alert => "alert",
        PushType.Background => "background",
        PushType.LiveActivity => "liveactivity",
        _ => null,
    };

    public static string? WireName(this PushEnvironment environment) => environment switch
    {
        PushEnvironment.Production => "production",
        PushEnvironment.Development => "development",
        _ => null,
    };

    /// <summary>1 to 63 characters of <c>a-z</c>, <c>0-9</c>, <c>-</c>; not starting with <c>-</c>.</summary>
    public static bool IsAppId(string? text) =>
        text is { Length: >= 1 and <= 63 }
        && text[0] != '-'
        && text.AsSpan().IndexOfAnyExcept(AppIdCharacters) < 0;

    /// <summary>A <c>kid</c>: 1 to <paramref name="maxLength"/> characters of <c>A-Z a-z 0-9 _ -</c>.</summary>
    internal static bool IsKeyId(ReadOnlySpan<char> text, int maxLength) =>
        text.Length >= 1 && text.Length <= maxLength && text.IndexOfAnyExcept(KeyIdCharacters) < 0;

    internal static bool IsBase64UrlText(ReadOnlySpan<char> text) =>
        text.Length >= 1 && text.IndexOfAnyExcept(KeyIdCharacters) < 0;

    private static readonly System.Buffers.SearchValues<char> AppIdCharacters =
        System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-");

    private static readonly System.Buffers.SearchValues<char> KeyIdCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-");
}

/// <summary>
/// The identity of the app's server: <c>b64(SHA-256(server public key))</c>, 43 characters. It is the one
/// thing about the relay the app takes from its server. The relay's host is never taken from a server.
/// </summary>
public sealed record ServerId
{
    private ServerId(string value) => Value = value;

    public string Value { get; }

    public static ServerId? Parse(string? text) =>
        text is { Length: 43 } && StrictBase64Url.TryDecodeExact(text, 32, out _) ? new ServerId(text) : null;
}

/// <summary>
/// The device's push token: hexadecimal, 32 to 200 characters (16 to 100 bytes), kept in lower case as the
/// relay stores it. Never printed: a token addresses one device.
/// </summary>
public sealed record PushToken
{
    private PushToken(string value) => Value = value;

    public string Value { get; }

    public static PushToken? Parse(string? hex) =>
        hex is { Length: >= 32 and <= 200 } && hex.Length % 2 == 0 && hex.AsSpan().IndexOfAnyExcept(HexCharacters) < 0
            ? new PushToken(hex.ToLowerInvariant())
            : null;

    public static PushToken? From(ReadOnlySpan<byte> token) =>
        token.Length is >= 16 and <= 100 ? new PushToken(Convert.ToHexStringLower(token)) : null;

    public override string ToString() => "PushToken(redacted)";

    private static readonly System.Buffers.SearchValues<char> HexCharacters =
        System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");
}

/// <summary>
/// A challenge as <c>POST /v1/challenge</c> issued it (relay.v1, section 3):
/// <c>c1.kid.b64(24 bytes).b64(32 bytes)</c>, at most 256 characters. The app cannot verify it (the key is
/// the relay's); it checks the syntax and then uses the string exactly as it came.
/// </summary>
public sealed record Challenge
{
    public const int MaxLength = 256;

    private Challenge(string value) => Value = value;

    public string Value { get; }

    public static Challenge? Parse(string? text)
    {
        if (text is null || text.Length > MaxLength)
            return null;
        var parts = text.Split('.');
        return parts.Length == 4
            && parts[0] == "c1"
            && RelayNames.IsKeyId(parts[1], 16)
            && StrictBase64Url.TryDecodeExact(parts[2], 24, out _)
            && StrictBase64Url.TryDecodeExact(parts[3], 32, out _)
            ? new Challenge(text)
            : null;
    }
}

/// <summary>
/// A ticket of the relay (relay.v1, section 5): <c>t1.kid.b64</c>, at most 2048 characters. Sealed by the
/// relay and opaque to everyone else, so only its outer syntax is checked. It authorises pushes to this
/// device and is never printed.
/// </summary>
public sealed record Ticket
{
    public const int MaxLength = 2048;

    private Ticket(string value) => Value = value;

    public string Value { get; }

    public static Ticket? Parse(string? text)
    {
        if (text is null || text.Length > MaxLength)
            return null;
        var parts = text.Split('.');
        return parts.Length == 3
            && parts[0] == "t1"
            && RelayNames.IsKeyId(parts[1], 16)
            && RelayNames.IsBase64UrlText(parts[2])
            ? new Ticket(text)
            : null;
    }

    public override string ToString() => "Ticket(redacted)";
}

/// <summary>
/// The key that decrypts alert content on this device (relay.v1, section 9): 32 random bytes for
/// AES-256-GCM, created by the app and named by a key id. The server of the device gets a copy, the relay
/// never does. Never printed.
/// </summary>
public sealed class ContentKey
{
    public const int KeyBytes = 32;
    public const int MaxKeyIdLength = 32;

    private readonly byte[] _key;

    private ContentKey(byte[] key, string keyId)
    {
        _key = key;
        KeyId = keyId;
    }

    public ReadOnlyMemory<byte> Key => _key;

    /// <summary>The <c>kid</c>: 1 to 32 characters of <c>A-Z a-z 0-9 _ -</c>.</summary>
    public string KeyId { get; }

    /// <summary>A new key with a random key id (16 random bytes in <c>b64</c>: 22 characters).</summary>
    public static ContentKey Create() =>
        new(RandomNumberGenerator.GetBytes(KeyBytes), StrictBase64Url.Encode(RandomNumberGenerator.GetBytes(16)));

    /// <summary>A stored key again; null when it is not a content key of the contract.</summary>
    public static ContentKey? From(ReadOnlySpan<byte> key, string? keyId) =>
        key.Length == KeyBytes && keyId is not null && RelayNames.IsKeyId(keyId, MaxKeyIdLength)
            ? new ContentKey(key.ToArray(), keyId)
            : null;

    public override string ToString() => "ContentKey(redacted)";
}

using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// Where the device keeps what belongs to its registration: two generic password items in the keychain,
/// one per account below, under one service name. Both are written with the accessibility "after first
/// unlock, this device only" and are not synchronizable.
/// <para><b>The Swift notification service extension must use the same values</b>
/// (<c>ContentKeyStorage</c> in <c>native/ios-push</c>): it reads the content key item, and only that one.
/// The content key item is in the access group named here (the App Group of the app and its extensions), the
/// registration item is in the app's default access group, where no extension reads it.</para>
/// </summary>
public static class RelayStorageContract
{
    /// <summary>The service name of both items.</summary>
    public const string Service = "app.studylife.mobile.relay";

    /// <summary>The account of the content key item (<see cref="ContentKeyItem"/>).</summary>
    public const string ContentKeyAccount = "content-key";

    /// <summary>The account of the registration item (<see cref="RegistrationStateItem"/>).</summary>
    public const string RegistrationAccount = "registration";

    /// <summary>The access group of the content key item: the App Group both bundles carry.</summary>
    public const string SharedAccessGroup = "group.app.studylife.mobile";
}

/// <summary>
/// The value of the content key item, byte for byte:
/// <c>0x01</c> (the format version), one byte N (the length of the key id, 1 to 32), N bytes key id (ASCII,
/// the syntax of a content <c>kid</c>), 32 bytes key, and nothing after them. The extension reads exactly
/// this; <c>tests/StudyLife.App.Core.Tests/Relay/Fixtures/content-key-item.json</c> holds values both sides
/// test against.
/// </summary>
public static class ContentKeyItem
{
    public const byte FormatVersion = 0x01;

    /// <summary>The longest value of the format: version, length, 32 characters key id, the key.</summary>
    public const int MaxBytes = 2 + ContentKey.MaxKeyIdLength + ContentKey.KeyBytes;

    /// <summary>The value to store. The array holds the key: the caller clears it after use.</summary>
    public static byte[] Encode(ContentKey key)
    {
        var keyId = Encoding.ASCII.GetBytes(key.KeyId);
        var value = new byte[2 + keyId.Length + ContentKey.KeyBytes];
        value[0] = FormatVersion;
        value[1] = (byte)keyId.Length;
        keyId.CopyTo(value, 2);
        key.Key.Span.CopyTo(value.AsSpan(2 + keyId.Length));
        return value;
    }

    /// <summary>The stored key, or null when the value has any other form: another version, another
    /// length, a key id of another syntax, a byte too many.</summary>
    public static ContentKey? Decode(ReadOnlySpan<byte> value)
    {
        if (value.Length < 2 || value[0] != FormatVersion)
            return null;
        int keyIdLength = value[1];
        if (keyIdLength is < 1 or > ContentKey.MaxKeyIdLength || value.Length != 2 + keyIdLength + ContentKey.KeyBytes)
            return null;

        var keyId = value.Slice(2, keyIdLength);
        // The syntax of a key id is ASCII only; a byte above 0x7F would become '?' and must not pass as one.
        if (keyId.ContainsAnyExceptInRange((byte)0x21, (byte)0x7E))
            return null;
        return ContentKey.From(value[(2 + keyIdLength)..], Encoding.ASCII.GetString(keyId));
    }
}

/// <summary>
/// The value of the registration item: one JSON object in UTF-8, written compactly with exactly these ten
/// members, in this order:
/// <code>
/// {"v":1,"ticket":"t1...","expires_at_ms":0,"obtained_at_ms":0,"device_ref":"...","key_handle":"...",
///  "server_id":"...","token":"...","env":"production","types":"alert,background"}
/// </code>
/// <c>v</c> is the format version (1). The two times are Unix milliseconds (anything finer is dropped).
/// <c>env</c> and the comma-separated <c>types</c> use the names of the relay contract. Every text value
/// has a syntax without a character JSON would escape, so the object is written as it is read.
/// <para>Reading is strict (the JSON rules of the relay contract, <see cref="StrictJson"/>): another
/// version, a member missing, unknown or twice, a value of another syntax, or more than
/// <see cref="MaxBytes"/> bytes is "no registration". Only the app reads this item (my proposal; the
/// format can change with a new version number, an older value then reads as "no registration" and the
/// device registers again).</para>
/// </summary>
public static class RegistrationStateItem
{
    public const int FormatVersion = 1;

    /// <summary>More than the longest value the format can have (a ticket of 2048 characters, a token of
    /// 200, a key handle of 256).</summary>
    public const int MaxBytes = 4096;

    /// <summary>The longest key handle the item takes.</summary>
    public const int MaxKeyHandleLength = 256;

    private const int MemberCount = 10;

    /// <summary>A key handle the item can hold: 1 to 256 characters of <c>A-Z a-z 0-9 + / = _ -</c>
    /// (base64 in either alphabet, which is what the platforms name a key with).</summary>
    public static bool IsKeyHandle(string? text) =>
        text is { Length: >= 1 and <= MaxKeyHandleLength } && text.AsSpan().IndexOfAnyExcept(KeyHandleCharacters) < 0;

    /// <summary>The value to store, or null when the state cannot be written in this format (a key handle
    /// or device reference of another syntax, an unknown environment or type). The array holds the ticket:
    /// the caller clears it after use.</summary>
    public static byte[]? Encode(DeviceRegistrationState state)
    {
        if (!IsKeyHandle(state.KeyHandle)
            || !RelayAnswers.IsDeviceRef(state.DeviceRef)
            || state.Environment.WireName() is not { } env
            || TypeList(state.Types) is not { } types)
            return null;

        var json = new StringBuilder()
            .Append("{\"v\":").Append(FormatVersion)
            .Append(",\"ticket\":\"").Append(state.Ticket.Value)
            .Append("\",\"expires_at_ms\":").Append(state.ExpiresAt.ToUnixTimeMilliseconds())
            .Append(",\"obtained_at_ms\":").Append(state.ObtainedAt.ToUnixTimeMilliseconds())
            .Append(",\"device_ref\":\"").Append(state.DeviceRef)
            .Append("\",\"key_handle\":\"").Append(state.KeyHandle)
            .Append("\",\"server_id\":\"").Append(state.ServerId.Value)
            .Append("\",\"token\":\"").Append(state.PushToken.Value)
            .Append("\",\"env\":\"").Append(env)
            .Append("\",\"types\":\"").Append(types)
            .Append("\"}");

        var bytes = Encoding.ASCII.GetBytes(json.ToString());
        return bytes.Length <= MaxBytes ? bytes : null;
    }

    /// <summary>The stored registration, or null when the value is not one of this format.</summary>
    public static DeviceRegistrationState? Decode(ReadOnlySpan<byte> value)
    {
        if (value.Length > MaxBytes || StrictJson.ReadObject(value) is not { Count: MemberCount } members)
            return null;

        if (!Integer(members, "v", out var version) || version != FormatVersion
            || !Text(members, "ticket", out var ticketText) || Ticket.Parse(ticketText) is not { } ticket
            || !Integer(members, "expires_at_ms", out var expiresAt) || !IsTime(expiresAt)
            || !Integer(members, "obtained_at_ms", out var obtainedAt) || !IsTime(obtainedAt)
            || !Text(members, "device_ref", out var deviceRef) || !RelayAnswers.IsDeviceRef(deviceRef)
            || !Text(members, "key_handle", out var keyHandle) || !IsKeyHandle(keyHandle)
            || !Text(members, "server_id", out var serverText) || ServerId.Parse(serverText) is not { } serverId
            || !Text(members, "token", out var tokenText) || PushToken.Parse(tokenText) is not { } token
            || token.Value != tokenText
            || !Text(members, "env", out var envText) || ParseEnvironment(envText) is not { } environment
            || !Text(members, "types", out var typesText) || ParseTypes(typesText) is not { } types)
            return null;

        return new DeviceRegistrationState(
            ticket,
            DateTimeOffset.FromUnixTimeMilliseconds(expiresAt),
            DateTimeOffset.FromUnixTimeMilliseconds(obtainedAt),
            deviceRef, keyHandle, serverId, token, environment, types);
    }

    private static bool Text(Dictionary<string, StrictJsonValue> members, string name, out string value)
    {
        value = "";
        return members.TryGetValue(name, out var member) && member.IsString(out value);
    }

    private static bool Integer(Dictionary<string, StrictJsonValue> members, string name, out long value)
    {
        value = 0;
        return members.TryGetValue(name, out var member) && member.IsInteger(out value);
    }

    private static bool IsTime(long unixMilliseconds) =>
        unixMilliseconds >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds()
        && unixMilliseconds <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    private static PushEnvironment? ParseEnvironment(string text)
    {
        foreach (var environment in Enum.GetValues<PushEnvironment>())
        {
            if (environment.WireName() == text)
                return environment;
        }
        return null;
    }

    private static string? TypeList(IReadOnlyList<PushType> types)
    {
        if (types.Count is < 1 or > 3 || types.Distinct().Count() != types.Count)
            return null;
        var names = new List<string>(types.Count);
        foreach (var type in types)
        {
            if (type.WireName() is not { } name)
                return null;
            names.Add(name);
        }
        return string.Join(',', names);
    }

    private static List<PushType>? ParseTypes(string text)
    {
        var types = new List<PushType>(3);
        foreach (var name in text.Split(','))
        {
            PushType? found = null;
            foreach (var type in Enum.GetValues<PushType>())
            {
                if (type.WireName() == name)
                    found = type;
            }
            if (found is not { } known || types.Contains(known) || types.Count == 3)
                return null;
            types.Add(known);
        }
        return types;
    }

    private static readonly System.Buffers.SearchValues<char> KeyHandleCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=_-");
}

/// <summary>What a call to the device's secure store came back with, as far as the stores act on it.</summary>
public enum SecureStoreAnswer
{
    /// <summary>The call did its work.</summary>
    Done,

    /// <summary>There is no such item.</summary>
    NothingStored,

    /// <summary>An item of that name exists already.</summary>
    AlreadyStored,

    /// <summary>The store could not be read or written (locked before the first unlock, no access, any
    /// other status). Never read as "nothing stored": the device would register again with a new key
    /// although its ticket is still there.</summary>
    Failed,
}

/// <summary>Reads the status of a keychain call (an <c>OSStatus</c> of the Security framework).</summary>
public static class SecureStoreStatus
{
    /// <summary><c>errSecSuccess</c>.</summary>
    public const int Success = 0;

    /// <summary><c>errSecItemNotFound</c>.</summary>
    public const int ItemNotFound = -25300;

    /// <summary><c>errSecDuplicateItem</c>.</summary>
    public const int DuplicateItem = -25299;

    public static SecureStoreAnswer Read(int status) => status switch
    {
        Success => SecureStoreAnswer.Done,
        ItemNotFound => SecureStoreAnswer.NothingStored,
        DuplicateItem => SecureStoreAnswer.AlreadyStored,
        _ => SecureStoreAnswer.Failed,
    };
}

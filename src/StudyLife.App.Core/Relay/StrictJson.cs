using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace StudyLife.App.Core.Relay;

internal enum StrictJsonKind
{
    String,
    Number,
    Boolean,
    /// <summary>An object or an array: checked, but never read by the app.</summary>
    Container,
}

/// <summary>One member of the top-level object. Not a record on purpose: a member can hold a ticket, and
/// a record would print it.</summary>
internal readonly struct StrictJsonValue(StrictJsonKind kind, string text = "", bool flag = false)
{
    /// <summary>2^53: every integer of the contract lies within +-2^53.</summary>
    private const long MaxInteger = 9007199254740992;

    public StrictJsonKind Kind { get; } = kind;

    /// <summary>The value of a string, or a number exactly as it was written.</summary>
    public string Text { get; } = text;

    public bool Flag { get; } = flag;

    public bool IsString(out string value)
    {
        value = Text;
        return Kind == StrictJsonKind.String;
    }

    /// <summary>An integer as the contract writes one: no fraction, no exponent, no <c>-0</c> (the JSON
    /// grammar already excludes leading zeros), within +-2^53.</summary>
    public bool IsInteger(out long value)
    {
        value = 0;
        return Kind == StrictJsonKind.Number && IsPlainInteger(Text, out value);
    }

    internal static bool IsPlainInteger(ReadOnlySpan<char> text, out long value)
    {
        value = 0;
        if (text.ContainsAny('.', 'e', 'E') || text is "-0" || text.Length > 17)
            return false;
        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)
            && value is >= -MaxInteger and <= MaxInteger;
    }
}

/// <summary>
/// Reads one JSON document under the rules of the relay contract (relay.v1, section 1): valid UTF-8, one
/// object and nothing after it, no key twice in one object at any depth (compared after unescaping), no
/// <c>null</c> anywhere, at most 16 levels below the top-level object, and every number without a fraction
/// or exponent a plain integer within +-2^53. Whether a member is known is the caller's rule: the result is
/// the members of the top-level object, and the caller rejects what it does not expect.
/// </summary>
internal static class StrictJson
{
    /// <summary>The top-level object is level 0; a value at level 17 or deeper is refused.</summary>
    public const int MaxLevel = 16;

    /// <summary>The members of the top-level object, or null when the document breaks a rule.</summary>
    public static Dictionary<string, StrictJsonValue>? ReadObject(ReadOnlySpan<byte> utf8)
    {
        // The reader does not look inside a string it is not asked to decode.
        if (!Utf8.IsValid(utf8))
            return null;
        try
        {
            return Read(utf8);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // A string that is no valid text once unescaped (a lone surrogate).
            return null;
        }
    }

    private static Dictionary<string, StrictJsonValue>? Read(ReadOnlySpan<byte> utf8)
    {
        // Comments and trailing commas are refused by default; data after the value throws.
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = MaxLevel + 1 });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            return null;

        var members = new Dictionary<string, StrictJsonValue>(StringComparer.Ordinal);
        var names = new Stack<HashSet<string>?>();
        names.Push(new HashSet<string>(StringComparer.Ordinal));
        var memberName = "";

        while (reader.Read())
        {
            StrictJsonValue value;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    var name = reader.GetString()!;
                    if (!names.Peek()!.Add(name))
                        return null;
                    if (reader.CurrentDepth == 1)
                        memberName = name;
                    continue;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    names.Pop();
                    continue;
                case JsonTokenType.String:
                    value = new StrictJsonValue(StrictJsonKind.String, reader.GetString()!);
                    break;
                case JsonTokenType.Number:
                    var number = Encoding.ASCII.GetString(reader.ValueSpan);
                    if (!number.AsSpan().ContainsAny('.', 'e', 'E') && !StrictJsonValue.IsPlainInteger(number, out _))
                        return null;
                    value = new StrictJsonValue(StrictJsonKind.Number, number);
                    break;
                case JsonTokenType.True or JsonTokenType.False:
                    value = new StrictJsonValue(StrictJsonKind.Boolean, flag: reader.TokenType == JsonTokenType.True);
                    break;
                case JsonTokenType.StartObject or JsonTokenType.StartArray:
                    value = new StrictJsonValue(StrictJsonKind.Container);
                    break;
                default:
                    // null, and anything the grammar has no place for.
                    return null;
            }

            // For a value, the depth is its level: the number of containers around it.
            if (reader.CurrentDepth > MaxLevel)
                return null;
            if (reader.CurrentDepth == 1)
                members[memberName] = value;
            if (reader.TokenType == JsonTokenType.StartObject)
                names.Push(new HashSet<string>(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.StartArray)
                names.Push(null);
        }

        return names.Count == 0 ? members : null;
    }
}

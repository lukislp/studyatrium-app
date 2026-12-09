using System.Security.Cryptography;
using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// The readable content of an alert after decryption (relay.v1, section 9): a title, a body or both, and
/// the id of the envelope it travelled in. What the user wrote is never printed.
/// </summary>
public sealed class AlertContent
{
    private AlertContent(string envelopeId, string? title, string? body, string? destination)
    {
        EnvelopeId = envelopeId;
        Title = title;
        Body = body;
        Destination = destination;
    }

    public string EnvelopeId { get; }
    public string? Title { get; }
    public string? Body { get; }

    /// <summary>The destination name (<c>dest</c>) the content carries, or null when there is none or it is not a
    /// valid name (<see cref="IsDestination"/>). A name, never a URL; which page it leads to is the app's
    /// decision (<see cref="AppEntryRouter.FromNotificationTap"/>).</summary>
    public string? Destination { get; }

    /// <summary>
    /// Authenticates and decrypts <paramref name="e"/> (<c>b64(nonce || ciphertext || tag)</c>, AES-256-GCM,
    /// additional data <c>app_id 0x00 type 0x00 kid</c>) and then reads the padded plaintext. Null when
    /// anything fails; it never says what. A reader refuses a plaintext without an envelope id, without
    /// title and body, with a member of the wrong type or one that breaks the JSON rules of section 1, and
    /// ignores members it does not know.
    /// </summary>
    public static AlertContent? Open(ContentKey key, string appId, PushType type, string? e)
    {
        const int nonceBytes = 12;
        const int tagBytes = 16;
        if (e is null || type.WireName() is not { } typeName || !RelayNames.IsAppId(appId))
            return null;
        if (!StrictBase64Url.TryDecode(e, out var blob) || blob.Length <= nonceBytes + tagBytes)
            return null;

        var plaintext = new byte[blob.Length - nonceBytes - tagBytes];
        try
        {
            using var gcm = new AesGcm(key.Key.Span, tagBytes);
            gcm.Decrypt(
                blob.AsSpan(0, nonceBytes),
                blob.AsSpan(nonceBytes, plaintext.Length),
                blob.AsSpan(blob.Length - tagBytes),
                plaintext,
                Encoding.UTF8.GetBytes(appId + '\0' + typeName + '\0' + key.KeyId));
            return Read(plaintext);
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static AlertContent? Read(ReadOnlySpan<byte> plaintext)
    {
        if (StrictJson.ReadObject(plaintext) is not { } members)
            return null;
        // The id of an envelope: b64 of exactly 16 bytes, 22 characters.
        if (!members.TryGetValue("id", out var id) || !id.IsString(out var envelopeId)
            || envelopeId.Length != 22 || !StrictBase64Url.TryDecodeExact(envelopeId, 16, out _))
            return null;

        string? title = null;
        string? body = null;
        if (members.TryGetValue("title", out var titleMember) && !titleMember.IsString(out title))
            return null;
        if (members.TryGetValue("body", out var bodyMember) && !bodyMember.IsString(out body))
            return null;
        if (!members.ContainsKey("title") && !members.ContainsKey("body"))
            return null;
        // An optional destination name. One of another type or syntax is ignored: it never refuses the alert.
        string? destination = null;
        if (members.TryGetValue("dest", out var destMember) && destMember.IsString(out var name) && IsDestination(name))
            destination = name;
        return new AlertContent(envelopeId, title, body, destination);
    }

    /// <summary>The syntax of a destination name (relay.v1, section 9): 1 to 32 characters of <c>a-z</c>,
    /// <c>0-9</c> and <c>-</c>, starting with a letter.</summary>
    private static bool IsDestination(string text) =>
        text.Length is >= 1 and <= 32 && text[0] is >= 'a' and <= 'z'
        && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}

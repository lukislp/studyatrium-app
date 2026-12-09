using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>Opening alert content (relay.v1, section 9) against content.json.</summary>
public class AlertContentTests
{
    private const string EnvelopeId = "NSjm9jdBGmHpPHmC2NbhCg";

    public static TheoryData<string> Names(string list) => [.. Vectors.Names("content.json", list)];

    public static TheoryData<string> Encrypted => Names("encrypt");
    public static TheoryData<string> NotAuthentic => Names("decrypt_fail");
    public static TheoryData<string> NotReadable => Names("reader_reject");

    private static AlertContent? Open(JsonElement vector)
    {
        var key = ContentKey.From(Convert.FromHexString(vector.Text("key_hex")), vector.Text("kid"))!;
        var type = Enum.GetValues<PushType>().Single(t => t.WireName() == vector.Text("type"));
        return AlertContent.Open(key, vector.Text("app_id"), type, vector.Text("e"));
    }

    [Theory]
    [MemberData(nameof(Encrypted))]
    public void AContentOfTheVectors_OpensToItsTitleBodyAndEnvelopeId(string name)
    {
        var vector = Vectors.Case("content.json", "encrypt", name);
        using var plaintext = JsonDocument.Parse(vector.Text("plaintext_json"));

        var content = Open(vector)!;

        Assert.Equal(plaintext.RootElement.Text("id"), content.EnvelopeId);
        Assert.Equal(plaintext.RootElement.TextOrNull("title"), content.Title);
        Assert.Equal(plaintext.RootElement.TextOrNull("body"), content.Body);
    }

    [Theory]
    [MemberData(nameof(NotAuthentic))]
    public void AContentThatDoesNotAuthenticate_DoesNotOpen(string name) =>
        Assert.Null(Open(Vectors.Case("content.json", "decrypt_fail", name)));

    [Theory]
    [MemberData(nameof(NotReadable))]
    public void AnAuthenticContentOfAnotherLayout_IsRefused(string name)
    {
        var vector = Vectors.Case("content.json", "reader_reject", name);

        Assert.Null(Open(vector));
        // The refusal is the reader's: the same ciphertext decrypts to the plaintext the vector names.
        Assert.Equal(vector.Text("plaintext_json").PadRight(vector.GetProperty("padded_length").GetInt32()), Decrypt(vector));
    }

    [Fact]
    public void TheVectors_CoverEveryList()
    {
        Assert.Equal(7, Encrypted.Count);
        Assert.Equal(5, NotAuthentic.Count);
        Assert.Equal(9, NotReadable.Count);
    }

    // The JSON rules of section 1 below the top level, which no answer of the relay reaches --------

    private static readonly ContentKey Key = ContentKey.From(Convert.FromHexString(Vectors.Load("keys.json").Text("content_key_hex")), "c1")!;

    private static string Seal(byte[] plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var gcm = new AesGcm(Key.Key.Span, 16);
        gcm.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes("example-app\0alert\0c1"));
        return StrictBase64Url.Encode([.. nonce, .. ciphertext, .. tag]);
    }

    private static AlertContent? OpenSealed(string plaintext) =>
        AlertContent.Open(Key, "example-app", PushType.Alert, Seal(Encoding.UTF8.GetBytes(plaintext)));

    private static string Decrypt(JsonElement vector)
    {
        var blob = Vectors.LenientBase64Url(vector.Text("e"));
        var plaintext = new byte[blob.Length - 28];
        using var gcm = new AesGcm(Convert.FromHexString(vector.Text("key_hex")), 16);
        gcm.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(12, plaintext.Length), blob.AsSpan(blob.Length - 16), plaintext,
            Encoding.UTF8.GetBytes($"{vector.Text("app_id")}\0{vector.Text("type")}\0{vector.Text("kid")}"));
        return Encoding.UTF8.GetString(plaintext);
    }

    private static string Nested(int containers) =>
        string.Concat(Enumerable.Repeat("{\"a\":", containers)) + "1" + new string('}', containers);

    [Fact]
    public void ASealedContent_OpensAndUnknownMembersAreIgnored()
    {
        var content = OpenSealed("""{"body":"B","future":{"x":[1,2.5,true,"s",{"y":{}}]},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}   """)!;

        Assert.Equal(("T", "B", EnvelopeId), (content.Title, content.Body, content.EnvelopeId));
    }

    [Theory]
    [InlineData("""{"future":{"x":1,"x":2},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"future":[{"x":1,"x":2}],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"future":{"x":null},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"future":[null],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"future":-0,"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"future":[9007199254740993],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")]
    [InlineData("""{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"} {}""")]
    [InlineData("""{"id":"NSjm9jdBGmHpPHmC2NbhCh","title":"T"}""")]
    [InlineData("""{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":{"text":"T"}}""")]
    [InlineData("""{"id":"NSjm9jdBGmHpPHmC2NbhCg","Title":"T"}""")]
    public void ABrokenJsonRuleAtAnyDepth_IsRefused(string plaintext) => Assert.Null(OpenSealed(plaintext));

    [Fact]
    public void TheSameNameInTwoDifferentObjects_IsNoDuplicate() =>
        Assert.NotNull(OpenSealed("""{"a":{"x":1},"b":{"x":1},"c":[{"x":1},{"x":1}],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"""));

    [Fact]
    public void AValueAtLevel16_IsRead_AndOneAtLevel17IsRefused()
    {
        // "future" sits at level 1; n containers below it put the innermost value at level n + 1.
        string Content(int containers) => $$"""{"future":{{Nested(containers)}},"id":"{{EnvelopeId}}","title":"T"}""";

        Assert.NotNull(OpenSealed(Content(15)));
        Assert.Null(OpenSealed(Content(16)));
        Assert.Null(OpenSealed(Content(40)));
    }

    [Fact]
    public void InvalidUtf8InsideAnAuthenticPlaintext_IsRefused()
    {
        byte[] plaintext = [.. "{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\""u8, 0xC3, 0x28, .. "\"}"u8];

        Assert.Null(AlertContent.Open(Key, "example-app", PushType.Alert, Seal(plaintext)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AAAA")]
    [InlineData("not base64url!")]
    public void SomethingThatIsNoCiphertext_DoesNotOpen(string? e) =>
        Assert.Null(AlertContent.Open(Key, "example-app", PushType.Alert, e));

    [Theory]
    [InlineData("focus")]
    [InlineData("calendar")]
    [InlineData("courses")]
    [InlineData("stats")]
    [InlineData("a")]
    [InlineData("a-1")]
    [InlineData("abcdefghijklmnopqrstuvwxyz012345")]
    public void AValidDestination_IsRead(string destination) =>
        Assert.Equal(destination, OpenSealed($$"""{"dest":"{{destination}}","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")!.Destination);

    [Fact]
    public void AContentWithoutADestination_HasNone() =>
        Assert.Null(OpenSealed("""{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""")!.Destination);

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"Focus\"")]
    [InlineData("\"1focus\"")]
    [InlineData("\"-focus\"")]
    [InlineData("\"focus_timer\"")]
    [InlineData("\"focus timer\"")]
    [InlineData("\"/focus\"")]
    [InlineData("\"https://example.com\"")]
    [InlineData("\"abcdefghijklmnopqrstuvwxyz0123456\"")]
    [InlineData("\"f\\u00f6cus\"")]
    [InlineData("null")]
    [InlineData("7")]
    [InlineData("true")]
    [InlineData("[\"focus\"]")]
    [InlineData("{\"x\":1}")]
    public void AnInvalidDestination_IsIgnoredAndTheAlertStillOpens(string member)
    {
        var content = OpenSealed($$"""{"body":"B","dest":{{member}},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}""");

        // A null inside an object breaks the JSON rules of section 1 and refuses the whole content.
        if (member == "null")
        {
            Assert.Null(content);
            return;
        }

        Assert.NotNull(content);
        Assert.Null(content.Destination);
        Assert.Equal(("T", "B"), (content.Title, content.Body));
    }

    [Fact]
    public void ACiphertextWithoutPlaintext_DoesNotOpen() =>
        Assert.Null(AlertContent.Open(Key, "example-app", PushType.Alert, Seal([])));
}

using System.Security.Cryptography;
using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

public class StrictBase64UrlTests
{
    [Theory]
    [InlineData("server_a")]
    [InlineData("server_b")]
    public void AServerId_IsTheEncodedHashOfTheDecodedPublicKey(string server)
    {
        var keys = Vectors.Load("keys.json").GetProperty(server);

        Assert.True(StrictBase64Url.TryDecodeExact(keys.Text("public_b64"), 32, out var publicKey));
        Assert.Equal(keys.Text("server_id"), StrictBase64Url.Encode(SHA256.HashData(publicKey)));
        Assert.Equal(keys.Text("public_b64"), StrictBase64Url.Encode(publicKey));
    }

    [Theory]
    [InlineData("first_registration")]
    [InlineData("renewal")]
    [InlineData("request_bytes_are_kept_exactly")]
    public void ARequest_DecodesToItsExactBytesAndEncodesBack(string name)
    {
        var vector = Vectors.Case("register_request.json", "parse", name);

        Assert.True(StrictBase64Url.TryDecode(vector.Text("request_b64"), out var bytes));
        Assert.Equal(vector.Text("request_text").Utf8(), bytes);
        Assert.Equal(vector.Text("request_b64"), StrictBase64Url.Encode(bytes));
    }

    /// <summary>The spellings other decoders take silently (register_request.json).</summary>
    [Theory]
    [InlineData("request_standard_alphabet")]
    [InlineData("request_padded")]
    [InlineData("request_line_feed_inside")]
    [InlineData("request_trailing_bits")]
    public void ASecondSpelling_IsRefused(string name)
    {
        var body = Vectors.Case("register_request.json", "parse", name).Text("body");
        using var wrapper = JsonDocument.Parse(body);

        Assert.False(StrictBase64Url.TryDecode(wrapper.RootElement.Text("request"), out _));
    }

    [Theory]
    [InlineData("=")]
    [InlineData("AA==")]
    [InlineData("AAA=")]
    [InlineData("AA+A")]
    [InlineData("AA/A")]
    [InlineData("AA A")]
    [InlineData("AAAA\r\n")]
    [InlineData("AAAA\t")]
    [InlineData("A")]
    [InlineData("AAAAA")]
    [InlineData("AB")]
    [InlineData("AAB")]
    [InlineData("AÄ")]
    public void OtherCharactersLengthsAndTrailingBits_AreRefused(string text) =>
        Assert.False(StrictBase64Url.TryDecode(text, out _));

    [Fact]
    public void EveryLength_RoundTrips()
    {
        for (var length = 0; length <= 64; length++)
        {
            var bytes = RandomNumberGenerator.GetBytes(length);
            var text = StrictBase64Url.Encode(bytes);

            Assert.DoesNotContain('=', text);
            Assert.True(StrictBase64Url.TryDecode(text, out var decoded));
            Assert.Equal(bytes, decoded);
        }
    }

    [Fact]
    public void AnExactLength_IsEnforced()
    {
        Assert.True(StrictBase64Url.TryDecodeExact("AAAA", 3, out _));
        Assert.False(StrictBase64Url.TryDecodeExact("AAAA", 4, out _));
        Assert.False(StrictBase64Url.TryDecodeExact("", 1, out _));
    }
}

using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

public class RelayValuesTests
{
    /// <summary>challenge.json: the app has no key, so of the relay's four checks it can make the first
    /// (the syntax). A challenge is refused exactly when the vector says "malformed".</summary>
    [Fact]
    public void AChallenge_IsAcceptedByItsSyntaxAlone()
    {
        var cases = Vectors.Cases("challenge.json", "verify").ToList();
        Assert.Contains(cases, c => c.Text("expect") == "malformed");
        Assert.Contains(cases, c => c.Text("expect") == "expired");

        foreach (var vector in cases)
        {
            var challenge = Challenge.Parse(vector.Text("challenge"));

            Assert.True(vector.Text("expect") == "malformed" == challenge is null, vector.Text("name"));
            if (challenge is not null)
                Assert.Equal(vector.Text("challenge"), challenge.Value);
        }
    }

    [Fact]
    public void AnIssuedChallenge_IsKeptExactlyAsItCame()
    {
        var issued = Vectors.Cases("challenge.json", "issue").Single().Text("expect_challenge");

        Assert.Equal(issued, Challenge.Parse(issued)!.Value);
    }

    [Fact]
    public void AChallengeOverTheLengthLimit_IsRefused()
    {
        var issued = Vectors.Cases("challenge.json", "issue").Single().Text("expect_challenge");
        var parts = issued.Split('.');

        Assert.NotNull(Challenge.Parse($"c1.{new string('k', 16)}.{parts[2]}.{parts[3]}"));
        Assert.Null(Challenge.Parse($"c1.{new string('k', 17)}.{parts[2]}.{parts[3]}"));
        Assert.Null(Challenge.Parse(issued + new string('A', Challenge.MaxLength)));
        Assert.Null(Challenge.Parse(null));
    }

    [Theory]
    [InlineData("server_a")]
    [InlineData("server_b")]
    public void AServerIdOfTheVectors_IsAccepted(string server)
    {
        var id = Vectors.Load("keys.json").GetProperty(server).Text("server_id");

        Assert.Equal(id, ServerId.Parse(id)!.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWl")]
    [InlineData("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlEA")]
    [InlineData("Tqou6XMa6y77rsqe7EWjVhpO+b7hvUPYPMshO0bUWlE")]
    [InlineData("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlF")]
    [InlineData("https://push.example.test")]
    public void AnythingElse_IsNoServerId(string? text) => Assert.Null(ServerId.Parse(text));

    [Fact]
    public void APushToken_IsHexOf16To100BytesInLowerCase()
    {
        Assert.Equal(new string('a', 32), PushToken.Parse(new string('A', 32))!.Value);
        Assert.NotNull(PushToken.Parse(new string('0', 200)));
        Assert.Null(PushToken.Parse(new string('0', 30)));
        Assert.Null(PushToken.Parse(new string('0', 33)));
        Assert.Null(PushToken.Parse(new string('0', 202)));
        Assert.Null(PushToken.Parse(new string('z', 32)));
        Assert.Null(PushToken.Parse(null));

        Assert.Equal("00ff" + new string('0', 28), PushToken.From([0x00, 0xFF, .. new byte[14]])!.Value);
        Assert.Null(PushToken.From(new byte[15]));
        Assert.Null(PushToken.From(new byte[101]));
    }

    [Fact]
    public void ATicket_IsCheckedByItsOuterSyntaxOnly()
    {
        var ticket = Vectors.Case("registration.json", "parse", "valid_renewal").GetProperty("registration").Text("ticket");

        Assert.Equal(ticket, Ticket.Parse(ticket)!.Value);
        Assert.NotNull(Ticket.Parse("t1.k1." + new string('A', Ticket.MaxLength - 6)));
        Assert.Null(Ticket.Parse("t1.k1." + new string('A', Ticket.MaxLength - 5)));
        Assert.Null(Ticket.Parse("hello"));
        Assert.Null(Ticket.Parse("t2.k1.AAAA"));
        Assert.Null(Ticket.Parse("t1..AAAA"));
        Assert.Null(Ticket.Parse("t1.k1."));
        Assert.Null(Ticket.Parse("t1.k1.AA+A"));
        Assert.Null(Ticket.Parse("t1.k1.AAAA.AAAA"));
        Assert.Null(Ticket.Parse("t1.a-kid-of-17-chars.AAAA"));
        Assert.Null(Ticket.Parse(null));
    }

    [Fact]
    public void ANewContentKey_Is32RandomBytesWithAKeyIdOfTheContract()
    {
        var first = ContentKey.Create();
        var second = ContentKey.Create();

        Assert.Equal(ContentKey.KeyBytes, first.Key.Length);
        Assert.Matches("^[A-Za-z0-9_-]{1,32}$", first.KeyId);
        Assert.NotEqual(first.KeyId, second.KeyId);
        Assert.False(first.Key.Span.SequenceEqual(second.Key.Span));
    }

    [Fact]
    public void AStoredContentKey_ComesBackOnlyWhenItIsOne()
    {
        var key = Convert.FromHexString(Vectors.Load("keys.json").Text("content_key_hex"));

        var restored = ContentKey.From(key, "c1")!;
        key[0] ^= 0xFF;

        Assert.Equal("c1", restored.KeyId);
        Assert.NotEqual(key[0], restored.Key.Span[0]);
        Assert.Null(ContentKey.From(key.AsSpan(1), "c1"));
        Assert.Null(ContentKey.From(key, ""));
        Assert.Null(ContentKey.From(key, null));
        Assert.Null(ContentKey.From(key, "with.dot"));
        Assert.Null(ContentKey.From(key, new string('k', 33)));
        Assert.NotNull(ContentKey.From(key, new string('k', 32)));
    }

    [Fact]
    public void TheNamesOfTheContract_AreWrittenInLowerCase()
    {
        Assert.Equal(["alert", "background", "liveactivity"], Enum.GetValues<PushType>().Select(t => t.WireName()));
        Assert.Equal(["production", "development"], Enum.GetValues<PushEnvironment>().Select(e => e.WireName()));
        Assert.Null(((PushType)99).WireName());
        Assert.Null(((PushEnvironment)99).WireName());
    }

    [Theory]
    [InlineData("studyatrium", true)]
    [InlineData("example-app", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData("-app", false)]
    [InlineData("App", false)]
    [InlineData("app_1", false)]
    [InlineData("app.one", false)]
    public void AnAppId_FollowsTheContractsSyntax(string text, bool expected)
    {
        Assert.Equal(expected, RelayNames.IsAppId(text));
        Assert.True(RelayNames.IsAppId(new string('a', 63)));
        Assert.False(RelayNames.IsAppId(new string('a', 64)));
        Assert.False(RelayNames.IsAppId(null));
    }
}

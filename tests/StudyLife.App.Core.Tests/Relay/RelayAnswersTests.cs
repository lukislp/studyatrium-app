using System.Text;
using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>"Reading an answer" (relay.v1, section 7.3) and the JSON rules of section 1.</summary>
public class RelayAnswersTests
{
    private const string TicketText = "t1.k1.c2VhbGVkLXRpY2tldC1ieXRlcw";
    private const string DeviceRef = "Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE";
    private const string ChallengeText = "c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc";

    private static readonly string Accepted =
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}","expires_at":1798059000}""";

    private static RelayResponse Response(int status, string body) => new(status, Encoding.UTF8.GetBytes(body));

    private static RegisterAnswer Register(string body, int status = 200) => RelayAnswers.ReadRegister(Response(status, body));

    private static ChallengeAnswer Challenged(string body, int status = 200) => RelayAnswers.ReadChallenge(Response(status, body));

    // The results the relay writes, taken from the vectors ---------------------------------------

    public static TheoryData<string, string> RefusalsOfTheVectors()
    {
        var data = new TheoryData<string, string>();
        foreach (var file in new[] { "registration.json", "register_request.json" })
            foreach (var vector in Vectors.Cases(file, "parse").Where(c => c.TryGetProperty("result", out _)))
                data.Add(file + "/" + vector.Text("name"), vector.GetProperty("result").GetRawText());
        return data;
    }

    [Theory]
    [MemberData(nameof(RefusalsOfTheVectors))]
    public void ARefusalAsTheRelayWritesIt_IsReadAsThatRefusal(string name, string result)
    {
        using var expected = JsonDocument.Parse(result);
        // The vectors print the object over several lines; the reader takes insignificant whitespace.
        var compact = JsonSerializer.Serialize(expected.RootElement);

        foreach (var body in new[] { result, compact })
        {
            var typed = Assert.IsType<RegisterAnswer.Typed>(Register(body));
            var rejected = Assert.IsType<RelayResult.Rejected>(typed.Result);
            Assert.Equal(expected.RootElement.Text("reason").Replace("_", ""), rejected.Reason.ToString().ToLowerInvariant());
        }
        Assert.NotEmpty(name);
    }

    [Fact]
    public void EveryReasonOfTheContract_IsKnown()
    {
        string[] reasons =
        [
            "too_large", "malformed", "duplicate_key", "unknown_field", "bad_public_key", "bad_signature",
            "unsupported_version", "app_mismatch", "type_not_allowed", "urgency_not_allowed", "bad_id",
            "bad_delivery", "bad_body", "bad_state", "event_not_allowed", "bad_platform", "bad_environment",
            "bad_token", "bad_server_id", "bad_ticket", "bad_challenge", "challenge_expired", "bad_attestation",
            "bad_assertion",
        ];

        var read = reasons.Select(r => ((RelayResult.Rejected)((RegisterAnswer.Typed)Register($$"""{"result":"rejected","reason":"{{r}}"}""")).Result).Reason);

        Assert.Equal(Enum.GetValues<RejectionReason>(), read);
    }

    // The shapes ----------------------------------------------------------------------------------

    [Fact]
    public void ARegistration_IsATicketADeviceReferenceAndAnExpiry()
    {
        var registered = Assert.IsType<RegisterAnswer.Registered>(Register(Accepted));

        Assert.Equal(TicketText, registered.Ticket.Value);
        Assert.Equal(DeviceRef, registered.DeviceRef);
        Assert.Equal(1798059000, registered.ExpiresAt);
    }

    [Fact]
    public void AChallenge_IsReadExactly()
    {
        var issued = Assert.IsType<ChallengeAnswer.Issued>(Challenged($$"""{"challenge":"{{ChallengeText}}"}"""));

        Assert.Equal(ChallengeText, issued.Challenge.Value);
    }

    [Fact]
    public void TheTypedResults_AreReadWithTheirMembers()
    {
        Assert.IsType<RelayResult.TicketInvalid>(Typed("""{"result":"ticket_invalid"}"""));
        Assert.Equal(new RelayResult.RateLimited(30), Typed("""{"result":"rate_limited","retry_after":30}"""));
        Assert.Equal(new RelayResult.RateLimited(0), Typed("""{"result":"rate_limited","retry_after":0}"""));
        Assert.Equal(new RelayResult.Unavailable(false), Typed("""{"result":"unavailable","handed_off":false}"""));
        Assert.Equal(new RelayResult.Unavailable(true), Typed("""{"handed_off":true,"result":"unavailable"}"""));

        var onChallenge = Assert.IsType<ChallengeAnswer.Typed>(Challenged("""{"result":"unavailable","handed_off":false}"""));
        Assert.Equal(new RelayResult.Unavailable(false), onChallenge.Result);

        static RelayResult Typed(string body) => Assert.IsType<RegisterAnswer.Typed>(Register(body)).Result;
    }

    // What a 200 may be, per endpoint (section 7.3, rule 1) ----------------------------------------

    /// <summary>Every shape of the result schema, and the two answers that are no result, with whether each
    /// is an answer to <c>POST /v1/register</c> and to <c>POST /v1/challenge</c>.</summary>
    public static TheoryData<string, string, bool, bool> ShapesOfA200() => new()
    {
        { "ticket answer", Accepted, true, false },
        { "challenge", $$"""{"challenge":"{{ChallengeText}}"}""", false, true },
        { "accepted (bare)", """{"result":"accepted"}""", false, false },
        { "token_invalid", """{"result":"token_invalid"}""", false, false },
        { "ticket_expired", """{"result":"ticket_expired"}""", false, false },
        { "ticket_invalid", """{"result":"ticket_invalid"}""", true, false },
        { "rejected", """{"result":"rejected","reason":"malformed"}""", true, true },
        { "rejected / bad_assertion", """{"result":"rejected","reason":"bad_assertion"}""", true, true },
        { "clock_skew", """{"result":"clock_skew","relay_time":1795467000}""", false, false },
        { "rate_limited", """{"result":"rate_limited","retry_after":30}""", true, true },
        { "unavailable", """{"result":"unavailable","handed_off":false}""", true, true },
    };

    [Theory]
    [MemberData(nameof(ShapesOfA200))]
    public void A200_IsAnAnswerToARegistration_OnlyInTheShapesThatEndpointGives(string shape, string body, bool toRegister, bool toChallenge)
    {
        var register = Register(body);
        var challenge = Challenged(body);

        Assert.Equal(toRegister, register is not RegisterAnswer.None);
        Assert.Equal(toChallenge, challenge is not ChallengeAnswer.None);
        Assert.NotEmpty(shape);
    }

    [Fact]
    public void AnAcceptedWithoutATicket_AndATicketInvalidForAChallenge_AreNoAnswer()
    {
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"accepted"}"""));
        Assert.IsType<ChallengeAnswer.None>(Challenged("""{"result":"ticket_invalid"}"""));
        Assert.IsType<ChallengeAnswer.None>(Challenged(Accepted));
        Assert.IsType<RegisterAnswer.None>(Register($$"""{"challenge":"{{ChallengeText}}"}"""));
    }

    // "No answer" ---------------------------------------------------------------------------------

    public static TheoryData<string> NotAnAnswer() =>
    [
        // Not one JSON object, or something after it.
        "", "nope", "[]", "\"accepted\"", "null", "{", Accepted + " {}", Accepted + "x", (char)0xFEFF + Accepted,
        "// comment\n" + Accepted,
        // A member twice, also when one of them is escaped.
        """{"result":"ticket_invalid","result":"ticket_invalid"}""",
        """{"result":"ticket_invalid","r\u0065sult":"ticket_invalid"}""",
        // null, an unknown member, another letter case.
        """{"result":null}""",
        """{"result":"ticket_invalid","detail":null}""",
        """{"result":"ticket_invalid","detail":"x"}""",
        """{"Result":"ticket_invalid"}""",
        """{"result":"Ticket_Invalid"}""",
        """{"result":"ticket_invalid",}""",
        // A result nobody defined, a reason outside the vocabulary, a member missing or of another type.
        """{"result":"ok"}""",
        """{"result":"rejected"}""",
        """{"result":"rejected","reason":"because"}""",
        """{"result":"rejected","reason":7}""",
        """{"result":"rejected","reason":"malformed","retry_after":1}""",
        """{"result":"rate_limited"}""",
        """{"result":"rate_limited","retry_after":"30"}""",
        """{"result":"rate_limited","retry_after":-1}""",
        """{"result":"unavailable"}""",
        """{"result":"unavailable","handed_off":"false"}""",
        """{"result":"unavailable","handed_off":0}""",
        """{"result":["ticket_invalid"]}""",
        // Integers that are not written as the contract writes them.
        """{"result":"rate_limited","retry_after":1.0}""",
        """{"result":"rate_limited","retry_after":1e2}""",
        """{"result":"rate_limited","retry_after":01}""",
        """{"result":"rate_limited","retry_after":-0}""",
        """{"result":"rate_limited","retry_after":9007199254740993}""",
        """{"result":"clock_skew","relay_time":-9007199254740993}""",
        // An accepted registration that is not exactly the shape of section 4.4.
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}"}""",
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}","expires_at":"1798059000"}""",
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}","expires_at":1798059000.0}""",
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}","expires_at":1798059000,"app":"x"}""",
        $$"""{"result":"accepted","ticket":"hello","device_ref":"{{DeviceRef}}","expires_at":1798059000}""",
        $$"""{"result":"accepted","ticket":null,"device_ref":"{{DeviceRef}}","expires_at":1798059000}""",
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"abc","expires_at":1798059000}""",
        $$"""{"result":"accepted","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}=","expires_at":1798059000}""",
        $$"""{"result":"ticket_invalid","ticket":"{{TicketText}}","device_ref":"{{DeviceRef}}","expires_at":1798059000}""",
        // A challenge is no answer to a registration.
        $$"""{"challenge":"{{ChallengeText}}"}""",
    ];

    [Theory]
    [MemberData(nameof(NotAnAnswer))]
    public void AnythingButAShapeOfTheContract_IsNoAnswer(string body) =>
        Assert.IsType<RegisterAnswer.None>(Register(body));

    [Theory]
    [InlineData("""{"challenge":"c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk"}""")]
    [InlineData("""{"challenge":"c2.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc"}""")]
    [InlineData("""{"challenge":7}""")]
    [InlineData("""{"challenge":null}""")]
    [InlineData("""{"Challenge":"c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc"}""")]
    [InlineData("""{"challenge":"c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc","ttl":300}""")]
    [InlineData("""{"challenge":"c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc","challenge":"c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc"}""")]
    [InlineData("""{}""")]
    [InlineData("")]
    public void AMalformedChallengeAnswer_IsNoAnswer(string body) =>
        Assert.IsType<ChallengeAnswer.None>(Challenged(body));

    [Fact]
    public void InvalidUtf8_IsNoAnswer()
    {
        byte[] body = [.. "{\"result\":\"ticket_invalid\",\"x\":\""u8, 0xC3, 0x28, .. "\"}"u8];
        byte[] inAName = [.. "{\"result\":\"ticket_invalid\",\""u8, 0xFF, .. "\":1}"u8];

        Assert.IsType<RegisterAnswer.None>(RelayAnswers.ReadRegister(new RelayResponse(200, body)));
        Assert.IsType<RegisterAnswer.None>(RelayAnswers.ReadRegister(new RelayResponse(200, inAName)));
    }

    [Fact]
    public void ALoneSurrogateInAString_IsNoAnswer() =>
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"rejected","reason":"\ud800"}"""));

    [Fact]
    public void ABodyOverTheCap_IsNoAnswer()
    {
        var padded = Accepted + new string(' ', RelayAnswers.MaxBodyBytes - Accepted.Length);

        Assert.IsType<RegisterAnswer.Registered>(Register(padded));
        Assert.IsType<RegisterAnswer.None>(Register(padded + " "));
    }

    [Fact]
    public void NoResponseAtAll_IsNoAnswer()
    {
        Assert.IsType<RegisterAnswer.None>(RelayAnswers.ReadRegister(null));
        Assert.IsType<ChallengeAnswer.None>(RelayAnswers.ReadChallenge(null));
    }

    // The status ----------------------------------------------------------------------------------

    [Theory]
    [InlineData(201)]
    [InlineData(204)]
    [InlineData(301)]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    public void ATicketOrAChallengeUnderAnotherStatus_IsNoAnswer(int status)
    {
        Assert.IsType<RegisterAnswer.None>(Register(Accepted, status));
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"ticket_invalid"}""", status));
        Assert.IsType<ChallengeAnswer.None>(Challenged($$"""{"challenge":"{{ChallengeText}}"}""", status));
    }

    [Fact]
    public void A429_IsReadOnlyAsRateLimited()
    {
        var limited = Assert.IsType<RegisterAnswer.Typed>(Register("""{"result":"rate_limited","retry_after":12}""", 429));

        Assert.Equal(new RelayResult.RateLimited(12), limited.Result);
        Assert.IsType<ChallengeAnswer.Typed>(Challenged("""{"result":"rate_limited","retry_after":12}""", 429));
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"unavailable","handed_off":false}""", 429));
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"rate_limited"}""", 429));
        Assert.IsType<RegisterAnswer.None>(Register("", 429));
    }

    [Fact]
    public void A503_IsReadOnlyAsUnavailable()
    {
        var unavailable = Assert.IsType<RegisterAnswer.Typed>(Register("""{"result":"unavailable","handed_off":true}""", 503));

        Assert.Equal(new RelayResult.Unavailable(true), unavailable.Result);
        Assert.IsType<ChallengeAnswer.Typed>(Challenged("""{"result":"unavailable","handed_off":false}""", 503));
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"rate_limited","retry_after":12}""", 503));
        Assert.IsType<RegisterAnswer.None>(Register("""{"status":"unavailable"}""", 503));
    }

    [Fact]
    public void A500WithATypedBody_IsNoAnswer() =>
        Assert.IsType<RegisterAnswer.None>(Register("""{"result":"unavailable","handed_off":true}""", 500));

    [Fact]
    public void ADeviceReference_IsTheEncodingOf32Bytes()
    {
        Assert.True(RelayAnswers.IsDeviceRef(DeviceRef));
        Assert.False(RelayAnswers.IsDeviceRef(DeviceRef[..42]));
        Assert.False(RelayAnswers.IsDeviceRef(DeviceRef[..42] + "F"));
        Assert.False(RelayAnswers.IsDeviceRef(null));
    }
}

using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>
/// The registration document, the attestation hash and the register wrapper against registration.json and
/// register_request.json. Every case of both files is assigned to one of the lists below; a case added to
/// a later copy of the vectors fails <see cref="EveryCase_IsAccountedFor"/> until someone decides where it
/// belongs.
/// </summary>
public class RegistrationDocumentTests
{
    // registration.json, "parse" ------------------------------------------------------------------

    /// <summary>The app writes these byte for byte. The last two are refused by the relay for its own
    /// reasons (its app, its profile); as documents they are well-formed.</summary>
    private static readonly string[] Written =
        ["valid_first_registration", "valid_renewal", "app_mismatch", "environment_not_accepted"];

    /// <summary>The app refuses to write these: a value is not of the contract's syntax.</summary>
    private static readonly string[] Refused =
    [
        "token_odd_length", "token_not_hex", "token_too_short", "types_empty", "types_duplicate",
        "server_id_bad", "ticket_not_a_ticket", "too_large",
    ];

    /// <summary>The app has no way to say these: the platform is a constant, environments and types are
    /// closed lists.</summary>
    private static readonly string[] Unsayable = ["platform_unknown", "environment_unknown", "types_unknown"];

    /// <summary>Forms of the document the writer never produces (it writes each member once, by name);
    /// refusing them is the relay's side of the contract.</summary>
    private static readonly string[] ReaderOnly =
        ["unknown_member", "member_name_case", "duplicate_member", "null_member", "member_missing", "not_an_object"];

    public static TheoryData<string> Names(string[] names) => [.. names];

    public static TheoryData<string> WrittenCases => Names(Written);
    public static TheoryData<string> RefusedCases => Names(Refused);
    public static TheoryData<string> UnsayableCases => Names(Unsayable);

    [Fact]
    public void EveryCase_IsAccountedFor()
    {
        Assert.Equal(
            Vectors.Names("registration.json", "parse").Order(),
            new[] { "token_canonicalised" }.Concat(Written).Concat(Refused).Concat(Unsayable).Concat(ReaderOnly).Order());
        Assert.Equal(
            Vectors.Names("register_request.json", "parse").Order(),
            WrapperWritten.Concat(WrapperRefused).Concat(WrapperSecondSpelling).Concat(WrapperReaderOnly).Order());
    }

    /// <summary>Reads the values out of a vector's body the lenient way and gives them to the writer.</summary>
    private static RegistrationDocument? Write(string body)
    {
        using var parsed = JsonDocument.Parse(body);
        var root = parsed.RootElement;
        var environment = Enum.GetValues<PushEnvironment>().Cast<PushEnvironment?>().SingleOrDefault(e => e!.Value.WireName() == root.Text("env"));
        var types = root.GetProperty("types").EnumerateArray()
            .Select(t => Enum.GetValues<PushType>().Cast<PushType?>().SingleOrDefault(p => p!.Value.WireName() == t.GetString()))
            .ToList();
        var platform = Enum.GetValues<RelayPlatform>().Cast<RelayPlatform?>().SingleOrDefault(p => p!.Value.WireName() == root.Text("platform"));
        var token = PushToken.Parse(root.Text("token"));
        var serverId = ServerId.Parse(root.Text("server_id"));
        var hasTicket = root.TryGetProperty("ticket", out var ticketText);
        var ticket = hasTicket ? Ticket.Parse(ticketText.GetString()) : null;

        if (platform is null || environment is null || types.Contains(null)
            || token is null || serverId is null || (hasTicket && ticket is null))
            return null;
        return RegistrationDocument.Create(root.Text("app"), platform.Value, environment.Value, token, [.. types.Select(t => t!.Value)], serverId, ticket);
    }

    [Theory]
    [MemberData(nameof(WrittenCases))]
    public void ARegistration_IsWrittenByteForByte(string name)
    {
        var vector = Vectors.Case("registration.json", "parse", name);

        var document = Write(vector.Text("body"))!;

        Assert.Equal(vector.Text("body").Utf8(), document.Bytes.ToArray());
        Assert.Equal(vector.Text("body").Contains("\"ticket\":", StringComparison.Ordinal), document.IsRenewal);
    }

    [Fact]
    public void AnUpperCaseToken_IsWrittenInLowerCase()
    {
        var vector = Vectors.Case("registration.json", "parse", "token_canonicalised");
        var canonical = Vectors.Case("registration.json", "parse", "valid_first_registration");

        var document = Write(vector.Text("body"))!;

        Assert.Equal(canonical.Text("body").Utf8(), document.Bytes.ToArray());
        Assert.Contains(vector.GetProperty("registration").Text("token"), canonical.Text("body"), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(RefusedCases))]
    public void ARegistrationTheRelayWouldReject_IsNotWritten(string name)
    {
        var vector = Vectors.Case("registration.json", "parse", name);

        Assert.False(vector.GetProperty("valid").GetBoolean());
        Assert.Null(Write(vector.Text("body")));
    }

    [Theory]
    [MemberData(nameof(UnsayableCases))]
    public void AnUnknownPlatformEnvironmentOrType_HasNoValueInTheApp(string name)
    {
        var vector = Vectors.Case("registration.json", "parse", name);

        Assert.Null(Write(vector.Text("body")));
        Assert.Equal("ios", RelayPlatform.Ios.WireName());
        Assert.Equal("macos", RelayPlatform.MacOs.WireName());
        Assert.Null(((RelayPlatform)99).WireName());
    }

    [Fact]
    public void TheTypeList_IsOneToThreeDifferentTypes()
    {
        var token = PushToken.Parse(new string('a', 64))!;
        var server = ServerId.Parse(Vectors.Load("keys.json").GetProperty("server_a").Text("server_id"))!;
        RegistrationDocument? With(params PushType[] types) => RegistrationDocument.Create("example-app", RelayPlatform.Ios, PushEnvironment.Production, token, types, server);

        Assert.NotNull(With(PushType.Alert));
        Assert.NotNull(With(PushType.LiveActivity, PushType.Alert, PushType.Background));
        Assert.Null(With());
        Assert.Null(With(PushType.Alert, PushType.Alert));
        Assert.Null(With((PushType)99));
        Assert.Null(RegistrationDocument.Create("Example", RelayPlatform.Ios, PushEnvironment.Production, token, [PushType.Alert], server));
        Assert.Null(RegistrationDocument.Create("example-app", RelayPlatform.Ios, (PushEnvironment)99, token, [PushType.Alert], server));
        Assert.EndsWith("\"types\":[\"liveactivity\",\"alert\"]}",
            System.Text.Encoding.ASCII.GetString(With(PushType.LiveActivity, PushType.Alert)!.Bytes.Span), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMac_WritesItsPlatformAndNeverAsksForALiveActivity()
    {
        var token = PushToken.Parse(new string('a', 64))!;
        var server = ServerId.Parse(Vectors.Load("keys.json").GetProperty("server_a").Text("server_id"))!;
        RegistrationDocument? With(RelayPlatform platform, params PushType[] types) =>
            RegistrationDocument.Create("example-app", platform, PushEnvironment.Production, token, types, server);

        var mac = With(RelayPlatform.MacOs, PushType.Alert, PushType.Background);
        Assert.NotNull(mac);
        Assert.Contains("\"platform\":\"macos\"", System.Text.Encoding.ASCII.GetString(mac!.Bytes.Span), StringComparison.Ordinal);
        Assert.Null(With(RelayPlatform.MacOs, PushType.Alert, PushType.LiveActivity));
        Assert.NotNull(With(RelayPlatform.Ios, PushType.Alert, PushType.LiveActivity));
        Assert.Null(With((RelayPlatform)99, PushType.Alert));
    }

    [Fact]
    public void TheOffer_IsPlannedPerPlatform()
    {
        var relay = new RelayEndpoint("relay.example", "example-app");
        var server = Vectors.Load("keys.json").GetProperty("server_a").Text("server_id");
        var offer = new RelayOffer(true, "example-app", "relay.v1", server, ["alert", "liveactivity"]);

        Assert.Equal([PushType.Alert, PushType.LiveActivity], RelayOfferRules.Plan(offer, relay, RelayPlatform.Ios)!.Types);
        var mac = RelayOfferRules.Plan(offer, relay, RelayPlatform.MacOs)!;
        Assert.Equal([PushType.Alert], mac.Types);
        Assert.Equal(RelayPlatform.MacOs, mac.Platform);
    }

    // registration.json, "hash" -------------------------------------------------------------------

    public static TheoryData<string> HashCases => Names(Vectors.Names("registration.json", "hash"));

    [Theory]
    [MemberData(nameof(HashCases))]
    public void TheAttestationHash_CoversTheChallengeALineFeedAndTheExactBytes(string name)
    {
        var vector = Vectors.Case("registration.json", "hash", name);
        var challenge = Challenge.Parse(vector.Text("challenge"))!;

        var hash = RegistrationDocument.AttestationHash(challenge, vector.Text("body").Utf8());

        Assert.Equal(vector.Text("sha256_hex"), Convert.ToHexStringLower(hash));
    }

    [Fact]
    public void TheHashOfAWrittenDocument_IsTheHashOfItsBytes()
    {
        var vector = Vectors.Case("registration.json", "hash", "compact_body");
        var challenge = Challenge.Parse(vector.Text("challenge"))!;

        var document = Write(vector.Text("body"))!;

        Assert.Equal(vector.Text("sha256_hex"), Convert.ToHexStringLower(document.AttestationHash(challenge)));
    }

    // register_request.json, "parse" --------------------------------------------------------------

    /// <summary>Valid wrappers. The app writes its members in the order of the first three; the fourth
    /// is the same content in another order, which only a reader meets (its hash is checked all the same).</summary>
    private static readonly string[] WrapperWritten =
        ["first_registration", "renewal", "request_bytes_are_kept_exactly", "member_order_does_not_matter"];

    /// <summary>The app refuses to write these: a part is empty or over its limit.</summary>
    private static readonly string[] WrapperRefused =
        ["request_empty", "request_too_large", "attestation_too_large", "assertion_too_large"];

    /// <summary>Not the one spelling of base64url: see <see cref="StrictBase64UrlTests"/>.</summary>
    private static readonly string[] WrapperSecondSpelling =
        ["request_standard_alphabet", "request_padded", "request_line_feed_inside", "request_trailing_bits"];

    /// <summary>Forms of the wrapper the writer never produces (one proof, named by the registration, each
    /// member once, nothing around the object); refusing them is the relay's side of the contract.</summary>
    private static readonly string[] WrapperReaderOnly =
    [
        "not_json", "not_an_object", "trailing_data", "duplicate_member", "unknown_member", "member_name_case",
        "null_member", "challenge_missing", "challenge_not_a_string", "request_missing", "proof_missing",
        "both_proofs", "wrapper_too_large",
    ];

    public static TheoryData<string> WrapperWrittenCases => Names(WrapperWritten);
    public static TheoryData<string> WrapperRefusedCases => Names(WrapperRefused);

    [Theory]
    [MemberData(nameof(WrapperWrittenCases))]
    public void AWrapper_IsWrittenByteForByteAndItsHashIsTheVectors(string name)
    {
        var vector = Vectors.Case("register_request.json", "parse", name);
        var challenge = Challenge.Parse(vector.Text("challenge"))!;
        var request = vector.Text("request_text").Utf8();
        var proof = Vectors.LenientBase64Url(vector.Text("proof_b64"));

        var wrapper = RegisterWrapper.Build(challenge, request, vector.GetProperty("renewal").GetBoolean(), proof)!;

        Assert.Equal(vector.Text("attestation_hash_hex"), Convert.ToHexStringLower(RegistrationDocument.AttestationHash(challenge, request)));
        if (name == "member_order_does_not_matter")
            Assert.Equal(Vectors.Case("register_request.json", "parse", "first_registration").Text("body").Utf8(), wrapper);
        else
            Assert.Equal(vector.Text("body").Utf8(), wrapper);
    }

    [Theory]
    [InlineData("first_registration")]
    [InlineData("renewal")]
    public void AWrittenRegistration_GivesTheSameWrapperAsItsBytes(string name)
    {
        var vector = Vectors.Case("register_request.json", "parse", name);
        var challenge = Challenge.Parse(vector.Text("challenge"))!;
        var document = Write(vector.Text("request_text"))!;

        var wrapper = RegisterWrapper.Build(challenge, document, Vectors.LenientBase64Url(vector.Text("proof_b64")))!;

        Assert.Equal(vector.Text("body").Utf8(), wrapper);
        Assert.Equal(vector.GetProperty("renewal").GetBoolean(), document.IsRenewal);
        Assert.Equal(vector.Text("attestation_hash_hex"), Convert.ToHexStringLower(document.AttestationHash(challenge)));
    }

    [Theory]
    [MemberData(nameof(WrapperRefusedCases))]
    public void AnEmptyOrOverlongPart_IsNotWritten(string name)
    {
        var vector = Vectors.Case("register_request.json", "parse", name);
        using var body = JsonDocument.Parse(vector.Text("body"));
        var challenge = Challenge.Parse(body.RootElement.Text("challenge"))!;
        var request = Vectors.LenientBase64Url(body.RootElement.Text("request"));
        var renewal = body.RootElement.TryGetProperty("assertion", out _);
        var proof = Vectors.LenientBase64Url(body.RootElement.Text(renewal ? "assertion" : "attestation"));

        Assert.False(vector.GetProperty("valid").GetBoolean());
        Assert.Null(RegisterWrapper.Build(challenge, request, renewal, proof));
    }

    [Fact]
    public void ThePartsAtTheirLimits_AreWritten_AndAnEmptyProofIsNot()
    {
        var challenge = Challenge.Parse(Vectors.Cases("challenge.json", "issue").Single().Text("expect_challenge"))!;
        var request = new byte[] { (byte)'{', (byte)'}' };

        Assert.NotNull(RegisterWrapper.Build(challenge, new byte[RegistrationDocument.MaxBytes], false, new byte[1]));
        Assert.NotNull(RegisterWrapper.Build(challenge, request, false, new byte[RegisterWrapper.MaxAttestationBytes]));
        Assert.NotNull(RegisterWrapper.Build(challenge, request, true, new byte[RegisterWrapper.MaxAssertionBytes]));
        Assert.Null(RegisterWrapper.Build(challenge, request, true, new byte[RegisterWrapper.MaxAssertionBytes + 1]));
        Assert.Null(RegisterWrapper.Build(challenge, request, false, []));
        Assert.Null(RegisterWrapper.Build(challenge, request, true, []));
    }

    [Fact]
    public void AWrapperOverItsOwnLimit_IsNotWritten()
    {
        var challenge = Challenge.Parse(Vectors.Cases("challenge.json", "issue").Single().Text("expect_challenge"))!;

        // Each part within its limit, together over 16384 bytes.
        Assert.Null(RegisterWrapper.Build(challenge, new byte[RegistrationDocument.MaxBytes], false, new byte[RegisterWrapper.MaxAttestationBytes]));
    }
}

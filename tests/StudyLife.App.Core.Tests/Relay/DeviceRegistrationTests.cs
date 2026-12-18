using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

public class DeviceRegistrationTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly long ExpiresAt = Start.AddDays(30).ToUnixTimeSeconds();
    private static readonly ServerId ServerA = ServerId.Parse("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE")!;
    private static readonly ServerId ServerB = ServerId.Parse("y4J1wmb7-jxobk1feAYQ1P_jpbv4C65Wqxmc61UiDfk")!;
    private static readonly PushToken Token = PushToken.Parse("7f9416226373137d28ddc3e2794130efcfef5f2044b86797c08ce1935727c935")!;

    private static readonly DeviceRegistrationRequest Request =
        new(RelayPlatform.Ios, ServerA, Token, PushEnvironment.Production, [PushType.Alert, PushType.Background]);

    private readonly FakeClock _clock = new(Start);
    private readonly FakeAttestation _attestation = new();
    private readonly FakeRegistrationStore _registrations = new();
    private readonly FakeContentKeyStore _contentKeys = new();
    private readonly FakeRelay _relay = new() { OnRegister = n => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt) };

    private DeviceRegistration Registration() =>
        new(new RelayEndpoint("push.example.test", "example-app"), _attestation, _relay, _registrations, _contentKeys, _clock);

    private Task<RegistrationOutcome> Run(RegistrationOccasion occasion = RegistrationOccasion.AppStart, DeviceRegistrationRequest? request = null) =>
        Registration().RunAsync(request ?? Request, occasion);

    /// <summary>A device that registered at <see cref="Start"/>.</summary>
    private async Task<RelayHandOver> Registered()
    {
        var registered = Assert.IsType<RegistrationOutcome.Registered>(await Run());
        return registered.HandOver;
    }

    private static JsonElement Wrapper(RelayRequest request)
    {
        using var document = JsonDocument.Parse(request.Body);
        return document.RootElement.Clone();
    }

    private static string RegistrationText(RelayRequest request) =>
        Encoding.UTF8.GetString(Vectors.LenientBase64Url(Wrapper(request).Text("request")));

    // The Mac --------------------------------------------------------------------------------------

    private static readonly DeviceRegistrationRequest MacRequest =
        new(RelayPlatform.MacOs, ServerA, Token, PushEnvironment.Production, [PushType.Alert]);

    private int _macKeys;

    /// <summary>A Mac whose attestations carry Apple's blob; each call makes a new key, as the service does.</summary>
    private void TheMacAttestsWithTheBlob() =>
        _attestation.OnAttest = () => KeyAttestation.Made("mac-key-" + ++_macKeys, AttestationBuilder.Passing());

    [Fact]
    public async Task AMacThatPassesTheKeyPolicy_RegistersAsMacos()
    {
        TheMacAttestsWithTheBlob();

        var outcome = await Run(request: MacRequest);

        Assert.IsType<RegistrationOutcome.Registered>(outcome);
        Assert.Contains("\"platform\":\"macos\"", RegistrationText(_relay.Sent("/v1/register").Single()), StringComparison.Ordinal);
        Assert.Equal("mac-key-1", _registrations.State!.KeyHandle);
    }

    [Fact]
    public async Task AMacThatFailsTheKeyPolicy_IsNotSupported_AndNothingIsSent()
    {
        // The default fake attestation is no attestation object at all; a real one without the blob fails too.
        foreach (var attestation in new[] { (byte[]?)null, AttestationBuilder.Object(AttestationBuilder.Leaf()) })
        {
            var bytes = attestation;
            _attestation.OnAttest = () => KeyAttestation.Made("mac-key", bytes ?? [1, 2, 3]);

            Assert.IsType<RegistrationOutcome.NotSupported>(await Run(request: MacRequest));
        }

        Assert.Empty(_relay.Sent("/v1/register"));
        Assert.Null(_registrations.State);
        Assert.Null(_contentKeys.Key);
    }

    [Fact]
    public async Task AnIosAttestationWithoutTheBlob_IsNotChecked()
    {
        _attestation.OnAttest = () => KeyAttestation.Made("key-1", AttestationBuilder.Object(AttestationBuilder.Leaf()));

        Assert.IsType<RegistrationOutcome.Registered>(await Run());
    }

    [Fact]
    public async Task AMacWhoseKeyCannotSignAnyMore_AttestsOneNewKey_AndKeepsTheOldTicketUntilTheNewOneIsStored()
    {
        TheMacAttestsWithTheBlob();
        await Run(request: MacRequest);
        var old = _registrations.State!;
        // The status the Mac glue gives to unknownSystemFailure on an assertion.
        _attestation.OnAssert = _ => KeyAssertion.Failed(
            AppAttestRules.StatusOf(RelayPlatform.MacOs, AppAttestCall.GenerateAssertion, isAppAttestError: true, AppAttestRules.UnknownSystemFailure));
        var saves = _registrations.Saves;
        _registrations.FailSave = true;

        // The new ticket cannot be stored: the old one stays, and the run attested exactly one new key.
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run(request: MacRequest));
        Assert.Same(old, _registrations.State);
        Assert.Equal(0, _registrations.Clears);
        Assert.Equal(2, _attestation.AttestedHashes.Count);

        _registrations.FailSave = false;
        Assert.IsType<RegistrationOutcome.Registered>(await Run(request: MacRequest));
        Assert.Equal("mac-key-3", _registrations.State!.KeyHandle);
        Assert.True(_registrations.Saves > saves);
        Assert.Equal(3, _attestation.AttestedHashes.Count);
    }

    [Fact]
    public async Task AMacThatLostItsKey_AttestsAtMostOneNewKeyPerRun_EvenWhenTheRelayRefusesIt()
    {
        TheMacAttestsWithTheBlob();
        await Run(request: MacRequest);
        var old = _registrations.State!;
        _attestation.OnAssert = _ => KeyAssertion.Failed(ProofStatus.KeyLost);
        _relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_attestation"}""");

        Assert.Equal(new RegistrationOutcome.Refused(RefusalClass.DeviceProof, RelayFailureCode.Rejected(RejectionReason.BadAttestation)), await Run(request: MacRequest));

        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.Single(_attestation.AssertedHashes);
        Assert.Same(old, _registrations.State);
    }

    [Fact]
    public async Task AMacThatLostItsKey_AndFailsTheKeyPolicyWithTheNewOne_KeepsTheTicket()
    {
        TheMacAttestsWithTheBlob();
        await Run(request: MacRequest);
        var old = _registrations.State!;
        _attestation.OnAssert = _ => KeyAssertion.Failed(ProofStatus.KeyLost);
        _attestation.OnAttest = () => KeyAttestation.Made("mac-key-2", AttestationBuilder.Object(AttestationBuilder.Leaf()));

        Assert.IsType<RegistrationOutcome.NotSupported>(await Run(request: MacRequest));

        Assert.Same(old, _registrations.State);
        Assert.Single(_relay.Sent("/v1/register"));
    }

    // First registration --------------------------------------------------------------------------

    [Fact]
    public async Task AFirstRegistration_AsksForAChallenge_Attests_Registers_AndStores()
    {
        var outcome = await Run();

        var registered = Assert.IsType<RegistrationOutcome.Registered>(outcome);
        Assert.Collection(_relay.Requests,
            r => { Assert.Equal("https://push.example.test/v1/challenge", r.Address.ToString()); Assert.Equal("{}", Encoding.ASCII.GetString(r.Body.Span)); },
            r => Assert.Equal("https://push.example.test/v1/register", r.Address.ToString()));
        Assert.All(_relay.Requests, r => Assert.Equal(RelayAnswers.MaxBodyBytes, r.MaxResponseBytes));

        // The registration is the document of the contract, and the wrapper carries the attestation.
        var register = _relay.Requests[1];
        var expectedDocument = """{"app":"example-app","env":"production","platform":"ios","server_id":"Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE","token":"7f9416226373137d28ddc3e2794130efcfef5f2044b86797c08ce1935727c935","types":["alert","background"]}""";
        Assert.Equal(expectedDocument, RegistrationText(register));
        Assert.Equal(FakeRelay.Challenge1, Wrapper(register).Text("challenge"));
        Assert.Equal("attestation-1", Encoding.ASCII.GetString(Vectors.LenientBase64Url(Wrapper(register).Text("attestation"))));
        Assert.False(Wrapper(register).TryGetProperty("assertion", out _));

        // The device attested exactly SHA-256(challenge || 0x0A || registration bytes).
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(FakeRelay.Challenge1 + "\n" + expectedDocument));
        Assert.Equal(hash, Assert.Single(_attestation.AttestedHashes));
        Assert.Empty(_attestation.AssertedHashes);

        // What the device holds, and what goes to the server.
        var state = _registrations.State!;
        Assert.Equal("t1.k1.dGlja2V01", state.Ticket.Value);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(ExpiresAt), state.ExpiresAt);
        Assert.Equal(Start, state.ObtainedAt);
        Assert.Equal(FakeRelay.DeviceRef, state.DeviceRef);
        Assert.Equal("key-1", state.KeyHandle);
        Assert.True(state.Covers(Request));
        Assert.Equal(ContentKey.KeyBytes, _contentKeys.Key!.Key.Length);
        Assert.Same(state.Ticket, registered.HandOver.Ticket);
        Assert.Equal(state.ExpiresAt, registered.HandOver.ExpiresAt);
        Assert.Equal(FakeRelay.DeviceRef, registered.HandOver.DeviceRef);
        Assert.Same(_contentKeys.Key, registered.HandOver.ContentKey);
    }

    [Fact]
    public async Task TheVectorsOfTheContract_AreWhatAFirstRegistrationSends()
    {
        // The same values as register_request.json "first_registration": the hash handed to the device
        // is the vector's, and with the vector's proof the body is the vector's, byte for byte.
        var vector = Vectors.Case("register_request.json", "parse", "first_registration");
        var proof = Vectors.LenientBase64Url(vector.Text("proof_b64"));
        _attestation.OnAttest = () => KeyAttestation.Made("key-1", proof);

        await Run();

        Assert.Equal(vector.Text("attestation_hash_hex"), Convert.ToHexStringLower(_attestation.AttestedHashes.Single()));
        Assert.Equal(vector.Text("body"), Encoding.UTF8.GetString(_relay.Requests[1].Body.Span));
    }

    [Fact]
    public async Task ADeviceThatCannotAttest_DoesNotRegister_AndNothingIsSent()
    {
        _attestation.IsSupported = false;

        Assert.IsType<RegistrationOutcome.NotSupported>(await Run());
        Assert.Empty(_relay.Requests);
        Assert.Null(_registrations.State);
        Assert.Null(_contentKeys.Key);
    }

    [Fact]
    public async Task ADeviceThatSaysNotSupportedWhenAsked_DoesNotRegister()
    {
        _attestation.OnAttest = () => KeyAttestation.Failed(ProofStatus.NotSupported);

        Assert.IsType<RegistrationOutcome.NotSupported>(await Run());
        Assert.Empty(_relay.Sent("/v1/register"));
    }

    [Theory]
    [InlineData(ProofStatus.TryLater)]
    [InlineData(ProofStatus.KeyLost)]
    public async Task AnAttestationThatCannotBeMadeNow_IsTriedLater(ProofStatus status)
    {
        _attestation.OnAttest = () => KeyAttestation.Failed(status);

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Attestation), await Run());
        Assert.Empty(_relay.Sent("/v1/register"));
        Assert.Null(_registrations.State);
    }

    [Fact]
    public async Task AnAttestationPortThatThrows_IsTriedLater()
    {
        _attestation.OnAttest = () => throw new InvalidOperationException("no service");

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Attestation), await Run());
    }

    [Fact]
    public async Task AnAttestationOverTheContractsLimit_IsRefusedWithoutSendingIt()
    {
        _attestation.OnAttest = () => KeyAttestation.Made("key-1", new byte[RegisterWrapper.MaxAttestationBytes + 1]);

        Assert.Equal(new RegistrationOutcome.Refused(RefusalClass.DeviceProof, RelayFailureCode.ProofSize), await Run());
        Assert.Empty(_relay.Sent("/v1/register"));
    }

    [Fact]
    public async Task ARequestTheContractCannotExpress_IsRefusedBeforeAnythingIsSent()
    {
        var outcome = await Run(request: Request with { Types = [] });

        Assert.Equal(new RegistrationOutcome.Refused(RefusalClass.Request, RelayFailureCode.RequestForm), outcome);
        Assert.Empty(_relay.Requests);
        Assert.Empty(_attestation.AttestedHashes);
    }

    // The relay's answers --------------------------------------------------------------------------

    /// <summary>The outcome without its support code (these tests are about what the outcome means; the codes have their own tests).</summary>
    private static RegistrationOutcome Plain(RegistrationOutcome outcome) => outcome switch
    {
        RegistrationOutcome.Refused refused => refused with { Code = null },
        RegistrationOutcome.RetryLater later => later with { Code = null },
        _ => outcome,
    };

    public static TheoryData<int, string, string> SpecificCodes() => new()
    {
        { 200, """{"result":"rejected","reason":"bad_attestation"}""", "rejected:bad_attestation" },
        { 200, """{"result":"rejected","reason":"bad_assertion"}""", "rejected:bad_assertion" },
        { 200, """{"result":"rejected","reason":"bad_token"}""", "rejected:bad_token" },
        { 200, """{"result":"rejected","reason":"app_mismatch"}""", "rejected:app_mismatch" },
        { 200, """{"result":"rejected","reason":"malformed"}""", "rejected:malformed" },
        { 200, """{"result":"rejected","reason":"challenge_expired"}""", "rejected:challenge_expired" },
        { 200, """{"result":"rejected","reason":"bad_challenge"}""", "rejected:bad_challenge" },
        { 200, """{"result":"unavailable","handed_off":true}""", "retry:unavailable" },
        { 503, """{"result":"unavailable","handed_off":false}""", "retry:unavailable" },
        { 429, """{"result":"rate_limited","retry_after":7}""", "rate_limited" },
        { 200, """{"result":"clock_skew","relay_time":1795467000}""", "retry:register_unreadable:200" },
        { 200, """{"result":"accepted"}""", "retry:register_unreadable:200" },
        { 200, "<html>captive portal</html>", "retry:register_unreadable:200" },
        { 302, "", "retry:register_unreadable:302" },
        { 404, "", "retry:register_unreadable:404" },
    };

    public static TheoryData<int, string, RegistrationOutcome> Answers() => new()
    {
        { 200, """{"result":"rejected","reason":"bad_attestation"}""", new RegistrationOutcome.Refused(RefusalClass.DeviceProof) },
        { 200, """{"result":"rejected","reason":"bad_assertion"}""", new RegistrationOutcome.Refused(RefusalClass.DeviceProof) },
        { 200, """{"result":"rejected","reason":"bad_token"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"app_mismatch"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"type_not_allowed"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"bad_environment"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"malformed"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"too_large"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"challenge_expired"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"rejected","reason":"bad_challenge"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"unavailable","handed_off":false}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"unavailable","handed_off":true}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 503, """{"result":"unavailable","handed_off":false}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"rate_limited","retry_after":42}""", new RegistrationOutcome.RetryLater(RetryCause.RateLimited, TimeSpan.FromSeconds(42)) },
        { 429, """{"result":"rate_limited","retry_after":7}""", new RegistrationOutcome.RetryLater(RetryCause.RateLimited, TimeSpan.FromSeconds(7)) },
        { 200, """{"result":"rate_limited","retry_after":9007199254740992}""", new RegistrationOutcome.RetryLater(RetryCause.RateLimited, DeviceRegistration.MaxWait) },
        // Results of the contract that are no answer to a registration: never a success.
        { 200, """{"result":"accepted"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"token_invalid"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"ticket_expired"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"clock_skew","relay_time":1795467000}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        // "No answer".
        { 200, """{"result":"accepted","ticket":"t1.k1.AAAA"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, "<html>captive portal</html>", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 500, """{"result":"unavailable","handed_off":true}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 302, "", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 404, "", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
    };

    [Theory]
    [MemberData(nameof(SpecificCodes))]
    public async Task AFailedFirstRegistration_CarriesASupportCode(int status, string body, string code)
    {
        _relay.OnRegister = _ => FakeRelay.Json(status, body);

        var outcome = await Run();

        Assert.Equal(code, outcome switch
        {
            RegistrationOutcome.Refused refused => refused.Detail.Value,
            RegistrationOutcome.RetryLater later => later.Detail.Value,
            _ => null,
        });
    }

    [Fact]
    public async Task ARegistrationWithoutAnyAnswer_SaysSo()
    {
        _relay.OnRegister = _ => throw new HttpRequestException("offline");

        var later = Assert.IsType<RegistrationOutcome.RetryLater>(await Run());

        Assert.Equal("retry:register_no_answer", later.Detail.Value);
    }

    [Fact]
    public async Task AChallengeRequestThatFails_SaysWhichRequestItWas()
    {
        _relay.OnChallenge = _ => FakeRelay.Json(404, "");
        Assert.Equal("retry:challenge_unreadable:404", Assert.IsType<RegistrationOutcome.RetryLater>(await Run()).Detail.Value);

        _relay.OnChallenge = _ => throw new HttpRequestException("offline");
        Assert.Equal("retry:challenge_no_answer", Assert.IsType<RegistrationOutcome.RetryLater>(await Run()).Detail.Value);

        _relay.OnChallenge = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"app_mismatch"}""");
        Assert.Equal("rejected:app_mismatch", Assert.IsType<RegistrationOutcome.Refused>(await Run()).Detail.Value);
    }

    [Fact]
    public async Task ADeviceThatCannotAttestRightNow_CarriesTheAttestationCode()
    {
        _attestation.OnAttest = () => KeyAttestation.Failed(ProofStatus.TryLater);

        Assert.Equal("retry:attestation", Assert.IsType<RegistrationOutcome.RetryLater>(await Run()).Detail.Value);
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task AnAnswerToAFirstRegistration_MeansThis_AndNothingIsStored(int status, string body, RegistrationOutcome expected)
    {
        _relay.OnRegister = _ => FakeRelay.Json(status, body);

        Assert.Equal(expected, Plain(await Run()));
        Assert.Null(_registrations.State);
        Assert.Null(_contentKeys.Key);
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task TheSameAnswerToARenewal_LeavesTheTicketAndTheContentKeyAsTheyAre(int status, string body, RegistrationOutcome expected)
    {
        await Registered();
        var (state, key) = (_registrations.State, _contentKeys.Key);
        _relay.OnRegister = _ => FakeRelay.Json(status, body);

        Assert.Equal(expected, Plain(await Run(RegistrationOccasion.SignIn, Request with { ServerId = ServerB })));
        Assert.Same(state, _registrations.State);
        Assert.Same(key, _contentKeys.Key);
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task TheSameAnswerToTheChallengeRequest_MeansTheSame_AndNoProofIsMade(int status, string body, RegistrationOutcome expected)
    {
        _relay.OnChallenge = _ => FakeRelay.Json(status, body);

        Assert.Equal(expected, Plain(await Run()));
        Assert.Empty(_attestation.AttestedHashes);
        Assert.Empty(_relay.Sent("/v1/register"));
    }

    [Fact]
    public async Task ATicketInvalidForAFirstRegistration_IsNoAnswerToIt()
    {
        _relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"ticket_invalid"}""");

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));
        Assert.Single(_relay.Sent("/v1/register"));
    }

    [Fact]
    public async Task ATransportWithoutAnAnswer_OrOneThatThrows_IsTriedLater()
    {
        _relay.OnChallenge = _ => null;
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));

        _relay.OnChallenge = _ => throw new HttpRequestException("offline");
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));

        _relay.OnChallenge = _ => FakeRelay.Json(200, $$"""{"challenge":"{{FakeRelay.Challenge1}}"}""");
        _relay.OnRegister = _ => throw new TaskCanceledException("timeout");
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));
        Assert.Null(_registrations.State);
    }

    [Fact]
    public async Task AnExpiryNoCalendarHolds_IsNoAnswerToBuildOn()
    {
        _relay.OnRegister = _ => FakeRelay.Accepted("t1.k1.AAAA", 9007199254740992);
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));

        _relay.OnRegister = _ => FakeRelay.Accepted("t1.k1.AAAA", -1);
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));
        Assert.Null(_registrations.State);
        Assert.Null(_contentKeys.Key);
    }

    [Fact]
    public async Task TheCallersCancellation_PassesThrough()
    {
        using var cancelled = new CancellationTokenSource();
        _relay.OnChallenge = _ =>
        {
            cancelled.Cancel();
            throw new OperationCanceledException(cancelled.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Registration().RunAsync(Request, RegistrationOccasion.AppStart, cancelled.Token));
    }

    // Renewal --------------------------------------------------------------------------------------

    [Fact]
    public async Task ARenewal_SendsTheOldTicketWithAnAssertionOfTheSameKey()
    {
        var first = await Registered();
        _clock.Now = Start.AddDays(3);

        var renewed = Assert.IsType<RegistrationOutcome.Renewed>(await Run());

        var register = _relay.Sent("/v1/register").Last();
        var document = RegistrationText(register);
        Assert.Contains("\"ticket\":\"t1.k1.dGlja2V01\"", document, StringComparison.Ordinal);
        Assert.Equal("assertion-1", Encoding.ASCII.GetString(Vectors.LenientBase64Url(Wrapper(register).Text("assertion"))));
        Assert.False(Wrapper(register).TryGetProperty("attestation", out _));

        var (keyHandle, hash) = Assert.Single(_attestation.AssertedHashes);
        Assert.Equal("key-1", keyHandle);
        Assert.Equal(SHA256.HashData(Encoding.ASCII.GetBytes(FakeRelay.Challenge1 + "\n" + document)), hash);
        Assert.Single(_attestation.AttestedHashes);

        var state = _registrations.State!;
        Assert.Equal("t1.k1.dGlja2V02", state.Ticket.Value);
        Assert.Equal("key-1", state.KeyHandle);
        Assert.Equal(Start.AddDays(3), state.ObtainedAt);
        Assert.Same(state.Ticket, renewed.HandOver.Ticket);
        // The content key is the one the server already has.
        Assert.Same(first.ContentKey, renewed.HandOver.ContentKey);
        Assert.Equal(1, _contentKeys.Saves);
    }

    [Fact]
    public async Task TheVectorsOfTheContract_AreWhatARenewalSends()
    {
        var vector = Vectors.Case("register_request.json", "parse", "renewal");
        using var registration = JsonDocument.Parse(vector.Text("request_text"));
        _registrations.State = new DeviceRegistrationState(
            Ticket.Parse(registration.RootElement.Text("ticket"))!, Start.AddDays(30), Start, FakeRelay.DeviceRef, "key-1",
            ServerA, Token, PushEnvironment.Production, [PushType.Alert, PushType.Background]);
        _contentKeys.Key = ContentKey.Create();
        _attestation.OnAssert = _ => KeyAssertion.Made(Vectors.LenientBase64Url(vector.Text("proof_b64")));

        Assert.IsType<RegistrationOutcome.Renewed>(await Run());

        Assert.Equal(vector.Text("attestation_hash_hex"), Convert.ToHexStringLower(_attestation.AssertedHashes.Single().Hash));
        Assert.Equal(vector.Text("body"), Encoding.UTF8.GetString(_relay.Sent("/v1/register").Single().Body.Span));
    }

    [Fact]
    public async Task InBetween_NothingIsSentUntilTheHalfLife()
    {
        var first = await Registered();
        var sent = _relay.Requests.Count;

        _clock.Now = Start.AddDays(15).AddSeconds(-1);
        var nothing = Assert.IsType<RegistrationOutcome.NothingToDo>(await Run(RegistrationOccasion.Check));
        Assert.Equal(sent, _relay.Requests.Count);
        Assert.Same(first.Ticket, nothing.HandOver.Ticket);
        Assert.Same(first.ContentKey, nothing.HandOver.ContentKey);
        Assert.Equal(first.ExpiresAt, nothing.HandOver.ExpiresAt);
        Assert.Equal(first.DeviceRef, nothing.HandOver.DeviceRef);

        _clock.Now = Start.AddDays(15);
        Assert.IsType<RegistrationOutcome.Renewed>(await Run(RegistrationOccasion.Check));
        Assert.Equal(sent + 2, _relay.Requests.Count);

        // The half-life now counts from the renewal.
        _clock.Now = Start.AddDays(16);
        Assert.IsType<RegistrationOutcome.NothingToDo>(await Run(RegistrationOccasion.Check));
    }

    [Fact]
    public async Task ANewPushToken_IsRenewedAtOnce_WithTheSameContentKey()
    {
        var first = await Registered();
        var newToken = PushToken.Parse(new string('b', 64))!;

        var renewed = Assert.IsType<RegistrationOutcome.Renewed>(await Run(RegistrationOccasion.Check, Request with { PushToken = newToken }));

        Assert.Contains(newToken.Value, RegistrationText(_relay.Sent("/v1/register").Last()), StringComparison.Ordinal);
        Assert.Equal(newToken, _registrations.State!.PushToken);
        Assert.Same(first.ContentKey, renewed.HandOver.ContentKey);
    }

    [Theory]
    [InlineData(RegistrationOccasion.SignIn, false)]
    [InlineData(RegistrationOccasion.AppStart, true)]
    [InlineData(RegistrationOccasion.Check, true)]
    public async Task ASignInOrAnotherServer_GetsANewContentKey(RegistrationOccasion occasion, bool otherServer)
    {
        var first = await Registered();

        var renewed = Assert.IsType<RegistrationOutcome.Renewed>(await Run(occasion, otherServer ? Request with { ServerId = ServerB } : Request));

        Assert.NotSame(first.ContentKey, renewed.HandOver.ContentKey);
        Assert.NotEqual(first.ContentKey.KeyId, renewed.HandOver.ContentKey.KeyId);
        Assert.False(first.ContentKey.Key.Span.SequenceEqual(renewed.HandOver.ContentKey.Key.Span));
        Assert.Same(_contentKeys.Key, renewed.HandOver.ContentKey);
        Assert.Equal(otherServer ? ServerB : ServerA, _registrations.State!.ServerId);
        // Still the attested key of this install.
        Assert.Equal("key-1", _registrations.State.KeyHandle);
    }

    [Fact]
    public async Task ATicketExpiredForLessThan60Days_IsRenewed_AfterThatTheDeviceAttestsAgain()
    {
        var first = await Registered();

        _clock.Now = Start.AddDays(30 + 59);
        Assert.IsType<RegistrationOutcome.Renewed>(await Run(RegistrationOccasion.Check));
        Assert.Single(_attestation.AttestedHashes);

        _clock.Now = _registrations.State!.ExpiresAt.AddDays(60);
        var again = Assert.IsType<RegistrationOutcome.Registered>(await Run(RegistrationOccasion.Check));

        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.Equal("key-2", _registrations.State.KeyHandle);
        Assert.DoesNotContain("\"ticket\"", RegistrationText(_relay.Sent("/v1/register").Last()), StringComparison.Ordinal);
        // The same server and no sign-in: the content key stays.
        Assert.Same(first.ContentKey, again.HandOver.ContentKey);
    }

    [Fact]
    public async Task ATicketTheRelayNoLongerTakes_IsDeleted_AndTheDeviceRegistersAgainInTheSameRun()
    {
        var first = await Registered();
        _relay.OnRegister = n => n == 2 ? FakeRelay.Json(200, """{"result":"ticket_invalid"}""") : FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt);

        var outcome = Assert.IsType<RegistrationOutcome.Registered>(await Run());

        Assert.Equal(1, _registrations.Clears);
        Assert.Equal(3, _relay.Sent("/v1/register").Count());
        Assert.Equal(3, _relay.Sent("/v1/challenge").Count());
        Assert.True(Wrapper(_relay.Sent("/v1/register").Last()).TryGetProperty("attestation", out _));
        Assert.DoesNotContain("\"ticket\"", RegistrationText(_relay.Sent("/v1/register").Last()), StringComparison.Ordinal);
        Assert.Equal("t1.k1.bmV3", _registrations.State!.Ticket.Value);
        Assert.Equal("key-2", _registrations.State.KeyHandle);
        Assert.Same(first.ContentKey, outcome.HandOver.ContentKey);
    }

    [Fact]
    public async Task ATicketInvalid_WhenTheNewRegistrationFailsToo_LeavesNoTicketBehind()
    {
        await Registered();
        _relay.OnRegister = n => n == 2 ? FakeRelay.Json(200, """{"result":"ticket_invalid"}""") : null;

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));
        Assert.Null(_registrations.State);

        // The next run starts from nothing.
        _relay.OnRegister = _ => FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt);
        Assert.IsType<RegistrationOutcome.Registered>(await Run());
    }

    // A refused assertion (relay.v1, 4.5) ---------------------------------------------------------

    private static readonly string[] RenewalThenNewRegistration =
        ["/v1/challenge", "/v1/register", "/v1/challenge", "/v1/register"];

    private int _mark;

    /// <summary>The requests that follow are the ones of the run under test.</summary>
    private void Mark() => _mark = _relay.Requests.Count;

    private RelayRequest[] Since() => [.. _relay.Requests.Skip(_mark)];

    private string[] Paths() => [.. Since().Select(r => r.Address.AbsolutePath)];

    private int Renewals() => Since().Count(r => r.Address.AbsolutePath == "/v1/register" && Wrapper(r).TryGetProperty("assertion", out _));

    /// <summary>The relay refuses the renewal (second register request) with <c>bad_assertion</c> and
    /// answers the third as <paramref name="afterwards"/> says.</summary>
    private void RefuseTheRenewal(Func<RelayResponse?> afterwards) =>
        _relay.OnRegister = n => n switch
        {
            2 => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_assertion"}"""),
            3 => afterwards(),
            _ => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt),
        };

    [Theory]
    [InlineData(RegistrationOccasion.AppStart, false)]
    [InlineData(RegistrationOccasion.SignIn, true)]
    public async Task ARefusedAssertion_IsFollowedByOneNewRegistration_AndTheNewTicketReplacesTheOldOne(RegistrationOccasion occasion, bool newContentKey)
    {
        var first = await Registered();
        RefuseTheRenewal(() => FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt));
        Mark();

        var outcome = Assert.IsType<RegistrationOutcome.Registered>(await Run(occasion));

        Assert.Equal(RenewalThenNewRegistration, Paths());
        Assert.Equal(1, Renewals());
        var register = Since().Where(r => r.Address.AbsolutePath == "/v1/register").ToArray();
        Assert.True(Wrapper(register[0]).TryGetProperty("assertion", out _));
        Assert.Contains("\"ticket\":\"t1.k1.dGlja2V01\"", RegistrationText(register[0]), StringComparison.Ordinal);
        Assert.True(Wrapper(register[1]).TryGetProperty("attestation", out _));
        Assert.DoesNotContain("\"ticket\"", RegistrationText(register[1]), StringComparison.Ordinal);

        // The stored registration was never cleared; the new one replaced it.
        Assert.Equal(0, _registrations.Clears);
        Assert.Equal("t1.k1.bmV3", _registrations.State!.Ticket.Value);
        Assert.Equal("key-2", _registrations.State.KeyHandle);
        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.Single(_attestation.AssertedHashes);
        Assert.Same(_registrations.State.Ticket, outcome.HandOver.Ticket);
        // Whether the content key is new follows the run's occasion, as for any other registration.
        Assert.Equal(newContentKey, !ReferenceEquals(first.ContentKey, outcome.HandOver.ContentKey));
        Assert.Same(_contentKeys.Key, outcome.HandOver.ContentKey);
    }

    public static TheoryData<int?, string, RegistrationOutcome> RefusalsOfTheNewRegistration() => new()
    {
        { 200, """{"result":"rejected","reason":"bad_attestation"}""", new RegistrationOutcome.Refused(RefusalClass.DeviceProof) },
        { 200, """{"result":"rejected","reason":"bad_assertion"}""", new RegistrationOutcome.Refused(RefusalClass.DeviceProof) },
        { 200, """{"result":"rejected","reason":"bad_token"}""", new RegistrationOutcome.Refused(RefusalClass.Request) },
        { 200, """{"result":"rejected","reason":"challenge_expired"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, """{"result":"rate_limited","retry_after":30}""", new RegistrationOutcome.RetryLater(RetryCause.RateLimited, TimeSpan.FromSeconds(30)) },
        { 200, """{"result":"unavailable","handed_off":false}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        // A ticket_invalid does not answer a first registration, so it is no answer to it.
        { 200, """{"result":"ticket_invalid"}""", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 200, "<html>captive portal</html>", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { 500, "", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
        { null, "", new RegistrationOutcome.RetryLater(RetryCause.Relay) },
    };

    [Theory]
    [MemberData(nameof(RefusalsOfTheNewRegistration))]
    public async Task ARefusedAssertion_WhenTheNewRegistrationIsRefusedToo_KeepsTheTicketAndTriesNoMore(int? status, string body, RegistrationOutcome expected)
    {
        await Registered();
        var (state, key) = (_registrations.State, _contentKeys.Key);
        RefuseTheRenewal(() => status is { } s ? FakeRelay.Json(s, body) : null);
        Mark();

        Assert.Equal(expected, Plain(await Run(RegistrationOccasion.SignIn)));

        // Exactly: the renewal, then one new registration. Never a second renewal.
        Assert.Equal(RenewalThenNewRegistration, Paths());
        Assert.Equal(1, Renewals());
        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.Single(_attestation.AssertedHashes);
        // The ticket and the content key are as they were, byte for byte; nothing was cleared or saved.
        Assert.Same(state, _registrations.State);
        Assert.Same(key, _contentKeys.Key);
        Assert.Equal(0, _registrations.Clears);
        Assert.Equal(1, _registrations.Saves);
        Assert.Equal(1, _contentKeys.Saves);
    }

    [Fact]
    public async Task ARefusedAssertion_WhenTheChallengeForTheNewRegistrationFails_KeepsTheTicket()
    {
        await Registered();
        var state = _registrations.State;
        RefuseTheRenewal(() => null);
        _relay.OnChallenge = n => n == 3 ? FakeRelay.Json(200, """{"result":"unavailable","handed_off":false}""") : FakeRelay.Json(200, $$"""{"challenge":"{{FakeRelay.Challenge1}}"}""");
        Mark();

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Relay), Plain(await Run()));

        Assert.Equal(["/v1/challenge", "/v1/register", "/v1/challenge"], Paths());
        Assert.Same(state, _registrations.State);
        Assert.Equal(0, _registrations.Clears);
    }

    public static TheoryData<string> AttestationTroubleAfterARefusedAssertion() => ["not supported", "try later", "key lost", "throws"];

    [Theory]
    [MemberData(nameof(AttestationTroubleAfterARefusedAssertion))]
    public async Task ARefusedAssertion_WhenTheDeviceCannotAttestNow_KeepsTheTicket(string trouble)
    {
        await Registered();
        var (state, key) = (_registrations.State, _contentKeys.Key);
        RefuseTheRenewal(() => FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt));
        _attestation.OnAttest = trouble switch
        {
            "not supported" => () => KeyAttestation.Failed(ProofStatus.NotSupported),
            "try later" => () => KeyAttestation.Failed(ProofStatus.TryLater),
            "key lost" => () => KeyAttestation.Failed(ProofStatus.KeyLost),
            _ => () => throw new InvalidOperationException("no service"),
        };
        Mark();

        var outcome = await Run();

        Assert.Equal(trouble == "not supported" ? new RegistrationOutcome.NotSupported() : new RegistrationOutcome.RetryLater(RetryCause.Attestation), outcome);
        // The renewal and the challenge for the new registration; the new registration itself is never sent.
        Assert.Equal(["/v1/challenge", "/v1/register", "/v1/challenge"], Paths());
        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.Same(state, _registrations.State);
        Assert.Same(key, _contentKeys.Key);
        Assert.Equal(0, _registrations.Clears);
    }

    [Fact]
    public async Task ARefusedAssertion_WhenTheNewTicketCannotBeStored_KeepsTheOldOne()
    {
        await Registered();
        var state = _registrations.State;
        RefuseTheRenewal(() => FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt));
        _registrations.FailSave = true;

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run());

        Assert.Same(state, _registrations.State);
        Assert.Equal(0, _registrations.Clears);
        Assert.Equal(1, Renewals());
    }

    [Fact]
    public async Task ARefusedAssertion_WhenTheNewContentKeyCannotBeStored_KeepsTicketAndKey()
    {
        await Registered();
        var (state, key) = (_registrations.State, _contentKeys.Key);
        RefuseTheRenewal(() => FakeRelay.Accepted("t1.k1.bmV3", ExpiresAt));
        _contentKeys.FailSave = true;

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run(RegistrationOccasion.SignIn));

        Assert.Same(state, _registrations.State);
        Assert.Same(key, _contentKeys.Key);
        Assert.Equal(0, _registrations.Clears);
    }

    [Fact]
    public async Task ABadAssertionToAFirstRegistration_IsARefusalOfTheDeviceProof_WithoutAnotherTry()
    {
        _relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_assertion"}""");

        Assert.Equal(new RegistrationOutcome.Refused(RefusalClass.DeviceProof), Plain(await Run()));

        Assert.Single(_relay.Sent("/v1/register"));
    }

    [Fact]
    public async Task AnAttestedKeyThatIsGone_IsReplacedByANewRegistrationInTheSameRun()
    {
        await Registered();
        _attestation.OnAssert = _ => KeyAssertion.Failed(ProofStatus.KeyLost);

        Assert.IsType<RegistrationOutcome.Registered>(await Run());

        Assert.Equal("key-2", _registrations.State!.KeyHandle);
        Assert.Equal(2, _relay.Sent("/v1/register").Count());
        Assert.True(Wrapper(_relay.Sent("/v1/register").Last()).TryGetProperty("attestation", out _));
    }

    [Fact]
    public async Task AnAssertionThatCannotBeMadeNow_IsTriedLater_AndTheTicketStays()
    {
        await Registered();
        var state = _registrations.State;

        _attestation.OnAssert = _ => KeyAssertion.Failed(ProofStatus.TryLater);
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Attestation), await Run());

        _attestation.OnAssert = _ => throw new InvalidOperationException("busy");
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Attestation), await Run());

        _attestation.OnAssert = _ => KeyAssertion.Failed(ProofStatus.NotSupported);
        Assert.IsType<RegistrationOutcome.NotSupported>(await Run());

        Assert.Same(state, _registrations.State);
        Assert.Single(_relay.Sent("/v1/register"));
    }

    [Fact]
    public async Task AnotherEnvironment_IsANewRegistration_NotARenewal()
    {
        await Registered();

        Assert.IsType<RegistrationOutcome.Registered>(await Run(RegistrationOccasion.Check, Request with { Environment = PushEnvironment.Development }));

        Assert.Contains("\"env\":\"development\"", RegistrationText(_relay.Sent("/v1/register").Last()), StringComparison.Ordinal);
        Assert.Equal("key-2", _registrations.State!.KeyHandle);
    }

    // The stores -----------------------------------------------------------------------------------

    [Fact]
    public async Task AStoreThatCannotBeRead_IsTriedLater_BeforeAnythingIsSent()
    {
        _registrations.FailLoad = true;

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run());
        Assert.Empty(_relay.Requests);
    }

    [Fact]
    public async Task ATicketThatCannotBeStored_IsNotHandedOver()
    {
        _registrations.FailSave = true;

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run());
        Assert.Null(_registrations.State);
    }

    [Fact]
    public async Task ANewContentKey_IsStoredBeforeTheTicket_SoAFailureNeverKeepsAKeyAnotherServerKnows()
    {
        await Registered();
        var oldState = _registrations.State;

        // Switching server: the new key cannot be stored, so the new ticket is not stored either.
        _contentKeys.FailSave = true;
        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run(request: Request with { ServerId = ServerB }));
        Assert.Same(oldState, _registrations.State);

        // The next run still sees the old server in the stored state and makes a new key again.
        _contentKeys.FailSave = false;
        var oldKey = _contentKeys.Key;
        var renewed = Assert.IsType<RegistrationOutcome.Renewed>(await Run(request: Request with { ServerId = ServerB }));
        Assert.NotSame(oldKey, renewed.HandOver.ContentKey);
    }

    [Fact]
    public async Task ATicketThatCannotBeDeleted_IsTriedLater()
    {
        await Registered();
        _registrations.FailClear = true;
        _relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"ticket_invalid"}""");

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Storage), await Run());
        Assert.Single(_attestation.AttestedHashes);
    }

    // The relay is the one compiled in -------------------------------------------------------------

    [Fact]
    public async Task EveryRequest_GoesToTheCompiledInRelay_WhateverTheAnswersSay()
    {
        _relay.OnChallenge = _ => new RelayResponse(200, Encoding.UTF8.GetBytes($$"""{"challenge":"{{FakeRelay.Challenge1}}"}"""));
        await Registered();
        await Run(RegistrationOccasion.SignIn, Request with { ServerId = ServerB });

        Assert.Equal(4, _relay.Requests.Count);
        Assert.All(_relay.Requests, r =>
        {
            Assert.Equal(Uri.UriSchemeHttps, r.Address.Scheme);
            Assert.Equal("push.example.test", r.Address.Authority);
            Assert.Contains(r.Address.AbsolutePath, new[] { "/v1/challenge", "/v1/register" });
            Assert.Empty(r.Address.Query);
        });
    }

    [Theory]
    [InlineData("push.studyatrium.app")]
    [InlineData("push.example.org:8443")]
    [InlineData("[2001:db8::1]")]
    public void ARelayHostOfTheContract_IsTaken(string host)
    {
        var relay = new RelayEndpoint(host, "studyatrium");

        Assert.Equal(host, relay.Host);
        Assert.Equal($"https://{host}/v1/challenge", relay.Challenge.ToString());
        Assert.Equal($"https://{host}/v1/register", relay.Register.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Push.Example.org")]
    [InlineData("push.example.org:443")]
    [InlineData("https://push.example.org")]
    [InlineData("push.example.org/v1")]
    [InlineData("user@push.example.org")]
    [InlineData("push.example.org?x=1")]
    [InlineData("push.example.org#x")]
    [InlineData("push example.org")]
    public void AnythingElse_IsNotARelayHost(string host) =>
        Assert.Throws<ArgumentException>(() => new RelayEndpoint(host, "studyatrium"));

    [Theory]
    [InlineData("")]
    [InlineData("StudyAtrium")]
    [InlineData("-studyatrium")]
    public void AnAppIdOfAnotherSyntax_IsNotTaken(string appId) =>
        Assert.Throws<ArgumentException>(() => new RelayEndpoint("push.example.org", appId));
}

using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>
/// The wiring of the relay registration: the server's signal, the registration, the hand-over to the server
/// and its repetition, and leaving. The relay, the device's stores and the server are fakes; the use cases
/// <see cref="DeviceRegistration"/> and <see cref="DeviceDeparture"/> are the real ones.
/// </summary>
public class RelayEnrollmentTests
{
    private const string AppId = "example-app";
    private const string ServerAText = "Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE";
    private const string ServerBText = "y4J1wmb7-jxobk1feAYQ1P_jpbv4C65Wqxmc61UiDfk";
    private const string TokenText = "7f9416226373137d28ddc3e2794130efcfef5f2044b86797c08ce1935727c935";

    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly long ExpiresAt = Start.AddDays(30).ToUnixTimeSeconds();
    private static readonly Uri ServerBase = new("https://studyatrium.example/");

    private static RelayOffer Offer(
        string? serverId = ServerAText, bool enabled = true, string? appId = AppId, string? contract = "relay.v1",
        params string[] types) =>
        new(enabled, appId, contract, serverId, types.Length == 0 ? ["alert"] : types);

    /// <summary>One device with its stores, a relay and a server; <see cref="NewProcess"/> starts the app again
    /// on the same device.</summary>
    private sealed class Device
    {
        public FakeClock Clock { get; } = new(Start);
        public FakeAttestation Attestation { get; } = new();
        public FakeRelay Relay { get; } = new() { OnRegister = n => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt) };
        public FakeRegistrationStore Registrations { get; } = new();
        public FakeContentKeyStore ContentKeys { get; } = new();
        public FakeMarkers Markers { get; } = new();
        public FakeOffers Offers { get; } = new() { Offer = Offer() };
        public FakeTokens Tokens { get; } = new() { Token = TokenText };
        public FakeServer Server { get; set; } = new();
        public RelayRuns Runs { get; private set; } = new();

        public RelayEndpoint Endpoint { get; } = new("push.example.test", AppId);

        public RelayEnrollment Enrollment => new(
            Endpoint, Attestation, Offers, Tokens,
            new DeviceRegistration(Endpoint, Attestation, Relay, Registrations, ContentKeys, Clock),
            Server, Markers, Runs, Clock);

        public RelayLeaving Leaving => new(new DeviceDeparture(Registrations, ContentKeys), Markers, Runs);

        public Task<RelayEnrollmentResult> RunAsync(CancellationToken cancellationToken = default) =>
            Enrollment.RunAsync(cancellationToken);

        public void NewProcess() => Runs = new RelayRuns();

        public int RelayRequests => Relay.Requests.Count;
    }

    // ---- The gates: each missing condition, and nothing happens ----

    [Fact]
    public async Task ADeviceThatCannotAttest_AsksNobodyAnything()
    {
        var device = new Device();
        device.Attestation.IsSupported = false;

        Assert.Equal(RelayEnrollmentResult.DeviceNotSupported, await device.RunAsync());
        Assert.Equal(0, device.Offers.Asked);
        Assert.Equal(0, device.Tokens.Asked);
        AssertNothingHappened(device);
    }

    [Fact]
    public async Task AServerWithoutTheRelayBlock_GetsNothingNew()
    {
        var device = new Device();
        device.Offers.Offer = null;

        Assert.Equal(RelayEnrollmentResult.NotOffered, await device.RunAsync());
        Assert.Equal(0, device.Tokens.Asked);
        AssertNothingHappened(device);
    }

    public static TheoryData<RelayOffer> OffersTheAppDoesNotTake => new()
    {
        Offer(enabled: false),
        Offer(contract: "relay.v2"),
        Offer(contract: "RELAY.V1"),
        Offer(contract: null),
        Offer(appId: "another-app"),
        Offer(appId: "EXAMPLE-APP"),
        Offer(appId: null),
        Offer(serverId: null),
        Offer(serverId: "not-a-server-id"),
        Offer(serverId: ServerAText + "A"),
        Offer(types: ["liveactivity"]),
        Offer(types: ["background"]),
        Offer(types: ["Alert"]),
        new RelayOffer(true, AppId, "relay.v1", ServerAText, []),
        new RelayOffer(true, AppId, "relay.v1", ServerAText, null),
    };

    [Theory]
    [MemberData(nameof(OffersTheAppDoesNotTake))]
    public async Task AnOfferThatFailsAGate_IsIgnored(RelayOffer offer)
    {
        var device = new Device();
        device.Offers.Offer = offer;

        Assert.Equal(RelayEnrollmentResult.NotOffered, await device.RunAsync());
        AssertNothingHappened(device);
    }

    [Fact]
    public async Task AnOfferSourceThatFails_ReadsAsNoOffer()
    {
        var device = new Device();
        device.Offers.Fail = true;

        Assert.Equal(RelayEnrollmentResult.NotOffered, await device.RunAsync());
        AssertNothingHappened(device);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not hex")]
    [InlineData("7f94")]
    public async Task WithoutAUsablePushToken_NothingIsRegistered(string? token)
    {
        var device = new Device();
        device.Tokens.Token = token;

        Assert.Equal(RelayEnrollmentResult.NoToken, await device.RunAsync());
        AssertNothingHappened(device);
    }

    private static void AssertNothingHappened(Device device)
    {
        Assert.Equal(0, device.RelayRequests);
        Assert.Empty(device.Server.HandOvers);
        Assert.Null(device.Registrations.State);
        Assert.Null(device.ContentKeys.Key);
        Assert.Null(device.Markers.Value);
    }

    [Fact]
    public async Task TheTypes_AreAlertAndLiveActivityAsTheServerListsThem_NeverBackground()
    {
        var device = new Device();
        device.Offers.Offer = Offer(types: ["background", "liveactivity", "alert", "something-new"]);

        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
        Assert.Equal([PushType.Alert, PushType.LiveActivity], device.Registrations.State!.Types);
    }

    [Fact]
    public async Task OnlyAlert_WhenTheServerListsOnlyAlert()
    {
        var device = new Device();
        device.Offers.Offer = Offer(types: ["alert", "background"]);

        await device.RunAsync();

        Assert.Equal([PushType.Alert], device.Registrations.State!.Types);
        Assert.Equal(PushEnvironment.Production, device.Registrations.State.Environment);
        Assert.Equal(ServerAText, device.Registrations.State.ServerId.Value);
    }

    // ---- Every outcome of the registration ----

    [Fact]
    public async Task Registered_HandsTheTicketAndTheKeyToTheServer()
    {
        var device = new Device();

        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        var handOver = Assert.Single(device.Server.HandOvers);
        Assert.Equal(device.Registrations.State!.Ticket, handOver.Ticket);
        Assert.Same(device.ContentKeys.Key, handOver.ContentKey);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(ExpiresAt), handOver.ExpiresAt);
        Assert.Equal(RelayHandOverMarker.Of(device.Registrations.State.ServerId, handOver), device.Markers.Value);
        Assert.Single(device.Attestation.AttestedHashes);
    }

    [Fact]
    public async Task NothingToDo_WithTheServerHoldingIt_SendsNothing()
    {
        var device = new Device();
        await device.RunAsync();
        var requests = device.RelayRequests;

        Assert.Equal(RegistrationOccasion.Check, device.Runs.Occasion);
        Assert.Equal(RelayEnrollmentResult.AlreadyHandedOver, await device.RunAsync());

        Assert.Equal(requests, device.RelayRequests);
        Assert.Single(device.Server.HandOvers);
    }

    [Fact]
    public async Task Renewed_AtTheNextAppStart_HandsTheNewTicketOver()
    {
        var device = new Device();
        await device.RunAsync();
        var firstKey = device.ContentKeys.Key;
        device.NewProcess();

        Assert.Equal(RegistrationOccasion.AppStart, device.Runs.Occasion);
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.Equal(2, device.Server.HandOvers.Count);
        Assert.NotEqual(device.Server.HandOvers[0].Ticket, device.Server.HandOvers[1].Ticket);
        Assert.Single(device.Attestation.AttestedHashes);
        Assert.Single(device.Attestation.AssertedHashes);
        Assert.Same(firstKey, device.Server.HandOvers[1].ContentKey);
    }

    [Fact]
    public async Task NotSupported_FromTheAttestation_IsSilent()
    {
        var device = new Device();
        device.Attestation.OnAttest = () => KeyAttestation.Failed(ProofStatus.NotSupported);

        Assert.Equal(RelayEnrollmentResult.DeviceNotSupported, await device.RunAsync());
        Assert.Empty(device.Server.HandOvers);
    }

    [Fact]
    public async Task Refused_PausesTheRunsOfThisProcess_UntilTheNextStart()
    {
        var device = new Device();
        device.Relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_attestation"}""");

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());
        var requests = device.RelayRequests;
        Assert.Equal(RelayEnrollmentResult.Paused, await device.RunAsync());
        Assert.Equal(requests, device.RelayRequests);

        device.Relay.OnRegister = n => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt);
        device.NewProcess();
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
    }

    [Fact]
    public async Task RateLimited_PausesForTheTimeTheRelayNamed()
    {
        var device = new Device();
        device.Relay.OnRegister = _ => FakeRelay.Json(429, """{"result":"rate_limited","retry_after":120}""");

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());
        device.Clock.Now = Start.AddSeconds(119);
        Assert.Equal(RelayEnrollmentResult.Paused, await device.RunAsync());

        device.Relay.OnRegister = n => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt);
        device.Clock.Now = Start.AddSeconds(120);
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
    }

    [Fact]
    public async Task RetryLater_WithoutAnAnswer_TriesAgainAtTheNextRun()
    {
        var device = new Device();
        device.Relay.OnChallenge = _ => null;

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());
        Assert.Equal(RegistrationOccasion.AppStart, device.Runs.Occasion);

        device.Relay.OnChallenge = _ => FakeRelay.Json(200, $$"""{"challenge":"{{FakeRelay.Challenge1}}"}""");
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
    }

    [Fact]
    public async Task RetryLater_WhenTheKeychainCannotBeRead_TouchesNothing()
    {
        var device = new Device();
        device.Registrations.FailLoad = true;

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());
        Assert.Equal(0, device.RelayRequests);
        Assert.Empty(device.Server.HandOvers);
    }

    // ---- The hand-over is repeated until it succeeded ----

    [Fact]
    public async Task AFailedHandOver_IsSentAgainAtTheNextRun()
    {
        var device = new Device();
        device.Server.Accept = false;

        Assert.Equal(RelayEnrollmentResult.HandOverFailed, await device.RunAsync());
        Assert.StartsWith(RelayHandOverMarker.PendingPrefix, device.Markers.Value);

        device.Server.Accept = true;
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.Equal(2, device.Server.HandOvers.Count);
        Assert.Equal(device.Server.HandOvers[0].Ticket, device.Server.HandOvers[1].Ticket);
        Assert.Same(device.Server.HandOvers[0].ContentKey, device.Server.HandOvers[1].ContentKey);
        Assert.Equal(RelayEnrollmentResult.AlreadyHandedOver, await device.RunAsync());
        Assert.Equal(2, device.Server.HandOvers.Count);
    }

    [Fact]
    public async Task AServerThatThrows_IsAFailedHandOver()
    {
        var device = new Device();
        device.Server.Throw = true;

        Assert.Equal(RelayEnrollmentResult.HandOverFailed, await device.RunAsync());
    }

    [Fact]
    public async Task AMarkerStoreThatFails_OnlyMeansTheHandOverIsRepeated()
    {
        var device = new Device();
        device.Markers.Fail = true;

        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
        Assert.Equal(2, device.Server.HandOvers.Count);
    }

    // ---- Sign-in, server switch, leaving ----

    [Fact]
    public async Task ASignIn_RenewsAndMakesANewContentKey()
    {
        var device = new Device();
        await device.RunAsync();
        var firstKey = device.ContentKeys.Key!;

        device.Runs.SignedIn();
        Assert.Equal(RegistrationOccasion.SignIn, device.Runs.Occasion);
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.NotEqual(firstKey.KeyId, device.ContentKeys.Key!.KeyId);
        Assert.Same(device.ContentKeys.Key, device.Server.HandOvers[^1].ContentKey);
        Assert.Equal(RegistrationOccasion.Check, device.Runs.Occasion);
    }

    [Fact]
    public async Task AnotherServerId_GetsANewContentKey()
    {
        var device = new Device();
        await device.RunAsync();
        var firstKey = device.ContentKeys.Key!;

        device.Offers.Offer = Offer(serverId: ServerBText);
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.NotEqual(firstKey.KeyId, device.ContentKeys.Key!.KeyId);
        Assert.Equal(ServerBText, device.Registrations.State!.ServerId.Value);
    }

    [Fact]
    public async Task AServerSwitch_AsksTheOldServerToDelete_AndRegistersFromTheStartForTheNewOne()
    {
        var device = new Device();
        var serverA = device.Server;
        await device.RunAsync();
        var firstKey = device.ContentKeys.Key!;

        // The hand-over steps: the request the before-sign-out chain sends to the old server, then the wipe.
        using var deletion = await device.Leaving.CreateServerDeletion(ServerBase);
        Assert.NotNull(deletion);
        Assert.Equal(HttpMethod.Delete, deletion.Method);
        Assert.Equal(new Uri(ServerBase, "api/push/relay-registration"), deletion.RequestUri);
        Assert.Equal(DepartureOutcome.Done, await device.Leaving.LeaveAsync());
        Assert.Null(device.ContentKeys.Key);
        Assert.Null(device.Registrations.State);
        Assert.Null(device.Markers.Value);

        // Signed in on the new server.
        device.Server = new FakeServer();
        device.Offers.Offer = Offer(serverId: ServerBText);
        device.Runs.SignedIn();
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.Single(serverA.HandOvers);
        var handOver = Assert.Single(device.Server.HandOvers);
        Assert.NotEqual(firstKey.KeyId, handOver.ContentKey.KeyId);
        Assert.Equal(2, device.Attestation.AttestedHashes.Count);
        Assert.Empty(device.Attestation.AssertedHashes);
        Assert.Equal(ServerBText, device.Registrations.State!.ServerId.Value);
    }

    [Fact]
    public async Task AfterLeaving_TheNextSignInRegistersFromTheStart()
    {
        var device = new Device();
        await device.RunAsync();
        var first = device.Registrations.State!;
        var firstKey = device.ContentKeys.Key!;

        await device.Leaving.LeaveAsync();
        device.Runs.SignedIn();
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());

        Assert.Equal(2, device.Attestation.AttestedHashes.Count);
        Assert.Empty(device.Attestation.AssertedHashes);
        Assert.NotEqual(first.KeyHandle, device.Registrations.State!.KeyHandle);
        Assert.NotEqual(firstKey.KeyId, device.ContentKeys.Key!.KeyId);
        Assert.Equal(2, device.Server.HandOvers.Count);
    }

    [Fact]
    public async Task Leaving_LiftsAPause()
    {
        var device = new Device();
        device.Relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_token"}""");
        await device.RunAsync();
        Assert.Equal(RelayEnrollmentResult.Paused, await device.RunAsync());

        await device.Leaving.LeaveAsync();
        device.Relay.OnRegister = n => FakeRelay.Accepted("t1.k1.dGlja2V0" + n, ExpiresAt);
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
    }

    [Fact]
    public async Task WithoutAMarker_SigningOutSendsNothingNew()
    {
        var device = new Device();

        Assert.Null(await device.Leaving.CreateServerDeletion(ServerBase));
    }

    [Fact]
    public async Task AHandOverWithoutAnAnswer_IsDeletedAtSignOutAsWell()
    {
        var device = new Device();
        device.Server.Accept = false;
        await device.RunAsync();

        using var deletion = await device.Leaving.CreateServerDeletion(ServerBase);
        Assert.NotNull(deletion);
    }

    [Fact]
    public async Task Leaving_WithStoresThatFail_ReportsItAndDoesNotThrow()
    {
        var device = new Device();
        await device.RunAsync();
        device.ContentKeys.FailClear = true;
        device.Markers.Fail = true;

        Assert.Equal(DepartureOutcome.StorageFailed, await device.Leaving.LeaveAsync());
        Assert.Null(device.Registrations.State);
    }

    [Fact]
    public async Task Leaving_StopsARunInProgress_AndDeletesAfterIt()
    {
        var device = new Device();
        device.Server.Hold = new TaskCompletionSource();
        var run = device.RunAsync();
        await device.Server.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(DepartureOutcome.Done, await device.Leaving.LeaveAsync());

        Assert.Equal(RelayEnrollmentResult.Stopped, await run.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Null(device.ContentKeys.Key);
        Assert.Null(device.Registrations.State);
        Assert.Null(device.Markers.Value);
    }

    // ---- Bounded, one at a time, never throws ----

    [Fact]
    public async Task OneRunAtATime()
    {
        var device = new Device();
        device.Server.Hold = new TaskCompletionSource();
        var first = device.RunAsync();
        await device.Server.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(RelayEnrollmentResult.Busy, await device.RunAsync());

        device.Server.Hold.SetResult();
        Assert.Equal(RelayEnrollmentResult.HandedOver, await first.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task TheCallersCancellation_EndsTheRunWithoutAnException()
    {
        var device = new Device();
        device.Server.Hold = new TaskCompletionSource();
        using var cancel = new CancellationTokenSource();
        var run = device.RunAsync(cancel.Token);
        await device.Server.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await cancel.CancelAsync();

        Assert.Equal(RelayEnrollmentResult.Stopped, await run.WaitAsync(TimeSpan.FromSeconds(10)));
        device.Server.Hold = null;
        Assert.Equal(RelayEnrollmentResult.HandedOver, await device.RunAsync());
    }

    [Fact]
    public async Task AnAlreadyCancelledCaller_GetsStopped()
    {
        var device = new Device();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        Assert.Equal(RelayEnrollmentResult.Stopped, await device.RunAsync(cancel.Token));
        Assert.Equal(0, device.RelayRequests);
    }

    // ---- What the status report reads ----

    [Fact]
    public async Task EveryRunLeavesItsResult_ForTheStatusReport()
    {
        var device = new Device();
        Assert.Null(device.Runs.LastResult);

        device.Server.Accept = false;
        await device.RunAsync();
        Assert.Equal(RelayEnrollmentResult.HandOverFailed, device.Runs.LastResult);

        device.Server.Accept = true;
        await device.RunAsync();
        Assert.Equal(RelayEnrollmentResult.HandedOver, device.Runs.LastResult);
    }

    // ---- The support code of the last failed run ----

    [Fact]
    public async Task ARunThatIsRefused_LeavesTheRelaysReason_AndThePauseKeepsIt()
    {
        var device = new Device();
        Assert.Null(device.Runs.LastFailure);
        device.Relay.OnRegister = _ => FakeRelay.Json(200, """{"result":"rejected","reason":"bad_attestation"}""");

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());
        Assert.Equal("rejected:bad_attestation", device.Runs.LastFailure?.Value);

        Assert.Equal(RelayEnrollmentResult.Paused, await device.RunAsync());
        Assert.Equal("rejected:bad_attestation", device.Runs.LastFailure?.Value);
    }

    [Theory]
    [InlineData(429, """{"result":"rate_limited","retry_after":120}""", "rate_limited")]
    [InlineData(503, """{"result":"unavailable","handed_off":false}""", "retry:unavailable")]
    [InlineData(403, "blocked by the edge", "retry:register_unreadable:403")]
    public async Task ARunThatCouldNotRegister_LeavesItsCode(int status, string body, string code)
    {
        var device = new Device();
        device.Relay.OnRegister = _ => FakeRelay.Json(status, body);

        Assert.Equal(RelayEnrollmentResult.NotRegistered, await device.RunAsync());

        Assert.Equal(code, device.Runs.LastFailure?.Value);
    }

    [Fact]
    public async Task APushTokenThatIsMissing_AndAHandOverThatFailed_LeaveTheirCodes()
    {
        var device = new Device();
        device.Tokens.Token = null;
        Assert.Equal(RelayEnrollmentResult.NoToken, await device.RunAsync());
        Assert.Equal("pending:no_token", device.Runs.LastFailure?.Value);

        device.Tokens.Token = TokenText;
        device.Server.Accept = false;
        Assert.Equal(RelayEnrollmentResult.HandOverFailed, await device.RunAsync());
        Assert.Equal("pending:handover_failed", device.Runs.LastFailure?.Value);
    }

    [Fact]
    public async Task ARunThatSucceeds_ClearsTheCode_AndLeavingForgetsIt()
    {
        var device = new Device();
        device.Relay.OnChallenge = _ => null;
        await device.RunAsync();
        Assert.Equal("retry:challenge_no_answer", device.Runs.LastFailure?.Value);

        device.Relay.OnChallenge = _ => FakeRelay.Json(200, $$"""{"challenge":"{{FakeRelay.Challenge1}}"}""");
        await device.RunAsync();
        Assert.Null(device.Runs.LastFailure);

        device.Relay.OnChallenge = _ => null;
        device.NewProcess();
        await device.RunAsync();
        Assert.NotNull(device.Runs.LastFailure);
        await device.Leaving.LeaveAsync();
        Assert.Null(device.Runs.LastFailure);
    }

    [Fact]
    public async Task TheCode_NeverHoldsAnythingTheRunHandled()
    {
        // Every way a run fails, with the relay answering text that carries the device's own values.
        var device = new Device();
        var codes = new List<string>();
        var bodies = new[]
        {
            $$"""{"result":"rejected","reason":"bad_token","ticket":"t1.k1.dGlja2V0","token":"{{TokenText}}","server":"{{ServerAText}}"}""",
            $"{TokenText} {ServerAText} t1.k1.dGlja2V0 SECRET",
        };
        foreach (var body in bodies)
        {
            device.NewProcess();
            device.Relay.OnRegister = _ => FakeRelay.Json(200, body);
            await device.RunAsync();
            codes.Add(device.Runs.LastFailure!.Value.Value);
        }

        foreach (var code in codes)
        {
            Assert.Matches("^[a-z0-9_:.]{1,48}$", code);
            foreach (var secret in new[] { TokenText, ServerAText, ServerBText, "t1.k1", "dGlja2V0", "SECRET", "key-1" })
                Assert.DoesNotContain(secret, code, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ARunThatFindsAnotherInProgress_DoesNotReplaceTheLastResult()
    {
        var device = new Device();
        await device.RunAsync();
        var hold = new TaskCompletionSource();
        device.Server.Hold = hold;
        device.Markers.Clear();
        var first = device.RunAsync();
        await device.Server.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(RelayEnrollmentResult.Busy, await device.RunAsync());
        Assert.Equal(RelayEnrollmentResult.HandedOver, device.Runs.LastResult);

        hold.SetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task TheConfirmedHandOver_KeepsItsTime_AcrossRestartsAndRepeatedRuns()
    {
        var device = new Device();
        await device.RunAsync();
        Assert.Equal(Start, device.Markers.ConfirmedAt);

        device.Clock.Now = Start.AddHours(3);
        Assert.Equal(RelayEnrollmentResult.AlreadyHandedOver, await device.RunAsync());
        Assert.Equal(Start, device.Markers.ConfirmedAt);
        Assert.True(RelayHandOverMarker.IsConfirmed(device.Markers.Value));
    }

    [Fact]
    public async Task AFailedHandOver_StoresNoConfirmationTime()
    {
        var device = new Device();
        device.Server.Accept = false;
        await device.RunAsync();

        Assert.Null(device.Markers.ConfirmedAt);
        Assert.False(RelayHandOverMarker.IsConfirmed(device.Markers.Value));
    }

    [Fact]
    public async Task Leaving_ForgetsTheTimeAndTheLastResultWithTheMarker()
    {
        var device = new Device();
        await device.RunAsync();

        await device.Leaving.LeaveAsync();

        Assert.Null(device.Markers.Value);
        Assert.Null(device.Markers.ConfirmedAt);
        Assert.Null(device.Runs.LastResult);
    }

    [Fact]
    public void ARunHasATimeLimit() => Assert.Equal(TimeSpan.FromSeconds(60), RelayEnrollment.TimeLimit);

    // ---- What the server is given ----

    [Fact]
    public void TheBody_IsWhatTheServerReads()
    {
        var key = ContentKey.From(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(), "kid-1")!;
        var handOver = new RelayHandOver(Ticket.Parse("t1.k1.dGlja2V0")!, DateTimeOffset.FromUnixTimeSeconds(ExpiresAt), FakeRelay.DeviceRef, key);

        var body = RelayRegistrationBody.From(handOver);

        Assert.Equal("t1.k1.dGlja2V0", body.Ticket);
        Assert.Equal(ExpiresAt, body.TicketExpiresAt);
        Assert.Equal("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", body.ContentKey);
        Assert.Equal("kid-1", body.ContentKeyId);
        Assert.Equal(FakeRelay.DeviceRef, body.DeviceRef);
        Assert.Null(RelayRegistrationBody.From(new RelayHandOver(handOver.Ticket, handOver.ExpiresAt, "", key)).DeviceRef);
    }

    [Fact]
    public void TheMarker_ChangesWithEveryPartOfTheHandOver()
    {
        var serverA = ServerId.Parse(ServerAText)!;
        var key = ContentKey.Create();
        var handOver = new RelayHandOver(Ticket.Parse("t1.k1.dGlja2V0")!, DateTimeOffset.FromUnixTimeSeconds(ExpiresAt), FakeRelay.DeviceRef, key);
        var marker = RelayHandOverMarker.Of(serverA, handOver);

        Assert.Equal(marker, RelayHandOverMarker.Of(serverA, handOver));
        Assert.NotEqual(marker, RelayHandOverMarker.Of(ServerId.Parse(ServerBText)!, handOver));
        Assert.NotEqual(marker, RelayHandOverMarker.Of(serverA, new RelayHandOver(Ticket.Parse("t1.k1.dGlja2V1")!, handOver.ExpiresAt, handOver.DeviceRef, key)));
        Assert.NotEqual(marker, RelayHandOverMarker.Of(serverA, new RelayHandOver(handOver.Ticket, handOver.ExpiresAt.AddSeconds(1), handOver.DeviceRef, key)));
        Assert.NotEqual(marker, RelayHandOverMarker.Of(serverA, new RelayHandOver(handOver.Ticket, handOver.ExpiresAt, "", key)));
        Assert.NotEqual(marker, RelayHandOverMarker.Of(serverA, new RelayHandOver(handOver.Ticket, handOver.ExpiresAt, handOver.DeviceRef, ContentKey.Create())));
        Assert.NotEqual(marker, RelayHandOverMarker.Pending(marker));
    }

    // ---- Fakes of the app's ports ----

    internal sealed class FakeOffers : IRelayOfferSource
    {
        public RelayOffer? Offer { get; set; }
        public bool Fail { get; set; }
        public int Asked { get; private set; }

        public Task<RelayOffer?> GetAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Fail ? throw new HttpRequestException("offline") : Task.FromResult(Offer);
        }
    }

    internal sealed class FakeTokens : IPushTokenSource
    {
        public string? Token { get; set; }
        public int Asked { get; private set; }

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(Token);
        }
    }

    internal sealed class FakeServer : IServerRelayRegistration
    {
        public List<RelayHandOver> HandOvers { get; } = [];
        public bool Accept { get; set; } = true;
        public bool Throw { get; set; }
        public TaskCompletionSource? Hold { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<bool> SetAsync(RelayHandOver handOver, CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            if (Hold is { } hold)
                await hold.Task.WaitAsync(cancellationToken);
            if (Throw)
                throw new HttpRequestException("offline");
            HandOvers.Add(handOver);
            return Accept;
        }
    }

    internal sealed class FakeMarkers : IRelayHandOverMarkerStore
    {
        private string? _value;

        public bool Fail { get; set; }

        private DateTimeOffset? _confirmedAt;

        public string? Value => _value;

        public DateTimeOffset? ConfirmedAt => _confirmedAt;

        public DateTimeOffset? LoadConfirmedAt() => Fail ? throw new InvalidOperationException("prefs") : _confirmedAt;

        public void SaveConfirmedAt(DateTimeOffset confirmedAt)
        {
            if (Fail)
                throw new InvalidOperationException("prefs");
            _confirmedAt = confirmedAt;
        }

        public string? Load() => Fail ? throw new InvalidOperationException("prefs") : _value;

        public void Save(string marker)
        {
            if (Fail)
                throw new InvalidOperationException("prefs");
            _value = marker;
        }

        public void Clear()
        {
            if (Fail)
                throw new InvalidOperationException("prefs");
            _value = null;
            _confirmedAt = null;
        }
    }
}

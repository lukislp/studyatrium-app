using System.Text;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>
/// The ticket, the content key, the push token and what the user wrote never show up in the text of a
/// value: not in ToString, so not in a log line, an exception message or a debugger tooltip built from it.
/// </summary>
public class RelaySecretsTests
{
    private const string TicketText = "t1.k1.U0VDUkVULVRJQ0tFVA";
    private const string TokenText = "5ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7";
    private const string KeyHandle = "SECRET-KEY-HANDLE";
    private const string KeyId = "SECRET-KID";

    private static readonly byte[] KeyBytes = [.. Enumerable.Range(0xA0, 32).Select(i => (byte)i)];
    private static readonly Ticket Ticket = Ticket.Parse(TicketText)!;
    private static readonly PushToken Token = PushToken.Parse(TokenText)!;
    private static readonly ContentKey Key = ContentKey.From(KeyBytes, KeyId)!;
    private static readonly ServerId Server = ServerId.Parse("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE")!;
    private static readonly Challenge Challenge1 = Challenge.Parse(FakeRelay.Challenge1)!;

    private static readonly string[] Secrets =
    [
        TicketText, "U0VDUkVULVRJQ0tFVA", TokenText, KeyHandle, KeyId, "SECRET-TITLE", "SECRET-BODY",
        Convert.ToHexString(KeyBytes), Convert.ToHexStringLower(KeyBytes), Convert.ToBase64String(KeyBytes),
        StrictBase64Url.Encode(KeyBytes),
    ];

    private static void AssertSilent(object value)
    {
        foreach (var text in new[] { value.ToString()!, $"{value}", string.Format("{0}", value) })
            foreach (var secret in Secrets)
                Assert.False(text.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{value.GetType().Name} prints a secret.");
    }

    [Fact]
    public void TheValuesTheDeviceHolds_DoNotPrintTheirSecrets()
    {
        var request = new DeviceRegistrationRequest(RelayPlatform.Ios, Server, Token, PushEnvironment.Production, [PushType.Alert]);
        var state = new DeviceRegistrationState(
            Ticket, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, FakeRelay.DeviceRef, KeyHandle,
            Server, Token, PushEnvironment.Production, [PushType.Alert]);
        var handOver = new RelayHandOver(Ticket, DateTimeOffset.UnixEpoch, FakeRelay.DeviceRef, Key);

        AssertSilent(Ticket);
        AssertSilent(Token);
        AssertSilent(Key);
        AssertSilent(request);
        AssertSilent(state);
        AssertSilent(handOver);
        AssertSilent(new RegistrationOutcome.Registered(handOver));
        AssertSilent(new RegistrationOutcome.Renewed(handOver));
        AssertSilent(new RegistrationOutcome.NothingToDo(handOver));
    }

    [Fact]
    public void WhatGoesToTheServer_DoesNotPrintItsSecrets()
    {
        var handOver = new RelayHandOver(Ticket, DateTimeOffset.UnixEpoch, FakeRelay.DeviceRef, Key);

        AssertSilent(RelayRegistrationBody.From(handOver));
        // The marker is stored outside the keychain: it is a digest and holds none of the values.
        AssertSilent(RelayHandOverMarker.Of(Server, handOver));
        AssertSilent(RelayHandOverMarker.Pending(RelayHandOverMarker.Of(Server, handOver)));
        AssertSilent(new RelayOffer(true, "example-app", "relay.v1", Server.Value, ["alert"]));
        AssertSilent(new RelayPlan(RelayPlatform.Ios, Server, [PushType.Alert]));
        AssertSilent(new RelayRuns());
    }

    [Fact]
    public async Task ARunWhosePortsFailWithASecretInTheirMessage_LeavesNoTraceInItsResult()
    {
        var store = new FakeRegistrationStore();
        var keys = new FakeContentKeyStore();
        var relay = new RelayEndpoint("push.example.test", "example-app");
        var attestation = new FakeAttestation();
        var enrollment = new RelayEnrollment(
            relay, attestation, new LeakyOffers(), new LeakyTokens(),
            new DeviceRegistration(relay, attestation, new FakeRelay(), store, keys, new FakeClock(DateTimeOffset.UnixEpoch)),
            new LeakyServer(), new LeakyMarkers(), new RelayRuns(), new FakeClock(DateTimeOffset.UnixEpoch));

        var result = await enrollment.RunAsync();

        AssertSilent(result);
    }

    private sealed class LeakyOffers : IRelayOfferSource
    {
        public Task<RelayOffer?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<RelayOffer?>(new RelayOffer(true, "example-app", "relay.v1", Server.Value, ["alert"]));
    }

    private sealed class LeakyTokens : IPushTokenSource
    {
        public Task<string?> GetTokenAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(TokenText);
    }

    private sealed class LeakyServer : IServerRelayRegistration
    {
        public Task<bool> SetAsync(RelayHandOver handOver, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(handOver.Ticket.Value + KeyId + TokenText);
    }

    private sealed class LeakyMarkers : IRelayHandOverMarkerStore
    {
        public string? Load() => throw new InvalidOperationException(TicketText);

        public void Save(string marker) => throw new InvalidOperationException(TicketText);

        public DateTimeOffset? LoadConfirmedAt() => throw new InvalidOperationException(TicketText);

        public void SaveConfirmedAt(DateTimeOffset confirmedAt) => throw new InvalidOperationException(TicketText);

        public void Clear() => throw new InvalidOperationException(TicketText);
    }

    [Fact]
    public void WhatTravelsToAndFromTheRelay_DoesNotPrintItsSecrets()
    {
        var document = RegistrationDocument.Create("example-app", RelayPlatform.Ios, PushEnvironment.Production, Token, [PushType.Alert], Server, Ticket)!;
        var wrapper = RegisterWrapper.Build(Challenge1, document, KeyBytes)!;
        var answer = FakeRelay.Accepted(TicketText, 1_800_000_000);

        AssertSilent(document);
        AssertSilent(document.Bytes);
        AssertSilent(new RelayRequest(new Uri("https://push.example.test/v1/register"), wrapper, RelayAnswers.MaxBodyBytes));
        AssertSilent(answer);
        AssertSilent(RelayAnswers.ReadRegister(answer));
        AssertSilent(KeyAttestation.Made(KeyHandle, KeyBytes));
        AssertSilent(KeyAssertion.Made(KeyBytes));
    }

    [Fact]
    public void AnOpenedAlert_DoesNotPrintWhatTheUserWrote()
    {
        var plaintext = Encoding.UTF8.GetBytes("""{"body":"SECRET-BODY","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"SECRET-TITLE"}""");
        var nonce = new byte[12];
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using (var gcm = new System.Security.Cryptography.AesGcm(KeyBytes, 16))
            gcm.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes($"example-app\0alert\0{KeyId}"));

        var content = AlertContent.Open(Key, "example-app", PushType.Alert, StrictBase64Url.Encode([.. nonce, .. ciphertext, .. tag]))!;

        Assert.Equal("SECRET-TITLE", content.Title);
        AssertSilent(content);
    }

    [Fact]
    public async Task APortThatFailsWithASecretInItsMessage_LeavesNoTraceInTheOutcome()
    {
        var attestation = new FakeAttestation { OnAttest = () => throw new InvalidOperationException(TicketText + KeyHandle) };
        var registration = new DeviceRegistration(
            new RelayEndpoint("push.example.test", "example-app"), attestation, new FakeRelay(),
            new FakeRegistrationStore(), new FakeContentKeyStore(), new FakeClock(DateTimeOffset.UnixEpoch));

        var outcome = await registration.RunAsync(
            new DeviceRegistrationRequest(RelayPlatform.Ios, Server, Token, PushEnvironment.Production, [PushType.Alert]), RegistrationOccasion.AppStart);

        Assert.Equal(new RegistrationOutcome.RetryLater(RetryCause.Attestation), outcome);
        AssertSilent(outcome);
    }

    [Fact]
    public async Task LeavingAServer_WithStoresThatFailWithASecretInTheirMessage_LeavesNoTraceInTheOutcome()
    {
        var registrations = new FakeRegistrationStore
        {
            FailClear = true,
            State = new DeviceRegistrationState(
                Ticket, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, FakeRelay.DeviceRef, KeyHandle,
                Server, Token, PushEnvironment.Production, [PushType.Alert]),
        };

        var outcome = await new DeviceDeparture(registrations, new LeakyKeyStore()).LeaveAsync();

        Assert.Equal(DepartureOutcome.StorageFailed, outcome);
        AssertSilent(outcome);
        AssertSilent(new DeviceDeparture(registrations, new LeakyKeyStore()));
    }

    private sealed class LeakyKeyStore : IRelayContentKeyStore
    {
        public Task<ContentKey?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult<ContentKey?>(Key);

        public Task SaveAsync(ContentKey key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ClearAsync(CancellationToken cancellationToken) => throw new InvalidOperationException(KeyId + TicketText + KeyHandle);
    }
}

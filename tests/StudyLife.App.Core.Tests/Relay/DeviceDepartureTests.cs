using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>Leaving a server (relay.v1, section 9, "Leaving").</summary>
public class DeviceDepartureTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly ServerId ServerA = ServerId.Parse("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE")!;
    private static readonly PushToken Token = PushToken.Parse("7f9416226373137d28ddc3e2794130efcfef5f2044b86797c08ce1935727c935")!;

    private static readonly DeviceRegistrationRequest Request =
        new(RelayPlatform.Ios, ServerA, Token, PushEnvironment.Production, [PushType.Alert, PushType.Background]);

    private readonly List<string> _log = [];
    private readonly FakeClock _clock = new(Start);
    private readonly FakeAttestation _attestation = new();
    private readonly FakeRegistrationStore _registrations = new();
    private readonly FakeContentKeyStore _contentKeys = new();
    private readonly FakeRelay _relay = new();

    public DeviceDepartureTests()
    {
        _registrations.Log = _log;
        _contentKeys.Log = _log;
    }

    private DeviceDeparture Departure() => new(_registrations, _contentKeys);

    private DeviceRegistration Registration() =>
        new(new RelayEndpoint("push.example.test", "example-app"), _attestation, _relay, _registrations, _contentKeys, _clock);

    private async Task<RelayHandOver> Registered() =>
        Assert.IsType<RegistrationOutcome.Registered>(await Registration().RunAsync(Request, RegistrationOccasion.SignIn)).HandOver;

    [Fact]
    public async Task Leaving_DeletesTheContentKeyFirst_ThenTheTicket()
    {
        await Registered();

        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());

        Assert.Equal(["key.clear", "ticket.clear"], _log);
        Assert.Null(_contentKeys.Key);
        Assert.Null(_registrations.State);
    }

    [Fact]
    public async Task Leaving_MakesNoNetworkCallAndNoAttestation()
    {
        await Registered();
        var (requests, attested) = (_relay.Requests.Count, _attestation.AttestedHashes.Count);

        await Departure().LeaveAsync();

        Assert.Equal(requests, _relay.Requests.Count);
        Assert.Equal(attested, _attestation.AttestedHashes.Count);
        Assert.Empty(_attestation.AssertedHashes);
    }

    [Fact]
    public async Task Leaving_WhenTheKeyCannotBeDeleted_StillDeletesTheTicket_AndSaysTryAgain()
    {
        var held = await Registered();
        _contentKeys.FailClear = true;

        Assert.Equal(DepartureOutcome.StorageFailed, await Departure().LeaveAsync());

        Assert.Equal(["key.clear", "ticket.clear"], _log);
        Assert.Same(held.ContentKey, _contentKeys.Key);
        Assert.Null(_registrations.State);

        _contentKeys.FailClear = false;
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());
        Assert.Null(_contentKeys.Key);
    }

    [Fact]
    public async Task Leaving_WhenTheTicketCannotBeDeleted_HasDeletedTheKey_AndSaysTryAgain()
    {
        await Registered();
        _registrations.FailClear = true;

        Assert.Equal(DepartureOutcome.StorageFailed, await Departure().LeaveAsync());

        Assert.Null(_contentKeys.Key);
        Assert.NotNull(_registrations.State);

        _registrations.FailClear = false;
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());
        Assert.Null(_registrations.State);
    }

    [Fact]
    public async Task Leaving_WhenBothFail_SaysTryAgain_AndNothingThrows()
    {
        var held = await Registered();
        var state = _registrations.State;
        (_contentKeys.FailClear, _registrations.FailClear) = (true, true);

        Assert.Equal(DepartureOutcome.StorageFailed, await Departure().LeaveAsync());

        Assert.Same(held.ContentKey, _contentKeys.Key);
        Assert.Same(state, _registrations.State);
    }

    [Fact]
    public async Task Leaving_WhenThereIsNothingToDelete_IsDone_AndRepeatable()
    {
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());

        await Registered();
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());
        Assert.Equal(DepartureOutcome.Done, await Departure().LeaveAsync());
    }

    [Fact]
    public async Task TheNextSignIn_RegistersFromTheStart_WithANewAttestedKeyAndANewContentKey()
    {
        var before = await Registered();
        var oldHandle = _registrations.State!.KeyHandle;
        await Departure().LeaveAsync();
        _relay.Requests.Clear();

        // Not at app start with the same server either: nothing is stored, so there is nothing to renew.
        var again = Assert.IsType<RegistrationOutcome.Registered>(await Registration().RunAsync(Request, RegistrationOccasion.SignIn));

        Assert.Equal(["/v1/challenge", "/v1/register"], _relay.Requests.Select(r => r.Address.AbsolutePath));
        Assert.Empty(_attestation.AssertedHashes);
        Assert.Equal(2, _attestation.AttestedHashes.Count);
        Assert.NotEqual(oldHandle, _registrations.State!.KeyHandle);
        Assert.NotSame(before.ContentKey, again.HandOver.ContentKey);
        Assert.NotEqual(before.ContentKey.KeyId, again.HandOver.ContentKey.KeyId);
        Assert.False(before.ContentKey.Key.Span.SequenceEqual(again.HandOver.ContentKey.Key.Span));
        Assert.DoesNotContain("\"ticket\"", System.Text.Encoding.UTF8.GetString(_relay.Requests[1].Body.Span), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterAFailedLeave_ARunNeverKeepsAKeyThatTheTicketDoesNotBelongTo()
    {
        // The ticket is gone but the key could not be deleted: the next run has no registration, so it
        // makes a new content key rather than reuse the one the device meant to delete.
        var before = await Registered();
        _contentKeys.FailClear = true;
        await Departure().LeaveAsync();
        _contentKeys.FailClear = false;

        var again = Assert.IsType<RegistrationOutcome.Registered>(await Registration().RunAsync(Request, RegistrationOccasion.AppStart));

        Assert.NotSame(before.ContentKey, again.HandOver.ContentKey);
    }

    [Fact]
    public async Task TheCallersCancellation_PassesThrough()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var key = new CancellingKeyStore(cancelled);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DeviceDeparture(_registrations, key).LeaveAsync(cancelled.Token));
    }

    private sealed class CancellingKeyStore(CancellationTokenSource source) : IRelayContentKeyStore
    {
        public Task<ContentKey?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult<ContentKey?>(null);

        public Task SaveAsync(ContentKey key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ClearAsync(CancellationToken cancellationToken) => throw new OperationCanceledException(source.Token);
    }
}

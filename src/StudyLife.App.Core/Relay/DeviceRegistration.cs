namespace StudyLife.App.Core.Relay;

/// <summary>Why the relay or the device refused, as far as the app can act on it.</summary>
public enum RefusalClass
{
    /// <summary>The relay does not take the registration as the app wrote it (its app id, token, types,
    /// server id, or its form). The same request gets the same answer: a matter for the next build.</summary>
    Request,

    /// <summary>The device's proof was not accepted (<c>bad_attestation</c>, <c>bad_assertion</c>), or it
    /// does not fit the contract's limits.</summary>
    DeviceProof,
}

/// <summary>What stood in the way of a registration that may work later.</summary>
public enum RetryCause
{
    /// <summary>The relay gave no answer the contract lets the app read, or said it is unavailable.</summary>
    Relay,

    /// <summary>The relay or its edge said "not so fast"; the outcome carries how long to wait.</summary>
    RateLimited,

    /// <summary>The device could not make its proof right now.</summary>
    Attestation,

    /// <summary>The device's secure store could not be read or written.</summary>
    Storage,
}

/// <summary>How one look at the registration ended. Closed: these are all the cases.</summary>
public abstract record RegistrationOutcome
{
    private RegistrationOutcome()
    {
    }

    /// <summary>The device registered with a new attested key; the hand-over goes to the app's server.</summary>
    public sealed record Registered(RelayHandOver HandOver) : RegistrationOutcome;

    /// <summary>The ticket was renewed; the hand-over goes to the app's server.</summary>
    public sealed record Renewed(RelayHandOver HandOver) : RegistrationOutcome;

    /// <summary>The ticket stands. The hand-over is what the device already holds.</summary>
    public sealed record NothingToDo(RelayHandOver HandOver) : RegistrationOutcome;

    /// <summary>This device cannot prove itself and does not register.</summary>
    public sealed record NotSupported : RegistrationOutcome;

    /// <summary>Refused; trying the same again gets the same answer.</summary>
    public sealed record Refused(RefusalClass Class, RelayFailureCode? Code = null) : RegistrationOutcome
    {
        /// <summary>Why, for support: the specific code when the relay or the app gave one, else the class's.</summary>
        public RelayFailureCode Detail => Code ?? (Class == RefusalClass.Request ? RelayFailureCode.RequestForm : RelayFailureCode.DeviceProof);
    }

    /// <summary>Not now. <paramref name="After"/> is the relay's wait time when it named one.</summary>
    public sealed record RetryLater(RetryCause Cause, TimeSpan? After = null, RelayFailureCode? Code = null) : RegistrationOutcome
    {
        /// <summary>Why, for support: the specific code when the relay or the app gave one, else the cause's.</summary>
        public RelayFailureCode Detail => Code ?? Cause switch
        {
            RetryCause.RateLimited => RelayFailureCode.RateLimited,
            RetryCause.Attestation => RelayFailureCode.Attestation,
            RetryCause.Storage => RelayFailureCode.Storage,
            _ => RelayFailureCode.Relay,
        };
    }
}

/// <summary>
/// Registers this device with the push relay and keeps its ticket fresh (relay.v1, sections 3 to 5).
/// <para>A first registration asks for a challenge, builds the registration, has a new key attested over
/// <c>SHA-256(challenge || 0x0A || registration bytes)</c>, sends both, and stores the ticket. A renewal
/// does the same with the previous ticket inside the registration and an assertion of the attested key.
/// <see cref="RenewalRule"/> says which of the two is due, or that nothing is.</para>
/// <para>What an answer means for what the device holds:</para>
/// <list type="bullet">
/// <item>A ticket: it replaces the stored one. A new content key, when one is due, is stored first, so
/// that a failure in between never leaves a key in use that an earlier server knows.</item>
/// <item><c>ticket_invalid</c> on a renewal: the stored ticket is deleted and the device registers again
/// with a new attested key, in the same run. The same when the attested key is gone from the device.</item>
/// <item><c>rejected</c> / <c>bad_assertion</c> on a renewal (relay.v1, 4.5; owner decision 2026-11-30): the
/// stored ticket stays, it is not cleared before the new registration has succeeded, and the renewal is not
/// sent again with that key. The device registers from the start (a new attested key, no ticket in the
/// document) in the same run, once. A ticket from that replaces the stored ticket and the key handle; whether
/// a new content key is due follows <see cref="RenewalRule.NeedsNewContentKey"/> for the run. If that is
/// refused as well, or cannot be made, the ticket and the content key stay and the outcome reports it; the
/// caller tries again no earlier than at the next app start.</item>
/// <item>A key that is gone from the device (<see cref="ProofStatus.KeyLost"/> on an assertion; on macOS
/// also the <c>unknownSystemFailure</c> of a key from before a reboot, <see cref="AppAttestRules"/>): the
/// same single new registration, again with the stored ticket kept until the new one is stored. A run
/// attests at most one new key: the new registration never falls back to another.</item>
/// <item>On macOS an attestation that fails <see cref="MacKeyPolicy"/> is not sent: <see cref="RegistrationOutcome.NotSupported"/>.</item>
/// <item>Every other refusal, a limit, "unavailable" and "no answer": the stored ticket and content key
/// stay as they are.</item>
/// </list>
/// <para>After the device has left a server (<see cref="DeviceDeparture"/>) both stores are empty:
/// <see cref="RenewalRule"/> then says to register from the start, with a new attested key and a new
/// content key.</para>
/// <para>Nothing here throws for these outcomes; only the caller's own cancellation does. The relay is
/// the one given at construction. Nothing a server or the relay sends can name another.</para>
/// </summary>
public sealed class DeviceRegistration(
    RelayEndpoint relay,
    IDeviceAttestation attestation,
    IRelayTransport transport,
    IRelayRegistrationStore registrations,
    IRelayContentKeyStore contentKeys,
    TimeProvider clock)
{
    /// <summary>The longest wait a <see cref="RegistrationOutcome.RetryLater"/> carries.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(int.MaxValue);

    private static readonly byte[] EmptyObject = "{}"u8.ToArray();

    public async Task<RegistrationOutcome> RunAsync(
        DeviceRegistrationRequest request,
        RegistrationOccasion occasion,
        CancellationToken cancellationToken = default)
    {
        var supported = await Try(() => Task.FromResult(attestation.IsSupported), cancellationToken);
        if (!supported.Done)
            return new RegistrationOutcome.RetryLater(RetryCause.Attestation);
        if (!supported.Value)
            return new RegistrationOutcome.NotSupported();

        var stored = await Try(async () => (
            State: await registrations.LoadAsync(cancellationToken),
            Key: await contentKeys.LoadAsync(cancellationToken)), cancellationToken);
        if (!stored.Done)
            return new RegistrationOutcome.RetryLater(RetryCause.Storage);
        var (state, key) = stored.Value;

        var run = new Run(request, key, RenewalRule.NeedsNewContentKey(state, key is not null, request, occasion));
        switch (RenewalRule.Decide(state, key is not null, request, occasion, clock.GetUtcNow()))
        {
            case RegistrationStep.Nothing:
                return new RegistrationOutcome.NothingToDo(new RelayHandOver(state!.Ticket, state.ExpiresAt, state.DeviceRef, key!));
            case RegistrationStep.Renew:
                return await RenewAsync(run, state!, cancellationToken);
            default:
                return await RegisterAsync(run, cancellationToken);
        }
    }

    /// <summary>One run's fixed inputs: what is wanted, the stored content key, and whether a new one is due.</summary>
    private sealed record Run(DeviceRegistrationRequest Request, ContentKey? StoredKey, bool NewContentKey);

    private async Task<RegistrationOutcome> RegisterAsync(Run run, CancellationToken cancellationToken)
    {
        var request = run.Request;
        if (RegistrationDocument.Create(relay.AppId, request.Platform, request.Environment, request.PushToken, request.Types, request.ServerId) is not { } document)
            return new RegistrationOutcome.Refused(RefusalClass.Request, RelayFailureCode.RequestForm);

        var (challenge, failure) = await ChallengeAsync(cancellationToken);
        if (challenge is null)
            return failure!;

        var hash = document.AttestationHash(challenge);
        var attested = await Try(() => attestation.AttestNewKeyAsync(hash, cancellationToken), cancellationToken);
        if (!attested.Done || attested.Value is not { Status: ProofStatus.Made } proof)
            return ProofFailure(attested.Done ? attested.Value?.Status : null);
        // A Mac whose attestation fails the key policy cannot register: nothing is sent, the stored ticket
        // stays, and the app shows the generic hint. The relay decides finally for the ones that pass.
        if (!AttestationPolicy.Allows(request.Platform, proof.Attestation.Span))
            return new RegistrationOutcome.NotSupported();

        var answer = await SendAsync(challenge, document, proof.Attestation, cancellationToken);
        if (answer.Accepted is not { } ticket)
            return answer.Failure!;
        return await StoreAsync(run, ticket, proof.KeyHandle, renewed: false, cancellationToken);
    }

    private async Task<RegistrationOutcome> RenewAsync(Run run, DeviceRegistrationState state, CancellationToken cancellationToken)
    {
        var request = run.Request;
        if (RegistrationDocument.Create(relay.AppId, request.Platform, request.Environment, request.PushToken, request.Types, request.ServerId, state.Ticket) is not { } document)
            return new RegistrationOutcome.Refused(RefusalClass.Request, RelayFailureCode.RequestForm);

        var (challenge, failure) = await ChallengeAsync(cancellationToken);
        if (challenge is null)
            return failure!;

        var hash = document.AttestationHash(challenge);
        var asserted = await Try(() => attestation.AssertAsync(state.KeyHandle, hash, cancellationToken), cancellationToken);
        if (asserted.Done && asserted.Value is { Status: ProofStatus.KeyLost })
            return await RegisterAsync(run, cancellationToken);
        if (!asserted.Done || asserted.Value is not { Status: ProofStatus.Made } proof)
            return ProofFailure(asserted.Done ? asserted.Value?.Status : null);

        var answer = await SendAsync(challenge, document, proof.Assertion, cancellationToken);
        if (answer.AssertionRefused)
        {
            // relay.v1, 4.5: the ticket stays (it still serves pushes until it expires) and nothing is cleared
            // before the new registration has succeeded. The renewal is not sent again with this key; the
            // device registers from the start, once. If that is refused too, its outcome is the report and
            // the ticket is still there for the next run.
            return await RegisterAsync(run, cancellationToken);
        }
        if (answer.TicketInvalid)
        {
            var cleared = await Try(async () =>
            {
                await registrations.ClearAsync(cancellationToken);
                return true;
            }, cancellationToken);
            return cleared.Done
                ? await RegisterAsync(run, cancellationToken)
                : new RegistrationOutcome.RetryLater(RetryCause.Storage);
        }
        if (answer.Accepted is not { } ticket)
            return answer.Failure!;
        return await StoreAsync(run, ticket, state.KeyHandle, renewed: true, cancellationToken);
    }

    private async Task<(Challenge? Challenge, RegistrationOutcome? Failure)> ChallengeAsync(CancellationToken cancellationToken)
    {
        var response = await PostAsync(relay.Challenge, EmptyObject, cancellationToken);
        return RelayAnswers.ReadChallenge(response) switch
        {
            ChallengeAnswer.Issued issued => (issued.Challenge, null),
            ChallengeAnswer.Typed typed => (null, Failure(typed.Result)),
            _ => (null, NoReadableAnswer(RelayStage.Challenge, response)),
        };
    }

    private sealed record Sent(
        RegisterAnswer.Registered? Accepted, bool TicketInvalid, RegistrationOutcome? Failure, bool AssertionRefused = false);

    private async Task<Sent> SendAsync(Challenge challenge, RegistrationDocument document, ReadOnlyMemory<byte> proof, CancellationToken cancellationToken)
    {
        if (RegisterWrapper.Build(challenge, document, proof.Span) is not { } body)
        {
            var proofFits = proof.Length >= 1 && proof.Length <= RegisterWrapper.MaxProofBytes(document.IsRenewal);
            return new Sent(null, false, proofFits
                ? new RegistrationOutcome.Refused(RefusalClass.Request, RelayFailureCode.RequestForm)
                : new RegistrationOutcome.Refused(RefusalClass.DeviceProof, RelayFailureCode.ProofSize));
        }

        var response = await PostAsync(relay.Register, body, cancellationToken);
        return RelayAnswers.ReadRegister(response) switch
        {
            RegisterAnswer.Registered registered => new Sent(registered, false, null),
            RegisterAnswer.Typed { Result: RelayResult.TicketInvalid } when document.IsRenewal => new Sent(null, true, null),
            RegisterAnswer.Typed { Result: RelayResult.Rejected { Reason: RejectionReason.BadAssertion } } when document.IsRenewal =>
                new Sent(null, false, null, AssertionRefused: true),
            RegisterAnswer.Typed typed => new Sent(null, false, Failure(typed.Result)),
            _ => new Sent(null, false, NoReadableAnswer(RelayStage.Register, response)),
        };
    }

    /// <summary>"No answer" (the request failed) or an answer the contract lets the app read nothing from;
    /// for the second only the HTTP status number is kept.</summary>
    private static RegistrationOutcome NoReadableAnswer(RelayStage stage, RelayResponse? response) =>
        new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: response is null
            ? RelayFailureCode.NoAnswer(stage)
            : RelayFailureCode.Unreadable(stage, response.Status));

    private async Task<RegistrationOutcome> StoreAsync(Run run, RegisterAnswer.Registered ticket, string keyHandle, bool renewed, CancellationToken cancellationToken)
    {
        // An expiry no calendar holds is not an answer to build on.
        if (ticket.ExpiresAt < 0 || ticket.ExpiresAt > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            return new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: RelayFailureCode.BadExpiry);
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(ticket.ExpiresAt);

        var contentKey = run.NewContentKey || run.StoredKey is null ? ContentKey.Create() : run.StoredKey;
        var request = run.Request;
        var state = new DeviceRegistrationState(
            ticket.Ticket, expiresAt, clock.GetUtcNow(), ticket.DeviceRef, keyHandle,
            request.ServerId, request.PushToken, request.Environment, [.. request.Types]);

        var saved = await Try(async () =>
        {
            // The key first: see the class remarks.
            if (!ReferenceEquals(contentKey, run.StoredKey))
                await contentKeys.SaveAsync(contentKey, cancellationToken);
            await registrations.SaveAsync(state, cancellationToken);
            return true;
        }, cancellationToken);
        if (!saved.Done)
            return new RegistrationOutcome.RetryLater(RetryCause.Storage);

        var handOver = new RelayHandOver(ticket.Ticket, expiresAt, ticket.DeviceRef, contentKey);
        return renewed ? new RegistrationOutcome.Renewed(handOver) : new RegistrationOutcome.Registered(handOver);
    }

    private async Task<RelayResponse?> PostAsync(Uri address, byte[] body, CancellationToken cancellationToken)
    {
        var sent = await Try(() => transport.PostAsync(new RelayRequest(address, body, RelayAnswers.MaxBodyBytes), cancellationToken), cancellationToken);
        return sent.Done ? sent.Value : null;
    }

    /// <summary>What a typed result other than a ticket means for the caller.</summary>
    private static RegistrationOutcome Failure(RelayResult result) => result switch
    {
        RelayResult.RateLimited limited => new RegistrationOutcome.RetryLater(
            RetryCause.RateLimited, TimeSpan.FromSeconds(Math.Min(limited.RetryAfterSeconds, (long)MaxWait.TotalSeconds))),
        RelayResult.Rejected { Reason: RejectionReason.BadAttestation or RejectionReason.BadAssertion } rejected =>
            new RegistrationOutcome.Refused(RefusalClass.DeviceProof, RelayFailureCode.Rejected(rejected.Reason)),
        // A challenge the relay no longer takes: the next run asks for a new one.
        RelayResult.Rejected { Reason: RejectionReason.BadChallenge or RejectionReason.ChallengeExpired } rejected =>
            new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: RelayFailureCode.Rejected(rejected.Reason)),
        RelayResult.Rejected rejected =>
            new RegistrationOutcome.Refused(RefusalClass.Request, RelayFailureCode.Rejected(rejected.Reason)),
        RelayResult.Unavailable => new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: RelayFailureCode.Unavailable),
        RelayResult.ClockSkew => new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: RelayFailureCode.ClockSkew),
        // The reader gives nothing else for a registration or a challenge.
        _ => new RegistrationOutcome.RetryLater(RetryCause.Relay, Code: RelayFailureCode.UnexpectedResult),
    };

    private static RegistrationOutcome ProofFailure(ProofStatus? status) => status == ProofStatus.NotSupported
        ? new RegistrationOutcome.NotSupported()
        : new RegistrationOutcome.RetryLater(RetryCause.Attestation);

    /// <summary>Runs a call of a port. A port that throws has not done its work; only the caller's own
    /// cancellation passes through.</summary>
    private static async Task<(bool Done, T Value)> Try<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return (true, await call());
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, default!);
        }
    }
}

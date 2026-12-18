using System.Security.Cryptography;
using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>Reads the relay block of the user's server (<c>GET api/system/capabilities</c>); implemented by the app.</summary>
public interface IRelayOfferSource
{
    /// <summary>The block as the server sent it; null when the server sent none (or no answer).</summary>
    Task<RelayOffer?> GetAsync(CancellationToken cancellationToken);
}

/// <summary>The device's push token (the one iOS hands out, which the relay registration needs); implemented by the app.</summary>
public interface IPushTokenSource
{
    /// <summary>The token as hexadecimal text, or null when the device has none (yet).</summary>
    Task<string?> GetTokenAsync(CancellationToken cancellationToken);
}

/// <summary>Hands a registration to the user's server (<c>PUT api/push/relay-registration</c>, with the
/// session); implemented by the app.</summary>
public interface IServerRelayRegistration
{
    /// <summary>True when the server answered with success.</summary>
    Task<bool> SetAsync(RelayHandOver handOver, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps one non-secret value next to the registration: the <see cref="RelayHandOverMarker"/> of what the
/// server was last given. Implemented by the app (plain preferences: the value is a digest, not a secret).
/// </summary>
public interface IRelayHandOverMarkerStore
{
    string? Load();

    void Save(string marker);

    /// <summary>The time the server confirmed the hand-over the stored marker stands for (for the "Connected
    /// services" card); null when none is stored.</summary>
    DateTimeOffset? LoadConfirmedAt();

    void SaveConfirmedAt(DateTimeOffset confirmedAt);

    /// <summary>Removes the marker and the confirmation time together (they share one lifetime). Nothing
    /// stored is not an error.</summary>
    void Clear();
}

/// <summary>
/// "The server holds this ticket and this key", without keeping a copy of either: a SHA-256 digest over the
/// server id, the ticket, its expiry, the device reference and the content key's id. The key itself is not
/// in it (its id changes with it; every new key gets a new random id). The digest is one-way, so storing it
/// outside the keychain puts no secret in a new place.
/// <para>Before the request leaves, the marker is stored with <see cref="PendingPrefix"/>: the server may
/// hold the registration even when its answer is lost. A pending marker never equals a done one, so the
/// hand-over is repeated, and any stored marker means "ask the server to delete its copy when leaving".</para>
/// </summary>
public static class RelayHandOverMarker
{
    public const string Version = "h1.";
    public const string PendingPrefix = "pending.";

    public static string Of(ServerId serverId, RelayHandOver handOver)
    {
        var text = string.Join('\0',
            serverId.Value,
            handOver.Ticket.Value,
            handOver.ExpiresAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
            handOver.DeviceRef,
            handOver.ContentKey.KeyId);
        return Version + StrictBase64Url.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static string Pending(string marker) => PendingPrefix + marker;

    /// <summary>True for a stored marker that says the server confirmed the hand-over (not absent, not
    /// <see cref="PendingPrefix"/>).</summary>
    public static bool IsConfirmed(string? marker) =>
        marker is not null && marker.StartsWith(Version, StringComparison.Ordinal);
}

/// <summary>
/// The body of <c>PUT api/push/relay-registration</c> (the server's <c>RelayRegistrationDto</c>) in the form
/// the server reads: the ticket as issued, its expiry in Unix seconds, the content key as base64url without
/// padding (43 characters) with its id, and the device reference when the relay gave one. The device name is
/// the app's to add. Never printed.
/// </summary>
public sealed class RelayRegistrationBody
{
    private RelayRegistrationBody(string ticket, long ticketExpiresAt, string contentKey, string contentKeyId, string? deviceRef)
    {
        Ticket = ticket;
        TicketExpiresAt = ticketExpiresAt;
        ContentKey = contentKey;
        ContentKeyId = contentKeyId;
        DeviceRef = deviceRef;
    }

    public string Ticket { get; }
    public long TicketExpiresAt { get; }
    public string ContentKey { get; }
    public string ContentKeyId { get; }
    public string? DeviceRef { get; }

    public static RelayRegistrationBody From(RelayHandOver handOver) => new(
        handOver.Ticket.Value,
        handOver.ExpiresAt.ToUnixTimeSeconds(),
        StrictBase64Url.Encode(handOver.ContentKey.Key.Span),
        handOver.ContentKey.KeyId,
        string.IsNullOrEmpty(handOver.DeviceRef) ? null : handOver.DeviceRef);

    public override string ToString() => "RelayRegistrationBody(redacted)";
}

/// <summary>How one run of <see cref="RelayEnrollment"/> ended. None of them is shown to the user.</summary>
public enum RelayEnrollmentResult
{
    /// <summary>The server holds the registration now.</summary>
    HandedOver,

    /// <summary>The server already held exactly this registration; nothing was sent to it.</summary>
    AlreadyHandedOver,

    /// <summary>The device holds a ticket, the server does not have it yet; the next run sends it again.</summary>
    HandOverFailed,

    /// <summary>The server offers no relay the app takes (no block, off, another app id or contract, no
    /// usable server id, no <c>alert</c>). The device then gets no server pushes.</summary>
    NotOffered,

    /// <summary>This device cannot attest (a simulator, no App Attest, a build without the entitlement).</summary>
    DeviceNotSupported,

    /// <summary>No push token in this process.</summary>
    NoToken,

    /// <summary>The relay did not give a ticket (refused, rate limited, unavailable, no answer, a store that
    /// could not be read).</summary>
    NotRegistered,

    /// <summary>An earlier refusal or rate limit of this process says not yet.</summary>
    Paused,

    /// <summary>Another run is in progress.</summary>
    Busy,

    /// <summary>Stopped by the time limit, by leaving, or by the caller.</summary>
    Stopped,
}

/// <summary>
/// What the app's runs with the relay share for the life of the process (one instance per process): one run
/// at a time, the occasion of the next run, a pause after a refusal or a rate limit, and a way for leaving to
/// stop a run in progress. No secret is kept here.
/// <para>The occasion (<see cref="RegistrationOccasion"/>): <see cref="RegistrationOccasion.SignIn"/> once the
/// user signed in in this process, until a run with it gave a ticket; otherwise
/// <see cref="RegistrationOccasion.AppStart"/> until the first run of the process gave a ticket; after that
/// <see cref="RegistrationOccasion.Check"/>.</para>
/// </summary>
public sealed class RelayRuns
{
    private readonly object _lock = new();
    private readonly SemaphoreSlim _one = new(1, 1);
    private bool _gotTicket;
    private bool _signInPending;
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;
    private CancellationTokenSource? _current;
    private RelayEnrollmentResult? _last;
    private RelayFailureCode? _lastFailure;

    /// <summary>How the last run of this process ended (a run that found another in progress does not count);
    /// null before the first run and after leaving. Read-only for the status report.</summary>
    public RelayEnrollmentResult? LastResult
    {
        get { lock (_lock) return _last; }
    }

    /// <summary>Why the last run that failed to register ended as it did (a short code for support); null
    /// when the last run did not fail that way, before the first run and after leaving. A run that was
    /// paused keeps the code of the failure that caused the pause.</summary>
    public RelayFailureCode? LastFailure
    {
        get { lock (_lock) return _lastFailure; }
    }

    internal void Record(RelayEnrollmentResult result, RelayFailureCode? failure = null)
    {
        lock (_lock)
        {
            _last = result;
            if (result != RelayEnrollmentResult.Paused)
                _lastFailure = failure;
        }
    }

    /// <summary>The user signed in (a new session, not one restored at start).</summary>
    public void SignedIn()
    {
        lock (_lock) _signInPending = true;
    }

    public RegistrationOccasion Occasion
    {
        get
        {
            lock (_lock)
                return _signInPending ? RegistrationOccasion.SignIn
                    : _gotTicket ? RegistrationOccasion.Check
                    : RegistrationOccasion.AppStart;
        }
    }

    internal void GotTicket(RegistrationOccasion occasion)
    {
        lock (_lock)
        {
            _gotTicket = true;
            if (occasion == RegistrationOccasion.SignIn)
                _signInPending = false;
        }
    }

    internal bool IsPaused(DateTimeOffset now)
    {
        lock (_lock) return now < _notBefore;
    }

    internal void PauseUntil(DateTimeOffset until)
    {
        lock (_lock)
            if (until > _notBefore)
                _notBefore = until;
    }

    /// <summary>Starts a run unless one is in progress; the token ends with the caller's, the limit, or leaving.</summary>
    internal CancellationTokenSource? TryBegin(TimeSpan limit, CancellationToken cancellationToken)
    {
        if (!_one.Wait(0))
            return null;
        var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        run.CancelAfter(limit);
        lock (_lock) _current = run;
        return run;
    }

    internal void End(CancellationTokenSource run)
    {
        lock (_lock)
            if (ReferenceEquals(_current, run))
                _current = null;
        run.Dispose();
        _one.Release();
    }

    /// <summary>For leaving: stops a run in progress and waits for it to end, at most <paramref name="wait"/>.
    /// True when the caller now holds the run slot (and must give it back with <see cref="Release"/>).</summary>
    internal async Task<bool> StopAndHoldAsync(TimeSpan wait)
    {
        lock (_lock)
        {
            try { _current?.Cancel(); }
            catch (ObjectDisposedException) { /* the run ended in between */ }
        }
        return await _one.WaitAsync(wait).ConfigureAwait(false);
    }

    internal void Release() => _one.Release();

    /// <summary>After leaving: the next sign-in starts without a pause and without a last result.</summary>
    internal void Forget()
    {
        lock (_lock)
        {
            _notBefore = DateTimeOffset.MinValue;
            _last = null;
            _lastFailure = null;
        }
    }
}

/// <summary>
/// Registers this device with the push relay for the user's server and hands the result to that server,
/// behind the server's signal (owner decisions 2026-11-29/30). It is the only way an iOS device gets server
/// pushes: the direct Apple registration is gone (proposal, 2026-12-01).
/// <para>Gates, in order; when one does not hold nothing else happens (no request, no keychain access past
/// the check): this device can attest (<see cref="IDeviceAttestation.IsSupported"/>); the server's offer
/// passes <see cref="RelayOfferRules"/>; the device has a push token. Then <see cref="DeviceRegistration"/>
/// runs for the server's <c>server_id</c>, the token, <c>production</c> and the types of the plan, at the
/// occasion <see cref="RelayRuns"/> names.</para>
/// <para>A ticket (registered, renewed, or the one the device already holds) goes to the server unless the
/// stored <see cref="RelayHandOverMarker"/> says the server holds exactly it. A failed hand-over leaves the
/// marker as it was, so the next run sends it again (relay.v1, section 9: "the app repeats the hand-over
/// until it succeeds").</para>
/// <para>A refusal pauses the runs of this process (the same request gets the same answer; leaving and the
/// next start lift it); a rate limit pauses them for the time the relay named. Every run is bounded by
/// <see cref="TimeLimit"/>, one runs at a time, and nothing here throws: not even the caller's
/// cancellation.</para>
/// </summary>
public sealed class RelayEnrollment(
    RelayEndpoint relay,
    IDeviceAttestation attestation,
    IRelayOfferSource offers,
    IPushTokenSource tokens,
    DeviceRegistration registration,
    IServerRelayRegistration server,
    IRelayHandOverMarkerStore markers,
    RelayRuns runs,
    TimeProvider clock,
    RelayPlatform platform = RelayPlatform.Ios)
{
    /// <summary>The longest a run takes: the capabilities, a challenge and a registration (15 s each at the
    /// relay, <see cref="RelayHttp"/>), and the hand-over.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    public async Task<RelayEnrollmentResult> RunAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? run;
        try
        {
            run = runs.TryBegin(TimeLimit, cancellationToken);
        }
        catch (Exception)
        {
            return RelayEnrollmentResult.Stopped;
        }
        if (run is null)
            return RelayEnrollmentResult.Busy;
        try
        {
            var end = await RunOnceAsync(run.Token).ConfigureAwait(false);
            runs.Record(end.Result, end.Failure);
            return end.Result;
        }
        catch (Exception)
        {
            // The caller's cancellation, the limit or leaving (DeviceRegistration lets only those through),
            // or a port that failed outside the steps below: nothing reaches the caller.
            runs.Record(RelayEnrollmentResult.Stopped);
            return RelayEnrollmentResult.Stopped;
        }
        finally
        {
            runs.End(run);
        }
    }

    /// <summary>How a run ended, and for a failure to register the code that says why.</summary>
    private readonly record struct RunEnd(RelayEnrollmentResult Result, RelayFailureCode? Failure = null)
    {
        public static implicit operator RunEnd(RelayEnrollmentResult result) => new(result);
    }

    private async Task<RunEnd> RunOnceAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (runs.IsPaused(clock.GetUtcNow()))
            return RelayEnrollmentResult.Paused;
        if (!Try(() => attestation.IsSupported))
            return RelayEnrollmentResult.DeviceNotSupported;

        var offer = await TryAsync(() => offers.GetAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        if (RelayOfferRules.Plan(offer, relay, platform) is not { } plan)
            return RelayEnrollmentResult.NotOffered;

        var hex = await TryAsync(() => tokens.GetTokenAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        if (PushToken.Parse(hex) is not { } token)
            return new RunEnd(RelayEnrollmentResult.NoToken, RelayFailureCode.NoToken);

        var occasion = runs.Occasion;
        var request = new DeviceRegistrationRequest(plan.Platform, plan.ServerId, token, PushEnvironment.Production, plan.Types);
        var outcome = await registration.RunAsync(request, occasion, cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case RegistrationOutcome.Registered { HandOver: var handOver }:
                runs.GotTicket(occasion);
                return await HandOverAsync(plan.ServerId, handOver, cancellationToken).ConfigureAwait(false);
            case RegistrationOutcome.Renewed { HandOver: var handOver }:
                runs.GotTicket(occasion);
                return await HandOverAsync(plan.ServerId, handOver, cancellationToken).ConfigureAwait(false);
            case RegistrationOutcome.NothingToDo { HandOver: var handOver }:
                runs.GotTicket(occasion);
                return await HandOverAsync(plan.ServerId, handOver, cancellationToken).ConfigureAwait(false);
            case RegistrationOutcome.NotSupported:
                return RelayEnrollmentResult.DeviceNotSupported;
            case RegistrationOutcome.Refused refused:
                runs.PauseUntil(DateTimeOffset.MaxValue);
                return new RunEnd(RelayEnrollmentResult.NotRegistered, refused.Detail);
            case RegistrationOutcome.RetryLater { Cause: RetryCause.RateLimited, After: { } after } limited:
                runs.PauseUntil(Later(clock.GetUtcNow(), after));
                return new RunEnd(RelayEnrollmentResult.NotRegistered, limited.Detail);
            case RegistrationOutcome.RetryLater later:
                return new RunEnd(RelayEnrollmentResult.NotRegistered, later.Detail);
            default:
                return RelayEnrollmentResult.NotRegistered;
        }
    }

    private async Task<RunEnd> HandOverAsync(ServerId serverId, RelayHandOver handOver, CancellationToken cancellationToken)
    {
        var marker = RelayHandOverMarker.Of(serverId, handOver);
        if (string.Equals(Try(markers.Load), marker, StringComparison.Ordinal))
            return RelayEnrollmentResult.AlreadyHandedOver;

        Try(() => markers.Save(RelayHandOverMarker.Pending(marker)));
        bool accepted;
        try
        {
            accepted = await server.SetAsync(handOver, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            accepted = false;
        }
        if (!accepted)
            return new RunEnd(RelayEnrollmentResult.HandOverFailed, RelayFailureCode.HandOverFailed);

        // The time first: a confirmed marker then never lacks it (a crash in between leaves a pending marker).
        Try(() => markers.SaveConfirmedAt(clock.GetUtcNow()));
        Try(() => markers.Save(marker));
        return RelayEnrollmentResult.HandedOver;
    }

    private static DateTimeOffset Later(DateTimeOffset now, TimeSpan after) =>
        DateTimeOffset.MaxValue - now < after ? DateTimeOffset.MaxValue : now + after;

    /// <summary>A port that fails reads as "nothing"; only a cancellation passes through.</summary>
    private static async Task<T?> TryAsync<T>(Func<Task<T?>> call, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static T? Try<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static void Try(Action call)
    {
        try
        {
            call();
        }
        catch (Exception)
        {
            // A marker that cannot be written: the next run sends the hand-over again, which is safe.
        }
    }
}

/// <summary>
/// The device's part of leaving a server for the relay (relay.v1, section 9, "Leaving"; owner decision
/// 2026-11-30), one instance per process: <see cref="CreateServerDeletion"/> is the request that asks the
/// server, while the session is still valid, to delete its copies (sent by <see cref="BeforeSignOutHandler"/>
/// right before the sign-out); <see cref="LeaveAsync"/> deletes content key and ticket from the device and the
/// marker with them (the wipe every logged-out path runs). The next sign-in then registers from the start.
/// </summary>
public sealed class RelayLeaving(DeviceDeparture departure, IRelayHandOverMarkerStore markers, RelayRuns runs)
{
    public const string Path = "api/push/relay-registration";

    /// <summary>How long leaving waits for a run in progress to stop before it goes on regardless.</summary>
    public static readonly TimeSpan RunStopWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// <c>DELETE api/push/relay-registration</c> as an absolute request, when a marker says the server may
    /// hold a registration of this device (handed over, or sent and not confirmed). Null otherwise: a device
    /// that never handed one over sends nothing new at sign-out.
    /// </summary>
    public Task<HttpRequestMessage?> CreateServerDeletion(Uri baseUri)
    {
        string? marker;
        try
        {
            marker = markers.Load();
        }
        catch (Exception)
        {
            marker = RelayHandOverMarker.PendingPrefix; // cannot tell: ask the server anyway (idempotent)
        }
        return Task.FromResult(marker is null
            ? null
            : new HttpRequestMessage(HttpMethod.Delete, new Uri(ServerAddress.WithTrailingSlash(baseUri), Path)));
    }

    /// <summary>Stops a run in progress, then deletes the marker, the content key and the ticket. Never throws.</summary>
    public async Task<DepartureOutcome> LeaveAsync()
    {
        var holding = false;
        try
        {
            holding = await runs.StopAndHoldAsync(RunStopWait).ConfigureAwait(false);
            try { markers.Clear(); }
            catch (Exception) { /* the key and the ticket below matter more; a stale marker only causes a repeat */ }
            runs.Forget();
            return await departure.LeaveAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return DepartureOutcome.StorageFailed;
        }
        finally
        {
            if (holding)
                runs.Release();
        }
    }
}

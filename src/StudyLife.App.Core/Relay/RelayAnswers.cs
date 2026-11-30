namespace StudyLife.App.Core.Relay;

/// <summary>The fixed vocabulary of a <c>rejected</c> result (relay.v1, section 7.1).</summary>
public enum RejectionReason
{
    TooLarge,
    Malformed,
    DuplicateKey,
    UnknownField,
    BadPublicKey,
    BadSignature,
    UnsupportedVersion,
    AppMismatch,
    TypeNotAllowed,
    UrgencyNotAllowed,
    BadId,
    BadDelivery,
    BadBody,
    BadState,
    EventNotAllowed,
    BadPlatform,
    BadEnvironment,
    BadToken,
    BadServerId,
    BadTicket,
    BadChallenge,
    ChallengeExpired,
    BadAttestation,
    BadAssertion,
}

/// <summary>A typed result of the relay (relay.v1, section 7): exactly the eight shapes of the contract.</summary>
public abstract record RelayResult
{
    private RelayResult()
    {
    }

    public sealed record Accepted : RelayResult;

    public sealed record TokenInvalid : RelayResult;

    public sealed record TicketExpired : RelayResult;

    public sealed record TicketInvalid : RelayResult;

    public sealed record Rejected(RejectionReason Reason) : RelayResult;

    public sealed record ClockSkew(long RelayTime) : RelayResult;

    public sealed record RateLimited(long RetryAfterSeconds) : RelayResult;

    public sealed record Unavailable(bool HandedOff) : RelayResult;
}

/// <summary>What <c>POST /v1/challenge</c> came back with.</summary>
public abstract record ChallengeAnswer
{
    private ChallengeAnswer()
    {
    }

    public sealed record Issued(Challenge Challenge) : ChallengeAnswer;

    public sealed record Typed(RelayResult Result) : ChallengeAnswer;

    /// <summary>"No answer": nothing the contract lets a client read.</summary>
    public sealed record None : ChallengeAnswer;
}

/// <summary>What <c>POST /v1/register</c> came back with.</summary>
public abstract record RegisterAnswer
{
    private RegisterAnswer()
    {
    }

    /// <summary>A ticket, the device reference of its server and token, and the ticket's expiry in Unix
    /// seconds (relay.v1, section 4.4).</summary>
    public sealed record Registered(Ticket Ticket, string DeviceRef, long ExpiresAt) : RegisterAnswer;

    public sealed record Typed(RelayResult Result) : RegisterAnswer;

    /// <summary>"No answer": nothing the contract lets a client read.</summary>
    public sealed record None : RegisterAnswer;
}

/// <summary>The status and the body of an answer, as the transport got them. The body can hold a ticket;
/// it is never printed.</summary>
public sealed record RelayResponse(int Status, ReadOnlyMemory<byte> Body);

/// <summary>
/// Reads the relay's answers by the rule "Reading an answer" of relay.v1, section 7.3. A <c>200</c> is an
/// answer only when its body is exactly one of the shapes the endpoint gives (a registration: the ticket
/// answer, <c>ticket_invalid</c>, <c>rejected</c>, <c>rate_limited</c>, <c>unavailable</c>; a challenge: the
/// challenge, <c>rejected</c>, <c>rate_limited</c>, <c>unavailable</c>; any other shape of the result schema,
/// such as a bare <c>accepted</c>, is "no answer") under the JSON rules of section 1 (valid
/// UTF-8, no member twice, no unknown or differently cased member, no <c>null</c>, plain integers, nothing
/// after the object). A <c>429</c> is read only as <c>rate_limited</c> and a <c>503</c> only as
/// <c>unavailable</c>. Everything else is "no answer": never a guessed success.
/// </summary>
public static class RelayAnswers
{
    /// <summary>The app reads no more than this of an answer. The largest answer of the contract, a ticket
    /// of 2048 characters with its device reference and expiry, is well below it.</summary>
    public const int MaxBodyBytes = 4096;

    public static ChallengeAnswer ReadChallenge(RelayResponse? response)
    {
        if (Members(response) is not { } members)
            return new ChallengeAnswer.None();

        if (response!.Status == 200
            && members.Count == 1
            && members.TryGetValue("challenge", out var member)
            && member.IsString(out var text)
            && Challenge.Parse(text) is { } challenge)
            return new ChallengeAnswer.Issued(challenge);

        return Result(response.Status, members, GivenByChallenge) is { } result ? new ChallengeAnswer.Typed(result) : new ChallengeAnswer.None();
    }

    public static RegisterAnswer ReadRegister(RelayResponse? response)
    {
        if (Members(response) is not { } members)
            return new RegisterAnswer.None();

        if (response!.Status == 200
            && members.Count == 4
            && members.TryGetValue("result", out var tag) && tag.IsString(out var result) && result == "accepted"
            && members.TryGetValue("ticket", out var ticketMember) && ticketMember.IsString(out var ticketText)
            && Ticket.Parse(ticketText) is { } ticket
            && members.TryGetValue("device_ref", out var refMember) && refMember.IsString(out var deviceRef)
            && IsDeviceRef(deviceRef)
            && members.TryGetValue("expires_at", out var expiryMember) && expiryMember.IsInteger(out var expiresAt))
            return new RegisterAnswer.Registered(ticket, deviceRef, expiresAt);

        return Result(response.Status, members, GivenByRegister) is { } typed ? new RegisterAnswer.Typed(typed) : new RegisterAnswer.None();
    }

    /// <summary>The typed results a <c>200</c> to <c>POST /v1/register</c> may be (relay.v1, section 7.3,
    /// rule 1): <c>ticket_invalid</c>, <c>rejected</c>, <c>rate_limited</c>, <c>unavailable</c>. The ticket
    /// answer is read before this.</summary>
    private static bool GivenByRegister(RelayResult result) =>
        result is RelayResult.TicketInvalid or RelayResult.Rejected or RelayResult.RateLimited or RelayResult.Unavailable;

    /// <summary>The typed results a <c>200</c> to <c>POST /v1/challenge</c> may be (rule 1):
    /// <c>rejected</c>, <c>rate_limited</c>, <c>unavailable</c>. The challenge is read before this.</summary>
    private static bool GivenByChallenge(RelayResult result) =>
        result is RelayResult.Rejected or RelayResult.RateLimited or RelayResult.Unavailable;

    /// <summary>A device reference: <c>b64</c> of 32 bytes, 43 characters (relay.v1, section 5).</summary>
    public static bool IsDeviceRef(string? text) =>
        text is { Length: 43 } && StrictBase64Url.TryDecodeExact(text, 32, out _);

    private static Dictionary<string, StrictJsonValue>? Members(RelayResponse? response) =>
        response is { Status: 200 or 429 or 503 } && response.Body.Length <= MaxBodyBytes
            ? StrictJson.ReadObject(response.Body.Span)
            : null;

    /// <summary>A typed result this status may carry: on <c>200</c> only what the endpoint gives
    /// (<paramref name="givenBy200"/>), only <c>rate_limited</c> on <c>429</c>, only <c>unavailable</c> on
    /// <c>503</c>. Another shape of the result schema is "no answer" (null).</summary>
    private static RelayResult? Result(int status, Dictionary<string, StrictJsonValue> members, Func<RelayResult, bool> givenBy200)
    {
        var result = Result(members);
        return status switch
        {
            200 => result is not null && givenBy200(result) ? result : null,
            429 => result as RelayResult.RateLimited,
            503 => result as RelayResult.Unavailable,
            _ => null,
        };
    }

    private static RelayResult? Result(Dictionary<string, StrictJsonValue> members)
    {
        if (!members.TryGetValue("result", out var tag) || !tag.IsString(out var result))
            return null;

        switch (result)
        {
            case "accepted" when members.Count == 1:
                return new RelayResult.Accepted();
            case "token_invalid" when members.Count == 1:
                return new RelayResult.TokenInvalid();
            case "ticket_expired" when members.Count == 1:
                return new RelayResult.TicketExpired();
            case "ticket_invalid" when members.Count == 1:
                return new RelayResult.TicketInvalid();
            case "rejected" when members.Count == 2
                && members.TryGetValue("reason", out var reason) && reason.IsString(out var name)
                && Reasons.TryGetValue(name, out var parsed):
                return new RelayResult.Rejected(parsed);
            case "clock_skew" when members.Count == 2
                && members.TryGetValue("relay_time", out var time) && time.IsInteger(out var relayTime):
                return new RelayResult.ClockSkew(relayTime);
            case "rate_limited" when members.Count == 2
                && members.TryGetValue("retry_after", out var after) && after.IsInteger(out var seconds) && seconds >= 0:
                return new RelayResult.RateLimited(seconds);
            case "unavailable" when members.Count == 2
                && members.TryGetValue("handed_off", out var handedOff) && handedOff.Kind == StrictJsonKind.Boolean:
                return new RelayResult.Unavailable(handedOff.Flag);
            default:
                return null;
        }
    }

    private static readonly Dictionary<string, RejectionReason> Reasons = new(StringComparer.Ordinal)
    {
        ["too_large"] = RejectionReason.TooLarge,
        ["malformed"] = RejectionReason.Malformed,
        ["duplicate_key"] = RejectionReason.DuplicateKey,
        ["unknown_field"] = RejectionReason.UnknownField,
        ["bad_public_key"] = RejectionReason.BadPublicKey,
        ["bad_signature"] = RejectionReason.BadSignature,
        ["unsupported_version"] = RejectionReason.UnsupportedVersion,
        ["app_mismatch"] = RejectionReason.AppMismatch,
        ["type_not_allowed"] = RejectionReason.TypeNotAllowed,
        ["urgency_not_allowed"] = RejectionReason.UrgencyNotAllowed,
        ["bad_id"] = RejectionReason.BadId,
        ["bad_delivery"] = RejectionReason.BadDelivery,
        ["bad_body"] = RejectionReason.BadBody,
        ["bad_state"] = RejectionReason.BadState,
        ["event_not_allowed"] = RejectionReason.EventNotAllowed,
        ["bad_platform"] = RejectionReason.BadPlatform,
        ["bad_environment"] = RejectionReason.BadEnvironment,
        ["bad_token"] = RejectionReason.BadToken,
        ["bad_server_id"] = RejectionReason.BadServerId,
        ["bad_ticket"] = RejectionReason.BadTicket,
        ["bad_challenge"] = RejectionReason.BadChallenge,
        ["challenge_expired"] = RejectionReason.ChallengeExpired,
        ["bad_attestation"] = RejectionReason.BadAttestation,
        ["bad_assertion"] = RejectionReason.BadAssertion,
    };
}

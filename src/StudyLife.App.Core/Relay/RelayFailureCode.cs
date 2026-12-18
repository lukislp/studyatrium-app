namespace StudyLife.App.Core.Relay;

/// <summary>Which request of a registration a failure belongs to.</summary>
public enum RelayStage
{
    Challenge,
    Register,
}

/// <summary>
/// A short, machine-readable reason why the relay registration of the last run did not give a ticket, for
/// support (the "Connected services" card shows it raw). The relay writes no logs, so this is the only place the
/// reason can surface.
/// <para>Closed on purpose: a code can only be made by one of the members below, from a fixed list of words
/// plus, for an unreadable answer, the HTTP status number. It never holds a token, ticket, key, server id, a
/// device reference, a response body or any other data of the user or the device. Shape:
/// <c>rejected:&lt;reason of relay.v1&gt;</c>, <c>rate_limited</c>, <c>retry:&lt;cause&gt;</c>,
/// <c>refused:&lt;class&gt;</c> or <c>pending:&lt;cause&gt;</c>; at most 48 characters of
/// <c>a-z 0-9 _ : .</c>.</para>
/// </summary>
public readonly record struct RelayFailureCode
{
    /// <summary>What the shared client accepts (<c>RelayDetail.MaxLength</c> there).</summary>
    public const int MaxLength = 48;

    private RelayFailureCode(string value) => Value = value;

    public string Value { get; }

    public override string ToString() => Value;

    // Refusals of the request or the proof.
    public static RelayFailureCode RequestForm { get; } = new("refused:request_form");
    public static RelayFailureCode ProofSize { get; } = new("refused:proof_size");
    public static RelayFailureCode DeviceProof { get; } = new("refused:device_proof");

    // Not now.
    public static RelayFailureCode RateLimited { get; } = new("rate_limited");
    public static RelayFailureCode Relay { get; } = new("retry:relay");
    public static RelayFailureCode Unavailable { get; } = new("retry:unavailable");
    public static RelayFailureCode UnexpectedResult { get; } = new("retry:unexpected_result");
    public static RelayFailureCode ClockSkew { get; } = new("retry:clock_skew");
    public static RelayFailureCode BadExpiry { get; } = new("retry:bad_expiry");
    public static RelayFailureCode Attestation { get; } = new("retry:attestation");
    public static RelayFailureCode Storage { get; } = new("retry:storage");

    // Not a failure of the relay: the run did not get that far.
    public static RelayFailureCode NoToken { get; } = new("pending:no_token");
    public static RelayFailureCode HandOverFailed { get; } = new("pending:handover_failed");

    /// <summary>The relay's own reason of a <c>rejected</c> result (relay.v1, section 7), by its wire name.</summary>
    public static RelayFailureCode Rejected(RejectionReason reason) => new("rejected:" + reason switch
    {
        RejectionReason.TooLarge => "too_large",
        RejectionReason.Malformed => "malformed",
        RejectionReason.DuplicateKey => "duplicate_key",
        RejectionReason.UnknownField => "unknown_field",
        RejectionReason.BadPublicKey => "bad_public_key",
        RejectionReason.BadSignature => "bad_signature",
        RejectionReason.UnsupportedVersion => "unsupported_version",
        RejectionReason.AppMismatch => "app_mismatch",
        RejectionReason.TypeNotAllowed => "type_not_allowed",
        RejectionReason.UrgencyNotAllowed => "urgency_not_allowed",
        RejectionReason.BadId => "bad_id",
        RejectionReason.BadDelivery => "bad_delivery",
        RejectionReason.BadBody => "bad_body",
        RejectionReason.BadState => "bad_state",
        RejectionReason.EventNotAllowed => "event_not_allowed",
        RejectionReason.BadPlatform => "bad_platform",
        RejectionReason.BadEnvironment => "bad_environment",
        RejectionReason.BadToken => "bad_token",
        RejectionReason.BadServerId => "bad_server_id",
        RejectionReason.BadTicket => "bad_ticket",
        RejectionReason.BadChallenge => "bad_challenge",
        RejectionReason.ChallengeExpired => "challenge_expired",
        RejectionReason.BadAttestation => "bad_attestation",
        RejectionReason.BadAssertion => "bad_assertion",
        _ => "other",
    });

    /// <summary>No answer at all (the request failed, timed out or was cut off).</summary>
    public static RelayFailureCode NoAnswer(RelayStage stage) => new($"retry:{Name(stage)}_no_answer");

    /// <summary>An answer the contract lets the app read nothing from. Only its HTTP status number is kept
    /// (never the body); a number outside 100 to 599 is written as 0.</summary>
    public static RelayFailureCode Unreadable(RelayStage stage, int httpStatus) =>
        new($"retry:{Name(stage)}_unreadable:{(httpStatus is >= 100 and <= 599 ? httpStatus : 0)}");

    private static string Name(RelayStage stage) => stage == RelayStage.Challenge ? "challenge" : "register";
}

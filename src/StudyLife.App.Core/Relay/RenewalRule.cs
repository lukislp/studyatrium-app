namespace StudyLife.App.Core.Relay;

/// <summary>Why the app looks at its registration.</summary>
public enum RegistrationOccasion
{
    /// <summary>The app started: the ticket is renewed.</summary>
    AppStart,

    /// <summary>The user signed in: the ticket is renewed and the content key replaced.</summary>
    SignIn,

    /// <summary>A look in between (the app came to the foreground, the push token changed): the ticket is
    /// renewed only when something calls for it.</summary>
    Check,
}

/// <summary>What a look at the registration leads to.</summary>
public enum RegistrationStep
{
    /// <summary>The ticket stands; nothing is sent.</summary>
    Nothing,

    /// <summary>Renew the ticket with an assertion of the attested key.</summary>
    Renew,

    /// <summary>Register from the start, with a new attested key.</summary>
    Attest,
}

/// <summary>
/// When a ticket is renewed and when the device attests again (ADR 0001 of the relay, sections 1 and 5;
/// relay.v1, section 4.3). A ticket is renewed at app start and at its half-life; it can be renewed while
/// it is valid or expired by less than 60 days, after that the device attests again. A renewal may carry
/// another token or server, but not another environment. Pure: the clock is an argument.
/// <para>After the device has left a server (<see cref="DeviceDeparture"/>: sign-out, server switch, account
/// deletion) no ticket and no content key are stored, so the next sign-in gets <see cref="RegistrationStep.Attest"/>
/// and a new content key: it registers from the start with a new key (relay.v1, section 9, "Leaving").</para>
/// </summary>
public static class RenewalRule
{
    /// <summary>A ticket expired by this long or longer is no longer renewed (relay.v1, section 4.3).</summary>
    public static readonly TimeSpan RenewableAfterExpiry = TimeSpan.FromDays(60);

    public static RegistrationStep Decide(
        DeviceRegistrationState? state,
        bool hasContentKey,
        DeviceRegistrationRequest request,
        RegistrationOccasion occasion,
        DateTimeOffset now)
    {
        if (state is null || state.Environment != request.Environment)
            return RegistrationStep.Attest;
        if (now - state.ExpiresAt >= RenewableAfterExpiry)
            return RegistrationStep.Attest;
        if (occasion != RegistrationOccasion.Check || !hasContentKey || !state.Covers(request))
            return RegistrationStep.Renew;
        return now >= HalfLife(state) ? RegistrationStep.Renew : RegistrationStep.Nothing;
    }

    /// <summary>The middle between the moment the device got the ticket and the ticket's expiry.</summary>
    public static DateTimeOffset HalfLife(DeviceRegistrationState state) =>
        state.ExpiresAt <= state.ObtainedAt
            ? state.ObtainedAt
            : state.ObtainedAt + (state.ExpiresAt - state.ObtainedAt) / 2;

    /// <summary>
    /// Whether the device makes a new content key (ADR 0001, section 4: on install, on a server switch and
    /// on sign-in). Without a stored registration nobody can say which server the stored key was for, so
    /// that case gets a new key as well.
    /// </summary>
    public static bool NeedsNewContentKey(
        DeviceRegistrationState? state,
        bool hasContentKey,
        DeviceRegistrationRequest request,
        RegistrationOccasion occasion) =>
        !hasContentKey
        || state is null
        || occasion == RegistrationOccasion.SignIn
        || state.ServerId != request.ServerId;
}

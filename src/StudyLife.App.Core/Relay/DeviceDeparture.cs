namespace StudyLife.App.Core.Relay;

/// <summary>How leaving a server ended. Closed: these are all the cases.</summary>
public enum DepartureOutcome
{
    /// <summary>Neither a content key nor a ticket is on the device any more.</summary>
    Done,

    /// <summary>A secure store could not be written. Nothing was lost by trying: try again.</summary>
    StorageFailed,
}

/// <summary>
/// Leaving a server (relay.v1, section 9, "Leaving"; owner decision 2026-11-30): at sign-out, on a server
/// switch and when the account is deleted, the app deletes the content key and the ticket from the device.
/// An alert that arrives afterwards cannot be decrypted and shows the fallback. The next sign-in finds both
/// stores empty, so <see cref="DeviceRegistration"/> registers from the start with a new attested key and
/// makes a new content key (see <see cref="RenewalRule"/>).
/// <para>The key goes first: it is the only protection of content once the ticket is out of the app's hands,
/// because a ticket cannot be revoked. Both deletions are tried even when the first fails, and the outcome
/// is <see cref="DepartureOutcome.StorageFailed"/> when either did. Deleting what is not there is not an
/// error, so a repeated call is safe.</para>
/// <para>This makes no network call. Asking the server to delete its copies, while the session is still
/// valid, is the caller's job (<see cref="RelayLeaving"/>, which also runs this). Nothing here throws for a
/// failing store; only the caller's own cancellation does. (The name and the place of this entry point are a proposal, not part of
/// the contract.)</para>
/// </summary>
public sealed class DeviceDeparture(IRelayRegistrationStore registrations, IRelayContentKeyStore contentKeys)
{
    public async Task<DepartureOutcome> LeaveAsync(CancellationToken cancellationToken = default)
    {
        var keyGone = await Cleared(() => contentKeys.ClearAsync(cancellationToken), cancellationToken);
        var ticketGone = await Cleared(() => registrations.ClearAsync(cancellationToken), cancellationToken);
        return keyGone && ticketGone ? DepartureOutcome.Done : DepartureOutcome.StorageFailed;
    }

    private static async Task<bool> Cleared(Func<Task> clear, CancellationToken cancellationToken)
    {
        try
        {
            await clear();
            return true;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}

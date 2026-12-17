using StudyLife.App.Core;

namespace StudyLife.App.Services;

/// <summary>
/// The copies this app keeps outside the web view because they belong to the device, not to a session:
/// the home screen widget snapshot (with the Watch snapshot and the "next session" Live Activity that hang
/// off it), the focus timer's Live Activity (Android: its ongoing notification) - it shows this device's
/// timer of the session that just ended, and the server stops updating it with the session - the
/// Spotlight index, the Health opt-in (the next account connects Apple Health again), the queued native telemetry and the consent to it (the next sign-in asks the client to
/// apply the user's decision again), the files handed to the share sheet (data export, recovery codes in
/// the cache), text shared into the app but not yet turned into a note, the HTTP response cache and the
/// notifications already delivered (they carry course names and topics), and on iOS the push relay's content
/// key and ticket (relay.v1, section 9, "Leaving"; owner decision 2026-11-30). The one place that removes them,
/// used on every sign-out (SignOutLocalCopies, wired in AppRoot), when the account is deleted and when the
/// user leaves the server. Every step runs on its own: one that fails does not keep the others from running.
/// </summary>
public static class NativeLocalCopies
{
    public static async Task WipeAsync()
    {
        // First: once the device has left, the deleted content key is the only protection of alert content
        // (a ticket cannot be revoked), so no slower step comes before it.
        await RunAsync(LeaveRelayAsync);
        await RunAsync(HomeWidgetSnapshot.ClearAsync);
        await RunAsync(() => Run(TimerLiveActivity.EndOnThisDevice));
        await RunAsync(SpotlightIndexer.ClearAsync);
        await RunAsync(NativeTelemetry.RevokeAsync);
        await RunAsync(() => Run(HealthConnection.Clear));
        await RunAsync(() => Run(() => ExportFiles.Clear(Microsoft.Maui.Storage.FileSystem.CacheDirectory)));
        await RunAsync(() => Run(SharedNoteIntake.Discard));
        await RunAsync(() => Run(PlatformCaches.Clear));
    }

    /// <summary>
    /// Deletes the relay's content key, ticket and hand-over marker from the device (<c>RelayLeaving</c>,
    /// one per process, so it can stop a registration in progress first). iOS only; it is registered nowhere
    /// else. This step runs for every logged-out path, also a session the server revoked, where no request
    /// can reach the server any more (the server deletes its copy with the session).
    /// </summary>
    private static Task LeaveRelayAsync()
    {
#if IOS || MACCATALYST
        if (IPlatformApplication.Current?.Services.GetService(typeof(StudyLife.App.Core.Relay.RelayLeaving)) is StudyLife.App.Core.Relay.RelayLeaving leaving)
            return leaving.LeaveAsync();
#endif
        return Task.CompletedTask;
    }

    private static async Task RunAsync(Func<Task> step)
    {
        try { await step(); }
        catch { /* best effort: a copy that cannot be removed now must not block the sign-out */ }
    }

    private static Task Run(Action step)
    {
        step();
        return Task.CompletedTask;
    }
}
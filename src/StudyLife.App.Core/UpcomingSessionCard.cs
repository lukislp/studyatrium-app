namespace StudyLife.App.Core;

/// <summary>The next planned study session as the "starts soon" card shows it: the session's title (its topic,
/// else the course name, like the iOS Live Activity) and when it starts.</summary>
public sealed record UpcomingSession(string Title, DateTimeOffset StartsAt);

/// <summary>
/// The port of the "next session starts soon" card on this device, the counterpart of <see cref="ITimerLiveCard"/>
/// for the upcoming session. On Android it is an ongoing notification (NotificationUpcomingSessionCard); iOS keeps
/// its Live Activity bridge (UpcomingSessionActivity.cs) as it is. The coordinator talks only to this interface.
/// </summary>
public interface IUpcomingSessionCard
{
    /// <summary>Whether this device can show the card right now (notifications allowed, channel not switched
    /// off). False is a normal state: nothing is shown or scheduled.</summary>
    bool IsSupported { get; }

    /// <summary>Shows the card now, counting down to <see cref="UpcomingSession.StartsAt"/>; it removes itself at
    /// the start.</summary>
    void Show(UpcomingSession session);

    /// <summary>Remembers the session and shows the card at <paramref name="showAt"/> although the app may be
    /// asleep by then. Replaces an earlier schedule.</summary>
    void Schedule(UpcomingSession session, DateTimeOffset showAt);

    /// <summary>Removes the card and any schedule.</summary>
    void End();
}

/// <summary>What to do with the card after the plan changed.</summary>
public enum UpcomingSessionAction
{
    /// <summary>The card already says what it should.</summary>
    None,
    /// <summary>Show the card now.</summary>
    Show,
    /// <summary>Show it later, at <see cref="UpcomingSessionStep.ShowAt"/>.</summary>
    Schedule,
    /// <summary>Remove the card and any schedule.</summary>
    End,
}

/// <summary>The outcome of <see cref="UpcomingSessionPlan.Decide"/>: the action, the session it is about and,
/// for a schedule, when the card appears.</summary>
public readonly record struct UpcomingSessionStep(UpcomingSessionAction Action, UpcomingSession? Session, DateTimeOffset? ShowAt);

/// <summary>
/// The rules of the "next session starts soon" card, the same the iOS side applies in HomeWidgetSnapshot.UpdateAsync:
/// the card is up from <see cref="LeadMinutes"/> before the session starts, not while a focus timer runs (a
/// countdown to a session you are already studying would only be noise on top of the timer's own card), and it is
/// gone once the session starts, changes or is cancelled. Free of platform code so it is unit tested.
/// </summary>
public static class UpcomingSessionPlan
{
    /// <summary>The lead time: HomeWidgetSnapshot.UpcomingActivityLeadMinutes, which the iOS Live Activity uses.
    /// A test keeps the two equal.</summary>
    public const int LeadMinutes = 15;

    /// <param name="next">The next planned, not completed session; null when there is none.</param>
    /// <param name="timerActive">A focus timer is running.</param>
    /// <param name="shown">The session the card shows or has scheduled now (the last step's session).</param>
    /// <param name="visible">The card is on screen now, not only scheduled.</param>
    public static UpcomingSessionStep Decide(UpcomingSession? next, bool timerActive, DateTimeOffset now, UpcomingSession? shown, bool visible = false)
    {
        if (next is null || timerActive || next.StartsAt <= now)
            return shown is null
                ? new UpcomingSessionStep(UpcomingSessionAction.None, null, null)
                : new UpcomingSessionStep(UpcomingSessionAction.End, null, null);

        var showAt = next.StartsAt.AddMinutes(-LeadMinutes);
        if (showAt <= now)
        {
            // Within the lead: up now. The same session is not shown again, but one that was only scheduled is.
            return shown == next && visible
                ? new UpcomingSessionStep(UpcomingSessionAction.None, next, null)
                : new UpcomingSessionStep(UpcomingSessionAction.Show, next, null);
        }
        // Ahead of the lead: an alarm shows the card later, which the app cannot do while it sleeps.
        return shown == next
            ? new UpcomingSessionStep(UpcomingSessionAction.None, next, showAt)
            : new UpcomingSessionStep(UpcomingSessionAction.Schedule, next, showAt);
    }

    /// <summary>Whether a card scheduled for <paramref name="session"/> is drawn when its alarm rings at
    /// <paramref name="now"/>: from the lead on (an inexact alarm may ring a little early or late) until the
    /// start.</summary>
    public static bool IsDue(UpcomingSession session, DateTimeOffset now) =>
        now < session.StartsAt && now >= session.StartsAt.AddMinutes(-LeadMinutes - 1);

    /// <summary>The whole seconds until the start, never negative.</summary>
    public static int SecondsUntil(UpcomingSession session, DateTimeOffset now) =>
        Math.Max(0, (int)Math.Ceiling((session.StartsAt - now).TotalSeconds));
}

/// <summary>
/// Applies <see cref="UpcomingSessionPlan"/> to a card: remembers what the card shows and calls the port only
/// when something changes. Platform-neutral (it holds no Android types); the Android shell gives it the
/// notification card.
/// </summary>
public sealed class UpcomingSessionCoordinator
{
    private readonly IUpcomingSessionCard _card;
    private readonly object _gate = new();
    private UpcomingSession? _shown;
    private bool _visible;

    public UpcomingSessionCoordinator(IUpcomingSessionCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _card = card;
    }

    /// <summary>Brings the card in line with the next planned session. Best effort: a card that cannot be shown
    /// is not an error.</summary>
    public void Apply(UpcomingSession? next, bool timerActive, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_card.IsSupported)
            {
                if (_shown is not null) End();
                return;
            }
            var step = UpcomingSessionPlan.Decide(next, timerActive, now, _shown, _visible);
            switch (step.Action)
            {
                case UpcomingSessionAction.Show:
                    _card.Show(step.Session!);
                    _shown = step.Session;
                    _visible = true;
                    break;
                case UpcomingSessionAction.Schedule:
                    _card.Schedule(step.Session!, step.ShowAt!.Value);
                    _shown = step.Session;
                    _visible = false;
                    break;
                case UpcomingSessionAction.End:
                    End();
                    break;
            }
        }
    }

    /// <summary>Removes the card and forgets it (sign-out, delete account).</summary>
    public void End()
    {
        lock (_gate)
        {
            _card.End();
            _shown = null;
            _visible = false;
        }
    }
}

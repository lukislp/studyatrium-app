using System.Text.Json;
using System.Text.Json.Serialization;

namespace StudyLife.App.Core;

/// <summary>
/// What the focus timer's lock screen card shows: the iOS Live Activity's ContentState (endsAt, isBreak,
/// isPaused, secondsLeft, phaseTotalSeconds, round, totalRounds) plus the timer's name and the two phase
/// lengths. With the phase lengths the card can work out the following phases on its own (focus, break,
/// next round, finished: the same steps as TimerModeCatalog.AdvancePhase in the studylife repo), which the
/// Android card needs when the app sleeps at a phase end. iOS gets the same steps from the server's push.
/// </summary>
public sealed record TimerCardState(
    string Title,
    DateTimeOffset EndsAt,
    bool IsBreak,
    bool IsPaused,
    int SecondsLeft,
    int Round,
    int TotalRounds,
    int FocusSeconds,
    int BreakSeconds)
{
    /// <summary>The length of the shown phase (the Live Activity's phaseTotalSeconds).</summary>
    public int PhaseTotalSeconds => IsBreak ? BreakSeconds : FocusSeconds;
}

/// <summary>
/// The port of the focus timer's card on this device. One adapter per platform: the iOS Live Activity
/// (Swift bridge in native/ios-liveactivity) and the Android ongoing notification. The shell's coordinator
/// (TimerLiveActivityCoordinator) talks only to this interface, so neither the coordinator nor the client
/// knows which platform it runs on.
/// </summary>
public interface ITimerLiveCard
{
    /// <summary>Whether this device can show the card right now. False is a normal state (no Live Activities
    /// on this device or switched off, notifications not allowed, a build without the bridge): the timer then
    /// runs without a card, nothing is reported.</summary>
    bool IsSupported { get; }

    /// <summary>Shows the card or replaces what it shows.</summary>
    void Show(TimerCardState state);

    /// <summary>Removes the card, also one left over from an earlier run of the app.</summary>
    void End();

    /// <summary>Self-check after a show: is a card actually up?</summary>
    bool HasActive { get; }

    /// <summary>Self-check: the last error of the platform ("" = none).</summary>
    string LastError { get; }

    /// <summary>The pause/resume button on the card was pressed. May arrive on any thread.</summary>
    event Action? ToggleRequested;

    /// <summary>The Reset button on the card was pressed. May arrive on any thread.</summary>
    event Action? ResetRequested;
}

/// <summary>
/// The pure rules of the card: which phase it shows at a given moment, how much time is left (never less
/// than zero), and how the remainder reads. Free of platform code so it is unit tested; the Android adapter
/// and the Android widget render from it when an alarm wakes them at a phase end.
/// </summary>
public static class TimerCardSchedule
{
    /// <summary>The state the card shows at <paramref name="now"/>: the stored state while its phase runs or
    /// the timer is paused, the phase that follows when one or more phase ends have passed (each phase starts
    /// at the end of the one before, so the times stay exact after a long sleep), null when the last round's
    /// break is over and the timer has finished.</summary>
    public static TimerCardState? At(TimerCardState state, DateTimeOffset now)
    {
        if (state.TotalRounds < 1 || state.Round < 1 || state.Round > state.TotalRounds) return null;
        if (state.IsPaused) return state with { SecondsLeft = Math.Max(0, state.SecondsLeft) };

        var current = state;
        // A cycle of focus and break moves the end by at least one second unless both phases are empty;
        // the bound keeps a broken state (zero-length phases) from looping forever.
        var steps = 0;
        var maxSteps = 2 * state.TotalRounds + 2;
        while (now >= current.EndsAt)
        {
            if (++steps > maxSteps) return null;
            current = Advance(current);
            if (current is null) return null;
        }
        return current with { SecondsLeft = SecondsLeft(current.EndsAt, now) };
    }

    /// <summary>The running timer of the widget snapshot (HomeWidgetSnapshot: timerRunning, timerIsBreak,
    /// timerEndsAt, timerRound, timerRounds, timerFocusSeconds, timerBreakSeconds), or null when none runs.
    /// A snapshot of an older app version has no round and no phase lengths: its phase then is the only one,
    /// so the widget leaves the timer at its end instead of guessing the next phase.</summary>
    public static TimerCardState? FromWidgetSnapshot(bool running, bool isBreak, DateTimeOffset? endsAt,
        int round, int rounds, int focusSeconds, int breakSeconds)
    {
        if (!running || endsAt is not { } end) return null;
        if (rounds < 1 || round < 1 || round > rounds)
            return new TimerCardState("", end, isBreak, false, 0, 1, 1, 0, 0);
        return new TimerCardState("", end, isBreak, false, 0, round, rounds, Math.Max(0, focusSeconds), Math.Max(0, breakSeconds));
    }

    /// <summary>One phase step, as TimerModeCatalog.AdvancePhase: focus is followed by the break of the same
    /// round, a break by the focus of the next round, and the break of the last round ends the timer (null).</summary>
    public static TimerCardState? Advance(TimerCardState state)
    {
        if (!state.IsBreak)
            return state with { IsBreak = true, EndsAt = state.EndsAt.AddSeconds(state.BreakSeconds), SecondsLeft = state.BreakSeconds };
        var round = state.Round + 1;
        if (round > state.TotalRounds) return null;
        return state with { IsBreak = false, Round = round, EndsAt = state.EndsAt.AddSeconds(state.FocusSeconds), SecondsLeft = state.FocusSeconds };
    }

    /// <summary>Whole seconds from <paramref name="now"/> to the phase end, rounded up like TimerService does,
    /// never negative.</summary>
    public static int SecondsLeft(DateTimeOffset endsAt, DateTimeOffset now) =>
        Math.Max(0, (int)Math.Ceiling((endsAt - now).TotalSeconds));

    /// <summary>The remainder as a clock, the shape of the running countdown: m:ss below an hour, h:mm:ss from
    /// one hour on (formatRemaining in the Live Activity). Negative input reads 0:00.</summary>
    public static string Clock(int seconds)
    {
        var total = Math.Max(0, seconds);
        return total >= 3600
            ? $"{total / 3600}:{total % 3600 / 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}";
    }

    /// <summary>The remainder in whole minutes for the spoken text, rounded up so "0" is never said while
    /// time is left.</summary>
    public static int MinutesLeft(int seconds) => seconds <= 0 ? 0 : (seconds + 59) / 60;

    /// <summary>The spoken sentence of the card (TalkBack): name, phase, round and what is left, the parts
    /// joined like WidgetDescription so a screen reader pauses between them.</summary>
    public static string Spoken(string title, string phase, string round, string remaining) =>
        WidgetDescription.Compose(title, phase, round, remaining);
}

/// <summary>The stored form of <see cref="TimerCardState"/>: what the Android card keeps on the device so an
/// alarm can draw the next phase while the app is not running.</summary>
public static class TimerCardStore
{
    private sealed record Stored(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("endsAt")] long EndsAtMs,
        [property: JsonPropertyName("isBreak")] bool IsBreak,
        [property: JsonPropertyName("isPaused")] bool IsPaused,
        [property: JsonPropertyName("secondsLeft")] int SecondsLeft,
        [property: JsonPropertyName("round")] int Round,
        [property: JsonPropertyName("totalRounds")] int TotalRounds,
        [property: JsonPropertyName("focusSeconds")] int FocusSeconds,
        [property: JsonPropertyName("breakSeconds")] int BreakSeconds);

    public static string Serialize(TimerCardState state) => JsonSerializer.Serialize(new Stored(
        state.Title, state.EndsAt.ToUnixTimeMilliseconds(), state.IsBreak, state.IsPaused, state.SecondsLeft,
        state.Round, state.TotalRounds, state.FocusSeconds, state.BreakSeconds));

    /// <summary>The stored state, or null for nothing stored or something unreadable (an older or damaged
    /// value): the card then ends instead of showing a guess.</summary>
    public static TimerCardState? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<Stored>(json);
            if (s is null || s.TotalRounds < 1) return null;
            return new TimerCardState(s.Title ?? "", DateTimeOffset.FromUnixTimeMilliseconds(s.EndsAtMs), s.IsBreak,
                s.IsPaused, s.SecondsLeft, s.Round, s.TotalRounds, s.FocusSeconds, s.BreakSeconds);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

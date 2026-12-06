using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The focus timer card's schedule: which phase the Android notification and widget show when an alarm wakes
/// them at a phase end, that the time left is never negative, and that the steps are the timer's own
/// (TimerModeCatalog.AdvancePhase in the studylife repo: focus, break of the same round, focus of the next
/// round, finished after the last round's break).
/// </summary>
public class TimerCardScheduleTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Pomodoro: 25 min focus, 5 min break, 4 rounds; round 1's focus ends at 10:25.</summary>
    private static TimerCardState Pomodoro(int round = 1, bool isBreak = false, DateTimeOffset? endsAt = null) =>
        new("Pomodoro", endsAt ?? Start.AddMinutes(25), isBreak, false, 25 * 60, round, 4, 25 * 60, 5 * 60);

    [Fact]
    public void WhileThePhaseRuns_TheCardStaysInIt_WithTheTimeLeft()
    {
        var shown = TimerCardSchedule.At(Pomodoro(), Start.AddMinutes(10));

        Assert.NotNull(shown);
        Assert.False(shown!.IsBreak);
        Assert.Equal(1, shown.Round);
        Assert.Equal(15 * 60, shown.SecondsLeft);
        Assert.Equal(Start.AddMinutes(25), shown.EndsAt);
    }

    [Fact]
    public void AtTheFocusEnd_TheBreakOfTheSameRoundBegins()
    {
        var shown = TimerCardSchedule.At(Pomodoro(), Start.AddMinutes(25));

        Assert.NotNull(shown);
        Assert.True(shown!.IsBreak);
        Assert.Equal(1, shown.Round);
        Assert.Equal(Start.AddMinutes(30), shown.EndsAt);
        Assert.Equal(5 * 60, shown.SecondsLeft);
        Assert.Equal(5 * 60, shown.PhaseTotalSeconds);
    }

    [Fact]
    public void AtTheBreakEnd_TheNextRoundsFocusBegins()
    {
        var shown = TimerCardSchedule.At(Pomodoro(isBreak: true, endsAt: Start.AddMinutes(30)), Start.AddMinutes(30).AddSeconds(2));

        Assert.NotNull(shown);
        Assert.False(shown!.IsBreak);
        Assert.Equal(2, shown.Round);
        Assert.Equal(Start.AddMinutes(55), shown.EndsAt);
        Assert.Equal(25 * 60 - 2, shown.SecondsLeft);
        Assert.Equal(25 * 60, shown.PhaseTotalSeconds);
    }

    [Fact]
    public void AfterALongSleep_SeveralPhasesAreSkipped_AndEachStartsAtTheEndOfTheOneBefore()
    {
        // 10:00 + 25 focus + 5 break + 25 focus + 5 break = 11:00; at 11:10 round 3's focus has 15 min left.
        var shown = TimerCardSchedule.At(Pomodoro(), Start.AddMinutes(70));

        Assert.NotNull(shown);
        Assert.False(shown!.IsBreak);
        Assert.Equal(3, shown.Round);
        Assert.Equal(Start.AddMinutes(85), shown.EndsAt);
        Assert.Equal(15 * 60, shown.SecondsLeft);
    }

    [Fact]
    public void AfterTheLastRoundsBreak_TheTimerHasFinished()
    {
        var lastBreak = Pomodoro(round: 4, isBreak: true, endsAt: Start.AddMinutes(120));

        Assert.NotNull(TimerCardSchedule.At(lastBreak, Start.AddMinutes(119)));
        Assert.Null(TimerCardSchedule.At(lastBreak, Start.AddMinutes(120)));
        Assert.Null(TimerCardSchedule.At(Pomodoro(), Start.AddHours(5)));
    }

    [Fact]
    public void TheLastRoundsFocus_IsStillFollowedByItsBreak()
    {
        var shown = TimerCardSchedule.At(Pomodoro(round: 4, endsAt: Start.AddMinutes(115)), Start.AddMinutes(116));

        Assert.NotNull(shown);
        Assert.True(shown!.IsBreak);
        Assert.Equal(4, shown.Round);
    }

    [Fact]
    public void APausedCard_StaysAsItIs_HoweverLateItIs()
    {
        var paused = Pomodoro() with { IsPaused = true, SecondsLeft = 600, EndsAt = Start };

        var shown = TimerCardSchedule.At(paused, Start.AddHours(3));

        Assert.Equal(paused, shown);
    }

    [Fact]
    public void ABreakOfZeroMinutes_IsSkippedStraightIntoTheNextRound()
    {
        var noBreak = new TimerCardState("Sprint", Start.AddMinutes(15), false, false, 900, 1, 2, 15 * 60, 0);

        var shown = TimerCardSchedule.At(noBreak, Start.AddMinutes(15));

        Assert.NotNull(shown);
        Assert.False(shown!.IsBreak);
        Assert.Equal(2, shown.Round);
        Assert.Equal(Start.AddMinutes(30), shown.EndsAt);
    }

    [Fact]
    public void EmptyPhases_EndTheCardInsteadOfLoopingForever()
    {
        var broken = new TimerCardState("Broken", Start, false, false, 0, 1, 3, 0, 0);

        Assert.Null(TimerCardSchedule.At(broken, Start.AddMinutes(1)));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(5, 4)]
    [InlineData(1, 0)]
    public void ARoundOutsideTheTimer_EndsTheCard(int round, int totalRounds)
    {
        var state = Pomodoro() with { Round = round, TotalRounds = totalRounds };

        Assert.Null(TimerCardSchedule.At(state, Start));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(59)]
    [InlineData(299)]
    [InlineData(300)]
    [InlineData(301)]
    [InlineData(1499)]
    public void TheTimeLeft_IsNeverNegative_AroundEveryPhaseEnd(int secondsAfterStart)
    {
        // Walk through the first round in steps: the card always has 0 or more seconds left.
        var state = Pomodoro(endsAt: Start.AddSeconds(300));
        for (var offset = -2; offset <= 2; offset++)
        {
            var shown = TimerCardSchedule.At(state, Start.AddSeconds(secondsAfterStart + offset));
            if (shown is not null) Assert.InRange(shown.SecondsLeft, 0, shown.PhaseTotalSeconds + 300);
        }
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(0, 0)]
    [InlineData(-5, 5)]
    [InlineData(-0.2, 1)]
    public void SecondsLeft_RoundsUp_AndStopsAtZero(double secondsPastEnd, int expected) =>
        Assert.Equal(expected, TimerCardSchedule.SecondsLeft(Start, Start.AddSeconds(secondsPastEnd)));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(-30, "0:00")]
    [InlineData(59, "0:59")]
    [InlineData(25 * 60, "25:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(7195, "1:59:55")]
    public void TheClock_ReadsLikeTheRunningCountdown(int seconds, string expected) =>
        Assert.Equal(expected, TimerCardSchedule.Clock(seconds));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-10, 0)]
    [InlineData(1, 1)]
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(25 * 60, 25)]
    public void TheMinutesLeft_RoundUp_SoZeroIsNeverSaidWhileTimeIsLeft(int seconds, int expected) =>
        Assert.Equal(expected, TimerCardSchedule.MinutesLeft(seconds));

    [Fact]
    public void TheSpokenText_HasNamePhaseRoundAndTimeLeft_WithoutGlyphs() =>
        Assert.Equal("Pomodoro. Focus. Round 1 of 4. 25 min left",
            TimerCardSchedule.Spoken("Pomodoro", "Focus", "Round 1 of 4", "25 min left"));

    [Fact]
    public void TheLengthOfTheShownPhase_IsTheFocusOrTheBreak()
    {
        Assert.Equal(25 * 60, Pomodoro().PhaseTotalSeconds);
        Assert.Equal(5 * 60, Pomodoro(isBreak: true).PhaseTotalSeconds);
    }
}

public class TimerCardWidgetSnapshotTests
{
    private static readonly DateTimeOffset End = new(2026, 12, 6, 10, 25, 0, TimeSpan.Zero);

    [Fact]
    public void NoRunningTimer_IsNoTimer()
    {
        Assert.Null(TimerCardSchedule.FromWidgetSnapshot(false, false, End, 1, 4, 1500, 300));
        Assert.Null(TimerCardSchedule.FromWidgetSnapshot(true, false, null, 1, 4, 1500, 300));
    }

    [Fact]
    public void ARunningTimer_CarriesItsRoundAndPhaseLengths_SoTheWidgetFollowsThePhases()
    {
        var timer = TimerCardSchedule.FromWidgetSnapshot(true, false, End, 2, 4, 1500, 300);

        var shown = TimerCardSchedule.At(timer!, End.AddSeconds(1));

        Assert.NotNull(shown);
        Assert.True(shown!.IsBreak);
        Assert.Equal(2, shown.Round);
        Assert.Equal(End.AddMinutes(5), shown.EndsAt);
    }

    [Fact]
    public void ASnapshotOfAnOlderApp_WithoutRounds_EndsAtItsPhaseEnd_InsteadOfCountingBelowZero()
    {
        var timer = TimerCardSchedule.FromWidgetSnapshot(true, false, End, 0, 0, 0, 0);

        Assert.NotNull(TimerCardSchedule.At(timer!, End.AddSeconds(-1)));
        Assert.Null(TimerCardSchedule.At(timer!, End));
    }
}

public class TimerCardStoreTests
{
    [Fact]
    public void TheStoredState_ComesBackTheSame()
    {
        var state = new TimerCardState("Deep Dive ☕ \"quoted\"", DateTimeOffset.FromUnixTimeMilliseconds(1_796_000_000_123),
            true, false, 299, 2, 3, 3000, 600);

        Assert.Equal(state, TimerCardStore.Deserialize(TimerCardStore.Serialize(state)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not json")]
    [InlineData("{\"title\":\"x\",\"totalRounds\":0}")]
    [InlineData("[]")]
    public void NothingOrSomethingUnreadable_IsNoState(string? json) =>
        Assert.Null(TimerCardStore.Deserialize(json));
}

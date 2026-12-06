namespace StudyLife.App.Core.Tests;

/// <summary>When the "next session starts soon" card is shown, scheduled and removed (the rules the iOS Live Activity
/// follows in HomeWidgetSnapshot.UpdateAsync, plus the schedule only Android needs), and the coordinator that
/// applies them to a card.</summary>
public class UpcomingSessionPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static UpcomingSession In(int minutes, string title = "Analysis") => new(title, Now.AddMinutes(minutes));

    [Fact]
    public void TheLead_IsTheOneTheIosLiveActivityUses()
    {
        Assert.Equal(15, UpcomingSessionPlan.LeadMinutes);
        var snapshot = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App", "Services", "HomeWidgetSnapshot.cs"));
        Assert.Contains($"private const int UpcomingActivityLeadMinutes = {UpcomingSessionPlan.LeadMinutes};", snapshot);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "studylife.version"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(15)]
    public void WithinTheLead_TheCardIsShownNow(int minutesAhead)
    {
        var step = UpcomingSessionPlan.Decide(In(minutesAhead), timerActive: false, Now, shown: null);
        Assert.Equal(UpcomingSessionAction.Show, step.Action);
        Assert.Equal(In(minutesAhead), step.Session);
    }

    [Fact]
    public void FurtherAhead_TheCardIsScheduledForTheLead()
    {
        var step = UpcomingSessionPlan.Decide(In(120), timerActive: false, Now, shown: null);
        Assert.Equal(UpcomingSessionAction.Schedule, step.Action);
        Assert.Equal(Now.AddMinutes(120 - 15), step.ShowAt);
    }

    [Fact]
    public void TheSameSession_IsNotShownOrScheduledTwice()
    {
        var soon = In(10);
        Assert.Equal(UpcomingSessionAction.None, UpcomingSessionPlan.Decide(soon, false, Now, soon, visible: true).Action);
        var later = In(120);
        Assert.Equal(UpcomingSessionAction.None, UpcomingSessionPlan.Decide(later, false, Now, later).Action);
    }

    [Fact]
    public void AScheduledSession_IsShownOnceItsLeadHasCome()
    {
        var session = In(10);
        var step = UpcomingSessionPlan.Decide(session, false, Now, shown: session, visible: false);
        Assert.Equal(UpcomingSessionAction.Show, step.Action);
    }

    [Fact]
    public void AMovedOrRenamedSession_ReplacesTheOldOne()
    {
        var step = UpcomingSessionPlan.Decide(In(8), false, Now, shown: In(10));
        Assert.Equal(UpcomingSessionAction.Show, step.Action);
        step = UpcomingSessionPlan.Decide(In(10, "Algebra"), false, Now, shown: In(10), visible: true);
        Assert.Equal(UpcomingSessionAction.Show, step.Action);
    }

    [Fact]
    public void AFocusTimer_RemovesTheCardAndKeepsItAway()
    {
        Assert.Equal(UpcomingSessionAction.End, UpcomingSessionPlan.Decide(In(10), timerActive: true, Now, shown: In(10)).Action);
        Assert.Equal(UpcomingSessionAction.None, UpcomingSessionPlan.Decide(In(10), timerActive: true, Now, shown: null).Action);
    }

    [Fact]
    public void ACancelledSession_RemovesTheCard()
    {
        Assert.Equal(UpcomingSessionAction.End, UpcomingSessionPlan.Decide(null, false, Now, shown: In(10)).Action);
        Assert.Equal(UpcomingSessionAction.None, UpcomingSessionPlan.Decide(null, false, Now, shown: null).Action);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void OnceTheSessionHasStarted_TheCardIsGone(int minutes) =>
        Assert.Equal(UpcomingSessionAction.End, UpcomingSessionPlan.Decide(In(minutes), false, Now, shown: In(minutes)).Action);

    [Theory]
    [InlineData(30, false)]
    [InlineData(17, false)]
    [InlineData(16, true)]
    [InlineData(15, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    public void AnAlarm_ShowsTheCardFromTheLeadUntilTheStart(int minutesBeforeStart, bool due)
    {
        // A minute of slack before the lead: an inexact alarm may ring a little early.
        var session = new UpcomingSession("Analysis", Now);
        Assert.Equal(due, UpcomingSessionPlan.IsDue(session, Now.AddMinutes(-minutesBeforeStart)));
    }

    [Fact]
    public void TheCountdown_NeverGoesBelowZero()
    {
        Assert.Equal(600, UpcomingSessionPlan.SecondsUntil(In(10), Now));
        Assert.Equal(1, UpcomingSessionPlan.SecondsUntil(new UpcomingSession("x", Now.AddMilliseconds(200)), Now));
        Assert.Equal(0, UpcomingSessionPlan.SecondsUntil(In(-3), Now));
    }

    private sealed class FakeCard : IUpcomingSessionCard
    {
        public bool Supported { get; set; } = true;
        public bool IsSupported => Supported;
        public List<string> Calls { get; } = [];
        public void Show(UpcomingSession session) => Calls.Add($"show {session.Title}");
        public void Schedule(UpcomingSession session, DateTimeOffset showAt) => Calls.Add($"schedule {session.Title} {showAt:HH:mm}");
        public void End() => Calls.Add("end");
    }

    [Fact]
    public void TheCoordinator_CallsTheCardOnlyWhenSomethingChanges()
    {
        var card = new FakeCard();
        var coordinator = new UpcomingSessionCoordinator(card);

        coordinator.Apply(In(120), false, Now);
        coordinator.Apply(In(120), false, Now);
        coordinator.Apply(In(120), false, Now.AddMinutes(105)); // the lead has come, the card was only scheduled
        coordinator.Apply(In(120), false, Now.AddMinutes(106));
        coordinator.Apply(In(120), true, Now.AddMinutes(107)); // a focus timer started
        coordinator.Apply(In(120), true, Now.AddMinutes(108));

        Assert.Equal(["schedule Analysis 10:45", "show Analysis", "end"], card.Calls);
    }

    [Fact]
    public void TheCoordinator_ReplacesAScheduleWhenTheSessionChanges()
    {
        var card = new FakeCard();
        var coordinator = new UpcomingSessionCoordinator(card);
        coordinator.Apply(In(120), false, Now);
        coordinator.Apply(In(180, "Algebra"), false, Now);
        coordinator.Apply(null, false, Now);
        coordinator.Apply(null, false, Now);
        Assert.Equal(["schedule Analysis 10:45", "schedule Algebra 11:45", "end"], card.Calls);
    }

    [Fact]
    public void WithoutNotifications_NothingIsShownOrScheduled_AndAnOldCardIsRemoved()
    {
        var card = new FakeCard { Supported = false };
        var coordinator = new UpcomingSessionCoordinator(card);
        coordinator.Apply(In(10), false, Now);
        Assert.Empty(card.Calls);

        card.Supported = true;
        coordinator.Apply(In(10), false, Now);
        card.Supported = false;
        coordinator.Apply(In(10), false, Now);
        Assert.Equal(["show Analysis", "end"], card.Calls);
    }

    [Fact]
    public void AnExplicitEnd_ForgetsTheCard()
    {
        var card = new FakeCard();
        var coordinator = new UpcomingSessionCoordinator(card);
        coordinator.Apply(In(10), false, Now);
        coordinator.End();
        coordinator.Apply(In(10), false, Now);
        Assert.Equal(["show Analysis", "end", "show Analysis"], card.Calls);
    }
}

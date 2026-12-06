namespace StudyLife.App.Core.Tests;

/// <summary>
/// The rule that asks once for the "Alarms and reminders" permission, its flow over the port, and source
/// guards for the Android adapter (the settings intent, the stored "asked" flag, no Android branch in the
/// coordinator, iOS untouched).
/// </summary>
public class ExactAlarmPromptTests
{
    [Theory]
    [InlineData(true, false, false, true, true)]
    [InlineData(false, false, false, true, false)] // platform has no such permission
    [InlineData(true, true, false, true, false)]   // already allowed
    [InlineData(true, false, true, true, false)]   // asked before: never again
    [InlineData(true, false, false, false, false)] // no timer is starting
    [InlineData(true, true, true, true, false)]
    public void Rule_AsksOnlyOnceWhenATimerStartsWithoutThePermission(
        bool supported, bool allowed, bool asked, bool starting, bool expected) =>
        Assert.Equal(expected, ExactAlarmPromptRule.ShouldAsk(supported, allowed, asked, starting));

    private sealed class FakePermission(bool applicable, bool granted, bool asked) : IExactAlarmPermission
    {
        public bool IsApplicable => applicable;
        public bool IsGranted => granted;
        public bool WasAsked { get; private set; } = asked;
        public int Questions { get; private set; }

        public void Ask()
        {
            Questions++;
            WasAsked = true;
        }
    }

    [Fact]
    public void Flow_AsksOnTheFirstTimerStartOnly()
    {
        var permission = new FakePermission(applicable: true, granted: false, asked: false);

        Assert.True(ExactAlarmPromptFlow.OnTimerStarting(permission));
        Assert.False(ExactAlarmPromptFlow.OnTimerStarting(permission));
        Assert.False(ExactAlarmPromptFlow.OnTimerStarting(permission));
        Assert.Equal(1, permission.Questions);
    }

    [Fact]
    public void Flow_StaysSilentWhereThereIsNothingToAsk()
    {
        Assert.False(ExactAlarmPromptFlow.OnTimerStarting(null));

        var none = new FakePermission(applicable: false, granted: false, asked: false);
        var allowed = new FakePermission(applicable: true, granted: true, asked: false);
        Assert.False(ExactAlarmPromptFlow.OnTimerStarting(none));
        Assert.False(ExactAlarmPromptFlow.OnTimerStarting(allowed));
        Assert.Equal(0, none.Questions + allowed.Questions);
    }

    private static string AppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "studylife.version")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "StudyLife.App");
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([AppDir(), .. parts]));

    [Fact]
    public void Adapter_OpensTheSystemSettingOfThisAppAndStoresTheAnswer()
    {
        var adapter = Source("Platforms", "Android", "ExactAlarmPermission.cs");
        Assert.Contains("class ExactAlarmPermission : IExactAlarmPermission", adapter);
        Assert.Contains("Settings.ActionRequestScheduleExactAlarm", adapter);
        Assert.Contains("\"package:\" + activity.PackageName", adapter);
        Assert.Contains("Preferences.Default.Set(AskedKey, true)", adapter);
        Assert.Contains("Preferences.Default.Get(AskedKey, false)", adapter);
        Assert.Contains("OperatingSystem.IsAndroidVersionAtLeast(31)", adapter);
        Assert.Contains("TimerPhaseAlarm.CanRingOnTime", adapter);
        Assert.Contains("Resource.String.exact_alarm_not_now", adapter);
    }

    [Fact]
    public void Coordinator_UsesThePortOnly_AndIosHasNoAdapter()
    {
        var file = Source("Services", "TimerLiveActivity.cs");
        var coordinator = file[file.IndexOf("public sealed class TimerLiveActivityCoordinator", StringComparison.Ordinal)..];
        Assert.Contains("ExactAlarmPromptFlow.OnTimerStarting(_exactAlarms)", coordinator);
        Assert.DoesNotContain("ExactAlarmPermission.", coordinator);
        Assert.DoesNotContain("#if ANDROID", coordinator);
        Assert.Contains("IExactAlarmPermission? ExactAlarmsForThisDevice => null;", file);
    }

    [Fact]
    public void ARegrantIsNoticedWhenTheAppResumes()
    {
        Assert.Contains("NotificationTimerCard.Instance.OnAppResumed(this)", Source("Platforms", "Android", "MainActivity.cs"));
        var card = Source("Platforms", "Android", "NotificationTimerCard.cs");
        var resumed = card[card.IndexOf("internal void OnAppResumed", StringComparison.Ordinal)..];
        resumed = resumed[..resumed.IndexOf("private void Redraw", StringComparison.Ordinal)];
        Assert.Contains("TimerPhaseAlarm.CanRingOnTime", resumed);
        Assert.Contains("TimerPhaseAlarm.Schedule(", resumed);
    }
}

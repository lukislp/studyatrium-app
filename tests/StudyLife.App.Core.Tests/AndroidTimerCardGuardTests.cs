using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// Guards of the Android focus timer notification that only a device would show otherwise: the permissions it
/// relies on, the silent channel, the receiver that only the app's own intents reach, the rule that it shows only
/// while notifications are allowed, and the clean split between the platform-neutral coordinator and the
/// adapters (one port, ITimerLiveCard; no Android branch in the coordinator).
/// </summary>
public class AndroidTimerCardGuardTests
{
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    private static string AppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "studylife.version")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "StudyLife.App");
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([AppDir(), .. parts]));

    private static string Card => Source("Platforms", "Android", "NotificationTimerCard.cs");

    private static HashSet<string> Permissions() =>
        XDocument.Load(Path.Combine(AppDir(), "Platforms", "Android", "AndroidManifest.xml")).Root!
            .Elements("uses-permission")
            .Select(e => (string?)e.Attribute(Android + "name") ?? "")
            .ToHashSet();

    [Theory]
    [InlineData("android.permission.POST_NOTIFICATIONS")]
    [InlineData("android.permission.POST_PROMOTED_NOTIFICATIONS")]
    [InlineData("android.permission.SCHEDULE_EXACT_ALARM")]
    public void TheManifest_DeclaresWhatTheCardNeeds(string permission) =>
        Assert.Contains(permission, Permissions());

    [Theory]
    [InlineData("android.permission.USE_EXACT_ALARM")]
    [InlineData("android.permission.FOREGROUND_SERVICE")]
    public void TheManifest_AsksForNothingReservedForOtherKindsOfApps(string permission) =>
        Assert.DoesNotContain(permission, Permissions());

    [Fact]
    public void TheChannel_IsSilent()
    {
        var card = Card;
        Assert.Contains("NotificationImportance.Low", card);
        Assert.Contains("SetOnlyAlertOnce(true)", card);
        Assert.Contains("EnableVibration(false)", card);
        Assert.DoesNotContain("NotificationImportance.High", card);
        Assert.DoesNotContain("NotificationImportance.Default", card);
    }

    [Fact]
    public void TheCard_ShowsOnlyWhileNotificationsAreAllowed()
    {
        var card = Card;
        var supported = card[card.IndexOf("public bool IsSupported", StringComparison.Ordinal)..];
        supported = supported[..supported.IndexOf("public void Show", StringComparison.Ordinal)];
        Assert.Contains("AreNotificationsEnabled()", supported);
        Assert.Contains("NotificationImportance.None", supported);
    }

    [Fact]
    public void TheCard_QualifiesForALiveUpdate_AndNeverCountsBelowZero()
    {
        var card = Card;
        Assert.Contains("\"android.requestPromotedOngoing\"", card);
        Assert.Contains("SetOngoing(true)", card);
        Assert.DoesNotContain("SetColorized(true)", card);
        Assert.DoesNotContain("SetCustomContentView", card);
        Assert.Contains("SetChronometerCountDown(true)", card);
        Assert.Contains("SetTimeoutAfter(", card);
        Assert.Contains("TimerPhaseAlarm.Schedule(", card);
    }

    [Fact]
    public void TheButtonsAndAlarms_ReachAReceiverNoOtherAppCanCall()
    {
        var receiver = Source("Platforms", "Android", "TimerCardReceiver.cs");
        Assert.Matches(@"\[BroadcastReceiver\(Exported = false\)\]", receiver);
        Assert.DoesNotContain("IntentFilter", receiver);
        foreach (var source in new[] { Card, Source("Platforms", "Android", "TimerPhaseAlarm.cs") })
        {
            Assert.Contains("PendingIntentFlags.Immutable", source);
            Assert.DoesNotContain("PendingIntentFlags.Mutable", source);
            Assert.Contains("new Intent(context, typeof(TimerCardReceiver))", source);
        }
    }

    [Fact]
    public void TheCoordinator_TalksToThePortOnly()
    {
        var file = Source("Services", "TimerLiveActivity.cs");
        var coordinator = file[file.IndexOf("public sealed class TimerLiveActivityCoordinator", StringComparison.Ordinal)..];

        Assert.DoesNotContain("#if ANDROID", coordinator);
        Assert.DoesNotContain("NotificationTimerCard", coordinator);
        Assert.DoesNotMatch(new Regex(@"TimerLiveActivity\.(Update|End|IsSupported|HasActive|LastError)\b"), coordinator);
        Assert.Contains("ITimerLiveCard", coordinator);
    }

    [Fact]
    public void BothAdapters_ImplementTheSamePort()
    {
        Assert.Contains("class LiveActivityTimerCard : ITimerLiveCard", Source("Services", "TimerLiveActivity.cs"));
        Assert.Contains("class NotificationTimerCard : ITimerLiveCard", Card);
    }

    [Fact]
    public void SigningOut_EndsTheCardOfThisDevice()
    {
        Assert.Contains("TimerLiveActivity.EndOnThisDevice", Source("Services", "NativeLocalCopies.cs"));
        Assert.Contains("EndOnThisDevice() => TimerLiveCards.ForThisDevice.End()", Source("Services", "TimerLiveActivity.cs"));
    }
}

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// Guards of the Android home screen widgets and the "next session starts soon" notification that only a device
/// would show otherwise: the receivers the manifest is generated from, the widget info files, the silent channel,
/// the receiver that only the app's own intents reach, and the clean split between the pure rules (App.Core), the
/// port and the platform adapters. Also that the iOS side of HomeWidgetSnapshot stays as it is.
/// </summary>
public class AndroidWidgetGuardTests
{
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "studylife.version")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string AppDir() => Path.Combine(RepoRoot(), "src", "StudyLife.App");

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([AppDir(), .. parts]));

    private static string Resource(params string[] parts) =>
        File.ReadAllText(Path.Combine([AppDir(), "Platforms", "Android", "Resources", .. parts]));

    private static XElement Info(string name) => XDocument.Parse(Resource("xml", name)).Root!;

    private static string? Attr(XElement element, string name) => (string?)element.Attribute(Android + name);

    [Theory]
    [InlineData("StudyTodayWidgetProvider.cs", "@string/widget_label", "@xml/studylife_widget_info")]
    [InlineData("CourseProgressWidgetProvider.cs", "@string/widget_label_courses", "@xml/studylife_courses_widget_info")]
    public void EachWidget_IsAnExportedReceiverForTheWidgetUpdateWithItsInfoFile(string file, string label, string info)
    {
        var source = Source("Platforms", "Android", file);
        Assert.Contains($"[BroadcastReceiver(Label = \"{label}\", Exported = true)]", source);
        Assert.Contains("android.appwidget.action.APPWIDGET_UPDATE", source);
        Assert.Contains($"[MetaData(\"android.appwidget.provider\", Resource = \"{info}\")]", source);
        Assert.Contains(": AppWidgetProvider", source);
    }

    [Fact]
    public void TheTwoWidgets_HaveTheirOwnInfoFileAndAllLayoutsExist()
    {
        foreach (var layout in new[] { "widget_study_today.xml", "widget_study_today_medium.xml", "widget_course_progress.xml" })
            Assert.Contains("android:id=\"@+id/widget_root\"", Resource("layout", layout));

        var today = Info("studylife_widget_info.xml");
        Assert.Equal("@layout/widget_study_today", Attr(today, "initialLayout"));
        Assert.Equal("2", Attr(today, "targetCellWidth"));
        Assert.Equal("2", Attr(today, "targetCellHeight"));
        Assert.Equal("horizontal", Attr(today, "resizeMode"));
        Assert.Equal("home_screen", Attr(today, "widgetCategory"));

        var courses = Info("studylife_courses_widget_info.xml");
        Assert.Equal("@layout/widget_course_progress", Attr(courses, "initialLayout"));
        Assert.Equal("4", Attr(courses, "targetCellWidth"));
        Assert.Equal("2", Attr(courses, "targetCellHeight"));
        Assert.Equal("vertical", Attr(courses, "resizeMode"));
        Assert.Equal("home_screen", Attr(courses, "widgetCategory"));
    }

    [Theory]
    [InlineData("studylife_widget_info.xml", "widget_description_today")]
    [InlineData("studylife_courses_widget_info.xml", "widget_description_courses")]
    public void TheWidgetPicker_ShowsTheIosDescriptionOfTheWidget(string infoFile, string name)
    {
        Assert.Equal($"@string/{name}", Attr(Info(infoFile), "description"));
        Assert.Contains($"name=\"{name}\"", Resource("values", "widget_strings.xml"));
    }

    [Fact]
    public void BothWidgets_AreRedrawnAfterEverySnapshotWrite_AndAfterASignOut()
    {
        var snapshot = Source("Services", "HomeWidgetSnapshot.cs");
        Assert.Equal(2, Regex.Matches(snapshot, @"AndroidHomeWidgets\.UpdateAll\(").Count);
        var helper = Source("Platforms", "Android", "WidgetTexts.cs");
        Assert.Contains("StudyTodayWidgetProvider.UpdateAll(context);", helper);
        Assert.Contains("CourseProgressWidgetProvider.UpdateAll(context);", helper);
        // The phase end alarm of the Today widget redraws both, through the same helper.
        Assert.Contains("AndroidHomeWidgets.UpdateAll(context);", Source("Platforms", "Android", "TimerCardReceiver.cs"));
    }

    [Fact]
    public void TheProviders_ChooseTheLayoutBySize_WithTheResponsiveMapFromAndroid12()
    {
        foreach (var file in new[] { "StudyTodayWidgetProvider.cs", "CourseProgressWidgetProvider.cs" })
        {
            var source = Source("Platforms", "Android", file);
            Assert.Contains("OperatingSystem.IsAndroidVersionAtLeast(31)", source);
            Assert.Contains("new RemoteViews(sizes)", source);
            Assert.Contains("OnAppWidgetOptionsChanged", source);
            Assert.Contains("WidgetTexts.LocalizedContext(context,", source);
        }
        // The choice itself is the pure plan, not code in the provider.
        Assert.Contains("TodayWidgetPlan.SizeFor(", Source("Platforms", "Android", "StudyTodayWidgetProvider.cs"));
        Assert.Contains("TodayWidgetPlan.Rows(", Source("Platforms", "Android", "StudyTodayWidgetProvider.cs"));
        Assert.Contains("CourseWidgetPlan.SizeFor(", Source("Platforms", "Android", "CourseProgressWidgetProvider.cs"));
        Assert.Contains("CourseWidgetPlan.MaxCourses(", Source("Platforms", "Android", "CourseProgressWidgetProvider.cs"));
    }

    [Fact]
    public void TheWidgets_ReadTheSnapshotOnly_WithoutAServerCall()
    {
        foreach (var file in new[] { "StudyTodayWidgetProvider.cs", "CourseProgressWidgetProvider.cs", "NotificationUpcomingSessionCard.cs" })
        {
            var source = Source("Platforms", "Android", file);
            Assert.DoesNotContain("HttpClient", source);
            Assert.DoesNotContain("System.Net", source);
        }
    }

    [Fact]
    public void TheMediumCardsFocusButton_IsTheOnlyExtraTapTarget_AndOpensTheFocusLink()
    {
        var source = Source("Platforms", "Android", "StudyTodayWidgetProvider.cs");
        var targets = Regex.Matches(source, @"SetOnClickPendingIntent\(\s*Resource\.Id\.(\w+)").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(["widget_root", "widget_start_focus"], targets);
        Assert.Contains("studylife://shortcut/focus", Source("Platforms", "Android", "WidgetTexts.cs"));
    }

    [Fact]
    public void TheUpcomingChannel_IsSilentLikeTheLiveActivity()
    {
        var card = Source("Platforms", "Android", "NotificationUpcomingSessionCard.cs");
        Assert.Contains("NotificationImportance.Low", card);
        Assert.Contains("SetOnlyAlertOnce(true)", card);
        Assert.Contains("EnableVibration(false)", card);
        Assert.DoesNotContain("NotificationImportance.High", card);
        Assert.DoesNotContain("NotificationImportance.Default", card);
        Assert.Contains("internal const string ChannelId = \"studylife-upcoming\";", card);
        Assert.NotEqual(4711, int.Parse(Regex.Match(card, @"NotificationId = (\d+);").Groups[1].Value));
    }

    [Fact]
    public void TheUpcomingCard_CountsDownEndsAtTheStartAndStaysPrivateOnALockedScreen()
    {
        var card = Source("Platforms", "Android", "NotificationUpcomingSessionCard.cs");
        Assert.Contains("SetOngoing(true)", card);
        Assert.Contains("SetChronometerCountDown(true)", card);
        Assert.Contains("SetTimeoutAfter(", card);
        Assert.Contains("UpcomingSessionPlan.SecondsUntil(", card);
        Assert.Contains("NotificationVisibility.Private", card);
        Assert.Contains("\"android.requestPromotedOngoing\"", card);
        Assert.DoesNotContain("SetColorized(true)", card);
        Assert.Contains("AreNotificationsEnabled()", card);
        Assert.Contains("NotificationImportance.None", card);
        // It shares the timer card's wake-up, and is not drawn on top of the timer's own card.
        Assert.Contains("TimerPhaseAlarm.Target.Upcoming", card);
        Assert.Contains("NotificationTimerCard.Instance.HasActive", card);
    }

    [Fact]
    public void TheAlarmReceiver_StaysPrivateToTheApp_AndKnowsTheUpcomingAction()
    {
        var receiver = Source("Platforms", "Android", "TimerCardReceiver.cs");
        Assert.Contains("[BroadcastReceiver(Exported = false)]", receiver);
        Assert.Contains("case ActionUpcomingSession:", receiver);
        var alarm = Source("Platforms", "Android", "TimerPhaseAlarm.cs");
        var codes = Regex.Matches(alarm, @"(Notification|Widget|Upcoming) = (\d+),").Select(m => m.Groups[2].Value).ToList();
        Assert.Equal(3, codes.Count);
        Assert.Equal(3, codes.Distinct().Count());
    }

    [Fact]
    public void TheUpcomingCard_IsAPortWithAPlatformNeutralCoordinator()
    {
        foreach (var file in new[] { "UpcomingSessionCard.cs", "HomeWidgetPlan.cs" })
        {
            var core = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App.Core", file));
            Assert.DoesNotMatch(@"(?m)^using (Android|Microsoft\.Maui)", core);
        }
        var port = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App.Core", "UpcomingSessionCard.cs"));
        Assert.Contains("public interface IUpcomingSessionCard", port);
        Assert.Contains("public sealed class UpcomingSessionCoordinator", port);
        Assert.Contains("class NotificationUpcomingSessionCard : IUpcomingSessionCard", Source("Platforms", "Android", "NotificationUpcomingSessionCard.cs"));
    }

    [Fact]
    public void TheIosPaths_OfTheSnapshotWriterKnowNothingOfTheAndroidWidgets()
    {
        var lines = Source("Services", "HomeWidgetSnapshot.cs").Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToList();
        var ios = new List<string>();
        var android = new List<string>();
        var inIos = false;
        foreach (var line in lines)
        {
            if (line == "#if IOS") { inIos = true; continue; }
            if (line is "#else" or "#endif") { inIos = false; continue; }
            (inIos ? ios : android).Add(line);
        }
        var iosText = string.Join("\n", ios);
        Assert.Contains("UpcomingSessionActivity.Start(upcomingTitle, new DateTimeOffset(next.StartTime));", iosText);
        Assert.Contains("next.StartTime <= now.AddMinutes(UpcomingActivityLeadMinutes)", iosText);
        Assert.Contains("TimerLiveActivity.ReloadHomeWidgets();", iosText);
        Assert.Contains("WatchBridge.PushSnapshot(snapshot.Json);", iosText);
        foreach (var name in new[] { "Android", "UpcomingSessionCoordinator", "UpcomingSessionPlan", "CourseProgress" })
            Assert.DoesNotContain(name, iosText);
        // The Android calls are all outside the iOS branches.
        var androidText = string.Join("\n", android);
        Assert.Contains("AndroidUpcomingSession.Apply(", androidText);
        Assert.Contains("AndroidUpcomingSession.End();", androidText);
    }
}

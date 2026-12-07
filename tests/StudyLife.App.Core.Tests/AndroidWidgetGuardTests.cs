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

    /// <summary>The provider class, its source file, its info file and its layout of each picker entry, in the
    /// order of HomeWidgetCatalog.All.</summary>
    private static readonly (string File, string Class, string Label, string Info, string Layout)[] Providers =
    [
        ("StudyTodayWidgetProvider.cs", "StudyTodayWidgetProvider", "@string/widget_label", "studylife_widget_info", "widget_study_today"),
        ("StudyTodayWidgetProvider.cs", "StudyTodayMediumWidgetProvider", "@string/widget_label", "studylife_widget_medium_info", "widget_study_today_medium"),
        ("CourseProgressWidgetProvider.cs", "CourseProgressWidgetProvider", "@string/widget_label_courses", "studylife_courses_widget_info", "widget_course_progress"),
        ("CourseProgressWidgetProvider.cs", "CourseProgressLargeWidgetProvider", "@string/widget_label_courses", "studylife_courses_large_widget_info", "widget_course_progress"),
    ];

    private static readonly string[] Layouts = ["widget_study_today.xml", "widget_study_today_medium.xml", "widget_course_progress.xml"];

    [Fact]
    public void EachPickerEntry_IsAnExportedReceiverForTheWidgetUpdateWithItsInfoFile()
    {
        Assert.Equal(HomeWidgetCatalog.All.Count, Providers.Length);
        for (var i = 0; i < Providers.Length; i++)
        {
            var (file, cls, label, info, _) = Providers[i];
            var source = Source("Platforms", "Android", file);
            // The three attributes directly above the class: the generated manifest's <receiver> of this entry.
            var receiver = Regex.Match(source,
                $@"\[BroadcastReceiver\(Label = ""{Regex.Escape(label)}"", Exported = true\)\]\s*" +
                @"\[IntentFilter\(new\[\] \{ ""android\.appwidget\.action\.APPWIDGET_UPDATE"" \}\)\]\s*" +
                $@"\[MetaData\(""android\.appwidget\.provider"", Resource = ""@xml/{info}""\)\]\s*" +
                $@"public class {cls} : (\w+)");
            Assert.True(receiver.Success, cls);
            Assert.Equal(i is 0 or 2 ? "AppWidgetProvider" : Providers[i - 1].Class, receiver.Groups[1].Value);
            // The entry it stands for, so its default size before Android 12 is the picker's.
            Assert.Contains($"HomeWidgetCatalog.All[{i}]", source);
        }
    }

    [Fact]
    public void ThePickerEntries_AreTheHomeScreenFamiliesOfTheIosWidgets()
    {
        var swift = File.ReadAllText(Path.Combine(RepoRoot(), "native", "ios-liveactivity", "Widget", "StudyTodayWidget.swift"));
        var ios = Regex.Matches(swift, @"StaticConfiguration\(kind: ""(\w+)""[\s\S]*?\.supportedFamilies\(\[([^\]]*)\]\)")
            .SelectMany(m => Regex.Matches(m.Groups[2].Value, @"\.system(Small|Medium|Large)")
                .Select(f => (m.Groups[1].Value, Enum.Parse<HomeWidgetFamily>(f.Groups[1].Value))))
            .ToList();
        Assert.Equal(4, ios.Count);
        Assert.Equal(ios, HomeWidgetCatalog.All.Select(e => (e.IosKind, e.Family)));
    }

    [Fact]
    public void EachInfoFile_AddsTheCardAtItsIosFamilysCells_AndLetsItBeResizedFreely()
    {
        for (var i = 0; i < Providers.Length; i++)
        {
            var entry = HomeWidgetCatalog.All[i];
            var info = Info(Providers[i].Info + ".xml");
            var (minResizeWidth, minResizeHeight) = HomeWidgetCatalog.MinResize(entry.Kind);
            Assert.Equal($"{entry.CellWidth}", Attr(info, "targetCellWidth"));
            Assert.Equal($"{entry.CellHeight}", Attr(info, "targetCellHeight"));
            Assert.Equal($"{entry.MinWidthDp}dp", Attr(info, "minWidth"));
            Assert.Equal($"{entry.MinHeightDp}dp", Attr(info, "minHeight"));
            Assert.Equal($"{minResizeWidth}dp", Attr(info, "minResizeWidth"));
            Assert.Equal($"{minResizeHeight}dp", Attr(info, "minResizeHeight"));
            Assert.Equal("horizontal|vertical", Attr(info, "resizeMode"));
            Assert.Equal("home_screen", Attr(info, "widgetCategory"));
            Assert.Equal($"@layout/{Providers[i].Layout}", Attr(info, "initialLayout"));
            Assert.Equal($"@layout/{Providers[i].Layout}", Attr(info, "previewLayout"));
            // A maximum below the target cells (the old 110 dp cap was one row on a tablet) contradicts them.
            Assert.Null(Attr(info, "maxResizeWidth"));
            Assert.Null(Attr(info, "maxResizeHeight"));
        }
    }

    /// <summary>The view classes a RemoteViews layout may inflate (the @RemoteView classes up to API 30; the app's
    /// minimum is 24). Anything else - a plain &lt;View&gt; divider, for one - fails the whole card where the
    /// launcher applies that layout. Android lint's RemoteViewLayout check knows the same list, but the MAUI build
    /// does not run lint.</summary>
    private static readonly HashSet<string> RemoteViewsClasses =
    [
        "AdapterViewFlipper", "FrameLayout", "GridLayout", "GridView", "LinearLayout", "ListView", "RelativeLayout",
        "StackView", "ViewFlipper", "AnalogClock", "Button", "Chronometer", "ImageButton", "ImageView", "ProgressBar",
        "TextClock", "TextView", "ViewStub", "include", "merge",
    ];

    [Fact]
    public void EveryWidgetLayout_UsesOnlyViewsRemoteViewsCanInflate()
    {
        foreach (var layout in Layouts)
        {
            var root = XDocument.Parse(Resource("layout", layout)).Root!;
            foreach (var element in root.DescendantsAndSelf())
                Assert.True(RemoteViewsClasses.Contains(element.Name.LocalName), $"{layout}: <{element.Name.LocalName}>");
        }
    }

    [Fact]
    public void TheCard_HasTheSystemCornerRadiusFromAndroid12AndClipsToIt()
    {
        var background = Resource("drawable-v31", "widget_background.xml");
        Assert.Contains("@android:dimen/system_app_widget_background_radius", background);
        Assert.Contains("@color/widget_background", background);
        foreach (var layout in Layouts)
            Assert.Equal("true", Attr(XDocument.Parse(Resource("layout", layout)).Root!, "clipToOutline"));
    }

    [Fact]
    public void TheLayoutFiles_CarryTheBaseTextSizesTheProvidersScale()
    {
        foreach (var layout in new[] { "widget_study_today.xml", "widget_study_today_medium.xml" })
        {
            var views = XDocument.Parse(Resource("layout", layout)).Root!.DescendantsAndSelf()
                .Where(e => Attr(e, "textSize") is not null).ToList();
            Assert.NotEmpty(views);
            foreach (var view in views)
            {
                var big = Attr(view, "id") is "@+id/widget_value" or "@+id/widget_chrono";
                Assert.Equal($"{(big ? TodayWidgetPlan.ValueTextSp : TodayWidgetPlan.CaptionTextSp)}sp", Attr(view, "textSize"));
            }
        }
        var course = XDocument.Parse(Resource("layout", "widget_course_progress.xml")).Root!.DescendantsAndSelf()
            .Where(e => Attr(e, "textSize") is not null);
        Assert.All(course, view => Assert.Equal($"{CourseWidgetPlan.TextSp}sp", Attr(view, "textSize")));
        var styleSizes = XDocument.Parse(Resource("values", "widget_styles.xml")).Root!.Descendants("item")
            .Where(item => (string?)item.Attribute("name") == "android:textSize").Select(item => item.Value).ToList();
        Assert.NotEmpty(styleSizes);
        Assert.All(styleSizes, size => Assert.Equal($"{CourseWidgetPlan.TextSp}sp", size));
    }

    [Theory]
    [InlineData("studylife_widget_info.xml", "widget_description_today")]
    [InlineData("studylife_widget_medium_info.xml", "widget_description_today")]
    [InlineData("studylife_courses_widget_info.xml", "widget_description_courses")]
    [InlineData("studylife_courses_large_widget_info.xml", "widget_description_courses")]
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
        // Each of them redraws the cards of both its picker entries.
        foreach (var (file, cls, _, _, _) in Providers)
            Assert.Contains($"WidgetTexts.UpdateAll<{cls}>(context);", Source("Platforms", "Android", file));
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
            Assert.Contains("foreach (var box in ResponsiveWidget.Grid)", source);
            Assert.Contains("OnAppWidgetOptionsChanged", source);
            Assert.Contains("WidgetTexts.LocalizedContext(context,", source);
        }
        // The choice itself is the pure plan, not code in the provider.
        Assert.Contains("TodayWidgetPlan.LayoutFor(", Source("Platforms", "Android", "StudyTodayWidgetProvider.cs"));
        Assert.Contains("TodayWidgetPlan.Rows(", Source("Platforms", "Android", "StudyTodayWidgetProvider.cs"));
        Assert.Contains("CourseWidgetPlan.LayoutFor(", Source("Platforms", "Android", "CourseProgressWidgetProvider.cs"));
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
        foreach (var file in new[] { "UpcomingSessionCard.cs", "HomeWidgetPlan.cs", "HomeWidgetLayout.cs" })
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

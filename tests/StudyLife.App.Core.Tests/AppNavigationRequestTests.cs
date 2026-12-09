using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class AppNavigationRequestTests
{
    [Fact]
    public void SiriOpenFocus_LeadsToTheFocusPage()
    {
        // The name the Swift hand-over intent passes (native/shared/Sources/OpenInAppIntents/OpenInAppIntents.swift).
        var request = AppNavigationRequest.FromDestination(AppNavigationRequest.Focus);

        Assert.NotNull(request);
        Assert.Equal("focus", request.Destination);
        Assert.Equal("/focus", request.Route);
    }

    [Theory]
    [InlineData("focus", "/focus")]
    [InlineData("newnote", "/notes?new=1")]
    [InlineData("notes", "/notes?new=1")]
    [InlineData("calendar", "/calendar")]
    [InlineData("stats", "/auswertung")]
    [InlineData("weekplan", "/weekplan")]
    [InlineData("courses", "/setup")]
    public void EveryDestination_HasItsRoute(string destination, string route) =>
        Assert.Equal(route, AppNavigationRequest.FromDestination(destination)?.Route);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Focus")]
    [InlineData("/focus")]
    [InlineData("focus?start=1")]
    [InlineData("settings")]
    public void UnknownDestinations_AreIgnored(string? destination) =>
        Assert.Null(AppNavigationRequest.FromDestination(destination));

    [Fact]
    public void NoRouteStartsTheTimer()
    {
        // Opening the focus page must not start anything (owner decision): no route carries a query that
        // could, and every destination leads to a page of the app.
        foreach (var destination in AppNavigationRequest.Destinations)
        {
            var route = AppNavigationRequest.FromDestination(destination)!.Route;
            Assert.StartsWith("/", route);
            Assert.DoesNotContain("start", route, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("studylife", "shortcut", "/focus", "/focus")]
    [InlineData("StudyLife", "SHORTCUT", "/focus", "/focus")]
    [InlineData("studylife", "shortcut", "/newnote", "/notes?new=1")]
    [InlineData("studylife", "shortcut", "/notes", "/notes?new=1")]
    [InlineData("studylife", "shortcut", "/calendar", "/calendar")]
    [InlineData("studylife", "shortcut", "/stats", "/auswertung")]
    [InlineData("studylife", "shortcut", "/weekplan", "/weekplan")]
    public void ShortcutLinks_LeadToTheirPage(string scheme, string host, string path, string route) =>
        Assert.Equal(route, AppNavigationRequest.FromShortcutUri(scheme, host, path)?.Route);

    [Theory]
    [InlineData("studylife", "auth", "/focus")]
    [InlineData("https", "shortcut", "/focus")]
    [InlineData("studylife", "shortcut", "focus")]
    [InlineData("studylife", "shortcut", "/")]
    [InlineData("studylife", "shortcut", "/focus/")]
    [InlineData("studylife", "shortcut", null)]
    [InlineData(null, null, null)]
    public void OtherLinks_AreLeftToTheNextHandler(string? scheme, string? host, string? path) =>
        // studylife://auth is the sign-in redirect: it must fall through to WebAuthenticator.
        Assert.Null(AppNavigationRequest.FromShortcutUri(scheme, host, path));

    [Theory]
    [InlineData("app.studylife.mobile.focus", "/focus")]
    [InlineData("app.studylife.mobile.newnote", "/notes?new=1")]
    [InlineData("app.studylife.mobile.calendar", "/calendar")]
    [InlineData("app.studylife.mobile.stats", "/auswertung")]
    [InlineData("app.studylife.mobile.weekplan", "/weekplan")]
    public void QuickActions_LeadToTheirPage(string type, string route) =>
        Assert.Equal(route, AppNavigationRequest.FromQuickAction(type)?.Route);

    [Theory]
    [InlineData(null)]
    [InlineData("focus")]
    [InlineData("app.studylife.mobile.")]
    [InlineData("app.studylife.mobile.settings")]
    [InlineData("com.example.focus")]
    public void UnknownQuickActions_AreIgnored(string? type) =>
        Assert.Null(AppNavigationRequest.FromQuickAction(type));

    [Fact]
    public void TheQuickActionsOfTheInfoPlist_AreAllKnown()
    {
        var plist = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App", "Platforms", "iOS", "Info.plist"));
        var types = System.Text.RegularExpressions.Regex.Matches(
                plist, @"<key>UIApplicationShortcutItemType</key>\s*<string>([^<]+)</string>")
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(types);
        Assert.All(types, type => Assert.NotNull(AppNavigationRequest.FromQuickAction(type)));
    }

    [Fact]
    public void TheAndroidShortcutsAndTheWidgetLinks_AreAllKnown()
    {
        var root = RepoRoot();
        var sources = new[]
        {
            Path.Combine(root, "src", "StudyLife.App", "Platforms", "Android", "Resources", "xml", "shortcuts.xml"),
            Path.Combine(root, "native", "ios-liveactivity", "Widget", "StudyTodayWidget.swift"),
        };
        foreach (var source in sources)
        {
            var links = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(source), @"studylife://shortcut/(\w+)")
                .Select(m => m.Groups[1].Value)
                .ToList();
            Assert.NotEmpty(links);
            Assert.All(links, destination => Assert.NotNull(AppNavigationRequest.FromShortcutUri("studylife", "shortcut", "/" + destination)));
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}

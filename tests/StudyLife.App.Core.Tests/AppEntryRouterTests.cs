using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class AppEntryRouterTests
{
    [Theory]
    [InlineData("/private/var/mobile/Containers/Data/Application/X/Documents/Inbox/plan.ics")]
    [InlineData("/tmp/Semester.ICS")]
    public void AnOpenedCalendarFile_IsImported(string path) =>
        Assert.Equal(new AppEntryAction.ImportIcsFile(path), AppEntryRouter.FromUrl(isFileUrl: true, "file", null, path));

    [Fact]
    public void TheImportShowsTheCalendarPage() =>
        Assert.Equal("/calendar", AppEntryRouter.IcsImportRoute);

    [Theory]
    [InlineData("/tmp/notes.txt")]
    [InlineData("/tmp/ics")]
    [InlineData("/tmp/plan.ics.zip")]
    [InlineData(null)]
    public void OtherFiles_AreNotTheApps(string? path) =>
        Assert.Null(AppEntryRouter.FromUrl(isFileUrl: true, "file", null, path));

    [Fact]
    public void ARemoteCalendarLink_IsNotReadAsAFile() =>
        // Only a local copy iOS handed over is read; a web address ending in .ics is not a file.
        Assert.Null(AppEntryRouter.FromUrl(isFileUrl: false, "https", "example.org", "/plan.ics"));

    [Theory]
    [InlineData("studylife", "shortcut", "/focus", "/focus")]
    [InlineData("StudyLife", "SHORTCUT", "/calendar", "/calendar")]
    [InlineData("studylife", "shortcut", "/newnote", "/notes?new=1")]
    [InlineData("studylife", "shortcut", "/stats", "/auswertung")]
    [InlineData("studylife", "shortcut", "/courses", "/setup")]
    public void WidgetLinks_ShowTheirPage(string scheme, string host, string path, string route) =>
        Assert.Equal(new AppEntryAction.Navigate(route), AppEntryRouter.FromUrl(isFileUrl: false, scheme, host, path));

    [Theory]
    [InlineData("studylife", "auth", "/")]
    [InlineData("studylife", "auth", null)]
    [InlineData("studylife", "shortcut", "/settings")]
    [InlineData("https", "shortcut", "/focus")]
    [InlineData(null, null, null)]
    public void OtherUrls_GoOnToMaui(string? scheme, string? host, string? path) =>
        // studylife://auth is the sign-in return: it must reach MAUI's WebAuthenticator.
        Assert.Null(AppEntryRouter.FromUrl(isFileUrl: false, scheme, host, path));

    [Fact]
    public void ASpotlightCourse_OpensTheCourseList() =>
        Assert.Equal(new AppEntryAction.Navigate("/setup"), AppEntryRouter.FromSpotlightItem(SpotlightItemId.ForCourse(42)));

    [Theory]
    [InlineData("note-7", "/notes?note=7")]
    [InlineData("note-123456789", "/notes?note=123456789")]
    public void ASpotlightNote_OpensThatNote(string identifier, string route) =>
        Assert.Equal(new AppEntryAction.Navigate(route), AppEntryRouter.FromSpotlightItem(identifier));

    [Fact]
    public void ASpotlightNote_OpensTheNoteItWasIndexedAs() =>
        Assert.Equal(new AppEntryAction.Navigate("/notes?note=42"), AppEntryRouter.FromSpotlightItem(SpotlightItemId.ForNote(42)));

    [Theory]
    [InlineData("note-")]
    [InlineData("note-0")]
    [InlineData("note--3")]
    [InlineData("note-7&new=1")]
    [InlineData("note-7#top")]
    [InlineData("note-abc")]
    [InlineData("note-1234567890")]
    [InlineData("note-٣")]
    [InlineData("NOTE-7")]
    [InlineData("something-else")]
    [InlineData("")]
    public void AnyOtherSpotlightItem_OpensTheNotesList(string identifier) =>
        // Only a plain positive number goes into the route; anything else falls back to the list.
        Assert.Equal(new AppEntryAction.Navigate("/notes"), AppEntryRouter.FromSpotlightItem(identifier));

    [Fact]
    public void ASpotlightActivityWithoutIdentifier_IsNotTheApps() =>
        Assert.Null(AppEntryRouter.FromSpotlightItem(null));

    [Fact]
    public void SpotlightIdentifiers_CarryTheirPrefix()
    {
        Assert.Equal("note-7", SpotlightItemId.ForNote(7));
        Assert.Equal("course-42", SpotlightItemId.ForCourse(42));
    }

    [Theory]
    [InlineData("app.studylife.mobile.focus", "/focus")]
    [InlineData("app.studylife.mobile.newnote", "/notes?new=1")]
    [InlineData("app.studylife.mobile.calendar", "/calendar")]
    [InlineData("app.studylife.mobile.stats", "/auswertung")]
    public void QuickActions_ShowTheirPage(string type, string route) =>
        Assert.Equal(new AppEntryAction.Navigate(route), AppEntryRouter.FromQuickAction(type));

    [Theory]
    [InlineData(null)]
    [InlineData("app.studylife.mobile.settings")]
    [InlineData("com.example.focus")]
    public void UnknownQuickActions_AreNotTheApps(string? type) =>
        Assert.Null(AppEntryRouter.FromQuickAction(type));

    [Theory]
    [InlineData("focus", "/focus")]
    [InlineData("calendar", "/calendar")]
    [InlineData("courses", "/setup")]
    [InlineData("stats", "/auswertung")]
    public void ATappedNotification_OpensThePageItsDestinationNames(string destination, string route) =>
        Assert.Equal(new AppEntryAction.Navigate(route), AppEntryRouter.FromNotificationTap(destination));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("settings")]
    [InlineData("Focus")]
    [InlineData("CALENDAR")]
    [InlineData(" focus")]
    [InlineData("focus ")]
    [InlineData("/focus")]
    [InlineData("studylife://shortcut/focus")]
    [InlineData("https://example.com/focus")]
    [InlineData("app.studylife.mobile.focus")]
    public void ATappedNotificationWithoutAKnownDestination_OpensNoPage(string? destination) =>
        Assert.Null(AppEntryRouter.FromNotificationTap(destination));

    [Fact]
    public void ATappedNotification_OnlyOpensAPageAndNeverStartsAnything()
    {
        // The route of every destination is a plain page (a query string at most selects what to show).
        foreach (var destination in AppNavigationRequest.Destinations)
        {
            var action = Assert.IsType<AppEntryAction.Navigate>(AppEntryRouter.FromNotificationTap(destination));
            Assert.StartsWith("/", action.Route);
            Assert.DoesNotContain("start", action.Route, StringComparison.OrdinalIgnoreCase);
        }
    }
}

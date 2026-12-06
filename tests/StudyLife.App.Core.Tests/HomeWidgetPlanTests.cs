using System.Globalization;
using System.Text;

namespace StudyLife.App.Core.Tests;

/// <summary>Which content the Android home screen widgets show per size, as the iOS widgets (StudyTodayWidget.swift)
/// decide it, and the reader of the course data.</summary>
public class HomeWidgetPlanTests
{
    // The boxes (dp) a launcher gives a card: a phone's 2 x 2 and 4 x 2, a tablet's (SM-X916B, One UI) 2 x 2, 4 x 2
    // and 4 x 4, a narrow 2 x 4 and a box below the smallest grid point.
    [Theory]
    [InlineData(110, 110, TodayWidgetSize.Small, 1.0)]
    [InlineData(160, 170, TodayWidgetSize.Small, 1.25)]
    [InlineData(340, 170, TodayWidgetSize.Medium, 1.0)]
    [InlineData(380, 290, TodayWidgetSize.Small, 2.25)]
    [InlineData(780, 290, TodayWidgetSize.Medium, 2.0)]
    [InlineData(780, 600, TodayWidgetSize.Small, 3.0)]
    [InlineData(160, 400, TodayWidgetSize.Small, 1.25)]
    [InlineData(80, 60, TodayWidgetSize.Small, 1.0)]
    public void TheTodayWidget_TakesItsFamilyFromTheShapeAndGrowsWithTheBox(double w, double h, TodayWidgetSize size, double scale) =>
        Assert.Equal(new TodayWidgetLayout(size, scale), TodayWidgetPlan.LayoutFor(new WidgetBox(w, h), fontScale: 1));

    [Fact]
    public void ATwoByTwoCardOnATabletsLargeCells_StaysTheSmallCard()
    {
        // The card the owner added on the tablet: square, so the small layout, not the medium one the old
        // width-only rule (200 dp) picked for it.
        Assert.Equal(TodayWidgetSize.Small, TodayWidgetPlan.LayoutFor(new WidgetBox(380, 290), 1).Size);
        Assert.Equal(TodayWidgetSize.Medium, TodayWidgetPlan.LayoutFor(new WidgetBox(380, 200), 1).Size);
    }

    [Fact]
    public void ALargeSystemFont_KeepsItsSizeButDoesNotPushAGrownCardOutOfItsBox()
    {
        var box = new WidgetBox(380, 290);
        Assert.Equal(2.25, TodayWidgetPlan.LayoutFor(box, 1).Scale);
        Assert.Equal(1.5, TodayWidgetPlan.LayoutFor(box, 1.5).Scale);
        // Never smaller than the base layout: the sp sizes carry the font scale on their own.
        Assert.Equal(1.0, TodayWidgetPlan.LayoutFor(new WidgetBox(110, 110), 2).Scale);
    }

    [Theory]
    [InlineData(1.0, false)]
    [InlineData(1.3, false)]
    [InlineData(1.5, true)]
    [InlineData(2.0, true)]
    public void ALargeSystemFont_IsFromAScaleOfOneAndAHalf(double scale, bool large) =>
        Assert.Equal(large, TodayWidgetPlan.IsLargeText(scale));

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TheSmallCard_ShowsTheStreakOnly(bool running, bool next) =>
        Assert.Equal([TodayRow.Streak], TodayWidgetPlan.Rows(TodayWidgetSize.Small, running, next, largeText: false));

    [Fact]
    public void TheMediumCard_ShowsWeekAndStreakAndTheNextSession()
    {
        Assert.Equal([TodayRow.Week, TodayRow.Streak, TodayRow.NextSession],
            TodayWidgetPlan.Rows(TodayWidgetSize.Medium, sessionRunning: false, hasNext: true, largeText: false));
        Assert.Equal([TodayRow.Week, TodayRow.Streak],
            TodayWidgetPlan.Rows(TodayWidgetSize.Medium, sessionRunning: false, hasNext: false, largeText: false));
    }

    [Fact]
    public void TheMediumCard_ShowsARunningSessionInsteadOfTheNextOne()
    {
        Assert.Equal([TodayRow.Week, TodayRow.Streak, TodayRow.CurrentSession],
            TodayWidgetPlan.Rows(TodayWidgetSize.Medium, sessionRunning: true, hasNext: true, largeText: false));
    }

    [Fact]
    public void WithALargeFont_TheSmallCardHasNoRowAndTheMediumCardKeepsTheWeek()
    {
        Assert.Empty(TodayWidgetPlan.Rows(TodayWidgetSize.Small, true, true, largeText: true));
        Assert.Equal([TodayRow.Week], TodayWidgetPlan.Rows(TodayWidgetSize.Medium, true, true, largeText: true));
    }

    [Fact]
    public void TheNextSession_IsWrittenAsAClockOnlyWhenItIsToday()
    {
        var now = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        Assert.True(TodayWidgetPlan.NextIsToday(now.AddHours(1), now));
        Assert.False(TodayWidgetPlan.NextIsToday(now.AddDays(1), now));
    }

    [Theory]
    [InlineData(250, 110, CourseWidgetSize.Medium, 1.0)]
    [InlineData(340, 170, CourseWidgetSize.Medium, 1.0)]
    [InlineData(340, 360, CourseWidgetSize.Large, 1.0)]
    [InlineData(780, 290, CourseWidgetSize.Large, 1.0)]
    [InlineData(780, 600, CourseWidgetSize.Large, 1.5)]
    [InlineData(600, 200, CourseWidgetSize.Medium, 1.25)]
    public void TheCourseWidget_TakesItsFamilyFromTheHeightAndGrowsWithTheBox(double w, double h, CourseWidgetSize size, double scale) =>
        Assert.Equal(new CourseWidgetLayout(size, scale), CourseWidgetPlan.LayoutFor(new WidgetBox(w, h), fontScale: 1));

    [Theory]
    [InlineData(CourseWidgetSize.Medium, false, 2)]
    [InlineData(CourseWidgetSize.Large, false, 4)]
    [InlineData(CourseWidgetSize.Medium, true, 1)]
    [InlineData(CourseWidgetSize.Large, true, 1)]
    public void TheCourseWidget_ShowsTwoOrFourCoursesAndOneWithALargeFont(CourseWidgetSize size, bool largeText, int expected) =>
        Assert.Equal(expected, CourseWidgetPlan.MaxCourses(size, largeText));

    [Theory]
    [InlineData(12.5, 12.5, 1.0)]
    [InlineData(6.25, 12.5, 0.5)]
    [InlineData(0.1, 12.5, 0.06)]
    [InlineData(0, 0, 0.06)]
    public void ACoursesBar_IsRelativeToTheMostStudiedCourseWithAStub(double hours, double max, double expected) =>
        Assert.Equal(expected, CourseWidgetPlan.BarFraction(hours, max), 3);

    [Theory]
    [InlineData(42, 180, 23)]
    [InlineData(0, 180, 0)]
    [InlineData(200, 180, 100)]
    [InlineData(10, 0, 0)]
    public void TheEctsBar_IsAWholePercentBetweenZeroAndAHundred(double earned, double total, int expected) =>
        Assert.Equal(expected, CourseWidgetPlan.Percent(earned, total));

    [Theory]
    [InlineData(42.0, "42")]
    [InlineData(42.5, "42.5")]
    [InlineData(0, "0")]
    public void Ects_AreWrittenWithoutADecimalWhenWhole(double value, string expected) =>
        Assert.Equal(expected, CourseWidgetPlan.EctsLabel(value));

    [Fact]
    public void Hours_UseTheLanguagesDecimalSeparator() =>
        Assert.Equal("12,5", CourseWidgetPlan.HoursLabel(12.5, new CultureInfo("de")));

    [Theory]
    [InlineData("#cc785c", unchecked((int)0xFFCC785C))]
    [InlineData("cc785c", unchecked((int)0xFFCC785C))]
    [InlineData(" #000000 ", unchecked((int)0xFF000000))]
    public void ACourseColour_BecomesAnOpaqueArgb(string hex, int expected) =>
        Assert.Equal(expected, CourseWidgetPlan.ArgbOf(hex));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#fff")]
    [InlineData("#gggggg")]
    [InlineData("red")]
    public void AnythingElseAsAColour_IsIgnored(string? hex) => Assert.Null(CourseWidgetPlan.ArgbOf(hex));

    private static byte[] Json(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void TheCourseData_IsReadFromTheSharedSnapshotFixture()
    {
        var fixture = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "widget-snapshot.json"));
        var progress = CourseWidgetPlan.Read(fixture);
        Assert.NotNull(progress);
        Assert.Equal(90, progress.EctsEarned);
        Assert.Equal(180, progress.EctsTotal);
        Assert.Equal("de", progress.Language);
        var course = Assert.Single(progress.Courses);
        Assert.Equal(new CourseHours("Analysis", "#cc785c", 12.5), course);
    }

    [Fact]
    public void WithoutAnEctsTotal_ThereIsNothingToShow()
    {
        Assert.Null(CourseWidgetPlan.Read(Json("""{ "ectsEarned": 3 }""")));
        Assert.Null(CourseWidgetPlan.Read(Json("""{ "ectsTotal": 0, "ectsEarned": 0 }""")));
        Assert.Null(CourseWidgetPlan.Read(Json("[]")));
        Assert.Null(CourseWidgetPlan.Read(Json("not json")));
    }

    [Fact]
    public void TheReader_SkipsDamagedCoursesAndKeepsTheRest()
    {
        var progress = CourseWidgetPlan.Read(Json("""
            { "ectsTotal": 60, "courses": [ 5, { "name": "" }, { "name": "Algebra", "hours": 2 }, { "color": "#fff" } ] }
            """));
        Assert.NotNull(progress);
        Assert.Equal(0, progress.EctsEarned);
        var course = Assert.Single(progress.Courses);
        Assert.Equal("Algebra", course.Name);
        Assert.Null(course.Color);
        Assert.Null(progress.Language);
    }
}

namespace StudyLife.App.Core.Tests;

/// <summary>The Android widget picker entries (one per iOS home screen family) and how a card fills the box the
/// launcher gives it.</summary>
public class HomeWidgetLayoutTests
{
    [Fact]
    public void ThePicker_OffersEveryHomeScreenFamilyOfTheIosWidgets()
    {
        Assert.Equal(
            [
                (HomeWidgetKind.StudyToday, HomeWidgetFamily.Small, "StudyLifeToday", 2, 2),
                (HomeWidgetKind.StudyToday, HomeWidgetFamily.Medium, "StudyLifeToday", 4, 2),
                (HomeWidgetKind.CourseProgress, HomeWidgetFamily.Medium, "StudyLifeCourses", 4, 2),
                (HomeWidgetKind.CourseProgress, HomeWidgetFamily.Large, "StudyLifeCourses", 4, 4),
            ],
            HomeWidgetCatalog.All.Select(e => (e.Kind, e.Family, e.IosKind, e.CellWidth, e.CellHeight)));
    }

    [Theory]
    [InlineData(1, 40)]
    [InlineData(2, 110)]
    [InlineData(4, 250)]
    public void TheMinimumSize_IsTheLauncherGridsSeventyTimesNMinusThirty(int cells, int dp) =>
        Assert.Equal(dp, HomeWidgetEntry.MinDp(cells));

    [Fact]
    public void ACard_ShrinksDownToItsSmallestIosFamily()
    {
        Assert.Equal((110, 110), HomeWidgetCatalog.MinResize(HomeWidgetKind.StudyToday));
        Assert.Equal((250, 110), HomeWidgetCatalog.MinResize(HomeWidgetKind.CourseProgress));
    }

    [Fact]
    public void TheGrid_FitsIntoOneRemoteViewsSizeMap()
    {
        // RemoteViews(Map<SizeF, RemoteViews>) takes at most 16 layouts.
        Assert.InRange(ResponsiveWidget.Grid.Count, 1, 16);
        Assert.Equal(ResponsiveWidget.Grid.Count, ResponsiveWidget.Grid.Distinct().Count());
        // Every picker entry's default size is a grid point, so a fresh card gets exactly its base layout.
        foreach (var entry in HomeWidgetCatalog.All)
        {
            Assert.Contains(entry.MinWidthDp, ResponsiveWidget.GridWidthsDp);
            Assert.Contains(entry.MinHeightDp, ResponsiveWidget.GridHeightsDp);
        }
    }

    /// <summary>What Android 12+'s AppWidgetHostView does with a size map (RemoteViews.findBestFitLayout): the
    /// layout closest to the widget's size among those that fit into it, else the smallest one.</summary>
    private static WidgetBox LauncherChoice(WidgetBox actual)
    {
        var fitting = ResponsiveWidget.Grid.Where(b => b.WidthDp <= actual.WidthDp + 0.5 && b.HeightDp <= actual.HeightDp + 0.5).ToList();
        if (fitting.Count == 0) return ResponsiveWidget.Grid.MinBy(b => b.WidthDp * b.HeightDp);
        return fitting.MinBy(b => Math.Pow(actual.WidthDp - b.WidthDp, 2) + Math.Pow(actual.HeightDp - b.HeightDp, 2));
    }

    [Fact]
    public void TheLaunchersChoice_AndTheFlooredBox_AreTheSameForEverySize()
    {
        // So a card looks the same before Android 12 (the provider floors the reported size) and after (the
        // launcher picks from the size map).
        for (var w = 40; w <= 900; w += 7)
        {
            for (var h = 40; h <= 900; h += 7)
            {
                var box = new WidgetBox(w, h);
                Assert.Equal(LauncherChoice(box), ResponsiveWidget.Floor(box));
            }
        }
    }

    [Theory]
    [InlineData(110, 110, 1.0)]
    [InlineData(150, 150, 1.25)]
    [InlineData(250, 250, 2.25)]
    [InlineData(500, 400, 3.0)]
    public void TheScale_IsTheSmallerRatioInQuarterStepsUpToTheMaximum(double w, double h, double expected) =>
        Assert.Equal(expected, ResponsiveWidget.Scale(new WidgetBox(w, h), new WidgetBox(110, 110), max: 3, fontScale: 1));

    [Fact]
    public void TheScale_GivesWayToALargeSystemFont_ButNeverBelowTheBase()
    {
        var box = new WidgetBox(250, 250);
        var baseBox = new WidgetBox(110, 110);
        Assert.Equal(1.5, ResponsiveWidget.Scale(box, baseBox, 3, fontScale: 1.5));
        Assert.Equal(2.25, ResponsiveWidget.Scale(box, baseBox, 3, fontScale: 0.85));
        Assert.Equal(1.0, ResponsiveWidget.Scale(baseBox, baseBox, 3, fontScale: 2));
    }
}

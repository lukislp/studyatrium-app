using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class AndroidTextScaleTests
{
    [Fact]
    public void TheCap_IsTheSameTwoHundredPercentAsOnIos() =>
        Assert.Equal(DynamicTypeScale.Maximum, AndroidTextScale.Maximum);

    [Fact]
    public void TheWebViewsOwnTextZoom_IsPinnedAtNormal() =>
        Assert.Equal(100, AndroidTextScale.WebViewTextZoomPercent);

    [Theory]
    [InlineData(16.0, 16.0, 1.0)]
    [InlineData(20.8, 16.0, 1.3)]
    [InlineData(24.0, 16.0, 1.5)]
    [InlineData(32.0, 16.0, 2.0)]
    [InlineData(13.6, 16.0, 0.85)]
    // density 2.625: 16 dp = 42 px; body text at the largest system size (non-linear on Android 14+: 1.8)
    [InlineData(75.6, 42.0, 1.8)]
    public void TheScaledBodySize_BecomesTheFactor(double scaled, double unscaled, double expected) =>
        Assert.Equal(expected, AndroidTextScale.FromSizes(scaled, unscaled), 3);

    [Theory]
    [InlineData(1.0, 0.75)]
    [InlineData(48.0, 16.0)]
    public void ExtremeSizes_AreKeptInTheClientsRange(double scaled, double unscaled) =>
        Assert.InRange(AndroidTextScale.FromSizes(scaled, unscaled), AndroidTextScale.Minimum, AndroidTextScale.Maximum);

    [Fact]
    public void ALargerThanSupportedSize_IsHeldAtTheCap() =>
        Assert.Equal(AndroidTextScale.Maximum, AndroidTextScale.FromSizes(64, 16));

    [Fact]
    public void ATinySize_IsHeldAtTheFloor() =>
        Assert.Equal(AndroidTextScale.Minimum, AndroidTextScale.FromSizes(4, 16));

    [Theory]
    [InlineData(0.0, 16.0)]
    [InlineData(16.0, 0.0)]
    [InlineData(-1.0, 16.0)]
    [InlineData(16.0, -1.0)]
    [InlineData(double.NaN, 16.0)]
    [InlineData(16.0, double.NaN)]
    [InlineData(double.PositiveInfinity, 16.0)]
    [InlineData(16.0, double.PositiveInfinity)]
    public void UnusableSizes_LeaveTheTextAtNormalSize(double scaled, double unscaled) =>
        Assert.Equal(AndroidTextScale.Normal, AndroidTextScale.FromSizes(scaled, unscaled));

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.3, 1.3)]
    [InlineData(2.0, 2.0)]
    [InlineData(3.5, 2.0)]
    [InlineData(0.5, 0.75)]
    [InlineData(0.0, 1.0)]
    [InlineData(double.NaN, 1.0)]
    public void TheFontScaleFallback_IsClampedLikeTheMeasuredSize(double fontScale, double expected) =>
        Assert.Equal(expected, AndroidTextScale.FromFontScale(fontScale), 3);

    [Fact]
    public void TheFactor_IsReportedToThePageThroughTheClientsFunction() =>
        Assert.Equal("typeof setSystemTextScale === 'function' && setSystemTextScale(1.5);",
            DynamicTypeScale.ScriptFor(AndroidTextScale.FromFontScale(1.5)));
}

public class WidgetDescriptionTests
{
    [Theory]
    [InlineData("\u2726 Today", "Today")]
    [InlineData("\u2726 Break \u2615", "Break")]
    [InlineData("\u25b6 Algebra II", "Algebra II")]
    [InlineData("\U0001F525 5 days \u00b7 This week: 3:20 h", "5 days, This week: 3:20 h")]
    [InlineData("\U0001F525 5 days \u00b7 This week: 40 min \u00b7 \u2192 14:30 Maths", "5 days, This week: 40 min, 14:30 Maths")]
    [InlineData("Fokus l\u00e4uft", "Fokus l\u00e4uft")]
    [InlineData("\u0421\u0435\u0433\u043e\u0434\u043d\u044f", "\u0421\u0435\u0433\u043e\u0434\u043d\u044f")]
    [InlineData("\u2764\ufe0f Love", "Love")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void TheGlyphsAreDropped_TheWordsStay(string? text, string expected) =>
        Assert.Equal(expected, WidgetDescription.WithoutGlyphs(text));

    [Fact]
    public void TheDescription_JoinsTheNonEmptyPartsIntoOneSentence() =>
        Assert.Equal("Today. 45 min. studied. 5 days, This week: 3:20 h",
            WidgetDescription.Compose("\u2726 Today", "45 min", "studied", "\U0001F525 5 days \u00b7 This week: 3:20 h"));

    [Fact]
    public void TheDescription_SkipsEmptyPartsAndDoesNotDoubleTheFullStop() =>
        Assert.Equal("Today. Open the app.", WidgetDescription.Compose("\u2726 Today", null, "", "Open the app."));

    [Fact]
    public void TheDescription_OfNothing_IsEmpty() => Assert.Equal("", WidgetDescription.Compose());
}
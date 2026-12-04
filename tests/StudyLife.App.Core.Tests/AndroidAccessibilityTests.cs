using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class WebViewTextZoomTests
{
    [Fact]
    public void TheCap_IsTheClientsTwoHundredPercent() =>
        Assert.Equal((int)(DynamicTypeScale.Maximum * 100), WebViewTextZoom.Maximum);

    [Theory]
    [InlineData(1.0f, 100)]
    [InlineData(0.85f, 85)]
    [InlineData(1.15f, 115)]
    [InlineData(1.3f, 130)]
    [InlineData(1.5f, 150)]
    [InlineData(2.0f, 200)]
    public void TheSystemFontScale_BecomesAWholePercentage(float fontScale, int expected) =>
        Assert.Equal(expected, WebViewTextZoom.FromFontScale(fontScale));

    [Theory]
    [InlineData(0.1f, WebViewTextZoom.Minimum)]
    [InlineData(2.5f, WebViewTextZoom.Maximum)]
    [InlineData(3.5f, WebViewTextZoom.Maximum)]
    [InlineData(10.0f, WebViewTextZoom.Maximum)]
    public void ExtremeFontScales_AreKeptInTheUsableRange(float fontScale, int expected) =>
        Assert.Equal(expected, WebViewTextZoom.FromFontScale(fontScale));

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void AnUnusableFontScale_LeavesTheTextAtNormalSize(float fontScale) =>
        Assert.Equal(WebViewTextZoom.Normal, WebViewTextZoom.FromFontScale(fontScale));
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
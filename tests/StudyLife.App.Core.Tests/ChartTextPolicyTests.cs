using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class ChartTextPolicyTests
{
    [Theory]
    [InlineData("android", true)]
    [InlineData("ios", false)]
    [InlineData("maccatalyst", false)]
    [InlineData("windows", false)]
    [InlineData("web", false)]
    [InlineData("", false)]
    public void Only_android_puts_the_chart_summary_into_the_table_caption(string platform, bool expected) =>
        Assert.Equal(expected, ChartTextPolicy.SummaryInTableCaption(platform));
}

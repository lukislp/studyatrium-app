using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class ChartTextPolicyTests
{
    [Theory]
    [InlineData("android", true)]
    [InlineData("windows", true)]
    [InlineData("web", true)]
    [InlineData("ios", false)]
    [InlineData("maccatalyst", false)]
    public void Every_platform_except_apple_puts_the_chart_summary_into_the_table_caption(string platform, bool expected) =>
        Assert.Equal(expected, ChartTextPolicy.SummaryInTableCaption(platform));
}

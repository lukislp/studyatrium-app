using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class TextSizePolicyTests
{
    [Theory]
    [InlineData("ios", true)]
    [InlineData("android", true)]
    [InlineData("maccatalyst", false)]
    [InlineData("windows", false)]
    [InlineData("web", false)]
    [InlineData("", false)]
    public void Only_the_ios_and_android_apps_follow_the_system_alone(string platform, bool expected) =>
        Assert.Equal(expected, TextSizePolicy.FromSystem(platform));

    [Fact]
    public void The_clients_name_for_no_choice_is_system() => Assert.Equal("system", TextSizePolicy.SystemKey);
}

public class ViewportPolicyTests
{
    [Fact]
    public void The_viewport_forbids_zoom_and_keeps_the_notch_area()
    {
        Assert.Contains("maximum-scale=1.0", ViewportPolicy.Content);
        Assert.Contains("user-scalable=no", ViewportPolicy.Content);
        Assert.Contains("viewport-fit=cover", ViewportPolicy.Content);
        Assert.Contains("width=device-width", ViewportPolicy.Content);
    }

    [Fact]
    public void The_fixed_zoom_scale_is_one() => Assert.Equal(1.0, ViewportPolicy.FixedZoomScale);
}

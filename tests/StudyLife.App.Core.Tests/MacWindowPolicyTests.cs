using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class MacWindowPolicyTests
{
    [Fact]
    public void The_minimum_width_keeps_the_desktop_layout_of_the_shared_client() =>
        Assert.True(MacWindowPolicy.MinimumWidth > MacWindowPolicy.PhoneLayoutBreakpointWidth);

    [Fact]
    public void The_minimum_size_is_800_by_600()
    {
        Assert.Equal(800, MacWindowPolicy.MinimumWidth);
        Assert.Equal(600, MacWindowPolicy.MinimumHeight);
    }
}

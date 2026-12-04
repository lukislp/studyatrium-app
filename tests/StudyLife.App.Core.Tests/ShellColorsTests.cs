using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class ShellColorsTests
{
    [Fact]
    public void The_two_backgrounds_are_the_clients_page_backgrounds()
    {
        Assert.Equal("#0e0e0f", ShellColors.Dark.Hex);
        Assert.Equal("#f4f2ee", ShellColors.Light.Hex);
    }

    [Fact]
    public void The_appearance_picks_the_background()
    {
        Assert.Equal(ShellColors.Dark, ShellColors.For(dark: true));
        Assert.Equal(ShellColors.Light, ShellColors.For(dark: false));
    }

    [Fact]
    public void The_bytes_are_those_of_the_hex_value()
    {
        Assert.Equal(new ShellRgb(0xf4, 0xf2, 0xee), ShellColors.Light);
        Assert.Equal("#010203", new ShellRgb(1, 2, 3).Hex);
    }
}
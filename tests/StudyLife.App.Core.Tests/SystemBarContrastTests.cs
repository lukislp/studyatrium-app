using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class SystemBarContrastTests
{
    [Fact]
    public void A_light_page_gets_dark_icons()
    {
        Assert.True(SystemBarContrast.DarkIconsFor("light"));
    }

    [Fact]
    public void A_dark_page_gets_light_icons()
    {
        Assert.False(SystemBarContrast.DarkIconsFor("dark"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("system")]
    [InlineData("Dark")]
    [InlineData("#0e0e0f")]
    public void Anything_else_leaves_the_bars_alone(string? report)
    {
        Assert.Null(SystemBarContrast.DarkIconsFor(report));
    }

    [Theory]
    [InlineData("light", "#f4f2ee")]
    [InlineData("dark", "#0e0e0f")]
    [InlineData("system", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_android_page_behind_the_webview_follows_the_reported_appearance(string? report, string? background)
    {
        Assert.Equal(background, SystemBarContrast.PageBackgroundFor(report));
    }

    [Theory]
    [InlineData("dark", true)]
    [InlineData("light", false)]
    [InlineData("system", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("Dark", null)]
    public void The_ios_window_is_forced_only_by_an_explicit_choice(string? chosen, bool? forcedDark)
    {
        Assert.Equal(forcedDark, SystemBarContrast.ForcedDarkWindowFor(chosen));
    }

    [Fact]
    public void The_page_script_reports_the_words_the_decision_reads()
    {
        var script = File.ReadAllText(Path.Combine(FindAppRoot(), "wwwroot", "js", "system-bars.js"));
        Assert.Contains("'NativeSetSystemBars'", script);
        Assert.Contains("'dark'", script);
        Assert.Contains("'light'", script);
        Assert.Contains("'system'", script);
        Assert.Contains("data-theme", script);
        Assert.Contains("prefers-color-scheme", script);

        var index = File.ReadAllText(Path.Combine(FindAppRoot(), "wwwroot", "index.html"));
        Assert.Contains("<script src=\"js/system-bars.js\"></script>", index);
    }

    private static string FindAppRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StudyLife.App.slnx"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("repo root"), "src", "StudyLife.App");
    }
}

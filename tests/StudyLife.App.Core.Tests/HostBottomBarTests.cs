using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The server bar on the sign-in screen covered the page's legal footer (privacy policy, imprint,
/// accessibility statement): it was a fixed element in AppRoot that took no space. A bar the shell draws over
/// the shared client is now always a HostBottomBar, which publishes the height it covers as
/// --host-inset-bottom (js/host-inset.js) for as long as it is on screen; the client's public pages end above
/// it (studylife docs/ARCHITECTURE.md, "Contract for a host"; the layout itself is tested there with a real
/// browser, tests/a11y/host-inset.spec.mjs). These tests hold the shell's half of that contract together.
/// </summary>
public class HostBottomBarTests
{
    private static readonly string App = Path.Combine(RepoRoot(), "src", "StudyLife.App");

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([App, .. parts]));

    [Fact]
    public void TheServerBar_IsAHostBottomBar()
    {
        var root = Read("Components", "AppRoot.razor");
        var bar = Regex.Match(root, @"@if \(signIn\.ShowChangeServer\)\s*\{\s*<HostBottomBar>(?<body>.*?)</HostBottomBar>", RegexOptions.Singleline);
        Assert.True(bar.Success, "the signed-out server bar is rendered inside <HostBottomBar>");
        Assert.Contains("<NativeServerSwitch", bar.Groups["body"].Value);
    }

    [Fact]
    public void NothingElseInAppRoot_IsFixedOverThePage()
    {
        // A fixed element outside HostBottomBar would cover the page without reserving its space again.
        Assert.DoesNotContain("position:fixed", Read("Components", "AppRoot.razor").Replace(" ", ""));
    }

    [Fact]
    public void TheBar_ReservesItsSpaceWhileShown_AndGivesItBackWhenGone()
    {
        var bar = Read("Components", "HostBottomBar.razor");
        Assert.Contains("position:fixed", bar.Replace(" ", ""));
        Assert.Contains("@ref=\"_bar\"", bar);
        Assert.Matches(new Regex(@"OnAfterRenderAsync\(bool firstRender\).*?InvokeVoidAsync\(""reserveHostInsetBottom"", _bar\)", RegexOptions.Singleline), bar);
        Assert.Matches(new Regex(@"DisposeAsync\(\).*?InvokeVoidAsync\(""releaseHostInsetBottom""\)", RegexOptions.Singleline), bar);
    }

    [Fact]
    public void TheScript_PublishesTheContractsProperty_AndFollowsTheBarsSize()
    {
        var script = Read("wwwroot", "js", "host-inset.js");
        Assert.Contains("'--host-inset-bottom'", script);
        Assert.Contains("window.reserveHostInsetBottom", script);
        Assert.Contains("window.releaseHostInsetBottom", script);
        Assert.Contains("removeProperty(PROPERTY)", script);
        // Wrapping at a larger Dynamic Type size changes the bar's height, turning the device the window's.
        Assert.Contains("new ResizeObserver(publish)", script);
        Assert.Contains("addEventListener('resize', publish)", script);
        // From the bar's top edge to the bottom of the window: the gap and the safe area under the bar count too.
        Assert.Contains("window.innerHeight - target.getBoundingClientRect().top", script);
    }

    [Fact]
    public void ThePage_LoadsTheScript()
    {
        Assert.Contains("<script src=\"js/host-inset.js\"></script>", Read("wwwroot", "index.html"));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}

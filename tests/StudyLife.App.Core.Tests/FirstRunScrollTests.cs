using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// At the largest Dynamic Type size (200 %) the first-run server screen could not be scrolled, so the address
/// field was out of reach. The client clips html/body (base.css) and scrolls inside its own containers; the
/// screen was rendered outside any of them. It now sits in the client's .public-shell like every public page
/// (one shared rule, progressshare.css; the layout itself is tested in the client repo with a real browser).
/// </summary>
public class FirstRunScrollTests
{
    [Fact]
    public void TheServerSetupScreen_IsInsideTheClientsScrollContainer()
    {
        var root = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App", "Components", "AppRoot.razor"));
        var branch = root[root.IndexOf("else if (_needsServerUrl)", StringComparison.Ordinal)..];
        Assert.Matches(new Regex(@"else if \(_needsServerUrl\)\s*\{\s*(@\*.*?\*@\s*)?<div class=""public-shell""[^>]*>\s*<div class=""progress-share-page"">", RegexOptions.Singleline), branch);
        Assert.Contains("id=\"server-url\"", branch);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
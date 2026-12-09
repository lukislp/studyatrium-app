using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The Mac window's title bar must not cover the page, while iPhone and iPad stay edge to edge. UIKit/MAUI are not
/// available here, so these checks read the files: the XAML keeps SafeAreaEdges="None" (all platforms), and the
/// only override sits inside a MACCATALYST block.
/// </summary>
public class MacTitleBarInsetTests
{
    [Fact]
    public void TheXaml_KeepsTheEdgeToEdgeValueForEveryPlatform()
    {
        var xaml = Read("src", "StudyLife.App", "MainPage.xaml");

        Assert.Contains("SafeAreaEdges=\"None\"", xaml);
    }

    [Fact]
    public void TheContainerSafeArea_IsSetOnMacCatalystOnly()
    {
        var code = Read("src", "StudyLife.App", "MainPage.xaml.cs");

        Assert.Matches(new Regex(@"#if MACCATALYST\s[^#]*SafeAreaEdges = new SafeAreaEdges\(SafeAreaRegions\.Container\);\s*#endif"), code);
        Assert.Single(Regex.Matches(code, @"^\s*SafeAreaEdges\s*=", RegexOptions.Multiline));
    }

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoRoot(), .. parts]));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}

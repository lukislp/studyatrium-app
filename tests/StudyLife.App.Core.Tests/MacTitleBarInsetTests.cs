using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The Mac window's title bar must not cover the page, while iPhone and iPad stay edge to edge. UIKit/MAUI are not
/// available here, so these checks read the files: the XAML keeps SafeAreaEdges="None" (all platforms), and the
/// only overrides sit inside a MACCATALYST and an ANDROID block (Android keeps the WebView out of the bottom and side
/// system bars, because Chromium reports no system-bar safe area).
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

        Assert.Matches(new Regex(@"#if MACCATALYST\s[^#]*SafeAreaEdges = new SafeAreaEdges\(SafeAreaRegions\.Container\);\s*#elif ANDROID"), code);
    }

    [Fact]
    public void TheAndroidSafeArea_KeepsTheWebViewOutOfTheBottomAndSideBars_AndLeavesTheTopAlone()
    {
        var code = Read("src", "StudyLife.App", "MainPage.xaml.cs");

        Assert.Matches(new Regex(@"#elif ANDROID\s[^#]*SafeAreaEdges = new SafeAreaEdges\(SafeAreaRegions\.Container,\s*SafeAreaRegions\.None,\s*SafeAreaRegions\.Container,\s*SafeAreaRegions\.Container\);\s*#endif"), code);
        // Exactly one override per platform block (Mac Catalyst + Android): nothing leaks to iOS.
        Assert.Equal(2, Regex.Matches(code, @"^\s*SafeAreaEdges\s*=", RegexOptions.Multiline).Count);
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

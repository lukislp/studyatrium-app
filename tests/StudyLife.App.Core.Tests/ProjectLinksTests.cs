namespace StudyLife.App.Core.Tests;

/// <summary>
/// The first-run server screen has one link for people without a server. It opens the publisher's support page in
/// the UI language (German or English), which carries the setup guide, the demo server and the contact address.
/// </summary>
public class ProjectLinksTests
{
    [Theory]
    [InlineData("de")]
    [InlineData("de-DE")]
    [InlineData("DE-at")]
    public void SupportPage_IsGerman_ForAGermanUi(string language) =>
        Assert.Equal("https://legal.lktec.org/studyatrium/support/", ProjectLinks.SupportPage(language));

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("zh-Hans")]
    [InlineData("")]
    [InlineData(null)]
    public void SupportPage_IsEnglish_ForEveryOtherLanguage(string? language) =>
        Assert.Equal("https://legal.lktec.org/en/studyatrium/support/", ProjectLinks.SupportPage(language));

    [Fact]
    public void TheFirstRunScreen_HasExactlyOneSetupLink_ToTheSupportPage()
    {
        var root = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App", "Components", "AppRoot.razor"));

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(root, @"@T\.SetupGuideLink"));
        Assert.Contains(@"<a href=""@ProjectLinks.SupportPage(_language)"" target=""_blank"" rel=""noopener noreferrer"">@T.SetupGuideLink</a>", root);
        Assert.DoesNotContain("studyatrium#deployment", root);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}

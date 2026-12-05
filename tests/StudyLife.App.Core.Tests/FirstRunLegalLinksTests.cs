using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The first-run server screen is shown before any server is chosen. The privacy policy has to be
/// reachable there (App Store guideline 5.1.1(i)) and so does the accessibility statement (BFSG/WCAG: the
/// statement is reachable from every screen, also before sign-in). The links are the client's shared
/// LegalLinkAnchors (privacy, imprint, accessibility statement, each labelled "opens in new tab"), not
/// hand-written anchors that can silently miss one of them. The component itself is tested in the studylife
/// repository; these tests hold the shell's use of it together.
/// </summary>
public class FirstRunLegalLinksTests
{
    private static readonly string Root = File.ReadAllText(Path.Combine(RepoRoot(), "src", "StudyLife.App", "Components", "AppRoot.razor"));

    [Fact]
    public void TheFirstRunScreen_ShowsTheSharedLegalLinks_OfThePublisher()
    {
        // No server is chosen yet, so the publisher's pages (privacy, imprint, accessibility statement) apply.
        Assert.Matches(
            new Regex(@"<LegalLinkAnchors\s+Links=""@LegalLinks\.Publisher\(_language\)""\s+Texts=""@About""\s*/>"),
            Root);
    }

    [Fact]
    public void TheFirstRunScreen_HasNoHandWrittenLegalAnchors()
    {
        Assert.DoesNotContain("PrivacyPolicyLink.For", Root);
        Assert.DoesNotContain("ImprintLink", Root);
        Assert.DoesNotContain("lktec.org/impressum", Root);
    }

    [Fact]
    public void TheLegalLinks_AreInlineAnchorsInAParagraph_SoTheyWrapAtLargeTextSizes()
    {
        var row = Regex.Match(Root, @"<p class=""ss-desc""[^>]*>\s*<LegalLinkAnchors[^>]*/>\s*</p>");
        Assert.True(row.Success, "the legal links sit inline in a paragraph, not in a fixed-width or nowrap container");
        Assert.DoesNotContain("nowrap", row.Value);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}

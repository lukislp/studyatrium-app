using System.Text.RegularExpressions;
using StudyLife.Client.Services;
using StudyLife.Shared;

namespace StudyLife.App.Parity.Tests;

/// <summary>
/// The app's UI language is the operating system's language setting for the app (SystemAppLanguage), and the
/// system only offers the languages the app declares: CFBundleLocalizations for iOS, iPadOS and Mac Catalyst (and
/// for every extension and the watch, which declare the same list), res/xml/locales_config.xml for Android 13+.
/// A language the shared client has but the app does not declare cannot be selected in the app at all: Chinese,
/// added to the client in studylife 4.16.0, was missing from the per-app language list in TestFlight 1.18.1
/// (device test 2026-12-04). These tests tie every declaration to the client's one list
/// (StudyLife.Shared.SupportedLanguages.Codes of the pinned release), so the next language cannot miss it again.
/// </summary>
public class LanguageParityTests
{
    private static readonly string[] AppleTargets =
    [
        "StudyLifeWidgetsShell", "StudyLifeIntentsShell", "StudyLifeShareShell", "StudyLifeWatchShell",
        "StudyLifeWatchWidgetsShell",
    ];

    public static TheoryData<string, string> Declarations()
    {
        var data = new TheoryData<string, string>
        {
            { "iOS Info.plist", string.Join(",", PlistLanguages("src/StudyLife.App/Platforms/iOS/Info.plist")) },
            { "Mac Catalyst Info.plist", string.Join(",", PlistLanguages("src/StudyLife.App/Platforms/MacCatalyst/Info.plist")) },
            { "Android locales_config.xml", string.Join(",", AndroidLanguages()) },
        };
        foreach (var target in AppleTargets)
            data.Add("project.yml " + target, string.Join(",", ProjectLanguages(target)));
        return data;
    }

    [Theory]
    [MemberData(nameof(Declarations))]
    public void Every_declaration_lists_exactly_the_client_languages(string where, string declared)
    {
        var tags = declared.Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(tags.Length, tags.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var unmatched = tags.Where(t => SupportedLanguages.Match(t) is null).ToList();
        Assert.True(unmatched.Count == 0, $"{where}: declares languages the client does not have: {string.Join(", ", unmatched)}");
        var mapped = tags.Select(t => SupportedLanguages.Match(t)!).ToList();
        Assert.Equal(mapped.Count, mapped.Distinct().Count());
        var missing = SupportedLanguages.Codes.Except(mapped).ToList();
        Assert.True(missing.Count == 0, $"{where}: does not declare the client languages {string.Join(", ", missing)}");
    }

    [Fact]
    public void Chinese_is_declared_with_the_script_apple_and_android_use()
    {
        // Apple's localization for Simplified Chinese is zh-Hans (zh-Hant is Traditional, which the client's
        // tables are not); a bare "zh" leaves it to the system which written form that is.
        Assert.Contains("zh-Hans", PlistLanguages("src/StudyLife.App/Platforms/iOS/Info.plist"));
        Assert.Contains("zh-Hans", AndroidLanguages());
        Assert.DoesNotContain(PlistLanguages("src/StudyLife.App/Platforms/iOS/Info.plist"), t => t.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What SystemAppLanguage.Get() returns on a device (the bundle's preferred localization, else the
    /// system's preferred languages) reaches the client as its language code.</summary>
    [Theory]
    [InlineData("zh-Hans", "zh")]
    [InlineData("zh-Hans-CN", "zh")]
    [InlineData("zh-CN", "zh")]
    [InlineData("de", "de")]
    public void The_system_language_hands_over_to_the_client_code(string system, string expected)
        => Assert.Equal(expected, UiLanguage.FromSystem([system]));

    [Theory]
    [InlineData("zh-Hant")]
    [InlineData("zh-Hant-TW")]
    [InlineData("zh-TW")]
    public void Traditional_chinese_does_not_hand_over_simplified(string system)
        => Assert.Equal(UiLanguage.Fallback, UiLanguage.FromSystem([system]));

    private static IReadOnlyList<string> PlistLanguages(string repoRelative)
    {
        var block = Regex.Match(Read(repoRelative), @"<key>CFBundleLocalizations</key>\s*<array>(.*?)</array>", RegexOptions.Singleline);
        Assert.True(block.Success, repoRelative + ": no CFBundleLocalizations");
        return Regex.Matches(block.Groups[1].Value, "<string>([^<]+)</string>").Select(m => m.Groups[1].Value.Trim()).ToList();
    }

    private static IReadOnlyList<string> AndroidLanguages()
        => Regex.Matches(Read("src/StudyLife.App/Platforms/Android/Resources/xml/locales_config.xml"), "<locale android:name=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value).ToList();

    private static IReadOnlyList<string> ProjectLanguages(string target)
    {
        var project = Read("native/ios-signing/project.yml").Replace("\r\n", "\n");
        var block = Regex.Match(project, "^  " + target + @":\n(.*?)(?=^  \w+:\n|\z)", RegexOptions.Singleline | RegexOptions.Multiline);
        Assert.True(block.Success, "project.yml: no target " + target);
        var list = Regex.Match(block.Groups[1].Value, @"CFBundleLocalizations: \[([^\]]*)\]");
        Assert.True(list.Success, "project.yml: " + target + " has no CFBundleLocalizations");
        return list.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Read(string repoRelative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StudyLife.App.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, repoRelative));
    }
}

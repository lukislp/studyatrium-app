using System.Text.RegularExpressions;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// The scene life cycle the iOS 27 / macOS 27 SDKs require (without it UIKit terminates the app at launch and
/// the .NET SDK refuses the build, MT7199). UIKit is not available here, so these checks read the files: both
/// Info.plists name MAUI's configuration and the app's SceneDelegate, a class of that name exists for each
/// platform, and no entry point is left on the iOS app delegate, where UIKit no longer delivers it.
/// </summary>
public class SceneLifecycleWiringTests
{
    private const string MauiConfiguration = "__MAUI_DEFAULT_SCENE_CONFIGURATION__";

    [Theory]
    [InlineData("iOS")]
    [InlineData("MacCatalyst")]
    public void TheInfoPlist_DeclaresTheSceneManifest(string platform)
    {
        var plist = Read("src", "StudyLife.App", "Platforms", platform, "Info.plist");

        Assert.Matches(new Regex(
            @"<key>UIApplicationSceneManifest</key>\s*<dict>\s*" +
            @"<key>UIApplicationSupportsMultipleScenes</key>\s*<false/>\s*" +
            @"<key>UISceneConfigurations</key>\s*<dict>\s*" +
            @"<key>UIWindowSceneSessionRoleApplication</key>\s*<array>\s*<dict>\s*" +
            $@"<key>UISceneConfigurationName</key>\s*<string>{MauiConfiguration}</string>\s*" +
            @"<key>UISceneDelegateClassName</key>\s*<string>SceneDelegate</string>"), plist);
    }

    [Theory]
    [InlineData("iOS")]
    [InlineData("MacCatalyst")]
    public void TheSceneDelegate_IsRegisteredUnderThePlistName(string platform)
    {
        var code = Read("src", "StudyLife.App", "Platforms", platform, "SceneDelegate.cs");

        Assert.Contains("[Register(\"SceneDelegate\")]", code);
        Assert.Contains("public class SceneDelegate : MauiUISceneDelegate", code);
    }

    [Fact]
    public void TheIosSceneDelegate_TakesEveryEntryPoint_ColdAndWarm()
    {
        var code = Read("src", "StudyLife.App", "Platforms", "iOS", "SceneDelegate.cs");

        // Cold start: the connection options.
        Assert.Matches(new Regex(@"base\.WillConnect\(scene, session, connectionOptions\);\s*AppEntryHandler\.Connect\(connectionOptions\);"), code);
        // While running: URLs, user activities and quick actions.
        Assert.Contains("public override bool OpenUrl(UIScene scene, NSSet<UIOpenUrlContext> urlContexts)", code);
        Assert.Contains("public override bool ContinueUserActivity(UIScene scene, NSUserActivity userActivity)", code);
        Assert.Contains("public override void PerformAction(UIWindowScene windowScene, UIApplicationShortcutItem shortcutItem, Action<bool> completionHandler)", code);
    }

    [Fact]
    public void TheEntryHandler_ReadsAllThreeConnectionOptions()
    {
        var code = Read("src", "StudyLife.App", "Platforms", "iOS", "AppEntryHandler.cs");

        Assert.Contains("options.UrlContexts", code);
        Assert.Contains("options.UserActivities", code);
        Assert.Contains("options.ShortcutItem", code);
    }

    [Fact]
    public void TheIosAppDelegate_KeepsNoEntryPointUIKitNoLongerCalls()
    {
        var code = Read("src", "StudyLife.App", "Platforms", "iOS", "AppDelegate.cs");

        Assert.DoesNotContain("override bool OpenUrl(", code);
        Assert.DoesNotContain("override bool ContinueUserActivity(", code);
        Assert.DoesNotContain("PerformActionForShortcutItem(", code);
        // APNs registration stays with the app delegate: UIKit still calls it there.
        Assert.Contains("[Export(\"application:didRegisterForRemoteNotificationsWithDeviceToken:\")]", code);
    }

    [Fact]
    public void TheShareInbox_IsDrainedOnTheScenesForegroundEvent()
    {
        var code = Read("src", "StudyLife.App", "MauiProgram.cs");

        Assert.Contains("ios.SceneWillEnterForeground(_ => SharedNoteIntake.DrainIosInbox())", code);
        Assert.DoesNotContain("ios.WillEnterForeground(", code);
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

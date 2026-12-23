using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StudyLife.App.Core.Tests;

/// <summary>
/// Guards of Notes' voice dictation on Android that only a device would show otherwise (the Dictate button did
/// nothing, found in an Android 17 emulator test): the manifest declares the microphone, the web view's chrome
/// client is wrapped (never replaced) in the Android handler mapping only, and the adapter leaves the decision
/// to MediaCapturePolicy.
/// </summary>
public class AndroidDictationGuardTests
{
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    private static string AppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "studylife.version")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "StudyLife.App");
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([AppDir(), .. parts]));

    private static HashSet<string> Permissions() =>
        XDocument.Load(Path.Combine(AppDir(), "Platforms", "Android", "AndroidManifest.xml")).Root!
            .Elements("uses-permission")
            .Select(e => (string?)e.Attribute(Android + "name") ?? "")
            .ToHashSet();

    [Theory]
    [InlineData("android.permission.RECORD_AUDIO")]
    [InlineData("android.permission.MODIFY_AUDIO_SETTINGS")]
    public void TheManifest_DeclaresTheMicrophone(string permission) =>
        Assert.Contains(permission, Permissions());

    [Fact]
    public void TheManifest_DoesNotAskForTheCamera() =>
        Assert.DoesNotContain("android.permission.CAMERA", Permissions());

    [Fact]
    public void TheChromeClient_IsInstalledInTheAndroidMappingOnly()
    {
        var program = Source("MauiProgram.cs");
        var androidBlocks = Regex.Matches(program, @"#if ANDROID\r?\n(.*?)#endif", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value);
        Assert.Contains(androidBlocks, block =>
            block.Contains("BlazorWebViewMapper", StringComparison.Ordinal)
            && block.Contains("MicPermissionWebChromeClient.Install(handler.PlatformView)", StringComparison.Ordinal));
        Assert.Single(Regex.Matches(program, @"MicPermissionWebChromeClient\.Install"));
    }

    [Fact]
    public void TheAdapter_WrapsMauisClient_AndAsksThePolicy()
    {
        var adapter = Source("Platforms", "Android", "MicPermissionWebChromeClient.cs");
        Assert.Contains("MediaCapturePolicy.AndroidResourcesToGrant(", adapter);
        Assert.Contains("Permissions.RequestAsync<Permissions.Microphone>", adapter);
        Assert.Contains("MediaCapturePolicy.AndroidMayAskForRuntimePermission(", adapter);
        // Wrapping keeps MAUI's file chooser and its handling of links that open a new window.
        Assert.Contains("inner.OnShowFileChooser(", adapter);
        Assert.Contains("inner.OnCreateWindow(", adapter);
        Assert.Contains("webView.WebChromeClient", adapter);
        // No origin or resource literal of its own: the decision lives in the pure policy.
        Assert.DoesNotContain("0.0.0.1", adapter);
        Assert.DoesNotContain("AUDIO_CAPTURE\"", adapter);
    }
}

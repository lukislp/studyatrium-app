using DeviceCheck;
using Foundation;
using StudyLife.App.Core.Relay;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// The Mac Catalyst App Attest test: a diagnostic that answers whether Apple's App Attest service works in this
/// build on macOS 27. It runs only when the owner picks "App Attest test" in the Help menu (never by itself),
/// shows the result in an alert (with a Copy button) and sends nothing anywhere: no server, no log line with
/// the key, no telemetry, and the key is not kept (the identifier goes out of scope with the call).
/// The decisions (what to read from the attestation, how to report it) are in the Core
/// (<see cref="AppAttestProbe"/>, <see cref="AttestationObject"/>); this file is the platform glue.
/// The texts are technical and the same in every language on purpose: it is diagnostic output, and the
/// button titles are the system's own (localised by UIKit).
/// Remove it, with the entitlement added in scripts/apple/release-maccatalyst.sh, once the question is answered.
/// </summary>
internal static class MacAppAttestDiagnostic
{
    private const string AppAttestEntitlement = "com.apple.developer.devicecheck.appattest-environment";
    private static bool _running;

    /// <summary>The Help menu entry (AppDelegate.BuildMenu adds it).</summary>
    internal static UIMenu CreateMenu()
    {
        var action = UIAction.Create("App Attest test (diagnostic)", null, null, picked => _ = RunAsync());
        return UIMenu.Create("", null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, [action]);
    }

    private static async Task RunAsync()
    {
        if (_running)
            return;
        _running = true;
        try
        {
            string message;
            try
            {
                var report = await AppAttestProbe.RunAsync(new DeviceCheckCalls());
                message = ProfileLine() + "\n" + AppAttestProbeText.Format(report);
            }
            catch (Exception ex)
            {
                message = "diagnostic failed: " + ex.GetType().Name;
            }
            Present(message);
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>Whether the embedded provisioning profile of a TestFlight build grants the entitlement. A
    /// notarized ZIP build has no profile, so the service has nothing to run on there.</summary>
    private static string ProfileLine()
    {
        try
        {
            var path = Path.Combine(NSBundle.MainBundle.BundlePath, "Contents", "embedded.provisionprofile");
            if (!File.Exists(path))
                return "embedded profile: none";
            var grants = File.ReadAllText(path, System.Text.Encoding.Latin1).Contains(AppAttestEntitlement, StringComparison.Ordinal);
            return "embedded profile grants App Attest: " + (grants ? "yes" : "no");
        }
        catch
        {
            return "embedded profile: unreadable";
        }
    }

    private static void Present(string message)
    {
        var scene = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().FirstOrDefault();
        var window = scene?.Windows.FirstOrDefault(w => w.IsKeyWindow) ?? scene?.Windows.FirstOrDefault();
        var top = window?.RootViewController;
        while (top?.PresentedViewController is { } presented)
            top = presented;
        if (top is null)
            return;

        var alert = UIAlertController.Create("App Attest test (diagnostic)", message, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create(SystemText("Copy"), UIAlertActionStyle.Default, _ => UIPasteboard.General.String = message));
        alert.AddAction(UIAlertAction.Create(SystemText("OK"), UIAlertActionStyle.Cancel, null));
        top.PresentViewController(alert, true, null);
    }

    /// <summary>A word UIKit itself ships in every language (the alert has no texts of its own to translate).</summary>
    private static string SystemText(string key) =>
        NSBundle.FromIdentifier("com.apple.UIKit")?.GetLocalizedString(key, key, "Localizable") ?? key;

    /// <summary><c>DCAppAttestService</c> as the Core's calls: NSErrors become domain and code.</summary>
    private sealed class DeviceCheckCalls : IAppAttestCalls
    {
        public bool IsSupported => DCAppAttestService.SharedService.Supported;

        public async Task<AppAttestCallResult<string>> GenerateKeyAsync()
        {
            try
            {
                return AppAttestCallResult<string>.Ok(await DCAppAttestService.SharedService.GenerateKeyAsync());
            }
            catch (NSErrorException failure)
            {
                return AppAttestCallResult<string>.Failed(failure.Error.Domain, (long)failure.Error.Code);
            }
        }

        public async Task<AppAttestCallResult<byte[]>> AttestKeyAsync(string keyId, ReadOnlyMemory<byte> clientDataHash)
        {
            try
            {
                using var hash = NSData.FromArray(clientDataHash.ToArray());
                using var attestation = await DCAppAttestService.SharedService.AttestKeyAsync(keyId, hash);
                return attestation is null
                    ? AppAttestCallResult<byte[]>.Failed("empty result", 0)
                    : AppAttestCallResult<byte[]>.Ok(attestation.ToArray());
            }
            catch (NSErrorException failure)
            {
                return AppAttestCallResult<byte[]>.Failed(failure.Error.Domain, (long)failure.Error.Code);
            }
        }
    }
}

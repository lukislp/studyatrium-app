using DeviceCheck;
using Foundation;
using StudyLife.App.Core.Relay;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// The Mac Catalyst App Attest test: a diagnostic that answers whether Apple's App Attest service works in this
/// build on macOS 27. The entry exists in TestFlight builds only (<see cref="DistributionChannel"/>); the app is
/// signed without the App Attest entitlement on purpose (Apple: optional, ignored for TestFlight and App Store
/// builds, which always use production; the Mac Catalyst profile cannot grant it). It runs only when the owner
/// picks "App Attest test" in the Help menu (never by itself), shows the result in an alert (with a Copy
/// button) and sends nothing anywhere: no server, no log line with the key, no telemetry. The identifier of
/// the last attested key stays in the app's preferences so the next run can make an assertion with it (the
/// test before and after a reboot).
/// The decisions (what to read from the attestation, how to report it) are in the Core
/// (<see cref="AppAttestProbe"/>, <see cref="AttestationObject"/>); this file is the platform glue.
/// The texts are technical and the same in every language on purpose: it is diagnostic output, and the
/// button titles are the system's own (localised by UIKit).
/// Remove it once the question is answered.
/// </summary>
internal static class MacAppAttestDiagnostic
{
    private const string KeyPreference = "AppAttestProbe.LastKeyId";
    private static bool _running;

    /// <summary>Whether this is a TestFlight build (the receipt's file name is sandboxReceipt).</summary>
    internal static bool IsAvailable =>
        DistributionChannel.IsTestFlight(NSBundle.MainBundle.AppStoreReceiptUrl?.LastPathComponent);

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
                var report = await AppAttestProbe.RunAsync(
                    new DeviceCheckCalls(),
                    keys: new PreferenceKeyStore(),
                    context: new AppAttestProbeContext(NSProcessInfo.ProcessInfo.OperatingSystemVersionString, DateTimeOffset.UtcNow));
                message = AppAttestProbeText.Format(report);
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

    private sealed class PreferenceKeyStore : IAppAttestKeyStore
    {
        public string? Load() => NSUserDefaults.StandardUserDefaults.StringForKey(KeyPreference);

        public void Save(string keyId) => NSUserDefaults.StandardUserDefaults.SetString(keyId, KeyPreference);
    }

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

        public async Task<AppAttestCallResult<byte[]>> GenerateAssertionAsync(string keyId, ReadOnlyMemory<byte> clientDataHash)
        {
            try
            {
                using var hash = NSData.FromArray(clientDataHash.ToArray());
                using var assertion = await DCAppAttestService.SharedService.GenerateAssertionAsync(keyId, hash);
                return assertion is null
                    ? AppAttestCallResult<byte[]>.Failed("empty result", 0)
                    : AppAttestCallResult<byte[]>.Ok(assertion.ToArray());
            }
            catch (NSErrorException failure)
            {
                return AppAttestCallResult<byte[]>.Failed(failure.Error.Domain, (long)failure.Error.Code);
            }
        }
    }
}

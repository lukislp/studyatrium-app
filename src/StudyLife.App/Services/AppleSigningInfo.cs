#if IOS || MACCATALYST
using System.Runtime.InteropServices;
using Foundation;
using StudyLife.App.Core.Relay;
#endif

namespace StudyLife.App.Services;

/// <summary>
/// Detects at runtime whether the app was signed with a profile that contains the
/// Associated Domains entitlement (webcredentials:...) - that only exists in the
/// PAID Apple Developer Program; free-account ("Personal Team") profiles can never have it.
/// The native in-app passkey dialog (ASAuthorizationPlatformPublicKeyCredential) requires
/// exactly this entitlement - as long as it's missing, the system browser detour
/// (NativeAppAuth) remains the only working passkey path.
///
/// Mechanics: dev/ad-hoc/sideload builds carry their provisioning profile as
/// embedded.mobileprovision in the bundle (a CMS-signed plist); we search it for the
/// entitlement markers. App Store/TestFlight builds have NO embedded profile: Apple removes
/// embedded.mobileprovision when it re-signs a build for distribution. On a real device a
/// missing profile therefore means "installed from TestFlight/the App Store", and those builds
/// are always signed by scripts/apple/release-ios.sh with the entitlements of
/// scripts/apple/entitlements/ios-app.plist (aps-environment production, NO associated-domains).
/// So HasPushEntitlement is true there, HasAssociatedDomains stays false. The simulator has no
/// profile either and is treated like before (no push).
/// For Associated Domains, the mere presence of the key as a marker is enough (not its value) -
/// Apple never embeds the actual domain in the downloaded profile, it always just contains
/// the placeholder "*" (the real domain is only added during local codesigning, see
/// sign-and-install.sh); a free/Personal Team profile can never contain the key at all.
/// </summary>
public static class AppleSigningInfo
{
#if IOS
    private static bool? _hasAssociatedDomains;
    private static bool? _hasAppAttestEntitlement;
#endif
#if IOS || MACCATALYST
    private static bool? _hasPushEntitlement;
#endif

    /// <summary>True = signed with the Associated Domains entitlement (only possible with a
    /// paid developer account); false = free-account signing or a non-Apple platform.</summary>
    public static bool HasAssociatedDomains
    {
        get
        {
#if IOS
            // Only check for the key's presence, NOT for "webcredentials:" in its value:
            // Apple never embeds the real domain in the downloaded profile (it always just
            // contains the placeholder "*", regardless of which domain the app was actually
            // signed with - see sign-and-install.sh) - a marker search for "webcredentials:"
            // would NEVER match here. The mere presence is enough as a signal: a
            // free/Personal Team profile can never obtain this capability.
            return _hasAssociatedDomains ??= ProfileContainsMarkers("com.apple.developer.associated-domains");
#else
            return false;
#endif
        }
    }

    /// <summary>True = signed with the aps-environment entitlement (remote push/APNs; also
    /// only possible with a paid developer account) - unlocks the app's APNs channel
    /// (NativePush); free-signed builds don't even attempt registration. TestFlight/App Store
    /// installs (no embedded profile on a real device) count as true.</summary>
    public static bool HasPushEntitlement
    {
        get
        {
#if IOS || MACCATALYST
            // TestFlight/App Store builds of the iPhone app carry no embedded.mobileprovision (see above) but
            // are always signed with aps-environment. The Mac App Store/TestFlight build has no profile either
            // (Apple drops it when re-signing), so on the Mac the running process's own code-signing
            // entitlement decides, the profile is a second source (PushEntitlementRules).
            return _hasPushEntitlement ??= PushEntitlementRules.Granted(
                RelayPlatformInfo.Current, ReadProfile(), IsSimulator, ReadSignedApsEnvironment(), HasStoreReceipt());
#else
            return false;
#endif
        }
    }

    /// <summary>True = signed with the App Attest entitlement
    /// (com.apple.developer.devicecheck.appattest-environment), which the push relay registration needs
    /// (AppAttestDeviceAttestation). Read like the push entitlement: a build with an embedded profile has it
    /// when the profile grants it (scripts/sign-and-install.sh signs with what the profile grants, and sets
    /// this key to "production"); a TestFlight/App Store install (no embedded profile on a real device) is
    /// always signed with scripts/apple/entitlements/ios-app.plist, which declares it. Nothing reads this
    /// yet: the relay registration is not wired up.</summary>
    public static bool HasAppAttestEntitlement
    {
        get
        {
#if IOS
            return _hasAppAttestEntitlement ??= ReadProfile() is { } profile
                ? profile.Contains("com.apple.developer.devicecheck.appattest-environment")
                : !IsSimulator;
#else
            return false;
#endif
        }
    }

#if IOS || MACCATALYST
    private static bool IsSimulator =>
#if MACCATALYST
        false;
#else
        ObjCRuntime.Runtime.Arch == ObjCRuntime.Arch.SIMULATOR;
#endif

#if MACCATALYST
    private const string SecurityLib = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(SecurityLib)]
    private static extern IntPtr SecTaskCreateFromSelf(IntPtr allocator);

    [DllImport(SecurityLib)]
    private static extern IntPtr SecTaskCopyValueForEntitlement(IntPtr task, IntPtr entitlement, out IntPtr error);

    [DllImport(CoreFoundationLib)]
    private static extern void CFRelease(IntPtr cf);

    [DllImport(CoreFoundationLib)]
    private static extern nint CFGetTypeID(IntPtr cf);

    [DllImport(CoreFoundationLib)]
    private static extern nint CFStringGetTypeID();

    /// <summary>The value of com.apple.developer.aps-environment in this process's code signature: the
    /// string, "" when the signature has no such string value, null when the signature cannot be read
    /// (SecTask unavailable at runtime).</summary>
    private static string? ReadSignedApsEnvironment()
    {
        var task = IntPtr.Zero;
        try
        {
            task = SecTaskCreateFromSelf(IntPtr.Zero);
            if (task == IntPtr.Zero)
                return null;

            using var key = new NSString("com.apple.developer.aps-environment");
            var value = SecTaskCopyValueForEntitlement(task, key.Handle, out var error);
            if (error != IntPtr.Zero)
                CFRelease(error);
            if (value == IntPtr.Zero)
                return "";
            try
            {
                return CFGetTypeID(value) == CFStringGetTypeID()
                    ? NSString.FromHandle(value) ?? ""
                    : "";
            }
            finally
            {
                CFRelease(value);
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            if (task != IntPtr.Zero)
                CFRelease(task);
        }
    }

    private static bool HasStoreReceipt()
    {
        try
        {
            return File.Exists(Path.Combine(NSBundle.MainBundle.BundlePath, "Contents", "_MASReceipt", "receipt"));
        }
        catch
        {
            return false;
        }
    }
#else
    private static string? ReadSignedApsEnvironment() => null;

    private static bool HasStoreReceipt() => false;
#endif

#if IOS
    private static bool ProfileContainsMarkers(params string[] markers)
        => ReadProfile() is { } profile && markers.All(profile.Contains);
#endif

    /// <summary>embedded.mobileprovision as text, or null if the bundle has none (TestFlight/
    /// App Store install or simulator); "" if it exists but cannot be read.</summary>
    private static string? ReadProfile()
    {
        try
        {
#if MACCATALYST
            var path = Path.Combine(NSBundle.MainBundle.BundlePath, "Contents", "embedded.provisionprofile");
            if (!File.Exists(path))
                return null;
#else
            var path = NSBundle.MainBundle.PathForResource("embedded", "mobileprovision");
            if (path == null)
                return null;
#endif

            // Latin1 = lossless byte-to-char mapping; the entitlements plist sits inside the
            // CMS container as plaintext XML, so a marker search is enough.
            return File.ReadAllText(path, System.Text.Encoding.Latin1);
        }
        catch
        {
            // A profile exists but cannot be read: not a TestFlight/App Store install, so
            // treat it like a free account (web/browser paths always work).
            return "";
        }
    }
#endif
}

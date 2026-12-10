namespace StudyLife.App.Core.Relay;

/// <summary>
/// Whether a build may use push, from the provisioning profile embedded in its bundle (the glue reads it as
/// text: the entitlements sit inside the CMS container as plain XML, so a marker search is enough).
/// <list type="bullet">
/// <item>iOS: a build with a profile has push when the profile names <c>aps-environment</c>; a build without
/// one is a TestFlight/App Store install (Apple removes the profile) and has push on a device, never in the
/// simulator.</item>
/// <item>macOS: <c>Contents/embedded.provisionprofile</c> stays in an App Store build, and the key is
/// <c>com.apple.developer.aps-environment</c>. No profile (a Developer ID ZIP, an ad-hoc or development
/// build) means no push: the Mac has no "installed from the store" shortcut, because only a profile-backed
/// build can carry the restricted entitlement.</item>
/// </list>
/// A profile that exists but cannot be read is the empty text and grants nothing.
/// </summary>
public static class PushEntitlementRules
{
    public const string IosMarker = "aps-environment";
    public const string MacMarker = "com.apple.developer.aps-environment";

    public static bool Granted(RelayPlatform platform, string? profileText, bool isSimulator) => platform switch
    {
        RelayPlatform.Ios => profileText is not null
            ? profileText.Contains(IosMarker, StringComparison.Ordinal)
            : !isSimulator,
        RelayPlatform.MacOs => profileText is not null
            && profileText.Contains(MacMarker, StringComparison.Ordinal),
        _ => false,
    };
}

namespace StudyLife.App.Core.Relay;

/// <summary>
/// Whether a build may use push, from the provisioning profile embedded in its bundle (the glue reads it as
/// text: the entitlements sit inside the CMS container as plain XML, so a marker search is enough).
/// <list type="bullet">
/// <item>iOS: a build with a profile has push when the profile names <c>aps-environment</c>; a build without
/// one is a TestFlight/App Store install (Apple removes the profile) and has push on a device, never in the
/// simulator.</item>
/// <item>macOS: Apple re-signs App Store and TestFlight Mac apps and drops
/// <c>Contents/embedded.provisionprofile</c>, so the profile is no source for them. The app's own code
/// signature is: the glue reads <c>com.apple.developer.aps-environment</c> from the running process's
/// entitlements (<c>signedApsEnvironment</c>) and a non-empty value grants push. The profile marker stays
/// a second source (a development build that still ships its profile). When the signature cannot be read at
/// all (<c>signedApsEnvironment</c> is null), a Mac App Store receipt decides, because
/// release-maccatalyst.sh ships push and the extension together in every app-store build. A Developer ID
/// ZIP or an ad-hoc build has no entitlement, no profile and no receipt: no push.</item>
/// </list>
/// <c>signedApsEnvironment</c>: the signed value, "" when the signature was read and has none, null when it
/// could not be read. A profile that exists but cannot be read is the empty text and grants nothing.
/// </summary>
public static class PushEntitlementRules
{
    public const string IosMarker = "aps-environment";
    public const string MacMarker = "com.apple.developer.aps-environment";

    public static bool Granted(
        RelayPlatform platform,
        string? profileText,
        bool isSimulator,
        string? signedApsEnvironment = null,
        bool hasStoreReceipt = false) => platform switch
        {
            RelayPlatform.Ios => profileText is not null
                ? profileText.Contains(IosMarker, StringComparison.Ordinal)
                : !isSimulator,
            RelayPlatform.MacOs => !string.IsNullOrEmpty(signedApsEnvironment)
                || (profileText is not null && profileText.Contains(MacMarker, StringComparison.Ordinal))
                || (signedApsEnvironment is null && hasStoreReceipt),
            _ => false,
        };
}

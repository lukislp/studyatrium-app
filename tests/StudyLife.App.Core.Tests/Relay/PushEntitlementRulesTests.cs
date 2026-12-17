using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

public class PushEntitlementRulesTests
{
    private const string IosProfile = "<key>aps-environment</key><string>production</string>";
    private const string MacProfile = "<key>com.apple.developer.aps-environment</key><string>production</string>";

    [Fact]
    public void Ios_ProfileDecides_AndAStoreInstallOnADeviceHasPush()
    {
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.Ios, IosProfile, isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.Ios, "<key>get-task-allow</key>", isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.Ios, "", isSimulator: false));
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.Ios, null, isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.Ios, null, isSimulator: true));
    }

    [Fact]
    public void TheMac_HasPushOnlyWithAProfileThatNamesIt()
    {
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.MacOs, MacProfile, isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, "", isSimulator: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, IosProfile, isSimulator: false));
        Assert.False(PushEntitlementRules.Granted((RelayPlatform)99, MacProfile, isSimulator: false));
    }

    [Fact]
    public void TheMac_StoreBuildWithoutProfile_HasPushFromItsSignedEntitlement()
    {
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: "production"));
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: "development", hasStoreReceipt: true));
    }

    [Fact]
    public void TheMac_WithoutSignedEntitlementOrProfile_HasNoPush_EvenWithAReceipt()
    {
        // The signature was read and has no aps-environment: the receipt must not grant it.
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: "", hasStoreReceipt: true));
        // Developer ID ZIP / ad-hoc: nothing at all.
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: "", hasStoreReceipt: false));
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: null, hasStoreReceipt: false));
    }

    [Fact]
    public void TheMac_WhenTheSignatureCannotBeRead_FallsBackToTheStoreReceipt()
    {
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.MacOs, null, isSimulator: false, signedApsEnvironment: null, hasStoreReceipt: true));
    }

    [Fact]
    public void TheMac_ProfileStaysASecondSource()
    {
        Assert.True(PushEntitlementRules.Granted(RelayPlatform.MacOs, MacProfile, isSimulator: false, signedApsEnvironment: ""));
    }

    [Fact]
    public void Ios_IgnoresTheSignedEntitlementAndTheReceipt()
    {
        Assert.False(PushEntitlementRules.Granted(RelayPlatform.Ios, "<key>get-task-allow</key>", isSimulator: false, signedApsEnvironment: "production", hasStoreReceipt: true));
    }
}

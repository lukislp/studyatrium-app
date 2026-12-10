using Foundation;
using UIKit;

namespace StudyLife.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>Adds the App Attest diagnostic to the Help menu of TestFlight builds (MacAppAttestDiagnostic: runs
    /// only when picked; App Store and Developer ID builds do not get the entry).</summary>
    public override void BuildMenu(IUIMenuBuilder builder)
    {
        base.BuildMenu(builder);
        if (!MacAppAttestDiagnostic.IsAvailable)
            return;
        // UIMenuIdentifierHelp
        builder.InsertChildMenuAtEnd(MacAppAttestDiagnostic.CreateMenu(), new NSString("com.apple.menu.help"));
    }
}

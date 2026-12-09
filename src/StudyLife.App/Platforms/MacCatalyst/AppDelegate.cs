using Foundation;
using UIKit;

namespace StudyLife.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>Adds the App Attest diagnostic to the Help menu (MacAppAttestDiagnostic: runs only when picked).</summary>
    public override void BuildMenu(IUIMenuBuilder builder)
    {
        base.BuildMenu(builder);
        // UIMenuIdentifierHelp
        builder.InsertChildMenuAtEnd(MacAppAttestDiagnostic.CreateMenu(), new NSString("com.apple.menu.help"));
    }
}

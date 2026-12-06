#if IOS || MACCATALYST
using StudyLife.App.Core;
using UIKit;

namespace StudyLife.App;

/// <summary>
/// The one place that turns <see cref="ShellColors"/> into a UIKit colour for every native surface behind the page
/// (UIWindow, the MainPage view, the web view and its scroll view). The colour is a dynamic provider: UIKit resolves
/// it against the trait collection of the view that is drawn, at the moment it draws. A fixed colour read from a
/// trait collection while a view is built would see no window yet (Unspecified, i.e. light) and bake the light
/// colour in - the light frame between the dark launch screen and the dark boot placeholder.
/// </summary>
internal static class AppleShellBackground
{
    /// <summary>The page background for the appearance of whatever view it is set on.</summary>
    public static UIColor Dynamic { get; } = UIColor.FromDynamicProvider(traits =>
    {
        var rgb = ShellColors.For(traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark);
        return UIColor.FromRGB(rgb.R, rgb.G, rgb.B);
    });

    /// <summary>
    /// Paints the UIWindow and the MainPage view with <see cref="Dynamic"/> as soon as they exist, so nothing native
    /// is white or light while the web view has not painted yet. MainPage.xaml keeps its AppThemeBinding for the
    /// other platforms; its value on Apple platforms is resolved from the app theme at creation, which is not yet
    /// the system appearance, so it is overridden here (and again whenever MAUI re-applies the background).
    /// </summary>
    public static void Install()
    {
        Microsoft.Maui.Handlers.WindowHandler.Mapper.AppendToMapping("StudyAtriumWindowBackground", (handler, window) =>
        {
            if (handler.PlatformView is UIWindow platformWindow)
                platformWindow.BackgroundColor = Dynamic;
        });
        Microsoft.Maui.Handlers.PageHandler.Mapper.AppendToMapping(nameof(Microsoft.Maui.IView.Background), (handler, page) =>
        {
            if (page is MainPage && handler.PlatformView is UIView platformView)
                platformView.BackgroundColor = Dynamic;
        });
    }
}
#endif
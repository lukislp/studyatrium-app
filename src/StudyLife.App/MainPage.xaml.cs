namespace StudyLife.App;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
#if MACCATALYST
        // Mac only: the window has a title bar (traffic lights, "StudyAtrium") that the page must not run under.
        // MainPage.xaml sets SafeAreaEdges="None" for the edge-to-edge phone layout; on the Mac that put the
        // WebView under the title bar, so the first row of a page (the calendar toolbar, the planner tabs) was
        // hidden behind it. Container keeps the WebView below the title bar. The WebView's own
        // env(safe-area-inset-top) then reads 0, so the client's --safe-top (sidebar) does not push down twice.
        // iPhone and iPad keep the XAML value.
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
#elif ANDROID
        // Android only: from Android 15 (targetSdk 35+) the window is edge to edge, so with SafeAreaEdges="None" the
        // WebView draws behind the navigation bar (3-button navigation: the bottom tab bar sat under Back/Home and
        // swallowed taps; gesture navigation: the pill overlapped the labels). Unlike WKWebView, Chromium's
        // env(safe-area-inset-*) only reports display cutouts, never the system bars, so the client's --safe-bottom
        // is 0 here and the native page has to keep the WebView out of the bars. Container covers the system bars
        // and the cutout on the bottom and the sides (landscape puts the navigation bar at a side). The top stays
        // None: the status bar area already renders correctly through the client's --safe-top. The soft keyboard is
        // not part of Container, so keyboard handling is unchanged. iPhone and iPad keep the XAML value.
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.None,
            SafeAreaRegions.Container, SafeAreaRegions.Container);
#endif
    }
}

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
#endif
    }
}

namespace StudyLife.App.Core;

/// <summary>
/// The smallest size the Mac window can be dragged to, in points. The shared client switches from the sidebar
/// layout to the phone layout (bottom tab bar) at 768 px (studylife wwwroot/css/responsive.css,
/// <c>@media (max-width: 768px)</c>), so the width has to stay above that or the Mac app would show the phone
/// UI. 800 x 600 leaves a margin over the breakpoint. Applied on Mac Catalyst only (see App.CreateWindow).
/// </summary>
public static class MacWindowPolicy
{
    /// <summary>The client's phone-layout breakpoint (CSS px = points in the WebView).</summary>
    public const double PhoneLayoutBreakpointWidth = 768;

    public const double MinimumWidth = 800;

    public const double MinimumHeight = 600;
}

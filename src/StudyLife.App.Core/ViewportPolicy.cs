namespace StudyLife.App.Core;

/// <summary>
/// The viewport of the app's own page (wwwroot/index.html). The app never zooms its page with a pinch or a
/// double tap: the layouts are built for the size the text size sets, and a zoomed page scrolls sideways
/// inside a WebView that has no browser chrome to zoom back out. The WebView settings turn the same gestures
/// off on both platforms (iOS: scroll view zoom range 1 .. 1, Android: Settings.SetSupportZoom(false)).
/// The accessibility zoom of the system (iOS Zoom, Android magnification) works above the app and is not
/// affected. The web client keeps its own viewport and its zoom.
/// A parity check (scripts/apple/test_shell_accessibility.py) keeps index.html equal to <see cref="Content"/>.
/// </summary>
public static class ViewportPolicy
{
    /// <summary>The content attribute of the viewport meta tag.</summary>
    public const string Content = "width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no, viewport-fit=cover";

    /// <summary>The scroll view zoom scale on iOS: minimum and maximum are both this, so nothing zooms.</summary>
    public const double FixedZoomScale = 1.0;
}

// ============================================================================
// The space a shell bar covers at the bottom of the window (Components/HostBottomBar.razor).
// The shared client keeps its public pages above --host-inset-bottom on <html> (studylife
// docs/ARCHITECTURE.md, "Contract for a host"); this file is the host's half: it measures the
// bar and publishes what it covers, from the bar's top edge to the bottom of the window (so the
// gap under the bar and the home indicator's safe area count too), in whole CSS pixels.
// Measured again whenever the bar changes size (a notice, wrapping at a larger Dynamic Type
// size) and when the window does (rotation, iPad split view).
// A file, not an inline <script>: index.html's Content-Security-Policy allows scripts from the
// app bundle only.
// ============================================================================
(function () {
    var PROPERTY = '--host-inset-bottom';
    var target = null;
    var observer = null;

    function publish() {
        if (!target) return;
        var covered = Math.ceil(window.innerHeight - target.getBoundingClientRect().top);
        document.documentElement.style.setProperty(PROPERTY, Math.max(0, covered) + 'px');
    }

    window.releaseHostInsetBottom = function () {
        if (observer) observer.disconnect();
        observer = null;
        target = null;
        window.removeEventListener('resize', publish);
        document.documentElement.style.removeProperty(PROPERTY);
    };

    window.reserveHostInsetBottom = function (element) {
        window.releaseHostInsetBottom();
        if (!element) return;
        target = element;
        if (typeof ResizeObserver === 'function') {
            observer = new ResizeObserver(publish);
            observer.observe(element);
        }
        window.addEventListener('resize', publish);
        publish();
    };
})();

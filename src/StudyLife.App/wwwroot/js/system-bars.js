// ============================================================================
// System bar contrast: reports the appearance the page is drawn in, "dark" or "light", to the shell
// (NativeBridge.NativeSetSystemBars), which turns it into the colour of the status bar and navigation bar icons
// (StudyLife.App.Core.SystemBarContrast; Android and iOS apply it, Mac Catalyst has no status bar and ignores it).
// The page is edge to edge, so the icons sit on the page background and must contrast with it. It also reports
// what the user chose ("dark", "light" or "system"): iOS follows that choice with its window appearance, which
// is the only way to colour the status bar there.
//
// The effective appearance is the one the page itself uses: html[data-theme] when the user chose Light or Dark in
// the app (set by js/boot-theme.js before the first paint, by the client's applyTheme afterwards), else the system
// appearance (prefers-color-scheme), which is exactly what css/base.css does. Reported again on every change of
// either. Before Blazor has started the call cannot be delivered (DotNet is missing, or throws because no dispatcher is attached yet); it is retried until it is.
// A file, not an inline <script>, for the CSP.
// ============================================================================
(function () {
    var root = document.documentElement;
    var query = window.matchMedia('(prefers-color-scheme: dark)');
    var reported = null;
    var retry = null;

    // What the user chose in the app: "dark", "light", or "system" when html[data-theme] is not set.
    function chosen() {
        var theme = root.getAttribute('data-theme');
        return theme === 'dark' || theme === 'light' ? theme : 'system';
    }

    function effective() {
        var theme = chosen();
        if (theme !== 'system') return theme;
        return query.matches ? 'dark' : 'light';
    }

    function report() {
        var appearance = effective();
        var choice = chosen();
        var key = appearance + '/' + choice;
        if (key === reported) return;
        if (typeof DotNet === 'undefined') { schedule(); return; }
        var call;
        try {
            // Throws synchronously until Blazor has attached its .NET dispatcher (autostart="false"): an uncaught
            // throw here would reach the window error handler (js/native-interop.js) and show the error bar.
            call = DotNet.invokeMethodAsync('StudyLife.App', 'NativeSetSystemBars', appearance, choice);
        } catch (e) {
            schedule();
            return;
        }
        call.then(function () {
            if (effective() + '/' + chosen() === key) reported = key;
            else report();
        }, schedule);
    }

    function schedule() {
        if (retry !== null) return;
        retry = window.setTimeout(function () { retry = null; report(); }, 500);
    }

    new MutationObserver(report).observe(root, { attributes: true, attributeFilter: ['data-theme'] });
    if (typeof query.addEventListener === 'function') query.addEventListener('change', report);
    report();
})();

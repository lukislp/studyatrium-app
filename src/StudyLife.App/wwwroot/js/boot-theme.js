// Boot appearance: runs synchronously in <head> of index.html, before the first stylesheet and before the
// body exists, so the boot placeholder (css/native-shell.css) is drawn in the appearance the user chose in the
// app (Setup, Appearance) and not only in the system's. A file because the page's CSP allows no inline script.
//
// The client keeps the chosen appearance on the server and mirrors the last settings it received in
// localStorage (StudyLife.Client AppStateService: the offline read cache "studylife-cache-settings-v2",
// suffixed with ":<account id>", the id being "studylife-current-user-id"). This reads that mirror and sets
// the same attribute the client's applyTheme (js/native-interop.js) sets on <html>: data-theme="dark" or
// "light". "system", no stored choice, a signed-out app or a failing localStorage set nothing, so the
// prefers-color-scheme rules apply. Once the client has started it calls applyTheme itself and takes over.
(function () {
    try {
        var user = window.localStorage.getItem('studylife-current-user-id');
        if (!user) return;
        var raw = window.localStorage.getItem('studylife-cache-settings-v2:' + user);
        if (!raw) return;
        var settings = JSON.parse(raw);
        var theme = settings && (settings.Theme || settings.theme);
        if (theme === 'dark' || theme === 'light') {
            document.documentElement.setAttribute('data-theme', theme);
        }
    } catch (e) { /* storage blocked or the entry is not JSON: the system appearance stays */ }
})();

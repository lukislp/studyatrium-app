using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using StudyLife.App.Core;
using StudyLife.App.Services;
using StudyLife.Client.Services;
using Toolbelt.Blazor.Extensions.DependencyInjection;
using Toolbelt.Blazor.I18nText;

namespace StudyLife.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // As early as possible - see AppLaunchTiming's doc comment for why this can't stand in
        // for MetricKit's coldMs, but it's still the best available webviewReadyMs starting point.
        AppLaunchTiming.Start();

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddMauiBlazorWebView();

#if IOS
        // Drain the share extension's share-menu inbox on foreground transition (the
        // extension can't notify the app itself - it only writes the app group file).
        // MAUI lifecycle instead of an export selector, to avoid colliding with the
        // delegate methods MauiUISceneDelegate already implements. The scene's event: with the
        // scene life cycle (Info.plist UIApplicationSceneManifest) UIKit no longer calls the app
        // delegate's applicationWillEnterForeground.
        builder.ConfigureLifecycleEvents(events =>
            events.AddiOS(ios => ios.SceneWillEnterForeground(_ => SharedNoteIntake.DrainIosInbox())));
#endif

#if IOS || MACCATALYST
        // Safe-area behavior matching the installed PWA: the WKWebView ScrollView's automatic
        // content inset would push the fixed bottom navbar up by the home indicator zone,
        // hiding the last list item. Insets are disabled here AND at the page level
        // (SafeAreaEdges="None" in MainPage.xaml, was "Container" until it left a visible gap
        // under the bottom navbar) - the WebView now gets the full physical screen, same as the
        // PWA in standalone mode, and handles every safe-area edge itself via CSS env(safe-area-inset-*)
        // (see --safe-top/--safe-bottom in wwwroot/css/base.css).
        // While we're here: remember the WebView reference for the native print dialog (NativeBridge.NativePrint).
        AppleShellBackground.Install();
        Microsoft.AspNetCore.Components.WebView.Maui.BlazorWebViewHandler.BlazorWebViewMapper
            .AppendToMapping("StudyLifeSafeArea", (handler, view) =>
            {
                handler.PlatformView.ScrollView.ContentInsetAdjustmentBehavior =
                    UIKit.UIScrollViewContentInsetAdjustmentBehavior.Never;
                // WKWebView paints white until the first HTML frame - two bright frames between the
                // dark splash and the dark index.html on every cold start (seen in a screen
                // recording, 2026-09-04). Follows the system appearance like the page does (a dynamic
                // colour, so it also changes while the app is open): the values are
                // StudyLife.App.Core.ShellColors, the same as MainPage, index.html and the launch screen.
                var appBackground = AppleShellBackground.Dynamic;
                handler.PlatformView.Opaque = false;
                handler.PlatformView.BackgroundColor = appBackground;
                handler.PlatformView.ScrollView.BackgroundColor = appBackground;
                if (OperatingSystem.IsIOSVersionAtLeast(15))
                    handler.PlatformView.UnderPageBackgroundColor = appBackground;
                NativeBridge.SetWebView(handler.PlatformView);
#if IOS
                // No pinch or double-tap zoom of the page (StudyLife.App.Core.ViewportPolicy; index.html has the
                // matching viewport). ignoresViewportScaleLimits stays false, so the viewport is honoured.
                handler.PlatformView.ScrollView.MinimumZoomScale = (nfloat)ViewportPolicy.FixedZoomScale;
                handler.PlatformView.ScrollView.MaximumZoomScale = (nfloat)ViewportPolicy.FixedZoomScale;
                // UIKit sets pinchGestureRecognizer to nil once zooming is disabled (min == max zoom scale,
                // just above), so it must not be dereferenced unconditionally: that crashed the app at launch
                // (1.18.0). The equal zoom scales already stop pinch zoom; the recognizer is turned off only
                // if UIKit still has one.
                if (handler.PlatformView.ScrollView.PinchGestureRecognizer is { } pinch)
                    pinch.Enabled = false;
                // Notes voice dictation (interop.js: startDictationRecording) needs the WebView's
                // getUserMedia() to actually be granted - WKWebView denies it by default. See
                // MicPermissionUIDelegate's own doc comment for why this wraps rather than
                // replaces MAUI's own WKUIDelegate. iOS only: the type lives under Platforms/iOS
                // and MacCatalyst's WebKit permission model differs (desktop mic prompt, not
                // this WKUIDelegate callback) - not covered here.
                MicPermissionUIDelegate.Install(handler.PlatformView);
                // Dynamic Type: the page follows the system text size (see WebViewTextScale), live.
                WebViewTextScale.Install(handler.PlatformView);
#endif
            });
#endif
#if ANDROID
        // Remember the WebView reference for the native print dialog (PrintManager), and
        // pin its text zoom at 100 % and report the system font size to the page (WebViewTextScale, as on iOS).
        // MainActivity reports it again when the font size changes (it handles ConfigChanges.FontScale itself).
        Microsoft.AspNetCore.Components.WebView.Maui.BlazorWebViewHandler.BlazorWebViewMapper
            .AppendToMapping("StudyLifePrint", (handler, view) =>
            {
                NativeBridge.SetWebView(handler.PlatformView);
                NativeBridge.DisableZoom();
                WebViewTextScale.Install(handler.PlatformView);
                // Notes voice dictation: the web view's getUserMedia() is denied unless the WebChromeClient
                // grants it - wraps MAUI's own client, see MicPermissionWebChromeClient.
                MicPermissionWebChromeClient.Install(handler.PlatformView);
            });
#endif

        // Service registration mirrors StudyLife.Client/Program.cs (WASM) - same services,
        // same lifetimes. Only difference: the BaseAddress doesn't come from the browser host,
        // but from the first-run dialog (ServerUrlStore/Preferences).
#if ANDROID
        // The library reads its text tables as files; in the APK they are assets. Copy them out first (release 1.19.5
        // showed the keys instead of the texts on Android), see AndroidTextTables.
        AndroidTextTables.Install();
#endif
#if MACCATALYST
        // The tables are files in Contents/Resources, but the base directory is Contents/MonoBundle (release 1.26.0
        // showed the keys instead of the texts on the Mac), see MacTextTables.
        MacTextTables.Install();
#endif
        builder.Services.AddI18nText(options => options.PersistenceLevel = PersistanceLevel.SessionAndLocal);

        // A store screenshot run (simulator builds made for it only, see StoreScreenshotSession) sets the
        // server from its launch arguments; every other start reads the saved address as before.
        builder.Services.AddSingleton(_ => StoreScreenshotSession.ApplyServer(new ServerUrlStore()));
        // The certificate check of the first start and the sign-in bar: a TLS trust failure is told apart from
        // "unreachable" (ConnectionFailure), with the Apple-specific part supplied by the app; the answer never
        // comes from a platform cache (ServerCheckHandler).
        builder.Services.AddSingleton<IServerChecker>(_ =>
            new ServerChecker(ServerCheckHandler.Create(), failures: new ConnectionFailure(PlatformTlsFailure.IsTrustFailure)));
        // The UI's one clock (StudyLife.Client ClockExtensions): the system clock, or in a store screenshot run the
        // plan's time pinned on today's date, so the shared client's "now" agrees with the status bar override.
        builder.Services.AddSingleton<TimeProvider>(StoreScreenshotSession.Clock);
        builder.Services.AddSingleton<ServerEntry>();
        builder.Services.AddSingleton<DeepLinkService>();
        builder.Services.AddScoped<INativeAppAuth, NativeAppAuth>();
        builder.Services.AddScoped<NativePush>();
        builder.Services.AddScoped<INativePush>(sp => sp.GetRequiredService<NativePush>());
#if IOS || MACCATALYST
        // The push relay registration (StudyLife.App.Core/Relay behind the Apple adapters, see
        // RelayRegistrationServices): run by NativePush once the device has its token, when the server offers
        // the relay (the only push way on iOS and the Mac), left by NativeLocalCopies and the before-sign-out chain below.
        builder.Services.AddRelayRegistration();
#endif
        builder.Services.AddScoped<AppHandOverSteps>();
        builder.Services.AddScoped<ServerSwitcher>();
        builder.Services.AddScoped<INativeIcsIntake, NativeIcsIntake>();
        // Every download of the shared client (backup, export, recovery codes): the system
        // save/share sheet instead of the browser's blob download, which a WebView cannot run.
        builder.Services.AddScoped<IFileDownloadService, NativeFileDownloadService>();
        builder.Services.AddScoped<INativeHealthData, NativeHealthData>();
        builder.Services.AddScoped<INativeTelemetry, NativeTelemetry>();
        builder.Services.AddScoped<IClientPlatform, AppClientPlatform>();
        builder.Services.AddScoped<SessionTokenStore>();
        // "The network may be back" for the shared pages and AppRoot's server check (connectivity change, resume).
        builder.Services.AddScoped<AppConnectivitySignal>();
        builder.Services.AddScoped<IConnectivitySignal>(sp => sp.GetRequiredService<AppConnectivitySignal>());
        builder.Services.AddScoped(sp =>
        {
            // As long as the server isn't configured yet, AppRoot doesn't render the client
            // app - so this HttpClient is only created AFTER ServerUrlStore.Save() (scoped =
            // lazy on first injection). The .invalid address is just a placeholder that is
            // never actually requested.
            var baseUri = sp.GetRequiredService<ServerUrlStore>().BaseUri
                ?? new Uri("https://unconfigured.invalid/");
            // Third argument (IServiceProvider) added by telemetry phase 2 (studylife repo):
            // SessionHandler resolves TelemetryService lazily through it to time every own-API
            // round trip, avoiding a DI construction cycle (see SessionHandler's doc comment).
            // BeforeSignOutHandler sits inside the session handler, so the push unregistration it sends right
            // before a sign-out carries the same session header (the logged-out hook would be too late).
            // A second one deletes the Live Activity push token the same way (older servers answer 404/405, tolerated).
            // On iOS and the Mac a third asks the server to delete its copy of the push relay registration (ticket and
            // content key; relay.v1 section 9, "Leaving"), only when this device handed one over (RelayLeaving).
            HttpMessageHandler transport = new HttpClientHandler();
#if IOS || MACCATALYST
            transport = new BeforeSignOutHandler(baseUri, sp.GetRequiredService<StudyLife.App.Core.Relay.RelayLeaving>().CreateServerDeletion)
            {
                InnerHandler = transport
            };
#endif
            var handler = new SessionHandler(sp.GetRequiredService<SessionTokenStore>(), baseUri, sp)
            {
                InnerHandler = new BeforeSignOutHandler(baseUri, NativePush.CreateSignOutUnregistration)
                {
                    InnerHandler = new BeforeSignOutHandler(baseUri, LiveActivityToken.CreateSignOutDeletion)
                    {
                        InnerHandler = transport
                    }
                }
            };
            return new HttpClient(handler) { BaseAddress = baseUri };
        });
        // Absolute links for other people/devices (invites, the progress link): IServerLinks reads
        // the HttpClient's BaseAddress above, i.e. the configured server (NavigationManager.BaseUri
        // would be the virtual app://0.0.0.1/ host). Same gap as LocalDateNames/MarketplaceClient:
        // the Setup page's cards @inject it and DI threw, so Setup did not open (TestFlight
        // 1.12.5). Safe before a server is set: HttpServerLinks only reads BaseAddress (the
        // .invalid placeholder at worst) and never requests it.
        builder.Services.AddScoped<IServerLinks, HttpServerLinks>();
        // Server-version check of the bundled client (studyatrium #774): shows the "server out of
        // date" notice when the connected server is older than the client needs.
        builder.Services.AddScoped<ServerCompatibilityState>();
        builder.Services.AddScoped<AppStateService>();
        builder.Services.AddScoped<TimerService>();
        // Spoken status changes for screen readers (WCAG 4.1.3); the shared layout's live regions listen to it.
        // Registered by StudyLife.Client/Program.cs since v4.15.0 (pin bump), the parity check caught the gap.
        builder.Services.AddScoped<LiveAnnouncer>();
        builder.Services.AddScoped<TimerAnnouncer>(); // focus timer announcements on every page (studylife #721)
        builder.Services.AddScoped<NotificationService>();
        // Telemetry phase 2 (studylife repo docs/ARCHITECTURE.md "Telemetry") - MainLayout.razor
        // (shared Client project) @injects this directly by concrete type and calls
        // InitializeAsync itself, same as the browser client's Program.cs registration.
        // INativeTelemetry/IClientPlatform above are what it merges native events through.
        builder.Services.AddScoped<TelemetryService>();
        // Same StudyLife.Client/Program.cs-mirroring gap as MarketplaceClient below -
        // MainLayout.razor (shared Client project) @injects this by concrete type, and DI threw
        // resolving it before MainLayout's own OnInitializedAsync ever ran, so the native app
        // showed the "An unhandled error has occurred" banner immediately on every launch.
        builder.Services.AddScoped<LocalDateNames>();

        // Missing here until now (StudyLife.Client/Program.cs's WASM registration was never
        // mirrored over) - MarketplaceBrowserModal.razor @injects this, and DI throws resolving
        // it before the component's own OnInitializedAsync/try-catch ever runs, so the Setup
        // page's Marketplace card silently did nothing on tap: no exception surfaced to the
        // user, just DiagLoggerProvider swallowing it below.
        builder.Services.AddHttpClient<MarketplaceClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("StudyLife-Marketplace-Client");
        });

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif
        // Also active in release builds: catches, among other things, Blazor's own "Unhandled
        // exception rendering component..." (Renderer.HandleException), which otherwise ends up
        // nowhere visible before the "An unhandled error has occurred" banner appears.
        builder.Logging.AddProvider(new DiagLoggerProvider());

        return builder.Build();
    }
}

using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using StudyLife.App.Services;

namespace StudyLife.App;

// Pin the name explicitly so shortcuts.xml (static home screen quick actions) can
// target the activity deterministically via targetClass. LaunchMode=SingleTop so a
// shortcut ends up in OnNewIntent while the app is running, instead of starting a second instance.
[Activity(Name = "app.studylife.mobile.MainActivity",
          Theme = "@style/Maui.SplashTheme",
          MainLauncher = true,
          LaunchMode = LaunchMode.SingleTop,
          Exported = true,
          ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.FontScale)]
[MetaData("android.app.shortcuts", Resource = "@xml/shortcuts")]
// Share-to-StudyLife: shared text/links end up as a note once the user confirmed it
// (SharedTextConfirmation → SharedNoteIntake → AppRoot).
[IntentFilter(new[] { Intent.ActionSend },
              Categories = new[] { Intent.CategoryDefault },
              DataMimeType = "text/plain")]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>A change of the system font size (ConfigChanges.FontScale above) is handled here instead of
    /// recreating the activity - that would restart Blazor and lose the page state. The WebView's text zoom
    /// follows the new font scale (WebViewTextZoom).</summary>
    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        NativeBridge.ApplyTextZoom(newConfig.FontScale);
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        DispatchShortcut(Intent);
        // A re-created activity (savedInstanceState set) carries the same intent again: ask only once.
        if (savedInstanceState is null) DispatchSharedText(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        DispatchShortcut(intent);
        DispatchSharedText(intent);
    }

    /// <summary>ACTION_SEND (text/plain) from the share menu: once the user confirmed it
    /// (SharedTextConfirmation), the text goes into the intake - AppRoot turns it into a note and
    /// navigates to /notes.</summary>
    private void DispatchSharedText(Intent? intent)
    {
        if (intent?.Action != Intent.ActionSend || intent.Type != "text/plain") return;
        SharedTextConfirmation.Ask(this,
            intent.GetStringExtra(Intent.ExtraText),
            intent.GetStringExtra(Intent.ExtraSubject));
    }

    /// <summary>Quick action intents carry the Blazor route as a studylife://shortcut/... data URI.
    /// Cold start: DeepLinkService buffers it, AppRoot consumes it after boot.</summary>
    private static void DispatchShortcut(Intent? intent)
    {
        var data = intent?.Data;
        if (data == null || data.Scheme != "studylife" || data.Host != "shortcut") return;

        var route = data.Path switch
        {
            "/focus" => "/focus",
            "/newnote" => "/notes?new=1",
            "/calendar" => "/calendar",
            "/stats" => "/auswertung",
            "/weekplan" => "/weekplan",
            _ => null,
        };
        if (route == null) return;

        IPlatformApplication.Current?.Services.GetService<DeepLinkService>()?.Dispatch(route);
    }
}

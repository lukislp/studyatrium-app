using Foundation;

namespace StudyLife.App;

/// <summary>
/// The Mac app's window scene delegate (Info.plist UIApplicationSceneManifest names it). Apps built with the
/// macOS 27 SDK must use the scene life cycle or they are terminated at launch; MAUI's base class creates the
/// window and forwards the scene events to MAUI's lifecycle. The Mac app has no entry points of its own (no
/// widgets, quick actions, Spotlight or calendar files), so nothing is added.
/// https://developer.apple.com/documentation/technotes/tn3187-migrating-to-the-uikit-scene-based-life-cycle
/// </summary>
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
}

import AppIntents
import Foundation

/// Siri & Shortcuts: "Start focus timer" DELIBERATELY only opens the focus page (user decision:
/// starting happens manually there, no blind-starting a mode).
///
/// It runs in the App Intents extension like every App Shortcut (StudyLifeAppShortcuts.swift), and an
/// extension may not use openAppWhenRun. So it hands the app the same link as the widget's focus button
/// and the home screen quick action: OpenURLIntent opens studylife://shortcut/focus, which
/// AppDelegate.OpenUrl routes to /focus (DeepLinkService buffers it until the web view is ready).
/// OpenURLIntent exists from iOS 18 on; on older systems the provider leaves this shortcut out and
/// the three queries still work.
@available(iOS 18.0, *)
public struct StudyLifeOpenFocusShortcutIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")

    /// The focus route of the app's URL scheme (CFBundleURLSchemes "studylife" in the app's Info.plist).
    static let focusURL = URL(string: "studylife://shortcut/focus")!

    public init() {}

    public func perform() async throws -> some IntentResult & OpensIntent {
        .result(opensIntent: OpenURLIntent(Self.focusURL))
    }
}

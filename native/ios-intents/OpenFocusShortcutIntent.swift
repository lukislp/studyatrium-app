import AppIntents
import Foundation

/// Siri & Shortcuts: "Start focus timer" DELIBERATELY only opens the focus page (user decision:
/// starting happens manually there, no blind-starting a mode).
///
/// It runs in the App Intents extension like every App Shortcut (StudyLifeAppShortcuts.swift), and an
/// extension may not use openAppWhenRun. So it hands the app the same link as the widget's focus button
/// and the home screen quick action: OpenURLIntent opens studylife://shortcut/focus, which
/// AppDelegate.OpenUrl routes to /focus (DeepLinkService buffers it until the web view is ready).
///
/// OpenURLIntent exists from iOS 18 on. The shortcut is still registered on every system (owner
/// decision 2026-12-02): an `if #available` inside the AppShortcutsProvider breaks the build with this
/// SDK and is reported to crash or lose phrases at runtime, so the availability check lives here
/// instead (SE-0360, opaque result types with limited availability). Before iOS 18, Siri answers
/// with a hint to open the app.
public struct StudyLifeOpenFocusShortcutIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")

    /// The focus route of the app's URL scheme (CFBundleURLSchemes "studylife" in the app's Info.plist).
    static let focusURL = URL(string: "studylife://shortcut/focus")!

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog {
        if #available(iOS 18.0, *) {
            return .result(
                opensIntent: OpenURLIntent(Self.focusURL),
                dialog: "Opening the focus timer in StudyAtrium."
            )
        } else {
            return .result(dialog: "Open StudyAtrium to start the focus timer.")
        }
    }
}

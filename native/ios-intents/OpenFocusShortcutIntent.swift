import AppIntents
import Foundation

/// Siri & Shortcuts: "Start focus timer" DELIBERATELY only opens the focus page (user decision:
/// starting happens manually there, no blind-starting a mode).
///
/// It runs in the App Intents extension like every App Shortcut (StudyLifeAppShortcuts.swift), and an
/// extension may not use openAppWhenRun itself. So it hands the system an intent to run in its place,
/// and the system opens the app with it. That only works when `perform()` DECLARES OpensIntent in its
/// result type: with `some IntentResult & ProvidesDialog` alone the system speaks the dialog and
/// silently ignores the intent passed to `.result(opensIntent:dialog:)` (device test 2026-12-02, iOS 27:
/// Siri answered, the app stayed closed).
///
/// iOS 18 and later: OpenURLIntent opens studylife://shortcut/focus, the same link as the widget's focus
/// button and the home screen quick action. AppDelegate.OpenUrl routes it to /focus (DeepLinkService
/// buffers it until the web view is ready).
///
/// Before iOS 18 OpenURLIntent does not exist, and the SDK has no `.result(opensIntent:dialog:)` below
/// iOS 18.2 (CI 2026-12-02: "only available in iOS 18.2 or newer"; `.result(opensIntent:)` without a
/// dialog is available, but then the result is not a ProvidesDialog). So the old systems get
/// FocusHintResult: a dialog that tells the user to open the app. It conforms to OpensIntent to fit the
/// one declared type, but opens nothing. This branch cannot be device-tested.
///
/// The shortcut is still registered on every system (owner decision 2026-12-02): an `if #available`
/// inside the AppShortcutsProvider breaks the build with this SDK and is reported to crash or lose
/// phrases at runtime, so the availability check lives here instead (SE-0360, opaque result types with
/// limited availability). Both branches conform to all three protocols.
public struct StudyLifeOpenFocusShortcutIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")

    /// The focus route of the app's URL scheme (CFBundleURLSchemes "studylife" in the app's Info.plist).
    static let focusURL = URL(string: "studylife://shortcut/focus")!

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog & OpensIntent {
        if #available(iOS 18.0, *) {
            return .result(
                opensIntent: OpenURLIntent(Self.focusURL),
                dialog: "Opening the focus timer in StudyAtrium."
            )
        } else {
            return FocusHintResult()
        }
    }
}

/// The answer on systems before iOS 18: only the spoken hint (see above).
private struct FocusHintResult: IntentResult, ProvidesDialog, OpensIntent {
    var value: String? { nil }
    var dialog: IntentDialog { "Open StudyAtrium to start the focus timer." }
}

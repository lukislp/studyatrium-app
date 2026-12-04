import AppIntents
import Foundation

/// Siri & Shortcuts: "Start focus timer" DELIBERATELY only opens the focus page (user decision:
/// starting happens manually there, no blind-starting a mode).
///
/// It runs in the App Intents extension like every App Shortcut (StudyLifeAppShortcuts.swift), and an
/// extension cannot open the app itself (openAppWhenRun fails there). So it hands the system an intent to
/// run in its place: StudyLifeOpenFocusInAppIntent (native/shared/Sources/OpenInAppIntents), which the app
/// declares as well. The system runs that one in the app, which it brings to the foreground (cold start
/// included); its perform() hands "focus" to .NET, and AppNavigationRequest (C# core) routes it to /focus.
/// The hand-over only happens when `perform()` DECLARES OpensIntent in its result type: with
/// `some IntentResult & ProvidesDialog` alone the system speaks the dialog and silently ignores the intent
/// passed to `.result(opensIntent:dialog:)` (device test 2026-12-02, iOS 27).
///
/// Not OpenURLIntent(studylife://shortcut/focus): OpenURLIntent opens universal links, and the app has
/// none (every user runs their own server). With the custom scheme Siri failed with "The provided URL
/// scheme studylife is unsupported, launch is prohibited" (device test round 21, iOS 27, app 1.17.0).
///
/// Before iOS 18 the SDK has no `.result(opensIntent:dialog:)` (CI 2026-12-02: "only available in iOS
/// 18.2 or newer"; `.result(opensIntent:)` without a dialog is available, but then the result is not a
/// ProvidesDialog). So the old systems get FocusHintResult: a dialog that tells the user to open the app
/// (owner decision). It conforms to OpensIntent to fit the one declared type, but opens nothing. This
/// branch cannot be device-tested.
///
/// The shortcut is still registered on every system (owner decision 2026-12-02): an `if #available`
/// inside the AppShortcutsProvider breaks the build with this SDK and is reported to crash or lose
/// phrases at runtime, so the availability check lives here instead (SE-0360, opaque result types with
/// limited availability). Both branches conform to all three protocols.
public struct StudyLifeOpenFocusShortcutIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog & OpensIntent {
        if #available(iOS 18.0, *) {
            return .result(
                opensIntent: StudyLifeOpenFocusInAppIntent(),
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
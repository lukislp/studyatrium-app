import AppIntents
import Foundation

// Compiled into BOTH targets: the widget extension needs the type for
// Button(intent:), but perform() actually runs in the APP process (LiveActivityIntent -
// iOS launches the app in the background for this if necessary). From there it goes through
// the C function pointer registered via slla_set_toggle_handler into the .NET TimerService.
// So the app can find the intent at runtime, build-ios-ipa.sh generates the
// Metadata.appintents bundle via appintentsmetadataprocessor (otherwise Xcode-exclusive).
public enum StudyLifeTimerIntentHub {
    // Only set in the app process; in the widget process the handler stays nil (no-op).
    // Same buffering pattern as openFocusHandler/pendingOpenFocus: on a cold start
    // (app fully terminated, iOS only briefly launches it in the background for the intent)
    // perform() can fire BEFORE .NET/Blazor has finished booting and registered the handler -
    // without buffering, the pause/resume button press would then have no effect (observed live:
    // the card still updates locally via the countdown, but the button did nothing).
    static var toggleHandler: (@convention(c) () -> Void)?
    static var pendingToggle = false
    public static func invokeToggle() {
        if let handler = toggleHandler { handler() } else { pendingToggle = true }
    }

    // The Reset button on the card: same buffering as the toggle (cold start, .NET not booted
    // yet). The handler lands in TimerLiveActivityCoordinator, which calls the same
    // TimerService.Reset() as the Reset button on the focus page.
    static var resetHandler: (@convention(c) () -> Void)?
    static var pendingReset = false
    public static func invokeReset() {
        if let handler = resetHandler { handler() } else { pendingReset = true }
    }

    // No buffering needed (unlike toggleHandler/openFocusHandler) - see the
    // slla_set_push_token_handler comment in LiveActivityBridge.swift.
    static var pushTokenHandler: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    public static func invokePushToken(_ token: String) {
        token.withCString { cstr in pushTokenHandler?(cstr) }
    }

    // "Open Focus" (Siri/Shortcuts/widget button): can fire on a cold start,
    // BEFORE .NET has registered the handler - buffer it then and replay it once
    // the handler is registered (slla_set_open_focus_handler in LiveActivityBridge.swift).
    static var openFocusHandler: (@convention(c) () -> Void)?
    static var pendingOpenFocus = false
    public static func invokeOpenFocus() {
        if let handler = openFocusHandler { handler() } else { pendingOpenFocus = true }
    }
}

/// Siri & Shortcuts: "Start focus timer" DELIBERATELY only opens the focus page
/// (user decision: starting happens manually there, no blind-starting a mode).
/// openAppWhenRun brings the app to the foreground, perform() then runs in the
/// app process and navigates via the hub callback (DeepLinkService → /focus).
public struct StudyLifeOpenFocusIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")
    public static var openAppWhenRun: Bool = true

    public init() {}

    @MainActor
    public func perform() async throws -> some IntentResult {
        StudyLifeTimerIntentHub.invokeOpenFocus()
        return .result()
    }
}

// The read-only stat queries (streak, today, this week) live in
// native/ios-intents/StudyStatsQueryIntents.swift (also built into the App Intents extension),
// the Siri phrases in StudyLifeAppShortcuts.swift (app only).

@available(iOS 17.0, *)
public struct StudyLifeTimerToggleIntent: LiveActivityIntent {
    public static var title: LocalizedStringResource = "Pause or resume focus timer"
    public static var isDiscoverable: Bool = false

    public init() {}

    public func perform() async throws -> some IntentResult {
        StudyLifeTimerIntentHub.invokeToggle()
        return .result()
    }
}

/// Reset button on the Live Activity (lock screen and expanded Dynamic Island). Like the toggle, it is
/// a LiveActivityIntent: perform() runs in the APP process (iOS launches the app in the background if
/// needed) and reaches the .NET TimerService through the hub, where it does what Reset does on the
/// focus page. There is no separate "end": the Reset also ends the card.
@available(iOS 17.0, *)
public struct StudyLifeTimerResetIntent: LiveActivityIntent {
    public static var title: LocalizedStringResource = "Reset focus timer"
    public static var isDiscoverable: Bool = false

    public init() {}

    public func perform() async throws -> some IntentResult {
        StudyLifeTimerIntentHub.invokeReset()
        return .result()
    }
}
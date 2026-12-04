import AppIntents
import Foundation

// The intents that open the app on a page, and the hand-over of that page to .NET.
//
// Siri runs every App Shortcut in the App Intents extension (native/ios-intents), and an extension cannot
// open the app itself. Its "Open focus timer" shortcut therefore returns `.result(opensIntent:)` with
// StudyLifeOpenFocusInAppIntent below, and the system runs that one in the app: `openAppWhenRun` brings the
// app to the foreground (cold start included), and `perform()` runs in the app process. Apple's pattern for
// an intent that opens the app from an extension (control widgets, WWDC24 "Extend your app's controls
// across the system"): the intent is a member of both the app and the extension, the extension only
// constructs it, the system performs it in the app. So this one file is compiled into both:
// native/ios-liveactivity/build.sh (the app's static library; its Metadata.appintents comes from
// scripts/build-ios-ipa.sh) and StudyLifeIntentsShell in native/ios-signing/project.yml. The same split as
// the Live Activity buttons (TimerControlIntent.swift: widget extension and app).
//
// It replaces `OpenURLIntent(studylife://shortcut/focus)`: OpenURLIntent opens universal links only, and
// the app has none (self-hosted servers); with the custom scheme Siri answered "The provided URL scheme
// studylife is unsupported, launch is prohibited" (device test round 21, iOS 27, app 1.17.0).
//
// The page goes to .NET as a destination name ("focus"); which route that is, is decided in one place,
// src/StudyLife.App.Core/AppNavigationRequest.cs. Opening the page never starts the timer (owner decision).

/// Hands a destination to .NET (Services/NativeNavigation.cs) through the callback registered with
/// slla_set_navigation_handler (native/ios-liveactivity/LiveActivityBridge.swift, app only). On a cold start
/// `perform()` runs before .NET has booted, so the request is kept and replayed on registration; only the
/// latest one counts. In the extension nothing registers and nothing ever calls it.
public enum StudyLifeNavigationHub {
    static var handler: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    static var pendingDestination: String?

    public static func request(_ destination: String) {
        if let handler {
            destination.withCString { handler($0) }
        } else {
            pendingDestination = destination
        }
    }

    /// Sets the callback and replays a request that came before it.
    public static func register(_ newHandler: (@convention(c) (UnsafePointer<CChar>?) -> Void)?) {
        handler = newHandler
        guard let newHandler, let pending = pendingDestination else { return }
        pendingDestination = nil
        pending.withCString { newHandler($0) }
    }
}

/// Opens StudyAtrium on the focus page. Not a shortcut of its own and not listed in the Shortcuts app
/// (`isDiscoverable`): the extension's StudyLifeOpenFocusShortcutIntent hands over to it.
public struct StudyLifeOpenFocusInAppIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open focus timer"
    public static var description = IntentDescription("Opens the focus page of StudyAtrium.")
    public static var openAppWhenRun: Bool = true
    public static var isDiscoverable: Bool = false

    /// The destination name AppNavigationRequest.Focus in the C# core.
    static let destination = "focus"

    public init() {}

    @MainActor
    public func perform() async throws -> some IntentResult {
        StudyLifeNavigationHub.request(Self.destination)
        return .result()
    }
}

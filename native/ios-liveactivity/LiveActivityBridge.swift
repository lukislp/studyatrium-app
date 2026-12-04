import ActivityKit
import Foundation
import WidgetKit

// C ABI exports for the .NET side (DllImport "__Internal" in TimerLiveActivity.cs) -
// ActivityKit is Swift-only and unreachable via the ObjC bindings. Linked as a
// static library into the main app (build.sh); the lock screen UI itself
// lives in the widget extension (Widget/StudyLifeWidgets.swift).

// Last error from the activity request - for the diagnostic query from .NET (slla_last_error).
private let lastErrorLock = NSLock()
private var lastErrorMessage: String = ""

private func setLastError(_ message: String) {
    lastErrorLock.lock()
    lastErrorMessage = message
    lastErrorLock.unlock()
}

@available(iOS 16.2, *)
private final class LiveActivityController {
    static let shared = LiveActivityController()
    private var activity: Activity<TimerActivityAttributes>?
    private var activityTitle: String?

    // update and end used to run in independent unordered Tasks: an end could overtake an update
    // still waiting for its Activity.request, which then brought the card back right after the
    // end. All operations run strictly one after another through this chain.
    private let chainLock = NSLock()
    private var chainTail: Task<Void, Never>?

    private func enqueue(_ operation: @escaping @Sendable () async -> Void) {
        chainLock.lock()
        let previous = chainTail
        chainTail = Task {
            await previous?.value
            await operation()
        }
        chainLock.unlock()
    }

    func update(title: String, state: TimerActivityAttributes.ContentState) {
        enqueue {
            // Fresh process while a card is still on the lock screen (iOS terminated the
            // suspended app, or the user swiped it away mid-session): take that card over
            // instead of requesting a second one next to it. Otherwise the old card keeps its
            // own push token, the server only knows the new one, and the old card freezes as a
            // duplicate.
            if self.activity == nil { self.adoptRunningActivity() }

            // Mode change = new title: end the old activity, request a new one (the title
            // is part of the immutable attributes).
            if let current = self.activity, self.activityTitle != title {
                await current.end(nil, dismissalPolicy: .immediate)
                self.activity = nil
            }

            // staleDate = phase end + grace period: if the suspended app can't report the
            // phase change (iOS suspension while the device is locked), the card honestly
            // shows "stale" afterwards (context.isStale in the widget) instead of freezing at 0:00.
            // Paused: no staleDate - the static display stays valid indefinitely.
            // 12s instead of the earlier 5s since step D (live activity push): the worker only
            // checks for phase changes every ~5s (BackgroundTaskService.TickInterval), plus some
            // buffer for the actual APNs delivery - a 5s grace period would have briefly shown
            // the card as stale on EVERY phase change, even though the push was simply in transit.
            let content = ActivityContent(
                state: state,
                staleDate: state.isPaused ? nil : state.endsAt.addingTimeInterval(12))

            // .stale counts as alive: the card is still shown, and an update brings it back
            // from stale. Requesting a new one here would leave the stale card behind.
            if let current = self.activity, Self.isShown(current) {
                await current.update(content)
            } else {
                do {
                    // pushType: .token activates Activity.pushTokenUpdates (step D) -
                    // without the aps-environment entitlement (free signing) the stream
                    // simply never delivers a token, harmless.
                    self.activity = try Activity.request(
                        attributes: TimerActivityAttributes(title: title),
                        content: content,
                        pushType: .token)
                    setLastError("")
                    self.observePushTokenUpdates()
                } catch {
                    setLastError("request: \(error)")
                }
                self.activityTitle = title
            }
        }
    }

    private static func isShown(_ activity: Activity<TimerActivityAttributes>) -> Bool {
        activity.activityState == .active || activity.activityState == .stale
    }

    /// Takes over a timer card that survived the previous app process and re-subscribes to
    /// its push token, so the server keeps pushing to the card the user actually sees. Any
    /// further cards (left over from older launches) are ended.
    private func adoptRunningActivity() {
        let shown = Activity<TimerActivityAttributes>.activities.filter(Self.isShown)
        guard let survivor = shown.first else { return }
        activity = survivor
        activityTitle = survivor.attributes.title
        observePushTokenUpdates()
        for extra in shown.dropFirst() {
            Task { await extra.end(nil, dismissalPolicy: .immediate) }
        }
    }

    /// Reports every new ActivityKit push token to the .NET side (StudyLifeTimerIntentHub) -
    /// from there it goes via HTTP to the server (TimerLiveActivityCoordinator). Usually one
    /// token per activity instance is enough, but Apple can rarely reissue it - hence a
    /// permanently running observer instead of a one-time fetch.
    private func observePushTokenUpdates() {
        guard let activity else { return }
        Task {
            for await tokenData in activity.pushTokenUpdates {
                let token = tokenData.map { String(format: "%02x", $0) }.joined()
                StudyLifeTimerIntentHub.invokePushToken(token)
            }
        }
    }

    var hasActive: Bool {
        Activity<TimerActivityAttributes>.activities.contains { $0.activityState == .active }
    }

    func endAll() {
        enqueue {
            // Iterate over all activities of this type rather than just the own reference -
            // also cleans up leftovers from a previous app launch.
            for activity in Activity<TimerActivityAttributes>.activities {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
            self.activity = nil
            self.activityTitle = nil
        }
    }
}

@available(iOS 16.2, *)
private final class UpcomingSessionActivityController {
    static let shared = UpcomingSessionActivityController()
    private var activity: Activity<UpcomingSessionActivityAttributes>?
    private var activityKey: String?

    /// key = "title|startsAtEpoch": identifies which planned session is currently shown, so a
    /// repeat call for the SAME session (e.g. every snapshot update while the app is open) is
    /// a no-op instead of tearing the card down and recreating it each time.
    func start(title: String, startsAt: Date) {
        let key = "\(title)|\(startsAt.timeIntervalSince1970)"
        if activityKey == key, let current = activity, current.activityState == .active { return }
        Task {
            for old in Activity<UpcomingSessionActivityAttributes>.activities {
                await old.end(nil, dismissalPolicy: .immediate)
            }
            do {
                self.activity = try Activity.request(
                    attributes: UpcomingSessionActivityAttributes(title: title),
                    content: ActivityContent(
                        state: UpcomingSessionActivityAttributes.ContentState(startsAt: startsAt),
                        staleDate: startsAt.addingTimeInterval(60)))
                self.activityKey = key
            } catch {
                self.activity = nil
                self.activityKey = nil
            }
        }
    }

    func end() {
        Task {
            for activity in Activity<UpcomingSessionActivityAttributes>.activities {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
            self.activity = nil
            self.activityKey = nil
        }
    }
}

@_cdecl("slla_upcoming_start")
public func slla_upcoming_start(_ title: UnsafePointer<CChar>?, _ startsAtEpoch: Double) {
    guard #available(iOS 16.2, *) else { return }
    let titleString = title.map { String(cString: $0) } ?? "StudyAtrium"
    UpcomingSessionActivityController.shared.start(
        title: titleString, startsAt: Date(timeIntervalSince1970: startsAtEpoch))
}

@_cdecl("slla_upcoming_end")
public func slla_upcoming_end() {
    guard #available(iOS 16.2, *) else { return }
    UpcomingSessionActivityController.shared.end()
}

@_cdecl("slla_is_supported")
public func slla_is_supported() -> Int32 {
    guard #available(iOS 16.2, *) else { return 0 }
    return ActivityAuthorizationInfo().areActivitiesEnabled ? 1 : 0
}

@_cdecl("slla_update")
public func slla_update(
    _ title: UnsafePointer<CChar>?,
    _ endsAtEpoch: Double,
    _ isBreak: Int32,
    _ isPaused: Int32,
    _ secondsLeft: Int32,
    _ phaseTotalSeconds: Int32,
    _ round: Int32,
    _ totalRounds: Int32
) {
    guard #available(iOS 16.2, *) else { return }
    let state = TimerActivityAttributes.ContentState(
        endsAt: Date(timeIntervalSince1970: endsAtEpoch),
        isBreak: isBreak != 0,
        isPaused: isPaused != 0,
        secondsLeft: Int(secondsLeft),
        phaseTotalSeconds: Int(phaseTotalSeconds),
        round: Int(round),
        totalRounds: Int(totalRounds))
    let titleString = title.map { String(cString: $0) } ?? "StudyAtrium"
    LiveActivityController.shared.update(title: titleString, state: state)
}

@_cdecl("slla_end")
public func slla_end() {
    guard #available(iOS 16.2, *) else { return }
    LiveActivityController.shared.endAll()
}

/// Registers the .NET callback for the live activity's pause/resume button
/// (StudyLifeTimerToggleIntent.perform calls it in the app process) and replays any
/// button press that arrived before registration (cold start via the intent).
@_cdecl("slla_set_toggle_handler")
public func slla_set_toggle_handler(_ handler: (@convention(c) () -> Void)?) {
    StudyLifeTimerIntentHub.toggleHandler = handler
    if handler != nil && StudyLifeTimerIntentHub.pendingToggle {
        StudyLifeTimerIntentHub.pendingToggle = false
        handler?()
    }
}

/// Registers the .NET callback for the live activity's reset button
/// (StudyLifeTimerResetIntent.perform calls it in the app process) and replays a press
/// that arrived before registration (cold start via the intent).
@_cdecl("slla_set_reset_handler")
public func slla_set_reset_handler(_ handler: (@convention(c) () -> Void)?) {
    StudyLifeTimerIntentHub.resetHandler = handler
    if handler != nil && StudyLifeTimerIntentHub.pendingReset {
        StudyLifeTimerIntentHub.pendingReset = false
        handler?()
    }
}

/// Registers the .NET callback (Services/NativeNavigation.cs) for a page an intent opened the app on, e.g.
/// Siri's "Open focus timer" (StudyLifeOpenFocusInAppIntent, native/shared/Sources/OpenInAppIntents), and
/// replays a request that arrived before registration (cold start: the system launches the app for the
/// intent before .NET has booted).
@_cdecl("slla_set_navigation_handler")
public func slla_set_navigation_handler(_ handler: (@convention(c) (UnsafePointer<CChar>?) -> Void)?) {
    StudyLifeNavigationHub.register(handler)
}

/// Registers the .NET callback for newly issued ActivityKit push tokens (step D) -
/// no buffering needed: the token is only created AFTER Activity.request() has run, i.e.
/// within the already-running app process (unlike the toggle button, which can arrive via
/// a possible cold-start background launch).
@_cdecl("slla_set_push_token_handler")
public func slla_set_push_token_handler(_ handler: (@convention(c) (UnsafePointer<CChar>?) -> Void)?) {
    StudyLifeTimerIntentHub.pushTokenHandler = handler
}

/// Triggers a reload of the home screen widget timelines after the app has
/// updated the snapshot in the App Group container (Services/HomeWidgetSnapshot.cs).
@_cdecl("slla_reload_widgets")
public func slla_reload_widgets() {
    WidgetCenter.shared.reloadTimelines(ofKind: "StudyLifeToday")
    WidgetCenter.shared.reloadTimelines(ofKind: "StudyLifeCourses")
}

/// Diagnostic: 1 = at least one activity visibly active.
@_cdecl("slla_has_active")
public func slla_has_active() -> Int32 {
    guard #available(iOS 16.2, *) else { return 0 }
    return LiveActivityController.shared.hasActive ? 1 : 0
}

/// Diagnostic: last error from Activity.request as a C string (caller copies immediately;
/// the buffer lives until the next call). Empty string = no error.
private var lastErrorCBuffer: UnsafeMutablePointer<CChar>?

@_cdecl("slla_last_error")
public func slla_last_error() -> UnsafePointer<CChar>? {
    lastErrorLock.lock()
    let message = lastErrorMessage
    lastErrorLock.unlock()
    lastErrorCBuffer?.deallocate()
    lastErrorCBuffer = strdup(message)
    return UnsafePointer(lastErrorCBuffer)
}

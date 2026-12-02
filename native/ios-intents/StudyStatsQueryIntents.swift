import AppIntents
import Foundation

// Read-only Siri/Shortcuts queries (streak, today, this week), answered from the study snapshot
// the app writes into the App Group (Services/HomeWidgetSnapshot.cs) and the widgets read too.
//
// Compiled into the App Intents extension only (native/ios-signing/project.yml,
// StudyLifeIntentsShell): pure Swift, no .NET. The extension owns every App Shortcut
// (StudyLifeAppShortcuts.swift next to this file), so with the app closed iOS launches the
// extension, not the app (whose .NET startup is slower than Siri waits - "App-Kurzbefehl kann
// nicht ausgeführt werden", device test 2026-11-29). Nothing in here may depend on the app
// process: no handler hub, no openAppWhenRun, only the App Group file, read through the one
// shared reader (native/shared/Sources/StudySnapshot/StudySnapshotStore.swift).

private func durationLabel(_ minutes: Int) -> String {
    minutes >= 60
        ? String(localized: "\(minutes / 60) hours and \(minutes % 60) minutes")
        : String(localized: "\(minutes) minutes")
}

private let statsUnavailableDialog: IntentDialog =
    "I could not fetch your data right now. Open StudyAtrium once and it will be up to date."

/// Siri/Shortcuts: read-only, never changes or starts anything. openAppWhenRun stays at its
/// default false - required for an intent that runs in an app extension.
public struct StudyLifeStreakQueryIntent: AppIntent {
    public static var title: LocalizedStringResource = "Ask for study streak"
    public static var description = IntentDescription("Tells you your current study streak in StudyAtrium.")

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog {
        guard let snapshot = StudySnapshotStore.load(now: Date()) else {
            return .result(dialog: statsUnavailableDialog)
        }
        let days = snapshot.streakDays
        if days == 0 {
            return .result(dialog: "You currently have no study streak in StudyAtrium.")
        }
        if days == 1 {
            return .result(dialog: "Your study streak in StudyAtrium is 1 day.")
        }
        return .result(dialog: "Your study streak in StudyAtrium is \(days) days.")
    }
}

public struct StudyLifeTodayQueryIntent: AppIntent {
    public static var title: LocalizedStringResource = "Ask for today's study time"
    public static var description = IntentDescription("Tells you how much you have studied in StudyAtrium today.")

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog {
        guard let snapshot = StudySnapshotStore.load(now: Date()) else {
            return .result(dialog: statsUnavailableDialog)
        }
        let minutes = snapshot.todayMinutes
        if minutes == 0 {
            return .result(dialog: "You have not studied in StudyAtrium today yet.")
        }
        return .result(dialog: "You studied \(durationLabel(minutes)) in StudyAtrium today.")
    }
}

public struct StudyLifeWeekQueryIntent: AppIntent {
    public static var title: LocalizedStringResource = "Ask for weekly study time"
    public static var description = IntentDescription("Tells you how much you have studied in StudyAtrium this week.")

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog {
        guard let snapshot = StudySnapshotStore.load(now: Date()) else {
            return .result(dialog: statsUnavailableDialog)
        }
        let minutes = snapshot.weekMinutes
        if minutes == 0 {
            return .result(dialog: "You have not studied in StudyAtrium this week yet.")
        }
        return .result(dialog: "You studied \(durationLabel(minutes)) in StudyAtrium this week.")
    }
}

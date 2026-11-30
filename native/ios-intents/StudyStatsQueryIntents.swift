import AppIntents
import Foundation

// Read-only Siri/Shortcuts queries (streak, today, this week), answered from the local snapshot
// file the widgets also read (Services/HomeWidgetSnapshot.cs writes it into the App Group).
//
// Compiled into TWO bundles from this one file:
//  - the App Intents extension (native/ios-signing/project.yml, StudyLifeIntentsShell): pure
//    Swift, no .NET. iOS prefers an extension for a background intent, so with the app closed
//    Siri answers from here instead of cold-starting the .NET app (whose startup is slower than
//    Siri waits - "App-Kurzbefehl kann nicht ausgeführt werden", device test 2026-11-29);
//  - the app's static library (native/ios-liveactivity/build.sh), because the app's
//    StudyLifeAppShortcuts provider names these types. While the app is in the foreground iOS
//    may run them there; the result is the same.
// So nothing in here may depend on the app process: no handler hub, no openAppWhenRun, only
// the App Group file.

/// Same snapshot file/fields the widgets read - a private, minimal decode here rather than
/// sharing StudyTodayWidget.swift's full StudySnapshot, which belongs to the widget target.
private struct SiriStatsSnapshot: Decodable {
    var day: String
    var todayMinutes: Int
    var weekMinutes: Int
    var streakDays: Int
}

private func loadSiriStatsSnapshot() -> SiriStatsSnapshot? {
    guard let container = FileManager.default
        .containerURL(forSecurityApplicationGroupIdentifier: "group.app.studylife.mobile") else { return nil }
    let url = container.appendingPathComponent("widget-snapshot.json")
    guard let data = try? Data(contentsOf: url) else { return nil }
    return try? JSONDecoder().decode(SiriStatsSnapshot.self, from: data)
}

/// Same day/week rollover reasoning as StudyTodayWidget.swift's loadSnapshot: without a fresh
/// app contact yet today/this week, the snapshot's own "day" field tells us the counters are stale.
private func rolledOver(_ raw: SiriStatsSnapshot, now: Date) -> SiriStatsSnapshot {
    var snapshot = raw
    let formatter = DateFormatter()
    formatter.dateFormat = "yyyy-MM-dd"
    guard let snapshotDay = formatter.date(from: raw.day) else { return snapshot }
    var calendar = Calendar(identifier: .iso8601)
    calendar.firstWeekday = 2
    if !calendar.isDate(snapshotDay, inSameDayAs: now) {
        snapshot.todayMinutes = 0
        if !calendar.isDate(snapshotDay, equalTo: now, toGranularity: .weekOfYear) {
            snapshot.weekMinutes = 0
        }
    }
    return snapshot
}

private func durationLabel(_ minutes: Int) -> String {
    minutes >= 60
        ? String(localized: "\(minutes / 60) hours and \(minutes % 60) minutes")
        : String(localized: "\(minutes) minutes")
}

private let statsUnavailableDialog: IntentDialog =
    "I could not fetch your data right now. Open StudyAtrium once and it will be up to date."

/// Siri/Shortcuts: read-only, never changes or starts anything (same design as
/// StudyLifeOpenFocusIntent). openAppWhenRun stays at its default false - required for an intent
/// that runs in an app extension.
public struct StudyLifeStreakQueryIntent: AppIntent {
    public static var title: LocalizedStringResource = "Ask for study streak"
    public static var description = IntentDescription("Tells you your current study streak in StudyAtrium.")

    public init() {}

    public func perform() async throws -> some IntentResult & ProvidesDialog {
        guard let snapshot = loadSiriStatsSnapshot() else {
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
        guard let raw = loadSiriStatsSnapshot() else {
            return .result(dialog: statsUnavailableDialog)
        }
        let minutes = rolledOver(raw, now: Date()).todayMinutes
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
        guard let raw = loadSiriStatsSnapshot() else {
            return .result(dialog: statsUnavailableDialog)
        }
        let minutes = rolledOver(raw, now: Date()).weekMinutes
        if minutes == 0 {
            return .result(dialog: "You have not studied in StudyAtrium this week yet.")
        }
        return .result(dialog: "You studied \(durationLabel(minutes)) in StudyAtrium this week.")
    }
}

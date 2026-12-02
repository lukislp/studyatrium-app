import Foundation

// The one reader of the study snapshot: the JSON file the app writes into the App Group container
// (src/StudyLife.App/Services/HomeWidgetSnapshot.cs, its file name and counter fields come from
// src/StudyLife.App.Core/StudySnapshotContract.cs). Two targets compile this very file:
//  - the home screen widgets (native/ios-signing/project.yml, StudyLifeWidgetsShell),
//  - the App Intents extension that answers the Siri queries (StudyLifeIntentsShell).
// The package around it (native/shared/Package.swift) only exists so `swift test` can run it on a Mac
// (CI job test-swift) against the fixture the C# tests read as well
// (tests/StudyLife.App.Core.Tests/Fixtures/widget-snapshot.json).

/// What the app last wrote. The four counters are always present; everything else is optional, so an
/// older app's snapshot still decodes.
struct StudySnapshot: Decodable {
    /// Local date (yyyy-MM-dd) at write time - day/week values are zeroed out on read
    /// if the snapshot is from an earlier day/week (`rolledOver(to:)`).
    var day: String
    var todayMinutes: Int
    var weekMinutes: Int
    var streakDays: Int
    var nextTitle: String?
    var nextStartsAt: Double?
    /// Currently running planned study time (calendar session) - takes the "now" row in the
    /// stats view, and there it takes precedence over the "next session" row. Start+end let the
    /// widget keep extending the studied minutes on its own (baked(_:at:) in StudyTodayWidget.swift).
    var currentTitle: String?
    var currentStartsAt: Double?
    var currentEndsAt: Double?
    /// Running focus timer (only when not paused): widgets count down on their own via
    /// Text(timerInterval:), the app doesn't need to be awake for this.
    var timerRunning: Bool?
    var timerIsBreak: Bool?
    var timerEndsAt: Double?
    /// Course progress widget: overall ECTS completion (same metric as the Dashboard) plus
    /// per-course all-time hours for the most-studied active courses - see HomeWidgetSnapshot.cs.
    var ectsEarned: Double?
    var ectsTotal: Double?
    var courses: [CourseHours]?
    /// The app's UI language ("en", "de", ...), written by HomeWidgetSnapshot.cs. The widget shows
    /// this language, not the phone's system language - see widgetLanguageCode.
    var language: String?

    var activeTimerEnd: Date? {
        guard timerRunning == true, let ends = timerEndsAt else { return nil }
        let date = Date(timeIntervalSince1970: ends)
        return date > Date() ? date : nil
    }

    /// Day/week rollover without a new app contact: a snapshot from an earlier day reports no study
    /// time today, one from an earlier ISO week (Monday first) none this week either, instead of
    /// showing stale counters as current. The streak stays as it is (per StudyMetrics it lives until
    /// midnight of the following day anyway).
    func rolledOver(to now: Date, calendar: Calendar = StudySnapshotStore.calendar) -> StudySnapshot {
        guard let snapshotDay = StudySnapshotStore.dayFormatter(calendar).date(from: day) else { return self }
        var snapshot = self
        if !calendar.isDate(snapshotDay, inSameDayAs: now) {
            snapshot.todayMinutes = 0
            if !calendar.isDate(snapshotDay, equalTo: now, toGranularity: .weekOfYear) {
                snapshot.weekMinutes = 0
            }
        }
        return snapshot
    }
}

struct CourseHours: Decodable {
    var name: String
    var color: String
    var hours: Double
}

enum StudySnapshotStore {
    /// Same values as StudySnapshotContract.AppGroupId / .FileName on the C# side.
    static let appGroupId = "group.app.studylife.mobile"
    static let fileName = "widget-snapshot.json"

    /// ISO 8601 weeks (Monday first), the week StudyMetrics.WeekStartOf uses in the app.
    static var calendar: Calendar {
        var calendar = Calendar(identifier: .iso8601)
        calendar.firstWeekday = 2
        return calendar
    }

    /// yyyy-MM-dd in the Gregorian calendar whatever the phone's calendar setting is (the app writes
    /// the day with the invariant culture).
    static func dayFormatter(_ calendar: Calendar = StudySnapshotStore.calendar) -> DateFormatter {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.calendar = Calendar(identifier: .gregorian)
        formatter.timeZone = calendar.timeZone
        formatter.dateFormat = "yyyy-MM-dd"
        return formatter
    }

    /// The local day string the app would write for `date`.
    static func dayString(_ date: Date) -> String {
        dayFormatter().string(from: date)
    }

    /// Decodes the snapshot bytes and applies the rollover for `now`; nil if they are no snapshot.
    static func decode(_ data: Data, now: Date) -> StudySnapshot? {
        guard let snapshot = try? JSONDecoder().decode(StudySnapshot.self, from: data) else { return nil }
        return snapshot.rolledOver(to: now)
    }

    /// The current snapshot from the App Group container, rolled over to `now`. nil when there is
    /// none yet (the app never ran, or the user signed out), when the container is unavailable or
    /// when the file is unreadable.
    static func load(now: Date) -> StudySnapshot? {
        guard let container = FileManager.default
            .containerURL(forSecurityApplicationGroupIdentifier: appGroupId) else { return nil }
        guard let data = try? Data(contentsOf: container.appendingPathComponent(fileName)) else { return nil }
        return decode(data, now: now)
    }
}

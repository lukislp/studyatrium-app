import SwiftUI
import WidgetKit

// Watch complication - reads the local snapshot WatchSnapshot.swift's saveWatchSnapshot()
// wrote (fed by the phone via WCSession, see StudyLifeWatchApp.swift's WatchSessionDelegate).
// Makes no network calls itself, same "extension only reads a local file" rule as the iOS
// widget (StudyTodayWidget.swift) - this file mirrors its accessory-family rendering. Scaled type, the
// glyph handling and the spoken forms come from native/shared/AccessiblePresentation.swift.

struct StudyLifeWatchComplicationEntry: TimelineEntry {
    let date: Date
    let snapshot: WatchSnapshot?
}

struct StudyLifeWatchComplicationProvider: TimelineProvider {
    func placeholder(in context: Context) -> StudyLifeWatchComplicationEntry {
        StudyLifeWatchComplicationEntry(date: .now, snapshot: WatchSnapshot(
            day: "2026-01-01", todayMinutes: 90, weekMinutes: 400, streakDays: 3))
    }

    func getSnapshot(in context: Context, completion: @escaping (StudyLifeWatchComplicationEntry) -> Void) {
        let now = Date()
        completion(StudyLifeWatchComplicationEntry(date: now, snapshot: loadWatchSnapshot(now: now).map { bakedWatchSnapshot($0, at: now) }))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<StudyLifeWatchComplicationEntry>) -> Void) {
        let now = Date()
        let raw = loadWatchSnapshot(now: now)

        var dates: Set<Date> = [now]
        if let raw {
            if let endsEpoch = raw.currentEndsAt {
                let end = Date(timeIntervalSince1970: endsEpoch)
                if end > now {
                    let cap = min(end, now.addingTimeInterval(4 * 3600))
                    var step = now.addingTimeInterval(60 - now.timeIntervalSince1970.truncatingRemainder(dividingBy: 60))
                    while step < cap {
                        dates.insert(step)
                        step = step.addingTimeInterval(60)
                    }
                    dates.insert(end.addingTimeInterval(1))
                }
            }
            if let endsEpoch = raw.timerEndsAt {
                let end = Date(timeIntervalSince1970: endsEpoch)
                if end > now { dates.insert(end.addingTimeInterval(1)) }
            }
        }
        let entries = dates.sorted().map { date in
            StudyLifeWatchComplicationEntry(date: date, snapshot: raw.map { bakedWatchSnapshot($0, at: date) })
        }
        var calendar = Calendar.current
        calendar.timeZone = .current
        let nextMidnight = calendar.nextDate(after: now, matching: DateComponents(hour: 0, minute: 0, second: 5), matchingPolicy: .nextTime)
            ?? now.addingTimeInterval(6 * 3600)
        completion(Timeline(entries: entries, policy: .after(nextMidnight)))
    }
}

struct StudyLifeWatchComplicationView: View {
    @Environment(\.widgetFamily) private var family
    var entry: StudyLifeWatchComplicationEntry

    var body: some View {
        Group {
            if let snapshot = entry.snapshot {
                content(snapshot)
            } else {
                // Never opened: just the mark, named for VoiceOver.
                GlyphLabel("✦") { EmptyView() }
                    .font(.caption2)
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(Text(verbatim: "StudyAtrium"))
            }
        }
    }

    @ViewBuilder
    private func content(_ snapshot: WatchSnapshot) -> some View {
        switch family {
        case .accessoryCircular, .accessoryCorner:
            ZStack {
                AccessoryWidgetBackground()
                if let ends = snapshot.activeTimerEnd {
                    VStack(spacing: 0) {
                        Text(timerInterval: Date.now...ends, countsDown: true)
                            .scaledFont(13, weight: .semibold, relativeTo: .footnote, monospacedDigit: true, minimumScaleFactor: 0.6)
                        Text(snapshot.timerIsBreak == true ? String(localized: "Break") : String(localized: "Focus"))
                            .scaledFont(9, relativeTo: .caption2, minimumScaleFactor: 0.6)
                    }
                    .statRowAccessibility()
                } else {
                    VStack(spacing: 0) {
                        Text(ShownDuration.string(minutes: snapshot.todayMinutes))
                            .scaledFont(13, weight: .semibold, relativeTo: .footnote, monospacedDigit: true, minimumScaleFactor: 0.7)
                        Text("today").scaledFont(9, relativeTo: .caption2, minimumScaleFactor: 0.6)
                    }
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(spokenToday(snapshot))
                }
            }
        case .accessoryRectangular:
            VStack(alignment: .leading, spacing: 1) {
                if let ends = snapshot.activeTimerEnd {
                    GlyphLabel("✦") {
                        Text(snapshot.timerIsBreak == true ? String(localized: "Break") : String(localized: "Focus running"))
                    }
                    .font(.caption2.weight(.semibold))
                    .studyAccentable()
                    (Text("ends in ") + Text(timerInterval: Date.now...ends, countsDown: true)).font(.caption2.monospacedDigit())
                } else {
                    GlyphLabel("✦") { Text(verbatim: "StudyAtrium") }
                        .font(.caption2.weight(.semibold))
                        .studyAccentable()
                    Text("Today \(ShownDuration.string(minutes: snapshot.todayMinutes))").font(.caption2)
                        .accessibilityLabel(spokenToday(snapshot))
                }
                if snapshot.streakDays > 0 {
                    Label("\(snapshot.streakDays)", systemImage: "flame.fill").font(.caption2)
                        .accessibilityLabel(spokenStreak(snapshot))
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        case .accessoryInline:
            if let ends = snapshot.activeTimerEnd {
                Label {
                    Text(snapshot.timerIsBreak == true ? String(localized: "Break") : String(localized: "Focus"))
                        + Text(" ")
                        + Text(timerInterval: Date.now...ends, countsDown: true)
                } icon: {
                    Image(systemName: "sparkle").decorativeGlyph()
                }
            } else {
                Label {
                    Text(ShownDuration.string(minutes: snapshot.todayMinutes))
                        + (snapshot.streakDays > 0
                           ? Text(" · \(snapshot.streakDays) ") + Text(Image(systemName: "flame.fill"))
                           : Text(""))
                } icon: {
                    Image(systemName: "sparkle").decorativeGlyph()
                }
                .accessibilityLabel(snapshot.streakDays > 0
                                    ? "\(spokenToday(snapshot)), \(spokenStreak(snapshot))"
                                    : spokenToday(snapshot))
            }
        default:
            Text(ShownDuration.string(minutes: snapshot.todayMinutes))
                .spokenDuration(minutes: snapshot.todayMinutes)
        }
    }

    /// "Today 2 hours, 5 minutes": the visible text with the duration in words.
    private func spokenToday(_ snapshot: WatchSnapshot) -> String {
        String(localized: "Today \(SpokenDuration.string(minutes: snapshot.todayMinutes))")
    }

    private func spokenStreak(_ snapshot: WatchSnapshot) -> String {
        String(localized: "\(snapshot.streakDays) days in a row")
    }
}

struct StudyLifeWatchComplication: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "StudyLifeWatchToday", provider: StudyLifeWatchComplicationProvider()) { entry in
            StudyLifeWatchComplicationView(entry: entry)
        }
        .configurationDisplayName("StudyAtrium")
        .description("Study progress on the watch face.")
        .supportedFamilies([.accessoryCircular, .accessoryRectangular, .accessoryInline, .accessoryCorner])
    }
}

@main
struct StudyLifeWatchWidgetBundle: WidgetBundle {
    var body: some Widget {
        StudyLifeWatchComplication()
    }
}

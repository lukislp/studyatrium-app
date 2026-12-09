import SwiftUI
import WidgetKit

// Home screen widget "Lernfortschritt": today's study time, streak, weekly total and the
// next scheduled session. Data source is the JSON snapshot that the app writes to the
// App Group container (Services/HomeWidgetSnapshot.cs) and refreshes via slla_reload_widgets -
// the widget itself deliberately makes no network calls (no session token outside the app).
// StudySnapshot, CourseHours and the reader (StudySnapshotStore, day/week rollover included) are
// native/shared/Sources/StudySnapshot/StudySnapshotStore.swift, which the Siri queries use as well.

// Colours (also for Increase Contrast and the tinted/clear modes), scaled type, glyph handling and the
// spoken forms come from native/shared/AccessiblePresentation.swift, the same as in the live activity card.

// MARK: - Tap targets

/// The pages a tap on a widget or a Live Activity opens: studylife://shortcut/<destination>, which the app
/// routes (SceneDelegate → AppEntryHandler → AppEntryRouter → DeepLinkService). The destination names are
/// the app's (src/StudyLife.App.Core/AppNavigationRequest.cs); a test there checks every link in this file.
enum WidgetLink {
    /// The focus timer page: the Today widget (small and lock screen families, the medium card's focus
    /// button) and both Live Activities.
    static let focus = URL(string: "studylife://shortcut/focus")!
    /// The course list: the course progress widget.
    static let courses = URL(string: "studylife://shortcut/courses")!
}

// MARK: - App language

/// The app's 27 languages (UiLanguage.All, CFBundleLocalizations in the app's Info.plist), all of which
/// Localizable.xcstrings of this extension carries. Anything else shows English, so the widget never
/// mixes the app's language with the phone's.
private let widgetLanguages: Set<String> = [
    "en", "de", "fr", "es", "it", "pt", "nl", "da", "sv", "fi", "el", "pl", "cs", "sk", "hu",
    "ro", "bg", "hr", "sl", "et", "lv", "lt", "mt", "ga", "uk", "ru", "zh-Hans",
]

/// The app's UI language from the snapshot ("en", "de-DE", ...) reduced to what the catalog has;
/// nil when the snapshot has none (written by an older app): then the system language applies.
func widgetLanguageCode(_ snapshot: StudySnapshot?) -> String? {
    guard let raw = snapshot?.language, !raw.isEmpty else { return nil }
    // The client's one Chinese table ("zh") is Apple's Simplified Chinese (zh-Hans) here.
    let code = raw.lowercased().hasPrefix("zh") ? "zh-Hans" : String(raw.prefix(2)).lowercased()
    return widgetLanguages.contains(code) ? code : "en"
}

/// Where `String(localized:bundle:)` finds the strings of that language, so code-built texts follow
/// the app language too. English is the catalog's source language (the keys themselves): when it
/// has no lproj, an empty bundle returns the keys as written.
func widgetBundle(_ snapshot: StudySnapshot?) -> Bundle {
    guard let code = widgetLanguageCode(snapshot) else { return .main }
    if let path = Bundle.main.path(forResource: code, ofType: "lproj"), let bundle = Bundle(path: path) {
        return bundle
    }
    return code == "en" ? (Bundle(url: FileManager.default.temporaryDirectory) ?? .main) : .main
}

/// Locale for Text literals (catalog lookup), numbers and weekday names.
func widgetLocale(_ snapshot: StudySnapshot?) -> Locale {
    widgetLanguageCode(snapshot).map { Locale(identifier: $0) } ?? .current
}

/// "45 min" or "2:05 h": the unit words come from the catalog, so they follow the app language.
func widgetDuration(_ minutes: Int, bundle: Bundle) -> String {
    if minutes >= 60 {
        let time = String(format: "%d:%02d", minutes / 60, minutes % 60)
        return String(localized: "\(time) h", bundle: bundle)
    }
    return String(localized: "\(minutes) min", bundle: bundle)
}

/// The same duration in words for VoiceOver ("2 hours, 5 minutes"), in the app language.
func widgetSpokenDuration(_ minutes: Int, _ snapshot: StudySnapshot?) -> String {
    SpokenDuration.string(minutes: minutes, locale: widgetLocale(snapshot))
}

/// "1 day" / "5 days": the catalog's plural variants, with the plural rules of the app language.
func widgetDays(_ days: Int, _ snapshot: StudySnapshot?) -> String {
    let bundle = widgetBundle(snapshot)
    let locale = widgetLocale(snapshot)
    return String(localized: "\(days) days", bundle: bundle, locale: locale)
}

/// "1 day in a row" / "5 days in a row" (the streak), likewise.
func widgetStreak(_ days: Int, _ snapshot: StudySnapshot?) -> String {
    let bundle = widgetBundle(snapshot)
    let locale = widgetLocale(snapshot)
    return String(localized: "\(days) days in a row", bundle: bundle, locale: locale)
}

struct StudyTodayEntry: TimelineEntry {
    let date: Date
    let snapshot: StudySnapshot?
}

private func localDayString(_ date: Date) -> String {
    StudySnapshotStore.dayString(date)
}

/// The snapshot rolled over to `now` (stale today/week counters zeroed) - see StudySnapshotStore.
private func loadSnapshot(now: Date) -> StudySnapshot? {
    StudySnapshotStore.load(now: now)
}

/// Projects the raw snapshot onto a specific display point in time: the elapsed portion
/// of the running study time flows into today/week (the app only writes COMPLETED
/// time), expired portions (next session, running study time, timer) get hidden.
/// Timeline entries use this for pre-computed minute steps into the future.
private func baked(_ raw: StudySnapshot, at date: Date) -> StudySnapshot {
    var snapshot = raw
    if let startsEpoch = snapshot.currentStartsAt, let endsEpoch = snapshot.currentEndsAt {
        let start = Date(timeIntervalSince1970: startsEpoch)
        let end = Date(timeIntervalSince1970: endsEpoch)
        let accrued = Int(max(0, min(date, end).timeIntervalSince(start)) / 60)
        snapshot.todayMinutes += accrued
        snapshot.weekMinutes += accrued
    }
    if let starts = snapshot.nextStartsAt, Date(timeIntervalSince1970: starts) < date {
        snapshot.nextTitle = nil
        snapshot.nextStartsAt = nil
    }
    if let ends = snapshot.currentEndsAt, Date(timeIntervalSince1970: ends) <= date {
        snapshot.currentTitle = nil
        snapshot.currentStartsAt = nil
        snapshot.currentEndsAt = nil
    }
    if let ends = snapshot.timerEndsAt, Date(timeIntervalSince1970: ends) <= date {
        snapshot.timerRunning = false
    }
    return snapshot
}

struct StudyTodayProvider: TimelineProvider {
    func placeholder(in context: Context) -> StudyTodayEntry {
        StudyTodayEntry(date: .now, snapshot: StudySnapshot(
            day: localDayString(.now), todayMinutes: 135, weekMinutes: 540,
            streakDays: 4, nextTitle: "Analysis", nextStartsAt: nil))
    }

    func getSnapshot(in context: Context, completion: @escaping (StudyTodayEntry) -> Void) {
        let now = Date()
        completion(StudyTodayEntry(date: now, snapshot: loadSnapshot(now: now).map { baked($0, at: now) }))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<StudyTodayEntry>) -> Void) {
        let now = Date()
        let raw = loadSnapshot(now: now)

        // Collect display points in time: now, per-minute steps during a running
        // study session (the widget keeps extending "Today X min studied" this way - start
        // and end are already known), plus the transition points timer-phase-end/study-time-end,
        // where expired portions disappear. The free tier still can only have the awake app
        // report the SWITCH into a new phase (same limitation as the live activity).
        var dates: Set<Date> = [now]
        if let raw {
            if let endsEpoch = raw.currentEndsAt {
                let end = Date(timeIntervalSince1970: endsEpoch)
                if end > now {
                    // Aligned to minute boundaries, capped (WidgetKit timelines should
                    // stay small; after a 4h continuous session the value freezes until the next
                    // app contact - an accepted edge case).
                    let cap = min(end, now.addingTimeInterval(4 * 3600))
                    var step = now.addingTimeInterval(
                        60 - now.timeIntervalSince1970.truncatingRemainder(dividingBy: 60))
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
            StudyTodayEntry(date: date, snapshot: raw.map { baked($0, at: date) })
        }
        // Next fixed rebuild point is midnight (zero out the daily value); in between,
        // the app keeps the widget current via slla_reload_widgets.
        var calendar = Calendar.current
        calendar.timeZone = .current
        let nextMidnight = calendar.nextDate(
            after: now, matching: DateComponents(hour: 0, minute: 0, second: 5),
            matchingPolicy: .nextTime) ?? now.addingTimeInterval(6 * 3600)
        completion(Timeline(entries: entries, policy: .after(nextMidnight)))
    }
}

struct StudyTodayWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "StudyLifeToday", provider: StudyTodayProvider()) { entry in
            StudyTodayView(entry: entry)
                .studyPalette()
        }
        .configurationDisplayName("Study progress")
        .description("Today's study time, streak and next session.")
        // accessory* = lock screen widgets (above/below the clock) - same data source,
        // iOS renders them monochrome/vibrant, colors barely matter there.
        .supportedFamilies([.systemSmall, .systemMedium,
                            .accessoryCircular, .accessoryRectangular, .accessoryInline])
    }
}

private struct StudyTodayView: View {
    @Environment(\.widgetFamily) private var family
    @Environment(\.studyPalette) private var palette
    @Environment(\.dynamicTypeSize) private var typeSize
    let entry: StudyTodayEntry

    private var bundle: Bundle { widgetBundle(entry.snapshot) }

    private var isAccessory: Bool {
        family == .accessoryCircular || family == .accessoryRectangular || family == .accessoryInline
    }

    /// The accessibility sizes of Dynamic Type: a home screen card has no room for its secondary rows then.
    private var isLargeText: Bool { typeSize.isAccessibilitySize }

    var body: some View {
        Group {
            if let snapshot = entry.snapshot {
                content(snapshot)
            } else if isAccessory {
                GlyphLabel("✦") { Text(verbatim: "StudyAtrium") }.font(.caption2)
            } else {
                VStack(spacing: 6) {
                    Text(verbatim: "✦").font(.title2).foregroundStyle(palette.accent).decorativeGlyph()
                    Text("Open StudyAtrium\nto load data")
                        .font(.caption)
                        .multilineTextAlignment(.center)
                        .foregroundStyle(palette.muted)
                }
            }
        }
        .environment(\.locale, widgetLocale(entry.snapshot))
        // Lock screen families stay transparent (iOS applies the vibrant look on
        // top itself), only the home screen cards get the app background.
        .widgetBackground(isAccessory ? Color.clear : palette.background)
        // Small + lock screen: the whole tap goes straight to the focus page.
        // Medium keeps the standard tap (app launch) and has the explicit focus button.
        .widgetURL(family == .systemMedium ? nil : WidgetLink.focus)
    }

    @ViewBuilder
    private func content(_ snapshot: StudySnapshot) -> some View {
        switch family {
        case .accessoryCircular:
            // AccessoryWidgetBackground = the semi-transparent system frosted-glass look
            // (same look as e.g. the Snapchat lock screen widget).
            ZStack {
                AccessoryWidgetBackground()
                if let ends = snapshot.activeTimerEnd {
                    VStack(spacing: 0) {
                        Text(timerInterval: Date.now...ends, countsDown: true)
                            .scaledFont(13, weight: .semibold, relativeTo: .footnote, monospacedDigit: true, minimumScaleFactor: 0.6)
                            .multilineTextAlignment(.center)
                        Text(snapshot.timerIsBreak == true ? String(localized: "Break", bundle: bundle) : String(localized: "Focus", bundle: bundle))
                            .scaledFont(9, relativeTo: .caption2, minimumScaleFactor: 0.6)
                    }
                    .statRowAccessibility()
                } else {
                    VStack(spacing: 0) {
                        Text(formatMinutes(snapshot.todayMinutes))
                            .scaledFont(13, weight: .semibold, relativeTo: .footnote, monospacedDigit: true, minimumScaleFactor: 0.7)
                        Text("today").scaledFont(9, relativeTo: .caption2, minimumScaleFactor: 0.6)
                    }
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(spokenStudiedToday(snapshot))
                }
            }
        case .accessoryRectangular:
            ZStack {
                AccessoryWidgetBackground()
                    .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                VStack(alignment: .leading, spacing: 1) {
                    if let ends = snapshot.activeTimerEnd {
                        GlyphLabel("✦", trailing: snapshot.timerIsBreak == true ? "☕" : nil) {
                            Text(snapshot.timerIsBreak == true ? String(localized: "Break", bundle: bundle) : String(localized: "Focus running", bundle: bundle))
                        }
                        .font(.caption2.weight(.semibold))
                        (Text("ends in ") + Text(timerInterval: Date.now...ends, countsDown: true))
                            .font(.caption2.monospacedDigit())
                        Text("\(formatMinutes(snapshot.todayMinutes)) studied today")
                            .font(.caption2)
                            .accessibilityLabel(spokenStudiedToday(snapshot))
                    } else if let title = snapshot.currentTitle, let ends = snapshot.currentEndsAt {
                        // Planned study time is running right now (without a focus timer).
                        GlyphLabel("▶") { Text(title).lineLimit(1).privacySensitive() } // course/session name: redacted on the lock screen
                            .font(.caption2.weight(.semibold))
                        Text("Study time until \(clockLabel(ends))").font(.caption2)
                        Text("\(formatMinutes(snapshot.todayMinutes)) studied today")
                            .font(.caption2)
                            .accessibilityLabel(spokenStudiedToday(snapshot))
                    } else {
                        GlyphLabel("✦") { Text(verbatim: "StudyAtrium") }
                            .font(.caption2.weight(.semibold))
                        Text("\(formatMinutes(snapshot.todayMinutes)) studied today")
                            .font(.caption2)
                            .accessibilityLabel(spokenStudiedToday(snapshot))
                        HStack(spacing: 6) {
                            if snapshot.streakDays > 0 {
                                Label("\(snapshot.streakDays)", systemImage: "flame.fill")
                                    .font(.caption2)
                                    .accessibilityLabel(widgetStreak(snapshot.streakDays, entry.snapshot))
                            }
                            if snapshot.nextTitle != nil {
                                GlyphLabel("→") { Text(nextTimeLabel(snapshot)) }
                                    .font(.caption2)
                                    .statRowAccessibility(label: String(localized: "Next session", bundle: bundle), value: nextTimeLabel(snapshot))
                            }
                        }
                    }
                }
                .padding(.horizontal, 8)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        case .accessoryInline:
            if let ends = snapshot.activeTimerEnd {
                Label {
                    Text(snapshot.timerIsBreak == true ? String(localized: "Break", bundle: bundle) : String(localized: "Focus", bundle: bundle))
                        + Text(" ")
                        + Text(timerInterval: Date.now...ends, countsDown: true)
                } icon: {
                    Image(systemName: "sparkle").decorativeGlyph()
                }
            } else {
                Label {
                    Text(formatMinutes(snapshot.todayMinutes))
                        + (snapshot.streakDays > 0
                           ? Text(" · \(snapshot.streakDays) ") + Text(Image(systemName: "flame.fill"))
                           : Text(""))
                } icon: {
                    Image(systemName: "sparkle").decorativeGlyph()
                }
                .accessibilityLabel(spokenInline(snapshot))
            }
        case .systemMedium:
            HStack(spacing: 16) {
                todayColumn(snapshot)
                Divider().overlay(palette.muted.opacity(0.4))
                VStack(alignment: .leading, spacing: 4) {
                    // "Fokus starten" button: deliberately only opens the focus page
                    // (same semantics as the Siri shortcut), starting happens there.
                    Link(destination: WidgetLink.focus) {
                        HStack(spacing: 6) {
                            Image(systemName: "play.circle.fill").foregroundStyle(palette.accent).decorativeGlyph()
                            Text("Start focus").font(.caption.weight(.semibold)).foregroundStyle(palette.accent)
                        }
                        .padding(.horizontal, 10)
                        .frame(minHeight: AccessibleMetrics.minimumTarget)
                        .background(palette.accentTint, in: Capsule())
                        .contentShape(Capsule())
                    }
                    statRow(icon: "calendar", tint: palette.accent, value: formatMinutes(snapshot.weekMinutes),
                            spokenValue: widgetSpokenDuration(snapshot.weekMinutes, entry.snapshot),
                            label: String(localized: "this week", bundle: bundle))
                    if !isLargeText {
                        statRow(icon: "flame.fill", tint: .orange,
                                value: widgetStreak(snapshot.streakDays, snapshot))
                        if let title = snapshot.currentTitle, let ends = snapshot.currentEndsAt {
                            // Planned study time is running RIGHT NOW - takes precedence over "next session".
                            statRow(icon: "play.circle.fill", tint: palette.accent,
                                    value: String(localized: "until \(clockLabel(ends))", bundle: bundle), label: title)
                                    .privacySensitive()
                        } else if let title = snapshot.nextTitle {
                            statRow(icon: "arrow.right.circle", tint: palette.foreground,
                                    value: nextTimeLabel(snapshot), label: title)
                                    .privacySensitive()
                        }
                    }
                }
                Spacer(minLength: 0)
            }
            .padding(14)
        case .systemSmall:
            // StandBy (iOS 17+, iPhone charging sideways) reuses the systemSmall family -
            // no separate widget kind, just a different rendering when the system tells us
            // it's supplying its own (black, edge-to-edge) background instead of ours.
            if #available(iOS 17.0, *) {
                StandByAwareTodayColumn(snapshot: snapshot)
            } else {
                todayColumn(snapshot)
                    .padding(14)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
            }
        default:
            todayColumn(snapshot)
                .padding(14)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        }
    }

    private func todayColumn(_ snapshot: StudySnapshot) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            VStack(alignment: .leading, spacing: 4) {
                if let ends = snapshot.activeTimerEnd {
                    GlyphLabel("✦", trailing: snapshot.timerIsBreak == true ? "☕" : nil, tint: palette.accent) {
                        Text(snapshot.timerIsBreak == true ? String(localized: "Break", bundle: bundle) : String(localized: "Focus running", bundle: bundle))
                            .foregroundStyle(palette.muted)
                    }
                    .font(.caption)
                    Text(timerInterval: Date.now...ends, countsDown: true)
                        .scaledFont(30, weight: .light, relativeTo: .title, monospacedDigit: true)
                        .foregroundStyle(palette.accent)
                        .studyAccentable()
                    Text("\(formatMinutes(snapshot.todayMinutes)) so far today")
                        .font(.caption2).foregroundStyle(palette.muted)
                        .accessibilityLabel(spokenSoFarToday(snapshot))
                } else {
                    GlyphLabel("✦", tint: palette.accent) {
                        Text("Today").foregroundStyle(palette.muted)
                    }
                    .font(.caption)
                    Text(formatMinutes(snapshot.todayMinutes))
                        .scaledFont(30, weight: .light, relativeTo: .title, monospacedDigit: true, minimumScaleFactor: 0.6)
                        .foregroundStyle(snapshot.todayMinutes > 0 ? palette.accent : palette.muted)
                        .studyAccentable()
                        .spokenDuration(minutes: snapshot.todayMinutes, locale: widgetLocale(entry.snapshot))
                    Text("studied").font(.caption2).foregroundStyle(palette.muted)
                }
            }
            .statRowAccessibility()
            if family == .systemSmall && !isLargeText {
                Spacer(minLength: 2)
                if snapshot.activeTimerEnd == nil,
                   let title = snapshot.currentTitle, let ends = snapshot.currentEndsAt {
                    // Planned study time is running right now - displaces the streak row in the small widget.
                    HStack(spacing: 4) {
                        Image(systemName: "play.circle.fill").font(.caption).foregroundStyle(palette.accent).decorativeGlyph()
                        Text("\(title) · until \(clockLabel(ends))")
                            .font(.caption).foregroundStyle(palette.foreground).lineLimit(1)
                            .privacySensitive()
                    }
                    .statRowAccessibility()
                } else {
                    HStack(spacing: 4) {
                        Image(systemName: "flame.fill")
                            .font(.caption)
                            .foregroundStyle(snapshot.streakDays > 0 ? .orange : palette.muted)
                            .decorativeGlyph()
                        Text(streakLabel(snapshot.streakDays))
                            .font(.caption)
                            .foregroundStyle(palette.foreground)
                            .lineLimit(1)
                            .minimumScaleFactor(0.7)
                    }
                    .statRowAccessibility()
                }
            }
        }
    }

    /// One row of the medium card: the icon is decoration, the rest is read as one element; a duration is
    /// spoken in words (`spokenValue`) instead of as "2:05 h".
    private func statRow(icon: String, tint: Color, value: String, spokenValue: String? = nil, label: String? = nil) -> some View {
        HStack(spacing: 6) {
            Image(systemName: icon).font(.caption).foregroundStyle(tint).frame(width: 16).decorativeGlyph()
            Text(value).font(.caption.weight(.semibold).monospacedDigit()).foregroundStyle(palette.foreground)
                .accessibilityLabel(spokenValue ?? value)
            if let label {
                Text(label).font(.caption).foregroundStyle(palette.muted).lineLimit(1)
            }
        }
        .statRowAccessibility()
    }

    private func formatMinutes(_ minutes: Int) -> String {
        widgetDuration(minutes, bundle: bundle)
    }

    /// "2 hours, 5 minutes studied today": the visible text with the duration in words.
    private func spokenStudiedToday(_ snapshot: StudySnapshot) -> String {
        String(localized: "\(widgetSpokenDuration(snapshot.todayMinutes, entry.snapshot)) studied today", bundle: bundle)
    }

    private func spokenSoFarToday(_ snapshot: StudySnapshot) -> String {
        String(localized: "\(widgetSpokenDuration(snapshot.todayMinutes, entry.snapshot)) so far today", bundle: bundle)
    }

    /// The inline lock screen widget, spoken: the study time of today and the streak.
    private func spokenInline(_ snapshot: StudySnapshot) -> String {
        let studied = spokenStudiedToday(snapshot)
        return snapshot.streakDays > 0 ? "\(studied), \(widgetStreak(snapshot.streakDays, entry.snapshot))" : studied
    }

    private func streakLabel(_ days: Int) -> String {
        widgetDays(days, entry.snapshot)
    }

    private func clockLabel(_ epoch: Double) -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm"
        return formatter.string(from: Date(timeIntervalSince1970: epoch))
    }

    private func nextTimeLabel(_ snapshot: StudySnapshot) -> String {
        guard let starts = snapshot.nextStartsAt else { return "" }
        let date = Date(timeIntervalSince1970: starts)
        let formatter = DateFormatter()
        var calendar = Calendar.current
        calendar.timeZone = .current
        formatter.dateFormat = calendar.isDateInToday(date) ? "HH:mm" : "EE HH:mm"
        formatter.locale = widgetLocale(snapshot)
        return formatter.string(from: date)
    }
}

private extension View {
    /// iOS 17 requires containerBackground for widgets (otherwise a placeholder error message);
    /// on 16.x the API doesn't exist - a normal background suffices there.
    @ViewBuilder
    func widgetBackground(_ color: Color) -> some View {
        if #available(iOS 17.0, *) {
            containerBackground(for: .widget) { color }
        } else {
            background(color)
        }
    }
}

// MARK: - StandBy

/// iOS 17's StandBy (iPhone charging in landscape) displays existing systemSmall widgets
/// full-screen on a system-supplied black background - showsWidgetContainerBackground is
/// false in that case (true on the normal home screen). Bigger/bolder/no-card layout so the
/// widget reads well from a distance, matching how e.g. the built-in Clock/Weather widgets adapt.
@available(iOS 17.0, *)
private struct StandByAwareTodayColumn: View {
    @Environment(\.showsWidgetContainerBackground) private var showsBackground
    @Environment(\.studyPalette) private var palette
    @Environment(\.dynamicTypeSize) private var typeSize
    let snapshot: StudySnapshot

    private var bundle: Bundle { widgetBundle(snapshot) }
    private var locale: Locale { widgetLocale(snapshot) }

    var body: some View {
        if showsBackground {
            homeScreenContent
        } else {
            // StandBy draws on black in either appearance: the dark palette, not the one of the home screen.
            StandByTodayView(snapshot: snapshot)
                .studyPalette(fixed: .dark)
        }
    }

    private var homeScreenContent: some View {
        VStack(alignment: .leading, spacing: 4) {
            VStack(alignment: .leading, spacing: 4) {
                GlyphLabel("✦", tint: palette.accent) {
                    Text("Today").foregroundStyle(palette.muted)
                }
                .font(.caption)
                Text(formatMinutesStatic(snapshot.todayMinutes))
                    .scaledFont(30, weight: .light, relativeTo: .title, monospacedDigit: true, minimumScaleFactor: 0.6)
                    .foregroundStyle(snapshot.todayMinutes > 0 ? palette.accent : palette.muted)
                    .studyAccentable()
                    .spokenDuration(minutes: snapshot.todayMinutes, locale: locale)
                Text("studied").font(.caption2).foregroundStyle(palette.muted)
            }
            .statRowAccessibility()
            if !typeSize.isAccessibilitySize {
                Spacer(minLength: 2)
                HStack(spacing: 4) {
                    Image(systemName: "flame.fill")
                        .font(.caption)
                        .foregroundStyle(snapshot.streakDays > 0 ? .orange : palette.muted)
                        .decorativeGlyph()
                    Text(widgetDays(snapshot.streakDays, snapshot))
                        .font(.caption).foregroundStyle(palette.foreground)
                        .lineLimit(1)
                        .minimumScaleFactor(0.7)
                }
                .statRowAccessibility()
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }

    private func formatMinutesStatic(_ minutes: Int) -> String {
        widgetDuration(minutes, bundle: bundle)
    }
}

/// The StandBy layout of the small card: bigger and without a card, on the system's black.
@available(iOS 17.0, *)
private struct StandByTodayView: View {
    @Environment(\.studyPalette) private var palette
    let snapshot: StudySnapshot

    private var bundle: Bundle { widgetBundle(snapshot) }
    private var locale: Locale { widgetLocale(snapshot) }

    var body: some View {
        VStack(spacing: 6) {
            Text(formatMinutesStatic(snapshot.todayMinutes))
                .scaledFont(56, weight: .light, relativeTo: .largeTitle, monospacedDigit: true)
                .foregroundStyle(palette.foreground)
                .spokenDuration(minutes: snapshot.todayMinutes, locale: locale)
            HStack(spacing: 8) {
                Text("studied today").font(.callout).foregroundStyle(palette.muted)
                if snapshot.streakDays > 0 {
                    Label("\(snapshot.streakDays)", systemImage: "flame.fill")
                        .font(.callout).foregroundStyle(.orange)
                        .accessibilityLabel(widgetStreak(snapshot.streakDays, snapshot))
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func formatMinutesStatic(_ minutes: Int) -> String {
        widgetDuration(minutes, bundle: bundle)
    }
}

// MARK: - Course progress widget

/// Second home screen widget: overall ECTS completion + the most-studied active courses.
/// Same snapshot file/reload path as StudyTodayWidget (HomeWidgetSnapshot.cs writes both
/// widgets' data in one JSON), just a different kind/view onto it.
struct CourseProgressProvider: TimelineProvider {
    func placeholder(in context: Context) -> StudyTodayEntry {
        StudyTodayEntry(date: .now, snapshot: StudySnapshot(
            day: localDayString(.now), todayMinutes: 0, weekMinutes: 0, streakDays: 0,
            ectsEarned: 42, ectsTotal: 180,
            courses: [CourseHours(name: "Analysis", color: "#cc785c", hours: 12.5)]))
    }

    func getSnapshot(in context: Context, completion: @escaping (StudyTodayEntry) -> Void) {
        let now = Date()
        completion(StudyTodayEntry(date: now, snapshot: loadSnapshot(now: now)))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<StudyTodayEntry>) -> Void) {
        let now = Date()
        // Course hours/ECTS only change when the app is open (a completed session/settings
        // change) - the app's own slla_reload_widgets call after every HomeWidgetSnapshot
        // update keeps this current, no per-minute rebuild needed like the countdown widget.
        var calendar = Calendar.current
        calendar.timeZone = .current
        let nextMidnight = calendar.nextDate(
            after: now, matching: DateComponents(hour: 0, minute: 0, second: 5),
            matchingPolicy: .nextTime) ?? now.addingTimeInterval(6 * 3600)
        completion(Timeline(
            entries: [StudyTodayEntry(date: now, snapshot: loadSnapshot(now: now))],
            policy: .after(nextMidnight)))
    }
}

struct CourseProgressWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "StudyLifeCourses", provider: CourseProgressProvider()) { entry in
            CourseProgressView(entry: entry)
                .studyPalette()
        }
        .configurationDisplayName("Course progress")
        .description("ECTS progress and most-studied courses.")
        .supportedFamilies([.systemMedium, .systemLarge])
    }
}

private struct CourseProgressView: View {
    @Environment(\.widgetFamily) private var family
    @Environment(\.studyPalette) private var palette
    @Environment(\.dynamicTypeSize) private var typeSize
    let entry: StudyTodayEntry

    private var locale: Locale { widgetLocale(entry.snapshot) }
    private var bundle: Bundle { widgetBundle(entry.snapshot) }

    var body: some View {
        Group {
            if let snapshot = entry.snapshot, let total = snapshot.ectsTotal, total > 0 {
                content(snapshot, total: total)
            } else {
                VStack(spacing: 6) {
                    Text(verbatim: "✦").font(.title2).foregroundStyle(palette.accent).decorativeGlyph()
                    Text("Open StudyAtrium\nto load data")
                        .font(.caption)
                        .multilineTextAlignment(.center)
                        .foregroundStyle(palette.muted)
                }
            }
        }
        .environment(\.locale, locale)
        .widgetBackground(palette.background)
        // The whole card opens the course list (medium and large alike; the card has no buttons).
        .widgetURL(WidgetLink.courses)
    }

    @ViewBuilder
    private func content(_ snapshot: StudySnapshot, total: Double) -> some View {
        let earned = snapshot.ectsEarned ?? 0
        // Fewer rows when the text is at an accessibility size: the card keeps its height.
        let maxCourses = typeSize.isAccessibilitySize ? 1 : (family == .systemLarge ? 4 : 2)
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .firstTextBaseline) {
                Text("Course progress").font(.caption.weight(.semibold)).foregroundStyle(palette.muted)
                Spacer()
                Text("\(ectsLabel(earned)) / \(ectsLabel(total)) ECTS")
                    .font(.caption.weight(.semibold).monospacedDigit())
                    .foregroundStyle(palette.foreground)
                    .minimumScaleFactor(0.7)
                    .lineLimit(1)
            }
            .statRowAccessibility()
            ProgressView(value: earned, total: total)
                .progressViewStyle(.linear)
                .tint(palette.accent)
                .studyAccentable()
                .labeledProgress(String(localized: "Course progress", bundle: bundle))
            if let courses = snapshot.courses, !courses.isEmpty {
                VStack(alignment: .leading, spacing: 6) {
                    ForEach(courses.prefix(maxCourses), id: \.name) { course in
                        courseRow(course, maxHours: courses.map(\.hours).max() ?? 1)
                    }
                }
            } else {
                Spacer(minLength: 0)
                Text("No active courses with study time yet")
                    .font(.caption2).foregroundStyle(palette.muted)
            }
            Spacer(minLength: 0)
        }
        .padding(14)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }

    private func courseRow(_ course: CourseHours, maxHours: Double) -> some View {
        HStack(spacing: 8) {
            Circle().fill(StudyPalette.courseColor(course.color)).frame(width: 8, height: 8).decorativeGlyph()
            Text(course.name).font(.caption2).foregroundStyle(palette.foreground).lineLimit(1)
                .privacySensitive()
            Spacer(minLength: 4)
            GeometryReader { geo in
                RoundedRectangle(cornerRadius: 2)
                    .fill(StudyPalette.courseColor(course.color).opacity(0.9))
                    .frame(width: geo.size.width * max(0.06, course.hours / max(maxHours, 1)))
                    .frame(maxHeight: .infinity)
            }
            .frame(width: 60, height: 6)
            .decorativeGlyph()
            // Own width, never wrapped or cut: "243.4 h" is wider than the 38 pt this used to reserve.
            // The course name (lineLimit 1) gives way instead.
            Text(hoursLabel(course.hours))
                .font(.caption2.monospacedDigit())
                .foregroundStyle(palette.muted)
                .lineLimit(1)
                .fixedSize(horizontal: true, vertical: false)
                .accessibilityLabel(SpokenDuration.string(hours: course.hours, locale: locale))
        }
        .statRowAccessibility()
    }

    private func ectsLabel(_ value: Double) -> String {
        value.rounded() == value ? String(format: "%.0f", value) : String(format: "%.1f", value)
    }

    private func hoursLabel(_ hours: Double) -> String {
        let value = String(format: "%.1f", locale: locale, hours)
        return String(localized: "\(value) h", bundle: bundle)
    }
}

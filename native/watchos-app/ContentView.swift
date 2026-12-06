import SwiftUI

// Colours, scaled type, glyph handling and the spoken forms come from
// native/shared/AccessiblePresentation.swift (compiled into this target by project.yml).

struct ContentView: View {
    @EnvironmentObject private var session: WatchSessionDelegate
    @Environment(\.studyPalette) private var palette
    // Always-On (wrist lowered): dim/declutter instead of the full interactive layout -
    // Text(timerInterval:) already renders correctly on its own in this state, the rest of
    // the chrome (buttons, secondary stats) doesn't need to stay visible or vibrant.
    @Environment(\.isLuminanceReduced) private var isLuminanceReduced
    // The week ring grows with the text size, up to what a watch face has room for.
    @ScaledMetric(relativeTo: .caption2) private var ringSize: CGFloat = 34

    private var baked: WatchSnapshot? {
        session.snapshot.map { bakedWatchSnapshot($0, at: .now) }
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 6) {
                    if let snapshot = baked {
                        if isLuminanceReduced {
                            alwaysOnContent(snapshot)
                        } else {
                            content(snapshot)
                        }
                    } else {
                        VStack(spacing: 4) {
                            Text(verbatim: "✦").font(.title2).foregroundStyle(palette.accent).decorativeGlyph()
                            Text("Open StudyAtrium\non your iPhone")
                                .font(.caption2)
                                .multilineTextAlignment(.center)
                        }
                    }
                }
                .padding(.horizontal, 4)
            }
        }
        // Triggered by a genuine session-complete signal (sessionCompletedAt), never by a
        // plain pause/stop - see StudyLifeWatchApp.swift's didReceiveApplicationContext.
        .sheet(isPresented: $session.showRatingPrompt) {
            RatingPromptView()
        }
    }

    /// Minimal always-on variant: just the primary stat, no buttons/colors that would look
    /// odd dimmed and static for extended periods.
    @ViewBuilder
    private func alwaysOnContent(_ snapshot: WatchSnapshot) -> some View {
        if let ends = snapshot.activeTimerEnd {
            VStack(alignment: .leading, spacing: 2) {
                Text(snapshot.timerIsBreak == true ? String(localized: "Break") : String(localized: "Focus"))
                    .font(.caption).foregroundStyle(.secondary)
                Text(timerInterval: Date.now...ends, countsDown: true)
                    .scaledFont(26, weight: .light, relativeTo: .title2, monospacedDigit: true)
            }
            .statRowAccessibility()
        } else {
            VStack(alignment: .leading, spacing: 2) {
                Text("Today").font(.caption).foregroundStyle(.secondary)
                Text(ShownDuration.string(minutes: snapshot.todayMinutes))
                    .scaledFont(26, weight: .light, relativeTo: .title2, monospacedDigit: true)
                    .spokenDuration(minutes: snapshot.todayMinutes)
            }
            .statRowAccessibility()
        }
    }

    @ViewBuilder
    private func content(_ snapshot: WatchSnapshot) -> some View {
        if let ends = snapshot.activeTimerEnd {
            VStack(alignment: .leading, spacing: 2) {
                GlyphLabel("✦", tint: palette.accent) {
                    Text(snapshot.timerIsBreak == true ? String(localized: "Break") : String(localized: "Focus running"))
                        .foregroundStyle(.secondary)
                }
                .font(.caption)
                Text(timerInterval: Date.now...ends, countsDown: true)
                    .scaledFont(26, weight: .light, relativeTo: .title2, monospacedDigit: true)
                    .foregroundStyle(palette.accent)
                    .studyAccentable()
            }
            .statRowAccessibility()
        } else {
            VStack(alignment: .leading, spacing: 2) {
                GlyphLabel("✦", tint: palette.accent) {
                    Text("Today").foregroundStyle(.secondary)
                }
                .font(.caption)
                Text(ShownDuration.string(minutes: snapshot.todayMinutes))
                    .scaledFont(26, weight: .light, relativeTo: .title2, monospacedDigit: true)
                    .foregroundStyle(snapshot.todayMinutes > 0 ? palette.accent : .secondary)
                    .studyAccentable()
                    .spokenDuration(minutes: snapshot.todayMinutes)
            }
            .statRowAccessibility()
        }

        HStack(spacing: 4) {
            Image(systemName: "flame.fill")
                .foregroundStyle(snapshot.streakDays > 0 ? .orange : .secondary)
                .decorativeGlyph()
            Text(snapshot.streakDays == 1 ? String(localized: "1 day streak") : String(localized: "\(snapshot.streakDays) days in a row"))
        }
        .font(.caption)
        .statRowAccessibility()

        // Relays to the phone's TimerService (WatchTimerCoordinator.cs) - never runs a timer
        // on the Watch itself, see docs/plan. The snapshot only ever tells us "running" or
        // "not currently known to be running" (HomeWidgetSnapshot omits paused state
        // entirely) - "Start" is therefore a best-effort tap that silently no-ops on the
        // phone if no mode is loaded there, same guard TimerService.Start() already has.
        HStack(spacing: 8) {
            Button {
                sendTimerCommand(snapshot.activeTimerEnd != nil ? .pause : .start)
            } label: {
                Label(snapshot.activeTimerEnd != nil ? String(localized: "Pause") : String(localized: "Start"),
                      systemImage: snapshot.activeTimerEnd != nil ? "pause.fill" : "play.fill")
            }
            .tint(palette.accent)
            // Double Tap (Series 9+/Ultra 2+): pinch thumb-to-index without touching the
            // screen triggers whichever control carries .primaryAction - makes this button
            // the Double Tap target regardless of scroll position.
            .handGestureShortcut(.primaryAction)

            if let modes = snapshot.modes, !modes.isEmpty {
                NavigationLink(destination: ModePickerView(modes: modes)) {
                    Label(String(localized: "Mode"), systemImage: "list.bullet")
                        .labeledIconButton(tint: .primary)
                }
            }
        }

        HStack(spacing: 14) {
            if let goal = snapshot.weeklyGoalMinutes, goal > 0 {
                let ring = WeekRingState(weekMinutes: snapshot.weekMinutes, goalMinutes: goal)
                Gauge(value: ring.fill) {
                    // Named, not EmptyView: the circular style shows no label, VoiceOver still says it.
                    Text("Week")
                } currentValueLabel: {
                    // Goal reached or exceeded: a checkmark instead of a ">100%" number.
                    if ring.goalReached {
                        Image(systemName: "checkmark").font(.caption2.weight(.bold))
                    } else {
                        Text("\(ring.percent)%").font(.caption2).lineLimit(1).minimumScaleFactor(0.5)
                    }
                }
                .gaugeStyle(.accessoryCircularCapacity)
                .tint(palette.accent)
                .frame(width: min(ringSize, 60), height: min(ringSize, 60))
                .padding(.trailing, 2)
                .labeledProgress(
                    String(localized: "Week"),
                    value: ring.goalReached ? String(localized: "Weekly goal reached") : "\(ring.percent)%")
            }
            VStack(alignment: .leading, spacing: 2) {
                Text("Week").font(.caption2).foregroundStyle(.secondary)
                Text(ShownDuration.string(minutes: snapshot.weekMinutes)).font(.caption2)
                    .spokenDuration(minutes: snapshot.weekMinutes)
            }
            .statRowAccessibility()
        }
        .padding(.vertical, 2)

        // The store screenshot ends after the week row: below it the lines would be cut off by the screen edge.
        if storeScreenshotRun {
            EmptyView()
        } else if let title = snapshot.currentTitle, let ends = snapshot.currentEndsAt {
            Divider()
            GlyphLabel("▶") { Text(title).lineLimit(1) }
                .font(.caption2.weight(.semibold))
            Text("until \(clockLabel(ends))").font(.caption2).foregroundStyle(.secondary)
        } else if let title = snapshot.nextTitle {
            Divider()
            GlyphLabel("→") { Text(title).lineLimit(1) }
                .font(.caption2)
        }

        if !storeScreenshotRun, let recent = snapshot.recentSessions, !recent.isEmpty {
            Divider()
            Text("Recent").font(.caption2).foregroundStyle(.secondary)
            ForEach(recent) { entry in
                HStack {
                    Text(entry.title).font(.caption2).lineLimit(1)
                    Spacer(minLength: 4)
                    Text(ShownDuration.string(minutes: entry.minutes)).font(.caption2).foregroundStyle(.secondary)
                        .spokenDuration(minutes: entry.minutes)
                }
                .statRowAccessibility()
            }
        }

        // "Auswertung": scrolled to directly, not behind a button - weekly plan, 7-day chart,
        // ECTS progress, top courses, all-time total.
        if !storeScreenshotRun {
            Divider()
            StatsSection(snapshot: snapshot)
        }
    }

    private func clockLabel(_ epoch: Double) -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm"
        return formatter.string(from: Date(timeIntervalSince1970: epoch))
    }
}

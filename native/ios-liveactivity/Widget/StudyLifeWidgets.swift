import ActivityKit
import SwiftUI
import WidgetKit

// Lock screen/Dynamic Island UI of the focus timer. Colours, scaled type, the labelled icon buttons and
// the spoken forms come from native/shared/AccessiblePresentation.swift (the palette is the app's dark one:
// #0e0e0f background, #CC785C accent, #e8e6e0 text). The card and the Dynamic Island stay dark in the light
// appearance too (their background tint is fixed); the home screen widgets follow the appearance.

@main
struct StudyLifeWidgetBundle: WidgetBundle {
    var body: some Widget {
        StudyLifeTimerLiveActivity()
        UpcomingSessionLiveActivity()
        StudyTodayWidget()
        CourseProgressWidget()
    }
}

private extension View {
    /// The expanded island's leading region starts flush under the island's top curve, which clipped the
    /// ascenders of the first text line. The inset keeps that line inside the region on every device.
    func expandedLeadingInset() -> some View {
        padding(.top, 6)
    }
}

struct UpcomingSessionLiveActivity: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: UpcomingSessionActivityAttributes.self) { context in
            UpcomingSessionLockScreenView(title: context.attributes.title, state: context.state, isStale: context.isStale)
                .studyPalette(fixed: .dark)
                .activityBackgroundTint(StudyPalette.standard(.dark).background)
                .activitySystemActionForegroundColor(StudyPalette.standard(.dark).accent)
                .widgetURL(WidgetLink.focus)
        } dynamicIsland: { context in
            DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    PaletteScope { p in
                        VStack(alignment: .leading, spacing: 2) {
                            Text("Next session").font(.caption).foregroundStyle(p.muted)
                            Text(context.attributes.title).font(.headline).foregroundStyle(p.foreground).lineLimit(1)
                                .privacySensitive()
                        }
                        .expandedLeadingInset()
                    }
                }
                DynamicIslandExpandedRegion(.trailing) {
                    PaletteScope { p in
                        Text(timerInterval: Date.now...max(Date.now, context.state.startsAt), countsDown: true)
                            .font(.title2.monospacedDigit())
                            .minimumScaleFactor(0.6)
                            .foregroundStyle(p.accent)
                            .multilineTextAlignment(.trailing)
                    }
                }
            } compactLeading: {
                PaletteScope { p in
                    Image(systemName: "clock").foregroundStyle(p.accent)
                        .accessibilityLabel(Text("Next session"))
                }
            } compactTrailing: {
                PaletteScope { p in
                    Text(timerInterval: Date.now...max(Date.now, context.state.startsAt), countsDown: true)
                        .font(.caption2.monospacedDigit())
                        .minimumScaleFactor(0.7)
                        .foregroundStyle(p.accent)
                        .frame(maxWidth: 52)
                }
            } minimal: {
                PaletteScope { p in
                    Image(systemName: "clock").foregroundStyle(p.accent)
                        .accessibilityLabel(Text("Next session"))
                }
            }
            .widgetURL(WidgetLink.focus)
        }
    }
}

private struct UpcomingSessionLockScreenView: View {
    @Environment(\.studyPalette) private var palette
    let title: String
    let state: UpcomingSessionActivityAttributes.ContentState
    var isStale: Bool = false

    var body: some View {
        HStack(alignment: .center) {
            VStack(alignment: .leading, spacing: 4) {
                GlyphLabel("✦", tint: palette.accent, spacing: 6) {
                    Text("Next session").foregroundStyle(palette.muted)
                }
                .font(.caption)
                Text(title).font(.headline).foregroundStyle(palette.foreground).lineLimit(2)
                    .privacySensitive() // course name: redacted while the device is locked
            }
            Spacer()
            if isStale {
                Text("Now").scaledFont(24, weight: .light, relativeTo: .title).foregroundStyle(palette.muted)
            } else {
                Text(timerInterval: Date.now...max(Date.now, state.startsAt), countsDown: true)
                    .scaledFont(32, weight: .light, relativeTo: .largeTitle, monospacedDigit: true)
                    .foregroundStyle(palette.accent)
                    .multilineTextAlignment(.trailing)
            }
        }
        .padding(16)
    }
}

struct StudyLifeTimerLiveActivity: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: TimerActivityAttributes.self) { context in
            // A tap on the card (outside its buttons) opens the focus page; so does the Dynamic Island.
            LockScreenView(title: context.attributes.title, state: context.state, isStale: context.isStale)
                .studyPalette(fixed: .dark)
                .activityBackgroundTint(StudyPalette.standard(.dark).background)
                .activitySystemActionForegroundColor(StudyPalette.standard(.dark).accent)
                .widgetURL(WidgetLink.focus)
        } dynamicIsland: { context in
            DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    PaletteScope { p in
                        VStack(alignment: .leading, spacing: 2) {
                            Text(context.attributes.title)
                                .font(.caption)
                                .foregroundStyle(p.muted)
                                .lineLimit(1)
                                .privacySensitive()
                            Text(phaseLabel(context.state))
                                .font(.headline)
                                .foregroundStyle(p.foreground)
                        }
                        .expandedLeadingInset()
                    }
                }
                DynamicIslandExpandedRegion(.trailing) {
                    PaletteScope { p in
                        CountdownText(state: context.state)
                            .font(.title2.monospacedDigit())
                            .minimumScaleFactor(0.6)
                            .foregroundStyle(p.accent)
                    }
                }
                DynamicIslandExpandedRegion(.bottom) {
                    PaletteScope { p in
                        HStack {
                            Text(roundLabel(context.state))
                                .font(.caption)
                                .foregroundStyle(p.muted)
                            Spacer()
                            if #available(iOS 17.0, *) {
                                Button(intent: StudyLifeTimerResetIntent()) {
                                    Label(String(localized: "Reset focus timer"), systemImage: "arrow.counterclockwise")
                                        .font(.body)
                                        .labeledIconButton(tint: p.muted)
                                }
                                .buttonStyle(.plain)
                                Button(intent: StudyLifeTimerToggleIntent()) {
                                    Label(toggleTitle(context.state), systemImage: toggleSymbol(context.state))
                                        .font(.body)
                                        .labeledIconButton(tint: p.accent)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            } compactLeading: {
                // Mini progress ring instead of a static icon - fills on its own.
                PaletteScope { p in
                    PhaseProgress(state: context.state)
                        .progressViewStyle(.circular)
                        .tint(p.accent)
                        .frame(width: 20, height: 20)
                }
            } compactTrailing: {
                PaletteScope { p in
                    CountdownText(state: context.state)
                        .font(.caption.monospacedDigit())
                        .minimumScaleFactor(0.7)
                        .foregroundStyle(p.accent)
                        .frame(maxWidth: 52)
                }
            } minimal: {
                PaletteScope { p in
                    Image(systemName: context.state.isBreak ? "cup.and.saucer.fill" : "timer")
                        .foregroundStyle(p.accent)
                        .accessibilityLabel(phaseLabel(context.state))
                }
            }
            .widgetURL(WidgetLink.focus)
        }
    }
}

/// Progress of the running phase: while the timer is running, ProgressView(timerInterval:)
/// fills on its own (like the countdown text); when paused it shows the frozen state.
private struct PhaseProgress: View {
    let state: TimerActivityAttributes.ContentState

    var body: some View {
        let total = max(1, state.phaseTotalSeconds)
        if state.isPaused {
            ProgressView(value: Double(total - max(0, min(total, state.secondsLeft))), total: Double(total))
                .labeledProgress(phaseLabel(state))
        } else {
            let start = state.endsAt.addingTimeInterval(-Double(total))
            ProgressView(timerInterval: start...max(start, state.endsAt), countsDown: false)
                .labelsHidden()
                .labeledProgress(phaseLabel(state))
        }
    }
}

private struct LockScreenView: View {
    @Environment(\.studyPalette) private var palette
    let title: String
    let state: TimerActivityAttributes.ContentState
    var isStale: Bool = false

    var body: some View {
        VStack(spacing: 10) {
        HStack(alignment: .center) {
            VStack(alignment: .leading, spacing: 4) {
                GlyphLabel("✦", tint: palette.accent, spacing: 6) {
                    Text(title)
                        .foregroundStyle(palette.muted)
                        .lineLimit(1)
                        .privacySensitive() // course name: redacted while the device is locked
                }
                .font(.caption)
                HStack(spacing: 4) {
                    Text(isStale ? String(localized: "Phase over — open app") : phaseLabel(state))
                        .font(.headline)
                        .foregroundStyle(isStale ? palette.muted : palette.foreground)
                    if state.isBreak && !state.isPaused && !isStale {
                        Image(systemName: "cup.and.saucer.fill")
                            .font(.subheadline)
                            .foregroundStyle(palette.accent)
                            .decorativeGlyph()
                    }
                }
                Text(roundLabel(state))
                    .font(.caption2)
                    .foregroundStyle(palette.muted)
            }
            Spacer()
            if isStale {
                Image(systemName: "checkmark")
                    .font(.largeTitle.weight(.light))
                    .foregroundStyle(palette.muted)
                    .decorativeGlyph()
            } else {
                // Pause/resume directly on the card (iOS 17+; below that, display only).
                if #available(iOS 17.0, *) {
                    Button(intent: StudyLifeTimerResetIntent()) {
                        Label(String(localized: "Reset focus timer"), systemImage: "arrow.counterclockwise")
                            .font(.title3)
                            .labeledIconButton(tint: palette.muted, fill: palette.muted.opacity(0.18))
                    }
                    .buttonStyle(.plain)
                    Button(intent: StudyLifeTimerToggleIntent()) {
                        Label(toggleTitle(state), systemImage: toggleSymbol(state))
                            .font(.title3)
                            .labeledIconButton(tint: palette.accent, fill: palette.accent.opacity(0.18))
                    }
                    .buttonStyle(.plain)
                }
                CountdownText(state: state)
                    .scaledFont(40, weight: .light, relativeTo: .largeTitle, monospacedDigit: true)
                    .foregroundStyle(state.isPaused ? palette.muted : palette.accent)
            }
        }
        if !isStale {
            PhaseProgress(state: state)
                .progressViewStyle(.linear)
                .tint(state.isPaused ? palette.muted : palette.accent)
        }
        }
        .padding(16)
    }
}

/// While the timer is running, Text(timerInterval:) counts down on its own without updates;
/// when paused it statically shows the frozen remainder.
private struct CountdownText: View {
    let state: TimerActivityAttributes.ContentState

    var body: some View {
        if state.isPaused {
            Text(staticRemaining)
        } else {
            Text(timerInterval: Date.now...max(Date.now, state.endsAt), countsDown: true)
                .multilineTextAlignment(.trailing)
        }
    }

    private var staticRemaining: String { formatRemaining(seconds: state.secondsLeft) }
}

/// The frozen remainder of a paused timer, in the same shape Text(timerInterval:) uses while it runs: m:ss below an hour,
/// h:mm:ss from one hour on ("1:59:55", not "119:55").
func formatRemaining(seconds: Int) -> String {
    let total = max(0, seconds)
    if total >= 3600 {
        return String(format: "%d:%02d:%02d", total / 3600, (total % 3600) / 60, total % 60)
    }
    return String(format: "%d:%02d", total / 60, total % 60)
}

private func phaseLabel(_ state: TimerActivityAttributes.ContentState) -> String {
    if state.isPaused { return String(localized: "Paused") }
    return state.isBreak ? String(localized: "Break") : String(localized: "Focus")
}

private func roundLabel(_ state: TimerActivityAttributes.ContentState) -> String {
    String(localized: "Round \(state.round) of \(state.totalRounds)")
}

/// What the pause/resume button does next, as its spoken name ("Pause timer" while running).
private func toggleTitle(_ state: TimerActivityAttributes.ContentState) -> String {
    state.isPaused ? String(localized: "Resume timer") : String(localized: "Pause timer")
}

private func toggleSymbol(_ state: TimerActivityAttributes.ContentState) -> String {
    state.isPaused ? "play.fill" : "pause.fill"
}

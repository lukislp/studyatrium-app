import SwiftUI
import WidgetKit

// The one place for how the native surfaces PRESENT themselves to assistive technology and to people
// with low vision: the Live Activity, the home and lock screen widgets, the watch app and the watch
// complications compile this very file (native/ios-signing/project.yml), and `swift test --package-path
// native/shared` runs its pure parts. Views only call what is here; they carry no colour values, no
// fixed font sizes and no glyphs inside localised strings of their own.
//
//   * StudyPalette          colours in the light and the dark appearance: text at 4.5:1 or better, an
//                           Increase Contrast variant and one for the tinted / clear / vibrant rendering modes
//   * decorativeGlyph()     glyphs and emoji are not read aloud
//   * GlyphLabel            a glyph beside a text, the glyph hidden from VoiceOver
//   * labeledIconButton     icon-only controls: spoken name, 44 pt target
//   * scaledFont            Dynamic Type for the sizes the system text styles do not give
//   * statRowAccessibility  one spoken element per row
//   * labeledProgress       a name (and a value) for progress indicators
//   * SpokenDuration        "2 hours, 5 minutes" instead of "2:05 h"
//   * ShownDuration         the compact, localised duration text of the watch
//   * postAccessibilityAnnouncement

// MARK: - Palette

/// One colour of the palette in the light and the dark appearance, as plain numbers (0xRRGGBB).
struct StudyColorPair: Equatable {
    let light: UInt32
    let dark: UInt32

    func value(for scheme: ColorScheme) -> UInt32 {
        scheme == .dark ? dark : light
    }
}

/// The colour values of the palette, each one named light/dark pair, so that scripts/apple can check their
/// contrast ratios in both appearances without running Swift. The light values are the client's light theme
/// (css/base.css: --bg, --text, --text2, --accent-text-l), the dark ones its dark theme.
enum StudyColorValue {
    static let background = StudyColorPair(light: 0xF4F2EE, dark: 0x0E0E0F)
    static let foreground = StudyColorPair(light: 0x1A1916, dark: 0xE8E6E0)
    /// Accent text, numerals and the progress bar: 5.2:1 (light) and 5.9:1 (dark) on `background`.
    static let accent = StudyColorPair(light: 0x935642, dark: 0xCC785C)
    /// Muted text on `background`: 6.4:1 (light) and 5.8:1 (dark; the former #6b6965 was 3.5:1).
    static let muted = StudyColorPair(light: 0x5A5752, dark: 0x8F8C86)
    /// The fill behind the "Start focus" button: the accent text on it keeps 4.5:1 in both appearances (dark: the
    /// accent at 15 percent over the card, the same #2a1e1b as the Android widget).
    static let accentTint = StudyColorPair(light: 0xECE6E0, dark: 0x2A1E1B)
    /// Increase Contrast: 10:1 (light) and 9:1 (dark). The dark value also serves the tinted / clear modes.
    static let mutedIncreased = StudyColorPair(light: 0x3D3B37, dark: 0xB5B2AC)
    static let foregroundIncreased = StudyColorPair(light: 0x000000, dark: 0xFFFFFF)
    /// Accent for Increase Contrast (7:1 or more), and in its dark value for the tinted / vibrant modes, where
    /// only the luminance survives.
    static let accentLifted = StudyColorPair(light: 0x6E3D2F, dark: 0xE9A18B)
}

extension Color {
    fileprivate init(rgb value: UInt32) {
        self.init(
            red: Double((value >> 16) & 0xFF) / 255,
            green: Double((value >> 8) & 0xFF) / 255,
            blue: Double(value & 0xFF) / 255)
    }

    fileprivate init(_ pair: StudyColorPair, _ scheme: ColorScheme) {
        self.init(rgb: pair.value(for: scheme))
    }
}

struct StudyPalette: Equatable {
    var accent: Color
    var accentTint: Color
    var background: Color
    var foreground: Color
    var muted: Color
    /// False in the tinted, clear and vibrant modes, where the system recolours everything that is not
    /// marked with `studyAccentable()`.
    var isFullColor: Bool

    /// The app's colours in the light or the dark appearance.
    static func standard(_ scheme: ColorScheme) -> StudyPalette {
        StudyPalette(
            accent: Color(StudyColorValue.accent, scheme),
            accentTint: Color(StudyColorValue.accentTint, scheme),
            background: Color(StudyColorValue.background, scheme),
            foreground: Color(StudyColorValue.foreground, scheme),
            muted: Color(StudyColorValue.muted, scheme),
            isFullColor: true)
    }

    static func increasedContrast(_ scheme: ColorScheme) -> StudyPalette {
        StudyPalette(
            accent: Color(StudyColorValue.accentLifted, scheme),
            accentTint: Color(StudyColorValue.accentTint, scheme),
            background: Color(StudyColorValue.background, scheme),
            foreground: Color(StudyColorValue.foregroundIncreased, scheme),
            muted: Color(StudyColorValue.mutedIncreased, scheme),
            isFullColor: true)
    }

    /// Tinted, clear and vibrant: the system keeps the luminance of a colour and replaces its hue, so the
    /// hierarchy has to live in luminance. Muted text is as light as under Increase Contrast, the
    /// accent is lifted, the background is the system's. The same in both appearances (the system draws these
    /// modes on its own backdrop).
    static let recoloured = StudyPalette(
        accent: Color(StudyColorValue.accentLifted, .dark),
        accentTint: Color(StudyColorValue.accentLifted, .dark).opacity(0.15),
        background: .clear,
        foreground: Color(StudyColorValue.foregroundIncreased, .dark),
        muted: Color(StudyColorValue.mutedIncreased, .dark),
        isFullColor: false)

    static func resolve(contrast: ColorSchemeContrast, renderingMode: WidgetRenderingMode,
                        colorScheme: ColorScheme) -> StudyPalette {
        if renderingMode != .fullColor { return .recoloured }
        return contrast == .increased ? .increasedContrast(colorScheme) : .standard(colorScheme)
    }

    /// "#rrggbb" (as written by CourseCatalog and the settings UI) as a colour; the colour of a course is data,
    /// not part of the palette.
    static func courseColor(_ hex: String) -> Color {
        var value: UInt64 = 0
        Scanner(string: hex.trimmingCharacters(in: CharacterSet(charactersIn: "#"))).scanHexInt64(&value)
        return Color(rgb: UInt32(truncatingIfNeeded: value))
    }
}

private struct StudyPaletteKey: EnvironmentKey {
    static let defaultValue = StudyPalette.standard(.dark)
}

extension EnvironmentValues {
    var studyPalette: StudyPalette {
        get { self[StudyPaletteKey.self] }
        set { self[StudyPaletteKey.self] = newValue }
    }
}

private struct StudyPaletteModifier: ViewModifier {
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.widgetRenderingMode) private var renderingMode
    @Environment(\.colorScheme) private var colorScheme
    let fixedScheme: ColorScheme?

    func body(content: Content) -> some View {
        content.environment(
            \.studyPalette,
            StudyPalette.resolve(contrast: contrast, renderingMode: renderingMode,
                                 colorScheme: fixedScheme ?? colorScheme))
    }
}

/// For places that cannot declare an `@Environment` themselves (the closures of a Dynamic Island): hands
/// the resolved palette to its content. The Dynamic Island is always dark, so the palette is the dark one.
struct PaletteScope<Content: View>: View {
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.widgetRenderingMode) private var renderingMode
    private let content: (StudyPalette) -> Content

    init(@ViewBuilder content: @escaping (StudyPalette) -> Content) {
        self.content = content
    }

    var body: some View {
        content(StudyPalette.resolve(contrast: contrast, renderingMode: renderingMode, colorScheme: .dark))
    }
}

extension View {
    /// Resolves the palette for the appearance (light or dark), the contrast setting and the widget rendering mode
    /// of this place; the root view of every widget, Live Activity card and watch screen calls it once.
    /// `fixed` pins the appearance where the background is not ours to follow it: the Live Activity card keeps its
    /// dark background tint, StandBy draws on black.
    func studyPalette(fixed scheme: ColorScheme? = nil) -> some View {
        modifier(StudyPaletteModifier(fixedScheme: scheme))
    }

    /// Marks what takes the tint in the tinted and clear modes (the elements of the accent colour).
    func studyAccentable() -> some View {
        widgetAccentable()
    }
}

// MARK: - Glyphs

extension View {
    /// Glyphs, emoji and decorative symbols are not read aloud ("four-pointed star", "hot beverage").
    func decorativeGlyph() -> some View {
        accessibilityHidden(true)
    }
}

/// A glyph (and optionally one after the text) beside a text. The glyph lives here, in the view, not in
/// the localised string, so every language says the same words and VoiceOver reads only them.
struct GlyphLabel<Title: View>: View {
    let glyph: String
    var trailingGlyph: String?
    var tint: Color?
    var spacing: CGFloat
    private let title: Title

    init(_ glyph: String, trailing trailingGlyph: String? = nil, tint: Color? = nil, spacing: CGFloat = 4,
         @ViewBuilder title: () -> Title) {
        self.glyph = glyph
        self.trailingGlyph = trailingGlyph
        self.tint = tint
        self.spacing = spacing
        self.title = title()
    }

    var body: some View {
        HStack(spacing: spacing) {
            Text(verbatim: glyph).foregroundStyle(tint ?? Color.primary).decorativeGlyph()
            title
            if let trailingGlyph {
                Text(verbatim: trailingGlyph).decorativeGlyph()
            }
        }
    }
}

// MARK: - Icon-only controls

enum AccessibleMetrics {
    /// The smallest touch target (Apple's Human Interface Guidelines).
    static let minimumTarget: CGFloat = 44
}

extension View {
    /// At least 44 x 44 pt to hit, whatever the drawn size.
    func minimumTapTarget() -> some View {
        frame(minWidth: AccessibleMetrics.minimumTarget, minHeight: AccessibleMetrics.minimumTarget)
            .contentShape(Rectangle())
    }

    /// The look of an icon-only control: `Label(title, systemImage:)` shown as its icon, so the title is what
    /// VoiceOver and Voice Control say; a target of at least 44 pt; an optional round background.
    ///
    ///     Button(intent: ...) { Label(String(localized: "Pause timer"), systemImage: "pause.fill") }
    ///         .buttonStyle(.plain).labeledIconButton(tint: palette.accent)
    func labeledIconButton(tint: Color, fill: Color? = nil) -> some View {
        labelStyle(.iconOnly)
            .foregroundStyle(tint)
            .minimumTapTarget()
            .background {
                if let fill {
                    Circle().fill(fill).frame(minWidth: AccessibleMetrics.minimumTarget,
                                              minHeight: AccessibleMetrics.minimumTarget)
                }
            }
    }
}

// MARK: - Scaled type

private struct ScaledFontModifier: ViewModifier {
    @ScaledMetric private var size: CGFloat
    private let weight: Font.Weight
    private let monospacedDigit: Bool
    private let minimumScale: CGFloat

    init(size: CGFloat, weight: Font.Weight, style: Font.TextStyle, monospacedDigit: Bool, minimumScale: CGFloat) {
        _size = ScaledMetric(wrappedValue: size, relativeTo: style)
        self.weight = weight
        self.monospacedDigit = monospacedDigit
        self.minimumScale = minimumScale
    }

    func body(content: Content) -> some View {
        let font = Font.system(size: size, weight: weight)
        content
            .font(monospacedDigit ? font.monospacedDigit() : font)
            .lineLimit(1)
            .minimumScaleFactor(minimumScale)
    }
}

extension View {
    /// A font of `size` points at the default text size that grows with Dynamic Type like `style` does, for
    /// the large light numerals the text styles have no equivalent for. One line that shrinks to
    /// `minimumScaleFactor` before it is clipped; the widgets are tight at the largest sizes.
    func scaledFont(_ size: CGFloat, weight: Font.Weight = .regular, relativeTo style: Font.TextStyle = .body,
                    monospacedDigit: Bool = false, minimumScaleFactor: CGFloat = 0.5) -> some View {
        modifier(ScaledFontModifier(size: size, weight: weight, style: style, monospacedDigit: monospacedDigit,
                                    minimumScale: minimumScaleFactor))
    }
}

// MARK: - Rows and progress

extension View {
    /// A row of icon, value and label is one spoken element ("This week, 9 hours"), not three. `label` and
    /// `value` replace what the children would say when their text is not what should be spoken (a
    /// duration shown as "2:05 h").
    @ViewBuilder
    func statRowAccessibility(label: String? = nil, value: String? = nil) -> some View {
        let combined = accessibilityElement(children: .combine)
        switch (label, value) {
        case let (label?, value?):
            combined.accessibilityLabel(label).accessibilityValue(value)
        case let (label?, nil):
            combined.accessibilityLabel(label)
        case let (nil, value?):
            combined.accessibilityValue(value)
        case (nil, nil):
            combined
        }
    }

    /// A progress indicator with a name, and a spoken value when the one it derives itself ("40 percent")
    /// does not say enough ("12 of 180 ECTS").
    @ViewBuilder
    func labeledProgress(_ label: String, value: String? = nil) -> some View {
        if let value {
            accessibilityLabel(label).accessibilityValue(value)
        } else {
            accessibilityLabel(label)
        }
    }

    /// Speaks a duration shown as "2:05 h" or "1.5 h" in full words.
    func spokenDuration(minutes: Int, locale: Locale = .current) -> some View {
        accessibilityLabel(SpokenDuration.string(minutes: minutes, locale: locale))
    }
}

// MARK: - Durations

/// The one place that turns minutes into a duration text through Foundation, in the language of `locale`
/// (the system supplies the unit words and their order, so no unit is hard-coded or in a string table).
private func formatDuration(minutes: Int, locale: Locale, style: DateComponentsFormatter.UnitsStyle) -> String {
    let total = max(0, minutes)
    var calendar = Calendar(identifier: .gregorian)
    calendar.locale = locale
    let formatter = DateComponentsFormatter()
    formatter.calendar = calendar
    formatter.unitsStyle = style
    formatter.allowedUnits = total >= 60 ? [.hour, .minute] : [.minute]
    formatter.zeroFormattingBehavior = total > 0 ? .dropAll : []
    return formatter.string(from: TimeInterval(total) * 60) ?? "\(total)"
}

/// The one formatter for durations that are spoken: "2 hours, 5 minutes", in the language of `locale`.
enum SpokenDuration {
    static func string(minutes: Int, locale: Locale = .current) -> String {
        formatDuration(minutes: minutes, locale: locale, style: .full)
    }

    /// Hours with a fraction (12.5), rounded to whole minutes.
    static func string(hours: Double, locale: Locale = .current) -> String {
        string(minutes: Int((max(0, hours) * 60).rounded()), locale: locale)
    }
}

/// The one formatter for durations that are shown in little room (watch app, complications): the
/// abbreviated units of the system, "2h 5m" in English, "2 Std. 5 Min." in German. VoiceOver gets
/// `SpokenDuration` instead.
enum ShownDuration {
    static func string(minutes: Int, locale: Locale = .current) -> String {
        formatDuration(minutes: minutes, locale: locale, style: .abbreviated)
    }

    /// Hours with a fraction (12.5), rounded to whole minutes.
    static func string(hours: Double, locale: Locale = .current) -> String {
        string(minutes: Int((max(0, hours) * 60).rounded()), locale: locale)
    }
}
// MARK: - Announcements

/// Speaks `text` through VoiceOver now (a phase change on the watch, where there is no sound the user can
/// be sure to hear). Nothing happens before iOS 17 and watchOS 10, and when VoiceOver is off.
func postAccessibilityAnnouncement(_ text: String) {
    if #available(iOS 17.0, watchOS 10.0, macOS 14.0, *) {
        AccessibilityNotification.Announcement(text).post()
    }
}

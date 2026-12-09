import SwiftUI
import XCTest
@testable import AccessiblePresentation

/// The spoken form of a duration ("2 hours, 5 minutes") that replaces the shown "2:05 h" for VoiceOver.
final class SpokenDurationTests: XCTestCase {
    private let english = Locale(identifier: "en_US")
    private let german = Locale(identifier: "de_DE")

    func testMinutesBelowAnHourAreSpokenAsMinutes() {
        XCTAssertEqual(SpokenDuration.string(minutes: 45, locale: english), "45 minutes")
        XCTAssertEqual(SpokenDuration.string(minutes: 1, locale: english), "1 minute")
    }

    func testAnHourAndMoreAreSpokenInWordsNotAsAClockTime() {
        XCTAssertEqual(SpokenDuration.string(minutes: 125, locale: english), "2 hours, 5 minutes")
        XCTAssertEqual(SpokenDuration.string(minutes: 60, locale: english), "1 hour")
        XCTAssertEqual(SpokenDuration.string(minutes: 120, locale: english), "2 hours")
    }

    func testNothingStudiedIsSpokenAsZeroMinutes() {
        XCTAssertEqual(SpokenDuration.string(minutes: 0, locale: english), "0 minutes")
        XCTAssertEqual(SpokenDuration.string(minutes: -5, locale: english), "0 minutes")
    }

    func testTheWordsFollowTheLocale() {
        XCTAssertEqual(SpokenDuration.string(minutes: 125, locale: german), "2 Stunden und 5 Minuten")
        XCTAssertEqual(SpokenDuration.string(minutes: 45, locale: german), "45 Minuten")
    }

    func testHoursWithAFractionAreRoundedToWholeMinutes() {
        XCTAssertEqual(SpokenDuration.string(hours: 12.5, locale: english), "12 hours, 30 minutes")
        XCTAssertEqual(SpokenDuration.string(hours: 0.5, locale: english), "30 minutes")
        XCTAssertEqual(SpokenDuration.string(hours: 1.0, locale: english), "1 hour")
    }
}

/// The compact duration of the watch app and the complications: the units come from the system for the
/// language, never from a hard-coded "h" / "min".
final class ShownDurationTests: XCTestCase {
    private func shown(_ minutes: Int, _ id: String) -> String {
        ShownDuration.string(minutes: minutes, locale: Locale(identifier: id))
    }

    func testEnglishIsCompactAndKeepsBothParts() {
        let text = shown(125, "en_US")
        XCTAssertTrue(text.contains("2") && text.contains("5"), text)
        XCTAssertTrue(text.contains("h") && text.contains("m"), text)
        XCTAssertFalse(text.contains(":"), "no clock time: \(text)")
    }

    func testGermanUsesTheSystemAbbreviations() {
        // The system abbreviates German durations as "2h 5min" (not "Std."/"Min.").
        let text = shown(125, "de_DE")
        XCTAssertTrue(text.contains("2") && text.contains("5"), text)
        XCTAssertTrue(text.contains("h") && text.contains("min"), text)
        XCTAssertTrue(shown(45, "de_DE").contains("min"), shown(45, "de_DE"))
        XCTAssertFalse(text.contains(":"), "no clock time: \(text)")
    }

    func testFrenchUsesHAndMin() {
        let text = shown(125, "fr_FR")
        XCTAssertTrue(text.contains("h") && text.contains("min"), text)
    }

    func testSimplifiedChineseUsesChineseUnits() {
        let text = shown(125, "zh-Hans")
        XCTAssertTrue(text.unicodeScalars.contains { (0x4E00...0x9FFF).contains($0.value) }, text)
        XCTAssertFalse(text.lowercased().contains("min"), text)
    }

    func testTheLongLanguagesStayShort() {
        for id in ["fi_FI", "hu_HU", "el_GR", "de_DE", "fr_FR", "ru_RU"] {
            let text = shown(125, id)
            XCTAssertTrue(text.contains("2") && text.contains("5"), "\(id): \(text)")
            XCTAssertLessThanOrEqual(text.count, 18, "\(id): \(text)")
        }
    }

    func testAWholeHourDropsTheMinutesAndNothingIsZeroMinutes() {
        XCTAssertFalse(shown(120, "en_US").contains("0"), shown(120, "en_US"))
        XCTAssertTrue(shown(0, "en_US").contains("0"))
        XCTAssertEqual(shown(-5, "en_US"), shown(0, "en_US"))
    }

    func testHoursWithAFractionAreRoundedToWholeMinutes() {
        XCTAssertEqual(ShownDuration.string(hours: 12.5, locale: Locale(identifier: "en_US")), shown(750, "en_US"))
    }

    func testTheShownTextIsNotTheSpokenText() {
        let english = Locale(identifier: "en_US")
        XCTAssertNotEqual(ShownDuration.string(minutes: 125, locale: english), SpokenDuration.string(minutes: 125, locale: english))
    }
}
/// The palette's numbers: every text keeps its contrast on the background, in the light and the dark appearance.
final class StudyPaletteTests: XCTestCase {
    private let schemes: [ColorScheme] = [.light, .dark]

    private func luminance(_ rgb: UInt32) -> Double {
        func channel(_ shift: UInt32) -> Double {
            let value = Double((rgb >> shift) & 0xFF) / 255
            return value <= 0.03928 ? value / 12.92 : pow((value + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)
    }

    private func contrast(_ a: UInt32, _ b: UInt32) -> Double {
        let (hi, lo) = (max(luminance(a), luminance(b)), min(luminance(a), luminance(b)))
        return (hi + 0.05) / (lo + 0.05)
    }

    private func contrast(_ a: StudyColorPair, _ b: StudyColorPair, _ scheme: ColorScheme) -> Double {
        contrast(a.value(for: scheme), b.value(for: scheme))
    }

    func testMutedTextIsReadableOnTheBackground() {
        for scheme in schemes {
            XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.muted, StudyColorValue.background, scheme), 4.5, "\(scheme)")
        }
    }

    func testIncreasedContrastIsClearlyStronger() {
        for scheme in schemes {
            XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.mutedIncreased, StudyColorValue.background, scheme), 7, "\(scheme)")
            XCTAssertGreaterThan(
                contrast(StudyColorValue.mutedIncreased, StudyColorValue.background, scheme),
                contrast(StudyColorValue.muted, StudyColorValue.background, scheme), "\(scheme)")
        }
    }

    func testTheAccentIsReadableAsTextInEveryMode() {
        for scheme in schemes {
            XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.accent, StudyColorValue.background, scheme), 4.5, "\(scheme)")
            XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.accentLifted, StudyColorValue.background, scheme), 4.5, "\(scheme)")
            XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.accent, StudyColorValue.accentTint, scheme), 4.5, "\(scheme)")
        }
    }

    func testThePaletteFollowsTheAppearance() {
        XCTAssertNotEqual(StudyPalette.standard(.light), StudyPalette.standard(.dark))
        XCTAssertNotEqual(StudyPalette.increasedContrast(.light), StudyPalette.increasedContrast(.dark))
        for scheme in schemes {
            XCTAssertEqual(StudyPalette.resolve(contrast: .standard, renderingMode: .fullColor, colorScheme: scheme),
                           .standard(scheme))
        }
    }

    func testOnlyTheFullColorModeIsFullColor() {
        XCTAssertFalse(StudyPalette.recoloured.isFullColor)
        for scheme in schemes {
            XCTAssertTrue(StudyPalette.standard(scheme).isFullColor)
            XCTAssertTrue(StudyPalette.increasedContrast(scheme).isFullColor)
        }
    }

    func testIncreasedContrastIsOnlyForTheFullColorMode() {
        for scheme in schemes {
            XCTAssertEqual(StudyPalette.resolve(contrast: .increased, renderingMode: .fullColor, colorScheme: scheme),
                           .increasedContrast(scheme))
            XCTAssertEqual(StudyPalette.resolve(contrast: .standard, renderingMode: .accented, colorScheme: scheme),
                           .recoloured)
            XCTAssertEqual(StudyPalette.resolve(contrast: .increased, renderingMode: .vibrant, colorScheme: scheme),
                           .recoloured)
        }
    }
}

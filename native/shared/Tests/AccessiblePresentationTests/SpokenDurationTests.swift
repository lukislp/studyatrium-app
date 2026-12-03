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

/// The palette's numbers: the muted text keeps its contrast on the background.
final class StudyPaletteTests: XCTestCase {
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

    func testMutedTextIsReadableOnTheBackground() {
        XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.muted, StudyColorValue.background), 4.5)
    }

    func testIncreasedContrastIsClearlyStronger() {
        XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.mutedIncreased, StudyColorValue.background), 7)
        XCTAssertGreaterThan(
            contrast(StudyColorValue.mutedIncreased, StudyColorValue.background),
            contrast(StudyColorValue.muted, StudyColorValue.background))
    }

    func testTheAccentIsReadableAsTextInEveryMode() {
        XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.accent, StudyColorValue.background), 4.5)
        XCTAssertGreaterThanOrEqual(contrast(StudyColorValue.accentLifted, StudyColorValue.background), 4.5)
    }

    func testOnlyTheFullColorModeIsFullColor() {
        XCTAssertFalse(StudyPalette.recoloured.isFullColor)
        XCTAssertTrue(StudyPalette.standard.isFullColor)
        XCTAssertTrue(StudyPalette.increasedContrast.isFullColor)
    }

    func testIncreasedContrastIsOnlyForTheFullColorMode() {
        XCTAssertEqual(StudyPalette.resolve(contrast: .increased, renderingMode: .fullColor), .increasedContrast)
        XCTAssertEqual(StudyPalette.resolve(contrast: .standard, renderingMode: .fullColor), .standard)
        XCTAssertEqual(StudyPalette.resolve(contrast: .standard, renderingMode: .accented), .recoloured)
        XCTAssertEqual(StudyPalette.resolve(contrast: .increased, renderingMode: .vibrant), .recoloured)
    }
}

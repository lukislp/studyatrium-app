import Foundation
import XCTest
@testable import StudySnapshot

/// The snapshot reader against the fixture the C# tests check the writer with
/// (tests/StudyLife.App.Core.Tests/Fixtures/widget-snapshot.json), so both sides agree on one file.
final class StudySnapshotStoreTests: XCTestCase {
    /// This file is native/shared/Tests/StudySnapshotTests/StudySnapshotStoreTests.swift: five levels up
    /// is the root of the repository.
    static let fixture: URL = {
        var root = URL(fileURLWithPath: #filePath)
        for _ in 0..<5 {
            root.deleteLastPathComponent()
        }
        return root
            .appendingPathComponent("tests")
            .appendingPathComponent("StudyLife.App.Core.Tests")
            .appendingPathComponent("Fixtures")
            .appendingPathComponent("widget-snapshot.json")
    }()

    /// A fixed time zone, so the day boundaries do not depend on the Mac running the tests.
    static let calendar: Calendar = {
        var calendar = StudySnapshotStore.calendar
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        return calendar
    }()

    private func fixtureBytes() throws -> Data {
        try Data(contentsOf: Self.fixture)
    }

    private func raw() throws -> StudySnapshot {
        try JSONDecoder().decode(StudySnapshot.self, from: fixtureBytes())
    }

    /// Local noon of a yyyy-MM-dd day in the test calendar.
    private func noon(_ day: String) throws -> Date {
        let start = try XCTUnwrap(StudySnapshotStore.dayFormatter(Self.calendar).date(from: day))
        return start.addingTimeInterval(12 * 3600)
    }

    func testTheFixtureDecodesWithEveryCounter() throws {
        let snapshot = try raw()
        XCTAssertEqual(snapshot.day, "2026-12-02")
        XCTAssertEqual(snapshot.todayMinutes, 95)
        XCTAssertEqual(snapshot.weekMinutes, 260)
        XCTAssertEqual(snapshot.streakDays, 12)
        XCTAssertEqual(snapshot.language, "de")
        XCTAssertEqual(snapshot.courses?.first?.name, "Analysis")
    }

    func testTheFourCountersAreRequired() {
        let missingStreak = Data(#"{"day":"2026-12-02","todayMinutes":1,"weekMinutes":2}"#.utf8)
        XCTAssertNil(StudySnapshotStore.decode(missingStreak, now: Date()))
    }

    func testOnlyTheCountersAreRequired() {
        let minimal = Data(#"{"day":"2026-12-02","todayMinutes":1,"weekMinutes":2,"streakDays":3}"#.utf8)
        XCTAssertEqual(StudySnapshotStore.decode(minimal, now: Date())?.streakDays, 3)
    }

    func testNoSnapshotFromGarbage() {
        XCTAssertNil(StudySnapshotStore.decode(Data("not json".utf8), now: Date()))
    }

    func testTheSameDayKeepsEveryCounter() throws {
        let snapshot = try raw().rolledOver(to: noon("2026-12-02"), calendar: Self.calendar)
        XCTAssertEqual(snapshot.todayMinutes, 95)
        XCTAssertEqual(snapshot.weekMinutes, 260)
        XCTAssertEqual(snapshot.streakDays, 12)
    }

    func testALaterDayOfTheSameWeekClearsTodayOnly() throws {
        // 2026-12-02 is a Wednesday; Sunday 2026-12-06 still belongs to its ISO week.
        let snapshot = try raw().rolledOver(to: noon("2026-12-06"), calendar: Self.calendar)
        XCTAssertEqual(snapshot.todayMinutes, 0)
        XCTAssertEqual(snapshot.weekMinutes, 260)
        XCTAssertEqual(snapshot.streakDays, 12)
    }

    func testTheNextMondayClearsTheWeekToo() throws {
        let snapshot = try raw().rolledOver(to: noon("2026-12-07"), calendar: Self.calendar)
        XCTAssertEqual(snapshot.todayMinutes, 0)
        XCTAssertEqual(snapshot.weekMinutes, 0)
        XCTAssertEqual(snapshot.streakDays, 12, "the streak is never rolled over on read")
    }

    func testAnUnreadableDayLeavesTheCountersAlone() throws {
        var snapshot = try raw()
        snapshot.day = "02.12.2026"
        let rolled = try snapshot.rolledOver(to: noon("2026-12-07"), calendar: Self.calendar)
        XCTAssertEqual(rolled.todayMinutes, 95)
        XCTAssertEqual(rolled.weekMinutes, 260)
    }

    func testTheDayStringIsTheFormatTheAppWrites() throws {
        let date = try noon("2026-12-02")
        XCTAssertEqual(StudySnapshotStore.dayFormatter(Self.calendar).string(from: date), "2026-12-02")
    }

    func testTheContainerAndFileNameMatchTheApp() {
        XCTAssertEqual(StudySnapshotStore.appGroupId, "group.app.studylife.mobile")
        XCTAssertEqual(StudySnapshotStore.fileName, "widget-snapshot.json")
    }
}

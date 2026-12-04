import XCTest
@testable import OpenInAppIntents

/// What the registered .NET callback received, in order. A C function pointer cannot capture, so it
/// writes into this global.
private var received: [String] = []
private let recordDestination: @convention(c) (UnsafePointer<CChar>?) -> Void = { pointer in
    received.append(pointer.map { String(cString: $0) } ?? "<nil>")
}

/// The hand-over from the Siri extension to the app: StudyLifeOpenFocusShortcutIntent (extension) returns
/// StudyLifeOpenFocusInAppIntent, the system runs it in the app, and its destination reaches .NET whether
/// .NET has booted yet (warm start) or not (cold start).
final class OpenInAppIntentsTests: XCTestCase {
    override func setUp() {
        super.setUp()
        StudyLifeNavigationHub.handler = nil
        StudyLifeNavigationHub.pendingDestination = nil
        received = []
    }

    func testColdStartKeepsTheDestinationUntilDotNetRegisters() {
        StudyLifeNavigationHub.request("focus")
        XCTAssertEqual(received, [])

        StudyLifeNavigationHub.register(recordDestination)
        XCTAssertEqual(received, ["focus"])
        XCTAssertNil(StudyLifeNavigationHub.pendingDestination)
    }

    func testTheKeptDestinationIsDeliveredOnlyOnce() {
        StudyLifeNavigationHub.request("focus")
        StudyLifeNavigationHub.register(recordDestination)
        StudyLifeNavigationHub.register(recordDestination)
        XCTAssertEqual(received, ["focus"])
    }

    func testOnlyTheLatestKeptDestinationCounts() {
        StudyLifeNavigationHub.request("calendar")
        StudyLifeNavigationHub.request("focus")
        StudyLifeNavigationHub.register(recordDestination)
        XCTAssertEqual(received, ["focus"])
    }

    func testWarmStartDeliversRightAway() {
        StudyLifeNavigationHub.register(recordDestination)
        StudyLifeNavigationHub.request("focus")
        StudyLifeNavigationHub.request("focus")
        XCTAssertEqual(received, ["focus", "focus"])
        XCTAssertNil(StudyLifeNavigationHub.pendingDestination)
    }

    func testUnregisteringKeepsTheNextRequest() {
        StudyLifeNavigationHub.register(recordDestination)
        StudyLifeNavigationHub.register(nil)
        StudyLifeNavigationHub.request("focus")
        XCTAssertEqual(received, [])
        XCTAssertEqual(StudyLifeNavigationHub.pendingDestination, "focus")
    }

    func testTheFocusIntentOpensTheAppAndHandsOverTheFocusPage() async throws {
        // The destination name the C# core knows (AppNavigationRequest.Focus -> "/focus").
        XCTAssertEqual(StudyLifeOpenFocusInAppIntent.destination, "focus")
        XCTAssertTrue(StudyLifeOpenFocusInAppIntent.openAppWhenRun)
        // Only the extension's shortcut hands over to it; it is not a Shortcuts action of its own.
        XCTAssertFalse(StudyLifeOpenFocusInAppIntent.isDiscoverable)

        StudyLifeNavigationHub.register(recordDestination)
        _ = try await StudyLifeOpenFocusInAppIntent().perform()
        XCTAssertEqual(received, ["focus"])
    }
}

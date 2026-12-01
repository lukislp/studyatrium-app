import Foundation
import XCTest
@testable import RelayContent

/// The `b64` of the contract (relay.v1, section 1). The cases mirror
/// tests/StudyLife.App.Core.Tests/Relay/StrictBase64UrlTests.cs.
final class StrictBase64UrlTests: XCTestCase {
    func testOtherCharactersLengthsAndTrailingBitsAreRefused() {
        let refused = [
            "=", "AA==", "AAA=", "AA+A", "AA/A", "AA A", "AAAA\r\n", "AAAA\t", "A", "AAAAA", "AB", "AAB", "A\u{C4}",
            "AAAA\n", " AAAA", "AA\u{0}A", "AAA\u{E9}", "AA.A", "AA,A",
        ]

        for text in refused {
            XCTAssertNil(StrictBase64Url.decode(text), text.debugDescription)
        }
    }

    func testEveryLengthRoundTrips() throws {
        var generator = SystemRandomNumberGenerator()
        for length in 0...64 {
            let bytes = (0..<length).map { _ in UInt8.random(in: 0...255, using: &generator) }
            let text = base64Url(Data(bytes))

            XCTAssertFalse(text.contains("="))
            XCTAssertEqual(StrictBase64Url.decode(text), bytes, "length \(length)")
        }
    }

    func testTheWholeAlphabetIsDecoded() {
        let alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_"

        XCTAssertEqual(StrictBase64Url.decode(alphabet).map { base64Url(Data($0)) }, alphabet)
        XCTAssertEqual(StrictBase64Url.decode(""), [])
        XCTAssertEqual(StrictBase64Url.decode("AAAA"), [0, 0, 0])
        XCTAssertEqual(StrictBase64Url.decode("AA"), [0])
        XCTAssertEqual(StrictBase64Url.decode("AAA"), [0, 0])
        XCTAssertEqual(StrictBase64Url.decode("_w"), [0xFF])
        XCTAssertEqual(StrictBase64Url.decode("__8"), [0xFF, 0xFF])
    }

    func testTheServerIdsOfTheVectorsDecodeToThirtyTwoBytes() throws {
        let keys = try Vectors.load("keys.json")
        for server in ["server_a", "server_b"] {
            let fields = try XCTUnwrap(keys[server] as? [String: Any], server)
            let publicKey = try XCTUnwrap(fields["public_b64"] as? String, server)
            let serverId = try XCTUnwrap(fields["server_id"] as? String, server)

            XCTAssertEqual(StrictBase64Url.decode(publicKey)?.count, 32, server)
            XCTAssertEqual(StrictBase64Url.decode(serverId)?.count, 32, server)
            XCTAssertEqual(StrictBase64Url.decode(publicKey).map { base64Url(Data($0)) }, publicKey, server)
        }
    }
}

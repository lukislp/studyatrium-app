import Foundation
import XCTest
@testable import RelayContent

/// The value the app stores in the keychain and the extension reads (see ContentKeyStorage):
/// 0x01, one byte N, N bytes key id, 32 bytes key.
final class ContentKeyTests: XCTestCase {
    private static let key = [UInt8](repeating: 0xA5, count: 32)

    private func stored(version: UInt8 = 0x01, keyId: [UInt8], declaredLength: Int? = nil, key: [UInt8] = ContentKeyTests.key) -> [UInt8] {
        [version, UInt8(declaredLength ?? keyId.count)] + keyId + key
    }

    func testTheStorageConstantsAreTheOnesOfTheStorageContract() {
        XCTAssertEqual(ContentKeyStorage.service, "app.studylife.mobile.relay")
        XCTAssertEqual(ContentKeyStorage.account, "content-key")
        XCTAssertEqual(ContentKeyStorage.accessGroup, "group.app.studylife.mobile")
        XCTAssertEqual(ContentKeyStorage.formatVersion, 0x01)
    }

    func testAStoredValueIsReadAsKeyIdAndKey() throws {
        let key = try XCTUnwrap(ContentKey(stored: stored(keyId: Array("c1".utf8))))

        XCTAssertEqual(key.keyId, "c1")
        XCTAssertEqual(key.key, Self.key)
    }

    func testAKeyIdOfEveryAllowedLengthAndCharacterIsRead() throws {
        let alphabet = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-".utf8)
        for length in 1...32 {
            let keyId = Array(alphabet[(length - 1)..<(2 * length - 1)])
            let key = try XCTUnwrap(ContentKey(stored: stored(keyId: keyId)), "length \(length)")

            XCTAssertEqual(Array(key.keyId.utf8), keyId)
            XCTAssertEqual(key.key, Self.key)
        }
        // The app's usual choice: b64 of 16 random bytes, 22 characters.
        XCTAssertEqual(ContentKey(stored: stored(keyId: Array("NSjm9jdBGmHpPHmC2NbhCg".utf8)))?.keyId, "NSjm9jdBGmHpPHmC2NbhCg")
    }

    func testAStoredKeyOpensTheContentSealedWithIt() throws {
        let short = try XCTUnwrap(try ContentVector.all("encrypt").first { $0.name == "short" })
        let value = [0x01, UInt8(short.kid.utf8.count)] + Array(short.kid.utf8) + short.keyBytes
        let key = try XCTUnwrap(ContentKey(stored: value))

        XCTAssertEqual(AlertContent.open(e: short.e, kid: short.kid, key: key, appId: short.appId)?.title, "Hello")
    }

    func testAnotherFormatVersionIsNoKey() {
        for version: UInt8 in [0x00, 0x02, 0x31, 0xFF] {
            XCTAssertNil(ContentKey(stored: stored(version: version, keyId: Array("c1".utf8))), "version \(version)")
        }
    }

    func testAWrongLengthIsNoKey() {
        let keyId = Array("c1".utf8)
        let malformed: [String: [UInt8]] = [
            "empty": [],
            "version only": [0x01],
            "no key id and no key": [0x01, 0x02],
            "key id of length 0": stored(keyId: []),
            "key id of length 0, a byte more": stored(keyId: Array("c".utf8), declaredLength: 0),
            "key id of length 33": stored(keyId: [UInt8](repeating: 0x63, count: 33)),
            "declared longer than present": stored(keyId: keyId, declaredLength: 3),
            "declared shorter than present": stored(keyId: keyId, declaredLength: 1),
            "declared length 255": stored(keyId: keyId, declaredLength: 255),
            "key of 31 bytes": stored(keyId: keyId, key: [UInt8](repeating: 0xA5, count: 31)),
            "key of 33 bytes": stored(keyId: keyId, key: [UInt8](repeating: 0xA5, count: 33)),
            "key of 16 bytes": stored(keyId: keyId, key: [UInt8](repeating: 0xA5, count: 16)),
            "no key": stored(keyId: keyId, key: []),
            "the key alone": Self.key,
        ]

        for (name, value) in malformed {
            XCTAssertNil(ContentKey(stored: value), name)
        }
    }

    func testAKeyIdOfAnotherSyntaxIsNoKey() {
        let malformed: [[UInt8]] = [
            Array("c 1".utf8), Array("c.1".utf8), Array("c+1".utf8), Array("c/1".utf8), Array("c=".utf8),
            Array("c\n".utf8), [0x63, 0x00], [0x63, 0x7F], [0x63, 0x80], [0xC3, 0xA4], [0xE2, 0x84, 0xAA],
        ]

        for keyId in malformed {
            XCTAssertNil(ContentKey(stored: stored(keyId: keyId)), hexText(keyId))
        }
    }

    func testAKeyIsMadeFromAKeyIdAndThirtyTwoBytesOnly() {
        XCTAssertNotNil(ContentKey(keyId: "c1", key: Self.key))
        XCTAssertNotNil(ContentKey(keyId: String(repeating: "a", count: 32), key: Self.key))

        XCTAssertNil(ContentKey(keyId: "", key: Self.key))
        XCTAssertNil(ContentKey(keyId: String(repeating: "a", count: 33), key: Self.key))
        XCTAssertNil(ContentKey(keyId: "c.1", key: Self.key))
        XCTAssertNil(ContentKey(keyId: "\u{212A}", key: Self.key))
        XCTAssertNil(ContentKey(keyId: "c1", key: [UInt8](repeating: 0xA5, count: 31)))
        XCTAssertNil(ContentKey(keyId: "c1", key: [UInt8](repeating: 0xA5, count: 33)))
        XCTAssertNil(ContentKey(keyId: "c1", key: []))
    }

    func testAKeyNeverDescribesItsBytes() throws {
        let key = try XCTUnwrap(ContentKey(keyId: "c1", key: Self.key))
        var dumped = ""
        dump(key, to: &dumped)

        for text in [String(describing: key), String(reflecting: key), "\(key)", dumped] {
            XCTAssertFalse(text.contains("165"), text)
            XCTAssertFalse(text.lowercased().contains("a5"), text)
        }
        XCTAssertTrue(Mirror(reflecting: key).children.isEmpty)
    }
}

import CryptoKit
import Foundation
import XCTest
@testable import RelayContent

/// The pinned copy of the push relay's contract vectors. There is one copy in this repository,
/// under tests/StudyLife.App.Core.Tests/Relay/Vectors (see SOURCE.json there); these tests read
/// those very files instead of a second copy. The files are ordinary JSON and are read with the
/// ordinary reader; the strict one is what the tests examine.
enum Vectors {
    /// This file is native/ios-push/Tests/RelayContentTests/Vectors.swift: five levels up is the
    /// root of the repository.
    static let folder: URL = {
        var root = URL(fileURLWithPath: #filePath)
        for _ in 0..<5 {
            root.deleteLastPathComponent()
        }
        return root
            .appendingPathComponent("tests")
            .appendingPathComponent("StudyLife.App.Core.Tests")
            .appendingPathComponent("Relay")
            .appendingPathComponent("Vectors")
    }()

    static func bytes(_ file: String) throws -> Data {
        try Data(contentsOf: folder.appendingPathComponent(file))
    }

    static func load(_ file: String) throws -> [String: Any] {
        let document = try JSONSerialization.jsonObject(with: bytes(file))
        return try XCTUnwrap(document as? [String: Any], "\(file) is no JSON object")
    }

    static func cases(_ file: String, _ list: String) throws -> [[String: Any]] {
        try XCTUnwrap(load(file)[list] as? [[String: Any]], "\(file) has no list \(list)")
    }

    /// The test content key of keys.json (TEST ONLY: derived from a public label).
    static func contentKeyBytes() throws -> [UInt8] {
        hex(try XCTUnwrap(load("keys.json")["content_key_hex"] as? String))
    }
}

/// One case of content.json.
struct ContentVector {
    let name: String
    let keyBytes: [UInt8]
    let appId: String
    let type: String
    let kid: String
    let e: String
    let plaintextJSON: String?
    let paddedLength: Int?

    static func all(_ list: String) throws -> [ContentVector] {
        try Vectors.cases("content.json", list).map { fields in
            ContentVector(
                name: try text(fields, "name"),
                keyBytes: hex(try text(fields, "key_hex")),
                appId: try text(fields, "app_id"),
                type: try text(fields, "type"),
                kid: try text(fields, "kid"),
                e: try text(fields, "e"),
                plaintextJSON: fields["plaintext_json"] as? String,
                paddedLength: fields["padded_length"] as? Int)
        }
    }

    private static func text(_ fields: [String: Any], _ member: String) throws -> String {
        try XCTUnwrap(fields[member] as? String, "a case of content.json has no \(member)")
    }

    /// Opens the case with the code under test, the way the extension does: the push names `kid`,
    /// and the device holds the key under that id.
    func open() throws -> AlertContent? {
        let key = try XCTUnwrap(ContentKey(keyId: kid, key: keyBytes), name)
        let pushType = try XCTUnwrap(PushType(rawValue: type), name)
        return AlertContent.open(e: e, kid: kid, key: key, appId: appId, type: pushType)
    }

    /// Decrypts the case without the code under test (lenient decoder, CryptoKit directly).
    func decryptIndependently() throws -> [UInt8] {
        let blob = try XCTUnwrap(lenientBase64Url(e), name)
        let box = try AES.GCM.SealedBox(combined: blob)
        let plaintext = try AES.GCM.open(
            box, using: SymmetricKey(data: Data(keyBytes)), authenticating: additionalData(appId: appId, type: type, kid: kid))
        return Array(plaintext)
    }

    /// The members of the plaintext, read with the ordinary reader.
    func plaintextMembers() throws -> [String: Any] {
        let json = try XCTUnwrap(plaintextJSON, name)
        let document = try JSONSerialization.jsonObject(with: Data(json.utf8))
        return try XCTUnwrap(document as? [String: Any], name)
    }
}

func additionalData(appId: String, type: String, kid: String) -> Data {
    var data = Data(appId.utf8)
    data.append(0x00)
    data.append(contentsOf: Array(type.utf8))
    data.append(0x00)
    data.append(contentsOf: Array(kid.utf8))
    return data
}

func hex(_ text: String) -> [UInt8] {
    var bytes = [UInt8]()
    var index = text.startIndex
    while index < text.endIndex {
        let next = text.index(index, offsetBy: 2, limitedBy: text.endIndex) ?? text.endIndex
        if let byte = UInt8(text[index..<next], radix: 16) {
            bytes.append(byte)
        }
        index = next
    }
    return bytes
}

func hexText(_ bytes: [UInt8]) -> String {
    bytes.map { String(format: "%02x", $0) }.joined()
}

/// Base64url without padding, written with Foundation's encoder.
func base64Url(_ data: Data) -> String {
    data.base64EncodedString()
        .replacingOccurrences(of: "+", with: "-")
        .replacingOccurrences(of: "/", with: "_")
        .replacingOccurrences(of: "=", with: "")
}

/// A lenient decoder, independent of the one under test.
func lenientBase64Url(_ text: String) -> Data? {
    var standard = text.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
    while standard.count % 4 != 0 {
        standard.append("=")
    }
    return Data(base64Encoded: standard)
}

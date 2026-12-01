import Foundation

/// The app this extension belongs to, as the push relay knows it. It is part of the additional
/// authenticated data of every alert (relay.v1, section 9), so a wrong value decrypts nothing.
public enum RelayApp {
    /// Must equal `app_id` of the relay profile `profiles/studyatrium.json` in the push relay's
    /// repository. Compiled in, like the relay host: an alert of another app must not open here.
    public static let id = "studyatrium"
}

/// Where the app keeps the device's current content key and where the extension reads it: one
/// generic password item in the keychain, shared through the App Group. The app writes it (when
/// the registration with the relay is wired up); the extension only reads. Exactly one item: a
/// new key replaces the old one. The item is not synchronizable and is written with
/// `kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly`, so the extension can read it while the
/// device is locked. `scripts/apple/test_push_extension.py` pins these values.
public enum ContentKeyStorage {
    public static let service = "app.studylife.mobile.relay"
    public static let account = "content-key"
    public static let accessGroup = "group.app.studylife.mobile"

    /// The first byte of the stored value. Any other version is "no key".
    public static let formatVersion: UInt8 = 0x01
}

/// The key that decrypts alert content on this device (relay.v1, section 9): 32 bytes for
/// AES-256-GCM, named by a `kid` of 1 to 32 characters of `A-Z a-z 0-9 _ -`. The key never
/// appears in a description of the value.
public struct ContentKey {
    public static let keyBytes = 32
    public static let maxKeyIdLength = 32

    public let keyId: String
    let key: [UInt8]

    /// Nil unless the key has 32 bytes and the key id the syntax of a content `kid`.
    public init?(keyId: String, key: [UInt8]) {
        guard key.count == ContentKey.keyBytes, ContentKey.isKeyId(Array(keyId.utf8)) else {
            return nil
        }
        self.keyId = keyId
        self.key = key
    }

    /// Reads the stored value: `0x01` (format version), one byte N (the length of the key id, 1 to
    /// 32), N bytes key id (ASCII, the syntax of a content `kid`), 32 bytes key, and nothing after
    /// them. Anything else - another version, another length, another character - is "no key".
    public init?(stored: [UInt8]) {
        guard stored.count >= 2, stored[0] == ContentKeyStorage.formatVersion else {
            return nil
        }
        let keyIdLength = Int(stored[1])
        guard keyIdLength >= 1, keyIdLength <= ContentKey.maxKeyIdLength,
              stored.count == 2 + keyIdLength + ContentKey.keyBytes else {
            return nil
        }
        let keyId = Array(stored[2..<(2 + keyIdLength)])
        guard ContentKey.isKeyId(keyId) else {
            return nil
        }
        // ASCII only, so every byte is one character.
        self.keyId = String(decoding: keyId, as: UTF8.self)
        self.key = Array(stored[(2 + keyIdLength)...])
    }

    /// The syntax of a content `kid` (relay.v1, section 1), on the bytes of the text.
    static func isKeyId(_ text: [UInt8]) -> Bool {
        guard text.count >= 1, text.count <= maxKeyIdLength else {
            return false
        }
        return text.allSatisfy { character in
            switch character {
            case 0x41...0x5A, 0x61...0x7A, 0x30...0x39, 0x5F, 0x2D: // A-Z a-z 0-9 _ -
                return true
            default:
                return false
            }
        }
    }
}

extension ContentKey: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "ContentKey(redacted)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: [:]) }
}

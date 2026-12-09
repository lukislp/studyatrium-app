import CryptoKit
import Foundation

/// The push types of the relay contract. The type is part of the additional authenticated data,
/// so content sealed for one type does not open as another. Only alerts carry content.
public enum PushType: String {
    case alert
    case background
    case liveactivity
}

/// The two texts of a notification that the content of an alert replaces.
public struct AlertText: Equatable {
    public let title: String
    public let body: String

    public init(title: String, body: String) {
        self.title = title
        self.body = body
    }
}

/// The readable content of an alert after decryption (relay.v1, section 9): a title, a body or
/// both, the id of the envelope it travelled in and, optionally, the name of the page a tap on the
/// notification opens (`dest`, section 9).
public struct AlertContent: Equatable {
    /// The longest `e` the contract allows: `b64` of nonce (12) + ten blocks of 256 + tag (16),
    /// 2588 bytes, which are 3451 characters. A longer text is refused before it is decoded.
    public static let maxEncodedLength = ((nonceBytes + maxPlaintextBytes + tagBytes) * 4 + 2) / 3

    static let nonceBytes = 12
    static let tagBytes = 16
    static let maxPlaintextBytes = 2560

    public let envelopeId: String
    public let title: String?
    public let body: String?
    /// The destination name of the content, or nil when there is none or it is not a valid name
    /// (`isDestination`). A name, never a URL; which page it leads to is the app's decision.
    public let dest: String?

    init(envelopeId: String, title: String?, body: String?, dest: String? = nil) {
        self.envelopeId = envelopeId
        self.title = title
        self.body = body
        self.dest = dest
    }

    /// Authenticates and decrypts `e` (`b64(nonce || ciphertext || tag)`, AES-256-GCM, additional
    /// data `app_id 0x00 type 0x00 kid`) and then reads the padded plaintext. Nil when anything
    /// fails; it never says what.
    ///
    /// The key is used only when `kid`, the key id the push names, equals the id of `key` byte for
    /// byte. A reader refuses a plaintext without an envelope id, without title and body, with a
    /// member of the wrong type or one that breaks the JSON rules of section 1, and ignores
    /// members it does not know.
    public static func open(
        e: String,
        kid: String,
        key: ContentKey,
        appId: String = RelayApp.id,
        type: PushType = .alert
    ) -> AlertContent? {
        // Bytes, not characters: two Swift strings are equal when they are canonically equivalent.
        guard isAppId(Array(appId.utf8)),
              Array(kid.utf8) == Array(key.keyId.utf8),
              e.utf8.count <= maxEncodedLength,
              let blob = StrictBase64Url.decode(e),
              blob.count > nonceBytes + tagBytes else {
            return nil
        }

        var additionalData = Array(appId.utf8)
        additionalData.append(0x00)
        additionalData.append(contentsOf: Array(type.rawValue.utf8))
        additionalData.append(0x00)
        additionalData.append(contentsOf: Array(key.keyId.utf8))

        // Authenticate first, parse second: nothing of an unauthentic plaintext is ever read.
        let ciphertextEnd = blob.count - tagBytes
        guard let nonce = try? AES.GCM.Nonce(data: Data(blob[0..<nonceBytes])),
              let box = try? AES.GCM.SealedBox(
                  nonce: nonce,
                  ciphertext: Data(blob[nonceBytes..<ciphertextEnd]),
                  tag: Data(blob[ciphertextEnd..<blob.count])),
              let plaintext = try? AES.GCM.open(
                  box, using: SymmetricKey(data: Data(key.key)), authenticating: Data(additionalData)) else {
            return nil
        }
        return read(Array(plaintext))
    }

    /// What the notification shows for this content, given the fallback text it arrived with.
    /// A title or body of the content replaces the fallback one. A content without a title keeps
    /// the fallback title (the name of the app, which stays true). A content without a body shows
    /// no body: the fallback body says that the notification could not be shown in full, which is
    /// no longer the case once a title was read. Nil when that would leave neither a title nor a
    /// body (empty strings in the content): the fallback then stays, a notification is never blank.
    public func text(replacing fallback: AlertText) -> AlertText? {
        let shown = AlertText(title: title ?? fallback.title, body: body ?? "")
        return shown.title.isEmpty && shown.body.isEmpty ? nil : shown
    }

    /// Reads the padded plaintext of an authentic content.
    static func read(_ plaintext: [UInt8]) -> AlertContent? {
        guard let members = StrictJSON.readObject(plaintext) else {
            return nil
        }
        // The id of an envelope: b64 of exactly 16 bytes, 22 characters.
        guard case .string(let envelopeId)? = members[Member.id],
              envelopeId.utf8.count == 22,
              let decodedId = StrictBase64Url.decode(envelopeId),
              decodedId.count == 16 else {
            return nil
        }

        var title: String?
        var body: String?
        if let member = members[Member.title] {
            guard case .string(let text) = member else {
                return nil
            }
            title = text
        }
        if let member = members[Member.body] {
            guard case .string(let text) = member else {
                return nil
            }
            body = text
        }
        if title == nil, body == nil {
            return nil
        }
        // An optional destination name. One of another type or syntax is ignored: it never refuses the alert.
        var dest: String?
        if case .string(let name)? = members[Member.dest], isDestination(Array(name.utf8)) {
            dest = name
        }
        return AlertContent(envelopeId: envelopeId, title: title, body: body, dest: dest)
    }

    /// The syntax of a destination name (relay.v1, section 9): 1 to 32 characters of `a-z`, `0-9` and
    /// `-`, starting with a letter.
    static func isDestination(_ text: [UInt8]) -> Bool {
        guard text.count >= 1, text.count <= 32, (0x61...0x7A).contains(text[0]) else {
            return false
        }
        return text.allSatisfy { character in
            switch character {
            case 0x61...0x7A, 0x30...0x39, 0x2D: // a-z 0-9 -
                return true
            default:
                return false
            }
        }
    }

    /// The syntax of an app id (relay.v1, section 1): 1 to 63 characters of `a-z`, `0-9` and `-`,
    /// not starting with `-`.
    static func isAppId(_ text: [UInt8]) -> Bool {
        guard text.count >= 1, text.count <= 63, text[0] != 0x2D else {
            return false
        }
        return text.allSatisfy { character in
            switch character {
            case 0x61...0x7A, 0x30...0x39, 0x2D: // a-z 0-9 -
                return true
            default:
                return false
            }
        }
    }

    /// The member names a reader knows, as the bytes they are compared by.
    private enum Member {
        static let id = Array("id".utf8)
        static let title = Array("title".utf8)
        static let body = Array("body".utf8)
        static let dest = Array("dest".utf8)
    }
}

import Foundation

/// One member of the top-level object, as far as a reader of the contract needs it.
enum StrictJSONValue: Equatable {
    case string(String)
    case number
    case boolean
    /// An object or an array: checked, but never read.
    case container
}

/// Reads one JSON document under the rules of the relay contract (relay.v1, section 1): valid
/// UTF-8, one object and nothing after it but whitespace, no name twice in one object at any depth
/// (compared after unescaping, byte for byte), no `null` anywhere, at most 16 levels below the
/// top-level object, and every number without a fraction or exponent a plain integer within
/// +-2^53. Whether a member is known is the caller's rule: the result is the members of the
/// top-level object.
///
/// `JSONSerialization` is not used on purpose: it keeps the last of two equal names, reads `null`
/// and has no depth rule, and the contract refuses all three. This is the Swift twin of
/// `StrictJson.cs` in `src/StudyLife.App.Core/Relay` and refuses what that refuses.
enum StrictJSON {
    /// The top-level object is level 0; a value at level 17 or deeper is refused.
    static let maxLevel = 16

    /// The members of the top-level object by their unescaped UTF-8 name, or nil when the document
    /// breaks a rule. Names are byte sequences because two Swift strings are equal when they are
    /// canonically equivalent, which is not the comparison the contract asks for.
    static func readObject(_ utf8: [UInt8]) -> [[UInt8]: StrictJSONValue]? {
        guard isValidUTF8(utf8) else {
            return nil
        }
        var scanner = StrictJSONScanner(bytes: utf8)
        return scanner.document()
    }

    /// Strict UTF-8 (RFC 3629): no overlong form, no surrogate, nothing above U+10FFFF.
    static func isValidUTF8(_ bytes: [UInt8]) -> Bool {
        var at = 0
        while at < bytes.count {
            let first = bytes[at]
            if first < 0x80 {
                at += 1
                continue
            }

            guard let form = shape(ofSequenceStartingWith: first), at + form.following < bytes.count else {
                return false
            }
            let second = bytes[at + 1]
            guard second >= form.lowest, second <= form.highest else {
                return false
            }
            var offset = 2
            while offset <= form.following {
                guard bytes[at + offset] & 0xC0 == 0x80 else {
                    return false
                }
                offset += 1
            }
            at += form.following + 1
        }
        return true
    }

    /// For the first byte of a sequence of several bytes: how many bytes follow, and the range the
    /// first of them must lie in (which is what excludes overlong forms, surrogates and everything
    /// above U+10FFFF). Nil for a byte that cannot start a sequence.
    private static func shape(ofSequenceStartingWith first: UInt8) -> (following: Int, lowest: UInt8, highest: UInt8)? {
        switch first {
        case 0xC2...0xDF:
            return (1, 0x80, 0xBF)
        case 0xE0:
            return (2, 0xA0, 0xBF)
        case 0xE1...0xEC, 0xEE...0xEF:
            return (2, 0x80, 0xBF)
        case 0xED:
            return (2, 0x80, 0x9F)
        case 0xF0:
            return (3, 0x90, 0xBF)
        case 0xF1...0xF3:
            return (3, 0x80, 0xBF)
        case 0xF4:
            return (3, 0x80, 0x8F)
        default:
            return nil
        }
    }
}

/// A recursive-descent scanner over the bytes of one document. Every function returns nil (or
/// false) at the first broken rule; nothing says which rule it was.
private struct StrictJSONScanner {
    /// 2^53: every integer of the contract lies within +-2^53.
    private static let maxInteger: UInt64 = 9_007_199_254_740_992

    private let bytes: [UInt8]
    private var at = 0

    init(bytes: [UInt8]) {
        self.bytes = bytes
    }

    mutating func document() -> [[UInt8]: StrictJSONValue]? {
        skipWhitespace()
        guard let members = object(level: 0) else {
            return nil
        }
        skipWhitespace()
        return at == bytes.count ? members : nil
    }

    /// One value. Its level is the number of containers around it.
    private mutating func value(level: Int) -> StrictJSONValue? {
        guard level <= StrictJSON.maxLevel, at < bytes.count else {
            return nil
        }
        switch bytes[at] {
        case 0x7B: // {
            return object(level: level) == nil ? nil : .container
        case 0x5B: // [
            return array(level: level) ? .container : nil
        case 0x22: // "
            guard let text = string() else {
                return nil
            }
            // Valid UTF-8: the document was validated and escapes add whole scalars only.
            return .string(String(decoding: text, as: UTF8.self))
        case 0x74: // t
            return literal("true") ? .boolean : nil
        case 0x66: // f
            return literal("false") ? .boolean : nil
        case 0x2D, 0x30...0x39: // - 0-9
            return number() ? .number : nil
        default:
            // null, and anything the grammar has no place for.
            return nil
        }
    }

    private mutating func object(level: Int) -> [[UInt8]: StrictJSONValue]? {
        guard take(0x7B) else {
            return nil
        }
        var members: [[UInt8]: StrictJSONValue] = [:]
        skipWhitespace()
        if take(0x7D) {
            return members
        }
        while true {
            skipWhitespace()
            guard let name = string() else {
                return nil
            }
            skipWhitespace()
            guard take(0x3A) else {
                return nil
            }
            skipWhitespace()
            guard let member = value(level: level + 1) else {
                return nil
            }
            // A name the object already has: refused, whichever of the two a reader would keep.
            guard members.updateValue(member, forKey: name) == nil else {
                return nil
            }
            skipWhitespace()
            if take(0x2C) {
                continue
            }
            return take(0x7D) ? members : nil
        }
    }

    private mutating func array(level: Int) -> Bool {
        guard take(0x5B) else {
            return false
        }
        skipWhitespace()
        if take(0x5D) {
            return true
        }
        while true {
            skipWhitespace()
            guard value(level: level + 1) != nil else {
                return false
            }
            skipWhitespace()
            if take(0x2C) {
                continue
            }
            return take(0x5D)
        }
    }

    /// A string, as its unescaped UTF-8 bytes.
    private mutating func string() -> [UInt8]? {
        guard take(0x22) else {
            return nil
        }
        var text = [UInt8]()
        while at < bytes.count {
            let byte = bytes[at]
            at += 1
            switch byte {
            case 0x22: // closing quote
                return text
            case 0x00...0x1F: // a control character must be escaped
                return nil
            case 0x5C: // backslash
                guard at < bytes.count else {
                    return nil
                }
                let escape = bytes[at]
                at += 1
                switch escape {
                case 0x22, 0x5C, 0x2F: // " \ /
                    text.append(escape)
                case 0x62: // b
                    text.append(0x08)
                case 0x66: // f
                    text.append(0x0C)
                case 0x6E: // n
                    text.append(0x0A)
                case 0x72: // r
                    text.append(0x0D)
                case 0x74: // t
                    text.append(0x09)
                case 0x75: // u
                    guard let scalar = escapedScalar() else {
                        return nil
                    }
                    text.append(contentsOf: Array(String(scalar).utf8))
                default:
                    return nil
                }
            default:
                text.append(byte)
            }
        }
        return nil
    }

    /// The scalar of a `\uXXXX` escape whose `\u` is already read. A high surrogate must be followed
    /// by an escaped low one; a lone surrogate is no text and is refused.
    private mutating func escapedScalar() -> Unicode.Scalar? {
        guard let unit = hexUnit() else {
            return nil
        }
        if unit >= 0xDC00, unit <= 0xDFFF {
            return nil
        }
        guard unit >= 0xD800, unit <= 0xDBFF else {
            return Unicode.Scalar(unit)
        }
        guard take(0x5C), take(0x75), let low = hexUnit(), low >= 0xDC00, low <= 0xDFFF else {
            return nil
        }
        return Unicode.Scalar(0x10000 + ((unit - 0xD800) << 10) + (low - 0xDC00))
    }

    private mutating func hexUnit() -> UInt32? {
        guard at + 4 <= bytes.count else {
            return nil
        }
        var unit: UInt32 = 0
        for _ in 0..<4 {
            let digit = bytes[at]
            at += 1
            let nibble: UInt32
            switch digit {
            case 0x30...0x39: // 0-9
                nibble = UInt32(digit) - 0x30
            case 0x41...0x46: // A-F
                nibble = UInt32(digit) - 0x41 + 10
            case 0x61...0x66: // a-f
                nibble = UInt32(digit) - 0x61 + 10
            default:
                return nil
            }
            unit = (unit << 4) | nibble
        }
        return unit
    }

    /// A number of the JSON grammar. One without fraction and exponent must be a plain integer.
    private mutating func number() -> Bool {
        let start = at
        _ = take(0x2D)
        guard at < bytes.count else {
            return false
        }
        if bytes[at] == 0x30 {
            // A leading zero stands alone: "01" ends here and fails at the next token.
            at += 1
        } else if digits() == 0 {
            return false
        }

        var plain = true
        if take(0x2E) { // .
            plain = false
            if digits() == 0 {
                return false
            }
        }
        if at < bytes.count, bytes[at] == 0x65 || bytes[at] == 0x45 { // e E
            plain = false
            at += 1
            if at < bytes.count, bytes[at] == 0x2B || bytes[at] == 0x2D { // + -
                at += 1
            }
            if digits() == 0 {
                return false
            }
        }
        return plain ? Self.isPlainInteger(Array(bytes[start..<at])) : true
    }

    /// An integer as the contract writes one: not `-0`, within +-2^53 (the grammar already
    /// excludes leading zeros).
    private static func isPlainInteger(_ text: [UInt8]) -> Bool {
        if text.count > 17 || text == [0x2D, 0x30] {
            return false
        }
        var magnitude: UInt64 = 0
        for digit in text where digit != 0x2D {
            // At most 17 digits: no overflow of 64 bits.
            magnitude = magnitude * 10 + UInt64(digit - 0x30)
        }
        return magnitude <= maxInteger
    }

    /// Reads a run of digits and says how many there were.
    private mutating func digits() -> Int {
        let start = at
        while at < bytes.count, bytes[at] >= 0x30, bytes[at] <= 0x39 {
            at += 1
        }
        return at - start
    }

    private mutating func literal(_ word: String) -> Bool {
        let expected = Array(word.utf8)
        guard at + expected.count <= bytes.count, Array(bytes[at..<(at + expected.count)]) == expected else {
            return false
        }
        at += expected.count
        return true
    }

    private mutating func take(_ byte: UInt8) -> Bool {
        guard at < bytes.count, bytes[at] == byte else {
            return false
        }
        at += 1
        return true
    }

    private mutating func skipWhitespace() {
        while at < bytes.count, bytes[at] == 0x20 || bytes[at] == 0x09 || bytes[at] == 0x0A || bytes[at] == 0x0D {
            at += 1
        }
    }
}

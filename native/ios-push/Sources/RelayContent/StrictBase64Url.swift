import Foundation

/// The `b64` of the relay contract (relay.v1, section 1): base64url without padding, where one
/// byte sequence has exactly one spelling. The decoder refuses `=`, `+`, `/`, whitespace, line
/// breaks, every character outside the alphabet and a last character whose unused bits are not
/// zero. Foundation's decoder accepts some of these, which is why this one exists. It is the Swift
/// twin of `StrictBase64Url.cs` in `src/StudyLife.App.Core/Relay` and refuses what that refuses.
public enum StrictBase64Url {
    /// The decoded bytes, or nil for anything that is not the one spelling of some byte sequence.
    /// An empty text is the empty sequence; callers check the length they need.
    public static func decode(_ text: String) -> [UInt8]? {
        let characters = Array(text.utf8)
        if characters.count % 4 == 1 {
            return nil
        }

        var decoded = [UInt8]()
        decoded.reserveCapacity(characters.count / 4 * 3 + 2)
        var pending: UInt32 = 0
        var pendingBits: UInt32 = 0
        for character in characters {
            guard let sextet = sextet(character) else {
                return nil
            }
            pending = (pending << 6) | sextet
            pendingBits += 6
            if pendingBits < 8 {
                continue
            }
            pendingBits -= 8
            decoded.append(UInt8(truncatingIfNeeded: pending >> pendingBits))
            pending &= (UInt32(1) << pendingBits) - 1
        }

        // What is left are the unused bits of the last character: a second spelling when not zero.
        return pending == 0 ? decoded : nil
    }

    private static func sextet(_ character: UInt8) -> UInt32? {
        switch character {
        case 0x41...0x5A: // A-Z
            return UInt32(character) - 0x41
        case 0x61...0x7A: // a-z
            return UInt32(character) - 0x61 + 26
        case 0x30...0x39: // 0-9
            return UInt32(character) - 0x30 + 52
        case 0x2D: // -
            return 62
        case 0x5F: // _
            return 63
        default:
            return nil
        }
    }
}

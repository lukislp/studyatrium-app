import CryptoKit
import Foundation
import XCTest
@testable import RelayContent

/// Opening alert content (relay.v1, section 9) against content.json, and the rules a reader adds.
/// The cases mirror tests/StudyLife.App.Core.Tests/Relay/AlertContentTests.cs: the Swift reader
/// refuses what the .NET reader refuses.
final class AlertContentTests: XCTestCase {
    private static let envelopeId = "NSjm9jdBGmHpPHmC2NbhCg"
    private static let appId = "example-app"
    private static let kid = "c1"

    // The vectors -------------------------------------------------------------------------------

    func testAContentOfTheVectorsOpensToItsTitleBodyAndEnvelopeId() throws {
        let vectors = try ContentVector.all("encrypt")
        XCTAssertEqual(vectors.count, 7)

        for vector in vectors {
            let expected = try vector.plaintextMembers()
            let content = try XCTUnwrap(try vector.open(), vector.name)

            XCTAssertEqual(content.envelopeId, expected["id"] as? String, vector.name)
            XCTAssertEqual(content.title, expected["title"] as? String, vector.name)
            XCTAssertEqual(content.body, expected["body"] as? String, vector.name)
        }
    }

    func testAContentThatDoesNotAuthenticateDoesNotOpen() throws {
        let vectors = try ContentVector.all("decrypt_fail")
        XCTAssertEqual(vectors.count, 5)

        for vector in vectors {
            XCTAssertNil(try vector.open(), vector.name)
            XCTAssertThrowsError(try vector.decryptIndependently(), vector.name)
        }
    }

    func testAnAuthenticContentOfAnotherLayoutIsRefused() throws {
        let vectors = try ContentVector.all("reader_reject")
        XCTAssertEqual(vectors.count, 9)

        for vector in vectors {
            XCTAssertNil(try vector.open(), vector.name)

            // The refusal is the reader's: the same ciphertext decrypts to the plaintext the vector names.
            let json = try XCTUnwrap(vector.plaintextJSON, vector.name)
            let paddedLength = try XCTUnwrap(vector.paddedLength, vector.name)
            var padded = Array(json.utf8)
            padded.append(contentsOf: [UInt8](repeating: 0x20, count: paddedLength - padded.count))
            XCTAssertEqual(try vector.decryptIndependently(), padded, vector.name)
        }
    }

    func testTheLongestContentOfTheVectorsIsExactlyTheLongestAllowed() throws {
        let maximum = try XCTUnwrap(try ContentVector.all("encrypt").first { $0.name == "maximum" })

        XCTAssertEqual(AlertContent.maxEncodedLength, 3451)
        XCTAssertEqual(maximum.e.utf8.count, AlertContent.maxEncodedLength)
    }

    // Sealed here: the rules below the top level, which no vector reaches -------------------------

    private func key(_ keyId: String = AlertContentTests.kid) throws -> ContentKey {
        try XCTUnwrap(ContentKey(keyId: keyId, key: try Vectors.contentKeyBytes()))
    }

    private func seal(_ plaintext: [UInt8], kid: String = AlertContentTests.kid) throws -> String {
        let box = try AES.GCM.seal(
            Data(plaintext),
            using: SymmetricKey(data: Data(try Vectors.contentKeyBytes())),
            authenticating: additionalData(appId: Self.appId, type: "alert", kid: kid))
        return base64Url(try XCTUnwrap(box.combined))
    }

    private func openSealed(_ plaintext: [UInt8]) throws -> AlertContent? {
        AlertContent.open(e: try seal(plaintext), kid: Self.kid, key: try key(), appId: Self.appId)
    }

    private func openSealed(_ plaintext: String) throws -> AlertContent? {
        try openSealed(Array(plaintext.utf8))
    }

    private func nested(_ containers: Int) -> String {
        String(repeating: #"{"a":"#, count: containers) + "1" + String(repeating: "}", count: containers)
    }

    func testASealedContentOpensAndUnknownMembersAreIgnored() throws {
        let content = try XCTUnwrap(try openSealed(
            #"{"body":"B","future":{"x":[1,2.5,true,"s",{"y":{}}]},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}   "#))

        XCTAssertEqual(content, AlertContent(envelopeId: Self.envelopeId, title: "T", body: "B"))
    }

    func testABrokenJsonRuleAtAnyDepthIsRefused() throws {
        let refused = [
            #"{"future":{"x":1,"x":2},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"future":[{"x":1,"x":2}],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"future":{"x":null},"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"future":[null],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"future":-0,"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"future":[9007199254740993],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"} {}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCh","title":"T"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":{"text":"T"}}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","Title":"T"}"#,
        ]

        for plaintext in refused {
            XCTAssertNil(try openSealed(plaintext), plaintext)
        }
    }

    func testAValidDestinationIsRead() throws {
        for dest in ["focus", "calendar", "courses", "stats", "a", "a-1", "abcdefghijklmnopqrstuvwxyz012345"] {
            let content = try XCTUnwrap(try openSealed(
                #"{"dest":""# + dest + #"","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#), dest)

            XCTAssertEqual(content.dest, dest)
        }
        XCTAssertNil(try openSealed(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#)?.dest)
    }

    func testAnInvalidDestinationIsIgnoredAndTheAlertStillOpens() throws {
        let invalid = [
            #""""#, #""Focus""#, #""1focus""#, #""-focus""#, #""focus_timer""#, #""focus timer""#, #""/focus""#,
            #""https://example.com""#, #""abcdefghijklmnopqrstuvwxyz0123456""#, #""f\u00f6cus""#,
            "7", "true", #"["focus"]"#, #"{"x":1}"#,
        ]

        for member in invalid {
            let content = try XCTUnwrap(try openSealed(
                #"{"body":"B","dest":"# + member + #","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#), member)

            XCTAssertNil(content.dest, member)
            XCTAssertEqual(content.title, "T", member)
            XCTAssertEqual(content.body, "B", member)
        }
        // A null breaks the JSON rules of section 1 and refuses the content, as for any member.
        XCTAssertNil(try openSealed(#"{"dest":null,"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#))
    }

    func testTheSameNameInTwoDifferentObjectsIsNoDuplicate() throws {
        XCTAssertNotNil(try openSealed(
            #"{"a":{"x":1},"b":{"x":1},"c":[{"x":1},{"x":1}],"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#))
    }

    func testAValueAtLevel16IsReadAndOneAtLevel17IsRefused() throws {
        // "future" sits at level 1; n containers below it put the innermost value at level n + 1.
        func content(_ containers: Int) -> String {
            #"{"future":"# + nested(containers) + #","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#
        }

        XCTAssertNotNil(try openSealed(content(15)))
        XCTAssertNil(try openSealed(content(16)))
        XCTAssertNil(try openSealed(content(40)))
    }

    func testInvalidUtf8InsideAnAuthenticPlaintextIsRefused() throws {
        var plaintext = Array(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":""#.utf8)
        plaintext.append(contentsOf: [0xC3, 0x28])
        plaintext.append(contentsOf: Array(#""}"#.utf8))

        XCTAssertNil(try openSealed(plaintext))
    }

    func testSomethingThatIsNoCiphertextDoesNotOpen() throws {
        for e in ["", "AAAA", "not base64url!"] {
            XCTAssertNil(AlertContent.open(e: e, kid: Self.kid, key: try key(), appId: Self.appId), e)
        }
    }

    func testACiphertextWithoutPlaintextDoesNotOpen() throws {
        XCTAssertNil(try openSealed([UInt8]()))
    }

    // What the extension adds to the reader: the key id of the push, the app id, the length ------

    func testAPushThatNamesAnotherKeyIdDoesNotOpen() throws {
        let short = try XCTUnwrap(try ContentVector.all("encrypt").first { $0.name == "short" })
        let held = try XCTUnwrap(ContentKey(keyId: short.kid, key: short.keyBytes))

        XCTAssertNotNil(AlertContent.open(e: short.e, kid: "c1", key: held, appId: short.appId))
        for other in ["c2", "C1", "c1 ", " c1", "c", "c11", ""] {
            XCTAssertNil(AlertContent.open(e: short.e, kid: other, key: held, appId: short.appId), other)
        }
    }

    func testTheKeyIdIsComparedByteForByteNotAsEquivalentText() throws {
        // U+212A KELVIN SIGN is canonically equivalent to "K": equal as Swift strings, not as bytes.
        let kelvin = "\u{212A}"
        XCTAssertEqual(kelvin, "K")
        let sealed = try seal(Array(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#.utf8), kid: "K")

        XCTAssertNotNil(AlertContent.open(e: sealed, kid: "K", key: try key("K"), appId: Self.appId))
        XCTAssertNil(AlertContent.open(e: sealed, kid: kelvin, key: try key("K"), appId: Self.appId))
    }

    func testAnAppIdOfAnotherSyntaxDoesNotOpen() throws {
        let plaintext = Array(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#.utf8)

        for appId in ["", "Example-App", "-example", "example app", String(repeating: "a", count: 64)] {
            let box = try AES.GCM.seal(
                Data(plaintext),
                using: SymmetricKey(data: Data(try Vectors.contentKeyBytes())),
                authenticating: additionalData(appId: appId, type: "alert", kid: Self.kid))
            let e = base64Url(try XCTUnwrap(box.combined))

            XCTAssertNil(AlertContent.open(e: e, kid: Self.kid, key: try key(), appId: appId), appId)
        }
    }

    func testTheAppIdAndTypeOfTheExtensionAreTheDefaults() throws {
        let box = try AES.GCM.seal(
            Data(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#.utf8),
            using: SymmetricKey(data: Data(try Vectors.contentKeyBytes())),
            authenticating: additionalData(appId: "studyatrium", type: "alert", kid: Self.kid))
        let e = base64Url(try XCTUnwrap(box.combined))

        XCTAssertEqual(RelayApp.id, "studyatrium")
        XCTAssertEqual(AlertContent.open(e: e, kid: Self.kid, key: try key())?.title, "T")
        XCTAssertNil(AlertContent.open(e: e, kid: Self.kid, key: try key(), type: .background))
    }

    func testAnEncodedContentLongerThanTheContractAllowsIsRefusedBeforeDecoding() throws {
        func content(bodyBytes: Int) -> [UInt8] {
            Array((#"{"body":""# + String(repeating: "y", count: bodyBytes) + #"","id":"NSjm9jdBGmHpPHmC2NbhCg"}"#).utf8)
        }
        // The body that fills the ten blocks of 256 bytes exactly; one more block is too long.
        let fill = 2560 - content(bodyBytes: 0).count
        let longest = content(bodyBytes: fill)
        let tooLong = content(bodyBytes: fill + 256)
        XCTAssertEqual(longest.count, 2560)

        XCTAssertNotNil(try openSealed(longest))
        XCTAssertGreaterThan(try seal(tooLong).utf8.count, AlertContent.maxEncodedLength)
        XCTAssertNil(try openSealed(tooLong))
        // One byte over the limit is one character more than the longest text.
        XCTAssertEqual(try seal(content(bodyBytes: fill + 1)).utf8.count, AlertContent.maxEncodedLength + 1)
        XCTAssertNil(try openSealed(content(bodyBytes: fill + 1)))
    }

    // The strict reader on its own (AlertContent.read is what open calls after authentication) ---

    private func read(_ plaintext: String) -> AlertContent? {
        AlertContent.read(Array(plaintext.utf8))
    }

    func testPaddingAndOtherJsonWhitespaceAroundTheObjectIsAccepted() {
        let compact = #"{"body":"B","id":"NSjm9jdBGmHpPHmC2NbhCg"}"#

        XCTAssertEqual(read(compact + String(repeating: " ", count: 256 - compact.utf8.count))?.body, "B")
        XCTAssertEqual(read(" \t\r\n" + compact + "\n")?.body, "B")
        XCTAssertEqual(read(#"{ "body" : "B" , "id" : "NSjm9jdBGmHpPHmC2NbhCg" }"#)?.body, "B")
    }

    func testWhatIsNoJsonObjectIsRefused() {
        let refused = [
            "",
            " ",
            #""id""#,
            #"["NSjm9jdBGmHpPHmC2NbhCg"]"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T""#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T",}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg" "title":"T"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title"="T"}"#,
            #"{id:"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{'id':'NSjm9jdBGmHpPHmC2NbhCg','title':'T'}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}x"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}/* c */"#,
            "\u{FEFF}" + #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":01}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":+1}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":1.}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":.5}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":1e}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":-}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":truth}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":True}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":NaN}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":[1,]}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":[1 2]}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":[1}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":null}"#,
            #"{"id":null,"title":"T"}"#,
        ]

        for plaintext in refused {
            XCTAssertNil(read(plaintext), plaintext)
        }
    }

    func testNumbersOfTheGrammarAreAcceptedInUnknownMembers() {
        let accepted = ["0", "-1", "7", "9007199254740992", "-9007199254740992", "0.0", "-0.0", "1.5e10", "1E-2", "2e+3", "123456789012345678901234567890.5"]

        for number in accepted {
            XCTAssertNotNil(read(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":"# + number + "}"), number)
        }
    }

    func testIntegersOutsideTheContractAreRefusedInUnknownMembers() {
        let refused = ["-0", "9007199254740993", "-9007199254740993", "123456789012345678", "99999999999999999999999999"]

        for number in refused {
            XCTAssertNil(read(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","n":"# + number + "}"), number)
        }
    }

    func testEscapesAreUnescaped() throws {
        let content = try XCTUnwrap(read(
            #"{"body":"a\"b\\c\/d\b\f\n\r\teéÉ😀","id":"NSjm9jdBGmHpPHmC2NbhCg","title":"Grüße ☀"}"#))

        XCTAssertEqual(content.body, "a\"b\\c/d\u{08}\u{0C}\n\r\te\u{E9}\u{C9}\u{1F600}")
        XCTAssertEqual(content.title, "Grüße ☀")
    }

    func testBrokenStringsAreRefused() {
        let refused = [
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\x41"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\u12"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\u12G4"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\ud83d"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\ude00"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\ud83dA"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"\ud83dx"}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","future":{"\ud83d":1}}"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","future":["\ude00"]}"#,
            "{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"line\nbreak\"}",
            "{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"tab\there\"}",
            "{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"nul\u{0}here\"}",
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"open"#,
            #"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"open\"#,
        ]

        for plaintext in refused {
            XCTAssertNil(read(plaintext), plaintext)
        }
    }

    func testAnEscapedNameIsTheSameNameAsItsPlainSpelling() {
        // "body" is "body" after unescaping: a duplicate, and as the only spelling it is the member.
        XCTAssertNil(read(#"{"body":"one","body":"two","id":"NSjm9jdBGmHpPHmC2NbhCg"}"#))
        XCTAssertEqual(read(#"{"body":"two","id":"NSjm9jdBGmHpPHmC2NbhCg"}"#)?.body, "two")
    }

    func testNamesAreComparedByteForByteNotAsEquivalentText() {
        // U+00E9 and "e" + U+0301 are equal as Swift strings and two different names in the contract.
        let composed = "\u{E9}"
        let decomposed = "e\u{301}"
        XCTAssertEqual(composed, decomposed)

        XCTAssertNotNil(read(
            "{\"" + composed + "\":1,\"" + decomposed + "\":2,\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"T\"}"))
        XCTAssertNil(read(
            "{\"" + composed + "\":1,\"" + composed + "\":2,\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"T\"}"))
        // "titl" + U+0435 (a Cyrillic letter) is not "title".
        XCTAssertNil(read("{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"titl\u{435}\":\"T\"}"))
    }

    func testInvalidUtf8IsRefusedWhereverItStands() {
        let sequences: [[UInt8]] = [
            [0x80], [0xBF], [0xC0, 0x80], [0xC1, 0xBF], [0xC3], [0xC3, 0x28], [0xE0, 0x80, 0x80], [0xE0, 0x9F, 0xBF],
            [0xE2, 0x82], [0xED, 0xA0, 0x80], [0xED, 0xBF, 0xBF], [0xF0, 0x80, 0x80, 0x80], [0xF0, 0x8F, 0xBF, 0xBF],
            [0xF0, 0x9F, 0x98], [0xF4, 0x90, 0x80, 0x80], [0xF5, 0x80, 0x80, 0x80], [0xFF],
        ]

        for sequence in sequences {
            var inTitle = Array(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":""#.utf8)
            inTitle.append(contentsOf: sequence)
            inTitle.append(contentsOf: Array(#""}"#.utf8))
            XCTAssertNil(AlertContent.read(inTitle), hexText(sequence))

            var inUnknownMember = Array(#"{"id":"NSjm9jdBGmHpPHmC2NbhCg","title":"T","future":["#.utf8)
            inUnknownMember.append(0x22)
            inUnknownMember.append(contentsOf: sequence)
            inUnknownMember.append(contentsOf: Array(#""]}"#.utf8))
            XCTAssertNil(AlertContent.read(inUnknownMember), hexText(sequence))
        }
    }

    func testValidUtf8OfEveryLengthIsRead() {
        // U+007F, U+0080, U+07FF, U+0800, U+D7FF, U+E000, U+FFFF, U+10000, U+10FFFF.
        let text = "\u{7F}\u{80}\u{7FF}\u{800}\u{D7FF}\u{E000}\u{FFFF}\u{10000}\u{10FFFF}"

        XCTAssertEqual(read("{\"id\":\"NSjm9jdBGmHpPHmC2NbhCg\",\"title\":\"" + text + "\"}")?.title, text)
    }

    func testTheEnvelopeIdMustBeTheOneSpellingOfSixteenBytes() {
        for id in ["", "NSjm9jdBGmHpPHmC2NbhC", "NSjm9jdBGmHpPHmC2NbhCgA", "NSjm9jdBGmHpPHmC2NbhCh", "NSjm9jdBGmHpPHmC2Nbh+g", "NSjm9jdBGmHpPHmC2NbhCg=="] {
            XCTAssertNil(read("{\"id\":\"" + id + "\",\"title\":\"T\"}"), id)
        }
    }

    // What the notification shows -----------------------------------------------------------------

    func testTitleAndBodyOfTheContentReplaceTheFallback() {
        let fallback = AlertText(title: "StudyAtrium", body: "You have a new notification.")

        XCTAssertEqual(
            AlertContent(envelopeId: Self.envelopeId, title: "T", body: "B").text(replacing: fallback),
            AlertText(title: "T", body: "B"))
    }

    func testAContentWithoutATitleKeepsTheFallbackTitle() {
        let fallback = AlertText(title: "StudyAtrium", body: "You have a new notification.")

        XCTAssertEqual(
            AlertContent(envelopeId: Self.envelopeId, title: nil, body: "B").text(replacing: fallback),
            AlertText(title: "StudyAtrium", body: "B"))
    }

    func testAContentWithoutABodyShowsNoBody() {
        let fallback = AlertText(title: "StudyAtrium", body: "You have a new notification.")

        XCTAssertEqual(
            AlertContent(envelopeId: Self.envelopeId, title: "T", body: nil).text(replacing: fallback),
            AlertText(title: "T", body: ""))
    }

    func testAContentThatWouldLeaveABlankNotificationKeepsTheFallback() {
        let fallback = AlertText(title: "StudyAtrium", body: "You have a new notification.")

        XCTAssertNil(AlertContent(envelopeId: Self.envelopeId, title: "", body: nil).text(replacing: fallback))
        XCTAssertNil(AlertContent(envelopeId: Self.envelopeId, title: "", body: "").text(replacing: fallback))
        XCTAssertNil(AlertContent(envelopeId: Self.envelopeId, title: nil, body: "").text(replacing: AlertText(title: "", body: "x")))
        // An empty body under the fallback title is still a notification.
        XCTAssertEqual(
            AlertContent(envelopeId: Self.envelopeId, title: nil, body: "").text(replacing: fallback),
            AlertText(title: "StudyAtrium", body: ""))
    }
}

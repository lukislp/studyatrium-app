import CryptoKit
import Foundation
import XCTest

/// The vector files these tests read are exactly the ones SOURCE.json names: nobody edits a vector
/// here. (The .NET tests check the same for every file of the folder; this keeps the Swift run
/// honest on its own.)
final class VectorFilesTests: XCTestCase {
    private static let used = ["content.json", "keys.json"]

    func testTheVectorFilesHaveTheRecordedSha256() throws {
        let recorded = try XCTUnwrap(Vectors.load("SOURCE.json")["files"] as? [String: String])

        for file in Self.used {
            let expected = try XCTUnwrap(recorded[file], "SOURCE.json does not record \(file)")
            let actual = hexText(Array(SHA256.hash(data: try Vectors.bytes(file))))
            XCTAssertEqual(actual, expected, "\(file) differs from the copy recorded in SOURCE.json")
        }
    }

    func testTheSourceNamesOneCommitOfTheRelayRepository() throws {
        let source = try Vectors.load("SOURCE.json")
        let commit = try XCTUnwrap(source["commit"] as? String)

        XCTAssertEqual(source["repository"] as? String, "https://github.com/lukislp/push-relay")
        XCTAssertEqual(commit.count, 40)
        XCTAssertTrue(commit.allSatisfy { $0.isHexDigit && !$0.isUppercase })
    }
}

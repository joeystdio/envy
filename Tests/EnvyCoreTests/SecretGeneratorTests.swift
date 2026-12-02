import CryptoKit
import XCTest
@testable import EnvyCore

final class SecretGeneratorTests: XCTestCase {
    /// Repeatable randomness, so a failure can be replayed.
    struct SplitMix64: RandomNumberGenerator {
        var state: UInt64
        mutating func next() -> UInt64 {
            state &+= 0x9E37_79B9_7F4A_7C15
            var z = state
            z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
            z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
            return z ^ (z >> 31)
        }
    }

    private func samples(_ options: GeneratorOptions, count: Int = 300) -> [String] {
        var random = SplitMix64(state: 42)
        return (0..<count).map { _ in SecretGenerator.generate(options, using: &random) }
    }

    func testDefaultPasswordHasEveryChosenSetAndNoSymbols() {
        let options = GeneratorOptions()
        for value in samples(options) {
            XCTAssertEqual(value.count, 20)
            XCTAssertTrue(value.contains(where: \.isUppercase), value)
            XCTAssertTrue(value.contains(where: \.isLowercase), value)
            XCTAssertTrue(value.contains(where: \.isNumber), value)
            XCTAssertFalse(value.contains { GeneratorOptions.symbolSet.contains($0) }, value)
        }
    }

    func testMinimumsAreMetAndRaiseTheLength() {
        var options = GeneratorOptions()
        options.length = 5
        options.symbols = true
        options.minNumbers = 9
        options.minSymbols = 9
        XCTAssertEqual(options.normalized().length, 20)
        for value in samples(options) {
            XCTAssertEqual(value.count, 20)
            XCTAssertGreaterThanOrEqual(value.filter(\.isNumber).count, 9, value)
            XCTAssertGreaterThanOrEqual(value.filter { GeneratorOptions.symbolSet.contains($0) }.count, 9, value)
        }
    }

    func testAChosenSetGetsAtLeastOneEvenWithMinimumZero() {
        var options = GeneratorOptions()
        options.length = 5
        options.symbols = true
        options.minNumbers = 0
        options.minSymbols = 0
        for value in samples(options) {
            XCTAssertTrue(value.contains(where: \.isNumber), value)
            XCTAssertTrue(value.contains { GeneratorOptions.symbolSet.contains($0) }, value)
        }
    }

    func testOnlyChosenSetsAppear() {
        var options = GeneratorOptions()
        options.uppercase = false
        options.lowercase = false
        options.symbols = false
        options.length = 30
        for value in samples(options) { XCTAssertTrue(value.allSatisfy(\.isNumber), value) }
    }

    func testNoSetChosenFallsBackToLowercase() {
        var options = GeneratorOptions()
        options.uppercase = false
        options.lowercase = false
        options.numbers = false
        options.symbols = false
        XCTAssertTrue(options.normalized().lowercase)
        for value in samples(options) { XCTAssertTrue(value.allSatisfy(\.isLowercase), value) }
    }

    func testAvoidAmbiguousLeavesOutLookalikes() {
        var options = GeneratorOptions()
        options.avoidAmbiguous = true
        options.length = 128
        for value in samples(options, count: 100) {
            XCTAssertFalse(value.contains { "IOl01".contains($0) }, value)
        }
        options.avoidAmbiguous = false
        let all = samples(options, count: 100).joined()
        XCTAssertTrue("IOl01".allSatisfy { all.contains($0) })
    }

    func testLengthIsClamped() {
        var options = GeneratorOptions()
        options.length = 1
        XCTAssertEqual(options.normalized().length, 5)
        options.length = 500
        XCTAssertEqual(options.normalized().length, 128)
        XCTAssertEqual(samples(options, count: 1)[0].count, 128)
    }

    func testValuesDiffer() {
        let values = samples(GeneratorOptions(), count: 1000)
        XCTAssertEqual(Set(values).count, values.count)
        XCTAssertNotEqual(SecretGenerator.generate(GeneratorOptions()), SecretGenerator.generate(GeneratorOptions()))
    }

    func testPassphraseUsesWordsAndSeparator() {
        var options = GeneratorOptions()
        options.kind = .passphrase
        options.separator = " " // four of the words have a hyphen, like t-shirt
        let words = Set(SecretGenerator.words)
        for value in samples(options) {
            let parts = value.split(separator: " ", omittingEmptySubsequences: false).map(String.init)
            XCTAssertEqual(parts.count, 6, value)
            XCTAssertTrue(parts.allSatisfy(words.contains), value)
        }
    }

    func testPassphraseCapitalizesAndAddsOneNumber() {
        var options = GeneratorOptions()
        options.kind = .passphrase
        options.words = 3
        options.separator = "_"
        options.capitalize = true
        options.includeNumber = true
        for value in samples(options) {
            let parts = value.split(separator: "_").map(String.init)
            XCTAssertEqual(parts.count, 3, value)
            XCTAssertTrue(parts.allSatisfy { $0.first!.isUppercase }, value)
            XCTAssertEqual(value.filter(\.isNumber).count, 1, value)
            XCTAssertEqual(parts.filter { $0.last!.isNumber }.count, 1, value)
        }
    }

    func testPassphraseWithoutSeparatorAndClampedWords() {
        var options = GeneratorOptions()
        options.kind = .passphrase
        options.separator = ""
        options.words = 50
        XCTAssertEqual(options.normalized().words, 20)
        options.separator = "+-"
        XCTAssertEqual(options.normalized().separator, "+")
    }

    func testKeysHaveTheirSizeAndEncoding() throws {
        var options = GeneratorOptions()
        options.kind = .key
        for value in samples(options, count: 50) {
            XCTAssertEqual(value.count, 64)
            XCTAssertTrue(value.allSatisfy { "0123456789abcdef".contains($0) }, value)
        }
        options.encoding = .base64
        options.bytes = 48
        for value in samples(options, count: 50) {
            XCTAssertEqual(try XCTUnwrap(Data(base64Encoded: value)).count, 48)
        }
        options.encoding = .base64url
        options.bytes = 16
        for value in samples(options, count: 50) {
            XCTAssertEqual(value.count, 22)
            XCTAssertFalse(value.contains { "+/=".contains($0) }, value)
            let padded = value.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/") + "=="
            XCTAssertEqual(try XCTUnwrap(Data(base64Encoded: padded)).count, 16)
        }
        options.bytes = 30
        XCTAssertEqual(options.normalized().bytes, 32)
    }

    func testBits() {
        var options = GeneratorOptions()
        XCTAssertEqual(options.bits, 119) // 20 × log2(62)
        options.kind = .passphrase
        XCTAssertEqual(options.bits, 77) // 6 × log2(7776)
        options.kind = .key
        XCTAssertEqual(options.bits, 256)
    }

    /// The Windows app has its own copy of the list; both tests check the same digest.
    func testWordListIsEFFsLongList() {
        XCTAssertEqual(SecretGenerator.words.count, 7776)
        XCTAssertEqual(SecretGenerator.words.first, "abacus")
        XCTAssertEqual(SecretGenerator.words.last, "zoom")
        let digest = SHA256.hash(data: Data(SecretGenerator.words.joined(separator: "\n").utf8))
        XCTAssertEqual(digest.map { String(format: "%02x", $0) }.joined(), "abae49761b88f3f1ba31ef944bea1f61b795a3cd7e1cfb7d276ed45bf77967ba")
    }

    func testOptionsRoundTripThroughJSON() throws {
        var options = GeneratorOptions()
        options.kind = .key
        options.encoding = .base64url
        options.words = 8
        let data = try JSONEncoder().encode(options)
        XCTAssertEqual(try JSONDecoder().decode(GeneratorOptions.self, from: data), options)
        // Options saved by an older version keep what they have and get defaults for the rest.
        let partial = try JSONDecoder().decode(GeneratorOptions.self, from: Data(#"{"kind":"passphrase","words":4}"#.utf8))
        var expected = GeneratorOptions()
        expected.kind = .passphrase
        expected.words = 4
        XCTAssertEqual(partial, expected)
    }
}

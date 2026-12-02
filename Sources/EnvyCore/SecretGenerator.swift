import Foundation

/// How the generator makes a value: the options of a password manager's generator, plus keys for code that wants
/// random bytes. Kept by the app between uses; not part of the settings file or backups.
public struct GeneratorOptions: Codable, Equatable, Sendable {
    public enum Kind: String, Codable, CaseIterable, Sendable {
        case password, passphrase, key
    }

    public enum KeyEncoding: String, Codable, CaseIterable, Sendable {
        case hex, base64, base64url
    }

    public var kind = Kind.password

    // Password
    public var length = 20
    public var uppercase = true
    public var lowercase = true
    public var numbers = true
    public var symbols = false
    /// At least one of each chosen set is always included; these raise that for digits and symbols.
    public var minNumbers = 1
    public var minSymbols = 1
    /// Leaves out I, O, l, 0 and 1.
    public var avoidAmbiguous = false

    // Passphrase
    public var words = 6
    public var separator = "-"
    public var capitalize = false
    /// Adds one digit to the end of one of the words.
    public var includeNumber = false

    // Key
    public var bytes = 32
    public var encoding = KeyEncoding.hex

    public init() {}

    /// Missing fields keep their defaults, so options saved by another version still load.
    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        func value<T: Decodable>(_ key: CodingKeys, _ fallback: T) -> T { (try? c.decodeIfPresent(T.self, forKey: key)) ?? fallback }
        let d = GeneratorOptions()
        kind = value(.kind, d.kind)
        length = value(.length, d.length)
        uppercase = value(.uppercase, d.uppercase)
        lowercase = value(.lowercase, d.lowercase)
        numbers = value(.numbers, d.numbers)
        symbols = value(.symbols, d.symbols)
        minNumbers = value(.minNumbers, d.minNumbers)
        minSymbols = value(.minSymbols, d.minSymbols)
        avoidAmbiguous = value(.avoidAmbiguous, d.avoidAmbiguous)
        words = value(.words, d.words)
        separator = value(.separator, d.separator)
        capitalize = value(.capitalize, d.capitalize)
        includeNumber = value(.includeNumber, d.includeNumber)
        bytes = value(.bytes, d.bytes)
        encoding = value(.encoding, d.encoding)
    }

    public static let lengthRange = 5...128
    public static let minimumRange = 0...9
    public static let wordsRange = 3...20
    public static let byteSizes = [16, 24, 32, 48, 64]
    public static let separatorLimit = 1

    /// The options with every value in range: at least one character set (lowercase when none is chosen), a length
    /// that fits the minimums, and a key size from `byteSizes`.
    public func normalized() -> GeneratorOptions {
        var o = self
        if !o.uppercase && !o.lowercase && !o.numbers && !o.symbols { o.lowercase = true }
        o.minNumbers = o.minNumbers.clamped(to: Self.minimumRange)
        o.minSymbols = o.minSymbols.clamped(to: Self.minimumRange)
        o.length = max(o.length.clamped(to: Self.lengthRange), o.required.count)
        o.words = o.words.clamped(to: Self.wordsRange)
        o.separator = String(o.separator.prefix(Self.separatorLimit))
        if !Self.byteSizes.contains(o.bytes) {
            o.bytes = Self.byteSizes.min { abs($0 - o.bytes) < abs($1 - o.bytes) } ?? 32
        }
        return o
    }

    /// About how many bits of randomness a value made with these options has.
    public var bits: Int {
        let o = normalized()
        switch o.kind {
        case .password:
            return Int((Double(o.length) * log2(Double(o.alphabet.count))).rounded(.down))
        case .passphrase:
            let perWord = log2(Double(SecretGenerator.words.count))
            let number = o.includeNumber ? log2(10) + log2(Double(o.words)) : 0
            return Int((Double(o.words) * perWord + number).rounded(.down))
        case .key:
            return o.bytes * 8
        }
    }

    // Character sets

    static let upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", ambiguousUpper = "IO"
    static let lower = "abcdefghijkmnopqrstuvwxyz", ambiguousLower = "l"
    static let digits = "23456789", ambiguousDigits = "01"
    public static let symbolSet = "!@#$%^&*"

    var upperSet: [Character] { Array(Self.upper + (avoidAmbiguous ? "" : Self.ambiguousUpper)) }
    var lowerSet: [Character] { Array(Self.lower + (avoidAmbiguous ? "" : Self.ambiguousLower)) }
    var digitSet: [Character] { Array(Self.digits + (avoidAmbiguous ? "" : Self.ambiguousDigits)) }
    var symbolSet: [Character] { Array(Self.symbolSet) }

    /// One set per character that must appear: one for each chosen set, more for the digit and symbol minimums.
    var required: [[Character]] {
        var out: [[Character]] = []
        if uppercase { out.append(upperSet) }
        if lowercase { out.append(lowerSet) }
        if numbers { out += Array(repeating: digitSet, count: max(1, minNumbers)) }
        if symbols { out += Array(repeating: symbolSet, count: max(1, minSymbols)) }
        return out
    }

    /// Every character a password may contain.
    var alphabet: [Character] {
        (uppercase ? upperSet : []) + (lowercase ? lowerSet : []) + (numbers ? digitSet : []) + (symbols ? symbolSet : [])
    }
}

/// Random values for secrets, from the system's secure random number generator.
public enum SecretGenerator {
    public static func generate(_ options: GeneratorOptions) -> String {
        var random = SystemRandomNumberGenerator()
        return generate(options, using: &random)
    }

    /// `random` must be a secure generator outside tests.
    public static func generate<R: RandomNumberGenerator>(_ options: GeneratorOptions, using random: inout R) -> String {
        let o = options.normalized()
        switch o.kind {
        case .password: return password(o, using: &random)
        case .passphrase: return passphrase(o, using: &random)
        case .key: return key(o, using: &random)
        }
    }

    static func password<R: RandomNumberGenerator>(_ o: GeneratorOptions, using random: inout R) -> String {
        var characters = o.required.map { $0.randomElement(using: &random)! }
        let alphabet = o.alphabet
        while characters.count < o.length { characters.append(alphabet.randomElement(using: &random)!) }
        characters.shuffle(using: &random)
        return String(characters)
    }

    static func passphrase<R: RandomNumberGenerator>(_ o: GeneratorOptions, using random: inout R) -> String {
        var chosen = (0..<o.words).map { _ in words.randomElement(using: &random)! }
        if o.capitalize { chosen = chosen.map { $0.prefix(1).uppercased() + $0.dropFirst() } }
        if o.includeNumber {
            let index = Int.random(in: chosen.indices, using: &random)
            chosen[index] += String(Int.random(in: 0...9, using: &random))
        }
        return chosen.joined(separator: o.separator)
    }

    static func key<R: RandomNumberGenerator>(_ o: GeneratorOptions, using random: inout R) -> String {
        let data = Data((0..<o.bytes).map { _ in UInt8.random(in: .min ... .max, using: &random) })
        switch o.encoding {
        case .hex:
            return data.map { String(format: "%02x", $0) }.joined()
        case .base64:
            return data.base64EncodedString()
        case .base64url:
            return data.base64EncodedString()
                .replacingOccurrences(of: "+", with: "-")
                .replacingOccurrences(of: "/", with: "_")
                .replacingOccurrences(of: "=", with: "")
        }
    }
}

extension Comparable {
    fileprivate func clamped(to range: ClosedRange<Self>) -> Self { min(max(self, range.lowerBound), range.upperBound) }
}

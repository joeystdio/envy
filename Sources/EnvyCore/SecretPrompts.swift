import Foundation

/// Secrets the envy command asked the user for, shown one at a time in the order they were asked.
///
/// A coding agent often asks for several secrets in a row, and the app can show only one prompt at a time. The first
/// prompt is the one on screen, or the next to show once nothing else is open. A prompt leaves the line only when the
/// user adds or cancels it, so one that another window pushed aside comes back.
public struct SecretPrompts: Equatable, Sendable {
    public struct Prompt: Equatable, Hashable, Sendable {
        public var project: UUID
        public var key: String
        /// Fill in a random value for the user to accept (envy add --secret --generate).
        public var generate: Bool

        public init(project: UUID, key: String, generate: Bool = false) {
            self.project = project
            self.key = key
            self.generate = generate
        }
    }

    /// Oldest first.
    public private(set) var waiting: [Prompt] = []

    public init() {}

    /// Puts `prompt` at the end of the line, unless one for the same secret is already in it.
    /// Returns how many prompts come before it, and whether it was added.
    @discardableResult
    public mutating func add(_ prompt: Prompt) -> (ahead: Int, added: Bool) {
        if let i = index(of: prompt) { return (i, false) }
        waiting.append(prompt)
        return (waiting.count - 1, true)
    }

    /// The prompt to show now, skipping those for projects that are gone.
    public mutating func next(in config: EnvConfig) -> Prompt? {
        waiting.removeAll { config.project($0.project) == nil }
        return waiting.first
    }

    /// The user added or cancelled `prompt`.
    public mutating func finish(_ prompt: Prompt) {
        if let i = index(of: prompt) { waiting.remove(at: i) }
    }

    /// How many prompts wait behind `prompt`.
    public func behind(_ prompt: Prompt) -> Int {
        index(of: prompt).map { waiting.count - $0 - 1 } ?? waiting.count
    }

    private func index(of prompt: Prompt) -> Int? {
        waiting.firstIndex { $0.project == prompt.project && $0.key == prompt.key }
    }
}

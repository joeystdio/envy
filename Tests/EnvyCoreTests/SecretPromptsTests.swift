import XCTest
@testable import EnvyCore

final class SecretPromptsTests: XCTestCase {
    private let repo = "/Users/me/Developer/api"

    private func config() -> EnvConfig {
        var cfg = EnvConfig()
        cfg.global.variables = [EnvVar(key: "OPENAI_API_KEY", value: "sk-live-123", isSecret: true)]
        cfg.projects = [Project(name: "api", folders: [repo]), Project(name: "web")]
        return cfg
    }

    private func ask(_ args: String..., on cfg: inout EnvConfig, prompts: inout SecretPrompts) throws -> EnvyCommand.Outcome {
        try EnvyCommand.parse(args, cwd: repo).run(on: &cfg, prompts: &prompts, context: .init(directories: [repo], loaded: []))
    }

    // MARK: The line

    func testPromptsWaitInTheOrderAsked() {
        let api = UUID(), web = UUID()
        var prompts = SecretPrompts()
        XCTAssertEqual(prompts.add(.init(project: api, key: "A")).ahead, 0)
        XCTAssertEqual(prompts.add(.init(project: web, key: "B", generate: true)).ahead, 1)
        XCTAssertEqual(prompts.add(.init(project: api, key: "C")).ahead, 2)
        XCTAssertEqual(prompts.waiting.map(\.key), ["A", "B", "C"])
        XCTAssertEqual(prompts.behind(prompts.waiting[0]), 2)
        XCTAssertEqual(prompts.behind(prompts.waiting[2]), 0)
    }

    func testTheSameSecretIsAskedForOnce() {
        let api = UUID(), web = UUID()
        var prompts = SecretPrompts()
        prompts.add(.init(project: api, key: "A"))
        prompts.add(.init(project: api, key: "B"))
        let again = prompts.add(.init(project: api, key: "B", generate: true))
        XCTAssertEqual(again.ahead, 1)
        XCTAssertFalse(again.added)
        // Another project's B is another secret.
        XCTAssertTrue(prompts.add(.init(project: web, key: "B")).added)
        XCTAssertEqual(prompts.waiting.count, 3)
        XCTAssertFalse(prompts.waiting[1].generate)
    }

    func testAddingOrCancellingShowsTheNext() {
        let cfg = config()
        let api = cfg.projects[0].id
        var prompts = SecretPrompts()
        for key in ["A", "B", "C"] { prompts.add(.init(project: api, key: key)) }

        // Shown again until the user adds or cancels it, so one pushed aside by another window comes back.
        XCTAssertEqual(prompts.next(in: cfg)?.key, "A")
        XCTAssertEqual(prompts.next(in: cfg)?.key, "A")

        prompts.finish(.init(project: api, key: "A"))
        XCTAssertEqual(prompts.next(in: cfg)?.key, "B")
        prompts.finish(.init(project: api, key: "B"))
        XCTAssertEqual(prompts.next(in: cfg)?.key, "C")
        prompts.finish(.init(project: api, key: "C"))
        XCTAssertNil(prompts.next(in: cfg))

        // Finishing one that isn't waiting changes nothing.
        prompts.finish(.init(project: api, key: "A"))
        XCTAssertEqual(prompts, SecretPrompts())
    }

    func testSkipsPromptsForDeletedProjects() {
        var cfg = config()
        let api = cfg.projects[0].id, web = cfg.projects[1].id
        var prompts = SecretPrompts()
        prompts.add(.init(project: web, key: "A"))
        prompts.add(.init(project: Project.globalID, key: "B"))
        prompts.add(.init(project: api, key: "C"))
        cfg.projects.removeAll { $0.id == web }
        XCTAssertEqual(prompts.next(in: cfg)?.key, "B")
        XCTAssertEqual(prompts.waiting.map(\.key), ["B", "C"])
    }

    // MARK: What envy add --secret says

    func testSeveralSecretsInARowAllJoinTheLine() throws {
        var cfg = config()
        let before = cfg
        var prompts = SecretPrompts()
        let api = cfg.projects[0].id

        let first = try ask("add", "DB_PASSWORD", "--secret", on: &cfg, prompts: &prompts)
        XCTAssertTrue(first.output.hasPrefix("Opened Envy so the user can paste the value of DB_PASSWORD into api. It's kept in the Keychain"), first.output)

        let second = try ask("add", "JWT_SECRET", "--secret", "--generate", on: &cfg, prompts: &prompts)
        XCTAssertTrue(second.output.hasPrefix(
            "Envy asks the user to accept a random value for JWT_SECRET in api after the 1 prompt before it: it shows one at a time, in the order asked."
        ), second.output)

        let third = try ask("add", "OPENAI_API_KEY", "--secret", "--global", on: &cfg, prompts: &prompts)
        XCTAssertTrue(third.output.hasPrefix(
            "Envy asks the user to paste the value of OPENAI_API_KEY into Global after the 2 prompts before it: it shows one at a time, in the order asked."
        ), third.output)
        XCTAssertTrue(third.output.contains("OPENAI_API_KEY already has a value there; saving replaces it."))
        XCTAssertFalse(third.output.contains("sk-live-123"))
        XCTAssertTrue(third.output.hasSuffix("Tell the user it's waiting for them, then check with: envy list Global"), third.output)

        XCTAssertEqual(prompts.waiting, [
            .init(project: api, key: "DB_PASSWORD"),
            .init(project: api, key: "JWT_SECRET", generate: true),
            .init(project: Project.globalID, key: "OPENAI_API_KEY"),
        ])
        XCTAssertEqual(third.request, .pasteSecret(project: Project.globalID, key: "OPENAI_API_KEY"))
        XCTAssertEqual(cfg, before)
    }

    func testAskingTwiceForTheSameSecretSaysSo() throws {
        var cfg = config()
        var prompts = SecretPrompts()
        _ = try ask("add", "A_TOKEN", "--secret", on: &cfg, prompts: &prompts)
        _ = try ask("add", "B_TOKEN", "--secret", on: &cfg, prompts: &prompts)

        let showing = try ask("add", "A_TOKEN", "--secret", on: &cfg, prompts: &prompts)
        XCTAssertTrue(showing.output.hasPrefix("Envy is already asking the user for A_TOKEN in api, so it didn't ask again."), showing.output)
        let waiting = try ask("add", "B_TOKEN", "--secret", "--project", "api", on: &cfg, prompts: &prompts)
        XCTAssertTrue(waiting.output.hasPrefix(
            "Envy already has B_TOKEN in api waiting for the user, after the 1 prompt before it, so it didn't ask again."
        ), waiting.output)
        XCTAssertEqual(prompts.waiting.map(\.key), ["A_TOKEN", "B_TOKEN"])
    }

    func testAFailedCommandAddsNoPrompt() {
        var cfg = config()
        var prompts = SecretPrompts()
        XCTAssertThrowsError(try ask("add", "A_TOKEN", "--secret", "--project", "nope", on: &cfg, prompts: &prompts))
        XCTAssertThrowsError(try ask("add", "1BAD", "--secret", on: &cfg, prompts: &prompts))
        XCTAssertEqual(prompts, SecretPrompts())
    }

    func testAgentTextsSayHowSeveralSecretsAreAsked() {
        XCTAssertTrue(EnvyCommand.helpText.contains("Several secrets: run envy add NAME --secret for each, one after another."))
        XCTAssertTrue(AgentInstructions.content(for: .rule).contains("Several secrets: run `envy add NAME --secret` for each, one after another."))
        XCTAssertTrue(AgentInstructions.content(for: .skill).contains("Each name shows up in `envy list PROJECT` once it's saved"))
    }
}

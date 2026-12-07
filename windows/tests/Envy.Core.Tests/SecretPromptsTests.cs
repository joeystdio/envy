namespace Envy.Core.Tests;

/// <summary>Secrets the envy command asks for wait in line, so several in a row each get their dialog.</summary>
public class SecretPromptsTests : TempDirectoryTest
{
    const string Repo = @"C:\Users\me\Developer\api";

    static EnvConfig Config() => new(
        new Project("Global", id: Project.GlobalId, variables: [new EnvVar("OPENAI_API_KEY", "sk-live-123", isSecret: true)]),
        [new Project("api"), new Project("web")]);

    static CommandOutcome Ask(EnvConfig config, SecretPrompts prompts, params string[] args) =>
        EnvyCommand.Parse(args, Repo).Run(config, new CommandContext([Repo], []), prompts: prompts);

    // The line

    [Fact]
    public void PromptsWaitInTheOrderAsked()
    {
        Guid api = Guid.NewGuid(), web = Guid.NewGuid();
        var prompts = new SecretPrompts();
        Assert.Equal(0, prompts.Add(new(api, "A")).Ahead);
        Assert.Equal(1, prompts.Add(new(web, "B", Generate: true)).Ahead);
        Assert.Equal(2, prompts.Add(new(api, "C")).Ahead);
        Assert.Equal(["A", "B", "C"], prompts.Waiting.Select(p => p.Key));
        Assert.Equal(2, prompts.Behind(prompts.Waiting[0]));
        Assert.Equal(0, prompts.Behind(prompts.Waiting[2]));
    }

    [Fact]
    public void TheSameSecretIsAskedForOnce()
    {
        Guid api = Guid.NewGuid(), web = Guid.NewGuid();
        var prompts = new SecretPrompts();
        prompts.Add(new(api, "A"));
        prompts.Add(new(api, "B"));
        // Windows names are case-insensitive, so b is the same secret as B.
        Assert.Equal((1, false), prompts.Add(new(api, "b", Generate: true)));
        // Another project's B is another secret.
        Assert.True(prompts.Add(new(web, "B")).Added);
        Assert.Equal(3, prompts.Waiting.Count);
        Assert.False(prompts.Waiting[1].Generate);
    }

    [Fact]
    public void AddingOrCancellingShowsTheNext()
    {
        var config = Config();
        var api = config.Projects[0].Id;
        var prompts = new SecretPrompts();
        var changes = 0;
        prompts.Changed += () => changes++;
        foreach (var key in new[] { "A", "B", "C" }) prompts.Add(new(api, key));
        Assert.Equal(3, changes);

        // Shown again until the user adds or cancels it.
        Assert.Equal("A", prompts.Next(config)?.Key);
        Assert.Equal("A", prompts.Next(config)?.Key);

        prompts.Finish(new(api, "A"));
        Assert.Equal("B", prompts.Next(config)?.Key);
        prompts.Finish(new(api, "B"));
        Assert.Equal("C", prompts.Next(config)?.Key);
        prompts.Finish(new(api, "C"));
        Assert.Null(prompts.Next(config));
        Assert.Equal(6, changes);

        // Finishing one that isn't waiting changes nothing.
        prompts.Finish(new(api, "A"));
        Assert.Empty(prompts.Waiting);
        Assert.Equal(6, changes);
    }

    [Fact]
    public void SkipsPromptsForDeletedProjects()
    {
        var config = Config();
        Guid api = config.Projects[0].Id, web = config.Projects[1].Id;
        var prompts = new SecretPrompts();
        prompts.Add(new(web, "A"));
        prompts.Add(new(Project.GlobalId, "B"));
        prompts.Add(new(api, "C"));
        config.Projects.RemoveAll(p => p.Id == web);
        Assert.Equal("B", prompts.Next(config)?.Key);
        Assert.Equal(["B", "C"], prompts.Waiting.Select(p => p.Key));
    }

    // What envy add --secret says

    [Fact]
    public void SeveralSecretsInARowAllJoinTheLine()
    {
        var config = Config();
        var before = config.Clone();
        var prompts = new SecretPrompts();
        var api = config.Projects[0].Id;

        var first = Ask(config, prompts, "add", "DB_PASSWORD", "--secret", "--project", "api");
        Assert.StartsWith("Opened Envy so the user can paste the value of DB_PASSWORD into api. It's kept in Windows Credential Manager", first.Output);

        var second = Ask(config, prompts, "add", "JWT_SECRET", "--secret", "--generate", "-p", "api");
        Assert.StartsWith("Envy asks the user to accept a random value for JWT_SECRET in api after the 1 prompt before it: it shows one at a time, in the order asked.", second.Output);

        var third = Ask(config, prompts, "add", "OPENAI_API_KEY", "--secret", "--global");
        Assert.StartsWith("Envy asks the user to paste the value of OPENAI_API_KEY into Global after the 2 prompts before it: it shows one at a time, in the order asked.", third.Output);
        Assert.Contains("OPENAI_API_KEY already has a value there; saving replaces it.", third.Output);
        Assert.DoesNotContain("sk-live-123", third.Output);
        Assert.EndsWith("Tell the user it's waiting for them, then check with: envy list Global", third.Output);

        Assert.Equal(
            [new(api, "DB_PASSWORD"), new(api, "JWT_SECRET", Generate: true), new(Project.GlobalId, "OPENAI_API_KEY")],
            prompts.Waiting);
        Assert.Equal(new AppRequest.PasteSecret(Project.GlobalId, "OPENAI_API_KEY"), third.Request);
        Assert.True(config.ContentEquals(before));
    }

    [Fact]
    public void AskingTwiceForTheSameSecretSaysSo()
    {
        var config = Config();
        var prompts = new SecretPrompts();
        Ask(config, prompts, "add", "A_TOKEN", "--secret", "-p", "api");
        Ask(config, prompts, "add", "B_TOKEN", "--secret", "-p", "api");

        Assert.StartsWith("Envy is already asking the user for A_TOKEN in api, so it didn't ask again.",
            Ask(config, prompts, "add", "A_TOKEN", "--secret", "-p", "api").Output);
        Assert.StartsWith("Envy already has B_TOKEN in api waiting for the user, after the 1 prompt before it, so it didn't ask again.",
            Ask(config, prompts, "add", "B_TOKEN", "--secret", "-p", "api").Output);
        Assert.Equal(["A_TOKEN", "B_TOKEN"], prompts.Waiting.Select(p => p.Key));
    }

    [Fact]
    public void AFailedCommandAddsNoPrompt()
    {
        var config = Config();
        var prompts = new SecretPrompts();
        Assert.Throws<EnvyUsageException>(() => Ask(config, prompts, "add", "A_TOKEN", "--secret", "-p", "nope"));
        Assert.Throws<EnvyUsageException>(() => Ask(config, prompts, "add", "1BAD", "--secret", "-p", "api"));
        Assert.Empty(prompts.Waiting);
    }

    [Fact]
    public void TheAppKeepsTheLineAcrossCommands()
    {
        var store = new EnvyStore(new AppPaths(Root));
        CommandRequest Request(params string[] args) => new() { Arguments = [.. args], Context = new RequestContext { Directories = [Root] } };

        var (first, _) = store.HandleCommand(Request("add", "A_TOKEN", "--secret", "--global"));
        var (second, request) = store.HandleCommand(Request("add", "B_TOKEN", "--secret", "--global"));
        Assert.Equal(0, second.ExitCode);
        Assert.True(second.Activate);
        Assert.StartsWith("Opened Envy so the user can paste the value of A_TOKEN", first.Output);
        Assert.StartsWith("Envy asks the user to paste the value of B_TOKEN into Global after the 1 prompt before it", second.Output);
        Assert.Equal(new AppRequest.PasteSecret(Project.GlobalId, "B_TOKEN"), request);
        Assert.Equal(["A_TOKEN", "B_TOKEN"], store.Prompts.Waiting.Select(p => p.Key));
        Assert.Null(store.UndoName);
    }

    [Fact]
    public void AgentTextsSayHowSeveralSecretsAreAsked()
    {
        Assert.Contains("Several secrets: run envy add NAME --secret for each, one after another.", EnvyCommand.HelpText);
        Assert.Contains("Several secrets: run `envy add NAME --secret` for each, one after another.", AgentInstructions.Content(AgentTarget.Kinds.Rule));
        Assert.Contains("Each name shows up in `envy list PROJECT` once it's saved", AgentInstructions.Content(AgentTarget.Kinds.Skill));
    }
}

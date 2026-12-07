namespace Envy.Core;

/// <summary>
/// Secrets the envy command asked the user for, shown one at a time in the order they were asked. A coding agent often
/// asks for several secrets in a row, and the app can show only one dialog at a time. The first prompt is the one on
/// screen, or the next to show once nothing else is open. A prompt leaves the line only when the user adds or cancels it.
/// </summary>
public sealed class SecretPrompts
{
    /// <param name="Generate">Fill in a random value for the user to accept (envy add --secret --generate).</param>
    public sealed record Prompt(Guid Project, string Key, bool Generate = false);

    readonly List<Prompt> waiting = [];

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Prompt> Waiting => waiting;

    /// <summary>Raised when a prompt joins or leaves the line.</summary>
    public event Action? Changed;

    /// <summary>
    /// Puts <paramref name="prompt"/> at the end of the line, unless one for the same secret is already in it. Returns how
    /// many prompts come before it, and whether it was added.
    /// </summary>
    public (int Ahead, bool Added) Add(Prompt prompt)
    {
        if (IndexOf(prompt) is var i and >= 0) return (i, false);
        waiting.Add(prompt);
        Changed?.Invoke();
        return (waiting.Count - 1, true);
    }

    /// <summary>The prompt to show now, skipping those for projects that are gone.</summary>
    public Prompt? Next(EnvConfig config)
    {
        if (waiting.RemoveAll(p => config.Find(p.Project) is null) > 0) Changed?.Invoke();
        return waiting.FirstOrDefault();
    }

    /// <summary>The user added or cancelled <paramref name="prompt"/>.</summary>
    public void Finish(Prompt prompt)
    {
        if (IndexOf(prompt) is var i and >= 0)
        {
            waiting.RemoveAt(i);
            Changed?.Invoke();
        }
    }

    /// <summary>How many prompts wait behind <paramref name="prompt"/>.</summary>
    public int Behind(Prompt prompt) => IndexOf(prompt) is var i and >= 0 ? waiting.Count - i - 1 : waiting.Count;

    int IndexOf(Prompt prompt) => waiting.FindIndex(p => p.Project == prompt.Project && EnvVar.SameKey(p.Key, prompt.Key));
}

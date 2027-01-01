namespace Plantoir.UiTests;

/// <summary>
/// Where the app a window test drives looks for Claude Code, Codex and GitHub
/// Copilot (#1242): the folder a test holds one of these over, with its
/// stand-ins in it, and otherwise an empty one of the run's own. Never this
/// PC's own places, so no press can start an assistant it really has; and a
/// set-up is the pretend one, so none can run a maker's installer.
/// </summary>
internal sealed class AssistantStandIns : IDisposable
{
    private const string LookOnlyIn = "--assistants-only-in-for-tests";
    private const string SetUpsPretendIn = "--assistant-set-ups-pretend-in-for-tests";

    private static readonly object Gate = new();

    /// <summary>The folder held now, or null. Under <see cref="Gate"/>.</summary>
    private static string? _folder;

    private readonly string? _before;

    internal AssistantStandIns(string folder)
    {
        lock (Gate)
        {
            _before = _folder;
            _folder = folder;
        }
    }

    public void Dispose()
    {
        lock (Gate) _folder = _before;
    }

    /// <summary>What <see cref="DrivenApp"/> starts every app with, before the test's own <paramref name="extraArguments"/>; a test that pretends its own set-ups keeps its folder.</summary>
    internal static IReadOnlyList<string> ArgumentsFor(string run, IEnumerable<string>? extraArguments)
    {
        string? held;
        lock (Gate) held = _folder;
        var arguments = new List<string> { LookOnlyIn, held ?? Directory.CreateDirectory(Path.Combine(run, "no-assistants")).FullName };
        if (extraArguments is null || !extraArguments.Contains(SetUpsPretendIn))
        {
            arguments.Add(SetUpsPretendIn);
            arguments.Add(Directory.CreateDirectory(Path.Combine(run, "pretend-set-ups")).FullName);
        }
        return arguments;
    }
}

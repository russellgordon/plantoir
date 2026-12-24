using System;

namespace Plantoir.Core.Assist;

/// <summary>
/// Whether each outside door exists on this PC, asked when the app starts and
/// when its window comes to the front — never while a view draws (#736, the
/// mac's <c>OutsideAssistantPresence</c>). The doors' own tests search PATH
/// and the places the installers use, which is disk work a Problems tab
/// redrawing on every tick must not do.
/// </summary>
public static class OutsideAssistantPresence
{
    private static readonly object Gate = new();
    private static bool _claude, _codex, _copilot, _asked;

    /// <summary>Asks every door again (<see cref="ClaudeCodeLauncher.IsAvailable"/>, <see cref="CodexLauncher.IsAvailable"/>, <see cref="CopilotLauncher.IsAvailable"/>).</summary>
    public static void Refresh()
    {
        bool claude = ClaudeCodeLauncher.IsAvailable, codex = CodexLauncher.IsAvailable, copilot = CopilotLauncher.IsAvailable;
        bool changed;
        lock (Gate)
        {
            changed = !_asked || claude != _claude || codex != _codex || copilot != _copilot;
            _claude = claude;
            _codex = codex;
            _copilot = copilot;
            _asked = true;
        }
        if (changed) Changed?.Invoke();
    }

    /// <summary>
    /// Whether Claude's door was there when last asked. False until the first
    /// <see cref="Refresh"/> has finished — which never asks the disk itself,
    /// so a view that draws first shows no button and gets
    /// <see cref="Changed"/> a moment later.
    /// </summary>
    public static bool ClaudeIsInstalled { get { lock (Gate) return _claude; } }

    /// <summary>Whether Codex's door was there when last asked; false until the first <see cref="Refresh"/>.</summary>
    public static bool CodexIsInstalled { get { lock (Gate) return _codex; } }

    /// <summary>
    /// Whether GitHub Copilot's door was there when last asked; false until the
    /// first <see cref="Refresh"/>. A menu being built asks this and never the
    /// launcher, which reads the program's signature.
    /// </summary>
    public static bool CopilotIsInstalled { get { lock (Gate) return _copilot; } }

    /// <summary>What a refresh found differs from what was known (raised on the refreshing thread).</summary>
    public static event Action? Changed;
}

/// <summary>
/// What a door that did not open says (<c>outsideAgents.agents[].didNotOpenTitle</c>
/// and <c>couldNotStart</c>), in one place, so Revise With ▸ and Fix with…
/// say the same thing. Pinned against the contract by <c>FixWithAssistantContractTests</c>.
/// </summary>
public static class OutsideDoorWording
{
    public const string ClaudeDidNotOpenTitle = "Claude didn’t open.";
    public const string CodexDidNotOpenTitle = "Codex didn’t open.";
    public const string CopilotDidNotOpenTitle = "GitHub Copilot didn’t open.";

    /// <summary><c>agents[copilot].stoppedAtOnce.sentence</c>.</summary>
    public const string CopilotStoppedAtOnce =
        "GitHub Copilot stopped as soon as it started. It may need updating: open it once on its own, or ask for help.";

    public static string ClaudeCouldNotStart(string course) =>
        $"Plantoir couldn’t start a Claude session for {course}. If Claude Code was updated or moved recently, restarting Plantoir may be enough.";

    public static string CodexCouldNotStart(string course) =>
        $"Plantoir couldn’t start a Codex session for {course}. If Codex was updated or moved recently, restarting Plantoir may be enough.";

    public static string CopilotCouldNotStart(string course) =>
        $"Plantoir couldn’t start a GitHub Copilot session for {course}. If GitHub Copilot was updated or moved recently, restarting Plantoir may be enough.";

    public static string DidNotOpenTitle(FixWithAssistant.Assistant assistant) => assistant switch
    {
        FixWithAssistant.Assistant.Claude => ClaudeDidNotOpenTitle,
        FixWithAssistant.Assistant.Codex => CodexDidNotOpenTitle,
        _ => CopilotDidNotOpenTitle,
    };

    public static string CouldNotStart(FixWithAssistant.Assistant assistant, string course) => assistant switch
    {
        FixWithAssistant.Assistant.Claude => ClaudeCouldNotStart(course),
        FixWithAssistant.Assistant.Codex => CodexCouldNotStart(course),
        _ => CopilotCouldNotStart(course),
    };

    /// <summary>
    /// The click-time refusal both Revise With ▸ and Fix with… make (#468;
    /// <c>fixWith.atTheClick</c>): while any assistant holds the course — a
    /// session can start between the menu or the tab drawing and the click —
    /// each cause in its own words: an outside session, by its
    /// assistant's name (<c>finishTheClaudeSessionFirst</c>), or this app's own window. Null
    /// when nothing holds it.
    /// </summary>
    public static (string Title, string Message)? RefusedWhileRevised(string folder, string courseCode)
    {
        if (!Plantoir.Core.Models.CourseActivity.IsAssisting(folder, courseCode)) return null;
        return (AssistWording.CourseIsAlreadyBeingRevised(courseCode),
                Plantoir.Core.Models.CourseActivity.RevisingAssistant(folder, courseCode) is { } assistant
                    ? AssistWording.FinishTheClaudeSessionFirst(assistant)
                    : WindowHoldWording.FinishInThatWindowFirst);
    }
}

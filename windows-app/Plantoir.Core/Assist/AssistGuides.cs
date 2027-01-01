using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// What <c>read_guide</c> answers (#1243; the mac's <c>AssistGuides.swift</c>):
/// a guide the app ships, whole, for an assistant that cannot open the guide's
/// file. The sentences are <c>assist-cases.json</c> →
/// <c>outsideAssistantTools.guides</c>.
/// </summary>
public static class AssistGuides
{
    /// <summary>What Claude Code reads in a listed tool's <c>_meta</c>.</summary>
    public const string LargestAnswerKey = "anthropic/maxResultSizeChars";

    /// <summary>How long an answer may be before Claude Code keeps it in a file instead of showing it. A double, as <c>McpMeta</c> takes.</summary>
    public const double LargestAnswerInCharacters = 200_000;

    /// <summary>
    /// The guide's whole text, or why there is none. The name is only ever
    /// compared with the guides there are, never made into a path.
    /// </summary>
    /// <param name="guidanceFolder">The app's own <c>support\agent_guidance</c>.</param>
    public static string Answer(string asked, string guidanceFolder)
    {
        string name = asked.Trim();
        var names = new List<string>();
        foreach (string folder in AgentGuidance.SkillFolders(guidanceFolder))
        {
            string guide = Path.GetFileName(folder);
            names.Add(guide);
            if (guide != name) continue;
            try { return AgentGuidance.ReadBundledBody(Path.Combine(folder, "SKILL.md")); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                return CouldNotRead(name);
            }
        }
        return names.Count == 0 ? CouldNotRead(name) : NoSuchGuide(name, names);
    }

    /// <summary>A name that is no guide's: the right names, one on each line.</summary>
    public static string NoSuchGuide(string asked, IReadOnlyList<string> guides)
    {
        var lines = new List<string> { $"There is no Plantoir guide called “{asked}”. The guides are:" };
        foreach (string guide in guides) lines.Add($"- {guide}");
        return string.Join("\n", lines);
    }

    public static string CouldNotRead(string guide) =>
        $"Plantoir could not read its own copy of the guide “{guide}”. The same guide is in the " +
        $"working folder, at .agents/skills/{guide}/SKILL.md.";
}

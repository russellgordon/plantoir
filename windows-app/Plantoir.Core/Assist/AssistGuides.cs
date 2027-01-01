using System.Globalization;
using System.Text.Json;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// What <c>read_guide</c> answers (#1243; the mac's <c>AssistGuides.swift</c>):
/// a guide the app ships, for an assistant that cannot open the guide's file,
/// a long one in numbered parts because an assistant may be shown only so much
/// of one answer. The sentences are <c>assist-cases.json</c> →
/// <c>outsideAssistantTools.guides</c>.
/// </summary>
public static class AssistGuides
{
    /// <summary>The longest a part's own text may be, without the added lines.</summary>
    public const int PartCharacters = 20_000;

    /// <summary>Closes the last part of a guide in parts.</summary>
    public const string ThatIsAll = "That is the whole guide.";

    /// <summary>
    /// The guide's text, one part of it when it is long, or why there is none. The name is only ever
    /// compared with the guides there are, never made into a path.
    /// </summary>
    /// <param name="part">Counted from 1.</param>
    /// <param name="guidanceFolder">The app's own <c>support\agent_guidance</c>.</param>
    public static string Answer(string asked, int part, string guidanceFolder)
    {
        string name = asked.Trim();
        var names = new List<string>();
        foreach (string folder in AgentGuidance.SkillFolders(guidanceFolder))
        {
            string guide = Path.GetFileName(folder);
            names.Add(guide);
            if (guide != name) continue;
            string text;
            try { text = AgentGuidance.ReadBundledBody(Path.Combine(folder, "SKILL.md")); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                return CouldNotRead(name);
            }
            var parts = Parts(text, PartCharacters);
            return part < 1 || part > parts.Count ? NoSuchPart(name, parts.Count) : Said(part, parts, name);
        }
        return names.Count == 0 ? CouldNotRead(name) : NoSuchGuide(name, names);
    }

    /// <summary>
    /// The part a call asks for: the first when it is left out or null, and 0,
    /// which is no part, for anything that is not a whole number.
    /// </summary>
    public static int PartAsked(JsonElement? value)
    {
        if (value is not { } asked || asked.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return 1;
        if (asked.ValueKind == JsonValueKind.Number)
            return asked.TryGetDouble(out double number) && number == Math.Floor(number) && Math.Abs(number) <= int.MaxValue
                ? (int)number : 0;
        return asked.ValueKind == JsonValueKind.String
               && int.TryParse(asked.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int part) ? part : 0;
    }

    /// <summary>
    /// The guide's text in order, cut only where a section starts, each part
    /// taking as many whole sections as fit. Joined, they are the text again.
    /// </summary>
    public static IReadOnlyList<string> Parts(string text, int atMost)
    {
        var found = new List<string>();
        string current = "";
        foreach (string section in Sections(text))
        {
            if (current.Length > 0 && current.Length + section.Length > atMost)
            {
                found.Add(current);
                current = "";
            }
            current += section;
        }
        found.Add(current);
        return found;
    }

    /// <summary>
    /// The text before the first <c>## </c> line, then each <c>## </c> line with
    /// what follows it. One inside a code block is part of the block.
    /// </summary>
    private static List<string> Sections(string text)
    {
        var found = new List<string>();
        int start = 0;
        int lineStart = 0;
        string? openFence = null;
        while (lineStart < text.Length)
        {
            int newline = text.IndexOf('\n', lineStart);
            int next = newline < 0 ? text.Length : newline + 1;
            string line = text[lineStart..next];
            if (openFence is null && lineStart > start && line.StartsWith("## ", StringComparison.Ordinal))
            {
                found.Add(text[start..lineStart]);
                start = lineStart;
            }
            openFence = FenceAfter(line, openFence);
            lineStart = next;
        }
        found.Add(text[start..]);
        return found;
    }

    /// <summary>The code fence still open after <paramref name="line"/>, null when there is none.</summary>
    private static string? FenceAfter(string line, string? openFence)
    {
        string words = line.Trim();
        if (words.Length == 0 || (words[0] != '`' && words[0] != '~')) return openFence;
        string rest = words.TrimStart(words[0]);
        string run = words[..^rest.Length];
        if (openFence is not null)
            return run.StartsWith(openFence, StringComparison.Ordinal) && rest.Length == 0 ? null : openFence;
        return run.Length >= 3 && !rest.Contains('`') ? run : null;
    }

    /// <summary>One part as it is handed over. A guide in one part has nothing added.</summary>
    private static string Said(int part, IReadOnlyList<string> parts, string guide)
    {
        if (parts.Count == 1) return parts[0];
        string closing = part == parts.Count ? ThatIsAll : MoreToRead(guide, part + 1);
        return Opening(part, parts.Count, guide) + "\n\n" + parts[part - 1] + "\n" + closing;
    }

    // ---- The sentences ---------------------------------------------------

    public static string Opening(int part, int parts, string guide) => $"Part {part} of {parts} of the guide {guide}.";

    public static string MoreToRead(string guide, int next) =>
        "This is not the whole guide. Before you write anything, call read_guide again with guide " +
        $"{guide} and part {next}.";

    public static string NoSuchPart(string guide, int parts) => parts == 1
        ? $"The guide {guide} is all in one part. Ask for part 1."
        : $"The guide {guide} has {parts} parts. Ask for a part from 1 to {parts}.";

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

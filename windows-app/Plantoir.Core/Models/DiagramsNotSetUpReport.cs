using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// Why a build could not set up a site's diagrams (#566, ruling 232.1; <c>shared-rules.json</c>, <c>mermaidDiagrams.marker</c>).
/// The build says in its own output what students will see; the computer's reason is on this hidden line only, and goes
/// on the trail so that a problem report has it. Read like <see cref="KeptByUndoLeftOffReport"/>, through
/// <see cref="Plantoir.Core.Scripting.BuildMachineLines"/>.Record.
/// </summary>
public sealed record DiagramsNotSetUpReport(string Course, int Section, string What, string Reason)
{
    public const string Marker = "PLANTOIR_DIAGRAMS:";

    /// <summary><c>mermaidDiagrams.marker.trail.whatWords</c>; null for a word this app does not know.</summary>
    public static string? WordsFor(string what) => what switch
    {
        "notChecked" => "the build could not look through the pages for diagrams",
        "notCopied" => "the build could not put what draws diagrams on the website",
        "notServed" => "the build left the diagrams coming from another website",
        _ => null,
    };

    /// <summary><c>mermaidDiagrams.marker.trail.line</c>, after the course and section the trail puts in front.</summary>
    public string TrailSentence => $"{WordsFor(What)}: {Reason}";

    /// <summary>The report a line carries; null for any other line, one cut short, or one that names nothing this app knows.</summary>
    public static DiagramsNotSetUpReport? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            if (JsonNode.Parse(line[(at + Marker.Length)..].Trim()) is not JsonObject report) return null;
            string course = report["course"]?.GetValue<string>() ?? "";
            int section = report["section"]?.GetValue<int>() ?? 0;
            string what = report["what"]?.GetValue<string>() ?? "";
            string? reason = report["reason"]?.GetValue<string>();
            if (course.Length == 0 || section <= 0 || WordsFor(what) is null || reason is null) return null;
            return new DiagramsNotSetUpReport(course, section, what, reason);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

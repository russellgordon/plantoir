using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// How many files and folders kept by Undo a build left off the website, a
/// folder as one (#1068, rulings 211.11 and 218.1; <c>shared-rules.json</c>, <c>keptByUndoOffTheWebsite.marker</c>).
/// Read like <see cref="HowITeachKeptOffReport"/>, through
/// <see cref="Plantoir.Core.Scripting.BuildMachineLines"/>.Record. Never a name.
/// </summary>
public sealed record KeptByUndoLeftOffReport(string Course, int Section, int Count)
{
    public const string Marker = "PLANTOIR_KEPT_BY_UNDO:";

    /// <summary><c>keptByUndoOffTheWebsite.trailLine</c>, worded as the mac words it.</summary>
    public string TrailSentence =>
        $"the build left {Count} {(Count == 1 ? "page or folder" : "pages or folders")} kept by Undo off the website";

    /// <summary>The report a line carries; null for any other line, one cut short, or one that counts nothing.</summary>
    public static KeptByUndoLeftOffReport? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            if (JsonNode.Parse(line[(at + Marker.Length)..].Trim()) is not JsonObject report) return null;
            string course = report["course"]?.GetValue<string>() ?? "";
            int section = report["section"]?.GetValue<int>() ?? 0;
            int count = report["count"]?.GetValue<int>() ?? 0;
            if (course.Length == 0 || section <= 0 || count <= 0) return null;
            return new KeptByUndoLeftOffReport(course, section, count);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

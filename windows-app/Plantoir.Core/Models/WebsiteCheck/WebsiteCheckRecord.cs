using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// What the last website check of a section found (#1233; the mac's
/// <c>WebsiteCheckRecord.swift</c>):
/// <c>&lt;builds root&gt;\&lt;COURSE&gt;\section&lt;N&gt;\.website-check.json</c>,
/// beside the build's own <c>.problems.json</c> and written by this app alone
/// (<c>contracts/shared-rules.json</c> → <c>websiteCheck.record</c>).
/// </summary>
public sealed record WebsiteCheckRecord(string Course, int Section, string Deploy, IReadOnlyList<SectionProblemRow> Rows)
{
    public const string FileName = ".website-check.json";

    /// <summary>The only version this app reads.</summary>
    public const int Version = 1;

    private static readonly JsonSerializerOptions Form = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string PathFor(string sectionOutput) => Path.Combine(sectionOutput, FileName);

    /// <summary>The record at <paramref name="path"/>, or null when there is none this app can read. Never throws.</summary>
    public static WebsiteCheckRecord? Read(string path) => ObjectAt(path) is not { } root
        ? null
        : new WebsiteCheckRecord(
            SectionProblemsRecord.Text(root["course"]), SectionProblemsRecord.Int(root["section"]) ?? 0, SectionProblemsRecord.Text(root["deploy"]),
            RowsIn(root).Select(SectionProblemRow.Parse).OfType<SectionProblemRow>().ToList());

    /// <summary>The rows of the record at <paramref name="path"/>, as they are written.</summary>
    public static IReadOnlyList<JsonObject> RowsAsWritten(string path) =>
        ObjectAt(path) is { } root ? RowsIn(root) : Array.Empty<JsonObject>();

    /// <summary>
    /// Writes a finished check, whole and in one step. False when it could not
    /// be written: the Problems tab then keeps what it had. Never makes the
    /// section's folder: with no build of the section here there is none.
    /// </summary>
    /// <param name="checkedAt">Null for a section looked at for the first time, not checked.</param>
    public static bool Write(string path, string course, int section, string deploy, string? checkedAt,
                             IReadOnlyList<WebsiteCheckPageResult> pages, IReadOnlyList<JsonObject> rows)
    {
        var notChecked = pages.Where(page => page.CouldNotBeChecked).Select(page => page.Place).ToList();
        var root = new JsonObject
        {
            ["version"] = Version, ["course"] = course, ["section"] = section, ["deploy"] = deploy,
            ["pagesChecked"] = pages.Count - notChecked.Count,
            ["pagesNotChecked"] = new JsonArray(notChecked.Select(place => (JsonNode?)JsonValue.Create(place)).ToArray()),
            ["rows"] = new JsonArray(rows.Select(row => (JsonNode?)row.DeepClone()).ToArray()),
        };
        if (checkedAt is not null) root["checkedAt"] = checkedAt;
        try
        {
            if (!Directory.Exists(Path.GetDirectoryName(path))) return false;
            AgentGuidance.WriteAtomically(path, root.ToJsonString(Form));
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>The time a check ends, as the record says it: UTC, ISO 8601.</summary>
    public static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static JsonObject? ObjectAt(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = SectionProblemsRecord.OpenShared(path);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return JsonNode.Parse(reader.ReadToEnd()) is JsonObject root && SectionProblemsRecord.Int(root["version"]) == Version ? root : null;
        }
        catch (Exception) { return null; }
    }

    private static IReadOnlyList<JsonObject> RowsIn(JsonObject root) =>
        root["rows"] is JsonArray rows ? rows.OfType<JsonObject>().ToList() : Array.Empty<JsonObject>();
}

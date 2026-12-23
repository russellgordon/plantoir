using System.Text.Json.Nodes;

namespace Plantoir.Core.Catalogs;

public sealed record CourseNames(string Formal, string Short);

/// <summary>
/// Ontario course-name lookup from support/ontario_secondary_courses.json —
/// the same file the CLI wizard consults. Codes are trimmed and uppercased
/// before lookup; unknown and club codes return null.
/// </summary>
public sealed class CourseNameCatalog
{
    private readonly Dictionary<string, CourseNames> _entries = new();

    private static readonly Lazy<CourseNameCatalog> _shared = new(LoadBuiltIn);

    /// <summary>
    /// The one copy, Ontario and British Columbia, built into Plantoir.Core:
    /// the app, the assistants' server and the scheduled run all show a course
    /// with no name by it. Loaded once and never changed, so any thread may
    /// read it.
    /// </summary>
    public static CourseNameCatalog Shared => _shared.Value;

    private static CourseNameCatalog LoadBuiltIn()
    {
        var catalog = new CourseNameCatalog();
        foreach (string file in new[] { "ontario_secondary_courses.json", "british_columbia_secondary_courses.json" })
        {
            using Stream stream = typeof(CourseNameCatalog).Assembly.GetManifestResourceStream(file)
                ?? throw new InvalidOperationException($"Plantoir.Core was built without {file}.");
            catalog.Add(JsonNode.Parse(stream));
        }
        return catalog;
    }

    private void Add(JsonNode? parsed)
    {
        if (parsed is not JsonObject root) return;
        foreach (var (code, value) in root)
        {
            if (value is not JsonObject entry) continue;
            if (entry["formal_name"] is not JsonValue f || !f.TryGetValue<string>(out string? formal)) continue;
            if (entry["short_name"] is not JsonValue s || !s.TryGetValue<string>(out string? shortName)) continue;
            _entries[code] = new CourseNames(formal, shortName);
        }
    }

    public static CourseNameCatalog Load(params string[] jsonPaths)
    {
        var catalog = new CourseNameCatalog();
        foreach (var jsonPath in jsonPaths)
        {
            if (!File.Exists(jsonPath)) continue;
            try
            {
                catalog.Add(JsonNode.Parse(File.ReadAllBytes(jsonPath)));
            }
            catch { }
        }
        return catalog;
    }

    public CourseNames? Names(string code)
    {
        string key = code.Trim().ToUpperInvariant();
        return _entries.TryGetValue(key, out CourseNames? names) ? names : null;
    }

    public string? DefaultName(string code) => Names(code)?.Short;

    public int Count => _entries.Count;

    /// <summary>Every known code and its names, for a picker to search over.</summary>
    public IEnumerable<(string Code, CourseNames Names)> AllEntries() =>
        _entries.Select(e => (e.Key, e.Value));
}

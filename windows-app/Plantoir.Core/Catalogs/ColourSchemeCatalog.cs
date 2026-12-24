using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Catalogs;

/// <summary>One colour scheme from support/colour_schemes.json.</summary>
public sealed record ColourScheme(string Id, string Name,
    IReadOnlyDictionary<string, string> LightModeColors,
    IReadOnlyDictionary<string, string> DarkModeColors)
{
    /// <summary>False only for an entry kept for the courses that already store its id (#891).</summary>
    public bool IsListed { get; init; } = true;

    /// <summary>The listed entry an unlisted one is the same as, by id.</summary>
    public string? SameAs { get; init; }

    /// <summary>Light-mode swatches in fixed order, skipping absent keys.</summary>
    public IReadOnlyList<string> SwatchValues =>
        new[] { "secondary", "tertiary", "dark", "light" }
            .Where(LightModeColors.ContainsKey)
            .Select(k => LightModeColors[k])
            .ToList();
}

/// <summary>
/// What one colour-scheme picker shows: each row's id and name, and the row
/// that is chosen, or -1 when the stored id is in no row.
/// </summary>
public sealed record ColourSchemeRows(IReadOnlyList<string> Ids, IReadOnlyList<string> Names, int SelectedIndex);

/// <summary>
/// Loads support/colour_schemes.json — the same file the CLI picker reads.
/// Tolerates either a bare array or {"schemes": [...]}; all failures
/// degrade to an empty catalog, never a crash.
/// </summary>
public static class ColourSchemeCatalog
{
    public static IReadOnlyList<ColourScheme> Load(string jsonPath)
    {
        try { return Parse(File.ReadAllBytes(jsonPath)); }
        catch { return Array.Empty<ColourScheme>(); }
    }

    public static IReadOnlyList<ColourScheme> Parse(byte[] json)
    {
        try
        {
            JsonNode? root = JsonNode.Parse(json);
            JsonArray? array = root as JsonArray ?? (root as JsonObject)?["schemes"] as JsonArray;
            if (array is null) return Array.Empty<ColourScheme>();
            var schemes = new List<ColourScheme>();
            foreach (JsonNode? element in array)
            {
                if (element is not JsonObject obj) continue;
                if (obj["id"] is not JsonValue idValue || !idValue.TryGetValue<string>(out string? id)) continue;
                string name = obj["name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out string? n) ? n : id;
                schemes.Add(new ColourScheme(id, name,
                    ColorMap(obj, "lightMode"), ColorMap(obj, "darkMode"))
                {
                    IsListed = !(obj["listed"] is JsonValue listed && listed.TryGetValue<bool>(out bool isListed) && !isListed),
                    SameAs = obj["sameAs"] is JsonValue sameAs && sameAs.TryGetValue<string>(out string? twin) ? twin : null,
                });
            }
            return schemes;
        }
        catch { return Array.Empty<ColourScheme>(); }
    }

    /// <summary>
    /// The schemes a picker offers a section whose stored id is
    /// <paramref name="sectionSchemeId"/>, in the file's order
    /// (<c>shared-rules.json</c> → <c>colourSchemePicker</c>, #891). An
    /// unlisted scheme is offered only to the section that stores it, in the
    /// place of the listed one it is the same as, so a name shows once.
    /// </summary>
    public static IReadOnlyList<ColourScheme> SchemesToList(string sectionSchemeId, IReadOnlyList<ColourScheme> schemes)
    {
        var own = schemes.FirstOrDefault(scheme => scheme.Id == sectionSchemeId && !scheme.IsListed);
        var listed = new List<ColourScheme>();
        foreach (var scheme in schemes)
        {
            if (scheme.IsListed ? own?.SameAs != scheme.Id : scheme.Id == sectionSchemeId)
                listed.Add(scheme);
        }
        return listed;
    }

    /// <summary>
    /// The rows of the picker. A section with no scheme chosen has a row that
    /// says so; a stored id that is in no entry chooses NO row, never the
    /// first one, which would name colours the course does not have (#920).
    /// </summary>
    public static ColourSchemeRows RowsFor(string sectionSchemeId, IReadOnlyList<ColourScheme> schemes)
    {
        var ids = new List<string>();
        var names = new List<string>();
        if (sectionSchemeId.Length == 0)
        {
            ids.Add("");
            names.Add(CourseSettingsWording.ColourSchemeNoneChosen);
        }
        foreach (var scheme in SchemesToList(sectionSchemeId, schemes))
        {
            ids.Add(scheme.Id);
            names.Add(scheme.Name);
        }
        return new ColourSchemeRows(ids, names, ids.IndexOf(sectionSchemeId));
    }

    private static IReadOnlyDictionary<string, string> ColorMap(JsonObject scheme, string mode)
    {
        var map = new Dictionary<string, string>();
        if (scheme["colors"] is JsonObject colors && colors[mode] is JsonObject modeMap)
            foreach (var (key, value) in modeMap)
                if (value is JsonValue v && v.TryGetValue<string>(out string? s)) map[key] = s;
        return map;
    }
}

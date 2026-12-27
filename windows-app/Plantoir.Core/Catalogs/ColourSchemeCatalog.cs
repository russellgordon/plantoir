using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Catalogs;

/// <summary>
/// One colour scheme from support/colour_schemes.json. In both maps
/// <c>secondary</c>, the link colour, is the one a published site wears, not
/// always the one written in that file (#1195).
/// </summary>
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
/// Loads support/colour_schemes.json — the same file the CLI picker reads —
/// with each look's link colour from contracts/scheme-colours.json, the one a
/// published site wears (#1195): this app works no colour out.
/// Tolerates either a bare array or {"schemes": [...]}; all failures
/// degrade to an empty catalog, never a crash.
/// </summary>
public static class ColourSchemeCatalog
{
    /// <param name="recipeFolder">The folder that holds <c>support</c> and <c>contracts</c>.</param>
    public static IReadOnlyList<ColourScheme> Load(string recipeFolder)
    {
        byte[] schemes;
        try { schemes = File.ReadAllBytes(Path.Combine(recipeFolder, "support", "colour_schemes.json")); }
        catch { return Array.Empty<ColourScheme>(); }
        byte[]? linkColours;
        try { linkColours = File.ReadAllBytes(Path.Combine(recipeFolder, "contracts", "scheme-colours.json")); }
        catch { linkColours = null; }
        return Parse(schemes, linkColours);
    }

    /// <summary>Without <paramref name="linkColours"/> (contracts/scheme-colours.json) the link colours are the schemes' own.</summary>
    public static IReadOnlyList<ColourScheme> Parse(byte[] json, byte[]? linkColours = null)
    {
        try
        {
            var links = LinkColours(linkColours);
            JsonNode? root = JsonNode.Parse(json);
            JsonArray? array = root as JsonArray ?? (root as JsonObject)?["schemes"] as JsonArray;
            if (array is null) return Array.Empty<ColourScheme>();
            var schemes = new List<ColourScheme>();
            foreach (JsonNode? element in array)
            {
                if (element is not JsonObject obj) continue;
                if (obj["id"] is not JsonValue idValue || !idValue.TryGetValue<string>(out string? id)) continue;
                string name = obj["name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out string? n) ? n : id;
                string? twinOf = obj["sameAs"] is JsonValue sameAs && sameAs.TryGetValue<string>(out string? twin) ? twin : null;
                // An unlisted scheme has the looks of the one it is the same as.
                schemes.Add(new ColourScheme(id, name,
                    ColorMap(obj, "lightMode", twinOf ?? id, links), ColorMap(obj, "darkMode", twinOf ?? id, links))
                {
                    IsListed = !(obj["listed"] is JsonValue listed && listed.TryGetValue<bool>(out bool isListed) && !isListed),
                    SameAs = twinOf,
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

    /// <summary>The link colour a published site wears, by scheme id and look (<c>scheme-colours.json</c> → <c>looks</c>).</summary>
    private static IReadOnlyDictionary<(string Scheme, string Look), string> LinkColours(byte[]? json)
    {
        var links = new Dictionary<(string Scheme, string Look), string>();
        if (json is null) return links;
        try
        {
            foreach (JsonNode? look in JsonNode.Parse(json)!["looks"]!.AsArray())
                links[(look!["scheme"]!.GetValue<string>(), look["look"]!.GetValue<string>())] = look["link"]!.GetValue<string>();
        }
        catch { links.Clear(); }
        return links;
    }

    private static IReadOnlyDictionary<string, string> ColorMap(JsonObject scheme, string mode, string looksOf,
        IReadOnlyDictionary<(string Scheme, string Look), string> links)
    {
        var map = new Dictionary<string, string>();
        if (scheme["colors"] is JsonObject colors && colors[mode] is JsonObject modeMap)
            foreach (var (key, value) in modeMap)
                if (value is JsonValue v && v.TryGetValue<string>(out string? s)) map[key] = s;
        if (map.ContainsKey("secondary") && links.TryGetValue((looksOf, mode), out string? link)) map["secondary"] = link;
        return map;
    }
}

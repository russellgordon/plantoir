using System.Text;
using System.Text.Json;

namespace Plantoir.Core.Assist;

/// <summary>
/// Which Netlify record a deploy of a section reads, by <c>deploy.py</c>'s own
/// rule (<c>load_netlify_marker</c>; <c>contracts/shared-rules.json</c> →
/// <c>undo.netlifyRecordCasesHow</c>), and the site it then goes on with (#949
/// S7b3a; the mac's <c>LegacyNetlifyRecord</c>). A current record that parses
/// as JSON wins, whatever it holds; else a legacy record that parses, which the
/// deploy migrates; else none, and the deploy starts a new website. The site a
/// deploy goes on with is the section's website: only a section with one is
/// released by a rollover, and only then is anything moved.
/// </summary>
/// <remarks>
/// Windows keeps a legacy record in two homes (the build root, where this
/// platform's <c>deploy.py</c> reads it, then a course's <c>.merged_output</c>
/// carried from a Mac); the first that parses, in that order, is the one read.
/// Stateless: every function reads the disk and returns.
/// </remarks>
public static class NetlifyRecords
{
    // ---- Stored properties ----

    /// <summary>A leftover's family: a legacy record brought in that no deploy reads.</summary>
    internal const string FromBuiltOutput = "from-built-output";

    /// <summary>A leftover's family: a current record no deploy can parse, moved out of the way.</summary>
    internal const string Unreadable = "unreadable";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ---- Functions ----

    /// <summary>
    /// What a record's bytes parse to as <c>deploy.py</c> reads them
    /// (<c>json.loads(path.read_text(encoding="utf-8"))</c>), or null when they
    /// do not parse: strict UTF-8, no byte order mark (Python's <c>json</c>
    /// refuses one), any JSON value, <c>null</c> included.
    /// </summary>
    public static JsonElement? Parsed(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return null;
        string text;
        try { text = StrictUtf8.GetString(bytes); }
        catch (ArgumentException) { return null; }
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A file's bytes, or null when it is not a file or cannot be read now.</summary>
    internal static byte[]? BytesOf(string path)
    {
        if (!File.Exists(path)) return null;
        try { return File.ReadAllBytes(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether a file there parses as a deploy reads it.</summary>
    internal static bool Parses(string path) => BytesOf(path) is { } bytes && Parsed(bytes) is not null;

    /// <summary>
    /// The record a deploy reads now: <paramref name="current"/> when it
    /// parses, else the first of <paramref name="legacies"/> that parses, else
    /// null (the deploy starts a new website).
    /// </summary>
    public static string? RecordADeployReads(string current, IReadOnlyList<string> legacies)
    {
        if (Parses(current)) return current;
        foreach (string legacy in legacies)
        {
            if (Parses(legacy)) return legacy;
        }
        return null;
    }

    /// <summary>
    /// The site a deploy goes on with now (<see cref="RecordADeployReads"/>,
    /// then <see cref="SiteNamedBy"/>); null when a deploy would start a new website.
    /// </summary>
    public static string? SiteADeployGoesOnWith(string current, IReadOnlyList<string> legacies)
    {
        string? read = RecordADeployReads(current, legacies);
        if (read is null || BytesOf(read) is not { } bytes || Parsed(bytes) is not { } parsed) return null;
        return SiteNamedBy(parsed);
    }

    /// <summary>
    /// The site a parsed record names: an object whose <c>id</c> is a string
    /// that is not empty, else its <c>site_id</c> (the mac's <c>siteNamed(by:)</c>).
    /// </summary>
    public static string? SiteNamedBy(JsonElement parsed)
    {
        if (parsed.ValueKind != JsonValueKind.Object) return null;
        foreach (string key in new[] { "id", "site_id" })
        {
            if (parsed.TryGetProperty(key, out JsonElement id) && id.ValueKind == JsonValueKind.String
                && !string.IsNullOrEmpty(id.GetString()))
                return id.GetString();
        }
        return null;
    }

    /// <summary>A leftover's name: <c>section&lt;N&gt;.&lt;family&gt;.json</c>, then <c>.&lt;k&gt;.json</c> from 2.</summary>
    internal static string LeftoverName(string family, int section, int number) =>
        number <= 1 ? $"section{section}.{family}.json"
                    : $"section{section}.{family}.{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}.json";

    /// <summary>The first leftover name of the family that is free in <paramref name="folder"/>.</summary>
    internal static string NextFreeLeftover(string folder, string family, int section)
    {
        for (int number = 1; ; number++)
        {
            string place = Path.Combine(folder, LeftoverName(family, section, number));
            if (!File.Exists(place) && !Directory.Exists(place)) return place;
        }
    }

    /// <summary>The section's leftovers of one family in <paramref name="folder"/>, by name; never a kept copy.</summary>
    internal static List<string> Leftovers(string folder, string family, int section)
    {
        var leftovers = new List<string>();
        if (!Directory.Exists(folder)) return leftovers;
        string first = $"section{section}.{family}.json";
        string start = $"section{section}.{family}.";
        foreach (string path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            if (name == first) { leftovers.Add(path); continue; }
            if (!name.StartsWith(start, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)
                || name.Length <= start.Length + ".json".Length) continue;
            string middle = name[start.Length..^".json".Length];
            if (int.TryParse(middle, System.Globalization.NumberStyles.None,
                             System.Globalization.CultureInfo.InvariantCulture, out int number) && number >= 2)
                leftovers.Add(path);
        }
        return leftovers;
    }

    /// <summary>The start of the name a record is written under beside its place.</summary>
    private static string HalfWrittenPrefix(string place) => "." + Path.GetFileName(place) + ".bringing-in-";

    /// <summary>
    /// Writes <paramref name="bytes"/> beside <paramref name="place"/> under a
    /// name of its own, then renames it in, never over anything: the place
    /// holds the whole record or nothing. Makes the folder when it is missing.
    /// False, with the written copy removed, when any part fails.
    /// </summary>
    /// <param name="diesAfterWriting">A test's kill point (<see cref="AssistWorkspace.BringInDiesAfterWriting"/>): asked with the copy written beside; true stops here, the copy left as a process that died would leave it.</param>
    internal static bool PlaceWhole(byte[] bytes, string place, Func<string, bool>? diesAfterWriting = null)
    {
        string folder = Path.GetDirectoryName(place)!;
        string beside = Path.Combine(folder, HalfWrittenPrefix(place) + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(folder);
            using (var stream = new FileStream(beside, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (diesAfterWriting?.Invoke(beside) == true) return false;
            Plantoir.Core.Models.HeldFiles.WhileHeld(() => File.Move(beside, place, overwrite: false), beside);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(beside); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>Removes every copy of one of the section's records left half written in <paramref name="folder"/>.</summary>
    internal static void RemoveHalfWrittenCopies(string folder, int section)
    {
        if (!Directory.Exists(folder)) return;
        string start = $".section{section}.";
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            string name = Path.GetFileName(path);
            if (!name.StartsWith(start, StringComparison.Ordinal) || !name.Contains(".json.bringing-in-", StringComparison.Ordinal)) continue;
            try { File.Delete(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Removes a folder only when it is empty.</summary>
    internal static void RemoveIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

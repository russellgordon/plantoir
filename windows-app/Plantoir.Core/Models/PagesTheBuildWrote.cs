using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// The pages of the course that a build wrote itself after its coverage map had
/// started, or reported for the app to write: <c>writtenByTheBuild</c> in the
/// map's record (<c>file-formats.json</c> → <c>coverageTabMap</c>; the mac's
/// <c>PagesTheBuildWrote</c>). They are the note in a folder taken out of the
/// website, the quotes round a front page's title, and the dates pages take from
/// their classes. A map just made is not out of date because of them (#811,
/// <c>coverageTab.tab.whatTheBuildWrote</c>).
/// </summary>
/// <param name="Pages">
/// Each page's path below the course folder, with <c>/</c>, and the SHA-256 of
/// what the build left in it, so a change made to it since is still told.
/// </param>
/// <param name="Folders">
/// Each folder, below the top of the course, that holds one of those pages, and
/// the names in it as the build started, hidden ones left out. Putting a page in
/// place moves its folder's own time, so the names are asked instead.
/// </param>
public sealed record PagesTheBuildWrote(IReadOnlyDictionary<string, string> Pages,
                                        IReadOnlyDictionary<string, IReadOnlyList<string>> Folders)
{
    /// <summary><c>writtenByTheBuild</c> in the map's record, or null when it is not there or is not one.</summary>
    internal static PagesTheBuildWrote? In(JsonElement record)
    {
        if (!record.TryGetProperty("writtenByTheBuild", out var written) || written.ValueKind != JsonValueKind.Object) return null;
        if (!written.TryGetProperty("pages", out var listedPages) || listedPages.ValueKind != JsonValueKind.Object) return null;
        if (!written.TryGetProperty("folders", out var listedFolders) || listedFolders.ValueKind != JsonValueKind.Object) return null;
        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty page in listedPages.EnumerateObject())
        {
            if (page.Value.ValueKind != JsonValueKind.String) return null;
            pages[page.Name] = page.Value.GetString()!;
        }
        var folders = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (JsonProperty folder in listedFolders.EnumerateObject())
        {
            if (CoverageTabRecord.NamesIn(listedFolders, folder.Name) is not { } names) return null;
            folders[folder.Name] = names;
        }
        return new PagesTheBuildWrote(pages, folders);
    }

    /// <summary>
    /// Whether <paramref name="place"/> is a page the build wrote that still
    /// holds exactly what it left there. False for any other page, and for one
    /// that cannot be read.
    /// </summary>
    internal bool StillHoldsWhatTheBuildLeft(string place, string file)
    {
        if (!Pages.TryGetValue(place, out string? left)) return false;
        try { return string.Equals(PreviewReportStep.Sha256Hex(File.ReadAllBytes(file)), left, StringComparison.Ordinal); }
        catch (Exception) { return false; }
    }
}

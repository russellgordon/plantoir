using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// Which website a check opens, and which of its pages: read from what the
/// last deploy left on this computer (<c>contracts/shared-rules.json</c> →
/// <c>websiteCheck.website</c> and <c>websiteCheck.pages</c>; the mac's
/// <c>WebsiteCheckPlan.swift</c>). Nothing here asks the network anything.
/// </summary>
public static class WebsiteCheckPlan
{
    /// <summary>A page to open.</summary>
    /// <param name="Place">Its place in the course folder, without <c>.md</c>.</param>
    /// <param name="Built">The page as it was built; null when nothing has to be compared.</param>
    /// <param name="Folder">The folder of its host the website is served from, <c>/name</c>, or empty: GitHub Pages serves each website from one.</param>
    public sealed record Page(string Place, Uri Address, string? Built = null, string Folder = "");

    /// <summary>The website a section was last deployed to.</summary>
    /// <param name="Deploy">The newest fragment's name, without <c>.json</c>.</param>
    public sealed record Website(string Deploy, Uri Address);

    /// <summary>
    /// The newest published-pages fragment that names a website, or null. Its
    /// name is <c>&lt;time&gt;-&lt;destination&gt;</c>, so the last in order is
    /// the newest. Never throws.
    /// </summary>
    public static (string Name, string Destination)? NewestDeploy(string courseFolder, int section)
    {
        try
        {
            string folder = FragmentFolder(courseFolder, section);
            if (!Directory.Exists(folder)) return null;
            foreach (string file in Directory.EnumerateFiles(folder).Select(path => Path.GetFileName(path)!)
                         .OrderByDescending(name => name, StringComparer.Ordinal))
            {
                if (file.StartsWith('.') || !file.EndsWith(".json", StringComparison.Ordinal)) continue;
                string name = file[..^".json".Length];
                // The record has a word of its own for each destination.
                if (WebsiteCheckRules.Destinations.FirstOrDefault(one => name.EndsWith("-" + Plantoir.Core.Undo.UndoWebsite.DestinationFor(one), StringComparison.Ordinal)) is { } destination)
                    return (name, destination);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private static string FragmentFolder(string courseFolder, int section) =>
        Path.Combine(courseFolder, ".publish_state", $"section{section}.published-pages");

    /// <summary>The website to check, or null when the section has none. Two small files.</summary>
    /// <param name="ownDomain">The teacher's own domain for a destination, or empty.</param>
    public static Website? WebsiteOf(string courseFolder, int section, Func<string, string> ownDomain)
    {
        if (NewestDeploy(courseFolder, section) is not { } newest) return null;
        string records = DeployCommand.MarkerFolderName(newest.Destination);
        var record = ObjectAt(Path.Combine(courseFolder, records, $"section{section}.json"));
        return WebsiteCheckRules.Address(newest.Destination, ownDomain(newest.Destination), record) is { } address
            ? new Website(newest.Name, address) : null;
    }

    /// <summary>
    /// The pages to open: the ones the last deploy showed students whose built
    /// page holds something that runs, in the order of their places. Reads
    /// every built page, so never on the interface thread.
    /// </summary>
    /// <param name="sectionOutput">The section's built output, which holds <c>public</c> and the list of its pages' sources.</param>
    /// <param name="why">What began the check, at <paramref name="now"/>: while the host may still show the version before, the built page goes with each, to be compared (<c>websiteCheck.newVersion.asks</c>).</param>
    public static IReadOnlyList<Page> Pages(string courseFolder, int section, string sectionOutput, Website website,
                                            WebsiteCheckReason why, DateTimeOffset now, CancellationToken stop)
    {
        var fragment = ObjectAt(Path.Combine(FragmentFolder(courseFolder, section), website.Deploy + ".json"));
        bool isCompared = WebsiteCheckRules.AsksForTheNewVersion(why, website.Deploy, SectionProblemsRecord.Text(fragment?["servedAt"]), now);
        var slugs = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ObjectAt(Path.Combine(sectionOutput, PreviewedPageSource.ListFileName))?["pages"] is JsonObject sources)
            foreach (var (slug, entry) in sources)
                if (SectionProblemsRecord.Text((entry as JsonObject)?["source"]) is var source && source.EndsWith(".md", StringComparison.Ordinal))
                    slugs[source[..^".md".Length]] = slug;

        var pages = new List<Page>();
        foreach (string place in SectionProblemsRecord.Texts(fragment?["places"]).OrderBy(text => text, StringComparer.Ordinal))
        {
            stop.ThrowIfCancellationRequested();
            if (!slugs.TryGetValue(place, out string? slug)) continue;
            if (TextAt(Path.Combine(sectionOutput, "public", slug.Replace('/', Path.DirectorySeparatorChar) + ".html")) is not { } html) continue;
            if (WebsiteCheckRules.IsOpened(html))
                pages.Add(new Page(place, WebsiteCheckRules.PageAddress(slug, website.Address), isCompared ? html : null, WebsiteCheckRules.FolderOf(website.Address)));
        }
        return pages;
    }

    /// <summary>A file's text, read without standing in a build's way; null when it cannot be read.</summary>
    private static string? TextAt(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = SectionProblemsRecord.OpenShared(path);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception) { return null; }
    }

    private static JsonObject? ObjectAt(string path)
    {
        try { return TextAt(path) is { } text ? JsonNode.Parse(text) as JsonObject : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// The website check's rules as pure functions (#1233; the mac's
/// <c>WebsiteCheckRules.swift</c>, function for function): which pages are
/// opened, what an answer means, and which rows the Problems tab gets.
/// </summary>
/// <remarks>
/// <para>All of it is <c>contracts/shared-rules.json</c> → <c>websiteCheck</c>,
/// whose cases <c>WebsiteCheckContractTests</c> runs here as the mac runs
/// them. What counts as working ON a page is not here: that is the bundled
/// <c>website-check\judgements.js</c>, one file for both apps and for the
/// developers' own check.</para>
/// <para>The bar is that a healthy page is never called broken. Whatever is
/// not certain is <see cref="WebsiteCheckOutcome.Unknown"/>, and a page that
/// is only slow is unknown too.</para>
/// </remarks>
public static class WebsiteCheckRules
{
    // ---- Limits (websiteCheck.limits) ----------------------------------------------

    public const int SecondsForAPage = 120;
    public const int PagesAtOnce = 3;
    public const int MillisecondsBetweenLooks = 100;
    public const int DrawingClockMilliseconds = 16;
    public const int SecondsBeforeAskingForFiles = 5;
    public const int SecondsBetweenAsksForTheNewVersion = 3;
    public const int SecondsGitHubMayShowTheOldVersion = 600;
    public const int SecondsAPageGivesUpAfter = 50;
    public const int TriesBeforeAProblem = 2;

    /// <summary><c>websiteCheck.pages.holds</c>.</summary>
    public static readonly IReadOnlyList<string> Holds = new[]
    {
        "class=\"mermaid", "pl-plot", "pl-geogebra", "pl-phet", "plantoir-quiz", "plantoir-runner", "plantoir-video",
        "pl-model-open", "pl-music-play",
    };

    /// <summary>The destinations that are a website to open.</summary>
    public static readonly IReadOnlyList<string> Destinations = new[] { "netlify", "cloudflare_pages", "github_pages" };

    // ---- When, and what -------------------------------------------------------------

    /// <summary>
    /// <c>websiteCheck.when.owed</c>: a deploy newer than the one last
    /// checked. The names begin with their time, so the later name is the
    /// later one.
    /// </summary>
    public static bool IsOwed(string? newestDeploy, string? lastChecked) =>
        newestDeploy is not null && lastChecked is not null && string.CompareOrdinal(newestDeploy, lastChecked) > 0;

    /// <summary>Whether a built page holds something that runs, so is opened.</summary>
    public static bool IsOpened(string html)
    {
        int body = Math.Max(0, html.IndexOf("<body", StringComparison.Ordinal));
        return Holds.Any(sign => html.IndexOf(sign, body, StringComparison.Ordinal) >= 0);
    }

    /// <summary>
    /// <c>websiteCheck.website</c>: the address of the website that
    /// <paramref name="destination"/> serves, always https and ending in a
    /// slash, or null when there is none on record.
    /// </summary>
    public static Uri? Address(string destination, string ownDomain, JsonObject? record)
    {
        string On(string field) => Tidied(SectionProblemsRecord.Text(record?[field]));
        string host = Tidied(ownDomain);
        if (host.Length == 0 && destination == "netlify")
        {
            host = On("ssl_url");
            if (host.Length == 0) host = On("url");
        }
        if (host.Length == 0 && destination == "cloudflare_pages") host = On("subdomain");
        // The repository comes after a slash: the website is a folder.
        if (host.Length == 0 && destination == "github_pages") host = On("address");
        return host.Length > 0 && Uri.TryCreate("https://" + host + "/", UriKind.Absolute, out var address) ? address : null;
    }

    /// <summary>An address without its scheme and closing slashes.</summary>
    private static string Tidied(string address)
    {
        string text = address.Trim();
        foreach (string scheme in new[] { "https://", "http://" })
            if (text.StartsWith(scheme, StringComparison.Ordinal)) text = text[scheme.Length..];
        return text.TrimEnd('/');
    }

    /// <summary>The live address of the page whose slug is <paramref name="slug"/>: the front page is the website itself, and a folder's own page is the folder.</summary>
    public static Uri PageAddress(string slug, Uri website)
    {
        string place = slug == "index" ? "" : slug.EndsWith("/index", StringComparison.Ordinal) ? slug[..^"index".Length] : slug;
        string escaped = string.Join('/', place.Split('/').Select(Uri.EscapeDataString));
        return new Uri(website.AbsoluteUri + escaped);
    }

    // ---- The version just deployed ----------------------------------------------------

    /// <summary>
    /// <c>websiteCheck.newVersion.asks</c>: whether each page is compared with
    /// the built one before it is judged. GitHub may show a page's old version
    /// for ten minutes after the new one is up, whatever began the check; a
    /// deploy that never saw it up is compared too.
    /// </summary>
    /// <param name="servedAt">The deploy's record's <c>servedAt</c>, empty for none.</param>
    public static bool AsksForTheNewVersion(WebsiteCheckReason why, string deploy, string? servedAt, DateTimeOffset now)
    {
        if (why == WebsiteCheckReason.Deploy) return true;
        if (!deploy.EndsWith("-" + Plantoir.Core.Undo.UndoWebsite.GitHub, StringComparison.Ordinal)) return false;
        return !DateTimeOffset.TryParseExact(servedAt, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)
            || (now - moment).TotalSeconds < SecondsGitHubMayShowTheOldVersion;
    }

    /// <summary>The folder of its host a website is served from, <c>/name</c>, or empty when it has the whole address.</summary>
    public static string FolderOf(Uri website) => website.AbsolutePath.TrimEnd('/');

    private static readonly Regex Links = new(" href=(\"[^\"]*\"|'[^']*')", RegexOptions.CultureInvariant);

    /// <summary>
    /// <c>websiteCheck.newVersion</c>: whether the page the website serves is
    /// the one that was built, by its article without the links' addresses.
    /// What a deploy to GitHub Pages put in front of a picture's own address,
    /// the website's <paramref name="folder"/>, is taken off first.
    /// </summary>
    public static bool IsTheSameVersion(string built, string served, string folder) =>
        ArticleOf(built, folder) is { } builtArticle && ArticleOf(served, folder) is { } servedArticle && builtArticle == servedArticle;

    private static string? ArticleOf(string html, string folder)
    {
        const string closing = "</article>";
        int start = html.IndexOf("<article", StringComparison.Ordinal);
        int end = html.LastIndexOf(closing, StringComparison.Ordinal);
        if (start < 0 || end <= start) return null;
        string article = Links.Replace(html[start..(end + closing.Length)], "");
        return folder.Length == 0 ? article
            : Regex.Replace(article, "(\\s(?:src|poster|data)=[\"']?)" + Regex.Escape(folder) + "/", "$1/", RegexOptions.CultureInvariant);
    }

    // ---- What an answer means ----------------------------------------------------------

    /// <summary>One item's outcome from the state it ended in.</summary>
    public static WebsiteCheckOutcome OutcomeOf(string state) => state switch
    {
        "ok" or "notSaid" => WebsiteCheckOutcome.Ok,
        "broken" => WebsiteCheckOutcome.Broken,
        _ => WebsiteCheckOutcome.Unknown,
    };

    /// <summary>Whether a page is opened a second time: something on it is broken and it has not had all its tries.</summary>
    public static bool IsTriedAgain(IReadOnlyList<WebsiteCheckItem> items, int tries) =>
        tries < TriesBeforeAProblem && items.Any(item => item.State == "broken");

    /// <summary>
    /// What two tries of one page say together: only what is broken on both
    /// stays broken; anything else takes the other try's outcome.
    /// </summary>
    public static IReadOnlyList<WebsiteCheckItem> Joining(IReadOnlyList<WebsiteCheckItem> first, IReadOnlyList<WebsiteCheckItem> second) =>
        first.Select(item => item.State != "broken"
            ? item
            : item with { State = second.LastOrDefault(later => later.Identity == item.Identity)?.State ?? "wait" }).ToList();

    // ---- Videos ----------------------------------------------------------------------

    /// <summary>
    /// <c>websiteCheck.videos.byNumber</c>: what the host's public address
    /// says, or null when the player has to be asked. Vimeo's 404 is not
    /// enough: it says that of a working unlisted video too when it is asked
    /// without its private part, and a working video is never called missing.
    /// </summary>
    public static WebsiteCheckOutcome? VideoOutcome(int? publicStatus, string host) => publicStatus switch
    {
        200 => WebsiteCheckOutcome.Ok,
        404 when host == "youtube" => WebsiteCheckOutcome.Broken,
        _ => null,
    };

    /// <summary>
    /// <c>websiteCheck.videos.player</c>: the state the player's own words
    /// give: ok, broken, notSaid (it answered, and that settles nothing), or
    /// wait (it has said nothing yet). Vimeo's player answers 403 for an
    /// unlisted video written with only its number. A player may refuse for a
    /// passing reason too, so that is broken only when the public address
    /// (<paramref name="publicAnswered"/>) did not have it either.
    /// </summary>
    public static string VideoState(string host, int? publicAnswered, int playerAnswered, string? status, bool hasVideo)
    {
        if (host == "vimeo" && playerAnswered == 404) return "broken";
        if (host == "vimeo" && playerAnswered == 403 && publicAnswered == 404) return "broken";
        return status switch
        {
            null => "wait",
            // PRIVATE is video-player.js's own word: its owner has made it private, so no student sees it.
            "ERROR" or "PRIVATE" => "broken",
            "OK" => hasVideo ? "ok" : "wait",
            _ => "notSaid",
        };
    }

    /// <summary>The video's own address, from its player's; null when the player shows no single video (a playlist).</summary>
    public static string? VideoAddress(string player, string host)
    {
        if (!Uri.TryCreate(player, UriKind.Absolute, out var address)) return null;
        string? id = address.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (id is null) return null;
        if (host == "vimeo")
        {
            if (!id.All(char.IsAsciiDigit)) return null;
            // An unlisted video's private part (videoRules.js): without it
            // Vimeo is asked about a video it does not show.
            string? hash = address.Query.TrimStart('?').Split('&')
                .Where(part => part.StartsWith("h=", StringComparison.Ordinal) && part.Length > 2)
                .Select(part => Uri.UnescapeDataString(part[2..])).FirstOrDefault();
            return hash is null ? $"https://vimeo.com/{id}" : $"https://vimeo.com/{id}/{hash}";
        }
        return id == "videoseries" ? null : $"https://www.youtube.com/watch?v={id}";
    }

    /// <summary>The public address that says whether the video is there.</summary>
    public static Uri PublicAddress(string video, string host)
    {
        string escaped = Uri.EscapeDataString(video);
        return new Uri(host == "vimeo"
            ? "https://vimeo.com/api/oembed.json?url=" + escaped
            : "https://www.youtube.com/oembed?format=json&url=" + escaped);
    }

    // ---- The record ---------------------------------------------------------------------

    /// <summary><c>websiteCheck.record.identity</c>.</summary>
    public static string Identity(string kind, string page, WebsiteCheckItem item) => item.Kind switch
    {
        "sketchLine" => $"{kind}|{page}|{item.Number}|{item.Line ?? 0}",
        "code" => $"{kind}|{page}|{item.Language ?? ""}",
        "mathematics" => $"{kind}|{page}",
        _ => $"{kind}|{page}|{item.Number}",
    };

    /// <summary>
    /// The rows of a finished check, as the record writes them: every broken
    /// item, and the last check's rows for what could not be judged this time.
    /// </summary>
    public static IReadOnlyList<JsonObject> Rows(IReadOnlyList<WebsiteCheckPageResult> pages, string courseShown, int section,
                                                 string checkedAt, IReadOnlyList<JsonObject> before)
    {
        static string Text(JsonObject row, string field) => SectionProblemsRecord.Text(row[field]);

        var firstSeen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in before)
            if (Text(row, "id") is { Length: > 0 } id && Text(row, "firstSeen") is { Length: > 0 } seen) firstSeen[id] = seen;

        var rows = new List<JsonObject>();
        foreach (var page in pages)
        {
            foreach (var row in before)
            {
                if (Text(row, "page") != page.Place || !IsStillNotKnown(Text(row, "id"), page)) continue;
                var kept = (JsonObject)row.DeepClone();
                kept["carried"] = true;
                rows.Add(kept);
            }
            foreach (var item in page.Items)
            {
                if (OutcomeOf(item.State) != WebsiteCheckOutcome.Broken) continue;
                if (WebsiteCheckWording.RowFor(item, page.Place, courseShown, section) is not { } words) continue;
                string id = Identity(words.Kind, page.Place, item);
                var row = new JsonObject
                {
                    ["id"] = id, ["kind"] = words.Kind, ["page"] = page.Place, ["reason"] = item.Reason ?? "", ["item"] = words.Item,
                    ["sentence"] = words.Sentence, ["detail"] = words.Detail, ["name"] = words.Name, ["place"] = words.Place,
                    ["whatWentWrong"] = words.WhatWentWrong, ["whatToDo"] = words.WhatToDo, ["fixable"] = false,
                    ["prompt"] = PromptLine(words.HandedOn), ["from"] = "check",
                    ["firstSeen"] = firstSeen.GetValueOrDefault(id, checkedAt), ["lastSeen"] = checkedAt, ["carried"] = false,
                };
                // Left out when there is none, as the shared Python leaves it out.
                if (words.LikelyCause is { } cause) row["likelyCause"] = cause;
                rows.Add(row);
            }
        }
        return rows;
    }

    /// <summary>Whether what the row <paramref name="id"/> tells of could not be judged this time.</summary>
    private static bool IsStillNotKnown(string id, WebsiteCheckPageResult page)
    {
        if (page.Items.Count == 0) return page.CouldNotBeChecked;
        foreach (var item in page.Items)
        {
            if (OutcomeOf(item.State) != WebsiteCheckOutcome.Unknown) continue;
            if (!WebsiteCheckWording.Rows.TryGetValue(item.Kind, out var template)) continue;
            if (id == Identity(template.Kind, page.Place, item)) return true;
            // A sketch that has not opened has not tried its lines.
            if (item.Kind == "sketch"
                && id.StartsWith($"{WebsiteCheckWording.Rows["sketchLine"].Kind}|{page.Place}|{item.Number}|", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary><c>sectionProblems.prompt</c>: one bounded line for an outside assistant, its characters counted as the mac counts them.</summary>
    public static string PromptLine(string text)
    {
        string line = OneLine(text);
        return FitsAPrompt(line) ? line : new StringInfo(line).SubstringByTextElements(0, 399).Trim() + "…";
    }

    /// <summary>Whether the prompt made of <paramref name="text"/> is whole, with nothing cut from its end.</summary>
    public static bool PromptIsWhole(string text) => FitsAPrompt(OneLine(text));

    private static bool FitsAPrompt(string line) => new StringInfo(line).LengthInTextElements <= 400;

    private static string OneLine(string text) =>
        string.Join(' ', text.Replace("%", " percent sign ").Replace('"', '\'')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>What stands between a build's own alert key and the check's part of a joined one.</summary>
    private const string JoinMark = "+check-";

    /// <summary>
    /// <c>websiteCheck.record.joinedWithTheBuild</c>: the one list the Problems
    /// tab, the sidebar and the band read. The build's own record when the
    /// check has no row.
    /// </summary>
    public static SectionProblemsRecord? Joined(SectionProblemsRecord? build, WebsiteCheckRecord? check, bool buildWasAnswered)
    {
        if (check is null || check.Rows.Count == 0) return build;
        string ids = string.Join('\n', check.Rows.Select(row => row.Id).OrderBy(id => id, StringComparer.Ordinal));
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ids))).ToLowerInvariant();
        return new SectionProblemsRecord
        {
            Course = build?.Course ?? check.Course,
            Section = build?.Section ?? check.Section,
            BuildId = build?.BuildId ?? "",
            BuiltAt = build?.BuiltAt,
            Occasion = build?.Occasion ?? "deploy",
            Rows = (build?.Rows ?? Array.Empty<SectionProblemRow>()).Concat(check.Rows).ToList(),
            PagesShown = build?.PagesShown ?? Array.Empty<string>(),
            NewIds = buildWasAnswered || build is null ? Array.Empty<string>() : build.NewIds,
            GoneIds = build?.GoneIds ?? Array.Empty<string>(),
            SiteSaidComplete = build?.SiteSaidComplete ?? false,
            AlertKey = (build?.AlertKey ?? "") + JoinMark + digest[..8],
        };
    }

    /// <summary>The build's own key inside a joined one, or null when it is not joined.</summary>
    public static string? BuildKeyOfJoined(string alertKey)
    {
        int mark = alertKey.LastIndexOf(JoinMark, StringComparison.Ordinal);
        return mark > 0 ? alertKey[..mark] : null;
    }

    // ---- The trail ------------------------------------------------------------------------

    /// <summary><c>activityTrail.mustRecord</c> → "website checked" → <c>whyStarted</c>.</summary>
    public static string TrailWords(WebsiteCheckReason why) => why switch
    {
        WebsiteCheckReason.Deploy => "after a deploy",
        WebsiteCheckReason.Owed => "for a deploy not checked yet",
        _ => "from the menu",
    };

    /// <summary>The trail's line for a check: counts and kinds, never a page or an address.</summary>
    public static string TrailLine(WebsiteCheckEnding ending, WebsiteCheckReason why) => ending switch
    {
        WebsiteCheckEnding.Finished count =>
            $"checked the website {TrailWords(why)}: {count.Checked} pages checked, {count.NotChecked} not, "
            + $"{count.Problems} problems ({SectionProblemsRules.KindsNamed(count.ProblemIds)})",
        WebsiteCheckEnding.Cancelled => $"stopped checking the website {TrailWords(why)}",
        _ => $"could not reach the website {TrailWords(why)}",
    };
}

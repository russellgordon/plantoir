using System.Text;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Classes ▸ Roll Over… (#954, the mac's #897 piece B): the one
/// rule that decides what its dialog asks about the website, and what its call
/// sends. The mac's <c>RollOverFromTheMenu</c>, rule for rule.
/// </summary>
/// <remarks>
/// <para>The built-in assistant asks the website question in words and sends
/// <c>website: "new"</c> or <c>"same"</c> once the teacher says one of two
/// sentences. The menu asks it in its dialog, with nothing chosen, and sends
/// the answer in the same argument, so the tool code is the same code. The
/// question is asked ONLY where there is a website to keep or leave: a section
/// never deployed, or one that deploys only to a folder, has no address
/// students saved. In the contract as <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet</c>.</para>
/// </remarks>
public static class RollOverFromTheMenu
{
    // ---- Types ------------------------------------------------------------------

    /// <summary>What the dialog says about the website (<c>rollOverSheet.websites</c>).</summary>
    public enum Website
    {
        /// <summary>A marker of a host the course deploys to now is on disk (#960): the question, nothing
        /// chosen. Also when no marker is there but the next deploy would go on with an old Cloudflare website by its name (#915).</summary>
        Asked,
        /// <summary>No marker, and a web host: no website yet. No question; "new".</summary>
        NotDeployedYet,
        /// <summary>No marker, and folders only: nothing to keep or replace. No question; "same".</summary>
        DeploysToAFolder,
    }

    /// <summary>The answer that keeps last year's website, as the call spells it.</summary>
    public const string KeepTheSameWebsite = "same";

    /// <summary>The answer that starts a new website, as the call spells it.</summary>
    public const string StartANewWebsite = "new";

    // ---- The rule ---------------------------------------------------------------

    /// <summary>
    /// The rule, over its four facts. With no marker, a new website whose name
    /// is taken and no other name waiting would be an old website after all, so
    /// the question is asked there too (#915).
    /// </summary>
    public static Website WebsiteFor(bool sectionIsPinned, bool hasAHostedDestination, bool aNewWebsiteWouldReuseItsAddress, bool aNewNameIsWaiting)
    {
        if (sectionIsPinned) return Website.Asked;
        if (!hasAHostedDestination) return Website.DeploysToAFolder;
        if (aNewWebsiteWouldReuseItsAddress && !aNewNameIsWaiting) return Website.Asked;
        return Website.NotDeployedYet;
    }

    /// <summary>
    /// The rule, read from the disk and the course's settings: the markers
    /// through <see cref="AssistWorkspace.SectionIsPinned"/> (by the same rule
    /// the release asks), the destinations
    /// through <c>AllDeployDestinations</c>, and the Cloudflare names this
    /// section's records hold against <paramref name="year"/>.
    /// </summary>
    public static Website WebsiteFor(string workingFolder, Course course, int section, int year)
    {
        return WebsiteFor(
            SectionIsPinned(workingFolder, course, section),
            hasAHostedDestination: !DeploysOnlyToAFolder(course),
            aNewWebsiteWouldReuseItsAddress: WordQuestion(course, section, year) is not null,
            aNewNameIsWaiting: RollOverAddressWord.ANewNameIsWaiting(course.DirectoryPath, section, CloudflareRecordsKept(course, section)));
    }

    /// <summary>
    /// Whether a marker the release walks, of a host the course deploys to now
    /// (#960), is on disk for the section, an unreadable one included; the
    /// legacy one is Netlify's (<c>rollOverSheet.factKeys.sectionIsPinned</c>).
    /// </summary>
    public static bool SectionIsPinned(string workingFolder, Course course, int section) =>
        AssistWorkspace.SectionIsPinned(workingFolder, course, section);

    /// <summary>Whether the course deploys only to folders, so "the same website" would be untrue of it.</summary>
    public static bool DeploysOnlyToAFolder(Course course)
    {
        foreach (var destination in course.Configuration.AllDeployDestinations)
        {
            if (destination.Type != "local_folder") return false;
        }
        return true;
    }

    /// <summary>Whether one of the course's websites is on Cloudflare.</summary>
    public static bool DeploysToCloudflare(Course course)
    {
        foreach (var destination in course.Configuration.AllDeployDestinations)
        {
            if (destination.Type == "cloudflare_pages") return true;
        }
        return false;
    }

    // ---- Cloudflare's name (cloudflareAddressReuse) -----------------------------

    /// <summary>
    /// The name <c>deploy.py</c>'s <c>suggest_pages_name</c> gives a NEW
    /// Cloudflare website, without the surname it may add.
    /// </summary>
    public static string CloudflareNameStem(string courseCode, int section, int year)
    {
        string code = courseCode.Length == 0 ? "course" : courseCode;
        return CleanedCloudflareName($"{code}-s{section}-{year}");
    }

    /// <summary>
    /// <c>sanitize_pages_name</c>, character for character: lower case,
    /// anything outside a to z, 0 to 9 to a hyphen, runs of hyphens to one,
    /// none at either end, at most 58 characters.
    /// </summary>
    public static string CleanedCloudflareName(string name)
    {
        var hyphenated = new StringBuilder();
        foreach (char character in name.ToLowerInvariant())
        {
            bool isLetter = character >= 'a' && character <= 'z';
            bool isDigit = character >= '0' && character <= '9';
            if (isLetter || isDigit) hyphenated.Append(character);
            else if (hyphenated.Length == 0 || hyphenated[^1] != '-') hyphenated.Append('-');
        }
        string trimmed = hyphenated.ToString().Trim('-');
        if (trimmed.Length > 58) trimmed = trimmed[..58].TrimEnd('-');
        return trimmed.Length == 0 ? "class-site" : trimmed;
    }

    /// <summary>
    /// Whether a new Cloudflare website started in <paramref name="year"/>
    /// would be given a name one of <paramref name="keptNames"/> holds: the
    /// stem itself, or the stem and a surname.
    /// </summary>
    public static bool ANewWebsiteWouldReuseItsAddress(IReadOnlyList<string> keptNames, string courseCode, int section, int year)
    {
        string stem = CloudflareNameStem(courseCode, section, year);
        foreach (string name in keptNames)
        {
            if (name == stem || name.StartsWith(stem + "-", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// Each of this section's Cloudflare records that names a website: the one
    /// deploying reads (<c>.cloudflare_sites/section&lt;N&gt;.json</c>), then
    /// every one a rollover set aside beside it
    /// (<c>section&lt;N&gt;.previous-&lt;stamp&gt;.json</c>), the newest first.
    /// A record that cannot be read is left out.
    /// </summary>
    public static List<RollOverAddressWord.Kept> CloudflareRecordsKept(Course course, int section)
    {
        var records = new List<RollOverAddressWord.Kept>();
        string folder = Path.Combine(course.DirectoryPath, ".cloudflare_sites");
        string[] entries;
        try { entries = Directory.Exists(folder) ? Directory.GetFiles(folder) : Array.Empty<string>(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return records; }
        var setAside = new List<string>();
        string setAsidePrefix = $"section{section}.previous-";
        foreach (string entry in entries)
        {
            string fileName = Path.GetFileName(entry);
            if (fileName.StartsWith(setAsidePrefix, StringComparison.OrdinalIgnoreCase)
                && fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) setAside.Add(entry);
        }
        // The stamp in the name is a date and a time, so the last by name is the newest.
        setAside.Sort((one, other) => string.CompareOrdinal(Path.GetFileName(other), Path.GetFileName(one)));
        setAside.Insert(0, Path.Combine(folder, $"section{section}.json"));
        foreach (string place in setAside)
        {
            if (RollOverAddressWord.RecordAt(place) is { } record) records.Add(record);
        }
        return records;
    }

    /// <summary>
    /// The word asked for under A new address (#915): only on Cloudflare, and
    /// only when the new website would otherwise have an old one's address;
    /// null when it needs none.
    /// </summary>
    public static RollOverAddressWord.Question? WordQuestion(Course course, int section, int year)
    {
        if (!DeploysToCloudflare(course)) return null;
        var records = CloudflareRecordsKept(course, section);
        var names = new List<string>();
        foreach (var record in records) names.Add(record.Name);
        if (!ANewWebsiteWouldReuseItsAddress(names, course.Code, section, year)) return null;
        return new RollOverAddressWord.Question(records, CloudflareNameStem(course.Code, section, year));
    }

    // ---- What the dialog sends, says and leaves on the trail ---------------------

    /// <summary>
    /// What the call's <c>website</c> carries, or null while the dialog cannot
    /// be sent: the question is up and unanswered. Never anything but "new" or
    /// "same", so <c>rolloverWebsiteNotDecided</c> cannot reach the menu.
    /// </summary>
    public static string? WebsiteSent(Website website, string? answer) => website switch
    {
        Website.Asked => answer is KeepTheSameWebsite or StartANewWebsite ? answer : null,
        Website.NotDeployedYet => StartANewWebsite,
        _ => KeepTheSameWebsite,
    };

    /// <summary>Whether the dates on file end before today: most likely last year's.</summary>
    public static bool DatesAreOld(DateOnly? last, DateOnly today) => last is { } day && day < today;

    /// <summary>A day as the dialog's dates line and the re-date's plan write it: "2026-09-08 (Tuesday)".</summary>
    public static string DayAsWritten(DateOnly day) => $"{DateText.Iso(day)} ({day.DayOfWeek})";

    /// <summary>
    /// The trail line's counts for a rollover from the menu: which way the
    /// website went (<c>activityTrail.mustRecord</c> → <c>ran from a menu</c>),
    /// read from what the call SENT.
    /// </summary>
    public static string Counts(Website website, string sent) => website switch
    {
        Website.Asked => sent == StartANewWebsite ? "website: new" : "website: kept",
        Website.NotDeployedYet => "website: not deployed yet",
        _ => "website: deploys to a folder",
    };
}

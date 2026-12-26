using System.Globalization;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The words of a full Cloudflare account (#723, rulings 103 and 244), letter
/// for letter from <c>shared-rules.json</c> → <c>fullCloudflareAccount</c>;
/// <c>OldWebsitesTests</c> holds each to its key.
/// </summary>
public static class FullCloudflareAccountWording
{
    // MARK: - The message in the deploy panel (message)

    public const string MessageTitle = "Cloudflare has no room for another website.";
    public const string OpenCloudflareButton = "Open Cloudflare";

    /// <summary><c>:account</c> is Cloudflare's own spelling, sent as it is.</summary>
    public const string OpenCloudflareAddress = "https://dash.cloudflare.com/?to=/:account/workers-and-pages";

    public const string DeleteAnOldWebsiteButton = "Delete an Old Website\u2026";
    public const string DoneButton = "Done";

    // MARK: - The list (list)

    public const string ListTitle = "Delete an Old Website";
    public const string ListQuestion = "Which website do you no longer need?";
    public const string ClassColumn = "Class";
    public const string AddressColumn = "Address";
    public const string RolledOverColumn = "Rolled over";
    public const string ClassValue = "{course} Section {section}";
    public const string CancelButton = "Cancel";
    public const string DeleteButton = "Delete Website";

    /// <summary>How the day of the roll over is written, in English whatever the PC's language is.</summary>
    public const string DateShown = "d MMM yyyy";

    // MARK: - The question (confirmation)

    public const string QuestionTitle = "Delete the old website of {course} Section {section}?";
    public const string QuestionAddressLabel = "Address";
    public const string QuestionMessage = "Links students have saved to it will stop working, and Undo can't bring it back.";

    // MARK: - A website that was not deleted (whenItFails)

    public const string NotDeletedTitle = "Something went wrong.";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteTryAgainButton</c>.</summary>
    public const string TryAgainButton = UndoNewWebsiteAfterRollOver.TryAgainButton;

    /// <summary><c>undo.wording.undoRollOverNewWebsiteKeepButton</c>.</summary>
    public const string KeepButton = UndoNewWebsiteAfterRollOver.KeepButton;

    // MARK: - Functions

    /// <summary><paramref name="words"/> with the course and the section in their places.</summary>
    internal static string For(string words, string course, int section) =>
        words.Replace("{section}", section.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
             .Replace("{course}", course, StringComparison.Ordinal);
}

/// <summary>One website a class left behind at Roll Over: one row of the list.</summary>
/// <param name="Course">The course whose Roll Over left it, by its folder.</param>
/// <param name="Section">The section.</param>
/// <param name="Name">The website's name on Cloudflare: what is deleted.</param>
/// <param name="Address">The address students had, with no "https://".</param>
/// <param name="RolledOver">The day and time of the roll over, from the kept record's name.</param>
public sealed record OldWebsite(string Course, int Section, string Name, string Address, DateTime RolledOver)
{
    // MARK: - Computed properties

    /// <summary>The row's Class.</summary>
    public string Class => FullCloudflareAccountWording.For(FullCloudflareAccountWording.ClassValue, Course, Section);

    /// <summary>The row's Rolled over.</summary>
    public string RolledOverDay => RolledOver.ToString(FullCloudflareAccountWording.DateShown, CultureInfo.InvariantCulture);
}

/// <summary>A website Cloudflare did not delete.</summary>
/// <param name="Why">For the activity trail: "no token", "no account", "did not answer" or "the host answered {status}".</param>
/// <param name="CloudflareSaid">Cloudflare's own reasons, for the teacher only, never the trail; empty when it gave none.</param>
public sealed record OldWebsiteNotDeleted(string Why, IReadOnlyList<string> CloudflareSaid);

/// <summary>What deletes a website from the account; the tests answer for it.</summary>
public interface IOldWebsiteHost
{
    /// <summary>
    /// Deletes the website of that name; null once it is gone, or was gone
    /// already. Never throws. It cannot be undone.
    /// </summary>
    Task<OldWebsiteNotDeleted?> WhyTheOldWebsiteWasNotDeletedAsync(string name);
}

/// <summary>
/// The websites a teacher's classes left behind at Roll Over, and deleting one
/// (#723, ruling 244.1; <c>fullCloudflareAccount.list</c>,
/// <c>whenDeleted</c>, <c>whenItFails</c>). A website is offered only when a
/// class left it behind and no class deploys to it now, read from the records
/// on this PC, never from Cloudflare. Its records are removed only after
/// Cloudflare says it is gone.
/// </summary>
public static class OldWebsites
{
    // MARK: - Stored properties

    private const string RecordsFolder = ".cloudflare_sites";

    /// <summary>A section's own record: where a class deploys now.</summary>
    private static readonly Regex OwnRecordName =
        new(@"^section[0-9]+\.json$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary><see cref="AssistWorkspace.ReleasedMarkerName"/>'s names, with the .2, .3 and on of a name that was taken.</summary>
    private static readonly Regex KeptRecordName =
        new(@"^section([0-9]+)\.previous-([0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{6})(?:\.([0-9]+))?\.json$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // MARK: - Types

    /// <summary>One kept record, where it is, and which of two of the same moment it is.</summary>
    private sealed record KeptRecord(string Path, int Count, OldWebsite Website);

    // MARK: - The list

    /// <summary>The list's rows, in its order; empty when the message's button is greyed. It reads files: not on the window's thread.</summary>
    public static IReadOnlyList<OldWebsite> In(string workspacePath)
    {
        HashSet<string> inUse = NamesInUse(workspacePath);
        var newest = new Dictionary<string, KeptRecord>(StringComparer.Ordinal);
        foreach (KeptRecord record in KeptRecords(workspacePath))
        {
            string name = record.Website.Name;
            if (inUse.Contains(name)) continue;
            if (!newest.TryGetValue(name, out KeptRecord? other) || IsNewer(record, other)) newest[name] = record;
        }
        var websites = new List<OldWebsite>();
        foreach (KeptRecord record in newest.Values) websites.Add(record.Website);
        websites.Sort(InTheListsOrder);
        return websites;
    }

    private static bool IsNewer(KeptRecord one, KeptRecord other) =>
        one.Website.RolledOver > other.Website.RolledOver
        || (one.Website.RolledOver == other.Website.RolledOver && one.Count > other.Count);

    /// <summary>The oldest roll over first, then by course code, then by section.</summary>
    private static int InTheListsOrder(OldWebsite one, OldWebsite other)
    {
        int byMoment = one.RolledOver.CompareTo(other.RolledOver);
        if (byMoment != 0) return byMoment;
        int byCourse = string.CompareOrdinal(one.Course, other.Course);
        return byCourse != 0 ? byCourse : one.Section.CompareTo(other.Section);
    }

    /// <summary>
    /// The names in any section's own record, in every folder under courses:
    /// a course whose settings cannot be read still deploys to its website.
    /// </summary>
    private static HashSet<string> NamesInUse(string workspacePath)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (string folder in EntriesIn(Workspace.CoursesDirectory(workspacePath), Directory.GetDirectories))
        {
            foreach (string path in EntriesIn(Path.Combine(folder, RecordsFolder), Directory.GetFiles))
            {
                if (!OwnRecordName.IsMatch(Path.GetFileName(path))) continue;
                if (RollOverAddressWord.RecordAt(path) is { } record) names.Add(record.Name);
            }
        }
        return names;
    }

    /// <summary>
    /// Every record a Roll Over set aside. Not those of a course kept for
    /// reference: they were set aside when the copy was made, under the same
    /// kind of name, and no class was rolled over then.
    /// </summary>
    private static List<KeptRecord> KeptRecords(string workspacePath)
    {
        var records = new List<KeptRecord>();
        foreach (Course course in Workspace.DiscoverCourses(workspacePath))
        {
            if (ReferenceCourse.IsKeptForReference(course)) continue;
            foreach (string path in EntriesIn(Path.Combine(course.DirectoryPath, RecordsFolder), Directory.GetFiles))
            {
                if (KeptRecordAt(path, course.Code) is { } record) records.Add(record);
            }
        }
        return records;
    }

    private static KeptRecord? KeptRecordAt(string path, string course)
    {
        Match name = KeptRecordName.Match(Path.GetFileName(path));
        if (!name.Success || !int.TryParse(name.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int section)) return null;
        if (!DateTime.TryParseExact(name.Groups[2].Value, "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime moment)) return null;
        int count = 1;
        if (name.Groups[3].Success && !int.TryParse(name.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out count)) return null;
        if (RollOverAddressWord.ObjectAt(path) is not { } record) return null;
        if (RollOverAddressWord.TextIn(record, "name") is not { Length: > 0 } website) return null;
        string address = RollOverAddressWord.TextIn(record, "subdomain") is { Length: > 0 } subdomain ? subdomain : website + ".pages.dev";
        return new KeptRecord(path, count, new OldWebsite(course, section, website, address, moment));
    }

    /// <summary>What a folder holds, by name; nothing when it is not there or cannot be read.</summary>
    private static string[] EntriesIn(string folder, Func<string, string[]> read)
    {
        try
        {
            if (!Directory.Exists(folder)) return [];
            string[] entries = read(folder);
            Array.Sort(entries, StringComparer.Ordinal);
            return entries;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // MARK: - The question

    /// <summary>The question before a website is deleted. No button is its default, and neither is red.</summary>
    public static FactsQuestion Question(OldWebsite website) =>
        new(FullCloudflareAccountWording.For(FullCloudflareAccountWording.QuestionTitle, website.Course, website.Section),
            FullCloudflareAccountWording.QuestionMessage,
            [new FactsQuestionRow(FullCloudflareAccountWording.QuestionAddressLabel, website.Address)],
            FullCloudflareAccountWording.DeleteButton,
            FullCloudflareAccountWording.CancelButton);

    // MARK: - Deleting

    /// <summary>What deletes a website in the app: with the token and the account a deploy uses.</summary>
    public static IOldWebsiteHost HostForTheApp() => UndoWebsiteHostOverHttps.ForTheApp();

    /// <summary>
    /// Deletes the website, for good, then the kept records that name it, and
    /// writes one line on the trail either way; null when it is gone. All of
    /// it away from the caller's thread. Call it once for each Delete Website
    /// or Try Again a teacher presses, and never without the question.
    /// </summary>
    public static Task<OldWebsiteNotDeleted?> DeleteAsync(OldWebsite website, string workspacePath, IOldWebsiteHost host) =>
        Task.Run(async () =>
        {
            OldWebsiteNotDeleted? notDeleted = await host.WhyTheOldWebsiteWasNotDeletedAsync(website.Name).ConfigureAwait(false);
            if (notDeleted is null) RemoveTheRecordsOf(website, workspacePath);
            ActivityTrail.Note(ActivityTrail.Event.OldWebsiteDeleted, TrailWords(website, notDeleted), website.Course, website.Section);
            return notDeleted;
        });

    /// <summary>Removes every kept record that names the website; one that cannot be removed stays, and is listed again.</summary>
    private static void RemoveTheRecordsOf(OldWebsite website, string workspacePath)
    {
        foreach (KeptRecord record in KeptRecords(workspacePath))
        {
            if (record.Website.Name != website.Name) continue;
            try
            {
                HeldFiles.WhileHeld(() => File.Delete(record.Path), record.Path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }
    }

    /// <summary>The trail line after the class: never the account, the token or Cloudflare's own words.</summary>
    internal static string TrailWords(OldWebsite website, OldWebsiteNotDeleted? notDeleted)
    {
        string ending = notDeleted is null ? "deleted" : "not deleted (" + notDeleted.Why + ")";
        return "the old website " + website.Address + " was " + ending
               + " on Cloudflare, asked for from the message that the account has no room";
    }

    /// <summary>
    /// The failure alert's text: Cloudflare's own words, each on its own line;
    /// when it gave none, the ones for a website that was not deleted.
    /// </summary>
    public static string NotDeletedMessage(OldWebsite website, OldWebsiteNotDeleted notDeleted) =>
        notDeleted.CloudflareSaid.Count > 0
            ? string.Join("\n", notDeleted.CloudflareSaid)
            : UndoNewWebsiteAfterRollOver.NotDeletedMessage(UndoWebsiteHostOverHttps.CloudflareDestination, website.Section);
}

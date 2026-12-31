using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// The question after an Undo of Roll Over, carried to the window (#949 S7c1):
/// the new website the section's record names now, and the host it is deleted
/// through, made once when the question is asked.
/// </summary>
public sealed class UndoNewWebsiteQuestion
{
    // ---- Stored properties -----------------------------------------------------------

    internal UndoNewWebsiteAfterRollOver.NewWebsite Website { get; }

    internal string Root { get; }

    internal string Course { get; }

    internal int Section { get; }

    internal Func<IUndoWebsiteHost> HostMaker { get; }

    /// <summary>The Roll Over's step, whose change to the custom domains goes back with the old website's record (#957).</summary>
    internal UndoStep Step { get; }

    // ---- Initializer -----------------------------------------------------------------

    internal UndoNewWebsiteQuestion(UndoNewWebsiteAfterRollOver.NewWebsite website, string root, string course, int section,
                                    Func<IUndoWebsiteHost> hostMaker, UndoStep step)
    {
        Step = step;
        Website = website;
        Root = root;
        Course = course;
        Section = section;
        HostMaker = hostMaker;
    }
}

/// <summary>The window's half of the question: its two dialogs, each answering true for its first button.</summary>
public interface IWindowAskingAboutTheNewWebsite
{
    /// <summary>The question: true for Delete Website; false for Keep Website, and when it could not be shown.</summary>
    Task<bool> AskToDelete(string title, string message, string deleteButton, string keepButton);

    /// <summary>The failure alert: true for Try Again; false for Keep Website, and when it could not be shown.</summary>
    Task<bool> TellNotDeleted(string title, string message, string tryAgainButton, string keepButton);
}

/// <summary>
/// #949 S7c1 (the mac's <c>UndoNewWebsiteAfterRollOver</c>, u7-28 with Round
/// 35 number 1): after Edit ▸ Undo (or "undo that") of a Roll Over whose
/// website records were left apart because a deploy since wrote a new one,
/// the teacher is asked once whether to delete the new website. Keep Website
/// changes nothing. Delete Website asks the host to delete it, then renames
/// last year's record over the new one (one rename, the place never empty).
/// A deletion that fails shows one alert, with Try Again and Keep Website;
/// the trail says which way it ended, and why not, never a site id or token.
/// </summary>
public static class UndoNewWebsiteAfterRollOver
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The new website a Roll Over's record names now (the op's <c>from</c>), and where last year's is kept (its <c>to</c>).</summary>
    /// <param name="Site">The Netlify site id, the Cloudflare Pages project, or the GitHub repository (<c>owner/name</c>).</param>
    /// <param name="RepositoryNumber">The number GitHub gave the repository when Plantoir made it (#669); null on the other hosts.</param>
    internal sealed record NewWebsite(string Destination, string Site, string RecordPath, string KeptPath, long? RepositoryNumber = null);

    /// <summary>How the question ended, for the trail and the tests.</summary>
    internal enum Answer { NotOffered, Kept, Deleted, NotDeleted }

    /// <summary>The action key of a Roll Over's step.</summary>
    internal const string RollOverActionKey = "rollOver";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteTitle</c>.</summary>
    internal const string Title = "Delete the new website too?";

    /// <summary>
    /// What is true of the two websites, in the question's first paragraph; an
    /// outside assistant's undo that gives up on the website answers with
    /// these words alone (#959, Round 42 number 13).
    /// </summary>
    public const string StillOnline = "The new website you deployed is still online, and this section still uses it. The old website was not changed.";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteMessage</c>, its first paragraph.</summary>
    internal const string MessageFirst = "Section {section} of {course} is back as it was before Roll Over. " + StillOnline;

    /// <summary><c>undo.wording.undoRollOverNewWebsiteMessage</c>, its second paragraph.</summary>
    internal const string MessageSecond = "If you delete the new website, links students have saved to it will stop working, and Undo can’t bring it back.";

    /// <summary>
    /// <c>undo.wording.undoRollOverNewWebsiteAlsoDeleted</c>'s <c>github_pages</c>:
    /// the question's third paragraph, for a website on GitHub Pages alone
    /// (ruling 304.8): Delete Website deletes the whole repository, and its
    /// pages may stay visible for a while (ruling 313.15).
    /// </summary>
    internal const string MessageThirdOnGitHub = "Its repository on GitHub will be deleted too, with anything you added to it. Its pages may stay visible for up to 10 minutes.";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteKeepButton</c>.</summary>
    internal const string KeepButton = "Keep Website";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteDeleteButton</c>.</summary>
    internal const string DeleteButton = "Delete Website";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteNotDeletedTitle</c>, with its full stop (Round 38 number 4).</summary>
    internal const string NotDeletedTitle = "The new website wasn’t deleted.";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteNotDeletedMessage</c>.</summary>
    internal const string NotDeletedMessageWords = "{host} didn’t answer, so the website you deployed for Section {section} is still online. Check your internet connection. To delete it yourself, open {host} and delete the website there.";

    /// <summary>
    /// <c>undo.wording.undoRollOverNewWebsiteNotDeletedMessageOnGitHub</c>
    /// (ruling 313.14): it names the section's own repository.
    /// </summary>
    internal const string NotDeletedMessageOnGitHubWords = "GitHub didn’t answer, so the website you deployed for Section {section} is still online. Check your internet connection.\n\nTo delete it yourself, open GitHub and delete the repository “{repository}”.";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteTryAgainButton</c>.</summary>
    internal const string TryAgainButton = "Try Again";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteNotDeletedHost</c>'s <c>netlify</c>.</summary>
    internal const string NetlifyName = "Netlify";

    /// <summary><c>undo.wording.undoRollOverNewWebsiteNotDeletedHost</c>'s <c>cloudflare_pages</c>.</summary>
    internal const string CloudflareName = "Cloudflare";

    /// <summary><c>githubPages.undoDeploy.removingTheWebsite</c>: {host} is GitHub.</summary>
    internal const string GitHubName = "GitHub";

    private const string Netlify = "netlify";
    private const string GitHub = UndoDeployStep.GitHubPages;
    private const string Cloudflare = "cloudflare_pages";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The question's text for the course and section, its paragraphs apart: two, and a third on GitHub Pages.</summary>
    internal static string Message(string destination, string course, int section) =>
        MessageFirst.Replace("{section}", section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{course}", course, StringComparison.Ordinal)
        + "\n\n" + MessageSecond
        + (destination == GitHub ? "\n\n" + MessageThirdOnGitHub : "");

    /// <summary>The host as the alert names it.</summary>
    internal static string HostName(string destination) => destination switch
    {
        Cloudflare => CloudflareName,
        GitHub => GitHubName,
        _ => NetlifyName,
    };

    /// <summary>
    /// The failure alert's text for the website's host and section. On GitHub it
    /// names the repository without the account <paramref name="site"/> has in front of it.
    /// </summary>
    internal static string NotDeletedMessage(string destination, string site, int section)
    {
        string words = destination == GitHub
            ? NotDeletedMessageOnGitHubWords.Replace("{repository}", site[(site.LastIndexOf('/') + 1)..], StringComparison.Ordinal)
            : NotDeletedMessageWords.Replace("{host}", HostName(destination), StringComparison.Ordinal);
        return words.Replace("{section}", section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>
    /// The question to ask after a move, or null: only an Undo of a Roll Over
    /// step whose records were left apart, the one in a record's place naming
    /// a website other than last year's. No course named: null (the mac's
    /// <c>guard let course = judged.course</c>).
    /// </summary>
    internal static UndoNewWebsiteQuestion? QuestionAfter(UndoDeployOffer.Before? before, UndoOutcome outcome, string? course, long? section,
                                                         Func<IUndoWebsiteHost> hostMaker)
    {
        if (before is null || outcome.Kind != UndoOutcomeKind.Undone || outcome.LeftApart.Count == 0) return null;
        if (before.Step.ActionKey != RollOverActionKey || course is null || section is not { } number) return null;
        if (Find(before.Step, outcome.LeftApart, before.Root) is not { } website) return null;
        return new UndoNewWebsiteQuestion(website, before.Root, course, (int)number, hostMaker, before.Step);
    }

    /// <summary>The new website the step's records name now, from the step's own <c>moveApart</c> ops; null when there is not exactly one.</summary>
    internal static NewWebsite? Find(UndoStep step, IReadOnlyList<string> leftApart, string root)
    {        var apart = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string place in leftApart) apart.Add(Slashed(place));
        var found = new List<NewWebsite>();
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.MoveApart || op.From is not { } from || op.To is not { } to || !apart.Contains(Slashed(from))) continue;
            if (DestinationOfRecordAt(from) is not { } destination) continue;
            if (SiteInRecordAt(Path.Combine(root, from), destination) is not { } newSite) continue;
            // Without last year's kept record nothing says which website is new.
            if (SiteInRecordAt(Path.Combine(root, to), destination) is not { } lastYearsSite) continue;
            long? newNumber = null;
            if (destination == GitHub)
            {
                // By the number GitHub gave each, never by name (#669): a
                // repository can be renamed, and a name used again.
                newNumber = RepositoryNumberAt(Path.Combine(root, from));
                long? lastYearsNumber = RepositoryNumberAt(Path.Combine(root, to));
                if (newNumber is null || lastYearsNumber is null || newNumber == lastYearsNumber) continue;
            }
            else if (lastYearsSite == newSite)
            {
                continue;
            }
            found.Add(new NewWebsite(destination, newSite, from, to, newNumber));
        }
        return found.Count == 1 ? found[0] : null;
    }

    private static string Slashed(string place) => place.Replace('\\', '/');

    /// <summary>The host a record's folder belongs to.</summary>
    internal static string? DestinationOfRecordAt(string path)
    {
        string slashed = "/" + Slashed(path);
        if (slashed.Contains("/.netlify_sites/", StringComparison.Ordinal)) return Netlify;
        if (slashed.Contains("/.cloudflare_sites/", StringComparison.Ordinal)) return Cloudflare;
        if (slashed.Contains("/.github_sites/", StringComparison.Ordinal)) return GitHub;
        return null;
    }

    /// <summary>The site a record names, as a deploy goes on with it: Netlify's <c>id</c> else <c>site_id</c>; Cloudflare's <c>name</c>; GitHub's <c>owner</c> and <c>name</c>.</summary>
    internal static string? SiteInRecordAt(string fullPath, string destination)
    {
        if (NetlifyRecords.BytesOf(fullPath) is not { } bytes) return null;
        return SiteInRecord(bytes, destination);
    }

    /// <summary>The same, from a record's bytes.</summary>
    internal static string? SiteInRecord(byte[] bytes, string destination)
    {
        if (NetlifyRecords.Parsed(bytes) is not { } parsed) return null;
        if (destination == Netlify) return NetlifyRecords.SiteNamedBy(parsed);
        if (TextIn(parsed, "name") is not { } name) return null;
        if (destination != GitHub) return name;
        return TextIn(parsed, "owner") is { } owner ? owner + "/" + name : null;
    }

    private static string? TextIn(System.Text.Json.JsonElement record, string key) =>
        record.ValueKind == System.Text.Json.JsonValueKind.Object && record.TryGetProperty(key, out System.Text.Json.JsonElement value)
        && value.ValueKind == System.Text.Json.JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    /// <summary>The number GitHub gave the repository a record names, or null.</summary>
    private static long? RepositoryNumberAt(string fullPath) =>
        NetlifyRecords.BytesOf(fullPath) is { } bytes ? UndoWebsiteHostOverHttps.RepositoryNumberIn(System.Text.Encoding.UTF8.GetString(bytes)) : null;

    /// <summary>
    /// After a move is shown (the mac's <c>EditUndoCommands</c> near 799):
    /// the question about the new website first, then E6's offer to deploy,
    /// their trail lines to the activity trail.
    /// </summary>
    public static Task AskThenOfferToDeploy(UndoNewWebsiteQuestion? question, UndoDeployDecision? offer, string? folder,
                                            IWindowAskingAboutTheNewWebsite asking, IWindowOfferingToDeploy offering,
                                            Action afterAWebsiteWasDeleted) =>
        AskThenOfferToDeploy(question, offer, folder, asking, offering, UndoTrail.ToTheActivityTrail, afterAWebsiteWasDeleted);

    internal static async Task AskThenOfferToDeploy(UndoNewWebsiteQuestion? question, UndoDeployDecision? offer, string? folder,
                                                    IWindowAskingAboutTheNewWebsite asking, IWindowOfferingToDeploy offering,
                                                    Action<UndoTrailLine> trail, Action? afterAWebsiteWasDeleted = null)
    {
        // The old website's custom domain may be back in the settings (#957).
        Answer answer = await AskAsync(question, asking, trail);
        if (answer == Answer.Deleted) afterAWebsiteWasDeleted?.Invoke();
        if (offer is not null) await UndoDeployOffer.OfferInTheChosenWindow(offer, folder, offering, trail);
    }

    /// <summary>The whole question: asked, acted on, and one trail line. One host for the question and its Try Agains.</summary>
    internal static async Task<Answer> AskAsync(UndoNewWebsiteQuestion? question, IWindowAskingAboutTheNewWebsite window, Action<UndoTrailLine> trail)
    {
        if (question is null) return Answer.NotOffered;
        NewWebsite website = question.Website;
        bool tryingToDelete = await window.AskToDelete(Title, Message(website.Destination, question.Course, question.Section), DeleteButton, KeepButton);
        Answer answer = Answer.Kept;
        string? why = null;
        IUndoWebsiteHost? host = null;
        while (tryingToDelete)
        {
            host ??= question.HostMaker();
            IUndoWebsiteHost chosenHost = host;
            (Answer Answer, string? Why) deletion = await Task.Run(() => DeleteAsync(website, question.Root, chosenHost, trail, question.Course, question.Section));
            answer = deletion.Answer;
            why = deletion.Why;
            if (answer == Answer.Deleted) await Task.Run(() => PutTheDomainBack(question, trail));
            if (answer != Answer.NotDeleted) break;
            // Try Again goes round once more; Keep Website ends it here.
            tryingToDelete = await window.TellNotDeleted(NotDeletedTitle, NotDeletedMessage(website.Destination, website.Site, question.Section), TryAgainButton, KeepButton);
        }
        trail(new UndoTrailLine(ActivityTrail.Event.UndidOrRedidAChange, question.Course, question.Section, TrailWords(answer, why)));
        return answer;
    }

    /// <summary>Deletes the website on its host, then puts last year's record back in its place; the record stays when the host did not delete it.</summary>
    internal static async Task<(Answer Answer, string? Why)> DeleteAsync(NewWebsite website, string root, IUndoWebsiteHost host,
                                                                        Action<UndoTrailLine> trail, string? course, int section)
    {
        string? whyNot = website.RepositoryNumber is { } number
            ? await host.WhyTheRepositoryWasNotDeletedAsync(website.Site, number).ConfigureAwait(false)
            : await host.WhyTheSiteWasNotDeletedAsync(website.Destination, website.Site).ConfigureAwait(false);
        if (whyNot is not null) return (Answer.NotDeleted, whyNot);
        // One rename over the deleted website's record: the place never
        // stands empty, so no deploy meanwhile starts another new website.
        try
        {
            File.Move(Path.Combine(root, website.KeptPath), Path.Combine(root, website.RecordPath), overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            trail(new UndoTrailLine(ActivityTrail.Event.ActionMetAnError, course, section,
                ActivityTrail.ActionMetAnErrorWords("Undo", RollOverLastStep.TrailWords.PuttingTheRecordBack, website.Destination,
                    ActivityTrail.ErrorKind(error), "The next deploy of this section starts from the record in its place.")));
        }
        return (Answer.Deleted, null);
    }

    /// <summary>
    /// The section uses the old website again, so the custom domain it had
    /// there goes back in the course's settings (#957; the mac's
    /// <c>putTheDomainBack</c>).
    /// </summary>
    private static void PutTheDomainBack(UndoNewWebsiteQuestion question, Action<UndoTrailLine> trail)
    {
        try
        {
            RollOverCustomDomain.PutBack(question.Step, question.Website.Destination, question.Section, question.Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or Newtonsoft.Json.JsonException)
        {
            trail(new UndoTrailLine(ActivityTrail.Event.ActionMetAnError, question.Course, question.Section,
                ActivityTrail.ActionMetAnErrorWords("Undo", "putting the old website's custom domain back", question.Website.Destination,
                    ActivityTrail.ErrorKind(error), "The section's settings keep the domain chosen in Roll Over.")));
        }
    }

    /// <summary>"Undo Roll Over to a New Year: the new website offered, not deleted (no token)".</summary>
    internal static string TrailWords(Answer answer, string? why)
    {
        string said = answer switch
        {
            Answer.Kept => "offered, kept",
            Answer.Deleted => "offered, deleted",
            Answer.NotDeleted => "offered, not deleted",
            _ => "not offered",
        };
        string line = "Undo Roll Over: the new website " + said;
        if (why is not null) line += " (" + why + ")";
        return line;
    }
}

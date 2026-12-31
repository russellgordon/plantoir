using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 S7c1 (the mac's <c>UndoNewWebsiteAfterRollOverTests</c>): after an
/// Undo of Roll Over left the website records apart, the teacher is asked
/// once; Keep Website changes nothing, Delete Website deletes the new website
/// on its host and puts last year's record back, a failed deletion shows its
/// alert with Try Again, and the trail says which, never a site id or token.
/// </summary>
public sealed class UndoNewWebsiteAfterRollOverTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Record = "ICS3U/.netlify_sites/section-2.json";
    private const string Kept = "ICS3U/.netlify_sites/section-2 (before Roll Over).json";
    private const string NewSite = "site-new-2027";
    private const string LastYearsSite = "site-last-year";

    private readonly string _root = Directory.CreateTempSubdirectory("s7c1-").FullName;
    private readonly List<UndoTrailLine> _trail = [];
    private readonly object _trailGuard = new();

    // ---- Initializer -----------------------------------------------------------------

    public UndoNewWebsiteAfterRollOverTests()
    {
        WriteRecord(Record, "{\"id\":\"" + NewSite + "\"}");
        WriteRecord(Kept, "{\"id\":\"" + LastYearsSite + "\"}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    // ---- Helpers ---------------------------------------------------------------------

    private void WriteRecord(string relative, string text)
    {
        string full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string ReadRecord(string relative) => File.ReadAllText(Path.Combine(_root, relative));

    private static UndoStep RollOverStep(string record = Record, string kept = Kept, string actionKey = "rollOver") => new()
    {
        Seq = 7,
        Readable = true,
        ActionKey = actionKey,
        Course = "ICS3U",
        Section = 2,
        Ops = [new UndoOp { Kind = UndoOp.MoveApart, Readable = true, From = record, To = kept }],
    };

    private UndoNewWebsiteQuestion? QuestionAfter(UndoStep step, IReadOnlyList<string> leftApart, IUndoWebsiteHost host,
                                                  UndoOutcomeKind kind = UndoOutcomeKind.Undone) =>
        UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(step, _root, new Dictionary<string, string?>()),
            new UndoOutcome(kind, step.Seq) { LeftApart = leftApart }, "ICS3U", 2, () => host);

    private Task<UndoNewWebsiteAfterRollOver.Answer> Ask(UndoNewWebsiteQuestion? question, AnsweringWindow window) =>
        UndoNewWebsiteAfterRollOver.AskAsync(question, window, line => { lock (_trailGuard) _trail.Add(line); });

    private List<string> TrailWords()
    {
        lock (_trailGuard) return [.. _trail.Select(line => line.Words)];
    }

    // ---- 1. When it is asked ---------------------------------------------------------

    [Fact]
    public void AskedOnlyWhenTheRecordsWereLeftApartAndNameANewSite()
    {
        var host = new DeletingHost();
        UndoNewWebsiteQuestion? asked = QuestionAfter(RollOverStep(), [Record], host);
        Assert.NotNull(asked);
        Assert.Equal(NewSite, asked!.Website.Site);
        Assert.Equal("netlify", asked.Website.Destination);
        Assert.Null(QuestionAfter(RollOverStep(), [], host));
        Assert.Null(QuestionAfter(RollOverStep(), [Record], host, UndoOutcomeKind.Redone));
        Assert.Null(QuestionAfter(RollOverStep(actionKey: "reDateClasses"), [Record], host));
    }

    [Fact]
    public void ARecordNamingLastYearsSiteAsksNothing()
    {
        WriteRecord(Record, "{\"id\":\"" + LastYearsSite + "\"}");
        Assert.Null(QuestionAfter(RollOverStep(), [Record], new DeletingHost()));
    }

    /// <summary>
    /// No course named: nothing is asked, never the question with an empty
    /// course (the mac's <c>guard let course = judged.course</c>,
    /// <c>EditUndoCommands.swift</c> 920). MUST FAIL with the question asked.
    /// </summary>
    [Fact]
    public void AStepNamingNoCourseAsksNothing()
    {
        UndoStep step = RollOverStep() with { Course = null };
        Assert.Null(UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(step, _root, new Dictionary<string, string?>()),
            new UndoOutcome(UndoOutcomeKind.Undone, step.Seq) { LeftApart = [Record] }, null, 2, () => new DeletingHost()));
    }

    [Fact]
    public void AKeptRecordMissingAsksNothing()
    {
        File.Delete(Path.Combine(_root, Kept));
        Assert.Null(QuestionAfter(RollOverStep(), [Record], new DeletingHost()));
    }

    [Fact]
    public void ACloudflareRecordIsAskedAboutByItsName()
    {
        const string cfRecord = "ICS3U/.cloudflare_sites/section-2.json";
        const string cfKept = "ICS3U/.cloudflare_sites/section-2 (before Roll Over).json";
        WriteRecord(cfRecord, "{\"name\":\"ics3u-2-new\"}");
        WriteRecord(cfKept, "{\"name\":\"ics3u-2\"}");
        UndoNewWebsiteQuestion? asked = QuestionAfter(RollOverStep(cfRecord, cfKept), [cfRecord], new DeletingHost());
        Assert.Equal(("cloudflare_pages", "ics3u-2-new"), (asked!.Website.Destination, asked.Website.Site));
    }

    // ---- 2. Keep and Delete ----------------------------------------------------------

    [Fact]
    public async Task KeepWebsiteDeletesNothingAndChangesNothing()
    {
        var host = new DeletingHost();
        var window = new AnsweringWindow(deletes: false);
        Assert.Equal(UndoNewWebsiteAfterRollOver.Answer.Kept, await Ask(QuestionAfter(RollOverStep(), [Record], host), window));
        Assert.Empty(host.AskedToDelete());
        Assert.Contains(NewSite, ReadRecord(Record));
        Assert.Contains(LastYearsSite, ReadRecord(Kept));
        Assert.Equal(["Undo Roll Over: the new website offered, kept"], TrailWords());
        Assert.Empty(window.Told);
    }

    [Fact]
    public async Task DeleteWebsiteDeletesThatSiteAndPutsLastYearsRecordBack()
    {
        var host = new DeletingHost();
        var window = new AnsweringWindow(deletes: true);
        Assert.Equal(UndoNewWebsiteAfterRollOver.Answer.Deleted, await Ask(QuestionAfter(RollOverStep(), [Record], host), window));
        Assert.Equal([("netlify", NewSite)], host.AskedToDelete());
        Assert.Contains(LastYearsSite, ReadRecord(Record));
        Assert.False(File.Exists(Path.Combine(_root, Kept)));
        Assert.Equal(["Undo Roll Over: the new website offered, deleted"], TrailWords());
    }

    [Fact]
    public async Task LastYearsWebsiteIsNeverDeleted()
    {
        var host = new DeletingHost { FailuresFirst = 1 };
        await Ask(QuestionAfter(RollOverStep(), [Record], host), new AnsweringWindow(deletes: true, tryAgainTimes: 1));
        foreach ((string _, string site) in host.AskedToDelete()) Assert.NotEqual(LastYearsSite, site);
    }

    [Fact]
    public async Task TheRecordIsNotRenamedBeforeTheHostAnswers()
    {
        var host = new DeletingHost();
        host.WhileAsked = () => ReadRecord(Record);
        await Ask(QuestionAfter(RollOverStep(), [Record], host), new AnsweringWindow(deletes: true));
        Assert.Contains(NewSite, host.RecordWhileAsked!);
    }

    // ---- 3. A deletion that fails ----------------------------------------------------

    [Fact]
    public async Task AFailedDeletionSaysSoAndKeepWebsiteLeavesIt()
    {
        var host = new DeletingHost { FailuresFirst = int.MaxValue, Why = "did not answer" };
        var window = new AnsweringWindow(deletes: true);
        Assert.Equal(UndoNewWebsiteAfterRollOver.Answer.NotDeleted, await Ask(QuestionAfter(RollOverStep(), [Record], host), window));
        Assert.Equal([(UndoNewWebsiteAfterRollOver.NotDeletedTitle, UndoNewWebsiteAfterRollOver.NotDeletedMessage("netlify", NewSite, 2))], window.Told);
        Assert.Contains(NewSite, ReadRecord(Record));
        Assert.Contains(LastYearsSite, ReadRecord(Kept));
        Assert.Equal(["Undo Roll Over: the new website offered, not deleted (did not answer)"], TrailWords());
    }

    [Fact]
    public async Task TryAgainAsksTheHostAgainUntilItDeletes()
    {
        var host = new DeletingHost { FailuresFirst = 1 };
        int madeHosts = 0;
        UndoNewWebsiteQuestion question = UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(RollOverStep(), _root, new Dictionary<string, string?>()),
            new UndoOutcome(UndoOutcomeKind.Undone, 7) { LeftApart = [Record] }, "ICS3U", 2,
            () => { Interlocked.Increment(ref madeHosts); return host; })!;
        var window = new AnsweringWindow(deletes: true, tryAgainTimes: 5);
        Assert.Equal(UndoNewWebsiteAfterRollOver.Answer.Deleted, await Ask(question, window));
        Assert.Equal(2, host.AskedToDelete().Count);
        Assert.Single(window.Told);
        Assert.Equal(1, madeHosts);
        Assert.Contains(LastYearsSite, ReadRecord(Record));
    }

    [Fact]
    public async Task KeepWebsiteAfterATryAgainStopsAsking()
    {
        var host = new DeletingHost { FailuresFirst = int.MaxValue };
        var window = new AnsweringWindow(deletes: true, tryAgainTimes: 1);
        await Ask(QuestionAfter(RollOverStep(), [Record], host), window);
        Assert.Equal(2, host.AskedToDelete().Count);
        Assert.Equal(2, window.Told.Count);
        Assert.Equal(window.Told[0], window.Told[1]);
        Assert.Contains(NewSite, ReadRecord(Record));
    }

    [Fact]
    public async Task NotDeletedSaysWhyAndNeverTheSite()
    {
        var host = new DeletingHost { FailuresFirst = int.MaxValue, Why = "no token" };
        await Ask(QuestionAfter(RollOverStep(), [Record], host), new AnsweringWindow(deletes: true));
        string line = Assert.Single(TrailWords());
        Assert.Equal("Undo Roll Over: the new website offered, not deleted (no token)", line);
        Assert.DoesNotContain(NewSite, line);
        Assert.Equal(ActivityTrail.Event.UndidOrRedidAChange, _trail[0].Event);
    }

    [Fact]
    public async Task NoQuestionAsksNothingAndSaysNothing()
    {
        var window = new AnsweringWindow(deletes: true);
        Assert.Equal(UndoNewWebsiteAfterRollOver.Answer.NotOffered, await Ask(null, window));
        Assert.Equal(0, window.Asked);
        Assert.Empty(TrailWords());
    }

    [Fact]
    public async Task TheNoHostAndTheDefaultSayTheyDidNotDelete()
    {
        Assert.Equal("did not answer", await new UndoNoWebsiteHost().WhyTheSiteWasNotDeletedAsync("netlify", NewSite));
        IUndoWebsiteHost onlyReads = new HostThatOnlyReads();
        Assert.Equal("the host did not delete it", await onlyReads.WhyTheSiteWasNotDeletedAsync("netlify", NewSite));
    }

    [Fact]
    public async Task TheQuestionComesBeforeTheOfferToDeploy()
    {
        var window = new AnsweringWindow(deletes: false);
        window.Folder = _root;
        await UndoNewWebsiteAfterRollOver.AskThenOfferToDeploy(
            QuestionAfter(RollOverStep(), [Record], new DeletingHost()), new UndoDeployDecision("ICS3U", [2], true), _root,
            window, window, line => { lock (_trailGuard) _trail.Add(line); });
        Assert.Equal(["question", "offer"], window.Order);
    }

    // ---- 4. The words ----------------------------------------------------------------

    [Fact]
    public void TheWordsAreTheContractsLetterForLetter()
    {
        var wording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();
        string Said(string key) => wording[key]!.GetValue<string>();
        Assert.Equal(Said("undoRollOverNewWebsiteTitle"), UndoNewWebsiteAfterRollOver.Title);
        Assert.Equal(Said("undoRollOverNewWebsiteMessage"),
                     UndoNewWebsiteAfterRollOver.MessageFirst + "\n\n" + UndoNewWebsiteAfterRollOver.MessageSecond);
        Assert.Equal(Said("undoRollOverNewWebsiteKeepButton"), UndoNewWebsiteAfterRollOver.KeepButton);
        Assert.Equal(Said("undoRollOverNewWebsiteDeleteButton"), UndoNewWebsiteAfterRollOver.DeleteButton);
        Assert.Equal(Said("undoRollOverNewWebsiteNotDeletedTitle"), UndoNewWebsiteAfterRollOver.NotDeletedTitle);
        Assert.Equal(Said("undoRollOverNewWebsiteNotDeletedMessage"), UndoNewWebsiteAfterRollOver.NotDeletedMessageWords);
        Assert.Equal(Said("undoRollOverNewWebsiteNotDeletedMessageOnGitHub"), UndoNewWebsiteAfterRollOver.NotDeletedMessageOnGitHubWords);
        Assert.Equal(Said("undoRollOverNewWebsiteTryAgainButton"), UndoNewWebsiteAfterRollOver.TryAgainButton);
    }

    [Fact]
    public void TheNotDeletedWordsForBothHostsAreRuled()
    {
        var host = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!["undoRollOverNewWebsiteNotDeletedHost"]!;
        Assert.Equal(host["netlify"]!.GetValue<string>(), UndoNewWebsiteAfterRollOver.HostName("netlify"));
        Assert.Equal(host["cloudflare_pages"]!.GetValue<string>(), UndoNewWebsiteAfterRollOver.HostName("cloudflare_pages"));
        Assert.Equal(host["github_pages"]!.GetValue<string>(), UndoNewWebsiteAfterRollOver.HostName("github_pages"));
        Assert.Equal("Cloudflare didn’t answer, so the website you deployed for Section 2 is still online. Check your internet connection. "
                     + "To delete it yourself, open Cloudflare and delete the website there.",
                     UndoNewWebsiteAfterRollOver.NotDeletedMessage("cloudflare_pages", "ics3u-s2", 2));
        Assert.StartsWith("Section 2 of ICS3U is back as it was before Roll Over.", UndoNewWebsiteAfterRollOver.Message("cloudflare_pages", "ICS3U", 2));
    }

    /// <summary>
    /// Ruling 313.14: on GitHub the alert names the section's own repository, without the
    /// account in front, in a paragraph of its own. MUST FAIL with the other hosts' sentence.
    /// </summary>
    [Fact]
    public void GitHubsNotDeletedWordsNameTheRepository()
    {
        Assert.Equal("GitHub didn’t answer, so the website you deployed for Section 1 is still online. Check your internet connection.\n\n"
                     + "To delete it yourself, open GitHub and delete the repository “ics3u-s1-2026-quillfeather”.",
                     UndoNewWebsiteAfterRollOver.NotDeletedMessage("github_pages", "quillfeather/ics3u-s1-2026-quillfeather", 1));
    }

    /// <summary>On GitHub Pages the question says the repository goes too (ruling 304.8), and its pages may stay ten minutes (313.15); nowhere else.</summary>
    [Fact]
    public void OnlyGitHubsQuestionSaysTheRepositoryGoesToo()
    {
        string words = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!["undoRollOverNewWebsiteAlsoDeleted"]!["github_pages"]!.GetValue<string>();
        Assert.Equal(words, UndoNewWebsiteAfterRollOver.MessageThirdOnGitHub);
        Assert.EndsWith("Its pages may stay visible for up to 10 minutes.", words);
        string said = "\n\n" + words;
        string onNetlify = UndoNewWebsiteAfterRollOver.Message("netlify", "ICS3U", 1);
        Assert.Equal(onNetlify, UndoNewWebsiteAfterRollOver.Message("cloudflare_pages", "ICS3U", 1));
        Assert.Equal(onNetlify + said, UndoNewWebsiteAfterRollOver.Message("github_pages", "ICS3U", 1));
        Assert.EndsWith("Undo can’t bring it back.", onNetlify);
    }

    // ---- Fakes -----------------------------------------------------------------------

    /// <summary>The window's two dialogs, answered as the test says; read from one thread at a time, guarded anyway.</summary>
    private sealed class AnsweringWindow(bool deletes, int tryAgainTimes = 0) : IWindowAskingAboutTheNewWebsite, IWindowOfferingToDeploy
    {
        private readonly object _guard = new();
        private readonly List<(string Title, string Message)> _told = [];
        private readonly List<string> _order = [];
        private string? _folder;

        public string? Folder { get { lock (_guard) return _folder; } set { lock (_guard) _folder = value; } }

        internal List<string> Order { get { lock (_guard) return [.. _order]; } }

        public bool DeployIsGreyed(string courseCode, int section) => false;

        public bool ADialogIsOpen => false;

        public Task<DeployOfferAnswer> AskToDeploy(string title, string message, string deployButton, string cancelButton)
        {
            lock (_guard) _order.Add("offer");
            return Task.FromResult(DeployOfferAnswer.Cancel);
        }

        public bool SelectAndPressDeploy(string courseCode, int section) => false;
        private int _asked;
        private int _triesLeft = tryAgainTimes;

        internal int Asked { get { lock (_guard) return _asked; } }

        internal List<(string Title, string Message)> Told { get { lock (_guard) return [.. _told]; } }

        public Task<bool> AskToDelete(string title, string message, string deleteButton, string keepButton)
        {
            lock (_guard)
            {
                _asked++;
                _order.Add("question");
            }
            return Task.FromResult(deletes);
        }

        public Task<bool> TellNotDeleted(string title, string message, string tryAgainButton, string keepButton)
        {
            lock (_guard)
            {
                _told.Add((title, message));
                if (_triesLeft <= 0) return Task.FromResult(false);
                _triesLeft--;
                return Task.FromResult(true);
            }
        }
    }

    /// <summary>A host that deletes after <see cref="FailuresFirst"/> refusals; every field behind one lock.</summary>
    private sealed class DeletingHost : IUndoWebsiteHost
    {
        private readonly object _guard = new();
        private readonly List<(string Destination, string Site)> _asked = [];
        private int _failuresFirst;
        private string _why = "the host answered 500";
        private Func<string>? _whileAsked;
        private string? _recordWhileAsked;

        internal int FailuresFirst { get { lock (_guard) return _failuresFirst; } init { _failuresFirst = value; } }

        internal string Why { get { lock (_guard) return _why; } init { _why = value; } }

        internal Func<string>? WhileAsked { get { lock (_guard) return _whileAsked; } set { lock (_guard) _whileAsked = value; } }

        internal string? RecordWhileAsked { get { lock (_guard) return _recordWhileAsked; } }

        internal List<(string Destination, string Site)> AskedToDelete() { lock (_guard) return [.. _asked]; }

        public UndoWebsiteLive Live(string destination, string site) => new UndoWebsiteLive.NotAnswered();

        public bool MakeLive(string destination, string site, string version) => false;

        public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) =>
            Task.FromResult<UndoWebsiteLive>(new UndoWebsiteLive.NotAnswered());

        public Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site)
        {
            Func<string>? whileAsked = WhileAsked;
            string? seen = whileAsked?.Invoke();
            lock (_guard)
            {
                _asked.Add((destination, site));
                if (seen is not null) _recordWhileAsked = seen;
                if (_failuresFirst > 0)
                {
                    _failuresFirst--;
                    return Task.FromResult<string?>(_why);
                }
                return Task.FromResult<string?>(null);
            }
        }
    }

    /// <summary>A host with only the three reading members, so the seam's default answers.</summary>
    private sealed class HostThatOnlyReads : IUndoWebsiteHost
    {
        public UndoWebsiteLive Live(string destination, string site) => new UndoWebsiteLive.NotAnswered();

        public bool MakeLive(string destination, string site, string version) => false;

        public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) =>
            Task.FromResult<UndoWebsiteLive>(new UndoWebsiteLive.NotAnswered());
    }
}

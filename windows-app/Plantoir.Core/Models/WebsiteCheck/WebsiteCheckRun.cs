using System.Diagnostics;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// One section's website check as this app runs it (#1233; the mac's
/// <c>WebsiteCheckRun.swift</c>): what it is doing, and how it ended. Held for
/// the life of the app and never replaced, as <see cref="SectionDeployRun"/>
/// is and for its reason: the section's page is made again at every
/// selection, and a check outlives it.
/// </summary>
/// <remarks>
/// <b>Threading.</b> Everything here is the interface thread's: it is begun
/// there, and every wait comes back there. The reading of the built pages and
/// the writing of the record are done on a worker, which is handed values and
/// touches nothing of this object.
/// </remarks>
public sealed class WebsiteCheckRun
{
    // ---- Types -------------------------------------------------------------------------

    /// <summary>How far a check has come.</summary>
    public abstract record State
    {
        public sealed record Idle : State;

        /// <summary>Being read and reached: the pages are not counted yet.</summary>
        public sealed record Starting : State;

        public sealed record Checking(int Page, int Count) : State;

        public sealed record Ended(WebsiteCheckEnding Ending) : State;
    }

    /// <summary>What a check needs, read from the course before it begins.</summary>
    /// <param name="SectionOutput">The section's built output, where the record goes too.</param>
    public sealed record Request(string CourseFolder, string SectionOutput, string CourseCode, string CourseShown, int Section,
                                 WebsiteCheckPlan.Website Website, WebsiteCheckReason Why);

    /// <summary>What a check reaches out with; a test gives its own.</summary>
    public sealed record Tools(IWebsiteCheckBrowsing Browsing, IWebsiteCheckReaching Reaching)
    {
        /// <summary>How long to go on asking for the version just deployed, from the start of the check.</summary>
        public TimeSpan ForTheNewVersion { get; init; } = TimeSpan.FromSeconds(WebsiteCheckRules.SecondsForAPage);

        /// <summary>How often it is asked for.</summary>
        public TimeSpan BetweenAsks { get; init; } = TimeSpan.FromSeconds(WebsiteCheckRules.SecondsBetweenAsksForTheNewVersion);
    }

    /// <summary>Pages waiting to be opened, and what was learned of the others.</summary>
    private sealed class PagesToOpen(IEnumerable<WebsiteCheckPlan.Page> pages)
    {
        public Queue<WebsiteCheckPlan.Page> Waiting { get; } = new(pages);
        public Dictionary<string, WebsiteCheckPageResult> Results { get; } = new(StringComparer.Ordinal);
        public int Begun { get; set; }
    }

    // ---- Stored properties ---------------------------------------------------------------

    private CancellationTokenSource? _stop;

    /// <summary>The number of the latest check, so one that was stopped can never write over the next.</summary>
    private int _latest;

    /// <summary>Something a view draws has moved. On the interface thread.</summary>
    public event Action? Changed;

    public State Now { get; private set; } = new State.Idle();

    /// <summary>The website the section was last deployed to, as last looked for; Check Website is greyed while there is none.</summary>
    public WebsiteCheckPlan.Website? Website { get; private set; }

    /// <summary>Why the latest check began, which decides where it is drawn.</summary>
    public WebsiteCheckReason Why { get; private set; } = WebsiteCheckReason.Command;

    /// <summary>The address the latest check opened.</summary>
    public Uri? Address { get; private set; }

    /// <summary>The check under way, or the last one, done when it is over. For tests.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    // ---- Computed properties ---------------------------------------------------------------

    public bool IsRunning => Now is State.Starting or State.Checking;

    // ---- Functions ----------------------------------------------------------------------------

    public void NoteTheWebsite(WebsiteCheckPlan.Website? found)
    {
        if (Website == found) return;
        Website = found;
        Changed?.Invoke();
    }

    /// <summary>Begins a check. Does nothing while one is running.</summary>
    /// <param name="whenEnded">Called once it has ended by itself or by Cancel, never when a deploy stopped it.</param>
    public void Start(Request request, Tools tools, Action whenEnded)
    {
        if (IsRunning) return;
        int number = ++_latest;
        var stop = _stop = new CancellationTokenSource();
        Why = request.Why;
        Address = request.Website.Address;
        Move(new State.Starting());
        Work = RunToItsEnd();

        async Task RunToItsEnd()
        {
            WebsiteCheckEnding ending;
            try { ending = await RunAsync(request, tools, number, stop.Token); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { ending = new WebsiteCheckEnding.Cancelled(); }
            // Nothing here throws on purpose; what does anyway must not leave a check that never ends.
            catch (Exception) { ending = new WebsiteCheckEnding.NotReached(); }
            finally { if (ReferenceEquals(_stop, stop)) _stop = null; }
            if (_latest != number) return;
            ActivityTrail.Note(ActivityTrail.Event.WebsiteChecked, WebsiteCheckRules.TrailLine(ending, request.Why), request.CourseCode, request.Section);
            Move(new State.Ended(ending));
            whenEnded();
        }
    }

    /// <summary>Cancel: only the check stops, and it says so.</summary>
    public void Cancel() => _stop?.Cancel();

    /// <summary>A new deploy: the check stops and nothing of it stays on the screen.</summary>
    public void StopForADeploy()
    {
        _latest++;
        _stop?.Cancel();
        _stop = null;
        Move(new State.Idle());
    }

    /// <summary>Done: the teacher has seen how it ended.</summary>
    public void ClearTheEnding()
    {
        if (!IsRunning) Move(new State.Idle());
    }

    private void Move(State to)
    {
        if (Now == to) return;
        Now = to;
        Changed?.Invoke();
    }

    // ---- Functions: the check ------------------------------------------------------------------

    private async Task<WebsiteCheckEnding> RunAsync(Request request, Tools tools, int number, CancellationToken stop)
    {
        // One limit for the whole check, so a host that keeps serving the
        // version before costs the wait once and not once a page.
        var sinceTheStart = Stopwatch.StartNew();
        var pages = await Task.Run(() => WebsiteCheckPlan.Pages(request.CourseFolder, request.Section, request.SectionOutput, request.Website,
                                                                WebsiteCheckRules.AsksForTheNewVersion(request.Why, request.Website.Deploy, DateTimeOffset.UtcNow), stop), stop);
        if (pages.Count > 0 && !await tools.Reaching.AnswersAsync(request.Website.Address, stop))
        {
            stop.ThrowIfCancellationRequested();
            return new WebsiteCheckEnding.NotReached();
        }

        // Every page once, a few at a time; then the ones with something
        // broken a second time, with nothing kept from the first.
        var first = await OpenAsync(pages, tries: 0, tools, sinceTheStart, number, stop);
        var again = pages.Where(page => WebsiteCheckRules.IsTriedAgain(first[page.Place].Items, tries: 1)).ToList();
        var second = await OpenAsync(again, tries: 1, tools, sinceTheStart, number, stop);
        var results = pages.Select(page => second.TryGetValue(page.Place, out var later)
            ? first[page.Place] with { Items = WebsiteCheckRules.Joining(first[page.Place].Items, later.Items) }
            : first[page.Place]).ToList();
        stop.ThrowIfCancellationRequested();   // a cancelled check writes nothing
        if (results.Count > 0 && !results.Any(result => result.WasReached)) return new WebsiteCheckEnding.NotReached();

        var rows = await Task.Run(() => Written(results, request), CancellationToken.None);
        return new WebsiteCheckEnding.Finished(
            results.Count(result => !result.CouldNotBeChecked), results.Count(result => result.CouldNotBeChecked),
            rows.Where(row => !row.Carried).Select(row => row.Id).ToList());
    }

    /// <summary>What was learned of each page, by its place.</summary>
    private async Task<IReadOnlyDictionary<string, WebsiteCheckPageResult>> OpenAsync(
        IReadOnlyList<WebsiteCheckPlan.Page> pages, int tries, Tools tools, Stopwatch sinceTheStart, int number, CancellationToken stop)
    {
        var toOpen = new PagesToOpen(pages);
        if (pages.Count == 0) return toOpen.Results;
        using var opened = await tools.Browsing.OpenAsync(tries, stop);
        await Task.WhenAll(Enumerable.Range(0, WebsiteCheckRules.PagesAtOnce).Select(_ => OpenTheNextPages()));
        return toOpen.Results;

        async Task OpenTheNextPages()
        {
            while (toOpen.Waiting.TryDequeue(out var page))
            {
                stop.ThrowIfCancellationRequested();
                toOpen.Begun++;
                // The second try moves no number the teacher has already seen.
                if (tries == 0 && _latest == number) Move(new State.Checking(toOpen.Begun, pages.Count));
                toOpen.Results[page.Place] = opened is not null && await TheNewVersionIsServed(page, tools, sinceTheStart, stop)
                    ? await opened.CheckAsync(page, stop)
                    : new WebsiteCheckPageResult(page.Place, WasReached: true, Array.Empty<WebsiteCheckItem>());
            }
        }
    }

    /// <summary>
    /// Whether the website serves the version just deployed
    /// (<c>websiteCheck.newVersion</c>), asked again until the limit: a host
    /// may go on serving the one before it for a while, and a fault corrected
    /// in this deploy must not be told again. Yes at once when nothing was deployed.
    /// </summary>
    private static async Task<bool> TheNewVersionIsServed(WebsiteCheckPlan.Page page, Tools tools, Stopwatch sinceTheStart, CancellationToken stop)
    {
        if (page.Built is not { } built) return true;
        while (true)
        {
            if (await tools.Reaching.HtmlAsync(page.Address, stop) is { } served && WebsiteCheckRules.IsTheSameVersion(built, served)) return true;
            stop.ThrowIfCancellationRequested();
            if (sinceTheStart.Elapsed >= tools.ForTheNewVersion) return false;
            await Task.Delay(tools.BetweenAsks, stop);   // timed: how often the host is asked for the new version
        }
    }

    /// <summary>Writes what was found beside the section's build, and answers its rows. On a worker.</summary>
    private static IReadOnlyList<SectionProblemRow> Written(IReadOnlyList<WebsiteCheckPageResult> results, Request request)
    {
        string path = WebsiteCheckRecord.PathFor(request.SectionOutput);
        string checkedAt = WebsiteCheckRecord.Now();
        var rows = WebsiteCheckRules.Rows(results, request.CourseShown, request.Section, checkedAt, WebsiteCheckRecord.RowsAsWritten(path));
        WebsiteCheckRecord.Write(path, request.CourseCode, request.Section, request.Website.Deploy, checkedAt, results, rows);
        return rows.Select(SectionProblemRow.Parse).OfType<SectionProblemRow>().ToList();
    }
}

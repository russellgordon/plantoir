using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// Open in Obsidian with the add-ons for diagrams and graphs (#581; the mac's
/// route tests in <c>ObsidianFigureAddOnsTests</c>, #495), driven through a
/// fake <see cref="IObsidianWorld"/> — no window, no Obsidian — one test per
/// step of <c>obsidianAddOnsForFigures.sequence</c> and per rule of what
/// counts as open.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ObsidianOpenRouteTests : IDisposable
{
    private readonly string _root;
    private readonly string _trail;

    public ObsidianOpenRouteTests()
    {
        _root = Directory.CreateTempSubdirectory("plantoir-581-route-").FullName;
        _trail = Path.Combine(_root, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        ObsidianFigureAddOnsThisRun.Forget();
    }

    public void Dispose()
    {
        ObsidianFigureAddOnsThisRun.Forget();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>The world, as data: what it says, and what was asked of it, in order.</summary>
    internal sealed class FakeWorld : IObsidianWorld
    {
        public bool Installed = true;
        public bool Running;
        public bool StaysRunningAfterQuit;
        public string? Registry;
        public ObsidianFigureAddOnsAnswer Stored = ObsidianFigureAddOnsAnswer.NotAsked;
        public ObsidianFigureAddOnsTrail.Answered OfferAnswer = ObsidianFigureAddOnsTrail.Answered.AddThem;
        public bool ReopenAnswer = true;
        public Func<Task>? DuringScan;
        public bool ScanThrows;
        public Action? WhileOfferIsUp;
        /// <summary>When set, the offer waits for this before answering (a question left up).</summary>
        public Task? OfferAnsweredWhen;
        public readonly List<string?> PagesAskedAbout = new();
        /// <summary>The state each offer was handed, which is what its words say (#815).</summary>
        public readonly List<ObsidianFigureAddOnsOffer.CourseOpenState> OfferedStates = new();
        public readonly List<string> Asked = new();
        public string? Carried;
        public string? Defaults;
        /// <summary>The closing question's answer (#1003): true is Close Obsidian and Open.</summary>
        public bool ClosingAnswer = true;
        /// <summary>False: the open finds Obsidian running and hands nothing over, as FolderActions does when Obsidian started after the route's check.</summary>
        public bool OpenHandsOver = true;
        /// <summary>Runs while the closing question is up (Obsidian quitting, or coming to know the course, before the answer).</summary>
        public Action? WhileClosingIsUp;
        public readonly List<ObsidianClosingRequest> ClosingAskedAbout = new();

        public bool IsInstalled() => Installed;
        public bool IsRunning() => Running;
        public string? RegistryText() => Registry;
        public string TargetFor(string folder, string vault) => folder;
        public Task<ObsidianHandOver> OpenAsync(string folder, string vault, string? page = null)
        {
            if (!OpenHandsOver) return Task.FromResult(ObsidianHandOver.MustCloseFirst);
            // As FolderActions: with Obsidian not running, a course it has never seen is added first.
            if (!Running && FailedWrites > 0 && ObsidianFigureAddOnsOffer.VaultThatOpens(folder, Registry) is null)
            {
                FailedWrites--;
                return Task.FromResult(ObsidianHandOver.NotAdded);
            }
            Asked.Add(page is null ? "open " + Path.GetFileName(folder) : "open page " + Path.GetFileName(page));
            return Task.FromResult(ObsidianHandOver.HandedOver);
        }
        public Task QuitAndWaitAsync() { Asked.Add("quit"); if (!StaysRunningAfterQuit) Running = false; return Task.CompletedTask; }

        // ---- #1008: waiting for Obsidian to close ----

        /// <summary>How many times in a row adding the course still fails.</summary>
        public int FailedWrites;
        /// <summary>Set, and the five seconds pass at once: the waiting dialog is due.</summary>
        public bool TheSheetIsDue;
        /// <summary>What is pressed on the waiting dialog, when anything is; null leaves it up until it goes by itself.</summary>
        public Task? CancelIsPressed;
        /// <summary>How long after Cancel Obsidian closes; null: not within any time the route asks about.</summary>
        public double? ClosesAfterCancel;
        /// <summary>What is pressed on "Could not open", in order: true is Try Again.</summary>
        public readonly Queue<bool> CouldNotOpenAnswers = new();
        /// <summary>Runs before each further try.</summary>
        public Action? BetweenTries;
        public readonly List<string> Shows = new();
        public readonly List<double> LimitsAsked = new();
        public int SheetsUp;
        private readonly List<TaskCompletionSource> _waits = new();
        private readonly TaskCompletionSource _sheetShown = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task SheetShown => _sheetShown.Task;

        /// <summary>Obsidian closes: everyone waiting is told, and it is no longer running.</summary>
        public void ObsidianCloses()
        {
            Running = false;
            foreach (var wait in _waits.ToList()) wait.TrySetResult();
        }

        public void AskToQuit()
        {
            Asked.Add("ask to quit");
            if (!StaysRunningAfterQuit) ObsidianCloses();
        }

        public async Task UntilClosedAsync(CancellationToken stop)
        {
            var closes = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waits.Add(closes);
            using var ends = stop.Register(() => closes.TrySetCanceled(stop));
            await closes.Task;
        }

        public bool Register(string vault)
        {
            Assert.False(Running, "the list was written while Obsidian was running");
            if (FailedWrites > 0) { FailedWrites--; return false; }
            Asked.Add("register " + Path.GetFileName(vault));
            Registry = ObsidianFigureAddOnsTests.Registry((vault, true));
            return true;
        }

        private readonly TaskCompletionSource _fiveSecondsBegun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Completes once a wait has begun its five seconds.</summary>
        public Task FiveSecondsBegun => _fiveSecondsBegun.Task;
        public Task BeforeTheWaitingSheetAsync(CancellationToken stop)
        {
            Task time = TheSheetIsDue ? Task.CompletedTask : Task.Delay(Timeout.Infinite, stop);
            _fiveSecondsBegun.TrySetResult();
            return time;
        }

        public Task AfterCancelAsync(double seconds, CancellationToken stop)
        {
            LimitsAsked.Add(seconds);
            if (ClosesAfterCancel is not { } after) return Task.Delay(Timeout.Infinite, stop);
            if (after > seconds) return Task.CompletedTask;
            ObsidianCloses();
            return Task.Delay(Timeout.Infinite, stop);
        }

        public Task BetweenTriesAsync() { BetweenTries?.Invoke(); return Task.CompletedTask; }

        /// <summary>Another dialog that holds the window's one place, until <see cref="TheOtherDialogCloses"/>.</summary>
        public TaskCompletionSource? OtherDialog;
        /// <summary>There is no window to show anything in.</summary>
        public bool NoWindow;
        /// <summary>Runs once as the place comes free (another dialog taking it first).</summary>
        public Action? AsThePlaceComesFree;
        /// <summary>Let go once each time the route begins to wait for the place.</summary>
        public readonly SemaphoreSlim WaitingForThePlace = new(0);
        public static TaskCompletionSource ADialog() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void TheOtherDialogCloses()
        {
            var closing = OtherDialog!;
            OtherDialog = null;
            closing.SetResult();
        }
        public async Task UntilNoDialogIsUpAsync(CancellationToken stop)
        {
            if (OtherDialog is not { } other) return;
            WaitingForThePlace.Release();
            await other.Task.WaitAsync(stop);
            var then = AsThePlaceComesFree;
            AsThePlaceComesFree = null;
            then?.Invoke();
        }

        public async Task<ObsidianWaitingAnswer> ShowWaitingAsync(ObsidianClosingRequest request, CancellationToken goesByItself)
        {
            Assert.False(goesByItself.IsCancellationRequested, "a wait that is over showed its dialog");
            if (NoWindow || OtherDialog is not null)
                return ObsidianWaitingAnswer.NotShown;
            Shows.Add("waiting");
            SheetsUp++;
            var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var goes = goesByItself.Register(() => gone.TrySetResult());
            _sheetShown.TrySetResult();
            await Task.WhenAny(gone.Task, CancelIsPressed ?? gone.Task);
            SheetsUp--;
            return goesByItself.IsCancellationRequested ? ObsidianWaitingAnswer.WentByItself : ObsidianWaitingAnswer.Cancelled;
        }

        public Task<bool> ShowCouldNotOpenAsync(ObsidianClosingRequest request)
        {
            Asked.Add("could not open");
            Shows.Add("couldNotOpen");
            return Task.FromResult(CouldNotOpenAnswers.Count > 0 && CouldNotOpenAnswers.Dequeue());
        }

        public Task<bool> AskClosingAsync(ObsidianClosingRequest request)
        {
            Asked.Add("ask closing");
            ClosingAskedAbout.Add(request);
            WhileClosingIsUp?.Invoke();
            return Task.FromResult(ClosingAnswer);
        }
        public Task ReopenAsync(IReadOnlyList<string> vaultPaths) { Asked.Add("reopen " + string.Join(",", vaultPaths.Select(Path.GetFileName))); return Task.CompletedTask; }
        public async Task<(List<ObsidianFigureAddOn> Needed, List<ObsidianFigureAddOn> WouldAdd)> ScanAsync(string coursePath)
        {
            Asked.Add("scan");
            if (DuringScan is not null) await DuringScan();
            if (ScanThrows) throw new IOException("the course could not be read");
            return await Task.Run(() => ObsidianFigureAddOns.Scan(coursePath)) is var scanned
                ? (Remap(scanned.Needed), Remap(scanned.WouldAdd)) : default;
        }
        public string? CarriedFolder => Carried;
        public string? DefaultsFolder => Defaults;
        /// <summary>#949 E9: when set, the answer is these settings', held and stored as the app's are.</summary>
        public AppSettings? Settings;
        /// <summary>Runs while the reopen question is up.</summary>
        public Func<Task>? WhileReopenIsUp;
        public ObsidianFigureAddOnsAnswer Answer => Settings?.ObsidianFigureAddOnsAnswer ?? Stored;
        public async Task StoreAnswerAsync(ObsidianFigureAddOnsAnswer answer)
        {
            Asked.Add("answer " + answer);
            Stored = answer;
            if (Settings is not null) await Settings.AnswerObsidianFigureAddOnsAsync(answer);
        }
        public AppSettings.FigureAddOnsHold HoldAnswer(ObsidianFigureAddOnsAnswer answer)
        {
            Asked.Add("answer " + answer);
            Stored = answer;
            return Settings is null ? AppSettings.FigureAddOnsHold.Nothing : Settings.HoldFigureAddOnsAnswer(answer);
        }
        public async Task<ObsidianFigureAddOnsTrail.Answered> AskOfferAsync(ObsidianAddOnsRequest request)
        {
            Asked.Add(request.CourseIsOpen ? "offer while open" : "offer");
            OfferedStates.Add(request.OpenState);
            PagesAskedAbout.Add(request.Page);
            WhileOfferIsUp?.Invoke();
            if (OfferAnsweredWhen is not null) await OfferAnsweredWhen;
            return OfferAnswer;
        }
        public async Task<bool> AskReopenAsync(ObsidianAddOnsRequest request)
        {
            Asked.Add("ask reopen");
            PagesAskedAbout.Add(request.Page);
            if (WhileReopenIsUp is not null) await WhileReopenIsUp();
            return ReopenAnswer;
        }

        /// <summary>The scan finds the pinned add-ons; the pass writes the test's small stand-ins with the same ids.</summary>
        public List<ObsidianFigureAddOn> FakeAddOns = new();
        private List<ObsidianFigureAddOn> Remap(List<ObsidianFigureAddOn> pinned) => pinned.Select(p => FakeAddOns.Single(f => f.Id == p.Id)).ToList();
    }

    private (FakeWorld World, Course Course, ObsidianOpenRoute Route) Make(bool reference = false, bool figures = true)
    {
        string course = Path.Combine(_root, "courses", "MPM2D");
        Directory.CreateDirectory(Path.Combine(course, ".obsidian"));
        File.WriteAllText(Path.Combine(course, ".obsidian", "app.json"), "{}");
        File.WriteAllText(Path.Combine(course, "course_config.json"), reference ? "{\"kept_for_reference\": true}" : "{}");
        if (figures) File.WriteAllText(Path.Combine(course, "Graphs.md"), "```functionplot\ny = x^2\n```\n", new UTF8Encoding(false));
        var (addOns, carried) = ObsidianFigureAddOnsTests.FakeAddOns(Path.Combine(_root, "carried-for"), mismatched: false);
        var world = new FakeWorld { Carried = carried, Defaults = ObsidianFigureAddOnsTests.Defaults, FakeAddOns = addOns };
        var model = new Course("MPM2D", course, CourseConfiguration.Load(Path.Combine(course, "course_config.json")));
        return (world, model, new ObsidianOpenRoute(world));
    }

    private bool Added(Course course) => File.Exists(Path.Combine(course.DirectoryPath, ".obsidian", "plugins", "obsidian-functionplot", "manifest.json"));

    private string TrailText => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    private string OpenRegistry(Course course) => ObsidianFigureAddOnsTests.Registry((course.DirectoryPath, true), (Path.Combine(_root, "courses", "ICS3U"), true));

    // Step 1: a reference course is never scanned.
    [Fact]
    public async Task AReferenceCourseIsNeverScanned()
    {
        var (world, course, route) = Make(reference: true);
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        await route.OpenAsync(course, course.DirectoryPath);
        await route.AfterAPreviewAsync(course);
        Assert.Equal(new[] { "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
    }

    // Step 2: no Obsidian, the answer no, or Not Now this run: open, no scan.
    [Fact]
    public async Task WithoutObsidianOrWithNoItOpensWithoutScanning()
    {
        var (world, course, route) = Make();
        world.Installed = false;
        await route.OpenAsync(course, course.DirectoryPath);
        world.Installed = true;
        world.Stored = ObsidianFigureAddOnsAnswer.No;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "open MPM2D", "open MPM2D" }, world.Asked);
    }

    // Steps 3 and 4: a second click while it scans does nothing; nothing to add just opens.
    [Fact]
    public async Task ASecondClickWhileScanningDoesNothing()
    {
        var (world, course, route) = Make(figures: false);
        var release = new TaskCompletionSource();
        world.DuringScan = () => release.Task;
        var first = route.OpenAsync(course, course.DirectoryPath);
        Assert.False(await route.OpenAsync(course, course.DirectoryPath));
        release.SetResult();
        Assert.True(await first);
        Assert.Equal(new[] { "scan", "open MPM2D" }, world.Asked);
    }

    // Step 5: a larger vault is never offered, and says why once.
    [Fact]
    public async Task ALargerVaultIsNeverOfferedAndSaysWhyOnce()
    {
        var (world, course, route) = Make();
        world.Registry = ObsidianFigureAddOnsTests.Registry((Path.Combine(_root, "courses"), false));
        await route.OpenAsync(course, course.DirectoryPath);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "open MPM2D", "scan", "open MPM2D" }, world.Asked);
        Assert.Equal(1, TrailText.Split('\n').Count(l => l.Contains(ObsidianFigureAddOnsTrail.NotTheVault("MPM2D"))));
        Assert.False(Added(course));
    }

    // Step 6: asked BEFORE Obsidian opens; Add Them adds, then opens.
    [Fact]
    public async Task OpenInObsidianAsksBeforeOpening()
    {
        var (world, course, route) = Make();
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "offer", "answer Yes", "open MPM2D" }, world.Asked);
        Assert.True(Added(course));
        Assert.Contains(ObsidianFigureAddOnsTrail.Offered("MPM2D", ObsidianFigureAddOnsTrail.Answered.AddThem), TrailText);
        Assert.Contains("MPM2D · Obsidian add-ons for diagrams and graphs (at Open in Obsidian): Functionplot 1.2.1 added", TrailText);
    }

    /// <summary>
    /// #815: the offer is handed the state the route READ, so its words are
    /// the right ones: open when the list marks the course open, cannot tell
    /// when a list is there and cannot be read, closed when there is no list
    /// at all. Cannot tell still goes the reopen way; no list writes the
    /// add-ons and opens the course without closing Obsidian.
    /// </summary>
    [Fact]
    public async Task TheOfferIsHandedTheStateTheRouteRead()
    {
        var cases = new (string Name, Func<Course, string?> Registry, ObsidianFigureAddOnsOffer.CourseOpenState Expected, bool Quits)[]
        {
            ("marked open", OpenRegistry, ObsidianFigureAddOnsOffer.CourseOpenState.Open, true),
            ("a list that cannot be read", _ => "", ObsidianFigureAddOnsOffer.CourseOpenState.CannotTell, true),
            ("no list at all", _ => null, ObsidianFigureAddOnsOffer.CourseOpenState.Closed, false),
        };
        foreach (var c in cases)
        {
            ObsidianFigureAddOnsThisRun.Forget();
            var (world, course, route) = Make();
            world.Running = true;
            world.Registry = c.Registry(course);
            await route.OpenAsync(course, course.DirectoryPath);
            Assert.True(new[] { c.Expected }.SequenceEqual(world.OfferedStates), $"{c.Name}: offered {string.Join(", ", world.OfferedStates)}");
            Assert.True(c.Quits == world.Asked.Contains("quit"), $"{c.Name}: {string.Join(", ", world.Asked)}");
            Assert.True(Added(course), $"{c.Name}: the add-ons were not added");
            Directory.Delete(course.DirectoryPath, recursive: true);
        }
    }

    // Step 6: Not Now asks no more this run; Not Now with don't ask again stores no.
    [Fact]
    public async Task NotNowAndDontAskAgain()
    {
        var (world, course, route) = Make();
        world.OfferAnswer = ObsidianFigureAddOnsTrail.Answered.NotNow;
        await route.OpenAsync(course, course.DirectoryPath);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "offer", "open MPM2D", "open MPM2D" }, world.Asked);
        Assert.Equal(ObsidianFigureAddOnsAnswer.NotAsked, world.Stored);

        ObsidianFigureAddOnsThisRun.Forget();
        world.Asked.Clear();
        world.OfferAnswer = ObsidianFigureAddOnsTrail.Answered.NotNowDontAskAgain;
        await route.OpenAsync(course, course.DirectoryPath);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "offer", "answer No", "open MPM2D", "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
    }

    // Step 6, open in Obsidian: one dialog; Add Them closes Obsidian first and writes only once it is gone.
    [Fact]
    public async Task TheOfferWhileOpenClosesObsidianBeforeWriting()
    {
        var (world, course, route) = Make();
        world.Running = true;
        world.Registry = OpenRegistry(course);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "offer while open", "answer Yes", "quit", "reopen ICS3U", "open MPM2D" }, world.Asked);
        Assert.True(Added(course));
        Assert.Contains("(after reopening Obsidian): Functionplot 1.2.1 added", TrailText);
    }

    // Add Them checks again when answered: the course may have been opened while the question was up.
    [Fact]
    public async Task AddThemChecksAgainWhenAnswered()
    {
        var (world, course, route) = Make();
        world.WhileOfferIsUp = () => { world.Running = true; world.Registry = OpenRegistry(course); };
        await route.OpenAsync(course, course.DirectoryPath);
        // The button pressed said Add Them, not that Obsidian closes, so the
        // reopen question asks first (#1003, the mac's #995; sequence step 6).
        Assert.Equal(new[] { "scan", "offer", "answer Yes", "ask reopen", "quit", "reopen ICS3U", "open MPM2D" }, world.Asked);
    }

    // Not Now to that reopen question: Obsidian is left alone and the course opens as it is.
    [Fact]
    public async Task AddThemWhenTheCourseOpenedMeanwhileLeavesObsidianAloneOnNotNow()
    {
        var (world, course, route) = Make();
        world.ReopenAnswer = false;
        world.WhileOfferIsUp = () => { world.Running = true; world.Registry = OpenRegistry(course); };
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "offer", "answer Yes", "ask reopen", "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
    }

    // Step 7: with yes and the course closed, add them, then open.
    [Fact]
    public async Task WithYesItAddsThenOpens()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "open MPM2D" }, world.Asked);
        Assert.True(Added(course));
    }

    // Step 8: course open — ask to reopen, never write under it; Reopen reopens every vault that was open, this course last.
    [Fact]
    public async Task WithTheCourseOpenItAsksToReopenAndNeverWritesUnderIt()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.Running = true;
        world.Registry = OpenRegistry(course);
        await route.AfterAPreviewAsync(course);
        Assert.False(Added(course));
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "scan", "ask reopen", "quit", "reopen ICS3U", "open MPM2D" }, world.Asked);
        Assert.True(Added(course));
        Assert.Contains(ObsidianFigureAddOnsTrail.Reopened("MPM2D"), TrailText);
    }

    // A hidden or minimised Obsidian has no window on screen and still holds the list: the registry decides, not the windows.
    [Fact]
    public async Task AHiddenObsidianStillCountsAsOpen()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.Running = true;   // no window is asked about at all
        world.Registry = ObsidianFigureAddOnsTests.Registry((course.DirectoryPath, true));
        world.ReopenAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "ask reopen", "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
    }

    [Fact]
    public async Task AnUnreadableRegistryWhileRunningCountsAsOpen()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.Running = true;
        world.Registry = "{\"vaults\":{\"a\":";   // mid-write
        await route.AfterAPreviewAsync(course);
        Assert.False(Added(course));
    }

    // Later: nothing written, not asked again for this course this run.
    [Fact]
    public async Task LaterWritesNothingAndIsNotAskedAgain()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.Running = true;
        world.Registry = OpenRegistry(course);
        world.ReopenAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "ask reopen", "open MPM2D", "scan", "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
        Assert.Contains(ObsidianFigureAddOnsTrail.ReopenDeclined("MPM2D"), TrailText);
    }

    // An Obsidian that does not close is never written under.
    [Fact]
    public async Task AnObsidianThatDoesNotCloseIsNeverWrittenUnder()
    {
        var (world, course, route) = Make();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.Running = true;
        world.StaysRunningAfterQuit = true;
        world.Registry = OpenRegistry(course);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "ask reopen", "quit", "open MPM2D" }, world.Asked);
        Assert.False(Added(course));
        Assert.Contains(ObsidianFigureAddOnsTrail.DidNotClose("MPM2D"), TrailText);
    }

    // The second trigger: a finished preview adds them only after the yes, and only while the course is closed.
    [Fact]
    public async Task APreviewAddsThemOnlyAfterTheYesAndWhileTheCourseIsClosed()
    {
        var (world, course, route) = Make();
        await route.AfterAPreviewAsync(course);
        Assert.False(Added(course));
        Assert.Empty(world.Asked);
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        await route.AfterAPreviewAsync(course);
        Assert.True(Added(course));
        Assert.Contains("(after a preview): Functionplot 1.2.1 added", TrailText);
        Assert.DoesNotContain("offer", string.Join(" ", world.Asked));
    }

    // ---- #681 / #690: a SECTION's press carries the page and reports early ----

    /// <summary>A page answer for the course's section 1, on disk.</summary>
    private static PreviewedPageSource.Page APage(Course course, string name = "Unit 1, Day 3")
    {
        string folder = Path.Combine(course.DirectoryPath, "section1", "All Classes");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, name + ".md");
        File.WriteAllText(file, "# " + name + "\n");
        return new PreviewedPageSource.Page(file, "section1/All Classes/" + name, Hidden: false);
    }

    private int PressLines => TrailText.Split('\n').Count(line => line.Contains("in Obsidian, ") && line.Contains("MPM2D/1"));

    [Fact]
    public async Task ASectionPressOpensThePageThroughThePageDoor()
    {
        var (world, course, route) = Make(figures: false);
        var page = APage(course);
        var (reported, finished) = route.Press(course, Path.Combine(course.DirectoryPath, "section1"), page, 1);
        Assert.True(await finished);
        Assert.Equal(new OpenInObsidianPress.Opened(page), await reported);
        Assert.Equal(new[] { "scan", "open page Unit 1, Day 3.md" }, world.Asked);
    }

    [Fact]
    public async Task AFallbackOpensTheSectionAsBefore()
    {
        var (world, course, route) = Make(figures: false);
        var fell = new PreviewedPageSource.FellBack(PreviewedPageSource.Fallback.NoPageShowing);
        var (reported, finished) = route.Press(course, Path.Combine(course.DirectoryPath, "section1"), fell, 1);
        await finished;
        Assert.Equal(new OpenInObsidianPress.Opened(fell), await reported);
        Assert.Equal(new[] { "scan", "open section1" }, world.Asked);
        Assert.Contains(PreviewedPageSource.TrailWords(fell), TrailText);
    }

    [Fact]
    public async Task ThePageIsCarriedThroughTheOffer()
    {
        var (world, course, route) = Make();
        var page = APage(course);
        await route.Press(course, course.DirectoryPath, page, 1).Finished;
        Assert.Equal(new[] { "scan", "offer", "answer Yes", "open page Unit 1, Day 3.md" }, world.Asked);
        Assert.Equal(new string?[] { page.File }, world.PagesAskedAbout);
    }

    [Fact]
    public async Task ThePageIsCarriedThroughTheReopenQuestion()
    {
        var (world2, course2, route2) = Make();
        var page = APage(course2);
        world2.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world2.Running = true;
        world2.Registry = OpenRegistry(course2);
        world2.ReopenAnswer = false;
        await route2.Press(course2, course2.DirectoryPath, page, 1).Finished;
        Assert.Equal(new[] { "scan", "ask reopen", "open page Unit 1, Day 3.md" }, world2.Asked);
        Assert.Equal(new string?[] { page.File }, world2.PagesAskedAbout);
    }

    [Fact]
    public async Task APressWhoseQuestionIsUpReportsWaitingAndASecondPressIsToldTheSame()
    {
        var (world, course, route) = Make();
        var page = APage(course);
        var answer = new TaskCompletionSource();
        world.OfferAnsweredWhen = answer.Task;
        Task<bool>? finished = null;
        try
        {
            (var reported, finished) = route.Press(course, course.DirectoryPath, page, 1);
            Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(await reported.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(finished.IsCompleted);

            var (second, secondFinished) = route.Press(course, course.DirectoryPath, page, 1);
            Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(await second);
            Assert.False(await secondFinished);
            Assert.Equal(1, PressLines);
        }
        finally
        {
            // Releases the static BeingOpened and Asking through a real answer.
            answer.TrySetResult();
            if (finished is not null) await finished;
        }
        Assert.Empty(ObsidianFigureAddOnsThisRun.Asking);
        Assert.Empty(ObsidianFigureAddOnsThisRun.BeingOpened);
    }

    [Fact]
    public async Task ASecondPressDuringTheScanIsAlreadyOpeningAndWritesNoLine()
    {
        var (world, course, route) = Make(figures: false);
        var page = APage(course);
        var release = new TaskCompletionSource();
        world.DuringScan = () => release.Task;
        var (_, first) = route.Press(course, course.DirectoryPath, page, 1);
        var (second, secondFinished) = route.Press(course, course.DirectoryPath, page, 1);
        Assert.IsType<OpenInObsidianPress.AlreadyOpening>(await second);
        Assert.False(await secondFinished);
        release.SetResult();
        Assert.True(await first);
        Assert.Equal(1, PressLines);
    }

    [Fact]
    public async Task OnePressOneTrailLine()
    {
        var (world, course, route) = Make();
        var page = APage(course);
        await route.Press(course, course.DirectoryPath, page, 1).Finished;
        Assert.Equal(1, PressLines);
        Assert.Contains("MPM2D/1 · " + PreviewedPageSource.TrailWords(page), TrailText);

        // Without a scan (no Obsidian) too: still one line per press.
        world.Installed = false;
        await route.Press(course, course.DirectoryPath, page, 1).Finished;
        Assert.Equal(2, PressLines);
    }

    [Fact]
    public async Task ACoursePressWritesNoLine()
    {
        var (world, course, route) = Make();
        Assert.True(await route.OpenAsync(course, course.DirectoryPath));
        Assert.DoesNotContain("in Obsidian, the page the preview shows", TrailText);
        Assert.DoesNotContain("not a page of the preview", TrailText);
    }

    /// <summary>
    /// A fault before Obsidian is handed anything is reported as a RESULT,
    /// DidNotOpen - never Opened, never an exception - and the route itself
    /// still faults, so the fault is logged.
    /// </summary>
    [Fact]
    public async Task TheReportSaysDidNotOpenWhenTheScanFails()
    {
        var (world, course, route) = Make();
        world.ScanThrows = true;
        var (reported, finished) = route.Press(course, course.DirectoryPath, APage(course), 1);
        await Assert.ThrowsAsync<IOException>(() => finished);
        Assert.IsType<OpenInObsidianPress.DidNotOpen>(await reported.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.DoesNotContain(world.Asked, asked => asked.StartsWith("open", StringComparison.Ordinal));
        Assert.Empty(ObsidianFigureAddOnsThisRun.BeingOpened);
        Assert.Equal(0, PressLines);
    }

    // ---- #690: the assistant's press, in the order AssistantsObsidianPress keeps ----

    /// <summary>A window for <see cref="AssistantsObsidianPress"/>, as data: what it says, and what was asked of it.</summary>
    private sealed class FakeWindow
    {
        public string? CoursePath;
        public bool DialogOpen;
        public bool Closed;
        /// <summary>How often the press waited on a dialog's closing, and what it waited on: by default one that never closes.</summary>
        public int Waits;
        public Func<Task> WaitingForTheDialog = () => new TaskCompletionSource().Task;
        public Func<Task<OpenInObsidianPress>> Pressing = () => Task.FromResult<OpenInObsidianPress>(new OpenInObsidianPress.Opened(null));
        public readonly List<string> Asked = new();

        public AssistantsObsidianPress.Window AsWindow() => new(
            CoursePath: () => CoursePath,
            DialogIsOpen: () => DialogOpen,
            UntilNoDialogIsUp: () => { Waits++; return WaitingForTheDialog(); },
            IsClosed: () => Closed,
            BringUp: () => Asked.Add(DialogOpen ? "bring up UNDER A DIALOG" : "bring up"),
            Press: () => { Asked.Add("press"); return Pressing(); });
    }

    private static async Task<(OpenInObsidianPress Reported, Task Run)> RunTheAssistantsPress(
        FakeWindow window, TimeSpan? longestWait = null)
    {
        var report = new TaskCompletionSource<OpenInObsidianPress>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = AssistantsObsidianPress.RunAsync(window.AsWindow(), report, longestWait);
        return (await report.Task.WaitAsync(TimeSpan.FromSeconds(10)), run);
    }

    [Fact]
    public async Task TheAssistantsPress_WithNoWindowIsNoWindow()
    {
        var window = new FakeWindow();
        var (reported, run) = await RunTheAssistantsPress(window);
        await run;
        Assert.IsType<OpenInObsidianPress.NoWindow>(reported);
        Assert.Empty(window.Asked);
    }

    [Fact]
    public async Task TheAssistantsPress_ShowsTheSectionThenPresses()
    {
        var window = new FakeWindow { CoursePath = @"C:\courses\MPM2D" };
        var (reported, run) = await RunTheAssistantsPress(window);
        await run;
        Assert.IsType<OpenInObsidianPress.Opened>(reported);
        Assert.Equal(new[] { "bring up", "press" }, window.Asked);
    }

    /// <summary>
    /// Another dialog up: waiting is said at once, nothing on screen changes
    /// while it is up, and the press runs once it has closed.
    /// </summary>
    [Fact]
    public async Task TheAssistantsPress_WaitsForADialogWithoutChangingTheSectionUnderIt()
    {
        var window = new FakeWindow { CoursePath = @"C:\courses\MPM2D", DialogOpen = true };
        var closes = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.WaitingForTheDialog = () => closes.Task;
        var (reported, run) = await RunTheAssistantsPress(window);
        Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(reported);
        Assert.Empty(window.Asked);
        window.DialogOpen = false;
        closes.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, window.Waits);   // its closing, not a look every so often
        Assert.Equal(new[] { "bring up", "press" }, window.Asked);
    }

    /// <summary>A dialog left up longer than the ceiling: nothing is ever pressed.</summary>
    [Fact]
    public async Task TheAssistantsPress_GivesUpAtTheCeiling()
    {
        var window = new FakeWindow { CoursePath = @"C:\courses\MPM2D", DialogOpen = true };
        var (reported, run) = await RunTheAssistantsPress(window, longestWait: TimeSpan.FromMilliseconds(50));
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(reported);
        Assert.Empty(window.Asked);
        Assert.Equal(TimeSpan.FromMinutes(10), AssistantsObsidianPress.LongestWait);
    }

    [Fact]
    public async Task TheAssistantsPress_IsNotRunWhenTheWindowClosesDuringTheWait()
    {
        var window = new FakeWindow { CoursePath = @"C:\courses\MPM2D", DialogOpen = true };
        window.WaitingForTheDialog = () => { window.Closed = true; return Task.CompletedTask; };
        var (_, run) = await RunTheAssistantsPress(window);
        await run;
        Assert.Empty(window.Asked);
    }

    [Fact]
    public async Task TheAssistantsPress_ThatFailsIsDidNotOpen()
    {
        var window = new FakeWindow { CoursePath = @"C:\courses\MPM2D", Pressing = () => throw new IOException("no") };
        var (reported, run) = await RunTheAssistantsPress(window);
        await Assert.ThrowsAsync<IOException>(() => run);
        Assert.IsType<OpenInObsidianPress.DidNotOpen>(reported);
    }

    /// <summary>
    /// The question guard comes BEFORE the wait for a dialog (step 2): while
    /// an earlier press's add-ons offer is up (a dialog, and Asking), the
    /// assistant's press says it is waiting and returns at once - it never
    /// enters the wait and is never run - so
    /// Obsidian opens once and one trail line is written, by the first press.
    /// </summary>
    [Fact]
    public async Task TheAssistantsPress_DuringAnotherPresssQuestionNeverPressesAgain()
    {
        var (world, course, route) = Make();
        var page = APage(course);
        var answer = new TaskCompletionSource();
        world.OfferAnsweredWhen = answer.Task;
        Task<bool>? first = null;
        try
        {
            (var firstReport, first) = route.Press(course, course.DirectoryPath, page, 1);
            Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(await firstReport.WaitAsync(TimeSpan.FromSeconds(10)));

            var window = new FakeWindow
            {
                CoursePath = course.DirectoryPath,
                DialogOpen = true,
                Pressing = () => route.Press(course, course.DirectoryPath, page, 1).Reported,
            };
            window.WaitingForTheDialog = () =>
            {
                window.DialogOpen = false;
                answer.TrySetResult();
                return Task.CompletedTask;
            };
            var (reported, run) = await RunTheAssistantsPress(window);
            await run;
            Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(reported);
            Assert.Equal(0, window.Waits);
            Assert.Empty(window.Asked);
        }
        finally
        {
            answer.TrySetResult();
            if (first is not null) await first;
        }
        Assert.Single(world.Asked, asked => asked.StartsWith("open", StringComparison.Ordinal));
        Assert.Equal(1, PressLines);
    }

    /// <summary>
    /// The re-check after the wait: a dialog is up and no question is being
    /// asked when the press arrives, but while it waits another press's
    /// question begins (Asking) and the first dialog closes. The press says
    /// it is waiting and is never run - the guard is read again after the
    /// wait, not only before it.
    /// </summary>
    [Fact]
    public async Task TheAssistantsPress_ChecksTheQuestionAgainAfterTheWait()
    {
        const string coursePath = @"C:\courses\MPM2D";
        var window = new FakeWindow { CoursePath = coursePath, DialogOpen = true };
        Assert.Empty(ObsidianFigureAddOnsThisRun.Asking);
        try
        {
            window.WaitingForTheDialog = () =>
            {
                ObsidianFigureAddOnsThisRun.Asking.Add(coursePath);
                window.DialogOpen = false;
                return Task.CompletedTask;
            };
            var (reported, run) = await RunTheAssistantsPress(window);
            await run;
            Assert.IsType<OpenInObsidianPress.WaitingForAnAnswer>(reported);
            Assert.Empty(window.Asked);
        }
        finally { ObsidianFigureAddOnsThisRun.Asking.Remove(coursePath); }
    }

    /// <summary>
    /// The runner's reply to a press that failed says nothing false: not "no
    /// window", not "opened" - the contract's openInObsidianDidNotOpen (#720,
    /// the mac's #698), both for a press that reported DidNotOpen and for one
    /// that THREW, which the runner's own catch turns into DidNotOpen. Until
    /// #720 this was openInObsidianIsInTheSectionWindow, which is written for
    /// an assistant in another app.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedPressIsAnsweredWithoutAFalseSentence(bool throws)
    {
        var runner = new Plantoir.Core.Assist.AssistToolRunner(new NoServer(), "MPM2D", 1, Plantoir.Core.Assist.AssistSurface.LocalWindow)
        {
            CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            OpenInObsidianInApp = throws
                ? () => throw new IOException("no")
                : () => Task.FromResult<OpenInObsidianPress>(new OpenInObsidianPress.DidNotOpen()),
        };
        var call = new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = "call-1",
            ["function"] = new System.Text.Json.Nodes.JsonObject
            {
                ["name"] = "open_in_obsidian",
                ["arguments"] = new System.Text.Json.Nodes.JsonObject { ["course"] = "MPM2D", ["section"] = 1 }.ToJsonString(),
            },
        };
        var (answer, handed) = await runner.Run(call, default);
        Assert.True(handed);
        Assert.Equal(Plantoir.Core.Assist.AssistWording.OpenInObsidianDidNotOpen("MPM2D", "1"), answer.Summary);
    }

    /// <summary>A server that is never to be called: the app answers open_in_obsidian.</summary>
    private sealed class NoServer : Plantoir.Core.Assist.IToolServer
    {
        public Task<Plantoir.Core.Assist.AssistToolAnswer> CallTool(string name, System.Text.Json.Nodes.JsonObject arguments,
            Action<string>? progress = null, CancellationToken cancellation = default) =>
            throw new InvalidOperationException("open_in_obsidian reached the server: " + name);
    }

    // ---- #1003 (the mac's #995): never closes Obsidian without asking ----

    /// <summary>A world where Obsidian runs and has never seen the course, and the add-ons are no, so the closing question is the only one.</summary>
    private (FakeWorld World, Course Course, ObsidianOpenRoute Route) MakeUnseen()
    {
        var made = Make(figures: false);
        made.World.Stored = ObsidianFigureAddOnsAnswer.No;
        made.World.Running = true;
        made.World.Registry = ObsidianFigureAddOnsTests.Registry((Path.Combine(_root, "courses", "ICS3U"), true));
        return made;
    }

    /// <summary>The route D21 found: nothing is closed or opened until the teacher answers; Cancel leaves both alone.</summary>
    [Fact]
    public async Task ARunningObsidianIsNeverClosedForACourseItHasNeverSeen()
    {
        var (world, course, route) = MakeUnseen();
        world.ClosingAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
        Assert.Equal(course.Code, world.ClosingAskedAbout.Single().Course.Code);
        Assert.Contains(ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.Cancelled, "MPM2D"), TrailText);
    }

    /// <summary>Close Obsidian and Open closes once, adds the course, and opens what was asked for - here the section.</summary>
    [Fact]
    public async Task CloseObsidianAndOpenClosesAddsAndOpens()
    {
        var (world, course, route) = MakeUnseen();
        await route.OpenAsync(course, Path.Combine(course.DirectoryPath, "section1"));
        Assert.Equal(new[] { "ask closing", "ask to quit", "register MPM2D", "reopen ICS3U", "open section1" }, world.Asked);
        Assert.Contains(ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.Opened, "MPM2D"), TrailText);
    }

    /// <summary>The scanned route asks too: with the add-ons not asked about and nothing to add, the question still comes before the open.</summary>
    [Fact]
    public async Task TheScannedRouteAsksToo()
    {
        var (world, course, route) = MakeUnseen();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.ClosingAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "scan", "ask closing" }, world.Asked);
    }

    /// <summary>Nothing is asked where nothing closes: Obsidian not running, or the course already in its list, or held by a larger vault.</summary>
    [Fact]
    public async Task NothingIsAskedWhenNothingCloses()
    {
        var (world, course, route) = MakeUnseen();
        world.Running = false;
        await route.OpenAsync(course, course.DirectoryPath);
        world.Running = true;
        world.Registry = ObsidianFigureAddOnsTests.Registry((course.DirectoryPath, true));
        await route.OpenAsync(course, course.DirectoryPath);
        world.Registry = ObsidianFigureAddOnsTests.Registry((Path.Combine(_root, "courses"), false));
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "open MPM2D", "open MPM2D", "open MPM2D" }, world.Asked);
        Assert.DoesNotContain("asked to close Obsidian", TrailText);
    }

    /// <summary>A list that is there and cannot be read holds nothing, so a running Obsidian is asked about: the safe direction.</summary>
    [Fact]
    public async Task AnUnreadableListAsks()
    {
        var (world, course, route) = MakeUnseen();
        world.Registry = "";
        world.ClosingAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
    }

    /// <summary>The assistant's press (and any section press) reports that it waits for the answer, and opens nothing.</summary>
    [Fact]
    public async Task APressWaitingOnTheClosingQuestionSaysSo()
    {
        var (world, course, route) = MakeUnseen();
        world.ClosingAnswer = false;
        var fell = new PreviewedPageSource.FellBack(PreviewedPageSource.Fallback.NoPageShowing);
        var (reported, finished) = route.Press(course, Path.Combine(course.DirectoryPath, "section1"), fell, 1);
        await finished;
        Assert.Equal(new OpenInObsidianPress.WaitingForAnAnswer(), await reported);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
    }

    /// <summary>While the closing question is up the course is asking, so a second press is told it waits and opens nothing.</summary>
    [Fact]
    public async Task WhileTheClosingQuestionIsUpTheCourseIsAsking()
    {
        var (world, course, route) = MakeUnseen();
        bool askingWhileUp = false;
        world.WhileClosingIsUp = () => askingWhileUp = ObsidianFigureAddOnsThisRun.Asking.Contains(course.DirectoryPath);
        world.ClosingAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.True(askingWhileUp);
        Assert.DoesNotContain(course.DirectoryPath, ObsidianFigureAddOnsThisRun.Asking);
    }

    /// <summary>Obsidian started between the route's check and the open: nothing is handed over, and the question is asked instead of the press doing nothing.</summary>
    [Fact]
    public async Task ObsidianStartingAfterTheCheckStillAsks()
    {
        var (world, course, route) = MakeUnseen();
        world.Running = false;
        world.OpenHandsOver = false;
        world.ClosingAnswer = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
    }

    /// <summary>At the answer the situation is read again: Obsidian quit meanwhile, or came to know the course, so it just opens and nothing is closed.</summary>
    [Fact]
    public async Task TheAnswerLooksAgainBeforeClosing()
    {
        var (world, course, route) = MakeUnseen();
        world.WhileClosingIsUp = () => world.Running = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing", "open MPM2D" }, world.Asked);
        Assert.Contains(ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.NotNeeded, "MPM2D"), TrailText);

        var (world2, course2, route2) = MakeUnseen();
        world2.WhileClosingIsUp = () => world2.Registry = ObsidianFigureAddOnsTests.Registry((course2.DirectoryPath, true));
        await route2.OpenAsync(course2, course2.DirectoryPath);
        Assert.Equal(new[] { "ask closing", "open MPM2D" }, world2.Asked);
    }

    // ---- #1008: what follows Close Obsidian and Open ----

    /// <summary>Every case of <c>obsidianNeverClosedUnasked.afterClosing</c>, through the route.</summary>
    [Fact]
    public async Task EveryAfterClosingCase()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["obsidianNeverClosedUnasked"]!["afterClosing"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 14, $"only {cases.Count} afterClosing cases");
        var outcomes = Enum.GetValues<ObsidianClosingTrail.Outcome>();
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            File.WriteAllText(_trail, "");
            var (world, course, route) = MakeUnseen();
            string closes = c["closes"]!.ToString();
            bool cancels = c["cancelsTheWait"]!.GetValue<bool>();
            world.StaysRunningAfterQuit = closes is "afterTheSheet" or "never";
            world.TheSheetIsDue = world.StaysRunningAfterQuit;
            if (closes == "notRunning") world.Running = false;
            if (cancels) world.CancelIsPressed = Task.CompletedTask;
            world.ClosesAfterCancel = c["closesAfterCancelSeconds"]?.GetValue<double>();
            world.FailedWrites = c["failedWrites"]!.GetValue<int>();
            if (c["answer"]?.ToString() is { } answer) world.CouldNotOpenAnswers.Enqueue(answer == "tryAgain");
            // A second alert is left up in the contract's case; Cancel on it
            // would open again what was open, so it is held up here.
            var expect = c["expect"]!;
            var shows = expect["shows"]!.AsArray().Select(s => s!.ToString()).ToList();
            bool leftUp = shows.Count(s => s == "couldNotOpen") > (c["answer"] is null ? 0 : 1);

            Task pressed = route.OpenAsync(course, course.DirectoryPath);
            if (closes == "never" && !cancels)
            {
                await world.SheetShown;
                Assert.False(pressed.IsCompleted, $"{name}: the press ended while Obsidian was open");
            }
            else
            {
                if (closes == "afterTheSheet" && !cancels)
                {
                    await world.SheetShown;
                    world.ObsidianCloses();
                }
                await pressed;
                if (world.ClosesAfterCancel is not null)
                {
                    await route.WorkAfterCancel;
                    world.ObsidianCloses();   // the teacher's own, minutes later
                }
                Assert.Equal(0, world.SheetsUp);
            }

            Assert.True(shows.SequenceEqual(world.Shows), $"{name}: showed {string.Join(", ", world.Shows)}");
            Assert.True(expect["opensTheCourse"]!.GetValue<bool>() == world.Asked.Contains("open MPM2D"), $"{name}: {string.Join(", ", world.Asked)}");
            int reopened = world.Asked.Count(a => a == "reopen ICS3U");
            if (!leftUp) Assert.True((expect["opensAgain"]!.GetValue<bool>() ? 1 : 0) == reopened, $"{name}: opened again {reopened} times");
            var lines = File.ReadAllText(_trail).Split('\n')
                .Select(line => outcomes.Where(o => line.Contains(ObsidianClosingTrail.Line(o, "MPM2D"))).Select(o => ObsidianFigureAddOnsTests.ContractCase(o.ToString())).SingleOrDefault())
                .Where(key => key is not null).ToList();
            var expected = expect["trail"]!.AsArray().Select(t => t!.ToString()).ToList();
            Assert.True(expected.SequenceEqual(lines!), $"{name}: the trail says {string.Join(", ", lines)}");
            if (cancels) Assert.Equal(new[] { 60.0 }, world.LimitsAsked);
        }
    }

    /// <summary>A course that could not be added is never handed over as a link, and the assistant is told nothing opened.</summary>
    [Fact]
    public async Task ACourseThatCannotBeAddedIsHandedNothingAndThePressSaysSo()
    {
        var (world, course, route) = MakeUnseen();
        world.Running = false;
        world.FailedWrites = 5;
        var (reported, finished) = route.Press(course, course.DirectoryPath, null, null);
        await finished;
        Assert.Equal(new OpenInObsidianPress.DidNotOpen(), await reported);
        Assert.Equal(new[] { "could not open" }, world.Asked);
        Assert.Equal(0, world.FailedWrites);   // the open and four more

        world.FailedWrites = 4;
        var (again, finishedAgain) = route.Press(course, course.DirectoryPath, null, null);
        await finishedAgain;
        Assert.Equal(new OpenInObsidianPress.Opened(null), await again);
    }

    /// <summary>Obsidian opened during the tries, or by Try Again, holds its list in memory: it is asked about, never written under.</summary>
    [Fact]
    public async Task AnObsidianOpenedDuringTheTriesIsAskedAbout()
    {
        var (world, course, route) = MakeUnseen();
        world.Running = false;
        world.FailedWrites = 5;
        world.ClosingAnswer = false;
        world.BetweenTries = () => world.Running = true;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
    }

    /// <summary>Added, and yet Obsidian does not know the course: no second close, and the teacher is told.</summary>
    [Fact]
    public async Task AHandOverThatFailsAfterTheCloseIsNotedAndShown()
    {
        var (world, course, route) = MakeUnseen();
        world.WhileClosingIsUp = () => world.OpenHandsOver = false;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.Equal(new[] { "ask closing", "ask to quit", "register MPM2D", "reopen ICS3U", "could not open" }, world.Asked);
        Assert.Contains(ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.NotAdded, "MPM2D"), TrailText);
    }

    /// <summary>
    /// The review's LOW 1: a later press takes the earlier one's place, so
    /// the earlier one's dialog goes and never comes back; Cancel then holds,
    /// and one close opens again once.
    /// </summary>
    [Fact]
    public async Task ALaterPressTakesTheEarlierOnesPlaceAndCancelHolds()
    {
        var (world, course, route) = MakeUnseen();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;   // the scanned route, which holds the course while it runs
        world.StaysRunningAfterQuit = true;
        Task first = route.OpenAsync(course, Path.Combine(course.DirectoryPath, "section1"));
        await world.FiveSecondsBegun;
        Assert.Empty(world.Shows);   // its five seconds are not over

        world.TheSheetIsDue = true;
        var cancel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.CancelIsPressed = cancel.Task;
        Task second = route.OpenAsync(course, Path.Combine(course.DirectoryPath, "section2"));
        await world.SheetShown;
        await first;
        cancel.SetResult();
        await second;
        Assert.Equal(new[] { "waiting" }, world.Shows);
        Assert.Equal(0, world.SheetsUp);

        world.ObsidianCloses();
        await route.WorkAfterCancel;
        Assert.Equal(new[] { "waiting" }, world.Shows);
        Assert.Equal(1, world.Asked.Count(a => a == "reopen ICS3U"));
        Assert.DoesNotContain(world.Asked, a => a.StartsWith("open ", StringComparison.Ordinal));
    }

    /// <summary>The route begins to wait for the window's one place; a press that ends, or never does, fails rather than hangs.</summary>
    private static async Task Reaches(SemaphoreSlim waiting, Task pressed)
    {
        Task reached = waiting.WaitAsync();
        await Task.WhenAny(reached, pressed, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(reached.IsCompleted, "the route never waited for the other dialog to close");
    }

    /// <summary>Another dialog is up at the five seconds: the waiting dialog comes after it, and after one that gets there first, and its Cancel works.</summary>
    [Fact]
    public async Task ADialogInTheWayIsWaitedOutAndTheWaitCanStillBeCancelled()
    {
        var (world, course, route) = MakeUnseen();
        world.StaysRunningAfterQuit = true;
        world.TheSheetIsDue = true;
        world.OtherDialog = FakeWorld.ADialog();
        world.CancelIsPressed = Task.CompletedTask;
        world.ClosesAfterCancel = 300;
        Task pressed = route.OpenAsync(course, course.DirectoryPath);
        await Reaches(world.WaitingForThePlace, pressed);
        Assert.Empty(world.Shows);
        Assert.False(pressed.IsCompleted);

        // The place goes to another dialog first, which is still up when the
        // waiting dialog is turned away, and closes after that.
        var another = FakeWorld.ADialog();
        world.AsThePlaceComesFree = () => world.OtherDialog = another;
        world.TheOtherDialogCloses();
        await Reaches(world.WaitingForThePlace, pressed);
        Assert.Empty(world.Shows);
        world.TheOtherDialogCloses();

        await pressed;
        Assert.Equal(new[] { "waiting" }, world.Shows);
        await route.WorkAfterCancel;
        world.ObsidianCloses();   // hours later, by the teacher
        Assert.DoesNotContain("reopen ICS3U", world.Asked);
        Assert.DoesNotContain("open MPM2D", world.Asked);
    }

    /// <summary>Obsidian closes while another dialog is up: the course opens, and no waiting dialog comes after it.</summary>
    [Fact]
    public async Task ObsidianClosingBehindAnotherDialogShowsNothing()
    {
        var (world, course, route) = MakeUnseen();
        world.StaysRunningAfterQuit = true;
        world.TheSheetIsDue = true;
        world.OtherDialog = FakeWorld.ADialog();
        Task pressed = route.OpenAsync(course, course.DirectoryPath);
        await Reaches(world.WaitingForThePlace, pressed);
        world.ObsidianCloses();
        await pressed;
        world.TheOtherDialogCloses();
        Assert.Empty(world.Shows);
        Assert.Contains("open MPM2D", world.Asked);
    }

    /// <summary>With no window to show it in nobody could cancel, so the wait ends as Cancel does: ruling 157's minute bounds it.</summary>
    [Fact]
    public async Task AWaitThatCannotBeShownEndsAsCancelDoes()
    {
        var (world, course, route) = MakeUnseen();
        world.StaysRunningAfterQuit = true;
        world.TheSheetIsDue = true;
        world.NoWindow = true;
        world.ClosesAfterCancel = 300;
        Task pressed = route.OpenAsync(course, course.DirectoryPath);
        await Task.WhenAny(pressed, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(pressed.IsCompleted, "the wait has no dialog, no Cancel and no end");
        await route.WorkAfterCancel;
        world.ObsidianCloses();
        Assert.Equal(new[] { 60.0 }, world.LimitsAsked);
        Assert.Contains(ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.DidNotClose, "MPM2D"), TrailText);
        Assert.Equal(new[] { "ask closing", "ask to quit" }, world.Asked);
    }

    /// <summary>
    /// The window closes with a dialog up that never answers (its own waiting
    /// dialog, or another in its way): the wait ends as Cancel does.
    /// </summary>
    [Theory]
    [InlineData(false, 300)]
    [InlineData(true, 300)]
    [InlineData(false, 30)]
    public async Task AWindowThatClosesEndsItsWaitAsCancelDoes(bool anotherDialogIsUp, double closesAfter)
    {
        var (world, course, route) = MakeUnseen();
        world.StaysRunningAfterQuit = true;
        world.TheSheetIsDue = true;
        world.ClosesAfterCancel = closesAfter;
        if (anotherDialogIsUp) world.OtherDialog = FakeWorld.ADialog();
        Task pressed = route.OpenAsync(course, course.DirectoryPath);
        if (anotherDialogIsUp) await Reaches(world.WaitingForThePlace, pressed);
        else await world.SheetShown;
        Assert.False(pressed.IsCompleted);

        route.CancelTheWaitAsTheWindowCloses();
        await Task.WhenAny(pressed, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(pressed.IsCompleted, "the wait outlives its window");
        await route.WorkAfterCancel;
        if (closesAfter > 60) world.ObsidianCloses();   // hours later, by the teacher
        // Closed again, or with nothing waiting: nothing more is said or done.
        route.CancelTheWaitAsTheWindowCloses();

        Assert.Equal(new[] { 60.0 }, world.LimitsAsked);
        Assert.Equal(closesAfter < 60 ? 1 : 0, world.Asked.Count(asked => asked == "reopen ICS3U"));
        Assert.DoesNotContain("open MPM2D", world.Asked);
        string line = ObsidianClosingTrail.Line(ObsidianClosingTrail.Outcome.DidNotClose, "MPM2D");
        Assert.Equal(2, TrailText.Split(line).Length);
    }

    /// <summary>The window's Closed handler is what calls it (source text: a window cannot be made here).</summary>
    [Fact]
    public void TheWindowsClosedHandlerEndsTheWait()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string window = File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs"));
        int handler = window.IndexOf("Closed += (_, _) =>", StringComparison.Ordinal);
        int call = window.IndexOf("try { Sidebar.CancelTheObsidianWaitAsTheWindowCloses(); }", StringComparison.Ordinal);
        int end = window.IndexOf("\n        };", handler, StringComparison.Ordinal);
        Assert.True(handler > 0 && call > handler && call < end, $"handler {handler}, call {call}, end {end}");
        Assert.Contains("_obsidianRoute?.CancelTheWaitAsTheWindowCloses();", File.ReadAllText(Path.Combine(app, "Views", "SidebarPane.Menus.cs")));
    }

    /// <summary>After Cancel the course can be pressed again at once, and another close agreed to opens again what is open for itself.</summary>
    [Fact]
    public async Task ACancelledWaitHoldsNothingAndIsForgottenByTheNextClose()
    {
        var (world, course, route) = MakeUnseen();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.StaysRunningAfterQuit = true;
        world.TheSheetIsDue = true;
        world.CancelIsPressed = Task.CompletedTask;
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.DoesNotContain(course.DirectoryPath, ObsidianFigureAddOnsThisRun.BeingOpened);
        Assert.False(route.WorkAfterCancel.IsCompleted);

        ObsidianWait.ForgetTheCancelledOne();   // the add-ons', the rename's or Remove Course's own close
        world.ObsidianCloses();
        await route.WorkAfterCancel;
        Assert.DoesNotContain("reopen ICS3U", world.Asked);
    }

    /// <summary>
    /// How I Teach's page and a course kept for reference open through the
    /// same question (<see cref="ObsidianOpenRoute.OpenWithoutTheScanAsync"/>),
    /// without the add-ons scan, and report as a press does.
    /// </summary>
    [Fact]
    public async Task OpeningWithoutTheScanAsksTheSameQuestion()
    {
        var (world, course, route) = MakeUnseen();
        world.Stored = ObsidianFigureAddOnsAnswer.Yes;
        world.ClosingAnswer = false;
        string page = Path.Combine(course.DirectoryPath, "How I Teach.md");
        var report = new TaskCompletionSource<OpenInObsidianPress>();
        await route.OpenWithoutTheScanAsync(course, course.DirectoryPath, page, null, report);
        Assert.Equal(new[] { "ask closing" }, world.Asked);
        Assert.Equal(page, world.ClosingAskedAbout.Single().Page);
        Assert.Equal(new OpenInObsidianPress.WaitingForAnAnswer(), await report.Task);

        world.ClosingAnswer = true;
        await route.OpenWithoutTheScanAsync(course, course.DirectoryPath, page);
        Assert.Equal(new[] { "ask closing", "ask closing", "ask to quit", "register MPM2D", "reopen ICS3U", "open page How I Teach.md" }, world.Asked);
    }

    /// <summary>The add-ons offer's Add Them, shown while the course is open, closes Obsidian without a second question; the closing question never follows the reopen.</summary>
    [Fact]
    public async Task TheAddOnsReopenNeverAsksTheClosingQuestionAfterIt()
    {
        var (world, course, route) = Make();
        world.Running = true;
        world.Registry = OpenRegistry(course);
        await route.OpenAsync(course, course.DirectoryPath);
        Assert.DoesNotContain("ask closing", world.Asked);
    }

    /// <summary>Every Open in Obsidian route in the app goes through the one function, which goes through this route.</summary>
    [Fact]
    public void EveryRouteIsStillTheOneFunction()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string menus = File.ReadAllText(Path.Combine(views, "SidebarPane.Menus.cs"));
        Assert.Contains("ObsidianOpenRoute", menus);
        var direct = Directory.EnumerateFiles(views, "*.cs")
            .Where(f => File.ReadAllText(f).Contains("FolderActions.OpenInObsidian(")).Select(Path.GetFileName).OrderBy(f => f).ToList();
        // The world itself, and nothing else: since #1003 the reference route
        // (step 1) and How I Teach's page go through the route too, so the
        // closing question cannot be skipped.
        Assert.Equal(new[] { "ObsidianWorld.cs" }, direct);
        string section = File.ReadAllText(Path.Combine(views, "SectionDetailView.xaml.cs"));
        Assert.Contains("AfterAPreviewAsync(", section);
    }
}

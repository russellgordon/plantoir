using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D2a (the mac's <c>UndoDeployStepTests</c>, D3a rows): every deploy
/// the app runs, from the Deploy button or the assistant window, is ONE
/// <c>deploySection</c> step on the list of the section's own working folder
/// (<c>shared-rules.json</c> → <c>undo.deployStep</c>). A fake launcher
/// prints the <c>PLANTOIR_DEPLOY_REPLACED:</c> lines; no test reaches a host.
/// </summary>
// Process-wide: the activity trail's path (SharedActivityState, CLAUDE.md "Tests").
[Collection(SharedActivityState.Name)]
public sealed class UndoDeployStepRecordTests : IDisposable
{
    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-d2a-");
    private readonly string _trail;
    private readonly List<string> _errors = new();

    private const string NetlifyLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"d-old\",\"beforeCreated\":\"2026-12-01T10:00:00Z\",\"after\":\"d-new\"}";

    private const string CloudflareLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\","
        + "\"project\":\"ics3u-s1\",\"before\":null,\"after\":\"c-new\"}";

    public UndoDeployStepRecordTests()
    {
        _trail = Path.Combine(_folder, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(CourseDirectory);
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        Directory.CreateDirectory(Path.Combine(CourseDirectory, ".netlify_sites"));
        File.WriteAllText(Path.Combine(CourseDirectory, ".netlify_sites", "section1.json"), """{"name": "ics3u-s1"}""");
        Directory.CreateDirectory(Path.Combine(CourseDirectory, "section1", "All Classes"));
        File.WriteAllText(Path.Combine(CourseDirectory, "section1", "All Classes", "Day 1.md"), "---\npublish: true\n---\nBody.\n");
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string CourseDirectory => Path.Combine(_folder, "courses", "ICS3U");

    private string ListFolder => Path.Combine(_folder, "list");

    private UndoForThisProcess List() => new(ListFolder, null);

    private string FragmentFolder => Path.Combine(CourseDirectory, ".publish_state", "section1.published-pages");

    /// <summary>The contract's website target, its placeholders filled.</summary>
    private static string ContractTarget(string course, int section, string destination)
    {
        using var rules = JsonDocument.Parse(File.ReadAllText(ContractLoader.GetContractPath("shared-rules.json")));
        string websiteOp = rules.RootElement.GetProperty("undo").GetProperty("deployStep").GetProperty("websiteOp").GetString()!;
        const string pattern = "website:<course>/section<N>/<destination>";
        Assert.Contains(pattern, websiteOp, StringComparison.Ordinal);
        return pattern.Replace("<course>", course).Replace("<N>", section.ToString()).Replace("<destination>", destination);
    }

    private static List<UndoFoldedStep> Steps(UndoForThisProcess list)
    {
        var steps = new List<UndoFoldedStep>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values) steps.Add(step);
        return steps;
    }

    private UndoActionStep NewStep(UndoForThisProcess list) =>
        new(new UndoStepMaker("sheet", UndoDeployOffer.DeployActionKey), _folder, "ICS3U", 1, undo: list);

    private UndoDeployStepAnswer Record(UndoActionStep step, IReadOnlyList<UndoDeployLeg> legs, IReadOnlySet<string>? before = null,
                                        string? fingerprint = "fp-1") =>
        UndoDeployRecord.RecordTheDeploysStep(step, "ICS3U", CourseDirectory, 1, legs, before ?? new HashSet<string>(),
                                              fingerprint, _errors.Add);

    private static UndoDeployLeg Netlify(bool succeeded, string? line = NetlifyLine) => new("netlify", "Netlify", succeeded, line);

    private static UndoDeployLeg Cloudflare(bool succeeded, string? line = CloudflareLine) =>
        new("cloudflare_pages", "Cloudflare Pages", succeeded, line);

    private static List<UndoOp> ExternalOps(UndoFoldedStep step)
    {
        var ops = new List<UndoOp>();
        foreach (UndoOp op in step.Step.Ops)
        {
            if (op.Kind == UndoOp.External) ops.Add(op);
        }
        return ops;
    }

    private static List<string> WrittenPaths(UndoFoldedStep step)
    {
        var paths = new List<string>();
        foreach (UndoOp op in step.Step.Ops)
        {
            if (op.Kind == UndoOp.WriteFile) paths.Add(op.Path!);
        }
        return paths;
    }

    // ---- The one function ------------------------------------------------------

    /// <summary>(1) One destination that succeeded: one deploySection step, one website op, its target as the contract writes it.</summary>
    [Fact]
    public void OneDestinationIsOneStepWithOneWebsiteOp()
    {
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [Netlify(true)]));
        UndoFoldedStep step = Assert.Single(Steps(list));
        Assert.Equal(UndoStepState.Done, step.State);
        Assert.Equal("deploySection", step.Step.ActionKey);
        Assert.Equal(1, step.Step.Section);
        UndoOp op = Assert.Single(ExternalOps(step));
        Assert.Equal(ContractTarget("ICS3U", 1, "netlify"), op.Target);
        Assert.Empty(_errors);
    }

    /// <summary>(2) Two destinations, one failed: one website op, the failed leg's none, and no stamp.</summary>
    [Fact]
    public void AFailedLegRecordsNothing()
    {
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [Netlify(false), Cloudflare(true)]));
        UndoFoldedStep step = Assert.Single(Steps(list));
        UndoOp op = Assert.Single(ExternalOps(step));
        Assert.Equal(ContractTarget("ICS3U", 1, "cloudflare_pages"), op.Target);
        Assert.DoesNotContain("courses/ICS3U/.publish_state/section1.json", WrittenPaths(step));
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>(3) No leg succeeded: no step at all.</summary>
    [Fact]
    public void NoLegSucceededMakesNoStep()
    {
        // A fragment written all the same: still no step.
        Directory.CreateDirectory(FragmentFolder);
        File.WriteAllText(Path.Combine(FragmentFolder, "new.json"), "{}");
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.NoStep, Record(NewStep(list), [Netlify(false), Cloudflare(false)]));
        Assert.Empty(Steps(list));
    }

    /// <summary>(4) The fragment the run made and the stamp are in the step; a fragment there before is not.</summary>
    [Fact]
    public void TheMadeFragmentAndTheStampAreInTheStep()
    {
        Directory.CreateDirectory(FragmentFolder);
        File.WriteAllText(Path.Combine(FragmentFolder, "old.json"), "{}");
        IReadOnlySet<string> before = UndoDeployRecord.FragmentNames(CourseDirectory, 1);
        File.WriteAllText(Path.Combine(FragmentFolder, "new.json"), "{\"pages\":[]}");
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [Netlify(true)], before));
        UndoFoldedStep step = Assert.Single(Steps(list));
        List<string> written = WrittenPaths(step);
        Assert.Contains("courses/ICS3U/.publish_state/section1.published-pages/new.json", written);
        Assert.DoesNotContain("courses/ICS3U/.publish_state/section1.published-pages/old.json", written);
        Assert.Contains("courses/ICS3U/.publish_state/section1.json", written);
        Assert.Equal("fp-1", SectionPublishState.ReadStamp(CourseDirectory, 1)!.Fingerprint);
    }

    /// <summary>(8) A leg that succeeded with no line records nothing for that leg and writes one error line; the step is still made.</summary>
    [Fact]
    public void ALegWithNoLineRecordsNothingAndSaysSo()
    {
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [Netlify(true, line: null), Cloudflare(true)]));
        UndoFoldedStep step = Assert.Single(Steps(list));
        Assert.Equal(ContractTarget("ICS3U", 1, "cloudflare_pages"), Assert.Single(ExternalOps(step)).Target);
        string error = Assert.Single(_errors);
        Assert.Contains("reading what the deploy replaced", error, StringComparison.Ordinal);
        Assert.Contains("Edit ▸ Undo does not take back the deploy to Netlify.", error, StringComparison.Ordinal);
    }

    /// <summary>(9) The door refusing the step: nothing on the list, one error line, and the caller told nothing changed.</summary>
    [Fact]
    public void TheDoorRefusingSaysSoAndChangesNothing()
    {
        UndoForThisProcess list = List();
        // A course in no working folder: the door refuses before anything changes.
        var step = new UndoActionStep(new UndoStepMaker("sheet", UndoDeployOffer.DeployActionKey), null, "ICS3U", 1, undo: list);
        Assert.Equal(UndoDeployStepAnswer.RefusedNothingChanged, Record(step, [Netlify(true)]));
        Assert.Empty(Steps(list));
        string error = Assert.Single(_errors);
        Assert.Contains("recording the deploy as a change Undo can take back", error, StringComparison.Ordinal);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    // ---- The assistants' loop ------------------------------------------------------

    /// <summary>A launcher that prints the deploy's line, and may make another change while it "uploads".</summary>
    private sealed class PrintingLauncher : ILauncherRunner
    {
        internal Action? WhileDeploying { get; set; }

        internal string? Line { get; set; } = NetlifyLine;

        Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                                IProgress<string>? progress, CancellationToken cancellation)
        {
            if (launcher != "deploy") return Task.FromResult(new LaunchOutcome(true, "built"));
            WhileDeploying?.Invoke();
            IReadOnlyList<string> lines = Line is null ? [] : [Line];
            return Task.FromResult(new LaunchOutcome(true, "deployed", DeployReplacedLines: lines));
        }
    }

    private AssistWorkspace Workspace(PrintingLauncher launcher, UndoForThisProcess list, AssistSurface surface) =>
        new(_folder, launcher, undo: new UndoHistory()) { Surface = surface, UndoList = list };

    /// <summary>(6) The assistant window's deploy is the same one step.</summary>
    [Fact]
    public async Task TheAssistantWindowsDeployIsTheSameStep()
    {
        UndoForThisProcess list = List();
        await Workspace(new PrintingLauncher(), list, AssistSurface.LocalWindow).Deploy("ICS3U", 1);
        UndoFoldedStep step = Assert.Single(Steps(list));
        Assert.Equal("deploySection", step.Step.ActionKey);
        Assert.Equal(ContractTarget("ICS3U", 1, "netlify"), Assert.Single(ExternalOps(step)).Target);
        Assert.Contains("courses/ICS3U/.publish_state/section1.json", WrittenPaths(step));
        // The trail says the stamp was written, in the Deploy button's words (the mac's noteWhatWentOut).
        Assert.Contains("recorded ICS3U-S1's pages as deployed to Netlify", TrailText(), StringComparison.Ordinal);
    }

    /// <summary>The stamp's two trail lines, one function for both loops: recorded, or deployed and not noted down.</summary>
    [Fact]
    public void TheStampsTrailLineIsTheButtonsWords()
    {
        MultiDestinationDeployRunner.NoteWhatWentOut("ICS3U", 1, ["Netlify", "Cloudflare Pages"], recorded: true);
        MultiDestinationDeployRunner.NoteWhatWentOut("ICS3U", 1, ["Netlify"], recorded: false);
        string trail = TrailText();
        Assert.Contains("recorded ICS3U-S1's pages as deployed to Netlify and Cloudflare Pages", trail, StringComparison.Ordinal);
        Assert.Contains("deployed ICS3U-S1 to Netlify, but could not note it down — the window will still say Edited", trail,
                        StringComparison.Ordinal);
    }

    private string TrailText() => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    /// <summary>(7) An outside assistant's deploy makes no step and writes no stamp, as before (Round 27).</summary>
    [Fact]
    public async Task AnOutsideAssistantsDeployMakesNoStep()
    {
        UndoForThisProcess list = List();
        await Workspace(new PrintingLauncher(), list, AssistSurface.Outside).Deploy("ICS3U", 1);
        // This assert alone cannot fail: an outside assistant's steps go to a
        // list of their own, never to this one. The stamp's assert below is
        // the one that fails if the outside deploy is recorded.
        Assert.Empty(Steps(list));
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>(5) The list is free during the upload: a step the teacher makes then sits below the deploy's.</summary>
    [Fact]
    public async Task AStepMadeDuringTheUploadSitsBelowTheDeploy()
    {
        UndoForThisProcess list = List();
        string page = Path.Combine(CourseDirectory, "section1", "All Classes", "Day 1.md");
        var launcher = new PrintingLauncher
        {
            WhileDeploying = () =>
            {
                var edit = new UndoActionStep(new UndoStepMaker("sheet", "savePage"), _folder, "ICS3U", 1, undo: list);
                edit.Write(page, "---\npublish: true\n---\nEdited during the upload.\n");
                edit.Make();
            },
        };
        await Workspace(launcher, list, AssistSurface.LocalWindow).Deploy("ICS3U", 1);
        List<UndoFoldedStep> steps = Steps(list);
        Assert.Equal(2, steps.Count);
        Assert.Equal("savePage", steps[0].Step.ActionKey);
        Assert.Equal("deploySection", steps[1].Step.ActionKey);
        Assert.True(steps[0].Step.Seq < steps[1].Step.Seq);
    }

    /// <summary>
    /// (14) The app ends during the upload (review LOW 1 (a)): nothing after
    /// the upload runs, so no begin is on the list, the stamp is unchanged and
    /// the fragment deploy.py wrote stays. The list makes no claim about the
    /// deploy, as for one typed in a terminal.
    /// </summary>
    [Fact]
    public async Task AnAppEndedDuringTheUploadLeavesNothingOnTheList()
    {
        UndoForThisProcess list = List();
        string fragment = Path.Combine(FragmentFolder, "during.json");
        var launcher = new PrintingLauncher
        {
            WhileDeploying = () =>
            {
                Directory.CreateDirectory(FragmentFolder);
                File.WriteAllText(fragment, "{\"pages\":[]}");
                throw new InvalidOperationException("the app ended here");
            },
        };
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Workspace(launcher, list, AssistSurface.LocalWindow).Deploy("ICS3U", 1));
        Assert.Empty(list.Journal.Read().Folded.Steps);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
        Assert.True(File.Exists(fragment));
    }

    // ---- The Deploy button's runner -----------------------------------------------

    /// <summary>
    /// (10) The button's runner makes the step through the one function, only
    /// after its loop over the legs: the step is never made inside the loop.
    /// Read from the source, since its legs run real processes.
    /// </summary>
    [Fact]
    public void TheButtonsRunnerMakesTheStepAfterItsLastLeg()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Scripting",
                                                      "MultiDestinationDeployRunner.cs"));
        int loop = source.IndexOf("for (int index = 0; index < Legs.Count; index++)", StringComparison.Ordinal);
        int call = source.IndexOf("RecordTheDeploysStep(course, sectionNumber, publishedFingerprint", StringComparison.Ordinal);
        int finallyAfterLoop = source.IndexOf("finally", loop, StringComparison.Ordinal);
        Assert.True(loop > 0 && call > finallyAfterLoop && finallyAfterLoop > loop);
        Assert.Contains("Undo.UndoDeployRecord.RecordTheDeploysStep(", source, StringComparison.Ordinal);
        Assert.Contains("leg.Runner.DeployReplacedLines", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// (12) The Deploy button's run itself (review MEDIUM 3): a fake
    /// deploy.ps1 prints the line; RunAsync makes ONE deploySection step with
    /// the contract's website op and the stamp, and says so on the trail. A
    /// step the teacher makes while the upload runs sits BELOW the deploy's:
    /// the list's lock is taken only after the upload.
    /// </summary>
    [Fact]
    public async Task TheDeployButtonsRunIsOneStepBelowWhatWasMadeDuringTheUpload()
    {
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName), $"Write-Output '{NetlifyLine}'\r\nexit 0\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null);
        string page = Path.Combine(CourseDirectory, "section1", "All Classes", "Day 1.md");
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = lists };
        bool hooked = false;
        bool madeDuringTheUpload = false;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            ScriptRunner first = run.Legs[0].Runner;
            first.PropertyChanged += (_, firstChanged) =>
            {
                // The upload has started, on the window's thread: the teacher saves a page.
                if (madeDuringTheUpload || firstChanged.PropertyName != nameof(ScriptRunner.IsRunning) || !first.IsRunning) return;
                madeDuringTheUpload = true;
                var edit = new UndoActionStep(new UndoStepMaker("sheet", "savePage"), _folder, "ICS3U", 1, lists: lists);
                edit.Write(page, "---\npublish: true\n---\nEdited during the upload.\n");
                edit.Make();
            };
        };
        await RunOn(context, () => run.RunAsync(course!, 1, [new CourseConfiguration.DeployDestination("netlify", "")], "", _folder,
                                                buildReason: null));

        Assert.True(madeDuringTheUpload, "the upload never started");
        Assert.True(run.CurrentOutcome.AllSucceeded);
        List<UndoFoldedStep> steps = Steps(lists.ForWorkingFolder(_folder));
        Assert.Equal(2, steps.Count);
        Assert.Equal("savePage", steps[0].Step.ActionKey);
        UndoFoldedStep deploy = steps[1];
        Assert.Equal("deploySection", deploy.Step.ActionKey);
        Assert.True(steps[0].Step.Seq < deploy.Step.Seq);
        Assert.Equal(ContractTarget("ICS3U", 1, "netlify"), Assert.Single(ExternalOps(deploy)).Target);
        Assert.Contains("courses/ICS3U/.publish_state/section1.json", WrittenPaths(deploy));
        Assert.Contains("recorded ICS3U-S1's pages as deployed to Netlify", TrailText(), StringComparison.Ordinal);
    }

    /// <summary>(13) The runner keeps the deploy's line for its step, and out of the console.</summary>
    [Fact]
    public void TheRunnerKeepsTheLineForTheStepAndOutOfTheConsole()
    {
        var runner = new ScriptRunner();
        runner.ReceiveOutput("Uploading\r\n" + NetlifyLine + "\r\nDone\r\n");
        Assert.Equal([NetlifyLine], runner.DeployReplacedLines);
        Assert.DoesNotContain("PLANTOIR_DEPLOY_REPLACED:", runner.Transcript.DisplayText, StringComparison.Ordinal);
        Assert.Contains("Done", runner.Transcript.DisplayText, StringComparison.Ordinal);
    }

    /// <summary>Runs <see cref="MultiDestinationDeployRunner.RunAsync"/> on a one-thread context, as the window's thread runs it.</summary>
    private static async Task RunOn(SingleThreadContext context, Func<Task> run)
    {
        var finished = new TaskCompletionSource();
        context.Post(async _ =>
        {
            try { await run(); finished.SetResult(); }
            catch (Exception error) { finished.SetException(error); }
        }, null);
        await finished.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }

    /// <summary>One thread, one queue (StopQuestionsContractTests' own): the window's thread to RunAsync.</summary>
    private sealed class SingleThreadContext : SynchronizationContext, IDisposable
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

        public SingleThreadContext()
        {
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable()) callback(state);
            }) { IsBackground = true };
            thread.Start();
        }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            using var done = new ManualResetEventSlim();
            _queue.Add((_ => { try { d(state); } finally { done.Set(); } }, null));
            done.Wait();
        }

        public void Dispose() => _queue.CompleteAdding();
    }

    /// <summary>
    /// (11) Edit ▸ Undo names the step as the contract's
    /// <c>undo.menuTitleCases</c> deploySection row does, letter for letter
    /// ("Undo Deploy", Round 20 number 2).
    /// </summary>
    [Fact]
    public void TheMenuNamesTheStepAsTheContractDoes()
    {
        UndoForThisProcess list = List();
        Record(NewStep(list), [Netlify(true)]);
        string contract = File.ReadAllText(ContractLoader.GetContractPath("shared-rules.json"));
        const string row = "{\"action\": \"deploySection\", \"undo\": \"";
        int start = contract.IndexOf(row, StringComparison.Ordinal) + row.Length;
        Assert.True(start > row.Length);
        string undoTitle = contract[start..contract.IndexOf('"', start)];
        UndoMenuJudged judged = list.Door().JudgeForTheMenu(true);
        Assert.Equal(undoTitle, UndoMenuTitles.Word(true) + " " + judged.Name);
    }
}

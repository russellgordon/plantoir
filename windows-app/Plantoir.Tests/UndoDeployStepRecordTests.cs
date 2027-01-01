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

        /// <summary>The deploy is stopped before its run ends, as <c>LauncherRunner</c> then answers.</summary>
        internal bool IsStopped { get; set; }

        Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                                IProgress<string>? progress, CancellationToken cancellation)
        {
            if (launcher != "deploy") return Task.FromResult(new LaunchOutcome(true, "built"));
            WhileDeploying?.Invoke();
            IReadOnlyList<string> lines = Line is null ? [] : [Line];
            if (IsStopped)
                return Task.FromResult(new LaunchOutcome(false, "This was stopped before it finished.", DeployReplacedLines: lines));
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

    /// <summary>
    /// #1148: while the deploy's step is being made (held here at its first
    /// look at the clock) the window's thread goes on answering, the run is
    /// still running, so no second deploy can come between, and there is
    /// nothing left to stop. Red with the step made on the window's thread:
    /// what is posted to it is then never answered.
    /// </summary>
    [Fact]
    public async Task TheWindowGoesOnAnsweringWhileTheDeploysStepIsMade()
    {
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName), $"Write-Output '{NetlifyLine}'\r\nexit 0\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool wasRunning = false, couldBeStopped = true, drawnAsWorking = false;
        var clock = new ClockThatAsksTheWindow(context, () =>
        {
            wasRunning = run.IsRunning;
            couldBeStopped = run.CanStillBeStopped;
            drawnAsWorking = MultiDestinationDeployRunner.ShownTaskShowsAsWorking(run.Legs[0].Runner, run);
        });
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null, clock);
        run.UndoListsOfATest = lists;
        await RunOn(context, () => run.RunAsync(course!, 1, [new CourseConfiguration.DeployDestination("netlify", "")], "", _folder,
                                                buildReason: null));

        Assert.True(clock.Answered is not null, "the step never looked at the clock, so nothing was tried");
        Assert.True(clock.Answered, "the window did not answer while the deploy's step was made");
        Assert.True(wasRunning, "the run had ended before its step was made");
        Assert.False(couldBeStopped, "a deploy that is over could still be stopped");
        Assert.True(drawnAsWorking, "the panel said how the deploy ended while Deploy was still greyed for it");
        Assert.False(MultiDestinationDeployRunner.ShownTaskShowsAsWorking(run.Legs[0].Runner, run), "the panel shows a deploy that has ended as working");
        Assert.False(run.IsRunning);
        Assert.Equal("deploySection", Assert.Single(Steps(lists.ForWorkingFolder(_folder))).Step.ActionKey);
    }

    /// <summary>The first time it is read, asks the window's thread something and waits for the answer.</summary>
    private sealed class ClockThatAsksTheWindow(SynchronizationContext window, Action asked) : TimeProvider
    {
        private int _reads;

        /// <summary>Whether the window's thread answered; null while the clock has not been read.</summary>
        public bool? Answered { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            if (Interlocked.Increment(ref _reads) == 1)
            {
                var answer = new TaskCompletionSource();
                window.Post(_ => { asked(); answer.SetResult(); }, null);
                Answered = answer.Task.Wait(TimeSpan.FromSeconds(20));   // the limit of a failure, not a pause
            }
            return base.GetUtcNow();
        }
    }

    // ---- The build's held report, driven through the real code (#1071 D2c, review MEDIUM 2) ----

    private const string GaveADate = "📆 Gave 1 class its date.";

    private string DayOnePage => Path.Combine(CourseDirectory, "section1", "All Classes", "Day 1.md");

    private string ConfigFile => Path.Combine(CourseDirectory, "course_config.json");

    private static string Sha(byte[] bytes) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));

    /// <summary>The build's report: Day 1 gains a date, <c>expandable</c> is added to the settings, one console sentence.</summary>
    private byte[] BuildsReport()
    {
        var report = new JsonObject
        {
            ["config"] = new JsonObject
            {
                ["readSha"] = Sha(File.ReadAllBytes(ConfigFile)),
                ["members"] = new JsonObject
                {
                    ["expandable"] = new JsonObject { ["absentBefore"] = true, ["after"] = new JsonArray("All Classes") },
                },
            },
            ["pages"] = new JsonArray(new JsonObject
            {
                ["path"] = "section1/All Classes/Day 1.md",
                ["readSha"] = Sha(File.ReadAllBytes(DayOnePage)),
                ["from"] = System.Text.Encoding.UTF8.GetByteCount("---\n"),
                ["remove"] = 0,
                ["insert"] = "date: 2026-09-08\n",
            }),
            ["console"] = new JsonArray(GaveADate),
        };
        return System.Text.Encoding.UTF8.GetBytes(report.ToJsonString());
    }

    private static string ReportLine(byte[] report) => "PLANTOIR_PREFLIGHT_CHANGES: {\"sha256\": \"" + Sha(report) + "\"}";

    /// <summary>Every op that names a file, whatever its kind (a page's write is planned from its read).</summary>
    private static List<string> PathsNamed(UndoFoldedStep step)
    {
        var paths = new List<string>();
        foreach (UndoOp op in step.Step.Ops)
        {
            if (op.Path is { } path) paths.Add(path);
        }
        return paths;
    }

    private static bool AnyEndsWith(List<string> paths, string ending)
    {
        foreach (string path in paths)
        {
            if (path.EndsWith(ending, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// (14) The Deploy button's build, end to end: a fake preview.ps1 writes
    /// the report to the file after the flag and prints its line; a fake
    /// deploy.ps1 prints the deploy's line. The build writes nothing (the
    /// page and the settings are as they were when the upload starts), the
    /// report lands in the deploy's ONE step, and its console sentence is
    /// said on the first leg's console. Rows 6 (the held branch dropped) and
    /// 8 (the console sentences left off) turn this red.
    /// </summary>
    [Fact]
    public async Task TheButtonsBuildLandsItsReportInTheDeploysOneStep()
    {
        byte[] report = BuildsReport();
        string reportSource = Path.Combine(_folder, "report-source.json");
        File.WriteAllBytes(reportSource, report);
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"),
            "# The flags this launcher takes: '--for-deploy' '--report-preflight-changes'\r\n"
            + "$at = [Array]::IndexOf($args, '--report-preflight-changes')\r\n"
            + "$target = $args[$at + 1]\r\n"
            + "New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null\r\n"
            + $"Copy-Item -LiteralPath '{reportSource}' -Destination $target\r\n"
            + $"Write-Output '{ReportLine(report)}'\r\n"
            + "exit 0\r\n");
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName), $"Write-Output '{NetlifyLine}'\r\nexit 0\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        string pageBefore = File.ReadAllText(DayOnePage);
        string configBefore = File.ReadAllText(ConfigFile);
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = lists };
        bool hooked = false;
        // The page and the settings each time the first leg's runner starts: the build, then the upload.
        var pagesAtEachStart = new List<string>();
        var settingsAtEachStart = new List<string>();
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            ScriptRunner first = run.Legs[0].Runner;
            first.PropertyChanged += (_, firstChanged) =>
            {
                if (firstChanged.PropertyName != nameof(ScriptRunner.IsRunning) || !first.IsRunning) return;
                pagesAtEachStart.Add(File.ReadAllText(DayOnePage));
                settingsAtEachStart.Add(File.ReadAllText(ConfigFile));
            };
        };
        await RunOn(context, () => run.RunAsync(course!, 1, [new CourseConfiguration.DeployDestination("netlify", "")], "", _folder,
                                                buildReason: "pages"));

        Assert.True(run.CurrentOutcome.AllSucceeded, run.Legs[0].Runner.Transcript.DisplayText);
        Assert.True(pagesAtEachStart.Count >= 2, "the build and the upload did not both start");
        // When the upload starts, the build has written nothing.
        Assert.Equal(pageBefore, pagesAtEachStart[^1]);
        Assert.Equal(configBefore, settingsAtEachStart[^1]);
        // ONE step: the website op, the stamp, the page and the settings.
        UndoFoldedStep deploy = Assert.Single(Steps(lists.ForWorkingFolder(_folder)));
        Assert.Equal("deploySection", deploy.Step.ActionKey);
        Assert.Equal(ContractTarget("ICS3U", 1, "netlify"), Assert.Single(ExternalOps(deploy)).Target);
        List<string> paths = PathsNamed(deploy);
        Assert.True(AnyEndsWith(paths, ".publish_state/section1.json"), string.Join(" | ", paths));
        Assert.True(AnyEndsWith(paths, "Day 1.md"), string.Join(" | ", paths));
        Assert.Contains("date: 2026-09-08", File.ReadAllText(DayOnePage), StringComparison.Ordinal);
        Assert.Contains("expandable", File.ReadAllText(ConfigFile), StringComparison.Ordinal);
        // The report's console sentence, on the first leg's console, once the step is made.
        Assert.Contains(GaveADate, run.Legs[0].Runner.Transcript.DisplayText, StringComparison.Ordinal);
    }

    /// <summary>
    /// (16, #1097) A leg that builds the site again for itself hands its
    /// changes over as the build before a deploy does: each leg is given a
    /// report file of its own, the course is untouched while the legs run,
    /// and the newest report lands once, in the deploy's ONE step.
    /// </summary>
    [Fact]
    public async Task ALegsOwnRebuildLandsInTheDeploysOneStep()
    {
        byte[] report = BuildsReport();
        string reportSource = Path.Combine(_folder, "report-source.json");
        string filesNamed = Path.Combine(_folder, "files-named.txt");
        string pagesSeen = Path.Combine(_folder, "pages-seen.txt");
        File.WriteAllBytes(reportSource, report);
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName),
            $"Add-Content -LiteralPath '{pagesSeen}' -Value (Get-FileHash -LiteralPath '{DayOnePage}').Hash\r\n"
            + "$at = [Array]::IndexOf($args, '--report-preflight-changes')\r\n"
            + "if ($at -ge 0) {\r\n"
            + "  $target = $args[$at + 1]\r\n"
            + $"  Add-Content -LiteralPath '{filesNamed}' -Value $target\r\n"
            + "  New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null\r\n"
            + $"  Copy-Item -LiteralPath '{reportSource}' -Destination $target\r\n"
            + $"  Write-Output '{ReportLine(report)}'\r\n"
            + "}\r\n"
            + $"if ($args -contains 'netlify') {{ Write-Output '{NetlifyLine}' }}\r\nexit 0\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        string pageBefore = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(DayOnePage)));
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = lists };
        await RunOn(context, () => run.RunAsync(course!, 1,
            [new CourseConfiguration.DeployDestination("netlify", ""), new CourseConfiguration.DeployDestination("cloudflare_pages", "")],
            "0123456789abcdef0123456789abcdef", _folder, buildReason: null));

        Assert.True(run.CurrentOutcome.AllSucceeded, run.Legs[0].Runner.Transcript.DisplayText);
        Assert.True(File.Exists(filesNamed), "no leg was given a report file");
        string[] files = File.ReadAllLines(filesNamed);
        Assert.Equal(2, files.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (string file in files) Assert.False(File.Exists(file), file);
        Assert.Equal([pageBefore, pageBefore], File.ReadAllLines(pagesSeen));
        UndoFoldedStep deploy = Assert.Single(Steps(lists.ForWorkingFolder(_folder)));
        Assert.True(AnyEndsWith(PathsNamed(deploy), "Day 1.md"), string.Join(" | ", PathsNamed(deploy)));
        Assert.Contains("date: 2026-09-08", File.ReadAllText(DayOnePage), StringComparison.Ordinal);
        // Said once, on the console of the leg whose report it was.
        Assert.DoesNotContain(GaveADate, run.Legs[0].Runner.Transcript.DisplayText, StringComparison.Ordinal);
        Assert.Contains(GaveADate, run.Legs[1].Runner.Transcript.DisplayText, StringComparison.Ordinal);
    }

    /// <summary>A launcher whose deploy builds the site again for itself: the report goes to the file after the flag, or the page is written when no file is named, as a rebuild does.</summary>
    private sealed class RebuildingDeploy(byte[] report, string page) : ILauncherRunner
    {
        private readonly object _gate = new();
        private readonly List<string> _filesNamed = new();

        internal string[] FilesNamed { get { lock (_gate) return _filesNamed.ToArray(); } }

        Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                                IProgress<string>? progress, CancellationToken cancellation)
        {
            if (launcher != "deploy") return Task.FromResult(new LaunchOutcome(true, "built"));
            int at = -1;
            for (int index = 0; index < arguments.Count; index++)
            {
                if (arguments[index] == PreflightReport.Flag) at = index;
            }
            if (at < 0)
            {
                File.AppendAllText(page, "written by the rebuild\n");
                return Task.FromResult(new LaunchOutcome(true, "deployed", DeployReplacedLines: [NetlifyLine]));
            }
            string file = arguments[at + 1];
            lock (_gate) _filesNamed.Add(file);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, report);
            return Task.FromResult(new LaunchOutcome(true, "deployed", PreflightChangesLine: ReportLine(report),
                                                     DeployReplacedLines: [NetlifyLine]));
        }
    }

    /// <summary>
    /// (17, #1097) The assistant window's own deploy loop gives each leg a
    /// report file and lands what its rebuild found in the deploy's ONE step;
    /// an outside assistant's deploy, which is no step, names none, and its
    /// rebuild writes in the course as before.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAssistantsLegsOwnRebuildLandsInTheDeploysOneStep(bool inTheWindow)
    {
        var launcher = new RebuildingDeploy(BuildsReport(), DayOnePage);
        var said = new SaidSentences();
        UndoForThisProcess list = List();
        var workspace = new AssistWorkspace(_folder, launcher, undo: new UndoHistory())
        {
            Surface = inTheWindow ? AssistSurface.LocalWindow : AssistSurface.Outside, UndoList = list,
        };
        await workspace.Deploy("ICS3U", 1, said);

        if (!inTheWindow)
        {
            Assert.Empty(launcher.FilesNamed);
            Assert.EndsWith("written by the rebuild\n", File.ReadAllText(DayOnePage), StringComparison.Ordinal);
            return;
        }
        Assert.False(File.Exists(Assert.Single(launcher.FilesNamed)));
        UndoFoldedStep deploy = Assert.Single(Steps(list));
        Assert.True(AnyEndsWith(PathsNamed(deploy), "Day 1.md"), string.Join(" | ", PathsNamed(deploy)));
        Assert.Contains("date: 2026-09-08", File.ReadAllText(DayOnePage), StringComparison.Ordinal);
        Assert.Contains(GaveADate, said.Said);
    }

    /// <summary>A launcher that writes the build's report to the file after the flag, prints its line, then the deploy's.</summary>
    private sealed class ReportingLauncher : ILauncherRunner
    {
        private readonly object _gate = new();
        private readonly byte[] _report;
        private readonly string _page;
        private bool _sawTheFlag;
        private string? _pageAtTheUpload;

        internal ReportingLauncher(byte[] report, string page)
        {
            _report = report;
            _page = page;
        }

        internal bool SawTheFlag { get { lock (_gate) return _sawTheFlag; } }

        internal string? PageAtTheUpload { get { lock (_gate) return _pageAtTheUpload; } }

        Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                                IProgress<string>? progress, CancellationToken cancellation)
        {
            if (launcher == "deploy")
            {
                string page = File.ReadAllText(_page);
                lock (_gate) _pageAtTheUpload = page;
                return Task.FromResult(new LaunchOutcome(true, "deployed", DeployReplacedLines: [NetlifyLine]));
            }
            int at = -1;
            for (int index = 0; index < arguments.Count; index++)
            {
                if (arguments[index] == PreflightReport.Flag) at = index;
            }
            if (at < 0 || at + 1 >= arguments.Count) return Task.FromResult(new LaunchOutcome(true, "built"));
            lock (_gate) _sawTheFlag = true;
            string file = arguments[at + 1];
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, _report);
            return Task.FromResult(new LaunchOutcome(true, "built", PreflightChangesLine: ReportLine(_report)));
        }
    }

    /// <summary>What the assistant's deploy reports as it goes, in order.</summary>
    private sealed class SaidSentences : IProgress<string>
    {
        private readonly object _gate = new();
        private readonly List<string> _said = new();

        internal string[] Said { get { lock (_gate) return _said.ToArray(); } }

        public void Report(string value)
        {
            lock (_gate) _said.Add(value);
        }
    }

    /// <summary>
    /// (15) The assistant window's deploy, through its own loop: the build
    /// writes nothing before the upload, the report lands in the deploy's ONE
    /// step, and its console sentence is reported. Rows 7 (the report held
    /// after the file was finished) and 9 (the sentences left off) turn this red.
    /// </summary>
    [Fact]
    public async Task TheAssistantWindowsBuildLandsItsReportInTheDeploysOneStep()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# The flags this launcher takes: '--for-deploy' '--report-preflight-changes'\r\n");
        string pageBefore = File.ReadAllText(DayOnePage);
        var launcher = new ReportingLauncher(BuildsReport(), DayOnePage);
        var said = new SaidSentences();
        UndoForThisProcess list = List();
        var workspace = new AssistWorkspace(_folder, launcher, undo: new UndoHistory()) { Surface = AssistSurface.LocalWindow, UndoList = list };
        await workspace.Deploy("ICS3U", 1, said);

        Assert.True(launcher.SawTheFlag, "the build was not handed a report file");
        Assert.Equal(pageBefore, launcher.PageAtTheUpload);
        UndoFoldedStep deploy = Assert.Single(Steps(list));
        Assert.Equal("deploySection", deploy.Step.ActionKey);
        Assert.True(AnyEndsWith(PathsNamed(deploy), "Day 1.md"), string.Join(" | ", PathsNamed(deploy)));
        Assert.Contains("date: 2026-09-08", File.ReadAllText(DayOnePage), StringComparison.Ordinal);
        Assert.Contains(GaveADate, said.Said);
    }

    // ---- A deploy stopped once its website has gone out (#1136) ----------------------

    private const string FolderLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"local_folder\",\"before\":null,\"after\":null,"
        + "\"kept\":null,\"added\":[]}";

    /// <summary>
    /// The Deploy button's run to <paramref name="destinations"/>, cancelled as
    /// soon as its first leg prints <paramref name="lastLine"/>: a stand-in
    /// deploy.ps1 prints it and then goes on until it is stopped, as the
    /// deleting of old Cloudflare versions does. It prints one line more,
    /// because the console holds a line's end back until the next is drawn.
    /// </summary>
    private Task<(MultiDestinationDeployRunner Run, List<UndoFoldedStep> Made)> CancelledOnceItPrints(
        string lastLine, params CourseConfiguration.DeployDestination[] destinations) =>
        CancelledAt(lastLine, $"Write-Output '{lastLine}'\r\nWrite-Output 'Still at work.'\r\n", destinations);

    private async Task<(MultiDestinationDeployRunner Run, List<UndoFoldedStep> Made)> CancelledAt(
        string lastLine, string prints, params CourseConfiguration.DeployDestination[] destinations)
    {
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName),
                          prints + "while ($true) { Start-Sleep 60 }\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = lists };
        bool hooked = false;
        bool cancelled = false;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            run.Legs[0].Runner.EachLine = line =>
            {
                if (cancelled || !line.Contains(lastLine, StringComparison.Ordinal)) return;
                cancelled = true;
                // Its turn comes once this line has been taken whole. The
                // leg's own cancel: a Cancel pressed just before the line was
                // read. The run's refuses one that comes after (#1136).
                context.Post(_ => { run.Legs[0].Runner.CancelByUser(); }, null);
            };
        };
        await RunOn(context, () => run.RunAsync(course!, 1, destinations, "0123456789abcdef0123456789abcdef", _folder, buildReason: null));
        Assert.True(cancelled, "the stand-in's line never came, so nothing was cancelled");
        Assert.True(run.WasCancelled, "the Cancel was not taken");
        return (run, Steps(lists.ForWorkingFolder(_folder)));
    }

    /// <summary>(18) A Cancel once the website has gone out: the deploy counts, with its Undo step and its stamp.</summary>
    [Fact]
    public async Task ACancelOnceTheWebsiteHasGoneOutKeepsTheUndoStep()
    {
        (MultiDestinationDeployRunner run, List<UndoFoldedStep> made) = await CancelledOnceItPrints(
            CloudflareLine, new CourseConfiguration.DeployDestination("cloudflare_pages", ""));

        Assert.True(run.CurrentOutcome.AllSucceeded, "a website that went out does not count as deployed");
        UndoFoldedStep step = Assert.Single(made);
        Assert.Equal("deploySection", step.Step.ActionKey);
        Assert.Equal(ContractTarget("ICS3U", 1, "cloudflare_pages"), Assert.Single(ExternalOps(step)).Target);
        Assert.Contains("courses/ICS3U/.publish_state/section1.json", WrittenPaths(step));
    }

    /// <summary>
    /// (25) A Cancel the instant "Deploy complete" is read: deploy.py writes
    /// those words and its replaced line together, so the deploy counts. The
    /// stand-in is no deploy.py: what Control-C does to that on Windows is not
    /// shown here.
    /// </summary>
    [Fact]
    public async Task ACancelTheInstantTheDeployIsCompleteKeepsTheUndoStep()
    {
        (MultiDestinationDeployRunner run, List<UndoFoldedStep> made) = await CancelledAt(
            "Deploy complete.",
            $"[Console]::Out.Write(\"Deploy complete.`n\" + '{CloudflareLine}' + \"`nStill at work.`n\")\r\n",
            new CourseConfiguration.DeployDestination("cloudflare_pages", ""));

        Assert.True(run.CurrentOutcome.AllSucceeded, "a website that went out does not count as deployed");
        Assert.Equal(ContractTarget("ICS3U", 1, "cloudflare_pages"), Assert.Single(ExternalOps(Assert.Single(made))).Target);
    }

    /// <summary>(19) A Cancel before the website has gone out: not deployed, no step, no stamp.</summary>
    [Fact]
    public async Task ACancelBeforeTheWebsiteHasGoneOutMakesNoStep()
    {
        (MultiDestinationDeployRunner run, List<UndoFoldedStep> made) = await CancelledOnceItPrints(
            "Uploading", new CourseConfiguration.DeployDestination("cloudflare_pages", ""));

        Assert.False(run.Legs[0].Succeeded);
        Assert.Empty(made);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>(20) A folder prints the same line and is judged as before: cancelled, it is not deployed.</summary>
    [Fact]
    public async Task ACancelledFolderDeployThatPrintedItsLineIsNotDeployed()
    {
        (MultiDestinationDeployRunner run, List<UndoFoldedStep> made) = await CancelledOnceItPrints(
            FolderLine, new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site")));

        Assert.Contains(FolderLine, run.Legs[0].Runner.DeployReplacedLines);
        Assert.False(run.Legs[0].Succeeded);
        Assert.Empty(made);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>
    /// #1136: a folder's run ending well is when it has the website. The panel
    /// draws at that announcement, so Cancel is grey from it and never gone first.
    /// </summary>
    [Fact]
    public async Task AFolderHasTheWebsiteFromTheMomentItsRunIsSaidToHaveEnded()
    {
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName), "Write-Output 'Copied'\r\nexit 0\r\n");
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = new UndoLists(Path.Combine(_folder, "lists"), null) };
        bool hooked = false;
        bool? whileItRan = null, atItsEnding = null, drawnAsWorking = null;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            ScriptRunner first = run.Legs[0].Runner;
            first.PropertyChanged += (_, firstChanged) =>
            {
                if (firstChanged.PropertyName != nameof(ScriptRunner.IsRunning)) return;
                if (first.IsRunning)
                {
                    whileItRan = run.EveryPlaceHasTheNewWebsite;
                    return;
                }
                atItsEnding = run.EveryPlaceHasTheNewWebsite;
                drawnAsWorking = MultiDestinationDeployRunner.ShownTaskShowsAsWorking(first, run);
            };
        };
        await RunOn(context, () => run.RunAsync(course!, 1,
            [new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site"))], "", _folder, buildReason: null));

        Assert.True(whileItRan == false, "the folder had the website before its run ended");
        Assert.True(atItsEnding == true, "the run was said to have ended, and the folder did not have the website yet");
        Assert.True(drawnAsWorking == true, "the panel had already said how the deploy ended");
        Assert.True(run.Legs[0].Succeeded);
    }

    /// <summary>(21) The run is still a cancelled one: no later destination starts, the first one's step is kept, and there is no stamp.</summary>
    [Fact]
    public async Task ACancelOnceTheFirstWebsiteHasGoneOutStartsNoOther()
    {
        var second = new CourseConfiguration.DeployDestination("netlify", "");
        (MultiDestinationDeployRunner run, List<UndoFoldedStep> made) = await CancelledOnceItPrints(
            CloudflareLine, new CourseConfiguration.DeployDestination("cloudflare_pages", ""), second);

        Assert.Null(run.Legs[1].Runner.StartedAt);
        Assert.Equal(new[] { second }, run.CurrentOutcome.FailedDestinations);
        UndoFoldedStep step = Assert.Single(made);
        Assert.Equal(ContractTarget("ICS3U", 1, "cloudflare_pages"), Assert.Single(ExternalOps(step)).Target);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>(22) The assistant window's deploy, stopped once its website has gone out, is the same one step.</summary>
    [Fact]
    public async Task TheAssistantsDeployStoppedOnceTheWebsiteHasGoneOutKeepsTheUndoStep()
    {
        UndoForThisProcess list = List();
        AssistResult result = await Workspace(new PrintingLauncher { IsStopped = true }, list, AssistSurface.LocalWindow).Deploy("ICS3U", 1);
        Assert.True(result.Succeeded, result.Message);
        UndoFoldedStep step = Assert.Single(Steps(list));
        Assert.Equal(ContractTarget("ICS3U", 1, "netlify"), Assert.Single(ExternalOps(step)).Target);
        Assert.Contains("courses/ICS3U/.publish_state/section1.json", WrittenPaths(step));
    }

    /// <summary>(23) The assistant window's deploy, stopped before its website has gone out: not deployed, no step, no stamp.</summary>
    [Fact]
    public async Task TheAssistantsDeployStoppedBeforeTheWebsiteHasGoneOutMakesNoStep()
    {
        UndoForThisProcess list = List();
        AssistResult result = await Workspace(new PrintingLauncher { IsStopped = true, Line = null }, list, AssistSurface.LocalWindow)
            .Deploy("ICS3U", 1);
        Assert.False(result.Succeeded, result.Message);
        Assert.Empty(Steps(list));
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
    }

    /// <summary>Stops the run as soon as its output says <paramref name="said"/>.</summary>
    private sealed class StopsOnceItSays(string said, CancellationTokenSource stop) : IProgress<string>
    {
        public void Report(string value)
        {
            if (value.Contains(said, StringComparison.Ordinal)) _ = stop.CancelAsync();
        }
    }

    /// <summary>(24) The assistant's launcher hands on the line of a deploy it stopped.</summary>
    [Fact]
    public async Task TheAssistantsLauncherKeepsTheLineOfADeployItStopped()
    {
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName),
                          $"[Console]::Out.WriteLine('{CloudflareLine}')\r\n[Console]::Out.WriteLine('Deploy complete.')\r\n"
                          + "while ($true) { Start-Sleep 60 }\r\n");
        using var stop = new CancellationTokenSource();
        LaunchOutcome outcome = await new Plantoir.Mcp.LauncherRunner()
            .Run("deploy", new[] { "ICS3U", "1" }, _folder, new StopsOnceItSays("Deploy complete.", stop), stop.Token)
            .WaitAsync(TimeSpan.FromMinutes(1));

        Assert.False(outcome.Succeeded);
        Assert.NotNull(outcome.DeployReplacedLines);
        Assert.Equal([CloudflareLine], outcome.DeployReplacedLines);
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

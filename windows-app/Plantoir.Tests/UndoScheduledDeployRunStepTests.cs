using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D6a (the mac's <c>UndoScheduledDeployRunStepTests</c>): a deploy
/// set for later is one <c>deploySection</c> step when it runs, made by the
/// one shared function (<c>UndoDeployRecord.RecordTheDeploysStep</c>),
/// madeBy the Schedule Deploy step's madeBy (<c>sheet</c> when that step is
/// gone), and in the same hold of the list's lock one <c>scheduleRan</c>
/// line for every done Schedule Deploy step that set the job
/// (<c>shared-rules.json</c> → <c>undo.deployStep.scheduledRun</c>). The
/// Schedule Deploy steps are laid on the list as lines; no task is set and
/// no host is reached.
/// </summary>
// Process-wide: the activity trail's path and the lock's given-back event.
[Collection(SharedActivityState.Name)]
public sealed class UndoScheduledDeployRunStepTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-d6a-");
    private readonly List<string> _errors = new();

    private const string Job = "Plantoir deploy ICS3U section 1 abc";
    private const string OtherJob = "Plantoir deploy ICS3U section 2 abc";
    private const string At = "2026-12-18T06:30:00Z";

    private const string NetlifyLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"d-old\",\"beforeCreated\":\"2026-12-01T10:00:00Z\",\"after\":\"d-new\"}";

    // MARK: - Initializer

    public UndoScheduledDeployRunStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail.txt"));
        Directory.CreateDirectory(CourseDirectory);
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    // MARK: - Computed properties

    private string CourseDirectory => Path.Combine(_folder, "courses", "ICS3U");

    // MARK: - Functions

    private UndoForThisProcess List() => new(Path.Combine(_folder, "list"), null);

    /// <summary>A done Schedule Deploy step that set <paramref name="job"/>, laid on the list as its two lines.</summary>
    private static void LayAScheduleDeployStep(UndoForThisProcess list, long seq, string job, string madeBy)
    {
        string begin = $"{{\"v\":1,\"seq\":{seq},\"event\":\"begin\",\"at\":\"{At}\",\"step\":{{\"seq\":{seq},\"madeAt\":\"{At}\","
            + $"\"action\":{{\"key\":\"scheduleDeploy\"}},\"madeBy\":\"{madeBy}\",\"course\":\"ICS3U\",\"section\":1,\"holds\":\"section\","
            + $"\"ops\":[{{\"kind\":\"external\",\"target\":\"scheduledDeploy:{job}\",\"before\":null,\"after\":{{\"xml\":\"x\",\"job\":\"j\"}}}}]}}}}";
        string applied = $"{{\"v\":1,\"seq\":{seq},\"event\":\"applied\",\"at\":\"{At}\"}}";
        list.Journal.WithLock(writer =>
        {
            writer.AppendRaw(begin);
            writer.AppendRaw(applied);
        });
    }

    /// <summary>The run's step, as the run makes it: madeBy from the list, the job named, the one shared function.</summary>
    private UndoDeployStepAnswer RecordTheRun(UndoForThisProcess list, string job, bool legSucceeded = true)
    {
        string madeBy = UndoDeployRecord.MadeByOfTheScheduledRun(list.Journal.Read().Folded, job);
        var step = new UndoActionStep(new UndoStepMaker(madeBy, UndoDeployOffer.DeployActionKey), _folder, "ICS3U", 1, undo: list);
        step.ScheduledDeployThatRan = job;
        return UndoDeployRecord.RecordTheDeploysStep(step, "ICS3U", CourseDirectory, 1,
                                                     [new UndoDeployLeg("netlify", "Netlify", legSucceeded, NetlifyLine)],
                                                     new HashSet<string>(), "fp-1", _errors.Add);
    }

    private static UndoFoldedStep StepAt(UndoForThisProcess list, long seq) => list.Journal.Read().Folded.Steps[seq];

    private static List<UndoFoldedStep> DeploySteps(UndoForThisProcess list)
    {
        var steps = new List<UndoFoldedStep>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values)
        {
            if (step.Step.ActionKey == UndoDeployOffer.DeployActionKey) steps.Add(step);
        }
        return steps;
    }

    /// <summary>Every line on the list, in order.</summary>
    private static List<JsonObject> Lines(UndoForThisProcess list)
    {
        var lines = new List<JsonObject>();
        var segments = new List<string>(Directory.EnumerateFiles(list.Journal.Folder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            using var stream = new FileStream(segment, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string? text;
            while ((text = reader.ReadLine()) is not null)
            {
                if (text.Length > 0 && JsonNode.Parse(text) is JsonObject line) lines.Add(line);
            }
        }
        return lines;
    }

    private static int CountOf(List<JsonObject> lines, string eventName)
    {
        int count = 0;
        foreach (JsonObject line in lines)
        {
            if (line["event"]?.GetValue<string>() == eventName) count++;
        }
        return count;
    }

    private static List<JsonObject> LinesOf(List<JsonObject> lines, string eventName)
    {
        var matching = new List<JsonObject>();
        foreach (JsonObject line in lines)
        {
            if (line["event"]?.GetValue<string>() == eventName) matching.Add(line);
        }
        return matching;
    }

    /// <summary>(1) A run whose leg succeeded is one deploySection step; its Schedule Deploy step leaves the list with nothing shown.</summary>
    [Fact]
    public void ARunIsOneDeployStepAndItsScheduleStepRunsOut()
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, Job, "sheet");
        Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        UndoFoldedStep deploy = Assert.Single(DeploySteps(list));
        Assert.Equal(UndoStepState.Done, deploy.State);
        Assert.Equal(UndoStepState.RanOut, StepAt(list, 1).State);
        Assert.Equal(1, CountOf(Lines(list), "scheduleRan"));
        Assert.Empty(_errors);
    }

    /// <summary>(2) madeBy is the Schedule Deploy step's: the menu, and the built-in assistant.</summary>
    [Theory]
    [InlineData("menu")]
    [InlineData("assistant")]
    public void TheStepIsMadeByWhoeverSetTheDeploy(string madeBy)
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, Job, madeBy);
        Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        Assert.Equal(madeBy, Assert.Single(DeploySteps(list)).Step.MadeBy);
    }

    /// <summary>(3) The Schedule Deploy step no longer on the list: madeBy is sheet, and no scheduleRan is written.</summary>
    [Fact]
    public void WithTheScheduleStepGoneTheStepIsMadeByTheSheet()
    {
        UndoForThisProcess list = List();
        Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        Assert.Equal("sheet", Assert.Single(DeploySteps(list)).Step.MadeBy);
        Assert.Equal(0, CountOf(Lines(list), "scheduleRan"));
    }

    /// <summary>(4) The time was changed: the first setting and the change both run out, one scheduleRan each; madeBy is the newest's.</summary>
    [Fact]
    public void EveryStepThatSetTheJobRunsOut()
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, Job, "sheet");
        LayAScheduleDeployStep(list, 2, Job, "menu");
        Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        Assert.Equal(UndoStepState.RanOut, StepAt(list, 1).State);
        Assert.Equal(UndoStepState.RanOut, StepAt(list, 2).State);
        Assert.Equal(2, CountOf(Lines(list), "scheduleRan"));
        Assert.Equal("menu", Assert.Single(DeploySteps(list)).Step.MadeBy);
    }

    /// <summary>(5) A Schedule Deploy of another job stays on the list.</summary>
    [Fact]
    public void AnotherJobsScheduleStepIsUntouched()
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, OtherJob, "menu");
        LayAScheduleDeployStep(list, 2, Job, "sheet");
        Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        Assert.Equal(UndoStepState.Done, StepAt(list, 1).State);
        Assert.Equal(UndoStepState.RanOut, StepAt(list, 2).State);
        Assert.Equal("sheet", Assert.Single(DeploySteps(list)).Step.MadeBy);
        // One line, for this job's step only (the contract's line names one
        // seq): the fold ignores a stray line, so only the count catches it.
        JsonObject ran = Assert.Single(LinesOf(Lines(list), "scheduleRan"));
        Assert.Equal(2, (long)ran["seq"]!);
        Assert.Equal(Job, (string)ran["job"]!);
    }

    /// <summary>(6) No leg succeeded: no step, no scheduleRan, and the Schedule Deploy step stays.</summary>
    [Fact]
    public void NoLegSucceededRecordsNothing()
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, Job, "menu");
        Assert.Equal(UndoDeployStepAnswer.NoStep, RecordTheRun(list, Job, legSucceeded: false));
        Assert.Empty(DeploySteps(list));
        Assert.Equal(UndoStepState.Done, StepAt(list, 1).State);
        Assert.Equal(0, CountOf(Lines(list), "scheduleRan"));
    }

    /// <summary>
    /// (7) The step's applied and its scheduleRan lines are written in ONE
    /// hold of the list's lock: at every give-back of the lock, the list holds
    /// both or neither.
    /// </summary>
    [Fact]
    public void TheAppliedAndTheScheduleRanLinesAreOneHold()
    {
        UndoForThisProcess list = List();
        LayAScheduleDeployStep(list, 1, Job, "sheet");
        LayAScheduleDeployStep(list, 2, Job, "menu");
        var seenAtEachGiveBack = new List<(int Applied, int Ran)>();
        void Seen(UndoJournal journal)
        {
            if (!ReferenceEquals(journal, list.Journal)) return;
            List<JsonObject> lines = Lines(list);
            seenAtEachGiveBack.Add((CountOf(lines, "applied"), CountOf(lines, "scheduleRan")));
        }
        UndoJournal.LockGivenBack += Seen;
        try
        {
            Assert.Equal(UndoDeployStepAnswer.Made, RecordTheRun(list, Job));
        }
        finally
        {
            UndoJournal.LockGivenBack -= Seen;
        }
        Assert.NotEmpty(seenAtEachGiveBack);
        foreach ((int applied, int ran) in seenAtEachGiveBack)
        {
            // Two applied are the Schedule Deploy steps'; the third is the deploy's.
            bool deployApplied = applied == 3;
            Assert.True(deployApplied == (ran == 2), $"a give-back of the lock saw {applied} applied and {ran} scheduleRan");
        }
        Assert.Equal((3, 2), seenAtEachGiveBack[^1]);
    }

    // ---- #1071 D6a2: driven through the run, the wrapper's hand-over faked --------

    /// <summary>A working folder whose course deploys to Netlify, its job set for half six, and the run's own lists.</summary>
    private (string JobPath, string TaskName, string Work, UndoLists Lists, FakeScheduler Scheduler) AJobSetForLater()
    {
        var scheduler = new FakeScheduler(Path.Combine(_folder, "run"));
        string work = FakeScheduler.WorkingFolderWith(Path.Combine(_folder, "run"), "work", "ICS3U",
            """{ "course_code": "ICS3U", "section_numbers": [1], "deploy_target": "netlify", "per_section_folders": ["All Classes"] }""");
        Directory.CreateDirectory(Path.Combine(work, "courses", "ICS3U", ".netlify_sites"));
        File.WriteAllText(Path.Combine(work, "courses", "ICS3U", ".netlify_sites", "section1.json"), "{}");
        string task = scheduler.AddNew(work, "ICS3U", 1, _clock, "Netlify");
        return (TaskScheduling.JobPath(task), task, work, new UndoLists(Path.Combine(_folder, "run-lists"), null), scheduler);
    }

    private DateTimeOffset _clock = new(2026, 10, 1, 6, 30, 0, TimeSpan.Zero);

    /// <summary>The run's world: the wrapper stood in for by <paramref name="wrapper"/>, given the legs file the script names.</summary>
    private ScheduledRun.World TheWorld(UndoLists lists, Action<string, string> wrapper, List<string>? seenLegsPaths = null) => new()
    {
        Now = () => _clock,
        Sleep = span => _clock += span,
        CloudflareAccountID = () => "",
        OutcomeDirectory = Path.Combine(_folder, "outcomes"),
        Installing = () => null,
        Lists = lists,
        RunWrapper = script =>
        {
            string text = File.ReadAllText(script);
            string legsPath = Regex.Match(text, @"-LiteralPath '([^']+\.legs)'").Groups[1].Value;
            seenLegsPaths?.Add(legsPath);
            wrapper(legsPath, text);
            return 0;
        },
    };

    private static void Hand(string legsPath, params string[] lines) => File.AppendAllLines(legsPath, lines);

    private static List<UndoFoldedStep> DeployStepsOn(UndoForThisProcess list)
    {
        var steps = new List<UndoFoldedStep>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values)
        {
            if (step.Step.ActionKey == UndoDeployOffer.DeployActionKey) steps.Add(step);
        }
        return steps;
    }

    /// <summary>(D6a2 1) The legs reach the run: one deploySection step with its website op and the stamp; the Schedule Deploy step leaves.</summary>
    [Fact]
    public void ARunsLegsAreOneDeployStepWithTheStamp()
    {
        var (jobPath, task, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            UndoForThisProcess list = lists.ForWorkingFolder(work);
            LayAScheduleDeployStep(list, 1, task, "menu");
            var seen = new List<string>();
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists,
                (legs, _) => Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", NetlifyLine), seen)));

            UndoFoldedStep step = Assert.Single(DeployStepsOn(list));
            Assert.Equal("menu", step.Step.MadeBy);
            Assert.Contains(step.Step.Ops, op => op.Kind == UndoOp.External && op.Target == "website:ICS3U/section1/netlify");
            Assert.Equal("fp-run", SectionPublishState.ReadStamp(Path.Combine(work, "courses", "ICS3U"), 1)!.Fingerprint);
            Assert.Equal(UndoStepState.RanOut, list.Journal.Read().Folded.Steps[1].State);
            Assert.False(File.Exists(Assert.Single(seen)));
        }
    }

    /// <summary>(D6a2 2) A failed leg is not in the step and there is no stamp; no leg succeeded: nothing, the Schedule Deploy step stays.</summary>
    [Fact]
    public void AFailedLegRecordsNothingAndWritesNoStamp()
    {
        var (jobPath, task, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            UndoForThisProcess list = lists.ForWorkingFolder(work);
            LayAScheduleDeployStep(list, 1, task, "menu");
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists,
                (legs, _) => Hand(legs, "fingerprint\tfp-run", "leg\t0\t1", NetlifyLine))));

            Assert.Empty(DeployStepsOn(list));
            Assert.False(File.Exists(SectionPublishState.StampPath(Path.Combine(work, "courses", "ICS3U"), 1)));
            Assert.Equal(UndoStepState.Done, list.Journal.Read().Folded.Steps[1].State);
            Assert.Equal(0, CountOf(Lines(list), "scheduleRan"));
        }
    }

    /// <summary>(D6a2 3) A destination with no leg line (the wrapper stopped before it finished) did not succeed.</summary>
    [Fact]
    public void ADestinationWithNoLegLineDidNotSucceed()
    {
        ScheduledRunLegs.HandedOver handedOver;
        string legs = Path.Combine(_folder, "two.legs");
        Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", NetlifyLine);
        handedOver = ScheduledRunLegs.Read(legs,
            [new CourseConfiguration.DeployDestination("netlify", ""), new CourseConfiguration.DeployDestination("cloudflare_pages", "")],
            [], _folder, 1);
        Assert.Equal("fp-run", handedOver.Fingerprint);
        Assert.True(handedOver.Legs[0].Succeeded);
        Assert.Equal(NetlifyLine, handedOver.Legs[0].ReplacedLine);
        Assert.False(handedOver.Legs[1].Succeeded);
        Assert.Null(handedOver.Legs[1].ReplacedLine);
    }

    /// <summary>
    /// (D6a2 6) A leg failed and the one that succeeded made no op (a folder
    /// leg with no kept place, D6b): no step, and no stamp written directly
    /// either, since not every leg succeeded.
    /// </summary>
    [Fact]
    public void NoStampIsWrittenDirectlyWhenALegFailed()
    {
        string legs = Path.Combine(_folder, "mixed.legs");
        Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", "leg\t1\t1");
        var course = new Course("ICS3U", CourseDirectory, CourseConfiguration.FromBytes(File.ReadAllBytes(Path.Combine(CourseDirectory, "course_config.json"))));
        var job = new ScheduledRun.Job(Job, _folder, "ICS3U", 1, _clock, []);
        UndoDeployStepAnswer answer = ScheduledRunLegs.RecordAndRemove(legs, Path.Combine(_folder, "mixed.report.json"), job, course,
            [new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "out")), new CourseConfiguration.DeployDestination("netlify", "")],
            [], new HashSet<string>(), new UndoLists(Path.Combine(_folder, "mixed-lists"), null));
        Assert.Equal(UndoDeployStepAnswer.NoStep, answer);
        Assert.False(File.Exists(SectionPublishState.StampPath(CourseDirectory, 1)));
        Assert.False(File.Exists(legs));
    }

    /// <summary>(D6a2 4) The legs file is removed even when the wrapper throws.</summary>
    [Fact]
    public void TheLegsFileIsRemovedAfterAThrow()
    {
        var (jobPath, _, _, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            var seen = new List<string>();
            Assert.Throws<InvalidOperationException>(() => ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, _) =>
            {
                Hand(legs, "leg\t0\t0", NetlifyLine);
                throw new InvalidOperationException("the wrapper stopped");
            }, seen)));
            Assert.False(File.Exists(Assert.Single(seen)));
        }
    }

    /// <summary>(D6a2 5) The wrapper's text: every leg captured and handed over, and no scheduled\pending sentinel.</summary>
    [Fact]
    public void TheWrapperCapturesEveryLegAndWritesNoSentinel()
    {
        using var scheduler = new FakeScheduler(Path.Combine(_folder, "text"));
        string legs = Path.Combine(_folder, "text.legs");
        string? script = TaskScheduling.WriteWrapperScript("Plantoir-d6a2-" + Guid.NewGuid().ToString("N"), _folder,
            Path.Combine(_folder, "deploy.ps1"), "ICS3U", 1, CourseDirectory, Array.Empty<string>(),
            [new CourseConfiguration.DeployDestination("netlify", ""), new CourseConfiguration.DeployDestination("cloudflare_pages", ""),
             new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "out"))], "acct", legs, [], null);
        string text = File.ReadAllText(script!);
        Assert.Equal(3, Regex.Matches(text, Regex.Escape("Start-Process -FilePath 'powershell.exe' -ArgumentList $deployArgs")).Count);
        Assert.Equal(3, Regex.Matches(text, Regex.Escape("-SimpleMatch '" + UndoDeployRecord.MarkerPrefix + "'")).Count);
        for (int index = 0; index < 3; index++) Assert.Contains("leg`t" + index + "`t$legExit", text);
        Assert.Contains("'" + legs + "'", text);
        Assert.DoesNotContain("$pendingDir", text);
        Assert.DoesNotContain("$sentinel", text);
    }

    // ---- #1071 D6b: the run's folder legs and its build are in its step -----------

    /// <summary>A working folder whose course deploys to a folder, its job set for half six; the folder made, so the run goes ahead.</summary>
    private (string JobPath, string TaskName, string Work, string SectionFolder, UndoLists Lists, FakeScheduler Scheduler) AFolderJobSetForLater()
    {
        var scheduler = new FakeScheduler(Path.Combine(_folder, "run"));
        string outside = Path.Combine(_folder, "published");
        Directory.CreateDirectory(outside);
        string work = FakeScheduler.WorkingFolderWith(Path.Combine(_folder, "run"), "work", "ICS3U",
            "{ \"course_code\": \"ICS3U\", \"section_numbers\": [1], \"deploy_target\": \"local_folder\", \"deploy_folder_path\": "
            + JsonValue.Create(outside).ToJsonString() + ", \"per_section_folders\": [\"All Classes\"] }");
        string task = scheduler.AddNew(work, "ICS3U", 1, _clock);
        return (TaskScheduling.JobPath(task), task, work, Path.Combine(outside, "section1"),
                new UndoLists(Path.Combine(_folder, "run-lists"), null), scheduler);
    }

    /// <summary>The folder the wrapper's text tells the folder leg to keep what it replaces in (its plain line), or null.</summary>
    private static string? KeptPlaceIn(string wrapperText)
    {
        Match found = Regex.Match(wrapperText, "'--keep-replaced-in' '([^']+)'");
        return found.Success ? found.Groups[1].Value : null;
    }

    /// <summary>The file the wrapper's text tells the build to write its report to (its plain line), or null.</summary>
    private static string? ReportFileIn(string wrapperText)
    {
        Match found = Regex.Match(wrapperText, "--report-preflight-changes '([^']+)'");
        return found.Success ? found.Groups[1].Value : null;
    }

    /// <summary>What deploy.ps1 does with --keep-replaced-in: the old page kept there, the new one in the section's folder, and its line.</summary>
    private static string DeployToTheFolder(string keptPlace, string sectionFolder)
    {
        Directory.CreateDirectory(keptPlace);
        File.WriteAllText(Path.Combine(keptPlace, "index.html"), "old page");
        Directory.CreateDirectory(sectionFolder);
        File.WriteAllText(Path.Combine(sectionFolder, "index.html"), "new page");
        return "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"local_folder\",\"kept\":" + JsonValue.Create(keptPlace).ToJsonString()
               + ",\"added\":[]}";
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));

    /// <summary>The build's report for the course in <paramref name="work"/>: its class page gains a date (D2c's fixture).</summary>
    private static (byte[] Bytes, string Line, string Page) AReportFor(string work)
    {
        string course = Path.Combine(work, "courses", "ICS3U");
        string page = Path.Combine(course, "section1", "All Classes", "Unit 1, Day 1.md");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n");
        var report = new JsonObject
        {
            ["config"] = new JsonObject
            {
                ["readSha"] = Sha(File.ReadAllBytes(Path.Combine(course, "course_config.json"))),
                ["members"] = new JsonObject(),
            },
            ["pages"] = new JsonArray(new JsonObject
            {
                ["path"] = "section1/All Classes/Unit 1, Day 1.md",
                ["readSha"] = Sha(File.ReadAllBytes(page)),
                ["from"] = System.Text.Encoding.UTF8.GetByteCount("---\ntitle: Unit 1, Day 1\n"),
                ["remove"] = 0,
                ["insert"] = "date: 2026-09-08\n",
            }),
        };
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(report.ToJsonString());
        return (bytes, PreviewReportStep.MarkerPrefix + " {\"sha256\": \"" + Sha(bytes) + "\"}", page);
    }

    private int IndexOfOp(UndoFoldedStep step, Func<UndoOp, bool> matches)
    {
        for (int index = 0; index < step.Step.Ops.Count; index++)
        {
            if (matches(step.Step.Ops[index])) return index;
        }
        return -1;
    }

    private string TrailText() => File.Exists(Path.Combine(_folder, "trail.txt")) ? File.ReadAllText(Path.Combine(_folder, "trail.txt")) : "";

    /// <summary>(D6b 1, the mac's testAFolderLegOfTheRunIsRecordedAsAnAppDeploysIs) The folder leg is one folderDeploy op naming its kept place, before the stamp.</summary>
    [Fact]
    public void AFolderLegOfTheRunIsRecordedAsAnAppDeploysIs()
    {
        var (jobPath, task, work, sectionFolder, lists, scheduler) = AFolderJobSetForLater();
        using (scheduler)
        {
            UndoForThisProcess list = lists.ForWorkingFolder(work);
            LayAScheduleDeployStep(list, 1, task, "menu");
            string? kept = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                kept = KeptPlaceIn(text);
                Assert.NotNull(kept);
                Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", DeployToTheFolder(kept!, sectionFolder));
            })));

            UndoFoldedStep step = Assert.Single(DeployStepsOn(list));
            int folderOp = IndexOfOp(step, op => op.Kind == UndoOp.FolderDeploy);
            int stamp = IndexOfOp(step, op => op.Path is { } path && path.EndsWith(Path.GetFileName(SectionPublishState.StampPath(Path.Combine(work, "courses", "ICS3U"), 1)), StringComparison.Ordinal));
            Assert.True(folderOp >= 0, "no folderDeploy op");
            Assert.True(stamp > folderOp, "the stamp is not after the folder op");
            Assert.True(Directory.Exists(kept), "the recorded kept place was removed");
            // #1071 eve batch 7: the run's kept place names the run's own process, deploy-<pid>-<uuid>.
            Assert.StartsWith(UndoDeployRecord.KeptFolderPrefix + Environment.ProcessId + "-", Path.GetFileName(kept!), StringComparison.Ordinal);
        }
    }

    /// <summary>(D6b 2) A folder leg that failed: its kept place is removed and there is no step.</summary>
    [Fact]
    public void AFailedFolderLegsKeptPlaceIsRemoved()
    {
        var (jobPath, _, work, sectionFolder, lists, scheduler) = AFolderJobSetForLater();
        using (scheduler)
        {
            string? kept = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                kept = KeptPlaceIn(text);
                DeployToTheFolder(kept!, sectionFolder);
                Hand(legs, "fingerprint\tfp-run", "leg\t0\t1");
            })));

            Assert.Empty(DeployStepsOn(lists.ForWorkingFolder(work)));
            Assert.NotNull(kept);
            Assert.False(Directory.Exists(kept), "a failed leg's kept place was left behind");
        }
    }

    /// <summary>(D6b 3, the review of D6a2, L2; the mac's testAFolderLegIsNotRecordedAndTheTrailSaysSo) A folder leg that printed no line is outside Undo, and the trail says so.</summary>
    [Fact]
    public void AFolderLegIsNotRecordedAndTheTrailSaysSo()
    {
        var (jobPath, _, work, sectionFolder, lists, scheduler) = AFolderJobSetForLater();
        using (scheduler)
        {
            string? kept = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                kept = KeptPlaceIn(text);
                DeployToTheFolder(kept!, sectionFolder);
                Hand(legs, "fingerprint\tfp-run", "leg\t0\t0");
            })));

            foreach (UndoFoldedStep step in DeployStepsOn(lists.ForWorkingFolder(work)))
                Assert.DoesNotContain(step.Step.Ops, op => op.Kind == UndoOp.FolderDeploy);
            Assert.Contains(UndoDeployRecord.ReadingWhatItReplaced, TrailText());
            Assert.False(Directory.Exists(kept), "an unrecorded kept place was left behind");
        }
    }

    /// <summary>(D6b 4, the review of D6a2, L3) A web leg whose line names another host than the job was set to deploy to is not recorded.</summary>
    [Fact]
    public void AWebLegsLineNamingAnotherHostIsNotRecorded()
    {
        var (jobPath, _, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            string cloudflareLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\",\"project\":\"p\",\"before\":\"a\",\"after\":\"b\"}";
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists,
                (legs, _) => Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", cloudflareLine))));

            foreach (UndoFoldedStep step in DeployStepsOn(lists.ForWorkingFolder(work)))
                Assert.DoesNotContain(step.Step.Ops, op => op.Kind == UndoOp.External);
            Assert.Contains(UndoDeployRecord.ReadingWhatItReplaced, TrailText());
        }
    }

    /// <summary>(D6b 5, the mac's testTheBuildsReportLandsInTheRunsStep) The build's report is planned last into the run's one step; its file goes.</summary>
    [Fact]
    public void TheBuildsReportLandsInTheRunsStep()
    {
        var (jobPath, task, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            UndoForThisProcess list = lists.ForWorkingFolder(work);
            LayAScheduleDeployStep(list, 1, task, "menu");
            var (bytes, line, page) = AReportFor(work);
            string? reportFile = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                reportFile = ReportFileIn(text);
                Assert.NotNull(reportFile);
                File.WriteAllBytes(reportFile!, bytes);
                Hand(legs, "fingerprint\tfp-run", "report\t" + line, "leg\t0\t0", NetlifyLine);
            })));

            UndoFoldedStep step = Assert.Single(DeployStepsOn(list));
            int stamp = IndexOfOp(step, op => op.Path is { } path && path.EndsWith(Path.GetFileName(SectionPublishState.StampPath(Path.Combine(work, "courses", "ICS3U"), 1)), StringComparison.Ordinal));
            int report = IndexOfOp(step, op => op.Path is { } path && path.EndsWith("Unit 1, Day 1.md", StringComparison.Ordinal));
            Assert.True(stamp >= 0 && report > stamp, $"stamp at {stamp}, report at {report}");
            Assert.Contains("date: 2026-09-08", File.ReadAllText(page));
            Assert.False(File.Exists(reportFile), "the report file was left behind");
            Assert.False(reportFile!.StartsWith(Path.Combine(work, "courses"), StringComparison.OrdinalIgnoreCase), "the report file is in the course");
        }
    }

    /// <summary>
    /// (The D6b review's L1) The build ran without capture, so no report line
    /// was handed over though its report file was written: nothing lands, the
    /// deploy is still a step, and D2c's dropped line is in the trail.
    /// </summary>
    [Fact]
    public void AReportWithNoLineHandedOverIsNotedAsDropped()
    {
        var (jobPath, task, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            UndoForThisProcess list = lists.ForWorkingFolder(work);
            LayAScheduleDeployStep(list, 1, task, "menu");
            var (bytes, _, page) = AReportFor(work);
            string? reportFile = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                reportFile = ReportFileIn(text);
                File.WriteAllBytes(reportFile!, bytes);
                Hand(legs, "fingerprint\tfp-run", "leg\t0\t0", NetlifyLine);
            })));

            Assert.Single(DeployStepsOn(list));
            Assert.DoesNotContain("date: 2026-09-08", File.ReadAllText(page));
            Assert.False(File.Exists(reportFile), "the report file was left behind");
            string trail = TrailText();
            Assert.Equal(1, TimesIn(trail, UndoDeployRecord.RecordingWhatTheBuildFound));
            Assert.Equal(1, TimesIn(trail, UndoDeployRecord.TheNextBuildFindsThemAgain));
            Assert.DoesNotContain(UndoDeployRecord.TheReportWasDroppedNext, trail, StringComparison.Ordinal);
        }
    }

    private static int TimesIn(string text, string words)
    {
        int count = 0;
        int at = text.IndexOf(words, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(words, at + words.Length, StringComparison.Ordinal);
        }
        return count;
    }

    /// <summary>(D6b 6) No leg succeeded: the report lands nothing and its file is removed.</summary>
    [Fact]
    public void TheReportFileIsRemovedAfterARunWithNoSuccessfulLeg()
    {
        var (jobPath, _, work, lists, scheduler) = AJobSetForLater();
        using (scheduler)
        {
            var (bytes, line, page) = AReportFor(work);
            string before = File.ReadAllText(page);
            string? reportFile = null;
            Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(jobPath, TheWorld(lists, (legs, text) =>
            {
                reportFile = ReportFileIn(text);
                File.WriteAllBytes(reportFile!, bytes);
                Hand(legs, "fingerprint\tfp-run", "report\t" + line, "leg\t0\t1");
            })));

            Assert.Empty(DeployStepsOn(lists.ForWorkingFolder(work)));
            Assert.Equal(before, File.ReadAllText(page));
            Assert.False(File.Exists(reportFile), "the report file was left behind");
        }
    }

    /// <summary>(D6b 7, the mac's testTheRunsWrapperKeepsWhatAFolderLegReplacesAndReportsTheBuild) The kept place on the folder leg only; the report file on both build lines.</summary>
    [Fact]
    public void TheRunsWrapperKeepsWhatAFolderLegReplacesAndReportsTheBuild()
    {
        using var scheduler = new FakeScheduler(Path.Combine(_folder, "text"));
        string legs = Path.Combine(_folder, "text.legs");
        string kept = Path.Combine(_folder, ".plantoir-undo-held", "deploy-k");
        string reportFile = Path.Combine(_folder, "run.report.json");
        string? script = TaskScheduling.WriteWrapperScript("Plantoir-d6b-" + Guid.NewGuid().ToString("N"), _folder,
            Path.Combine(_folder, "deploy.ps1"), "ICS3U", 1, CourseDirectory, Array.Empty<string>(),
            [new CourseConfiguration.DeployDestination("netlify", ""), new CourseConfiguration.DeployDestination("cloudflare_pages", ""),
             new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "out"))], "acct", legs,
            [null, null, kept], reportFile);
        string[] lines = File.ReadAllLines(script!);
        int keptLines = 0;
        int reportLines = 0;
        foreach (string line in lines)
        {
            if (line.Contains("--keep-replaced-in", StringComparison.Ordinal))
            {
                keptLines++;
                Assert.Contains("--to-folder", line);
                Assert.Contains(kept, line);
                Assert.DoesNotContain("--target", line);
            }
            if (line.Contains("--build-only", StringComparison.Ordinal) && !line.TrimStart().StartsWith('#'))
            {
                reportLines++;
                Assert.Contains("--report-preflight-changes", line);
                Assert.Contains(reportFile, line);
            }
        }
        Assert.Equal(2, keptLines);       // the captured line and the plain one, for the folder leg alone
        Assert.Equal(2, reportLines);     // the captured build and the plain one
        Assert.Contains("report`t", File.ReadAllText(script!));
    }

    /// <summary>
    /// (Replaces D6b's must-fail row 7) A folder leg AHEAD of a web leg: the
    /// kept place goes with the folder leg, by its own place in the list, and
    /// the web leg carries none.
    /// </summary>
    [Fact]
    public void AFolderLegAheadOfAWebLegKeepsItsOwnPlace()
    {
        using var scheduler = new FakeScheduler(Path.Combine(_folder, "ahead"));
        string legs = Path.Combine(_folder, "ahead.legs");
        string kept = Path.Combine(_folder, ".plantoir-undo-held", "deploy-k");
        string? script = TaskScheduling.WriteWrapperScript("Plantoir-d6b-" + Guid.NewGuid().ToString("N"), _folder,
            Path.Combine(_folder, "deploy.ps1"), "ICS3U", 1, CourseDirectory, Array.Empty<string>(),
            [new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "out")),
             new CourseConfiguration.DeployDestination("netlify", "")], "acct", legs,
            [kept, null], null);
        int keptLines = 0;
        foreach (string line in File.ReadAllLines(script!))
        {
            if (line.Contains("--keep-replaced-in", StringComparison.Ordinal))
            {
                keptLines++;
                Assert.Contains("--to-folder", line);
                Assert.Contains(kept, line);
            }
        }
        Assert.Equal(2, keptLines);       // the captured line and the plain one, for the folder leg alone
    }
}

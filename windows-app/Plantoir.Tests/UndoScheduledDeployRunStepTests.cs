using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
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
}

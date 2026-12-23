using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/shared-rules.json</c> → <c>undo.stepCases</c>, every case,
/// through the REAL door and the staged swap (#899 W2b). Each case's pages are
/// made in a working folder of its own, one step is made through
/// <see cref="UndoDoor.Perform(UndoStepDraft)"/>, the case's hand edit is made,
/// and Undo is asked of the door. A file in use at a swap is a REAL holder
/// (<c>FileShare.ReadWrite</c>, no delete sharing: the read succeeds and the
/// rename is refused 32), opened just before that swap; a staging write that
/// fails is the door's seam (a real full volume needs an administrator).
/// </summary>
[Collection(SharedActivityState.Name)]   // the deploy-for-later cases set FakeScheduler's process-wide statics (#949 S6c)
public sealed class UndoStepContractTests : IDisposable
{
    private static readonly HashSet<string> KeysChecked = new(StringComparer.Ordinal)
    {
        "name", "pages", "step", "handEdit", "undo", "named", "others", "files", "phase", "fileInUseAtSwap", "stagingFailsAt", "why",
    };

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-steps-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>Every step case held open by name is one the contract still has.</summary>
    [Fact]
    public void EveryHeldStepCaseIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.UndoStepCases, Cases().Select(row => (string)row[0]));

    private static void CheckTheKeys(JsonElement stepCase)
    {
        foreach (JsonProperty key in stepCase.EnumerateObject())
            Assert.True(KeysChecked.Contains(key.Name), "a key this replay does not check: " + key.Name);
    }

    /// <summary>The keys a deploy-for-later case holds, each checked by <see cref="ReplayADeployForLater"/>.</summary>
    private static readonly HashSet<string> DeployForLaterKeys = new(StringComparer.Ordinal)
    {
        "name", "step", "undo", "jobAfterUndo", "leftApart", "undoAt", "launchd", "why",
    };

    /// <summary>
    /// A deploy-for-later case (#949 S6c, the mac's u7-9): the REAL Windows
    /// set and cancel (the sheet's and the sidebar's), ICS3U section 1, on
    /// the stand-in Task Scheduler giving back its own form of a definition,
    /// never the real one; then one Undo, and the job after it. "launchd
    /// refuses" is Task Scheduler refusing the task. A moment that has passed
    /// by the Undo is a job laid a day before now, then cancelled: the place
    /// judges the moment against the computer's own clock.
    /// </summary>
    private void ReplayADeployForLater(JsonElement stepCase)
    {
        foreach (JsonProperty key in stepCase.EnumerateObject())
            Assert.True(DeployForLaterKeys.Contains(key.Name), "a key this replay does not check: " + key.Name);
        string kind = stepCase.GetProperty("step").GetString()!;
        bool afterTheMoment = stepCase.TryGetProperty("undoAt", out JsonElement undoAt) && undoAt.GetString() == "afterTheMoment";
        if (stepCase.TryGetProperty("undoAt", out _)) Assert.True(afterTheMoment, "an undoAt this replay does not know");
        bool refused = stepCase.TryGetProperty("launchd", out JsonElement launchd) && launchd.GetString() == "refusesAtMake";
        if (stepCase.TryGetProperty("launchd", out _)) Assert.True(refused, "a launchd this replay does not know");
        bool leftApart = stepCase.TryGetProperty("leftApart", out JsonElement apart) && apart.GetBoolean();

        string folder = Path.Combine(_root, "wf");
        string listFolder = Path.Combine(_root, "state", "undo");
        using var scheduler = new FakeScheduler(_root);
        scheduler.Normalises = UndoDeployLaterStepTests.AsTaskSchedulerGivesItBack;
        string program = Path.Combine(_root, "Plantoir.exe");
        File.WriteAllBytes(program, []);
        TaskScheduling.RunnerExecutableForTests = program;
        TaskScheduling.ForgetTheList();
        WindowsActionsOnTheMacFixture.Lay(folder, WindowsActionsOnTheMacFixture.Recorded("scheduleDeploy"));
        var list = new UndoForThisProcess(listFolder, null);
        string taskName = TaskScheduling.NameFor("ICS3U", 1, folder);
        string target = UndoScheduledDeployPlaces.Family + taskName;
        DateTime Ahead(int days) => DateTime.Now.Date.AddDays(days).AddHours(6).AddMinutes(30);
        string? Set(DateTime when, string action = TaskScheduling.SetActionKey) => TaskScheduling.ScheduleDeployAsAStep(folder, "ICS3U", 1, when, [],
            new UndoActionStep(new UndoStepMaker("sheet", action), folder, "ICS3U", 1, undo: list));
        string? Cancel() => TaskScheduling.CancelScheduledDeployAsAStep(folder, "ICS3U", 1,
            new UndoActionStep(new UndoStepMaker("menu", "cancelScheduledDeploy"), folder, "ICS3U", 1, undo: list));
        string? Held()
        {
            UndoExternalReading reading = new UndoScheduledDeployPlaces().Read(target);
            Assert.False(reading.CannotTell, $"{target} cannot be told");
            return reading.Value?.Spelled();
        }

        string? before = null;
        if (kind == "scheduleDeploy")
        {
            if (refused) scheduler.RefusesToCreate.Add(taskName);
            string? problem = Set(Ahead(3));
            Assert.True(refused == (problem is not null), problem ?? "set");
        }
        else if (kind == "scheduleDeployReplacing")
        {
            Assert.Null(Set(Ahead(3)));
            before = Held();
            Assert.Null(Set(Ahead(5), TaskScheduling.ChangeActionKey));
        }
        else
        {
            if (afterTheMoment)
            {
                string laid = scheduler.AddNew(folder, "ICS3U", 1, DateTimeOffset.Now.AddDays(-1));
                scheduler.Definitions[laid] = UndoDeployLaterStepTests.AsTaskSchedulerGivesItBack(laid,
                    TaskScheduling.TaskXml(program, laid, DateTime.Now.AddDays(-1)));
                TaskScheduling.ForgetTheList();
            }
            else
            {
                Assert.Null(Set(Ahead(3)));
            }
            before = Held();
            Assert.NotNull(before);
            Assert.Null(Cancel());
            Assert.Null(Held());
        }

        List<JsonObject> steps = WindowsActionsOnTheMacFixture.AppliedBegins(listFolder);
        if (refused)
        {
            Assert.Empty(steps);
        }
        else
        {
            JsonObject step = steps[^1]["step"]!.AsObject();
            Assert.Equal(kind == "scheduleDeployReplacing" ? TaskScheduling.ChangeActionKey : kind, (string?)step["action"]!["key"]);
            JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
            Assert.Equal(UndoOp.External, (string?)op["kind"]);
            Assert.Equal(target, (string?)op["target"]);
            // A replace's op goes from the earlier job, never from not set.
            Assert.Equal(kind != "scheduleDeploy", op["before"] is not null);
            Assert.Equal(kind != "cancelScheduledDeploy", op["after"] is not null);
        }

        UndoOutcome outcome = list.Door().Undo();
        Assert.Equal(stepCase.GetProperty("undo").GetString(), outcome.Word);
        if (leftApart) Assert.Equal(new[] { target }, outcome.LeftApart);
        else Assert.Empty(outcome.LeftApart);

        string jobAfterUndo = stepCase.GetProperty("jobAfterUndo").GetString()!;
        if (jobAfterUndo == "notSet")
        {
            Assert.Null(Held());
            Assert.False(File.Exists(TaskScheduling.JobPath(taskName)), "the job file is left");
            Assert.Empty(scheduler.Tasks);
        }
        else
        {
            Assert.True(jobAfterUndo is "set" or "earlier", "a jobAfterUndo this replay does not know: " + jobAfterUndo);
            // Byte for byte as it stood before the step.
            Assert.Equal(before, Held());
        }
    }

    public static IEnumerable<object[]> Cases() =>
        UndoContract.Undo.GetProperty("stepCases").EnumerateArray()
            .Select(stepCase => new object[] { stepCase.GetProperty("name").GetString()! });

    [Fact]
    public void TheContractHoldsTheStepCases()
    {
        // 5 when W2b was written (U1's 3 and U2a's 2); a count that falls is a contract change to read.
        Assert.True(UndoContract.Undo.GetProperty("stepCases").GetArrayLength() >= 5);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryStepCase(string name)
    {
        JsonElement stepCase = UndoContract.Undo.GetProperty("stepCases").EnumerateArray()
            .Single(candidate => candidate.GetProperty("name").GetString() == name);
        if (NamedGapLedger.Holding(NamedGapLedger.UndoStepCases, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => CheckTheKeys(stepCase), "a key this replay does not check");
            return;
        }
        // #949 S1: Back Up Now's row is replayed by UndoBackUpNowIsNotAStepTests.
        if (stepCase.TryGetProperty("step", out JsonElement passedOver) && passedOver.GetString() == "backUpNow") return;
        // #949 S6c: a deploy for later set, set again or cancelled, through
        // Windows' own step on the stand-in Task Scheduler.
        if (passedOver.ValueKind == JsonValueKind.String
            && passedOver.GetString() is "scheduleDeploy" or "scheduleDeployReplacing" or "cancelScheduledDeploy")
        {
            ReplayADeployForLater(stepCase);
            return;
        }
        CheckTheKeys(stepCase);

        string folder = Path.Combine(_root, "wf");
        string journalFolder = Path.Combine(_root, "undo");
        Directory.CreateDirectory(Path.Combine(folder, "courses", ".internal"));
        var clock = new UndoTestClock(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
        var journal = new UndoJournal(journalFolder, clock, process => process is not null && process.Pid == Environment.ProcessId,
                                      step => UndoJournalChecks.FolderIsReachable(step, clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

        int pages = stepCase.GetProperty("pages").GetInt32();
        string kind = stepCase.TryGetProperty("step", out JsonElement stepKind) ? stepKind.GetString()! : "oneLine";
        Assert.True(kind is "oneLine" or "twoLines", "a step this replay does not know: " + kind);
        var paths = new List<string>();
        var changes = new List<UndoFileChange>();
        for (int number = 1; number <= pages; number++)
        {
            string path = $"courses/TST1O/Section 1/Classes/Page {number}.md";
            string before = kind == "twoLines"
                ? $"---\ntitle: Page {number}\ndraft: true\n---\nBody.\n"
                : $"---\ntitle: Page {number}\npublish: false\n---\nBody.\n";
            string after = kind == "twoLines"
                ? $"---\ntitle: Page {number}\npublish: false\n---\nBody.\n"
                : JournaledSetting.SettingEntry("publish", "publish: true", before)!;
            Write(folder, path, before);
            changes.Add(new UndoFileChange(path, Encoding.UTF8.GetBytes(before), Encoding.UTF8.GetBytes(after)));
            paths.Add(path);
            if (kind == "twoLines")
            {
                // The step is two line ops on each page (stepCases: "two editLine ops").
                Assert.Equal(2, UndoLineOps.ForAFile(path, changes[^1].Before, changes[^1].After)
                    .Count(op => (string?)op!["kind"] == UndoOp.EditLine));
            }
        }
        var door = new UndoDoor(journal);
        UndoOutcome made = door.Perform(new UndoStepDraft
        {
            ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = folder, Course = "TST1O", Section = 1, Holds = "section",
            Changes = changes,
        });
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);

        string handEdit = stepCase.GetProperty("handEdit").GetString()!;
        int[] edited = handEdit switch
        {
            "none" => [],
            "line of page 2" => [2],
            "lines of pages 1 and 3" => [1, 3],
            "front matter of page 2 removed" => [],
            _ => throw new InvalidOperationException("a hand edit this replay does not know: " + handEdit),
        };
        foreach (int page in edited)
            Write(folder, paths[page - 1], UndoTraceEdits.HandEdit("sameLine", Read(folder, paths[page - 1]))!);
        if (handEdit == "front matter of page 2 removed") Write(folder, paths[1], "Body.\n");

        var snapshot = paths.Select(path => UndoCheck.Sha(File.ReadAllBytes(Full(folder, path)))).ToList();
        int? inUseAt = stepCase.TryGetProperty("fileInUseAtSwap", out JsonElement inUse) ? inUse.GetInt32() : null;
        int? stagingFailsAt = stepCase.TryGetProperty("stagingFailsAt", out JsonElement failing) ? failing.GetInt32() : null;
        FileStream? holder = null;
        UndoOutcome outcome;
        try
        {
            var seams = new UndoSeams
            {
                // A real holder that shares reading and writing but not delete,
                // as Word and many editors do: the re-read succeeds, the rename is refused.
                BeforeEachSwap = (index, fullPath) =>
                {
                    if (index == inUseAt) holder ??= new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                },
                StagingWriteFailsAt = index => index == stagingFailsAt,
            };
            outcome = new UndoDoor(journal, seams: seams).Undo();
        }
        finally
        {
            holder?.Dispose();
        }

        Assert.Equal(stepCase.GetProperty("undo").GetString(), outcome.Word);
        if (stepCase.TryGetProperty("named", out JsonElement named))
        {
            int page = int.Parse(named.GetString()!["page ".Length..], System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(paths[page - 1], outcome.Refusal?.Path);
            Assert.Equal(stepCase.GetProperty("others").GetInt32(), outcome.Refusal?.Others);
        }
        var now = paths.Select(path => UndoCheck.Sha(File.ReadAllBytes(Full(folder, path)))).ToList();
        switch (stepCase.GetProperty("files").GetString())
        {
            case "unchanged": Assert.Equal(snapshot, now); break;
            case "changed": Assert.NotEqual(snapshot, now); break;
            default: Assert.Fail("a files value this replay does not know"); break;
        }
        if (stepCase.TryGetProperty("phase", out JsonElement phase))
        {
            UndoReading reading = journal.Read();
            Assert.True(reading.IsFresh);
            Assert.Equal(phase.GetString(), UndoContract.Spelled(reading.Folded.Steps[made.Seq!.Value].State));
        }
        Assert.Empty(StagedFilesUnder(folder));
    }

    /// <summary>Every staged name anywhere in the working folder (<c>undoJournal.stagedFiles</c>): none may be left by any case.</summary>
    internal static IReadOnlyList<string> StagedFilesUnder(string folder) =>
        Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path).Contains(UndoSwap.StagedMarker, StringComparison.Ordinal)).ToList();

    private static string Full(string folder, string relative) => Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));

    private static void Write(string folder, string relative, string text)
    {
        string path = Full(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
    }

    private static string Read(string folder, string relative) => UndoCheck.DecodeStrictly(File.ReadAllBytes(Full(folder, relative)))!;
}

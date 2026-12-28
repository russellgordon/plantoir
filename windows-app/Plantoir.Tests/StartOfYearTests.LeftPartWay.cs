using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1068, drawing 26b (the mac's <c>StartOfYearLeftPartWayTests</c>): Go
/// stopped with some of the pages hidden is its own outcome
/// (<see cref="StartOfYearOutcome.LeftPartWay"/>), and its three buttons do
/// what they say. <c>startOfYear.leftPartWayCases</c> run from the JSON as
/// <c>howToRunALeftPartWayCase</c> says, laid out on <c>startOfYear.cases[0]</c>.
/// </summary>
public partial class StartOfYearTests
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Every key of a case this replay knows; any other fails it.</summary>
    private static readonly HashSet<string> LeftPartWayKeysChecked = ["name", "door", "expect", "expectInDraft", "then", "expectInDraftAfter", "why"];

    /// <summary>Every key of a case's <c>door</c> this replay knows.</summary>
    private static readonly HashSet<string> DoorKeysChecked = ["fileInUseAtSwap", "putBackFailsAt", "everythingStaysInUse"];

    private string ListFolder => Path.Combine(_folder, "state", "undo");
    private UndoForThisProcess? _list;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The trail this test writes, read back; the shared scratch trail is put back after.</summary>
    private static string TrailWhile(Action act)
    {
        string trail = Path.Combine(Path.GetTempPath(), "plantoir-tests", "soy-trail-" + Guid.NewGuid().ToString("N") + ".txt");
        Directory.CreateDirectory(Path.GetDirectoryName(trail)!);
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            act();
            return File.Exists(trail) ? File.ReadAllText(trail) : "";
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
            try { File.Delete(trail); } catch { }
        }
    }

    /// <summary>The app's Go on the plain year, with the door made to fail; the Undo list it wrote on is <see cref="_list"/>.</summary>
    private StartOfYearOutcome GoWithTheDoor(EverythingStaysInUse door, string? copyAlreadySaved = null, UndoForThisProcess? list = null,
                                             string? copyToReplace = null)
    {
        Directory.CreateDirectory(ListFolder);
        _list = list ?? new UndoForThisProcess(ListFolder, null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher(), undo: new UndoHistory())
        {
            Surface = AssistSurface.Menu,
            Patience = EverythingStaysInUse.Brief,
            UndoList = _list,
            UndoSeams = door.Seams,
        };
        return workspace.PrepareForStartOfYear(Code, 1, workspace.PlanStartOfYear(Code, 1).Code,
            StartOfYearAskedFrom.TheApp, new BackupOccasion.BeforeAnAction(), copyAlreadySaved, copyToReplace);
    }

    /// <summary>Get Ready stopped by a page that is itself read-only says so and how to put it right (ruling 216).</summary>
    [Fact]
    public void AReadOnlyPageSaysHowToPutItRight()
    {
        LayOut(ThePlainYear);
        string page = PlannedPagesVisibleNow().First();
        if (!Path.IsPathRooted(page)) page = Path.Combine(_folder, page);
        File.SetAttributes(page, File.GetAttributes(page) | FileAttributes.ReadOnly);
        StartOfYearOutcome outcome;
        try { outcome = GoWithTheDoor(new EverythingStaysInUse(null, null)); }
        finally { File.SetAttributes(page, File.GetAttributes(page) & ~FileAttributes.ReadOnly); }

        SaveThatStopped notSaved = Assert.IsType<SaveThatStopped>(outcome.SaveStopped);
        Assert.Equal(AssistWording.RollOverPageReadOnlyOnWindows(Path.GetFileNameWithoutExtension(page)), notSaved.HowToPutItRight);
        Assert.True(GoWithTheDoor(new EverythingStaysInUse(null, null), outcome.CopyForTryAgain).Changed);
    }

    /// <summary>
    /// Get Ready refused because another change was still being made, as often as
    /// the contract says, hands Try Again its copy to replace, never to use: the
    /// one it saved does not hold the other change. One copy is left, which no
    /// limit of five would ever clear. MUST FAIL with the first used, or left.
    /// </summary>
    [Fact]
    public void OneCopyBelongsToGetReadyHoweverOftenItIsRefused()
    {
        (int times, bool theFirstOne) = SaveThatStoppedTests.RefusalsBy("anotherChange").MaxBy(refusal => refusal.Times);
        Assert.Equal(2, times);
        string backups = CourseArchiver.BackupsDirectory(Path.Combine(_folder, "courses"), Code);
        string? first = null;
        string? toReplace = null;
        LayOut(ThePlainYear);
        Directory.CreateDirectory(ListFolder);
        var list = new UndoForThisProcess(ListFolder, null);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            for (int attempt = 1; attempt <= times; attempt++)
            {
                StartOfYearOutcome outcome = GoWithTheDoor(new EverythingStaysInUse(null, null), list: list, copyToReplace: toReplace);
                Assert.True(Assert.IsType<SaveThatStopped>(outcome.SaveStopped).IsForAnotherChange);
                Assert.Null(outcome.BackupStopped);   // its copy was saved
                Assert.Null(outcome.CopyForTryAgain);
                toReplace = outcome.CopyToReplace;
                Assert.Equal(toReplace, Assert.Single(Directory.GetFiles(backups, "*.zip")));
                first ??= toReplace;
            }
        }
        StartOfYearOutcome again = GoWithTheDoor(new EverythingStaysInUse(null, null), list: list, copyToReplace: toReplace);
        Assert.True(again.Changed);
        Assert.Equal(theFirstOne, Assert.Single(Directory.GetFiles(backups, "*.zip")) == first);
    }

    /// <summary>
    /// Get Ready refused because another change was still being made, which then
    /// finished and changed the section: Try Again shows the list again, and that
    /// list still knows the copy to replace, so its Go leaves one copy, the new
    /// one. MUST FAIL with the list shown again forgetting it: both copies are left.
    /// </summary>
    [Fact]
    public void TheListShownAgainStillKnowsTheCopyToReplace()
    {
        LayOut(ThePlainYear);
        string backups = CourseArchiver.BackupsDirectory(Path.Combine(_folder, "courses"), Code);
        Directory.CreateDirectory(ListFolder);
        var undoList = new UndoForThisProcess(ListFolder, null);
        StartOfYearListShown shown = StartOfYearListShown.FromTheMenu;
        Assert.Null(shown.Notice);
        StartOfYearProposal proposal = Workspace().PlanStartOfYear(Code, 1);
        StartOfYearOutcome refused;
        using (UndoLock.Take(undoList.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refused = GoWithTheDoor(new EverythingStaysInUse(null, null), list: undoList, copyToReplace: shown.CopyToReplace);
        Assert.True(Assert.IsType<SaveThatStopped>(refused.SaveStopped).IsForAnotherChange);
        string first = Assert.Single(Directory.GetFiles(backups, "*.zip"));
        Assert.Equal(first, refused.CopyToReplace);

        File.AppendAllText(PlannedPagesVisibleNow().First(), "\nA line the other change added.\n");
        Assert.True(Workspace().StartOfYearHasChangedSince(proposal));   // what Try Again asks
        shown = shown.Again(refused.CopyToReplace);
        Assert.Equal(StartOfYearWording.ChangedSinceShown, shown.Notice);

        StartOfYearOutcome made = GoWithTheDoor(new EverythingStaysInUse(null, null), list: undoList, copyToReplace: shown.CopyToReplace);
        Assert.True(made.Changed);
        string left = Assert.Single(Directory.GetFiles(backups, "*.zip"));
        Assert.NotEqual(first, left);
        Assert.Equal(left, made.BackupPath);
    }

    private static JsonNode ThePlainYear =>
        StartOfYearRule["cases"]!.AsArray().First(x => x!["name"]!.ToString() == "the plain year")!;

    /// <summary>Of the plan's pages that were visible before Go, how many read HIDDEN for section 1 now.</summary>
    private static int InDraftNow(List<string> visibleBefore)
    {
        int inDraft = 0;
        foreach (string full in visibleBefore)
            if (PageFrontmatter.IsDraft(File.ReadAllText(full), 1)) inDraft++;
        return inDraft;
    }

    private List<string> PlannedPagesVisibleNow()
    {
        var visible = new List<string>();
        foreach (var draft in Workspace().PlanStartOfYear(Code, 1).Plan.Drafts)
            if (!PageFrontmatter.IsDraft(File.ReadAllText(draft.Page.Id), 1)) visible.Add(draft.Page.Id);
        return visible;
    }

    /// <summary>Every page of the course, with its bytes: the copies in Backups and the timetable's folder are not pages.</summary>
    private SortedDictionary<string, string> EveryPageNow()
    {
        var pages = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(_folder, "courses", Code), "*.md", SearchOption.AllDirectories))
            pages[file] = Convert.ToBase64String(File.ReadAllBytes(file));
        return pages;
    }

    private List<UndoFoldedStep> StepsNow() => [.. _list!.Journal.Read().Folded.Steps.Values];

    [Fact]
    public async Task LeftPartWayCasesAsTheContractSays()
    {
        var cases = StartOfYearRule["leftPartWayCases"]!.AsArray();
        Assert.Equal(5, cases.Count);
        foreach (JsonNode? node in cases)
        {
            JsonObject stopCase = node!.AsObject();
            string name = stopCase["name"]!.ToString();
            foreach (var (key, _) in stopCase) Assert.True(LeftPartWayKeysChecked.Contains(key), $"{name}: a key this replay does not check: {key}");
            JsonObject door = stopCase["door"]!.AsObject();
            foreach (var (key, _) in door) Assert.True(DoorKeysChecked.Contains(key), $"{name}: a door key this replay does not check: {key}");

            if (Directory.Exists(ListFolder)) Directory.Delete(ListFolder, recursive: true);
            LayOut(ThePlainYear);
            List<string> visibleBefore = PlannedPagesVisibleNow();
            Assert.NotEmpty(visibleBefore);
            SortedDictionary<string, string> pagesBefore = EveryPageNow();
            using var inUse = new EverythingStaysInUse(door["fileInUseAtSwap"]?.GetValue<int>(), door["putBackFailsAt"]?.GetValue<int>(),
                                                       door["everythingStaysInUse"]?.GetValue<bool>() ?? false);
            StartOfYearOutcome outcome = null!;
            string trail = TrailWhile(() => outcome = GoWithTheDoor(inUse));

            Assert.True(InDraftNow(visibleBefore) == stopCase["expectInDraft"]!.GetValue<int>(), $"{name}: pages hidden");
            Assert.False(outcome.Changed, name);
            if (stopCase["expect"]!.ToString() == "saveStopped")
            {
                Assert.Null(outcome.LeftPartWay);
                SaveThatStopped notSaved = outcome.SaveStopped ?? throw new Xunit.Sdk.XunitException($"{name}: not its own outcome: {outcome.Message}");
                Assert.Equal($"{Code} Section 1 was not made ready for the start of the year.", notSaved.Title);
                Assert.Equal(notSaved.AsSentences, outcome.Message);
                Assert.Equal(pagesBefore, EveryPageNow());
                Assert.Contains("nothing was changed (writeFailed)", trail, StringComparison.Ordinal);
                Assert.DoesNotContain("stopped part way", trail, StringComparison.Ordinal);
                Assert.Null(stopCase["then"]);
                // Try Again, the page let go: made ready, with the copy the stopped Go saved.
                inUse.LetGo();
                StartOfYearOutcome again = GoWithTheDoor(inUse, outcome.CopyForTryAgain);
                Assert.True(again.Changed, $"{name}: {again.Message}");
                Assert.Equal(outcome.CopyForTryAgain, again.BackupPath);
                continue;
            }

            Assert.Equal("leftPartWay", stopCase["expect"]!.ToString());
            Assert.Null(outcome.SaveStopped);
            ChangeLeftPartWay left = outcome.LeftPartWay ?? throw new Xunit.Sdk.XunitException($"{name}: not its own outcome: {outcome.Message}");
            Assert.Equal($"{Code} Section 1 is only partly ready for the start of the year.", left.Title);
            Assert.Equal(new[] { new FactsQuestionRow(ChangeLeftPartWay.DoneLabel, "1 page"), new FactsQuestionRow(ChangeLeftPartWay.StillToDoLabel, "2 pages"),
                                 new FactsQuestionRow(ChangeLeftPartWay.LikelyCause, ChangeLeftPartWay.DriveOrAnotherProgram) }, left.AsQuestion.Rows);
            Assert.Contains(ActivityTrail.StartOfYearStoppedPartWayLine("from the app", Path.GetFileName(outcome.BackupPath!)), trail, StringComparison.Ordinal);
            Assert.DoesNotContain("nothing was changed", trail, StringComparison.Ordinal);

            inUse.LetGo();
            var waiting = new ChangesLeftPartWay();
            switch (stopCase["then"]!.ToString())
            {
                case "notNow":
                    waiting.NotNow(left);
                    Assert.NotNull(waiting.ChangeOf(_folder, Code, 1));
                    Assert.Single(StepsNow(), step => step.IsInFlight);
                    break;
                case "putEverythingBack":
                    Assert.Null(await waiting.PutEverythingBack(left));
                    Assert.Equal(pagesBefore, EveryPageNow());
                    Assert.DoesNotContain(StepsNow(), step => step.IsOnTheList);
                    break;
                case "finish":
                    Assert.Null(await waiting.Finish(left));
                    Assert.Equal(UndoStepState.Done, Assert.Single(StepsNow(), step => step.IsOnTheList).State);
                    Assert.Equal(stopCase["expectInDraftAfter"]!.GetValue<int>(), InDraftNow(visibleBefore));
                    Assert.Equal(UndoOutcomeKind.Undone, _list!.Door().Undo().Kind);
                    Assert.Equal(pagesBefore, EveryPageNow());
                    waiting.ForgetAll();
                    continue;
                default:
                    Assert.Fail($"{name}: a then this replay does not know");
                    break;
            }
            Assert.True(InDraftNow(visibleBefore) == stopCase["expectInDraftAfter"]!.GetValue<int>(), $"{name}: pages hidden afterwards");
            waiting.ForgetAll();
        }
    }

    /// <summary>
    /// The list cannot be read again once the step has stopped part way, and
    /// "Nothing was changed." is still never said.
    /// </summary>
    [Fact]
    public void AListThatCannotBeReadIsNeverNothingWasChanged()
    {
        LayOut(ThePlainYear);
        List<string> visibleBefore = PlannedPagesVisibleNow();
        var heldLists = new List<FileStream>();
        try
        {
            using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0, asThePutBackFails: () =>
            {
                foreach (string segment in Directory.GetFiles(ListFolder, "journal-*.jsonl"))
                    heldLists.Add(new FileStream(segment, FileMode.Open, FileAccess.ReadWrite, FileShare.None));
            });
            StartOfYearOutcome outcome = null!;
            string trail = TrailWhile(() => outcome = GoWithTheDoor(inUse));
            Assert.NotEmpty(heldLists);
            Assert.Equal(1, InDraftNow(visibleBefore));
            Assert.False(outcome.Changed);
            Assert.Null(outcome.SaveStopped);
            Assert.StartsWith($"{Code} Section 1 is only partly ready for the start of the year.", outcome.Message);
            Assert.DoesNotContain("nothing was changed", outcome.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("nothing was changed", trail, StringComparison.OrdinalIgnoreCase);
        }
        finally { foreach (FileStream held in heldLists) held.Dispose(); }
    }

    /// <summary>Not Now, then Get Ready pressed again and it goes in: nothing of it is taken back by a try.</summary>
    [Fact]
    public async Task ASecondGetReadyIsNeverTakenBack()
    {
        LayOut(ThePlainYear);
        List<string> visibleBefore = PlannedPagesVisibleNow();
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(GoWithTheDoor(inUse).LeftPartWay);
        Assert.Equal(1, InDraftNow(visibleBefore));
        var waiting = new ChangesLeftPartWay();
        try
        {
            waiting.NotNow(left);
            inUse.LetGo();
            StartOfYearOutcome again = GoWithTheDoor(new EverythingStaysInUse(null, null), list: _list);
            Assert.True(again.Changed, again.Message);
            Assert.Equal(visibleBefore.Count, InDraftNow(visibleBefore));
            Assert.Null(await waiting.PutEverythingBack(left));
            Assert.Equal(visibleBefore.Count, InDraftNow(visibleBefore));
            Assert.Equal(UndoStepState.Done, Assert.Single(StepsNow(), step => step.IsOnTheList).State);
            Assert.Null(waiting.ChangeOf(_folder, Code, 1));
        }
        finally { waiting.ForgetAll(); }
    }

    /// <summary>The line names the backup, for whoever reads the record, and counts no kept file (#1068).</summary>
    [Fact]
    public void TheStoppedPartWayLineNamesTheBackup()
    {
        string line = ActivityTrail.StartOfYearStoppedPartWayLine("from the app", "TEST_backup_x.zip");
        Assert.StartsWith("stopped part way getting ready for the start of the year from the app — some pages were hidden", line);
        Assert.EndsWith("backup TEST_backup_x.zip", line);
        Assert.DoesNotContain("offered", line);
        Assert.DoesNotContain("kept beside", line);
    }
}

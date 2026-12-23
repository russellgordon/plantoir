using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-35 (the Windows copy of the mac's U4d-6b, <c>UndoObsidianHoldTests.swift</c>):
/// an Undo or Redo that moves or takes away a course's folder asks about
/// Obsidian first. <see cref="UndoObsidianHold"/> answers for a step and a
/// direction, its words are the contract's (<c>undo.wording</c>, read by key),
/// and its sequence is the rename's: quit, act, repoint, reopen, with stand-ins
/// for Obsidian. The question is only ever about the step the menu named (the
/// u7-14c review's MEDIUM 1 on the mac): given from the start, judged again
/// after the yes, before Obsidian is quit.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoObsidianHoldTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-899-win-35-");
    private readonly List<UndoTrailLine> _trail = [];
    private readonly List<string> _calls = [];
    private bool _stillRunning;

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string OldPlace => UndoDoor.FullPath(Folder, "courses/ICS3U");
    private string NewPlace => UndoDoor.FullPath(Folder, "courses/ICS4U");
    private string OtherCourse => UndoDoor.FullPath(Folder, "courses/MPM2D");
    private string Landed => UndoDoor.FullPath(Folder, "courses/HIST1O");
    private string Courses => UndoDoor.FullPath(Folder, "courses");

    /// <summary>Stand-ins for Obsidian that write down what they were asked, in order.</summary>
    private UndoObsidianHold.ObsidianCalls Fakes => new(
        Quit: () => { _calls.Add("quit"); return Task.CompletedTask; },
        StillRunning: () => _stillRunning,
        Repoint: (from, to) => _calls.Add("repoint " + from + " -> " + to),
        Reopen: paths => { _calls.Add("reopen " + string.Join(" | ", paths)); return Task.CompletedTask; });

    // ---- Initializer ---------------------------------------------------------------

    public UndoObsidianHoldTests()
    {
        Directory.CreateDirectory(Courses);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: steps ----------------------------------------------------------

    /// <summary>Rename Course's recorded step: the course folder's move, then <c>course_code</c> at the new place.</summary>
    private static UndoStep RenameCourseStep() => new()
    {
        Seq = 7,
        Readable = true,
        ActionKey = "renameCourse",
        Ops =
        [
            new UndoOp { Kind = UndoOp.Move, Readable = true, From = "courses/ICS3U", To = "courses/ICS4U" },
            new UndoOp { Kind = UndoOp.EditLine, Readable = true, Path = "courses/ICS4U/course_config.json", Key = "course_code" },
        ],
    };

    /// <summary>A step that lands a whole course: one <c>createTree</c> at its place.</summary>
    private static UndoStep LandingStep(string action, string at = "courses/HIST1O") => new()
    {
        Seq = 8,
        Readable = true,
        ActionKey = action,
        Ops = [new UndoOp { Kind = UndoOp.CreateTree, Readable = true, Path = at }],
    };

    /// <summary>A Rename Folder step: a folder inside a course moves.</summary>
    private static UndoStep RenameFolderStep() => new()
    {
        Seq = 9,
        Readable = true,
        ActionKey = "renameFolder",
        Ops = [new UndoOp { Kind = UndoOp.Move, Readable = true, From = "courses/ICS3U/Activities", To = "courses/ICS3U/Tasks" }],
    };

    private UndoObsidianHold.Request? Answer(UndoStep step, UndoObsidianHold.Direction direction, params string[] open) =>
        UndoObsidianHold.Answer(step, direction, Folder, open);

    // ---- Functions: 1. Rename Course, both directions ------------------------------

    [Fact]
    public void UndoRenameCourseWithTheCourseOpenAsksTheRenamesUndoQuestion()
    {
        UndoObsidianHold.Request? request = Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo, NewPlace, OtherCourse);
        Assert.NotNull(request);
        Assert.Equal(UndoObsidianHold.Question.UndoRenameCourse, request!.Question);
        Assert.Equal(NewPlace, request.From);
        Assert.Equal(OldPlace, request.MovedTo);
        Assert.Equal(7, request.Seq);
        Assert.Equal("ICS4U", request.CourseFolderName);
        Assert.Equal(new[] { NewPlace, OtherCourse }, request.OpenVaultPaths);
    }

    [Fact]
    public void RedoRenameCourseWithTheCourseOpenAsksTheForwardRenamesQuestion()
    {
        UndoObsidianHold.Request? request = Answer(RenameCourseStep(), UndoObsidianHold.Direction.Redo, OldPlace);
        Assert.NotNull(request);
        Assert.Equal(UndoObsidianHold.Question.RedoRenameCourse, request!.Question);
        Assert.Equal(OldPlace, request.From);
        Assert.Equal(NewPlace, request.MovedTo);
    }

    [Fact]
    public void AVaultOpenOnAFolderInsideTheCourseAsks()
    {
        string inside = UndoDoor.FullPath(Folder, "courses/ICS4U/section1");
        Assert.NotNull(Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo, inside));
        Assert.NotNull(Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo, inside.ToUpperInvariant().Replace('\\', '/')));
    }

    // ---- Functions: 2. Nothing asked ------------------------------------------------

    [Fact]
    public void NoVaultOpenAsksNothing()
    {
        Assert.Null(Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo));
        Assert.Null(Answer(LandingStep("newCourse"), UndoObsidianHold.Direction.Undo));
    }

    [Fact]
    public void OnlyAnotherCoursesVaultOpenAsksNothing()
    {
        string startsTheSame = UndoDoor.FullPath(Folder, "courses/ICS4U 2");
        Assert.Null(Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo, OtherCourse, startsTheSame, OldPlace + "x"));
    }

    [Fact]
    public void AVaultHoldingTheWholeCoursesFolderAsksNothing()
    {
        Assert.Null(Answer(RenameCourseStep(), UndoObsidianHold.Direction.Undo, Courses, Folder));
        Assert.Null(Answer(LandingStep("newCourse"), UndoObsidianHold.Direction.Undo, Courses));
    }

    // ---- Functions: 3. A course taken out ------------------------------------------

    [Fact]
    public void UndoNewCourseWithItsVaultOpenAsksTheNewCourseQuestion()
    {
        UndoObsidianHold.Request? request = Answer(LandingStep("newCourse"), UndoObsidianHold.Direction.Undo, Landed);
        Assert.NotNull(request);
        Assert.Equal(UndoObsidianHold.Question.UndoNewCourse, request!.Question);
        Assert.Equal(Landed, request.From);
        Assert.True(request.TakenOut);
    }

    [Fact]
    public void RedoNewCourseAsksNothing()
    {
        Assert.Null(Answer(LandingStep("newCourse"), UndoObsidianHold.Direction.Redo, Landed));
    }

    [Fact]
    public void EachActionThatLandsACourseNamesItsOwnQuestion()
    {
        var kinds = new (string Action, UndoObsidianHold.Question Question)[]
        {
            ("newCourse", UndoObsidianHold.Question.UndoNewCourse),
            ("installExampleCourse", UndoObsidianHold.Question.UndoInstallExampleCourse),
            ("importForReference", UndoObsidianHold.Question.UndoImportForReference),
            ("keepACopyForReference", UndoObsidianHold.Question.UndoKeepACopyForReference),
            ("restoreFromArchive", UndoObsidianHold.Question.UndoRestoreFromArchive),
            ("restoreFromBackup", UndoObsidianHold.Question.UndoRestoreFromBackup),
        };
        foreach ((string action, UndoObsidianHold.Question question) in kinds)
        {
            UndoObsidianHold.Request? request = Answer(LandingStep(action), UndoObsidianHold.Direction.Undo, Landed);
            Assert.True(request is not null, action + " asks nothing");
            Assert.Equal(question, request!.Question);
            Assert.True(request.TakenOut, action);
        }
    }

    /// <summary>
    /// Round 41 number 2 and Round 42 number 14: an Undo of a restore that
    /// takes the course's folder away says its own menu name in both
    /// sentences, from the step to the words; its Redo asks nothing.
    /// </summary>
    [Theory]
    [InlineData("restoreFromArchive", "Restore from Archive", "undoRestoreFromArchive")]
    [InlineData("restoreFromBackup", "Restore from Backup", "undoRestoreFromBackup")]
    public void UndoOfARestoreSaysItsOwnNameInBothSentences(string action, string menuName, string keyStart)
    {
        UndoObsidianHold.Request? request = Answer(LandingStep(action), UndoObsidianHold.Direction.Undo, Landed);
        Assert.NotNull(request);
        Assert.True(request!.TakenOut);
        string asked = UndoObsidianHold.QuestionText(request);
        string stillOpen = UndoObsidianHold.DidNotCloseText(request.Question);
        Assert.Equal("Undo " + menuName + " removes this course’s folder, which is currently open in Obsidian.\n\n"
                     + "To ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. "
                     + "Proceed, closing Obsidian for you?", asked);
        Assert.Equal("Plantoir did not undo " + menuName + ", because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.", stillOpen);
        var wording = ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!;
        Assert.Equal(wording[keyStart + "ObsidianQuestion"]!.GetValue<string>(), asked);
        Assert.Equal(wording[keyStart + "ObsidianDidNotClose"]!.GetValue<string>(), stillOpen);
        Assert.Null(Answer(LandingStep(action), UndoObsidianHold.Direction.Redo, Landed));
    }

    [Fact]
    public void AFolderMadeInsideACourseAsksNothing()
    {
        Assert.Null(Answer(LandingStep("addFolder", "courses/HIST1O/Unit 2"), UndoObsidianHold.Direction.Undo, Landed));
    }

    // ---- Functions: 4. A folder inside a course moves ------------------------------

    [Fact]
    public void RenameFolderAsksNothingWhateverIsOpen()
    {
        string inside = UndoDoor.FullPath(Folder, "courses/ICS3U/Activities");
        Assert.Null(Answer(RenameFolderStep(), UndoObsidianHold.Direction.Undo, OldPlace, inside, OtherCourse));
        Assert.Null(Answer(RenameFolderStep(), UndoObsidianHold.Direction.Redo, OldPlace, inside, OtherCourse));
    }

    /// <summary>The first op that asks gives the answer: an op that does not ask is passed over, not taken as the answer.</summary>
    [Fact]
    public void TheFirstOpThatAsksGivesTheAnswer()
    {
        UndoStep step = new()
        {
            Seq = 10,
            Readable = true,
            ActionKey = "renameCourse",
            Ops =
            [
                new UndoOp { Kind = UndoOp.Move, Readable = true, From = "courses/MPM2D", To = "courses/MPM2DE" },
                new UndoOp { Kind = UndoOp.Move, Readable = true, From = "courses/ICS3U", To = "courses/ICS4U" },
            ],
        };
        UndoObsidianHold.Request? request = Answer(step, UndoObsidianHold.Direction.Undo, NewPlace);
        Assert.NotNull(request);
        Assert.Equal(NewPlace, request!.From);
    }

    // ---- Functions: 5. The words ---------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        var wording = ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!;
        string Word(string key) => wording[key]!.GetValue<string>();
        Assert.Equal(Word("undoRenameCourseObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.UndoRenameCourse, 1));
        Assert.Equal(Word("undoNewCourseObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.UndoNewCourse, 1));
        Assert.Equal(Word("undoInstallExampleCourseObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.UndoInstallExampleCourse, 1));
        Assert.Equal(Word("undoImportForReferenceObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.UndoImportForReference, 1));
        Assert.Equal(Word("undoKeepACopyForReferenceObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.UndoKeepACopyForReference, 2));
        Assert.Equal(Word("undoObsidianHoldTitle").Replace("{course}", "HIST2O"), UndoObsidianHold.TitleText("HIST2O"));
        Assert.Equal(Word("undoObsidianHoldUndoButton"), UndoObsidianHold.ButtonText(UndoObsidianHold.Direction.Undo));
        Assert.Equal(Word("undoObsidianHoldRedoButton"), UndoObsidianHold.ButtonText(UndoObsidianHold.Direction.Redo));
    }

    [Fact]
    public void RedoRenameCourseAsksTheForwardRenamesOwnQuestionWithEachEnding()
    {
        Assert.Equal(CourseRenamer.ObsidianQuestion(1), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.RedoRenameCourse, 1));
        Assert.Equal(CourseRenamer.ObsidianQuestion(3), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.RedoRenameCourse, 3));
        Assert.NotEqual(CourseRenamer.ObsidianQuestion(1), CourseRenamer.ObsidianQuestion(3));
    }

    // ---- Functions: 6. The sequence -------------------------------------------------

    private UndoObsidianHold.Request Request(string from, string? movedTo, params string[] open) =>
        new(7, UndoObsidianHold.Question.UndoRenameCourse, from, movedTo, open);

    private Task<UndoObsidianHold.Held<bool>> Run(UndoObsidianHold.Request request, bool actWorks, bool stillNamed = true) =>
        UndoObsidianHold.ClosingObsidianAsync(request, Fakes, () => Task.FromResult(stillNamed),
            () => { _calls.Add("act"); return Task.FromResult(actWorks); }, worked => worked);

    [Fact]
    public async Task TheActRunsAfterTheQuitThenRepointThenReopenWithTheMovedVaultLast()
    {
        string inside = Path.Combine(NewPlace, "section1");
        UndoObsidianHold.Held<bool> held = await Run(Request(NewPlace, OldPlace, inside, OtherCourse, NewPlace), actWorks: true);
        Assert.Equal(UndoObsidianHold.HeldKind.ActRan, held.Kind);
        Assert.Equal(new[]
        {
            "quit",
            "act",
            "repoint " + NewPlace + " -> " + OldPlace,
            "reopen " + OtherCourse + " | " + Path.Combine(OldPlace, "section1") + " | " + OldPlace,
        }, _calls);
    }

    [Fact]
    public async Task AnActThatFailsRepointsNothingAndReopensEveryVaultWhereItWas()
    {
        UndoObsidianHold.Held<bool> held = await Run(Request(NewPlace, OldPlace, NewPlace, OtherCourse), actWorks: false);
        Assert.Equal(new[] { "quit", "act", "reopen " + NewPlace + " | " + OtherCourse }, _calls);
        Assert.Equal(UndoObsidianHold.HeldKind.ActRan, held.Kind);
        Assert.False(held.ActOutcome, "the act's own outcome does not reach the caller");
    }

    /// <summary>An act that throws reopens every vault where it was, then the error reaches the caller (Win-35 review LOW 1).</summary>
    [Fact]
    public async Task AnActThatThrowsReopensEveryVaultThenRethrows()
    {
        UndoObsidianHold.Request request = Request(NewPlace, OldPlace, NewPlace, OtherCourse);
        await Assert.ThrowsAsync<IOException>(() => UndoObsidianHold.ClosingObsidianAsync<bool>(request, Fakes, () => Task.FromResult(true),
            () => { _calls.Add("act"); throw new IOException("the door's wrapper failed"); }, worked => worked));
        Assert.Equal(new[] { "quit", "act", "reopen " + NewPlace + " | " + OtherCourse }, _calls);
    }

    [Fact]
    public async Task AFolderTakenOutLeavesItsVaultsOutOfTheReopen()
    {
        await Run(Request(Landed, null, Landed, OtherCourse, Path.Combine(Landed, "section1")), actWorks: true);
        Assert.Equal(new[] { "quit", "act", "reopen " + OtherCourse }, _calls);
    }

    [Fact]
    public async Task AFolderNotTakenOutAfterAllReopensEveryVault()
    {
        await Run(Request(Landed, null, Landed, OtherCourse), actWorks: false);
        Assert.Equal(new[] { "quit", "act", "reopen " + Landed + " | " + OtherCourse }, _calls);
    }

    /// <summary>Obsidian still running after the wait (a question of its own on screen): nothing is moved or written under it, as the rename refuses today.</summary>
    [Fact]
    public async Task AnObsidianThatDidNotCloseIsNeverActedUnder()
    {
        _stillRunning = true;
        UndoObsidianHold.Held<bool> held = await Run(Request(NewPlace, OldPlace, NewPlace), actWorks: true);
        Assert.Equal(UndoObsidianHold.HeldKind.ObsidianDidNotClose, held.Kind);
        Assert.Equal(new[] { "quit" }, _calls);
    }

    // ---- Functions: 7. Only the step the menu named --------------------------------

    /// <summary>A newer step than the one the menu named (another program's, landed while the menu was open): nothing is asked about it.</summary>
    [Fact]
    public void ANewerStepThanTheOneNamedIsNeverAskedAbout()
    {
        UndoJournal journal = TakeInTheCourse();
        long newest = journal.Offer(journal.Read()).Undo.Step!.Step.Seq;
        IReadOnlyList<string> open = [Landed];
        Assert.NotNull(UndoObsidianHold.AnswerForTheNamedStep(journal, newest, UndoObsidianHold.Direction.Undo, open));
        Assert.Null(UndoObsidianHold.AnswerForTheNamedStep(journal, newest - 1, UndoObsidianHold.Direction.Undo, open));
        Assert.True(UndoObsidianHold.IsStillTheNamedStep(journal, newest, UndoObsidianHold.Direction.Undo));
        Assert.False(UndoObsidianHold.IsStillTheNamedStep(journal, newest - 1, UndoObsidianHold.Direction.Undo));
    }

    /// <summary>The newest step changed while the question was open: after the yes, Obsidian is not quit and nothing is done.</summary>
    [Fact]
    public async Task AYesForAStepNoLongerNewestQuitsNothing()
    {
        UndoObsidianHold.Held<bool> held = await Run(Request(NewPlace, OldPlace, NewPlace), actWorks: true, stillNamed: false);
        Assert.Equal(UndoObsidianHold.HeldKind.NotTheNamedStep, held.Kind);
        Assert.Empty(_calls);
    }

    /// <summary>The course taken in from its staged folder as one New Course step, made LIVE under the temporary folder.</summary>
    private UndoJournal TakeInTheCourse()
    {
        string staged = Path.Combine(Courses, ".HIST1O.setup-staging");
        Directory.CreateDirectory(staged);
        File.WriteAllBytes(Path.Combine(staged, "course_config.json"), Encoding.UTF8.GetBytes("{\"course_code\": \"HIST1O\"}\n"));
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "HIST1O"), _trail.Add);
        var step = new UndoActionStep(new UndoStepMaker("sheet", "newCourse"), Folder, "HIST1O", null, holds: "course", undo: list);
        step.TakeInTree(staged, Landed);
        step.Make();
        return list.Journal;
    }
}

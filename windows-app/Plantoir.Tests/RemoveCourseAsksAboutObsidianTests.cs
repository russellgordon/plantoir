using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3f, #1092 (Round 37 number 10, Round 38 number 2; the mac's Mac B,
/// <c>RemoveCourseAsksAboutObsidianTests.swift</c>): Remove Course, and Edit
/// ▸ Redo Remove Course, ask before they take away a course open in Obsidian,
/// in place of Remove Course's own question; on yes Obsidian is quit and
/// nothing is written, the archive included, until it has gone. A course not
/// open there is asked nothing new. No real Obsidian is looked for, quit or
/// started: the vaults are handed in and the calls are stand-ins.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RemoveCourseAsksAboutObsidianTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-949-e3f-");
    private readonly List<string> _calls = [];
    private readonly List<string> _trail = [];
    private bool _stillRunning;

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Course => UndoDoor.FullPath(Folder, "courses/ICS3U");
    private string OtherCourse => UndoDoor.FullPath(Folder, "courses/MPM2D");

    private static JsonNode Wording => ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!;

    private UndoObsidianHold.ObsidianCalls Fakes => new(
        Quit: () => { _calls.Add("quit"); return Task.CompletedTask; },
        StillRunning: () => _stillRunning,
        Repoint: (from, to) => _calls.Add("repoint " + from + " -> " + to),
        Reopen: vaults => { _calls.Add("reopen " + string.Join(" | ", vaults)); return Task.CompletedTask; });

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private static string Word(string key) => Wording[key]!.GetValue<string>();

    /// <summary>A Remove Course step: the course's folder taken out, as <c>CourseArchiver</c> records it.</summary>
    private static UndoStep RemoveCourseStep(string at = "courses/ICS3U") => new()
    {
        Seq = 11,
        Readable = true,
        ActionKey = "removeCourse",
        Ops = [new UndoOp { Kind = UndoOp.RemoveTree, Readable = true, Path = at }],
    };

    private Task<RemoveCourseObsidianQuestion.Ended> Remove(UndoObsidianHold.Request request, bool sayYes, bool stillHere = true) =>
        RemoveCourseObsidianQuestion.AskThenRemoveAsync(request, "ICS3U",
            ask: () => { _calls.Add("asked"); return Task.FromResult(sayYes); },
            Fakes,
            stillHere: () => stillHere,
            remove: () => _calls.Add("archive written"),
            trail: line => _trail.Add(line));

    // ---- Functions: 1. When Remove Course asks -------------------------------------

    [Fact]
    public void ACourseOpenInObsidianIsAskedTheRemoveCourseQuestion()
    {
        UndoObsidianHold.Request? request = RemoveCourseObsidianQuestion.Answer(Course, [OtherCourse, Course]);
        Assert.NotNull(request);
        Assert.Equal(UndoObsidianHold.Question.RemoveCourse, request!.Question);
        Assert.True(request.TakenOut);
        Assert.Equal("ICS3U", request.CourseFolderName);
    }

    [Fact]
    public void AVaultInsideTheCourseCountsAsOpen()
    {
        Assert.NotNull(RemoveCourseObsidianQuestion.Answer(Course, [Path.Combine(Course, "section1")]));
    }

    [Fact]
    public void ACourseNotOpenIsAskedNothingNewEvenWithAnotherCourseOpen()
    {
        Assert.Null(RemoveCourseObsidianQuestion.Answer(Course, []));
        Assert.Null(RemoveCourseObsidianQuestion.Answer(Course, [OtherCourse]));
        Assert.Null(RemoveCourseObsidianQuestion.Answer(Course, [UndoDoor.FullPath(Folder, "courses")]));
    }

    // ---- Functions: 2. Yes, Cancel, did not close ----------------------------------

    [Fact]
    public async Task YesQuitsObsidianBeforeTheArchiveIsWrittenThenReopensTheOtherVaults()
    {
        var request = RemoveCourseObsidianQuestion.Answer(Course, [OtherCourse, Course])!;
        RemoveCourseObsidianQuestion.Ended ended = await Remove(request, sayYes: true);
        Assert.Equal(RemoveCourseObsidianQuestion.Ended.Removed, ended);
        Assert.Equal(new[] { "asked", "quit", "archive written", "reopen " + OtherCourse }, _calls);
        Assert.Empty(_trail);
    }

    [Fact]
    public async Task CancelQuitsNothingAndWritesNoArchive()
    {
        var request = RemoveCourseObsidianQuestion.Answer(Course, [Course])!;
        RemoveCourseObsidianQuestion.Ended ended = await Remove(request, sayYes: false);
        Assert.Equal(RemoveCourseObsidianQuestion.Ended.Cancelled, ended);
        Assert.Equal(new[] { "asked" }, _calls);
        Assert.Empty(_trail);
    }

    [Fact]
    public async Task ObsidianStillRunningWritesNoArchiveAndLeavesTheTrailLine()
    {
        _stillRunning = true;
        var request = RemoveCourseObsidianQuestion.Answer(Course, [Course])!;
        RemoveCourseObsidianQuestion.Ended ended = await Remove(request, sayYes: true);
        Assert.Equal(RemoveCourseObsidianQuestion.Ended.ObsidianDidNotClose, ended);
        Assert.Equal(new[] { "asked", "quit" }, _calls);
        Assert.Equal(new[] { "ICS3U · did not remove the course, because Obsidian was still open" }, _trail);
    }

    [Fact]
    public async Task TheWorkingFolderChangedUnderTheQuestionQuitsNothing()
    {
        var request = RemoveCourseObsidianQuestion.Answer(Course, [Course])!;
        RemoveCourseObsidianQuestion.Ended ended = await Remove(request, sayYes: true, stillHere: false);
        Assert.Equal(RemoveCourseObsidianQuestion.Ended.FolderChanged, ended);
        Assert.Equal(new[] { "asked" }, _calls);
    }

    // ---- Functions: 3. The words, by key -------------------------------------------

    [Fact]
    public void TheQuestionWithoutAScheduledDeployIsTheContracts()
    {
        Assert.Equal(Word("removeCourseObsidianQuestion"), RemoveCourseObsidianQuestion.QuestionText(null));
        Assert.Equal(Word("removeCourseObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.RemoveCourse, 1));
    }

    [Fact]
    public void TheQuestionWithAScheduledDeployCarriesThePlainQuestionsSentence()
    {
        string sentence = ScheduledDeployRemoval.ConfirmationCourseRemoved("ICS3U", [1]);
        Assert.Equal(Word("removeCourseObsidianQuestionWithScheduledDeploys").Replace("{scheduledDeploys}", sentence),
                     RemoveCourseObsidianQuestion.QuestionText(sentence));
    }

    [Fact]
    public void TheTitleButtonAndDidNotCloseAreTheContracts()
    {
        Assert.Equal(Word("undoObsidianHoldTitle").Replace("{course}", "ICS3U"), RemoveCourseObsidianQuestion.TitleText("ICS3U"));
        Assert.Equal(Word("removeCourseObsidianDidNotClose"), RemoveCourseObsidianQuestion.DidNotCloseText);
        Assert.Equal(Word("renameCourseObsidianDidNotCloseTitle"), RemoveCourseObsidianQuestion.DidNotCloseTitle);
        Assert.Equal(Word("removeCourseObsidianHoldButton"), RemoveCourseObsidianQuestion.ButtonText);
        Assert.Equal(Word("renameCourseObsidianDidNotCloseTitle"), UndoObsidianHold.DidNotCloseTitle);
        Assert.Equal(Word("removeCourseObsidianDidNotClose"), UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RemoveCourse));
        Assert.Equal(Word("redoRemoveCourseObsidianDidNotClose"), UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RedoRemoveCourse));
        Assert.Equal(Word("redoRemoveCourseObsidianQuestion"), UndoObsidianHold.QuestionText(UndoObsidianHold.Question.RedoRemoveCourse, 1));
        Assert.Equal(Word("undoObsidianHoldRedoButton"), UndoObsidianHold.ButtonText(UndoObsidianHold.Direction.Redo));
    }

    // ---- Functions: 4. Edit > Redo Remove Course -----------------------------------

    [Fact]
    public void RedoRemoveCourseWithTheCourseOpenAsksTheRedoRemoveCourseQuestion()
    {
        UndoObsidianHold.Request? request = UndoObsidianHold.Answer(RemoveCourseStep(), UndoObsidianHold.Direction.Redo, Folder, [Course]);
        Assert.NotNull(request);
        Assert.Equal(UndoObsidianHold.Question.RedoRemoveCourse, request!.Question);
        Assert.Equal(Course, request.From);
        Assert.True(request.TakenOut);
    }

    [Fact]
    public void RedoRemoveCourseNotOpenOrAnotherCourseOpenAsksNothing()
    {
        Assert.Null(UndoObsidianHold.Answer(RemoveCourseStep(), UndoObsidianHold.Direction.Redo, Folder, []));
        Assert.Null(UndoObsidianHold.Answer(RemoveCourseStep(), UndoObsidianHold.Direction.Redo, Folder, [OtherCourse]));
    }

    [Fact]
    public void UndoRemoveCourseAsksNothing()
    {
        Assert.Null(UndoObsidianHold.Answer(RemoveCourseStep(), UndoObsidianHold.Direction.Undo, Folder, [Course]));
    }

    [Fact]
    public async Task RedoYesQuitsBeforeTheStepAndDidNotCloseMovesNothing()
    {
        var request = UndoObsidianHold.Answer(RemoveCourseStep(), UndoObsidianHold.Direction.Redo, Folder, [Course, OtherCourse])!;
        UndoObsidianHold.Held<bool> held = await UndoObsidianHold.ClosingObsidianAsync(request, Fakes, () => Task.FromResult(true),
            () => { _calls.Add("redo"); return Task.FromResult(true); }, worked => worked);
        Assert.Equal(UndoObsidianHold.HeldKind.ActRan, held.Kind);
        Assert.Equal(new[] { "quit", "redo", "reopen " + OtherCourse }, _calls);

        _calls.Clear();
        _stillRunning = true;
        held = await UndoObsidianHold.ClosingObsidianAsync(request, Fakes, () => Task.FromResult(true),
            () => { _calls.Add("redo"); return Task.FromResult(true); }, worked => worked);
        Assert.Equal(UndoObsidianHold.HeldKind.ObsidianDidNotClose, held.Kind);
        Assert.Equal(new[] { "quit" }, _calls);
    }

    // ---- Functions: 4b. Redo Remove Course says its scheduled deploys (#1092 eve batch 5, Round 39 number 3) ----

    private static string ScheduledWord(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["scheduledDeployCancellation"]!["wording"]![key]!.GetValue<string>();

    /// <summary>The Redo's question as the contract writes it, filled with the plain Remove Course question's own sentence.</summary>
    private static string RedoWithScheduled(string sentenceKey, string sections) =>
        Word("redoRemoveCourseObsidianQuestionWithScheduledDeploys").Replace("{scheduledDeploys}",
            ScheduledWord(sentenceKey).Replace("{sections}", sections).Replace("{course}", "ICS3U"));

    /// <summary>A stand-in scheduler (no real task is made, read or removed) and the course's folder there.</summary>
    private FakeScheduler Scheduler()
    {
        Directory.CreateDirectory(Course);
        Directory.CreateDirectory(OtherCourse);
        return new FakeScheduler(_root);
    }

    private UndoObsidianHold.Request RedoRequest(UndoStep? step = null) =>
        UndoObsidianHold.Answer(step ?? RemoveCourseStep(), UndoObsidianHold.Direction.Redo, Folder, [Course])!;

    [Fact]
    public void RedoWithAScheduledDeploySaysItInTheQuestion()
    {
        using FakeScheduler scheduler = Scheduler();
        scheduler.AddNew(Folder, "ICS3U", 1);
        TaskScheduling.ForgetTheList();
        Assert.Equal(RedoWithScheduled("confirmationCourseRemovedOneSection", "Section 1"), UndoObsidianHold.QuestionText(RedoRequest()));

        scheduler.AddNew(Folder, "ICS3U", 2);
        TaskScheduling.ForgetTheList();
        Assert.Equal(RedoWithScheduled("confirmationCourseRemovedSeveralSections", "Sections 1 and 2"), UndoObsidianHold.QuestionText(RedoRequest()));
    }

    [Fact]
    public void RedoWithNoScheduledDeployAsksThePlainQuestion()
    {
        using FakeScheduler scheduler = Scheduler();
        // Another course's deploy in this folder is not this course's.
        scheduler.AddNew(Folder, "MPM2D", 1);
        TaskScheduling.ForgetTheList();
        Assert.Equal(Word("redoRemoveCourseObsidianQuestion"), UndoObsidianHold.QuestionText(RedoRequest()));
    }

    [Fact]
    public void RedoReadsTheDeploysAtTheRedo()
    {
        using FakeScheduler scheduler = Scheduler();
        // The step turned a deploy off; Undo set it again only while its
        // moment was ahead, so the step says nothing about whether one is set now.
        UndoStep withTheDeploy = RemoveCourseStep() with
        {
            Ops = [.. RemoveCourseStep().Ops,
                   new UndoOp { Kind = UndoOp.External, Readable = true, Target = "scheduledDeploy:ICS3U-1" }],
        };
        UndoObsidianHold.Request request = RedoRequest(withTheDeploy);
        TaskScheduling.ForgetTheList();
        Assert.Equal(Word("redoRemoveCourseObsidianQuestion"), UndoObsidianHold.QuestionText(request));

        // Set after the question's request was made: still said, read as it is asked.
        scheduler.AddNew(Folder, "ICS3U", 1);
        TaskScheduling.ForgetTheList();
        Assert.Equal(RedoWithScheduled("confirmationCourseRemovedOneSection", "Section 1"), UndoObsidianHold.QuestionText(request));

        // The Edit menu, and "redo that", ask the question as it is now.
        string asker = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo", "EditMenuUndo.cs"));
        Assert.Contains("UndoObsidianHold.QuestionText(request)", asker);
    }

    [Fact]
    public void TheRowIsTheContracts()
    {
        Assert.Equal(Word("redoRemoveCourseObsidianQuestionWithScheduledDeploys"), UndoObsidianHold.RedoRemoveCourseWithScheduledDeploysWords);
    }

    // ---- Functions: 5. The sidebar asks it in place of its own question -------------

    private static string ConfirmRemoveBody()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int start = source.IndexOf("private async Task ConfirmRemove(", StringComparison.Ordinal);
        int end = source.IndexOf("private async Task OpenCopyAPage(", start, StringComparison.Ordinal);
        return source[start..end];
    }

    [Fact]
    public void RemoveCourseAsksTheObsidianQuestionInPlaceOfItsOwnAndBeforeTheArchive()
    {
        string body = ConfirmRemoveBody();
        int answer = body.IndexOf("RemoveCourseObsidianQuestion.AskThenRemoveAsync(", StringComparison.Ordinal);
        int plain = body.IndexOf("PrimaryButtonText = \"Remove\"", StringComparison.Ordinal);
        int asked = body.IndexOf("RemoveCourseObsidianQuestion.AskThenRemoveAsync(", StringComparison.Ordinal);
        int archive = body.IndexOf("CourseArchiver.ArchiveAndRemoveCourse(", StringComparison.Ordinal);
        Assert.True(answer > 0 && plain > answer && asked >= answer && archive > asked,
            "the open test comes before the plain question, and the Obsidian sequence before the archive");
        // Only a whole course (the only section's removal included) is asked about Obsidian.
        Assert.Contains("sectionNumber is null", body[..answer]);
        Assert.Contains("RemoveCourseObsidianQuestion.QuestionText(", body);
        Assert.Contains("RemoveCourseObsidianQuestion.ButtonText", body);
        Assert.Contains("RemoveCourseObsidianQuestion.DidNotCloseText", body);
        Assert.Contains("ActivityTrail.Event.RemovalBlocked", body);
    }
}

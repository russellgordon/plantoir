using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3 (the mac's u7-25): what Edit ▸ Undo and Edit ▸ Redo say when they do
/// not go ahead. Each reason with ruled words says them, letter for letter from
/// <c>shared-rules.json → undo.wording</c>, as a title then a message; every
/// other reason says nothing; every choice that did not move the step it named
/// writes one "undo or redo refused" line.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class EditUndoSaysWhyTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-says-");

    private static readonly JsonObject Wording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Contract(string key) => Wording[key]!.GetValue<string>();

    private static UndoMenuJudged Judged(bool backward, string? name = "Publish Pages", string? course = "TST1O") =>
        new() { Backward = backward, IsEnabled = true, Name = name, Seq = 7, Course = course, Section = 1 };

    private static UndoOutcome ChangedSince(string path, bool cleared) =>
        new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.ChangedSince, path), cleared);

    [Theory]
    [InlineData(true, "editUndoRefusedChangedSince")]
    [InlineData(false, "editRedoRefusedChangedSince")]
    public void AChangeSinceSaysItsRuledWordsAsTitleThenMessage(bool backward, string key)
    {
        EditUndoSaid? said = EditUndoWording.WhatToSay(ChangedSince("courses/TST1O/section1/Unit 1. Introduction.md", false), backward, Judged(backward));

        Assert.NotNull(said);
        string expected = Contract(key).Replace("{action}", "Publish Pages").Replace("{page}", "Unit 1. Introduction");
        Assert.Equal(expected, said!.Title + " " + said.Message);
        // Never cut inside the page's name: the title holds the whole first sentence.
        Assert.EndsWith("has been changed since then.", said.Title);
        Assert.Contains("“Unit 1. Introduction”", said.Title);
        Assert.Equal("Nothing was changed.", said.Message);
    }

    [Fact]
    public void TheSecondParagraphFollowsOnlyAnUndoThatClearedTheList()
    {
        string earlier = Contract("editUndoEarlierChangesGone");

        EditUndoSaid undoCleared = EditUndoWording.WhatToSay(ChangedSince("courses/TST1O/section1/A.md", true), true, Judged(true))!;
        EditUndoSaid undoKept = EditUndoWording.WhatToSay(ChangedSince("courses/TST1O/section1/A.md", false), true, Judged(true))!;
        EditUndoSaid redoCleared = EditUndoWording.WhatToSay(ChangedSince("courses/TST1O/section1/A.md", true), false, Judged(false))!;

        Assert.Equal("Nothing was changed.\n\n" + earlier, undoCleared.Message);
        Assert.Equal("Nothing was changed.", undoKept.Message);
        Assert.Equal("Nothing was changed.", redoCleared.Message);
        Assert.DoesNotContain(earlier, redoCleared.Title + redoCleared.Message);
    }

    [Theory]
    [InlineData(true, "editUndoStillWorking")]
    [InlineData(false, "editRedoStillWorking")]
    public void StillWorkingNamesTheCourse(bool backward, string key)
    {
        EditUndoSaid? said = EditUndoWording.WhatToSay(new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay), backward, Judged(backward));

        Assert.NotNull(said);
        Assert.Equal(Contract(key).Replace("{action}", "Publish Pages").Replace("{course}", "TST1O"), said!.Title + " " + said.Message);
        Assert.Contains("still working on TST1O.", said.Title);
    }

    [Theory]
    [InlineData(true, "editUndoListUnreadable")]
    [InlineData(false, "editRedoListUnreadable")]
    public void TheListUnreadableSaysYourPC(bool backward, string key)
    {
        EditUndoSaid? said = EditUndoWording.WhatToSay(new UndoOutcome(UndoOutcomeKind.ListUnavailable), backward, Judged(backward));

        Assert.NotNull(said);
        Assert.Equal(Contract(key).Replace("{action}", "Publish Pages").Replace("{computer}", "PC"), said!.Title + " " + said.Message);
        Assert.Contains("your PC", said.Message);
        Assert.DoesNotContain("Mac", said.Title + said.Message);
        Assert.DoesNotContain("{", said.Title + said.Message);
    }

    private static UndoOutcome Silent(string what) => what switch
    {
        "a page in use" => new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/TST1O/a.md")),
        "a page not readable now" => new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CannotTellNow, "courses/TST1O/a.md")),
        "nothing could be written" => new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/TST1O/a.md")),
        "content no longer kept" => new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.ContentMissing, "courses/TST1O/a.md")),
        "a step this version cannot read" => new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.NotReadable)),
        _ => new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay) { NotTheNamedStep = true },
    };

    [Theory]
    [InlineData("a step this version cannot read")]
    [InlineData("the named step no longer newest")]
    public void AReasonWithNoRuledWordsSaysNothingButHasATrailReason(string what)
    {
        UndoOutcome outcome = Silent(what);
        Assert.True(EditUndoWording.WhatToSay(outcome, true, Judged(true)) is null, what + " said something");
        Assert.True(EditUndoWording.WhatToSay(outcome, false, Judged(false)) is null, what + " said something on Redo");
        Assert.False(string.IsNullOrEmpty(EditUndoWording.Reason(outcome)), what + " has no trail reason");
    }

    [Fact]
    public void ABusyCourseNotKnownAndAPlainUndoSayNothing()
    {
        UndoOutcome busy = new(UndoOutcomeKind.AnotherChangeIsUnderWay);
        Assert.Null(EditUndoWording.WhatToSay(busy, true, Judged(true, course: null)));
        // A Settings change's item is plain "Undo": nothing is said, the line is written.
        Assert.Null(EditUndoWording.WhatToSay(ChangedSince("settings.json", false), true, Judged(true, name: null)));
        Assert.Null(EditUndoWording.WhatToSay(new UndoOutcome(UndoOutcomeKind.ListUnavailable), true, Judged(true, name: null)));
        Assert.Equal("Undo", EditUndoWording.TitleOf(Judged(true, name: null)));
    }

    [Fact]
    public void NotAvailableAndNothingToUndoWriteNoLine()
    {
        Assert.Null(EditUndoWording.Reason(new UndoOutcome(UndoOutcomeKind.NotAvailable)));
        Assert.Null(EditUndoWording.Reason(new UndoOutcome(UndoOutcomeKind.NothingToUndo)));
    }

    [Fact]
    public void TheTrailLineNamesTitleReasonAndWhetherTheListWasCleared()
    {
        UndoTrailLine kept = EditUndoWording.RefusedTrailLine(Judged(true), "courses/TST1O/section1/A.md changed since", false);
        UndoTrailLine cleared = EditUndoWording.RefusedTrailLine(Judged(false), "courses/TST1O/section1/A.md changed since", true);

        Assert.Equal(ActivityTrail.Event.UndoOrRedoRefused, kept.Event);
        Assert.Equal("undo or redo refused", ActivityTrail.KeyFor(kept.Event));
        Assert.Equal("TST1O", kept.Course);
        Assert.Equal(1, kept.Section);
        Assert.Equal("Undo Publish Pages from the Edit menu was refused: courses/TST1O/section1/A.md changed since. The list is kept.", kept.Words);
        Assert.Equal("Redo Publish Pages from the Edit menu was refused: courses/TST1O/section1/A.md changed since; the list was cleared.", cleared.Words);
    }

    [Fact]
    public void ObsidianStillOpenAfterUndoNewCourseSaysTheActionsOwnName()
    {
        Assert.Equal("Plantoir did not undo New Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
                     UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.UndoNewCourse));
        Assert.Equal(Contract("redoRenameCourseObsidianDidNotClose"),
                     UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RedoRenameCourse));
    }

    [Fact]
    public async Task APageChangedSinceTheMenuWasJudgedSaysWhyAndLeavesThePage()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
        File.WriteAllText(page, "# One, edited by hand\n", Encoding.UTF8);
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, shown, lines.Add);

        Assert.False(choice.MovedTheStep);
        Assert.Equal("# One, edited by hand\n", File.ReadAllText(page));
        Assert.NotNull(choice.Said);
        Assert.StartsWith("Plantoir did not undo ", choice.Said!.Title);
        Assert.Contains("“One”", choice.Said.Title);
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.UndoOrRedoRefused, line.Event);
        Assert.Equal("TST1O", line.Course);
        Assert.Contains(" from the Edit menu was refused: ", line.Words);
    }

    /// <summary>Batch 3's review, LOW 1 (#949 D line lows 4): a real refusal for kept files that are gone, through the menu to what is said, the list cleared (ruling 22).</summary>
    [Fact]
    public async Task KeptFilesGoneSayTheirSentenceThroughTheMenuAndClearTheList()
    {
        var folder = new EditUndoFolder(_root, "A");
        const string relative = "courses/TST1O/section1/One.md";
        Directory.CreateDirectory(Path.GetDirectoryName(folder.Full(relative))!);
        File.WriteAllBytes(folder.Full(relative), Encoding.UTF8.GetBytes("# One\n"));
        UndoOutcome made = folder.List.Door().Perform(new UndoStepDraft
        {
            ActionKey = "copyAPage", MadeBy = "menu", WorkingFolder = folder.Folder, Course = "TST1O", Section = 1, Holds = "section",
            Changes = [new UndoFileChange(relative, Encoding.UTF8.GetBytes("# One\n"), Encoding.UTF8.GetBytes("# One, changed\n"))],
        });
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
        Directory.Delete(Path.Combine(folder.List.Journal.Folder, "content"), recursive: true);
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, shown, lines.Add);

        Assert.False(choice.MovedTheStep);
        EditUndoSaid expected = EditUndoWording.Parts(EditUndoWording.UndoKeptFilesDeleted, shown.Title["Undo ".Length..]);
        Assert.NotNull(choice.Said);
        Assert.Equal(expected.Title, choice.Said!.Title);
        Assert.Equal(expected.Message, choice.Said.Message);
        Assert.Empty(folder.List.Journal.Read().Folded.OnTheList);
        Assert.Equal("# One, changed\n", File.ReadAllText(folder.Full(relative)));
    }

    [Fact]
    public async Task AStepNoLongerTheNamedOneSaysNothingAndWritesOneLine()
    {
        var folder = new EditUndoFolder(_root, "A");
        string first = folder.Make("addSection", "TST1O", "One");
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
        string second = folder.Make("copyAPage", "TST1O", "Two");
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, shown, lines.Add);

        Assert.False(choice.MovedTheStep);
        Assert.Null(choice.Said);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.UndoOrRedoRefused, line.Event);
        Assert.EndsWith(EditUndoWording.ReasonNotTheNamedStep + ". The list is kept.", line.Words);
        Assert.Equal("TST1O", line.Course);
    }

    [Fact]
    public async Task AnOvertakenStepInAnotherCourseIsNamedWithoutTheBracket()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "OTHER")).Undo;
        Assert.EndsWith(" (TST1O)", shown.Title);
        folder.Make("copyAPage", "TST1O", "Two");
        // E3c: judged again after the new step, so the item is overtaken
        // before it is chosen and the line comes from what it was drawn from
        // (without this the choice reached the move, whose own line names the
        // course, and the overtaken line was never written).
        await menu.Refresh();
        var lines = new List<UndoTrailLine>();

        await menu.Choose(true, shown, lines.Add);

        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal("TST1O", line.Course);
        Assert.DoesNotContain("(TST1O)", line.Words);
        Assert.StartsWith("Undo ", line.Words);
    }

    [Fact]
    public async Task AHoldBegunWhileTheObsidianQuestionWasOpenQuitsNothingAndSaysStillWorking()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        var done = new List<string>();
        IDisposable? deploy = null;
        var obsidian = new EditUndoObsidian(
            (list, seq, direction) => new UndoObsidianHold.Request(seq, UndoObsidianHold.Question.UndoRenameCourse,
                folder.Full("courses/ICS4U"), folder.Full("courses/ICS3U"), [folder.Full("courses/ICS4U")]),
            (request, direction) =>
            {
                // A deploy of the step's section begins while the question is open.
                deploy = CourseActivity.BeginPublish(folder.Folder, "TST1O", 1);
                return Task.FromResult(UndoObsidianAnswer.GoAhead);
            },
            new UndoObsidianHold.ObsidianCalls(
                () => { done.Add("quit"); return Task.CompletedTask; },
                () => false,
                (from, to) => done.Add("repointed"),
                vaults => { done.Add("reopened"); return Task.CompletedTask; }));
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List, obsidian);
        await menu.Refresh();
        var lines = new List<UndoTrailLine>();
        try
        {
            EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, lines.Add);

            Assert.False(choice.MovedTheStep);
            Assert.True(File.Exists(page));
            Assert.DoesNotContain("quit", done);
            Assert.NotNull(choice.Said);
            Assert.Contains("still working on TST1O.", choice.Said!.Title);
            UndoTrailLine line = Assert.Single(lines);
            Assert.EndsWith("another change was under way. The list is kept.", line.Words);
        }
        finally
        {
            deploy?.Dispose();
        }
    }
}

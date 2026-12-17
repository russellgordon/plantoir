using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E1: choosing Edit ▸ Undo or Redo moves exactly the step the item
/// named (the mac's u7-14c item 4), and writes one trail line "undid or redid
/// a change" for a move, none for a refusal.
/// </summary>
public sealed class EditUndoCommandsTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-commands-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static EditUndoMenu Menu(EditUndoFolder folder) => new(() => folder.Folder, _ => folder.List);

    private static UndoMenuFront Front(EditUndoFolder folder) => new(folder.Folder, "TST1O");

    [Fact]
    public async Task UndoMovesTheNamedStepAndWritesOneLine()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(Front(folder)).Undo, lines.Add);

        Assert.Equal(UndoOutcomeKind.Undone, choice.Outcome.Kind);
        Assert.False(File.Exists(page));
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.UndidOrRedidAChange, line.Event);
        Assert.Equal("TST1O", line.Course);
        Assert.Equal(1L, line.Section);
        Assert.Equal("Undo Add Section from the Edit menu", line.Words);
        Assert.Equal("TST1O", choice.Moved!.Course);
    }

    [Theory]
    [InlineData(0, "Undo Add Section from the Edit menu")]
    [InlineData(1, "Undo Add Section from the Edit menu; 1 file left as it was")]
    [InlineData(2, "Undo Add Section from the Edit menu; 2 files left as they were")]
    public void TheMovedLineNamesTheStepWithoutItsCourseAndTheFilesLeftApart(int leftApart, string expected)
    {
        var judged = new UndoMenuJudged { Backward = true, IsEnabled = true, Name = "Add Section", Course = "ICS3U" };
        Assert.Equal(expected, EditUndoWording.MovedLine(judged, leftApart));
    }

    [Fact]
    public async Task AStepMadeAfterTheJudgingIsNotMoved()
    {
        var folder = new EditUndoFolder(_root, "A");
        string first = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(Front(folder)).Undo;
        string second = folder.Make("copyAPage", "TST1O", "Two");
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, shown, lines.Add);

        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, choice.Outcome.Kind);
        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
        // Nothing said, one "undo or redo refused" line (#949 E3).
        Assert.True(choice.Outcome.NotTheNamedStep);
        Assert.Null(choice.Said);
        Assert.Equal(Plantoir.Core.Scripting.ActivityTrail.Event.UndoOrRedoRefused, Assert.Single(lines).Event);
    }

    [Fact]
    public async Task RedoAfterUndoPutsTheStepBackNamedForTheAction()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        await menu.Choose(true, menu.Shown(Front(folder)).Undo, null);
        UndoMenuItem redo = menu.Shown(Front(folder)).Redo;
        Assert.Equal("Redo Add Section", redo.Title);
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(false, redo, lines.Add);

        Assert.Equal(UndoOutcomeKind.Redone, choice.Outcome.Kind);
        Assert.True(File.Exists(page));
        Assert.Equal("Redo Add Section from the Edit menu", Assert.Single(lines).Words);
    }

    [Fact]
    public async Task AGreyedItemMovesNothingAndWritesNothing()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        File.WriteAllText(page, "# changed outside Plantoir\n");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(Front(folder)).Undo, lines.Add);

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Empty(lines);
    }

    [Fact]
    public void TheDoorRefusesAStepOtherThanTheNamedOne()
    {
        var folder = new EditUndoFolder(_root, "A");
        string first = folder.Make("addSection", "TST1O", "One");

        UndoOutcome outcome = folder.List.Door().Undo(namedSeq: 999_999);

        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, outcome.Kind);
        Assert.True(File.Exists(first));
    }
}

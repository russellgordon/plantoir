using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E5 (the mac's u7-16): in Plantoir's own assistant window, "undo that"
/// is Edit ▸ Undo on the window's own working folder, and "redo that" (and
/// "put it back" straight after an Undo) is Edit ▸ Redo; the replies are
/// Round 34 number 1 and Round 37 number 2. The outside assistants keep
/// their own undo (Round 27 number 5).
/// </summary>
public sealed class AssistUndoIsEditUndoTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-assist-undo-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static EditMenuUndo MenuWithInFront(EditUndoFolder front, params EditUndoFolder[] all) =>
        new(new EditUndoMenu(() => front.Folder, candidate =>
        {
            foreach (EditUndoFolder folder in all)
                if (folder.Folder == candidate) return folder.List;
            return front.List;
        }), null);

    /// <summary>
    /// The window's folder's newest step, made by a menu, is moved, though
    /// another window on another folder is in front; the front folder's step
    /// stays. MUST FAIL with the front window's folder used.
    /// </summary>
    [Fact]
    public async Task UndoThatMovesTheWindowsFoldersNewestStepNotTheFronts()
    {
        var mine = new EditUndoFolder(_root, "A");
        var front = new EditUndoFolder(_root, "B");
        string myPage = mine.Make("addSection", "TST1O", "One");
        string frontPage = front.Make("addSection", "TST1O", "Two");
        EditMenuUndo menu = MenuWithInFront(front, mine, front);

        EditMenuChoice choice = await menu.ChooseFromTheAssistantWindow(true, mine.Folder, "TST1O");

        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(myPage));
        Assert.True(File.Exists(frontPage));
        Assert.Equal(mine.Folder, choice.WorkingFolder);
        Assert.Equal(AssistWording.EditUndoDone(choice.Title!), AssistEditUndoReply.For(choice, true));
        Assert.StartsWith("Undo ", choice.Title);
    }

    /// <summary>Greyed: nothing moves, and the window says the nothing-to-undo line. MUST FAIL with a greyed Undo moved.</summary>
    [Fact]
    public async Task GreyedMovesNothingAndSaysTheNothingLine()
    {
        var mine = new EditUndoFolder(_root, "A");
        var front = new EditUndoFolder(_root, "B");
        string frontPage = front.Make("addSection", "TST1O", "Two");
        EditMenuUndo menu = MenuWithInFront(front, mine, front);

        EditMenuChoice undo = await menu.ChooseFromTheAssistantWindow(true, mine.Folder, "TST1O");
        EditMenuChoice redo = await menu.ChooseFromTheAssistantWindow(false, mine.Folder, "TST1O");

        Assert.False(undo.MovedTheStep);
        Assert.True(undo.WasGreyed);
        Assert.True(File.Exists(frontPage));
        Assert.Equal(AssistWording.NothingToUndoInThisWorkingFolder, AssistEditUndoReply.For(undo, true));
        Assert.Equal(AssistWording.NothingToRedoInThisWorkingFolder, AssistEditUndoReply.For(redo, false));
    }

    /// <summary>"redo that" puts the step back, and says Round 37's line.</summary>
    [Fact]
    public async Task RedoThatPutsTheStepBack()
    {
        var mine = new EditUndoFolder(_root, "A");
        string myPage = mine.Make("addSection", "TST1O", "One");
        EditMenuUndo menu = MenuWithInFront(mine, mine);
        await menu.ChooseFromTheAssistantWindow(true, mine.Folder, "TST1O");

        EditMenuChoice redo = await menu.ChooseFromTheAssistantWindow(false, mine.Folder, "TST1O");

        Assert.True(redo.MovedTheStep);
        Assert.True(File.Exists(myPage));
        Assert.StartsWith("Redo ", redo.Title);
        Assert.Equal(AssistWording.EditRedoDone(redo.Title!), AssistEditUndoReply.For(redo, false));
    }

    /// <summary>Round 34 number 1 and Round 37 number 2, letter for letter.</summary>
    [Fact]
    public void TheRepliesAreTheRulingsLetterForLetter()
    {
        Assert.Equal("Done: Undo Add Section. To put it back, say “redo that” or choose Edit > Redo.",
            AssistWording.EditUndoDone("Undo Add Section"));
        Assert.Equal("Done: Redo Add Section. To take it back again, say “undo that” or choose Edit > Undo.",
            AssistWording.EditRedoDone("Redo Add Section"));
        Assert.Equal("There is nothing to undo in this working folder right now. Anything older is in Plantoir's Backups list.",
            AssistWording.NothingToUndoInThisWorkingFolder);
        Assert.Equal("There is nothing to redo in this working folder right now.",
            AssistWording.NothingToRedoInThisWorkingFolder);
        Assert.Equal("Plantoir did not undo Rename Course, because you chose Cancel.",
            AssistWording.EditUndoCancelled("Undo Rename Course"));
        Assert.Equal("Plantoir did not redo Rename Course, because you chose Cancel.",
            AssistWording.EditRedoCancelled("Redo Rename Course"));
    }

    /// <summary>
    /// contracts/assist-cases.json → redoThat replayed: the whole message,
    /// case, spaces and a trailing full stop or exclamation mark ignored;
    /// "put it back" only straight after an Undo; a sentence containing one is
    /// the model's. MUST FAIL with "put it back" matched with no Undo before
    /// it, or with a sentence containing "redo that" matched.
    /// </summary>
    [Fact]
    public void TheRedoPhrasingsAreTheContracts()
    {
        var redoThat = ContractLoader.LoadJson("assist-cases.json")["redoThat"]!;
        foreach (var phrasing in redoThat["phrasings"]!.AsArray())
        {
            string text = phrasing!.GetValue<string>();
            Assert.True(AssistCardCommand.IsARedo(text, afterAnUndo: false), text);
            Assert.True(AssistCardCommand.IsARedo("  " + text.ToUpperInvariant() + "! ", afterAnUndo: false), text);
            Assert.True(AssistCardCommand.IsARedo(text + ".", afterAnUndo: true), text);
            Assert.False(AssistCardCommand.IsARedo("can you " + text + " for me", afterAnUndo: true), text);
        }
        foreach (var phrasing in redoThat["straightAfterAnUndo"]!.AsArray())
        {
            string text = phrasing!.GetValue<string>();
            Assert.True(AssistCardCommand.IsARedo(text, afterAnUndo: true), text);
            Assert.True(AssistCardCommand.IsARedo(" " + text + ". ", afterAnUndo: true), text);
            Assert.False(AssistCardCommand.IsARedo(text, afterAnUndo: false), text);
            Assert.False(AssistCardCommand.IsARedo("please " + text + " later", afterAnUndo: true), text);
        }
    }

    /// <summary>
    /// The window's own runner sends undo_last_change to Edit ▸ Undo only on
    /// the local surface; the outside assistants' undo_last_change still runs
    /// their own conversation's UndoHistory. MUST FAIL with the outside
    /// surface sent to Edit ▸ Undo.
    /// </summary>
    [Fact]
    public void OnlyTheLocalWindowIsSentToEditUndo()
    {
        string runner = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "AssistToolRunner.cs"));
        Assert.Contains("if (Surface == AssistSurface.LocalWindow && EditUndoFromThisWindow is { } editUndo", runner);
        string mcp = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "PlantoirTools.cs"));
        Assert.DoesNotContain("EditUndoFromThisWindow", mcp);
        Assert.DoesNotContain("ChooseFromTheAssistantWindow", mcp);
    }

    /// <summary>
    /// The window's half: its own folder, its turn's hold let go while the
    /// Undo runs, E4's result in every window on the folder and E6's offer in
    /// the folder's window.
    /// </summary>
    [Fact]
    public void TheWindowShowsTheResultAndOffersToDeploy()
    {
        string edit = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = edit.IndexOf("internal async Task<AssistEditUndoAnswer> UndoFromTheAssistantWindow(", StringComparison.Ordinal);
        Assert.True(start >= 0, "the main window's door for the assistant window is there");
        int end = edit.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        string door = edit.Substring(start, end - start);
        Assert.Contains("_editUndo.ChooseFromTheAssistantWindow(backward, folder, courseCode)", door);
        int shown = door.IndexOf("UndoResultShown.ShowTheResult(", StringComparison.Ordinal);
        // Sweep 37: the offer is made without being waited for.
        int offered = door.IndexOf("OfferWithoutWaiting(", StringComparison.Ordinal);
        Assert.True(shown > 0 && offered > shown, "the result is shown in every window, then the offer is made");
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "AssistWindow.xaml.cs"));
        Assert.Contains("UndoFromTheAssistantWindow(backward, _folder, _course.Code)", window);
        Assert.Contains("EditUndoFromThisWindow = EditUndoFromThisWindow", window);
    }

    /// <summary>
    /// E5's review, MEDIUM 1 (the mac's sheetOrAlertIsOpen, and the menu's own
    /// way in): while a dialog is open in the window, "undo that" is greyed
    /// and says the nothing line, before the folder's list is judged. MUST
    /// FAIL with the gate gone.
    /// </summary>
    [Fact]
    public void UndoThatIsGreyedWhileADialogIsOpen()
    {
        string edit = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = edit.IndexOf("internal async Task<AssistEditUndoAnswer> UndoFromTheAssistantWindow(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        string door = edit.Substring(start, edit.IndexOf("\n    }\n", start, StringComparison.Ordinal) - start);
        int gate = door.IndexOf("if (DialogGate.IsOpen(Content?.XamlRoot))", StringComparison.Ordinal);
        int judged = door.IndexOf("_editUndo.ChooseFromTheAssistantWindow(", StringComparison.Ordinal);
        Assert.True(gate > 0 && judged > gate, "the dialog is asked about before anything is judged");
        Assert.Contains("{ WasGreyed = true }, backward)", door.Substring(gate, judged - gate));
    }

    /// <summary>
    /// E5's review, LOW 1 (Round 37 number 3): Cancel at the Obsidian question
    /// moves nothing and the window says it did not undo the step. MUST FAIL
    /// with the reply blank after Cancel.
    /// </summary>
    [Fact]
    public async Task CancelAtTheObsidianQuestionSaysItDidNotUndo()
    {
        var mine = new EditUndoFolder(_root, "A");
        string page = mine.Make("addSection", "TST1O", "One");
        var obsidian = new EditUndoObsidian(
            (list, seq, direction) => new UndoObsidianHold.Request(seq, UndoObsidianHold.Question.UndoRenameCourse,
                mine.Full("courses/ICS4U"), mine.Full("courses/ICS3U"), [mine.Full("courses/ICS4U")]),
            (request, direction) => Task.FromResult(UndoObsidianAnswer.Cancel),
            new UndoObsidianHold.ObsidianCalls(() => Task.CompletedTask, () => false, (from, to) => { }, vaults => Task.CompletedTask));
        var menu = new EditMenuUndo(new EditUndoMenu(() => mine.Folder, candidate => mine.List, obsidian), null);

        EditMenuChoice choice = await menu.ChooseFromTheAssistantWindow(true, mine.Folder, "TST1O");

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Equal("Plantoir did not undo Add Section, because you chose Cancel.", AssistEditUndoReply.For(choice, true));
        Assert.False(AssistEditUndoReply.Answer(choice, true).MovedTheStep);
    }

    /// <summary>
    /// Round 37 number 6, letter for letter: the Obsidian question could not
    /// be shown because another message is open; nothing moves and the window
    /// says so. MUST FAIL with the reply "because you chose Cancel." or blank.
    /// </summary>
    [Fact]
    public async Task AQuestionThatCouldNotBeShownSaysAnotherMessageIsOpen()
    {
        Assert.Equal("Plantoir did not undo Rename Course, because another message is open in its window. Answer that message, then say “undo that” again.",
            AssistWording.EditUndoAnotherMessageIsOpen("Undo Rename Course"));
        Assert.Equal("Plantoir did not redo Rename Course, because another message is open in its window. Answer that message, then say “redo that” again.",
            AssistWording.EditRedoAnotherMessageIsOpen("Redo Rename Course"));

        var mine = new EditUndoFolder(_root, "A");
        string page = mine.Make("addSection", "TST1O", "One");
        var obsidian = new EditUndoObsidian(
            (list, seq, direction) => new UndoObsidianHold.Request(seq, UndoObsidianHold.Question.UndoRenameCourse,
                mine.Full("courses/ICS4U"), mine.Full("courses/ICS3U"), [mine.Full("courses/ICS4U")]),
            (request, direction) => Task.FromResult(UndoObsidianAnswer.AnotherMessageIsOpen),
            new UndoObsidianHold.ObsidianCalls(() => Task.CompletedTask, () => false, (from, to) => { }, vaults => Task.CompletedTask));
        var menu = new EditMenuUndo(new EditUndoMenu(() => mine.Folder, candidate => mine.List, obsidian), null);

        EditMenuChoice choice = await menu.ChooseFromTheAssistantWindow(true, mine.Folder, "TST1O");

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Equal("Plantoir did not undo Add Section, because another message is open in its window. Answer that message, then say “undo that” again.",
            AssistEditUndoReply.For(choice, true));
    }

    /// <summary>E5's review, LOW 1: judged again, the step gone or the item greyed, with no words of its own: the nothing line. MUST FAIL with the reply blank.</summary>
    [Fact]
    public void AStepGoneWhenJudgedAgainSaysTheNothingLine()
    {
        var gone = new EditMenuChoice(false, false, "C:\\A", null, null) { StepIsGoneNow = true, Title = "Undo Add Section" };
        Assert.Equal(AssistWording.NothingToUndoInThisWorkingFolder, AssistEditUndoReply.For(gone, true));
        Assert.Equal(AssistWording.NothingToRedoInThisWorkingFolder, AssistEditUndoReply.For(gone with { Title = "Redo Add Section" }, false));
    }
}

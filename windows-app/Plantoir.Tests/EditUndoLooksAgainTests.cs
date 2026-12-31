using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1240: Edit ▸ Undo and Redo are greyed or live by the list as it is, never
/// by an earlier look: a look that fails for a moment is not "nothing to
/// undo", and the opening menu and the key each have the list judged again.
/// </summary>
public sealed class EditUndoLooksAgainTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-looks-again-");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static UndoMenuFront Front(EditUndoFolder folder) => new(folder.Folder, "TST1O");

    /// <summary>A list whose next looks fail as a held file makes them fail, as many as asked for.</summary>
    private sealed class ListThatFailsForAMoment(EditUndoFolder folder)
    {
        private int _failuresLeft;

        internal int Looks;

        internal void FailTheNext(int looks) => Volatile.Write(ref _failuresLeft, looks);

        internal UndoForThisProcess Open(string? workingFolder)
        {
            Interlocked.Increment(ref Looks);
            if (Volatile.Read(ref _failuresLeft) > 0)
            {
                Interlocked.Decrement(ref _failuresLeft);
                throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder's identifier could not be read or made.");
            }
            return folder.List;
        }
    }

    private static string WindowSource() =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    // ---- A look that fails -------------------------------------------------------------

    [Fact]
    public async Task ALookThatFailsOnceIsNotNothingToUndo()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        var list = new ListThatFailsForAMoment(folder);
        var menu = new EditUndoMenu(() => folder.Folder, list.Open);
        list.FailTheNext(1);

        await menu.Refresh();

        UndoMenuItem undo = menu.Shown(Front(folder)).Undo;
        Assert.True(undo.IsEnabled, "one failed look greyed Undo");
        Assert.Equal("Undo Add Section", undo.Title);
    }

    /// <summary>As it was seen: the Redo had moved and written its line, and the look after it failed.</summary>
    [Fact]
    public async Task AfterARedoWhoseLastLookFailsUndoIsLit()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        var list = new ListThatFailsForAMoment(folder);
        var menu = new EditUndoMenu(() => folder.Folder, list.Open);
        await menu.Refresh();
        await menu.Choose(true, menu.Shown(Front(folder)).Undo, null);

        // The line is written once the step has moved, just before the list is judged again.
        EditUndoChoice choice = await menu.Choose(false, menu.Shown(Front(folder)).Redo, _ => list.FailTheNext(1));

        Assert.Equal(UndoOutcomeKind.Redone, choice.Outcome.Kind);
        Assert.True(File.Exists(page));
        Assert.Equal(new UndoMenuItem("Redo", false, null), menu.Shown(Front(folder)).Redo);
        Assert.True(menu.Shown(Front(folder)).Undo.IsEnabled, "after the Redo, Undo stayed greyed");
    }

    /// <summary>A list that goes on failing is looked at twice and no more, and the next look finds it.</summary>
    [Fact]
    public async Task AListThatGoesOnFailingIsLookedAtTwiceAndTheNextLookFindsIt()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        var list = new ListThatFailsForAMoment(folder);
        var menu = new EditUndoMenu(() => folder.Folder, list.Open);
        list.FailTheNext(2);

        await menu.Refresh();
        Assert.Equal(2, list.Looks);
        Assert.Equal(new UndoMenuItem("Undo", false, null), menu.Shown(Front(folder)).Undo);

        await menu.Refresh();
        Assert.Equal(3, list.Looks);
        Assert.True(menu.Shown(Front(folder)).Undo.IsEnabled);
    }

    // ---- The window --------------------------------------------------------------------

    /// <summary>The Edit menu's first item is Loaded each time the menu opens, however it is opened: the list is judged again then.</summary>
    [Fact]
    public void OpeningTheEditMenuHasTheListJudgedAgain()
    {
        Assert.Contains("_editUndoItem.Loaded += (_, _) => JudgeTheEditMenuAgain();", WindowSource());
    }

    /// <summary>
    /// A greyed item's own key is off (Microsoft, Keyboard accelerators: "If a
    /// control is disabled, the associated accelerator is also disabled"), so
    /// while it is greyed the Edit title has the key, one of the two at a time.
    /// </summary>
    [Fact]
    public void AKeyPressedWhileTheItemIsGreyedHasTheListJudgedFirst()
    {
        string edit = WindowSource();
        Assert.Contains("_undoKeyWhileGreyed = KeyWhileGreyed(VirtualKey.Z, \"Ctrl+Z\", backward: true);", edit);
        Assert.Contains("_redoKeyWhileGreyed = KeyWhileGreyed(VirtualKey.Y, \"Ctrl+Y\", backward: false);", edit);
        Assert.Contains("_undoKeyWhileGreyed.IsEnabled = !undo.IsEnabled;", edit);
        Assert.Contains("_redoKeyWhileGreyed.IsEnabled = !redo.IsEnabled;", edit);
        int start = edit.IndexOf("private async void JudgeThenChoose(bool backward)", StringComparison.Ordinal);
        Assert.True(start >= 0, "JudgeThenChoose is gone");
        string body = edit[start..edit.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        int dialog = body.IndexOf("if (DialogGate.IsOpen(Content?.XamlRoot)) return;", StringComparison.Ordinal);
        int judged = body.IndexOf("await _editUndo.RefreshForAPress();", StringComparison.Ordinal);
        int chosen = body.IndexOf("ChooseEditItem(backward);", judged, StringComparison.Ordinal);
        Assert.True(dialog >= 0 && judged > dialog && chosen > judged, $"dialog {dialog}, judged {judged}, chosen {chosen}");
    }
}

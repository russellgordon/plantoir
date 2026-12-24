using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E1b: the Edit menu in the window. Its place between File and Course
/// with Undo (Ctrl+Z) and Redo (Ctrl+Y) on visible items; a focused text box
/// keeps its own undo; the re-read after a move keeps unsaved Course Settings
/// edits; the menu is judged again when a list's lock is given back, by an
/// event and never a timer.
/// </summary>
public sealed class EditMenuWindowTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-menu-window-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string AppFile(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", name));

    private static EditUndoMenu Menu(EditUndoFolder folder) => new(() => folder.Folder, _ => folder.List);

    /// <summary>Must-fail 1: Edit sits between File and Course, its two items visible with their keys.</summary>
    [Fact]
    public void TheEditMenuSitsBetweenFileAndCourseWithItsKeys()
    {
        string xaml = AppFile("MainWindow.xaml");
        int file = xaml.IndexOf("x:Name=\"FileMenu\"", StringComparison.Ordinal);
        int edit = xaml.IndexOf("<MenuBarItem x:Name=\"EditMenu\" Title=\"Edit\"", StringComparison.Ordinal);
        int course = xaml.IndexOf("x:Name=\"CourseMenu\"", StringComparison.Ordinal);
        Assert.True(file >= 0 && edit > file && course > edit, "Edit between File and Course");

        string editMenu = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("\"editUndo\", null, Key(VirtualKey.Z, VirtualKeyModifiers.Control, \"Ctrl+Z\")", editMenu);
        Assert.Contains("\"editRedo\", null, Key(VirtualKey.Y, VirtualKeyModifiers.Control, \"Ctrl+Y\")", editMenu);
        string menus = AppFile("MainWindow.Menus.cs");
        Assert.Contains("BuildEditMenu();", menus);
        Assert.Contains("FileMenu, EditMenu, CourseMenu", menus);
    }

    /// <summary>Must-fail 7: a focused text box's own undo runs; the step stays and no line is written.</summary>
    [Fact]
    public async Task AFocusedTextBoxUndoesItsOwnTextAndTheListIsUntouched()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        int boxUndos = 0;
        var box = new EditUndoTextBox(CanUndo: true, CanRedo: false, () => boxUndos++, () => { });
        var lines = new List<UndoTrailLine>();

        (UndoMenuItem undo, UndoMenuItem redo) = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O"), box);
        Assert.Equal("Undo", undo.Title);
        Assert.True(undo.IsEnabled);
        Assert.Equal("Redo", redo.Title);
        Assert.False(redo.IsEnabled);

        EditUndoChoice choice = await menu.Choose(true, undo, box, lines.Add);

        Assert.Equal(1, boxUndos);
        Assert.True(choice.ActedOnTheTextBox);
        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Empty(lines);
        Assert.Equal("Undo Add Section", menu.Shown(new UndoMenuFront(folder.Folder, "TST1O"), null).Undo.Title);
    }

    /// <summary>A text box that cannot undo: the item is greyed and choosing it does nothing at all.</summary>
    [Fact]
    public async Task AFocusedTextBoxWithNothingToUndoDoesNothing()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        int boxUndos = 0;
        var box = new EditUndoTextBox(CanUndo: false, CanRedo: false, () => boxUndos++, () => { });

        UndoMenuItem undo = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O"), box).Undo;
        EditUndoChoice choice = await menu.Choose(true, undo, box, null);

        Assert.False(undo.IsEnabled);
        Assert.Equal(0, boxUndos);
        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
    }

    /// <summary>Must-fail 8: the re-read keeps the window's copy of a course with unsaved edits, and reads the rest again.</summary>
    [Fact]
    public void TheReReadKeepsAnUnsavedCourseSettingsEdit()
    {
        var edited = new Course("TST1O", Path.Combine(_root, "TST1O"),
                                CourseConfiguration.FromBytes("""{"course_code":"TST1O","course_name":"Original"}"""u8.ToArray()));
        edited.Configuration.CourseName = "Typed, not saved";
        var untouched = new Course("TST2O", Path.Combine(_root, "TST2O"),
                                   CourseConfiguration.FromBytes("""{"course_code":"TST2O","course_name":"Two"}"""u8.ToArray()));
        var rereadOne = new Course("TST1O", Path.Combine(_root, "TST1O"),
                                   CourseConfiguration.FromBytes("""{"course_code":"TST1O","course_name":"Original"}"""u8.ToArray()));
        var rereadTwo = new Course("TST2O", Path.Combine(_root, "TST2O"),
                                   CourseConfiguration.FromBytes("""{"course_code":"TST2O","course_name":"Two, undone"}"""u8.ToArray()));

        List<Course> kept = CourseRereading.KeepingUnsavedEdits([rereadOne, rereadTwo], [edited, untouched]);

        Assert.Equal(2, kept.Count);
        Assert.Same(edited, kept[0]);
        Assert.Equal("Typed, not saved", kept[0].Configuration.CourseName);
        Assert.True(kept[0].Configuration.HasUnsavedChanges);
        Assert.Same(rereadTwo, kept[1]);
    }

    /// <summary>The window's re-read after a move goes through the keep, and selects the step's course.</summary>
    [Fact]
    public void TheWindowShowsTheResultKeepingUnsavedEdits()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("UndoResultShown.ShowTheResult(", edit);
        string model = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs"));
        Assert.Contains("CourseRereading.KeepingUnsavedEdits(", model);
    }

    /// <summary>The lock given back is heard after it is free: a hold taken in the handler with no wait is granted.</summary>
    [Fact]
    public void ALockGivenBackIsHeardOnceItIsFree()
    {
        var folder = new EditUndoFolder(_root, "A");
        UndoJournal journal = folder.List.Journal;
        int heard = 0;
        bool freeWhenHeard = false;
        bool inside = false;
        void Heard(UndoJournal given)
        {
            if (!ReferenceEquals(given, journal) || inside) return;
            heard++;
            inside = true;
            try
            {
                journal.WithLock(_ => { }, TimeSpan.Zero);
                freeWhenHeard = true;
            }
            catch (UndoJournalException) { }
            finally { inside = false; }
        }
        UndoJournal.LockGivenBack += Heard;
        try
        {
            journal.WithLock(_ => { });
        }
        finally
        {
            UndoJournal.LockGivenBack -= Heard;
        }
        Assert.Equal(1, heard);
        Assert.True(freeWhenHeard);
    }

    /// <summary>The window judges again on the event and on activation; no timer, no delay.</summary>
    [Fact]
    public void TheWindowIsRedrawnByEventsNeverATimer()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("EditMenuUndo.ListGivenBack +=", edit);
        Assert.Contains("EditMenuUndo.ListGivenBack -=", edit);
        Assert.Contains("Activated +=", edit);
        Assert.DoesNotContain("Task.Delay", edit);
        Assert.DoesNotContain("DispatcherTimer", edit);
        Assert.DoesNotContain("Thread.Sleep", edit);
    }

    /// <summary>
    /// Closing a window takes it from the front, which has the menu judged off
    /// the window's thread; the answer can land once the window has closed.
    /// Nobody catches what is thrown there (async void), so a closed window's
    /// content must not be asked for, or closing one of two windows can end
    /// Plantoir.
    /// </summary>
    [Fact]
    public void AnAnswerThatLandsAfterTheWindowClosedAsksNothingOfIt()
    {
        string edit = AppFile("MainWindow.EditMenu.cs").Replace("\r\n", "\n", StringComparison.Ordinal);
        string BodyOf(string signature)
        {
            int start = edit.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(start >= 0, signature + " is gone");
            return edit[start..edit.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        }
        string judged = BodyOf("private async void JudgeTheEditMenuAgain()");
        int awaited = judged.IndexOf("await _editUndo.Refresh();", StringComparison.Ordinal);
        int asked = judged.IndexOf("if (IsClosed) return;", awaited, StringComparison.Ordinal);
        Assert.True(awaited >= 0 && asked > awaited && asked < judged.IndexOf("TheBoxToActOn()", StringComparison.Ordinal),
                    "a closed window is asked for its text box");
        Assert.Contains("if (IsClosed || Content?.XamlRoot is not { } root) return null;", BodyOf("private Control? TheBoxToActOn()"));
        Assert.Contains("if (IsClosed || Content?.XamlRoot is not { } root) return false;", BodyOf("private bool FocusIsInTheMenus()"));
    }

    /// <summary>#1071 D5b, LOW 1: leaving the window raises Activated too; only a real activation counts as coming to the front.</summary>
    [Fact]
    public void LeavingTheWindowIsNotComingToTheFront()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("if (args.WindowActivationState != WindowActivationState.Deactivated) _editUndo.NoteCameToTheFront();", edit);
        Assert.Equal(2, edit.Split("NoteCameToTheFront()").Length);
    }

    /// <summary>
    /// #949 E1c, seen in the look (VM A): a step the menu's own server makes
    /// (Hide Pages…, Publish Pages…, in plantoir-mcp, another process) gives
    /// back no lock in this one, so Edit ▸ Undo stayed greyed after the hide.
    /// The window judges the menu again when its menu call ends.
    /// </summary>
    [Fact]
    public void AStepTheMenusServerMadeIsHeardWhenTheCallEnds()
    {
        string verbs = AppFile("MainWindow.Verbs.cs");
        int at = verbs.IndexOf("private void VerbsChanged()", StringComparison.Ordinal);
        Assert.True(at >= 0, "VerbsChanged is gone");
        string body = verbs.Substring(at, verbs.IndexOf("});", at, StringComparison.Ordinal) - at);
        Assert.Contains("JudgeTheEditMenuAgain()", body);
        Assert.Contains("IsRunning", body);
    }

    /// <summary>
    /// #949 E1b review, HIGH 1: each window has its own menu bar, so its Edit
    /// menu judges THIS window's working folder (the no-folder list when it
    /// has none), never the app's frontmost, which at this window's own
    /// activation may still be the window just left.
    /// </summary>
    [Fact]
    public void TheEditMenuJudgesItsOwnWindowsFolder()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("new EditMenuUndo(TheWindowsOwnFolder, TheEditMenusObsidian())", edit);
        Assert.DoesNotContain("App.FrontmostWorkingFolder", edit);
        Assert.Contains("Workspace.State == WorkspaceState.Ready ? Workspace.WorkspacePath : null", edit);
    }

    /// <summary>
    /// #949 E1b review, HIGH 2: another folder opened in the same window, or
    /// the folder becoming Ready at launch, judges the menu again (an event,
    /// never a timer), so a choice never moves a step in the folder just left.
    /// </summary>
    [Fact]
    public void TheWindowsFolderChangingJudgesTheMenuAgain()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        int at = edit.IndexOf("Workspace.PropertyChanged +=", StringComparison.Ordinal);
        Assert.True(at >= 0, "the Edit menu does not hear the window's folder change");
        string handler = edit.Substring(at, edit.IndexOf("};", at, StringComparison.Ordinal) - at);
        Assert.Contains("nameof(WorkspaceViewModel.WorkspacePath)", handler);
        Assert.Contains("nameof(WorkspaceViewModel.State)", handler);
        Assert.Contains("JudgeTheEditMenuAgain()", handler);
    }
}

using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #899 W8b-19a4a (the UI class 19a2 owed): a Rename folder held part way in
/// one window, seen from a second window on the same course. The Debug
/// build's <c>--rename-folder-holds-its-plan-for-tests</c> holds every
/// rename after its claim is taken and before its plan reads anything, until
/// this test's release file exists. While it is held, window 2's Course
/// Settings Save is disabled with <c>undo.wording.renameFolderUnderWayMenuReason</c>
/// on its status line (19b2), and the backup pane's Restore… is disabled (19b2b); once the rename has ended, both go ahead. Every wait is on an
/// element's state, never a fixed delay; the release file is created however
/// the test ends, before the app is closed.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderBusyUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFB3U";
    private const string HoldArgument = "--rename-folder-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-held-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameFolderBusyUiTests()
    {
        Directory.CreateDirectory(_releaseFolder);
    }

    // MARK: - Functions

    public void Dispose()
    {
        // Let the held rename go before the app is closed, however the test ended.
        if (!File.Exists(ReleaseFile)) File.WriteAllText(ReleaseFile, "");
        _app?.Dispose();
        try { Directory.Delete(_releaseFolder, recursive: true); } catch { }
    }

    /// <summary>The app's top-level window other than the main one: File ▸ New Window's.</summary>
    private static AutomationElement? SecondWindow(DrivenApp app)
    {
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        try
        {
            foreach (var top in app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)))
                if (top.Properties.NativeWindowHandle.ValueOrDefault != first
                    && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-" + Code)) is not null)
                    return top;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        return null;
    }

    /// <summary>The ContentDialog open in <paramref name="window"/>, or null.</summary>
    private static AutomationElement? DialogIn(AutomationElement window)
    {
        try
        {
            foreach (var popup in window.FindAllDescendants(cf => cf.ByClassName("Popup").And(cf.ByControlType(ControlType.Window))))
                if (popup.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is not null) return popup;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        return null;
    }

    /// <summary>
    /// One look inside <paramref name="window"/>; a look the tree refuses
    /// (E_UNEXPECTED while a window rebuilds its content, as window 2 does when
    /// the rename ends) is "not yet", as <c>DrivenApp.FirstOrNullOnce</c> treats it.
    /// </summary>
    private static AutomationElement? FirstIn(AutomationElement window, Func<ConditionFactory, ConditionBase> condition)
    {
        try { return window.FindFirstDescendant(condition); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static AutomationElement In(AutomationElement window, string automationId, string describedAs) =>
        Retry.WhileNull(() => FirstIn(window, cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new InvalidOperationException($"Never found {describedAs} (automation id '{automationId}').");

    /// <summary>
    /// A physical click on an element of window 2, asked again while Windows
    /// refuses to bring window 2 in front (window 1's sheet can hold the
    /// foreground for a moment); a refusal that lasts past the patience fails.
    /// </summary>
    private void ClickIn(AutomationElement window, string automationId, string describedAs)
    {
        string why = "";
        bool clicked = Retry.WhileFalse(() =>
        {
            try { _app!.ClickMiddleOf(In(window, automationId, describedAs), window); return true; }
            catch (InvalidOperationException error) { why = error.Message; return false; }
        }, Patience).Result;
        Assert.True(clicked, $"{describedAs} in window 2 could not be clicked: {why}");
    }

    /// <summary>The course's name in its settings file, or null while a write holds it.</summary>
    private static string? NameOnDisk(DrivenApp app)
    {
        try { return (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json")))?["course_name"]; }
        catch (IOException) { return null; }
    }

    /// <summary>Selects the backup in window 2's sidebar and presses its pane's Restore… (Restore from Backup…).</summary>
    private void PressRestoreFromBackup(AutomationElement window, string backupName)
    {
        var group = In(window, "backupsGroup", "the Backups group");
        try
        {
            if (group.Patterns.ExpandCollapse.IsSupported
                && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
                group.Patterns.ExpandCollapse.Pattern.Expand();
        }
        catch (System.Runtime.InteropServices.COMException) { }   // the row's click below says whether it is reachable
        ClickIn(window, "backup-" + backupName, "the backup's sidebar row");
        var restore = RestoreButtonIn(window);
        Assert.True(restore is not null, "the backup's pane shows no Restore… button");
        restore!.AsButton().Invoke();
    }

    /// <summary>The backup pane's Restore… in <paramref name="window"/>, as now drawn, or null.</summary>
    private static AutomationElement? RestoreButtonIn(AutomationElement window) =>
        Retry.WhileNull(() => FirstIn(window, cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button))), Patience).Result;

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    private static bool HasTheKeyboard(AutomationElement? element) =>
        element is not null && element.Properties.HasKeyboardFocus.ValueOrDefault;

    /// <summary>
    /// Ruling 282.1: the Rename Folder sheet is open in window 2 with a new
    /// name typed and the keyboard on Rename; window 1 renames another folder
    /// of the course, held. With no press, window 2's Rename greys, the line
    /// under the explanation says why in the mac's words, the box is not
    /// marked, and the keyboard is in the name's box and not on Cancel. The
    /// rename ends: Rename is back and the line gone.
    /// </summary>
    [UiFact]
    public void ARenameInAnotherWindowGreysTheOpenSheetsRenameAndSaysWhy()
    {
        _app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Rename Busy Course", new[] { "Concepts", "Extras" }),
                             extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string sentence = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["undo"]!["wording"]!["renameFolderUnderWay"]!.ToString().Replace("{course}", Code);

        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), Patience).Result;
        Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");

        // Window 2: the sheet, a new name, Rename live and holding the keyboard.
        ClickIn(second!, "sidebar-" + Code, "the course's sidebar entry");
        In(second!, "rename:Extras", "Rename Extras…").AsButton().Invoke();
        In(second!, "renameField", "the new name").AsTextBox().Text = "More";
        AutomationElement? Rename() => FirstIn(second!, cf => cf.ByAutomationId("PrimaryButton"));
        AutomationElement? Line() => FirstIn(second!, cf => cf.ByAutomationId("renameWaits"));
        DrivenApp.Until(() => EnabledOrFalse(Rename()), "window 2's Rename never became enabled");
        Assert.Null(Line());
        app.BringToFront(second);
        DrivenApp.FocusOn(Rename()!, "window 2's Rename");

        // Window 1: another folder's rename, now held.
        app.SelectCourse(Code);
        app.Find("rename:Concepts", "Rename Concepts…").AsButton().Invoke();
        app.Find("renameFolderDialog", "the Rename folder sheet");
        app.Find("renameField", "the new name").AsTextBox().Text = "Ideas";
        AutomationElement? FirstRename() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        DrivenApp.Until(() => EnabledOrFalse(FirstRename()), "window 1's Rename never became enabled");
        FirstRename()!.AsButton().Invoke();
        app.Find("renameSpinner", "window 1's spinner");

        // Window 2, untouched.
        DrivenApp.Until(() => Rename() is { } greyed && !greyed.IsEnabled && Line()?.Name == sentence,
                        "window 2's Rename did not grey with the line that says why");
        Assert.Null(FirstIn(second!, cf => cf.ByAutomationId("renameProblem")));
        Assert.Null(FirstIn(second!, cf => cf.ByAutomationId("renameFailure")));
        app.BringToFront(second);
        DrivenApp.Until(() => HasTheKeyboard(FirstIn(second!, cf => cf.ByAutomationId("renameField"))),
                        "the keyboard is not in the name's box after Rename greyed");

        // The rename ends: Rename is back, with nothing said.
        File.WriteAllText(ReleaseFile, "");
        DrivenApp.Until(() => EnabledOrFalse(Rename()) && Line() is null, "window 2's Rename did not come back once the rename had ended");
        In(second!, "CloseButton", "window 2's Cancel").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => DialogIn(second!) is null, Patience).Result, "Cancel left window 2's sheet up");
    }

    [UiFact]
    public void InASecondWindowAChangeAndRestoreWaitWhileARenameIsHeld_AndBothGoAheadAfter()
    {
        string backupName = "";
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Busy Course", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            backupName = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        // Window 2 first: once window 1's sheet is up, its window-level keys wait for it.
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), DrivenApp.LongEnough).Result;
        Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");

        // Window 2, on the same course, before window 1's sheet is up.
        ClickIn(second!, "sidebar-" + Code, "the course's sidebar entry");
        In(second!, "openFoldersHelpButton", "Course Settings");

        // Window 1: Rename… on a shared folder, then Rename; the rename is now held.
        app.SelectCourse(Code);
        app.Find("rename:Concepts", "Rename Concepts…").AsButton().Invoke();
        app.Find("renameFolderDialog", "the Rename folder sheet");
        app.Find("renameField", "the new name").AsTextBox().Text = "Ideas";
        var renameButton = Retry.WhileNull(() =>
        {
            var primary = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary is not null && primary.IsEnabled ? primary : null;
        }, Patience).Result;
        Assert.True(renameButton is not null, "the sheet's Rename never became enabled");
        renameButton!.AsButton().Invoke();

        // A change made in window 2 waits for the rename (#986).
        In(second!, "courseNameField", "Course name").AsTextBox().Text = "Held Rename Course";

        // The backup pane's Restore… is disabled before the click (#899
        // W8b-19b2b, which this class predates); its click refusal with the
        // one sentence stays as the backstop, proven by FolderRenameRefusalTests.
        var group = In(second!, "backupsGroup", "the Backups group");
        try
        {
            if (group.Patterns.ExpandCollapse.IsSupported
                && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
                group.Patterns.ExpandCollapse.Pattern.Expand();
        }
        catch (System.Runtime.InteropServices.COMException) { }
        ClickIn(second!, "backup-" + backupName, "the backup's sidebar row");
        Assert.True(Retry.WhileFalse(() => RestoreButtonIn(second!) is { } shown && !shown.IsEnabled, Patience).Result,
                    "the backup pane's Restore… is enabled while the rename is held");
        Assert.Null(DialogIn(second!));
        Assert.Equal("Rename Busy Course", NameOnDisk(app));

        // Let the rename go: window 1's sheet closes once it has ended, and the
        // app is still running (an absent sheet alone is what a crashed app
        // reads as too: the Rename sheet's deferral once crashed it here).
        File.WriteAllText(ReleaseFile, "");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null,
                                     TimeSpan.FromSeconds(60)).Result, "window 1's Rename sheet never closed");
        bool stillRunning;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(app.ProcessId);
            stillRunning = !process.HasExited;
        }
        catch (ArgumentException) { stillRunning = false; }   // no process with that id any more
        Assert.True(stillRunning, "Plantoir ended when the held rename ended");

        // Restore from Backup… asks its question, which the test cancels. The
        // rename's end rebuilds window 2's content, so window 2 is found again
        // and its backup row selected again.
        var secondAfter = Retry.WhileNull(() => SecondWindow(app), Patience).Result;
        Assert.True(secondAfter is not null, "window 2 was not found again after the rename");
        PressRestoreFromBackup(secondAfter!, backupName);
        var question = Retry.WhileNull(() =>
        {
            var dialog = DialogIn(secondAfter!);
            return dialog is not null && FirstIn(dialog, cf => cf.ByAutomationId("PrimaryButton")) is not null ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore from Backup… did not ask its question after the rename");
        In(question!, "CloseButton", "the question's Cancel").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => DialogIn(secondAfter!) is null, Patience).Result, "Cancel left the question up");

        // What waited was written once the rename ended.
        Assert.True(Retry.WhileFalse(() => NameOnDisk(app) == "Held Rename Course", Patience).Result,
                    $"the change made during the rename was never written: the file says \"{NameOnDisk(app)}\"");
    }
}

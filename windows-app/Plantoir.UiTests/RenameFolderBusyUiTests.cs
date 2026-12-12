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
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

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

    private static string UnderWay() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["undo"]!["wording"]!["renameFolderUnderWay"]!.ToString().Replace("{course}", Code);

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

    private static string StatusOf(AutomationElement window)
    {
        try { return window.FindFirstDescendant(cf => cf.ByAutomationId("savedConfirmation"))?.Properties.Name.ValueOrDefault ?? ""; }
        catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return ""; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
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

    /// <summary>Changes the course's name in a window's Course Settings and presses Save.</summary>
    private static void ChangeANameAndSave(AutomationElement window, string newName)
    {
        In(window, "courseNameField", "Course name").AsTextBox().Text = newName;
        Assert.True(Retry.WhileFalse(() => In(window, "saveButton", "Save").IsEnabled, Patience).Result, "Save never became enabled");
        In(window, "saveButton", "Save").AsButton().Invoke();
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

    [UiFact]
    public void ASecondWindowRefusesSaveAndRestoreWhileARenameIsHeld_AndBothGoAheadAfter()
    {
        string backupName = "";
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Busy Course", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            backupName = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string underWay = UnderWay();

        // Window 2 first: once window 1's sheet is up, its window-level keys wait for it.
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), TimeSpan.FromSeconds(30)).Result;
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

        // Save waits for the rename: disabled before the click, its line
        // reading the menu reason (#899 W8b-19b2, which this class predates).
        string menuReason = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["undo"]!["wording"]!["renameFolderUnderWayMenuReason"]!.ToString();
        In(second!, "courseNameField", "Course name").AsTextBox().Text = "Held Rename Course";
        Assert.True(Retry.WhileFalse(() => StatusOf(second!) == menuReason, Patience).Result,
                    $"Save's line reads \"{StatusOf(second!)}\", not the rename reason");
        Assert.False(In(second!, "saveButton", "Save").IsEnabled, "Save is enabled while the rename is held");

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

        // Save goes ahead: the claim is the course's, in every window. Window 2
        // shows the backup now, so Save is pressed in window 1's settings.
        ChangeANameAndSave(app.Window, "After Rename Course");
        Assert.True(Retry.WhileFalse(() => StatusOf(app.Window) is { Length: > 0 } line && line != underWay, Patience).Result,
                    $"Save's line still reads \"{StatusOf(app.Window)}\"");
    }
}

using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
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
/// Settings Save says <c>undo.wording.renameFolderUnderWay</c> on its status
/// line, and Restore from Backup… shows that sentence in an alert and asks
/// nothing; once the rename has ended, both go ahead. Every wait is on an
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
    private string _lastClickProblem = "none";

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

    private static AutomationElement In(AutomationElement window, string automationId, string describedAs) =>
        Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new InvalidOperationException($"Never found {describedAs} (automation id '{automationId}') in the second window.");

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

    /// <summary>Clicks the course in window 2's sidebar unless its Course name box is showing; null once it is.</summary>
    private string? SelectedAgain(AutomationElement window)
    {
        try
        {
            if (window.FindFirstDescendant(cf => cf.ByAutomationId("courseNameField")) is not null) return null;
            var entry = window.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-" + Code));
            if (entry is not null) _app!.ClickMiddleOf(entry, window);
        }
        catch (System.Runtime.InteropServices.COMException) { }
        catch (InvalidOperationException error) { _lastClickProblem = error.Message; }   // not brought in front this time: asked again
        return "not yet";
    }

    /// <summary>Changes the course's name in window 2's Course Settings and presses Save.</summary>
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
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        ClickIn(window, "backup-" + backupName, "the backup's sidebar row");
        var restore = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button))),
                                      Patience).Result;
        Assert.True(restore is not null, "the backup's pane shows no Restore… button");
        restore!.AsButton().Invoke();
    }

    [UiFact]
    public void ASecondWindowRefusesSaveAndRestoreWhileARenameIsHeld_AndBothGoAheadAfter()
    {
        string backupName = "";
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Busy Course", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            backupName = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses));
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

        // Save is refused on its own line with the one sentence.
        ChangeANameAndSave(second!, "Held Rename Course");
        Assert.True(Retry.WhileFalse(() => StatusOf(second!) == underWay, Patience).Result,
                    $"Save's line reads \"{StatusOf(second!)}\", not the rename sentence");

        // Restore from Backup… is refused in an alert with the one sentence, and asks nothing.
        PressRestoreFromBackup(second!, backupName);
        var alert = Retry.WhileNull(() => DialogIn(second!), Patience).Result;
        Assert.True(alert is not null, "Restore from Backup… showed nothing");
        Assert.True(alert!.FindFirstDescendant(cf => cf.ByName(underWay)) is not null,
                    "the alert does not read the rename sentence: " + string.Join(" | ", DrivenApp.TextsUnder(alert)));
        Assert.Null(alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")));
        alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => DialogIn(second!) is null, Patience).Result, "the alert did not close on OK");
        Assert.True(Retry.WhileNull(() => DialogIn(second!), TimeSpan.FromSeconds(2)).Result is null,
                    "a question opened after the refusal");

        // Let the rename go: window 1's sheet closes once it has ended.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null,
                                     TimeSpan.FromSeconds(60)).Result, "window 1's Rename sheet never closed");

        // Save goes ahead. The finished rename reloads the folder's courses, so
        // window 2 opens the course's settings again first.
        Assert.True(Retry.WhileFalse(() => SelectedAgain(second!) is null, Patience).Result,
                    "window 2 never showed the course's settings again after the rename; window 1's dialog: "
                    + (app.OpenDialog() is { } one ? string.Join(" | ", DrivenApp.TextsUnder(one)) : "none")
                    + "; window 2's dialog: " + (DialogIn(second!) is { } two ? string.Join(" | ", DrivenApp.TextsUnder(two)) : "none")
                    + "; last click: " + _lastClickProblem);
        ChangeANameAndSave(second!, "After Rename Course");
        Assert.True(Retry.WhileFalse(() => StatusOf(second!) is { Length: > 0 } line && line != underWay, Patience).Result,
                    $"Save's line still reads \"{StatusOf(second!)}\"");

        // Restore from Backup… asks its question, which the test cancels.
        PressRestoreFromBackup(second!, backupName);
        var question = Retry.WhileNull(() =>
        {
            var dialog = DialogIn(second!);
            return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is not null ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore from Backup… did not ask its question after the rename");
        question!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => DialogIn(second!) is null, Patience).Result, "Cancel left the question up");
    }
}

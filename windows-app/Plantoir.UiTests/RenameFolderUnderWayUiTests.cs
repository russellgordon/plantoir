using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #899 W8b-19b3: what a teacher sees while a Rename folder runs, through the
/// window, 19b1 to 19b3 together. The Debug build's
/// <c>--rename-folder-holds-its-plan-for-tests</c> holds the rename after its
/// claim is taken until this test's release file exists. While it is held:
/// window 1's sheet shows a spinner named <c>undo.wording.renameFolderUnderWaySpinner</c>
/// with the name field and Rename disabled; in window 2, the course's row
/// shows a spinner named <c>undo.wording.renameFolderUnderWaySidebarRow</c>,
/// the course menu leaves out Rename and Copy a Page, and the section menu Get
/// Ready for the Start of the Year… and Publish Pages… (ruling 209.18), with no
/// line saying why (#1014), the section's Preview is disabled with
/// <c>undo.wording.renameFolderUnderWayMenuReason</c> as its help text (19b2),
/// and a change made then waits (#986). Once the sheet has closed,
/// every one of them is as it was. Every wait is on an element's state, never
/// a fixed delay; the release file is created however the test ends.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderUnderWayUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFU3U";
    private const string HoldArgument = "--rename-folder-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-shown-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");
    private static string RowSpinnerId => "sidebar-" + Code + "-work";
    private static string SectionRowId => "sidebar-" + Code + "-section1";

    // MARK: - Initializer

    public RenameFolderUnderWayUiTests()
    {
        Directory.CreateDirectory(_releaseFolder);
    }

    // MARK: - Functions

    public void Dispose()
    {
        if (!File.Exists(ReleaseFile)) File.WriteAllText(ReleaseFile, "");
        _app?.Dispose();
        try { Directory.Delete(_releaseFolder, recursive: true); } catch { }
    }

    private static string Wording(string key) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["undo"]!["wording"]![key]!.ToString();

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

    private static AutomationElement? FirstIn(AutomationElement window, Func<ConditionFactory, ConditionBase> condition)
    {
        try { return window.FindFirstDescendant(condition); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static AutomationElement In(AutomationElement window, string automationId, string describedAs) =>
        Retry.WhileNull(() => FirstIn(window, cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new InvalidOperationException($"Never found {describedAs} (automation id '{automationId}').");

    private static string NameOf(AutomationElement element)
    {
        try { return element.Properties.Name.ValueOrDefault ?? ""; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
    }

    /// <summary>
    /// Whether a turning spinner's UI Automation name is <paramref name="word"/>.
    /// WinUI's own ProgressRing peer puts its localized indeterminate status
    /// before the name it is given while the ring is active ("Busy Renaming",
    /// measured in VM A): the word given is the name's end, after that status.
    /// </summary>
    private static bool SpinnerIsNamed(AutomationElement spinner, string word)
    {
        string name = NameOf(spinner);
        return name == word || name.EndsWith(" " + word, StringComparison.Ordinal);
    }

    private static string HelpTextOf(AutomationElement element)
    {
        try { return element.Properties.HelpText.ValueOrDefault ?? ""; }
        catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return ""; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
    }

    private static bool EnabledOrFalse(AutomationElement element)
    {
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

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

    /// <summary>The section's Preview in window 2: whether it is enabled, and its help text.</summary>
    private (bool Enabled, string HelpText) PreviewIn(AutomationElement window)
    {
        ClickIn(window, SectionRowId, "the section's sidebar row");
        var preview = In(window, "previewButton", "the section's Preview");
        return (EnabledOrFalse(preview), HelpTextOf(preview));
    }

    /// <summary>
    /// Opens the course row's menu in window 2 and answers whether Rename and
    /// Copy a Page from This Course… are in it and live, and whether any line
    /// reads <paramref name="reason"/> (none ever does, #1014); the menu is
    /// closed again with Escape.
    /// </summary>
    private (bool RenameEnabled, bool ReasonShown, bool CopyEnabled) CourseMenuIn(AutomationElement window, string reason)
    {
        var row = In(window, "sidebar-" + Code, "the course's sidebar row");
        _app!.BringToFront(window);
        Mouse.RightClick(DrivenApp.MiddleOf(row, window.BoundingRectangle));
        var desktop = _app.Desktop;
        // Always in the menu, so it says the menu is open.
        Assert.True(Retry.WhileNull(() => MenuItemIn(desktop, "Show in File Explorer"), Patience).Result is not null, "the course row's menu did not open in window 2");
        bool renameEnabled = MenuItemIn(desktop, "Rename") is { } rename && EnabledOrFalse(rename);
        bool reasonShown = FirstIn(desktop, cf => cf.ByName(reason).And(cf.ByControlType(ControlType.MenuItem))) is not null;
        bool copyEnabled = MenuItemIn(desktop, Plantoir.Core.Models.CopyPageWording.Templates["menuItem"]) is { } copy && EnabledOrFalse(copy);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(
            () => MenuItemIn(desktop, "Show in File Explorer") is null, Patience).Result,
            "the course row's menu did not close on Escape");
        return (renameEnabled, reasonShown, copyEnabled);
    }

    private static AutomationElement? MenuItemIn(AutomationElement within, string name) =>
        FirstIn(within, cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));

    /// <summary>
    /// #1067 W3: opens the section row's menu in window 2 and answers whether
    /// Get Ready for the Start of the Year… and Publish Pages… are in it and
    /// live, and whether any line reads <paramref name="reason"/>; the menu is
    /// closed again with Escape.
    /// </summary>
    private (bool GetReadyEnabled, bool PublishPagesEnabled, bool ReasonShown) SectionMenuIn(AutomationElement window, string reason)
    {
        string getReady = Plantoir.Core.Assist.StartOfYearWording.MenuItem;
        var row = In(window, SectionRowId, "the section's sidebar row");
        _app!.BringToFront(window);
        Mouse.RightClick(DrivenApp.MiddleOf(row, window.BoundingRectangle));
        var desktop = _app.Desktop;
        Assert.True(Retry.WhileNull(() => MenuItemIn(desktop, "Show in File Explorer"), Patience).Result is not null, "the section row's menu did not open in window 2");
        bool getReadyEnabled = MenuItemIn(desktop, getReady) is { } item && EnabledOrFalse(item);
        bool publishEnabled = MenuItemIn(desktop, "Publish Pages…") is { } publish && EnabledOrFalse(publish);
        bool reasonShown = MenuItemIn(desktop, reason) is not null;
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(
            () => MenuItemIn(desktop, "Show in File Explorer") is null, Patience).Result,
            "the section row's menu did not close on Escape");
        return (getReadyEnabled, publishEnabled, reasonShown);
    }

    private static void AssertStillRunning(DrivenApp app, string when)
    {
        bool stillRunning;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(app.ProcessId);
            stillRunning = !process.HasExited;
        }
        catch (ArgumentException) { stillRunning = false; }
        Assert.True(stillRunning, "Plantoir ended " + when);
    }

    /// <summary>
    /// Changes the name and finishes the edit: a field that has the keyboard
    /// is still being typed in until Return (#986), one that has not is
    /// finished as it changes.
    /// </summary>
    private static bool ChangeTheName(AutomationElement field, string name)
    {
        field.AsTextBox().Text = name;
        bool hasTheKeyboard = field.Properties.HasKeyboardFocus.ValueOrDefault;
        if (hasTheKeyboard) Keyboard.Type(VirtualKeyShort.RETURN);
        return hasTheKeyboard;
    }

    /// <summary>The course's name in its settings file, or null while a write holds it.</summary>
    private static string? NameOnDisk(DrivenApp app)
    {
        try { return (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json")))?["course_name"]; }
        catch (IOException) { return null; }
    }

    [UiFact]
    public void ARenameUnderWayShowsOnTheSheetAndTheRowAndGreysWhatItHolds_AndAllComesBackAfter()
    {
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Shown Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string spinnerWord = Wording("renameFolderUnderWaySpinner");
        string rowWord = Wording("renameFolderUnderWaySidebarRow");
        string reason = Wording("renameFolderUnderWayMenuReason");

        // Window 2 first: once window 1's sheet is up, its window-level keys wait for it.
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), TimeSpan.FromSeconds(30)).Result;
        Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");

        // As they are before the rename.
        var previewBefore = PreviewIn(second!);
        var menuBefore = CourseMenuIn(second!, reason);
        Assert.True(menuBefore.RenameEnabled, "the course menu's Rename is disabled before any rename");
        Assert.False(menuBefore.ReasonShown, "the course menu shows the rename reason before any rename");
        Assert.True(menuBefore.CopyEnabled, "the course menu's Copy a Page is disabled before any rename");
        var sectionMenuBefore = SectionMenuIn(second!, reason);
        Assert.True(sectionMenuBefore.GetReadyEnabled, "the section menu's Get Ready is disabled before any rename");
        Assert.True(sectionMenuBefore.PublishPagesEnabled, "the section menu's Publish Pages… is not offered before any rename");
        Assert.False(sectionMenuBefore.ReasonShown, "the section menu shows the rename reason before any rename");
        Assert.Null(FirstIn(second!, cf => cf.ByAutomationId(RowSpinnerId)));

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

        // The sheet: its spinner, named by the contract; the field and Rename disabled.
        var spinner = app.Find("renameSpinner", "the Rename sheet's spinner");
        Assert.True(Retry.WhileFalse(() => SpinnerIsNamed(spinner, spinnerWord), Patience).Result,
                    $"the sheet's spinner is named \"{NameOf(spinner)}\", not \"{spinnerWord}\"");
        Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(app.Find("renameField", "the new name")), Patience).Result,
                    "the name field stayed enabled while the rename runs");
        Assert.False(EnabledOrFalse(app.OpenDialog()!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!),
                     "Rename stayed enabled while the rename runs");

        // Window 2: the course's row shows its spinner, named by the contract.
        var rowSpinner = In(second!, RowSpinnerId, "the course row's spinner");
        Assert.True(Retry.WhileFalse(() => SpinnerIsNamed(rowSpinner, rowWord), Patience).Result,
                    $"the row's spinner is named \"{NameOf(rowSpinner)}\", not \"{rowWord}\"");
        // 19b review 1, LOW 5: and the row itself says it, as its help text, for Narrator.
        Assert.True(Retry.WhileFalse(() => HelpTextOf(In(second!, "sidebar-" + Code, "the course's sidebar row")).Contains(rowWord), Patience).Result,
                    "the course row's help text does not say the work under way");

        // The course menu leaves Rename and Copy a Page out, and says nothing (#1014).
        var menuDuring = CourseMenuIn(second!, reason);
        Assert.False(menuDuring.RenameEnabled, "the course menu's Rename is enabled while a rename runs");
        Assert.False(menuDuring.ReasonShown, "the course menu still shows the rename reason");
        Assert.False(menuDuring.CopyEnabled, "the course menu's Copy a Page is enabled while a rename runs");

        // #1067 W3: the section menu leaves out Get Ready, and Publish Pages… with it (ruling 209.18).
        var sectionMenuDuring = SectionMenuIn(second!, reason);
        Assert.False(sectionMenuDuring.GetReadyEnabled, "the section menu's Get Ready is enabled while a rename runs");
        Assert.False(sectionMenuDuring.PublishPagesEnabled, "the section menu's Publish Pages… is offered while a rename runs");
        Assert.False(sectionMenuDuring.ReasonShown, "the section menu still shows the rename reason");

        // 19b2: the section's Preview is disabled, the reason its help text.
        ClickIn(second!, SectionRowId, "the section's sidebar row");
        Assert.True(Retry.WhileFalse(() =>
        {
            var preview = FirstIn(second!, cf => cf.ByAutomationId("previewButton"));
            return preview is not null && !EnabledOrFalse(preview) && HelpTextOf(preview).Contains(reason);
        }, Patience).Result, "the section's Preview is not disabled with the rename reason as its help text");

        // A change made now waits for the rename (#986).
        ClickIn(second!, "sidebar-" + Code, "the course's sidebar row");
        In(second!, "courseNameField", "Course name").AsTextBox().Text = "Held Rename Course";
        Assert.NotEqual("Held Rename Course", NameOnDisk(app));

        // Let the rename go: the sheet closes, and the app is still running.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null,
                                     TimeSpan.FromSeconds(60)).Result, "window 1's Rename sheet never closed");
        AssertStillRunning(app, "when the held rename ended");

        // Every one of them is as it was.
        var secondAfter = Retry.WhileNull(() => SecondWindow(app), Patience).Result;
        Assert.True(secondAfter is not null, "window 2 was not found again after the rename");
        Assert.True(Retry.WhileFalse(() => FirstIn(secondAfter!, cf => cf.ByAutomationId(RowSpinnerId)) is null, Patience).Result,
                    "the course row's spinner is still shown after the rename");
        Assert.True(Retry.WhileFalse(() => !HelpTextOf(In(secondAfter!, "sidebar-" + Code, "the course's sidebar row")).Contains(rowWord), Patience).Result,
                    "the course row's help text still says the work under way after the rename");
        var menuAfter = CourseMenuIn(secondAfter!, reason);
        Assert.Equal(menuBefore, menuAfter);
        Assert.Equal(sectionMenuBefore, SectionMenuIn(secondAfter!, reason));
        Assert.True(Retry.WhileFalse(() => PreviewIn(secondAfter!) == previewBefore, Patience).Result,
                    "the section's Preview is not as it was before the rename");
        ClickIn(secondAfter!, "sidebar-" + Code, "the course's sidebar row");
        Assert.True(Retry.WhileFalse(() => NameOnDisk(app) == "Held Rename Course", Patience).Result,
                    "the change made during the rename was never written");
        bool hadTheKeyboard = ChangeTheName(In(secondAfter!, "courseNameField", "Course name"), "After Rename Course");
        Assert.True(Retry.WhileFalse(() => NameOnDisk(app) == "After Rename Course", Patience).Result,
                    $"a change made after the rename was not written (the field had the keyboard: {hadTheKeyboard})");
        AssertStillRunning(app, "at the end of the test");
    }
}

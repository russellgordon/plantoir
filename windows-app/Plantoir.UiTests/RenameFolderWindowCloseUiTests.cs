using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #899 W8b-20b1, through the real windows: the Rename sheet is modal over its
/// window, so closing the WINDOW is how a teacher leaves a rename that is only
/// planning. A rename held while it plans (19a4a's argument) in window 2 is
/// halted when window 2 closes: window 1 gets the course back at once (Save
/// works again before the held plan is let go), and once it is let go nothing
/// on disk has changed and the app is still running. Every wait is on an
/// element's state or the release file, never a sleep.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderWindowCloseUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFW3U";
    private const string HoldArgument = "--rename-folder-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-window-close-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameFolderWindowCloseUiTests()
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

    private static AutomationElement? FirstIn(AutomationElement window, Func<ConditionFactory, ConditionBase> condition)
    {
        try { return window.FindFirstDescendant(condition); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static AutomationElement In(AutomationElement window, string automationId, string describedAs) =>
        Retry.WhileNull(() => FirstIn(window, cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new InvalidOperationException($"Never found {describedAs} (automation id '{automationId}').");

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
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

    /// <summary>The course's name in its settings file, or null while a write holds it.</summary>
    private static string? NameOnDisk(DrivenApp app)
    {
        try { return (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json")))?["course_name"]; }
        catch (IOException) { return null; }
    }

    [UiFact]
    public void ClosingTheWindowWhileItsRenamePlansHaltsItGivesTheCourseBackAndChangesNothing()
    {
        string courseFolder = "";
        _app = new DrivenApp(courses =>
        {
            courseFolder = Path.Combine(courses, Code);
            EndToEnd.WriteCourse(courses, Code, "Rename Window Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        // Window 1 on the course's settings.
        app.SelectCourse(Code);
        app.Find("courseNameField", "Course name");

        // Window 2, on the same course: Rename… on a shared folder, then Rename; held while it plans.
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), TimeSpan.FromSeconds(30)).Result;
        Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");
        ClickIn(second!, "sidebar-" + Code, "the course's sidebar entry");
        In(second!, "rename:Concepts", "Rename Concepts…").AsButton().Invoke();
        var sheet = Retry.WhileNull(() => DialogIn(second!), Patience).Result;
        Assert.True(sheet is not null, "the Rename sheet did not open in window 2");
        In(sheet!, "renameField", "the new name").AsTextBox().Text = "Ideas";
        var renameButton = Retry.WhileNull(() =>
        {
            var primary = FirstIn(sheet!, cf => cf.ByAutomationId("PrimaryButton"));
            return EnabledOrFalse(primary) ? primary : null;
        }, Patience).Result;
        Assert.True(renameButton is not null, "the sheet's Rename never became enabled");
        renameButton!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(FirstIn(sheet!, cf => cf.ByAutomationId("renameField"))), Patience).Result,
                    "the name field stayed enabled: the rename did not start");

        // While it plans, window 1's change waits for it.
        app.Find("courseNameField", "Course name").AsTextBox().Text = "Closed Window Course";

        Assert.NotEqual("Closed Window Course", NameOnDisk(app));

        // Close window 2 with its sheet up: the rename still planning is halted.
        second!.AsWindow().Close();
        Assert.True(Retry.WhileFalse(() => SecondWindow(app) is null, Patience).Result, "window 2 did not close");
        AssertStillRunning(app, "when window 2 closed");

        // The course is given back at once, the plan still held: what waited in window 1 is written.
        Assert.True(Retry.WhileFalse(() => NameOnDisk(app) == "Closed Window Course", Patience).Result,
                    "the change was not written after window 2 closed: the rename still holds the course");
        Assert.False(File.Exists(ReleaseFile), "the plan was let go before the course came back");

        // Let the held plan go: it stops at its next check and writes nothing.
        File.WriteAllText(ReleaseFile, "");
        AssertStillRunning(app, "when the halted plan was let go");
        Assert.True(Directory.Exists(Path.Combine(courseFolder, "Concepts")), "the folder lost its old name");
        Assert.False(Directory.Exists(Path.Combine(courseFolder, "Ideas")), "the halted rename made the new folder");
        AssertStillRunning(app, "at the end of the test");
    }
}

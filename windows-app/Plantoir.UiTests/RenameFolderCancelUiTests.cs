using System.Text.Json.Nodes;
using FlaUI.Core.WindowsAPI;
using FlaUI.Core.Input;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;

namespace Plantoir.UiTests;

/// <summary>
/// #899 W8b-20a2, through the real window: a Rename folder held while it
/// plans (19a4a's argument) is halted by the sheet's own Cancel. The sheet
/// closes, the course is given back at once (a change is written before the
/// held plan is let go), and once it is let go nothing on disk has changed.
/// Every wait is on an element's state or the release file, never a sleep.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderCancelUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFC3U";
    private const string HoldArgument = "--rename-folder-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-cancel-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameFolderCancelUiTests()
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

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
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
    public void CancelWhileTheRenamePlansClosesTheSheetGivesTheCourseBackAndChangesNothing()
    {
        string courseFolder = "";
        _app = new DrivenApp(courses =>
        {
            courseFolder = Path.Combine(courses, Code);
            EndToEnd.WriteCourse(courses, Code, "Rename Cancel Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        // Rename… on a shared folder, then Rename: the rename is now held while it plans.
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
        Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(app.Find("renameField", "the new name")), Patience).Result,
                    "the name field stayed enabled: the rename did not start");

        // Cancel is enabled while the rename only plans, and halts it: the sheet closes.
        var cancel = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(EnabledOrFalse(cancel), "the sheet's Cancel is disabled while the rename only plans");
        cancel!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null, Patience).Result,
                    "the Rename sheet did not close at Cancel");

        // The course is given back at once, the plan still held: a change is written.
        bool hadTheKeyboard = ChangeTheName(app.Find("courseNameField", "Course name"), "Cancelled Rename Course");
        Assert.True(Retry.WhileFalse(() => NameOnDisk(app) == "Cancelled Rename Course", Patience).Result,
                    $"no change was written after Cancel (the field had the keyboard: {hadTheKeyboard}): the halted rename still holds the course");
        Assert.False(File.Exists(ReleaseFile), "the plan was let go before the course came back");

        // Let the held plan go: it stops at its next check and writes nothing.
        File.WriteAllText(ReleaseFile, "");
        AssertStillRunning(app, "when the halted plan was let go");
        Assert.True(Directory.Exists(Path.Combine(courseFolder, "Concepts")), "the folder lost its old name");
        Assert.False(Directory.Exists(Path.Combine(courseFolder, "Ideas")), "the halted rename made the new folder");
        Assert.Null(app.FindOrNull("renameFolderDialog", TimeSpan.Zero));
        AssertStillRunning(app, "at the end of the test");
    }
}

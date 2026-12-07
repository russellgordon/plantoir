using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;

namespace Plantoir.UiTests;

/// <summary>
/// #899 W8b-20b1 and 20b2, through the real window: closing the last window
/// while a Rename folder runs. (a) A rename held while it plans (19a4a's
/// argument) is halted and the close goes straight through: the app ends,
/// asking nothing (a rename is not in the quit question's counts), and the
/// folder keeps its old name. (b) A rename held once its swap has begun
/// (20b2's argument) is waited for, asking nothing: the window stays up until
/// the swap is let go and has ended, then the app ends with the folder
/// renamed whole. Every wait is on the process, an element's state or the
/// release file; the one bounded wait is (b)'s check that the app has NOT
/// ended, which has no event to wait on.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderCloseUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFQ3U";
    private const string PlanArgument = "--rename-folder-holds-its-plan-for-tests";
    private const string SwapArgument = "--rename-folder-holds-its-swap-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    /// <summary>How long a close with nothing to wait for may take to end the process.</summary>
    private static readonly TimeSpan EndsWithin = TimeSpan.FromSeconds(30);
    /// <summary>How long (b) watches the process NOT end once the window is closed.</summary>
    private static readonly TimeSpan StaysUpFor = TimeSpan.FromSeconds(5);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-close-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameFolderCloseUiTests()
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

    /// <summary>Waits on the process itself: true once it has ended.</summary>
    private static bool EndsWithinTime(DrivenApp app, TimeSpan within)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(app.ProcessId);
            return process.WaitForExit(within);
        }
        catch (ArgumentException) { return true; }   // already gone
    }

    /// <summary>Launches with <paramref name="holdArgument"/>, opens Rename on Concepts and presses Rename (to "Ideas"); returns the course folder.</summary>
    private string StartARenameHeldBy(string holdArgument)
    {
        string courseFolder = "";
        _app = new DrivenApp(courses =>
        {
            courseFolder = Path.Combine(courses, Code);
            EndToEnd.WriteCourse(courses, Code, "Rename Close Course", new[] { "Concepts" });
            File.WriteAllText(Path.Combine(courseFolder, "Concepts", "Idea 1.md"), "---\ntitle: Idea 1\n---\nIdea one.\n");
        }, extraArguments: new[] { holdArgument, ReleaseFile });
        var app = _app;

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
        return courseFolder;
    }

    [UiFact]
    public void ClosingTheWindowWhileTheRenamePlansEndsTheAppAtOnceAndKeepsTheOldName()
    {
        string courseFolder = StartARenameHeldBy(PlanArgument);
        var app = _app!;

        // Held while it plans: Cancel is enabled (nothing written yet).
        Assert.True(EnabledOrFalse(app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))),
                    "the sheet's Cancel is disabled: the rename is not only planning");

        app.Window.Close();

        Assert.True(EndsWithinTime(app, EndsWithin), "Plantoir did not end: the close waited for, or asked about, a rename that only plans");
        Assert.False(File.Exists(ReleaseFile), "the plan was let go before the app ended");
        Assert.True(Directory.Exists(Path.Combine(courseFolder, "Concepts")), "the folder lost its old name");
        Assert.True(File.Exists(Path.Combine(courseFolder, "Concepts", "Idea 1.md")));
        Assert.False(Directory.Exists(Path.Combine(courseFolder, "Ideas")), "the halted rename made the new folder");
    }

    [UiFact]
    public void ClosingTheWindowDuringTheSwapWaitsAskingNothingAndEndsWithTheFolderRenamedWhole()
    {
        string courseFolder = StartARenameHeldBy(SwapArgument);
        var app = _app!;

        // Held in its swap: Cancel greys as the swap is marked.
        Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))),
                                     Patience).Result,
                    "the sheet's Cancel stayed enabled: the swap never began");

        app.Window.Close();

        // The close waits for the swap: the app stays, and the only dialog up is the rename's own sheet.
        Assert.False(EndsWithinTime(app, StaysUpFor), "Plantoir ended while the swap was held: the close did not wait for it");
        var shown = app.OpenDialog();
        Assert.True(shown is not null && shown.AutomationId == "renameFolderDialog",
                    "the close asked something: the dialog up is " + (shown?.Name ?? "none"));
        Assert.True(Directory.Exists(Path.Combine(courseFolder, "Concepts")), "the held swap moved the folder before it was let go");

        // Let the swap go: it finishes whole, and then the close goes through.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(EndsWithinTime(app, EndsWithin), "Plantoir did not end once the swap had ended");
        Assert.True(Directory.Exists(Path.Combine(courseFolder, "Ideas")), "the folder was not renamed");
        Assert.True(File.Exists(Path.Combine(courseFolder, "Ideas", "Idea 1.md")), "the page did not move with its folder");
        Assert.False(Directory.Exists(Path.Combine(courseFolder, "Concepts")), "the old folder is still there: the rename is half done");
        string settings = File.ReadAllText(Path.Combine(courseFolder, "course_config.json"));
        Assert.Contains("\"Ideas\"", settings);
        Assert.DoesNotContain("\"Concepts\"", settings);
    }
}

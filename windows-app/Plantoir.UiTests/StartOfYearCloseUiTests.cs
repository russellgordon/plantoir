using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #912 C, through the real window (Russell's ruling of 2026-12-12: "Wait for
/// Go to finish, then close, as Rename Folder does."): Get Ready's Go held by
/// the Debug build's <c>--start-of-year-go-holds-for-tests</c> (after its mark
/// has begun, before it changes anything), then the last window closed. The
/// app does not end, and the only dialog up is the Get Ready sheet; once the
/// release file exists, Go finishes whole and the app ends. A copy of
/// <c>RenameFolderCloseUiTests</c> case (b): every wait is on the process, an
/// element or the release file; the one bounded wait is the check that the
/// app has NOT ended, which has no event to wait on.
/// </summary>
[Collection("drives the real app")]
public sealed class StartOfYearCloseUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "SOY2W";
    private const string HoldArgument = "--start-of-year-go-holds-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    /// <summary>How long a close with nothing left to wait for may take to end the process.</summary>
    private static readonly TimeSpan EndsWithin = TimeSpan.FromSeconds(30);
    /// <summary>How long the test watches the process NOT end once the window is closed.</summary>
    private static readonly TimeSpan StaysUpFor = TimeSpan.FromSeconds(5);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-start-of-year-close-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public StartOfYearCloseUiTests()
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

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>Two classes and two concepts: Day 2 and Watt go into draft (StartOfYearRestoreOfferUiTests' course).</summary>
    private static void WriteTheCourse(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, Code);
        var utf8 = new UTF8Encoding(false);
        Directory.CreateDirectory(Path.Combine(dir, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
        Directory.CreateDirectory(Path.Combine(dir, "Media"));
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            "{\"course_code\":\"" + Code + "\",\"course_name\":\"Start of the Year Close\",\"num_sections\":1,\"section_numbers\":[1]," +
            "\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"shared_files\":[],\"per_section_files\":[]}", utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {Code}\n", utf8);
        void Class(string title, string link) => File.WriteAllText(Path.Combine(dir, "section1", "All Classes", title + ".md"),
            $"---\ncreated: 2026-09-08T07:00:00.000-0400\npublish: true\n---\nSee [[{link}]].\n", utf8);
        void Concept(string title) => File.WriteAllText(Path.Combine(dir, "Concepts", title + ".md"),
            "---\ncreatedForSection1: 2026-09-08T07:00:00.000-0400\npublishForSection1: true\n---\n", utf8);
        Class("Unit 1, Day 1", "Ohm's Law");
        Class("Unit 1, Day 2", "Watt");
        Concept("Ohm's Law");
        Concept("Watt");
    }

    [UiFact]
    public void ClosingTheWindowWhileGoRunsWaitsAskingNothingAndEndsWithGoFinishedWhole()
    {
        _app = new DrivenApp(WriteTheCourse, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string dayTwo = Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", "Unit 1, Day 2.md");

        app.PressRowMenuItem($"sidebar-{Code}-section1", StartOfYearWording.MenuItem);
        var sheet = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name == StartOfYearWording.GoButton ? dialog : null;
        }, Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(sheet is not null, "the Get Ready sheet never showed Go: " + app.AnsweredSoFar);
        sheet!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();

        // Go is held: the sheet's Cancel greys while it runs (#912 W14).
        Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))),
                                     Patience).Result,
                    "the sheet's Cancel stayed enabled: Go never started");

        app.Window.Close();

        // The close waits for Go: the app stays, and the only dialog up is the Get Ready sheet.
        Assert.False(EndsWithinTime(app, StaysUpFor), "Plantoir ended while Go was held: the close did not wait for it");
        var shown = app.OpenDialog();
        Assert.True(shown is not null && shown.AutomationId == "startOfYearDialog",
                    "the close asked something: the dialog up is " + (shown?.Name ?? "none"));
        Assert.Contains("publish: true", File.ReadAllText(dayTwo));

        // Let Go go: it finishes whole, and then the close goes through.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(EndsWithinTime(app, EndsWithin), "Plantoir did not end once Go had ended");
        Assert.DoesNotContain("publish: true", File.ReadAllText(dayTwo));
    }

    /// <summary>
    /// #912 D (the mac's pm-2, Russell's round 9): while Go runs, the sheet's wheel is
    /// spoken as the contract's startOfYear.wording.wheel. WinUI's ProgressRing puts
    /// "Busy" in front of the name (ruled acceptable in 19b3), so the name is matched
    /// by containment.
    /// </summary>
    [UiFact]
    public void TheWheelWhileGoRunsIsSpokenAsTheContractSays()
    {
        string expected = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["startOfYear"]!["wording"]!["wheel"]!.ToString();
        _app = new DrivenApp(WriteTheCourse, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        app.PressRowMenuItem($"sidebar-{Code}-section1", StartOfYearWording.MenuItem);
        var sheet = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name == StartOfYearWording.GoButton ? dialog : null;
        }, Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(sheet is not null, "the Get Ready sheet never showed Go: " + app.AnsweredSoFar);
        sheet!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();

        var wheel = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("startOfYearWorking")),
                                    Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(wheel is not null, "the sheet showed no wheel while Go was held");
        string name = wheel!.Name ?? "";
        Assert.True(name.Contains(expected, StringComparison.Ordinal), $"the wheel is spoken as \"{name}\", not \"{expected}\"");

        File.WriteAllText(ReleaseFile, "");
    }
}

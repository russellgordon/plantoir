using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #899 Win-27: what a teacher sees while a Rename Course runs, through the
/// window. The Debug build's <c>--rename-course-holds-its-plan-for-tests</c>
/// holds the rename on its worker, after its claim is taken, until this
/// test's release file exists. While it is held: the course's row shows a
/// spinner named <c>undo.wording.renameCourseUnderWaySidebarRow</c> and says
/// it as its help text; the window keeps answering (the row's menu opens),
/// and that menu leaves Rename out, with no line saying why (#1014,
/// ruling 209.19); another course's menu still offers it. Once released, the course shows under its
/// new code with no spinner. Every wait is on an element's state, never a
/// fixed delay; the release file is created however the test ends.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameCourseUnderWayUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RCU3U";
    private const string NewCode = "RCX3U";
    private const string OtherCode = "RCO3U";
    private const string HoldArgument = "--rename-course-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-course-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameCourseUnderWayUiTests()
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

    private AutomationElement? FirstIn(Func<ConditionFactory, ConditionBase> condition)
    {
        try { return _app!.Window.FindFirstDescendant(condition); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static string NameOf(AutomationElement element)
    {
        try { return element.Properties.Name.ValueOrDefault ?? ""; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
    }

    /// <summary>A turning ring's name: WinUI puts its own status first ("Busy …"), so the word is the name's end.</summary>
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

    /// <summary>
    /// Opens a course row's menu and answers whether Rename is in it and live,
    /// and whether any line reads <paramref name="reason"/> (none ever does,
    /// #1014); the menu is closed again with Escape.
    /// </summary>
    private (bool RenameEnabled, bool ReasonShown) CourseMenuOf(string code, string reason)
    {
        var row = _app!.Find("sidebar-" + code, "the sidebar row of " + code);
        _app.BringToFront();
        Mouse.RightClick(DrivenApp.MiddleOf(row, _app.Window.BoundingRectangle));
        var desktop = _app.Desktop;
        AutomationElement? Item(string name)
        {
            try { return desktop.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem))); }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }
        // Always in the menu, so it says the menu is open.
        Assert.True(Retry.WhileNull(() => Item("Show in File Explorer"), Patience).Result is not null, $"the menu of {code}'s row did not open: the window stopped answering");
        bool renameEnabled = Item("Rename") is { } rename && EnabledOrFalse(rename);
        bool reasonShown = Item(reason) is not null;
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => Item("Show in File Explorer") is null, Patience).Result,
                    $"the menu of {code}'s row did not close on Escape");
        return (renameEnabled, reasonShown);
    }

    [UiFact]
    public void ARenameCourseUnderWayShowsItsRingAndGreysItsRename_AndTheCourseShowsUnderItsNewCodeAfter()
    {
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Course Shown", new[] { "Concepts" });
            EndToEnd.WriteCourse(courses, OtherCode, "Other Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string rowWord = Wording("renameCourseUnderWaySidebarRow");
        string reason = Wording("renameCourseUnderWayMenuReason");
        string folderRowWord = Wording("renameFolderUnderWaySidebarRow");
        string spinnerId = "sidebar-" + Code + "-work";

        // Before: no ring, Rename enabled, no reason.
        Assert.Null(FirstIn(cf => cf.ByAutomationId(spinnerId)));
        var before = CourseMenuOf(Code, reason);
        Assert.True(before.RenameEnabled, "Rename is disabled before any rename");
        Assert.False(before.ReasonShown, "the rename reason shows before any rename");

        // Rename RCU3U to RCX3U; the step is now held on its worker.
        app.PressRowMenuItem("sidebar-" + Code, "Rename");
        app.Find("renameField", "the course code field").AsTextBox().Text = NewCode;
        var renameButton = Retry.WhileNull(() =>
        {
            var primary = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary is not null && primary.IsEnabled ? primary : null;
        }, Patience).Result;
        Assert.True(renameButton is not null, "the Rename Course sheet's Rename never became enabled");
        renameButton!.AsButton().Invoke();

        // The row's ring, in the course's words (not the folder's), and its help text.
        var ring = Retry.WhileNull(() => FirstIn(cf => cf.ByAutomationId(spinnerId)), Patience).Result;
        Assert.True(ring is not null, "the course row shows no ring while the course renames");
        Assert.True(Retry.WhileFalse(() => SpinnerIsNamed(ring!, rowWord), Patience).Result,
                    $"the row's ring is named \"{NameOf(ring!)}\", not \"{rowWord}\"");
        Assert.False(SpinnerIsNamed(ring!, folderRowWord), "the row's ring says the folder's words");
        Assert.True(Retry.WhileFalse(() => HelpTextOf(app.Find("sidebar-" + Code, "the course's row")).Contains(rowWord), Patience).Result,
                    "the course row's help text does not say the rename under way");

        // The window answers while the step is held: the row's menu opens, without Rename and with no reason line.
        var during = CourseMenuOf(Code, reason);
        Assert.False(during.RenameEnabled, "Rename is enabled while the course renames");
        Assert.False(during.ReasonShown, $"the menu still shows \"{reason}\" while the course renames");
        // Nothing else stops working: another course's Rename stays enabled.
        var other = CourseMenuOf(OtherCode, reason);
        Assert.True(other.RenameEnabled, "another course's Rename is disabled while this one renames");
        Assert.False(other.ReasonShown, "another course's menu shows the rename reason");

        // Let it go: the course shows under its new code, with no ring.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(Retry.WhileFalse(() => FirstIn(cf => cf.ByAutomationId("sidebar-" + NewCode)) is not null,
                                     TimeSpan.FromSeconds(60)).Result, "the course never showed under its new code");
        Assert.True(Retry.WhileFalse(() => FirstIn(cf => cf.ByAutomationId("sidebar-" + Code)) is null, Patience).Result,
                    "the old code's row is still shown after the rename");
        Assert.True(Retry.WhileFalse(() => FirstIn(cf => cf.ByAutomationId("sidebar-" + NewCode + "-work")) is null, Patience).Result,
                    "the renamed course's row still shows a ring");
        var after = CourseMenuOf(NewCode, reason);
        Assert.True(after.RenameEnabled, "Rename never came back after the rename");
        Assert.False(after.ReasonShown, "the rename reason still shows after the rename");
    }
}

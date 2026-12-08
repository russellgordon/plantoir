using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #1067 W1 (review, LOW 2): the menu bar's four, through a real window. While
/// a Rename folder held by the Debug build's
/// <c>--rename-folder-holds-its-plan-for-tests</c> holds the course, a second
/// window on the folder greys Course ▸ Copy a Page from This Course… and
/// Classes ▸ Get Ready for the Start of the Year… and Section ▸ Undo Getting
/// Ready and Publish Pages That Links Lead To… (each one that was live before), and each
/// is as it was once the rename ends, with no reselect. Every wait is on an
/// element's state; the release file is created however the test ends.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameFolderGreysTheMenuBarUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "RFG3U";
    private const string HoldArgument = "--rename-folder-holds-its-plan-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    private static readonly string[] SectionItems = { "sectionUndoGettingReady", "sectionPublishPagesLinksLeadTo" };
    private static readonly string[] ClassesItems = { "classesGetReady" };

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-rename-menubar-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public RenameFolderGreysTheMenuBarUiTests()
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

    private static bool EnabledOrFalse(AutomationElement element)
    {
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    private void Select(AutomationElement window, string rowId)
    {
        var row = Retry.WhileNull(() => FirstIn(window, cf => cf.ByAutomationId(rowId)), Patience).Result;
        Assert.True(row is not null, $"no row {rowId} in window 2");
        _app!.ClickMiddleOf(row!, window);
    }

    /// <summary>Opens <paramref name="menu"/> of window 2's menu bar, reads whether each item is enabled, and closes it.</summary>
    private Dictionary<string, bool> Read(AutomationElement window, string menu, string[] ids)
    {
        _app!.BringToFront(window);
        var top = Retry.WhileNull(() => FirstIn(window, cf => cf.ByName(menu).And(cf.ByControlType(ControlType.MenuItem))), Patience).Result;
        Assert.True(top is not null, $"window 2's menu bar has no {menu} menu");
        if (top!.Patterns.ExpandCollapse.IsSupported) top.Patterns.ExpandCollapse.Pattern.Expand();
        else _app.ClickMiddleOf(top, window);
        var seen = new Dictionary<string, bool>();
        foreach (string id in ids)
        {
            var item = Retry.WhileNull(() => FirstIn(_app.Desktop, cf => cf.ByAutomationId(id)), Patience).Result;
            Assert.True(item is not null, $"the {menu} menu never offered {id}");
            seen[id] = EnabledOrFalse(item!);
        }
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => FirstIn(_app.Desktop, cf => cf.ByAutomationId(ids[0])) is null, Patience).Result,
                    $"the {menu} menu did not close on Escape");
        return seen;
    }

    private static string Shown(Dictionary<string, bool> seen)
    {
        var parts = new List<string>();
        foreach (var pair in seen) parts.Add(pair.Key + "=" + (pair.Value ? "live" : "grey"));
        return string.Join(", ", parts);
    }

    [UiFact]
    public void ARenameGreysCopyAPageAndTheStartOfTheYearGroupInAnotherWindow_AndTheyComeBackWithoutAReselect()
    {
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Menu Bar Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), TimeSpan.FromSeconds(30)).Result;
        Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");

        // Before.
        Select(second!, "sidebar-" + Code + "-section1");
        var sectionBefore = Read(second!, "Section", SectionItems);
        foreach (var pair in Read(second!, "Classes", ClassesItems)) sectionBefore[pair.Key] = pair.Value;
        Select(second!, "sidebar-" + Code);
        var courseBefore = Read(second!, "Course", new[] { "courseCopyAPage" });
        Assert.True(courseBefore["courseCopyAPage"], "Copy a Page is greyed before any rename");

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
        Assert.True(Retry.WhileNull(() => FirstIn(second!, cf => cf.ByAutomationId("sidebar-" + Code + "-work")), Patience).Result is not null,
                    "window 2's course row never showed the rename under way");

        // During, window 2: the course row is still selected.
        var courseDuring = Read(second!, "Course", new[] { "courseCopyAPage" });
        Select(second!, "sidebar-" + Code + "-section1");
        var sectionDuring = Read(second!, "Section", SectionItems);
        foreach (var pair in Read(second!, "Classes", ClassesItems)) sectionDuring[pair.Key] = pair.Value;
        Assert.False(courseDuring["courseCopyAPage"], "Copy a Page stayed live while the rename runs");
        foreach (string id in sectionDuring.Keys)
            Assert.False(sectionDuring[id], $"{id} stayed live while the rename runs (before: {Shown(sectionBefore)})");

        // The rename ends; the section is still selected: no reselect.
        File.WriteAllText(ReleaseFile, "");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null,
                                     TimeSpan.FromSeconds(60)).Result, "window 1's Rename sheet never closed");
        var secondAfter = Retry.WhileNull(() => SecondWindow(app), Patience).Result;
        Assert.True(secondAfter is not null, "window 2 was not found again after the rename");
        Dictionary<string, bool> sectionAfter = new();
        bool sectionBack = Retry.WhileFalse(() =>
        {
            sectionAfter = Read(secondAfter!, "Section", SectionItems);
            foreach (var pair in Read(secondAfter!, "Classes", ClassesItems)) sectionAfter[pair.Key] = pair.Value;
            return Shown(sectionAfter) == Shown(sectionBefore);
        }, Patience).Result;
        Assert.True(sectionBack, $"Section menu after: {Shown(sectionAfter)}; before: {Shown(sectionBefore)}");
        Select(secondAfter!, "sidebar-" + Code);
        Assert.True(Retry.WhileFalse(() => Read(secondAfter!, "Course", new[] { "courseCopyAPage" })["courseCopyAPage"], Patience).Result,
                    "Copy a Page never came back after the rename");
        // What was seen, for the notes (a failing line prints it).
        Assert.True(sectionBefore["classesGetReady"],
                    $"SEEN (not a fault of the rename): Get Ready was greyed before the rename; Section before: {Shown(sectionBefore)}; during: {Shown(sectionDuring)}");
    }
}

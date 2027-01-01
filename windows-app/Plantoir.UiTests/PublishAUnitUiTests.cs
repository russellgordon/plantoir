using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #900 through the real window: in Publish Pages… a teacher ticks a whole unit
/// by the box beside its name, with the pointer and with Space, and opens and
/// closes it by its chevron and by Right and Left. Every press here is a real
/// one: a pointer press at the square itself, or a key. Units 1 and 2 have all
/// their classes behind today, so Unit 2, the last, starts open and Unit 1
/// closed.
/// </summary>
[Collection("drives the real app")]
public class PublishAUnitUiTests
{
    private const string Code = "UIUNIT";

    // Pages by their place among the pages offered: Unit 1's three days, Unit 2's one, then the concept.
    private const int Unit2Day1 = 3, Idea = 4;

    private static string ClassPath(string courses, string title) => Path.Combine(courses, Code, "section1", "All Classes", title + ".md");

    private static void WriteCourse(string courses) => WriteCourse(courses, published: false);

    private static void WriteCourse(string courses, bool published)
    {
        string publish = published ? "true" : "false";
        EndToEnd.WriteCourse(courses, Code, "Whole Unit Course", new[] { "Concepts" });
        foreach (var (title, date) in new[] { ("Unit 1, Day 1", "2026-09-08"), ("Unit 1, Day 2", "2026-09-09"),
                                              ("Unit 1, Day 3", "2026-09-10"), ("Unit 2, Day 1", "2026-09-14") })
            EndToEnd.WritePage(ClassPath(courses, title), $"title: {title}\npublish: {publish}\ncreated: {date}T07:00:00.000-0400", "A class.");
        EndToEnd.WritePage(Path.Combine(courses, Code, "Concepts", "Idea.md"), $"title: Idea\npublishForSection1: {publish}", "An idea.");
    }

    private static AutomationElement WaitFor(DrivenApp app, string automationId) =>
        Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(automationId)),
                        TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"{automationId} never appeared.");

    private static bool IsThere(DrivenApp app, string automationId) =>
        app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(automationId)) is not null;

    private static void Until(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200), ignoreException: true).Result, otherwise);

    private static ToggleState StateOf(DrivenApp app, string automationId) =>
        WaitFor(app, automationId).Patterns.Toggle.Pattern.ToggleState.Value;

    private static void OpenPublishPages(DrivenApp app)
    {
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        WaitFor(app, "sectionVerbPickerTable");
    }

    /// <summary>A real press on the square of a check box, at its leading edge, not on its words.</summary>
    private static void PressTheSquare(DrivenApp app, string automationId)
    {
        app.BringToFront();
        var box = WaitFor(app, automationId);
        var middle = DrivenApp.MiddleOf(box, app.Window.BoundingRectangle);   // refuses a press that would land elsewhere
        // The square is 20 wide and the box 32 tall, at any scale: a third of its height in is inside the square.
        Mouse.Click(new System.Drawing.Point(box.BoundingRectangle.Left + box.BoundingRectangle.Height / 3, middle.Y));
    }

    private static void Key(DrivenApp app, VirtualKeyShort key)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(key);
    }

    /// <summary>What the unit's box, its row and its three classes say.</summary>
    private static void UnitOneIs(DrivenApp app, ToggleState box, int ticked, string when)
    {
        Until(() => StateOf(app, "sectionVerbGroup-unit 1") == box, $"{when}: Unit 1's box is not {box}");
        var row = WaitFor(app, "sectionVerbGroupRow-unit 1");
        SaysTheCountItShows(row, "Unit 1", ticked, 3, when);
        Assert.Equal(box, row.Patterns.Toggle.Pattern.ToggleState.Value);
    }

    /// <summary>The row's name holds its count (ruling 350.6), the one drawn in it, and the count is in no second place to be said from.</summary>
    private static void SaysTheCountItShows(AutomationElement row, string name, int ticked, int of, string when)
    {
        string count = AssistWording.MenuPageGroupTickedCount(ticked, of);
        Assert.Equal($"{name}, {count}", row.Name);
        Assert.True(row.FindFirstDescendant(cf => cf.ByControlType(ControlType.Text).And(cf.ByName(count))) is not null, $"{when}: {name}'s row does not show \"{count}\"");
        Assert.Equal("", row.Properties.ItemStatus.ValueOrDefault ?? "");
    }

    [UiFact]
    public void TheCountsOfAUnitAndAFolderAreToldInPublishPages() => TheCountsAreTold("sectionPublishPages", published: false);

    [UiFact]
    public void TheCountsOfAUnitAndAFolderAreToldInHidePages() => TheCountsAreTold("sectionHidePages", published: true);

    /// <summary>
    /// A box ticked or cleared under a unit or a folder changes the count in that
    /// row's name, and UI Automation is told the new name, once. What Narrator
    /// says of it is <c>SpokenUnitCountUiTests</c>'.
    /// </summary>
    private static void TheCountsAreTold(string menuItem, bool published)
    {
        using var app = new DrivenApp(courses => WriteCourse(courses, published));
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Section", menuItem);
        WaitFor(app, "sectionVerbPickerTable");
        foreach (var (key, name, page, of) in new[] { ("unit 1", "Unit 1", "Unit 1, Day 2", 3), ("folder Concepts", "Concepts", "Idea", 1) })
        {
            PageTablesUiTests.OpenTheGroup(app, key);
            var row = WaitFor(app, $"sectionVerbGroupRow-{key}");
            SaysTheCountItShows(row, name, 0, of, "opened");
            var told = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var listener = row.RegisterPropertyChangedEvent(TreeScope.Element, (_, _, value) => told.Enqueue($"{value}"),
                                                                  app.Window.Automation.PropertyLibrary.Element.Name);
            foreach (int ticked in new[] { 1, 0 })
            {
                string now = $"{name}, {AssistWording.MenuPageGroupTickedCount(ticked, of)}";
                var box = BoxCalled(app, page).AsCheckBox();
                told.Clear();
                box.Toggle();
                Until(() => told.Contains(now), $"UI Automation was not told \"{now}\"");
                // A second telling would come at once behind the first: give it the chance to be seen.
                Assert.False(Retry.WhileFalse(() => told.Count > 1, TimeSpan.FromSeconds(1)).Result, $"told more than once: {string.Join(" / ", told)}");
                SaysTheCountItShows(WaitFor(app, $"sectionVerbGroupRow-{key}"), name, ticked, of, $"{ticked} ticked");
            }
        }
        MenuBar.CloseDialog(app);
    }

    private static AutomationElement BoxCalled(DrivenApp app, string title)
    {
        AutomationElement? box = null;
        Until(() => (box = WaitFor(app, "sectionVerbPickerTable").FindFirstDescendant(cf => cf.ByControlType(ControlType.CheckBox).And(cf.ByName(title)))) is not null,
              $"the box of {title} never appeared");
        return box!;
    }

    [UiFact]
    public void APressOnAUnitsBoxTicksItsClassesAndPublishesThem()
    {
        using var app = new DrivenApp(WriteCourse);
        OpenPublishPages(app);
        Assert.True(IsThere(app, $"sectionVerbPage{Unit2Day1}"), "the current unit is not open");
        Assert.False(IsThere(app, "sectionVerbPage0"), "a unit that is not the current one is open");
        Assert.False(IsThere(app, $"sectionVerbPage{Idea}"), "a folder is open");

        // Its chevron opens it and ticks nothing.
        app.ClickMiddleOf(WaitFor(app, "sectionVerbGroupChevron-unit 1"));
        WaitFor(app, "sectionVerbPage0");
        UnitOneIs(app, ToggleState.Off, 0, "opened");

        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.On, 3, "pressed");
        for (int page = 0; page < 3; page++) Assert.Equal(ToggleState.On, StateOf(app, $"sectionVerbPage{page}"));
        Assert.Equal(ToggleState.Off, StateOf(app, $"sectionVerbPage{Unit2Day1}"));

        // One class cleared: mixed. Pressed while mixed: every class. Pressed while ticked: none.
        PressTheSquare(app, "sectionVerbPage1");
        UnitOneIs(app, ToggleState.Indeterminate, 2, "one class cleared");
        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.On, 3, "pressed while mixed");
        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.Off, 0, "pressed while ticked");
        Assert.False(MenuBar.Dialog(app, "Publish Pages…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.IsEnabled,
                     "Continue is live with nothing ticked");

        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.On, 3, "pressed again");
        MenuBar.Dialog(app, "Publish Pages…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
        WaitFor(app, "sectionVerbPlanTable");
        MenuBar.Dialog(app, "the plan").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
        WaitFor(app, "sectionVerbResult");
        MenuBar.CloseDialog(app);

        string courses = Path.Combine(app.WorkspacePath, "courses");
        for (int day = 1; day <= 3; day++) Assert.Contains("publish: true", File.ReadAllText(ClassPath(courses, $"Unit 1, Day {day}")));
        Assert.Contains("publish: false", File.ReadAllText(ClassPath(courses, "Unit 2, Day 1")));
        Assert.Contains($"{Code}/1 · Section ▸ Publish Pages… — carried out, 3 pages ticked, 3 by a group's box", MenuBar.Trail(app));
    }

    [UiFact]
    public void SpaceTicksAUnitAndRightAndLeftOpenAndCloseIt()
    {
        using var app = new DrivenApp(WriteCourse);
        OpenPublishPages(app);
        var row = WaitFor(app, "sectionVerbGroupRow-unit 1");
        row.Patterns.SelectionItem.Pattern.Select();
        row.Focus();

        // Closed, Space ticks its classes all the same.
        Key(app, VirtualKeyShort.SPACE);
        UnitOneIs(app, ToggleState.On, 3, "Space on the closed unit");
        Assert.False(IsThere(app, "sectionVerbPage0"), "Space opened the unit");

        bool Has(string id) => WaitFor(app, id).Patterns.SelectionItem.Pattern.IsSelected.Value;
        Key(app, VirtualKeyShort.RIGHT);
        for (int page = 0; page < 3; page++) Assert.Equal(ToggleState.On, StateOf(app, $"sectionVerbPage{page}"));
        Assert.True(Has("sectionVerbGroupRow-unit 1"), "opening the unit took the keyboard off its row");
        Key(app, VirtualKeyShort.RIGHT);
        Until(() => Has("sectionVerbPageRow0"), "Right on an open unit did not go to its first class");
        Key(app, VirtualKeyShort.SPACE);
        UnitOneIs(app, ToggleState.Indeterminate, 2, "Space on one class");
        Key(app, VirtualKeyShort.LEFT);
        Until(() => Has("sectionVerbGroupRow-unit 1"), "Left on a class did not go to its unit");
        Key(app, VirtualKeyShort.LEFT);
        Until(() => !IsThere(app, "sectionVerbPage0"), "Left did not close the unit");
        UnitOneIs(app, ToggleState.Indeterminate, 2, "closed");
        MenuBar.CloseDialog(app);
    }

    /// <summary>The box changes only the pages the search shows, and the ticks out of view are said, without the dialog growing.</summary>
    [UiFact]
    public void TheSearchSaysTheTicksItHidesAndTheDialogStaysStill()
    {
        using var app = new DrivenApp(WriteCourse);
        OpenPublishPages(app);
        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.On, 3, "pressed");
        var primary = MenuBar.Dialog(app, "Publish Pages…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!;
        int buttonsAt = primary.BoundingRectangle.Top;

        var find = WaitFor(app, "sectionVerbFind").AsTextBox();
        find.Text = "Day 1";
        Until(() => WaitFor(app, "sectionVerbTickedButNotShown").Name == AssistWording.MenuTickedButNotShown(2), "the hidden ticks are not said");
        Assert.InRange(primary.BoundingRectangle.Top, buttonsAt - 4, buttonsAt + 4);
        // Every shown class is ticked, so the press clears the one in view and leaves the two out of it.
        PressTheSquare(app, "sectionVerbGroup-unit 1");
        UnitOneIs(app, ToggleState.Indeterminate, 2, "pressed with a search");

        find.Text = "";
        Until(() => !IsThere(app, "sectionVerbTickedButNotShown"), "the line stayed after the search was cleared");
        Until(() => !IsThere(app, "sectionVerbPage0"), "clearing the search left Unit 1 open");
        MenuBar.CloseDialog(app);
    }
}

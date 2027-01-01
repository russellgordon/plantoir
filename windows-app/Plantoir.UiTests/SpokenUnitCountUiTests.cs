using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// What Narrator says of a unit's and a folder's row in Publish Pages… and Hide
/// Pages… when the keyboard reaches it: its name and its count, "Unit 1, 2 of 3
/// ticked" (#900, ruling 350.6), always the count the row shows then.
/// </summary>
/// <remarks>
/// The words asked for are the name and the count together, so the row's place in
/// the list ("2 of 4") is never taken for the count, nor an older count for this
/// one. As Space changes the count under the keyboard a step owes the tick, not
/// the count. Windows is then told of the tick and of the new name, so the count
/// could be heard twice: <see cref="SpaceSaysTheCountNoMoreThanOnce"/>, a test of
/// its own, so that such a fault does not hide what is said on arriving. The rest
/// of what a row says is <see cref="SpokenPageTreeUiTests"/>'s.
/// </remarks>
[Collection("drives the real app")]
public class SpokenUnitCountUiTests
{
    private const string Code = "UICOUNT";

    /// <summary>Two units, and a folder of one page. Every class is behind today, so Unit 2, the last, is open and the rest is closed.</summary>
    private static void WriteCourse(string courses, bool published)
    {
        EndToEnd.WriteCourse(courses, Code, "Counted Course", new[] { "Concepts" });
        string publish = published ? "true" : "false";
        foreach (var (file, title, date) in new[] { ("Unit 1, Day 1", "Angles", "2026-09-08"), ("Unit 1, Day 2", "Triangles", "2026-09-09"),
                                                    ("Unit 1, Day 3", "Circles", "2026-09-10"), ("Unit 2, Day 1", "Slopes", "2026-09-14"),
                                                    ("Unit 2, Day 2", "Lines", "2026-09-15") })
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", file + ".md"),
                               $"title: {title}\npublish: {publish}\ncreated: {date}T07:00:00.000-0400", "A class.");
        EndToEnd.WritePage(Path.Combine(courses, Code, "Concepts", "Shapes.md"), $"title: Shapes\npublishForSection1: {publish}", "An idea.");
    }

    private static AutomationElement? Row(DrivenApp app, string key) =>
        app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPickerTable"))?
           .FindFirstDescendant(cf => cf.ByAutomationId($"sectionVerbGroupRow-{key}"));

    /// <summary>A page's row: its name begins with the page's title, and its folder and day follow.</summary>
    private static AutomationElement? PageRow(DrivenApp app, string title)
    {
        var table = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPickerTable"));
        foreach (var row in table?.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem)) ?? [])
            if (row.Name.StartsWith(title + ", ", StringComparison.Ordinal)) return row;
        return null;
    }

    private static string Called(string name, int ticked, int of) => $"{name}, {AssistWording.MenuPageGroupTickedCount(ticked, of)}";

    [NarratorFact]
    public void TheCountIsSaidInPublishPages() => TheCountIsSaid("sectionPublishPages", published: false, nameof(TheCountIsSaidInPublishPages));

    [NarratorFact]
    public void TheCountIsSaidInHidePages() => TheCountIsSaid("sectionHidePages", published: true, nameof(TheCountIsSaidInHidePages));

    private static void TheCountIsSaid(string menuItem, bool published, string test)
    {
        using var narrator = Narrator.Started(test);
        using var app = new DrivenApp(courses => WriteCourse(courses, published));
        AutomationElement? One() => Row(app, "unit 1");
        AutomationElement? Two() => Row(app, "unit 2");
        AutomationElement? Concepts() => Row(app, "folder Concepts");
        AutomationElement? Angles() => PageRow(app, "Angles");
        void Reaches(string what, VirtualKeyShort key, Func<AutomationElement?> row, string name, SpokenTick tick, bool? open) =>
            narrator.Step(what, SpokenChange.Reached, () => narrator.Press(app, key), row, name, tick, open);
        void Ticks(string what, Func<AutomationElement?> row, string name, SpokenTick tick, bool? open) =>
            narrator.Step(what, SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), row, name, tick, open);

        narrator.GivesTheFrontTo(app);
        app.SelectSection(Code, 1);
        // Opened twice, so that a sheet which always opens in silence is red (Narrator.SaidByItself).
        foreach (string time in new[] { "the sheet opens", "the sheet opens again" })
        {
            narrator.Step(time + ", with the keyboard in Find a Page", SpokenChange.ViewOpened, () => EndToEnd.PressMenuBarItem(app, "Section", menuItem),
                          () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbFind")), "Find a page", tick: null);
            DrivenApp.Until(() => Concepts() is not null, "the tree of pages never appeared");
            Reaches("Tab, to Unit 1, nothing ticked", VirtualKeyShort.TAB, One, Called("Unit 1", 0, 3), SpokenTick.Off, open: false);
            if (time == "the sheet opens") MenuBar.CloseDialog(app);
        }

        // Every page of a unit, then all but one.
        Ticks("Space ticks Unit 1", One, "Unit 1", SpokenTick.On, open: false);
        Reaches("Down arrow, to Unit 2, nothing ticked", VirtualKeyShort.DOWN, Two, Called("Unit 2", 0, 2), SpokenTick.Off, open: true);
        Reaches("Up arrow, back to Unit 1, all ticked", VirtualKeyShort.UP, One, Called("Unit 1", 3, 3), SpokenTick.On, open: false);
        narrator.Step("Right arrow opens Unit 1", SpokenChange.Opened, () => narrator.Press(app, VirtualKeyShort.RIGHT), One, "Unit 1", SpokenTick.On, open: true);
        Reaches("Right arrow, to its first class", VirtualKeyShort.RIGHT, Angles, "Angles", SpokenTick.On, open: null);
        Ticks("Space unticks that class", Angles, "Angles", SpokenTick.Off, open: null);
        Reaches("Left arrow, back to Unit 1, two of three ticked", VirtualKeyShort.LEFT, One, Called("Unit 1", 2, 3), SpokenTick.Mixed, open: true);

        // A folder, by way of Unit 2, closed so that the folder is the next row.
        narrator.Step("Left arrow closes Unit 1", SpokenChange.Opened, () => narrator.Press(app, VirtualKeyShort.LEFT), One, "Unit 1", SpokenTick.Mixed, open: false);
        Reaches("Down arrow, to Unit 2", VirtualKeyShort.DOWN, Two, Called("Unit 2", 0, 2), SpokenTick.Off, open: true);
        narrator.Step("Left arrow closes Unit 2", SpokenChange.Opened, () => narrator.Press(app, VirtualKeyShort.LEFT), Two, "Unit 2", SpokenTick.Off, open: false);
        Reaches("Down arrow, to the folder Concepts", VirtualKeyShort.DOWN, Concepts, Called("Concepts", 0, 1), SpokenTick.Off, open: false);
        Ticks("Space ticks the folder", Concepts, "Concepts", SpokenTick.On, open: false);
        Reaches("Up arrow, to Unit 2, closed", VirtualKeyShort.UP, Two, Called("Unit 2", 0, 2), SpokenTick.Off, open: false);
        Reaches("Down arrow, back to the folder, ticked", VirtualKeyShort.DOWN, Concepts, Called("Concepts", 1, 1), SpokenTick.On, open: false);
        narrator.SaidByItself();
        MenuBar.CloseDialog(app);
    }

    /// <summary>
    /// Space on a unit's own row, and on a folder's: the new count is said once at
    /// most. Seen on 2027-01-01, while the count was the row's status: once in many
    /// runs, "Unit 1, 1 of 4, selected, on, collapsed" and then "Unit 1 3 of 3 ticked".
    /// </summary>
    [NarratorFact]
    public void SpaceSaysTheCountNoMoreThanOnce()
    {
        using var narrator = Narrator.Started(nameof(SpaceSaysTheCountNoMoreThanOnce));
        using var app = new DrivenApp(courses => WriteCourse(courses, published: false));
        AutomationElement? One() => Row(app, "unit 1");
        AutomationElement? Two() => Row(app, "unit 2");
        AutomationElement? Concepts() => Row(app, "folder Concepts");
        int heardOnce = 0;
        string? countBefore = null;
        void Key(string what, SpokenChange change, VirtualKeyShort key, Func<AutomationElement?> row, string name, SpokenTick tick, bool open)
        {
            narrator.Step(what, change, () => narrator.Press(app, key), row, name, tick, open);
            if (countBefore is { } count) narrator.TheStepBeforeSaidNoMoreThanOnce(count);
            countBefore = null;
        }
        void Space(string what, Func<AutomationElement?> row, string name, SpokenTick tick, int ticked, int of)
        {
            Key(what, SpokenChange.Ticked, VirtualKeyShort.SPACE, row, name, tick, open: false);
            string count = AssistWording.MenuPageGroupTickedCount(ticked, of);
            if (narrator.SaidNoMoreThanOnce(count)) heardOnce++;
            countBefore = count;
        }

        narrator.GivesTheFrontTo(app);
        app.SelectSection(Code, 1);
        narrator.Step("the sheet opens, with the keyboard in Find a Page", SpokenChange.ViewOpened, () => EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages"),
                      () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbFind")), "Find a page", tick: null);
        DrivenApp.Until(() => Concepts() is not null, "the tree of pages never appeared");
        Key("Tab, to Unit 1", SpokenChange.Reached, VirtualKeyShort.TAB, One, "Unit 1", SpokenTick.Off, open: false);
        Space("Space ticks Unit 1", One, "Unit 1", SpokenTick.On, 3, 3);
        Space("Space clears Unit 1", One, "Unit 1", SpokenTick.Off, 0, 3);
        Space("Space ticks Unit 1 again", One, "Unit 1", SpokenTick.On, 3, 3);

        Key("Down arrow, to Unit 2", SpokenChange.Reached, VirtualKeyShort.DOWN, Two, "Unit 2", SpokenTick.Off, open: true);
        Key("Left arrow closes Unit 2", SpokenChange.Opened, VirtualKeyShort.LEFT, Two, "Unit 2", SpokenTick.Off, open: false);
        Key("Down arrow, to the folder Concepts", SpokenChange.Reached, VirtualKeyShort.DOWN, Concepts, "Concepts", SpokenTick.Off, open: false);
        Space("Space ticks the folder", Concepts, "Concepts", SpokenTick.On, 1, 1);
        // One key more, so that a late second saying of the folder's count is heard too.
        Key("Up arrow, to Unit 2, closed", SpokenChange.Reached, VirtualKeyShort.UP, Two, "Unit 2", SpokenTick.Off, open: false);
        Assert.True(heardOnce > 0, "after no Space did Narrator say the new count without being asked, so this test heard nothing it is about");
        MenuBar.CloseDialog(app);
    }
}

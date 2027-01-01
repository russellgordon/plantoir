using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// What Narrator says of a unit in Publish Pages… and Hide Pages… (#900, by
/// #1217's way): its name, whether it is ticked, clear or part-ticked, and
/// whether it is open, at each key. <c>class-planning.json</c> →
/// <c>pagesToTick.rule</c>: "the box itself says on, off or mixed".
/// </summary>
/// <remarks>
/// The classes' titles are not their file names, so that no page's spoken name
/// begins with its unit's. Every class is behind today, so Unit 2, the last, is
/// open and Unit 1 is closed. The count ("2 of 3 ticked") is not asked for:
/// Narrator was not heard to say it in any step here (to 2027-01-01). It did say
/// "3 of 3 ticked" after Space once the row was made not to tell of its tick (must-fail
/// row 3), so it can be spoken. The app's count is in the step's state.
/// </remarks>
[Collection("drives the real app")]
public class SpokenPageTreeUiTests
{
    private const string Code = "UISAID";

    private static void WriteCourse(string courses, bool published)
    {
        EndToEnd.WriteCourse(courses, Code, "Spoken Course", new[] { "Concepts" });
        string publish = published ? "true" : "false";
        foreach (var (file, title, date) in new[] { ("Unit 1, Day 1", "Angles", "2026-09-08"), ("Unit 1, Day 2", "Triangles", "2026-09-09"),
                                                    ("Unit 1, Day 3", "Circles", "2026-09-10"), ("Unit 2, Day 1", "Slopes", "2026-09-14"),
                                                    ("Unit 2, Day 2", "Lines", "2026-09-15") })
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", file + ".md"),
                               $"title: {title}\npublish: {publish}\ncreated: {date}T07:00:00.000-0400", "A class.");
    }

    private static AutomationElement? InTheTable(DrivenApp app, string automationId) =>
        app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPickerTable"))?.FindFirstDescendant(cf => cf.ByAutomationId(automationId));

    private static AutomationElement? UnitRow(DrivenApp app, int unit) => InTheTable(app, $"sectionVerbGroupRow-unit {unit}");

    private static AutomationElement? UnitBox(DrivenApp app, int unit) => InTheTable(app, $"sectionVerbGroup-unit {unit}");

    private static AutomationElement? PageBox(DrivenApp app, string title) =>
        app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPickerTable"))?
           .FindFirstDescendant(cf => cf.ByControlType(ControlType.CheckBox).And(cf.ByName(title)));

    /// <summary>A page's row: its name begins with the page's title, and its folder and day follow.</summary>
    private static AutomationElement? PageRow(DrivenApp app, string title)
    {
        var table = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPickerTable"));
        foreach (var row in table?.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem)) ?? [])
            if (row.Name.StartsWith(title + ", ", StringComparison.Ordinal)) return row;
        return null;
    }

    /// <summary>
    /// Opens the sheet and goes into its list by Tab, as a teacher does. The
    /// sheet puts the keyboard in Find a Page; Tab waits until Narrator has said so.
    /// The sheet is opened twice, so that one which always opens in silence is red
    /// (<see cref="Narrator.SaidByItself"/>).
    /// </summary>
    private static void GoIntoTheList(Narrator narrator, DrivenApp app, string menuItem)
    {
        narrator.GivesTheFrontTo(app);
        app.SelectSection(Code, 1);
        foreach (string time in new[] { "the sheet opens", "the sheet opens again" })
        {
            narrator.Step(time + ", with the keyboard in Find a Page", SpokenChange.ViewOpened, () => EndToEnd.PressMenuBarItem(app, "Section", menuItem),
                          () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbFind")), "Find a page", tick: null);
            DrivenApp.Until(() => UnitRow(app, 2) is not null, "the tree of pages never appeared");
            narrator.Step("Tab, into the list, to Unit 1, closed", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.TAB), () => UnitRow(app, 1), "Unit 1", SpokenTick.Off, open: false);
            if (time == "the sheet opens") MenuBar.CloseDialog(app);
        }
        narrator.Step("Down arrow, to Unit 2, open", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.DOWN), () => UnitRow(app, 2), "Unit 2", SpokenTick.Off, open: true);
    }

    [NarratorFact]
    public void AUnitInPublishPagesIsSaidAsItIs() => AUnitIsSaidAsItIs("sectionPublishPages", published: false, nameof(AUnitInPublishPagesIsSaidAsItIs));

    [NarratorFact]
    public void AUnitInHidePagesIsSaidAsItIs() => AUnitIsSaidAsItIs("sectionHidePages", published: true, nameof(AUnitInHidePagesIsSaidAsItIs));

    /// <summary>The keyboard on the rows, as a teacher moves through the tree.</summary>
    private static void AUnitIsSaidAsItIs(string menuItem, bool published, string test)
    {
        using var narrator = Narrator.Started(test);
        using var app = new DrivenApp(courses => WriteCourse(courses, published));
        GoIntoTheList(narrator, app, menuItem);
        AutomationElement? One() => UnitRow(app, 1);
        AutomationElement? Angles() => PageRow(app, "Angles");

        narrator.Step("Up arrow, to Unit 1, closed", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.UP), One, "Unit 1", SpokenTick.Off, open: false);
        narrator.Step("Space ticks Unit 1 while it is closed", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), One, "Unit 1", SpokenTick.On, open: false);
        narrator.Step("Right arrow opens Unit 1", SpokenChange.Opened, () => narrator.Press(app, VirtualKeyShort.RIGHT), One, "Unit 1", SpokenTick.On, open: true);
        narrator.Step("Right arrow, to its first class", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.RIGHT), Angles, "Angles", SpokenTick.On);
        narrator.Step("Space unticks that class", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), Angles, "Angles", SpokenTick.Off);
        narrator.Step("Left arrow, back to Unit 1, part-ticked", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.LEFT), One, "Unit 1", SpokenTick.Mixed, open: true);
        narrator.Step("Left arrow closes Unit 1, part-ticked", SpokenChange.Opened, () => narrator.Press(app, VirtualKeyShort.LEFT), One, "Unit 1", SpokenTick.Mixed, open: false);
        narrator.Step("Space ticks all of a part-ticked unit", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), One, "Unit 1", SpokenTick.On, open: false);
        narrator.Step("Space clears the unit", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), One, "Unit 1", SpokenTick.Off, open: false);
        narrator.SaidByItself();
        MenuBar.CloseDialog(app);
    }

    /// <summary>
    /// The keyboard on the boxes themselves. Narrator then says the box and not its
    /// row ("Unit 2 check box unchecked"), so the words asked for are the box's own.
    /// </summary>
    [NarratorFact]
    public void AUnitsOwnBoxIsSaidAsItIs()
    {
        using var narrator = Narrator.Started(nameof(AUnitsOwnBoxIsSaidAsItIs));
        using var app = new DrivenApp(courses => WriteCourse(courses, published: false));
        GoIntoTheList(narrator, app, "sectionPublishPages");
        AutomationElement? Two() => UnitBox(app, 2);
        AutomationElement? Slopes() => PageBox(app, "Slopes");

        narrator.Step("the keyboard is put on Unit 2's box", SpokenChange.Reached, () => narrator.PutTheKeyboardOn(app, Two, "Unit 2's box"), Two, SpokenWords.BoxCalled("Unit 2"), SpokenTick.Off);
        narrator.Step("Space ticks it", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), Two, SpokenWords.BoxCalled("Unit 2"), SpokenTick.On);
        narrator.Step("the keyboard is put on the box of a class", SpokenChange.Reached, () => narrator.PutTheKeyboardOn(app, Slopes, "the box of Slopes"), Slopes, SpokenWords.BoxCalled("Slopes"), SpokenTick.On);
        narrator.Step("Space unticks it", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), Slopes, SpokenWords.BoxCalled("Slopes"), SpokenTick.Off);
        narrator.Step("Space ticks it once more", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), Slopes, SpokenWords.BoxCalled("Slopes"), SpokenTick.On);
        narrator.Step("Space unticks it once more", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), Slopes, SpokenWords.BoxCalled("Slopes"), SpokenTick.Off);
        narrator.Step("the keyboard is put on the unit's box, part-ticked", SpokenChange.Reached, () => narrator.PutTheKeyboardOn(app, Two, "Unit 2's box"), Two, SpokenWords.BoxCalled("Unit 2"), SpokenTick.Mixed);
        narrator.SaidByItself();
        MenuBar.CloseDialog(app);
    }
}

using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #595 and #1154 through the real window: rows typed in where they are, a
/// marked row waiting while another is acted on, and a real click on another
/// row. The rules themselves are <c>SettingsAutosaveTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class MyProgressSettingsUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private const string Code = CourseFixtures.NeverAsked;
    private const string Field = "successCriteriaHeadingField";

    private static string InTheFile(DrivenApp app)
    {
        try
        {
            string text = File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json"));
            return JsonNode.Parse(text)?["success_criteria_headings"]?.ToJsonString() ?? "absent";
        }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { return "not readable now"; }
    }

    private static void FileHolds(DrivenApp app, string headings, string when) =>
        Assert.True(Retry.WhileFalse(() => InTheFile(app) == headings, Patience).Result, $"{when}, the file holds {InTheFile(app)}, not {headings}");

    /// <summary>Types over what the box with the keyboard holds.</summary>
    private static void Type(DrivenApp app, string text)
    {
        Assert.True(Retry.WhileFalse(() => app.FindOrNull(Field, TimeSpan.Zero)?.Properties.HasKeyboardFocus.ValueOrDefault == true, Patience).Result,
                    "no row took the keyboard");
        app.BringToFront();   // says which window is in the way, if one came
        Wait.UntilInputIsProcessed();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(text);
        Assert.True(Retry.WhileFalse(() => app.Find(Field, Field).AsTextBox().Text == text, Patience).Result, $"the row reads \"{app.Find(Field, Field).AsTextBox().Text}\", not \"{text}\"");
    }

    /// <summary>For a failure only: what tells a click that missed from a row that was chosen and lost it.</summary>
    private static string WhereTheListStands(DrivenApp app)
    {
        AutomationElement list = app.Find("successCriteriaHeadings", "the list");
        var rows = list.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem))
            .Select(row => $"\"{row.Properties.Name.ValueOrDefault}\" at {row.Properties.BoundingRectangle.ValueOrDefault}"
                           + (row.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true ? " selected" : "")
                           + (row.Properties.HasKeyboardFocus.ValueOrDefault ? " with the keyboard" : ""));
        bool typing = app.FindOrNull(Field, TimeSpan.Zero)?.Properties.HasKeyboardFocus.ValueOrDefault == true;
        return $"the rows: {string.Join("; ", rows)}; the box {(typing ? "has" : "does not have")} the keyboard; the pointer is at {Mouse.Position}; "
               + $"Plantoir is {(app.IsInFront ? "" : "NOT ")}in front";
    }

    /// <summary>For a failure only: what tells a second step still to come from one that was refused, or never made.</summary>
    private static string WhatWasWritten(DrivenApp app)
    {
        string trail = string.Join(" / ", MenuBar.Trail(app).TrimEnd().Split('\n').TakeLast(8));
        return $"it is {DateTime.Now:HH:mm:ss}; the trail ends {trail}; a dialog is open: {app.OpenDialog() is not null}; "
               + $"the marked row's box is there: {app.FindOrNull(Field, TimeSpan.Zero) is not null}; {WhereTheListStands(app)}";
    }

    private static bool TheBoxHasTheKeyboard(DrivenApp app) =>
        app.IsThere(Field) && app.Find(Field, Field).Properties.HasKeyboardFocus.Value;

    /// <summary>
    /// Held for a moment: a − that takes the keyboard does so as it goes down,
    /// and the row typed in is then saved before − takes it away again. The end
    /// is the same, so only the press shows it.
    /// </summary>
    private static void PressMinusAndSeeTheRowKeepTheKeyboard(DrivenApp app)
    {
        AutomationElement remove = app.ShowInCourseSettings("removeSuccessCriteriaHeading", "− under the headings");
        app.BringToFront();
        Mouse.MoveTo(DrivenApp.MiddleOf(remove, app.Window.BoundingRectangle));
        Mouse.Down(MouseButton.Left);
        try { DrivenApp.StaysSo(() => TheBoxHasTheKeyboard(app), "− took the keyboard from the row being typed in"); }
        finally { Mouse.Up(MouseButton.Left); }
    }

    private static AutomationElement Row(DrivenApp app, string heading) => app.Find("successCriteriaHeading:" + heading, heading);

    /// <summary>The group is far down a long form: a click is made only once what it is on has been scrolled to.</summary>
    private static AutomationElement RowInSight(DrivenApp app, string heading) => app.ShowInCourseSettings("successCriteriaHeading:" + heading, heading);

    private static void Click(DrivenApp app, string buttonId) => app.ClickMiddleOf(app.ShowInCourseSettings(buttonId, buttonId));

    private static void DoubleClick(DrivenApp app, string heading)
    {
        AutomationElement row = RowInSight(app, heading);
        app.BringToFront();
        Mouse.DoubleClick(DrivenApp.MiddleOf(row, app.Window.BoundingRectangle));
    }

    private static void Add(DrivenApp app, string heading)
    {
        Click(app, "addSuccessCriteriaHeading");
        Type(app, heading);
        Keyboard.Type(VirtualKeyShort.RETURN);
    }

    private static void SentenceIs(DrivenApp app, string? repeated, string when)
    {
        string wanted = repeated is null ? "" : CourseSettingsWording.MyProgressHeadingRepeated(repeated);
        string Said() => app.FindOrNull("successCriteriaHeadingRepeated", TimeSpan.Zero)?.Name ?? "";
        Assert.True(Retry.WhileFalse(() => Said() == wanted, Patience).Result, $"{when}, the sentence is \"{Said()}\", not \"{wanted}\"");
        if (repeated is not null) Assert.Equal(wanted, app.Find(Field, Field).Properties.HelpText.ValueOrDefault);
    }

    /// <summary>Page ten 1a: "I can" renamed to a heading already there stays, marked, while the other row is clicked and removed; then it is saved.</summary>
    [UiFact]
    public void AMarkedHeadingWaitsWhileTheRowItRepeatsIsRemovedAndIsThenSaved()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        Assert.Equal("absent", InTheFile(app));

        // A heading with spaces, typed by the keyboard inside the list.
        Add(app, "Learning goals");
        FileHolds(app, """["Learning goals"]""", "after Enter");
        Add(app, "I can");
        FileHolds(app, """["I can","Learning goals"]""", "after the second");

        DoubleClick(app, "I can");
        Type(app, "learning goals");
        Keyboard.Type(VirtualKeyShort.RETURN);
        SentenceIs(app, "Learning goals", "after Enter on a repeat");
        FileHolds(app, """["I can","Learning goals"]""", "while it is marked");

        app.ClickMiddleOf(RowInSight(app, "Learning goals"));
        Assert.True(Retry.WhileFalse(() => Row(app, "Learning goals").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault, Patience).Result,
                    $"the row clicked is not selected; {WhereTheListStands(app)}");
        Assert.Equal("learning goals", app.Find(Field, Field).AsTextBox().Text);
        Click(app, "removeSuccessCriteriaHeading");
        // Two steps, written one after the other: each is waited for by itself.
        Assert.True(Retry.WhileFalse(() => InTheFile(app) is """["I can"]""" or """["learning goals"]""", Patience).Result,
                    $"the row was not removed: the file holds {InTheFile(app)}; {WhatWasWritten(app)}");
        Assert.True(Retry.WhileFalse(() => InTheFile(app) == """["learning goals"]""", Patience).Result,
                    $"once nothing repeats, the file holds {InTheFile(app)}, not the marked row's heading; {WhatWasWritten(app)}");
        SentenceIs(app, null, "once it is saved");
        Assert.Null(app.FindOrNull(Field, TimeSpan.Zero));
        Assert.Null(app.OpenDialog());
    }

    /// <summary>A real click on another row ends the edit and selects the row CLICKED, though the renamed one moves past it.</summary>
    [UiFact]
    public void AClickOnAnotherRowWhileTypingSelectsThatRow()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        foreach (string heading in new[] { "A", "B", "C" }) Add(app, heading);
        FileHolds(app, """["A","B","C"]""", "with three");
        DoubleClick(app, "A");
        Type(app, "Z");
        // Held: a row takes the keyboard only as the button is let go, so
        // nothing may move before that. A press that takes it at once is
        // APressInAnotherOpenRowWaitsForTheButton's.
        AutomationElement other = RowInSight(app, "B");
        app.BringToFront();
        Mouse.MoveTo(DrivenApp.MiddleOf(other, app.Window.BoundingRectangle));
        Mouse.Down(MouseButton.Left);
        try
        {
            DrivenApp.StaysSo(() => app.IsThere(Field) && InTheFile(app) == """["A","B","C"]""", "the edit ended before the button was let go");
            Assert.Equal("Z", app.Find(Field, Field).AsTextBox().Text);
        }
        finally { Mouse.Up(MouseButton.Left); }
        FileHolds(app, """["B","C","Z"]""", "after the click");
        Assert.True(Retry.WhileFalse(() => Row(app, "B").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault, Patience).Result, "B is not selected");
        Assert.False(Row(app, "Z").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault);
        Click(app, "removeSuccessCriteriaHeading");
        FileHolds(app, """["C","Z"]""", "after -");
    }

    /// <summary>
    /// #595: a press in another row's open box takes the keyboard at once. The
    /// row left keeps what was typed until the button is let go, and is saved then.
    /// </summary>
    [UiFact]
    public void APressInAnotherOpenRowWaitsForTheButton()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        foreach (string heading in new[] { "A", "B" }) Add(app, heading);
        Add(app, "a");   // repeats A, so its box stays open, marked
        SentenceIs(app, "A", "after Enter on a repeat");
        FileHolds(app, """["A","B"]""", "with a marked row");
        DoubleClick(app, "B");
        DrivenApp.Until(() => BoxReading(app, "B") is { } opened && HasTheKeyboard(opened), "B never opened for typing");
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type("Z");
        DrivenApp.Until(() => BoxReading(app, "Z") is not null, "Z was not typed in B's row");
        Mouse.MoveTo(DrivenApp.MiddleOf(BoxReading(app, "a")!, app.Window.BoundingRectangle));
        Mouse.Down(MouseButton.Left);
        try
        {
            DrivenApp.Until(() => HasTheKeyboard(BoxReading(app, "a")!), "the box pressed did not take the keyboard");
            DrivenApp.StaysSo(() => BoxReading(app, "Z") is not null && InTheFile(app) == """["A","B"]""", "the edit ended before the button was let go");
        }
        finally { Mouse.Up(MouseButton.Left); }
        FileHolds(app, """["A","Z"]""", "once the button was let go");
    }

    /// <summary>The open box that reads <paramref name="text"/>: two rows can be open at once, and their boxes share an id.</summary>
    private static AutomationElement? BoxReading(DrivenApp app, string text)
    {
        foreach (AutomationElement box in app.Window.FindAllDescendants(found => found.ByAutomationId(Field)))
        {
            if (box.AsTextBox().Text == text) return box;
        }
        return null;
    }

    private static bool HasTheKeyboard(AutomationElement box) => box.Properties.HasKeyboardFocus.Value;

    /// <summary>Rename from a row's menu leaves the keyboard in the row's box once the menu has closed; Remove takes the row away.</summary>
    [UiFact]
    public void RenameAndRemoveFromARowsMenu()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        foreach (string heading in new[] { "A", "B" }) Add(app, heading);
        FileHolds(app, """["A","B"]""", "with two");
        FromTheMenuOf(app, "A", "renameSuccessCriteriaHeading");
        Type(app, "Z");
        Keyboard.Type(VirtualKeyShort.RETURN);
        FileHolds(app, """["B","Z"]""", "after Rename");
        FromTheMenuOf(app, "B", "removeSuccessCriteriaHeadingFromTheMenu");
        FileHolds(app, """["Z"]""", "after Remove");
    }

    /// <summary>
    /// Ruling 223.17: F2 opens the one selected heading for typing, or does
    /// nothing, and never opens Rename for the course (whose box is <c>renameField</c>).
    /// </summary>
    [UiFact]
    public void F2OpensTheSelectedHeadingAndNeverRenamesTheCourse()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);

        // Only the placeholders, none of them selected: the keyboard is on +.
        AutomationElement add = app.ShowInCourseSettings("addSuccessCriteriaHeading", "+ under the headings");
        app.BringToFront();
        add.Focus();
        Assert.True(Retry.WhileFalse(() => add.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "+ has not the keyboard");
        F2DoesNothing(app, "on +");

        foreach (string heading in new[] { "A", "B" }) Add(app, heading);
        FileHolds(app, """["A","B"]""", "with two");
        Choose(app, "A");
        Keyboard.Type(VirtualKeyShort.F2);
        Type(app, "Z");
        // In the row being typed in it does nothing.
        Keyboard.Type(VirtualKeyShort.F2);
        app.AssertAbsent("renameField", "a Rename dialog after F2 in a row being typed in");
        Assert.Equal("Z", app.Find(Field, Field).AsTextBox().Text);
        Keyboard.Type(VirtualKeyShort.RETURN);
        FileHolds(app, """["B","Z"]""", "after F2 and a new name");

        // Two selected: Rename is for one row only.
        Choose(app, "B");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Assert.True(Retry.WhileFalse(() => IsSelected(app, "B") && IsSelected(app, "Z"), Patience).Result, $"both are not selected; {WhereTheListStands(app)}");
        F2DoesNothing(app, "with two selected");
        app.RightClickMiddleOf(RowInSight(app, "B"));
        app.Find("removeSuccessCriteriaHeadingFromTheMenu", "Remove in the menu of both");
        F2DoesNothing(app, "in the menu of both");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("removeSuccessCriteriaHeadingFromTheMenu", TimeSpan.Zero) is null, Patience).Result, "the menu stayed open");

        // With a row's own menu open: the heading the menu is for, though another is selected.
        Choose(app, "B");
        app.RightClickMiddleOf(RowInSight(app, "Z"));
        app.Find("renameSuccessCriteriaHeading", "Rename in the menu of Z");
        Keyboard.Type(VirtualKeyShort.F2);
        Type(app, "Y");
        Keyboard.Type(VirtualKeyShort.RETURN);
        FileHolds(app, """["B","Y"]""", "after F2 in the menu of Z");
        app.AssertAbsent("renameField", "a Rename dialog after F2 in a heading's menu");
    }

    private static bool IsSelected(DrivenApp app, string heading) =>
        Row(app, heading).Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault;

    private static void Choose(DrivenApp app, string heading)
    {
        app.ClickMiddleOf(RowInSight(app, heading));
        Assert.True(Retry.WhileFalse(() => IsSelected(app, heading), Patience).Result, $"{heading} is not selected; {WhereTheListStands(app)}");
    }

    private static void F2DoesNothing(DrivenApp app, string where)
    {
        Keyboard.Type(VirtualKeyShort.F2);
        app.AssertAbsent("renameField", $"a Rename dialog after F2 {where}");
        Assert.Null(app.FindOrNull(Field, TimeSpan.Zero));
    }

    private static void FromTheMenuOf(DrivenApp app, string heading, string itemId)
    {
        app.RightClickMiddleOf(RowInSight(app, heading));
        DrivenApp.PressMenuItem(app.Find(itemId, itemId));
        Assert.True(Retry.WhileFalse(() => app.FindOrNull(itemId, TimeSpan.Zero) is null, Patience).Result, "the menu stayed open");
    }

    /// <summary>A marked row is still there, marked, after the switch was turned off and on again.</summary>
    [UiFact]
    public void AMarkedRowIsThereAgainWhenTheSwitchComesBackOn()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        Add(app, "A");
        Add(app, "a");
        SentenceIs(app, "A", "after Enter on a repeat");
        app.Find("includeMyProgressToggle", "Include the My progress page").AsToggleButton().Toggle();
        SentenceIs(app, null, "with the switch off");
        app.Find("includeMyProgressToggle", "Include the My progress page").AsToggleButton().Toggle();
        SentenceIs(app, "A", "with the switch on again");
        Assert.Equal("a", app.Find(Field, Field).AsTextBox().Text);
        FileHolds(app, """["A"]""", "with the switch on again");
    }

    /// <summary>− while a new row is typed in only takes the row away; Escape does too; the switch off keeps the headings, and greys the list.</summary>
    [UiFact]
    public void ANewRowGoesAwayWithMinusOrEscapeAndTheSwitchKeepsTheHeadings()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        foreach (bool byEscape in new[] { false, true })
        {
            Click(app, "addSuccessCriteriaHeading");
            Type(app, "Not kept");
            if (byEscape) Keyboard.Type(VirtualKeyShort.ESCAPE);
            else PressMinusAndSeeTheRowKeepTheKeyboard(app);
            Assert.True(Retry.WhileFalse(() => app.FindOrNull(Field, TimeSpan.Zero) is null, Patience).Result, "the new row stayed");
            Assert.Equal("absent", InTheFile(app));
        }
        Add(app, "I can");
        FileHolds(app, """["I can"]""", "after Enter");
        app.Find("includeMyProgressToggle", "Include the My progress page").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => !app.Find("addSuccessCriteriaHeading", "Add").IsEnabled, Patience).Result, "+ is not greyed");
        FileHolds(app, """["I can"]""", "with the switch off");
    }
}

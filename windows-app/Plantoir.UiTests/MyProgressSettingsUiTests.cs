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
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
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
        Wait.UntilInputIsProcessed();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(text);
        Assert.True(Retry.WhileFalse(() => app.Find(Field, Field).AsTextBox().Text == text, Patience).Result, $"the row reads \"{app.Find(Field, Field).AsTextBox().Text}\", not \"{text}\"");
    }

    private static AutomationElement Row(DrivenApp app, string heading) => app.Find("successCriteriaHeading:" + heading, heading);

    private static void DoubleClick(DrivenApp app, string heading)
    {
        AutomationElement row = Row(app, heading);
        row.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        Wait.UntilInputIsProcessed();
        Mouse.DoubleClick(DrivenApp.MiddleOf(Row(app, heading), app.Window.BoundingRectangle));
    }

    private static void Add(DrivenApp app, string heading)
    {
        app.ClickMiddleOf(app.Find("addSuccessCriteriaHeading", "Add"));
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

        app.ClickMiddleOf(Row(app, "Learning goals"));
        Assert.True(Retry.WhileFalse(() => Row(app, "Learning goals").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault, Patience).Result, "the row clicked is not selected");
        Assert.Equal("learning goals", app.Find(Field, Field).AsTextBox().Text);
        app.ClickMiddleOf(app.Find("removeSuccessCriteriaHeading", "Remove"));
        FileHolds(app, """["learning goals"]""", "once nothing repeats");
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
        app.ClickMiddleOf(Row(app, "B"));
        FileHolds(app, """["B","C","Z"]""", "after the click");
        Assert.True(Retry.WhileFalse(() => Row(app, "B").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault, Patience).Result, "B is not selected");
        Assert.False(Row(app, "Z").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault);
        app.ClickMiddleOf(app.Find("removeSuccessCriteriaHeading", "Remove"));
        FileHolds(app, """["C","Z"]""", "after -");
    }

    /// <summary>− while a new row is typed in only takes the row away; Escape does too; the switch off keeps the headings, and greys the list.</summary>
    [UiFact]
    public void ANewRowGoesAwayWithMinusOrEscapeAndTheSwitchKeepsTheHeadings()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(Code);
        foreach (bool byEscape in new[] { false, true })
        {
            app.ClickMiddleOf(app.Find("addSuccessCriteriaHeading", "Add"));
            Type(app, "Not kept");
            if (byEscape) Keyboard.Type(VirtualKeyShort.ESCAPE);
            else app.ClickMiddleOf(app.Find("removeSuccessCriteriaHeading", "Remove"));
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

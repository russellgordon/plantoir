using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #986 through the real window: what no model test can see is WinUI's own
/// focus and text events. A switch is in the file at once; what is typed waits
/// for Enter or for the field to be left; opening a course writes nothing;
/// after Edit > Undo the page goes on writing; closing the window mid-edit
/// loses nothing.
/// </summary>
[Collection("drives the real app")]
public class CourseSettingsAutosaveUiTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private const string Code = CourseFixtures.NeverAsked;

    private static string ConfigPath(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json");

    /// <summary>The file as text, or "" while a write holds it.</summary>
    private static string Bytes(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return ""; }
    }

    private static string? Name(string path)
    {
        try { return (string?)JsonNode.Parse(Bytes(path))?["course_name"]; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static void Type(DrivenApp app, string text)
    {
        app.ClickMiddleOf(app.Find("courseNameField", "Course name"));
        Assert.True(Retry.WhileFalse(() => app.Find("courseNameField", "Course name").Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result,
                    "the click never gave Course name the keyboard");
        Wait.UntilInputIsProcessed();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Wait.UntilInputIsProcessed();
        Keyboard.Type(text);
        Assert.True(Retry.WhileFalse(() => app.Find("courseNameField", "Course name").AsTextBox().Text == text, Patience).Result,
                    $"the keys never reached the Course name field: it reads \"{app.Find("courseNameField", "Course name").AsTextBox().Text}\", the keyboard in " +
                    (app.Window.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault ?? "nothing"));
    }

    [UiFact]
    public void AChangeIsInTheFileWithNoSavePressedAndGoesOnBeingWrittenAfterAnUndo()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        string opened = Bytes(path);
        app.SelectCourse(Code);
        Thread.Sleep(2000);   // TextChanged arrives late in WinUI (plan review L9)
        Assert.Equal(opened, Bytes(path));

        // A switch: at once.
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("class_number"), Patience).Result, "the switch never reached the file");

        // Undone, and turned on again on the page that stayed open.
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Bytes(path) is { Length: > 0 } now && !now.Contains("class_number"), Patience).Result, "Undo never reached the file");
        // The page is drawn again after the file is put back: pressed only once it shows the switch off.
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("printBlank_class_number", TimeSpan.Zero)?.AsToggleButton().ToggleState
                                               == FlaUI.Core.Definitions.ToggleState.Off, Patience).Result, "the page never showed the Undo");
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("class_number"), Patience).Result, "after an Undo the page stopped writing");

        // Typed: not before Enter, not before the field is left.
        string? before = Name(path);
        Type(app, "Entered");
        Assert.Equal(before, Name(path));
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Entered", Patience).Result, "Enter did not write the name");
        Type(app, "Left");
        Assert.Equal("Entered", Name(path));
        Keyboard.Type(VirtualKeyShort.TAB);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Left", Patience).Result, "leaving the field did not write the name");

        // Closed mid-edit: written before Plantoir has gone.
        Type(app, "Typed as it closed");
        app.Window.Close();
        Assert.True(Retry.WhileFalse(() => Name(path) == "Typed as it closed", Patience).Result, "closing the window lost what was typed");
    }
}

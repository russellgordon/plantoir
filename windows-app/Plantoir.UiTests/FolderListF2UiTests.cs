using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// Ruling 222.10 through the real window: in a list in Course Settings F2
/// renames the selected folder or does nothing, and never opens Rename for the
/// course; in the sidebar it is still the course's. Both dialogs name their box
/// <c>renameField</c>, so what the box HOLDS says which one opened.
/// </summary>
[Collection("drives the real app")]
public class FolderListF2UiTests
{
    private const string Code = "SPH3U";
    private const string Folders = "Shared folders (all sections)";
    private const string Files = "Shared files (all sections)";

    private static void WriteCourse(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, Code);
        Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
        Directory.CreateDirectory(Path.Combine(dir, "Tasks"));
        Directory.CreateDirectory(Path.Combine(dir, "section1", "All Classes"));
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(dir, "Notes.md"), "# Notes\n", utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {Code}\n", utf8);
        var config = new JsonObject
        {
            ["course_code"] = Code,
            ["course_name"] = "Physics",
            ["shared_folders"] = new JsonArray("Concepts", "Tasks"),
            ["per_section_folders"] = new JsonArray("All Classes"),
            ["shared_files"] = new JsonArray("Notes.md"),
            ["per_section_files"] = new JsonArray(),
            ["num_sections"] = 1,
            ["section_numbers"] = new JsonArray(1),
        };
        File.WriteAllText(Path.Combine(dir, "course_config.json"), config.ToJsonString(), utf8);
    }

    private static void SelectRow(DrivenApp app, string list, string name)
    {
        string id = $"row:{list}:{name}";
        app.ClickMiddleOf(app.ShowInCourseSettings(id, name));
        Assert.True(Retry.WhileFalse(() => app.Find(id, name).Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault,
                                     TimeSpan.FromSeconds(10)).Result, $"{name} was not selected");
    }

    private static void GiveTheKeyboardTo(DrivenApp app, string id, string describedAs)
    {
        AutomationElement control = app.ShowInCourseSettings(id, describedAs);
        app.BringToFront();
        control.Focus();
        HasTheKeyboard(app, id, describedAs);
    }

    private static void HasTheKeyboard(DrivenApp app, string id, string describedAs) =>
        Assert.True(Retry.WhileFalse(() => app.Window.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault == id,
                                     TimeSpan.FromSeconds(10)).Result, $"{describedAs} has not the keyboard");

    private static string WhatF2Renames(DrivenApp app)
    {
        Keyboard.Type(VirtualKeyShort.F2);
        string name = app.Find("renameField", "the box of the Rename dialog F2 opens").AsTextBox().Text;
        MenuBar.CloseDialog(app);
        return name;
    }

    private static void F2DoesNothing(DrivenApp app, string where)
    {
        Keyboard.Type(VirtualKeyShort.F2);
        app.AssertAbsent("renameField", $"a Rename dialog after F2 {where}");
    }

    [UiFact]
    public void F2RenamesTheSelectedFolderAndNeverTheCourse()
    {
        using var app = new DrivenApp(WriteCourse);
        app.SelectCourse(Code);

        // No row selected, then a list with no rows: the keyboard is on the list's own +.
        GiveTheKeyboardTo(app, "add:Per-section folders", "+ under a list with no row selected");
        F2DoesNothing(app, "with no row selected");
        GiveTheKeyboardTo(app, "add:Per-section files", "+ under the empty list");
        F2DoesNothing(app, "in an empty list");

        SelectRow(app, Files, "Notes");
        F2DoesNothing(app, "on a file");

        SelectRow(app, Folders, "Concepts");
        Assert.Equal("Concepts", WhatF2Renames(app));

        // A name being typed in the list's own Add field, with a folder selected behind it.
        app.ShowInCourseSettings("add:" + Folders, "+ under the shared folders").AsButton().Invoke();
        app.Find("addField:" + Folders, "the new folder's name");
        HasTheKeyboard(app, "addField:" + Folders, "the new folder's name");
        Keyboard.Type("Labs");
        F2DoesNothing(app, "while a name is typed");
        Assert.Equal("Labs", app.Find("addField:" + Folders, "the new folder's name").AsTextBox().Text);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("addField:" + Folders, TimeSpan.Zero) is null, TimeSpan.FromSeconds(10)).Result,
                    "the + flyout stayed open");

        // Everywhere else F2 stays the course's (ruling 213.8).
        app.SelectCourse(Code);
        Assert.Equal(Code, WhatF2Renames(app));
    }
}

using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1257 through the real window: the Materials row of a course that records a
/// folder, on Course Settings' page and with no assistant needed; the two
/// folders the picker refuses, staying open; and a folder chosen, in the
/// course's record and in the row.
/// </summary>
[Collection("drives the real app")]
public class MaterialsFolderUiTests
{
    private const string Code = "UIMAT";

    private static bool Soon(Func<bool> done) =>
        Retry.WhileFalse(done, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;

    private static void WriteTheCourse(string courses)
    {
        EndToEnd.WriteCourse(courses, Code, "A course with materials", new[] { "Concepts" });
        string file = MaterialsFolder.FilePath(Path.Combine(courses, Code));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{\"folder\":\"Handouts that moved\"}");
    }

    private static string? Recorded(string courseDirectory)
    {
        try { return (string?)JsonNode.Parse(File.ReadAllText(MaterialsFolder.FilePath(courseDirectory)))?["folder"]; }
        catch (IOException) { return null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static string? Line(DrivenApp app) => app.FindOrNull("materialsFolderProblem", TimeSpan.FromSeconds(1))?.Name;

    [UiFact]
    public void TheFolderForMaterialsIsShownRefusedAndChosen()
    {
        using var app = new DrivenApp(WriteTheCourse);
        string course = Path.Combine(app.WorkspacePath, "courses", Code);
        app.SelectCourse(Code);
        Assert.True(Soon(() => Line(app) == CourseSettingsWording.MaterialsFolderGone), "the row does not ask for a folder in place of the one that moved");

        app.Find("materialsFolderChooseButton", "Choose… beside Materials").AsButton().Invoke();
        foreach (var (folder, sentence) in new[]
                 {
                     (course, CourseSettingsWording.MaterialsFolderInsideACourse),
                     (app.WorkspacePath, CourseSettingsWording.MaterialsFolderHoldsTheCourses),
                 })
        {
            PressSelectFolder(EndToEnd.OpenFolderPicker(app), folder);
            AutomationElement? Refusal() => app.Desktop.FindFirstDescendant(cf => cf.ByName(sentence));
            Assert.True(Soon(() => Refusal() is not null), "the picker did not say: " + sentence);
            var message = Refusal()!;
            while (message.ControlType != ControlType.Window) message = message.Parent;
            message.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName("OK")))!.AsButton().Invoke();
            Assert.True(Soon(() => Refusal() is null), "the refusal stayed");
            Assert.NotNull(EndToEnd.FolderPickerOrNull(app));   // still open
        }

        string chosen = Directory.CreateDirectory(Path.Combine(app.WorkspacePath, "Paper")).FullName;
        EndToEnd.ChooseInFolderPicker(app, chosen);
        Assert.True(Soon(() => Recorded(course) == "Paper"), "the folder chosen is not in the course's record");
        Assert.True(Soon(() => DrivenApp.TextsUnder(app.Find("materialsFolderTrail", "the trail")).Contains("Paper")),
                    "the trail does not end in the folder chosen");
        Assert.True(Soon(() => Line(app) is null), "a line is still under a folder that is there");
    }

    /// <summary>A materials folder that holds the courses, as an assistant can have recorded: − is greyed and says why, until another folder is chosen.</summary>
    [UiFact]
    public void RemoveIsGreyedWithItsReasonWhileTheMaterialsCannotBeCopied()
    {
        using var app = new DrivenApp(courses =>
        {
            WriteTheCourse(courses);
            string record = new JsonObject { ["folder"] = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(courses)) }.ToJsonString();
            File.WriteAllText(MaterialsFolder.FilePath(Path.Combine(courses, Code)), record);
        });
        app.SelectCourse(Code);
        AutomationElement Minus() => app.Find("removeSelectedButton", "the − button");
        string Help() => Minus().Properties.HelpText.ValueOrDefault ?? "";
        string reason = MaterialsHolds.RemoveButtonHelp(MaterialsHold.HoldsTheCourses, Code)!;
        Assert.True(Soon(() => !Minus().IsEnabled && Help() == reason), "− is not greyed with its reason");

        string chosen = Directory.CreateDirectory(Path.Combine(app.WorkspacePath, "Paper")).FullName;
        app.Find("materialsFolderChooseButton", "Choose… beside Materials").AsButton().Invoke();
        EndToEnd.ChooseInFolderPicker(app, chosen);
        Assert.True(Soon(() => Minus().IsEnabled && Help().Length == 0), "− did not come back with the folder chosen");
    }

    private static void PressSelectFolder(AutomationElement picker, string folder)
    {
        var box = picker.FindFirstDescendant(cf => cf.ByAutomationId("1152").And(cf.ByControlType(ControlType.Edit)))!;
        box.Patterns.Value.Pattern.SetValue(folder);
        // Invoke returns only when the refusal is answered, so it is not waited for.
        var select = picker.FindFirstDescendant(cf => cf.ByAutomationId("1").And(cf.ByControlType(ControlType.Button)))!;
        _ = Task.Run(() => { try { select.AsButton().Invoke(); } catch { } });
    }
}

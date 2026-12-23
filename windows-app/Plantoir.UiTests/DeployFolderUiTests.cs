using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #986 through the real window: choosing "A folder on this PC" opens Windows'
/// folder picker, Cancel puts the menu back, a folder that cannot be written to
/// is refused in the picker, which stays open, and one inside it can still be
/// reached; and Deploy greyed for a folder that is gone, and back with it.
/// </summary>
[Collection("drives the real app")]
public class DeployFolderUiTests
{
    private static bool Soon(Func<bool> done) =>
        Retry.WhileFalse(done, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result;

    /// <summary>A setting as the course's file has it, or null while a write holds the file.</summary>
    private static string? OnDisk(string configPath, string key)
    {
        try { return (string?)JsonNode.Parse(File.ReadAllText(configPath))?[key]; }
        catch (IOException) { return null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static void SetLock(string folder, bool locked)
    {
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var info = new DirectoryInfo(folder);
        DirectorySecurity security = info.GetAccessControl();
        if (locked) security.AddAccessRule(rule); else security.RemoveAccessRule(rule);
        info.SetAccessControl(security);
    }

    [UiFact]
    public void TheFolderIsChosenInTheSystemsPicker()
    {
        string root = Directory.CreateTempSubdirectory("plantoir-ui-deploy").FullName;
        string locked = Directory.CreateDirectory(Path.Combine(root, "School server")).FullName;
        string inside = Directory.CreateDirectory(Path.Combine(locked, "My sites")).FullName;
        SetLock(locked, locked: true);
        try
        {
            using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
            app.SelectCourse(CourseFixtures.NeverAsked);
            string before = app.Find("deployTargetPicker", "Deploy to").AsComboBox().SelectedItem!.Name;
            string configPath = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.NeverAsked, "course_config.json");
            string fileBefore = File.ReadAllText(configPath);

            DeployPicker.Choose(app, "local_folder");
            var picker = EndToEnd.OpenFolderPicker(app);
            picker.FindFirstDescendant(cf => cf.ByAutomationId("2").And(cf.ByControlType(ControlType.Button)))!.AsButton().Invoke();
            Assert.True(Soon(() => EndToEnd.FolderPickerOrNull(app) is null), "the picker stayed after Cancel");
            Assert.True(Soon(() => app.Find("deployTargetPicker", "Deploy to").AsComboBox().SelectedItem?.Name == before),
                        "Cancel did not put the menu back");
            Assert.Equal(fileBefore, File.ReadAllText(configPath));   // Cancel wrote nothing

            DeployPicker.Choose(app, "local_folder");
            picker = EndToEnd.OpenFolderPicker(app);
            PressSelectFolder(picker, locked);
            string sentence = CourseConfiguration.DeployFolderProblem(locked)!;
            AutomationElement? Refusal() => app.Desktop.FindFirstDescendant(cf => cf.ByName(sentence));
            Assert.True(Soon(() => Refusal() is not null), "the picker did not refuse a folder that cannot be written to");
            var message = Refusal()!;
            while (message.ControlType != ControlType.Window) message = message.Parent;
            message.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName("OK")))!.AsButton().Invoke();
            Assert.True(Soon(() => Refusal() is null), "the refusal stayed");
            Assert.NotNull(EndToEnd.FolderPickerOrNull(app));   // still open

            EndToEnd.ChooseInFolderPicker(app, inside);
            Assert.True(Soon(() => app.FindOrNull("deployFolderTrail", TimeSpan.FromSeconds(1)) is not null), "no trail for the folder chosen");
            Assert.True(Soon(() => DrivenApp.TextsUnder(app.Find("deployFolderTrail", "the trail")).Contains("My sites")),
                        "the trail does not end in the folder chosen");
            Assert.True(Soon(() => OnDisk(configPath, "deploy_target") == "local_folder"
                                   && OnDisk(configPath, "deploy_folder_path")?.EndsWith(Path.Combine("School server", "My sites")) == true),
                        "the folder chosen is not in the course's file");
            app.AssertAbsent("deployFolderProblem", "a problem under a usable folder", TimeSpan.FromSeconds(1));
        }
        finally
        {
            SetLock(locked, locked: false);
            Directory.Delete(root, recursive: true);
        }
    }

    private static void PressSelectFolder(AutomationElement picker, string folder)
    {
        var box = picker.FindFirstDescendant(cf => cf.ByAutomationId("1152").And(cf.ByControlType(ControlType.Edit)))!;
        box.Patterns.Value.Pattern.SetValue(folder);
        // Invoke returns only when the refusal is answered, so it is not waited for.
        var select = picker.FindFirstDescendant(cf => cf.ByAutomationId("1").And(cf.ByControlType(ControlType.Button)))!;
        _ = Task.Run(() => { try { select.AsButton().Invoke(); } catch { } });
    }

    [UiFact]
    public void DeployIsGreyedForAFolderThatIsGoneAndComesBackWithIt()
    {
        string root = Directory.CreateTempSubdirectory("plantoir-ui-deploy").FullName;
        string site = Path.Combine(root, "Site");
        try
        {
            using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, "UIGONE", "A folder that is gone",
                                          new[] { "Concepts" }, EndToEnd.PublishesTo(site)));
            app.SelectCourse("UIGONE");
            Assert.True(Soon(() => app.FindOrNull("deployFolderProblem", TimeSpan.FromSeconds(1))?.Name == CourseSettingsWording.DeployFolderGone),
                        "Course Settings does not say the folder is gone");
            app.SelectSection("UIGONE", 1);
            Assert.True(Soon(() => !app.Find("deployButton", "Deploy").IsEnabled), "Deploy is offered with its folder gone");
            Assert.Equal(CourseSettingsWording.DeployFolderGone, app.Find("deployButton", "Deploy").HelpText);
            Assert.True(FixWithButtonsUiTests.RestThePointerOn(app, app.Find("deployButton", "Deploy"), CourseSettingsWording.DeployFolderGone, "", "deploy"),
                        "the pointer on the greyed Deploy is told nothing");

            Directory.CreateDirectory(site);
            FolderTrailUiTests.LeaveTheFrontAndComeBack(app);
            Assert.True(Soon(() => app.Find("deployButton", "Deploy").IsEnabled), "Deploy did not come back with its folder");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}

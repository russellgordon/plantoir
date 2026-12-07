using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #873-9a, the mac's #909: a whole-course restore that worked and kept what
/// was in the course folder says where, once, in the alert titled
/// <c>restoredTitle</c> with one button, OK (the mac's backup alert,
/// <c>SidebarView.swift</c> 520 to 525); a restore that kept nothing shows no
/// alert and selects the course. The words are read from the contract by key
/// (<c>course-management.json</c> → <c>backups.restoreWholeCourse.wording</c>).
/// The backup is a real one made by <see cref="CourseArchiver.BackUpCourse"/>;
/// every wait is on a condition, never a fixed delay.
/// </summary>
[Collection("drives the real app")]
public class WholeCourseRestoreUiTests
{
    private const string Code = "WCR3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private static JsonObject Wording =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "course-management.json")))!
            ["backups"]!["restoreWholeCourse"]!["wording"]!.AsObject();

    private static string Template(string key) => Wording[key]!.GetValue<string>().Replace("{CODE}", Code);

    private static int ArchivedCount(DrivenApp app) => Workspace.FindArchivedItems(app.WorkspacePath).Count;

    /// <summary>Writes the course and backs it up whole; <paramref name="afterTheBackup"/> runs on the course folder after.</summary>
    private static DrivenApp Launch(Action<string> afterTheBackup, out Func<string> backupName)
    {
        string name = "";
        backupName = () => name;
        return new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses));
            afterTheBackup(Path.Combine(courses, Code));
        });
    }

    /// <summary>All Backups…, the backup's Restore…, and the whole-course question's Restore (the default, Enter).</summary>
    private static void RestoreTheWholeCourse(DrivenApp app, string backupName)
    {
        app.PressRowMenuItem("backupsGroup", "All Backups…");
        var row = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("allBackups-" + backupName)),
                                  Patience).Result;
        Assert.True(row is not null, "All Backups does not list the backup");
        app.RightClickMiddleOf(row!);
        var restore = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.MenuItem))),
                                      Patience).Result;
        Assert.True(restore is not null, "the backup's menu offers no Restore…");
        DrivenApp.PressMenuItem(restore!);
        var question = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name == "Restore" ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore… did not ask the whole-course question");
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
    }

    /// <summary>
    /// (a) A course folder that is there but holds no <c>course_config.json</c>:
    /// nothing is archived and what was in it is kept whole, so the alert
    /// titled <c>restoredTitle</c> says <c>keptWhatWasInTheFolder</c>, with
    /// one button, OK, which closes it.
    /// </summary>
    [UiFact]
    public void ARestoreThatKeptWhatWasInTheFolderSaysWhereInTheRestoredAlert()
    {
        using var app = Launch(course => File.Delete(Path.Combine(course, "course_config.json")), out var backupName);

        RestoreTheWholeCourse(app, backupName());

        string title = Template("restoredTitle");
        string sentenceUpToThePlace = Template("keptWhatWasInTheFolder").Split("{KEPT}")[0];
        var alert = Retry.WhileNull(() => app.OpenDialog() is { } dialog && dialog.Name == title ? dialog : null,
                                    TimeSpan.FromSeconds(60)).Result;
        Assert.True(alert is not null, "no alert titled " + title + "; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
        var said = DrivenApp.TextsUnder(alert!);
        Assert.Contains(said, text => text.StartsWith(sentenceUpToThePlace, StringComparison.Ordinal));
        Assert.Equal(0, ArchivedCount(app));

        var close = alert!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        var primary = alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        var secondary = alert.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        Assert.True(close is not null, "the alert has no OK");
        Assert.Equal("OK", close!.Name);
        Assert.True(primary is null || primary.IsOffscreen, "the alert shows a second button");
        Assert.True(secondary is null || secondary.IsOffscreen, "the alert shows a third button");
        close.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "OK did not close the alert");
    }

    /// <summary>(b) A listed course restored with nothing written meanwhile: no alert, and the course selected.</summary>
    [UiFact]
    public void ARestoreThatKeptNothingShowsNoAlertAndSelectsTheCourse()
    {
        using var app = Launch(_ => { }, out var backupName);

        RestoreTheWholeCourse(app, backupName());

        // The course selected opens its settings (DrivenApp.SelectCourse's marker); the course as it was is archived.
        bool Selected()
        {
            try
            {
                return ArchivedCount(app) == 1
                       && app.Window.FindFirstDescendant(cf => cf.ByAutomationId("openFoldersHelpButton")) is not null;
            }
            catch { return false; }
        }
        Assert.True(Retry.WhileFalse(Selected, TimeSpan.FromSeconds(60)).Result,
            $"the restore did not archive the course ({ArchivedCount(app)} archived) and select it; the dialog on screen: "
            + (app.OpenDialog()?.Name ?? "none"));
        var dialog = app.OpenDialog();
        Assert.True(dialog is null, "a restore that kept nothing showed " + dialog?.Name + ": " + string.Join(" | ", dialog is null ? [] : DrivenApp.TextsUnder(dialog)));
    }
}

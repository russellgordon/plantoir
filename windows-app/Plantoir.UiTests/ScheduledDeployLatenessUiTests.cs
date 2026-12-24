using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1172 through the real window: Course Settings shows how late a scheduled
/// deploy may still run, a choice is in the file at once, and Edit > Undo
/// takes it back and shows it. Written without a machine: UNPROVEN until its
/// first run.
/// </summary>
[Collection("drives the real app")]
public class ScheduledDeployLatenessUiTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private const string Key = "scheduled_deploy_may_run_late_days";

    private static ComboBox Box(DrivenApp app) =>
        app.Find("scheduledDeployLatenessPicker", CourseSettingsWording.MayRunLateTitle).AsComboBox();

    private static void Eventually(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, Patience, ignoreException: true).Result, otherwise);

    private static JsonNode? Stored(string path) => JsonNode.Parse(File.ReadAllText(path))![Key];

    [UiFact]
    public void AChoiceIsWrittenAtOnceAndUndoTakesItBack()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.NeverAsked, "course_config.json");
        app.SelectCourse(CourseFixtures.NeverAsked);
        string aWeek = CourseSettingsWording.MayRunLateChoice(7), twoWeeks = CourseSettingsWording.MayRunLateChoice(14);

        Assert.Equal(CourseSettingsWording.MayRunLateTitle, Box(app).Name);
        Assert.Contains(CourseSettingsWording.MayRunLateCaption, DrivenApp.TextsUnder(app.Window));
        Eventually(() => Box(app).SelectedItem?.Text == aWeek, "a course never asked does not show " + aWeek);
        Assert.Null(Stored(path));

        Box(app).Select(twoWeeks);
        Eventually(() => (int?)Stored(path) == 14, "the choice never reached the file");
        // The list closed first: one still open takes the press meant for Edit.
        Box(app).Collapse();
        Eventually(() => Box(app).ExpandCollapseState == ExpandCollapseState.Collapsed, "the list stayed open");

        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Eventually(() => Stored(path) is null, "Undo never reached the file");
        Eventually(() => Box(app).SelectedItem?.Text == aWeek, "the page never showed the Undo");
    }
}

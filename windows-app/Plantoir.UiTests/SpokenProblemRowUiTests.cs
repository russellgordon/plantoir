using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// What Narrator says of a row of the Problems tab when it is reached, ticked
/// and unticked (#777, by #1217's way): its kind, its page, and "on" or "off",
/// which the owner accepts for ticked and not ticked (ruling 270).
/// What UI Automation is told is <c>ProblemsTabUiTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class SpokenProblemRowUiTests
{
    private const string Code = "MPM2D";

    private static string SpokenName(int lesson) => $"Page settings, Lesson {lesson}, Unit 1/Lesson {lesson}";

    private static AutomationElement? Row(DrivenApp app, int lesson) =>
        app.FindOrNull($"problemRow-pageSettingsUnreadable|Unit 1/Lesson {lesson}", DrivenApp.LongEnough);

    /// <summary>A build that found two pages whose settings cannot be read, as the launchers record it.</summary>
    private static void TwoProblems(string workspace)
    {
        string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var rows = new JsonArray();
        var ids = new JsonArray();
        for (int lesson = 1; lesson <= 2; lesson++)
        {
            string page = $"Unit 1/Lesson {lesson}", id = $"pageSettingsUnreadable|{page}";
            ids.Add(id);
            rows.Add(new JsonObject
            {
                ["id"] = id, ["kind"] = "pageSettingsUnreadable", ["page"] = page, ["reason"] = "", ["item"] = $"“{page}”",
                ["sentence"] = $"The settings at the top of “{page}” in {Code} Section 1 could not be read.",
                ["detail"] = "Check the lines between the two --- lines.", ["fixable"] = false, ["prompt"] = "p", ["from"] = "build",
                ["firstSeen"] = now, ["lastSeen"] = now,
            });
        }
        var record = new JsonObject
        {
            ["version"] = 1, ["course"] = Code, ["section"] = 1, ["buildId"] = "SPOKEN", ["builtAt"] = now, ["occasion"] = "preview",
            ["pagesShown"] = new JsonArray(), ["before"] = new JsonArray(), ["siteSaidComplete"] = true, ["alertKey"] = "SPOKEN",
            ["changed"] = new JsonObject { ["new"] = ids, ["gone"] = new JsonArray() }, ["rows"] = rows,
        };
        string path = SectionProblemsRecord.PathFor(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                         FolderContainers.FolderIdentifier(workspace)), Code, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, record.ToJsonString(), new UTF8Encoding(false));
    }

    [NarratorFact]
    public void ARowsTickIsSaidWhenItIsReachedAndWhenItChanges()
    {
        using var narrator = Narrator.Started(nameof(ARowsTickIsSaidWhenItIsReachedAndWhenItChanges));
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }), beforeLaunch: TwoProblems);
        narrator.GivesTheFrontTo(app);
        app.SelectSection(Code, 1);
        AutomationElement? First() => Row(app, 1);
        AutomationElement? Second() => Row(app, 2);

        narrator.Step("Show opens the Problems tab on its first row", SpokenChange.Reached, () => app.Find("newProblemsShow", "Show").AsButton().Invoke(),
                      First, SpokenName(1), SpokenTick.On, isAnOpening: true);
        narrator.Step("Space unticks the row", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), First, SpokenName(1), SpokenTick.Off);
        narrator.Step("Down arrow, to the second row", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.DOWN), Second, SpokenName(2), SpokenTick.On);
        narrator.Step("Up arrow, back to the unticked row", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.UP), First, SpokenName(1), SpokenTick.Off);
        narrator.Step("Space ticks the row again", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), First, SpokenName(1), SpokenTick.On);
        // Twice more, so that Narrator keeping back a word now and then is not taken for a row that never says its tick.
        narrator.Step("Space unticks it once more", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), First, SpokenName(1), SpokenTick.Off);
        narrator.Step("Space ticks it once more", SpokenChange.Ticked, () => narrator.Press(app, VirtualKeyShort.SPACE), First, SpokenName(1), SpokenTick.On);
        narrator.SaidByItself();
    }
}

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

    private static string SpokenName(int lesson) => $"Page settings, Lesson {lesson}, Can’t be read, Unit 1/Lesson {lesson}";

    private static AutomationElement? Row(DrivenApp app, int lesson) =>
        app.FindOrNull($"problemRow-pageSettingsUnreadable|Unit 1/Lesson {lesson}", DrivenApp.LongEnough);

    private const int Sections = 3;

    private static void WriteTheCourse(string courses) => EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }, config =>
    {
        config["num_sections"] = Sections;
        config["section_numbers"] = new JsonArray(1, 2, 3);
    });

    private static void TwoProblemsInEachSection(string workspace)
    {
        for (int section = 1; section <= Sections; section++) TwoProblems(workspace, section);
    }

    /// <summary>A build that found two pages whose settings cannot be read, as the launchers record it.</summary>
    private static void TwoProblems(string workspace, int section)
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
                ["sentence"] = $"The settings at the top of “{page}” in {Code} Section {section} could not be read.",
                ["detail"] = "Check the lines between the two --- lines.", ["name"] = "Can’t be read", ["place"] = page,
                ["whatWentWrong"] = "The settings of this page can’t be read, so it is hidden from students.",
                ["whatToDo"] = "Correct the lines at the top of the page in Obsidian, then preview again.", ["fixable"] = false, ["prompt"] = "p", ["from"] = "build",
                ["firstSeen"] = now, ["lastSeen"] = now,
            });
        }
        var record = new JsonObject
        {
            ["version"] = 1, ["course"] = Code, ["section"] = section, ["buildId"] = $"SPOKEN{section}", ["builtAt"] = now, ["occasion"] = "preview",
            ["pagesShown"] = new JsonArray(), ["before"] = new JsonArray(), ["siteSaidComplete"] = true, ["alertKey"] = $"SPOKEN{section}",
            ["changed"] = new JsonObject { ["new"] = ids, ["gone"] = new JsonArray() }, ["rows"] = rows,
        };
        string path = SectionProblemsRecord.PathFor(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                         FolderContainers.FolderIdentifier(workspace)), Code, section);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, record.ToJsonString(), new UTF8Encoding(false));
    }

    [NarratorFact]
    public void ARowsTickIsSaidWhenItIsReachedAndWhenItChanges()
    {
        using var narrator = Narrator.Started(nameof(ARowsTickIsSaidWhenItIsReachedAndWhenItChanges));
        using var app = new DrivenApp(WriteTheCourse, beforeLaunch: TwoProblemsInEachSection);
        narrator.GivesTheFrontTo(app);
        AutomationElement? First() => Row(app, 1);
        AutomationElement? Second() => Row(app, 2);

        // Show answers a section's line for good, so the tab is opened in each section: one that always opens in silence
        // is red (Narrator.SaidByItself). Three times, because Narrator was silent in 3 of 20 openings (2027-01-01).
        for (int section = Sections; section >= 1; section--)
        {
            app.SelectSection(Code, section);
            narrator.Step($"Show opens the Problems tab of Section {section} on its first row", SpokenChange.ViewOpened,
                          () => app.Find("newProblemsShow", "Show").AsButton().Invoke(), First, SpokenName(1), SpokenTick.On);
            if (section > 1)
                narrator.Step("Down arrow, to the second row", SpokenChange.Reached, () => narrator.Press(app, VirtualKeyShort.DOWN), Second, SpokenName(2), SpokenTick.On);
        }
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

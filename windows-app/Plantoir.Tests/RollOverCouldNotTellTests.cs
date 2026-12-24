using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 night-2w: a roll-over onto a new website that meets a website record
/// which exists but cannot be READ says it could not tell, in Russell's words
/// of 2026-12-12 (<c>rolloverCouldNotTellFromTheMenu</c> from the menu,
/// <c>rolloverCouldNotTell</c> from the assistant), never "could not be moved
/// off"; a record that was read and could not be MOVED still says today's
/// sentence. The mac's <c>RolloverWebsiteTests</c> and
/// <c>RollOverFromTheMenuTests</c> (#899 night-2).
/// </summary>
/// <remarks>
/// The record is made unreadable by a FOLDER in its place: deterministic, and
/// the roll-over's own backup copies a folder as readily as a file, where a
/// lock that shut readers out would fail the backup first.
/// </remarks>
[Collection(SharedActivityState.Name)]
public sealed class RollOverCouldNotTellTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-rollover-could-not-tell").FullName;
    private readonly string _course;
    private readonly FakeScheduler _scheduler;

    public RollOverCouldNotTellTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        _course = Path.Combine(_folder, "courses", "ICS3U");
        Directory.CreateDirectory(_course);
        File.WriteAllText(Path.Combine(_course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "deploy_folder_path": "",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-08");
        TimetableMemory.Write(_folder, "ICS3U", 1,
            new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
            "typed in by hand", new DateOnly(2026, 9, 8));
        _scheduler = new FakeScheduler(_folder);
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>
    /// A record that cannot be read is kept apart from one that could not be
    /// moved. MUST FAIL with the read failure filed under still pinned again.
    /// </summary>
    [Fact]
    public void ARecordThatCannotBeReadIsNotCalledStillPinned()
    {
        string record = UnreadableRecord();

        var release = Menu().ReleaseSite(Menu().Course("ICS3U"), 1);

        Assert.False(release.ReleasedAnything);
        Assert.Equal(".netlify_sites/section1.json", Assert.Single(release.CouldNotRead));
        Assert.Empty(release.StillPinned);
        Assert.True(Directory.Exists(record), "The record must stay where it is.");
    }

    /// <summary>
    /// From Classes ▸ Roll Over to a New Year…: the menu's words, never the
    /// assistant's and never "could not be moved off". MUST FAIL with the
    /// menu given the assistant's words, or the read failure still pinned.
    /// </summary>
    [Fact]
    public async Task FromTheMenu_ARecordThatCannotBeReadSaysItCouldNotTell()
    {
        string record = UnreadableRecord();

        string said = Summary(await Apply(Menu(), "new"));

        Assert.Contains(Contract("rolloverCouldNotTellFromTheMenu"), said);
        Assert.DoesNotContain(Contract("rolloverCouldNotTell"), said);
        Assert.DoesNotContain(Contract("rolloverCouldNotStartANewWebsiteFromTheMenu"), said);
        Assert.True(Directory.Exists(record), "The record must stay where it is.");
    }

    /// <summary>
    /// From the assistant: its first-person twin. MUST FAIL with the read
    /// failure still pinned.
    /// </summary>
    [Fact]
    public async Task FromTheAssistant_ARecordThatCannotBeReadSaysItCouldNotTell()
    {
        string record = UnreadableRecord();

        CallToolResult result = await Apply(Window(), "new");
        string said = Summary(result) + "\n" + Body(result);

        Assert.Contains(Contract("rolloverCouldNotTell"), said);
        Assert.DoesNotContain(Contract("rolloverCouldNotTellFromTheMenu"), said);
        Assert.DoesNotContain(Contract("rolloverCouldNotStartANewWebsite"), said);
        Assert.True(Directory.Exists(record), "The record must stay where it is.");
    }

    /// <summary>
    /// A record that was read and could not be moved (held open by another
    /// program, readers allowed) is found when the rollover's one step is
    /// made, so the WHOLE rollover is refused and "Nothing was changed" is
    /// true, said with the door's own refusal sentence, as on the mac
    /// (DeployCommand.planSiteRelease files only an unreadable record apart;
    /// makeTheRolloverStep throws the step's refusal) (#949 S7b2a).
    /// </summary>
    [Fact]
    public async Task ARecordThatCouldNotBeMovedRefusesTheWholeRollover()
    {
        string directory = Path.Combine(_course, ".netlify_sites");
        Directory.CreateDirectory(directory);
        string record = Path.Combine(directory, "section1.json");
        File.WriteAllText(record, """{"id": "ics3u-s1-2025-gordon", "name": "ics3u-s1-2025-gordon"}""");
        SortedDictionary<string, string> before = EveryFileAndItsBytes(_course);

        string said;
        using (new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            said = Summary(await Apply(Menu(), "new"));
        }

        Assert.StartsWith(AssistWorkspace.NothingWasChanged("“section1.json”"), said);
        Assert.DoesNotContain(AssistWording.RolloverCouldNotStartANewWebsiteFromTheMenu(".netlify_sites/section1.json"), said);
        Assert.DoesNotContain(Contract("rolloverCouldNotTellFromTheMenu"), said);
        Assert.Equal(before, EveryFileAndItsBytes(_course));
    }

    // ---- Helpers ---------------------------------------------------------------------------

    /// <summary>A folder where the Netlify record should be: it exists and cannot be read.</summary>
    private string UnreadableRecord()
    {
        string record = Path.Combine(_course, ".netlify_sites", "section1.json");
        Directory.CreateDirectory(record);
        return record;
    }

    private static string Contract(string key) =>
        ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    private AssistWorkspace Menu() =>
        new(_folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.Menu };

    private AssistWorkspace Window() => new(_folder, new FakeLauncher(), undo: new UndoHistory());

    private static Task<CallToolResult> Apply(AssistWorkspace workspace, string website) =>
        new PlantoirTools(workspace).ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default,
                                                   pages: null, meetings: null, firstDay: "", startYear: 0,
                                                   website: website, rollover: "yes");

    private static string Summary(CallToolResult result) =>
        result.Meta?[AssistToolAnswer.TeacherSummaryKey]?.ToString() ?? Body(result);

    private static string Body(CallToolResult result) =>
        result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    private void Class(string title, string date)
    {
        string full = Path.Combine(_course, "section1", "All Classes", title + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"---\ndraft: false\ncreated: {date}T07:00:00.000-0400\n---\nBody.\n");
    }

    /// <summary>Every file under <paramref name="root"/> and its bytes, to show a refused rollover changed nothing.</summary>
    private static SortedDictionary<string, string> EveryFileAndItsBytes(string root)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            byte[] bytes;
            using (var reading = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new MemoryStream())
            {
                reading.CopyTo(copy);
                bytes = copy.ToArray();
            }
            files[Path.GetRelativePath(root, path)] = Convert.ToHexString(bytes);
        }
        return files;
    }
}

using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S1 (the mac's u7-8, <c>UndoBackUpNowIsNotAStepTests.swift</c>): Back Up
/// Now is not a step and clears nothing (Russell, Round 10 of 2026-12-13;
/// <c>shared-rules.json → undo.rule.clearing</c> and <c>undo.stepCases</c>'
/// backUpNow row). The behaviour already held; this pins it. Tests 1 and 2
/// compare a list Back Up Now never reaches (it uses <c>UndoLists.Current</c>),
/// so they pin only that nothing is written there; the source scan, test 3,
/// is what pins that Back Up Now records no step (S1's review, L1).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoBackUpNowIsNotAStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "TST1O";
    private const string RowName = "Back Up Now is not a step: the Undo list is exactly as it was, nothing cleared";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-back-up-now-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string CourseFolder => Path.Combine(Courses, Code);
    private string ListFolder => Path.Combine(_root, "undo");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoJournal Journal() =>
        new(ListFolder, _clock, process => process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, _clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private Course MakeTheCourse()
    {
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1"));
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "Day 1.md"), "# Day 1\n");
        byte[] config = Encoding.UTF8.GetBytes(new JsonObject { ["course_code"] = Code }.ToJsonString());
        File.WriteAllBytes(Path.Combine(CourseFolder, "course_config.json"), config);
        return new Course(Code, CourseFolder, CourseConfiguration.FromBytes(config));
    }

    /// <summary>Two steps on the list, the newest undone: what Back Up Now must leave exactly as it is.</summary>
    private void TwoStepsOnTheList()
    {
        UndoJournal journal = Journal();
        for (int number = 1; number <= 2; number++)
        {
            UndoOutcome made = new UndoDoor(journal).Perform(new UndoStepDraft
            {
                ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = Folder, Course = Code,
                Changes = [new UndoFileChange($"courses/TST1O/section1/Page {number}.md", null, Encoding.UTF8.GetBytes("Page.\n"))],
            });
            Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        }
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
    }

    private static Dictionary<string, byte[]> BytesUnder(string folder)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file)] = File.ReadAllBytes(file);
        return found;
    }

    private static void AssertTheSame(Dictionary<string, byte[]> before, Dictionary<string, byte[]> after)
    {
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach ((string path, byte[] bytes) in before) Assert.True(bytes.AsSpan().SequenceEqual(after[path]), path + " changed");
    }

    private void SixOlderCopies(string maker)
    {
        string backups = Path.Combine(Courses, "_backups", Code);
        Directory.CreateDirectory(backups);
        for (int day = 1; day <= 6; day++)
            File.WriteAllText(Path.Combine(backups, $"TST1O_backup_2026-12-0{day}_120000_{maker}-section1.zip"), "PK\n");
    }

    /// <summary>(1) Back Up Now from the menu, its prune of the oldest copies included, writes nothing to the list.</summary>
    [Fact]
    public void BackUpNowFromTheMenuLeavesTheListAsItWas()
    {
        Course course = MakeTheCourse();
        TwoStepsOnTheList();
        SixOlderCopies("assistant");
        Dictionary<string, byte[]> before = BytesUnder(ListFolder);
        string zip = CourseArchiver.BackUpCourse(course, Courses, new BackupOccasion.TeacherPressedBackUp());
        Assert.True(File.Exists(zip));
        CourseArchiver.PruneBackups(Code, Courses, new DateTime(2026, 12, 20), Journal());
        AssertTheSame(before, BytesUnder(ListFolder));
        UndoJournal journal = Journal();
        UndoOffered offered = journal.Offer(journal.Read());
        Assert.Equal(UndoAnswerKind.Step, offered.Undo.Kind);
        Assert.Equal(UndoAnswerKind.Step, offered.Redo.Kind);
    }

    /// <summary>(2) The assistant's copy (back_up_course) writes nothing to the list either.</summary>
    [Fact]
    public void TheAssistantsBackUpLeavesTheListAsItWas()
    {
        Course course = MakeTheCourse();
        TwoStepsOnTheList();
        SixOlderCopies("assistant");
        Dictionary<string, byte[]> before = BytesUnder(ListFolder);
        CourseArchiver.BackUpCourse(course, Courses, new BackupOccasion.Assistant(1));
        AssertTheSame(before, BytesUnder(ListFolder));
    }

    /// <summary>(3) Both doors reach the list only through CourseArchiver.BackUpCourse, which records no step.</summary>
    [Fact]
    public void BothDoorsAreTheArchiversAndItRecordsNoStep()
    {
        string windows = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string sidebar = File.ReadAllText(Path.Combine(windows, "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp())", sidebar);
        string assistant = File.ReadAllText(Path.Combine(windows, "Plantoir.Core", "Assist", "AssistWorkspace.cs"));
        Assert.Contains("(course, coursesDirectory, occasion) => CourseArchiver.BackUpCourse(course, coursesDirectory, occasion);", assistant);
        string archiver = File.ReadAllText(Path.Combine(windows, "Plantoir.Core", "Models", "CourseArchiver.cs"));
        int start = archiver.IndexOf("public static string BackUpCourse(", StringComparison.Ordinal);
        int end = archiver.IndexOf("\n    }", start, StringComparison.Ordinal);
        string body = archiver[start..end];
        Assert.DoesNotContain("UndoDoor", body);
        Assert.DoesNotContain(".Perform(", body);
    }

    /// <summary>(4) The contract's row: no step, the list as it was; held by no name on Windows.</summary>
    [Fact]
    public void TheContractRowSaysNoStepAndIsNotHeld()
    {
        var rows = ContractLoader.LoadJson("shared-rules.json")["undo"]!["stepCases"]!.AsArray();
        JsonNode row = Assert.Single(rows, candidate => candidate!["step"]?.ToString() == "backUpNow")!;
        Assert.Equal(RowName, row["name"]!.ToString());
        Assert.Equal("noStep", row["undo"]!.ToString());
        Assert.Equal("asItWas", row["listAfter"]!.ToString());
        Assert.Null(NamedGapLedger.Holding(NamedGapLedger.UndoStepCases, RowName));
    }
}

using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S5b (the mac's u7-6b-1, <c>UndoSectionContentsTests.swift</c>): a
/// <c>replaceContents</c> at a section's own folder, <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c>,
/// naming the section's files outside its folder (<c>outside</c>), read,
/// judged by the course the path names, and moved by the one-section swap
/// with route <c>undo</c>, which writes no per-section keys and discards no
/// built site (<c>file-formats.json → undoJournal.opKinds.replaceContents</c>,
/// the u7-6b-1 clause; <c>shared-rules.json → undo.replaceContentsSectionShapeCases</c>).
/// </summary>
public sealed class UndoSectionContentsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "TST1O";
    private const int Section = 2;
    private const string SectionPath = "courses/TST1O/section2";
    private const string BeforeZip = "courses/_backups/TST1O/TST1O_backup_2026-12-01_120000_safety.zip";
    private const string AfterZip = "courses/_backups/TST1O/TST1O_backup_2026-11-20_090000.zip";
    private const string Timetable = ".internal/timetable/section2.json";
    private const string SharedPage = "All Classes/Notes.md";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-section-contents-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));

    /// <summary>The course as it was before the section restore (the safety archive holds it).</summary>
    private static readonly Dictionary<string, string> CourseBefore = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = "{}", ["section2/Day 1.md"] = "# Day 1\n\nAs it was.\n", ["section2/Day 3.md"] = "# Day 3\n",
        [Timetable] = "{\"as\":\"it was\"}", ["section1/Day 1.md"] = "# Section 1\n", [SharedPage] = "before\n",
    };

    /// <summary>The backup's course: section 2 and its timetable differ; its shared page is the backup's.</summary>
    private static readonly Dictionary<string, string> CourseInTheBackup = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = "{}", ["section2/Day 1.md"] = "# Day 1\n\nFrom the backup.\n", ["section2/Day 2.md"] = "# Day 2\n",
        [Timetable] = "{\"from\":\"the backup\"}", ["section1/Day 1.md"] = "# Section 1 in the backup\n", [SharedPage] = "in the backup\n",
    };

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), _clock, process => process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, _clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private static UndoOp Read(JsonObject op) => UndoFormat.ReadOp(JsonDocument.Parse(op.ToJsonString()).RootElement);

    private static void WriteAll(string folder, Dictionary<string, string> files)
    {
        foreach ((string path, string text) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
    }

    private Dictionary<string, string> ContentsOfTheCourse()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Course, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(Course, file).Replace('\\', '/')] = File.ReadAllText(file);
        return found;
    }

    private string ZipOf(Dictionary<string, string> files, string relative, string name)
    {
        string source = Path.Combine(_root, "src-" + name, Code);
        WriteAll(source, files);
        string zip = UndoDoor.FullPath(Folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return zip;
    }

    private static JsonObject SideOf(string full, string zip, string listing)
    {
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(full).Identity!;
        return new JsonObject
        {
            ["zip"] = zip,
            ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
            ["inZip"] = Code,
            ["listingSha"] = listing,
        };
    }

    private static JsonArray OutsideAsTheRestoreListsIt()
    {
        var outside = new JsonArray();
        foreach (string path in UndoReplaceContents.OutsidePaths(Code, Section)) outside.Add(path);
        return outside;
    }

    /// <summary>
    /// The course as the section restore left it (the backup's section 2 and
    /// timetable, the rest as it was) and a step holding one section op,
    /// made through the door by hand (S5c makes it from the menu).
    /// </summary>
    private (UndoOp Op, Dictionary<string, string> After) MakeTheStep(UndoJournal journal, JsonArray? outside = null)
    {
        string beforeZip = ZipOf(CourseBefore, BeforeZip, "before");
        string afterZip = ZipOf(CourseInTheBackup, AfterZip, "after");
        var after = new Dictionary<string, string>(CourseBefore);
        after.Remove("section2/Day 1.md");
        after.Remove("section2/Day 3.md");
        after["section2/Day 1.md"] = CourseInTheBackup["section2/Day 1.md"];
        after["section2/Day 2.md"] = CourseInTheBackup["section2/Day 2.md"];
        after[Timetable] = CourseInTheBackup[Timetable];
        string beforeFolder = Path.Combine(_root, "listing-before", Code);
        WriteAll(beforeFolder, CourseBefore);
        string listingBefore = UndoReplaceContents.SectionListing(beforeFolder, Section)!.Sha;
        WriteAll(Course, after);
        string listingAfter = UndoReplaceContents.SectionListing(Course, Section)!.Sha;
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        var op = new JsonObject
        {
            ["kind"] = "replaceContents", ["path"] = SectionPath,
            ["before"] = SideOf(beforeZip, BeforeZip, listingBefore), ["after"] = SideOf(afterZip, AfterZip, listingAfter),
            ["blobs"] = new JsonArray(listingBefore, listingAfter),
            ["outside"] = outside ?? OutsideAsTheRestoreListsIt(),
        };
        UndoOutcome made = new UndoDoor(journal).Perform(new UndoOpsDraft
        {
            ActionKey = "restoreSection", MadeBy = "menu", WorkingFolder = Folder, Course = Code, Ops = new JsonArray(op),
            Blobs = [UndoReplaceContents.SectionListing(beforeFolder, Section)!.Bytes, UndoReplaceContents.SectionListing(Course, Section)!.Bytes],
        });
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        return (Read(op), after);
    }

    /// <summary>(1) Every shape case of the contract reads as it says; a section op keeps its outside paths, in order.</summary>
    [Fact]
    public void EverySectionShapeCaseReadsAsTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsSectionShapeCases"]!.AsArray();
        Assert.Equal(8, cases.Count);
        foreach (JsonNode? row in cases)
        {
            UndoOp op = Read(row!["op"]!.AsObject());
            bool readable = op.Readable && op.Kind == UndoOp.ReplaceContents;
            Assert.True(row["readable"]!.GetValue<bool>() == readable, row["name"]!.ToString());
        }
        UndoOp first = Read(cases[0]!["op"]!.AsObject());
        Assert.Equal(["courses/TST1O/.internal/timetable/section2.json", "courses/TST1O/.publish_state/section2.published-pages"], first.ContentsOutside!);
    }

    /// <summary>(2) The outside paths are the restore's own list: courses/&lt;CODE&gt;/ and each file the restore moves.</summary>
    [Fact]
    public void TheOutsidePathsAreTheRestoresOwnList()
    {
        List<string> replaced = CourseRestorer.ReplacedByASectionRestore(Section, Code, OneSectionRestore.FilesOutsideTheSection);
        replaced.RemoveAt(0);
        Assert.Equal(replaced, UndoReplaceContents.OutsidePaths(Code, Section));
    }

    /// <summary>(3) Undo puts the section and its outside files back exactly; nothing else in the course is written (no per-section keys); Redo puts the backup's back.</summary>
    [Fact]
    public void UndoAndRedoSwapTheSectionExactly()
    {
        UndoJournal journal = Journal();
        (_, Dictionary<string, string> after) = MakeTheStep(journal);
        var expectedBefore = new Dictionary<string, string>(after);
        expectedBefore.Remove("section2/Day 1.md");
        expectedBefore.Remove("section2/Day 2.md");
        expectedBefore["section2/Day 1.md"] = CourseBefore["section2/Day 1.md"];
        expectedBefore["section2/Day 3.md"] = CourseBefore["section2/Day 3.md"];
        expectedBefore[Timetable] = CourseBefore[Timetable];
        Assert.True(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
        Assert.Equal(expectedBefore, ContentsOfTheCourse());
        Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(journal).Redo().Kind);
        Assert.Equal(after, ContentsOfTheCourse());
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        Assert.True(!Directory.Exists(restoring) || Directory.GetDirectories(restoring).Length == 0);
    }

    /// <summary>(4) A page edited in the section since, or an outside file changed since, greys Undo; nothing is written.</summary>
    [Theory]
    [InlineData("section2/Day 2.md")]
    [InlineData(Timetable)]
    public void AnEditSinceGreysUndo(string edited)
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal);
        File.WriteAllText(Path.Combine(Course, edited), "edited since\n");
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Undo().Kind);
        Assert.Equal("edited since\n", File.ReadAllText(Path.Combine(Course, edited)));
    }

    /// <summary>(5, the two cannotTell rows) An outside list other than the restore's own cannot be told: greyed both ways.</summary>
    [Fact]
    public void AnOutsideListOtherThanTheRestoresCannotBeTold()
    {
        UndoJournal journal = Journal();
        (UndoOp op, _) = MakeTheStep(journal, new JsonArray("courses/TST1O/" + Timetable));
        Assert.False(UndoReplaceContents.IsAvailable(op, Folder, backward: true));
        Assert.False(UndoReplaceContents.IsAvailable(op, Folder, backward: false));
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
    }

    /// <summary>(6) A settle of the door's done record (route undo) writes no keys and discards nothing: the course is left as the swap left it.</summary>
    [Fact]
    public void ASettleOfTheDoorsDoneRecordWritesNoKeys()
    {
        WriteAll(Course, CourseBefore);
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, "ABC");
        WriteAll(Path.Combine(staging, "backup", Code), CourseInTheBackup);
        Directory.CreateDirectory(Path.Combine(staging, "as-it-was"));
        var record = new RestoreRecord
        {
            Kind = RestoreRecord.SectionKind, Section = Section, Route = RestoreRecord.UndoRoute, Course = Code,
            Backup = "b.zip", From = "backups", Phase = RestoreRecord.Done, JournalStep = "x-1",
        };
        CourseRestorer.FinishASectionAfterItsCommit(staging, record, Courses);
        Assert.Equal(CourseBefore, ContentsOfTheCourse());
        Assert.False(Directory.Exists(staging));
    }
}

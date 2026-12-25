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
    private const string LeftOutZip = "courses/_backups/.plantoir-undo-held/TST1O_left-out_2026-12-01_120000.zip";
    /// <summary>Left out of every archive below the top, held by the leftOut zip (the mac's <c>leftOutPage</c>).</summary>
    private const string LeftOutPage = "section2/node_modules/pkg/index.js";
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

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

    /// <summary>A fresh working folder and list for each kill point of the kill test; null otherwise.</summary>
    private string? _iteration;
    private string Base => _iteration is null ? _root : Path.Combine(_root, _iteration);
    private string Folder => Path.Combine(Base, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoJournal Journal(bool everyProcessIsGone = false) =>
        new(Path.Combine(Base, "undo"), _clock, process => !everyProcessIsGone && process is not null && process.Pid == Environment.ProcessId,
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
        string source = Path.Combine(Base, "src-" + name, Code);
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
    private (UndoOp Op, Dictionary<string, string> After) MakeTheStep(UndoJournal journal, JsonArray? outside = null, bool withLeftOut = false)
    {
        string beforeZip = ZipOf(CourseBefore, BeforeZip, "before");
        var before = new Dictionary<string, string>(CourseBefore);
        string? leftOutZip = null;
        if (withLeftOut)
        {
            // The section held a folder archives leave out; the restore kept it beside the backups, the step's leftOut zip holds it.
            before[LeftOutPage] = "left out\n";
            leftOutZip = ZipOf(new Dictionary<string, string> { [LeftOutPage] = "left out\n" }, LeftOutZip, "leftout");
        }
        string afterZip = ZipOf(CourseInTheBackup, AfterZip, "after");
        var after = new Dictionary<string, string>(CourseBefore);
        after.Remove("section2/Day 1.md");
        after.Remove("section2/Day 3.md");
        after["section2/Day 1.md"] = CourseInTheBackup["section2/Day 1.md"];
        after["section2/Day 2.md"] = CourseInTheBackup["section2/Day 2.md"];
        after[Timetable] = CourseInTheBackup[Timetable];
        string beforeFolder = Path.Combine(Base, "listing-before", Code);
        WriteAll(beforeFolder, before);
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
        if (leftOutZip is not null)
            op["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = ((JsonObject)SideOf(leftOutZip, LeftOutZip, listingBefore)["identity"]!).DeepClone() };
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

    /// <summary>(2) The outside paths are the files a section restore brings back from the backup, as the contract lists them (<c>course-management.json → backups.restoreOneSection.filesOutsideTheSection</c>, treatment fromTheBackup), in its order: never the links checklist it discards.</summary>
    [Fact]
    public void TheOutsidePathsAreTheRestoresOwnList()
    {
        var expected = new List<string>();
        foreach (JsonNode? file in ContractLoader.LoadJson("course-management.json")["backups"]!["restoreOneSection"]!["filesOutsideTheSection"]!.AsArray())
        {
            if (file!["treatment"]!.GetValue<string>() != "fromTheBackup") continue;
            expected.Add("courses/" + Code + "/" + file["path"]!.GetValue<string>().Replace("{N}", Section.ToString()));
        }
        Assert.Equal(6, expected.Count);
        Assert.Equal(expected, UndoReplaceContents.OutsidePaths(Code, Section));
    }

    /// <summary>
    /// (2b, review HIGH 1) A preview or build of the section rewrites its links
    /// checklist after the restore: Undo is still offered, and after the Undo
    /// Redo is offered.
    /// </summary>
    [Fact]
    public void ARewrittenLinksChecklistLeavesUndoAndRedoOffered()
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal);
        string checklist = Path.Combine(Course, ".publish_state", "section2.links-checklist.json");
        Directory.CreateDirectory(Path.GetDirectoryName(checklist)!);
        File.WriteAllText(checklist, "{\"built\":\"since\"}");
        Assert.True(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
        Assert.True(new UndoDoor(journal).JudgeForTheMenu(false).IsEnabled);
        Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(journal).Redo().Kind);
    }

    /// <summary>The course as it was before the step: <paramref name="after"/> with section 2 and its timetable as they were, the left-out folder too when the step held one.</summary>
    private static Dictionary<string, string> TheCourseBefore(Dictionary<string, string> after, bool withLeftOut)
    {
        var expectedBefore = new Dictionary<string, string>(after);
        expectedBefore.Remove("section2/Day 1.md");
        expectedBefore.Remove("section2/Day 2.md");
        expectedBefore["section2/Day 1.md"] = CourseBefore["section2/Day 1.md"];
        expectedBefore["section2/Day 3.md"] = CourseBefore["section2/Day 3.md"];
        expectedBefore[Timetable] = CourseBefore[Timetable];
        if (withLeftOut) expectedBefore[LeftOutPage] = "left out\n";
        return expectedBefore;
    }

    /// <summary>
    /// (3, done-item 2) Undo puts the section and its outside files back exactly, a folder archives leave out
    /// put back from the step's leftOut zip; nothing else in the course is written (no per-section keys);
    /// Redo puts the backup's back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoAndRedoSwapTheSectionExactly(bool withLeftOut)
    {
        UndoJournal journal = Journal();
        (_, Dictionary<string, string> after) = MakeTheStep(journal, withLeftOut: withLeftOut);
        Dictionary<string, string> expectedBefore = TheCourseBefore(after, withLeftOut);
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

    /// <summary>
    /// (4b, review MEDIUM 1) A change inside an outside folder (a publish
    /// rewriting the published-pages record), or inside a section-top folder a
    /// course's listing would leave out (<c>build</c>), greys Undo: the
    /// section is read item by item and each outside folder with all it holds.
    /// </summary>
    [Theory]
    [InlineData(".publish_state/section2.published-pages/index.json")]
    [InlineData("section2/build/page.html")]
    public void AnEditSinceInsideAFolderGreysUndo(string edited)
    {
        string full = Path.Combine(Course, edited);
        UndoJournal journal = Journal();
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "as the step left it\n");
        MakeTheStep(journal);
        File.WriteAllText(full, "changed since\n");
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Undo().Kind);
        Assert.Equal("changed since\n", File.ReadAllText(full));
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
        // The shared page carries Section 2's key, the backup's says otherwise: a settle that wrote the keys would change it.
        var course = new Dictionary<string, string>(CourseBefore) { [SharedPage] = "---\ntitle: Notes\npublishForSection2: false\n---\nShared by every section.\n" };
        var backup = new Dictionary<string, string>(CourseInTheBackup) { [SharedPage] = "---\ntitle: Notes\npublishForSection2: true\n---\nShared by every section.\n" };
        WriteAll(Course, course);
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, "ABC");
        WriteAll(Path.Combine(staging, "backup", Code), backup);
        Directory.CreateDirectory(Path.Combine(staging, "as-it-was"));
        var record = new RestoreRecord
        {
            Kind = RestoreRecord.SectionKind, Section = Section, Route = RestoreRecord.UndoRoute, Course = Code,
            Backup = "b.zip", From = "backups", Phase = RestoreRecord.Done, JournalStep = "x-1",
        };
        CourseRestorer.FinishASectionAfterItsCommit(staging, record, Courses);
        Assert.Equal(course, ContentsOfTheCourse());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// (7, the mac's <c>testTheSectionAndItsOutsideFilesStandAloneInTheStep</c>) A section's op names its
    /// folder and its outside files, so no other op of the step may name them (<c>opKinds.wholeOps</c>):
    /// a shared page's line and another section's page stand beside it; a page inside the section or an
    /// outside file does not.
    /// </summary>
    [Fact]
    public void TheSectionAndItsOutsideFilesStandAloneInTheStep()
    {
        JsonObject Side(char sha) => new()
        {
            ["zip"] = "courses/_backups/TST1O/a.zip",
            ["identity"] = new JsonObject { ["size"] = 10, ["fileNumber"] = 7, ["modified"] = 1 },
            ["inZip"] = Code, ["listingSha"] = new string(sha, 64),
        };
        UndoOp op = Read(new JsonObject
        {
            ["kind"] = "replaceContents", ["path"] = SectionPath, ["before"] = Side('a'), ["after"] = Side('b'),
            ["blobs"] = new JsonArray(new string('a', 64), new string('b', 64)), ["outside"] = OutsideAsTheRestoreListsIt(),
        });
        Assert.True(op.Readable, "the section op reads");
        UndoOp Line(string path) => new() { Kind = UndoOp.EditLine, Readable = true, Path = path, Key = "publishForSection2" };
        Assert.True(UndoStep.WholeOpsStandAlone([op, Line("courses/TST1O/" + SharedPage)]), "a shared page's line stands beside it");
        Assert.True(UndoStep.WholeOpsStandAlone([op, Line("courses/TST1O/section1/Day 1.md")]), "another section's page stands beside it");
        Assert.False(UndoStep.WholeOpsStandAlone([op, Line("courses/TST1O/section2/Day 1.md")]), "a page inside the section does not");
        Assert.False(UndoStep.WholeOpsStandAlone([op, Line("courses/TST1O/" + Timetable)]), "an outside file does not");
    }

    /// <summary>Whether two listings of a course hold the same files with the same text.</summary>
    private static bool SameFiles(Dictionary<string, string> found, Dictionary<string, string> expected)
    {
        if (found.Count != expected.Count) return false;
        foreach ((string path, string text) in expected)
        {
            if (!found.TryGetValue(path, out string? foundText) || foundText != text) return false;
        }
        return true;
    }

    /// <summary>Copies a folder, file by file.</summary>
    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }

    /// <summary>
    /// An Undo of the newest step killed before move <paramref name="killAt"/> of the section swap (1-based),
    /// or at its commit when null, left on disk as a kill leaves it (the mac's <c>leaveAKilledUndo</c>): the
    /// step <c>undoing</c>, the courses folder as it was at that point, the swap's record owned by a gone
    /// process. False when the swap made fewer moves than <paramref name="killAt"/>.
    /// </summary>
    private bool LeaveAKilledUndo(UndoJournal journal, UndoOp op, int? killAt)
    {
        var stopping = new UndoSeams { StopsHere = (stop, _) => stop == "afterUndoing" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Undo().Kind);
        long seq = journal.Read().Folded.Steps.Keys.Max();
        string stepId = $"{journal.ComputerId()}-{seq}";
        string snapshot = Path.Combine(Base, "killed-courses");
        int moves = 0;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (source, destination) =>
            {
                moves++;
                if (killAt is int at && moves == at)
                {
                    CopyFolder(Courses, snapshot);
                    throw new IOException("killed here (a test)");
                }
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = point =>
            {
                if (killAt is null && point == CourseRestorer.SwapPoint.Committed) CopyFolder(Courses, snapshot);
            },
        };
        try { UndoReplaceContents.Perform(op, backward: true, Folder, stepId, sectionHooks: hooks); }
        catch (Exception) { }
        if (!Directory.Exists(snapshot)) return false;
        // The zips under _backups are never written by the swap; the live ones are kept, since a copy
        // has new file numbers and would no longer be the zips the step names.
        string snapshotBackups = Path.Combine(snapshot, "_backups");
        Directory.Delete(snapshotBackups, recursive: true);
        Directory.Move(Path.Combine(Courses, "_backups"), snapshotBackups);
        Directory.Delete(Courses, recursive: true);
        Directory.Move(snapshot, Courses);
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        string? recordPath = Directory.Exists(restoring)
            ? Directory.EnumerateFiles(restoring, RestoreRecord.FileName, SearchOption.AllDirectories).SingleOrDefault() : null;
        Assert.True(recordPath is not null, $"the swap's record (kill at {killAt?.ToString() ?? "the commit"})");
        RestoreRecord record = RestoreRecord.Read(recordPath!)!;
        Assert.Equal(RestoreRecord.UndoRoute, record.Route);
        Assert.True(record.JournalStep == stepId, "the record names the step");
        record.Owner = GoneOwner;
        RestoreRecord.WriteTo(record, recordPath!);
        return true;
    }

    /// <summary>
    /// (8, done-item 3; the mac's <c>testAnUndoKilledAtEachMoveIsAllOrNone</c>) An Undo killed before each
    /// move of the section swap, and at its commit: after recovery no record is left and the course is wholly
    /// as it was or wholly as the step left it, and the list says which (the other way works and gives the other).
    /// </summary>
    [Fact]
    public void AnUndoKilledAtEachMoveIsAllOrNone()
    {
        int? killAt = 1;
        int kills = 0;
        while (true)
        {
            _iteration = "kill-" + (killAt?.ToString() ?? "commit");
            UndoJournal journal = Journal();
            (UndoOp op, Dictionary<string, string> after) = MakeTheStep(journal);
            Dictionary<string, string> before = TheCourseBefore(after, withLeftOut: false);
            if (!LeaveAKilledUndo(journal, op, killAt))
            {
                Assert.True(killAt is not null, "the commit is always reached");
                killAt = null;
                continue;
            }
            kills++;
            string label = killAt is int at ? $"kill at move {at}" : "kill at the commit";
            UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
            afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });
            string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
            Assert.True(!Directory.Exists(restoring) || Directory.GetFiles(restoring, RestoreRecord.FileName, SearchOption.AllDirectories).Length == 0,
                $"no record left: {label}");
            Dictionary<string, string> now = ContentsOfTheCourse();
            bool isBefore = SameFiles(now, before);
            if (isBefore)
            {
                Assert.True(new UndoDoor(Journal()).Redo().Kind == UndoOutcomeKind.Redone, $"judged undone: {label}");
                Assert.True(SameFiles(ContentsOfTheCourse(), after), $"redone whole: {label}");
            }
            else
            {
                Assert.True(SameFiles(now, after), $"whole as the step left it: {label}");
                Assert.True(new UndoDoor(Journal()).Undo().Kind == UndoOutcomeKind.Undone, $"judged not undone: {label}");
                Assert.True(SameFiles(ContentsOfTheCourse(), before), $"undone whole: {label}");
            }
            if (killAt is null) break;
            killAt++;
        }
        Assert.True(kills >= 3, "a kill before at least two moves and one at the commit");
    }
}

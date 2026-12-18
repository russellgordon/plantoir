using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S4b (the mac's u7-5b and u7-5c, <c>UndoRestoreFromBackupStepTests.swift</c>
/// and <c>UndoArrivalFromBackupsStepTests.swift</c>, the shelf's assertions
/// dropped, #823): Restore from Backup of a whole course is ONE step,
/// <c>restoreFromBackup</c>, <c>madeBy: menu</c>, <c>holds: course</c>, no
/// section. Over a course that is there: one <c>replaceContents</c> at
/// <c>courses/&lt;CODE&gt;</c>, before the safety archive, after the backup;
/// Undo puts the course back exactly in the same folder, Redo restores it
/// again. As an arrival: one <c>createTree</c> held by the backup where it is,
/// Undo takes the course out and leaves the backup in Backups.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRestoreFromBackupStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s4b-");
    private readonly List<UndoTrailLine> _undoTrail = [];

    private const string Code = "ICS3U";
    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1]\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);
    private string ListFolder => Path.Combine(_root, "state", "undo");

    private static readonly Dictionary<string, string> InTheBackup = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/index.md"] = "# Section 1, as backed up\n",
        ["section1/Day 1.md"] = "Day 1 as backed up\n",
    };

    private static readonly Dictionary<string, string> AsItIsNow = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/index.md"] = "# Section 1, edited since\n",
        ["section1/Day 2.md"] = "Day 2, written after the backup\n",
    };

    // ---- Initializer ---------------------------------------------------------------

    public UndoRestoreFromBackupStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private static void WriteAll(string folder, Dictionary<string, string> files)
    {
        foreach ((string path, string text) in files)
        {
            string full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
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

    /// <summary>A whole backup of the course as <see cref="InTheBackup"/> holds it, in its Backups folder.</summary>
    private string MakeTheBackup()
    {
        string source = Path.Combine(_root, "src", Code);
        WriteAll(source, InTheBackup);
        string backups = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, Code + "_2026-12-01_12-00-00.zip");
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return zip;
    }

    private Course? TheCourseNow() => Directory.Exists(Course)
        ? new Course(Code, Course, CourseConfiguration.Load(Path.Combine(Course, "course_config.json")))
        : null;

    private void Restore(string zip, UndoForThisProcess list) =>
        CourseRestorer.RestoreWholeCourse(new BackupItem(Code, DateTime.Now, zip), TheCourseNow(), Courses, list).GetAwaiter().GetResult();

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    private static JsonObject TheOnlyOp(JsonObject step, string kind)
    {
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal(kind, (string?)op["kind"]);
        return op;
    }

    /// <summary>(1) Over a course that is there: one step, one replaceContents at courses/ICS3U, before the safety archive and after the backup.</summary>
    [Fact]
    public void OverACourseItIsOneReplaceContentsStep()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup();
        Restore(zip, List());
        JsonObject step = TheStep();
        Assert.Equal("restoreFromBackup", (string?)step["action"]?["key"] ?? (string?)step["action"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        JsonObject op = TheOnlyOp(step, "replaceContents");
        Assert.Equal("courses/" + Code, (string?)op["path"]);
        string after = (string)op["after"]!["zip"]!;
        Assert.Equal(CourseArchiver.RelativeTo(Folder, zip), after);
        string before = (string)op["before"]!["zip"]!;
        Assert.True(File.Exists(Path.Combine(Folder, before.Replace('/', Path.DirectorySeparatorChar))), "the safety archive is the step's before");
        Assert.Equal(Code, (string?)op["before"]!["inZip"]);
        Assert.Equal(InTheBackup, ContentsOfTheCourse());
    }

    /// <summary>
    /// #949 S5c (review MEDIUM 3): a restore from a backup the course has not
    /// changed since makes its step and is not refused. Both sides list the
    /// same, so the op names that listing twice, as the Mac writes it, and the
    /// list reads it back.
    /// </summary>
    [Fact]
    public void ARestoreOfAnUnchangedCourseMakesItsStep()
    {
        WriteAll(Course, InTheBackup);
        string zip = MakeTheBackup();
        Restore(zip, List());
        JsonObject op = TheOnlyOp(TheStep(), "replaceContents");
        string listing = (string)op["before"]!["listingSha"]!;
        Assert.Equal(listing, (string?)op["after"]!["listingSha"]);
        JsonArray blobs = op["blobs"]!.AsArray();
        Assert.Equal(2, blobs.Count);
        Assert.Equal(listing, (string?)blobs[0]);
        Assert.Equal(listing, (string?)blobs[1]);
        Assert.Equal(InTheBackup, ContentsOfTheCourse());
    }

    /// <summary>(2) Undo puts the course back exactly, in the same folder; Redo restores the backup again; the backup stays in Backups.</summary>
    [Fact]
    public void UndoPutsTheCourseBackAndRedoRestoresAgain()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup();
        UndoForThisProcess list = List();
        Restore(zip, list);
        DateTime folderMade = Directory.GetCreationTimeUtc(Course);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
        Assert.Equal(folderMade, Directory.GetCreationTimeUtc(Course));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(InTheBackup, ContentsOfTheCourse());
        Assert.True(File.Exists(zip));
    }

    /// <summary>(3) A page edited since the restore greys Undo; nothing moves.</summary>
    [Fact]
    public void APageEditedSinceGreysUndo()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup();
        UndoForThisProcess list = List();
        Restore(zip, list);
        File.WriteAllText(Path.Combine(Course, "section1", "Day 1.md"), "edited after the restore\n");
        Assert.False(list.Door().JudgeForTheMenu(true).IsEnabled);
    }

    /// <summary>(4) The backup trashed greys Redo once undone.</summary>
    [Fact]
    public void TheBackupGoneGreysRedo()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup();
        UndoForThisProcess list = List();
        Restore(zip, list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        File.Delete(zip);
        Assert.False(list.Door().JudgeForTheMenu(false).IsEnabled);
    }

    /// <summary>(5) A restore that does not go ahead (a backup that holds no copy of the course) makes no step.</summary>
    [Fact]
    public void ARefusedRestoreMakesNoStep()
    {
        WriteAll(Course, AsItIsNow);
        string source = Path.Combine(_root, "other", "MDM4U");
        WriteAll(source, new Dictionary<string, string> { ["course_config.json"] = "{\n  \"course_code\" : \"MDM4U\"\n}\n" });
        string backups = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, Code + "_2026-12-02_12-00-00.zip");
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        Assert.ThrowsAny<Exception>(() => Restore(zip, List()));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
    }

    /// <summary>
    /// (6, the review of u7-5a, L1) What a Redo of the restore keeps in
    /// Backups writes the restore's own <c>course restore kept files</c> line:
    /// Redo's restore keeps <c>section1/node_modules</c>, which neither zip
    /// holds (Undo put it back from the leftOut zip).
    /// </summary>
    [Fact]
    public void WhatARedoKeepsInBackupsIsOnTheTrail()
    {
        WriteAll(Course, AsItIsNow);
        WriteAll(Course, new Dictionary<string, string> { ["section1/node_modules/kept.js"] = "kept by the teacher\n" });
        string zip = MakeTheBackup();
        UndoForThisProcess list = List();
        Restore(zip, list);
        int afterTheRestore = TimesTheTrailSays(KeptFilesWords);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(TimesTheTrailSays(KeptFilesWords) > afterTheRestore, TrailText());
    }

    /// <summary>
    /// (7, the S4a review's owed test, the mac's test 11) A restore over the
    /// course from a small backup (its pictures in the shared store): Undo,
    /// then Redo, and the pictures are in the course again.
    /// </summary>
    [Fact]
    public void RedoOfASmallBackupOverTheCoursePutsItsPicturesBack()
    {
        WriteAll(Course, InTheBackup);
        WriteAll(Course, new Dictionary<string, string> { ["Media/diagram.png"] = "the diagram\n" });
        string zip = new SharedMediaStore(Courses).WriteSmallBackup(Course, Code, "ICS3U_backup_2026-11-13_201500_menu-section1_shared-media.zip").ZipPath;
        WriteAll(Course, AsItIsNow);
        // The picture only in the store: the live course keeps no copy the restore or the Redo could find instead.
        CourseRestorer.DeleteTree(Path.Combine(Course, "Media"));
        UndoForThisProcess list = List();
        Restore(zip, list);
        Dictionary<string, string> restored = ContentsOfTheCourse();
        Assert.Equal("the diagram\n", restored["Media/diagram.png"]);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(restored, ContentsOfTheCourse());
    }

    private const string KeptFilesWords = "a whole-course restore kept files instead of removing them";

    private string TrailText()
    {
        string path = Path.Combine(_root, "activity.txt");
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    private int TimesTheTrailSays(string words)
    {
        string text = TrailText();
        int times = 0;
        int at = text.IndexOf(words, StringComparison.Ordinal);
        while (at >= 0)
        {
            times += 1;
            at = text.IndexOf(words, at + words.Length, StringComparison.Ordinal);
        }
        return times;
    }
}

/// <summary>#949 S4b (the mac's u7-5c, the shelf's dropped): a course arriving from Backups is one createTree held by the backup where it is.</summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoArrivalFromBackupsStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s4b-arr-");

    private const string Code = "ICS3U";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public UndoArrivalFromBackupsStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string MakeTheBackup()
    {
        string source = Path.Combine(_root, "src", Code);
        Directory.CreateDirectory(Path.Combine(source, "section1"));
        File.WriteAllText(Path.Combine(source, "course_config.json"), "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1]\n}\n");
        File.WriteAllText(Path.Combine(source, "section1", "index.md"), "# Section 1\n");
        string backups = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, Code + "_2026-12-01_12-00-00.zip");
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return zip;
    }

    /// <summary>(1) One step, one createTree at courses/ICS3U whose heldBy is the backup in Backups; no move of it.</summary>
    [Fact]
    public void AnArrivalIsOneCreateTreeHeldByTheBackupWhereItIs()
    {
        string zip = MakeTheBackup();
        CourseRestorer.RestoreWholeCourse(new BackupItem(Code, DateTime.Now, zip), null, Courses, new UndoForThisProcess(ListFolder, _ => { }))
            .GetAwaiter().GetResult();
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        JsonObject step = begin["step"]!.AsObject();
        Assert.Equal("course", (string?)step["holds"]);
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal("createTree", (string?)op["kind"]);
        Assert.Equal("courses/" + Code, (string?)op["path"]);
        Assert.Equal(CourseArchiver.RelativeTo(Folder, zip), (string?)op["heldBy"]!["zip"]);
        Assert.True(File.Exists(zip));
        Assert.True(File.Exists(Path.Combine(Course, "section1", "index.md")));
    }

    /// <summary>(2) Undo takes the course out and leaves the backup in Backups; Redo makes it again from that backup.</summary>
    [Fact]
    public void UndoTakesTheCourseOutAndLeavesTheBackup()
    {
        string zip = MakeTheBackup();
        var list = new UndoForThisProcess(ListFolder, _ => { });
        CourseRestorer.RestoreWholeCourse(new BackupItem(Code, DateTime.Now, zip), null, Courses, list).GetAwaiter().GetResult();
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Course));
        Assert.True(File.Exists(zip));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(File.Exists(Path.Combine(Course, "section1", "index.md")));
        Assert.True(File.Exists(zip));
    }

    // ---- A small backup's pictures, and a kill at every point (S4b, second writer) ----

    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";
    private const string SmallZipName = "ICS3U_backup_2026-11-13_201500_menu-section1_shared-media.zip";

    private static Dictionary<string, string> ContentsOf(string folder)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        return found;
    }

    /// <summary>
    /// (3, done-item 3) A small backup: the step holds its pictures
    /// (<c>storeHeld</c>), and Redo puts them back from the store before the
    /// listing check, so the course comes back exactly as it arrived.
    /// </summary>
    [Fact]
    public void RedoOfASmallBackupPutsItsPicturesBack()
    {
        Directory.CreateDirectory(Path.Combine(Course, "section1"));
        Directory.CreateDirectory(Path.Combine(Course, "Media"));
        File.WriteAllText(Path.Combine(Course, "course_config.json"), "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1]\n}\n");
        File.WriteAllText(Path.Combine(Course, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(Course, "Media", "diagram.png"), "the diagram\n");
        string zip = new SharedMediaStore(Courses).WriteSmallBackup(Course, Code, SmallZipName).ZipPath;
        Directory.Delete(Course, recursive: true);
        var list = new UndoForThisProcess(ListFolder, _ => { });
        CourseRestorer.RestoreWholeCourse(new BackupItem(Code, DateTime.Now, zip), null, Courses, list).GetAwaiter().GetResult();
        Dictionary<string, string> arrived = ContentsOf(Course);
        Assert.Equal("the diagram\n", arrived["Media/diagram.png"]);
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        bool holdsThePictures = false;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
        {
            if ((string?)op?["kind"] == UndoOp.StoreHeld) holdsThePictures = true;
        }
        Assert.True(holdsThePictures, "the step holds the small backup's pictures");

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Course));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(arrived, ContentsOf(Course));
        Assert.True(File.Exists(zip), "the small backup still in Backups");
    }

    /// <summary>
    /// (4, done-items 1 and 4) The step is in flight before the
    /// <c>swapping</c> record, and the record names it (<c>journalStep</c>).
    /// A kill at every point of an arrival (each record, the move, and
    /// after <c>done</c> with the step not yet closed), with the restore's owner and the step's process gone:
    /// recovery settles the course's unfinished restore first, then judges
    /// the createTree, and the next reading settles what is left. Either no
    /// step and no course, or the step on the list and the course as it
    /// arrived, which Undo takes out; never a staging folder with a record,
    /// never a step left in flight.
    /// </summary>
    [Fact]
    public void AKilledArrivalIsAllOrNone()
    {
        int killPoint = 0;
        int pointsInTheRestore = 1;
        bool sawNone = false;
        bool sawAll = false;
        while (killPoint < pointsInTheRestore)
        {
            StartAgain();
            string zip = MakeTheBackup();
            string killed = Path.Combine(_root, "killed");
            var list = new UndoForThisProcess(ListFolder, _ => { });
            var step = new UndoRestoreBackupStep(Folder, Code, zip, safetyArchive: null, isSmall: false, list);
            int pointsSeen = 0;
            string? begunAs = null;
            bool inFlightAtTheSwappingRecord = false;
            bool theRecordNamedTheStepAtTheMove = false;
            bool reachedBeforeTheClose = false;
            void KillHere()
            {
                if (pointsSeen == killPoint)
                {
                    CopyWhatCanBeRead(Folder, Path.Combine(killed, "wf"));
                    if (Directory.Exists(ListFolder)) CopyWhatCanBeRead(ListFolder, Path.Combine(killed, "undo"));
                }
                pointsSeen += 1;
            }
            RestoreSwap.Hooks hooks = RestoreSwap.Hooks.Real with
            {
                Move = (from, to) =>
                {
                    theRecordNamedTheStepAtTheMove = begunAs is not null && ARestoreRecordNames(begunAs);
                    KillHere();
                    CourseRestorer.MoveEntry(from, to);
                },
                Reached = name =>
                {
                    if (name == "record " + RestoreRecord.Swapping) inFlightAtTheSwappingRecord = ARestoreStepIsInFlight(list.Journal);
                    KillHere();
                },
                AfterDoneBeforeTheKeep = KillHere,
                // The last point: done written, the step still in flight (an arrival keeps no set-aside copy, so
                // AfterDoneBeforeTheKeep is not reached); recovery settles the record, then judges the step applied.
                BeforeTheStepIsClosed = () => { reachedBeforeTheClose = true; KillHere(); },
                BeginTheStep = (payload, isAnArrival) =>
                {
                    begunAs = step.Begin(payload, isAnArrival);
                    return begunAs;
                },
            };
            RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, hooks,
                theList: () => new UndoListForARestore(list.Journal, list.Trail, UndoDoor.FinishWait), step: step);
            pointsInTheRestore = pointsSeen;
            Assert.True(inFlightAtTheSwappingRecord, "the step's begin is on the list before the swapping record");
            Assert.True(theRecordNamedTheStepAtTheMove, "the restore's record carries the step");
            Assert.True(reachedBeforeTheClose, "a point after done with the step not yet closed");
            Dictionary<string, string> arrived = ContentsOf(Course);

            // The process gone: the folder and the list as the kill left them. The backup itself is never changed by
            // the restore, so it stays the very file it was (a copy would be another file, its identity not the one
            // the step's createTree is held by, and Undo greyed).
            string theBackupKept = Path.Combine(_root, "the backup, kept");
            File.Move(zip, theBackupKept);
            DeleteIfThere(Folder);
            DeleteIfThere(ListFolder);
            CopyWhatCanBeRead(Path.Combine(killed, "wf"), Folder);
            File.Move(theBackupKept, zip, overwrite: true);
            if (Directory.Exists(Path.Combine(killed, "undo"))) CopyWhatCanBeRead(Path.Combine(killed, "undo"), ListFolder);
            DeleteIfThere(killed);
            MakeEveryRestoreRecordsOwnerGone();
            var afterTheKill = new UndoJournal(ListFolder, TimeProvider.System, process => false,
                someStep => UndoJournalChecks.FolderIsReachable(someStep, TimeProvider.System), new UndoProcessMemory(), readRetry: TimeSpan.Zero);
            if (Directory.Exists(ListFolder))
                afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });
            // The next reading.
            RestoreSettle.Settle(Courses);

            Assert.False(AStagingFolderHoldsARecord(), "killed at point " + killPoint + ": a staging folder with a record is left");
            int made = 0;
            if (Directory.Exists(ListFolder))
            {
                foreach (UndoFoldedStep folded in afterTheKill.Read().Folded.Steps.Values)
                {
                    if (folded.Step.ActionKey != "restoreFromBackup") continue;
                    Assert.False(folded.IsInFlight, "killed at point " + killPoint + ": the step is left in flight");
                    if (folded.State == UndoStepState.Done) made += 1;
                }
            }
            if (Directory.Exists(Course))
            {
                sawAll = true;
                Assert.Equal(1, made);
                Assert.Equal(arrived, ContentsOf(Course));
                Assert.Equal(UndoOutcomeKind.Undone, new UndoForThisProcess(ListFolder, _ => { }).Door().Undo().Kind);
                Assert.False(Directory.Exists(Course));
            }
            else
            {
                sawNone = true;
                Assert.Equal(0, made);
            }
            Assert.True(File.Exists(zip), "the backup stays in Backups");
            Assert.True(restored.MovesMade > 0);
            killPoint += 1;
        }
        Assert.True(sawNone, "a kill before the move leaves no course");
        Assert.True(sawAll, "a kill after done leaves the course and its step");
    }

    private static void DeleteIfThere(string folder)
    {
        if (Directory.Exists(folder)) CourseRestorer.DeleteTree(folder);
    }

    private void StartAgain()
    {
        DeleteIfThere(Folder);
        DeleteIfThere(ListFolder);
        DeleteIfThere(Path.Combine(_root, "src"));
        DeleteIfThere(Path.Combine(_root, "killed"));
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
    }

    /// <summary>Copies a folder, leaving out any file held open (the list's lock, held across the swap).</summary>
    private static void CopyWhatCanBeRead(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            try
            {
                using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new FileStream(Path.Combine(to, Path.GetRelativePath(from, file)), FileMode.Create, FileAccess.Write);
                source.CopyTo(copy);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private IEnumerable<string> StagingFolders()
    {
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        if (!Directory.Exists(restoring)) return [];
        return Directory.GetDirectories(restoring);
    }

    private bool ARestoreRecordNames(string journalStep)
    {
        foreach (string staging in StagingFolders())
        {
            if (RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName)) is { } record && record.JournalStep == journalStep) return true;
        }
        return false;
    }

    private bool AStagingFolderHoldsARecord()
    {
        foreach (string staging in StagingFolders())
        {
            if (File.Exists(Path.Combine(staging, RestoreRecord.FileName))) return true;
        }
        return false;
    }

    private void MakeEveryRestoreRecordsOwnerGone()
    {
        foreach (string staging in StagingFolders())
        {
            if (RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName)) is not { } record) continue;
            record.Owner = GoneOwner;
            RestoreRecord.Write(record, staging);
        }
    }

    private static bool ARestoreStepIsInFlight(UndoJournal journal)
    {
        foreach (UndoFoldedStep folded in journal.Read().Folded.Steps.Values)
        {
            if (folded.IsInFlight && folded.Step.ActionKey == "restoreFromBackup") return true;
        }
        return false;
    }
}

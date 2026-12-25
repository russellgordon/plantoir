using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S5c (the mac's u7-6b-2, <c>UndoRestoreSectionStepTests.swift</c>):
/// Restore Section N from the menu is ONE step, <c>restoreFromBackup</c>,
/// <c>madeBy: menu</c>, <c>holds: section</c>, section N: one
/// <c>replaceContents</c> at <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c>
/// with the restore's outside list (before: the safety archive; after: the
/// backup), and each shared page whose keys it puts back planned before the
/// swap and written in the lock as planned. Undo puts the course back byte
/// for byte, Redo restores again.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRestoreSectionStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s5c-");
    private readonly List<UndoTrailLine> _undoTrail = [];

    private const string Code = "ICS3U";
    private const int Section = 2;
    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2]\n}\n";
    private const string SharedPage = "All Classes/Notes.md";

    private static readonly Dictionary<string, string> InTheBackup = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/Day 1.md"] = "# Section 1 in the backup\n",
        ["section2/Day 1.md"] = "# Day 1\n\nFrom the backup.\n",
        ["section2/Day 2.md"] = "# Day 2\n",
        [SharedPage] = "---\ntitle: Notes\npublishForSection2: true\n---\nShared by every section.\n",
    };

    private static readonly Dictionary<string, string> AsItIsNow = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/Day 1.md"] = "# Section 1, edited since\n",
        ["section2/Day 1.md"] = "# Day 1\n\nAs it is now.\n",
        ["section2/Day 3.md"] = "# Day 3\n",
        [SharedPage] = "---\ntitle: Notes\npublishForSection2: false\n---\nShared by every section.\n",
    };

    /// <summary>The contract's six outside paths for ICS3U Section 2 (course-management.json, filesOutsideTheSection, fromTheBackup), never the function's own output.</summary>
    internal static readonly List<string> ContractsOutsidePaths =
    [
        "courses/ICS3U/.internal/timetable/section2.json",
        "courses/ICS3U/.publish_state/section2.published-pages",
        "courses/ICS3U/.publish_state/section2.links-checklist-answered.json",
        "courses/ICS3U/.publish_state/section2.later-classes-kept.json",
        "courses/ICS3U/.publish_state/section2.front-page-not-today.json",
        "courses/ICS3U/.publish_state/section2.front-page-left-behind.json",
    ];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRestoreSectionStepTests()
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

    private string MakeTheBackup(Dictionary<string, string> files)
    {
        string source = Path.Combine(_root, "src", Code);
        WriteAll(source, files);
        string backups = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, Code + "_2026-12-01_12-00-00.zip");
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return zip;
    }

    /// <summary>The zips in the held place (courses/_backups/.plantoir-undo-held), none when it is not there.</summary>
    internal static List<string> FilesInTheHeldPlace(string workingFolder)
    {
        string held = Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        var found = new List<string>();
        if (Directory.Exists(held)) found.AddRange(Directory.EnumerateFiles(held, "*", SearchOption.AllDirectories));
        return found;
    }

    private Course TheCourseNow() => new(Code, Course, CourseConfiguration.Load(Path.Combine(Course, "course_config.json")));

    /// <summary>The menu's restore as Restore Section 2 runs it: the safety archive first, then the restore with this test's list.</summary>
    private OneSectionRestore.Outcome Restore(string zip, UndoForThisProcess list, CourseRestorer.SectionSwapHooks? hooks = null)
    {
        string archive = CourseArchiver.SafetyCopyBeforeRestoring(TheCourseNow(), Courses);
        return CourseRestorer.RestoreSectionFromTheMenu(Section, new BackupItem(Code, DateTime.Now, zip), Courses,
            () => new UndoListForARestore(list.Journal, list.Trail, UndoDoor.FinishWait), hooks,
            keepingWhatWasReplaced: null, safetyArchive: archive, undo: list);
    }

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    private static List<JsonObject> OpsOfKind(JsonObject step, string kind)
    {
        var found = new List<JsonObject>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == kind) found.Add(op.AsObject());
        }
        return found;
    }

    /// <summary>(1) One step named for the restore: restoreFromBackup, menu, holds section 2; its section op is the restore's own.</summary>
    [Fact]
    public void TheRestoreIsOneStepOfTheSection()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        Restore(zip, List());
        JsonObject step = TheStep();
        Assert.Equal("restoreFromBackup", (string?)step["action"]?["key"] ?? (string?)step["action"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("section", (string?)step["holds"]);
        Assert.Equal(Section, (int?)step["section"]);
        JsonObject op = Assert.Single(OpsOfKind(step, UndoOp.ReplaceContents));
        Assert.Equal("courses/" + Code + "/section2", (string?)op["path"]);
        var outside = new List<string>();
        foreach (JsonNode? path in op["outside"]!.AsArray()) outside.Add((string)path!);
        Assert.Equal(ContractsOutsidePaths, outside);
        // The contract's list is the files brought back from the backup: the links checklist (discarded) is not one.
        Assert.DoesNotContain("courses/" + Code + "/.publish_state/section2.links-checklist.json", outside);
        Assert.Contains("courses/" + Code + "/.publish_state/section2.published-pages", outside);
        Assert.Equal(CourseArchiver.RelativeTo(Folder, zip), (string?)op["after"]!["zip"]);
        string before = (string)op["before"]!["zip"]!;
        Assert.True(File.Exists(Path.Combine(Folder, before.Replace('/', Path.DirectorySeparatorChar))), "the safety archive is the step's before");
    }

    /// <summary>
    /// #949 S5c (review MEDIUM 3): Restore Section N from a backup the section
    /// has not changed since, on the menu's route, makes its step and is not
    /// refused. Both sides list the same, so the op names that listing twice,
    /// as the Mac writes it, and the list reads it back.
    /// </summary>
    [Fact]
    public void ARestoreOfAnUnchangedSectionMakesItsStep()
    {
        WriteAll(Course, InTheBackup);
        string zip = MakeTheBackup(InTheBackup);
        Restore(zip, List());
        JsonObject op = Assert.Single(OpsOfKind(TheStep(), UndoOp.ReplaceContents));
        string listing = (string)op["before"]!["listingSha"]!;
        Assert.Equal(listing, (string?)op["after"]!["listingSha"]);
        JsonArray blobs = op["blobs"]!.AsArray();
        Assert.Equal(2, blobs.Count);
        Assert.Equal(listing, (string?)blobs[0]);
        Assert.Equal(listing, (string?)blobs[1]);
        Assert.Equal(InTheBackup, ContentsOfTheCourse());
    }

    /// <summary>(2) The shared page whose key the restore puts back is in the step, beside the section's op.</summary>
    [Fact]
    public void TheSharedPageIsInTheStep()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        Restore(zip, List());
        JsonObject step = TheStep();
        bool named = false;
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["path"] == "courses/" + Code + "/" + SharedPage) named = true;
        }
        Assert.True(named, "the shared page's write is an op of the step");
        Assert.Equal(InTheBackup[SharedPage], File.ReadAllText(Path.Combine(Course, SharedPage.Replace('/', Path.DirectorySeparatorChar))));
    }

    /// <summary>(3) Undo puts the course back byte for byte (section, shared page, the rest untouched); Redo restores again.</summary>
    [Fact]
    public void UndoAndRedoAreByteForByte()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        Restore(zip, list);
        var afterTheRestore = ContentsOfTheCourse();
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(afterTheRestore, ContentsOfTheCourse());
        Assert.True(File.Exists(zip));
    }

    /// <summary>(4) The step is never set aside by its own swap: Undo is offered at once, and no set-aside line is written.</summary>
    [Fact]
    public void TheStepIsNotSetAsideByItsOwnSwap()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        Restore(zip, list);
        Assert.True(list.Door().JudgeForTheMenu(true).IsEnabled);
        foreach (UndoTrailLine line in _undoTrail)
            Assert.DoesNotContain("set aside", line.Words, StringComparison.Ordinal);
    }

    /// <summary>(5) A swap that fails and goes back closes the step failed: nothing to undo.</summary>
    [Fact]
    public void AFailedSwapClosesTheStepFailed()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        int moves = 0;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (from, to) =>
            {
                moves++;
                if (moves == 2) throw new IOException("a move failed");
                CourseRestorer.MoveEntry(from, to);
            },
            Reached = _ => { },
        };
        Assert.ThrowsAny<Exception>(() => Restore(zip, list, hooks));
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.False(list.Door().JudgeForTheMenu(true).IsEnabled);
    }

    /// <summary>(6) A refusal before the swap (the backup holds no Section 2) makes no step.</summary>
    [Fact]
    public void ARefusedRestoreMakesNoStep()
    {
        WriteAll(Course, AsItIsNow);
        var noSectionTwo = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["course_config.json"] = Settings, ["section1/Day 1.md"] = "# Section 1\n",
        };
        string zip = MakeTheBackup(noSectionTwo);
        UndoForThisProcess list = List();
        Assert.ThrowsAny<Exception>(() => Restore(zip, list));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
    }

    /// <summary>(7, S5d) What the safety archive leaves out is held only inside the section (the mac's sectionPrefix filter): a course-level node_modules is not.</summary>
    [Fact]
    public void OnlyWhatTheArchiveLeavesOutInsideTheSectionIsHeld()
    {
        WriteAll(Course, AsItIsNow);
        WriteAll(Course, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["node_modules/x/index.js"] = "course-level module",
            ["section2/node_modules/y/index.js"] = "section module",
        });
        string zip = MakeTheBackup(InTheBackup);
        Restore(zip, List());
        JsonObject op = Assert.Single(OpsOfKind(TheStep(), UndoOp.ReplaceContents));
        string leftOut = (string)op["leftOut"]!["zip"]!;
        using ZipArchive held = ZipFile.OpenRead(Path.Combine(Folder, leftOut.Replace('/', Path.DirectorySeparatorChar)));
        bool sawTheSections = false;
        foreach (ZipArchiveEntry entry in held.Entries)
        {
            Assert.StartsWith(Code + "/section2/", entry.FullName, StringComparison.Ordinal);
            if (entry.FullName.EndsWith("y/index.js", StringComparison.Ordinal)) sawTheSections = true;
        }
        Assert.True(sawTheSections, "the section's own node_modules is held");
    }

    /// <summary>(8, S5d; fix round) A list that cannot take the step refuses the restore, as the mac's: the section is as it was, "undo could not record a step" is written, and no zip is left held.</summary>
    [Fact]
    public void AListThatCannotTakeTheStepWritesCouldNotRecord()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        Directory.CreateDirectory(Path.GetDirectoryName(ListFolder)!);
        File.WriteAllText(ListFolder, "a file where the list's folder goes");
        Assert.ThrowsAny<Exception>(() => Restore(zip, List()));
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
        Assert.Empty(FilesInTheHeldPlace(Folder));
        UndoTrailLine line = Assert.Single(_undoTrail, found => found.Event == ActivityTrail.Event.UndoCouldNotRecordAStep);
        Assert.Contains("restoreFromBackup", line.Words, StringComparison.Ordinal);
        Assert.Contains("Nothing was changed.", line.Words, StringComparison.Ordinal);
    }

    /// <summary>(9, S5d) MenuSectionRestore.Run, as the app runs it, makes the step on the folder's list: Undo puts the section back.</summary>
    [Fact]
    public void TheMenusRunMakesTheStep()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        var item = new BackupItem(Code, DateTime.Now, zip, new BackupMaker.Assistant(Section));
        MenuSectionRestore.Result result = MenuSectionRestore.Run(Section, item, TheCourseNow(), OneSectionRestore.ReadFacts(zip), Courses, () => null);
        Assert.True(result.Finished, "not finished: " + result.Title + " / " + result.Message);
        UndoDoor door = UndoLists.Current.ForWorkingFolder(Folder).Door();
        var judged = door.JudgeForTheMenu(true);
        Assert.True(judged.IsEnabled, "the restore is a step on the folder's list: " + judged + " / trail: " + string.Join(" | ", _undoTrail));
        UndoOutcome undone = door.Undo();
        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone);
        Assert.Equal(AsItIsNow["section2/Day 1.md"], File.ReadAllText(Path.Combine(Course, "section2", "Day 1.md")));
    }

    /// <summary>(Fix round; the mac's testAKillAtEveryMomentIsAllOrNone) A kill at every moment of the menu's restore, the step begun to the last page: after recovery, all or none.</summary>
    [Fact]
    public void AKillAtEveryMomentIsAllOrNone()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        SectionRestoreStepKills.AKillAtEveryMomentIsAllOrNone(_root, Folder, ListFolder, plannedPages: 1,
            hooks => Restore(zip, List(), hooks), ContentsOfTheCourse,
            Path.Combine(Folder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>(Fix round; the mac's testASharedPageEditedSinceGreysUndo) The shared page edited after the restore greys its Undo.</summary>
    [Fact]
    public void ASharedPageEditedSinceGreysUndo()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        Restore(zip, list);
        Assert.True(list.Door().JudgeForTheMenu(true).IsEnabled, "the restore's Undo, before the edit");
        // The line the restore wrote is edited since (its key taken out), so its Undo cannot put the page back.
        File.WriteAllText(Path.Combine(Course, SharedPage.Replace('/', Path.DirectorySeparatorChar)), "---\ntitle: Notes\n---\nEdited since.\n");
        Assert.False(list.Door().JudgeForTheMenu(true).IsEnabled);
    }
}

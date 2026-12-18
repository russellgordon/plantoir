using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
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
}

using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S5d (the mac's M6, <c>AssistRestoreSectionStepTests.swift</c>): the
/// assistant window's Restore Section N acts at once with no question first
/// and is ONE step, <c>restoreSectionInTheAssistant</c> ("Undo Restore
/// Section"); both sides are held zips, released when the step goes.
/// Fixture as <see cref="UndoRestoreSectionStepTests"/>'s
/// (the mac's u7-6b-2, <c>UndoRestoreSectionStepTests.swift</c>):
/// Restore Section N from the menu is ONE step, <c>restoreFromBackup</c>,
/// <c>madeBy: menu</c>, <c>holds: section</c>, section N: one
/// <c>replaceContents</c> at <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c>
/// with the restore's outside list (before: the safety archive; after: the
/// backup), and each shared page whose keys it puts back planned before the
/// swap and written in the lock as planned. Undo puts the course back byte
/// for byte, Redo restores again.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AssistRestoreSectionStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s5d-");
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

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public AssistRestoreSectionStepTests()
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

    private Course TheCourseNow() => new(Code, Course, CourseConfiguration.Load(Path.Combine(Course, "course_config.json")));

    /// <summary>The window's restore as its button runs it, with this test's list.</summary>
    private CourseRestorer.SectionPutBack Restore(string zip, UndoForThisProcess list, CourseRestorer.SectionSwapHooks? hooks = null) =>
        CourseRestorer.RestoreSectionSayingWhatWasKept(Section, new BackupItem(Code, DateTime.Now, zip), Courses,
            () => new UndoListForARestore(list.Journal, list.Trail, UndoDoor.FinishWait), hooks, asOneStep: true, undo: list);

    private string HeldPlace => Path.Combine(Folder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));

    private List<string> ZipsInTheHeldPlace()
    {
        var found = new List<string>();
        if (!Directory.Exists(HeldPlace)) return found;
        foreach (string zip in Directory.EnumerateFiles(HeldPlace, "*.zip")) found.Add(zip);
        return found;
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

    /// <summary>(1) The button reads "Restore Section 2" and asks nothing first: the question and its words are gone.</summary>
    [Fact]
    public void TheButtonRestoresAtOnceWithNoQuestion()
    {
        Assert.Equal("Restore Section 2", AssistSectionRestore.ButtonTitle(2));
        Assert.Null(typeof(AssistSectionRestore).GetMethod("ConfirmationTitle"));
        Assert.Null(typeof(AssistSectionRestore).GetMethod("ConfirmationMessage"));
        Assert.Null(typeof(AssistSectionRestore).GetMethod("GoAheadTitle"));
    }

    /// <summary>(2) One step, restoreSectionInTheAssistant, named "Undo Restore Section"; its section op the restore's own, both sides held zips.</summary>
    [Fact]
    public void TheRestoreIsOneStepNamedUndoRestoreSection()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        Restore(zip, List());
        JsonObject step = TheStep();
        string key = (string?)step["action"]?["key"] ?? (string)step["action"]!;
        Assert.Equal("restoreSectionInTheAssistant", key);
        Assert.Equal("Undo Restore Section", UndoMenuTitles.Title(true, key, ClassNoun.Class));
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("section", (string?)step["holds"]);
        Assert.Equal(Section, (int?)step["section"]);
        JsonObject op = Assert.Single(OpsOfKind(step, UndoOp.ReplaceContents));
        Assert.Equal("courses/" + Code + "/section2", (string?)op["path"]);
        var outside = new List<string>();
        foreach (JsonNode? path in op["outside"]!.AsArray()) outside.Add((string)path!);
        Assert.Equal(UndoRestoreSectionStepTests.ContractsOutsidePaths, outside);
        Assert.Null(op["leftOut"]);
        foreach (string side in new[] { "before", "after" })
        {
            Assert.True(UndoHeldByZip.IsInTheHeldPlace((string)op[side]!["zip"]!), side + " is a zip in the held place");
            Assert.Equal(Code, (string?)op[side]!["inZip"]);
        }
        bool named = false;
        foreach (JsonNode? pageOp in step["ops"]!.AsArray())
        {
            if ((string?)pageOp!["path"] == "courses/" + Code + "/" + SharedPage) named = true;
        }
        Assert.True(named, "the shared page's write is an op of the step");
    }

    /// <summary>(3) Undo puts the course back as it was, byte for byte, the shared page and an outside file included; Redo restores again.</summary>
    [Fact]
    public void UndoPutsTheSectionBackAsItWasAndRedoRestoresAgain()
    {
        WriteAll(Course, AsItIsNow);
        WriteAll(Course, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".publish_state/section2.links-checklist-answered.json"] = "{\"answered\": true}\n",
        });
        var before = ContentsOfTheCourse();
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        Restore(zip, list);
        var afterTheRestore = ContentsOfTheCourse();
        Assert.NotEqual(before, afterTheRestore);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(before, ContentsOfTheCourse());
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(afterTheRestore, ContentsOfTheCourse());
    }

    /// <summary>(4) The step's two zips are held while it is on the list, and released when it leaves (a new step after its Undo).</summary>
    [Fact]
    public void TheStepsZipsAreHeldAndReleasedWhenTheStepGoes()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        UndoForThisProcess list = List();
        Restore(zip, list);
        List<string> first = ZipsInTheHeldPlace();
        Assert.Equal(2, first.Count);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        foreach (string held in first) Assert.True(File.Exists(held), "held while the step is on the list");
        Restore(zip, list);
        foreach (string held in first) Assert.False(File.Exists(held), "released once the undone step leaves the list");
        Assert.Equal(2, ZipsInTheHeldPlace().Count);
    }

    /// <summary>(5) A restore that does not go ahead leaves no step and no held zip.</summary>
    [Fact]
    public void ARestoreThatDoesNotGoAheadLeavesNoHeldZip()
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
        Assert.Empty(ZipsInTheHeldPlace());
    }

    /// <summary>(6) The chat's line ends "To take this back, choose Edit > Undo.", after the pages sentence when there is one.</summary>
    [Fact]
    public void TheDoneLineEndsWithEditUndo()
    {
        const string ending = "To take this back, choose Edit > Undo.";
        string plain = AssistSectionRestore.DoneMessage(Code, 2);
        Assert.Equal("Put ICS3U Section 2 back to how it was when this conversation started. Nothing in your other sections was touched. "
            + "Ask me to rebuild the preview to see it. " + ending, plain);
        string withPages = AssistSectionRestore.DoneMessage(Code, 2, settingsNotPutBack: 2);
        Assert.EndsWith(AssistWording.SharedPagesWhoseSettingsCouldNotBePutBack(2, "2") + " " + ending, withPages);
    }

    /// <summary>(7; fix round) A list that cannot take the step refuses the restore, as the mac's: the section is as it was, "undo could not record a step" written, and no held zip left.</summary>
    [Fact]
    public void AListThatCannotTakeTheStepWritesCouldNotRecord()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        Directory.CreateDirectory(Path.GetDirectoryName(ListFolder)!);
        File.WriteAllText(ListFolder, "a file where the list's folder goes");
        Assert.ThrowsAny<Exception>(() => Restore(zip, List()));
        Assert.Equal(AsItIsNow, ContentsOfTheCourse());
        UndoTrailLine line = Assert.Single(_undoTrail, found => found.Event == ActivityTrail.Event.UndoCouldNotRecordAStep);
        Assert.Contains("restoreSectionInTheAssistant", line.Words, StringComparison.Ordinal);
        Assert.Empty(ZipsInTheHeldPlace());
    }

    /// <summary>(8) restoreSectionPutsItBack names the button as it now reads (the contract's words).</summary>
    [Fact]
    public void RestoreSectionPutsItBackNamesTheButtonAsItReads()
    {
        Assert.Equal("A copy from before this conversation changed anything is saved — Restore Section 2 puts the section back.",
            AssistWording.RestoreSectionPutsItBack("2"));
    }

    /// <summary>(Fix round; the mac's testAKillAtEveryMomentIsAllOrNone) A kill at every moment of the assistant window's restore, the step begun to the last page: after recovery, all or none.</summary>
    [Fact]
    public void AKillAtEveryMomentIsAllOrNone()
    {
        WriteAll(Course, AsItIsNow);
        string zip = MakeTheBackup(InTheBackup);
        SectionRestoreStepKills.AKillAtEveryMomentIsAllOrNone(_root, Folder, ListFolder, plannedPages: 1,
            hooks => Restore(zip, List(), hooks), ContentsOfTheCourse,
            Path.Combine(Folder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar)));
    }
}

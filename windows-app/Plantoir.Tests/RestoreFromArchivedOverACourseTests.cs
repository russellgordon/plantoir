using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1162 (ruling 211 question 14 b, the mac's
/// <c>RestoreFromArchivedOverACourseTests.swift</c>): Restore in Archived
/// while the course is in the sidebar. The course that is there moves to
/// Archived and the archived copy takes its place, as ONE Undo step,
/// <c>restoreFromArchive</c>; Undo puts back the course and the archive, Redo
/// does it again. The rows of <c>backups.restoreWholeCourse.fromArchivedCases</c>
/// and <c>fromArchivedWaitsCases</c> and of
/// <c>undo.replaceContentsZipPlaceCases</c>, every one.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreFromArchivedOverACourseTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-1162-");

    private const string Code = "ICS3U";
    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1]\n}\n";

    private static readonly Dictionary<string, string> Archived = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/index.md"] = "# As archived\n",
        ["section1/Day 1.md"] = "Day 1 as archived\n",
    };

    private static readonly Dictionary<string, string> Now = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Settings,
        ["section1/index.md"] = "# As it is now\n",
        ["section1/Day 2.md"] = "Day 2, written since\n",
    };

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(Courses, Code);
    private string HeldPlace => Path.Combine(Courses, "_backups", ".plantoir-undo-held");

    private static JsonObject Whole => ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!.AsObject();

    // ---- Initializer ---------------------------------------------------------------

    public RestoreFromArchivedOverACourseTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        WriteAll(Archived);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CourseActivity.Reset();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private void WriteAll(Dictionary<string, string> files)
    {
        foreach ((string path, string text) in files)
        {
            string full = Path.Combine(Place, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
    }

    private Dictionary<string, string> Contents()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Place, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(Place, file).Replace('\\', '/')] = File.ReadAllText(file);
        return found;
    }

    private UndoForThisProcess List() => new(Path.Combine(_root, "state", "undo"), _ => { });

    private List<Course> TheCourses() => ScheduledRun.ReadCourse(Folder, Code) is { } course ? [course] : [];

    /// <summary>The course archived by Remove Course (a list of its own), then, when asked, a course of that code made again.</summary>
    private ArchivedItem ArchiveIt(bool andMakeItAgain = true)
    {
        string archive = CourseArchiver.ArchiveAndRemoveCourse(TheCourses()[0], Courses,
            new UndoForThisProcess(Path.Combine(_root, "state", "undo-removal"), _ => { }));
        if (andMakeItAgain) WriteAll(Now);
        return Workspace.FindArchivedItems(Folder).Single(item => string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase));
    }

    private List<string> InArchived() => Workspace.FindArchivedItems(Folder).Select(item => Path.GetFileName(item.FilePath)).ToList();

    private void Restore(ArchivedItem item, UndoForThisProcess list) => CourseRestorer.Restore(item, Courses, TheCourses(), list);

    private static UndoStep TheStep(UndoForThisProcess list) => Assert.Single(list.Journal.Read().Folded.OnTheList).Step;

    public static IEnumerable<object[]> DoesNames() => Whole["fromArchivedCases"]!.AsArray().Select(row => new object[] { row!["name"]!.GetValue<string>() });

    /// <summary><c>fromArchivedCases</c>: never refused because the course is there; it moves to Archived, the copy takes its place, and the archive is used up.</summary>
    [Theory]
    [MemberData(nameof(DoesNames))]
    public void EveryCaseOfWhatRestoreInArchivedDoes(string name)
    {
        var row = Whole["fromArchivedCases"]!.AsArray().Single(one => one!["name"]!.GetValue<string>() == name)!;
        bool listed = row["listed"]!.GetValue<bool>();
        bool folderThere = row["folderThere"]!.GetValue<bool>();
        ArchivedItem item = ArchiveIt(andMakeItAgain: folderThere);
        string archiveName = Path.GetFileName(item.FilePath);
        if (row["does"]!.GetValue<string>() == "refusesAFolderInTheWay")
        {
            Assert.False(listed);
            var refused = Assert.Throws<CourseRestorer.FolderInTheWayException>(() => CourseRestorer.Restore(item, Courses, [], List()));
            string says = row["says"]!.GetValue<string>();
            Assert.Equal(Whole["wording"]![says]!.GetValue<string>().Replace("{CODE}", Code), refused.Message);
            Assert.Equal(Path.GetFullPath(Place), Path.GetFullPath(refused.Folder), ignoreCase: true);
            Assert.Equal(Now, Contents());
            Assert.Equal(archiveName, Assert.Single(InArchived()));
            Assert.Single(TrailLines(), line => line.Contains(
                "refused: a folder with the course's name is there, and it is not a listed course", StringComparison.Ordinal));
            return;
        }
        Assert.Equal(listed, folderThere);
        Restore(item, List());

        Assert.Equal(Archived, Contents());
        List<string> left = InArchived();
        Assert.DoesNotContain(archiveName, left);
        switch (row["does"]!.GetValue<string>())
        {
            case "movesTheCourseToArchivedFirst": Assert.Single(left); break;
            case "addsTheCourse": Assert.Empty(left); break;
            case var unknown: Assert.Fail("a does this replay does not know: " + unknown); break;
        }
    }

    [Fact]
    public void ItIsOneStepOfTheContentsAndTheArchivesMove()
    {
        ArchivedItem item = ArchiveIt();
        UndoForThisProcess list = List();
        Restore(item, list);
        UndoStep step = TheStep(list);
        Assert.Equal("restoreFromArchive", step.ActionKey);
        Assert.Equal("replaceContents, move", string.Join(", ", step.Ops.Select(op => op.Kind)));
        Assert.Equal("courses/" + Code, step.Ops[0].Path);
        Assert.Equal("courses/_backups/ICS3U/" + Assert.Single(InArchived()), step.Ops[0].ContentsBefore!.Zip);
        string held = UndoHeldByZip.HeldPlace + "/" + Path.GetFileName(item.FilePath);
        Assert.Equal(held, step.Ops[0].ContentsAfter!.Zip);
        Assert.Equal(CourseArchiver.RelativeTo(Folder, item.FilePath), step.Ops[1].From);
        Assert.Equal(held, step.Ops[1].To);
    }

    /// <summary>Undo puts back the course and the archive; Redo does it again; Undo works once more, from what Redo left.</summary>
    [Fact]
    public void UndoPutsBackTheCourseAndTheArchiveAndRedoDoesItAgain()
    {
        ArchivedItem item = ArchiveIt();
        string archiveName = Path.GetFileName(item.FilePath);
        DateTime folderMade = Directory.GetCreationTimeUtc(Place);
        UndoForThisProcess list = List();
        Restore(item, list);
        string courseAsItWas = Assert.Single(InArchived());

        for (int time = 0; time < 2; time++)
        {
            Assert.True(list.Door().JudgeForTheMenu(true).IsEnabled, "Undo is greyed");
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.Equal(Now, Contents());
            Assert.Contains(archiveName, InArchived());
            // The copy made first stays, as after a backup's restore.
            Assert.Contains(courseAsItWas, InArchived());

            Assert.True(list.Door().JudgeForTheMenu(false).IsEnabled, "Redo is greyed");
            Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
            Assert.Equal(Archived, Contents());
            Assert.Equal(courseAsItWas, Assert.Single(InArchived()));
        }
        Assert.Equal(folderMade, Directory.GetCreationTimeUtc(Place));
        // Nothing was set aside for want of an archive to compare with.
        Assert.DoesNotContain(Directory.EnumerateDirectories(Path.Combine(Courses, "_backups", Code)), folder => folder.Contains("before a restore"));
    }

    [Fact]
    public void APageEditedSinceGreysUndoAndTheArchiveDeletedGreysRedo()
    {
        ArchivedItem item = ArchiveIt();
        UndoForThisProcess list = List();
        Restore(item, list);
        string page = Path.Combine(Place, "section1", "index.md");
        File.WriteAllText(page, "edited since\n");
        Assert.False(list.Door().JudgeForTheMenu(true).IsEnabled);
        File.WriteAllText(page, Archived["section1/index.md"]);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        File.Delete(item.FilePath);
        Assert.False(list.Door().JudgeForTheMenu(false).IsEnabled);
    }

    /// <summary>A restore that stops at its first move leaves the course and the archive where they were.</summary>
    [Fact]
    public void ARestoreThatDoesNotGoAheadLeavesTheArchiveInArchived()
    {
        ArchivedItem item = ArchiveIt();
        byte[] archive = File.ReadAllBytes(item.FilePath);
        UndoForThisProcess list = List();
        // Another program holds a page open for itself: the safety copy is refused, nothing moved.
        using (new FileStream(Path.Combine(Place, "section1", "index.md"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<Exception>(() => Restore(item, list));
        Assert.Equal(archive, File.ReadAllBytes(item.FilePath));
        Assert.Equal(Now, Contents());
        Assert.Empty(list.Journal.Read().Folded.OnTheList);
        Assert.True(!Directory.Exists(HeldPlace) || !Directory.EnumerateFiles(HeldPlace).Any(), "the archive was left in the held place");
    }

    /// <summary>The step begun and the restore refused after it: the archive goes back to Archived with the step's close.</summary>
    [Fact]
    public void AStepClosedAsFailedPutsTheArchiveBack()
    {
        ArchivedItem item = ArchiveIt();
        UndoForThisProcess list = List();
        string safety = CourseArchiver.SafetyCopyBeforeRestoring(TheCourses()[0], Courses);
        var step = new UndoRestoreBackupStep(Folder, Code, item.FilePath, safety, isSmall: false, list, fromArchived: true);
        string unpacked = Path.Combine(_root, "unpacked");
        System.IO.Compression.ZipFile.ExtractToDirectory(item.FilePath, unpacked);
        Assert.NotNull(step.Begin(Path.Combine(unpacked, Code), isAnArrival: false));
        Assert.False(File.Exists(item.FilePath), "the archive is still in Archived once the step is begun");
        step.Close(new RestoreSwap.Failure.LeftAsItWas("a test"));
        Assert.True(File.Exists(item.FilePath), "the archive is not back in Archived");
        Assert.Empty(list.Journal.Read().Folded.OnTheList);
    }

    // ---- A section (ruling 213 number 1) ---------------------------------------------

    /// <summary>Section 1 archived by Remove Section (a list of its own), its course left with none of its files, then the section made again when asked.</summary>
    private ArchivedItem ArchiveTheSection(bool andMakeItAgain)
    {
        string archive = CourseArchiver.ArchiveAndRemoveSection(TheCourses()[0], 1, Courses,
            new UndoForThisProcess(Path.Combine(_root, "state", "undo-removal"), _ => { }));
        if (andMakeItAgain) WriteAll(Now);
        return Workspace.FindArchivedItems(Folder).Single(item => string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase));
    }

    public static IEnumerable<object[]> SectionNames() => Whole["fromArchivedSectionCases"]!.AsArray().Select(row => new object[] { row!["name"]!.GetValue<string>() });

    [Theory]
    [MemberData(nameof(SectionNames))]
    public void EveryCaseOfWhatRestoreInArchivedDoesWithASection(string name)
    {
        var row = Whole["fromArchivedSectionCases"]!.AsArray().Single(one => one!["name"]!.GetValue<string>() == name)!;
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: row["sectionThere"]!.GetValue<bool>());
        List<Course> courses = row["courseListed"]!.GetValue<bool>() ? TheCourses() : [];
        Assert.Equal(row["canBePressed"]!.GetValue<bool>(), !CourseActivity.ASectionWithoutItsCourse(item, courses));
        if (row["does"]?.GetValue<string>() is not { } does)
        {
            string words = Whole["wording"]![row["says"]!.GetValue<string>()]!.GetValue<string>().Replace("{CODE}", Code);
            Assert.Equal(words, RestoreWholeCourseWording.SectionNeedsItsCourse(Code));
            return;
        }
        string archiveName = Path.GetFileName(item.FilePath);
        CourseRestorer.Restore(item, Courses, courses, List());
        Dictionary<string, string> there = Contents();
        // Removing the section and adding it again each write the settings, so those are read for their
        // section list; replacing a section that is there never writes them.
        if (does == "addsTheSection")
        {
            Assert.Equal(new[] { 1 }, JsonNode.Parse(there["course_config.json"])!["section_numbers"]!.AsArray().Select(number => number!.GetValue<int>()));
            there["course_config.json"] = Settings;
        }
        Assert.Equal(Archived, there);
        List<string> left = InArchived();
        Assert.DoesNotContain(archiveName, left);
        if (does == "movesTheSectionToArchivedFirst") Assert.StartsWith("ICS3U-section1_", Assert.Single(left));
        else if (does == "addsTheSection") Assert.Empty(left);
        else Assert.Fail("a does this replay does not know: " + does);
    }

    /// <summary>
    /// What the teacher is told after a section came back over the one that
    /// was there (ruling 217 number 2): the message the row's <c>tells</c>
    /// names when that section held folders archives leave out
    /// (<c>leftOutThere</c>), and nothing otherwise.
    /// </summary>
    [Theory]
    [MemberData(nameof(SectionNames))]
    public async Task EveryCaseOfWhatIsToldOfTheFoldersArchivesLeaveOut(string name)
    {
        var row = Whole["fromArchivedSectionCases"]!.AsArray().Single(one => one!["name"]!.GetValue<string>() == name)!;
        if (!row["canBePressed"]!.GetValue<bool>()) return;
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: row["sectionThere"]!.GetValue<bool>());
        List<string> leftOut = row["leftOutThere"]!.AsArray().Select(path => path!.GetValue<string>()).ToList();
        foreach (string path in leftOut)
        {
            string folder = Path.Combine(Place, "section1", path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "HEAD"), "mine");
        }

        CourseRestorer.FromArchived back = await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());

        string? told = back.LeftOutOfTheSection is { } found
            ? OneSectionRestoreWording.FromArchivedLeftOutKept(1, found.InsideTheSection, found.KeptAt)
            : null;
        string[] keptFolders = Directory.GetDirectories(Path.Combine(Courses, "_backups", Code), "ICS3U not in the archive *");
        if (row["tells"]?.GetValue<string>() is not { } key)
        {
            Assert.Null(told);
            Assert.Empty(keptFolders);
            return;
        }
        string kept = Assert.Single(keptFolders);
        Assert.Equal(Path.GetFullPath(kept), Path.GetFullPath(Path.Combine(Folder, back.LeftOutOfTheSection!.KeptAt!)), ignoreCase: true);
        JsonNode words = ContractLoader.LoadJson("course-management.json")["backups"]!["restoreOneSection"]!["wording"]!;
        string Filled(string template) => words[template]!.GetValue<string>()
            .Replace("{N}", "1").Replace("{CODE}", Code).Replace("{NAME}", leftOut[0])
            .Replace("{COUNT}", leftOut.Count.ToString()).Replace("{KEPT}", Path.GetFileName(kept));
        Assert.Equal(Filled(key), told);
        Assert.Equal(Filled("fromArchivedTitle"), OneSectionRestoreWording.FromArchivedTitle(1, Code));
        foreach (string path in leftOut)
            Assert.Equal("mine", File.ReadAllText(Path.Combine(kept, "section1", path.Replace('/', Path.DirectorySeparatorChar), "HEAD")));
    }

    [Fact]
    public void UndoPutsBackTheSectionAndItsArchiveAndRedoDoesItAgain()
    {
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: true);
        string archiveName = Path.GetFileName(item.FilePath);
        UndoForThisProcess list = List();
        CourseRestorer.Restore(item, Courses, TheCourses(), list);
        UndoStep step = TheStep(list);
        Assert.Equal("restoreFromArchive", step.ActionKey);
        Assert.Equal("replaceContents, move", string.Join(", ", step.Ops.Select(op => op.Kind)));
        Assert.Equal("courses/ICS3U/section1", step.Ops[0].Path);
        string sectionAsItWas = Assert.Single(InArchived());
        for (int time = 0; time < 2; time++)
        {
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.Equal(Now, Contents());
            Assert.Contains(archiveName, InArchived());
            Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
            Assert.Equal(Archived, Contents());
            Assert.Equal(sectionAsItWas, Assert.Single(InArchived()));
        }
    }

    private List<string> TrailLines() =>
        File.Exists(Path.Combine(_root, "activity.txt")) ? File.ReadAllLines(Path.Combine(_root, "activity.txt")).ToList() : [];

    /// <summary>A folder archives leave out in the section that is replaced is kept beside the backups, and the trail says so after the line naming the copy made of the section. What is told is EveryCaseOfWhatIsToldOfTheFoldersArchivesLeaveOut's.</summary>
    [Fact]
    public async Task AFolderArchivesLeaveOutInTheReplacedSectionIsKeptAndOnTheTrail()
    {
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: true);
        string git = Path.Combine(Place, "section1", ".git");
        Directory.CreateDirectory(git);
        File.WriteAllText(Path.Combine(git, "HEAD"), "mine");

        CourseRestorer.FromArchived back = await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());

        Assert.Null(back.Restored);
        Assert.Equal(Archived, Contents());
        string kept = Assert.Single(Directory.GetDirectories(Path.Combine(Courses, "_backups", Code), "ICS3U not in the archive *"));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(kept, "section1", ".git", "HEAD")));
        List<string> lines = TrailLines();
        int restored = lines.FindIndex(line => line.Contains(ActivityTrail.RestoredASectionFromArchivedLine(
            Path.GetFileName(item.FilePath), Assert.Single(InArchived())), StringComparison.Ordinal));
        int keptLine = lines.FindIndex(line => line.Contains("a one-section restore kept 1 folder backups leave out", StringComparison.Ordinal)
            && line.Contains(Path.GetFileName(kept), StringComparison.Ordinal));
        Assert.True(restored >= 0 && keptLine > restored, string.Join("\n", lines));
    }

    /// <summary>Nothing left out was there: the section's own line, and no other.</summary>
    [Fact]
    public async Task ASectionWithNothingLeftOutHasNoKeptLine()
    {
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: true);
        await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());
        Assert.Contains(TrailLines(), line => line.Contains("put the section back from " + Path.GetFileName(item.FilePath) + ", from Archived", StringComparison.Ordinal));
        Assert.DoesNotContain(TrailLines(), line => line.Contains("a one-section restore kept", StringComparison.Ordinal));
    }

    /// <summary>A section's restore asks the refusals of a whole course before its copy is made (the mac's <c>restoreOverWhatIsThere</c>): a publish under way refuses it, and nothing changes.</summary>
    [Fact]
    public async Task ASectionsRestoreAsksTheRefusalsOfAWholeCourse()
    {
        ArchivedItem item = ArchiveTheSection(andMakeItAgain: true);
        using (CourseActivity.BeginPublish(Folder, Code, 1))
        {
            var refused = await Assert.ThrowsAsync<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreFromArchived(item, Courses, TheCourses()));
            Assert.Equal(CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.Busy, Folder, Code), refused.Message);
        }
        Assert.Equal(Now, Contents());
        Assert.Equal(Path.GetFileName(item.FilePath), Assert.Single(InArchived()));
        Assert.Single(TrailLines(), line => line.Contains("asked before the archive", StringComparison.Ordinal));
    }

    // ---- A course kept for reference (ruling 213 number 2) ----------------------------

    private static string ReferenceSettings(string code, int year, int? copyNumber) =>
        "{\n  \"course_code\" : \"" + code + "\",\n  \"kept_for_reference\" : true,\n  \"reference_school_year\" : " + year
        + (copyNumber is int number ? ",\n  \"reference_copy_number\" : " + number : "") + ",\n  \"section_numbers\" : [1]\n}\n";

    private void WriteAReferenceCourse(string folder, string settings, string page)
    {
        string place = Path.Combine(Courses, folder);
        Directory.CreateDirectory(Path.Combine(place, "section1"));
        File.WriteAllText(Path.Combine(place, "course_config.json"), settings);
        File.WriteAllText(Path.Combine(place, "section1", "index.md"), page);
    }

    /// <summary>A course kept for reference as Remove Course leaves it in Archived.</summary>
    private ArchivedItem AReferenceCourseInArchived(string code, string folder, int year)
    {
        string made = Path.Combine(_root, "made", folder);
        Directory.CreateDirectory(Path.Combine(made, "section1"));
        File.WriteAllText(Path.Combine(made, "course_config.json"), ReferenceSettings(code, year, null));
        File.WriteAllText(Path.Combine(made, "section1", "index.md"), "# As archived\n");
        string backups = Path.Combine(Courses, "_backups", folder);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, folder + "_2026-09-01_100000.zip");
        CourseArchiver.ZipFolder(made, zip);
        return ArchivedItem.From(zip, folder)!;
    }

    public static IEnumerable<object[]> ReferenceNames() => Whole["fromArchivedReferenceCases"]!.AsArray().Select(row => new object[] { row!["name"]!.GetValue<string>() });

    [Theory]
    [MemberData(nameof(ReferenceNames))]
    public void EveryCaseOfWhereAReferenceCourseComesBack(string name)
    {
        var row = Whole["fromArchivedReferenceCases"]!.AsArray().Single(one => one!["name"]!.GetValue<string>() == name)!;
        string code = row["archived"]!.GetValue<string>();
        int year = row["schoolYear"]!.GetValue<int>();
        ArchivedItem item = AReferenceCourseInArchived(code, row["folder"]!.GetValue<string>(), year);
        foreach (JsonNode? there in row["onTheShelf"]!.AsArray())
            WriteAReferenceCourse(there!["folder"]!.GetValue<string>(), ReferenceSettings(code, year, there["copyNumber"]?.GetValue<int>()), "# There now\n");
        UndoForThisProcess list = List();
        string landed = CourseRestorer.RestoreAReferenceCourse(item, Courses, list, door: null);
        Assert.Equal(row["inTheFolder"]!.GetValue<string>(), landed);
        string place = Path.Combine(Courses, landed);
        Assert.Equal(row["comesBackAs"]!.GetValue<string>(), ReferenceCourse.KeptOnDisk(place));
        Assert.Equal("# As archived\n", File.ReadAllText(Path.Combine(place, "section1", "index.md")));
        Assert.False(File.Exists(item.FilePath));
        foreach (JsonNode? there in row["onTheShelf"]!.AsArray())
            Assert.Equal("# There now\n", File.ReadAllText(Path.Combine(Courses, there!["folder"]!.GetValue<string>(), "section1", "index.md")));

        string settings = File.ReadAllText(Path.Combine(place, "course_config.json"));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(place));
        Assert.True(File.Exists(item.FilePath), "the archive is not back in Archived");
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(settings, File.ReadAllText(Path.Combine(place, "course_config.json")));
        ReferenceLock.Clear(place);
    }

    // ---- The mark a new year's look for simulations reads (#1232) ----------------------

    /// <summary><c>shared-rules.json</c>, <c>keptDownloads.newYearLook.signs.restored</c>: where the course's next build reads that it came back from Archived.</summary>
    private string NewYearMark(string courseFolder = Code) =>
        ContractLoader.LoadJson("shared-rules.json")["keptDownloads"]!["newYearLook"]!["signs"]!["restored"]!.GetValue<string>()
            .Replace("{.downloaded}", Path.Combine(BuildOutputLocation.BuildsRootFor(Folder), ".downloaded"))
            .Replace("{course folder}", courseFolder)
            .Replace('/', Path.DirectorySeparatorChar);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACourseBackFromArchivedIsMarkedForANewYearsLook(bool oneIsThere)
    {
        ArchivedItem item = ArchiveIt(andMakeItAgain: oneIsThere);
        Assert.False(File.Exists(NewYearMark()));
        await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());
        string moment = JsonNode.Parse(File.ReadAllText(NewYearMark()))!["restoredAt"]!.GetValue<string>();
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", moment);
    }

    [Fact]
    public async Task ASectionBackFromArchivedIsNotMarked()
    {
        // The course first, whose mark is there to be taken away: so what is
        // missing afterwards was not written, not merely looked for in vain.
        await CourseRestorer.RestoreFromArchived(ArchiveIt(), Courses, TheCourses());
        Assert.True(File.Exists(NewYearMark()));
        File.Delete(NewYearMark());

        ArchivedItem item = ArchiveTheSection(andMakeItAgain: true);
        await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());
        Assert.Equal(Archived, Contents());
        Assert.False(File.Exists(NewYearMark()));
    }

    [Fact]
    public async Task ACourseKeptForReferenceBackFromArchivedIsNotMarked()
    {
        ArchivedItem item = AReferenceCourseInArchived("ICS3U", "ICS3U-2025", 2025);
        CourseRestorer.FromArchived back = await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());
        Assert.False(File.Exists(NewYearMark(back.CourseCode)));
        ReferenceLock.Clear(Path.Combine(Courses, back.CourseCode));
    }

    /// <summary>The line names both archives: the one used up and the one made of the course first.</summary>
    [Fact]
    public async Task TheTrailNamesTheArchiveMadeOfTheCourseFirst()
    {
        ArchivedItem item = ArchiveIt();
        await CourseRestorer.RestoreFromArchived(item, Courses, TheCourses());
        string line = File.ReadLines(Path.Combine(_root, "activity.txt")).Single(one => one.Contains("from Archived, " + Path.GetFileName(item.FilePath)));
        Assert.Contains("that archive is used up; the course as it was is in Archived as " + Assert.Single(InArchived()), line);
    }

    public static IEnumerable<object[]> WaitsNames() => Whole["fromArchivedWaitsCases"]!.AsArray().Select(row => new object[] { row!["name"]!.GetValue<string>() });

    [Theory]
    [MemberData(nameof(WaitsNames))]
    public void EveryCaseOfWhatRestoreInArchivedWaitsFor(string name)
    {
        var row = Whole["fromArchivedWaitsCases"]!.AsArray().Single(one => one!["name"]!.GetValue<string>() == name)!;
        JsonObject facts = row["facts"]!.AsObject();
        foreach ((string key, _) in facts) Assert.Contains(key, new[] { "busyHere", "longChange", "undoing", "heldByASession" });
        bool Is(string key) => facts[key]?.GetValue<bool>() == true;
        Assert.Equal(row["waits"]!.GetValue<bool>(), CourseActivity.RestoreFromArchivedWaits(
            new CourseActivity.RestoreFromArchivedFacts(Is("busyHere"), Is("longChange"), Is("undoing"), Is("heldByASession"))));
    }

    /// <summary>The menus' own reading: a restore of the course under way, or another program's copy of it, greys an archived row's Restore (this app's own copy is the pane's mark, IsZipping, which every door asks beside this).</summary>
    [Fact]
    public void AnArchivedRowReadsWhatItsRestoreWaitsFor()
    {
        Assert.False(CourseActivity.StructuralHoldOn(SubjectMenuRules.Row.Archived, Folder, Code));
        using (CourseActivity.BeginRestore(Folder, Code))
            Assert.True(CourseActivity.StructuralHoldOn(SubjectMenuRules.Row.Archived, Folder, Code));
        // Another program's: a process's own leases never stand in its way (WorkLease.HeldBy).
        using var other = StrangerProcess.Start();
        string lease = Path.Combine(Courses, ".internal", "activity", $"{Code}.{Plantoir.Core.Assist.WorkLease.Copying}.{other.Id}.lease");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lease)!);
            File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n2026-10-01T10:29:00.0000000Z\n");
            Assert.True(CourseActivity.StructuralHoldOn(SubjectMenuRules.Row.Archived, Folder, Code));
        }
        finally
        {
            try { other.Kill(); other.WaitForExit(); } catch { }
        }
        File.Delete(lease);
        Assert.False(CourseActivity.StructuralHoldOn(SubjectMenuRules.Row.Archived, Folder, Code));
    }

    /// <summary><c>undo.replaceContentsZipPlaceCases</c>, against the step the restore itself made.</summary>
    [Fact]
    public void EveryCaseOfWhereTheArchiveIsRead()
    {
        ArchivedItem item = ArchiveIt();
        UndoForThisProcess list = List();
        Restore(item, list);
        UndoStep step = TheStep(list);
        UndoContentsSide after = step.Ops[0].ContentsAfter!;
        string to = UndoDoor.FullPath(Folder, after.Zip);
        string from = UndoDoor.FullPath(Folder, step.Ops[1].From!);
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsZipPlaceCases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        foreach (JsonNode? row in cases)
        {
            string? isAt = row!["zipIsAt"]!.AsArray().SingleOrDefault()?.GetValue<string>();
            string kept = Path.Combine(_root, "elsewhere.zip");
            foreach (string place in new[] { to, from, kept })
            {
                if (!File.Exists(place)) continue;
                string wanted = isAt switch { "to" => to, "from" => from, _ => kept };
                if (place != wanted) File.Move(place, wanted);
                break;
            }
            string found = UndoReplaceContents.ZipPlaceNow(step, after.Zip, after.Identity, Folder);
            bool isRead = UndoHeldByZip.IdentityAnswer(Folder, found, after.Identity) == UndoHeldByAnswer.Available;
            string? expected = row["place"]?.GetValue<string>();
            Assert.Equal(expected is not null, isRead);
            if (expected is not null) Assert.Equal(expected == "to" ? after.Zip : step.Ops[1].From, found);
        }
    }

    // MARK: - The window's own part, read as text

    private static string Sidebar() =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));

    /// <summary>The archived row's Restore is grey for all its pane's is: a section with no course too (ruling 213 number 1), and materials that cannot be copied first (#1257).</summary>
    [Fact]
    public void TheArchivedRowsMenuGreysRestoreAsItsPaneDoes()
    {
        Assert.Matches(@"restoreItem\.IsEnabled = !RenameHolds\(SubjectMenuRules\.Row\.Archived, item\.CourseCode\)\s*&& !RestoreWaits\(item\.CourseCode\)\s*&& MaterialsHolds\.OnRestoring\(item, Workspace\.Courses\) == MaterialsHold\.None\s*&& !CourseActivity\.ASectionWithoutItsCourse\(item, Workspace\.Courses\)\);", Sidebar());
    }

    /// <summary>Both restores show the earlier restore's sheet, Try Again its default and Done its other button, and Try Again restores again (ruling 211 number 22).</summary>
    [Fact]
    public void AnEarlierRestoresLeftoversHaveASheetWithTryAgainAndDone()
    {
        string sidebar = Sidebar();
        Assert.Matches(@"AskToTryAgainAfterAnEarlierRestore\(item\.CourseCode\)\s*&& !TheFolderMovedUnderThisConfirmation\(askedIn\)\)\s*await RestoreWholeCourse\(item\);", sidebar);
        Assert.Matches(@"AskToTryAgainAfterAnEarlierRestore\(item\.CourseCode\)\s*&& !TheFolderMovedUnderThisConfirmation\(askedIn\)\)\s*await RestoreFromTheArchive\(item\);", sidebar);
        Assert.Matches(@"EarlierRestoreNotTidiedTitle\(courseCode\),\s*RestoreWholeCourseWording\.EarlierRestoreNotTidied\(courseCode\),\s*RestoreWholeCourseWording\.DoneButton\);", sidebar);
        Assert.Matches(@"PrimaryButtonText = RestoreWholeCourseWording\.TryAgainButton,\s*CloseButtonText = closeButton,\s*DefaultButton = ContentDialogButton\.Primary,", sidebar);
    }

    /// <summary>What a restore kept is said with Show in File Explorer beside OK, by both restores (ruling 211 number 21).</summary>
    [Fact]
    public void WhatARestoreKeptIsSaidWithItsFolders()
    {
        string sidebar = Sidebar();
        Assert.Contains("folders.Add(Path.Combine(workingFolder, keptAt));", sidebar);
        Assert.Contains("kept, waitForTheSlot: true, setAsideFolders: folders);", sidebar);
        Assert.Contains("await SayWhatARestoreKept(restored, item.CourseCode, askedIn);", sidebar);
        Assert.Contains("if (back.Restored is { } restored) await SayWhatARestoreKept(restored, item.CourseCode, askedIn);", sidebar);
    }

    /// <summary>Ruling 217 numbers 2 and 3: each alert has its own title, waits for the window's one slot, and carries the folder its Show in File Explorer shows.</summary>
    [Fact]
    public void TheTwoMessagesOfARestoreFromArchivedCarryTheirFolder()
    {
        string sidebar = Sidebar();
        Assert.Contains("await SayWhatArchivedLeftOut(leftOut, section, back.CourseCode, askedIn);", sidebar);
        Assert.Matches(@"ShowError\(OneSectionRestoreWording\.FromArchivedTitle\(section, courseCode\), kept, waitForTheSlot: true,\s*setAsideFolders: new List<string> \{ Path\.Combine\(workingFolder, keptAt\) \}\);", sidebar);
        Assert.Contains("ShowError(RestoreWholeCourseWording.FolderInTheWayTitle(item.CourseCode), inTheWay.Message, waitForTheSlot: true, setAsideFolders: new List<string> { inTheWay.Folder });", sidebar);
        Assert.True(sidebar.IndexOf("catch (CourseRestorer.FolderInTheWayException inTheWay)", StringComparison.Ordinal)
            < sidebar.IndexOf("await ShowError(BackupProblemTitle.Restoring(item.CourseCode), error.Message, waitForTheSlot: true);", StringComparison.Ordinal));
    }
}

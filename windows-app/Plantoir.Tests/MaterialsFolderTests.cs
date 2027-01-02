using System.Security.AccessControl;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1257: the folder for a course's materials, where it is read and written,
/// how its row reads, and what the chooser refuses. The cases are
/// <c>app-rules.json</c> → <c>configurationRules.materialsFolderRow</c> (the
/// mac's <c>MaterialsFolderTests</c>).
/// </summary>
public sealed class MaterialsFolderTests : IDisposable
{
    private static readonly DateOnly Day = new(2027, 1, 2);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-materials-folder-");

    private string WorkingFolder => Path.Combine(_root, "Teaching");
    private string Elsewhere => Path.Combine(_root, "Elsewhere");
    private string ListFolder => Path.Combine(_root, "state", "undo");

    public MaterialsFolderTests()
    {
        Directory.CreateDirectory(Path.Combine(WorkingFolder, "courses"));
        Directory.CreateDirectory(Elsewhere);
        File.WriteAllText(Path.Combine(WorkingFolder, Workspace.MarkerLauncher), "");
    }

    public void Dispose()
    {
        foreach (string course in Directory.GetDirectories(Path.Combine(WorkingFolder, "courses"))) ReferenceLock.Unlock(course);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static JsonNode Contract => ContractLoader.LoadJson("app-rules.json")["configurationRules"]!["materialsFolderRow"]!;
    private static JsonNode Wording => ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!;

    private string OnThisDisk(string contractPath) =>
        contractPath.Replace("@WORKING_FOLDER@", WorkingFolder).Replace("@ELSEWHERE@", Elsewhere).Replace('/', Path.DirectorySeparatorChar);

    private string CourseDirectory(string code = "ICS3U")
    {
        string directory = Path.Combine(WorkingFolder, "courses", code);
        Directory.CreateDirectory(directory);
        string settings = Path.Combine(directory, "course_config.json");
        if (!File.Exists(settings)) File.WriteAllText(settings, "{\"course_code\":\"" + code + "\"}");
        return directory;
    }

    private static void Record(string courseDirectory, string? folder)
    {
        string file = MaterialsFolder.FilePath(courseDirectory);
        if (folder is null)
        {
            if (File.Exists(file)) File.Delete(file);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JsonObject { ["folder"] = folder }.ToJsonString());
    }

    private static Course CourseAt(string directory) =>
        new(Path.GetFileName(directory), directory, CourseConfiguration.Load(Path.Combine(directory, "course_config.json")));

    private UndoForThisProcess List() => new(ListFolder, null);

    private static UndoDoor Door(UndoForThisProcess list) => new(list.Journal, list.Maintainers, trail: list.Trail);

    private static JsonObject ReadRecord(string courseDirectory) =>
        JsonNode.Parse(File.ReadAllText(MaterialsFolder.FilePath(courseDirectory)))!.AsObject();

    // ---- Where it is -----------------------------------------------------------------

    [Fact]
    public void TheFileIsTheContracts()
    {
        string path = ContractLoader.LoadJson("file-formats.json")["handoutsFolder"]!["path"]!.ToString();
        Assert.Equal(path.Replace("<CODE>", "ICS3U").Replace('/', Path.DirectorySeparatorChar),
                     Path.GetRelativePath(WorkingFolder, MaterialsFolder.FilePath(CourseDirectory())));
    }

    [Fact]
    public void EveryLocationIsTheContracts()
    {
        JsonArray cases = Contract["locations"]!.AsArray();
        Assert.Equal(6, cases.Count);
        foreach (JsonNode? c in cases)
        {
            string directory = CourseDirectory(c!["course"]!.ToString());
            string? recorded = c["recorded"]?.ToString();
            Record(directory, recorded is not null && recorded.StartsWith('@') ? OnThisDisk(recorded) : recorded);
            MaterialsFolder.Location location = MaterialsFolder.LocationOf(directory);
            Assert.Equal(OnThisDisk(c["folder"]!.ToString()), location.Path);
            Assert.Equal((bool)c["isMissingWhenNotThere"]!, location.IsRecorded);
        }
    }

    [Fact]
    public void AFolderIsRecordedAsTheContractSays()
    {
        JsonArray cases = Contract["howARecordIsWritten"]!.AsArray();
        Assert.Equal(4, cases.Count);
        foreach (JsonNode? c in cases)
        {
            string recorded = c!["recorded"]!.ToString();
            Assert.Equal(recorded.StartsWith('@') ? OnThisDisk(recorded) : recorded,
                         MaterialsFolder.RecordFor(OnThisDisk(c["chosen"]!.ToString()), CourseDirectory()));
        }
    }

    // ---- The row -----------------------------------------------------------------------

    [Fact]
    public void EveryRowIsTheContracts()
    {
        JsonArray cases = Contract["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        string directory = CourseDirectory();
        foreach (JsonNode? c in cases)
        {
            string? recorded = c!["recorded"]?.ToString();
            bool driveIsAway = recorded?.StartsWith("@NO_DRIVE@") == true;
            if (recorded?.StartsWith('@') == true) recorded = OnThisDisk(recorded.Replace("@NO_DRIVE@", "Q:"));
            Record(directory, recorded);
            MaterialsFolder.Location location = MaterialsFolder.LocationOf(directory);
            MaterialsHold hold = MaterialsHolds.OnDisk(directory, _ => driveIsAway);
            DeployFolderRow.Trail usual = (bool)c["isThere"]! ? DeployFolderRow.Trail.Plain : DeployFolderRow.Trail.Questioned;

            DeployFolderRow row = MaterialsFolder.Row(location, usual, hold, "ICS3U");

            string says = c["says"]!.ToString();
            Assert.Equal(c["trail"]!.ToString() == "questioned" ? DeployFolderRow.Trail.Questioned : DeployFolderRow.Trail.Plain, row.Shown);
            Assert.Equal(says == "materialsFolderCaption" ? null : Wording[says]!.ToString().Replace("{CODE}", "ICS3U"), row.Line);
        }
    }

    [Fact]
    public void EveryWordOfTheRowIsTheContracts()
    {
        var mine = new Dictionary<string, string>
        {
            ["materialsFolderLabel"] = CourseSettingsWording.MaterialsFolderLabel,
            ["materialsFolderCaption"] = CourseSettingsWording.MaterialsFolderCaption,
            ["materialsFolderGone"] = CourseSettingsWording.MaterialsFolderGone,
            ["materialsFolderDriveAway"] = CourseSettingsWording.MaterialsFolderDriveAwayTemplate,
            ["materialsFolderHasTheCourses"] = CourseSettingsWording.MaterialsFolderHasTheCoursesTemplate,
            ["materialsFolderInsideACourse"] = CourseSettingsWording.MaterialsFolderInsideACourse,
            ["materialsFolderHoldsTheCourses"] = CourseSettingsWording.MaterialsFolderHoldsTheCourses,
        };
        var theirs = Wording.AsObject().Where(pair => pair.Key.StartsWith("materialsFolder") && pair.Key != "materialsFolderWhen").ToList();
        Assert.Equal(mine.Count, theirs.Count);
        foreach (var (key, said) in theirs) Assert.Equal(said!.ToString(), mine[key]);
    }

    /// <summary>A default no assistant has made yet is never drawn as missing, whatever the disk says of it.</summary>
    [Fact]
    public void AFullPathOfAnotherComputersIsAskedForAgain()
    {
        var another = new MaterialsFolder.Location(@"\Users\teacher\Handouts", IsRecorded: true);
        Assert.Equal(CourseSettingsWording.MaterialsFolderGone,
                     MaterialsFolder.Row(another, DeployFolderRow.Trail.None, MaterialsHold.None, "ICS3U").Line);
        var never = MaterialsFolder.DefaultLocation(CourseDirectory());
        Assert.Null(MaterialsFolder.Row(never, DeployFolderRow.Trail.Questioned, MaterialsHold.None, "ICS3U").Line);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void TheRowIsThereWithAnAssistantOrWithAFolderRecorded(bool installed, bool recorded, bool shown)
    {
        string directory = CourseDirectory();
        Record(directory, recorded ? "ICS3U Materials" : null);
        Assert.Equal(shown, MaterialsFolder.RowIsShown(MaterialsFolder.LocationOf(directory), installed));
    }

    // ---- What keeps the course from being copied -------------------------------------------

    [Theory]
    [InlineData("ICS3U Materials", MaterialsHold.None)]
    [InlineData("courses/Shared", MaterialsHold.None)]
    [InlineData("courses/ICS3U/Handouts", MaterialsHold.None)]
    [InlineData("courses", MaterialsHold.HoldsTheCourses)]
    [InlineData("courses/_backups", MaterialsHold.HoldsTheCourses)]
    public void AFolderAroundTheCoursesHoldsThem(string folder, MaterialsHold expected)
    {
        string directory = CourseDirectory();
        Record(directory, folder);
        Assert.Equal(expected, MaterialsHolds.OnDisk(directory, _ => false));
    }

    [Fact]
    public void TheWorkingFolderAndOneItIsInHoldTheCourses()
    {
        string directory = CourseDirectory();
        foreach (string folder in new[] { WorkingFolder, WorkingFolder + Path.DirectorySeparatorChar, _root, Path.GetPathRoot(_root)! })
        {
            Record(directory, folder);
            Assert.Equal(MaterialsHold.HoldsTheCourses, MaterialsHolds.OnDisk(directory, _ => false));
        }
        Record(directory, Elsewhere);
        Assert.Equal(MaterialsHold.None, MaterialsHolds.OnDisk(directory, _ => false));
        Assert.Equal(MaterialsHold.DriveIsNotConnected, MaterialsHolds.OnDisk(directory, _ => true));
    }

    [Fact]
    public async Task TheLastLookIsWhatIsSaidUntilTheNext()
    {
        string directory = CourseDirectory();
        var hold = MaterialsHold.DriveIsNotConnected;
        var looks = new DiskLooks<MaterialsHold>(_ => hold, whenItCannotBeAsked: MaterialsHold.None);
        Assert.Equal(MaterialsHold.None, MaterialsHolds.Of(directory, looks));
        await looks.Look(directory);
        Assert.Equal(MaterialsHold.DriveIsNotConnected, MaterialsHolds.Of(directory, looks));
        hold = MaterialsHold.None;
        Assert.Equal(MaterialsHold.DriveIsNotConnected, MaterialsHolds.Of(directory, looks));
        await looks.Look(directory);
        Assert.Equal(MaterialsHold.None, MaterialsHolds.Of(directory, looks));
    }

    // ---- What is greyed, and why ------------------------------------------------------------

    private static JsonNode GreyedWords => ContractLoader.LoadJson("course-management.json")["backups"]!["materials"]!["wording"]!["greyed"]!;

    [Fact]
    public void TheReasonsInPlaceAreTheContracts()
    {
        foreach (var (hold, key) in new[] { (MaterialsHold.DriveIsNotConnected, "driveIsNotConnected"), (MaterialsHold.HoldsTheCourses, "holdsTheCourses") })
        {
            Assert.Equal(GreyedWords["removeButton"]![key]!.ToString().Replace("{CODE}", "ICS3U"), MaterialsHolds.RemoveButtonHelp(hold, "ICS3U"));
            Assert.Equal(GreyedWords["restoreLine"]![key]!.ToString().Replace("{CODE}", "ICS3U"), MaterialsHolds.RestoreLine(hold, "ICS3U"));
        }
        Assert.Equal(2, GreyedWords["removeButton"]!.AsObject().Count);
        Assert.Equal(2, GreyedWords["restoreLine"]!.AsObject().Count);
        Assert.Null(MaterialsHolds.RemoveButtonHelp(MaterialsHold.None, "ICS3U"));
        Assert.Null(MaterialsHolds.RestoreLine(MaterialsHold.None, "ICS3U"));
    }

    [Fact]
    public async Task ARestoreWaitsOnlyForTheMaterialsOfTheCourseItReplaces()
    {
        Course there = CourseAt(CourseDirectory());
        var looks = new DiskLooks<MaterialsHold>(_ => MaterialsHold.DriveIsNotConnected, whenItCannotBeAsked: MaterialsHold.None);
        var kept = new DiskLooks<bool>(path => path.EndsWith("kept.zip", StringComparison.Ordinal), whenItCannotBeAsked: false);
        await looks.Look(there.DirectoryPath);
        await kept.Look("kept.zip");
        MaterialsHold On(string code, int? section, string zip) =>
            MaterialsHolds.OnRestoring(new ArchivedItem(code, section, default, zip), [there], looks, kept);
        Assert.Equal(MaterialsHold.DriveIsNotConnected, On("ICS3U", null, "a.zip"));
        Assert.Equal(MaterialsHold.DriveIsNotConnected, On("ics3u", null, "a.zip"));
        Assert.Equal(MaterialsHold.None, On("ICS3U", 1, "a.zip"));       // a section's archive holds no materials
        Assert.Equal(MaterialsHold.None, On("ICS4U", null, "a.zip"));    // nothing is replaced
        Assert.Equal(MaterialsHold.None, On("ICS3U", null, "kept.zip")); // it comes back beside the course
    }

    /// <summary>Every moment <c>greyed.whenItIsLookedAt</c> names that is not the row's own, and what hears the answer.</summary>
    [Fact]
    public void TheMaterialsAreLookedAtWhenTheContractSaysAndTheWindowHearsIt()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string window = File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs"));
        Assert.Equal(2, window.Split("MaterialsHolds.LookAtAll(Workspace.Courses, Workspace.ArchivedItems);").Length - 1);   // in front; a drive
        Assert.Contains("MaterialsHolds.LookAtAll(Courses, ArchivedItems);", File.ReadAllText(Path.Combine(app, "ViewModels", "WorkspaceViewModel.cs")));
        foreach (string heard in new[] { "Looks", "ReferenceArchives" })
            foreach (string hearer in new[] { "ActivityChanged", "RestorePaneChanged" })
            {
                Assert.Contains($"MaterialsHolds.{heard}.Changed += {hearer};", window);
                Assert.Contains($"MaterialsHolds.{heard}.Changed -= {hearer};", window);
            }
    }

    // ---- The chooser -------------------------------------------------------------------------

    [Fact]
    public void TheChooserRefusesAFolderInTheCoursesAndOneThatHoldsThem()
    {
        string inside = Wording["materialsFolderInsideACourse"]!.ToString(), holds = Wording["materialsFolderHoldsTheCourses"]!.ToString();
        string course = CourseDirectory();
        Assert.Equal(inside, MaterialsFolder.ChoiceProblem(course, WorkingFolder));
        Assert.Equal(inside, MaterialsFolder.ChoiceProblem(Path.Combine(WorkingFolder, "COURSES"), WorkingFolder));
        Assert.Equal(holds, MaterialsFolder.ChoiceProblem(WorkingFolder, WorkingFolder));
        Assert.Equal(holds, MaterialsFolder.ChoiceProblem(_root, WorkingFolder));
        Assert.Null(MaterialsFolder.ChoiceProblem(Elsewhere, WorkingFolder));
        Assert.Null(MaterialsFolder.ChoiceProblem(Directory.CreateDirectory(Path.Combine(WorkingFolder, "courses 2")).FullName, WorkingFolder));
    }

    [Fact]
    public void TheChooserOpensBesideTheFolderInUseOrInTheWorkingFolder()
    {
        string directory = CourseDirectory();
        Assert.Equal(WorkingFolder, MaterialsFolder.StartingFolder(directory));
        Record(directory, Path.Combine(Elsewhere, "Handouts"));
        Assert.Equal(Elsewhere, MaterialsFolder.StartingFolder(directory));
        Record(directory, Path.Combine(_root, "gone", "Handouts"));
        Assert.Equal(WorkingFolder, MaterialsFolder.StartingFolder(directory));
    }

    // ---- Choosing one --------------------------------------------------------------------------

    [Fact]
    public void AChoiceIsOneStepOfSaveCourseSettingsAndKeepsTheOtherKeys()
    {
        string directory = CourseDirectory();
        string file = MaterialsFolder.FilePath(directory);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{\"folder\":\"ICS3U Materials\",\"teacherSaid\":\"in the usual folder\",\"recorded\":\"2026-09-01\",\"kept\":[1]}");
        string chosen = Directory.CreateDirectory(Path.Combine(WorkingFolder, "Paper", "ICS3U")).FullName;
        UndoForThisProcess list = List();

        Assert.IsType<SettingWriteResult.Saved>(MaterialsFolder.Choose(chosen, CourseAt(directory), Day, list, Door(list)));

        JsonObject record = ReadRecord(directory);
        Assert.Equal("Paper/ICS3U", (string?)record["folder"]);
        Assert.Equal("2027-01-02", (string?)record["recorded"]);
        Assert.False(record.ContainsKey("teacherSaid"));
        Assert.Equal("[1]", record["kept"]!.ToJsonString());
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder))["step"]!.AsObject();
        Assert.Equal("saveCourseSettings", (string?)step["action"]!["key"]);
        Assert.Equal("course", (string?)step["holds"]);

        // The folder in use chosen again is no change, and no step.
        MaterialsFolder.Choose(chosen, CourseAt(directory), Day.AddDays(1), list, Door(list));
        Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal("2027-01-02", (string?)ReadRecord(directory)["recorded"]);
    }

    /// <summary>The course was removed while the chooser was open: nothing brings a nearly empty one back.</summary>
    [Fact]
    public void AChoiceForACourseThatHasGoneWritesNothing()
    {
        string directory = CourseDirectory();
        Course course = CourseAt(directory);
        Directory.Delete(directory, recursive: true);
        UndoForThisProcess list = List();
        Assert.IsType<SettingWriteResult.NotWritten>(MaterialsFolder.Choose(Elsewhere, course, Day, list, Door(list)));
        Assert.False(Directory.Exists(directory));
    }

    // ---- A course kept for reference (ruling 383) ----------------------------------------------

    [Fact]
    public void WhatIsNeverLockedIsTheContractsList()
    {
        foreach (JsonNode? entry in ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["frozen"]!["neverLocked"]!.AsArray())
        {
            string name = entry!["name"]!.ToString();
            Assert.True(ReferenceLock.IsNeverLockedFile(name) || ReferenceLock.NeverLockedFolders.Contains(name), $"{name} would be locked");
        }
    }

    [Fact]
    public void AFolderCanBeChosenForALockedCourseWhoseRecordAnEarlierVersionLocked()
    {
        string directory = CourseDirectory();
        string page = Path.Combine(directory, "Page.md");
        File.WriteAllText(page, "x");
        Record(directory, "ICS3U Materials");
        ReferenceLock.Lock(directory);
        string file = MaterialsFolder.FilePath(directory);
        Assert.True(ReferenceLock.IsLocked(page));
        Assert.False(ReferenceLock.IsLocked(file), "the record is locked with the pages");
        // As an earlier version left it.
        var security = new FileInfo(file).GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(ReferenceLock.Account(), ReferenceLock.FileMask, AccessControlType.Deny));
        new FileInfo(file).SetAccessControl(security);
        Assert.True(ReferenceLock.IsLocked(file), "the fixture did not lock the record");
        UndoForThisProcess list = List();

        Assert.IsType<SettingWriteResult.Saved>(MaterialsFolder.Choose(Elsewhere, CourseAt(directory), Day, list, Door(list)));

        Assert.Equal(Elsewhere, (string?)ReadRecord(directory)["folder"]);
        Assert.False(ReferenceLock.IsLocked(file));
        Assert.True(ReferenceLock.IsLocked(page));
    }

    // ---- What a view cannot be built here to show ------------------------------------------------

    private static string App(params string[] path) => File.ReadAllText(Path.Combine(
        new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(path).ToArray())).Replace("\r\n", "\n");

    [Fact]
    public void BothPagesHaveTheOneRow()
    {
        string settings = App("Views", "CourseSettingsView.xaml.cs");
        int caption = settings.IndexOf("ExampleCaption(CourseSettingsWording.PrintingCaption)", StringComparison.Ordinal);
        int row = settings.IndexOf("new MaterialsFolderView(", StringComparison.Ordinal);
        Assert.True(caption >= 0 && row > caption, "the row is not at the end of Printing");
        Assert.DoesNotContain("Form.Children.Add", settings[(row + 1)..settings.IndexOf("\n    }\n", row, StringComparison.Ordinal)]);
        Assert.Contains("new MaterialsFolderView(", App("Views", "ReferenceSummaryView.cs"));
    }
}

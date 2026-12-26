using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// A page that comes into a course takes that course's form of Curriculum
/// connection (#1070, ruling 234.1): every row of <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.pagesThatComeIn.cases</c>, on real files,
/// through the door the app uses, then Undo and Redo, twice. The course, what
/// it held before and what came in are compared to the byte.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PagesThatComeInTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Code = "ICS3U";
    private const int Section = 2;
    private const string PublishedPages = ".publish_state/section2.published-pages/Day 1.md";
    private const string Listed = "Words.\n\n## Curriculum connection\n\n![[D2.2]]\n";
    private const string Folded = "Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[D2.2]]\n";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-pages-come-in-");

    /// <summary>The working folder in use: each row has one of its own.</summary>
    private string _folder = "";

    // ---- Computed properties ---------------------------------------------------------

    private static JsonArray Cases =>
        ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["pagesThatComeIn"]!["cases"]!.AsArray();

    private string Courses => Path.Combine(_folder, "courses");

    private string Course => Path.Combine(Courses, Code);

    /// <summary>Beside the working folder, never in it, as in the app.</summary>
    private string ListFolder => Path.Combine(_root, "state", Path.GetFileName(_folder), "undo");

    private string HeldPlace => Path.Combine(_folder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));

    // ---- Initializer -----------------------------------------------------------------

    public PagesThatComeInTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the course ---------------------------------------------------------

    private static string InFolder(string folder, string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

    private static void Write(string folder, IReadOnlyDictionary<string, byte[]> files)
    {
        foreach ((string path, byte[] bytes) in files)
        {
            string full = InFolder(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Every file of a folder, each as its bytes spelled in letters.</summary>
    private static SortedDictionary<string, string> Files(string folder)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return found;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file).Replace('\\', '/')] = Convert.ToBase64String(File.ReadAllBytes(file));
        return found;
    }

    private static byte[] Settings(string? form, IEnumerable<string> classFolders, params int[] sections)
    {
        var settings = new JObject
        {
            ["course_code"] = Code, ["section_numbers"] = new JArray(sections),
            ["per_section_folders"] = new JArray(classFolders.ToArray()),
        };
        if (form is not null) settings["curriculum_connections"] = form;
        return Bytes(settings.ToString());
    }

    private Course TheCourse() => new(Code, Course, CourseConfiguration.Load(Path.Combine(Course, "course_config.json")));

    private UndoForThisProcess List() => new(ListFolder, _ => { });

    private List<string> HeldZips() => Directory.Exists(HeldPlace) ? Directory.EnumerateFiles(HeldPlace, "*.zip").ToList() : [];

    private void NewFolder(string name)
    {
        _folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "");
    }

    /// <summary>
    /// The course as it is now, with what a restore of Section 2 must leave
    /// alone: a page the sections share, in the form the course does not have.
    /// </summary>
    private void WriteTheCourse(string? form, IReadOnlyList<string> classFolders, bool withTheSection)
    {
        if (Directory.Exists(Course)) Directory.Delete(Course, recursive: true);
        var files = new Dictionary<string, byte[]>
        {
            ["course_config.json"] = Settings(form, classFolders, withTheSection ? new[] { 1, Section } : new[] { 1 }),
            ["section1/index.md"] = Bytes("Section 1.\n"),
            ["Concepts/Loops.md"] = Bytes(form == "folded" ? Listed : Folded),
        };
        if (withTheSection) files["section2/Written Since.md"] = Bytes("Written since.\n");
        Write(Course, files);
    }

    /// <summary>A backup of the course that holds these pages, in the other form's course, with a file of Section 2's outside its folder.</summary>
    private BackupItem ABackup(string? form, IReadOnlyList<string> classFolders, IReadOnlyDictionary<string, byte[]> pages)
    {
        string source = Path.Combine(_folder, "source", Code);
        Write(source, new Dictionary<string, byte[]>(pages)
        {
            ["course_config.json"] = Settings(form == "folded" ? "listed" : "folded", classFolders, 1, Section),
            ["section1/index.md"] = Bytes("Section 1.\n"),
            ["Concepts/Loops.md"] = Bytes(form == "folded" ? Listed : Folded),
            [PublishedPages] = Bytes("from the backup\n"),
        });
        string backups = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(backups);
        string zip = Path.Combine(backups, Code + "_2026-12-01_12-00-00.zip");
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return new BackupItem(Code, DateTime.Now, zip);
    }

    /// <summary>Section 2 with these pages, archived by Remove Section on a list of its own.</summary>
    private ArchivedItem AnArchive(IReadOnlyList<string> classFolders, IReadOnlyDictionary<string, byte[]> pages)
    {
        Write(Course, new Dictionary<string, byte[]>(pages) { ["course_config.json"] = Settings(null, classFolders, 1, Section) });
        string archive = CourseArchiver.ArchiveAndRemoveSection(TheCourse(), Section, Courses,
            new UndoForThisProcess(ListFolder + "-removal", _ => { }));
        return Assert.Single(Workspace.FindArchivedItems(_folder),
            item => string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The door a row names, on this list. Restore from Backup… and the assistant's window are two doors of one row.</summary>
    private void ComeInBy(string door, BackupItem? backup, ArchivedItem? archive, UndoForThisProcess list, CourseRestorer.SectionSwapHooks? hooks = null)
    {
        Func<UndoListForARestore> theList = () => new UndoListForARestore(list.Journal, list.Trail, UndoDoor.FinishWait);
        switch (door)
        {
            case "menu":
                string copy = CourseArchiver.SafetyCopyBeforeRestoring(TheCourse(), Courses);
                CourseRestorer.RestoreSectionFromTheMenu(Section, backup!, Courses, theList, hooks, safetyArchive: copy, undo: list);
                break;
            case "assistant":
                CourseRestorer.RestoreSectionSayingWhatWasKept(Section, backup!, Courses, theList, hooks, asOneStep: true, undo: list);
                break;
            case "archivedSectionPutBackOverTheOneThere" when hooks is not null:
                CourseRestorer.RestoreOverTheSectionThere(archive!, Section, TheCourse(), Courses, list, theArchiveOffThisThread: false, hooks).GetAwaiter().GetResult();
                break;
            case "archivedSectionPutBack":
            case "archivedSectionPutBackOverTheOneThere":
                CourseRestorer.Restore(archive!, Courses, [TheCourse()], list);
                break;
            default:
                throw new InvalidOperationException("a door this test does not know: " + door);
        }
    }

    // ---- Tests: a section ----------------------------------------------------------------

    /// <summary>
    /// Every row of a section that comes back, by each of its doors: its pages
    /// are the contract's, nothing else in the course is changed, the backup
    /// or archive is not written, and Undo and Redo, twice, give back exactly
    /// what was there and exactly what came in.
    /// </summary>
    [Fact]
    public void EveryRowOfASectionThatComesBack()
    {
        int run = 0;
        foreach (JsonNode? one in Cases)
        {
            string name = one!["name"]!.ToString(), rowsDoor = one["door"]!.ToString();
            if (rowsDoor == "copiedPage") continue;
            foreach (string door in rowsDoor == "oneSectionRestored" ? new[] { "menu", "assistant" } : new[] { rowsDoor })
            {
                run++;
                string label = name + ", " + door;
                NewFolder("Row " + run);
                string? form = one["setting"]?.ToString();
                var classFolders = new List<string>();
                foreach (JsonNode? folder in one["classFolders"]!.AsArray()) classFolders.Add(folder!.ToString());
                Dictionary<string, byte[]> arrives = PagesOf(one, "arrives");

                bool isFromABackup = rowsDoor == "oneSectionRestored";
                BackupItem? backup = isFromABackup ? ABackup(form, classFolders, arrives) : null;
                ArchivedItem? archive = isFromABackup ? null : AnArchive(classFolders, arrives);
                WriteTheCourse(form, classFolders, withTheSection: rowsDoor != "archivedSectionPutBack");
                string zip = backup?.FilePath ?? archive!.FilePath;
                byte[] zipBefore = File.ReadAllBytes(zip);
                SortedDictionary<string, string> before = Files(Course);
                UndoForThisProcess list = List();

                ComeInBy(door, backup, archive, list);

                SortedDictionary<string, string> after = Files(Course);
                var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach ((string page, byte[] bytes) in PagesOf(one, "after"))
                    expected[page["section2/".Length..]] = Convert.ToBase64String(bytes);
                Assert.True(expected.SequenceEqual(Files(Path.Combine(Course, "section2"))), label + ": the section is not the contract's");
                foreach (string untouched in new[] { "section1/index.md", "Concepts/Loops.md" })
                    Assert.True(before[untouched] == after[untouched], $"{label}: {untouched} was changed");
                if (door == "menu") Assert.Equal("from the backup\n", File.ReadAllText(InFolder(Course, PublishedPages)));
                if (isFromABackup) Assert.True(zipBefore.SequenceEqual(File.ReadAllBytes(zip)), label + ": the backup was written");

                for (int time = 1; time <= 2; time++)
                {
                    Assert.True(list.Door().Undo().Kind == UndoOutcomeKind.Undone, $"{label}: Undo {time}");
                    AssertSameCourse(before, label + ", undone");
                    Assert.True(zipBefore.SequenceEqual(File.ReadAllBytes(zip)), $"{label}: Undo {time} did not leave the zip in its place as it was");
                    Assert.True(list.Door().Redo().Kind == UndoOutcomeKind.Redone, $"{label}: Redo {time}");
                    AssertSameCourse(after, label + ", redone");
                }
            }
        }
        Assert.True(run >= 9, $"only {run} were run");
    }

    /// <summary>Every file of the course, less the folder Undo may leave empty; the settings by what they say, since a removal and an arrival each write them.</summary>
    private void AssertSameCourse(SortedDictionary<string, string> expected, string label)
    {
        SortedDictionary<string, string> found = Files(Course);
        Assert.True(expected.Keys.SequenceEqual(found.Keys), $"{label}: {string.Join(", ", found.Keys)}");
        foreach ((string path, string bytes) in expected)
        {
            if (path == "course_config.json")
                Assert.True(JToken.DeepEquals(SettingsIn(bytes), SettingsIn(found[path])), label + ": the settings");
            else Assert.True(bytes == found[path], $"{label}: {path}");
        }
    }

    private static JObject SettingsIn(string spelled) => JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(spelled)));

    private static Dictionary<string, byte[]> PagesOf(JsonNode row, string key)
    {
        var notUtf8 = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? page in row["notUTF8"]?.AsArray() ?? new JsonArray()) notUtf8.Add(page!.ToString());
        var pages = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string page, JsonNode? text) in row[key]!.AsObject())
            pages[page] = (notUtf8.Contains(page) ? Encoding.Latin1 : Encoding.UTF8).GetBytes(text!.ToString());
        return pages;
    }

    /// <summary>
    /// Redo of the menu's restore reads a zip of what came in only when a page
    /// took the course's form; else the step names the backup, as it always has,
    /// and holds nothing.
    /// </summary>
    [Theory]
    [InlineData("listed", true)]
    [InlineData("folded", false)]
    public void TheStepNamesTheBackupWhenNothingWasRewritten(string arrivesAs, bool isRewritten)
    {
        NewFolder("Menu");
        BackupItem backup = ABackup("folded", ["All Classes"],
            new Dictionary<string, byte[]> { ["section2/Labs/Lab Stations.md"] = Bytes(arrivesAs == "listed" ? Listed : Folded) });
        WriteTheCourse("folded", ["All Classes"], withTheSection: true);
        ComeInBy("menu", backup, null, List());

        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder))["step"]!.AsObject();
        string after = step["ops"]![0]!["after"]!["zip"]!.ToString();
        if (isRewritten) Assert.Equal(after, CourseArchiver.RelativeTo(_folder, Assert.Single(HeldZips())));
        else
        {
            Assert.Equal(CourseArchiver.RelativeTo(_folder, backup.FilePath), after);
            Assert.Empty(HeldZips());
        }
    }

    /// <summary>The same of an archived section put back in its empty place: held by its archive alone when nothing was rewritten.</summary>
    [Theory]
    [InlineData("listed", 2)]
    [InlineData("folded", 1)]
    public void AnArchiveHoldsItsSectionAloneWhenNothingWasRewritten(string arrivesAs, int zipsHeld)
    {
        NewFolder("Archived");
        ArchivedItem archive = AnArchive(["All Classes"],
            new Dictionary<string, byte[]> { ["section2/Labs/Lab Stations.md"] = Bytes(arrivesAs == "listed" ? Listed : Folded) });
        WriteTheCourse("folded", ["All Classes"], withTheSection: false);
        int heldByTheRemoval = HeldZips().Count;
        ComeInBy("archivedSectionPutBack", null, archive, List());
        Assert.Equal(heldByTheRemoval + zipsHeld, HeldZips().Count);
        Assert.Equal(Folded, File.ReadAllText(InFolder(Course, "section2/Labs/Lab Stations.md")));
    }

    /// <summary>A restore that cannot make its step leaves no zip of what would have come in.</summary>
    [Theory]
    [InlineData("menu")]
    [InlineData("assistant")]
    [InlineData("archivedSectionPutBackOverTheOneThere")]
    [InlineData("archivedSectionPutBack")]
    public void ARestoreThatIsRefusedLeavesNoZipHeld(string door)
    {
        NewFolder("Refused");
        var pages = new Dictionary<string, byte[]> { ["section2/Labs/Lab Stations.md"] = Bytes(Listed) };
        bool isArchived = door.StartsWith("archived", StringComparison.Ordinal);
        BackupItem? backup = isArchived ? null : ABackup("folded", ["All Classes"], pages);
        ArchivedItem? archive = isArchived ? AnArchive(["All Classes"], pages) : null;
        WriteTheCourse("folded", ["All Classes"], withTheSection: door != "archivedSectionPutBack");
        SortedDictionary<string, string> before = Files(Course);
        Directory.CreateDirectory(Path.GetDirectoryName(ListFolder)!);
        File.WriteAllText(ListFolder, "a file where the list's folder goes");
        Assert.Throws<UndoStepRefusedException>(() => ComeInBy(door, backup, archive, List()));
        Assert.Equal(before, Files(Course));
        Assert.Empty(HeldZips());
    }

    /// <summary>Plantoir killed at every moment of a restore that rewrites: the course as it was, or as the restore leaves it with its Undo offered.</summary>
    [Theory]
    [InlineData("menu")]
    [InlineData("assistant")]
    [InlineData("archivedSectionPutBackOverTheOneThere")]
    public void AKillAtEveryMomentIsAllOrNone(string door)
    {
        NewFolder("Killed");
        var pages = new Dictionary<string, byte[]>
        {
            ["section2/Labs/Lab Stations.md"] = Bytes(Listed), ["section2/index.md"] = Bytes("Words.\n"), ["section2/A.md"] = Bytes(Listed),
            ["section2/B.md"] = Bytes("B.\n"), ["section2/C.md"] = Bytes("C.\n"), ["section2/D.md"] = Bytes("D.\n"), ["section2/E.md"] = Bytes("E.\n"),
        };
        bool isArchived = door == "archivedSectionPutBackOverTheOneThere";
        BackupItem? backup = isArchived ? null : ABackup("folded", ["All Classes"], pages);
        ArchivedItem? archive = isArchived ? AnArchive(["All Classes"], pages) : null;
        WriteTheCourse("folded", ["All Classes"], withTheSection: true);
        SectionRestoreStepKills.AKillAtEveryMomentIsAllOrNone(_root, _folder, ListFolder, plannedPages: 0,
            hooks => ComeInBy(door, backup, archive, List(), hooks), () => new Dictionary<string, string>(Files(Course)), HeldPlace);
    }

    /// <summary>
    /// The same of an archived section put back in its empty place. Stopped
    /// with every part made, the step is finished later: its Undo and Redo then
    /// need the zip it is held by, which the stopped restore must have left.
    /// </summary>
    [Theory]
    [InlineData("afterBegin", false)]
    [InlineData("beforeApplied", true)]
    public void AnArchivedSectionStoppedMidStepIsAllOrNone(string point, bool isRestored)
    {
        NewFolder("Stopped");
        ArchivedItem archive = AnArchive(["All Classes"], new Dictionary<string, byte[]> { ["section2/Labs/Lab Stations.md"] = Bytes(Listed) });
        WriteTheCourse("folded", ["All Classes"], withTheSection: false);
        SortedDictionary<string, string> before = Files(Course);
        UndoForThisProcess list = List();
        var stopping = new UndoDoor(list.Journal, list.Maintainers, seams: new UndoSeams { StopsHere = (at, _) => at == point }, trail: list.Trail);

        Assert.Throws<UndoStepStoppedByATestException>(() => CourseRestorer.Restore(archive, Courses, [TheCourse()], list, stopping));
        var door = new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail);
        door.JudgeAtOnce(list.Journal.Read().Folded.Highest);
        // As the door prunes: recovery first, in the same hold.
        list.Journal.WithLock(door.RecoverThenPrune);

        Assert.Equal(!isRestored, File.Exists(archive.FilePath));
        Assert.Equal(isRestored ? 2 : 0, HeldZips().Count);
        if (!isRestored)
        {
            AssertSameCourse(before, "stopped at the begin");
            return;
        }
        SortedDictionary<string, string> after = Files(Course);
        Assert.Equal(Folded, File.ReadAllText(InFolder(Course, "section2/Labs/Lab Stations.md")));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        AssertSameCourse(before, "undone");
        Assert.True(File.Exists(archive.FilePath), "Undo did not put the archive back in Archived");
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        AssertSameCourse(after, "redone");
    }

    // ---- Tests: a copied page --------------------------------------------------------------

    /// <summary>
    /// Every row of a copied page: under its settings the page is the
    /// contract's, the page it was copied from is as it was, Undo takes the
    /// copy away and Redo brings back the same bytes.
    /// </summary>
    [Fact]
    public void EveryRowOfACopiedPage()
    {
        int run = 0;
        foreach (JsonNode? one in Cases)
        {
            if (one!["door"]!.ToString() != "copiedPage") continue;
            run++;
            string name = one["name"]!.ToString();
            NewFolder("Copy " + run);
            (string page, JsonNode? arrives) = Assert.Single(one["arrives"]!.AsObject());
            string into = page.Split('/')[0], expected = one["after"]![page]!.ToString();
            Course source = ACopyCourse("ICS3U-2025", into, null, one["classFolders"]!.AsArray());
            Course destination = ACopyCourse(Code, into, one["setting"]?.ToString(), one["classFolders"]!.AsArray());
            string from = InFolder(source.DirectoryPath, page), to = InFolder(destination.DirectoryPath, page);
            File.WriteAllBytes(from, Bytes(arrives!.ToString()));

            UndoForThisProcess list = List();
            var request = new CoursePageCopy.Request(source, destination, page, into, false);
            CoursePageCopy.Outcome outcome = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request,
                new CoursePageCopy.Session(_ => "B.zip"), null, list, list.Door());

            Assert.True(outcome.PagesCreated.Count == 1, $"{name}: not copied: {string.Join(", ", outcome.Skipped)}");
            byte[] copied = File.ReadAllBytes(to);
            string text = Encoding.UTF8.GetString(copied);
            Assert.True(text.EndsWith(expected, StringComparison.Ordinal), $"{name}\nexpected:\n{expected}\nwritten:\n{text}");
            Assert.True(text[..^expected.Length].TrimEnd().EndsWith("---", StringComparison.Ordinal), $"{name}: more than its settings stands above it:\n{text}");
            Assert.Equal(arrives.ToString(), File.ReadAllText(from));

            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.False(File.Exists(to), name + ": Undo left the copy");
            Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
            Assert.True(copied.SequenceEqual(File.ReadAllBytes(to)), name + ": Redo brought back another page");
        }
        Assert.True(run >= 4, $"only {run} were run");
    }

    private Course ACopyCourse(string folderName, string sharedFolder, string? form, JsonArray classFolders)
    {
        string folder = Path.Combine(Courses, folderName);
        Directory.CreateDirectory(Path.Combine(folder, sharedFolder));
        var settings = new JObject
        {
            ["course_code"] = folderName, ["section_numbers"] = new JArray(1), ["shared_folders"] = new JArray(sharedFolder),
            ["per_section_folders"] = new JArray(classFolders.Select(name => name!.ToString()).ToArray()),
        };
        if (form is not null) settings["curriculum_connections"] = form;
        string file = Path.Combine(folder, "course_config.json");
        File.WriteAllText(file, settings.ToString());
        return new Course(folderName, folder, CourseConfiguration.Load(file));
    }
}

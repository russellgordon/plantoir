using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1002, rulings 23 and 79 (<c>referenceCourses.groups.archived</c>): Archived
/// shows a removed group holding its courses, and Restore on it brings the
/// group and every course back as one Undo step, or changes nothing.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ArchivedGroupTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "ICS3U-2025";
    private const string Second = "ICS4U-2025";
    private const string GroupName = "From colleagues";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-archived-group-");
    private int _folders;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["groups"]!["archived"]!;
    private string TrailPath => Path.Combine(_root, "trail.log");

    // ---- Initializer ---------------------------------------------------------------

    public ArchivedGroupTests()
    {
        CourseActivity.Reset();
        ReferenceStaging.ForgetEveryClaimForTesting();
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    private (string Courses, UndoForThisProcess List) ANewFolder()
    {
        string folder = Path.Combine(_root, "wf" + ++_folders);
        Directory.CreateDirectory(Path.Combine(folder, "courses", ".internal"));
        return (Path.Combine(folder, "courses"), new UndoForThisProcess(Path.Combine(_root, "state" + _folders, "undo"), null));
    }

    private static string WorkingFolderOf(string courses) => Path.GetDirectoryName(courses)!;

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    private static Course CourseAt(string folder) =>
        new(Path.GetFileName(folder), folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));

    private static string Page(string courses, string folder) => Path.Combine(courses, folder, "section1", "index.md");

    private static void WriteCourse(string courses, string folderName, string code, int? year)
    {
        string folder = Path.Combine(courses, folderName);
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        string stored = year is int known ? ", \"reference_school_year\": " + known : "";
        File.WriteAllText(Path.Combine(folder, "course_config.json"),
            $"{{\"course_code\": \"{code}\", \"section_numbers\": [1], \"num_sections\": 1, \"kept_for_reference\": true{stored}}}");
        File.WriteAllText(Page(courses, folderName), $"# {folderName}\n");
        ReferenceLock.Lock(folder);
    }

    private static void WriteCoursesOf(string courses, JsonNode given)
    {
        foreach (JsonNode? course in given.AsArray())
            WriteCourse(courses, course!["folder"]!.ToString(), course["code"]!.ToString(), course["year"]?.GetValue<int>());
    }

    private static ReferenceShelf.Arrangement Arrangement(string courses) => ReferenceShelfStore.Read(courses).Arrangement;

    /// <summary>What the sidebar's Archived shows for the folder as it is on the disk.</summary>
    private static List<ArchivedShelf.Row> Rows(string courses) =>
        ArchivedShelf.Rows(Workspace.FindArchivedItems(WorkingFolderOf(courses)), Arrangement(courses).ArchivedGroups);

    private static ArchivedShelf.Group TheGroup(string courses) => Assert.Single(Rows(courses).OfType<ArchivedShelf.Group>());

    private static void Remove(string courses, string groupName, UndoForThisProcess list)
    {
        ReferenceShelf.MadeGroup group = Arrangement(courses).Groups.Single(one => one.Name == groupName);
        var leaving = new List<Course>();
        foreach (string folder in ReferenceShelfStore.FoldersInGroup(group.Id, courses)) leaving.Add(CourseAt(Path.Combine(courses, folder)));
        Assert.Null(CourseArchiver.RemoveReferenceGroup(group.Id, leaving, courses, list).Refusal);
    }

    /// <summary>A folder with a group of two courses, removed: Archived holds it.</summary>
    private (string Courses, UndoForThisProcess List) TwoInArchived()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        WriteCourse(courses, First, "ICS3U", 2025);
        WriteCourse(courses, Second, "ICS4U", 2025);
        File.WriteAllText(ReferenceShelfStore.FilePath(courses),
            $"{{\"version\": 1, \"groups\": [{{\"id\": \"g-1\", \"name\": \"{GroupName}\"}}], \"placements\": {{\"{First}\": \"g-1\", \"{Second}\": \"g-1\"}}}}");
        Remove(courses, GroupName, list);
        return (courses, list);
    }

    private static void AssertBothAreInArchived(string courses)
    {
        Assert.False(Directory.Exists(Path.Combine(courses, First)));
        Assert.False(Directory.Exists(Path.Combine(courses, Second)));
        ArchivedShelf.Group group = TheGroup(courses);
        Assert.Equal(GroupName, group.Title);
        Assert.Equal([First, Second], group.Items.Select(item => item.CourseCode).Order(StringComparer.Ordinal));
        Assert.Empty(Arrangement(courses).Groups);
    }

    private static void AssertBothAreBackAndLocked(string courses)
    {
        Assert.Empty(Rows(courses));
        ReferenceShelf.Arrangement now = Arrangement(courses);
        Assert.Equal(new ReferenceShelf.MadeGroup("g-1", GroupName), Assert.Single(now.Groups));
        Assert.Empty(now.ArchivedGroups);
        foreach (string folder in new[] { First, Second })
        {
            Assert.Equal("g-1", now.Placements[folder]);
            Assert.Equal($"# {folder}\n", File.ReadAllText(Page(courses, folder)));
            Assert.True(ReferenceLock.IsLocked(Page(courses, folder)), folder + " is not locked");
        }
    }

    private static void AssertNothingIsLeftBehind(string courses)
    {
        Assert.DoesNotContain(Directory.GetDirectories(courses), folder => ReferenceStaging.IsStagingName(Path.GetFileName(folder)));
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        Assert.True(!Directory.Exists(restoring) || Directory.GetFileSystemEntries(restoring).Length == 0, "a staging folder is left");
        Assert.Empty(CourseActivity.UndoHoldsNow(null));
    }

    // ---- What Archived shows ---------------------------------------------------------

    [Fact]
    public void EveryShownCaseIsDrawnAsTheContractSays()
    {
        JsonArray cases = Rules["shownCases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            var items = new List<ArchivedItem>();
            var groups = new Dictionary<string, ReferenceShelf.MadeGroup>();
            static string FileNameOf(string folder, int? section) => folder + (section is int number ? "-section" + number : "") + "_2026-12-23_070000.zip";
            foreach (JsonNode? archive in theCase["archives"]!.AsArray())
            {
                string folder = archive!["folder"]!.ToString();
                int? section = archive["section"]?.GetValue<int>();
                items.Add(new ArchivedItem(folder, section, new DateTime(2026, 12, 23, 7, 0, 0), Path.Combine("_backups", folder, FileNameOf(folder, section))));
            }
            foreach ((string folder, JsonNode? entry) in theCase["archivedGroups"]!.AsObject())
                groups[FileNameOf(folder, null)] = new ReferenceShelf.MadeGroup(entry!["id"]!.ToString(), entry["name"]!.ToString());

            static string Spelled(ArchivedItem item) => item.CourseCode + (item.SectionNumber is int number ? " section " + number : "");
            var shown = new JsonArray();
            foreach (ArchivedShelf.Row row in ArchivedShelf.Rows(items, groups))
            {
                if (row is ArchivedShelf.Group group)
                {
                    var holds = new JsonArray();
                    foreach (ArchivedItem item in group.Items) holds.Add(Spelled(item));
                    shown.Add(new JsonObject { ["id"] = group.Id, ["title"] = group.Title, ["holds"] = holds });
                }
                else shown.Add(Spelled(((ArchivedShelf.Single)row).Item));
            }
            Assert.True(JsonNode.DeepEquals(theCase["expect"], shown), $"{name}: {shown.ToJsonString()}");
        }
        Assert.True(cases.Count >= 4);
    }

    /// <summary>A group holds whole courses: a section's archive is never drawn inside one, whatever the file says of it.</summary>
    [Fact]
    public void ASectionsArchiveIsNeverInAGroup()
    {
        var section = new ArchivedItem(First, 1, DateTime.Now, Path.Combine("_backups", First, "one.zip"));
        var groups = new Dictionary<string, ReferenceShelf.MadeGroup> { ["one.zip"] = new("g-1", GroupName) };
        Assert.Equal(new ArchivedShelf.Single(section), Assert.Single(ArchivedShelf.Rows([section], groups)));
    }

    /// <summary>#1002 d: an archive as Remove makes it says which sections its course holds.</summary>
    [Fact]
    public async Task ACourseInTheGroupOpensOnItsSections()
    {
        (string courses, _) = TwoInArchived();
        ArchivedItem item = TheGroup(courses).Items[0];
        var sections = new ArchivedCourseSections();
        Assert.True(await sections.ReadWhenOpened(item));
        Assert.Equal(new[] { 1 }, sections.Of(item));
    }

    [Fact]
    public void ASelectedGroupIsReadBackAndNamesItsRow()
    {
        (string courses, _) = TwoInArchived();
        SidebarSelection? selection = SidebarSelection.Parse(new SidebarSelection.ArchivedGroup("g-1").Serialized);
        Assert.Equal(new SidebarSelection.ArchivedGroup("g-1"), selection);
        Assert.Equal(GroupName, ArchivedShelf.Named(selection, Rows(courses))?.Title);
        Assert.Null(ArchivedShelf.Named(new SidebarSelection.ArchivedGroup("g-2"), Rows(courses)));
        Assert.Null(ArchivedShelf.Named(new SidebarSelection.ReferenceGroup("g-1"), Rows(courses)));
    }

    /// <summary>In a window that remembers no fold, the shelf's groups are open and a group in Archived is folded.</summary>
    [Fact]
    public void AGroupInArchivedIsFoldedUntilTheTeacherOpensIt()
    {
        Assert.False(ArchivedShelf.IsOpenUntilFolded(ArchivedShelf.FoldKey("g-1")));
        Assert.True(ArchivedShelf.IsOpenUntilFolded(ReferenceGroupActions.FoldKey(new ReferenceShelf.Place.Made("g-1"))));
        Assert.True(ArchivedShelf.IsOpenUntilFolded("ICS3U"));
    }

    /// <summary>Restore is grey while any one course's own Restore waits, and while the groups cannot be changed.</summary>
    [Fact]
    public void RestoreWaitsForEveryCourseAndForGroupsThatCanBeChanged()
    {
        (string courses, _) = TwoInArchived();
        ArchivedShelf.Group group = TheGroup(courses);
        ReferenceShelf.Reading shelf = ReferenceShelfStore.Read(courses);
        Assert.False(ArchivedShelf.RestoreWaits(group, shelf, _ => false));
        foreach (string code in new[] { First, Second })
            Assert.True(ArchivedShelf.RestoreWaits(group, shelf, item => item.CourseCode == code), code);
        ReferenceShelf.Reading newer = ReferenceShelf.Read("{\"version\": 99}"u8.ToArray());
        Assert.Equal(ReferenceShelf.ReadingKind.Newer, newer.Kind);
        Assert.True(ArchivedShelf.RestoreWaits(group, newer, _ => false));
    }

    // ---- Restore ---------------------------------------------------------------------

    [Fact]
    public void EveryRestoreCaseHolds()
    {
        JsonArray cases = Rules["restoreCases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            (string courses, UndoForThisProcess list) = ANewFolder();
            WriteCoursesOf(courses, theCase["courses"]!);
            File.WriteAllBytes(ReferenceShelfStore.FilePath(courses), Encoding.UTF8.GetBytes(theCase["file"]!.ToJsonString()));
            Remove(courses, theCase["remove"]!.ToString(), list);
            foreach (JsonNode? alone in theCase["restoredAlone"]!.AsArray())
            {
                ArchivedItem item = Workspace.FindArchivedItems(WorkingFolderOf(courses)).Single(one => one.CourseCode == alone!.ToString());
                CourseRestorer.RestoreAReferenceCourse(item, courses, list, door: null);
            }
            WriteCoursesOf(courses, theCase["arrives"]!);

            CourseRestorer.RestoreGroup(TheGroup(courses), courses, list);

            Assert.True(Rows(courses).Count == 0, name + ": something is left in Archived");
            ReferenceShelf.Arrangement now = Arrangement(courses);
            Assert.Equal(theCase["expectGroupNames"]!.AsArray().Select(one => one!.ToString()), now.Groups.Select(group => group.Name));
            var today = new DateOnly(2026, 12, 27);
            List<Course> there = Workspace.DiscoverCourses(WorkingFolderOf(courses)).ToList();
            var titles = new JsonObject();
            foreach (ReferenceShelf.Group group in ReferenceShelf.GroupsOf(ReferenceGroupActions.EntriesOf(there, today), now))
            {
                foreach (string folder in group.FolderNames) titles[folder] = group.Title;
            }
            var expected = theCase["expectGroups"]!.AsObject();
            Assert.True(expected.Count == titles.Count && expected.All(pair => titles[pair.Key]?.ToString() == pair.Value!.ToString()), $"{name}: {titles.ToJsonString()}");
            foreach ((string folder, JsonNode? shown) in theCase["expectShownAs"]?.AsObject() ?? new JsonObject())
                Assert.Equal(shown!.ToString(), ReferenceCourse.ShownCode(there.Single(course => course.Code == folder)));
            AssertNothingIsLeftBehind(courses);
        }
        Assert.True(cases.Count >= 3);
    }

    [Fact]
    public void TheGroupComesBackInOneStepAndUndoAndRedoMoveAllOfIt()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        AssertBothAreInArchived(courses);

        CourseRestorer.RestoreGroup(TheGroup(courses), courses, list);

        AssertBothAreBackAndLocked(courses);
        AssertNothingIsLeftBehind(courses);
        foreach (string folder in new[] { First, Second }) Assert.Contains($"({folder}) from Archived, {folder}_", Trail(), StringComparison.Ordinal);
        List<JsonNode> steps = WindowsActionsOnTheMacFixture.AppliedBegins(list.Folder).Select(begin => (JsonNode)begin["step"]!).ToList();
        Assert.Equal(2, steps.Count);   // Remove Group, and this
        Assert.Equal("restoreFromArchive", (string)steps[1]["action"]!["key"]!);
        Assert.Null(steps[1]["course"]);
        Assert.Null(steps[1]["holds"]);
        // Each archive leaves its place before the folder it holds is made; the rest is the shelf's file.
        List<JsonNode> ops = steps[1]["ops"]!.AsArray().Select(op => op!).ToList();
        List<JsonNode> ofTheShelf = ops.Where(op => (string)op["kind"]! == "editJSON").ToList();
        Assert.NotEmpty(ofTheShelf);
        Assert.All(ofTheShelf, op => Assert.Equal("courses/.internal/reference-shelf.json", (string)op["path"]!));
        Assert.Equal(["move", "move", "createTree", "createTree"], ops.Select(op => (string)op["kind"]!).Where(kind => kind != "editJSON"));

        long seq = list.Journal.Offer(list.Journal.Read().Folded).Head!.Seq;
        Assert.Equal(UndoOutcomeKind.Undone, UndoLeaseTaking.Move(list, backward: true, seq).Kind);
        AssertBothAreInArchived(courses);
        Assert.Equal(UndoOutcomeKind.Redone, UndoLeaseTaking.Move(list, backward: false, seq).Kind);
        AssertBothAreBackAndLocked(courses);
        AssertNothingIsLeftBehind(courses);
    }

    /// <summary>Its Undo takes both courses out and its Redo brings both back, so neither goes ahead while either is at work.</summary>
    [Theory]
    [InlineData(First)]
    [InlineData(Second)]
    public void UndoAndRedoWaitWhileACourseOfTheGroupIsHeld(string code)
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        CourseRestorer.RestoreGroup(TheGroup(courses), courses, list);
        long seq = list.Journal.Offer(list.Journal.Read().Folded).Head!.Seq;
        foreach (bool backward in new[] { true, false })
        {
            using (CourseActivity.BeginCopy(WorkingFolderOf(courses), code))
                Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, UndoLeaseTaking.Move(list, backward, seq).Kind);
            Assert.Equal(backward ? UndoOutcomeKind.Undone : UndoOutcomeKind.Redone, UndoLeaseTaking.Move(list, backward, seq).Kind);
        }
        AssertBothAreBackAndLocked(courses);
    }

    /// <summary>One archive that cannot be opened: neither course comes back, and the failure is that course's.</summary>
    [Fact]
    public void AFailureOnOneArchiveLeavesEverythingAsItWas()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        ArchivedShelf.Group group = TheGroup(courses);
        // The last of them, so the first is unpacked already.
        ArchivedItem last = group.Items[^1];
        File.WriteAllText(last.FilePath, "not a zip");
        byte[] shelf = File.ReadAllBytes(ReferenceShelfStore.FilePath(courses));

        var refused = Assert.Throws<CourseRestorer.GroupNotRestoredException>(() => CourseRestorer.RestoreGroup(group, courses, list));

        Assert.Equal(last.CourseCode, refused.Name);
        Assert.IsAssignableFrom<CourseRestorer.RestoreException>(refused.InnerException);
        AssertBothAreInArchived(courses);
        Assert.Equal(shelf, File.ReadAllBytes(ReferenceShelfStore.FilePath(courses)));
        Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(list.Folder));
        AssertNothingIsLeftBehind(courses);
    }

    /// <summary>The shelf's file can no longer be changed: no course comes back without its group.</summary>
    [Fact]
    public void AShelfThatCannotBeChangedLeavesEveryCourseInArchived()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        ArchivedShelf.Group group = TheGroup(courses);
        File.WriteAllText(ReferenceShelfStore.FilePath(courses), "{ not JSON");

        var refused = Assert.Throws<CourseRestorer.GroupNotRestoredException>(() => CourseRestorer.RestoreGroup(group, courses, list));

        Assert.Equal(ReferenceGroupWording.CouldNotReadGroups, refused.Message);
        foreach (ArchivedItem item in group.Items)
        {
            Assert.True(File.Exists(item.FilePath));
            Assert.False(Directory.Exists(Path.Combine(courses, item.CourseCode)));
        }
        AssertNothingIsLeftBehind(courses);
    }

    /// <summary>A course of the group at work when Restore is pressed: refused in the one course's sentence with the group's name.</summary>
    [Fact]
    public void AnotherChangeUnderWayIsSaidWithTheGroupsName()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        ArchivedShelf.Group group = TheGroup(courses);
        using (CourseActivity.BeginCopy(WorkingFolderOf(courses), Second))
        {
            var refused = Assert.Throws<CourseRestorer.GroupNotRestoredException>(() => CourseRestorer.RestoreGroup(group, courses, list));
            Assert.Equal(GroupName, refused.Name);
            Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse(GroupName, listIsBusy: false)), refused.Message);
        }
        Assert.Contains(RefusedForAnotherChange.RestoreCourseTrailLine(GroupName, listIsBusy: false), Trail(), StringComparison.Ordinal);
        AssertBothAreInArchived(courses);
        AssertNothingIsLeftBehind(courses);
    }

    /// <summary>Work on the folder a course would come back in, which its own folder's hold does not cover: refused, with its line in the trail.</summary>
    [Fact]
    public void ARefusalOfOneCoursesFolderIsInTheTrail()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        ArchivedShelf.Group group = TheGroup(courses);
        WriteCourse(courses, First, "ICS3U", 2025);
        string next = First + " 2";
        using (CourseActivity.BeginPublish(WorkingFolderOf(courses), next, 1))
        {
            var refused = Assert.Throws<CourseRestorer.GroupNotRestoredException>(() => CourseRestorer.RestoreGroup(group, courses, list));
            Assert.Equal(First, refused.Name);
        }
        string archive = Path.GetFileName(group.Items.Single(item => item.CourseCode == First).FilePath);
        Assert.Contains("a whole-course restore from " + archive + " did not go ahead", Trail(), StringComparison.Ordinal);
        Assert.Equal(2, TheGroup(courses).Items.Count);
        Assert.False(Directory.Exists(Path.Combine(courses, next)));
        AssertNothingIsLeftBehind(courses);
    }

    /// <summary>Both are held from before the first archive is opened until the restore ends.</summary>
    [Fact]
    public void EveryCourseOfTheGroupIsHeldWhileTheArchivesAreOpened()
    {
        (string courses, UndoForThisProcess list) = TwoInArchived();
        int openedWithBothHeld = 0;
        CourseRestorer.WhileStaged = _ =>
        {
            if (new[] { First, Second }.All(code => CourseActivity.CourseIsBeingUndone(WorkingFolderOf(courses), code))) openedWithBothHeld++;
        };
        try { CourseRestorer.RestoreGroup(TheGroup(courses), courses, list); }
        finally { CourseRestorer.WhileStaged = null; }
        Assert.Equal(2, openedWithBothHeld);
        AssertNothingIsLeftBehind(courses);
    }

    // ---- The window, read as source ----------------------------------------------------

    /// <summary>The row's menu, the group's page and File ▸ Restore from Archive wait by one rule and run one act.</summary>
    [Fact]
    public void EveryDoorToRestoreReadsTheOneRule()
    {
        static string Source(params string[] parts) => System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])), @"\s+", " ");
        string pane = Source("Views", "SidebarPane.ArchivedGroups.cs"), window = Source("MainWindow.xaml.cs");
        Assert.Contains("restore.IsEnabled = !RestoreOfAnArchivedGroupWaits(group)", pane);
        Assert.Contains("|| RestoreOfAnArchivedGroupWaits(group)) return;", pane);
        Assert.Contains("bool groupEnabled = !Sidebar.RestoreOfAnArchivedGroupWaits(group);", window);
        Assert.Contains("\"Restore\", () => Sidebar.RestoreArchivedGroup(group), BackupDeleteWording.DeleteArchivesCommand(group.Items.Count),", window);
        Assert.Contains("(archivedGroup is not null && Sidebar.RestoreOfAnArchivedGroupWaits(archivedGroup))", Source("MainWindow.Menus.cs"));
        Assert.Contains("else if (ArchivedGroupNamed(row) is { } archivedGroup) RestoreArchivedGroup(archivedGroup);", Source("Views", "SidebarPane.Menus.cs"));
    }
}

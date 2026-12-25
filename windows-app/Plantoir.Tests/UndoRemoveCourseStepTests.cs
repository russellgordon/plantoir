using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S2 (the mac's u7-3, <c>UndoRemoveCourseStepTests.swift</c>): Remove
/// Course makes its archive first, then ONE step: the folder taken out as a
/// <c>removeTree</c> held by that archive, what the archive leaves out held
/// beside it (<c>leftOut</c>), and each deploy set for later as an
/// <c>external</c> op, all or none. The mac's shelf assertions are dropped
/// (Windows has no reference shelf: the mac's shelf assertions in its tests
/// 1, 2 and 6 are left out). Remove Section is the same step with the
/// settings' section list as an <c>editJSON</c> in it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRemoveCourseStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s2-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly FakeScheduler _scheduler;

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2],\n  \"deploy_target\" : \"netlify\"\n}\n";
    private static readonly byte[] GitObject = [0x78, 0x9c, 0x01, 0x02, 0x03, 0xff];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(Courses, "ICS3U");
    private string HeldPlace => Path.Combine(Courses, "_backups", ".plantoir-undo-held");
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRemoveCourseStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        Directory.CreateDirectory(Path.Combine(Place, "section1"));
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Place, "course_config.json"), Settings);
        File.WriteAllText(Path.Combine(Place, "section1", "index.md"), "# Section 1\n");
        Directory.CreateDirectory(Path.Combine(Place, ".git", "objects"));
        File.WriteAllBytes(Path.Combine(Place, ".git", "objects", "ab"), GitObject);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# stub");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scheduler.Dispose();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        CourseArchiver.WhileTheLeftOutZipIsWritten = null;
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private Course TheCourse() => ScheduledRun.ReadCourse(Folder, "ICS3U")!;

    private string Remove(UndoForThisProcess list, UndoDoor? door = null) => CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, list, door);

    private string RemoveSection(UndoForThisProcess list, int number = 1) => CourseArchiver.ArchiveAndRemoveSection(TheCourse(), number, Courses, list);

    private static UndoDoor Door(UndoForThisProcess list, string stopAt) =>
        new(list.Journal, list.Maintainers, seams: new UndoSeams { StopsHere = (at, _) => at == stopAt }, trail: list.Trail);

    private string SectionSettings() => File.ReadAllText(Path.Combine(Place, "course_config.json"));

    /// <summary>A pinned add-on's folder exactly as a pass makes it: the carried files and the marker.</summary>
    private string AnAddOnAsCarried()
    {
        ObsidianFigureAddOn addOn = ObsidianFigureAddOns.Pinned[0];
        string folder = Path.Combine(Place, ".obsidian", "plugins", addOn.Id);
        Directory.CreateDirectory(folder);
        foreach (CarriedFile file in addOn.Files)
            File.Copy(Path.Combine(ObsidianFigureAddOnsTests.VendorCarried, addOn.Id, file.Name), Path.Combine(folder, file.Name));
        File.WriteAllText(Path.Combine(folder, ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText(addOn.Version));
        return folder;
    }

    private static Dictionary<string, string> Snapshot(string folder)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(folder, file)] = Convert.ToHexString(File.ReadAllBytes(file));
        return files;
    }

    private string Scheduled(int section, DateTimeOffset? when = null)
    {
        string name = _scheduler.AddNew(Folder, "ICS3U", section, when ?? DateTimeOffset.Now.AddDays(3));
        string program = Path.Combine(Folder, "deploy.ps1");
        _scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
        return name;
    }

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    private static JsonObject TheRemoval(JsonObject step)
    {
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "removeTree") return op.AsObject();
        }
        throw new Xunit.Sdk.XunitException("no removeTree op in the step");
    }

    private List<string> HeldZips() =>
        Directory.Exists(HeldPlace) ? new List<string>(Directory.EnumerateFiles(HeldPlace, "*.zip")) : [];

    private bool CourseIsBackExactly() =>
        File.Exists(Path.Combine(Place, "section1", "index.md"))
        && File.ReadAllText(Path.Combine(Place, "course_config.json")) == Settings
        && File.Exists(Path.Combine(Place, ".git", "objects", "ab"))
        && File.ReadAllBytes(Path.Combine(Place, ".git", "objects", "ab")).AsSpan().SequenceEqual(GitObject);

    /// <summary>1. One step: the folder taken out held by its archive, .git held beside it, the deploy as an external op.</summary>
    [Fact]
    public void RemoveCourseIsOneStepHeldByItsArchive()
    {
        string one = Scheduled(1);

        string archive = Remove(List());

        Assert.True(File.Exists(archive), "the archive is made first and stays");
        Assert.False(Directory.Exists(Place));
        JsonObject step = TheStep();
        Assert.Equal("removeCourse", (string?)step["action"]!["key"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Equal("ICS3U", (string?)step["course"]);
        JsonObject removal = TheRemoval(step);
        Assert.Equal("courses/ICS3U", (string?)removal["path"]);
        Assert.Single(removal["blobs"]!.AsArray());
        JsonObject heldBy = removal["heldBy"]!.AsObject();
        Assert.Equal("courses/_backups/ICS3U/" + Path.GetFileName(archive), (string?)heldBy["zip"]);
        Assert.Equal("ICS3U", (string?)heldBy["inZip"]);
        Assert.StartsWith("courses/_backups/.plantoir-undo-held/", (string?)heldBy["leftOut"]!["zip"]);
        Assert.Single(HeldZips());
        var externals = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "external") externals.Add((string)op["target"]!);
        }
        Assert.Equal(new[] { "scheduledDeploy:" + one }, externals);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>2. Undo brings the course back exactly, .git included, and sets the deploy again; Redo removes it again.</summary>
    [Fact]
    public void UndoBringsTheCourseBackExactlyAndRedoRemovesItAgain()
    {
        string one = Scheduled(1);
        UndoForThisProcess list = List();
        string archive = Remove(list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(CourseIsBackExactly(), "Undo did not bring the course back exactly");
        Assert.True(_scheduler.Tasks.ContainsKey(one), "Undo did not set the deploy again");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.False(Directory.Exists(Place));
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        // #949 E3g (Round 37 number 11): listed again once the course is removed again.
        Assert.True(File.Exists(archive), "the archive is listed again after Redo");
    }

    /// <summary>#1002: removed, undone, and removed again from the course as read again: each removal names the deploy it turned off.</summary>
    [Fact]
    public void ARemovalAfterUndoNamesItsDeployAgain()
    {
        Scheduled(1);
        UndoForThisProcess list = List();
        var first = new List<int>();
        CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, list, deploysTurnedOff: first);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        var second = new List<int>();
        CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, list, deploysTurnedOff: second);

        Assert.Equal([1], first);
        Assert.Equal([1], second);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(CourseIsBackExactly());
    }

    /// <summary>3. The deploy is read before the zip and turned off only inside the step: one the scheduler will not let go refuses everything.</summary>
    [Fact]
    public void ADeployTheSchedulerWillNotLetGoRefusesTheWholeStep()
    {
        string one = Scheduled(1);
        _scheduler.RefusesToDelete.Add(one);

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => Remove(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [1]), refused.Message);
        Assert.True(CourseIsBackExactly(), "nothing is removed");
        Assert.True(_scheduler.Tasks.ContainsKey(one));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Empty(HeldZips());
        Assert.Single(Directory.EnumerateFiles(Path.Combine(Courses, "_backups", "ICS3U"), "*.zip"));
    }

    /// <summary>4. A course with nothing left out holds no leftOut zip, and nothing is put in the held place.</summary>
    [Fact]
    public void ACourseWithNothingLeftOutHoldsOnlyItsArchive()
    {
        Directory.Delete(Path.Combine(Place, ".git"), recursive: true);

        Remove(List());

        Assert.Null(TheRemoval(TheStep())["heldBy"]!["leftOut"]);
        Assert.Empty(HeldZips());
    }

    /// <summary>5. Undo is greyed (not available) once the archive is gone; the list keeps the step.</summary>
    [Fact]
    public void UndoIsNotAvailableOnceTheArchiveIsGone()
    {
        UndoForThisProcess list = List();
        string archive = Remove(list);
        File.Delete(archive);

        Assert.Equal(UndoOutcomeKind.NotAvailable, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place));
    }

    /// <summary>6. The held zip goes when its step leaves the list (a new change after the Undo drops the Redo).</summary>
    [Fact]
    public void TheHeldZipIsPrunedWhenTheStepLeavesTheList()
    {
        UndoForThisProcess list = List();
        Remove(list);
        string first = Assert.Single(HeldZips());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Remove(list);

        Assert.False(File.Exists(first), "the held zip of a step no longer on the list was kept");
        Assert.Single(HeldZips());
    }

    /// <summary>7. A deploy whose moment passed while the course was out is left apart; the course still comes back.</summary>
    [Fact]
    public void ADeployWhoseMomentPassedIsLeftApart()
    {
        DateTimeOffset moment = DateTimeOffset.Now.AddSeconds(1);
        string one = Scheduled(1, moment);
        UndoForThisProcess list = List();
        Remove(list);
        // The moment itself, by the clock the product reads, is what passes.
        SpinWait.SpinUntil(() => DateTimeOffset.Now > moment);

        UndoOutcome undone = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.True(CourseIsBackExactly());
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>8. A deploy that cannot be read refuses before the zip: nothing zipped, nothing removed.</summary>
    [Fact]
    public void ADeployThatCannotBeReadRefusesBeforeTheZip()
    {
        string bare = _scheduler.AddNew(Folder, "ICS3U", 2, DateTimeOffset.Now.AddDays(3));

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => Remove(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [2]), refused.Message);
        Assert.True(CourseIsBackExactly());
        Assert.True(_scheduler.Tasks.ContainsKey(bare));
        Assert.False(Directory.Exists(Path.Combine(Courses, "_backups", "ICS3U")), "a zip was made before the deploy was read");
    }

    /// <summary>9. Remove Section is one step: the section's folder held by its archive, the settings' section list, its own deploy alone.</summary>
    [Fact]
    public void RemoveSectionIsOneStepWithItsSettingsAndItsOwnDeploy()
    {
        Directory.CreateDirectory(Path.Combine(Place, "section1", ".git"));
        File.WriteAllBytes(Path.Combine(Place, "section1", ".git", "HEAD"), GitObject);
        string one = Scheduled(1);
        string two = Scheduled(2);

        string archive = RemoveSection(List());

        Assert.True(File.Exists(archive));
        Assert.False(Directory.Exists(Path.Combine(Place, "section1")));
        JsonObject step = TheStep();
        Assert.Equal("removeSection", (string?)step["action"]!["key"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Equal(1, (long?)step["section"]);
        JsonObject removal = TheRemoval(step);
        Assert.Equal("courses/ICS3U/section1", (string?)removal["path"]);
        Assert.Equal("section1", (string?)removal["heldBy"]!["inZip"]);
        Assert.NotNull(removal["heldBy"]!["leftOut"]);
        var named = new List<string>();
        var moves = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "external") named.Add((string)op["target"]!);
            // #949 E3g: the archive's own move from the held place back into Archived.
            else if ((string?)op["kind"] == "move") moves.Add((string)op["from"]! + " -> " + (string)op["to"]!);
            else if ((string?)op["kind"] != "removeTree" && !named.Contains((string)op["path"]!)) named.Add((string)op["path"]!);
        }
        Assert.Equal(new[] { "courses/ICS3U/course_config.json", "scheduledDeploy:" + one }, named);
        string archiveName = Path.GetFileName(archive);
        Assert.Equal(new[] { "courses/_backups/.plantoir-undo-held/" + archiveName + " -> courses/_backups/ICS3U/" + archiveName }, moves);
        Assert.Equal(new[] { 2 }, TheCourse().Configuration.SectionNumbers);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        Assert.True(_scheduler.Tasks.ContainsKey(two), "another section's deploy was touched");
    }

    /// <summary>10. Undo brings the section back exactly with the settings as they were and its deploy; Redo removes it again.</summary>
    [Fact]
    public void UndoBringsTheSectionBackWithItsSettingsAndRedoRemovesItAgain()
    {
        Directory.CreateDirectory(Path.Combine(Place, "section1", "node_modules"));
        File.WriteAllText(Path.Combine(Place, "section1", "node_modules", "kept.js"), "x");
        string one = Scheduled(1);
        var before = Snapshot(Path.Combine(Place, "section1"));
        UndoForThisProcess list = List();
        RemoveSection(list);
        string removedSettings = SectionSettings();

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(before, Snapshot(Path.Combine(Place, "section1")));
        Assert.Equal(new[] { 1, 2 }, TheCourse().Configuration.SectionNumbers);
        Assert.True(_scheduler.Tasks.ContainsKey(one));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.False(Directory.Exists(Path.Combine(Place, "section1")));
        Assert.Equal(removedSettings, SectionSettings());
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>11. A section's deploy the scheduler will not let go refuses the whole step: section, settings and held place as they were.</summary>
    [Fact]
    public void ASectionsDeployTheSchedulerWillNotLetGoRefusesTheWholeStep()
    {
        Directory.CreateDirectory(Path.Combine(Place, "section1", ".git"));
        string one = Scheduled(1);
        _scheduler.RefusesToDelete.Add(one);

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => RemoveSection(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [1]), refused.Message);
        Assert.True(File.Exists(Path.Combine(Place, "section1", "index.md")));
        Assert.Equal(Settings, SectionSettings());
        Assert.Equal(2, TheCourse().Configuration.SectionNumbers.Count);
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Empty(HeldZips());
    }

    /// <summary>12. A section's deploy that cannot be read refuses before the zip.</summary>
    [Fact]
    public void ASectionsDeployThatCannotBeReadRefusesBeforeTheZip()
    {
        _scheduler.AddNew(Folder, "ICS3U", 1, DateTimeOffset.Now.AddDays(3));

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => RemoveSection(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [1]), refused.Message);
        Assert.False(Directory.Exists(Path.Combine(Courses, "_backups", "ICS3U")), "a zip was made before the deploy was read");
    }

    /// <summary>13. An add-on exactly as carried is named in addOns, never held; one changed is held in leftOut; Undo brings both back.</summary>
    [Fact]
    public void AnAddOnAsCarriedIsNamedAndOneChangedIsHeld()
    {
        string carried = AnAddOnAsCarried();
        string changed = Path.Combine(Place, ".obsidian", "plugins", "changed-one");
        Directory.CreateDirectory(changed);
        File.WriteAllText(Path.Combine(changed, ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText("0.0.1"));
        File.WriteAllText(Path.Combine(changed, "main.js"), "// the teacher's own");
        var before = Snapshot(Place);
        UndoForThisProcess list = List();
        Remove(list);

        JsonObject heldBy = TheRemoval(TheStep())["heldBy"]!.AsObject();
        Assert.Equal(new[] { Path.GetFileName(carried) }, heldBy["addOns"]!.AsArray().Select(id => (string)id!).ToArray());
        using (ZipArchive held = ZipFile.OpenRead(Assert.Single(HeldZips())))
        {
            var entries = held.Entries.Select(entry => entry.FullName).ToList();
            Assert.DoesNotContain(entries, entry => entry.Contains("/" + Path.GetFileName(carried) + "/"));
            Assert.Contains(entries, entry => entry.EndsWith("changed-one/main.js"));
        }

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(before, Snapshot(Place));
    }

    /// <summary>14. Killed part way through the step: settled all or none, the deploy with the folder; the archive stays.</summary>
    [Theory]
    [InlineData("afterBegin", false)]
    [InlineData("beforeApplied", true)]
    public void AStepStoppedPartWayIsSettledAllOrNone(string point, bool removed)
    {
        string one = Scheduled(1);
        UndoForThisProcess list = List();

        Assert.ThrowsAny<UndoStepStoppedByATestException>(() => Remove(list, Door(list, point)));
        long seq = list.Journal.Read().Folded.Highest;
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(seq);

        Assert.Equal(removed, !Directory.Exists(Place));
        if (!removed)
        {
            Assert.True(CourseIsBackExactly());
            // S2b review L3: rolled back, the step is off the list.
            Assert.Equal(UndoOutcomeKind.NothingToUndo, list.Door().Undo().Kind);
        }
        Assert.Equal(!removed, _scheduler.Tasks.ContainsKey(one));
        // #949 E3g: settled back, the archive is listed once the list's prune follows recovery.
        list.Journal.WithLock(writer => list.Door().RecoverThenPrune(writer));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(Courses, "_backups", "ICS3U"), "*.zip"));
        Assert.Equal(new[] { Path.GetFileName(TheArchive()) }, ListedUnderArchived());
        if (removed)
        {
            // Settled as removed: its held zip is still there, so Undo brings the course back exactly.
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.True(CourseIsBackExactly());
        }
    }

    /// <summary>15. A held zip that cannot be written fails the removal as the archive's own failure does: nothing removed, no step, nothing held.</summary>
    [Fact]
    public void AHeldZipThatCannotBeWrittenFailsTheRemovalAsTheArchiveDoes()
    {
        Directory.CreateDirectory(Path.Combine(Courses, "_backups"));
        File.WriteAllText(HeldPlace, "not a folder");

        Assert.ThrowsAny<IOException>(() => Remove(List()));

        Assert.True(CourseIsBackExactly(), "nothing removed");
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.True(File.Exists(HeldPlace), "nothing held");
    }

    /// <summary>16. The held zip is a copy of the course while it is written, as the archive is: Undo and Quit wait for it.</summary>
    [Fact]
    public void TheHeldZipIsACopyUnderWayWhileItIsWritten()
    {
        bool aCopyWasUnderWay = false;
        CourseArchiver.WhileTheLeftOutZipIsWritten = () =>
        {
            foreach (UndoStepLease lease in CourseActivity.UndoHoldsNow(null))
            {
                if (lease.CourseCode == "ICS3U") aCopyWasUnderWay = true;
            }
        };

        Remove(List());

        Assert.True(aCopyWasUnderWay, "the held zip was written with no copy under way");
        Assert.Empty(CourseActivity.UndoHoldsNow(null));
    }

    /// <summary>17. Empty folders, in the course and inside .git, come back with Undo: the archive holds every folder's own entry, as the mac's zip -r does (review M1).</summary>
    [Fact]
    public void UndoBringsBackEmptyFolders()
    {
        Directory.CreateDirectory(Path.Combine(Place, "section1", "Media"));
        Directory.CreateDirectory(Path.Combine(Place, ".git", "refs", "tags"));
        UndoForThisProcess list = List();
        string archive = Remove(list);

        using (ZipArchive zip = ZipFile.OpenRead(archive))
            Assert.NotNull(zip.GetEntry("ICS3U/section1/Media/"));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(Directory.Exists(Path.Combine(Place, "section1", "Media")));
        Assert.True(Directory.Exists(Path.Combine(Place, ".git", "refs", "tags")));
        Assert.True(CourseIsBackExactly());
    }

    /// <summary>18. A removal refused before the step reaches the list (a link inside the course, #1055): nothing removed, nothing held.</summary>
    [Fact]
    public void ARemovalRefusedBeforeTheListLeavesNothingHeld()
    {
        string outside = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(outside);
        ReferenceFixtures.Junction(Path.Combine(Place, "section1", "linked"), outside);

        Assert.ThrowsAny<Exception>(() => Remove(List()));

        Assert.True(CourseIsBackExactly(), "nothing removed");
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Empty(HeldZips());
    }

    /// <summary>S2b review M1: another change holding the list refuses Remove Course with Round 27's sentence; nothing removed, the archive stays.</summary>
    [Fact]
    public void RemoveCourseRefusedForAnotherChangeSaysRound27sSentence()
    {
        UndoForThisProcess list = List();
        Exception refused;
        Directory.CreateDirectory(ListFolder);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refused = Assert.ThrowsAny<Exception>(() => Remove(list));

        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveCourse("ICS3U", listIsBusy: true)), refused.Message);
        Assert.True(CourseIsBackExactly(), "nothing is removed");
        Assert.Empty(HeldZips());
    }

    /// <summary>S2b review M1: the same for Remove Section, its settings untouched.</summary>
    [Fact]
    public void RemoveSectionRefusedForAnotherChangeSaysRound27sSentence()
    {
        string one = Scheduled(1);
        UndoForThisProcess list = List();
        Exception refused;
        Directory.CreateDirectory(ListFolder);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refused = Assert.ThrowsAny<Exception>(() => RemoveSection(list));

        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveSection(1, "ICS3U", listIsBusy: true)), refused.Message);
        Assert.True(File.Exists(Path.Combine(Place, "section1", "index.md")));
        Assert.Equal(Settings, SectionSettings());
        Assert.True(_scheduler.Tasks.ContainsKey(one), "the section's deploy was turned off though nothing was removed");
    }

    /// <summary>S2b review L3: Remove Section stopped part way is settled all or none, the section folder and its settings together.</summary>
    [Theory]
    [InlineData("afterBegin", false)]
    [InlineData("beforeApplied", true)]
    public void RemoveSectionStoppedPartWayIsSettledAllOrNone(string point, bool removed)
    {
        UndoForThisProcess list = List();

        Assert.ThrowsAny<UndoStepStoppedByATestException>(() =>
            CourseArchiver.ArchiveAndRemoveSection(TheCourse(), 1, Courses, list, Door(list, point)));
        long seq = list.Journal.Read().Folded.Highest;
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(seq);

        Assert.Equal(removed, !Directory.Exists(Path.Combine(Place, "section1")));
        Assert.Equal(removed, !TheCourse().Configuration.SectionNumbers.Contains(1));
    }

    /// <summary>S2b review L4: a setting changed outside a step after Remove Section is left as the teacher set it by Undo.</summary>
    [Fact]
    public void UndoOfRemoveSectionLeavesASettingChangedSince()
    {
        UndoForThisProcess list = List();
        RemoveSection(list);
        string changed = SectionSettings().Replace("\"netlify\"", "\"github\"");
        File.WriteAllText(Path.Combine(Place, "course_config.json"), changed);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Contains("\"github\"", SectionSettings());
        Assert.Contains(1, TheCourse().Configuration.SectionNumbers);
    }

    // ---- #949 E3g (Round 37 number 11): listed under Archived exactly while removed ----

    /// <summary>The archives the Archived list itself shows, by file name.</summary>
    private List<string> ListedUnderArchived()
    {
        var names = new List<string>();
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder)) names.Add(Path.GetFileName(item.FilePath));
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>The one archive this test's removal made, wherever it is now (Archived or the held place).</summary>
    private string TheArchive()
    {
        var found = new List<string>();
        string archived = Path.Combine(Courses, "_backups", "ICS3U");
        if (Directory.Exists(archived)) found.AddRange(Directory.EnumerateFiles(archived, "*.zip"));
        foreach (string held in HeldZips())
        {
            if (!held.EndsWith("-left-out.zip", StringComparison.Ordinal)) found.Add(held);
        }
        return Assert.Single(found);
    }

    private bool IsHeld(string archiveName) => File.Exists(Path.Combine(HeldPlace, archiveName));

    private static UndoTrashIdentity IdentityAt(string path) =>
        UndoFileIdentity.ReadingAt(path).Identity ?? throw new Xunit.Sdk.XunitException("no identity at " + path);

    /// <summary>E3g 1. Undo of Remove Course takes its archive off Archived into the held place; Redo lists that very file again, as often as asked.</summary>
    [Fact]
    public void UndoRemoveCourseTakesItsArchiveOffArchivedAndRedoListsItAgain()
    {
        UndoForThisProcess list = List();
        string archive = Remove(list);
        string name = Path.GetFileName(archive);
        Assert.Equal(new[] { name }, ListedUnderArchived());
        UndoTrashIdentity identity = IdentityAt(archive);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(CourseIsBackExactly());
        Assert.Empty(ListedUnderArchived());
        Assert.True(IsHeld(name), "kept out of sight for Redo");
        Assert.Equal(identity, IdentityAt(Path.Combine(HeldPlace, name)));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(new[] { name }, ListedUnderArchived());
        Assert.Equal(identity, IdentityAt(archive));
        Assert.False(IsHeld(name));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Empty(ListedUnderArchived());
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(new[] { name }, ListedUnderArchived());
    }

    /// <summary>E3g 2. The same for Remove Section.</summary>
    [Fact]
    public void UndoRemoveSectionTakesItsArchiveOffArchivedAndRedoListsItAgain()
    {
        UndoForThisProcess list = List();
        string archive = RemoveSection(list);
        string name = Path.GetFileName(archive);
        Assert.Equal(new[] { name }, ListedUnderArchived());

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(File.Exists(Path.Combine(Place, "section1", "index.md")));
        Assert.Empty(ListedUnderArchived());
        Assert.True(IsHeld(name));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal(new[] { name }, ListedUnderArchived());
        Assert.False(IsHeld(name));
    }

    /// <summary>E3g 3. An archive made earlier, by another removal of the same course, is not touched by an Undo of a later one.</summary>
    [Fact]
    public void AnEarlierRemovalsArchiveIsNotTouched()
    {
        UndoForThisProcess list = List();
        string earlier = RemoveSection(list);
        byte[] earlierBytes = File.ReadAllBytes(earlier);
        Remove(list);
        Assert.Equal(2, ListedUnderArchived().Count);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Equal(new[] { Path.GetFileName(earlier) }, ListedUnderArchived());
        Assert.Equal(earlierBytes, File.ReadAllBytes(earlier));
    }

    /// <summary>E3g 4. A removal refused before its step is written leaves its archive listed, nothing in the held place.</summary>
    [Fact]
    public void ARefusedRemovalLeavesItsArchiveListed()
    {
        string one = Scheduled(1);
        _scheduler.RefusesToDelete.Add(one);

        Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => Remove(List()));

        Assert.Equal(new[] { Path.GetFileName(TheArchive()) }, ListedUnderArchived());
        Assert.Empty(HeldZips());
    }

    /// <summary>E3g 5. The prune: while the step is on the list the held copy stays; once it leaves, the held copy goes and a listed archive stays.</summary>
    [Fact]
    public void ThePruneDeletesAHeldCopyOnlyOnceItsStepLeavesTheListAndKeepsAListedOne()
    {
        UndoForThisProcess list = List();
        string first = Path.GetFileName(Remove(list));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        list.Journal.WithLock(writer => list.Door().RecoverThenPrune(writer));
        Assert.True(IsHeld(first), "the held copy went while its step is on the list");

        string second = Path.GetFileName(Remove(list));

        Assert.False(IsHeld(first), "the held copy of a step no longer on the list was kept");
        Assert.Equal(new[] { second }, ListedUnderArchived());
    }

    /// <summary>E3g 6. Releasing what a standing removal holds keeps its archive in Archived: it is the teacher's.</summary>
    [Fact]
    public void ThePruneOfAStandingRemovalKeepsItsArchive()
    {
        UndoForThisProcess list = List();
        string archive = Remove(list);
        UndoStep step = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;

        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, Folder);

        Assert.True(File.Exists(archive), "the listed archive was deleted");
        Assert.Equal(new[] { Path.GetFileName(archive) }, ListedUnderArchived());
    }

    /// <summary>E3g 7. Remove Section stopped part way and settled each way: one copy listed, never two, never none.</summary>
    [Theory]
    [InlineData("afterBegin")]
    [InlineData("beforeApplied")]
    public void RemoveSectionStoppedPartWayLeavesOneArchiveListed(string point)
    {
        UndoForThisProcess list = List();
        Assert.ThrowsAny<UndoStepStoppedByATestException>(() =>
            CourseArchiver.ArchiveAndRemoveSection(TheCourse(), 1, Courses, list, Door(list, point)));
        long seq = list.Journal.Read().Folded.Highest;
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(seq);

        list.Journal.WithLock(writer => list.Door().RecoverThenPrune(writer));

        string name = Path.GetFileName(TheArchive());
        Assert.Equal(new[] { name }, ListedUnderArchived());
        Assert.False(IsHeld(name));
    }

    // ---- #949 E3g2: the prune knows a removal's archive ----------------------------

    /// <summary>The Archived list's item for this archive (Restore from Archive's input).</summary>
    private ArchivedItem ArchivedItemFor(string archive)
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
        {
            if (string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase)) return item;
        }
        throw new Xunit.Sdk.XunitException("the archive is not in the Archived list: " + archive);
    }

    private void RestoreFromArchive(string archive, UndoForThisProcess list)
    {
        var courses = new List<Course>();
        if (ScheduledRun.ReadCourse(Folder, "ICS3U") is { } course) courses.Add(course);
        CourseRestorer.Restore(ArchivedItemFor(archive), Courses, courses, list);
    }

    /// <summary>Another change on the same list: a second course, removed (it never touches ICS3U's archive).</summary>
    private void RemoveAnotherCourse(UndoForThisProcess list)
    {
        string other = Path.Combine(Courses, "ICS4U");
        Directory.CreateDirectory(Path.Combine(other, "section1"));
        File.WriteAllText(Path.Combine(other, "course_config.json"), Settings.Replace("ICS3U", "ICS4U", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(other, "section1", "index.md"), "# Other\n");
        CourseArchiver.ArchiveAndRemoveCourse(ScheduledRun.ReadCourse(Folder, "ICS4U")!, Courses, list);
    }

    private void Prune(UndoForThisProcess list) => list.Journal.WithLock(writer => list.Door().RecoverThenPrune(writer));

    /// <summary>E3g2 walk 1. Remove; Restore from Archive; Undo; another change (the restore is dropped); Undo twice: the undone removal's archive stays held, by content and identity, and Redo Remove Course works.</summary>
    [Fact]
    public void AnUndoneRemovalsArchiveOutlivesADroppedRestoreOfIt()
    {
        UndoForThisProcess list = List();
        string archive = Remove(list);
        string name = Path.GetFileName(archive);
        UndoTrashIdentity identity = IdentityAt(archive);
        RestoreFromArchive(archive, list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        RemoveAnotherCourse(list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(CourseIsBackExactly());
        Prune(list);

        Assert.True(IsHeld(name), "the prune deleted the archive an undone removal on the list names");
        Assert.Equal(identity, IdentityAt(Path.Combine(HeldPlace, name)));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.False(Directory.Exists(Place));
        Assert.Equal(name, ListedArchiveHoldsTheCourse());
    }

    /// <summary>E3g2 walk 2. A Remove Course rolled back; the course removed again; the first archive restored: the prune leaves the restore's held archive where its step needs it, and Undo Restore from Archive works.</summary>
    [Fact]
    public void ARolledBackRemovalsArchiveRestoredLaterStaysWithTheRestore()
    {
        UndoForThisProcess list = List();
        Assert.ThrowsAny<UndoStepStoppedByATestException>(() => Remove(list, Door(list, "afterBegin")));
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(list.Journal.Read().Folded.Highest);
        Prune(list);
        string first = Path.Combine(Courses, "_backups", "ICS3U", Assert.Single(ListedUnderArchived()));
        Assert.True(CourseIsBackExactly());
        Remove(list);
        RestoreFromArchive(first, list);
        string name = Path.GetFileName(first);
        Assert.True(IsHeld(name), "the restore holds its archive in the held place");
        Prune(list);

        Assert.True(IsHeld(name), "the prune moved the archive a restore on the list names back into Archived");
        Assert.DoesNotContain(name, ListedUnderArchived());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place));
        Assert.Contains(name, ListedUnderArchived());
    }

    /// <summary>E3g2: an archive a step ON THE LIST names is never put back, with no newer step said to name it: that half of the check alone.</summary>
    [Fact]
    public void AHeldArchiveAStepOnTheListNamesIsNotPutBack()
    {
        UndoForThisProcess list = List();
        string name = Path.GetFileName(Remove(list));
        UndoStep step = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(IsHeld(name), "the undone removal holds its archive");

        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, Folder, new HashSet<string>(StringComparer.Ordinal) { UndoHeldByZip.HeldPlace + "/" + name }, neverWhollyMade: true);
        Assert.True(IsHeld(name), "an archive a step on the list names was put back");
        Assert.DoesNotContain(name, ListedUnderArchived());

        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, Folder, neverWhollyMade: true);
        Assert.Contains(name, ListedUnderArchived());
    }

    /// <summary>E3g2's low (#949 D line lows 4). Walk 2, then the done restore leaves the list with the rolled-back removal still in the list's files: the restore's held archive goes for good with it (S1), never back under Archived beside the live course.</summary>
    [Fact]
    public void ARestoreLeavingTheListTakesItsArchiveEvenWithAnOlderRolledBackRemovalOfIt()
    {
        UndoForThisProcess list = List();
        Assert.ThrowsAny<UndoStepStoppedByATestException>(() => Remove(list, Door(list, "afterBegin")));
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(list.Journal.Read().Folded.Highest);
        Prune(list);
        string first = Path.Combine(Courses, "_backups", "ICS3U", Assert.Single(ListedUnderArchived()));
        string second = Path.GetFileName(Remove(list));
        RestoreFromArchive(first, list);
        string name = Path.GetFileName(first);
        Assert.True(IsHeld(name), "the restore holds its archive in the held place");

        list.Journal.WithLock(writer =>
        {
            writer.Append(new JsonObject { ["seq"] = writer.Folded.Highest, ["event"] = "cleared", ["reason"] = "changedSince" });
            list.Door().RecoverThenPrune(writer);
        });

        Assert.True(File.Exists(Path.Combine(Place, "section1", "index.md")), "the restored course is not live");
        Assert.False(IsHeld(name), "the restore's held archive was kept after its step left the list");
        Assert.DoesNotContain(name, ListedUnderArchived());
        Assert.Contains(second, ListedUnderArchived());
    }

    /// <summary>The listed archive holds the course as it was zipped: judged by content, never by presence.</summary>
    private string ListedArchiveHoldsTheCourse()
    {
        string name = Assert.Single(ListedUnderArchived());
        string path = Path.Combine(Courses, "_backups", "ICS3U", name);
        using ZipArchive zip = ZipFile.OpenRead(path);
        ZipArchiveEntry entry = zip.GetEntry("ICS3U/section1/index.md") ?? throw new Xunit.Sdk.XunitException("the listed archive does not hold the course");
        using var reader = new StreamReader(entry.Open());
        Assert.Equal("# Section 1\n", reader.ReadToEnd());
        return name;
    }

    /// <summary>E3g 8 (fix round, must-fail row 6). A removal refused after its archive was written and moved for the step, before the step began (another change holding the list): the archive is back in Archived, by content, and nothing of it is left in the held place.</summary>
    [Fact]
    public void ARemovalRefusedAfterItsArchiveWasWrittenPutsItBackInArchived()
    {
        UndoForThisProcess list = List();
        Directory.CreateDirectory(ListFolder);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            Assert.ThrowsAny<Exception>(() => Remove(list));

        string name = ListedArchiveHoldsTheCourse();
        Assert.False(IsHeld(name), "a copy of the archive was left in the held place");
        Assert.Empty(HeldZips());
    }

    /// <summary>E3g 9 (fix round). The same for a removal rolled back by recovery: the prune that follows puts that very archive back in Archived, by content, nothing held.</summary>
    [Fact]
    public void ARolledBackRemovalPutsItsArchiveBackInArchived()
    {
        UndoForThisProcess list = List();
        Assert.ThrowsAny<UndoStepStoppedByATestException>(() => Remove(list, Door(list, "afterBegin")));
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(list.Journal.Read().Folded.Highest);

        list.Journal.WithLock(writer => list.Door().RecoverThenPrune(writer));

        Assert.True(CourseIsBackExactly());
        string name = ListedArchiveHoldsTheCourse();
        Assert.False(IsHeld(name), "a copy of the archive was left in the held place");
        Assert.Empty(HeldZips());
    }
}

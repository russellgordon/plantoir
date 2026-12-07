using System.Diagnostics;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A one-section restore killed between staging and the end of the swap
/// (#911, invariant 2 of the brief): a SECOND PROCESS
/// (<c>windows-app/Plantoir.RestoreHarness</c>) runs the real
/// <see cref="CourseRestorer.RestoreSection"/>, announces each stopping point
/// on standard output and waits on standard input; the test waits for that
/// line (an event, never a sleep) and kills the whole process tree. After
/// the kill every original file of Section 2 is in the course or in the
/// staging folder with its bytes, the backup zip is untouched, and the next
/// open of the working folder (the same discovery calls
/// <c>WorkspaceViewModel.Reload</c> makes) deletes none of it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreKillTests : IDisposable
{
    private readonly SectionSwapFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>The harness's build output: built with the tests through a ProjectReference that takes none of its output.</summary>
    private static string HarnessPath()
    {
        string here = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);   // …\Plantoir.Tests\bin\<config>\net9.0
        string configuration = new DirectoryInfo(here).Parent!.Name;   // Debug or Release
        string windowsApp = Path.GetFullPath(Path.Combine(here, "..", "..", "..", ".."));
        string path = Path.Combine(windowsApp, "Plantoir.RestoreHarness", "bin", configuration, "net9.0", "Plantoir.RestoreHarness.dll");
        Assert.True(File.Exists(path), "the restore harness was not built at " + path);
        return path;
    }

    /// <summary>
    /// Every point a kill can fall: part way through the unpack, at
    /// <c>staged</c>, part way through setting aside, at <c>setAside</c>, part
    /// way through moving the backup's in (assistant: moves 5 and 6 of 7;
    /// menu: 7 and 10 of 11, the last the outside files), and part way
    /// through a way back that a REAL refusal started (<c>back:</c>, with
    /// the harness holding <c>zz notes\n.md</c> open without delete
    /// sharing, so the fourth move out fails).
    /// </summary>
    [Theory]
    [InlineData("unpack:2", "assistant")]
    [InlineData("staged", "assistant")]
    [InlineData("move:1", "assistant")]
    [InlineData("move:3", "assistant")]
    [InlineData("setAside", "assistant")]
    [InlineData("move:5", "assistant")]
    [InlineData("move:6", "assistant")]
    [InlineData("back:1", "assistant")]
    [InlineData("back:2", "assistant")]
    [InlineData("unpack:2", "menu")]
    [InlineData("staged", "menu")]
    [InlineData("move:1", "menu")]
    [InlineData("move:5", "menu")]
    [InlineData("setAside", "menu")]
    [InlineData("move:7", "menu")]
    [InlineData("move:10", "menu")]
    [InlineData("back:1", "menu")]
    [InlineData("back:2", "menu")]
    public void AKilledRestoreLeavesEveryOriginalInTheCourseOrTheStagingFolder(string point, string route)
    {
        // The menu's route (#911 step 3) also moves the section's files
        // outside its folder: two of them, one a folder, planted before the
        // backup and changed after, so move 5 is part way through those.
        bool menu = route == "menu";
        string[] outside = menu ? MenuOutsideFiles : Array.Empty<string>();
        foreach (string relative in outside) PlantOutside(relative, "backup");
        _fixture.Write("a.md", "a, backup");
        _fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day, backup");
        _fixture.Write(Path.Combine("zz notes", "n.md"), "n, backup");
        var backup = _fixture.BackUp();
        string zipBefore = SectionSwapFixture.Hash(backup.FilePath);
        _fixture.Write("a.md", "a, live");
        _fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day, live");
        _fixture.Write("made since.md", "made since, live");
        foreach (string relative in outside) PlantOutside(relative, "live");
        var originals = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(_fixture.Section2));
        var outsideOriginals = OutsideOriginals(outside);
        var outsideTheSectionBefore = SnapshotOutsideTheSection(outside);
        var sectionBefore = SectionSwapFixture.Snapshot(_fixture.Section2);

        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string argument in new[] { "exec", HarnessPath(), _fixture.CoursesDir, backup.FilePath, "ICS3U", "2", point, _fixture.TrailPath, route })
            start.ArgumentList.Add(argument);
        if (point.StartsWith("back:", StringComparison.Ordinal)) start.ArgumentList.Add(Path.Combine("section2", "zz notes", "n.md"));
        start.Environment["PLANTOIR_BUILD_ROOT"] = Path.Combine(_fixture.Folder, "builds");
        using var child = Process.Start(start)!;
        string? announced = child.StandardOutput.ReadLine();          // blocks until the child writes its line
        Assert.Equal("REACHED " + point, announced);
        child.Kill(entireProcessTree: true);
        child.WaitForExit();

        Assert.Equal(zipBefore, SectionSwapFixture.Hash(backup.FilePath));
        if (point == "staged" || point.StartsWith("unpack:", StringComparison.Ordinal))
        {
            // Before the swap nothing in the course has moved: it would fail if any move came before `Staged`.
            Assert.Equal(sectionBefore, SectionSwapFixture.Snapshot(_fixture.Section2));
            Assert.Empty(_fixture.AsideFoldersInStaging());
        }
        var missing = _fixture.OriginalsMissing(originals, _fixture.AsideFoldersInStaging());
        Assert.True(missing.Count == 0, $"killed at {point} ({route}): lost {string.Join(", ", missing)}");
        Assert.Empty(OutsideOriginalsMissing(outsideOriginals));
        Assert.Equal(outsideTheSectionBefore, SnapshotOutsideTheSection(outside));

        // The next open of the working folder, as WorkspaceViewModel.Reload makes it.
        Workspace.Classify(_fixture.Folder);
        Workspace.DiscoverCourses(_fixture.Folder);
        Workspace.FindBackups(_fixture.Folder);
        Workspace.FindArchivedItems(_fixture.Folder);
        Assert.Empty(_fixture.OriginalsMissing(originals, _fixture.AsideFoldersInStaging()));
        Assert.Empty(OutsideOriginalsMissing(outsideOriginals));
        Assert.Equal(zipBefore, SectionSwapFixture.Hash(backup.FilePath));
    }

    // ---- 873-4e: a whole-course restore killed at any point (the mac's #909, moveOrder.measured, settleCases 1 to 3)

    /// <summary>The kill points of the whole-course route with no file held, in the order the restore passes them.</summary>
    private static readonly string[] WholeCourseKillPoints =
    {
        "unpack:2", "record:unpacking", "record:swapping",
        "move:1", "move:2", "move:4", "move:5", "move:7", "move:8",
        "record:done", "keep",
    };

    /// <summary>The kill points of the way back that a REAL refusal starts: <c>section2</c>, the fourth move out, holds a file open.</summary>
    private static readonly string[] WholeCourseWayBackKillPoints = { "back:1", "back:2", "back:3" };

    private static readonly string HeldInSection2 = Path.Combine("section2", "zz notes", "n.md");

    /// <summary>
    /// The invariant of 873-4e: a whole-course restore's process killed at
    /// any point (part way through the unpack, before each record, after
    /// each move, before the keep after <c>done</c>, part way through a way
    /// back a real refusal started) leaves every original file of the course
    /// in the course or in the staging folder beside a record that lists its
    /// move, and the course never has its settings unless it is exactly as it
    /// was or exactly the backup's; the next reading's settle (as
    /// <c>WorkspaceViewModel.Reload</c> calls it) then leaves it as it was
    /// (before <c>done</c>) or the backup's (after), nothing lost, and the
    /// staging folder gone (killed at <c>record:unpacking</c>, before any
    /// record: left empty by the next reading and gone at a reading a day
    /// later, contract <c>recoveryCases</c> rows 1 and 2). Run on the PC only (kill rows).
    /// </summary>
    [Theory]
    [InlineData("unpack:2")]
    [InlineData("record:unpacking")]
    [InlineData("record:swapping")]
    [InlineData("move:1")]
    [InlineData("move:2")]
    [InlineData("move:4")]
    [InlineData("move:5")]
    [InlineData("move:7")]
    [InlineData("move:8")]
    [InlineData("record:done")]
    [InlineData("keep")]
    [InlineData("back:1")]
    [InlineData("back:2")]
    [InlineData("back:3")]
    public void AKilledWholeCourseRestoreLosesNothingAndTheNextReadingSettlesIt(string point)
    {
        var (backup, backupsCourse, asItWas) = PrepareTheWholeCourse();
        string zipBefore = SectionSwapFixture.Hash(backup.FilePath);
        var originals = SectionSwapFixture.FilesOf(asItWas);
        bool held = point.StartsWith("back:", StringComparison.Ordinal);

        using (var child = StartTheWholeCourseHarness(backup, point, held))
        {
            string? announced = child.StandardOutput.ReadLine();          // blocks until the child writes its line
            Assert.Equal("REACHED " + point, announced);
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
        }

        // Before any settle: nothing lost, and never a mix that has its settings (moveOrder.measured).
        Assert.Equal(zipBefore, SectionSwapFixture.Hash(backup.FilePath));
        var missing = WholeCourseOriginalsMissingBeforeTheSettle(originals);
        Assert.True(missing.Count == 0, $"killed at {point}: neither in the course nor beside a record of its move: {string.Join(", ", missing)}");
        var killed = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        if (File.Exists(Path.Combine(_fixture.CourseDir, RestoreSwap.SettingsFileName)))
            Assert.True(SameState(killed, asItWas) || SameState(killed, backupsCourse),
                $"killed at {point}: the course has its settings and is a mix: {string.Join(", ", killed.Keys)}");

        // The next reading, as WorkspaceViewModel.Reload makes it: the settle between Classify and DiscoverCourses.
        Workspace.Classify(_fixture.Folder);
        RestoreSettle.Settle(Workspace.CoursesDirectory(_fixture.Folder));
        Workspace.DiscoverCourses(_fixture.Folder);

        bool afterDone = point == "keep";
        var settled = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        Assert.True(SameState(settled, afterDone ? backupsCourse : asItWas),
            $"killed at {point}: after the settle the course is not {(afterDone ? "the backup's" : "as it was")}: {string.Join(", ", settled.Keys)}");
        var lost = WholeCourseOriginalsLostAfterTheSettle(originals);
        Assert.True(lost.Count == 0, $"killed at {point}: lost after the settle: {string.Join(", ", lost)}");
        if (point == "record:unpacking")
        {
            // Killed after the staging folder is made and before the unpacking record is written (the
            // harness stops at record:<phase> before that record, as the mac's step("record unpacking")
            // comes before its write): an empty folder with no record. The next reading leaves it
            // (contract recoveryCases row 1: no record, younger than a day, only an unpack: left), and a
            // reading more than a day later removes it (row 2), as the mac does (873-5g).
            var left = Directory.Exists(_fixture.RestoringDir) ? Directory.GetDirectories(_fixture.RestoringDir) : Array.Empty<string>();
            Assert.True(left.Length == 1 && !Directory.EnumerateFileSystemEntries(left[0]).Any(),
                $"killed at {point}: the next reading did not leave one empty folder: {string.Join(", ", left)}");
            RestoreSettle.Settle(Workspace.CoursesDirectory(_fixture.Folder), DateTime.UtcNow.AddDays(2));
        }
        Assert.True(!Directory.Exists(_fixture.RestoringDir) || !Directory.EnumerateFileSystemEntries(_fixture.RestoringDir).Any(),
            $"killed at {point}: the staging folder is still there after the settle");
        Assert.Equal(zipBefore, SectionSwapFixture.Hash(backup.FilePath));
    }

    /// <summary>
    /// The harness's own check, no kill (runs in a VM): the whole-course
    /// route run to the end passes every kill point the rows above stop at
    /// and leaves the course exactly the backup's; with <c>section2</c>'s
    /// file held, the fourth move out fails for real, the way back passes
    /// every <c>back:</c> point, and the course is exactly as it was.
    /// </summary>
    [Fact]
    public void TheWholeCourseRoutePassesEveryKillPointItsRowsStopAt()
    {
        var (backup, backupsCourse, asItWas) = PrepareTheWholeCourse();

        var passed = RunTheWholeCourseHarnessToTheEnd(backup, held: false, out string last);
        Assert.Equal("FINISHED", last);
        foreach (string point in WholeCourseKillPoints)
            Assert.True(passed.Contains(point), $"the route never passed {point}: {string.Join(", ", passed)}");
        Assert.DoesNotContain("move:9", passed);   // move:8 is the last move: the backup's settings in
        Assert.True(SameState(SectionSwapFixture.Snapshot(_fixture.CourseDir), backupsCourse), "a whole-course restore run to the end is not the backup's");

        // A second course, made the same way, with section2's file held.
        using var second = new SectionSwapFixture();
        var (secondBackup, _, secondAsItWas) = PrepareTheWholeCourse(second);
        var passedBack = RunTheWholeCourseHarnessToTheEnd(secondBackup, held: true, out string lastBack, second);
        Assert.StartsWith("FAILED", lastBack);
        foreach (string point in WholeCourseWayBackKillPoints)
            Assert.True(passedBack.Contains(point), $"the way back never passed {point}: {string.Join(", ", passedBack)}");
        Assert.DoesNotContain("back:4", passedBack);
        Assert.Contains("move:3", passedBack);
        Assert.DoesNotContain("move:4", passedBack);   // section2's move out is the one that fails
        Assert.True(SameState(SectionSwapFixture.Snapshot(second.CourseDir), secondAsItWas), "a way back that put every file back is not the course as it was");
    }

    /// <summary>
    /// The course backed up, then changed (a page, a new page, a shared page
    /// and the settings' bytes), so as it was and the backup's differ in
    /// every top-level item. Returns the backup, the course as backed up, and
    /// the course as it is now.
    /// </summary>
    private (BackupItem Backup, SortedDictionary<string, string> BackupsCourse, SortedDictionary<string, string> AsItWas) PrepareTheWholeCourse(SectionSwapFixture? fixture = null)
    {
        fixture ??= _fixture;
        fixture.Write("a.md", "a, backup");
        fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day, backup");
        fixture.Write(Path.Combine("zz notes", "n.md"), "n, backup");
        var backup = fixture.BackUp();
        var backupsCourse = SectionSwapFixture.Snapshot(fixture.CourseDir);
        fixture.Write("a.md", "a, live");
        fixture.Write("made since.md", "made since, live");
        File.WriteAllText(Path.Combine(fixture.CourseDir, "Notes", "Syllabus.md"), "---\ntitle: Syllabus\npublishForSection2: false\n---\nThe syllabus, live.\n");
        File.WriteAllText(Path.Combine(fixture.CourseDir, "section1", "All Classes", "Unit 1, Day 1.md"), "---\ntitle: Unit 1, Day 1\n---\nOne, live.\n");
        string settings = Path.Combine(fixture.CourseDir, RestoreSwap.SettingsFileName);
        File.WriteAllText(settings, File.ReadAllText(settings) + "\n");
        return (backup, backupsCourse, SectionSwapFixture.Snapshot(fixture.CourseDir));
    }

    private static Process StartTheWholeCourseHarness(BackupItem backup, string stopAt, bool held, SectionSwapFixture fixture)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string argument in new[] { "exec", HarnessPath(), fixture.CoursesDir, backup.FilePath, "ICS3U", "0", stopAt, fixture.TrailPath, "course" })
            start.ArgumentList.Add(argument);
        if (held) start.ArgumentList.Add(HeldInSection2);
        start.Environment["PLANTOIR_BUILD_ROOT"] = Path.Combine(fixture.Folder, "builds");
        return Process.Start(start)!;
    }

    private Process StartTheWholeCourseHarness(BackupItem backup, string stopAt, bool held) =>
        StartTheWholeCourseHarness(backup, stopAt, held, _fixture);

    /// <summary>The harness run with <c>list</c>: every point it passed, and its last line (FINISHED or FAILED …).</summary>
    private HashSet<string> RunTheWholeCourseHarnessToTheEnd(BackupItem backup, bool held, out string last, SectionSwapFixture? fixture = null)
    {
        using var child = StartTheWholeCourseHarness(backup, "list", held, fixture ?? _fixture);
        child.StandardInput.Close();
        var passed = new HashSet<string>(StringComparer.Ordinal);
        last = "";
        string? line;
        while ((line = child.StandardOutput.ReadLine()) is not null)
        {
            if (line.StartsWith("PASSED ", StringComparison.Ordinal)) passed.Add(line["PASSED ".Length..]);
            else last = line;
        }
        child.WaitForExit();
        return passed;
    }

    /// <summary>Two snapshots alike, folders and files by path and bytes.</summary>
    private static bool SameState(SortedDictionary<string, string> found, SortedDictionary<string, string> expected) =>
        found.Count == expected.Count && found.All(entry => expected.TryGetValue(entry.Key, out string? hash) && hash == entry.Value);

    /// <summary>
    /// The originals of the course (by path inside it and hash) that are
    /// neither in the course with their bytes nor in a staging folder's
    /// <c>as-it-was\</c> beside a record that lists the move out of their
    /// top-level item.
    /// </summary>
    private List<string> WholeCourseOriginalsMissingBeforeTheSettle(Dictionary<string, string> originals)
    {
        var missing = new List<string>();
        var stagings = Directory.Exists(_fixture.RestoringDir) ? Directory.GetDirectories(_fixture.RestoringDir) : Array.Empty<string>();
        foreach (var (relative, hash) in originals)
        {
            string live = Path.Combine(_fixture.CourseDir, relative);
            if (File.Exists(live) && SectionSwapFixture.Hash(live) == hash) continue;
            string top = relative.Split(Path.DirectorySeparatorChar)[0];
            bool found = false;
            foreach (string staging in stagings)
            {
                string aside = Path.Combine(staging, "as-it-was", relative);
                if (!File.Exists(aside) || SectionSwapFixture.Hash(aside) != hash) continue;
                var record = RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName));
                if (record is null) continue;
                foreach (var move in record.Moves)
                    if (move.Out && move.From == "ICS3U/" + top) found = true;
            }
            if (!found) missing.Add(relative);
        }
        return missing;
    }

    /// <summary>The originals neither in the course with their bytes nor in a kept folder under <c>courses\_backups\</c>.</summary>
    private List<string> WholeCourseOriginalsLostAfterTheSettle(Dictionary<string, string> originals)
    {
        var missing = new List<string>();
        string backups = Path.Combine(_fixture.CoursesDir, "_backups");
        var kept = Directory.Exists(backups)
            ? Directory.GetFiles(backups, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            : Array.Empty<string>();
        foreach (var (relative, hash) in originals)
        {
            string live = Path.Combine(_fixture.CourseDir, relative);
            if (File.Exists(live) && SectionSwapFixture.Hash(live) == hash) continue;
            bool found = false;
            foreach (string file in kept)
                if (file.EndsWith(Path.DirectorySeparatorChar + relative, StringComparison.Ordinal) && SectionSwapFixture.Hash(file) == hash) found = true;
            if (!found) missing.Add(relative);
        }
        return missing;
    }

    /// <summary>Two of Section 2's files outside its folder that the menu's route takes from the backup: a file, and a folder (<c>…published-pages</c>).</summary>
    private static readonly string[] MenuOutsideFiles =
    {
        Path.Combine(".internal", "timetable", "section2.json"),
        Path.Combine(".publish_state", "section2.published-pages"),
    };

    private void PlantOutside(string relative, string state)
    {
        string path = Path.Combine(_fixture.CourseDir, relative);
        if (relative.EndsWith("published-pages", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "Unit 1, Day 1.md"), "published, " + state);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{\"state\": \"" + state + "\"}");
        }
    }

    /// <summary>Every file under the outside paths, by path inside the course and hash.</summary>
    private Dictionary<string, string> OutsideOriginals(string[] outside)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string relative in outside)
        {
            string path = Path.Combine(_fixture.CourseDir, relative);
            if (File.Exists(path)) found[relative] = SectionSwapFixture.Hash(path);
            else foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                found[Path.GetRelativePath(_fixture.CourseDir, file)] = SectionSwapFixture.Hash(file);
        }
        return found;
    }

    /// <summary>The outside originals that are neither in the course nor under <c>outside\</c> of a staging folder, with their bytes.</summary>
    private List<string> OutsideOriginalsMissing(Dictionary<string, string> originals)
    {
        var missing = new List<string>();
        foreach (var (relative, hash) in originals)
        {
            string live = Path.Combine(_fixture.CourseDir, relative);
            if (File.Exists(live) && SectionSwapFixture.Hash(live) == hash) continue;
            bool found = false;
            foreach (string aside in _fixture.AsideFoldersInStaging())
            {
                string kept = Path.Combine(aside, "outside", relative);
                if (File.Exists(kept) && SectionSwapFixture.Hash(kept) == hash) { found = true; break; }
            }
            if (!found) missing.Add(relative);
        }
        return missing;
    }

    /// <summary>The course outside Section 2 (other section, shared pages, settings), which a kill must not change.</summary>
    private SortedDictionary<string, string> SnapshotOutsideTheSection(string[] movedOutside)
    {
        var all = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        var outside = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, hash) in all)
        {
            string bare = path.StartsWith("dir:", StringComparison.Ordinal) ? path[4..] : path;
            if (bare == "section2" || bare.StartsWith("section2" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
            if (movedOutside.Any(moved => bare == moved || bare.StartsWith(moved + Path.DirectorySeparatorChar, StringComparison.Ordinal))) continue;
            outside[path] = hash;
        }
        return outside;
    }
}

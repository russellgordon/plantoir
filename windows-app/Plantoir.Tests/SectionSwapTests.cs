using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The one-section restore is staged, then swapped, with a way back (#911,
/// the mac's #897 C), on the assistant window's route. Every fault here has a
/// REAL cause: a file held open by a second handle without delete sharing
/// (Windows refuses to rename a folder holding an open file, measured on the
/// old #873 branch), released or not. Only the double-failure sweep throws
/// from the move seam, which is the mac's own test shape for that sweep.
/// Content is judged by SHA-256, never a file time.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SectionSwapTests : IDisposable
{
    private readonly SectionSwapFixture _fixture = new();

    public SectionSwapTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        try { CourseRestorer.DeleteTree(BuildOutputLocation.BuildsRootFor(_fixture.Folder)); } catch { }
        _fixture.Dispose();
    }

    private static FileStream Hold(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read);      // no FileShare.Delete: no rename past it

    /// <summary>Section 2 as the backup has it, then changed, so every file differs from the backup's.</summary>
    private BackupItem BackupThenChange()
    {
        _fixture.Write("a.md", "a, as backed up");
        _fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day one, as backed up");
        _fixture.Write(Path.Combine("zz notes", "held.md"), "held, as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write("a.md", "a, changed since");
        _fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day one, changed since");
        _fixture.Write(Path.Combine("zz notes", "held.md"), "held, changed since");
        _fixture.Write("made since.md", "made since");
        return backup;
    }

    // ---- 873-7a: a disk that fills while unpacking, through a section route ----

    /// <summary>
    /// The assistant window's section route meets a full disk in the one
    /// unpack and says the disk ran out of room, as the whole-course engine
    /// does (#912 W9, the mac's <c>problemWhenTheUnpackerFails</c>: a full disk
    /// first), never the system's own words.
    /// </summary>
    [Fact]
    public void ADiskThatFillsWhileUnpackingASectionSaysTheDiskRanOutOfRoom()
    {
        var backup = BackupThenChange();
        var courseBefore = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = CourseRestorer.SectionSwapHooks.Real.Move,
            Reached = CourseRestorer.SectionSwapHooks.Real.Reached,
            UnpackedAnEntry = _ => throw new IOException(
                @"C:\Users\t\Teaching\courses\.internal\restoring\1\backup\ICS3U\a.md: There is not enough space on the disk.",
                unchecked((int)0x80070070)),
        };

        var error = Assert.Throws<AssistSectionRestore.Problem>(() =>
            AssistSectionRestore.Restore(backup.FilePath, "ICS3U", 2, _fixture.CoursesDir, hooks));

        Assert.Equal(RestoreWholeCourseWording.RanOutOfSpace("ICS3U"), error.Message);
        Assert.Equal(courseBefore, SectionSwapFixture.Snapshot(_fixture.CourseDir));
    }

    /// <summary>
    /// #912 W9, a guard (green on the base after W8b): the assistant window's section restore of a
    /// backup that will not unpack still says the archive's sentence with the fixed reason, as the
    /// mac's assistant reads <c>backupWillNotUnpack</c>'s description; Russell's alert is the
    /// Backups doors' alone.
    /// </summary>
    [Fact]
    public void TheAssistantsSectionRestoreOfABackupThatWillNotUnpackStillSaysTheArchivesSentence()
    {
        var backup = BackupThenChange();
        File.WriteAllText(backup.FilePath, "This is not a backup, only a few words of plain text.\n");
        var courseBefore = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        var error = Assert.Throws<AssistSectionRestore.Problem>(() =>
            AssistSectionRestore.Restore(backup.FilePath, "ICS3U", 2, _fixture.CoursesDir, CourseRestorer.SectionSwapHooks.Real));

        Assert.Equal("The archive could not be opened: it is damaged or incomplete", error.Message);
        Assert.Equal(courseBefore, SectionSwapFixture.Snapshot(_fixture.CourseDir));
    }

    // ---- a move that fails part way: refused, the section as it was --------

    [Fact]
    public void AFolderHoldingAnOpenFileLeavesTheSectionAsItWasAndSaysSo()
    {
        var backup = BackupThenChange();
        var courseBefore = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        string message;
        using (Hold(Path.Combine(_fixture.Section2, "zz notes", "held.md")))
        {
            // Exactly a Problem, so the window puts "Nothing was put back:" in front, which is true.
            var error = Assert.Throws<AssistSectionRestore.Problem>(() =>
                AssistSectionRestore.Restore(backup.FilePath, "ICS3U", 2, _fixture.CoursesDir));
            message = error.Message;
        }

        Assert.StartsWith(OneSectionRestoreWording.LeftAsItWas(2, ""), message);
        Assert.Equal(courseBefore, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.False(Directory.Exists(Path.Combine(_fixture.CoursesDir, ".internal")), "nothing is left in courses\\.internal");
        Assert.DoesNotContain("section restore stopped part way", _fixture.Trail());
        Assert.DoesNotContain("section restored", _fixture.Trail());
        Assert.Empty(_fixture.KeptFoldersInBackups());
    }

    [Fact]
    public void ABackupWithoutTheSectionIsRefusedBeforeAnythingMoves()
    {
        _fixture.Write("a.md", "a");
        var course = Workspace.DiscoverCourses(_fixture.Folder).First(found => found.Code == "ICS3U");
        var backup = BackupItem.From(CourseArchiver.BackUpCourse(course, _fixture.CoursesDir, new BackupOccasion.Assistant(3)), "ICS3U")!;
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        Assert.Throws<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreSection(3, backup, _fixture.CoursesDir));

        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.False(Directory.Exists(Path.Combine(_fixture.CoursesDir, ".internal")));
    }

    [Fact]
    public void ARestoreThatFinishesPutsTheSectionBackAndLeavesNoStaging()
    {
        _fixture.Write("a.md", "a, as backed up");
        _fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day one, as backed up");
        var backup = _fixture.BackUp();
        var sectionAsBackedUp = SectionSwapFixture.Snapshot(_fixture.Section2);
        _fixture.Write("a.md", "a, changed since");
        _fixture.Write("made since.md", "made since");
        string builds = BuildOutputLocation.BuildsRootFor(_fixture.Folder);
        string keptCopy = Path.Combine(BuildOutputLocation.ForCourse(builds, "ICS3U"), BuildOutputLocation.KeptCopiesFolderName, "k1", "sketch.ggb");
        string builtPage = Path.Combine(BuildOutputLocation.ForSection(builds, "ICS3U", 2), "public", "index.html");
        Directory.CreateDirectory(Path.GetDirectoryName(keptCopy)!);
        File.WriteAllText(keptCopy, "a kept copy");
        Directory.CreateDirectory(Path.GetDirectoryName(builtPage)!);
        File.WriteAllText(builtPage, "built");

        CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir);

        Assert.Equal(sectionAsBackedUp, SectionSwapFixture.Snapshot(_fixture.Section2));
        Assert.False(Directory.Exists(Path.Combine(_fixture.CoursesDir, ".internal")));
        // #805: the section's discard takes its built site and never the course's kept copies.
        Assert.False(File.Exists(builtPage));
        Assert.Equal("a kept copy", File.ReadAllText(keptCopy));
    }

    // ---- a way back that does not finish -----------------------------------

    /// <summary>
    /// Holds the first entry the swap moves aside, at its new place, from the
    /// moment it lands there: the way back must move it and cannot.
    /// <paramref name="releaseAfterTheWayBack"/> lets go once the way back has
    /// failed on it, so the keep can move the folder; otherwise it is let go
    /// at the end of the test.
    /// </summary>
    private sealed class FirstMoveHeld(bool releaseAfterTheWayBack) : IDisposable
    {
        private readonly List<FileStream> _handles = new();
        private string? _heldAt;

        /// <summary>The held file, relative to the section's folder.</summary>
        public string? HeldFileInTheSection { get; private set; }

        public CourseRestorer.SectionSwapHooks Hooks => new()
        {
            Move = (source, destination) =>
            {
                try { CourseRestorer.MoveEntry(source, destination); }
                catch when (_heldAt is not null && string.Equals(source, _heldAt, StringComparison.OrdinalIgnoreCase) && releaseAfterTheWayBack)
                {
                    Dispose();
                    throw;
                }
                // The moves go in ordinal name order (the mac's), so an empty
                // folder can come first: it holds nothing to hold, so the first
                // entry moved that holds a file is the one held.
                if (_heldAt is null)
                {
                    string? file = File.Exists(destination) ? destination : Directory.EnumerateFiles(destination, "*", SearchOption.AllDirectories).FirstOrDefault();
                    if (file is not null)
                    {
                        _heldAt = destination;
                        HeldFileInTheSection = File.Exists(destination)
                            ? Path.GetFileName(source)
                            : Path.Combine(Path.GetFileName(source), Path.GetRelativePath(destination, file));
                        _handles.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read));
                    }
                }
            },
            Reached = _ => { },
        };

        public void Dispose()
        {
            foreach (var handle in _handles) handle.Dispose();
            _handles.Clear();
        }
    }

    [Fact]
    public void AWayBackThatDoesNotFinishKeepsTheSetAsideFilesBesideTheBackupsAndSaysWhere()
    {
        var backup = BackupThenChange();
        var originals = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(_fixture.Section2));

        string message;
        string? heldFile;
        using (Hold(Path.Combine(_fixture.Section2, "zz notes", "held.md")))
        using (var held = new FirstMoveHeld(releaseAfterTheWayBack: true))
        {
            var error = Assert.Throws<AssistSectionRestore.StoppedPartWay>(() =>
                AssistSectionRestore.Restore(backup.FilePath, "ICS3U", 2, _fixture.CoursesDir, held.Hooks));
            message = error.Message;
            heldFile = held.HeldFileInTheSection;
        }

        string kept = Assert.Single(_fixture.KeptFoldersInBackups());
        string keptAt = Path.GetRelativePath(_fixture.Folder, kept);
        Assert.Equal(OneSectionRestoreWording.StoppedPartWay(2, keptAt), message);
        Assert.Empty(_fixture.OriginalsMissing(originals, new[] { kept }));
        Assert.NotNull(heldFile);
        Assert.True(File.Exists(Path.Combine(kept, "section2", heldFile!)), "the file the way back could not move is kept");
        Assert.Contains("section restore stopped part way", _fixture.Trail());
        Assert.Contains(ActivityTrail.SectionRestoreStoppedPartWayLine(keptAt), _fixture.Trail());
        Assert.False(Directory.Exists(_fixture.RestoringDir), "nothing is left in courses\\.internal\\restoring once the files are kept");
    }

    [Fact]
    public void WithOnlyHiddenFilesLeftAsideTheTeacherIsNotSentToAnEmptyLookingFolder()
    {
        _fixture.Write(".a-hidden", "hidden, as backed up");
        _fixture.Write(Path.Combine("zz notes", "held.md"), "held, as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write(".a-hidden", "hidden, changed since");
        var originals = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(_fixture.Section2));

        string message;
        using (Hold(Path.Combine(_fixture.Section2, "zz notes", "held.md")))
        using (var held = new FirstMoveHeld(releaseAfterTheWayBack: true))
        {
            message = Assert.Throws<CourseRestorer.SectionRestoreStoppedPartWay>(() =>
                CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir, held.Hooks)).Message;
        }

        Assert.Equal(OneSectionRestoreWording.StoppedPartWayNothingToOpen(2), message);
        string kept = Assert.Single(_fixture.KeptFoldersInBackups());
        Assert.Empty(_fixture.OriginalsMissing(originals, new[] { kept }));
        Assert.Contains(ActivityTrail.SectionRestoreStoppedPartWayLine(Path.GetRelativePath(_fixture.Folder, kept)), _fixture.Trail());
    }

    [Fact]
    public void WhenEvenTheKeepCannotMoveTheFilesStayInStagingAndThatPathIsSaid()
    {
        var backup = BackupThenChange();
        var originals = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(_fixture.Section2));

        string message;
        List<string> asides;
        using (Hold(Path.Combine(_fixture.Section2, "zz notes", "held.md")))
        using (var held = new FirstMoveHeld(releaseAfterTheWayBack: false))
        {
            message = Assert.Throws<CourseRestorer.SectionRestoreStoppedPartWay>(() =>
                CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir, held.Hooks)).Message;
            asides = _fixture.AsideFoldersInStaging().ToList();
        }

        string aside = Assert.Single(asides);
        Assert.Empty(_fixture.KeptFoldersInBackups());
        Assert.Equal(OneSectionRestoreWording.StoppedPartWay(2, Path.GetRelativePath(_fixture.Folder, aside)), message);
        Assert.Empty(_fixture.OriginalsMissing(originals, new[] { aside }));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(aside)!, "backup")), "the unpacked backup still goes");
    }

    // ---- what backups leave out is kept beside the backups (873-3c) --------

    [Fact]
    public void AGitFolderAndNodeModulesInTheSectionAreKeptBesideTheBackups()
    {
        _fixture.Write("a.md", "a, as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write("a.md", "a, changed since");
        _fixture.Write(Path.Combine(".git", "objects", "pack", "pack-1.idx"), "a pack file");
        File.SetAttributes(Path.Combine(_fixture.Section2, ".git", "objects", "pack", "pack-1.idx"), FileAttributes.ReadOnly);
        _fixture.Write(Path.Combine("node_modules", "x", "index.js"), "module");
        var gitBefore = SectionSwapFixture.Snapshot(Path.Combine(_fixture.Section2, ".git"));
        var modulesBefore = SectionSwapFixture.Snapshot(Path.Combine(_fixture.Section2, "node_modules"));

        CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir);

        string kept = Path.Combine(_fixture.NotInTheArchiveFolder(), "section2");
        Assert.Equal(gitBefore, SectionSwapFixture.Snapshot(Path.Combine(kept, ".git")));
        Assert.Equal(modulesBefore, SectionSwapFixture.Snapshot(Path.Combine(kept, "node_modules")));
        Assert.False(Directory.Exists(Path.Combine(_fixture.Section2, ".git")), "the backup has no .git");
        Assert.Equal("a, as backed up", File.ReadAllText(Path.Combine(_fixture.Section2, "a.md")));
        Assert.False(Directory.Exists(Path.Combine(_fixture.CoursesDir, ".internal")), "everything kept, so the staging folders are tidied away");
        File.SetAttributes(Path.Combine(kept, ".git", "objects", "pack", "pack-1.idx"), FileAttributes.Normal);
    }

    [Fact]
    public void ADeeperGitFolderThatWentAsideWithItsFolderIsKeptBesideTheBackups()
    {
        _fixture.Write(Path.Combine("project", "main.md"), "as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write(Path.Combine("project", ".git", "HEAD"), "ref: refs/heads/main");

        CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir);

        Assert.Equal("ref: refs/heads/main", File.ReadAllText(Path.Combine(_fixture.NotInTheArchiveFolder(), "section2", "project", ".git", "HEAD")));
        Assert.Empty(_fixture.AsideFoldersInStaging());
    }

    [Fact]
    public void ADeeperFolderOfWorkABackupLeavesOutIsKeptBesideTheBackups()
    {
        _fixture.Write(Path.Combine("project", "main.md"), "as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write(Path.Combine("project", "node_modules", "x", "index.js"), "module");

        CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir);

        Assert.Equal("module", File.ReadAllText(Path.Combine(_fixture.NotInTheArchiveFolder(), "section2", "project", "node_modules", "x", "index.js")));
        Assert.Empty(_fixture.AsideFoldersInStaging());
    }

    /// <summary>A course made on a Mac has a <c>.DS_Store</c> at every depth; it, and a tool's cache, never keep a replaced section aside (the review of steps 1 and 2, LOW 3).</summary>
    [Fact]
    public void SystemLitterDeeperInTheSectionNeverKeepsTheAsideCopy()
    {
        _fixture.Write(Path.Combine("project", "main.md"), "as backed up");
        var backup = _fixture.BackUp();
        _fixture.Write(Path.Combine("project", ".DS_Store"), "finder");
        _fixture.Write(Path.Combine("project", "__pycache__", "m.pyc"), "cache");
        _fixture.Write(Path.Combine("project", ".cache", "c"), "cache");

        CourseRestorer.RestoreSection(2, backup, _fixture.CoursesDir);

        Assert.Empty(_fixture.AsideFoldersInStaging());
        Assert.False(Directory.Exists(Path.Combine(_fixture.CoursesDir, ".internal")), "nothing kept, so the staging folders are tidied away");
        Assert.Equal("as backed up", File.ReadAllText(Path.Combine(_fixture.Section2, "project", "main.md")));
    }

    /// <summary>The backups' left-out list splits into the contract's two (<c>keptFolders.leftOutNamesKeptAtAnyDepth</c> and <c>leftOutNamesMadeAgain</c>, through <see cref="RestoreSwap"/>), so a name added to the list is decided, not defaulted.</summary>
    [Fact]
    public void TheLeftOutListSplitsIntoTheContractsKeptAndMadeAgainNames()
    {
        var keptFolders = ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["keptFolders"]!;
        var kept = new List<string>();
        foreach (var name in keptFolders["leftOutNamesKeptAtAnyDepth"]!.AsArray()) kept.Add(name!.GetValue<string>());
        var madeAgain = new List<string>();
        foreach (var name in keptFolders["leftOutNamesMadeAgain"]!.AsArray()) madeAgain.Add(name!.GetValue<string>());
        Assert.Equal(kept, RestoreSwap.LeftOutNamesKeptAtAnyDepth);
        Assert.Equal(madeAgain, RestoreSwap.LeftOutNamesMadeAgain);
        Assert.Equal(CourseArchiver.ExcludedFromArchives.OrderBy(name => name, StringComparer.Ordinal),
                     kept.Concat(madeAgain).OrderBy(name => name, StringComparer.Ordinal));
    }

    // ---- the double-failure sweep (the mac's 12 of 91) ---------------------

    /// <summary>
    /// A failure at forward move k and at way-back move j, for every k from 2
    /// and every j below k, on Windows' own fixture: every original is kept,
    /// in the section or the kept folder, in every case. How many cases leave
    /// the section a MIX of original and backup files is counted and printed
    /// for the notes; it is the limit the stopped sentence admits, not a
    /// number this test holds to.
    /// </summary>
    [Fact]
    public void EveryDoubleFailureKeepsEveryOriginalAndTheMixesAreCounted()
    {
        int cases = 0, mixes = 0;
        for (int k = 2; ; k++)
        {
            bool reachedK = SweepOne(k, j: 0, out _);
            if (!reachedK) break;
            for (int j = 1; j < k; j++)
            {
                SweepOne(k, j, out bool mix);
                cases++;
                if (mix) mixes++;
            }
        }
        Assert.True(cases > 0);
        Console.WriteLine($"DOUBLE-FAILURE SWEEP: {mixes} of {cases} cases left section2 a mix");
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "plantoir-911-sweep.txt"), $"{DateTime.Now:s} assistant route: {mixes} of {cases}\n");
    }

    /// <summary>One case on a fresh course; j 0 only asks whether there is a forward move k at all.</summary>
    private static bool SweepOne(int k, int j, out bool mix)
    {
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "a, backup");
        fixture.Write(".hidden", "hidden, backup");
        fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day, backup");
        fixture.Write(Path.Combine("All Classes", "deeper", "x.md"), "x, backup");
        var backup = fixture.BackUp();
        var backupFiles = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(fixture.Section2));
        fixture.Write("a.md", "a, live");
        fixture.Write(".hidden", "hidden, live");
        fixture.Write(Path.Combine("All Classes", "Unit 1, Day 1.md"), "day, live");
        fixture.Write("made since.md", "made since, live");
        var originals = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(fixture.Section2));

        int forward = 0, back = 0;
        bool failed = false;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (source, destination) =>
            {
                if (!failed)
                {
                    forward++;
                    if (forward == k) { failed = true; throw new IOException("injected forward failure " + k); }
                }
                else
                {
                    back++;
                    if (back == j) throw new IOException("injected way-back failure " + j);
                }
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = _ => { },
        };
        mix = false;
        Exception? error = null;
        ActivityTrail.SetCustomLogPathForTesting(fixture.TrailPath);
        try { CourseRestorer.RestoreSection(2, backup, fixture.CoursesDir, hooks); }
        catch (CourseRestorer.RestoreException refused) { error = refused; }
        if (!failed) return false;
        fixture.AssertToldTruly(error, wayBackFailed: j > 0, archived: false, $"k {k}, j {j}");
        if (j == 0) return true;

        var kept = fixture.KeptFoldersInBackups().Concat(fixture.AsideFoldersInStaging()).ToList();
        var missing = fixture.OriginalsMissing(originals, kept);
        Assert.True(missing.Count == 0, $"k {k}, j {j}: lost {string.Join(", ", missing)}");

        var now = SectionSwapFixture.FilesOf(SectionSwapFixture.Snapshot(fixture.Section2));
        bool holdsAnOriginal = false, holdsABackupFile = false;
        foreach (var (path, hash) in now)
        {
            if (originals.TryGetValue(path, out var original) && original == hash) holdsAnOriginal = true;
            else if (backupFiles.TryGetValue(path, out var backedUp) && backedUp == hash) holdsABackupFile = true;
        }
        mix = holdsAnOriginal && holdsABackupFile;
        return true;
    }
}

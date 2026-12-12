using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W8a (the mac's 785b-6a): a whole-course restore of a small backup puts its
/// pictures back into the unpacked copy in staging BEFORE the record says
/// <c>swapping</c>, and holds the store's shared lock until the restore has finished
/// or failed. A translation of the mac's <c>CourseRestorerStagedTests</c>
/// <c>testASmallBackupRestoresWithItsPictures</c>,
/// <c>testASmallBackupIsRefusedUntilItsMediaIsPutBack</c>,
/// <c>testASmallBackupWithNoPicturesFoundIsRefusedWithNothingChanged</c>,
/// <c>testSomePicturesMissingGoAheadAndAreHandedBack</c>,
/// <c>testTheStoreIsHeldUntilTheRestoreEnds</c> and
/// <c>testAWholeZipNeverTouchesTheStore</c>; with Windows' own pin on the order of
/// the steps. Restored through <see cref="CourseRestorer.RestoreWholeCourseFrom"/>,
/// every whole-course door's one call.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class WholeCourseRestoreSmallBackupTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string ZipName = "ICS3U_backup_2026-11-13_201500_menu-section1_shared-media.zip";
    private const string Diagram = "Media/diagram.png";
    private const string Graph = "Media/unit 2/graph.png";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-w8a-");

    private readonly SharedMediaStore _store;
    private readonly SharedMediaStore.Written _written;
    private readonly SortedDictionary<string, string> _courseAsBackedUp;
    private readonly List<IDisposable> _held = [];

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string TrailPath => Path.Combine(_root, "activity.txt");

    // MARK: - Initializer

    public WholeCourseRestoreSmallBackupTests()
    {
        CourseActivity.Reset();
        CourseRestorer.JustAfterTheArchive = null;
        WriteCourse(CourseFolder, "BACKUP");
        Write(Path.Combine(CourseFolder, "Media", "diagram.png"), "BACKUP diagram\n");
        Write(Path.Combine(CourseFolder, "Media", "unit 2", "graph.png"), "BACKUP graph\n");
        _courseAsBackedUp = FilesIn(CourseFolder);
        _store = new SharedMediaStore(Courses);
        _written = _store.WriteSmallBackup(CourseFolder, Code, ZipName);
        Write(Path.Combine(CourseFolder, "index.md"), "CHANGED front page\n");
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        foreach (IDisposable held in _held)
        {
            try { held.Dispose(); } catch { }
        }
        CourseRestorer.JustAfterTheArchive = null;
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: the tests

    [Fact]
    public void ASmallBackupRestoresWithItsPictures()
    {
        Directory.Delete(Path.Combine(CourseFolder, "Media"), recursive: true);

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real);

        AssertSameFiles(_courseAsBackedUp, FilesIn(CourseFolder), "the course as backed up, every picture byte for byte");
        Assert.False(HoldsAMarker(CourseFolder), "a " + SharedMediaNames.Marker + " was left in the course");
        Assert.Empty(restored.PicturesNotPutBack);
        Assert.True(NothingLeftInRestoring(), "something was left in courses\\.internal\\restoring");
    }

    /// <summary>
    /// #912 W10 (the review of W7b to W9, LOW 1): with the store emptied, a whole-course restore
    /// still finds every picture in the course's own Media as it is now, so the engine passes the
    /// course folder to the search, and the pictures come back byte for byte with none named.
    /// </summary>
    [Fact]
    public void ASmallBackupFindsItsPicturesInTheCourseWhenTheStoreLacksThem()
    {
        EmptyTheStore();

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real);

        AssertSameFiles(_courseAsBackedUp, FilesIn(CourseFolder), "the course as backed up, every picture byte for byte");
        Assert.Empty(restored.PicturesNotPutBack);
        Assert.False(HoldsAMarker(CourseFolder), "a " + SharedMediaNames.Marker + " was left in the course");
    }

    [Fact]
    public void ASmallBackupIsRefusedUntilItsMediaIsPutBack()
    {
        EmptyTheStore();
        CourseRestorer.DeleteTree(CourseFolder);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real));

        Assert.Equal(SharedMediaProblemCase.MediaNotPutBack, problem.Case);
        Assert.Equal(SharedMediaProblem.MediaNotPutBack(ZipName).Message, problem.Message);
        Assert.False(Directory.Exists(CourseFolder), "a course folder was made for a refused restore");
        Assert.True(NothingLeftInRestoring(), "something was left in courses\\.internal\\restoring");
    }

    [Fact]
    public void ASmallBackupWithNoPicturesFoundIsRefusedWithNothingChanged()
    {
        EmptyTheStore();
        Directory.Delete(Path.Combine(CourseFolder, "Media"), recursive: true);
        SortedDictionary<string, string> live = FilesIn(CourseFolder);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real));

        Assert.Equal(SharedMediaProblemCase.MediaNotPutBack, problem.Case);
        AssertSameFiles(live, FilesIn(CourseFolder), "the course as it was");
        Assert.True(NothingLeftInRestoring(), "something was left in courses\\.internal\\restoring");
        List<string> leftAsItWas = TrailLinesContaining("did not go ahead, and the course was left as it was");
        Assert.NotEmpty(leftAsItWas);
        string last = leftAsItWas[leftAsItWas.Count - 1];
        Assert.Contains("the backup's pictures could not be put back", last, StringComparison.Ordinal);
        Assert.Contains(ZipName, last, StringComparison.Ordinal);
    }

    [Fact]
    public void SomePicturesMissingGoAheadAndAreHandedBack()
    {
        File.Delete(StoreFileOf(Graph));
        File.Delete(Path.Combine(CourseFolder, "Media", "unit 2", "graph.png"));

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real);

        Assert.Equal("BACKUP diagram\n", File.ReadAllText(Path.Combine(CourseFolder, "Media", "diagram.png")));
        Assert.Equal(new List<string> { Graph }, new List<string>(restored.PicturesNotPutBack));
        List<string> notFound = TrailLinesContaining("Media files could not be found");
        string line = Assert.Single(notFound);
        Assert.Contains("1 of 2", line, StringComparison.Ordinal);
        Assert.Contains(ZipName, line, StringComparison.Ordinal);
        string trail = File.ReadAllText(TrailPath);
        Assert.DoesNotContain("graph", trail, StringComparison.Ordinal);
        Assert.DoesNotContain("diagram", trail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStoreIsHeldUntilTheRestoreEnds()
    {
        string archive = ArchiveTheCourse();
        bool? freeJustBeforeTheSwap = null;
        bool? freeWhileKeeping = null;
        RestoreSwap.Hooks hooks = RestoreSwap.Hooks.Real with
        {
            JustBeforeTheSwap = () => freeJustBeforeTheSwap = SweepCouldRun(),
            KeepingWhatWasReplaced = (string copy) => freeWhileKeeping = SweepCouldRun(),
        };

        CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, hooks, archivedFirst: archive);

        Assert.True(freeJustBeforeTheSwap == false, "a sweep could have run just before the swap: " + freeJustBeforeTheSwap);
        Assert.True(freeWhileKeeping == false, "a sweep could have run while what was replaced was kept: " + freeWhileKeeping);
        Assert.True(SweepCouldRun(), "the store was not let go when the restore returned");

        RestoreSwap.Hooks failing = new RestoreSwap.Hooks(
            (string from, string to) => throw new IOException("a forward move the test made fail"),
            CourseRestorer.MoveEntry);
        Assert.ThrowsAny<Exception>(
            () => CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, failing, archivedFirst: ArchiveTheCourse()));
        Assert.True(SweepCouldRun(), "the store was not let go when the restore threw");
    }

    [Fact]
    public void ThePicturesAreBackBeforeTheRecordSaysSwapping()
    {
        List<string> reached = [];
        RestoreSwap.Hooks hooks = RestoreSwap.Hooks.Real with { Reached = (string step) => reached.Add(step) };

        CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, hooks);

        int unpack = reached.IndexOf("unpack");
        int media = reached.IndexOf("media");
        int swapping = reached.IndexOf("record " + RestoreRecord.Swapping);
        Assert.True(unpack >= 0 && media > unpack && swapping > media,
            "the steps were: " + string.Join(", ", reached));
    }

    /// <summary>
    /// #912 night 3w (the mac's <c>testTheMissingPicturesAreRowsOfTheDialogNeverASentence</c>): a picture found
    /// nowhere is a row of the missing-pictures dialog, inside Media, and no sentence names it; the trail
    /// keeps the count and never the picture's name.
    /// </summary>
    [Fact]
    public void ARestoreWithAPictureMissingShowsItAsARow()
    {
        File.Delete(StoreFileOf(Graph));
        File.Delete(Path.Combine(CourseFolder, "Media", "unit 2", "graph.png"));

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(_written.ZipPath, Code, Courses, RestoreSwap.Hooks.Real);

        PicturesMissingReport? report = PicturesMissingReport.After(restored, Code);
        Assert.NotNull(report);
        Assert.Equal(new List<string> { "unit 2/graph.png" }, new List<string>(report!.Pictures));
        string? kept = RestoreWholeCourseWording.WhatWasKept(restored, Code);
        Assert.DoesNotContain("graph", kept ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("graph", report.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("graph", report.Title, StringComparison.Ordinal);
        string trail = File.ReadAllText(TrailPath);
        Assert.DoesNotContain("graph", trail, StringComparison.Ordinal);
        Assert.DoesNotContain("diagram", trail, StringComparison.Ordinal);
    }

    /// <summary>
    /// #912 W8b (the mac's <c>testAnUnreadableBackupIsNotNamedByTheUnpackersWords</c>, up to its
    /// alert): a backup that will not unpack is said with the fixed reason; the unpacker's own
    /// words, and the backup's file, reach only the trail's <c>course restore left as it was</c>.
    /// </summary>
    [Fact]
    public void AnUnreadableBackupIsNotNamedByTheUnpackersWords()
    {
        const string plainTextName = "ICS3U_backup_2026-12-06_101500.zip";
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(shelf);
        string plainText = Path.Combine(shelf, plainTextName);
        Write(plainText, "This is not a backup, only a few words of plain text.\n");
        string unpackerSaid = "";
        try { using var opened = System.IO.Compression.ZipFile.OpenRead(plainText); }
        catch (Exception error) { unpackerSaid = error.Message; }
        Assert.NotEqual("", unpackerSaid);
        SortedDictionary<string, string> before = FilesIn(CourseFolder);

        var refused = Assert.Throws<CourseRestorer.BackupWillNotUnpack>(
            () => CourseRestorer.RestoreWholeCourseFrom(plainText, Code, Courses, RestoreSwap.Hooks.Real));

        Assert.Equal(CourseRestorer.ArchiveUnreadable(RestoreSwap.ReasonWhenTheUnpackerFails), refused.Message);
        Assert.DoesNotContain("\\", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("_backups", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(plainTextName, refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(unpackerSaid.Trim(), refused.Message, StringComparison.Ordinal);
        AssertSameFiles(before, FilesIn(CourseFolder), "the course as it was");
        List<string> leftAsItWas = TrailLinesContaining("did not go ahead, and the course was left as it was");
        Assert.NotEmpty(leftAsItWas);
        string last = leftAsItWas[leftAsItWas.Count - 1];
        Assert.Contains(plainTextName, last, StringComparison.Ordinal);
        Assert.Contains(unpackerSaid.Trim(), last, StringComparison.Ordinal);
    }

    /// <summary>
    /// #912 W9 (the mac's <c>WholeCourseRestoreDoorTests</c> 689 to 717, the alert half): Restore…
    /// of a backup that will not unpack is refused with <see cref="CourseRestorer.BackupWillNotUnpack"/>,
    /// told apart by its type, and the one alert function for a refused restore gives Russell's
    /// title and message; neither names the file or its folder, and the course is as it was.
    /// </summary>
    [Fact]
    public async Task ARestoreOfABackupThatWillNotUnpackSaysItCouldNotBeOpened()
    {
        const string plainTextName = "ICS3U_backup_2026-12-06_101500.zip";
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(shelf);
        string plainText = Path.Combine(shelf, plainTextName);
        Write(plainText, "This is not a backup, only a few words of plain text.\n");
        BackupItem item = BackupItem.From(plainText, Code)!;
        Course current = Workspace.DiscoverCourses(Folder).First(found => found.Code == Code);
        SortedDictionary<string, string> before = FilesIn(CourseFolder);

        var refused = await Assert.ThrowsAsync<CourseRestorer.BackupWillNotUnpack>(
            () => CourseRestorer.RestoreWholeCourse(item, current, Courses));
        (string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore(Code, refused);

        Assert.Equal(RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle, title);
        Assert.Equal(RestoreWholeCourseWording.BackupCouldNotBeOpened, message);
        Assert.NotEqual("", title);
        foreach (string said in new[] { title, message })
        {
            Assert.DoesNotContain("\\", said, StringComparison.Ordinal);
            Assert.DoesNotContain("_backups", said, StringComparison.Ordinal);
            Assert.DoesNotContain(plainTextName, said, StringComparison.Ordinal);
        }
        AssertSameFiles(before, FilesIn(CourseFolder), "the course as it was");
    }

    /// <summary>A guard, green on the base: a whole zip never makes the store.</summary>
    [Fact]
    public void AWholeZipNeverTouchesTheStore()
    {
        string otherCourses = Workspace.CoursesDirectory(Path.Combine(_root, "wf2"));
        string course = Path.Combine(otherCourses, Code);
        WriteCourse(course, "LIVE");
        Write(Path.Combine(course, "Media", "diagram.png"), "LIVE diagram\n");
        SortedDictionary<string, string> live = FilesIn(course);
        string whole = Path.Combine(_root, "ICS3U whole.zip");
        CourseArchiver.ZipFolder(course, whole);
        Write(Path.Combine(course, "index.md"), "CHANGED front page\n");

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(whole, Code, otherCourses, RestoreSwap.Hooks.Real);

        AssertSameFiles(live, FilesIn(course), "the course as the whole zip holds it");
        Assert.Empty(restored.PicturesNotPutBack);
        Assert.False(Directory.Exists(new SharedMediaStore(otherCourses).StoreFolder), "_backups\\.shared-media was made");
    }

    // MARK: - Functions: helpers

    private void EmptyTheStore()
    {
        Directory.Delete(_store.FilesFolder, recursive: true);
        Directory.CreateDirectory(_store.FilesFolder);
    }

    private string StoreFileOf(string mediaPath)
    {
        foreach (SharedMediaList.MediaFile file in _written.List.Media)
        {
            if (file.Path == mediaPath)
            {
                return Path.Combine(_store.StoreFolder, SharedMediaNames.StoreFileOf(file.Sha256).Replace('/', Path.DirectorySeparatorChar));
            }
        }
        throw new InvalidOperationException("not listed: " + mediaPath);
    }

    /// <summary>Whether a sweep could take the store's lock now; let go at once when it could.</summary>
    private bool SweepCouldRun()
    {
        SharedMediaLock? sweep = SharedMediaLock.ExclusiveIfFree(_store.LockPath);
        if (sweep is null)
        {
            return false;
        }
        sweep.Dispose();
        return true;
    }

    /// <summary>The course archived into its backups folder, as the door archives it first.</summary>
    private string ArchiveTheCourse()
    {
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        Directory.CreateDirectory(shelf);
        string archive = Path.Combine(shelf, "ICS3U_2026-11-14_0315" + Guid.NewGuid().ToString("N").Substring(0, 2) + ".zip");
        CourseArchiver.ZipFolder(CourseFolder, archive);
        return archive;
    }

    private bool NothingLeftInRestoring()
    {
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        return !Directory.Exists(restoring) || !Directory.EnumerateFileSystemEntries(restoring).Any();
    }

    private List<string> TrailLinesContaining(string text)
    {
        List<string> found = [];
        if (!File.Exists(TrailPath))
        {
            return found;
        }
        foreach (string line in File.ReadAllLines(TrailPath))
        {
            if (line.Contains(text, StringComparison.Ordinal))
            {
                found.Add(line);
            }
        }
        return found;
    }

    private static bool HoldsAMarker(string folder)
    {
        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(path) == SharedMediaNames.Marker)
            {
                return true;
            }
        }
        return false;
    }

    private static SortedDictionary<string, string> FilesIn(string folder)
    {
        SortedDictionary<string, string> files = new(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
        {
            return files;
        }
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        }
        return files;
    }

    private static void AssertSameFiles(SortedDictionary<string, string> expected, SortedDictionary<string, string> found, string what)
    {
        List<string> expectedLines = [];
        foreach (KeyValuePair<string, string> pair in expected)
        {
            expectedLines.Add(pair.Key + "=" + pair.Value.Trim());
        }
        List<string> foundLines = [];
        foreach (KeyValuePair<string, string> pair in found)
        {
            foundLines.Add(pair.Key + "=" + pair.Value.Trim());
        }
        Assert.True(expectedLines.SequenceEqual(foundLines),
            what + ": expected [" + string.Join("; ", expectedLines) + "], found [" + string.Join("; ", foundLines) + "]");
    }

    private static void WriteCourse(string folder, string tag)
    {
        Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        Write(Path.Combine(folder, "Concepts", "Unit 1", "Concept 1.md"), tag + " concept\n");
        Write(Path.Combine(folder, "index.md"), tag + " front page\n");
        Write(Path.Combine(folder, "section1", "All Classes", "Unit 1, Day 1.md"), tag + " class\n");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

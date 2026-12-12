using System.Security.Cryptography;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// A small backup's pictures are found before the course changes, and put back
/// exactly (#912 W6): <c>course-management.json</c> → <c>backups.sharedMedia.restoreRule</c>
/// and the mac's <c>beginRestore</c>, <c>SharedMediaRestore.fill</c> and the marker
/// door. A translation of the mac's <c>SharedMediaStoreTests</c>:
/// <c>testASmallBackupRestoresExactlyWhatAWholeZipRestores</c> (without its link, loop
/// and Unicode-form rows), the restore half of the damaged-file test,
/// <c>folderPart</c> on the <c>/</c> unit, the marker door, a damaged list naming the
/// backup, <c>testARestoreFillsFromALockedLiveCourse</c>, and the lock half of
/// <c>testTheSweepNeverRunsWhileARestoreOrABackupHoldsTheStore</c>.
/// Every unpack goes through <see cref="RestoreSwap.UnpackBesideTheCourses"/>, as a
/// restore unpacks, so the marker at the zip's root is kept as it will be.
/// </summary>
public sealed class SharedMediaRestoreTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    /// <summary>Every entry at every depth, hidden and system ones included.</summary>
    private static readonly EnumerationOptions EveryEntry = new()
    {
        AttributesToSkip = 0,
        RecurseSubdirectories = true,
        IgnoreInaccessible = false,
    };

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-restore-");

    private readonly List<SharedMediaRestore> _restores = [];

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (SharedMediaRestore restore in _restores)
        {
            restore.End();
        }
        try { ReferenceLock.Unlock(_root); } catch { }
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the tests ------------------------------------------------------

    [Fact]
    public void ASmallBackupRestoresExactlyWhatAWholeZipRestores()
    {
        string courses = Path.Combine(_root, "courses");
        string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
        string wholeZip = Path.Combine(_root, "whole.zip");
        CourseArchiver.ZipFolder(course, wholeZip);
        var store = new SharedMediaStore(courses);
        string name = SharedMediaWriterTests.Name(0);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, name);

        string wholeOut = Path.Combine(_root, "whole-out");
        string smallOut = Path.Combine(_root, "small-out");
        string wholePayload = RestoreSwap.UnpackBesideTheCourses(wholeZip, Code, wholeOut, null);
        string smallPayload = RestoreSwap.UnpackBesideTheCourses(written.ZipPath, Code, smallOut, null);
        Assert.Null(SharedMediaStore.ListInUnpackedBackup(wholeOut, "whole"));
        SharedMediaList list = SharedMediaStore.ListInUnpackedBackup(smallOut, name)!;
        Assert.NotNull(list);

        SharedMediaRestore restore = Begin(store, list, course);
        Assert.Empty(restore.Missing);
        SharedMediaRestore.Filled filled = restore.Fill(smallPayload, name);
        restore.End();
        Assert.Empty(filled.Missing);
        Assert.False(File.Exists(Path.Combine(smallOut, SharedMediaNames.Marker)), "the marker goes");
        Assert.False(File.Exists(Path.Combine(smallPayload, SharedMediaNames.Marker)),
            "the restored course carries no file the teacher did not make");

        // Files: by ordinal name, and bytes.
        SortedDictionary<string, string> smallFiles = FilesIn(smallPayload);
        SortedDictionary<string, string> wholeFiles = FilesIn(wholePayload);
        Assert.Equal(wholeFiles, smallFiles);
        Assert.Contains("Media/.hidden", smallFiles.Keys);
        Assert.Contains("Media/empty file.txt", smallFiles.Keys);

        // Folders: the whole zip writes no folder entries, so the small one's are the
        // whole one's together with every folder the list names (W4's notes).
        SortedSet<string> expectedFolders = FoldersIn(wholePayload);
        foreach (SharedMediaList.MediaFolder folder in list.Folders)
        {
            expectedFolders.Add(folder.Path);
        }
        SortedSet<string> smallFolders = FoldersIn(smallPayload);
        Assert.Equal(expectedFolders, smallFolders);
        Assert.Contains("Media/empty folder", smallFolders);

        // Dates: each Media file comes back with the original's, to the millisecond.
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            string relative = file.Path.Replace('/', '\\');
            DateTime original = File.GetLastWriteTimeUtc(Path.Combine(course, relative));
            DateTime restored = File.GetLastWriteTimeUtc(Path.Combine(smallPayload, relative));
            Assert.True(Math.Abs((original - restored).TotalMilliseconds) < 1.0,
                $"{file.Path}: {original:O} came back as {restored:O}");
        }
    }

    [Fact]
    public void ADamagedStoreFileIsNamedMissingAndTheCoursesCopyIsUsed()
    {
        string courses = Path.Combine(_root, "courses");
        string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        SharedMediaList.MediaFile target = FileNamed("Media/sub/c.jpg", written.List);
        string kept = KeptPath(store, target.Sha256);
        File.WriteAllBytes(kept, new byte[target.Size]);

        SharedMediaRestore noCourse = Begin(store, written.List, null);
        Assert.Equal(["Media/sub/c.jpg"], noCourse.Missing);
        Assert.True(noCourse.CanBeRestored);
        string payload = Path.Combine(_root, "staging", Code);
        SharedMediaRestore.Filled filled = noCourse.Fill(payload, "x");
        noCourse.End();
        Assert.Equal(noCourse.Missing, filled.Missing);
        Assert.False(File.Exists(Path.Combine(payload, "Media", "sub", "c.jpg")));

        SharedMediaRestore withCourse = Begin(store, written.List, course);
        Assert.Empty(withCourse.Missing);
        withCourse.End();

        // Found good, then damaged before it is copied: counted missing, never skipped.
        File.Copy(Path.Combine(course, "Media", "sub", "c.jpg"), kept, overwrite: true);
        SharedMediaRestore foundGood = Begin(store, written.List, null);
        Assert.Empty(foundGood.Missing);
        File.WriteAllBytes(kept, new byte[target.Size]);
        string secondPayload = Path.Combine(_root, "staging 2", Code);
        SharedMediaRestore.Filled secondFilled = foundGood.Fill(secondPayload, "x");
        foundGood.End();
        Assert.Equal(["Media/sub/c.jpg"], secondFilled.Missing);
        Assert.False(File.Exists(Path.Combine(secondPayload, "Media", "sub", "c.jpg")));
        Assert.Equal(written.List.Media.Count - 1, secondFilled.FilesPutBack);
    }

    [Fact]
    public void TheSearchOfTheCourseLooksUnderEveryName()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), "the only picture");
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        File.Delete(KeptPath(store, FileNamed("Media/a.png", written.List).Sha256));
        // Its only copy left in the course is under a name the whole zip leaves out.
        Directory.CreateDirectory(Path.Combine(course, "Media", "build"));
        File.Move(Path.Combine(course, "Media", "a.png"), Path.Combine(course, "Media", "build", "a.png"));

        SharedMediaRestore restore = Begin(store, written.List, course);

        Assert.Empty(restore.Missing);   // the mac's search walks with namesLeftOut: []
    }

    [Fact]
    public void ADoorThatDoesNotPutTheMediaBackIsRefused()
    {
        string courses = Path.Combine(_root, "courses");
        string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        string staging = Path.Combine(_root, "staging");
        string payload = RestoreSwap.UnpackBesideTheCourses(written.ZipPath, Code, staging, null);

        var problem = Assert.Throws<SharedMediaProblem>(
            () => SharedMediaStore.RefuseUnlessItsMediaWasPutBack(staging, written.List.BackupName));
        Assert.Equal(SharedMediaProblemCase.MediaNotPutBack, problem.Case);
        Assert.Equal(written.List.BackupName, problem.Named);

        SharedMediaList list = SharedMediaStore.ListInUnpackedBackup(staging, written.List.BackupName)!;
        SharedMediaRestore restore = Begin(store, list, null);
        restore.Fill(payload, list.BackupName);
        restore.End();
        SharedMediaStore.RefuseUnlessItsMediaWasPutBack(staging, list.BackupName);

        string wholeZip = Path.Combine(_root, "whole.zip");
        CourseArchiver.ZipFolder(course, wholeZip);
        string wholeStaging = Path.Combine(_root, "whole staging");
        RestoreSwap.UnpackBesideTheCourses(wholeZip, Code, wholeStaging, null);
        SharedMediaStore.RefuseUnlessItsMediaWasPutBack(wholeStaging, "whole.zip");
    }

    [Fact]
    public void ADamagedListNamesTheBackup()
    {
        string staging = Path.Combine(_root, "staging");
        Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, SharedMediaNames.Marker), "not a list");

        var problem = Assert.Throws<SharedMediaProblem>(() => SharedMediaStore.ListInUnpackedBackup(
            staging, "ICS3U_backup_2026-11-13_183800_shared-media.zip"));
        Assert.Equal(SharedMediaProblemCase.ListUnreadable, problem.Case);
        Assert.Contains("ICS3U", problem.Message);
        Assert.DoesNotContain(SharedMediaNames.Marker, problem.Message);
    }

    [Fact]
    public void ARestoreFillsFromALockedLiveCourse()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{\"courseCode\": \"ICS3U\"}");
        SharedMediaWriterTests.Write(Path.Combine(course, "section1", "Unit 1", "Day 1.md"), "# Day 1\n");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "diagram.png"), RandomNumberGenerator.GetBytes(3000));
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "unit 2", "graph.png"), RandomNumberGenerator.GetBytes(4000));
        var store = new SharedMediaStore(courses);
        string name = "ICS3U_backup_2026-12-07_101500_shared-media.zip";
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, name);
        foreach (SharedMediaList.MediaFile file in written.List.Media)
        {
            SharedMediaFiles.Remove(KeptPath(store, file.Sha256));
        }
        ReferenceLock.Lock(course);
        Assert.True(ReferenceLock.IsLocked(Path.Combine(course, "Media", "unit 2", "graph.png")));

        string outFolder = Path.Combine(_root, "out");
        string payload = RestoreSwap.UnpackBesideTheCourses(written.ZipPath, Code, outFolder, null);
        SharedMediaList list = SharedMediaStore.ListInUnpackedBackup(outFolder, name)!;
        SharedMediaRestore restore = Begin(store, list, course);
        Assert.Empty(restore.Missing);
        SharedMediaRestore.Filled filled = restore.Fill(payload, name);
        restore.End();

        Assert.Empty(filled.Missing);
        Assert.Equal(2, filled.FilesTakenFromTheCourse);
        foreach (string file in Directory.EnumerateFiles(payload, "*", SearchOption.AllDirectories))
        {
            Assert.False(Path.GetFileName(file).StartsWith(SharedMediaFiles.IncomingPrefix, StringComparison.Ordinal), file);
        }
        foreach (string path in new[] { "Media\\diagram.png", "Media\\unit 2\\graph.png" })
        {
            string restored = Path.Combine(payload, path);
            Assert.Equal(File.ReadAllBytes(Path.Combine(course, path)), File.ReadAllBytes(restored));
            Assert.False(ReferenceLock.IsLocked(restored), path + " comes back unlocked");
            Assert.Equal(0, (int)(File.GetAttributes(restored) & FileAttributes.ReadOnly));
        }
    }

    [Fact]
    public void ARestoreHoldsTheStoreUntilItEnds()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(1000));
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));

        SharedMediaRestore holding = Begin(store, written.List, null);
        using (SharedMediaLock? whileHeld = SharedMediaLock.ExclusiveIfFree(store.LockPath))
        {
            Assert.Null(whileHeld);
        }
        holding.End();
        holding.Dispose();   // twice is harmless
        using SharedMediaLock? afterwards = SharedMediaLock.ExclusiveIfFree(store.LockPath);
        Assert.NotNull(afterwards);
    }

    [Fact]
    public void APathIsCutOnTheSlashOnly()
    {
        Assert.Equal("Media/sub", SharedMediaRestore.FolderPart("Media/sub/̈x.png"));
        Assert.Equal("Media", SharedMediaRestore.FolderPart("Media/̈x.png"));
        Assert.Equal("", SharedMediaRestore.FolderPart("x.png"));
    }

    [Fact]
    public void PathsNotHeldNamesOnlyWhatTheStoreLacks()
    {
        string courses = Path.Combine(_root, "courses");
        string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);
        string name = SharedMediaWriterTests.Name(0);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, name);
        Assert.Empty(store.PathsNotHeld(written.List));

        SharedMediaFiles.Remove(KeptPath(store, FileNamed("Media/sub/c.jpg", written.List).Sha256));

        Assert.Equal(["Media/sub/c.jpg"], store.PathsNotHeld(written.List));
        // The same, through the store a backup's own place names and the list inside its zip.
        SharedMediaStore forBackup = SharedMediaStore.ForBackup(written.ZipPath);
        Assert.Equal(Path.GetFullPath(courses), Path.GetFullPath(forBackup.CoursesFolder));
        Assert.Equal(["Media/sub/c.jpg"], forBackup.PathsNotHeld(SharedMediaStore.ListInsideZip(written.ZipPath)));
        Assert.Equal(name, store.ListOfBackupNamed(name, null).BackupName);
    }

    // ---- Functions: helpers --------------------------------------------------------

    private SharedMediaRestore Begin(SharedMediaStore store, SharedMediaList list, string? course)
    {
        SharedMediaRestore restore = store.BeginRestore(list, course);
        _restores.Add(restore);
        return restore;
    }

    private static string KeptPath(SharedMediaStore store, string checksum) =>
        Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum).Replace('/', '\\'));

    private static SharedMediaList.MediaFile FileNamed(string path, SharedMediaList list)
    {
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            if (file.Path == path)
            {
                return file;
            }
        }
        throw new InvalidOperationException(path + " is not listed");
    }

    /// <summary>Every file under <paramref name="folder"/>, by its <c>/</c> path, with its checksum.</summary>
    private static SortedDictionary<string, string> FilesIn(string folder)
    {
        SortedDictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", EveryEntry))
        {
            files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = SharedMediaFiles.Checksum(file) ?? "(unreadable)";
        }
        return files;
    }

    /// <summary>Every folder under <paramref name="folder"/>, by its <c>/</c> path.</summary>
    private static SortedSet<string> FoldersIn(string folder)
    {
        SortedSet<string> folders = new(StringComparer.Ordinal);
        foreach (string sub in Directory.EnumerateDirectories(folder, "*", EveryEntry))
        {
            folders.Add(Path.GetRelativePath(folder, sub).Replace('\\', '/'));
        }
        return folders;
    }
}

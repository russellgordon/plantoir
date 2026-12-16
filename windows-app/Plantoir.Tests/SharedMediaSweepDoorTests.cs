using System.Security.Cryptography;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W14, the mac's <c>SharedMediaSweepDoorTests</c> (785b-8): every door that removes a
/// backup's zip is followed by exactly one sweep of the working folder's shared Media store,
/// started by <see cref="SharedMediaSweeping.Start"/> on a thread-pool thread; a picture any
/// remaining backup, or any step on the Undo list, needs survives every door; the sweep never
/// waits for the store's lock and writes its own trail line; and nothing else deletes in the
/// store. Russell's ruling of 2026-12-11 is test 10: a deleted backup brought back by Undo
/// comes back complete with its pictures. Every test works in a scratch working folder of its
/// own, with small backups written by the real writer (as the mac's door tests write them) and
/// this computer's sweep record saying every picture was found unneeded 15 days ago, so the
/// door's own sweep decides; the sweep's store comes from the watch's factory, with this
/// computer's name and no writer running. No timed wait: each started sweep is awaited.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SharedMediaSweepDoorTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private const string ThisPc = "THIS-PC";
    private const string NameOfA = "ICS3U_backup_2026-11-10_090000_menu-section1_shared-media.zip";
    private const string NameOfB = "ICS3U_backup_2026-11-11_090000_menu-section1_shared-media.zip";
    private const string NameOfTheOtherComputers = "ICS3U_backup_2026-11-09_090000_assistant-section1_shared-media.zip";
    private const string NameOfAWholeBackup = "ICS3U_backup_2026-11-08_090000.zip";
    private const string NameOfC = "ICS3U_backup_2026-12-04_090000_menu-section1_shared-media.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-w14-");
    private readonly List<IDisposable> _held = [];
    private readonly Dictionary<string, string> _checksums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _pictures = new(StringComparer.Ordinal);
    private SharedMediaSweeping.Watch _watch = new();
    private string _folder = "";

    // ---- Computed properties -------------------------------------------------------

    private string Courses => Workspace.CoursesDirectory(_folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string BackupsOfTheCourse => Path.Combine(Courses, "_backups", Code);
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    // ---- Initializer ---------------------------------------------------------------

    public SharedMediaSweepDoorTests()
    {
        CourseActivity.Reset();
        CourseRestorer.JustAfterTheArchive = null;
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    public void Dispose()
    {
        try { _watch.LastStarted?.Wait(); } catch { }
        foreach (IDisposable held in _held)
        {
            try { held.Dispose(); } catch { }
        }
        SharedMediaSweeping.Watching.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        CourseRestorer.JustAfterTheArchive = null;
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // ---- Functions: every door is followed by one sweep ----------------------------

    [Fact]
    public async Task DeletingOneBackupIsFollowedByOneSweep()
    {
        MakeFixture("one");
        string zipOfA = Path.Combine(BackupsOfTheCourse, NameOfA);
        var aWasThereAtTheStart = new List<bool>();
        _watch.WhenStarting = (string _) => aWasThereAtTheStart.Add(File.Exists(zipOfA));

        BackupDeleter.Outcome outcome = TestBackupDeleter.Delete([Item(NameOfA)], new HashSet<string>(), Courses);

        Assert.Single(outcome.Deleted);
        Assert.Equal(new[] { false }, aWasThereAtTheStart);
        Assert.Equal(1, _watch.StartCount);
        await TheStartedSweep();
        AssertOnlyQIsGone(unlessHeldByTheDeleteStep: true);
        AssertTheOtherBackupsRestoreWhole();
    }

    [Fact]
    public async Task DeletingSeveralIsFollowedByOneSweep()
    {
        MakeFixture("several");

        BackupDeleter.Outcome outcome = TestBackupDeleter.Delete([Item(NameOfA), Item(NameOfAWholeBackup)], new HashSet<string>(), Courses);

        Assert.Equal(2, outcome.Deleted.Count);
        Assert.Equal(1, _watch.StartCount);
        await TheStartedSweep();
        AssertOnlyQIsGone(unlessHeldByTheDeleteStep: true);
        AssertTheOtherBackupsRestoreWhole();
    }

    [Fact]
    public async Task PruningIsFollowedByOneSweep()
    {
        MakeFixture("prune");
        // A sixth menu copy: A, the oldest, is the one pruned.
        File.WriteAllBytes(Path.Combine(BackupsOfTheCourse, "ICS3U_backup_2026-11-12_090003_menu-section1.zip"), [1, 2, 3]);

        CourseArchiver.PruneBackups(Code, Courses);

        Assert.Equal(1, _watch.StartCount);
        Assert.False(File.Exists(Path.Combine(BackupsOfTheCourse, NameOfA)), "A, the oldest menu copy, is pruned");
        Assert.True(File.Exists(Path.Combine(BackupsOfTheCourse, NameOfB)));
        await TheStartedSweep();
        AssertOnlyQIsGone();
        AssertTheOtherBackupsRestoreWhole();
    }

    /// <summary>
    /// The window's opening of a folder is <c>WorkspaceViewModel.PointAtFolder</c>, in the app
    /// project, which a test class cannot reach without the interface: the call is pinned by a
    /// source read, and the behaviour half is the starter on the store.
    /// </summary>
    [Fact]
    public async Task OpeningTheFolderSweeps()
    {
        string viewModelFile = Path.Combine(WindowsApp, "Plantoir", "ViewModels", "WorkspaceViewModel.cs");
        string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(viewModelFile), "Plantoir/ViewModels/WorkspaceViewModel.cs");
        string pointAtFolder = MethodBody(code, "private string? PointAtFolder(string path)");
        int reload = pointAtFolder.IndexOf("Reload();", StringComparison.Ordinal);
        int start = pointAtFolder.IndexOf("SharedMediaSweeping.Start(Workspace.CoursesDirectory(path))", StringComparison.Ordinal);
        Assert.True(reload >= 0 && start > reload, "PointAtFolder does not start one sweep after it reads the folder");
        Assert.DoesNotContain("SharedMediaSweeping.Start(", MethodBody(code, "public void Reload()"));

        MakeFixture("open");
        File.Delete(Path.Combine(BackupsOfTheCourse, NameOfA));
        SharedMediaSweeping.Start(Courses);

        Assert.Equal(1, _watch.StartCount);
        await TheStartedSweep();
        AssertOnlyQIsGone();
        AssertTheOtherBackupsRestoreWhole();
    }

    /// <summary>The survival half (p, r and s, and B's and the other computer's restores) is green on the base: no door sweeps there. Red through q.</summary>
    [Fact]
    public async Task APictureAnyRemainingBackupNeedsSurvivesEveryDoor()
    {
        foreach (string door in new[] { "one", "several", "prune", "open" })
        {
            MakeFixture("survives-" + door);
            if (door == "one")
            {
                TestBackupDeleter.Delete([Item(NameOfA)], new HashSet<string>(), Courses);
            }
            else if (door == "several")
            {
                TestBackupDeleter.Delete([Item(NameOfA), Item(NameOfAWholeBackup)], new HashSet<string>(), Courses);
            }
            else if (door == "prune")
            {
                File.WriteAllBytes(Path.Combine(BackupsOfTheCourse, "ICS3U_backup_2026-11-12_090003_menu-section1.zip"), [1, 2, 3]);
                CourseArchiver.PruneBackups(Code, Courses);
            }
            else
            {
                File.Delete(Path.Combine(BackupsOfTheCourse, NameOfA));
                SharedMediaSweeping.Start(Courses);
            }
            await TheStartedSweep();
            foreach (string picture in new[] { "p", "r", "s" })
            {
                Assert.True(File.Exists(StorePathOf(picture)), $"{picture} survives the door {door}");
            }
            if (door is "one" or "several")
                Assert.True(File.Exists(StorePathOf("q")) && QIsHeldByAStep(), $"q, needed by A alone, is kept by the delete's step after the door {door}");
            else
                Assert.False(File.Exists(StorePathOf("q")), $"q, needed by A alone, is gone after the door {door}");
            AssertTheOtherBackupsRestoreWhole();
        }
    }

    [Fact]
    public async Task NothingIsDeletedWhenAListCannotBeRead()
    {
        MakeFixture("unreadable");
        var store = new SharedMediaStore(Courses);
        File.WriteAllText(Path.Combine(store.StoreFolder, SharedMediaNames.BackupListOf(NameOfB).Replace('/', Path.DirectorySeparatorChar)), "{");
        File.WriteAllBytes(Path.Combine(BackupsOfTheCourse, NameOfB), [1, 2, 3]);
        List<string> filesBefore = FilesIn(store.FilesFolder);

        TestBackupDeleter.Delete([Item(NameOfA)], new HashSet<string>(), Courses);
        SharedMediaStore.SweepResult first = await TheStartedSweep();

        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.ABackupCouldNotBeRead, first.KeptEverything?.Reason);
        Assert.Equal(filesBefore, FilesIn(store.FilesFolder));
        Assert.Equal(new[] { "removed no pictures: " + NameOfB + " could not be read" }, KeptLines());

        TestBackupDeleter.Delete([Item(NameOfAWholeBackup)], new HashSet<string>(), Courses);
        await TheStartedSweep();
        Assert.Single(KeptLines());
    }

    [Fact]
    public async Task TheSweepNeverWaitsForTheLock()
    {
        MakeFixture("busy");
        var store = new SharedMediaStore(Courses);
        _held.Add(SharedMediaLock.Shared(store.LockPath));

        // A whole backup: its step holds no pictures, so the store's lock is not asked for.
        TestBackupDeleter.Delete([Item(NameOfAWholeBackup)], new HashSet<string>(), Courses);
        Assert.NotNull(_watch.LastStarted);
        SharedMediaStore.SweepResult result = await _watch.LastStarted!;

        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, result.KeptEverything?.Reason);
        Assert.True(File.Exists(StorePathOf("q")));
        Assert.DoesNotContain("removed no pictures", Trail());
    }

    [Fact]
    public async Task TheSweepRunsOffTheCallersThread()
    {
        MakeFixture("thread");
        int caller = Environment.CurrentManagedThreadId;
        int? sweptOn = null;
        bool? onThePool = null;
        Func<string, SharedMediaStore> make = _watch.MakeStore!;
        _watch.MakeStore = (string courses) =>
        {
            sweptOn = Environment.CurrentManagedThreadId;
            onThePool = Thread.CurrentThread.IsThreadPoolThread;
            return make(courses);
        };

        TestBackupDeleter.Delete([Item(NameOfA)], new HashSet<string>(), Courses);
        await TheStartedSweep();

        Assert.True(onThePool, "the sweep ran on a thread-pool thread");
        Assert.NotEqual(caller, sweptOn);
    }

    /// <summary>
    /// The mac's 196 to 213 at the door: A (x) written 20 days ago and its zip removed; a sweep
    /// 15 days ago found x unneeded; C (x) written 3 days ago; every sweep while C was here found
    /// the store busy; C is deleted now. The wait runs from the latest moment x stopped being
    /// needed, so the delete's sweep keeps x.
    /// </summary>
    [Fact]
    public async Task APictureListedAgainWaitsAgainAfterItsBackupIsDeleted()
    {
        StartWatching("listed-again");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        WriteCourse();
        PutMedia(["x"]);
        SharedMediaStore.Written a = StoreAt(now.AddDays(-20), ThisPc).WriteSmallBackup(CourseFolder, Code, NameOfA);
        NoteChecksums(a);
        File.Delete(a.ZipPath);
        SharedMediaStore.SweepResult firstFound = StoreAt(now.AddDays(-15), ThisPc).Sweep();
        Assert.Equal(1, firstFound.FilesFoundUnneededForTheFirstTime);
        StoreAt(now.AddDays(-3), ThisPc).WriteSmallBackup(CourseFolder, Code, NameOfC);

        SharedMediaLock held = SharedMediaLock.Shared(new SharedMediaStore(Courses).LockPath);
        SharedMediaStore.SweepResult opening = await SharedMediaSweeping.Start(Courses);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, opening.KeptEverything?.Reason);
        held.Dispose();

        TestBackupDeleter.Delete([Item(NameOfC)], new HashSet<string>(), Courses);
        SharedMediaStore.SweepResult deletes = await TheStartedSweep();

        Assert.Null(deletes.KeptEverything);
        Assert.True(File.Exists(StorePathOf("x")), "x waits again from the delete's sweep, not from 15 days ago");
    }

    /// <summary>
    /// Russell, 2026-12-11: a deleted backup brought back by Undo comes back complete with its
    /// pictures, and the tidying never removes a picture an Undo could still need. Since #899
    /// W9d the delete's own step holds A's pictures (the door's <c>KeepForUndo</c>, before the
    /// zip leaves); the test's copy of A's zip stands for the one in the Recycle Bin.
    /// </summary>
    [Fact]
    public async Task ADeletedBackupComesBackWithItsPicturesWhileAnUndoStepNamesThem()
    {
        MakeFixture("undo");
        DateTimeOffset deletedAt = DateTimeOffset.UtcNow;
        var store = new SharedMediaStore(Courses, () => deletedAt, ThisPc, processIsRunning: (int pid) => false);
        string zipOfA = Path.Combine(BackupsOfTheCourse, NameOfA);
        string recycled = Path.Combine(_root, "recycled-" + NameOfA);
        File.Copy(zipOfA, recycled);

        TestBackupDeleter.Delete([Item(NameOfA)], new HashSet<string>(), Courses);
        string hold = Assert.Single(Directory.GetFiles(Path.Combine(store.StoreFolder, "lists"), "undo-*.json"));
        string stepId = Path.GetFileNameWithoutExtension(hold)["undo-".Length..];
        Assert.Contains(_checksums["q"], File.ReadAllText(hold));
        Assert.NotNull(_watch.LastStarted);
        await TheStartedSweep();
        Assert.True(File.Exists(StorePathOf("q")), "q is kept by the step's list at the delete's sweep");
        foreach (int days in new[] { 15, 30, 60 })
        {
            StoreAt(deletedAt.AddDays(days), ThisPc).Sweep();
            Assert.True(File.Exists(StorePathOf("q")), $"q is kept by the step's list {days} days on");
        }

        File.Copy(recycled, zipOfA);
        RemoveTheCoursesMedia();
        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(zipOfA, Code, Courses, RestoreSwap.Hooks.Real);
        Assert.Empty(restored.PicturesNotPutBack);
        // A sweep the restore's own copy may have started is let finish, so the later sweeps decide.
        if (_watch.LastStarted is not null) await _watch.LastStarted;
        Assert.Equal(_pictures["q"], File.ReadAllBytes(Path.Combine(CourseFolder, "Media", "q.png")));
        Assert.Equal(_pictures["p"], File.ReadAllBytes(Path.Combine(CourseFolder, "Media", "p.png")));

        File.Delete(zipOfA);
        store.ReleaseForUndo(stepId);
        StoreAt(deletedAt.AddDays(61), ThisPc).Sweep();
        Assert.True(File.Exists(StorePathOf("q")), "q starts its wait when the step leaves the list");
        StoreAt(deletedAt.AddDays(76), ThisPc).Sweep();
        Assert.False(File.Exists(StorePathOf("q")), "q goes after its wait once the step has left the list");
    }

    // ---- Functions: guards ---------------------------------------------------------

    /// <summary>The sweep and its starter name no Undo door, journal, history or step, and the starter writes nothing itself.</summary>
    [Fact]
    public void TheSweepIsNeverAnUndoStep()
    {
        foreach (string relative in new[] { "Plantoir.Core/SharedMedia/SharedMediaSweeping.cs", "Plantoir.Core/SharedMedia/SharedMediaStore.Sweep.cs" })
        {
            string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(Path.Combine(WindowsApp, relative)), relative);
            foreach (string undoType in new[] { "UndoDoor", "UndoJournal", "UndoHistory", "UndoStep" })
            {
                Assert.False(code.Contains(undoType, StringComparison.Ordinal), $"{relative} names {undoType}");
            }
        }
        string starter = UndoWriterScanTests.WithoutComments(
            File.ReadAllText(Path.Combine(WindowsApp, "Plantoir.Core", "SharedMedia", "SharedMediaSweeping.cs")), "SharedMediaSweeping.cs");
        foreach (string writing in new[] { "File.", "Directory.", "FileStream", "ActivityTrail." })
        {
            Assert.False(starter.Contains(writing, StringComparison.Ordinal), $"SharedMediaSweeping.cs uses {writing}");
        }
    }

    /// <summary>
    /// Owed item 2: every delete that can reach a path under <c>.shared-media</c> is the sweep's,
    /// <c>ReleaseForUndo</c>'s, or the store's own temporary files; no delete outside the store's
    /// own files names the store, and no recursive delete anywhere names <c>_backups</c>,
    /// <c>BackupsFolder</c> or <c>StoreFolder</c>. A comment-stripped source read, as
    /// <c>UndoWriterScanTests</c> reads.
    /// </summary>
    [Fact]
    public void NothingElseDeletesInTheStore()
    {
        string[] deletes = ["File.Delete(", "Directory.Delete(", "DeleteTree(", "FileSystem.DeleteFile(", "FileSystem.DeleteDirectory(", "SHFileOperation"];
        string[] storeNames = [".shared-media", "StoreFolder", "FilesFolder", "ListsFolder", "PendingFolder", "SharedMediaNames.", "LockPath", "SweepRecordPath"];
        string[] backupFolders = ["_backups", "BackupsFolder", "StoreFolder"];
        var storesOwn = new HashSet<string>(StringComparer.Ordinal)
        {
            "Plantoir.Core/SharedMedia/SharedMediaStore.Sweep.cs",
            "Plantoir.Core/SharedMedia/SharedMediaStore.Undo.cs",
            "Plantoir.Core/SharedMedia/SharedMediaStore.cs",
            "Plantoir.Core/SharedMedia/SharedMediaRestore.cs",
            "Plantoir.Core/SharedMedia/SharedMediaFiles.cs",
        };
        var found = new List<string>();
        foreach (string project in new[] { "Plantoir.Core", "Plantoir", "Plantoir.Mcp" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(WindowsApp, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(WindowsApp, file).Replace('\\', '/');
                if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)) continue;
                string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), relative);
                string[] lines = code.Split('\n');
                for (int index = 0; index < lines.Length; index++)
                {
                    string line = lines[index];
                    bool deleting = false;
                    foreach (string delete in deletes)
                    {
                        if (line.Contains(delete, StringComparison.Ordinal)) deleting = true;
                    }
                    if (!deleting) continue;
                    bool inTheStoresOwnFiles = storesOwn.Contains(relative);
                    if (relative.StartsWith("Plantoir.Core/SharedMedia/", StringComparison.Ordinal) && !inTheStoresOwnFiles)
                    {
                        found.Add($"{relative}:{index + 1}: a delete in the store's folder outside its own files");
                    }
                    if (relative == "Plantoir.Core/SharedMedia/SharedMediaStore.Undo.cs"
                        && !LastMethodBefore(lines, index).Contains("ReleaseForUndo", StringComparison.Ordinal))
                    {
                        found.Add($"{relative}:{index + 1}: a delete in the Undo seam outside ReleaseForUndo");
                    }
                    if (!inTheStoresOwnFiles)
                    {
                        foreach (string name in storeNames)
                        {
                            if (line.Contains(name, StringComparison.Ordinal)) found.Add($"{relative}:{index + 1}: names {name}");
                        }
                    }
                    bool recursive = line.Contains("recursive: true", StringComparison.Ordinal) || line.Contains(", true)", StringComparison.Ordinal)
                                     || line.Contains("DeleteTree(", StringComparison.Ordinal);
                    if (recursive && relative != "Plantoir.Core/SharedMedia/SharedMediaStore.Sweep.cs")
                    {
                        foreach (string name in backupFolders)
                        {
                            if (line.Contains(name, StringComparison.Ordinal)) found.Add($"{relative}:{index + 1}: a recursive delete names {name}");
                        }
                    }
                }
            }
        }
        Assert.True(found.Count == 0, "These deletes can reach the store:\n" + string.Join("\n", found));
    }

    // ---- Functions: the fixture ----------------------------------------------------

    /// <summary>A watch for this test's own flow, with the sweep's store as this computer's, no writer running, at the real time.</summary>
    private void StartWatching(string name)
    {
        _folder = Path.Combine(_root, name);
        _checksums.Clear();
        _watch = new SharedMediaSweeping.Watch
        {
            MakeStore = (string courses) => new SharedMediaStore(courses, null, ThisPc, processIsRunning: (int pid) => false),
        };
        SharedMediaSweeping.Watching.Value = _watch;
    }

    /// <summary>
    /// A working folder with ICS3U and: A (p, q) and B (p, r), small menu copies from this
    /// computer; another computer's small backup (s); three whole menu copies after B, so A is
    /// the oldest of five; and one whole teacher's backup. Written 16 days ago; this
    /// computer's sweep record says every picture was found unneeded 15 days ago, with
    /// another computer seen, so the door's own sweep decides.
    /// </summary>
    private void MakeFixture(string name)
    {
        StartWatching(name);
        DateTimeOffset past = DateTimeOffset.UtcNow.AddDays(-16);
        WriteCourse();
        PutMedia(["p", "q"]);
        NoteChecksums(StoreAt(past, ThisPc).WriteSmallBackup(CourseFolder, Code, NameOfA));
        PutMedia(["p", "r"]);
        NoteChecksums(StoreAt(past, ThisPc).WriteSmallBackup(CourseFolder, Code, NameOfB));
        PutMedia(["s"]);
        NoteChecksums(StoreAt(past, "ANOTHER-PC").WriteSmallBackup(CourseFolder, Code, NameOfTheOtherComputers));
        PutMedia(["p"]);
        foreach (string stamp in new[] { "2026-11-12_090000", "2026-11-12_090001", "2026-11-12_090002" })
        {
            File.WriteAllBytes(Path.Combine(BackupsOfTheCourse, $"ICS3U_backup_{stamp}_menu-section1.zip"), [1, 2, 3]);
        }
        File.WriteAllBytes(Path.Combine(BackupsOfTheCourse, NameOfAWholeBackup), [2, 3, 4]);
        WriteTheSweepRecord();
    }

    private void WriteTheSweepRecord()
    {
        var store = new SharedMediaStore(Courses, null, ThisPc);
        DateTimeOffset fifteenDaysAgo = DateTimeOffset.UtcNow.AddDays(-15);
        var since = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (string checksum in _checksums.Values)
        {
            since[checksum.Substring(0, 2) + "/" + checksum] = fifteenDaysAgo;
        }
        var decision = new SharedMediaSweepRule.Decision
        {
            KeptEverything = null,
            EntriesToDelete = [],
            ListFilesToRemove = [],
            UnneededSince = since,
            SharedWithAnotherComputer = true,
        };
        File.WriteAllBytes(store.SweepRecordPath, SharedMediaStore.SweepRecord.Encode(decision, ThisPc));
    }

    private SharedMediaStore StoreAt(DateTimeOffset moment, string computer) =>
        new(Courses, () => moment, computer, processIsRunning: (int pid) => false);

    private void WriteCourse()
    {
        SharedMediaWriterTests.Write(Path.Combine(CourseFolder, "course_config.json"), $"{{\"course_code\": \"{Code}\"}}");
        SharedMediaWriterTests.Write(Path.Combine(CourseFolder, "index.md"), "front page\n");
        SharedMediaWriterTests.Write(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md"), "class\n");
        Directory.CreateDirectory(BackupsOfTheCourse);
    }

    /// <summary>Makes the course's Media hold exactly the named pictures, each the same bytes every time in this test.</summary>
    private void PutMedia(string[] names)
    {
        RemoveTheCoursesMedia();
        foreach (string name in names)
        {
            if (!_pictures.TryGetValue(name, out byte[]? bytes))
            {
                bytes = RandomNumberGenerator.GetBytes(4_000);
                _pictures[name] = bytes;
            }
            SharedMediaWriterTests.Write(Path.Combine(CourseFolder, "Media", name + ".png"), bytes);
        }
    }

    private void RemoveTheCoursesMedia()
    {
        string media = Path.Combine(CourseFolder, "Media");
        if (Directory.Exists(media)) Directory.Delete(media, recursive: true);
    }

    private void NoteChecksums(SharedMediaStore.Written written)
    {
        foreach (SharedMediaList.MediaFile file in written.List.Media)
        {
            string name = Path.GetFileNameWithoutExtension(file.Path);
            _checksums[name] = file.Sha256;
        }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private async Task<SharedMediaStore.SweepResult> TheStartedSweep()
    {
        Assert.True(_watch.LastStarted is not null, "no sweep was started");
        return await _watch.LastStarted!;
    }

    private BackupItem Item(string name) =>
        BackupItem.From(Path.Combine(BackupsOfTheCourse, name), Code) ?? throw new InvalidOperationException(name + " is not a backup");

    private string StorePathOf(string picture)
    {
        var store = new SharedMediaStore(Courses);
        return Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(_checksums[picture]).Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>q's store file is gone; p's, r's and s's are there byte for byte.</summary>
    private void AssertOnlyQIsGone(bool unlessHeldByTheDeleteStep = false)
    {
        if (unlessHeldByTheDeleteStep)
        {
            // Since #899 W9d the delete is an Undo step that holds A's pictures
            // while it can be undone (the mac's assertOnlyQIsGone(unlessHeldByTheDeleteStep:)).
            Assert.True(File.Exists(StorePathOf("q")), "q, needed by A alone, is kept by the delete's step");
            Assert.True(QIsHeldByAStep(), "the delete's step names q in its hold");
        }
        else Assert.False(File.Exists(StorePathOf("q")), "q, needed by A alone, is gone");
        foreach (string picture in new[] { "p", "r", "s" })
        {
            Assert.Equal(_pictures[picture], File.ReadAllBytes(StorePathOf(picture)));
        }
    }

    /// <summary>Whether a step's hold in the store's lists names q.</summary>
    private bool QIsHeldByAStep()
    {
        string lists = Path.Combine(new SharedMediaStore(Courses).StoreFolder, "lists");
        if (!Directory.Exists(lists)) return false;
        return Directory.GetFiles(lists, "undo-*.json").Any(hold => File.ReadAllText(hold).Contains(_checksums["q"]));
    }

    /// <summary>B and the other computer's backup restore whole, every picture from the store.</summary>
    private void AssertTheOtherBackupsRestoreWhole()
    {
        foreach ((string name, string[] pictures) in new[] { (NameOfB, new[] { "p", "r" }), (NameOfTheOtherComputers, new[] { "s" }) })
        {
            RemoveTheCoursesMedia();
            RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(
                Path.Combine(BackupsOfTheCourse, name), Code, Courses, RestoreSwap.Hooks.Real);
            Assert.Empty(restored.PicturesNotPutBack);
            foreach (string picture in pictures)
            {
                Assert.Equal(_pictures[picture], File.ReadAllBytes(Path.Combine(CourseFolder, "Media", picture + ".png")));
            }
        }
    }

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    private List<string> KeptLines()
    {
        var lines = new List<string>();
        foreach (string line in Trail().Split('\n'))
        {
            int at = line.IndexOf("removed no pictures", StringComparison.Ordinal);
            if (at >= 0) lines.Add(line.Substring(at).TrimEnd('\r'));
        }
        return lines;
    }

    private static List<string> FilesIn(string folder)
    {
        var files = new List<string>();
        if (!Directory.Exists(folder)) return files;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            files.Add(Path.GetRelativePath(folder, file));
        }
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    /// <summary>The text of a method from its signature to its matching closing brace.</summary>
    private static string MethodBody(string code, string signature)
    {
        int at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, "not found: " + signature);
        int open = code.IndexOf('{', at);
        int depth = 0;
        for (int index = open; index < code.Length; index++)
        {
            if (code[index] == '{') depth += 1;
            if (code[index] == '}')
            {
                depth -= 1;
                if (depth == 0) return code.Substring(at, index - at + 1);
            }
        }
        return code.Substring(at);
    }

    /// <summary>The nearest line at or above <paramref name="index"/> that declares a method.</summary>
    private static string LastMethodBefore(string[] lines, int index)
    {
        for (int line = index; line >= 0; line--)
        {
            string text = lines[line].Trim();
            if ((text.StartsWith("public ", StringComparison.Ordinal) || text.StartsWith("private ", StringComparison.Ordinal)
                 || text.StartsWith("internal ", StringComparison.Ordinal)) && text.Contains('('))
            {
                return text;
            }
        }
        return "";
    }
}

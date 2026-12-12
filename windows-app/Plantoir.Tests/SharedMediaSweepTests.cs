using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// The sweep deletes only what the rule decides, and nothing when it cannot be sure
/// (#912 W7a): <c>course-management.json</c> → <c>backups.sharedMedia.sweepRule</c> and
/// the mac's <c>sweep</c> / <c>gatherSweepInputs</c>. A translation of the mac's
/// <c>SharedMediaStoreTests</c>: the sweep half of
/// <c>testACrashAtEveryPointLeavesEveryPublishedBackupWhole</c>, the case half of
/// <c>testTheSweepNeverRunsWhileARestoreOrABackupHoldsTheStore</c>,
/// <c>testABackupInTheCloudOrDamagedStopsTheSweep</c>,
/// <c>testAPictureAnotherComputerHasJustListedAgainIsKept</c> and
/// <c>testWhatACrashMidZipLeavesIsRemovedAfterADay</c>; with Windows' own pins on the
/// record's form, a store that is not there, and a pending list whose writer still runs.
/// A test clock the tests move; no real waiting.
/// </summary>
public sealed class SharedMediaSweepTests : IDisposable
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>The time, moved by a test.</summary>
    private sealed class TestClock
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    }

    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-sweep-");

    private readonly List<IDisposable> _held = [];

    private readonly List<string> _deniedFolders = [];

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (IDisposable held in _held)
        {
            try { held.Dispose(); } catch { }
        }
        foreach (string folder in _deniedFolders)
        {
            ListDenyBitesFactAttribute.Allow(folder);
        }
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the tests ------------------------------------------------------

    [Fact]
    public void EveryPublishedBackupStaysWholeThroughFourDaysOfSweeps()
    {
        SharedMediaStore.WritePoint[] points =
        [
            SharedMediaStore.WritePoint.PendingWritten,
            SharedMediaStore.WritePoint.MediaStored,
            SharedMediaStore.WritePoint.ZipWritten,
            SharedMediaStore.WritePoint.ListCopied,
            SharedMediaStore.WritePoint.ZipPublished,
        ];
        foreach (SharedMediaStore.WritePoint point in points)
        {
            string courses = Path.Combine(_root, "stop-" + point, "courses");
            string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
            var clock = new TestClock();
            var stopping = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false,
                hooks: new SharedMediaStore.Hooks
                {
                    Reached = (SharedMediaStore.WritePoint reached) =>
                    {
                        if (reached == point)
                        {
                            throw new InvalidOperationException("stopped at " + point);
                        }
                    },
                    TidiesUpAfterAFailure = false,
                });
            string name = SharedMediaWriterTests.Name(0);
            Assert.Throws<SharedMediaProblem>(() => stopping.WriteSmallBackup(course, Code, name));
            var sweeper = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false);
            string zip = Path.Combine(courses, "_backups", Code, name);
            bool published = File.Exists(zip);
            Assert.True(published == (point == SharedMediaStore.WritePoint.ZipPublished), point + ": published " + published);

            DateTimeOffset start = clock.Now;
            foreach (int hours in new[] { 0, 25, 50, 75, 100 })
            {
                clock.Now = start.AddHours(hours);
                SharedMediaStore.SweepResult result = sweeper.Sweep();
                Assert.Null(result.KeptEverything);
                Assert.True(EverySmallBackupIsWhole(sweeper, courses), point + ": every published backup is whole after the sweep " + hours + " h on");
            }
            if (published)
            {
                Assert.Empty(sweeper.PathsNotHeld(SharedMediaStore.ListInsideZip(zip)));
            }
            else
            {
                Assert.True(StoreEntryCount(sweeper) == 0, point + ": nothing is left in files");
                Assert.True(LeftoverCount(sweeper, courses) == 0, point + ": no unpublished zip or temporary list");
            }
        }
    }

    [Fact]
    public void TheSweepNeverRunsWhileABackupOrARestoreHoldsTheStore()
    {
        string courses = Path.Combine(_root, "folder", "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(1000));
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        string otherCase = courses.Replace(Path.DirectorySeparatorChar + "folder" + Path.DirectorySeparatorChar,
                                           Path.DirectorySeparatorChar + "FOLDER" + Path.DirectorySeparatorChar);
        Assert.NotEqual(courses, otherCase);
        var throughCase = new SharedMediaStore(otherCase);
        string before = TreeOf(courses);

        SharedMediaRestore holding = store.BeginRestore(written.List, null);
        _held.Add(holding);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, store.Sweep().KeptEverything?.Reason);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, throughCase.Sweep().KeptEverything?.Reason);
        holding.End();

        SharedMediaRestore holdingThroughCase = throughCase.BeginRestore(written.List, null);
        _held.Add(holdingThroughCase);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, store.Sweep().KeptEverything?.Reason);
        holdingThroughCase.End();
        Assert.Equal(before, TreeOf(courses));

        Assert.Null(store.Sweep().KeptEverything);

        SharedMediaStore.SweepResult? during = null;
        var writer = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.MediaStored)
                {
                    during = store.Sweep();
                }
            },
        });
        writer.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(1));
        Assert.NotNull(during);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, during!.KeptEverything?.Reason);
        Assert.Equal(0, during.FilesDeleted);
    }

    [Fact]
    public void ABackupInTheCloudOrDamagedStopsTheSweep()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(1000));
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var store = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false);
        string name = SharedMediaWriterTests.Name(0);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, name);
        string placeholder = Path.Combine(Path.GetDirectoryName(written.ZipPath)!, "." + name + ".icloud");
        File.Move(written.ZipPath, placeholder);
        foreach (int days in new[] { 2, 4, 6 })
        {
            clock.Now = start.AddDays(days);
            store.Sweep();
        }
        Assert.Empty(store.PathsNotHeld(written.List));   // a backup in the cloud keeps its pictures through its list copy

        File.Delete(Path.Combine(store.ListsFolder, "backup-" + name + ".json"));
        clock.Now = start.AddDays(8);
        Assert.Equal(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.ABackupCouldNotBeRead, name),
                     store.Sweep().KeptEverything);

        File.Delete(placeholder);
        File.WriteAllText(written.ZipPath, "not a zip");
        Assert.Equal(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.ABackupCouldNotBeRead, name),
                     store.Sweep().KeptEverything);

        File.Delete(written.ZipPath);
        File.WriteAllText(Path.Combine(store.ListsFolder, "undo-LATER-1.json"), "{\"format\": 2}");
        Assert.Equal(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.AListCouldNotBeRead, "lists/undo-LATER-1.json"),
                     store.Sweep().KeptEverything);
        Assert.Empty(store.PathsNotHeld(written.List));
    }

    [Fact]
    public void APictureAnotherComputerHasJustListedAgainIsKept()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "picture.png"), RandomNumberGenerator.GetBytes(3000));
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var a = new SharedMediaStore(courses, () => clock.Now, "PC-A", (int pid) => false);
        var b = new SharedMediaStore(courses, () => clock.Now, "PC-B", (int pid) => false);

        SharedMediaStore.Written first = a.WriteSmallBackup(course, Code, "ICS3U_backup_2026-11-13_090000_menu-section1_shared-media.zip");
        File.Delete(first.ZipPath);
        clock.Now = start.AddDays(1.1);
        a.Sweep();
        clock.Now = start.AddDays(2.1);
        SharedMediaStore.Written again = b.WriteSmallBackup(course, Code, "ICS3U_backup_2026-11-15_110000_menu-section1_shared-media.zip");
        Assert.Equal(0, again.FilesAdded);

        string aside = Path.Combine(_root, "not yet synced");
        Directory.CreateDirectory(aside);
        string copy = Path.Combine(a.ListsFolder, "backup-" + again.List.BackupName + ".json");
        File.Move(again.ZipPath, Path.Combine(aside, "zip"));
        File.Move(copy, Path.Combine(aside, "copy"));
        clock.Now = start.AddDays(2.15);
        SharedMediaStore.SweepResult result = a.Sweep();
        Assert.Null(result.KeptEverything);
        Assert.Equal(0, result.FilesDeleted);   // the picture B relies on is kept
        File.Move(Path.Combine(aside, "zip"), again.ZipPath);
        File.Move(Path.Combine(aside, "copy"), copy);

        using SharedMediaRestore restore = b.BeginRestore(again.List, null);
        Assert.Empty(restore.Missing);   // and B's restore finds it
    }

    [Fact]
    public void WhatACrashMidZipLeavesIsRemovedAfterADay()
    {
        string courses = Path.Combine(_root, "courses");
        string course = SharedMediaWriterTests.MakeAwkwardCourse(courses);
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var crashing = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false,
            hooks: new SharedMediaStore.Hooks
            {
                Reached = (SharedMediaStore.WritePoint point) =>
                {
                    if (point == SharedMediaStore.WritePoint.ZipWritten)
                    {
                        throw new InvalidOperationException("stopped");
                    }
                },
                TidiesUpAfterAFailure = false,
            });
        Assert.Throws<SharedMediaProblem>(() => crashing.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0)));
        File.WriteAllText(Path.Combine(crashing.ListsFolder, ".writing-left-by-a-crash"), "{}");
        int left = LeftoverCount(crashing, courses);
        Assert.True(left >= 2, "an unpublished zip and a temporary list: " + left);

        var store = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false);
        store.Sweep();
        Assert.Equal(left, LeftoverCount(store, courses));   // kept the same day
        clock.Now = start.AddDays(2);
        Assert.Equal(left, store.Sweep().LeftoversRemoved);
        Assert.Equal(0, LeftoverCount(store, courses));

        SharedMediaStore.Written healthy = store.WriteSmallBackup(course, Code, "ICS3U_backup_2026-11-15_183800_menu-section1_shared-media.zip");
        Assert.Empty(store.PathsNotHeld(healthy.List));
    }

    [Fact]
    public void ARecordReadsInTheFormatsForm()
    {
        string courses = Path.Combine(_root, "courses");
        Directory.CreateDirectory(Path.Combine(courses, "_backups", Code));
        var clock = new TestClock { Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero) };
        var store = new SharedMediaStore(courses, () => clock.Now, "THIS-PC", (int pid) => false);
        string old = "ab" + new string('c', 62);
        string young = "ab" + new string('d', 62);
        WriteStoreFile(store, old);
        WriteStoreFile(store, young);
        Directory.CreateDirectory(store.ListsFolder);
        Directory.CreateDirectory(store.PendingFolder);
        string literal =
            "{\"computer\": \"THIS-PC\", \"format\": 1, " +
            "\"listsFirstSeen\": {\"pending/X.json\": \"2026-11-15T11:00:00Z\"}, " +
            "\"sharedWithAnotherComputer\": false, " +
            "\"unneededSince\": {\"ab/" + old + "\": \"2026-11-13T18:38:00Z\", \"ab/" + young + "\": \"2026-11-15T11:30:00.250Z\"}}";

        SharedMediaStore.SweepRecord read = SharedMediaStore.SweepRecord.Read(Encoding.UTF8.GetBytes(literal));
        Assert.False(read.Shared);
        Assert.Equal(new DateTimeOffset(2026, 11, 13, 18, 38, 0, TimeSpan.Zero), read.UnneededSince["ab/" + old]);
        Assert.Equal(new DateTimeOffset(2026, 11, 15, 11, 30, 0, 250, TimeSpan.Zero), read.UnneededSince["ab/" + young]);
        Assert.Equal(new DateTimeOffset(2026, 11, 15, 11, 0, 0, TimeSpan.Zero), read.ListsFirstSeen["pending/X.json"]);
        Assert.Empty(SharedMediaStore.SweepRecord.Read(Encoding.UTF8.GetBytes("{\"format\": 2, \"unneededSince\": {\"ab/" + old + "\": \"2026-11-13T18:38:00Z\"}}")).UnneededSince);
        Assert.Empty(SharedMediaStore.SweepRecord.Read(Encoding.UTF8.GetBytes("not json")).UnneededSince);

        File.WriteAllText(store.SweepRecordPath, literal);
        SharedMediaStore.SweepResult result = store.Sweep();
        Assert.Null(result.KeptEverything);
        Assert.Equal(1, result.FilesDeleted);   // the record was read: the old one waited its day
        Assert.False(File.Exists(Path.Combine(store.FilesFolder, "ab", old)));
        Assert.True(File.Exists(Path.Combine(store.FilesFolder, "ab", young)));

        byte[] written = File.ReadAllBytes(store.SweepRecordPath);
        List<string> keys = [];
        using (JsonDocument document = JsonDocument.Parse(written))
        {
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                keys.Add(property.Name);
            }
            Assert.Equal("THIS-PC", document.RootElement.GetProperty("computer").GetString());
            Assert.Equal(1, document.RootElement.GetProperty("format").GetInt32());
            Assert.Equal("2026-11-15T11:30:00.250Z", document.RootElement.GetProperty("unneededSince").GetProperty("ab/" + young).GetString());
        }
        Assert.Equal(new List<string> { "computer", "format", "listsFirstSeen", "sharedWithAnotherComputer", "unneededSince" }, keys);
        SharedMediaStore.SweepRecord back = SharedMediaStore.SweepRecord.Read(written);
        Assert.Single(back.UnneededSince);
        Assert.Equal(new DateTimeOffset(2026, 11, 15, 11, 30, 0, 250, TimeSpan.Zero), back.UnneededSince["ab/" + young]);
        Assert.False(back.Shared);
    }

    [ListDenyBitesFact]
    public void ABackupsFolderThatCannotBeListedStopsTheSweep()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(1000));
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var store = new SharedMediaStore(courses, () => clock.Now, processIsRunning: (int pid) => false);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        File.Delete(Path.Combine(store.ListsFolder, "backup-" + written.List.BackupName + ".json"));
        string courseBackups = Path.Combine(courses, "_backups", Code);
        _deniedFolders.Add(courseBackups);
        ListDenyBitesFactAttribute.Deny(courseBackups);

        foreach (int days in new[] { 0, 2, 4 })
        {
            clock.Now = start.AddDays(days);
            Assert.Equal(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.TheStoreCouldNotBeRead, "_backups/" + Code),
                         store.Sweep().KeptEverything);
        }
        ListDenyBitesFactAttribute.Allow(courseBackups);
        Assert.Empty(store.PathsNotHeld(written.List));   // the backup nobody could see keeps every picture
    }

    [Fact]
    public void ARecordWithARepeatedKeyIsReadAsEmptyAndTheSweepGoesOn()
    {
        string repeated = "{\"format\": 1, \"format\": 1, \"unneededSince\": {}}";
        SharedMediaStore.SweepRecord read = SharedMediaStore.SweepRecord.Read(Encoding.UTF8.GetBytes(repeated));
        Assert.Empty(read.UnneededSince);
        Assert.Empty(read.ListsFirstSeen);

        string courses = Path.Combine(_root, "courses");
        Directory.CreateDirectory(Path.Combine(courses, "_backups", Code));
        var store = new SharedMediaStore(courses, processIsRunning: (int pid) => false);
        WriteStoreFile(store, "ab" + new string('c', 62));
        Directory.CreateDirectory(store.ListsFolder);
        Directory.CreateDirectory(store.PendingFolder);
        File.WriteAllText(store.SweepRecordPath, repeated);

        SharedMediaStore.SweepResult result = store.Sweep();

        Assert.Null(result.KeptEverything);
        Assert.Equal(0, result.FilesDeleted);   // read as empty: the file starts its wait
    }

    [Fact]
    public void AStoreThatIsNotThereIsNoSweep()
    {
        string courses = Path.Combine(_root, "courses");
        SharedMediaWriterTests.Write(Path.Combine(courses, "_backups", Code, "ICS3U_backup_2026-11-13_183800_menu-section1.zip"), "a whole zip");
        string before = TreeOf(courses);
        var store = new SharedMediaStore(courses, processIsRunning: (int pid) => false);

        SharedMediaStore.SweepResult result = store.Sweep();

        Assert.Equal(new SharedMediaStore.SweepResult(null, 0, 0, 0, 0), result);
        Assert.False(Directory.Exists(store.StoreFolder));
        Assert.Equal(before, TreeOf(courses));
    }

    [Fact]
    public void APendingListWhoseWriterStillRunsHereKeepsItsFiles()
    {
        string courses = Path.Combine(_root, "courses");
        Directory.CreateDirectory(Path.Combine(courses, "_backups", Code));
        var clock = new TestClock { Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero) };
        DateTimeOffset start = clock.Now;
        bool running = true;
        List<int> asked = [];
        var store = new SharedMediaStore(courses, () => clock.Now, "THIS-PC", (int pid) =>
        {
            asked.Add(pid);
            return running;
        });
        string mine = "ab" + new string('1', 62);
        string theirs = "cd" + new string('2', 62);
        WriteStoreFile(store, mine);
        WriteStoreFile(store, theirs);
        Directory.CreateDirectory(store.ListsFolder);
        WritePending(store, "MINE", "THIS-PC", 4242, start.AddHours(-30), mine);
        WritePending(store, "THEIRS", "OTHER-PC", 4343, start.AddHours(-30), theirs);
        string minePath = Path.Combine(store.PendingFolder, "MINE.json");
        string theirsPath = Path.Combine(store.PendingFolder, "THEIRS.json");

        SharedMediaStore.SweepResult first = store.Sweep();
        Assert.Null(first.KeptEverything);
        Assert.Equal(new List<int> { 4242 }, asked);   // only this computer's writer is asked about
        clock.Now = start.AddHours(25);
        store.Sweep();
        Assert.True(File.Exists(minePath), "its writer still runs here");
        Assert.False(File.Exists(theirsPath), "another computer's pending list is honoured a day from first sight, whatever runs here");
        clock.Now = start.AddDays(20);
        store.Sweep();
        store.Sweep();
        Assert.True(File.Exists(Path.Combine(store.FilesFolder, "ab", mine)), "its file is kept while its writer runs");
        Assert.False(File.Exists(Path.Combine(store.FilesFolder, "cd", theirs)));

        running = false;
        clock.Now = start.AddDays(20).AddHours(1);
        SharedMediaStore.SweepResult stopped = store.Sweep();
        Assert.False(File.Exists(minePath), "the writer is gone: its list goes");
        Assert.Equal(1, stopped.FilesFoundUnneededForTheFirstTime);
        Assert.True(File.Exists(Path.Combine(store.FilesFolder, "ab", mine)), "found unneeded, not yet deleted");
        clock.Now = start.AddDays(35).AddHours(2);   // the store is shared now: fourteen days
        Assert.Equal(1, store.Sweep().FilesDeleted);
        Assert.False(File.Exists(Path.Combine(store.FilesFolder, "ab", mine)));
    }

    // ---- Functions: helpers --------------------------------------------------------

    private static bool EverySmallBackupIsWhole(SharedMediaStore store, string courses)
    {
        string folder = Path.Combine(courses, "_backups", Code);
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            if (SharedMediaNames.IsSmallBackupName(Path.GetFileName(path)))
            {
                if (store.PathsNotHeld(SharedMediaStore.ListInsideZip(path)).Count > 0)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static int StoreEntryCount(SharedMediaStore store)
    {
        if (!Directory.Exists(store.FilesFolder))
        {
            return 0;
        }
        return Directory.GetFileSystemEntries(store.FilesFolder, "*", SearchOption.AllDirectories).Length
             - Directory.GetDirectories(store.FilesFolder).Length;
    }

    /// <summary>The mac's <c>leftoverCount</c>: names only a writer makes for a moment, in the course's backups and the store's three folders.</summary>
    private static int LeftoverCount(SharedMediaStore store, string courses)
    {
        int count = 0;
        string[] folders = [Path.Combine(courses, "_backups", Code), store.StoreFolder, store.ListsFolder, store.PendingFolder];
        foreach (string folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                string name = Path.GetFileName(path);
                if (name.StartsWith(".writing-", StringComparison.Ordinal) || name.StartsWith(".incoming-", StringComparison.Ordinal))
                {
                    count += 1;
                }
            }
        }
        return count;
    }

    private static void WriteStoreFile(SharedMediaStore store, string checksum)
    {
        SharedMediaWriterTests.Write(Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum).Replace('/', Path.DirectorySeparatorChar)), "bytes of " + checksum);
    }

    private static void WritePending(SharedMediaStore store, string id, string host, int pid, DateTimeOffset writtenAt, string checksum)
    {
        SharedMediaHold hold = new SharedMediaHold
        {
            Kind = SharedMediaHoldKind.Pending,
            Id = id,
            WrittenAt = writtenAt,
            Host = host,
            Pid = pid,
            Checksums = new HashSet<string>(StringComparer.Ordinal) { checksum },
        };
        SharedMediaWriterTests.Write(Path.Combine(store.PendingFolder, id + ".json"), hold.Encode());
    }

    /// <summary>Every file under a folder with its size, for "nothing changed".</summary>
    private static string TreeOf(string folder)
    {
        List<string> lines = [];
        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFileName(path), SharedMediaNames.Lock, StringComparison.Ordinal))
            {
                continue;
            }
            lines.Add(Path.GetRelativePath(folder, path) + " " + new FileInfo(path).Length);
        }
        lines.Sort(StringComparer.Ordinal);
        return string.Join("\n", lines);
    }
}

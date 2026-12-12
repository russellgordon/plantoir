using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// Two things keep a picture that is still wanted, as the mac keeps it (#912 W7b):
/// an Undo step's list (<c>KeepForUndo</c>, <c>ReleaseForUndo</c>; <c>file-formats.json</c>
/// → <c>sharedMediaStore.layout["lists/undo-&lt;step id&gt;.json"]</c>), and a small backup
/// being written forgetting when its pictures were first found unneeded, so a picture
/// listed again waits the full time again. A translation of the mac's
/// <c>SharedMediaStoreTests</c> (<c>testAFileAnUndoStepNamesSurvivesASweepAndOneOfTheSameAgeDoesNot</c>,
/// <c>testAnotherComputersUndoListKeepsItsFilesHereUntilReleased</c>,
/// <c>testKeepForUndoWithAnUnusableIDSaysUndosSentence</c>,
/// <c>testKeepForUndoInAFolderThatCannotBeWrittenSaysUndosSentence</c>) and of the
/// store half of <c>SharedMediaSweepDoorTests.testAPictureListedAgainWaitsAgainAfterItsBackupIsDeleted</c>
/// (a held shared lock stands for the busy sweeps; the door half is W14's). A test clock
/// the tests move; no real waiting.
/// </summary>
public sealed class SharedMediaUndoSeamTests : IDisposable
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>The time, moved by a test.</summary>
    private sealed class TestClock
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    }

    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    private const string ZipName = "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-undo-");

    private readonly List<IDisposable> _held = [];

    private readonly List<string> _deniedFolders = [];

    // ---- Computed properties -------------------------------------------------------

    private static string UndoSentence =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["couldNotKeepForUndo"]!
            .GetValue<string>();

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (IDisposable held in _held)
        {
            try { held.Dispose(); } catch { }
        }
        foreach (string folder in _deniedFolders)
        {
            MakeFolderDenyBitesFactAttribute.Allow(folder);
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the tests ------------------------------------------------------

    [Fact]
    public void AFileAnUndoStepNamesSurvivesASweepAndOneOfTheSameAgeDoesNot()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "kept for undo.png"), RandomNumberGenerator.GetBytes(10_000));
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "not kept.png"), RandomNumberGenerator.GetBytes(10_000));
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var store = new SharedMediaStore(courses, () => clock.Now, "THIS-PC", processIsRunning: (int pid) => false);
        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, ZipName);
        string keptChecksum = "";
        string otherChecksum = "";
        foreach (SharedMediaList.MediaFile file in written.List.Media)
        {
            if (file.Path == "Media/kept for undo.png")
            {
                keptChecksum = file.Sha256;
            }
            else
            {
                otherChecksum = file.Sha256;
            }
        }
        store.KeepForUndo("THIS-PC-41", new HashSet<string> { keptChecksum }, start);
        File.Delete(written.ZipPath);
        string kept = StorePathOf(store, keptChecksum);
        string other = StorePathOf(store, otherChecksum);

        clock.Now = start.AddDays(2);
        Assert.Equal(0, store.Sweep().FilesDeleted);   // nothing goes the first time it is found unneeded
        Assert.True(File.Exists(other));
        clock.Now = start.AddDays(3).AddHours(1);
        Assert.Equal(1, store.Sweep().FilesDeleted);
        Assert.False(File.Exists(other), "the unreferenced one of the same age is gone");
        Assert.True(File.Exists(kept), "the one an Undo step names survives");
        clock.Now = start.AddDays(30);
        store.Sweep();
        Assert.True(File.Exists(kept), "and at 30 days");
        clock.Now = start.AddDays(45);
        store.Sweep();
        Assert.True(File.Exists(kept), "and at 45 days, within the journal's grace (#899)");
        clock.Now = start.AddDays(61).AddSeconds(60);
        store.Sweep();
        Assert.True(File.Exists(kept), "found unneeded at 61 days, kept that day");
        Assert.False(File.Exists(Path.Combine(store.ListsFolder, "undo-THIS-PC-41.json")), "the expired Undo list is removed");
        clock.Now = start.AddDays(62).AddSeconds(120);
        store.Sweep();
        Assert.False(File.Exists(kept), "a day after its Undo list expired, it goes");
        Assert.Throws<SharedMediaProblem>(() => store.KeepForUndo("../escape", new HashSet<string>(), start));
    }

    [Fact]
    public void AnotherComputersUndoListKeepsItsFilesHereUntilReleased()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(500));
        var clock = new TestClock();
        DateTimeOffset start = clock.Now;
        var here = new SharedMediaStore(courses, () => clock.Now, "THIS-PC");
        var there = new SharedMediaStore(courses, () => clock.Now, "OTHER-PC");
        SharedMediaStore.Written written = there.WriteSmallBackup(course, Code, ZipName);
        there.KeepForUndo("OTHER-PC-7", written.List.Checksums, start);
        File.Delete(written.ZipPath);
        foreach (int days in new[] { 2, 4, 6 })
        {
            clock.Now = start.AddDays(days);
            here.Sweep();
        }
        Assert.Empty(here.PathsNotHeld(written.List));   // another computer's Undo list keeps its files on this one
        there.ReleaseForUndo("OTHER-PC-7");
        clock.Now = start.AddDays(7);
        here.Sweep();
        clock.Now = start.AddDays(8).AddSeconds(60);
        here.Sweep();
        Assert.Empty(here.PathsNotHeld(written.List));   // another computer has written here, so a day is not enough
        clock.Now = start.AddDays(21).AddSeconds(120);
        here.Sweep();
        Assert.Single(here.PathsNotHeld(written.List));   // released, it goes fourteen days after it is found unneeded
    }

    [Fact]
    public void AnUnusableStepIdSaysUndosSentence()
    {
        string courses = Path.Combine(_root, "courses");
        var store = new SharedMediaStore(courses, computer: "THIS-PC");
        string[] unusable = ["../escape", ".x", "", new string('a', 201)];
        foreach (string stepId in unusable)
        {
            SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
                () => store.KeepForUndo(stepId, new HashSet<string>(), DateTimeOffset.UtcNow));
            Assert.Equal(SharedMediaProblemCase.CouldNotKeepForUndo, problem.Case);
            Assert.Equal(UndoSentence, problem.Message);
            Assert.False(SharedMediaStore.IsUsableStepId(stepId), "'" + stepId + "' is usable");
        }
        Assert.True(SharedMediaStore.IsUsableStepId(new string('a', 200)));
        Assert.True(SharedMediaStore.IsUsableStepId("THIS-PC-41"));
        Assert.False(Directory.Exists(store.ListsFolder) && Directory.EnumerateFileSystemEntries(store.ListsFolder).Any(),
                     "an unusable id wrote nothing");
    }

    [MakeFolderDenyBitesFact]
    public void AFolderThatCannotBeWrittenSaysUndosSentence()
    {
        string courses = Path.Combine(_root, "courses");
        string backups = Path.Combine(courses, "_backups");
        Directory.CreateDirectory(backups);
        MakeFolderDenyBitesFactAttribute.Deny(backups);
        _deniedFolders.Add(backups);
        var store = new SharedMediaStore(courses, computer: "THIS-PC");

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => store.KeepForUndo("THIS-PC-1", new HashSet<string>(), DateTimeOffset.UtcNow));

        Assert.Equal(SharedMediaProblemCase.CouldNotKeepForUndo, problem.Case);
        Assert.NotEqual(SharedMediaWording.CouldNotSave, problem.Message);
        Assert.Equal(UndoSentence, problem.Message);
        if (!string.IsNullOrEmpty(problem.ProgramWords))
        {
            Assert.DoesNotContain(problem.ProgramWords, problem.Message);
        }
    }

    [Fact]
    public void APictureListedAgainWaitsAgainAfterItsBackupIsDeleted()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "x.png"), RandomNumberGenerator.GetBytes(2000));
        var clock = new TestClock();
        DateTimeOffset now = clock.Now;
        var store = new SharedMediaStore(courses, () => clock.Now, "THIS-PC", processIsRunning: (int pid) => false);

        // Backup A lists x and is deleted; a sweep 15 days ago finds x unneeded.
        clock.Now = now.AddDays(-17);
        SharedMediaStore.Written a = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(0));
        string x = StorePathOf(store, a.List.Media[0].Sha256);
        File.Delete(a.ZipPath);
        clock.Now = now.AddDays(-15);
        Assert.Null(store.Sweep().KeptEverything);
        Assert.True(File.Exists(x), "x is only found unneeded 15 days ago");
        Assert.Contains("\"" + a.List.Media[0].Sha256.Substring(0, 2) + "/" + a.List.Media[0].Sha256 + "\"",
                        File.ReadAllText(store.SweepRecordPath));

        // Backup C lists x again 3 days ago, while every sweep finds the store busy.
        SharedMediaLock busy = SharedMediaLock.Shared(store.LockPath);
        _held.Add(busy);
        clock.Now = now.AddDays(-3);
        SharedMediaStore.Written c = store.WriteSmallBackup(course, Code, SharedMediaWriterTests.Name(1));
        clock.Now = now.AddDays(-2);
        Assert.Equal(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, store.Sweep().KeptEverything?.Reason);
        busy.Dispose();

        // C is deleted now: x waits again from this sweep, not from 15 days ago.
        File.Delete(c.ZipPath);
        clock.Now = now;
        Assert.Null(store.Sweep().KeptEverything);
        Assert.True(File.Exists(x), "x waits again from the delete's sweep, not from 15 days ago");
    }

    // ---- Functions: helpers --------------------------------------------------------

    private static string StorePathOf(SharedMediaStore store, string checksum) =>
        Path.Combine(store.FilesFolder, checksum.Substring(0, 2), checksum);
}

/// <summary>
/// Runs a test only where a deny of making files and folders in a folder stops this
/// account (an account holding the restore privilege would make them anyway);
/// otherwise the test is skipped with the reason, never silently.
/// </summary>
public sealed class MakeFolderDenyBitesFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> DenyBites = new(Probe);

    public MakeFolderDenyBitesFactAttribute()
    {
        if (!DenyBites.Value)
            Skip = "A deny of CreateFiles and CreateDirectories does not stop this account making a folder, so 'a "
                 + "folder that cannot be written says Undo's sentence' cannot be tried on the disk here.";
    }

    public static void Deny(string folder)
    {
        var info = new DirectoryInfo(folder);
        DirectorySecurity security = info.GetAccessControl();
        security.AddAccessRule(Rule());
        info.SetAccessControl(security);
    }

    public static void Allow(string folder)
    {
        try
        {
            var info = new DirectoryInfo(folder);
            DirectorySecurity security = info.GetAccessControl();
            security.RemoveAccessRule(Rule());
            info.SetAccessControl(security);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static FileSystemAccessRule Rule() => new(WindowsIdentity.GetCurrent().User!,
        FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);

    private static bool Probe()
    {
        string folder = RunOwnedTempFolders.Create("plantoir-912-folder-deny-");
        string inside = Path.Combine(folder, "inside");
        Directory.CreateDirectory(inside);
        try
        {
            Deny(inside);
            try
            {
                Directory.CreateDirectory(Path.Combine(inside, "sub"));
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
        finally
        {
            Allow(inside);
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }
}

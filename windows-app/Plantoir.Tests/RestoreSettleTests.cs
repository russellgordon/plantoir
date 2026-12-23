using System.Security.AccessControl;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The next reading settles what this computer's unfinished restore left
/// (#873-4b, the mac's <c>RestoreRecoveryTests</c>): each state is built on
/// disk from the fault fixture and a record this computer wrote, with an owner
/// that is gone, then the pass runs. No process is killed here. Every test
/// works on scratch folders it makes.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreSettleTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private const string AnotherComputer = "ANOTHER-COMPUTER";

    /// <summary>The settler the pass runs as when a test asks: not this test process.</summary>
    private const int AnotherSettler = 2147483100;

    /// <summary>A lease body naming a process id that is not running.</summary>
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-settle-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private static JsonObject Whole =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!.AsObject();

    private string TrailPath => Path.Combine(_root, "activity.txt");

    private static JsonArray SettleCases => Whole["settleCases"]!.AsArray();

    private static JsonObject Wording => Whole["wording"]!.AsObject();

    // MARK: - Initializer

    public RestoreSettleTests()
    {
        Directory.CreateDirectory(_root);
        // Every settle writes its trail line (873-7c): to this test's own file.
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        try { ReferenceLock.Unlock(_root); } catch { }
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // ---- settleCases, by row (1-based, as the contract lists them)

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void EverySettleCaseThisPieceOwns(int row)
    {
        var settleCase = SettleCases[row - 1]!.AsObject();
        string name = settleCase["name"]!.GetValue<string>();
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging;
        switch (row)
        {
            case 1:
                staging = fixture.Swapping(movesMade: 2);
                break;
            case 2:
                staging = fixture.Swapping(movesMade: int.MaxValue);
                break;
            case 4:
                staging = fixture.Swapping(movesMade: 2);
                Fixture.Write(Path.Combine(fixture.Course, ".obsidian", "workspace.json"), "{\"made\": \"by Obsidian\"}");
                break;
            case 5:
                staging = fixture.Swapping(movesMade: Fixture.EveryMoveOut);
                File.Delete(Path.Combine(staging, RestoreSwap.AsideName, "index.md"));
                break;
            case 6:
                // Claimed by this test process, which is alive, as another settler.
                staging = fixture.Swapping(movesMade: 2);
                Fixture.ClaimAs(staging, Environment.ProcessId, WorkLease.LeaseBody(withStart: true));
                break;
            case 8:
                staging = fixture.Swapping(movesMade: 2, computer: AnotherComputer, writtenAt: DateTime.UtcNow.AddDays(-3));
                break;
            default:
                staging = fixture.Unrecorded(TimeSpan.FromDays(2));
                break;
        }
        var unchanged = fixture.CourseNow();
        var stagingBefore = Fixture.FilesIn(staging);

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        if (settleCase["staging"]!.GetValue<string>() == "left")
        {
            Assert.True(settled.Count == 0, name);
            Assert.Null(settleCase["says"]?.GetValue<string>());
            Assert.Equal("unchanged", settleCase["course"]!.GetValue<string>());
            Assert.Equal(unchanged, fixture.CourseNow());
            Assert.Equal(stagingBefore, Fixture.FilesIn(staging));
            return;
        }

        Assert.True(settled.Count == 1, name);
        string expectedCourse = settleCase["course"]!.GetValue<string>();
        var courseAfter = fixture.CourseNow();
        if (expectedCourse == "asItWas") Assert.Equal(asItWas, courseAfter);
        else if (expectedCourse == "unchanged") Assert.Equal(unchanged, courseAfter);
        else Assert.Fail($"{name}: course {expectedCourse} is not this piece's");

        string? says = RestoreSettle.Sentence(settled[0]);
        string? expectedKey = settleCase["says"]?.GetValue<string>();
        switch (expectedKey)
        {
            case "didNotFinish":
                Assert.Equal(Filled("didNotFinish", null), says);
                break;
            case "didNotFinish+newcomersKept":
                Assert.NotNull(says);
                Assert.StartsWith(Filled("didNotFinish", null), says);
                string template = Wording["newcomersKept"]!.GetValue<string>().Replace("{CODE}", Code);
                Assert.Contains(template[..template.IndexOf("{KEPT}")] + "courses" + Path.DirectorySeparatorChar + "_backups", says);
                Assert.Contains(Filled("newcomersKept", settled[0].NewcomersKeptAt), says);
                Assert.True(File.Exists(Path.Combine(fixture.WorkingFolder, settled[0].NewcomersKeptAt!, ".obsidian", "workspace.json")), name);
                break;
            case "stoppedPartWay":
                Assert.NotNull(says);
                Assert.StartsWith(Filled("stoppedPartWay", settled[0].KeptAt), says);
                Assert.True(Directory.Exists(Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!)), name);
                break;
            case "setAsideFilesKept":
                // This row's folder holds no unpack, so no course can be told: "a course" (#873 R2w, ruling 2's question 1).
                Assert.Equal(Wording["setAsideFilesKeptCourseUnknown"]!.GetValue<string>(), says);
                Assert.True(File.Exists(Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!, RestoreSwap.AsideName, "section2", "page.md")), name);
                break;
            default:
                Assert.Fail($"{name}: says {expectedKey} is not this piece's");
                break;
        }

        Assert.Equal("removed", settleCase["staging"]!.GetValue<string>());
        Assert.False(Directory.Exists(staging), name);
    }

    /// <summary>
    /// A <c>done</c> record whose owner is gone is FINISHED through the
    /// engine's one finish, never put back (873-4c, the mac's
    /// <c>RestoreRecoveryTests</c> 50, 315, 424): the course is the backup's,
    /// what the record says to keep is kept, where is said once, and the
    /// staging folder goes.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(12)]
    public void ADoneRecordIsFinished(int row)
    {
        var settleCase = SettleCases[row - 1]!.AsObject();
        string name = settleCase["name"]!.GetValue<string>();
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging;
        switch (row)
        {
            case 3:
                staging = fixture.Done(archivedFirst: true, keepsWhatWasReplaced: null);
                break;
            case 9:
                staging = fixture.Done(archivedFirst: false, keepsWhatWasReplaced: true);
                break;
            case 10:
            {
                staging = fixture.Done(archivedFirst: false, keepsWhatWasReplaced: true);
                // The keep at the restore, refused by the backups folder: the copy and the done record wait.
                string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
                Directory.CreateDirectory(shelf);
                RestoreSwap.Finished atTheRestore;
                try
                {
                    RestoreWholeCourseContractTests.Denies.Lay(shelf, FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None);
                    var record = RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName))!;
                    atTheRestore = RestoreSwap.FinishAfterTheCommit(staging, record, fixture.Courses, RestoreSwap.Hooks.Real);
                }
                finally { RestoreWholeCourseContractTests.Denies.RemoveEvery(_root); }
                Assert.False(atTheRestore.Tidied, name);
                Assert.True(File.Exists(Path.Combine(staging, RestoreSwap.AsideName, "index.md")), name);
                break;
            }
            default:
                staging = fixture.Done(archivedFirst: true, keepsWhatWasReplaced: null);
                Fixture.Write(Path.Combine(staging, RestoreSwap.AsideName, "Concepts", "Arrived after the archive.md"), "arrived after the archive\n");
                break;
        }

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.True(settled.Count == 1, name);
        Assert.Equal(RestoreSettleRule.Action.Finish, settled[0].Action);
        Assert.Equal("theBackup", settleCase["course"]!.GetValue<string>());
        Assert.Equal(fixture.BackupFiles, fixture.CourseNow());

        string? says = RestoreSettle.Sentence(settled[0]);
        string? expectedKey = settleCase["says"]?.GetValue<string>();
        string? kept = settleCase["kept"]?.GetValue<string>();
        switch (expectedKey)
        {
            case null:
                Assert.Null(says);
                Assert.Null(kept);
                Assert.Null(settled[0].KeptAt);
                break;
            case "keptWhatWasInTheFolder":
                Assert.Equal("keptWhatWasReplaced", kept);
                Assert.StartsWith(Path.Combine("courses", "_backups", Code, RestoreSwap.KeptBeforeRestoringAgainName(Code)) + " ", settled[0].KeptAt!, StringComparison.Ordinal);
                Assert.Equal(Filled(expectedKey, settled[0].KeptAt), says);
                var keptWhole = new SortedDictionary<string, string>(StringComparer.Ordinal);
                string keptFolder = Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!);
                foreach (string file in Directory.GetFiles(keptFolder, "*", SearchOption.AllDirectories))
                    keptWhole[Path.GetRelativePath(keptFolder, file)] = File.ReadAllText(file);
                Assert.Equal(asItWas, keptWhole);
                break;
            case "keptWhatTheArchiveMayNotHold":
                Assert.Equal("notInTheArchive", kept);
                Assert.StartsWith(Path.Combine("courses", "_backups", Code, RestoreSwap.NotInTheArchiveName(Code)) + " ", settled[0].KeptAt!, StringComparison.Ordinal);
                Assert.Equal(Filled(expectedKey, settled[0].KeptAt), says);
                // Only what the archive does not hold: every other file of the copy is in the archive the record names.
                string notInTheArchive = Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!);
                var keptFiles = new List<string>();
                foreach (string file in Directory.GetFiles(notInTheArchive, "*", SearchOption.AllDirectories))
                    keptFiles.Add(Path.GetRelativePath(notInTheArchive, file));
                Assert.Equal([Path.Combine("Concepts", "Arrived after the archive.md")], keptFiles);
                break;
            default:
                Assert.Fail($"{name}: says {expectedKey} is not this piece's");
                break;
        }

        Assert.Equal("removed", settleCase["staging"]!.GetValue<string>());
        Assert.False(Directory.Exists(staging), name);
    }

    // ---- Own facts

    /// <summary>
    /// A crash mid-swap with every move made, then the next reading (873-4d,
    /// the mac's <c>RestoreRecoveryTests</c> 385 and 448): row 11, a page
    /// added to and a page edited in a folder of the backup's after
    /// <c>writtenAfter</c>, both kept with the newcomers at their paths and
    /// nothing else; row 13, nothing written, from a zip made a moment ago
    /// whose times are rounded UP to the even second as a mac's zip stores
    /// them, and nothing kept.
    /// </summary>
    [Theory]
    [InlineData(11)]
    [InlineData(13)]
    public void WhatWasWrittenIntoTheBackupsItemsIsKept(int row)
    {
        var settleCase = SettleCases[row - 1]!.AsObject();
        string name = settleCase["name"]!.GetValue<string>();
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.SwappingFromAZip(zipMadeAMomentAgo: row == 13, out var writtenAfter);
        var written = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (row == 11) written = fixture.WriteIntoTheBackupsFolder(writtenAfter);

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.True(settled.Count == 1, name);
        Assert.Equal("asItWas", settleCase["course"]!.GetValue<string>());
        Assert.Equal(asItWas, fixture.CourseNow());
        string? says = RestoreSettle.Sentence(settled[0]);
        if (settleCase["says"]!.GetValue<string>() == "didNotFinish+newcomersKept")
        {
            Assert.Equal("newcomers", settleCase["kept"]!.GetValue<string>());
            Assert.NotNull(settled[0].NewcomersKeptAt);
            Assert.NotNull(says);
            Assert.StartsWith(Filled("didNotFinish", null), says);
            Assert.Contains(Filled("newcomersKept", settled[0].NewcomersKeptAt), says);
            Assert.Equal(written, Fixture.FilesIn(Path.Combine(fixture.WorkingFolder, settled[0].NewcomersKeptAt!)));
        }
        else
        {
            Assert.Equal("didNotFinish", settleCase["says"]!.GetValue<string>());
            Assert.Null(settleCase["kept"]);
            Assert.Equal(Filled("didNotFinish", null), says);
            Assert.Null(settled[0].NewcomersKeptAt);
            string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
            Assert.False(Directory.Exists(shelf) && Directory.EnumerateFileSystemEntries(shelf).Any(), name);
        }
        Assert.Equal("removed", settleCase["staging"]!.GetValue<string>());
        Assert.False(Directory.Exists(staging), name);
    }

    /// <summary>
    /// Row 11's state, with the newcomers' folder refusing this account
    /// (873-4d): a written file that cannot be moved out keeps the staging
    /// folder, its swapping record and everything in it.
    /// </summary>
    [Fact]
    public void AWrittenFileThatCannotBeMovedOutKeepsTheStagingFolder()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.SwappingFromAZip(zipMadeAMomentAgo: false, out var writtenAfter);
        var written = fixture.WriteIntoTheBackupsFolder(writtenAfter);
        string newcomers = Path.Combine(staging, RestoreSwap.NewcomersName);
        Directory.CreateDirectory(newcomers);
        try
        {
            RestoreWholeCourseContractTests.Denies.Lay(newcomers, FileSystemRights.CreateDirectories | FileSystemRights.CreateFiles,
                InheritanceFlags.None, PropagationFlags.None);
            RestoreSettle.Settle(fixture.Courses);
        }
        finally { RestoreWholeCourseContractTests.Denies.RemoveEvery(_root); }

        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.Equal(RestoreRecord.Swapping, RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName))?.Phase);
        var stagedNow = Fixture.FilesIn(Path.Combine(staging, RestoreSwap.UnpackName, Code));
        foreach (var pair in fixture.BackupFiles)
            if (!written.ContainsKey(pair.Key)) Assert.Equal(pair.Value, stagedNow[pair.Key]);
        foreach (var pair in written)
            Assert.Equal(pair.Value, stagedNow[pair.Key]);
    }

    [Fact]
    public void AnUnpackingRecordWhoseOwnerIsGoneIsRemoved()
    {
        var fixture = new Fixture(_root);
        var before = fixture.CourseNow();
        string staging = fixture.Unpacking();

        RestoreSettle.Settle(fixture.Courses);

        Assert.False(Directory.Exists(staging));
        Assert.Equal(before, fixture.CourseNow());
    }

    [Fact]
    public void ASwappingRecordWhoseOwnerIsAliveIsLeft()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2, owner: Plantoir.Core.Assist.WorkLease.LeaseBody(withStart: true));
        var before = fixture.CourseNow();

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Empty(settled);
        Assert.True(File.Exists(Path.Combine(staging, RestoreRecord.FileName)));
        Assert.Equal(before, fixture.CourseNow());
    }

    [Fact]
    public void ARecordThatDoesNotReadIsLeft()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2);
        File.WriteAllText(Path.Combine(staging, RestoreRecord.FileName), "{ not a record");
        var before = fixture.CourseNow();

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Empty(settled);
        Assert.True(Directory.Exists(Path.Combine(staging, RestoreSwap.AsideName)));
        Assert.Equal(before, fixture.CourseNow());
    }

    [Fact]
    public void ANoRecordFolderAnHourOldIsLeft()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Unrecorded(TimeSpan.FromHours(1));

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Empty(settled);
        Assert.True(File.Exists(Path.Combine(staging, RestoreSwap.AsideName, "section2", "page.md")));
    }

    /// <summary>
    /// 873-5g: a whole-course restore killed before its <c>unpacking</c> record
    /// is written leaves an empty folder with no record. The next reading
    /// leaves it as it is (contract <c>recoveryCases</c> row 1: no record,
    /// younger than a day, only an unpack: left, since a section restore,
    /// which writes no record, may be unpacking into it); a reading more than
    /// a day later removes it, and <c>restoring</c> and <c>.internal</c> with
    /// it (row 2: no record, two days old, only an unpack: removed). The mac
    /// judges it the same way (<c>RestoreSettle.swift</c>'s decide, after the
    /// staging folder is made before <c>step("record unpacking")</c>).
    /// </summary>
    [Fact]
    public void AnEmptyFolderARestoreMadeBeforeItsFirstRecordIsLeftThenRemovedADayLater()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.MadeBeforeItsFirstRecord(TimeSpan.FromMinutes(1));
        var before = fixture.CourseNow();

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Empty(settled);
        Assert.True(Directory.Exists(staging), "the next reading removed a folder younger than a day");
        Assert.Empty(Directory.EnumerateFileSystemEntries(staging));
        Assert.Equal(before, fixture.CourseNow());

        var later = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow.AddDays(2));

        Assert.Single(later);
        Assert.Equal(RestoreSettleRule.Action.Remove, later[0].Action);
        Assert.False(Directory.Exists(Path.Combine(fixture.Courses, ".internal")), "a reading two days later left the staging folder");
        Assert.Equal(before, fixture.CourseNow());
    }

    [Fact]
    public void AReferenceCoursePutBackIsLockedAgain()
    {
        var fixture = new Fixture(_root, keptForReference: true);
        fixture.Swapping(movesMade: 2);

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Equal(RestoreSettleRule.Action.PutBack, settled.Single().Action);
        Assert.True(ReferenceLock.IsLocked(Path.Combine(fixture.Course, "index.md")));
    }

    [Fact]
    public void ARecordFromArchivedSaysDidNotFinishFromArchived()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2, from: "archived");

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Equal(Filled("didNotFinishFromArchived", null), RestoreSettle.Sentence(settled.Single()));
    }

    [Fact]
    public void TheSettleComesBeforeTheCoursesAreListed()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs"));
        int settle = source.IndexOf("RestoreSettle.Settle(", StringComparison.Ordinal);
        int listing = source.IndexOf("Workspace.DiscoverCourses(", StringComparison.Ordinal);
        int classify = source.IndexOf("Workspace.Classify(", StringComparison.Ordinal);
        Assert.True(settle > classify && settle < listing, "Reload settles between Classify and DiscoverCourses");
    }

    /// <summary>
    /// The settle of a <c>done</c> record archived first finishes through the
    /// one finish, which hands Undo's seam the set-aside copy once while it is
    /// there, and the copy is gone after (873-8b, the contract's <c>undoSeam</c>).
    /// </summary>
    [Fact]
    public void ADoneRecordsSettleHandsUndosSeamTheSetAsideCopyOnceBeforeItGoes()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Done(archivedFirst: true, keepsWhatWasReplaced: null);
        var handed = new List<string>();
        var filesInTheCopyWhenHanded = new List<int>();
        var seams = new RestoreSettle.Seams
        {
            KeepingWhatWasReplaced = copy =>
            {
                handed.Add(copy);
                filesInTheCopyWhenHanded.Add(Directory.Exists(copy) ? Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Length : 0);
            },
        };

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams);

        Assert.Equal(RestoreSettleRule.Action.Finish, Assert.Single(settled).Action);
        string handedCopy = Assert.Single(handed);
        Assert.Equal(RestoreSwap.AsideName, Path.GetFileName(handedCopy));
        Assert.True(filesInTheCopyWhenHanded[0] > 0, "the copy handed to Undo held no file");
        Assert.False(Directory.Exists(handedCopy), "the copy handed to Undo is still there after the settle");
        Assert.False(Directory.Exists(staging), "the staging folder is still there after the settle");
    }

    /// <summary>
    /// A finish that cannot keep (the backups folder refusing a new folder: a
    /// deny entry of AddSubdirectory for this account, removed in teardown)
    /// removes nothing: the copy stays whole with its done record for the next
    /// reading, and nothing is said.
    /// </summary>
    [Fact]
    public void AFinishThatCannotKeepLeavesTheCopyAndItsDoneRecord()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Done(archivedFirst: false, keepsWhatWasReplaced: true);
        string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
        Directory.CreateDirectory(shelf);
        List<RestoreSettle.Settled> settled;
        try
        {
            RestoreWholeCourseContractTests.Denies.Lay(shelf, FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None);
            settled = RestoreSettle.Settle(fixture.Courses);
        }
        finally { RestoreWholeCourseContractTests.Denies.RemoveEvery(_root); }

        Assert.Empty(RestoreSettle.Sentences(settled));
        Assert.Equal(RestoreRecord.Done, RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName))?.Phase);
        var aside = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string asideFolder = Path.Combine(staging, RestoreSwap.AsideName);
        foreach (string file in Directory.GetFiles(asideFolder, "*", SearchOption.AllDirectories))
            aside[Path.GetRelativePath(asideFolder, file)] = File.ReadAllText(file);
        Assert.Equal(asItWas, aside);
        Assert.Empty(Directory.GetDirectories(shelf));
    }

    // ---- The claim, and another computer's records (873-5)

    /// <summary>
    /// Another computer's <c>swapping</c> record fifteen days old (past
    /// <c>recoveryWaits.anotherComputersSeconds</c>) is kept as ONE folder,
    /// <c>&lt;CODE&gt; restore from another computer &lt;stamp&gt;</c>, holding
    /// exactly what its staging folder held, its record as <c>restore.json</c>;
    /// nothing in the course is moved (the mac's <c>RestoreRecoveryTests</c> 169).
    /// </summary>
    [Fact]
    public void AnotherComputersRecordPastTheWaitIsKeptWholeAndNothingMoves()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2, computer: AnotherComputer, writtenAt: DateTime.UtcNow.AddDays(-15));
        var course = fixture.CourseNow();
        var held = Fixture.FilesIn(staging);
        Assert.Contains(RestoreRecord.FileName, held.Keys);

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        Assert.Single(settled);
        Assert.Equal(RestoreSettleRule.Action.Keep, settled[0].Action);
        Assert.Equal(course, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
        string kept = Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!);
        Assert.StartsWith(Code + " restore from another computer ", Path.GetFileName(kept));
        Assert.Equal(CourseArchiver.BackupsDirectory(fixture.Courses, Code), Path.GetDirectoryName(kept));
        Assert.Equal(held, Fixture.FilesIn(kept));
    }

    /// <summary>
    /// A claim whose settler is gone (<c>restore.settling.&lt;pid&gt;.json</c>
    /// and a <c>settler.&lt;pid&gt;</c> naming a process that is not running) is
    /// taken, and the restore it holds is settled: put back, said, removed.
    /// </summary>
    [Fact]
    public void ADeadSettlersClaimIsTakenAndTheRestoreSettled()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        Fixture.ClaimAs(staging, 2147483000, GoneOwner);

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        Assert.Single(settled);
        Assert.Equal(Filled("didNotFinish", null), RestoreSettle.Sentence(settled[0]));
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// #1082: a claim this very program left behind (giving it back failed),
    /// with nothing here working on it now, is taken over at the next
    /// reading, not only once Plantoir has been closed.
    /// </summary>
    [Fact]
    public void AClaimThisProgramLeftBehindIsTakenOver()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        Fixture.ClaimAs(staging, Environment.ProcessId, WorkLease.LeaseBody(withStart: true));
        Assert.Equal(RestoreSettle.Unsettled.LeftOver, RestoreSettle.UnsettledRecord(fixture.Courses, Code, ownStaging: null));

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Single(settled);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>#1082: the same for a folder with no record, claimed by renaming it to this program's own <c>.settling-&lt;pid&gt;-</c> name.</summary>
    [Fact]
    public void AFolderClaimThisProgramLeftBehindIsTakenOver()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Unrecorded(TimeSpan.FromDays(2));
        string claimed = Path.Combine(Path.GetDirectoryName(staging)!,
            RestoreSettle.SettlingFolderPrefix + Environment.ProcessId + "-" + Path.GetFileName(staging));
        Directory.Move(staging, claimed);

        var settled = RestoreSettle.Settle(fixture.Courses);

        Assert.Single(settled);
        Assert.False(Directory.Exists(claimed));
        Assert.True(File.Exists(Path.Combine(fixture.WorkingFolder, settled[0].KeptAt!, RestoreSwap.AsideName, "section2", "page.md")));
    }

    /// <summary>
    /// #1082: while one settle of this program is working on a course, another
    /// reading leaves its record alone, and the course's restore reads as
    /// under way. The first settle waits, on an event, inside its claim.
    /// </summary>
    [Fact]
    public void ASecondSettleInTheSameProgramLeavesTheRecordAlone()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        var halfMoved = fixture.CourseNow();
        using var inside = new ManualResetEventSlim(false);
        using var goOn = new ManualResetEventSlim(false);
        List<RestoreSettle.Settled>? first = null;
        var seams = new RestoreSettle.Seams { JustAfterTheClaim = _ => { inside.Set(); goOn.Wait(TimeSpan.FromSeconds(60)); } };
        var settling = new Thread(() => first = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams));
        settling.Start();
        try
        {
            Assert.True(inside.Wait(TimeSpan.FromSeconds(60)));
            Assert.Equal(RestoreSettle.Unsettled.UnderWay, RestoreSettle.UnsettledRecord(fixture.Courses, Code, ownStaging: null));
            Assert.Empty(RestoreSettle.Settle(fixture.Courses, Code));
            Assert.Equal(halfMoved, fixture.CourseNow());
        }
        finally
        {
            goOn.Set();
            settling.Join();
        }
        Assert.Single(first!);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// Two passes over the same folder, started together on two threads by a
    /// barrier, as one process: exactly one takes the claim and acts. The
    /// first to hold a claim waits there, on an event, until the other pass
    /// has returned, so the other always meets a held claim (never a sleep).
    /// </summary>
    [Fact]
    public void TwoPassesTogetherOnlyOneActs()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        using var start = new Barrier(2);
        var returned = new[] { new ManualResetEventSlim(false), new ManualResetEventSlim(false) };
        int claims = 0;
        var results = new List<RestoreSettle.Settled>[2];
        var threads = new Thread[2];
        for (int index = 0; index < 2; index++)
        {
            int me = index;
            var seams = new RestoreSettle.Seams
            {
                JustAfterTheClaim = _ =>
                {
                    if (Interlocked.Increment(ref claims) == 1)
                        returned[1 - me].Wait(TimeSpan.FromSeconds(60));
                },
            };
            threads[me] = new Thread(() =>
            {
                start.SignalAndWait();
                try { results[me] = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams); }
                finally { returned[me].Set(); }
            });
            threads[me].Start();
        }
        foreach (var thread in threads) thread.Join();
        foreach (var done in returned) done.Dispose();

        Assert.Equal(1, claims);
        Assert.Equal(1, results[0].Count + results[1].Count);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// Two settlers racing for one record (873-5's proof, must-fail row 2):
    /// both have read the record and stand at the claim together, then each
    /// takes it; exactly one does, and the other takes nothing and moves
    /// nothing. A claim taken by copying the record instead of one rename that
    /// never replaces would let both through. Held together by a barrier at the
    /// claim, never by a timed wait.
    /// </summary>
    [Fact]
    public void TwoSettlersRacingForOneRecordOnlyOneTakesTheClaim()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        using var atTheClaim = new Barrier(2);
        int claims = 0;
        var results = new List<RestoreSettle.Settled>?[2];
        var failures = new Exception?[2];
        var threads = new Thread[2];
        // Two settlers, each its own process id, so each claims under its own name.
        int[] processIds = { Environment.ProcessId, 2147483001 };
        for (int index = 0; index < 2; index++)
        {
            int me = index;
            var seams = new RestoreSettle.Seams
            {
                ProcessId = processIds[me],
                JustBeforeTheClaimRename = _ => atTheClaim.SignalAndWait(TimeSpan.FromSeconds(60)),
                JustAfterTheClaim = _ => Interlocked.Increment(ref claims),
            };
            threads[me] = new Thread(() =>
            {
                try { results[me] = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams); }
                catch (Exception error) { failures[me] = error; }
            });
            threads[me].Start();
        }
        foreach (var thread in threads) thread.Join();

        Assert.Equal(1, claims);
        Assert.Null(failures[0]);
        Assert.Null(failures[1]);
        Assert.Equal(1, results[0]!.Count + results[1]!.Count);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// Two settlers racing for one folder with no record (873-5f, review 2c's
    /// HIGH 1): both stand at the folder's claim together, then each renames
    /// it; exactly one takes it and keeps the folder whole, and the other takes
    /// nothing. Held together by a barrier at the claim, never by a timed wait.
    /// </summary>
    [Fact]
    public void TwoSettlersRacingForOneRecordlessFolderOnlyOneTakesTheClaim()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Unrecorded(TimeSpan.FromDays(2));
        using var atTheClaim = new Barrier(2);
        int claims = 0;
        var results = new List<RestoreSettle.Settled>?[2];
        var failures = new Exception?[2];
        var threads = new Thread[2];
        int[] processIds = { Environment.ProcessId, 2147483001 };
        for (int index = 0; index < 2; index++)
        {
            int me = index;
            var seams = new RestoreSettle.Seams
            {
                ProcessId = processIds[me],
                JustBeforeTheClaimRename = _ => atTheClaim.SignalAndWait(TimeSpan.FromSeconds(60)),
                JustAfterTheClaim = _ => Interlocked.Increment(ref claims),
            };
            threads[me] = new Thread(() =>
            {
                try { results[me] = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams); }
                catch (Exception error) { failures[me] = error; }
            });
            threads[me].Start();
        }
        foreach (var thread in threads) thread.Join();

        Assert.Equal(1, claims);
        Assert.Null(failures[0]);
        Assert.Null(failures[1]);
        Assert.Equal(1, results[0]!.Count + results[1]!.Count);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>
    /// A put-back settled while another settler's file is still in the folder
    /// (a loser that has not removed it yet, or a settler that died before its
    /// rename) is finished (873-5f, review 2c's HIGH 2): every <c>settler.*</c>
    /// file is the claim's, so the staging folder goes whole, as the mac
    /// removes it, and a second reading finds nothing and moves nothing.
    /// </summary>
    [Fact]
    public void APutBackSettledWithAnotherSettlersFileInTheFolderIsFinished()
    {
        var fixture = new Fixture(_root);
        var asItWas = fixture.CourseNow();
        string staging = fixture.Swapping(movesMade: 2);
        File.WriteAllText(Path.Combine(staging, "settler.2147483000"), GoneOwner);

        var first = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        Assert.Equal(RestoreSettleRule.Action.PutBack, first.Single().Action);
        Assert.Equal(asItWas, fixture.CourseNow());
        Assert.False(Directory.Exists(staging));

        var second = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        Assert.Empty(second);
        Assert.Equal(asItWas, fixture.CourseNow());
    }

    /// <summary>
    /// The settler's file is on disk when the record is renamed to claim it
    /// (<c>recoveryWhy</c>: written BEFORE the rename), so a claim is never
    /// seen without the body that says whether its settler is alive.
    /// </summary>
    [Fact]
    public void TheSettlersFileIsWrittenBeforeTheClaimRename()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2);
        bool? settlerWasThere = null;
        var seams = new RestoreSettle.Seams
        {
            ProcessId = AnotherSettler,
            JustBeforeTheClaimRename = folder =>
                settlerWasThere = File.Exists(Path.Combine(folder, "settler." + AnotherSettler)),
        };

        RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, seams);

        Assert.True(settlerWasThere);
    }

    /// <summary>
    /// Another computer's record younger than the wait, its course with no
    /// settings here: <c>unfinishedOnAnotherComputer</c> is said once, and not
    /// again in the same window; nothing moves (the mac's
    /// <c>RestoreRecoveryTests</c> 240).
    /// </summary>
    [Fact]
    public void AnotherComputersUnfinishedRestoreIsSaidOnceAndNothingMoves()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2, computer: AnotherComputer, writtenAt: DateTime.UtcNow.AddDays(-3));
        Assert.False(File.Exists(Path.Combine(fixture.Course, "course_config.json")));
        var course = fixture.CourseNow();
        var held = Fixture.FilesIn(staging);
        var told = new HashSet<string>(StringComparer.Ordinal);

        var first = RestoreSettle.UnfinishedOnAnotherComputer(fixture.Courses, told, DateTime.UtcNow);
        var again = RestoreSettle.UnfinishedOnAnotherComputer(fixture.Courses, told, DateTime.UtcNow);

        Assert.Equal([Filled("unfinishedOnAnotherComputer", null)], first);
        Assert.Empty(again);
        Assert.Equal(course, fixture.CourseNow());
        Assert.Equal(held, Fixture.FilesIn(staging));
    }

    /// <summary>Nothing is said while the course has its settings here: it is in the sidebar (the mac's 266).</summary>
    [Fact]
    public void AnotherComputersRecordIsNotSaidWhileTheCourseHasItsSettings()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 0, computer: AnotherComputer, writtenAt: DateTime.UtcNow.AddDays(-3));

        Assert.Empty(RestoreSettle.UnfinishedOnAnotherComputer(fixture.Courses, new HashSet<string>(StringComparer.Ordinal), DateTime.UtcNow));
    }

    // ---- The trail at the reading (873-7c): one unfinished restore settled line per folder settled

    private const string SettledLine = "found a restore of ICS3U from ICS3U backup.zip that did not finish ";
    private const string NoRecordLine = "found a folder a restore had set aside, with no record of it";
    private const string KeptFilesLine = "a whole-course restore kept files";
    private const string StoppedLine = "a whole-course restore stopped part way";

    [Fact]
    public void ASwappingRecordPutBackWritesOneSettledLineInPlainWords()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);

        RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "part way through moving the course's files: put back as it was", line);
        AssertSaysNoPhaseSizeOrRecord(line);
        Assert.Empty(TrailLines(StoppedLine));
        Assert.Empty(TrailLines(KeptFilesLine));
    }

    [Fact]
    public void AnUnpackingRecordRemovedWritesOneSettledLine()
    {
        var fixture = new Fixture(_root);
        fixture.Unpacking();

        RestoreSettle.Settle(fixture.Courses);

        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "before anything of the course had moved: it had moved nothing, and was removed", line);
        AssertSaysNoPhaseSizeOrRecord(line);
    }

    [Fact]
    public void ADoneRecordFinishedThatKeptAPageWritesTheSettledLineAndOneKeptFilesLine()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Done(archivedFirst: true, keepsWhatWasReplaced: null);
        Fixture.Write(Path.Combine(staging, RestoreSwap.AsideName, "Concepts", "Arrived after the archive.md"), "arrived after the archive\n");

        var settled = RestoreSettle.Settle(fixture.Courses);

        string keptAt = Assert.Single(settled).KeptAt!;
        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "after every file had moved: it had happened, and what was left of it was tidied away; " +
                        "what it had set aside is kept in " + keptAt, line);
        AssertSaysNoPhaseSizeOrRecord(line);
        string kept = Assert.Single(TrailLines(KeptFilesLine));
        Assert.Contains(ActivityTrail.CourseRestoreKeptFilesLine(keptAt, ActivityTrail.KeptBecause.NotInTheArchive), kept);
        AssertSaysNoPhaseSizeOrRecord(kept);
    }

    [Fact]
    public void AStoppedRecordKeptWritesTheSettledLineWithWhere()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: 2);
        string recordPath = Path.Combine(staging, RestoreRecord.FileName);
        var record = RestoreRecord.Read(recordPath)!;
        record.Phase = RestoreRecord.Stopped;
        RestoreRecord.Write(record, staging);

        var settled = RestoreSettle.Settle(fixture.Courses);

        string keptAt = Assert.Single(settled).KeptAt!;
        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "after it had stopped part way: kept in " + keptAt, line);
        AssertSaysNoPhaseSizeOrRecord(line);
        Assert.Empty(TrailLines(StoppedLine));
    }

    [Fact]
    public void APutBackThatCouldNotPutEveryFileBackWritesStoppedPartWayAtTheNextReading()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: Fixture.EveryMoveOut);
        File.Delete(Path.Combine(staging, RestoreSwap.AsideName, "index.md"));

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        string keptAt = Assert.Single(settled).KeptAt!;
        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "part way through moving the course's files: kept in " + keptAt, line);
        string stopped = Assert.Single(TrailLines(StoppedLine));
        Assert.Contains(" when the restore that did not finish was put back at the next reading;", stopped);
        Assert.Contains("the files set aside are kept in " + keptAt, stopped);
        AssertSaysNoPhaseSizeOrRecord(stopped);
    }

    [Fact]
    public void AFolderWithNoRecordWritesWithNoRecordOfIt()
    {
        var fixture = new Fixture(_root);
        fixture.Unrecorded(TimeSpan.FromDays(2));

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        string keptAt = Assert.Single(settled).KeptAt!;
        string line = Assert.Single(TrailLines("found "));
        Assert.Contains(NoRecordLine + ": kept in " + keptAt, line);
        Assert.DoesNotContain("a restore of", line);
        AssertSaysNoPhaseSizeOrRecord(line);
    }

    [Fact]
    public void AnotherComputersRestoreWritesItsLineOnceAWindow()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2, computer: AnotherComputer, writtenAt: DateTime.UtcNow.AddDays(-3));
        var told = new HashSet<string>(StringComparer.Ordinal);

        RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });
        RestoreSettle.UnfinishedOnAnotherComputer(fixture.Courses, told, DateTime.UtcNow);
        string line = Assert.Single(TrailLines("found "));
        RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });
        RestoreSettle.UnfinishedOnAnotherComputer(fixture.Courses, told, DateTime.UtcNow);

        Assert.Single(TrailLines("found "));
        Assert.Contains(SettledLine + "part way through moving the course's files: left as it is, because another computer started it; " +
                        "nothing here was moved", line);
        AssertSaysNoPhaseSizeOrRecord(line);
    }

    // ---- 873-8a: the settle sets aside Undo's steps, and the settle of one course

    private const string AStepsPage = "courses/ICS3U/index.md";

    /// <summary>A step in flight on <see cref="AStepsPage"/> by a process that is gone, as a begin line alone (no door, so no recovery runs first).</summary>
    private static long BeginAStepInTheCourse(UndoScribe scribe)
    {
        long seq = scribe.Fold().NextSeq;
        scribe.Append(scribe.BeginLine(seq, scribe.OpsFor(AStepsPage, System.Text.Encoding.UTF8.GetBytes("before\n"),
            System.Text.Encoding.UTF8.GetBytes("after\n")), "A", pid: UndoScribe.AProcessThatIsGone));
        return seq;
    }

    private static Plantoir.Core.Undo.UndoListForARestore TheListOf(UndoScribe scribe) =>
        new(scribe.Journal, null, TimeSpan.FromMilliseconds(200));

    [Fact]
    public void ADoneRecordsSettleSetsAsideTheCoursesStepThenFinishes()
    {
        using var scribe = new UndoScribe();
        var fixture = new Fixture(_root, workingFolder: scribe.FullPath("A", ""));
        string staging = fixture.Done(archivedFirst: false, keepsWhatWasReplaced: true);
        long seq = BeginAStepInTheCourse(scribe);

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { TheList = () => TheListOf(scribe) });

        Assert.Equal(RestoreSettleRule.Action.Finish, Assert.Single(settled).Action);
        Assert.False(Directory.Exists(staging));
        var step = scribe.Fold().Steps[seq];
        Assert.Equal(Plantoir.Core.Undo.UndoStepState.Interrupted, step.State);
        Assert.False(step.IsOnTheList);
    }

    [Fact]
    public void ASwappingRecordPutBackSetsNothingAside()
    {
        using var scribe = new UndoScribe();
        var fixture = new Fixture(_root, workingFolder: scribe.FullPath("A", ""));
        fixture.Swapping(movesMade: 2);
        long seq = BeginAStepInTheCourse(scribe);
        int before = scribe.LinesOnDisk;

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { TheList = () => TheListOf(scribe) });

        Assert.Equal(RestoreSettleRule.Action.PutBack, Assert.Single(settled).Action);
        Assert.Equal(before, scribe.LinesOnDisk);
        Assert.Equal(Plantoir.Core.Undo.UndoStepState.Begun, scribe.Fold().Steps[seq].State);
    }

    [Fact]
    public void TheSettleOfOneCourseLeavesAnotherCoursesFolderAsItWas()
    {
        var fixture = new Fixture(_root);
        string ics3u = fixture.Swapping(movesMade: 2);
        var courseBefore = fixture.CourseNow();
        var ics3uBefore = Fixture.FilesIn(ics3u);
        string mpm2d = fixture.Unpacking();
        string record = Path.Combine(mpm2d, RestoreRecord.FileName);
        RestoreRecord another = RestoreRecord.Read(record)!;
        another.Course = "MPM2D";
        RestoreRecord.Write(another, mpm2d);

        var settled = RestoreSettle.Settle(fixture.Courses, "mpm2d");

        Assert.Equal("MPM2D", Assert.Single(settled).Course);
        Assert.False(Directory.Exists(mpm2d));
        Assert.True(File.Exists(Path.Combine(ics3u, RestoreRecord.FileName)));
        Assert.Equal(ics3uBefore, Fixture.FilesIn(ics3u));
        Assert.Equal(courseBefore, fixture.CourseNow());
    }

    [Fact]
    public void TheSettleOfOneCourseLeavesAFolderWithNoRecord()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Unrecorded(TimeSpan.FromDays(2));
        var before = Fixture.FilesIn(staging);

        var settled = RestoreSettle.Settle(fixture.Courses, Code);

        Assert.Empty(settled);
        Assert.Equal(before, Fixture.FilesIn(staging));
    }

    /// <summary>Review 2b LOW 2: a blocked put-back writes its <c>stopped</c> record into the claim, never as a new <c>restore.json</c> beside it.</summary>
    [Fact]
    public void ABlockedPutBackWritesItsStoppedRecordIntoTheClaim()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Swapping(movesMade: Fixture.EveryMoveOut);
        bool looked = false;
        bool aRecordStoodBesideTheClaim = false;
        string? claimedPhase = null;
        // Held open with no sharing, so the way back cannot move it in: a put-back that is blocked.
        using (var held = new FileStream(Path.Combine(staging, RestoreSwap.AsideName, "index.md"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // What the seam sees is noted and judged after the pass: an assertion thrown inside the
            // settle is caught by its per-folder catch and would never turn this test red (873-5g).
            RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams
            {
                ProcessId = AnotherSettler,
                JustBeforeTheBlockedKeep = folder =>
                {
                    looked = true;
                    aRecordStoodBesideTheClaim = File.Exists(Path.Combine(folder, RestoreRecord.FileName));
                    claimedPhase = RestoreRecord.Read(Path.Combine(folder, "restore.settling." + AnotherSettler + ".json"))?.Phase;
                },
            });
        }

        Assert.True(looked, "the seam was never reached");
        Assert.False(aRecordStoodBesideTheClaim, "a restore.json stood beside the claim, for a second settler to take");
        Assert.Equal(RestoreRecord.Stopped, claimedPhase);
    }

    private List<string> TrailLines(string containing)
    {
        var found = new List<string>();
        if (!File.Exists(TrailPath)) return found;
        foreach (string line in File.ReadAllLines(TrailPath))
            if (line.Contains(containing, StringComparison.Ordinal)) found.Add(line);
        return found;
    }

    /// <summary>Russell's rulings of 2026-12-07: no phase word, no size, no path but where files are kept, no record file.</summary>
    private void AssertSaysNoPhaseSizeOrRecord(string line)
    {
        foreach (string phase in new[] { RestoreRecord.Unpacking, RestoreRecord.Swapping, RestoreRecord.Done, RestoreRecord.Stopped })
            Assert.DoesNotContain("(" + phase + ")", line);
        Assert.DoesNotContain(RestoreRecord.FileName, line);
        Assert.DoesNotContain(".internal", line);
        Assert.DoesNotContain(_root, line);
        Assert.DoesNotMatch(@"\d\s*(KB|MB|GB|kB|bytes)", line);
    }

    // ---- The sentences this piece takes out of the ledger

    [Theory]
    [InlineData("didNotFinish")]
    [InlineData("didNotFinishFromArchived")]
    [InlineData("setAsideFilesKept")]
    [InlineData("keptWhatWasInTheFolder")]
    [InlineData("keptWhatTheArchiveMayNotHold")]
    [InlineData("unfinishedOnAnotherComputer")]
    public void TheSentencesAreTheContracts(string key)
    {
        string kept = Path.Combine("courses", "_backups", "Files a restore set aside 2026-12-07_101500");
        string said = key switch
        {
            "didNotFinish" => RestoreWholeCourseWording.DidNotFinish(Code),
            "didNotFinishFromArchived" => RestoreWholeCourseWording.DidNotFinishFromArchived(Code),
            "keptWhatWasInTheFolder" => RestoreWholeCourseWording.KeptWhatWasInTheFolder(Code, kept),
            "keptWhatTheArchiveMayNotHold" => RestoreWholeCourseWording.KeptWhatTheArchiveMayNotHold(Code, kept),
            "unfinishedOnAnotherComputer" => RestoreWholeCourseWording.UnfinishedOnAnotherComputer(Code),
            _ => RestoreWholeCourseWording.SetAsideFilesKept(Code),
        };
        Assert.Equal(Filled(key, kept), said);
    }

    // ---- Files a cut-short restore set aside, in Russell's approved words (#873 R2w, ruling 2)

    /// <summary>
    /// A folder with no record, two days old, whose unpack names ICS3U: the
    /// contract's sentence for ICS3U, no path, and the folder it names is
    /// where the files are (the mac's testSetAsideFilesAreToldInTheApprovedWordsForTheCourse).
    /// </summary>
    [Fact]
    public void SetAsideFilesAreToldInTheApprovedWordsForTheCourse()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.Unrecorded(TimeSpan.FromDays(2), unpackOf: Code);

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        string? says = RestoreSettle.Sentence(Assert.Single(settled));
        Assert.Equal(Filled("setAsideFilesKept", null), says);
        Assert.DoesNotContain("\\", says);
        Assert.DoesNotContain("_backups", says);
        Assert.DoesNotContain(".internal", says);
        Assert.DoesNotContain(Path.GetFileName(staging), says);
        string shelf = Path.Combine(fixture.Courses, "_backups", Code);
        string kept = Assert.Single(Directory.GetDirectories(shelf, "Files a restore set aside *"));
        Assert.Equal("set aside\n", File.ReadAllText(Path.Combine(kept, RestoreSwap.AsideName, "section2", "page.md")));
    }

    /// <summary>Ruling 2, question 1: no course can be told from the folder, so "a course"; the files are in the backups folder itself.</summary>
    [Fact]
    public void SetAsideFilesOfNoKnownCourseSayACourse()
    {
        var fixture = new Fixture(_root);
        fixture.Unrecorded(TimeSpan.FromDays(2));

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        string? says = RestoreSettle.Sentence(Assert.Single(settled));
        Assert.Equal(Wording["setAsideFilesKeptCourseUnknown"]!.GetValue<string>(), says);
        Assert.DoesNotContain("\\", says);
        Assert.DoesNotContain(Code, says);
        string kept = Assert.Single(Directory.GetDirectories(Path.Combine(fixture.Courses, "_backups"), "Files a restore set aside *"));
        Assert.True(File.Exists(Path.Combine(kept, RestoreSwap.AsideName, "section2", "page.md")));
    }

    /// <summary>
    /// Ruling 2, question 2: this computer's own record with no phase this
    /// build knows; its kept folder keeps the name "ICS3U before a restore",
    /// and the message names that folder.
    /// </summary>
    [Fact]
    public void SetAsideFilesOfThisComputersRecordNameItsOwnFolder()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2, phase: "");

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        var one = Assert.Single(settled);
        Assert.Equal(RestoreSettleRule.Saying.SetAsideFilesKept, one.Says);
        Assert.Equal(Filled("setAsideFilesKeptBeforeARestore", null), RestoreSettle.Sentence(one));
        string kept = Assert.Single(Directory.GetDirectories(Path.Combine(fixture.Courses, "_backups", Code), Code + " before a restore *"));
        Assert.True(RestoreSwap.HoldsAnyFile(kept));
    }

    /// <summary>The guard (as the mac): a kept folder holding no file at all, only a hidden empty folder, says nothing about files set aside.</summary>
    [Fact]
    public void SetAsideFolderHoldingNoFileSaysNothing()
    {
        var fixture = new Fixture(_root);
        string staging = fixture.MadeBeforeItsFirstRecord(TimeSpan.Zero);
        Directory.CreateDirectory(Path.Combine(staging, RestoreSwap.AsideName, ".obsidian"));
        Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow - TimeSpan.FromDays(2));

        var settled = RestoreSettle.Settle(fixture.Courses, DateTime.UtcNow, new RestoreSettle.Seams { ProcessId = AnotherSettler });

        var one = Assert.Single(settled);
        Assert.Equal(RestoreSettleRule.Action.Keep, one.Action);
        Assert.Null(RestoreSettle.Sentence(one));
    }

    /// <summary>
    /// Review 2b LOW 1 (873-9a): at the next reading a stopped restore from
    /// Archived says stoppedPartWay WITHOUT stoppedPartWayArchived (the
    /// contract's joins: "stoppedPartWay as above without
    /// stoppedPartWayArchived"); nothing is archived by a restore from Archived.
    /// </summary>
    [Fact]
    public void AStoppedRestoreFromArchivedSaysNoInArchivedSentenceAtTheNextReading()
    {
        string kept = Path.Combine("courses", "_backups", "Files a restore set aside 2026-12-07_101500");
        var settled = new RestoreSettle.Settled(Code, "archived", RestoreSettleRule.Action.Keep,
            RestoreSettleRule.Saying.StoppedPartWay, kept, HoldsSomethingToOpen: true, NewcomersKeptAt: null, SettingsAreBack: true);

        string? said = RestoreSettle.Sentence(settled);

        Assert.Equal(Filled("stoppedPartWay", kept), said);
        Assert.DoesNotContain(OneSectionRestoreWording.StoppedPartWayArchived, said!);
    }

    // ---- The likely cause, once, at the end (#873 R1w, Russell's rulings 1 and 10; the mac's R1m)

    private static string Cause => Wording["didNotFinishCause"]!.GetValue<string>();

    [Fact]
    public void OneSettledRestoreEndsWithABlankLineAndTheLikelyCauseOnce()
    {
        string settled = RestoreWholeCourseWording.DidNotFinish(Code);

        string text = RestoreSettle.AlertText([settled], []);

        Assert.Equal(settled + "\n\n" + Cause, text);
    }

    [Fact]
    public void TwoSettledFoldersSayTheLikelyCauseOnceAtTheEnd()
    {
        string first = RestoreWholeCourseWording.DidNotFinish(Code);
        string second = RestoreWholeCourseWording.DidNotFinishFromArchived("MPM2D");

        string text = RestoreSettle.AlertText([first, second], []);

        Assert.Equal(first + "\n\n" + second + "\n\n" + Cause, text);
    }

    [Fact]
    public void AnotherComputersRestoreAloneSaysNoLikelyCause()
    {
        string elsewhere = RestoreWholeCourseWording.UnfinishedOnAnotherComputer(Code);

        string text = RestoreSettle.AlertText([], [elsewhere]);

        Assert.Equal(elsewhere, text);
        Assert.DoesNotContain(Cause, text);
    }

    [Fact]
    public void BothKindsSayTheLikelyCauseOnceAfterAnotherComputersSentence()
    {
        string settled = RestoreWholeCourseWording.DidNotFinish(Code);
        string elsewhere = RestoreWholeCourseWording.UnfinishedOnAnotherComputer("MPM2D");

        string text = RestoreSettle.AlertText([settled], [elsewhere]);

        Assert.Equal(settled + "\n\n" + elsewhere + "\n\n" + Cause, text);
    }

    [Fact]
    public void NothingSettledSaysNothing() =>
        Assert.Equal("", RestoreSettle.AlertText([], []));

    // ---- The alert at the next reading (#873-9c, the mac's WorkspaceModel.reloadCourses and WholeCourseRestoreDoorTests)

    /// <summary>What one settled swapping record says: <c>didNotFinish</c>, a blank line, <c>didNotFinishCause</c>.</summary>
    private static string OneDidNotFinishAlertText =>
        Filled("didNotFinish", null) + "\n\n" + Wording["didNotFinishCause"]!.GetValue<string>();

    /// <summary>One reading as <c>WorkspaceViewModel.Reload</c> makes it: the settle's sentences, then another computer's.</summary>
    private static void ReadAsReloadDoes(UnfinishedRestoreAlert alert, string courses, ISet<string> alreadyTold)
    {
        var settled = RestoreSettle.Settle(courses);
        var settledHere = RestoreSettle.Sentences(settled);
        var elsewhere = RestoreSettle.UnfinishedOnAnotherComputer(courses, alreadyTold, DateTime.UtcNow);
        alert.Keep(settledHere, elsewhere, RestoreSettle.SetAsideFolders(settled, courses));
    }

    /// <summary>
    /// #873 R3w (the mac's R3m testSetAsideAlertCarriesTheFolderItNames): a
    /// reading that says setAsideFilesKept keeps, beside its text, the full
    /// path of the folder that sentence names, the folder on disk.
    /// </summary>
    [Fact]
    public void ASetAsideReadingKeepsTheFolderItNamesBesideItsText()
    {
        var fixture = new Fixture(_root);
        fixture.Unrecorded(TimeSpan.FromDays(2), unpackOf: Code);
        var alert = new UnfinishedRestoreAlert();

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        string kept = Assert.Single(Directory.GetDirectories(Path.Combine(fixture.Courses, "_backups", Code), "Files a restore set aside *"));
        Assert.Contains(Filled("setAsideFilesKept", null), alert.Text);
        Assert.Equal([kept], alert.SetAsideFolders);
        var (_, folders) = alert.TakeWithFolders();
        Assert.Equal([kept], folders);
        Assert.Empty(alert.SetAsideFolders);
    }

    /// <summary>The guard: a reading that says only didNotFinish keeps no folder, so the alert has OK alone.</summary>
    [Fact]
    public void ADidNotFinishOnlyReadingKeepsNoFolder()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal(OneDidNotFinishAlertText, alert.Text);
        Assert.Empty(alert.SetAsideFolders);
    }

    // ---- #873 review R-b: two set-aside folders shown together (Russell's ruling on R3w)

    /// <summary>Two restores of one course set files aside: both folders are in its backups folder, so Show in File Explorer shows them together, both selected in one window.</summary>
    [Fact]
    public void TwoSetAsideFoldersOfOneCourseAreShownTogetherInOneWindow()
    {
        var fixture = new Fixture(_root);
        fixture.Unrecorded(TimeSpan.FromDays(2), unpackOf: Code);
        fixture.Unrecorded(TimeSpan.FromDays(2), unpackOf: Code);
        var alert = new UnfinishedRestoreAlert();

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal(2, alert.SetAsideFolders.Count);
        var group = Assert.Single(UnfinishedRestoreAlert.RevealGroups(alert.SetAsideFolders));
        Assert.Equal(alert.SetAsideFolders, group);
    }

    /// <summary>Set-aside folders in different parent folders are each shown alone in their parent, as before the ruling.</summary>
    [Fact]
    public void SetAsideFoldersInDifferentParentsAreEachShownAlone()
    {
        string first = Path.Combine(_root, "_backups", "ABC", "Files a restore set aside 1");
        string second = Path.Combine(_root, "_backups", "DEF", "Files a restore set aside 2");

        var groups = UnfinishedRestoreAlert.RevealGroups([first, second]);

        Assert.Equal(2, groups.Count);
        Assert.Equal([first], groups[0]);
        Assert.Equal([second], groups[1]);
    }

    /// <summary>One set-aside folder is shown alone, as before.</summary>
    [Fact]
    public void OneSetAsideFolderIsShownAlone()
    {
        string only = Path.Combine(_root, "_backups", "ABC", "Files a restore set aside 1");

        var group = Assert.Single(UnfinishedRestoreAlert.RevealGroups([only]));

        Assert.Equal([only], group);
    }

    /// <summary>The press (source): a group of more than one goes to File Explorer together, a group of one through the one reveal helper; never opens a folder.</summary>
    [Fact]
    public void ShowInFileExplorerShowsAGroupTogetherAndOneAlone()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        string reveal = Between(source, "private static void RevealSetAsideFolders(");
        Assert.Contains("UnfinishedRestoreAlert.RevealGroups(folders)", reveal);
        Assert.Contains("if (group.Count > 1) { FolderActions.ShowTogetherInFileExplorer(group); continue; }", reveal);
        Assert.Contains("FolderActions.ShowInFileExplorer(folder)", reveal);
        Assert.DoesNotContain("OpenFolder", reveal);
    }

    /// <summary>
    /// #873 review R-b, L1 (source): <c>WorkspaceViewModel.Reload</c> composes
    /// the reading as <see cref="ReadAsReloadDoes"/> does, so the unit rows
    /// that drive that copy judge what Reload does: the settle, its sentences,
    /// another computer's, and the three-argument Keep with the folders.
    /// </summary>
    [Fact]
    public void ReloadComposesTheReadingAsTheUnitRowsDo()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs"));
        Assert.Contains("var settled = RestoreSettle.Settle(coursesFolder);", source);
        Assert.Contains("var settledHere = RestoreSettle.Sentences(settled);", source);
        Assert.Contains("var elsewhere = RestoreSettle.UnfinishedOnAnotherComputer(coursesFolder, _restoresElsewhereAlreadyTold, DateTime.UtcNow);", source);
        Assert.Contains("UnfinishedRestores.Keep(settledHere, elsewhere, RestoreSettle.SetAsideFolders(settled, coursesFolder));", source);
    }

    // ---- #873 R10w: Check Again on another computer's unfinished restore (the mac's R10m, ruling 10)

    /// <summary>Another computer's young record, its course's settings set aside with it: the course is out of the list.</summary>
    private static (Fixture Fixture, string Staging) AnotherComputersUnfinishedRestore(string root)
    {
        var fixture = new Fixture(root);
        string staging = fixture.Swapping(movesMade: 2, computer: AnotherComputer, writtenAt: DateTime.UtcNow);
        Assert.False(File.Exists(Path.Combine(fixture.Course, "course_config.json")));
        return (fixture, staging);
    }

    /// <summary>The other computer finishes: its settings written back into the course, its record gone.</summary>
    private static void TheOtherComputerFinishes(Fixture fixture, string staging)
    {
        File.Copy(Path.Combine(staging, RestoreSwap.UnpackName, Code, "course_config.json"), Path.Combine(fixture.Course, "course_config.json"));
        Directory.Delete(staging, recursive: true);
    }

    /// <summary>A reading that says unfinishedOnAnotherComputer keeps the Check Again mark beside the text; taking it for the alert clears it (the mac's testAnotherComputersRestoreAlertOffersCheckAgain).</summary>
    [Fact]
    public void AnotherComputersReadingOffersCheckAgainBesideItsText()
    {
        var (fixture, _) = AnotherComputersUnfinishedRestore(_root);
        var alert = new UnfinishedRestoreAlert();

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal(Filled("unfinishedOnAnotherComputer", null), alert.Text);
        Assert.True(alert.OffersCheckAgain, "a reading that says another computer's restore has not finished offers no Check Again");
        var (text, _, offered) = alert.TakeForTheAlert();
        Assert.Equal(Filled("unfinishedOnAnotherComputer", null), text);
        Assert.True(offered, "the alert taken offers no Check Again");
        Assert.False(alert.OffersCheckAgain, "the Check Again mark was not cleared when the alert was taken");
    }

    /// <summary>The guard: a reading that says only didNotFinish offers no Check Again, so the alert has OK alone.</summary>
    [Fact]
    public void ADidNotFinishOnlyReadingOffersNoCheckAgain()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal(OneDidNotFinishAlertText, alert.Text);
        Assert.False(alert.OffersCheckAgain);
        Assert.False(alert.TakeForTheAlert().OffersCheckAgain);
    }

    /// <summary>
    /// Check Again after the other computer finished: the reload's listing has
    /// the course, and nothing is said (the mac's
    /// testCheckAgainAfterTheOtherComputerFinishedShowsTheCourse).
    /// </summary>
    [Fact]
    public void CheckAgainAfterTheOtherComputerFinishedListsTheCourseAndSaysNothing()
    {
        var (fixture, staging) = AnotherComputersUnfinishedRestore(_root);
        var alert = new UnfinishedRestoreAlert();
        var told = new HashSet<string>(StringComparer.Ordinal);
        ReadAsReloadDoes(alert, fixture.Courses, told);
        Assert.True(alert.TakeForTheAlert().OffersCheckAgain);
        Assert.DoesNotContain(Workspace.DiscoverCourses(fixture.WorkingFolder), course => course.Code == Code);
        TheOtherComputerFinishes(fixture, staging);
        List<Course> listed = new();

        UnfinishedRestoreAlert.CheckAgain(told, () =>
        {
            ReadAsReloadDoes(alert, fixture.Courses, told);
            listed = Workspace.DiscoverCourses(fixture.WorkingFolder);
        });

        Assert.Contains(listed, course => course.Code == Code);
        Assert.Equal("", alert.Text);
        Assert.False(alert.OffersCheckAgain);
    }

    /// <summary>
    /// Check Again while the other computer's restore is still unfinished: the
    /// same sentence is kept again, with Check Again (Russell's answer: the
    /// same alert again; the mac's testCheckAgainWhileStillUnfinishedShowsTheSameAlertAgain).
    /// </summary>
    [Fact]
    public void CheckAgainWhileStillUnfinishedSaysTheSameAgainWithCheckAgain()
    {
        var (fixture, _) = AnotherComputersUnfinishedRestore(_root);
        var alert = new UnfinishedRestoreAlert();
        var told = new HashSet<string>(StringComparer.Ordinal);
        ReadAsReloadDoes(alert, fixture.Courses, told);
        string first = alert.TakeForTheAlert().Text;

        UnfinishedRestoreAlert.CheckAgain(told, () => ReadAsReloadDoes(alert, fixture.Courses, told));

        Assert.Equal(first, alert.Text);
        Assert.True(alert.OffersCheckAgain, "the alert said again offers no Check Again");
        Assert.DoesNotContain(Workspace.DiscoverCourses(fixture.WorkingFolder), course => course.Code == Code);
    }

    /// <summary>The press: Check Again runs the reload once, after the told set is forgotten.</summary>
    [Fact]
    public void CheckAgainRunsTheReloadOnceAfterForgettingWhatWasTold()
    {
        var told = new HashSet<string>(StringComparer.Ordinal) { "one", "two" };
        var toldAtTheReload = new List<int>();

        UnfinishedRestoreAlert.CheckAgain(told, () => toldAtTheReload.Add(told.Count));

        Assert.Equal([0], toldAtTheReload);
    }

    /// <summary>
    /// #873 R10w (source, as R3w's row): File → Reload Courses and Check Again
    /// run ONE act, MainWindow.ReloadCoursesFromTheMenu (ReloadTryingAgain,
    /// then ApplyState); Check Again's button is the contract's words, its
    /// act runs once the alert has closed, and OK stays the default.
    /// </summary>
    [Fact]
    public void CheckAgainIsReloadCoursesActAndOkStaysTheDefault()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string menus = File.ReadAllText(Path.Combine(views, "MainWindow.Menus.cs"));
        Assert.Contains("case Item.ReloadCourses: ReloadCoursesFromTheMenu(); return;", menus);
        string act = Between(menus, "internal void ReloadCoursesFromTheMenu()");
        Assert.Contains("Workspace.ReloadTryingAgain();", act);
        Assert.Contains("ApplyState();", act);
        string sidebar = File.ReadAllText(Path.Combine(views, "Views", "SidebarPane.xaml.cs"));
        string offer = Between(sidebar, "private void OfferCheckAgain(");
        Assert.Contains("SecondaryButtonText = RestoreWholeCourseWording.CheckAgainButton", offer);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", offer);
        Assert.Contains("args.Result == ContentDialogResult.Secondary", offer);
        Assert.Contains("_window.CheckAgain()", offer);
        string checkAgain = Between(File.ReadAllText(Path.Combine(views, "MainWindow.xaml.cs")), "internal void CheckAgain()");
        Assert.Contains("ReloadCoursesFromTheMenu", checkAgain);
    }

    /// <summary>A member's body in source: from its signature to the first line that closes a member.</summary>
    private static string Between(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "no " + signature);
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        return source.Substring(start, (end < 0 ? source.Length : end) - start);
    }

    /// <summary>
    /// #873 R3w, the press (source, as 9c's title row): Show in File Explorer
    /// reveals every kept folder through the one reveal helper, never opens
    /// one, and the alert's button is the contract's words with OK the default.
    /// </summary>
    [Fact]
    public void ShowInFileExplorerRevealsTheSetAsideFoldersAndOkStaysTheDefault()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int start = source.IndexOf("private static void RevealSetAsideFolders(", StringComparison.Ordinal);
        Assert.True(start >= 0, "no RevealSetAsideFolders in SidebarPane");
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        string reveal = source.Substring(start, end - start);
        Assert.Contains("FolderActions.ShowInFileExplorer(folder)", reveal);
        Assert.DoesNotContain("OpenFolder", reveal);
        Assert.Contains("PrimaryButtonText = RestoreWholeCourseWording.ShowSetAsideFolderButtonOnWindows", source);
        Assert.DoesNotContain("DefaultButton = ContentDialogButton.Primary", SetAsideAlertSource(source));
    }

    private static string SetAsideAlertSource(string source)
    {
        int start = source.IndexOf("private void OfferSetAsideFolders(", StringComparison.Ordinal);
        Assert.True(start >= 0, "no OfferSetAsideFolders in SidebarPane");
        return source.Substring(start, source.IndexOf("\n    }", start, StringComparison.Ordinal) - start);
    }

    [Fact]
    public void AReadingThatSettledOneFolderRaisesTheAlertOnceWithItsText()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();
        var heard = new List<string>();
        alert.SomethingToSay += (sender, args) => heard.Add(alert.Text);

        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal([OneDidNotFinishAlertText], heard);
    }

    [Fact]
    public void ASecondReadingBeforeTheAlertIsShownKeepsWhatTheFirstSaid()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();
        var told = new HashSet<string>(StringComparer.Ordinal);
        ReadAsReloadDoes(alert, fixture.Courses, told);

        ReadAsReloadDoes(alert, fixture.Courses, told);

        Assert.Equal(OneDidNotFinishAlertText, alert.Take());
    }

    /// <summary>
    /// #873 review R-b, M2: two readings that BOTH say something before the
    /// alert shows. The second adds to what the first kept, never replaces it,
    /// so the take holds both sentences and the folder the second names.
    /// </summary>
    [Fact]
    public void ASecondReadingThatSaysSomethingNewAddsToWhatTheFirstKept()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();
        var told = new HashSet<string>(StringComparer.Ordinal);
        ReadAsReloadDoes(alert, fixture.Courses, told);
        Assert.Equal(OneDidNotFinishAlertText, alert.Text);
        fixture.Unrecorded(TimeSpan.FromDays(2), unpackOf: Code);

        ReadAsReloadDoes(alert, fixture.Courses, told);

        var (taken, folders, _) = alert.TakeForTheAlert();
        Assert.Contains(Filled("didNotFinish", null), taken);
        Assert.Contains(Filled("setAsideFilesKept", null), taken);
        Assert.Single(folders);
    }

    [Fact]
    public void AfterTheAlertIsShownAReadingThatSettlesNothingRaisesNothing()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();
        var told = new HashSet<string>(StringComparer.Ordinal);
        ReadAsReloadDoes(alert, fixture.Courses, told);
        alert.Take();
        int raised = 0;
        alert.SomethingToSay += (sender, args) => raised += 1;

        ReadAsReloadDoes(alert, fixture.Courses, told);

        Assert.Equal(0, raised);
        Assert.Equal("", alert.Text);
    }

    [Fact]
    public void TheAlertsTextIsTakenOnceAndThenNothingIsLeftToShow()
    {
        var fixture = new Fixture(_root);
        fixture.Swapping(movesMade: 2);
        var alert = new UnfinishedRestoreAlert();
        ReadAsReloadDoes(alert, fixture.Courses, new HashSet<string>(StringComparer.Ordinal));

        Assert.Equal(OneDidNotFinishAlertText, alert.Take());
        Assert.Equal("", alert.Take());
        Assert.Empty(alert.Said);
    }

    /// <summary>The window titles the alert with the Core copy (the contract's key), never words typed in the view, and waits for the dialog slot.</summary>
    [Fact]
    public void TheWindowTitlesTheAlertWithTheCoreCopyAndWaitsForTheSlot()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("ShowError(UnfinishedRestoreAlert.Title, ", source);
        Assert.DoesNotContain("\"" + Wording["didNotFinishTitle"]!.GetValue<string>() + "\"", source);
    }

    // ---- Helpers

    private static string Filled(string key, string? kept) =>
        Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{KEPT}", kept ?? "");

    private sealed class Fixture
    {
        public string WorkingFolder { get; }
        public string Courses { get; }
        public string Course { get; }
        /// <summary>Every move out made, none in.</summary>
        public const int EveryMoveOut = -1;

        public Fixture(string root, bool keptForReference = false, string? workingFolder = null)
        {
            WorkingFolder = workingFolder ?? Path.Combine(root, Guid.NewGuid().ToString("N"), "Teaching");
            Courses = Path.Combine(WorkingFolder, "courses");
            Course = Path.Combine(Courses, Code);
            WriteCourse(Course, "LIVE", keptForReference);
        }

        /// <summary>A swapping record with the first <paramref name="movesMade"/> moves made.</summary>
        public string Swapping(int movesMade, string? owner = null, string from = "backups", string? computer = null, DateTime? writtenAt = null,
            string phase = RestoreRecord.Swapping)
        {
            string staging = NewStaging();
            string payload = Path.Combine(staging, RestoreSwap.UnpackName, Code);
            WriteCourse(payload, "BACKUP", keptForReference: false);
            var moves = RestoreSwap.PlanCourseSwap(Course, payload, Path.Combine(staging, RestoreSwap.AsideName), Courses, RestoreSwap.KeptInPlace);
            int count = movesMade == EveryMoveOut ? moves.Count(move => move.Out) : Math.Min(movesMade, moves.Count);
            var made = moves.Take(count).ToList();
            RestoreSwap.Swap(made, Courses, RestoreSwap.Hooks.Real);
            WriteRecord(staging, phase, moves, owner, from, record =>
            {
                if (computer is not null) record.Computer = computer;
                if (writtenAt is { } moment) record.WrittenAt = RestoreRecord.MomentText(moment);
            });
            return staging;
        }

        /// <summary>A claim as a settler takes it: <c>settler.&lt;pid&gt;</c> holding its body, the record renamed <c>restore.settling.&lt;pid&gt;.json</c>.</summary>
        public static void ClaimAs(string staging, int pid, string body)
        {
            File.WriteAllText(Path.Combine(staging, "settler." + pid), body);
            File.Move(Path.Combine(staging, RestoreRecord.FileName), Path.Combine(staging, "restore.settling." + pid + ".json"));
        }

        /// <summary>
        /// A swapping record with every move made, the backup unpacked from a
        /// zip by the engine's own unpack and <c>writtenAfter</c> taken before
        /// the first move, as the engine takes it. A zip made a moment ago
        /// stores its entries' times rounded UP to the even second, as a mac's
        /// zip does (the zip file itself two seconds earlier); otherwise the
        /// zip and its entries are an hour old.
        /// </summary>
        public string SwappingFromAZip(bool zipMadeAMomentAgo, out DateTime writtenAfter)
        {
            string place = Path.GetDirectoryName(WorkingFolder)!;
            string source = Path.Combine(place, "then", Code);
            WriteCourse(source, "BACKUP", keptForReference: false);
            DateTime now = DateTime.UtcNow;
            DateTime evenSecond = new DateTime(now.Ticks - now.Ticks % (2 * TimeSpan.TicksPerSecond), DateTimeKind.Utc);
            DateTime entryTime = zipMadeAMomentAgo ? evenSecond.AddSeconds(now - evenSecond < TimeSpan.FromSeconds(1) ? 2 : 4) : evenSecond.AddHours(-1);
            string zip = Path.Combine(place, "ICS3U backup.zip");
            using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    var entry = archive.CreateEntry(Code + "/" + Path.GetRelativePath(source, file).Replace('\\', '/'));
                    entry.LastWriteTime = new DateTimeOffset(entryTime.ToLocalTime());
                    using var stream = entry.Open();
                    stream.Write(File.ReadAllBytes(file));
                }
            }
            File.SetLastWriteTimeUtc(zip, zipMadeAMomentAgo ? entryTime.AddSeconds(-2) : entryTime);
            string staging = NewStaging();
            string payload = RestoreSwap.UnpackBesideTheCourses(zip, Code, Path.Combine(staging, RestoreSwap.UnpackName), unpackedAnEntry: null);
            BackupFiles = FilesIn(payload);
            string after = RestoreSwap.WrittenAfterMoment(DateTime.UtcNow, zip);
            writtenAfter = RestoreRecord.ParsedMoment(after)!.Value;
            var moves = RestoreSwap.PlanCourseSwap(Course, payload, Path.Combine(staging, RestoreSwap.AsideName), Courses, RestoreSwap.KeptInPlace);
            WriteRecord(staging, RestoreRecord.Swapping, moves, null, "backups", record => record.WrittenAfter = after);
            RestoreSwap.Swap(moves, Courses, RestoreSwap.Hooks.Real);
            return staging;
        }

        /// <summary>
        /// A page added to and a page edited in the backup's <c>section1\All Classes</c>
        /// while it is in the course, an hour after <paramref name="writtenAfter"/>,
        /// as a teacher would write them; returns them by path inside the course.
        /// </summary>
        public SortedDictionary<string, string> WriteIntoTheBackupsFolder(DateTime writtenAfter)
        {
            string folder = Path.Combine("section1", "All Classes");
            string added = Path.Combine(folder, "Written after the crash.md");
            string edited = Path.Combine(folder, "Unit 1, Day 1.md");
            Assert.Equal("BACKUP class\n", File.ReadAllText(Path.Combine(Course, edited)));
            Write(Path.Combine(Course, added), "written in Obsidian\n");
            File.WriteAllText(Path.Combine(Course, edited), "BACKUP class, edited in Obsidian\n");
            File.SetLastWriteTimeUtc(Path.Combine(Course, added), writtenAfter.AddHours(1));
            File.SetLastWriteTimeUtc(Path.Combine(Course, edited), writtenAfter.AddHours(1));
            return new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                [added] = "written in Obsidian\n",
                [edited] = "BACKUP class, edited in Obsidian\n",
            };
        }

        /// <summary>The backup's files, by path inside the course, as <see cref="Done"/> unpacked them.</summary>
        public SortedDictionary<string, string> BackupFiles { get; private set; } = new(StringComparer.Ordinal);

        /// <summary>
        /// A done record: every move made, the old copy still aside. Archived
        /// first: the course zipped as the door does, every file older than
        /// <c>archiveBegan</c>, and the record naming both.
        /// </summary>
        public string Done(bool archivedFirst, bool? keepsWhatWasReplaced)
        {
            string? archive = null;
            DateTime? began = null;
            if (archivedFirst)
            {
                string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
                Directory.CreateDirectory(shelf);
                archive = Path.Combine(shelf, "ICS3U_2026-11-14_031500.zip");
                DateTime now = DateTime.UtcNow;
                began = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
                foreach (string file in Directory.GetFiles(Course, "*", SearchOption.AllDirectories))
                {
                    File.SetCreationTimeUtc(file, began.Value.AddSeconds(-60));
                    File.SetLastWriteTimeUtc(file, began.Value.AddSeconds(-60));
                }
                CourseArchiver.ZipFolder(Course, archive);
            }
            string staging = NewStaging();
            string payload = Path.Combine(staging, RestoreSwap.UnpackName, Code);
            WriteCourse(payload, "BACKUP", keptForReference: false);
            BackupFiles = FilesIn(payload);
            var moves = RestoreSwap.PlanCourseSwap(Course, payload, Path.Combine(staging, RestoreSwap.AsideName), Courses, RestoreSwap.KeptInPlace);
            RestoreSwap.Swap(moves, Courses, RestoreSwap.Hooks.Real);
            WriteRecord(staging, RestoreRecord.Done, moves, null, "backups", record =>
            {
                record.Archive = archive is null ? null : Path.GetFileName(archive);
                record.ArchiveBegan = began is { } moment ? RestoreRecord.MomentTextRoundedDown(moment) : null;
                record.KeepsWhatWasReplaced = keepsWhatWasReplaced;
            });
            return staging;
        }

        public string Unpacking()
        {
            string staging = NewStaging();
            WriteCourse(Path.Combine(staging, RestoreSwap.UnpackName, Code), "BACKUP", keptForReference: false);
            WriteRecord(staging, RestoreRecord.Unpacking, [], null, "backups");
            return staging;
        }

        /// <summary>
        /// The folder a whole-course restore leaves when it is killed after
        /// making its staging folder and before its <c>unpacking</c> record is
        /// written (the kill point <c>record:unpacking</c>): empty, no record.
        /// </summary>
        public string MadeBeforeItsFirstRecord(TimeSpan age)
        {
            string staging = NewStaging();
            Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow - age);
            return staging;
        }

        /// <summary>A section restore's folder with no record, holding set-aside files, <paramref name="age"/> old.</summary>
        public string Unrecorded(TimeSpan age, string? unpackOf = null)
        {
            string staging = NewStaging();
            Write(Path.Combine(staging, RestoreSwap.AsideName, "section2", "page.md"), "set aside\n");
            if (unpackOf is not null)
                Write(Path.Combine(staging, RestoreSwap.UnpackName, unpackOf, RestoreSwap.SettingsFileName), "{}");
            Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow - age);
            return staging;
        }

        /// <summary>Every file in the course, by its path inside it, with its text.</summary>
        public SortedDictionary<string, string> CourseNow() => FilesIn(Course);

        public static SortedDictionary<string, string> FilesIn(string folder)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (!Directory.Exists(folder)) return files;
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                files[Path.GetRelativePath(folder, file)] = File.ReadAllText(file);
            return files;
        }

        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        private string NewStaging()
        {
            string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
            Directory.CreateDirectory(staging);
            return staging;
        }

        private static void WriteRecord(string staging, string phase, List<RestoreSwap.Move> moves, string? owner, string from,
            Action<RestoreRecord>? more = null)
        {
            var record = new RestoreRecord
            {
                Course = Code,
                Backup = "ICS3U backup.zip",
                From = from,
                Phase = phase,
                Moves = moves,
                Computer = ThisComputer.Id,
                Owner = owner ?? GoneOwner,
                WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
            };
            more?.Invoke(record);
            RestoreRecord.Write(record, staging);
        }

        private static void WriteCourse(string folder, string tag, bool keptForReference)
        {
            string reference = keptForReference ? ", \"kept_for_reference\": true" : "";
            Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"{reference}}}");
            Write(Path.Combine(folder, ".obsidian", "app.json"), $"{{\"tag\": \"{tag}\"}}");
            Write(Path.Combine(folder, "Concepts", "Unit 1", "Concept 1.md"), tag + " concept\n");
            Write(Path.Combine(folder, "index.md"), tag + " front page\n");
            Write(Path.Combine(folder, "section1", "All Classes", "Unit 1, Day 1.md"), tag + " class\n");
        }
    }
}

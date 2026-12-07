using System.Security.AccessControl;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The next reading settles what this computer's unfinished restore left
/// (#873-4b, the mac's <c>RestoreRecoveryTests</c>): each state is built on
/// disk from the fault fixture and a record this computer wrote, with an owner
/// that is gone, then the pass runs. No process is killed here. Every test
/// works on scratch folders it makes.
/// </summary>
public sealed class RestoreSettleTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    /// <summary>A lease body naming a process id that is not running.</summary>
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-settle-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private static JsonObject Whole =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!.AsObject();

    private static JsonArray SettleCases => Whole["settleCases"]!.AsArray();

    private static JsonObject Wording => Whole["wording"]!.AsObject();

    // MARK: - Initializer

    public RestoreSettleTests() => Directory.CreateDirectory(_root);

    // MARK: - Functions

    public void Dispose()
    {
        try { ReferenceLock.Unlock(_root); } catch { }
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // ---- settleCases, by row (1-based, as the contract lists them)
    //
    // Owned here: 1, 2, 4, 5, 7 (873-4b); 3, 9, 10, 12 (a done record,
    // 873-4c: ADoneRecordIsFinished). Held by name until their piece: 11, 13
    // (what was written into the backup's items: 873-4d); 6, 8 (a live
    // settler's claim and another computer's record: 873-5).

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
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
            default:
                staging = fixture.Unrecorded(TimeSpan.FromDays(2));
                break;
        }
        var unchanged = fixture.CourseNow();

        var settled = RestoreSettle.Settle(fixture.Courses);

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
                Assert.Equal(Filled("setAsideFilesKept", settled[0].KeptAt), says);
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

    // ---- The sentences this piece takes out of the ledger

    [Theory]
    [InlineData("didNotFinish")]
    [InlineData("didNotFinishFromArchived")]
    [InlineData("setAsideFilesKept")]
    [InlineData("keptWhatWasInTheFolder")]
    [InlineData("keptWhatTheArchiveMayNotHold")]
    public void TheSentencesAreTheContracts(string key)
    {
        string kept = Path.Combine("courses", "_backups", "Files a restore set aside 2026-12-07_101500");
        string said = key switch
        {
            "didNotFinish" => RestoreWholeCourseWording.DidNotFinish(Code),
            "didNotFinishFromArchived" => RestoreWholeCourseWording.DidNotFinishFromArchived(Code),
            "keptWhatWasInTheFolder" => RestoreWholeCourseWording.KeptWhatWasInTheFolder(Code, kept),
            "keptWhatTheArchiveMayNotHold" => RestoreWholeCourseWording.KeptWhatTheArchiveMayNotHold(Code, kept),
            _ => RestoreWholeCourseWording.SetAsideFilesKept(kept),
        };
        Assert.Equal(Filled(key, kept), said);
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

        public Fixture(string root, bool keptForReference = false)
        {
            WorkingFolder = Path.Combine(root, Guid.NewGuid().ToString("N"), "Teaching");
            Courses = Path.Combine(WorkingFolder, "courses");
            Course = Path.Combine(Courses, Code);
            WriteCourse(Course, "LIVE", keptForReference);
        }

        /// <summary>A swapping record with the first <paramref name="movesMade"/> moves made.</summary>
        public string Swapping(int movesMade, string? owner = null, string from = "backups")
        {
            string staging = NewStaging();
            string payload = Path.Combine(staging, RestoreSwap.UnpackName, Code);
            WriteCourse(payload, "BACKUP", keptForReference: false);
            var moves = RestoreSwap.PlanCourseSwap(Course, payload, Path.Combine(staging, RestoreSwap.AsideName), Courses, RestoreSwap.KeptInPlace);
            int count = movesMade == EveryMoveOut ? moves.Count(move => move.Out) : Math.Min(movesMade, moves.Count);
            var made = moves.Take(count).ToList();
            RestoreSwap.Swap(made, Courses, RestoreSwap.Hooks.Real);
            WriteRecord(staging, RestoreRecord.Swapping, moves, owner, from);
            return staging;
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

        /// <summary>A section restore's folder with no record, holding set-aside files, <paramref name="age"/> old.</summary>
        public string Unrecorded(TimeSpan age)
        {
            string staging = NewStaging();
            Write(Path.Combine(staging, RestoreSwap.AsideName, "section2", "page.md"), "set aside\n");
            Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow - age);
            return staging;
        }

        /// <summary>Every file in the course, by its path inside it, with its text.</summary>
        public SortedDictionary<string, string> CourseNow() => FilesIn(Course);

        private static SortedDictionary<string, string> FilesIn(string folder)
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

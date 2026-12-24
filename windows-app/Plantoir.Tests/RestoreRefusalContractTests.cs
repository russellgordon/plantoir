using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #873-6a (the mac's #909): a whole-course restore takes a course-wide build
/// lease first, then asks ONE refusal function, in <c>refusalWhy</c>'s order,
/// before the archive, after it, and immediately before the swapping record.
/// <c>backups.restoreWholeCourse.refusalCases</c> replayed by name, and the
/// door's own facts on scratch working folders.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreRefusalContractTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    /// <summary>A lease body whose process is gone (an id no process has), as RestoreSettleTests writes one.</summary>
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    /// <summary>The <c>facts</c> keys the refusal reads; any other key fails its row (lesson 5).</summary>
    private static readonly HashSet<string> FactKeys = new(StringComparer.Ordinal)
    {
        "folderRenameUnderWay", "busyHere", "revisingAssistant", "unsettledRestore", "earlierRestoreLeftOver", "buildingElsewhere",
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-refusal-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Zip => Path.Combine(_root, "ICS3U backup.zip");
    private string OwnLease => Path.Combine(Courses, ".internal", "activity", $"{Code}.{WorkLease.Building}.{Environment.ProcessId}.lease");

    private static JsonArray RefusalCases =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["refusalCases"]!.AsArray();

    // MARK: - Initializer

    public RestoreRefusalContractTests()
    {
        CourseActivity.Reset();
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        CourseRestorer.JustAfterTheArchive = null;
        WriteCourse(CourseFolder, "LIVE");
        string then = Path.Combine(_root, "then", Code);
        WriteCourse(then, "BACKUP");
        CourseArchiver.ZipFolder(then, Zip);
    }

    public void Dispose()
    {
        CourseRestorer.FreeSpaceForTests.Value = null;
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        CourseRestorer.JustAfterTheArchive = null;
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: the contract's rows

    public static IEnumerable<object[]> RefusalCaseNames()
    {
        foreach (var row in RefusalCases)
            yield return new object[] { row!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheRefusalCases() =>
        // 8 when 873-6a was written; a count that falls is a contract change to read.
        Assert.True(RefusalCases.Count >= 8);

    [Theory]
    [MemberData(nameof(RefusalCaseNames))]
    public void EveryRefusalCase(string name)
    {
        var row = RefusalCases.Single(node => node!["name"]!.GetValue<string>() == name)!.AsObject();
        var facts = row["facts"]!.AsObject();
        foreach (var (key, _) in facts)
            Assert.True(FactKeys.Contains(key), $"{name}: a fact key this replay does not know: {key}");

        var replayed = new CourseRestorer.WholeCourseRefusalFacts(
            FolderRenameUnderWay: Flag(facts, "folderRenameUnderWay"),
            BusyHere: Flag(facts, "busyHere"),
            RevisingAssistant: facts["revisingAssistant"] is not null,
            UnsettledRestore: Flag(facts, "unsettledRestore"),
            EarlierRestoreLeftOver: Flag(facts, "earlierRestoreLeftOver"),
            BuildingElsewhere: Flag(facts, "buildingElsewhere"));

        Assert.Equal(row["refusal"]?.GetValue<string>(), CourseRestorer.ContractNameOf(CourseRestorer.FirstWholeCourseRefusal(replayed)));
    }

    [Fact]
    public void EveryRefusalIsSaidByItsOwnSentence()
    {
        Assert.Equal(RestoreWholeCourseWording.AnotherRestoreUnderWay(Code),
            CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.AnotherRestoreUnderWay, Folder, Code));
        Assert.Equal(RestoreWholeCourseWording.EarlierRestoreNotTidied(Code),
            CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.AnEarlierRestoreDidNotFinish, Folder, Code));
        Assert.Equal(AssistWording.CourseIsBeingBuiltElsewhere(Code),
            CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.CourseIsBeingBuiltElsewhere, Folder, Code));
        Assert.Equal(CourseActivity.FolderRenameIsUnderWay(Code),
            CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay, Folder, Code));
        Assert.Equal(CourseRestorer.BusyMessage, CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.Busy, Folder, Code));
    }

    // MARK: - Functions: the door's own facts

    private static JsonArray TidyCases =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["tidyCases"]!.AsArray();

    public static IEnumerable<object[]> TidyCaseNames() => TidyCases.Select(row => new object[] { row!["name"]!.GetValue<string>() });

    /// <summary>#1163, <c>tidyCases</c>: what an earlier restore left here is tidied at the press, this very program's own record included, and the restore goes ahead.</summary>
    [Theory]
    [MemberData(nameof(TidyCaseNames))]
    public void EveryTidyCase(string name)
    {
        var row = TidyCases.Single(node => node!["name"]!.GetValue<string>() == name)!.AsObject();
        using var other = row["leftBy"]!.GetValue<string>() == "anotherRunningProgram" ? StrangerProcess.Start() : null;
        try
        {
            string owner = row["leftBy"]!.GetValue<string>() switch
            {
                "thisProgram" => WorkLease.LeaseBody(withStart: true),
                "aProgramThatIsGone" => GoneOwner,
                "anotherRunningProgram" => $"{other!.Id}\n{other.ProcessName}\n2026-10-01T10:29:00.0000000Z\n",
                var unknown => throw new Xunit.Sdk.XunitException("a leftBy this replay does not know: " + unknown),
            };
            string staging = WriteRecord(ThisComputer.Id, owner, RestoreRecord.Stopped);
            string aside = Path.Combine(staging, RestoreSwap.AsideName, "index.md");
            Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
            File.WriteAllText(aside, "set aside\n");
            // Another program using the file: a folder that holds an open file cannot be renamed.
            using FileStream? held = row["filesCanBeMoved"]!.GetValue<bool>() ? null : new FileStream(aside, FileMode.Open, FileAccess.Read, FileShare.None);

            if (row["restoreGoesAhead"]!.GetValue<bool>())
            {
                Restore();
                Assert.Equal("BACKUP front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
                Assert.False(Directory.Exists(staging), "the earlier restore's folder is still there");
                Assert.Contains(Directory.EnumerateFiles(Path.Combine(Courses, "_backups"), "index.md", SearchOption.AllDirectories),
                    kept => File.ReadAllText(kept) == "set aside\n");
                return;
            }
            var before = CourseFiles();
            var refused = Assert.ThrowsAny<CourseRestorer.RestoreException>(Restore);
            Assert.Equal(held is null ? RestoreWholeCourseWording.AnotherRestoreUnderWay(Code) : RestoreWholeCourseWording.EarlierRestoreNotTidied(Code), refused.Message);
            Assert.Equal(held is not null, refused is CourseRestorer.EarlierRestoreNotTidiedException);
            Assert.True(File.Exists(aside), "what was set aside was lost");
            Assert.Equal(before, CourseFiles());
            Assert.Empty(Archives());
        }
        finally
        {
            if (other is { HasExited: false }) { other.Kill(); other.WaitForExit(); }
        }
    }

    [Fact]
    public void ARefusedRestoreForAnEarlierOneArchivesNothingAndLetsGoOfItsLease()
    {
        var before = CourseFiles();
        string staging = WriteRecord(ThisComputer.Id, GoneOwner, RestoreRecord.Stopped);
        string aside = Path.Combine(staging, RestoreSwap.AsideName, "index.md");
        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
        File.WriteAllText(aside, "set aside\n");
        using var held = new FileStream(aside, FileMode.Open, FileAccess.Read, FileShare.None);

        var refused = Assert.Throws<CourseRestorer.EarlierRestoreNotTidiedException>(Restore);

        Assert.Equal(RestoreWholeCourseWording.EarlierRestoreNotTidied(Code), refused.Message);
        Assert.Equal(before, CourseFiles());
        Assert.Empty(Archives());
        Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it was refused");
    }

    /// <summary>
    /// 873-6b: a restore whose disk is short of room for the archive and the
    /// unpacked backup (the free space told through the test's seam) is
    /// refused with <c>notEnoughSpace</c> and the shortfall, before the
    /// archive: nothing archived, nothing staged, the course as it was.
    /// </summary>
    [Fact]
    public void ARestoreWithNoRoomIsRefusedWithNotEnoughSpaceAndNothingIsArchivedOrStaged()
    {
        var before = CourseFiles();
        long courseBytes = 0;
        foreach (string file in Directory.EnumerateFiles(CourseFolder, "*", SearchOption.AllDirectories))
            courseBytes += new FileInfo(file).Length;
        long unpackedBytes = 0;
        using (var archive = ZipFile.OpenRead(Zip))
            foreach (var entry in archive.Entries)
                unpackedBytes += entry.Length;
        CourseRestorer.FreeSpaceForTests.Value = 10;

        var refused = Assert.Throws<CourseRestorer.RestoreException>(Restore);

        Assert.Equal(RestoreWholeCourseWording.NotEnoughSpace(Code, courseBytes + unpackedBytes - 10), refused.Message);
        Assert.Equal(before, CourseFiles());
        Assert.Empty(Archives());
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        Assert.True(!Directory.Exists(shelf) || Directory.GetFileSystemEntries(shelf).Length == 0, "something was written beside the backups");
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        Assert.True(!Directory.Exists(restoring) || Directory.GetFileSystemEntries(restoring).Length == 0, "something was staged");
    }

    /// <summary>873-6b: with exactly the room needed the restore goes ahead (exactly enough is room).</summary>
    [Fact]
    public void ARestoreWithExactlyTheRoomGoesAhead()
    {
        long courseBytes = 0;
        foreach (string file in Directory.EnumerateFiles(CourseFolder, "*", SearchOption.AllDirectories))
            courseBytes += new FileInfo(file).Length;
        long unpackedBytes = 0;
        using (var archive = ZipFile.OpenRead(Zip))
            foreach (var entry in archive.Entries)
                unpackedBytes += entry.Length;
        CourseRestorer.FreeSpaceForTests.Value = courseBytes + unpackedBytes;

        Restore();

        Assert.Single(Archives());
        Assert.Contains("BACKUP", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
    }

    [Fact]
    public void ARecordAnotherComputerWroteSaysAnotherRestoreUnderWay()
    {
        WriteRecord("another computer, not this one", GoneOwner);

        var refused = Assert.Throws<CourseRestorer.RestoreException>(Restore);

        Assert.Equal(RestoreWholeCourseWording.AnotherRestoreUnderWay(Code), refused.Message);
        Assert.Empty(Archives());
    }

    [Fact]
    public void ARestoreRefusedAfterTheArchiveKeepsTheArchiveAndTheCourseAsItWas()
    {
        var before = CourseFiles();
        // Another computer's restore of the course begins while the archive is written.
        CourseRestorer.JustAfterTheArchive = () => WriteRecord("another computer, not this one", GoneOwner);

        var refused = Assert.Throws<CourseRestorer.RestoreException>(Restore);

        Assert.Equal(RestoreWholeCourseWording.AnotherRestoreUnderWay(Code), refused.Message);
        Assert.Single(Archives());
        Assert.Equal(before, CourseFiles());
        Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it was refused");
    }

    [Fact]
    public void ARestoresOwnUnpackingRecordDoesNotRefuseItAtTheThirdTime()
    {
        // As a refusal reads it: this process's own record counts as left over unless it is the asking restore's.
        string own = WriteRecord(ThisComputer.Id, WorkLease.LeaseBody(withStart: true));
        Assert.Equal(RestoreSettle.Unsettled.LeftOver, RestoreSettle.UnsettledRecord(Courses, Code, ownStaging: null));
        Assert.Null(RestoreSettle.UnsettledRecord(Courses, Code, ownStaging: own));
        CourseRestorer.DeleteTree(Path.Combine(Courses, ".internal", RestoreSwap.RestoringName));

        // End to end (the mac's RestoreRecoveryTests 279): asked with its own record written, the restore goes ahead.
        Restore();

        Assert.Equal("BACKUP front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
        Assert.Single(Archives());
    }

    [Fact]
    public void AnotherProgramsBuildLeaseTakenBeforeTheRestoreSaysCourseIsBeingBuiltElsewhere()
    {
        using var other = StrangerProcess.Start();
        try
        {
            string activity = Path.Combine(Courses, ".internal", "activity");
            Directory.CreateDirectory(activity);
            File.WriteAllText(Path.Combine(activity, $"{Code}.{WorkLease.Building}.{other.Id}.lease"),
                $"{other.Id}\n{other.ProcessName}\n2026-10-01T10:29:00.0000000Z\n");

            var refused = Assert.Throws<CourseRestorer.RestoreException>(Restore);

            Assert.Equal(AssistWording.CourseIsBeingBuiltElsewhere(Code), refused.Message);
            Assert.Empty(Archives());
        }
        finally
        {
            try { other.Kill(); other.WaitForExit(); } catch { }
        }
    }

    [Fact]
    public void TheRestoresBuildLeaseIsTakenFirstAndGoneOnceItEnds()
    {
        bool leaseHeldBeforeTheFirstAsk = false;
        CourseRestorer.WhileRestoringTheWholeCourse = () => leaseHeldBeforeTheFirstAsk = File.Exists(OwnLease);

        Restore();

        Assert.True(leaseHeldBeforeTheFirstAsk, "the restore did not hold its course-wide build lease before it asked");
        Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it finished");
    }

    // MARK: - Functions: helpers

    private static bool Flag(JsonObject facts, string key) => facts[key]?.GetValue<bool>() ?? false;

    private void Restore()
    {
        var item = new BackupItem(Code, DateTime.Now, Zip);
        var current = new Course(Code, CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));
        CourseRestorer.RestoreWholeCourse(item, current, Courses).GetAwaiter().GetResult();
    }

    private List<string> Archives()
    {
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        var found = new List<string>();
        if (!Directory.Exists(shelf)) return found;
        foreach (string zip in Directory.GetFiles(shelf, "*.zip"))
            found.Add(zip);
        return found;
    }

    /// <summary>A record of the course in a staging folder of its own; its folder is returned.</summary>
    private string WriteRecord(string computer, string owner, string phase = RestoreRecord.Unpacking)
    {
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        Directory.CreateDirectory(staging);
        RestoreRecord.Write(new RestoreRecord
        {
            Course = Code,
            Backup = "ICS3U backup.zip",
            From = "backups",
            Phase = phase,
            Computer = computer,
            Owner = owner,
            WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
        }, staging);
        return staging;
    }

    private SortedDictionary<string, string> CourseFiles()
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(CourseFolder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(CourseFolder, file)] = File.ReadAllText(file);
        return files;
    }

    private static void WriteCourse(string folder, string tag)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        File.WriteAllText(Path.Combine(folder, "index.md"), tag + " front page\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), tag + " section\n");
    }
}

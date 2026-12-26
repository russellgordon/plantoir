using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #873-7b (the mac's #909): every whole-course restore said to the teacher
/// leaves ONE trail line: <c>course restore left as it was</c> with why and
/// when a refusal was asked, <c>course restore stopped part way</c> for a
/// stop, <c>course restore kept files</c> for what a restore that worked
/// kept. No size, no list of names, no path but where files are kept.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreTrailTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string LeftAsItWas = "did not go ahead, and the course was left as it was";
    private const string StoppedPartWay = "a whole-course restore stopped part way";
    private const string KeptFiles = "a whole-course restore kept files";
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-trail-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Zip => Path.Combine(_root, "ICS3U backup.zip");
    private string TrailPath => Path.Combine(_root, "activity.txt");

    // MARK: - Initializer

    public RestoreTrailTests()
    {
        CourseActivity.Reset();
        CourseRestorer.JustAfterTheArchive = null;
        WriteCourse(CourseFolder, "LIVE");
        string then = Path.Combine(_root, "then", Code);
        WriteCourse(then, "BACKUP");
        CourseArchiver.ZipFolder(then, Zip);
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        CourseRestorer.FreeSpaceForTests.Value = null;
        CourseRestorer.JustAfterTheArchive = null;
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: refusals

    [Fact]
    public void ARestoreRefusedBeforeTheArchiveWritesOneLineAskedBeforeTheArchive()
    {
        WriteRecord("another computer, not this one");

        Assert.Throws<CourseRestorer.RestoreException>(Restore);

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.Contains("ICS3U backup.zip", line);
        Assert.Contains("refused: another restore of the course has not finished, asked before the archive", line);
        Assert.Empty(Lines("the course as it was is in Archived"));
        AssertNoSizeAndNoPath(line);
    }

    /// <summary>Beside a whole-course change outside Undo (#1070): the contract's whole line, once, and no phrase.</summary>
    [Fact]
    public void ARestoreRefusedForAnotherChangeWritesTheContractsLine()
    {
        using (CourseActivity.BeginChangeOutsideUndo(Folder, Code))
            Assert.Throws<CourseRestorer.RestoreException>(Restore);

        string line = Assert.Single(Lines("another change to this course was still being made"));
        Assert.EndsWith("Restore of ICS3U not started: another change to this course was still being made.", line);
        Assert.Empty(Lines("refused:"));
        Assert.Empty(Lines("the course as it was is in Archived"));
    }

    [Fact]
    public void ARestoreRefusedAfterTheArchiveWritesOneLineAskedAfterTheArchive()
    {
        CourseRestorer.JustAfterTheArchive = () => WriteRecord("another computer, not this one");

        Assert.Throws<CourseRestorer.RestoreException>(Restore);

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.Contains("refused: another restore of the course has not finished, asked after the archive", line);
    }

    [Fact]
    public void ARestoreRefusedBeforeTheSwapWritesOneLineOnceTheBackupWasOpened()
    {
        // The third ask as RestoreWholeCourse passes it, through the engine's seam: noted once, never again by the engine's catch.
        var hooks = RestoreSwap.Hooks.Real with
        {
            BeforeTheSwap = staging =>
            {
                WriteRecord("another computer, not this one");
                CourseRestorer.RefuseIfAnyApplies(Folder, Code, staging, null, WholeCourseRestoreTrail.AskedWhen.BeforeTheSwap, "ICS3U backup.zip");
            },
        };

        Assert.Throws<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreWholeCourseFrom(Zip, Code, Courses, hooks));

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.Contains("asked once the backup was opened, before anything moved", line);
        Assert.Empty(Lines(StoppedPartWay));
    }

    [Fact]
    public void ARestoreRefusedByTheSpaceCheckWritesOneLineWithNoSize()
    {
        CourseRestorer.FreeSpaceForTests.Value = 10;

        Assert.Throws<CourseRestorer.RestoreException>(Restore);

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.EndsWith("not enough free space on its disk", line);
        AssertNoSizeAndNoPath(line);
    }

    // MARK: - Functions: what the engine reported

    [Fact]
    public void EachWayTheEngineLeavesTheCourseAsItWasIsItsOwnPhrase()
    {
        string newcomers = Path.Combine("courses", "_backups", Code, "kept");
        var cases = new (RestoreSwap.Failure Failure, string Said)[]
        {
            (new RestoreSwap.Failure.LeftAsItWas("r", newcomers), "a file could not be moved, and every file went back; files made in the course meanwhile are kept in " + newcomers),
            (new RestoreSwap.Failure.LeftAsItWas("r", null, new RestoreSwap.Refused("section1", false, false)), "an item at the top of the course is locked or cannot be changed (section1)"),
            (new RestoreSwap.Failure.LeftAsItWas("r", null, new RestoreSwap.Refused(Code, true, false)), "the course folder is locked or cannot be changed"),
            (new RestoreSwap.Failure.Unreadable("r"), "the backup could not be read"),
            (new RestoreSwap.Failure.NoSpace(), "the disk filled while the backup was being opened"),
            (new RestoreSwap.Failure.AnotherRestoreUnderWay(), "refused: another restore of the course has not finished, asked when the restore began, before the backup was opened"),
        };
        foreach (var (failure, said) in cases)
        {
            File.Delete(TrailPath);
            WholeCourseRestoreTrail.NoteTheEngineFailure(failure, Code, "ICS3U backup.zip");
            string line = Assert.Single(Lines(LeftAsItWas));
            Assert.EndsWith(": " + said, line);
        }
    }

    /// <summary>
    /// Review 3a LOW 1 (873-7c): a failure before anything moved (here, at the
    /// unpack's first step) is noted as the mac notes it, otherProblem ("it
    /// could not finish"), never as a move that failed.
    /// </summary>
    [Fact]
    public void AFailureBeforeAnythingMovedWritesItCouldNotFinish()
    {
        var hooks = RestoreSwap.Hooks.Real with
        {
            Reached = point =>
            {
                if (point == "unpack") throw new IOException("the disk said no");
            },
        };

        Assert.ThrowsAny<Exception>(() => CourseRestorer.RestoreWholeCourseFrom(Zip, Code, Courses, hooks));

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.EndsWith(": it could not finish", line);
        Assert.DoesNotContain("a file could not be moved", line);
    }

    [Fact]
    public void ABackupWhoseSettingsDoNotReadWritesTheBackupCouldNotBeRead()
    {
        string bad = Path.Combine(_root, "bad", Code);
        WriteCourse(bad, "BAD");
        File.WriteAllText(Path.Combine(bad, "course_config.json"), "{ not json");
        string badZip = Path.Combine(_root, "ICS3U bad.zip");
        CourseArchiver.ZipFolder(bad, badZip);

        Assert.ThrowsAny<Exception>(() => CourseRestorer.RestoreWholeCourseFrom(badZip, Code, Courses, RestoreSwap.Hooks.Real));

        string line = Assert.Single(Lines(LeftAsItWas));
        Assert.EndsWith(": the backup could not be read", line);
    }

    [Fact]
    public void AStopPartWayWritesStoppedPartWayAndNotLeftAsItWas()
    {
        int forward = 0;
        int back = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) => { forward++; CourseRestorer.MoveEntry(from, to); if (forward == 2) throw new IOException("a move the test made fail"); },
            (from, to) => { back++; if (back == 1) throw new IOException("a move back the test made fail"); CourseRestorer.MoveEntry(from, to); });

        Assert.Throws<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreWholeCourseFrom(Zip, Code, Courses, hooks));

        string line = Assert.Single(Lines(StoppedPartWay));
        Assert.Contains("the files set aside are kept in courses", line);
        Assert.Empty(Lines(LeftAsItWas));
        Assert.DoesNotContain(_root, line);
    }

    // MARK: - Functions: what a restore that worked kept

    [Fact]
    public void ARestoreWithNoArchiveOverACourseWritesOneKeptFilesLine()
    {
        CourseRestorer.RestoreWholeCourseFrom(Zip, Code, Courses, RestoreSwap.Hooks.Real);

        string line = Assert.Single(Lines(KeptFiles));
        Assert.Contains("because no archive was made of what was in the course folder, so all of it is kept; they are in courses", line);
        AssertNoSizeAndNoPath(line);
    }

    [Fact]
    public void ARestoreWhoseArchiveDoesNotHoldAPageWrittenDuringItWritesOneKeptFilesLine()
    {
        CourseRestorer.JustAfterTheArchive = () => File.WriteAllText(Path.Combine(CourseFolder, "written meanwhile.md"), "new\n");

        Restore();

        string line = Assert.Single(Lines(KeptFiles));
        Assert.Contains("because the archive made first does not hold them as they are", line);
        Assert.Single(Lines("the course as it was is in Archived"));
    }

    [Fact]
    public void ARestoreThatWorkedAndKeptNothingWritesNoneOfTheseLines()
    {
        Restore();

        Assert.Empty(Lines(KeptFiles));
        Assert.Empty(Lines(LeftAsItWas));
        Assert.Empty(Lines(StoppedPartWay));
    }

    // MARK: - Functions: helpers

    private void Restore()
    {
        var item = new BackupItem(Code, DateTime.Now, Zip);
        var current = new Course(Code, CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));
        CourseRestorer.RestoreWholeCourse(item, current, Courses).GetAwaiter().GetResult();
    }

    private List<string> Lines(string containing)
    {
        var found = new List<string>();
        if (!File.Exists(TrailPath)) return found;
        foreach (string line in File.ReadAllLines(TrailPath))
            if (line.Contains(containing, StringComparison.Ordinal)) found.Add(line);
        return found;
    }

    /// <summary>Russell's rulings of 2026-12-07: no size, and no path but a kept folder inside the working folder.</summary>
    private void AssertNoSizeAndNoPath(string line)
    {
        Assert.DoesNotContain(_root, line);
        Assert.DoesNotContain(".internal", line);
        Assert.DoesNotMatch(@"\d\s*(bytes|KB|MB|GB|kB)", line);
        Assert.DoesNotMatch(@"space[^\d]*\d", line);
    }

    private void WriteRecord(string computer)
    {
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        Directory.CreateDirectory(staging);
        RestoreRecord.Write(new RestoreRecord
        {
            Course = Code,
            Backup = "ICS3U backup.zip",
            From = "backups",
            Phase = RestoreRecord.Unpacking,
            Computer = computer,
            Owner = GoneOwner,
            WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
        }, staging);
    }

    private static void WriteCourse(string folder, string tag)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        File.WriteAllText(Path.Combine(folder, "index.md"), tag + " front page\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), tag + " section\n");
    }
}

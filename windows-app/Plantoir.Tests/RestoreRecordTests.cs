using System.Globalization;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The whole-course restore's record and its hold (#873-3, the mac's #909):
/// <c>restore.json</c> says where the restore is before each step, in the
/// shape <c>file-formats.json</c> → <c>restoreRecord</c> gives, written to a
/// temporary, flushed and renamed over; the archive made first is flushed
/// before the first move; and the course is held against another restore of
/// it on this computer before anything is written, and let go however the
/// restore ends. Every test works on scratch folders it makes.
/// </summary>
public sealed class RestoreRecordTests : IDisposable
{
    private const string Code = "ICS3U";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-record-{Guid.NewGuid():N}");

    public RestoreRecordTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    private static JsonObject RestoreRecordContract =>
        ContractLoader.LoadJson("file-formats.json")["restoreRecord"]!.AsObject();

    private static JsonArray FaultCases =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["faultCases"]!.AsArray();

    // ---- The phases at their moments

    [Fact]
    public void BeforeTheFirstMoveTheRecordSaysSwappingWithEveryMoveInOrder()
    {
        var fixture = new Fixture(_root);
        RestoreRecord? atTheFirstMove = null;
        var hooks = new RestoreSwap.Hooks(
            (from, to) => { atTheFirstMove ??= fixture.Record(); CourseRestorer.MoveEntry(from, to); },
            CourseRestorer.MoveEntry);

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.NotNull(atTheFirstMove);
        Assert.Equal(RestoreRecord.Swapping, atTheFirstMove!.Phase);
        // Row 1's expectMoves, read from the contract, each move with its out.
        var expected = FaultCases[0]!["expectMoves"]!.AsArray().Select(move => move!.GetValue<string>()).ToList();
        var recorded = atTheFirstMove.Moves
            .Select(move => move.Out ? "out " + LastPart(move.From) : "in " + LastPart(move.To)).ToList();
        Assert.Equal(expected, recorded);
        Assert.Equal("course", atTheFirstMove.Kind);
        Assert.Equal(Code, atTheFirstMove.Course);
        Assert.Equal(Path.GetFileName(fixture.Zip), atTheFirstMove.Backup);
        Assert.Equal("backups", atTheFirstMove.From);
        Assert.Null(atTheFirstMove.Archive);
        Assert.Equal(ThisComputer.Id, atTheFirstMove.Computer);
        Assert.StartsWith(Environment.ProcessId + "\n", atTheFirstMove.Owner, StringComparison.Ordinal);
        Assert.True(DateTime.TryParseExact(atTheFirstMove.WrittenAt, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out _), atTheFirstMove.WrittenAt);
        Assert.Null(atTheFirstMove.JournalStep);
    }

    [Fact]
    public void BeforeTheUnpackTheRecordSaysUnpacking()
    {
        var fixture = new Fixture(_root);
        RestoreRecord? atTheUnpack = null;
        var hooks = RestoreSwap.Hooks.Real with
        {
            Reached = step => { if (step == "unpack") atTheUnpack = fixture.Record(); },
        };

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.NotNull(atTheUnpack);
        Assert.Equal(RestoreRecord.Unpacking, atTheUnpack!.Phase);
        Assert.Empty(atTheUnpack.Moves);
    }

    /// <summary>Each record as it was flushed, read from the temporary: unpacking, swapping, then done after the last move.</summary>
    [Fact]
    public void TheRecordsAreUnpackingThenSwappingThenDoneAfterTheLastMove()
    {
        var fixture = new Fixture(_root);
        var events = new List<string>();
        int moves = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) => { moves++; CourseRestorer.MoveEntry(from, to); },
            CourseRestorer.MoveEntry)
        {
            Reached = step => events.Add(step),
            Flushed = path => events.Add("flushed " + RestoreRecord.Read(path)?.Phase + " after " + moves + " moves"),
        };

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        int all = FaultCases[0]!["expectMoves"]!.AsArray().Count;
        Assert.Equal(new[]
        {
            "record unpacking", "flushed unpacking after 0 moves", "unpack", "media",
            "record swapping", "flushed swapping after 0 moves",
            "record done", $"flushed done after {all} moves",
        }, events.ToArray());
        Assert.False(fixture.AnythingStaged(), "the record stayed after the staging folder went");
    }

    [Fact]
    public void AStoppedRestoreSaidStoppedBeforeTheKeep()
    {
        var fixture = new Fixture(_root);
        var row6 = FaultCases[5]!["fault"]!.AsObject();
        int failForward = row6["failForward"]!.GetValue<int>();
        int failBack = row6["failBack"]!.GetValue<int>();
        RestoreRecord? atTheKeep = null;
        var hooks = Failing(failForward, failBack) with
        {
            Reached = step => { if (step == "keep") atTheKeep = fixture.Record(); },
        };

        Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.NotNull(atTheKeep);
        Assert.Equal(RestoreRecord.Stopped, atTheKeep!.Phase);
        Assert.False(fixture.AnythingStaged(), "the record stayed after the staging folder went");
    }

    // ---- writtenAfter (873-4d)

    /// <summary>
    /// The swapping record carries <c>writtenAfter</c>, never earlier than
    /// the zip's own last write time plus two seconds (a zip stores times to
    /// the even second, rounded up), here a zip whose time is a minute ahead.
    /// </summary>
    [Fact]
    public void TheSwappingRecordCarriesWrittenAfterNeverBeforeTheZipsTimePlusTwoSeconds()
    {
        var fixture = new Fixture(_root);
        DateTime zipTime = DateTime.UtcNow.AddMinutes(1);
        File.SetLastWriteTimeUtc(fixture.Zip, zipTime);
        zipTime = File.GetLastWriteTimeUtc(fixture.Zip);
        RestoreRecord? atTheFirstMove = null;
        var hooks = new RestoreSwap.Hooks(
            (from, to) => { atTheFirstMove ??= fixture.Record(); CourseRestorer.MoveEntry(from, to); },
            CourseRestorer.MoveEntry);

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.Equal(RestoreRecord.Swapping, atTheFirstMove?.Phase);
        Assert.NotNull(atTheFirstMove!.WrittenAfter);
        DateTime writtenAfter = RestoreRecord.ParsedMoment(atTheFirstMove.WrittenAfter!)!.Value;
        Assert.True(writtenAfter >= zipTime.AddSeconds(2).AddMilliseconds(-1), $"{atTheFirstMove.WrittenAfter} against the zip's {zipTime:O}");
        Assert.True(writtenAfter <= zipTime.AddSeconds(2), atTheFirstMove.WrittenAfter);
    }

    /// <summary>
    /// The live way back (873-4d): a page written into a backup's folder
    /// already moved in, then a forward move that fails; the page is kept
    /// with the newcomers at its path, the course is as it was, and nothing
    /// is left in staging.
    /// </summary>
    [Fact]
    public void APageWrittenIntoTheBackupsFolderBeforeAMoveFailsIsKeptWithTheNewcomers()
    {
        var fixture = new Fixture(_root);
        string course = Path.Combine(fixture.Courses, Code);
        var asItWas = FilesIn(course);
        string inside = Path.Combine("section1", "All Classes", "Written while restoring.md");
        string settingsInTheCourse = Path.Combine(course, "course_config.json");
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                if (to.Equals(settingsInTheCourse, StringComparison.OrdinalIgnoreCase) && from.Contains(".internal", StringComparison.Ordinal))
                {
                    string page = Path.Combine(course, inside);
                    File.WriteAllText(page, "written while restoring\n");
                    DateTime after = RestoreRecord.ParsedMoment(fixture.Record()!.WrittenAfter!)!.Value;
                    File.SetLastWriteTimeUtc(page, after.AddHours(1));
                    throw new IOException("a forward move the test made fail");
                }
                CourseRestorer.MoveEntry(from, to);
            },
            CourseRestorer.MoveEntry);

        Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.Equal(asItWas, FilesIn(course));
        string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
        var kept = Directory.GetDirectories(shelf, RestoreSwap.NewcomersKeptName(Code) + "*");
        Assert.Single(kept);
        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal) { [inside] = "written while restoring\n" }, FilesIn(kept[0]));
        Assert.False(fixture.AnythingStaged(), "the staging folder stayed");
    }

    private static SortedDictionary<string, string> FilesIn(string folder)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(folder, file)] = File.ReadAllText(file);
        return files;
    }

    // ---- The shape

    [Fact]
    public void TheRecordsKeysAreTheContractsAndItsVersionTheExamples()
    {
        var fixture = new Fixture(_root);
        JsonObject? written = null;
        var hooks = new RestoreSwap.Hooks(
            (from, to) => { written ??= JsonNode.Parse(File.ReadAllText(fixture.RecordPath()))!.AsObject(); CourseRestorer.MoveEntry(from, to); },
            CourseRestorer.MoveEntry);

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.NotNull(written);
        var fields = RestoreRecordContract["fields"]!.AsObject();
        foreach (var pair in written!)
            Assert.True(fields.ContainsKey(pair.Key), "a key restoreRecord.fields does not name: " + pair.Key);
        Assert.Equal(RestoreRecordContract["example"]!["version"]!.GetValue<int>(), written["version"]!.GetValue<int>());
        foreach (var pair in written["moves"]!.AsArray()[0]!.AsObject())
            Assert.Contains(pair.Key, new[] { "from", "to", "out" });
    }

    [Fact]
    public void TheContractsExampleReadsBackWithItsEveryValue()
    {
        var example = RestoreRecordContract["example"]!.AsObject();
        string path = Path.Combine(_root, "example.json");
        File.WriteAllText(path, example.ToJsonString());

        var read = RestoreRecord.Read(path);

        Assert.NotNull(read);
        var expected = WithoutNulls(example);
        var again = JsonNode.Parse(read!.ToJson())!.AsObject();
        Assert.True(JsonNode.DeepEquals(expected, again), "read back as " + again.ToJsonString());
    }

    [Fact]
    public void ARecordWithOnlyTheRequiredKeysReadsWithNullsAndAnUnknownKeyIsIgnored()
    {
        var record = WithoutNulls(RestoreRecordContract["example"]!.AsObject());
        foreach (string key in AbsentKeys()) record.Remove(key);
        record["aKeyNoReaderKnows"] = 3;
        string path = Path.Combine(_root, "required.json");
        File.WriteAllText(path, record.ToJsonString());

        var read = RestoreRecord.Read(path);

        Assert.NotNull(read);
        Assert.Null(read!.From);
        Assert.Null(read.Archive);
        Assert.Null(read.JournalStep);
        Assert.Null(read.KeepsWhatWasReplaced);
        Assert.False(read.KeepsWhatWasReplaced == true);
        Assert.Null(read.ArchiveBegan);
        Assert.Null(read.LeftOutOnPurpose);
        Assert.Null(read.WrittenAfter);
        Assert.Equal(RestoreRecord.Swapping, read.Phase);
        Assert.Equal(2, read.Moves.Count);
    }

    // ---- The flushes

    [Fact]
    public void TheArchiveMadeFirstIsFlushedBeforeTheSwappingRecord()
    {
        var fixture = new Fixture(_root);
        string archive = Path.Combine(fixture.Courses, "_backups", Code, "ICS3U archived 2026-12-07_101500.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
        File.WriteAllText(archive, "the archive made first");
        var events = new List<string>();
        var hooks = RestoreSwap.Hooks.Real with
        {
            Reached = step => events.Add(step),
            Flushed = path => events.Add("flushed " + Path.GetFileName(path)),
        };

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks, archivedFirst: archive);

        int flushed = events.IndexOf("flushed " + Path.GetFileName(archive));
        Assert.True(flushed >= 0, "the archive was never flushed: " + string.Join(", ", events));
        Assert.True(flushed < events.IndexOf("record swapping"), "the archive was flushed after the swapping record: " + string.Join(", ", events));
    }

    /// <summary>Must-fail 4's test: each record goes to the temporary, is flushed there, and is renamed over restore.json.</summary>
    [Fact]
    public void EachRecordIsFlushedAsTheTemporaryThenRenamedOver()
    {
        var fixture = new Fixture(_root);
        var flushedNames = new List<string>();
        bool checkedAtTheFirstMove = false;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                if (!checkedAtTheFirstMove)
                {
                    checkedAtTheFirstMove = true;
                    string staging = Path.GetDirectoryName(fixture.RecordPath())!;
                    Assert.True(File.Exists(Path.Combine(staging, RestoreRecord.FileName)), "no restore.json");
                    Assert.False(File.Exists(Path.Combine(staging, RestoreRecord.TemporaryName)), "the temporary was not renamed over");
                }
                CourseRestorer.MoveEntry(from, to);
            },
            CourseRestorer.MoveEntry)
        {
            Flushed = path => flushedNames.Add(Path.GetFileName(path)),
        };

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.True(checkedAtTheFirstMove);
        // unpacking, swapping and done: three records, each flushed as the temporary.
        Assert.Equal(new[] { RestoreRecord.TemporaryName, RestoreRecord.TemporaryName, RestoreRecord.TemporaryName }, flushedNames.ToArray());
    }

    // ---- The hold

    [Fact]
    public void ASecondRestoreWhileTheFirstHoldsTheCourseIsRefusedAndWritesNothing()
    {
        var fixture = new Fixture(_root);
        using var firstIsMoving = new ManualResetEventSlim();
        using var secondHasEnded = new ManualResetEventSlim();
        Exception? firstError = null;
        var first = new Thread(() =>
        {
            try
            {
                bool waited = false;
                var hooks = new RestoreSwap.Hooks(
                    (from, to) =>
                    {
                        if (!waited) { waited = true; firstIsMoving.Set(); secondHasEnded.Wait(); }
                        CourseRestorer.MoveEntry(from, to);
                    },
                    CourseRestorer.MoveEntry);
                CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);
            }
            catch (Exception error) { firstError = error; firstIsMoving.Set(); }
        }) { IsBackground = true };
        first.Start();
        firstIsMoving.Wait();
        string restoring = Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName);
        var stagedBefore = Directory.GetFileSystemEntries(restoring).Length;

        string? said = null;
        try
        {
            var second = new RestoreSwap.Hooks(
                (from, to) => throw new InvalidOperationException("the second restore moved something"),
                CourseRestorer.MoveEntry);
            try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, second); }
            catch (CourseRestorer.RestoreException refused) { said = refused.Message; }
            Assert.Equal(stagedBefore, Directory.GetFileSystemEntries(restoring).Length);
        }
        finally
        {
            secondHasEnded.Set();
            first.Join();
        }

        Assert.Null(firstError);
        Assert.Equal(RestoreWholeCourseWording.AnotherRestoreUnderWay(Code), said);
        Assert.False(fixture.AnythingStaged());
    }

    [Fact]
    public void TheHoldIsLetGoHoweverTheRestoreEnds()
    {
        // Success.
        var fixture = new Fixture(_root);
        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real);
        Assert.True(TakenOnAnotherThread(fixture.Courses), "held after a restore that worked");

        // Left as it was.
        fixture = new Fixture(_root);
        Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, Failing(1, 0)));
        Assert.True(TakenOnAnotherThread(fixture.Courses), "held after a restore left as it was");

        // Stopped part way (row 6's faults).
        fixture = new Fixture(_root);
        var row6 = FaultCases[5]!["fault"]!.AsObject();
        Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses,
                Failing(row6["failForward"]!.GetValue<int>(), row6["failBack"]!.GetValue<int>())));
        Assert.True(TakenOnAnotherThread(fixture.Courses), "held after a restore that stopped part way");

        // Refused: another holds it; once that one lets go, nothing is left held.
        fixture = new Fixture(_root);
        using (new RestoreWholeCourseContractTests.HoldOnAnotherThread(Code, fixture.Courses))
        {
            Assert.Throws<CourseRestorer.RestoreException>(
                () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real));
        }
        Assert.True(TakenOnAnotherThread(fixture.Courses), "held after a refused restore");
    }

    // ---- Helpers

    private static string LastPart(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>Hooks whose <paramref name="failForward"/>-th move and <paramref name="failBack"/>-th move back throw (0: none).</summary>
    private static RestoreSwap.Hooks Failing(int failForward, int failBack)
    {
        int forward = 0;
        int back = 0;
        return new RestoreSwap.Hooks(
            (from, to) =>
            {
                if (++forward == failForward) throw new IOException("a forward move the test made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) =>
            {
                if (++back == failBack) throw new IOException("a move back the test made fail");
                CourseRestorer.MoveEntry(from, to);
            });
    }

    /// <summary>Whether the course's hold can be taken on a fresh thread now; let go on that thread at once.</summary>
    private static bool TakenOnAnotherThread(string courses)
    {
        bool taken = false;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var hold = RestoreSwap.HoldTheCourse(Code, courses);
                taken = hold is not null;
                if (hold is not null) RestoreSwap.LetGo(hold);
            }
            catch (Exception thrown) { error = thrown; }
        });
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException("taking the hold threw", error);
        return taken;
    }

    /// <summary><c>restoreRecord.absentKeys</c>' names: the list before "may be absent".</summary>
    private static List<string> AbsentKeys()
    {
        string sentence = RestoreRecordContract["absentKeys"]!.GetValue<string>();
        string list = sentence[..sentence.IndexOf(" may be absent", StringComparison.Ordinal)];
        var names = new List<string>();
        foreach (string part in list.Replace(" and ", ", ").Split(", "))
            names.Add(part.Trim());
        Assert.Contains("keepsWhatWasReplaced", names);
        return names;
    }

    private static JsonObject WithoutNulls(JsonObject example)
    {
        var copy = new JsonObject();
        foreach (var pair in example)
            if (pair.Value is not null) copy[pair.Key] = pair.Value.DeepClone();
        return copy;
    }

    /// <summary>A live ICS3U and a backup of it, made as CourseArchiver makes one, outside courses\.</summary>
    private sealed class Fixture
    {
        public string Courses { get; }
        public string Zip { get; }

        public Fixture(string root)
        {
            string place = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Courses = Path.Combine(place, "Teaching", "courses");
            string source = Path.Combine(place, "then", Code);
            WriteCourse(source, "BACKUP");
            Zip = Path.Combine(place, "ICS3U backup.zip");
            CourseArchiver.ZipFolder(source, Zip);
            WriteCourse(Path.Combine(Courses, Code), "LIVE");
        }

        /// <summary>The one restore.json under courses\.internal\restoring\.</summary>
        public string RecordPath() =>
            Directory.GetFiles(Path.Combine(Courses, ".internal", RestoreSwap.RestoringName), RestoreRecord.FileName, SearchOption.AllDirectories).Single();

        /// <summary>The record as it is now, or null when there is none.</summary>
        public RestoreRecord? Record()
        {
            string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
            if (!Directory.Exists(restoring)) return null;
            var found = Directory.GetFiles(restoring, RestoreRecord.FileName, SearchOption.AllDirectories);
            return found.Length == 1 ? RestoreRecord.Read(found[0]) : null;
        }

        public bool AnythingStaged()
        {
            string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
            return Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any();
        }

        private static void WriteCourse(string folder, string tag)
        {
            Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
            Write(Path.Combine(folder, ".obsidian", "app.json"), $"{{\"tag\": \"{tag}\"}}");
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
}

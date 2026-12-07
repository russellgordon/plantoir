using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json → backups.restoreWholeCourse</c> (#873, the
/// mac's #909 and its <c>RestoreWholeCourseContractTests.runFaultCase</c>):
/// every <c>faultCases</c> row replayed on scratch folders through the staged
/// engine, its fixture the contract's <c>faultFixture</c>. A row a later piece
/// owns is held by name in <see cref="NamedGapLedger.RestoreWholeCourseFaultCases"/>
/// and must still stop at the fault or key this replay does not know yet.
/// </summary>
public class RestoreWholeCourseContractTests : IDisposable
{
    private const string Code = "ICS3U";

    /// <summary>The fault keys this replay lays; any other stops the case at "a fault this replay does not lay".</summary>
    private static readonly HashSet<string> FaultsLaid = new(StringComparer.Ordinal)
    {
        "failForward", "noCourse", "backupSettingsUnreadable",
    };

    /// <summary>The case keys this replay checks; any other stops the case at "a key this replay does not check".</summary>
    private static readonly HashSet<string> KeysChecked = new(StringComparer.Ordinal)
    {
        "name", "fault", "expectMoves", "course", "kept", "staging", "says", "trail",
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-whole-{Guid.NewGuid():N}");

    public RestoreWholeCourseContractTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    private static JsonObject Whole =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!.AsObject();

    private static JsonObject Wording => Whole["wording"]!.AsObject();

    public static IEnumerable<object[]> Cases()
    {
        foreach (var faultCase in Whole["faultCases"]!.AsArray())
            yield return new object[] { faultCase!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheFaultCases()
    {
        // 19 when 873-1a was written; a count that falls is a contract change to read.
        Assert.True(Whole["faultCases"]!.AsArray().Count >= 19);
        Assert.Equal(Whole["faultCases"]!.AsArray().Count, Cases().Count());
    }

    [Fact]
    public void EveryHeldFaultCaseIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseFaultCases, Cases().Select(row => (string)row[0]));

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryFaultCase(string name)
    {
        if (NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseFaultCases, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => RunFaultCase(name),
                "a fault this replay does not lay", "this replay does not check");
            return;
        }
        RunFaultCase(name);
    }

    // ---- The wording and the names

    [Fact]
    public void LeftAsItWasIsTheContractsSentence()
    {
        string template = Wording["leftAsItWas"]!.GetValue<string>();
        string expected = template.Replace("{CODE}", "MPM2D").Replace("{REASON}", "the disk is not responding.");
        Assert.Equal(expected, RestoreWholeCourseWording.LeftAsItWas("MPM2D", "the disk is not responding."));
    }

    [Fact]
    public void EveryOtherWordingKeyIsHeldByName()
    {
        var keys = new List<string>();
        foreach (var pair in Wording)
        {
            // leftAsItWas is said (above); joins says how sentences join, and is no sentence.
            if (pair.Key is "leftAsItWas" or "joins") continue;
            keys.Add(pair.Key);
            Assert.True(NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseWording, pair.Key) is not null,
                $"wording.{pair.Key} is neither said here nor held by name in the ledger");
        }
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseWording, keys);
    }

    [Fact]
    public void KeptInPlaceIsTheContracts()
    {
        var contract = Whole["keptInPlace"]!.AsArray().Select(name => name!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        Assert.True(contract.SetEquals(RestoreSwap.KeptInPlace),
            "keptInPlace: " + string.Join(", ", RestoreSwap.KeptInPlace));
    }

    [Fact]
    public void AReasonThatNamesAStagingFolderIsNotShown()
    {
        var row = Whole["reasonCases"]!.AsArray()[1]!;
        string message = row["error"]!["message"]!.GetValue<string>();
        Assert.True(RestoreSwap.MentionsStaging(message));
        Assert.Equal(row["reason"]!.GetValue<string>(), RestoreSwap.ReasonWithoutStagingPaths(new IOException(message)));
    }

    // ---- Own facts

    /// <summary>Every move's two ends, forward and back, are inside courses\, and the staging folder is under courses\.internal\restoring\.</summary>
    [Fact]
    public void EveryMoveStaysInsideTheCourses()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var ends = new List<string>();
        int forward = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                ends.Add(from); ends.Add(to);
                forward++;
                if (forward == 7) throw new IOException("a forward move the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) => { ends.Add(from); ends.Add(to); CourseRestorer.MoveEntry(from, to); });

        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks); }
        catch (CourseRestorer.RestoreException) { }

        Assert.True(ends.Count > 14, $"the swap made {ends.Count / 2} moves");
        string courses = Path.GetFullPath(fixture.Courses) + Path.DirectorySeparatorChar;
        string restoring = Path.Combine(courses, ".internal", "restoring") + Path.DirectorySeparatorChar;
        foreach (string end in ends)
            Assert.StartsWith(courses, Path.GetFullPath(end), StringComparison.OrdinalIgnoreCase);
        foreach (string end in ends)
        {
            string full = Path.GetFullPath(end);
            if (full.StartsWith(Path.Combine(courses, Code) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            Assert.StartsWith(restoring, full, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>An Archived whole course whose settings do not read is refused before anything arrives.</summary>
    [Fact]
    public void AnArchivedCourseWhoseSettingsDoNotReadIsRefused()
    {
        var fixture = new Fixture(_root, noCourse: true, backupSettingsUnreadable: true);
        string archived = Path.Combine(CourseArchiver.BackupsDirectory(fixture.Courses, Code), "ICS3U archived.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(archived)!);
        File.Move(fixture.Zip, archived);
        var item = new ArchivedItem(Code, null, DateTime.Now, archived);

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.Restore(item, fixture.Courses, Array.Empty<Course>()));

        Assert.StartsWith(CourseRestorer.ArchiveUnreadable(""), refused.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(fixture.Courses, Code)), "a course arrived from an archive whose settings do not read");
        Assert.True(File.Exists(archived), "the archive went although nothing was restored");
    }

    // ---- The replay

    private void RunFaultCase(string name)
    {
        JsonObject faultCase = Whole["faultCases"]!.AsArray().First(row => row!["name"]!.GetValue<string>() == name)!.AsObject();
        var fault = faultCase["fault"] as JsonObject;
        if (fault is not null)
            foreach (var pair in fault)
                if (!FaultsLaid.Contains(pair.Key))
                    throw new InvalidOperationException("a fault this replay does not lay: " + pair.Key);
        foreach (var pair in faultCase)
            if (!KeysChecked.Contains(pair.Key))
                throw new InvalidOperationException("a key this replay does not check: " + pair.Key);

        bool noCourse = fault?["noCourse"]?.GetValue<bool>() == true;
        bool unreadable = fault?["backupSettingsUnreadable"]?.GetValue<bool>() == true;
        int failForward = fault?["failForward"]?.GetValue<int>() ?? 0;

        string says = faultCase["says"]?.GetValue<string>() ?? "";
        if (says is not ("" or "leftAsItWas" or "archiveUnreadable"))
            throw new InvalidOperationException("a key this replay does not check: says " + says);
        string? trail = faultCase["trail"]?.GetValue<string>();
        if (trail is not null && NamedGapLedger.Holding(NamedGapLedger.ActivityTrailEvents, trail) is null)
            throw new InvalidOperationException("a key this replay does not check: trail " + trail);
        // Every trail event this table names is held under ActivityTrailEvents until 873-7, so none is checked yet.

        var fixture = new Fixture(_root, noCourse, unreadable);
        var before = fixture.CourseFiles();
        var moves = new List<string>();
        int forward = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                bool goesAside = Path.GetFileName(Path.GetDirectoryName(to)) == RestoreSwap.AsideName;
                moves.Add(goesAside ? "out " + Path.GetFileName(from) : "in " + Path.GetFileName(to));
                forward++;
                if (forward == failForward) throw new IOException("a forward move the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            CourseRestorer.MoveEntry);

        string? said = null;
        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks); }
        catch (CourseRestorer.RestoreException refused) { said = refused.Message; }

        if (faultCase["expectMoves"] is JsonArray expectMoves)
            Assert.Equal(expectMoves.Select(move => move!.GetValue<string>()).ToList(), moves);

        switch (faultCase["course"]?.GetValue<string>())
        {
            case "asItWas":
                AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
                break;
            case "theBackup":
                var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
                if (before.TryGetValue(".git/HEAD", out string? head)) expected[".git/HEAD"] = head;
                AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course with .git where it was");
                break;
            case null:
                break;
            case var other:
                throw new InvalidOperationException("a key this replay does not check: course " + other);
        }

        if (faultCase["kept"] is JsonNode keptNode)
        {
            string backups = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
            bool kept = Directory.Exists(backups) && Directory.EnumerateDirectories(backups).Any();
            Assert.True(keptNode.GetValue<bool>() == kept, $"kept: expected {keptNode.GetValue<bool>()}, found {kept}");
        }

        if (faultCase["staging"]?.GetValue<string>() == "removed")
        {
            string restoring = Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName);
            Assert.False(Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any(),
                "something was left in courses\\.internal\\restoring");
        }

        switch (says)
        {
            case "":
                Assert.True(said is null, "the restore said: " + said);
                break;
            case "leftAsItWas":
                Assert.NotNull(said);
                Assert.StartsWith(RestoreWholeCourseWording.LeftAsItWas(Code, ""), said, StringComparison.Ordinal);
                Assert.False(RestoreSwap.MentionsStaging(said), "the sentence names a staging folder: " + said);
                break;
            case "archiveUnreadable":
                Assert.NotNull(said);
                Assert.StartsWith(CourseRestorer.ArchiveUnreadable(""), said, StringComparison.Ordinal);
                break;
        }
    }

    private static void AssertSameFiles(IDictionary<string, string> expected, IDictionary<string, string> found, string what)
    {
        Assert.True(expected.Count == found.Count && expected.All(pair => found.TryGetValue(pair.Key, out var text) && text == pair.Value),
            $"{what}: expected [{string.Join("; ", expected.Select(pair => pair.Key + "=" + pair.Value.Trim()))}] " +
            $"found [{string.Join("; ", found.Select(pair => pair.Key + "=" + pair.Value.Trim()))}]");
    }

    /// <summary>The contract's <c>faultFixture</c>: a live ICS3U with .git, and a backup of it made as CourseArchiver makes one, outside courses\.</summary>
    private sealed class Fixture
    {
        public string Courses { get; }
        public string Zip { get; }
        private readonly string _source;

        public Fixture(string root, bool noCourse, bool backupSettingsUnreadable)
        {
            string place = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Courses = Path.Combine(place, "Teaching", "courses");
            Directory.CreateDirectory(Courses);
            _source = Path.Combine(place, "then", Code);
            WriteCourse(_source, "BACKUP");
            if (backupSettingsUnreadable) File.WriteAllText(Path.Combine(_source, "course_config.json"), "not settings");
            Zip = Path.Combine(place, "ICS3U backup.zip");
            CourseArchiver.ZipFolder(_source, Zip);
            if (!noCourse)
            {
                string course = Path.Combine(Courses, Code);
                WriteCourse(course, "LIVE");
                Write(Path.Combine(course, ".git", "HEAD"), "ref: refs/heads/main\n");
            }
        }

        public SortedDictionary<string, string> CourseFiles() => FilesIn(Path.Combine(Courses, Code));

        public SortedDictionary<string, string> BackupFiles() => FilesIn(_source);

        private static SortedDictionary<string, string> FilesIn(string folder)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (!Directory.Exists(folder)) return files;
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
            return files;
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

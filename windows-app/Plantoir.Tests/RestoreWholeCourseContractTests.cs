using System.Security.AccessControl;
using System.Security.Principal;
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
        "failForward", "failBack", "intruder", "noCourse", "backupSettingsUnreadable",
        "readOnlyCourseFolder", "lockedAtTop", "readOnlyAtTop", "lockedInside", "heldByAnotherRestore",
    };

    /// <summary>The case keys this replay checks; any other stops the case at "a key this replay does not check".</summary>
    private static readonly HashSet<string> KeysChecked = new(StringComparer.Ordinal)
    {
        "name", "fault", "expectMoves", "settingsInTheCourse", "course", "kept", "staging", "says", "trail", "lockedName",
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-whole-{Guid.NewGuid():N}");

    public RestoreWholeCourseContractTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Denies.RemoveEvery(_root);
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

    /// <summary>The keys 873-1b says, each filled from its template and from the app.</summary>
    public static IEnumerable<object[]> SaidKeys() =>
        new[] { "stoppedPartWay", "stoppedPartWayNothingToOpen", "notInTheSidebar", "restoreAgainToPutItRight", "newcomersKept" }
            .Select(key => new object[] { key });

    [Theory]
    [MemberData(nameof(SaidKeys))]
    public void EachSentenceOfTheWayBackIsTheContracts(string key)
    {
        string kept = "courses\\_backups\\ICS3U\\ICS3U before a restore 2026-12-07_101500";
        string expected = Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{KEPT}", kept);
        string said = key switch
        {
            "stoppedPartWay" => RestoreWholeCourseWording.StoppedPartWay(Code, kept),
            "stoppedPartWayNothingToOpen" => RestoreWholeCourseWording.StoppedPartWayNothingToOpen(Code),
            "notInTheSidebar" => RestoreWholeCourseWording.NotInTheSidebar(Code),
            "restoreAgainToPutItRight" => RestoreWholeCourseWording.RestoreAgainToPutItRight(Code),
            "newcomersKept" => RestoreWholeCourseWording.NewcomersKept(Code, kept),
            _ => throw new InvalidOperationException(key),
        };
        Assert.Equal(expected, said);
    }

    /// <summary>The keys 873-2 says, each filled from its template (and unlockIt from the Windows placeholder) and from the app.</summary>
    public static IEnumerable<object[]> LockKeys() =>
        new[] { "leftAsItWasLocked", "leftAsItWasFolderLocked", "leftAsItWasInUse", "unlockIt" }
            .Select(key => new object[] { key });

    /// <summary><c>placeholders.unlockInTheFileManager.windows</c>, read by key.</summary>
    private static string UnlockInTheFileManager =>
        Whole["placeholders"]!["unlockInTheFileManager"]!["windows"]!.GetValue<string>();

    private static string Filled(string key, string name) =>
        Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{NAME}", name)
            .Replace("{unlockInTheFileManager}", UnlockInTheFileManager);

    /// <summary><c>anotherRestoreUnderWay</c>, filled from its template and from the app (873-3).</summary>
    [Fact]
    public void AnotherRestoreUnderWayIsTheContracts() =>
        Assert.Equal(Filled("anotherRestoreUnderWay", ""), RestoreWholeCourseWording.AnotherRestoreUnderWay(Code));

    [Theory]
    [MemberData(nameof(LockKeys))]
    public void EachSentenceOfALockIsTheContracts(string key)
    {
        string said = key switch
        {
            "leftAsItWasLocked" => RestoreWholeCourseWording.LeftAsItWasLocked(Code, "index.md"),
            "leftAsItWasFolderLocked" => RestoreWholeCourseWording.LeftAsItWasFolderLocked(Code),
            "leftAsItWasInUse" => RestoreWholeCourseWording.LeftAsItWasInUse(Code, "index.md"),
            "unlockIt" => RestoreWholeCourseWording.UnlockIt,
            _ => throw new InvalidOperationException(key),
        };
        Assert.Equal(Filled(key, "index.md"), said);
    }

    [Fact]
    public void TheKeptFoldersAreNamedAsTheContractNamesThem()
    {
        var names = Whole["keptFolders"]!["names"]!;
        Assert.Equal(names["stoppedPartWay"]!.GetValue<string>().Replace("<CODE>", Code), RestoreSwap.StoppedRestoreName(Code));
        Assert.Equal(names["newcomers"]!.GetValue<string>().Replace("<CODE>", Code), RestoreSwap.NewcomersKeptName(Code));
    }

    [Fact]
    public void EveryOtherWordingKeyIsHeldByName()
    {
        var said = SaidKeys().Concat(LockKeys()).Select(row => (string)row[0]).ToHashSet(StringComparer.Ordinal);
        said.Add("anotherRestoreUnderWay");
        var keys = new List<string>();
        foreach (var pair in Wording)
        {
            // leftAsItWas and the way back's keys are said (above); joins says how sentences join, and is no sentence.
            if (pair.Key is "leftAsItWas" or "joins" || said.Contains(pair.Key)) continue;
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

    /// <summary>A top-level FILE another program holds open (FileShare.None): the course as it was, and the file named as in use.</summary>
    [Fact]
    public void ATopLevelFileHeldOpenIsNamedAsInUse()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string? said;
        using (File.Open(Path.Combine(fixture.Courses, Code, "index.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            said = RestoreSaid(fixture);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.Equal(Filled("leftAsItWasInUse", "index.md"), said);
    }

    /// <summary>
    /// A top-level FOLDER with a file inside held open: Windows refuses the
    /// folder's rename with access denied (measured 2026-11-14 and again in
    /// 873-2), and no deny entry says lock, so the folder is named as in use,
    /// never as locked.
    /// </summary>
    [Fact]
    public void ATopLevelFolderWithAFileHeldOpenInsideIsNamedAsInUse()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string? said;
        using (File.Open(Path.Combine(fixture.Courses, Code, "Concepts", "Unit 1", "Concept 1.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            said = RestoreSaid(fixture);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.Equal(Filled("leftAsItWasInUse", "Concepts"), said);
    }

    /// <summary>
    /// The read-only attribute alone on a top-level file: measured in 873-2,
    /// a rename of such a file succeeds, so the restore goes ahead, the course
    /// is the backup's and nothing is named.
    /// </summary>
    [Fact]
    public void TheReadOnlyAttributeAloneAtTheTopIsNoObstacle()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string index = Path.Combine(fixture.Courses, Code, "index.md");
        File.SetAttributes(index, File.GetAttributes(index) | FileAttributes.ReadOnly);

        string? said = RestoreSaid(fixture);

        Assert.True(said is null, "the restore said: " + said);
        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = before[".git/HEAD"];
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course with .git where it was");
        string restoring = Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName);
        Assert.False(Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any(),
            "something was left in courses\\.internal\\restoring");
    }

    private static string? RestoreSaid(Fixture fixture)
    {
        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real); }
        catch (CourseRestorer.RestoreException refused) { return refused.Message; }
        return null;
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

    /// <summary>
    /// The way back's stop at the backup's settings: a forward failure after
    /// the backup's course_config.json had moved in (the rename landed, then
    /// an error), and that settings file will not move back out. The way back
    /// stops there, so the course is the backup's whole, under its settings,
    /// rather than a mix.
    /// </summary>
    [Fact]
    public void TheBackupsSettingsThatWillNotLeaveStopTheWayBack()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        int forward = 0;
        int back = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                forward++;
                CourseRestorer.MoveEntry(from, to);
                if (forward == 10) throw new IOException("an error after the last move in had landed");
            },
            (from, to) =>
            {
                back++;
                if (back == 1) throw new IOException("a move back the test made fail");
                CourseRestorer.MoveEntry(from, to);
            });

        var stopped = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = "ref: refs/heads/main\n";
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course, whole, under its settings");
        Assert.Equal(1, back);
        Assert.StartsWith(StoppedPartWayUpToTheStamp(), stopped.Message, StringComparison.Ordinal);
        Assert.True(KeptFiles(fixture.Courses).ContainsKey("course_config.json"), "the course's own settings were not kept");
    }

    /// <summary>A stopped restore whose kept folder holds only .obsidian names it: hidden files count (joins, the review's M-c).</summary>
    [Fact]
    public void AKeptFolderHoldingOnlyHiddenFilesIsNamed()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        foreach (string entry in Directory.EnumerateFileSystemEntries(course))
            if (Path.GetFileName(entry) is not (".obsidian" or ".git")) CourseRestorer.DeleteTree(entry);
        int forward = 0;
        int back = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                forward++;
                if (forward == 2) throw new IOException("a forward move the test made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) =>
            {
                back++;
                if (back == 1) throw new IOException("a move back the test made fail");
                CourseRestorer.MoveEntry(from, to);
            });

        var stopped = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.StartsWith(StoppedPartWayUpToTheStamp(), stopped.Message, StringComparison.Ordinal);
        Assert.True(KeptFiles(fixture.Courses).ContainsKey(".obsidian/app.json"), "the course's .obsidian was not kept");
    }

    /// <summary>A kept folder's name already taken in courses\_backups\ICS3U\ gets " (2)", and nothing there is moved over.</summary>
    [Fact]
    public void ANameAlreadyTakenInTheBackupsFolderGetsANumber()
    {
        string courses = Path.Combine(_root, "taken", "courses");
        string shelf = Path.Combine(courses, "_backups", Code);
        string taken = Path.Combine(shelf, RestoreSwap.StoppedRestoreName(Code) + " 2026-12-07_101500");
        Directory.CreateDirectory(taken);
        File.WriteAllText(Path.Combine(taken, "first.md"), "first\n");
        string item = Path.Combine(courses, ".internal", "restoring", "X", RestoreSwap.AsideName);
        Directory.CreateDirectory(item);
        File.WriteAllText(Path.Combine(item, "second.md"), "second\n");

        string? kept = RestoreSwap.MoveToTheBackupsFolder(item, Code, RestoreSwap.StoppedRestoreName(Code), courses, "2026-12-07_101500");

        Assert.Equal(taken + " (2)", kept);
        Assert.Equal("first\n", File.ReadAllText(Path.Combine(taken, "first.md")));
        Assert.Equal("second\n", File.ReadAllText(Path.Combine(taken + " (2)", "second.md")));
    }

    /// <summary>With the course archived first, the stopped sentence ends with stoppedPartWayArchived (joins).</summary>
    [Fact]
    public void AStoppedRestoreOfAnArchivedCourseSaysWhereItIs()
    {
        string kept = "courses\\_backups\\ICS3U\\ICS3U before a restore 2026-12-07_101500";
        string said = RestoreWholeCourseWording.Problem(new RestoreSwap.Failure.StoppedPartWay(kept, true), Code, settingsAreBack: false, archived: true).Message;
        Assert.Equal(
            RestoreWholeCourseWording.StoppedPartWay(Code, kept) + " " + RestoreWholeCourseWording.NotInTheSidebar(Code) + " "
            + RestoreWholeCourseWording.RestoreAgainToPutItRight(Code) + " " + OneSectionRestoreWording.StoppedPartWayArchived,
            said);
        string settingsBack = RestoreWholeCourseWording.Problem(new RestoreSwap.Failure.StoppedPartWay(kept, false), Code, settingsAreBack: true, archived: false).Message;
        Assert.Equal(RestoreWholeCourseWording.StoppedPartWayNothingToOpen(Code), settingsBack);
    }

    /// <summary>The filled stoppedPartWay for ICS3U up to the kept folder's stamp.</summary>
    private static string StoppedPartWayUpToTheStamp() =>
        UpToTheStamp(RestoreWholeCourseWording.StoppedPartWay(Code, "\0"), RestoreSwap.StoppedRestoreName(Code));

    /// <summary>The filled newcomersKept for ICS3U up to the kept folder's stamp.</summary>
    private static string NewcomersKeptUpToTheStamp() =>
        UpToTheStamp(RestoreWholeCourseWording.NewcomersKept(Code, "\0"), RestoreSwap.NewcomersKeptName(Code));

    private static string UpToTheStamp(string filledWithAMarker, string keptName) =>
        filledWithAMarker[..filledWithAMarker.IndexOf('\0')] + Path.Combine("courses", "_backups", Code, keptName) + " ";

    /// <summary>Every file kept in a folder under courses\_backups\ICS3U\, by its path inside the course (the mac's everythingKept).</summary>
    private static Dictionary<string, string> KeptFiles(string courses)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        string shelf = CourseArchiver.BackupsDirectory(courses, Code);
        if (!Directory.Exists(shelf)) return all;
        foreach (string folder in Directory.EnumerateDirectories(shelf))
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                all[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        return all;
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
        int failBack = fault?["failBack"]?.GetValue<int>() ?? 0;
        string? intruder = fault?["intruder"]?.GetValue<string>();

        string says = faultCase["says"]?.GetValue<string>() ?? "";
        if (says is not ("" or "leftAsItWas" or "archiveUnreadable" or "stoppedPartWay+notInTheSidebar" or "leftAsItWas+newcomersKept"
                         or "leftAsItWasLocked" or "leftAsItWasFolderLocked" or "anotherRestoreUnderWay"))
            throw new InvalidOperationException("a key this replay does not check: says " + says);
        string? trail = faultCase["trail"]?.GetValue<string>();
        if (trail is not null && NamedGapLedger.Holding(NamedGapLedger.ActivityTrailEvents, trail) is null)
            throw new InvalidOperationException("a key this replay does not check: trail " + trail);
        // Every trail event this table names is held under ActivityTrailEvents until 873-7, so none is checked yet.

        var fixture = new Fixture(_root, noCourse, unreadable);
        var before = fixture.CourseFiles();
        // heldByAnotherRestore: the hold taken through the engine's own function on a DEDICATED thread
        // (a mutex is re-entrant on the thread that owns it), let go on that thread after the case.
        using var anotherRestore = fault?["heldByAnotherRestore"]?.GetValue<bool>() == true
            ? new HoldOnAnotherThread(Code, fixture.Courses)
            : null;
        try
        {
            LayTheLocks(fault, Path.Combine(fixture.Courses, Code));
            ReplayAndCheck(faultCase, fixture, before, says, failForward, failBack, intruder);
            if (anotherRestore is not null)
                Assert.False(Directory.Exists(Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName)),
                    "a refused restore staged something");
        }
        finally
        {
            // Every deny entry the replay laid goes, whatever happened.
            Denies.RemoveEvery(_root);
        }
    }

    /// <summary>
    /// The contract's Mac words are chmod 0555 and the Finder's Locked; on
    /// Windows a lock is a deny entry for this account, never the read-only
    /// attribute (which a rename ignores, measured) and never ReferenceLock's
    /// own shape (its Unlock, run before the first move, would take it off):
    /// every folder entry here inherits to subfolders, so it is not that shape.
    /// </summary>
    private static void LayTheLocks(JsonObject? fault, string course)
    {
        if (fault is null) return;
        if (fault["readOnlyCourseFolder"]?.GetValue<bool>() == true)
        {
            // No entry may be added to the course folder or removed from it.
            Denies.Lay(course, FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.DeleteSubdirectoriesAndFiles,
                InheritanceFlags.ContainerInherit, PropagationFlags.None);
            Denies.Lay(course, FileSystemRights.Delete,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly);
        }
        foreach (string key in new[] { "lockedAtTop", "readOnlyAtTop" })
        {
            if (fault[key]?.GetValue<string>() is not { } name) continue;
            // The item refuses its own Delete; the course folder refuses deleting a child whose own Delete is refused, so its siblings still move.
            Denies.Lay(Path.Combine(course, name.Replace('/', Path.DirectorySeparatorChar)), FileSystemRights.Delete, InheritanceFlags.None, PropagationFlags.None);
            Denies.Lay(course, FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.ContainerInherit, PropagationFlags.None);
        }
        if (fault["lockedInside"]?.GetValue<string>() is { } inside)
        {
            string deep = Path.Combine(course, inside.Replace('/', Path.DirectorySeparatorChar));
            Denies.Lay(deep, FileSystemRights.Delete, InheritanceFlags.None, PropagationFlags.None);
            Denies.Lay(Path.GetDirectoryName(deep)!, FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.ContainerInherit, PropagationFlags.None);
        }
    }

    private void ReplayAndCheck(JsonObject faultCase, Fixture fixture, SortedDictionary<string, string> before,
        string says, int failForward, int failBack, string? intruder)
    {
        var moves = new List<string>();
        int forward = 0;
        int back = 0;
        bool intruded = false;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                bool goesAside = Path.GetFileName(Path.GetDirectoryName(to)) == RestoreSwap.AsideName;
                moves.Add(goesAside ? "out " + Path.GetFileName(from) : "in " + Path.GetFileName(to));
                forward++;
                // The mac's hooks: an intruder written into the course just before the first move in.
                // On Windows that move then meets an existing folder and fails, as a rename onto one does.
                if (!goesAside && intruder is not null && !intruded)
                {
                    intruded = true;
                    string intruding = Path.Combine(fixture.Courses, Code, intruder.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(intruding)!);
                    File.WriteAllText(intruding, "intruder\n");
                }
                if (forward == failForward) throw new IOException("a forward move the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) =>
            {
                back++;
                if (back == failBack) throw new IOException("a move back the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            });

        string? said = null;
        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks); }
        catch (CourseRestorer.RestoreException refused) { said = refused.Message; }

        if (faultCase["expectMoves"] is JsonArray expectMoves)
            Assert.Equal(expectMoves.Select(move => move!.GetValue<string>()).ToList(), moves);

        if (faultCase["settingsInTheCourse"] is JsonNode settingsNode)
        {
            // The implementation review's I1: a course that is a mix never has its settings.
            bool settings = File.Exists(Path.Combine(fixture.Courses, Code, RestoreSwap.SettingsFileName));
            Assert.True(settingsNode.GetValue<bool>() == settings, $"settingsInTheCourse: expected {settingsNode.GetValue<bool>()}, found {settings}");
        }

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
            case "mix":
                var now = fixture.CourseFiles();
                var theBackup = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
                if (before.TryGetValue(".git/HEAD", out string? liveHead)) theBackup[".git/HEAD"] = liveHead;
                Assert.False(SameFiles(before, now), "a mix: the course is as it was");
                Assert.False(SameFiles(theBackup, now), "a mix: the course is the backup's");
                // Nothing lost: every original is in the course or in a kept folder, at its path inside the course.
                var kept = KeptFiles(fixture.Courses);
                foreach (var pair in before)
                {
                    bool inTheCourse = now.TryGetValue(pair.Key, out string? text) && text == pair.Value;
                    bool keptAside = kept.TryGetValue(pair.Key, out string? keptText) && keptText == pair.Value;
                    Assert.True(inTheCourse || keptAside, $"a mix: {pair.Key} is in neither the course nor a kept folder");
                }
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
            if (keptNode.GetValue<bool>() && intruder is not null)
            {
                // The newcomer itself, by its content, at its path inside the course, in the
                // newcomers' kept folder (keptFolders.names.newcomers): kept, never deleted.
                string newcomer = intruder.Replace('/', Path.DirectorySeparatorChar);
                bool newcomerKept = Directory.EnumerateDirectories(backups)
                    .Where(folder => Path.GetFileName(folder).StartsWith(RestoreSwap.NewcomersKeptName(Code) + " ", StringComparison.Ordinal))
                    .Select(folder => Path.Combine(folder, newcomer))
                    .Any(file => File.Exists(file) && File.ReadAllText(file) == "intruder\n");
                Assert.True(newcomerKept, $"the newcomer {intruder} is not in a '{RestoreSwap.NewcomersKeptName(Code)} <stamp>' folder");
            }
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
            case "stoppedPartWay+notInTheSidebar":
                Assert.NotNull(said);
                Assert.StartsWith(StoppedPartWayUpToTheStamp(), said, StringComparison.Ordinal);
                Assert.Contains(RestoreWholeCourseWording.NotInTheSidebar(Code) + " " + RestoreWholeCourseWording.RestoreAgainToPutItRight(Code), said, StringComparison.Ordinal);
                break;
            case "leftAsItWas+newcomersKept":
                Assert.NotNull(said);
                Assert.StartsWith(RestoreWholeCourseWording.LeftAsItWas(Code, ""), said, StringComparison.Ordinal);
                Assert.Contains(NewcomersKeptUpToTheStamp(), said, StringComparison.Ordinal);
                break;
            case "leftAsItWasLocked":
                // The filled leftAsItWasLocked for the course and lockedName, a space, unlockIt.
                string lockedName = faultCase["lockedName"]!.GetValue<string>();
                Assert.Equal(Filled("leftAsItWasLocked", lockedName) + " " + Filled("unlockIt", ""), said);
                break;
            case "leftAsItWasFolderLocked":
                Assert.Equal(Filled("leftAsItWasFolderLocked", "") + " " + Filled("unlockIt", ""), said);
                break;
            case "anotherRestoreUnderWay":
                Assert.Equal(Filled("anotherRestoreUnderWay", ""), said);
                break;
        }
    }

    /// <summary>
    /// Another restore's hold on a course: taken through the engine's own
    /// function on a dedicated thread, which holds it until disposed and lets
    /// go on that same thread (873-3).
    /// </summary>
    internal sealed class HoldOnAnotherThread : IDisposable
    {
        private readonly ManualResetEventSlim _taken = new();
        private readonly ManualResetEventSlim _letGo = new();
        private readonly Thread _thread;
        private Exception? _error;

        public HoldOnAnotherThread(string courseCode, string courses)
        {
            _thread = new Thread(() =>
            {
                try
                {
                    var hold = RestoreSwap.HoldTheCourse(courseCode, courses)
                        ?? throw new InvalidOperationException("the course was already held");
                    _taken.Set();
                    _letGo.Wait();
                    RestoreSwap.LetGo(hold);
                }
                catch (Exception error) { _error = error; _taken.Set(); }
            }) { IsBackground = true };
            _thread.Start();
            _taken.Wait();
            if (_error is not null) throw new InvalidOperationException("the hold was not taken", _error);
        }

        public void Dispose()
        {
            _letGo.Set();
            _thread.Join();
            _taken.Dispose();
            _letGo.Dispose();
        }
    }

    /// <summary>The deny entries a test lays for this account, and their removal, pass or fail.</summary>
    private static class Denies
    {
        private static SecurityIdentifier Me => WindowsIdentity.GetCurrent().User!;

        public static void Lay(string path, FileSystemRights rights, InheritanceFlags inheritance, PropagationFlags propagation)
        {
            var rule = new FileSystemAccessRule(Me, rights, inheritance, propagation, AccessControlType.Deny);
            if (Directory.Exists(path))
            {
                var info = new DirectoryInfo(path);
                var security = info.GetAccessControl(AccessControlSections.Access);
                security.AddAccessRule(rule);
                info.SetAccessControl(security);
            }
            else
            {
                var info = new FileInfo(path);
                var security = info.GetAccessControl(AccessControlSections.Access);
                security.AddAccessRule(rule);
                info.SetAccessControl(security);
            }
        }

        /// <summary>Takes every explicit deny entry for this account off everything under <paramref name="root"/>, links not followed.</summary>
        public static void RemoveEvery(string root)
        {
            if (!Directory.Exists(root)) return;
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string folder = pending.Pop();
                RemoveFrom(new DirectoryInfo(folder));
                FileSystemInfo[] entries;
                try { entries = new DirectoryInfo(folder).GetFileSystemInfos("*", ReferenceLock.Unfiltered); }
                catch { continue; }
                foreach (var entry in entries)
                {
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    if (entry is DirectoryInfo) pending.Push(entry.FullName);
                    else RemoveFrom(entry);
                }
            }
        }

        private static void RemoveFrom(FileSystemInfo entry)
        {
            try
            {
                FileSystemSecurity security = entry is DirectoryInfo folder
                    ? folder.GetAccessControl(AccessControlSections.Access)
                    : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
                bool changed = false;
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                {
                    if (rule.AccessControlType != AccessControlType.Deny || !rule.IdentityReference.Equals(Me)) continue;
                    security.RemoveAccessRuleSpecific(rule);
                    changed = true;
                }
                if (!changed) return;
                if (entry is DirectoryInfo directory) directory.SetAccessControl((DirectorySecurity)security);
                else ((FileInfo)entry).SetAccessControl((FileSecurity)security);
            }
            catch { /* gone already */ }
        }
    }

    private static bool SameFiles(IDictionary<string, string> expected, IDictionary<string, string> found) =>
        expected.Count == found.Count && expected.All(pair => found.TryGetValue(pair.Key, out var text) && text == pair.Value);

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

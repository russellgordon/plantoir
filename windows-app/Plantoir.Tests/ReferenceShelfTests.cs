using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// The groups a teacher makes on the Reference Courses shelf (#827): the
/// contract's cases run against real folders. The invariant: the shelf's file
/// is changed by one process at a time, whole or not at all, and a file
/// Plantoir cannot read is never written.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReferenceShelfTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-shelf-");
    private int _folders;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Groups => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["groups"]!;
    private static JsonNode FileFormat => ContractLoader.LoadJson("file-formats.json")["referenceShelf"]!;
    private string TrailPath => Path.Combine(_root, "trail.log");

    // ---- Initializer ---------------------------------------------------------------

    public ReferenceShelfTests()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    /// <summary>A working folder of its own for one case, and its Undo list.</summary>
    private (string Courses, UndoForThisProcess List) ANewFolder()
    {
        string folder = Path.Combine(_root, "wf" + ++_folders);
        Directory.CreateDirectory(Path.Combine(folder, "courses", ".internal"));
        return (Path.Combine(folder, "courses"), new UndoForThisProcess(Path.Combine(_root, "state" + _folders, "undo"), null));
    }

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    /// <summary>
    /// Whether two readings of the file hold the same members. An Undo moves a
    /// member and nothing else (<c>opKinds.editJSON</c>), so one it puts back
    /// may stand after the others: the values are what it promises, not the bytes.
    /// A file the app itself made does come back to its bytes (#1143,
    /// <see cref="MakingTwoGroupsWithNoFileYetIsUndoneTwice"/>).
    /// </summary>
    private static bool HoldsTheSame(byte[]? one, byte[]? other)
    {
        if (one is null || other is null) return one is null && other is null;
        return UndoJsonMember.TopLevel(one) is { } first && UndoJsonMember.TopLevel(other) is { } second && UndoJson.Same(first, second);
    }

    /// <summary>How each event the cases name begins its line: the trail holds what happened, not the event's name.</summary>
    private static readonly Dictionary<string, string> LineOf = new()
    {
        ["reference course moved to a group"] = " moved {course} from ",
        ["reference groups not changed"] = " did not move {course} to ",
        ["reference group removed"] = " removed the group ",
    };

    /// <summary>The line about <paramref name="entry"/>, by the name a teacher reads: "ICS3U 2 (ICS3U-2025-2)" for a second copy (#1002).</summary>
    private static string LineAbout(string trailEvent, ReferenceShelf.Entry entry) =>
        LineOf[trailEvent].Replace("{course}", $"{entry.ShownCode} ({entry.FolderName})", StringComparison.Ordinal);

    private static byte[]? TextBytes(JsonNode? text) => text is null ? null : new UTF8Encoding(false).GetBytes(text.ToString());

    private static byte[]? FileOf(JsonNode theCase)
    {
        JsonNode? file = theCase["file"];
        if (file is null) return null;
        return new UTF8Encoding(false).GetBytes(file is JsonValue ? "{ not JSON" : file.ToJsonString());
    }

    private static void WriteShelf(string courses, byte[]? bytes)
    {
        if (bytes is not null) File.WriteAllBytes(ReferenceShelfStore.FilePath(courses), bytes);
    }

    private static byte[]? ShelfBytes(string courses) =>
        File.Exists(ReferenceShelfStore.FilePath(courses)) ? File.ReadAllBytes(ReferenceShelfStore.FilePath(courses)) : null;

    private static List<ReferenceShelf.Entry> EntriesOf(JsonNode theCase)
    {
        var entries = new List<ReferenceShelf.Entry>();
        foreach (JsonNode? course in theCase["courses"]!.AsArray())
            entries.Add(new ReferenceShelf.Entry(course!["folder"]!.ToString(),
                ReferenceCourse.ShownName(course["code"]!.ToString(), course["copyNumber"]?.GetValue<int>()), course["year"]?.GetValue<int>()));
        return entries;
    }

    /// <summary>Every course of a case, on disk with its REAL code and its number beside it, reading as the case's entry does.</summary>
    private static void WriteCoursesOf(string courses, JsonNode theCase)
    {
        List<ReferenceShelf.Entry> entries = EntriesOf(theCase);
        JsonArray given = theCase["courses"]!.AsArray();
        for (int index = 0; index < entries.Count; index++)
        {
            Course written = WriteCourse(courses, entries[index], given[index]!["code"]!.ToString(), given[index]!["copyNumber"]?.GetValue<int>());
            Assert.Equal(entries[index].ShownCode, ReferenceCourse.ShownCode(written));
        }
    }

    /// <param name="code">The real code, where the entry's name carries a number.</param>
    private static Course WriteCourse(string courses, ReferenceShelf.Entry entry, string? code = null, int? copyNumber = null)
    {
        string folder = Path.Combine(courses, entry.FolderName);
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        string year = entry.SchoolYear is int stored ? ", \"reference_school_year\": " + stored : "";
        string number = copyNumber is int copy ? ", \"reference_copy_number\": " + copy : "";
        File.WriteAllText(Path.Combine(folder, "course_config.json"),
            $"{{\"course_code\": \"{code ?? entry.ShownCode}\", \"section_numbers\": [1], \"num_sections\": 1, \"kept_for_reference\": true{year}{number}}}");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), $"# {entry.FolderName}\n");
        ReferenceLock.Lock(folder);
        return CourseAt(folder);
    }

    private static Course CourseAt(string folder) =>
        new(Path.GetFileName(folder), folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));

    private static Dictionary<string, string> TitlesByFolder(IEnumerable<ReferenceShelf.Entry> entries, ReferenceShelf.Arrangement arrangement)
    {
        var titles = new Dictionary<string, string>();
        foreach (ReferenceShelf.Group group in ReferenceShelf.GroupsOf(entries, arrangement))
        {
            foreach (string folder in group.FolderNames) titles[folder] = group.Title;
        }
        return titles;
    }

    private static Dictionary<string, string> Texts(JsonNode map)
    {
        var texts = new Dictionary<string, string>();
        foreach ((string key, JsonNode? value) in map.AsObject()) texts[key] = value!.ToString();
        return texts;
    }

    private static List<string> TextList(JsonNode list)
    {
        var texts = new List<string>();
        foreach (JsonNode? item in list.AsArray()) texts.Add(item!.ToString());
        return texts;
    }

    private static List<string> GroupNames(ReferenceShelf.Arrangement arrangement)
    {
        var names = new List<string>();
        foreach (ReferenceShelf.MadeGroup group in arrangement.Groups) names.Add(group.Name);
        return names;
    }

    // ---- The words and the name rule -------------------------------------------------

    [Fact]
    public void EverySentenceIsTheContracts()
    {
        var contract = new Dictionary<string, string>();
        foreach ((string key, JsonNode? value) in Groups["wording"]!.AsObject())
        {
            if (key is not ("rule" or "machineryCheck")) contract[key] = value!.ToString();
        }
        Assert.Equal(contract.OrderBy(pair => pair.Key), ReferenceGroupWording.Wording.OrderBy(pair => pair.Key));
        Assert.Equal(25, contract.Count);
    }

    [Fact]
    public void EveryNameIsJudgedAsTheContractSays()
    {
        JsonArray cases = Groups["nameRule"]!["cases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            var arrangement = new ReferenceShelf.Arrangement { NoYearGroupName = theCase["noYearGroupName"]?.ToString() };
            foreach (JsonNode? made in theCase["groups"]?.AsArray() ?? []) arrangement.Groups.Add(new ReferenceShelf.MadeGroup("g-" + made, made!.ToString()));
            ReferenceShelf.Place? renaming = theCase["renaming"]?.ToString() switch
            {
                null => null,
                "noYear" => new ReferenceShelf.Place.NoYear(),
                var made => new ReferenceShelf.Place.Made("g-" + made),
            };
            string typed = theCase["typed"]!.ToString();
            ReferenceShelf.NameProblem? expected = theCase["expect"] switch
            {
                null => null,
                JsonObject taken => new ReferenceShelf.NameProblem(ReferenceShelf.NameProblemKind.Taken, taken["taken"]!.ToString()),
                var word => new ReferenceShelf.NameProblem(word.ToString() switch
                {
                    "empty" => ReferenceShelf.NameProblemKind.Empty,
                    "tooLong" => ReferenceShelf.NameProblemKind.TooLong,
                    "isAYear" => ReferenceShelf.NameProblemKind.IsAYear,
                    var other => throw new InvalidOperationException(other),
                }),
            };
            Assert.True(expected == ReferenceShelf.NameProblemFor(typed, renaming, arrangement), name);
            if (theCase["expectName"] is { } kept) Assert.True(kept.ToString() == ReferenceShelf.NormalizedName(typed), name);
        }
        Assert.True(cases.Count >= 22);
    }

    // ---- Where each course sits ------------------------------------------------------

    [Fact]
    public void TheGroupsComeInTheContractsOrder()
    {
        JsonArray cases = Groups["orderCases"]!.AsArray();
        int groupsWithFolders = 0;
        foreach (JsonNode? theCase in cases)
        {
            var titles = new List<string>();
            var foldersByTitle = new Dictionary<string, IReadOnlyList<string>>();
            foreach (ReferenceShelf.Group group in ReferenceShelf.GroupsOf(EntriesOf(theCase!), ReferenceShelf.Read(FileOf(theCase!)).Arrangement,
                         theCase!["drawsEmptyMadeGroups"]?.GetValue<bool>() ?? true))
            {
                titles.Add(group.Title);
                foldersByTitle[group.Title] = group.FolderNames;
            }
            Assert.True(TextList(theCase["expect"]!).SequenceEqual(titles), $"{theCase["name"]}: {string.Join(" | ", titles)}");
            if (theCase["expectFolders"] is not JsonObject expectedFolders) continue;
            foreach ((string title, JsonNode? folders) in expectedFolders)
            {
                Assert.True(TextList(folders!).SequenceEqual(foldersByTitle[title]), $"{theCase["name"]}, {title}: {string.Join(" | ", foldersByTitle[title])}");
                groupsWithFolders++;
            }
        }
        Assert.True(cases.Count >= 5);
        Assert.True(groupsWithFolders >= 1, "no order case names its folders");
    }

    [Fact]
    public void EveryCourseSitsWhereTheContractPutsIt()
    {
        JsonArray cases = Groups["placementCases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            Dictionary<string, string> titles = TitlesByFolder(EntriesOf(theCase!), ReferenceShelf.Read(FileOf(theCase!)).Arrangement);
            Assert.True(Texts(theCase!["expect"]!).OrderBy(pair => pair.Key).SequenceEqual(titles.OrderBy(pair => pair.Key)),
                $"{theCase["name"]}: {string.Join(" | ", titles)}");
        }
        Assert.True(cases.Count >= 8);
    }

    // ---- The file --------------------------------------------------------------------

    [Fact]
    public void EveryFileReadsAsTheContractSays()
    {
        JsonArray cases = FileFormat["readingCases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            JsonNode expect = theCase["expect"]!;
            ReferenceShelf.Reading reading = ReferenceShelf.Read(TextBytes(theCase["text"]));
            Assert.True(expect["reading"]!.ToString() == reading.Kind.ToString().ToLowerInvariant(), $"{name}: {reading.Kind}");
            Assert.True(expect["mayChange"]!.GetValue<bool>() == (reading.Refusal is null), name);
            Assert.True(TextList(expect["groups"]!).SequenceEqual(GroupNames(reading.Arrangement)), name);
            Assert.True(expect["noYearTitle"]!.ToString() == reading.Arrangement.NoYearTitle, name);
            var shown = new Dictionary<string, string>();
            foreach (string folder in reading.Arrangement.Placements.Keys)
            {
                if (ReferenceShelf.PlaceOf(folder, null, reading.Arrangement) is ReferenceShelf.Place.Made made)
                    shown[folder] = reading.Arrangement.GroupWithId(made.Id)!.Name;
            }
            Assert.True(Texts(expect["placements"]!).OrderBy(pair => pair.Key).SequenceEqual(shown.OrderBy(pair => pair.Key)), name);
        }
        Assert.True(cases.Count >= 17);
    }

    [Fact]
    public void EveryChangeWritesWhatTheContractSaysAndARefusedOneLeavesEveryByte()
    {
        JsonArray cases = FileFormat["writingCases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            JsonNode expect = theCase["expect"]!;
            (string courses, UndoForThisProcess list) = ANewFolder();
            foreach (string folder in TextList(theCase["folders"]!)) Directory.CreateDirectory(Path.Combine(courses, folder));
            WriteShelf(courses, TextBytes(theCase["text"]));
            byte[]? before = ShelfBytes(courses);

            string? sentence = null;
            if (theCase["act"]!["makeGroup"] is { } group)
            {
                sentence = ReferenceShelfStore.MakeGroup(group.ToString(), courses, null, list).Refusal;
            }
            else
            {
                // An arrival is written in the step of the course that arrives.
                string arriving = theCase["act"]!["recordArrival"]!.ToString();
                UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("sheet", "importForReference"), Path.GetDirectoryName(courses)!, list);
                using ReferenceShelfStore.HeldLock held = ReferenceShelfStore.HeldLock.Take(courses);
                if (ReferenceShelfStore.PlanArrival(step, held, arriving, null, courses)) step.Make();
            }

            byte[]? after = ShelfBytes(courses);
            bool written = after is not null && (before is null || !before.AsSpan().SequenceEqual(after));
            Assert.True(expect["written"]!.GetValue<bool>() == written, name);
            if (expect.AsObject().TryGetPropertyValue("sentence", out JsonNode? key))
                Assert.True((key is null ? null : ReferenceGroupWording.Wording[key.ToString()]) == sentence, $"{name}: {sentence}");
            if (!written)
            {
                Assert.True(before is null ? after is null : before.AsSpan().SequenceEqual(after), name);
                continue;
            }
            JsonNode file = JsonNode.Parse(after!)!;
            foreach ((string kept, JsonNode? value) in expect["keptKeys"]?.AsObject() ?? [])
                Assert.True(JsonNode.DeepEquals(value, file[kept]), name);
            if (expect["groupEntries"] is { } entries) Assert.True(entries.GetValue<int>() == file["groups"]!.AsArray().Count, name);
            ReferenceShelf.Arrangement now = ReferenceShelf.Read(after).Arrangement;
            if (expect["groups"] is { } names) Assert.True(TextList(names).SequenceEqual(GroupNames(now)), name);
            if (expect["placementFolders"] is { } folders)
                Assert.True(TextList(folders).OrderBy(folder => folder).SequenceEqual(now.Placements.Keys.OrderBy(folder => folder)), name);
        }
        Assert.True(cases.Count >= 10);
    }

    [Fact]
    public void StartingAgainMovesAsideOnlyWhatCannotBeReadAndNeverOverAnEarlierCopy()
    {
        JsonArray cases = FileFormat["startingAgain"]!["cases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            JsonNode expect = theCase["expect"]!;
            (string courses, UndoForThisProcess list) = ANewFolder();
            string internalFolder = Path.Combine(courses, ".internal");
            bool isAFolder = theCase["folderInsteadOfFile"]?.GetValue<bool>() ?? false;
            if (isAFolder) Directory.CreateDirectory(Path.Combine(ReferenceShelfStore.FilePath(courses), "inside"));
            else WriteShelf(courses, TextBytes(theCase["text"]));
            byte[]? before = ShelfBytes(courses);
            foreach (JsonNode? earlier in theCase["alreadyKept"]?.AsArray() ?? []) File.WriteAllText(Path.Combine(internalFolder, earlier!.ToString()), "earlier");
            DateTime moment = DateTime.ParseExact(theCase["atMoment"]!.ToString(), ArchivedItem.StampFormat, System.Globalization.CultureInfo.InvariantCulture);

            ReferenceShelfStore.StartedAgain ended = ReferenceShelfStore.StartAgain(courses, moment, list);

            Assert.True(expect["keptAs"]?.ToString() == ended.KeptAs, $"{name}: {ended.KeptAs} {ended.Refusal}");
            Assert.True((expect["sentence"] is { } key ? ReferenceGroupWording.Wording[key.ToString()] : null) == ended.Refusal, name);
            Assert.True(expect["readingAfter"]!.ToString() == ReferenceShelfStore.Read(courses).Kind.ToString().ToLowerInvariant(), name);
            foreach (JsonNode? earlier in theCase["alreadyKept"]?.AsArray() ?? [])
                Assert.Equal("earlier", File.ReadAllText(Path.Combine(internalFolder, earlier!.ToString())));
            if (ended.KeptAs is not { } kept)
            {
                Assert.True(before is null ? ShelfBytes(courses) is null : before.AsSpan().SequenceEqual(ShelfBytes(courses)), name);
                continue;
            }
            Assert.True(isAFolder ? Directory.Exists(Path.Combine(internalFolder, kept, "inside"))
                                  : before.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(internalFolder, kept))), name);
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.True(ReferenceShelfStore.Read(courses).Kind == ReferenceShelf.ReadingKind.Unreadable, name);
        }
        Assert.True(cases.Count >= 6);
    }

    // ---- One at a time ---------------------------------------------------------------

    [Fact]
    public async Task AChangeWaitsForTheOneUnderWayAndReadsWhatItWrote()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        ReferenceShelfStore.HeldLock first = ReferenceShelfStore.HeldLock.Take(courses);
        Assert.True(first.IsHeld);
        Task<ReferenceShelfStore.MadeOutcome> second = Task.Run(() => ReferenceShelfStore.MakeGroup("Second", courses, null, list));
        // Whoever comes next is queued by the system behind the first.
        var queued = new TaskCompletionSource();
        Task third = Task.Run(() =>
        {
            using ReferenceShelfStore.HeldLock held = ReferenceShelfStore.HeldLock.Take(courses, whenQueued: () => queued.SetResult());
        });
        await queued.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(second.IsCompleted);
        WriteShelf(courses, "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"First\"}], \"placements\": {}}"u8.ToArray());

        first.Dispose();

        Assert.Null((await second.WaitAsync(TimeSpan.FromSeconds(60))).Refusal);
        await third.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(["First", "Second"], GroupNames(ReferenceShelfStore.Read(courses).Arrangement));
    }

    [Fact]
    public void AnotherProcessHoldingTheLockHoldsThisOneOut()
    {
        (string courses, _) = ANewFolder();
        string lockPath = Path.Combine(courses, ".internal", ReferenceShelfStore.LockFileName);
        string AskedByAnotherProcess()
        {
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -Command \"$f=[IO.File]::Open('" + lockPath.Replace("'", "''") + "','Open','ReadWrite','ReadWrite,Delete'); " +
                "try { $f.Lock(1,1); 'free' } catch { 'held' } finally { $f.Dispose() }\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var other = System.Diagnostics.Process.Start(start)!;
            string answered = other.StandardOutput.ReadToEnd().Trim();
            other.WaitForExit(60_000);
            return answered;
        }
        using (ReferenceShelfStore.HeldLock held = ReferenceShelfStore.HeldLock.Take(courses))
        {
            Assert.True(held.IsHeld);
            Assert.Equal("held", AskedByAnotherProcess());
        }
        Assert.Equal("free", AskedByAnotherProcess());
    }

    // ---- What a teacher does -----------------------------------------------------------

    [Fact]
    public void MovingACourseChangesItsPlaceAloneAndNothingInsideACourse()
    {
        JsonArray cases = Groups["moveCases"]!["cases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            (string courses, UndoForThisProcess list) = ANewFolder();
            List<ReferenceShelf.Entry> entries = EntriesOf(theCase);
            WriteCoursesOf(courses, theCase);
            WriteShelf(courses, FileOf(theCase));
            byte[]? before = ShelfBytes(courses);
            var manifests = entries.ToDictionary(one => one.FolderName, one => ReferenceFixtures.Manifest(Path.Combine(courses, one.FolderName)));
            ReferenceShelf.Arrangement arrangement = ReferenceShelfStore.Read(courses).Arrangement;
            ReferenceShelf.Entry entry = entries.Single(one => one.FolderName == theCase["move"]!["folder"]!.ToString());
            JsonNode to = theCase["move"]!["to"]!;
            ReferenceShelf.Place target = to["made"] is { } made
                ? new ReferenceShelf.Place.Made(arrangement.Groups.Single(group => group.Name == made.ToString()).Id)
                : ReferenceShelf.Place.ForYear(to["year"]?.GetValue<int>());
            int trailBefore = Trail().Length;

            string? sentence = ReferenceShelfStore.Move(entry, target, entries, courses, list);

            string expected = theCase["expect"]!.ToString();
            string named = theCase["sentenceNames"]?.ToString() ?? entry.ShownCode;
            string said = theCase["sentence"]?.ToString() switch
            {
                null => "",
                "codeAlreadyInThatGroup" => ReferenceCourse.CodeAlreadyInThatGroup(named, to["made"]!.ToString()),
                "codeAlreadyInThatYear" => ReferenceCourse.CodeAlreadyInThatYear(named, SchoolYear.Label(to["year"]!.GetValue<int>())),
                var key => ReferenceGroupWording.Wording[key],
            };
            Assert.True(said == (sentence ?? ""), $"{name}: {sentence}");
            if (expected != "moved") Assert.True(before.AsSpan().SequenceEqual(ShelfBytes(courses)), name);
            ReferenceShelf.Arrangement now = ReferenceShelfStore.Read(courses).Arrangement;
            Assert.True(Texts(theCase["expectGroups"]!).OrderBy(pair => pair.Key).SequenceEqual(TitlesByFolder(entries, now).OrderBy(pair => pair.Key)), name);
            if (theCase["expectPlacements"] is { } placements)
                Assert.True(Texts(placements).OrderBy(pair => pair.Key).SequenceEqual(now.Placements.OrderBy(pair => pair.Key)), name);
            string trail = Trail()[trailBefore..];
            if (theCase["trail"] is { } line) Assert.True(trail.Contains(LineAbout(line.ToString(), entry), StringComparison.Ordinal), $"{name}: {trail}");
            else Assert.True(trail == "", $"{name}: {trail}");
            foreach (ReferenceShelf.Entry one in entries)
                Assert.True(manifests[one.FolderName].SequenceEqual(ReferenceFixtures.Manifest(Path.Combine(courses, one.FolderName))), name);
            if (expected != "moved") continue;
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.True(HoldsTheSame(before, ShelfBytes(courses)), $"{name}: an Undo did not give the file back");
        }
        Assert.True(cases.Count >= 8);
    }

    [Fact]
    public void AnUndoOfOneCoursesMoveLeavesAnotherCoursesMove()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        var first = new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025);
        var second = new ReferenceShelf.Entry("ICS4U-2025", "ICS4U", 2025);
        WriteCourse(courses, first);
        WriteCourse(courses, second);
        ReferenceShelf.Entry[] entries = [first, second];
        string id = ReferenceShelfStore.MakeGroup("From colleagues", courses, null, list).GroupId!;
        Assert.Null(ReferenceShelfStore.Move(first, new ReferenceShelf.Place.Made(id), entries, courses, list));
        // The other course's move is in the file, by another hand.
        string text = File.ReadAllText(ReferenceShelfStore.FilePath(courses)).Replace("\"ICS3U-2025\":", "\"ICS4U-2025\": \"" + id + "\", \"ICS3U-2025\":");
        File.WriteAllText(ReferenceShelfStore.FilePath(courses), text);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Equal(["ICS4U-2025"], ReferenceShelfStore.Read(courses).Arrangement.Placements.Keys);
    }

    [Fact]
    public void AGroupMadeForACourseHoldsItAndOneUndoTakesBothBack()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        var entry = new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025);
        WriteCourse(courses, entry);

        string id = ReferenceShelfStore.MakeGroup("  From   colleagues ", courses, new ReferenceShelfStore.Moving(entry, [entry]), list).GroupId!;

        ReferenceShelf.Arrangement now = ReferenceShelfStore.Read(courses).Arrangement;
        Assert.Equal(["From colleagues"], GroupNames(now));
        Assert.Equal(id, now.Placements["ICS3U-2025"]);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(ReferenceShelf.ReadingKind.Absent, ReferenceShelfStore.Read(courses).Kind);
    }

    [Fact]
    public void OtherTypedBackIsKeptAsNoName()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        var noYear = new ReferenceShelf.Place.NoYear();
        Assert.Null(ReferenceShelfStore.RenameGroup(noYear, "Example courses", courses, list));
        Assert.Equal("Example courses", ReferenceShelfStore.Read(courses).Arrangement.NoYearTitle);
        Assert.Contains("renamed the group \"Other\" to \"Example courses\" (the group for courses with no school year)", Trail(), StringComparison.Ordinal);

        Assert.Null(ReferenceShelfStore.RenameGroup(noYear, "Other", courses, list));
        Assert.Equal("Other", ReferenceShelfStore.Read(courses).Arrangement.NoYearTitle);
        Assert.DoesNotContain("noYearGroupName", File.ReadAllText(ReferenceShelfStore.FilePath(courses)), StringComparison.Ordinal);
    }

    // ---- Remove Group ------------------------------------------------------------------

    [Fact]
    public void RemovingAGroupTakesItsCoursesToArchivedAsOneStepThatUndoAndRedoMoveWhole()
    {
        JsonArray cases = Groups["removeCases"]!["cases"]!.AsArray();
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            (string courses, UndoForThisProcess list) = ANewFolder();
            List<ReferenceShelf.Entry> entries = EntriesOf(theCase);
            WriteCoursesOf(courses, theCase);
            WriteShelf(courses, FileOf(theCase));
            byte[]? before = ShelfBytes(courses);
            ReferenceShelf.MadeGroup group = ReferenceShelfStore.Read(courses).Arrangement.Groups.Single(one => one.Name == theCase["remove"]!.ToString());
            List<string> leaving = ReferenceShelfStore.FoldersInGroup(group.Id, courses);
            var held = new List<Course>();
            foreach (string folder in leaving) held.Add(CourseAt(Path.Combine(courses, folder)));

            CourseArchiver.GroupRemoval removal = CourseArchiver.RemoveReferenceGroup(group.Id, held, courses, list);

            Assert.True(removal.Refusal is null, $"{name}: {removal.Refusal}");
            void AssertRemoved()
            {
                ReferenceShelf.Arrangement now = ReferenceShelfStore.Read(courses).Arrangement;
                Assert.True(TextList(theCase["expectGroupNames"]!).SequenceEqual(GroupNames(now)), name);
                var left = new List<ReferenceShelf.Entry>();
                foreach (ReferenceShelf.Entry one in entries)
                {
                    if (Directory.Exists(Path.Combine(courses, one.FolderName))) left.Add(one);
                }
                Assert.True(Texts(theCase["expectGroups"]!).OrderBy(pair => pair.Key).SequenceEqual(TitlesByFolder(left, now).OrderBy(pair => pair.Key)), name);
                List<string> archived = TextList(theCase["expectArchived"]!);
                Assert.True(archived.SequenceEqual(leaving), name);
                Assert.Equal(archived.Count, now.ArchivedGroups.Count);
                foreach (string folder in archived)
                {
                    string zip = Assert.Single(Directory.GetFiles(Path.Combine(courses, "_backups", folder), "*.zip"));
                    Assert.Equal(group, now.ArchivedGroups[Path.GetFileName(zip)]);
                }
            }
            AssertRemoved();
            Assert.Contains(LineOf[theCase["trail"]!.ToString()], Trail(), StringComparison.Ordinal);

            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.True(HoldsTheSame(before, ShelfBytes(courses)), $"{name}: an Undo did not give the file back");
            foreach (ReferenceShelf.Entry one in entries)
                Assert.Equal($"# {one.FolderName}\n", File.ReadAllText(Path.Combine(courses, one.FolderName, "section1", "index.md")));
            foreach (string folder in leaving) Assert.Empty(Directory.GetFiles(Path.Combine(courses, "_backups", folder), "*.zip"));

            Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
            AssertRemoved();
        }
        Assert.True(cases.Count >= 4);
    }

    /// <summary>Two courses in a made group, for Remove Group's holds.</summary>
    private static List<Course> TwoInAGroup(string courses)
    {
        List<Course> both = [WriteCourse(courses, new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025)),
                             WriteCourse(courses, new ReferenceShelf.Entry("ICS4U-2025", "ICS4U", 2025))];
        WriteShelf(courses, "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"From colleagues\"}], \"placements\": {\"ICS3U-2025\": \"g-1\", \"ICS4U-2025\": \"g-1\"}}"u8.ToArray());
        return both;
    }

    /// <summary>While one course is zipped nothing may start on the other: both are held from before the first zip to the end, then let go.</summary>
    [Fact]
    public void EveryCourseOfTheGroupIsHeldWhileEachIsZipped()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        List<Course> both = TwoInAGroup(courses);
        string folder = Path.GetDirectoryName(courses)!;
        bool IsHeld(Course course) => CourseActivity.CourseIsBeingUndone(folder, course.Code);
        int bothHeld = 0;
        // Raised as each hold and each course's zip begins and ends.
        void Look() { if (both.All(IsHeld)) bothHeld++; }
        CourseActivity.UndoHoldsChanged += Look;
        try { Assert.Null(CourseArchiver.RemoveReferenceGroup("g-1", both, courses, list).Refusal); }
        finally { CourseActivity.UndoHoldsChanged -= Look; }

        Assert.True(bothHeld >= 5, $"both were held at {bothHeld} of the 5 looks: the second hold, and each zip's start and end");
        Assert.DoesNotContain(both, IsHeld);
    }

    /// <summary><c>groups.whereItIsOffered</c>, with a real preview, deploy and copy: greyed, and refused at the act with nothing archived.</summary>
    [Theory]
    [InlineData("preview")]
    [InlineData("deploy")]
    [InlineData("copy")]
    public void AGroupWithACourseBeingPreviewedDeployedOrCopiedIsNotRemoved(string work)
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        List<Course> both = TwoInAGroup(courses);
        string folder = Path.GetDirectoryName(courses)!, code = both[1].Code;
        Assert.False(ReferenceGroupActions.IsBusy(folder, code));
        PreviewLeases.Lease? preview = work == "preview" ? PreviewLeases.Take(folder, code, 1) : null;
        IDisposable? other = work switch
        {
            "deploy" => CourseActivity.BeginPublish(folder, code, 1),
            "copy" => CourseActivity.BeginCopy(folder, code),
            _ => null,
        };
        try
        {
            Assert.True(ReferenceGroupActions.IsBusy(folder, code), work);
            Assert.False(ReferenceGroupActions.IsBusy(folder, both[0].Code));
            string? refusal = CourseArchiver.RemoveReferenceGroup("g-1", both, courses, list).Refusal;
            Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveGroup("From colleagues", listIsBusy: false)), refusal);
        }
        finally
        {
            if (preview is not null) PreviewLeases.Release(preview);
            other?.Dispose();
        }
        Assert.All(both, course => Assert.True(Directory.Exists(course.DirectoryPath)));
        string backups = Path.Combine(courses, "_backups");
        Assert.True(!Directory.Exists(backups) || Directory.GetFiles(backups, "*.zip", SearchOption.AllDirectories).Length == 0);
        Assert.False(ReferenceGroupActions.IsBusy(folder, code));
    }

    /// <summary>Asked again after the zips (#1070): a whole-course change outside Undo that began meanwhile stops it, and what was zipped goes.</summary>
    [Fact]
    public void AChangeOutsideUndoThatBeganDuringTheZipsStopsRemoveGroup()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        List<Course> both = TwoInAGroup(courses);
        byte[]? before = ShelfBytes(courses);
        string folder = Path.GetDirectoryName(courses)!;
        string backups = Path.Combine(courses, "_backups");
        IDisposable? claim = null;
        // Once the first course is zipped, a change of the second begins.
        void BeginOnceZipped()
        {
            if (claim is null && Directory.Exists(backups) && Directory.GetFiles(backups, "*.zip", SearchOption.AllDirectories).Length > 0)
                claim = CourseActivity.BeginChangeOutsideUndo(folder, both[1].Code);
        }
        CourseActivity.UndoHoldsChanged += BeginOnceZipped;
        string? refusal;
        try { refusal = CourseArchiver.RemoveReferenceGroup("g-1", both, courses, list).Refusal; }
        finally
        {
            CourseActivity.UndoHoldsChanged -= BeginOnceZipped;
            claim?.Dispose();
        }
        Assert.NotNull(claim);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveGroup("From colleagues", listIsBusy: false)), refusal);
        Assert.True(before.AsSpan().SequenceEqual(ShelfBytes(courses)));
        foreach (Course course in both) Assert.True(File.Exists(Path.Combine(course.DirectoryPath, "section1", "index.md")));
        Assert.Empty(Directory.GetFiles(backups, "*.zip", SearchOption.AllDirectories));
    }

    [Fact]
    public void AGroupHoldingAnotherCourseThanWasGivenIsNotRemovedAndLeavesNoArchive()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        Course given = WriteCourse(courses, new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025));
        WriteCourse(courses, new ReferenceShelf.Entry("ICS4U-2025", "ICS4U", 2025));
        WriteShelf(courses, "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"From colleagues\"}], \"placements\": {\"ICS3U-2025\": \"g-1\", \"ICS4U-2025\": \"g-1\"}}"u8.ToArray());
        byte[]? before = ShelfBytes(courses);

        CourseArchiver.GroupRemoval removal = CourseArchiver.RemoveReferenceGroup("g-1", [given], courses, list);

        Assert.Equal(ReferenceGroupWording.CouldNotSaveGroups, removal.Refusal);
        Assert.True(before.AsSpan().SequenceEqual(ShelfBytes(courses)));
        Assert.True(File.Exists(Path.Combine(given.DirectoryPath, "section1", "index.md")));
        Assert.Empty(Directory.GetFiles(Path.Combine(courses, "_backups"), "*.zip", SearchOption.AllDirectories));
        Assert.Contains("did not remove the group \"From colleagues\" on the Reference Courses shelf", Trail(), StringComparison.Ordinal);
    }

    // ---- A course that arrives or goes -----------------------------------------------

    private static readonly byte[] APlacementLeftBehind =
        "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"From colleagues\"}], \"placements\": {\"ICS3U-2025\": \"g-1\"}}"u8.ToArray();

    private static ReferenceCopier.Made KeepACopy(string courses, UndoForThisProcess list)
    {
        string live = Path.Combine(courses, "ICS3U");
        Directory.CreateDirectory(Path.Combine(live, "section1"));
        File.WriteAllText(Path.Combine(live, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
        File.WriteAllText(Path.Combine(live, "section1", "index.md"), "# Mine\n");
        return ReferenceCopier.KeepACopy(CourseAt(live), "ICS3U-2025", 2025, courses, null, default, list);
    }

    [Fact]
    public void AKeptCopyIsFiledByItsYearInTheStepThatLandsIt()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        WriteShelf(courses, APlacementLeftBehind);

        KeepACopy(courses, list);

        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.Placements);
        string page = Path.Combine(courses, "ICS3U-2025", "section1", "index.md");
        Assert.True(ReferenceLock.IsLocked(page));
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(list.Folder))["step"]!.AsObject();
        Assert.Equal("keepACopyForReference", (string)step["action"]!["key"]!);
        Assert.Equal(["editJSON", "createTree"], step["ops"]!.AsArray().Select(op => (string)op!["kind"]!));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
        Assert.True(APlacementLeftBehind.AsSpan().SequenceEqual(ShelfBytes(courses)));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(File.Exists(page));
    }

    [Fact]
    public void AnImportedCourseIsFiledByItsYearInTheStepThatLandsIt()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        WriteShelf(courses, APlacementLeftBehind);
        string source = Path.Combine(_root, "last-year", "ICS3U");
        Directory.CreateDirectory(Path.Combine(source, "section1"));
        File.WriteAllText(Path.Combine(source, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
        File.WriteAllText(Path.Combine(source, "section1", "index.md"), "# Last year\n");
        ReferenceImport.FoundCourse found = Assert.Single(ReferenceImport.CoursesIn(Path.GetDirectoryName(source)!, new DateOnly(2026, 9, 20)));

        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025)], courses, [], [],
            "last-year", null, default, list));

        Assert.Equal("ICS3U-2025", outcome.Made!.FolderName);
        Assert.DoesNotContain("ICS3U-2025", File.ReadAllText(ReferenceShelfStore.FilePath(courses)), StringComparison.Ordinal);
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(list.Folder))["step"]!.AsObject();
        Assert.Equal("importForReference", (string)step["action"]!["key"]!);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
    }

    /// <summary>The number a course arrives with goes away with it and comes back with it (#1002 d).</summary>
    [Fact]
    public void UndoAndRedoOfASecondCopyKeepItsNumber()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        string staged = Path.Combine(courses, ReferenceStaging.StagingName("ICS3U-2026-2"));
        Directory.CreateDirectory(Path.Combine(staged, "section1"));
        File.WriteAllText(Path.Combine(staged, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
        File.WriteAllText(Path.Combine(staged, "section1", "index.md"), "# Second\n");
        Assert.Equal("ICS3U 2", ReferenceCopier.MakeIntoAReferenceCourse(staged, 2026, copyNumber: 2).ShownCode);

        ReferenceShelfStore.LandAsOneStep(staged, "ICS3U-2026-2", madeGroupId: null, courses,
            new UndoStepMaker("sheet", "importForReference"), list);

        string place = Path.Combine(courses, "ICS3U-2026-2");
        byte[] landed = File.ReadAllBytes(Path.Combine(place, "course_config.json"));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(place));
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(landed.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(place, "course_config.json"))));
        Assert.Equal("ICS3U 2", ReferenceCourse.KeptOnDisk(place));
    }

    /// <summary>The shelf's change is in the restore's one step: an Undo takes the course out and puts back what the shelf said.</summary>
    [Fact]
    public async Task ACourseRestoredFromABackupWithItsFolderGoneIsUndoneWithItsPlace()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        Course course = ACourseInAGroup(courses);
        BackupItem backup = BackupOf(course, courses);
        CourseArchiver.ArchiveAndRemoveCourse(course, courses, list);
        WriteShelf(courses, APlacementLeftBehind);
        await CourseRestorer.RestoreWholeCourse(backup, null, courses, list);
        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.Placements);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
        Assert.True(HoldsTheSame(APlacementLeftBehind, ShelfBytes(courses)));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.Placements);
    }

    [Fact]
    public void AShelfThatCannotBeReadStopsNoCourseAndIsLeftAsItIs()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        byte[] unreadable = "{\"version\": 1, \"groups\": ["u8.ToArray();
        WriteShelf(courses, unreadable);

        KeepACopy(courses, list);

        Assert.True(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
        Assert.True(unreadable.AsSpan().SequenceEqual(ShelfBytes(courses)));
        Assert.Contains("did not record which group ICS3U-2025 is in on the Reference Courses shelf: " + ReferenceGroupWording.CouldNotReadGroups,
            Trail(), StringComparison.Ordinal);
    }

    /// <summary>A course on the shelf, with its placement in a made group.</summary>
    private static Course ACourseInAGroup(string courses)
    {
        Course course = WriteCourse(courses, new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025));
        WriteShelf(courses, APlacementLeftBehind);
        return course;
    }

    private static BackupItem BackupOf(Course course, string courses) =>
        BackupItem.From(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()), course.Code)!;

    private static ReferenceReplacer.World AReplace(UndoForThisProcess list) => new() { ObsidianHoldsIt = _ => false, Undo = list };

    /// <summary>As its school year's course, which is where an import and a kept copy look; the file on disk still files it in the group.</summary>
    private static readonly ReferenceCourse.Shelved[] TheOneInTheWay = [new("ICS3U", 2025, "ICS3U-2025")];

    private void Import(string courses, UndoForThisProcess list, bool replacing = false)
    {
        string source = Path.Combine(_root, "from-" + _folders, "ICS3U");
        Directory.CreateDirectory(Path.Combine(source, "section1"));
        File.WriteAllText(Path.Combine(source, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
        File.WriteAllText(Path.Combine(source, "section1", "index.md"), "# Last year\n");
        ReferenceImport.FoundCourse found = Assert.Single(ReferenceImport.CoursesIn(Path.GetDirectoryName(source)!, new DateOnly(2026, 9, 20)));
        var request = new ReferenceImport.Request(found, 2025, replacing ? new ReferenceReplacer.Answer.Replace("ICS3U-2025") : null);
        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([request], courses, [], replacing ? TheOneInTheWay : [],
            "last-year", null, default, list, replaceWorld: AReplace(list)));
        Assert.Equal("ICS3U-2025", outcome.Made?.FolderName);
    }

    /// <summary>New Reference Course… made, setup's part played by a page and its own line; ONE step, the wizard's.</summary>
    private static void FromTheWizard(string courses, UndoForThisProcess list, string? groupId)
    {
        var settings = new Newtonsoft.Json.Linq.JObject
        {
            ["course_code"] = "ICS3U", ["num_sections"] = 1, ["section_numbers"] = new Newtonsoft.Json.Linq.JArray(1),
        };
        ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(settings, 2025, courses, [], [], groupId);
        Directory.CreateDirectory(Path.Combine(prepared.Staging, "Concepts"));
        File.WriteAllText(Path.Combine(prepared.Staging, "Concepts", "Loops.md"), "A loop repeats work.\n");
        ReferenceCopier.Made made = ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false, ReferenceCreation.PagesInstalledMarker, list);
        Assert.Equal("ICS3U-2025", made.FolderName);
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(list.Folder))["step"]!.AsObject();
        Assert.Equal("newCourse", (string)step["action"]!["key"]!);
    }

    /// <summary>The doors that are here, each run for real in a folder whose shelf has a placement under the name the course gets.</summary>
    private Dictionary<string, Func<string, UndoForThisProcess, Task>> ArrivalDoorsHere() => new()
    {
        ["the New Course wizard, a made group chosen"] = (courses, list) =>
        {
            WriteShelf(courses, "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"From colleagues\"}], \"placements\": {}}"u8.ToArray());
            FromTheWizard(courses, list, "g-1");
            Assert.Contains(", in the group \"From colleagues\"", Trail(), StringComparison.Ordinal);
            return Task.CompletedTask;
        },
        ["the New Course wizard, Its school year"] = (courses, list) =>
        {
            WriteShelf(courses, APlacementLeftBehind);
            FromTheWizard(courses, list, null);
            return Task.CompletedTask;
        },
        ["Import Courses for Reference..."] = (courses, list) =>
        {
            WriteShelf(courses, APlacementLeftBehind);
            Import(courses, list);
            return Task.CompletedTask;
        },
        ["Keep a Copy for Reference..."] = (courses, list) =>
        {
            WriteShelf(courses, APlacementLeftBehind);
            KeepACopy(courses, list);
            return Task.CompletedTask;
        },
        // The three that take another's place (#826, #1002): each keeps the folder name, and so the group.
        ["the New Course wizard replacing a course"] = (courses, list) =>
        {
            ACourseInAGroup(courses);
            var settings = new Newtonsoft.Json.Linq.JObject
            {
                ["course_code"] = "ICS3U", ["num_sections"] = 1, ["section_numbers"] = new Newtonsoft.Json.Linq.JArray(1),
            };
            ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(settings, 2025, courses, ["ICS3U-2025"],
                [new ReferenceCourse.Shelved("ICS3U", 2025, "ICS3U-2025", "g-1")], "g-1", new ReferenceReplacer.Answer.Replace("ICS3U-2025"));
            Directory.CreateDirectory(Path.Combine(prepared.Staging, "Concepts"));
            File.WriteAllText(Path.Combine(prepared.Staging, "Concepts", "Loops.md"), "A loop repeats work.\n");
            ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false, ReferenceCreation.PagesInstalledMarker, list, replaceWorld: AReplace(list));
            Assert.True(File.Exists(Path.Combine(courses, "ICS3U-2025", "Concepts", "Loops.md")));
            return Task.CompletedTask;
        },
        ["Import Courses for Reference... replacing a course"] = (courses, list) =>
        {
            ACourseInAGroup(courses);
            Import(courses, list, replacing: true);
            Assert.Equal("# Last year\n", File.ReadAllText(Path.Combine(courses, "ICS3U-2025", "section1", "index.md")));
            return Task.CompletedTask;
        },
        ["Keep a Copy for Reference... replacing a course"] = (courses, list) =>
        {
            ACourseInAGroup(courses);
            string live = Path.Combine(courses, "ICS3U");
            Directory.CreateDirectory(Path.Combine(live, "section1"));
            File.WriteAllText(Path.Combine(live, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
            File.WriteAllText(Path.Combine(live, "section1", "index.md"), "# This year\n");
            ReferenceCopier.KeepACopyReplacing(CourseAt(live), new ReferenceReplacer.Answer.Replace("ICS3U-2025"), 2025, courses, TheOneInTheWay, AReplace(list));
            Assert.Equal("# This year\n", File.ReadAllText(Path.Combine(courses, "ICS3U-2025", "section1", "index.md")));
            return Task.CompletedTask;
        },
        ["Restore from Archived (a whole course)"] = (courses, list) =>
        {
            string archive = CourseArchiver.ArchiveAndRemoveCourse(ACourseInAGroup(courses), courses, list);
            WriteShelf(courses, APlacementLeftBehind);
            CourseRestorer.Restore(new ArchivedItem("ICS3U-2025", null, DateTime.Now, archive), courses, [], list);
            return Task.CompletedTask;
        },
        ["Restore from Backup, its course gone"] = async (courses, list) =>
        {
            Course course = ACourseInAGroup(courses);
            BackupItem backup = BackupOf(course, courses);
            CourseArchiver.ArchiveAndRemoveCourse(course, courses, list);
            WriteShelf(courses, APlacementLeftBehind);
            await CourseRestorer.RestoreWholeCourse(backup, null, courses, list);
        },
        ["Restore from Backup, its course still there"] = async (courses, list) =>
        {
            Course course = ACourseInAGroup(courses);
            await CourseRestorer.RestoreWholeCourse(BackupOf(course, courses), course, courses, list);
        },
        ["Remove Course..."] = (courses, list) =>
        {
            CourseArchiver.ArchiveAndRemoveCourse(ACourseInAGroup(courses), courses, list);
            return Task.CompletedTask;
        },
    };

    [Fact]
    public async Task EveryDoorALandingCourseComesThroughWritesItsPlacement()
    {
        JsonArray cases = Groups["arrivals"]!["cases"]!.AsArray();
        Assert.Equal(11, cases.Count);
        NamedGapLedger.StillNamed(NamedGapLedger.ShelfArrivalDoors, cases.Select(one => one!["door"]!.ToString()));
        Dictionary<string, Func<string, UndoForThisProcess, Task>> doorsHere = ArrivalDoorsHere();
        int run = 0;
        foreach (JsonNode? theCase in cases)
        {
            string door = theCase!["door"]!.ToString();
            string writes = theCase["writes"]!.ToString();
            NamedGapLedger.Entry? held = NamedGapLedger.Holding(NamedGapLedger.ShelfArrivalDoors, door);
            Assert.True(doorsHere.TryGetValue(door, out Func<string, UndoForThisProcess, Task>? comeThrough), $"{door}: not run here");
            (string courses, UndoForThisProcess list) = ANewFolder();
            await comeThrough!(courses, list);
            run++;
            Assert.Equal(writes != "forgotten", Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
            string? placed = ReferenceShelfStore.Read(courses).Arrangement.Placements.GetValueOrDefault("ICS3U-2025");
            void Check() => Assert.True(placed == (writes is "kept" or "placement" ? "g-1" : null), $"{door}: the course was left in the group \"{placed}\"");
            if (held is null) Check();
            else NamedGapLedger.HeldCaseStillStopsAtItsGap(held, Check, "was left in the group");
        }
        Assert.Equal(doorsHere.Count, run);
    }

    [Fact]
    public void AFolderNameUsedAgainDoesNotInheritAGroup()
    {
        JsonNode theCase = Assert.Single(Groups["arrivals"]!["recycledFolderNameCases"]!.AsArray())!;
        string[] steps = ["remove ICS3U-2025 (Remove Course...)", "import another ICS3U for 2025–26, given the freed name ICS3U-2025"];
        Assert.True(steps.SequenceEqual(TextList(theCase["steps"]!)), "the case's steps are not the ones run here");
        (string courses, UndoForThisProcess list) = ANewFolder();
        var entry = new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025);
        Course course = WriteCourse(courses, entry);
        WriteShelf(courses, FileOf(theCase));

        CourseArchiver.ArchiveAndRemoveCourse(course, courses, list);
        Import(courses, list);

        ReferenceShelf.Arrangement now = ReferenceShelfStore.Read(courses).Arrangement;
        Assert.Equal(Texts(theCase["expectGroups"]!), TitlesByFolder([entry], now));
        Assert.Equal(Texts(theCase["expectPlacements"]!), now.Placements);
        Assert.Single(now.Groups);   // the group itself goes nowhere when a course leaves it
    }

    /// <summary>The three courses the contract's sequences of group changes are made on.</summary>
    private static readonly ReferenceShelf.Entry[] CoursesOfTheSequences =
    [
        new("ICS3U-2025", "ICS3U", 2025), new("MPM2D-2025", "MPM2D", 2025), new("ADA1O-REF", "ADA1O", null),
    ];

    private static ReferenceShelf.MadeGroup GroupNamed(string name, string courses) =>
        ReferenceShelfStore.Read(courses).Arrangement.Groups.Single(group => group.Name == name);

    /// <summary>Makes one act of a case (<c>undoSequences.acts</c>) through the app's own command.</summary>
    private static void MakeAct(JsonNode act, string courses, UndoForThisProcess list, string label)
    {
        if (act["newGroup"] is { } made)
        {
            ReferenceShelfStore.Moving? moving = act["thenMove"] is { } moved
                ? new ReferenceShelfStore.Moving(CoursesOfTheSequences.Single(one => one.FolderName == moved.ToString()), CoursesOfTheSequences)
                : null;
            ReferenceShelfStore.MadeOutcome outcome = ReferenceShelfStore.MakeGroup(made.ToString(), courses, moving, list);
            Assert.True(outcome.Refusal is null && outcome.MoveRefusal is null, $"{label}: {outcome}");
        }
        else if (act["renameGroup"] is { } title)
        {
            ReferenceShelf.Arrangement now = ReferenceShelfStore.Read(courses).Arrangement;
            ReferenceShelf.Place place = title.ToString() == now.NoYearTitle
                ? ReferenceShelf.Place.ForYear(null)
                : new ReferenceShelf.Place.Made(GroupNamed(title.ToString(), courses).Id);
            string? refusal = ReferenceShelfStore.RenameGroup(place, act["to"]!.ToString(), courses, list);
            Assert.True(refusal is null, $"{label}: {refusal}");
        }
        else if (act["move"] is { } folder)
        {
            ReferenceShelf.Place place = act["to"] is { } group
                ? new ReferenceShelf.Place.Made(GroupNamed(group.ToString(), courses).Id)
                : ReferenceShelf.Place.ForYear(2025);
            string? refusal = ReferenceShelfStore.Move(CoursesOfTheSequences.Single(one => one.FolderName == folder.ToString()), place,
                CoursesOfTheSequences, courses, list);
            Assert.True(refusal is null, $"{label}: {refusal}");
        }
        else
        {
            // Every case removes a group that holds no course by then.
            string? refusal = CourseArchiver.RemoveReferenceGroup(GroupNamed(act["removeGroup"]!.ToString(), courses).Id, [], courses, list).Refusal;
            Assert.True(refusal is null, $"{label}: {refusal}");
        }
    }

    /// <summary>Undoes every act, newest first; after each, the file says what it said before that act, and no file means no file.</summary>
    private static void UndoEveryAct(List<byte[]?> said, string courses, UndoForThisProcess list, string label)
    {
        for (int number = said.Count - 1; number >= 1; number--)
        {
            UndoOutcomeKind kind = list.Door().Undo().Kind;
            Assert.True(kind == UndoOutcomeKind.Undone, $"{label}, Undo of act {number}: {kind}");
            Assert.True(HoldsTheSame(said[number - 1], ShelfBytes(courses)), $"{label}, after the Undo of act {number}");
        }
        Assert.Equal(UndoOutcomeKind.NothingToUndo, list.Door().Undo().Kind);
    }

    /// <summary><c>groups.undoSequences</c> (#1143): every change to the groups is undone, redone and undone again, in order.</summary>
    [Fact]
    public void EverySequenceOfGroupChangesIsUndoneInOrder()
    {
        JsonArray cases = Groups["undoSequences"]!["cases"]!.AsArray();
        Assert.Equal(7, cases.Count);
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            (string courses, UndoForThisProcess list) = ANewFolder();
            foreach (ReferenceShelf.Entry one in CoursesOfTheSequences) WriteCourse(courses, one);
            WriteShelf(courses, TextBytes(theCase["file"]));
            var said = new List<byte[]?> { ShelfBytes(courses) };
            foreach (JsonNode? act in theCase["acts"]!.AsArray())
            {
                MakeAct(act!, courses, list, name);
                said.Add(ShelfBytes(courses));
            }

            UndoEveryAct(said, courses, list, name);
            for (int number = 1; number < said.Count; number++)
            {
                UndoOutcomeKind kind = list.Door().Redo().Kind;
                Assert.True(kind == UndoOutcomeKind.Redone, $"{name}, Redo of act {number}: {kind}");
                Assert.True(HoldsTheSame(said[number], ShelfBytes(courses)), $"{name}, after the Redo of act {number}");
            }
            UndoEveryAct(said, courses, list, name + ", the second time");
        }
    }

    /// <summary><c>referenceShelf.writing.newFile</c> (#1143): a new file's bytes are the member rule's own spelling.</summary>
    [Fact]
    public void ANewFileIsSpelledAsTheMemberRuleSpellsIt()
    {
        JsonNode rules = FileFormat["writing"]!["newFile"]!;
        JsonArray cases = rules["cases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        Assert.Equal(rules["start"]!.ToString(), ReferenceShelfStore.NewFileStart);
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            (string courses, UndoForThisProcess list) = ANewFolder();
            foreach (ReferenceShelf.Entry one in CoursesOfTheSequences) WriteCourse(courses, one);
            foreach (JsonNode? act in theCase["acts"]!.AsArray()) MakeAct(act!, courses, list, name);
            string expected = theCase["expectText"]!.ToString();
            foreach (ReferenceShelf.MadeGroup made in ReferenceShelfStore.Read(courses).Arrangement.Groups)
                expected = expected.Replace("{id}", made.Id, StringComparison.Ordinal);
            Assert.Equal(expected, new UTF8Encoding(false).GetString(ShelfBytes(courses)!));
        }
    }

    /// <summary>The check of a made file stays exact: one changed by hand since is not taken away by an Undo.</summary>
    [Fact]
    public void AMadeFileChangedByHandIsNotRemovedByAnUndo()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        Assert.Null(ReferenceShelfStore.MakeGroup("From colleagues", courses, null, list).Refusal);
        File.AppendAllText(ReferenceShelfStore.FilePath(courses), "\n");
        byte[] changed = ShelfBytes(courses)!;

        Assert.Equal(UndoOutcomeKind.Refused, list.Door().Undo().Kind);
        Assert.True(changed.AsSpan().SequenceEqual(ShelfBytes(courses)));
    }

    /// <summary>The shortest of them (#1143): with no shelf file yet, New Group twice is undone twice, and no file is left.</summary>
    [Fact]
    public void MakingTwoGroupsWithNoFileYetIsUndoneTwice()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        Assert.Null(ReferenceShelfStore.MakeGroup("First", courses, null, list).Refusal);
        byte[] made = ShelfBytes(courses)!;
        Assert.Null(ReferenceShelfStore.MakeGroup("Second", courses, null, list).Refusal);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(made.AsSpan().SequenceEqual(ShelfBytes(courses)), "the made file did not come back to its bytes");
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(File.Exists(ReferenceShelfStore.FilePath(courses)));
    }

    [Fact]
    public void ARemovedCourseLeavesItsGroupAndComesBackFromArchivedToItsYear()
    {
        (string courses, UndoForThisProcess list) = ANewFolder();
        Course course = WriteCourse(courses, new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025));
        WriteShelf(courses, APlacementLeftBehind);

        string archive = CourseArchiver.ArchiveAndRemoveCourse(course, courses, list);

        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.Placements);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal("g-1", ReferenceShelfStore.Read(courses).Arrangement.Placements["ICS3U-2025"]);
        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.Placements);

        // As Remove Group leaves it: the archive remembered with its group.
        string archiveName = Path.GetFileName(archive);
        WriteShelf(courses, Encoding.UTF8.GetBytes(
            $"{{\"version\": 1, \"groups\": [], \"placements\": {{}}, \"archivedGroups\": {{\"{archiveName}\": {{\"id\": \"g-1\", \"name\": \"From colleagues\"}}}}}}"));
        CourseRestorer.Restore(new ArchivedItem("ICS3U-2025", null, DateTime.Now, archive), courses, [], list);
        Assert.True(Directory.Exists(Path.Combine(courses, "ICS3U-2025")));
        Assert.Empty(ReferenceShelfStore.Read(courses).Arrangement.ArchivedGroups);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal([archiveName], ReferenceShelfStore.Read(courses).Arrangement.ArchivedGroups.Keys);
    }
}

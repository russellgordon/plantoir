using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Keep Both, Stop or Replace (#1002 e, #826): what the three doors onto the
/// Reference Courses shelf ask when the name is taken, and what the teacher's
/// folder, the shelf and the Undo list hold after each answer
/// (<c>shared-rules.json</c> → <c>referenceCourses.replacing.question</c>).
/// Each door is come through as the app comes through it; the windows
/// themselves are <c>ReferenceNameTakenUiTests</c>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReferenceNameTakenTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    public const string KeepACopy = "Keep a Copy", Import = "Import", Wizard = "New Course";
    private const string Old = "ICS3U-2025";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-1002e-");
    private bool _obsidianHoldsIt;

    // ---- Computed properties -------------------------------------------------------

    private string Courses => Path.Combine(_root, "work", "courses");
    private string OldPlace => Path.Combine(Courses, Old);
    private string Live => Path.Combine(Courses, "ICS3U");
    private string ListFolder => Path.Combine(_root, "list");
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private string OldPage => Path.Combine(OldPlace, "section1", "index.md");

    private static JsonNode Replacing => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["replacing"]!;

    private static ReferenceCourse.Shelved TheOldOne => new("ICS3U", 2025, Old);

    public static TheoryData<string> Doors => new() { KeepACopy, Import, Wizard };

    // ---- Initializer ---------------------------------------------------------------

    public ReferenceNameTakenTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        ReferenceStaging.ForgetEveryClaimForTesting();
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        WriteCourse(Live, "# New\n", "");
        WriteCourse(OldPlace, "# Old\n", ", \"kept_for_reference\": true, \"reference_school_year\": 2025");
        ReferenceLock.Lock(OldPlace);
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceFixtures.Remove(_root);
    }

    private static void WriteCourse(string folder, string page, string more)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"),
            "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1" + more + "}");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), page);
    }

    private static Course CourseAt(string folder) =>
        new(Path.GetFileName(folder), folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));

    private UndoForThisProcess List() => new(ListFolder, null);

    private ReferenceReplacer.World World(UndoForThisProcess list) => new() { ObsidianHoldsIt = _ => _obsidianHoldsIt, Undo = list };

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    private List<JsonObject> Steps() => Directory.Exists(ListFolder) ? WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder).ToList() : [];

    private string[] FoldersHere() => Directory.GetDirectories(Courses).Select(path => Path.GetFileName(path)!)
        .Where(name => name != ".internal").Order(StringComparer.Ordinal).ToArray();

    private static UndoOutcomeKind Move(UndoForThisProcess list, bool backward) =>
        UndoLeaseTaking.Move(list, backward, list.Door().JudgeForTheMenu(backward).Seq!.Value).Kind;

    /// <summary>Comes through a door as the app does once the question is answered: what was made, or the sentence that says why not.</summary>
    private (ReferenceCopier.Made? Made, string? NotMade, ReferenceReplacer.Replaced? Replaced) ComeThrough(string door, ReferenceReplacer.Answer? answer,
        UndoForThisProcess list, IReadOnlyCollection<ReferenceCourse.Shelved>? shelf = null, CancellationToken stop = default)
    {
        shelf ??= [TheOldOne];
        string[] existing = ["ICS3U", Old];
        switch (door)
        {
            case KeepACopy:
                try
                {
                    int? number = answer is ReferenceReplacer.Answer.KeepBoth ? ReferenceCourse.CopyNumberForAnArrival("ICS3U", 2025, shelf) : null;
                    return (answer is ReferenceReplacer.Answer.Replace replace
                        ? ReferenceCopier.KeepACopyReplacing(CourseAt(Live), replace, 2025, Courses, shelf, World(list), null, stop)
                        : ReferenceCopier.KeepACopy(CourseAt(Live), ReferenceCourse.ProposedFolderName("ICS3U", 2025, existing), 2025, Courses, null, stop, list, copyNumber: number),
                        null, null);
                }
                catch (ReferenceCopier.NotMade refused) { return (null, refused.Message, null); }
            case Import:
                string source = Path.Combine(_root, "last-year");
                WriteCourse(Path.Combine(source, "ICS3U"), "# New\n", "");
                ReferenceImport.FoundCourse found = Assert.Single(ReferenceImport.CoursesIn(source, new DateOnly(2026, 9, 20)));
                ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025, answer)],
                    Courses, existing, shelf, "last-year", null, stop, list, replaceWorld: World(list)));
                return (outcome.Made, outcome.NotImportedBecause, outcome.Replaced);
            default:
                try
                {
                    var settings = new JObject { ["course_code"] = "ICS3U", ["num_sections"] = 1, ["section_numbers"] = new JArray(1) };
                    ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(settings, 2025, Courses, existing, shelf, answer: answer);
                    Directory.CreateDirectory(Path.Combine(prepared.Staging, "section1"));
                    File.WriteAllText(Path.Combine(prepared.Staging, "section1", "index.md"), "# New\n");
                    Directory.CreateDirectory(Path.Combine(prepared.Staging, "Concepts"));
                    File.WriteAllText(Path.Combine(prepared.Staging, "Concepts", "Loops.md"), "A loop repeats work.\n");
                    return (ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false, ReferenceCreation.PagesInstalledMarker, list,
                        replaceWorld: World(list)), null, null);
                }
                catch (ReferenceCreation.NotMade refused) { return (null, refused.Message, null); }
        }
    }

    private static ReferenceReplacer.Answer ReplaceIt => new ReferenceReplacer.Answer.Replace(Old);

    // ---- Functions: when it asks ---------------------------------------------------

    [Fact]
    public void ItAsksWhenTheContractSaysAndAboutThatCourse()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["question"]!["cases"]!.AsArray())
        {
            string name = theCase!["name"]!.ToString();
            var shelf = theCase["shelf"]!.AsArray().Select(one => new ReferenceCourse.Shelved(
                ReferenceCourse.ShownName(one!["code"]!.ToString(), (int?)one["copyNumber"]), (int?)one["year"], one["folderName"]!.ToString(), one["madeGroup"]?.ToString())).ToList();
            JsonNode placing = theCase["placing"]!;
            ReferenceShelf.Place place = placing["madeGroup"]?.ToString() is { } group
                ? new ReferenceShelf.Place.Made(group) : ReferenceShelf.Place.ForYear((int?)placing["year"]);

            ReferenceCourse.TakenName? taken = ReferenceCourse.NameTaken(placing["code"]!.ToString(), place, shelf, (int?)theCase["rowsInTheSheet"] ?? 1);

            Assert.True((bool)theCase["asks"]! == taken is not null, name);
            Assert.True(theCase["inTheWay"]?.ToString() == taken?.FolderName, $"{name}: {taken?.FolderName}");
            Assert.True(theCase["keepBothAdds"]?.ToString() == taken?.KeepBothAdds, $"{name}: {taken?.KeepBothAdds}");
            replayed++;
        }
        Assert.Equal(9, replayed);
    }

    // ---- Functions: what it says ---------------------------------------------------

    private static string Said(string key, params (string Name, string Value)[] filled)
    {
        string sentence = Replacing["wording"]![key]!.ToString();
        foreach ((string name, string value) in filled) sentence = sentence.Replace("{" + name + "}", value, StringComparison.Ordinal);
        return sentence;
    }

    [Fact]
    public void TheQuestionIsTheContractsRowByRow()
    {
        var taken = new ReferenceCourse.TakenName(Old, "ICS3U 2");
        SortedDictionary<string, string> before = ReferenceFixtures.Manifest(Courses);
        ReferenceReplacer.NameIsTaken asked = ReferenceReplacer.QuestionAbout(taken, Courses)!;

        Assert.Equal(Old, asked.FolderName);
        FactsQuestion question = asked.Question;
        Assert.Equal(Said("title", ("course", "ICS3U"), ("group", SchoolYear.Label(2025))), question.Title);
        Assert.Equal(Said("message"), question.Message);
        string made = Directory.GetCreationTime(OldPlace).ToString("d MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal(new[]
        {
            new FactsQuestionRow(Said("alreadyThereLabel"), Said("alreadyThereValue", ("sections", "1 section"), ("pages", "1 page"))),
            new FactsQuestionRow(Said("keptOnLabel"), made),
            new FactsQuestionRow(Said("backedUpLabel"), Said("backedUpValue", ("folder", Old))),
            new FactsQuestionRow(Said("keepBothAddsLabel"), "ICS3U 2"),
        }, question.Rows);
        Assert.Equal((Said("confirmButton"), Said("keepBothButton"), Said("stopButton")), (question.Action, question.OtherAction!, question.Cancel));
        // Asking, and so Stop, writes nothing.
        Assert.Equal(before, ReferenceFixtures.Manifest(Courses));
        Assert.Equal("", Trail());
        Assert.Empty(Steps());
    }

    [Fact]
    public void ADayThatCannotBeReadHasNoRow()
    {
        FactsQuestion question = ReferenceReplaceWording.Question("ICS3U", "2025–26", inNoYear: false, 3, 40, keptOn: null, Old, "ICS3U 2");
        Assert.Equal(new[] { ReferenceReplaceWording.AlreadyThereLabel, ReferenceReplaceWording.BackedUpLabel, ReferenceReplaceWording.KeepBothAddsLabel },
            question.Rows.Select(row => row.Label));
        Assert.Equal("3 sections, 40 pages", question.Rows[0].Value);
    }

    /// <summary>The question and the import's summary both use the name the teacher gave the group with no school year.</summary>
    [Fact]
    public void AGroupTheTeacherRenamedKeepsItsNameInBothSentences()
    {
        UndoForThisProcess list = List();
        ReferenceLock.Clear(OldPlace);
        WriteCourse(OldPlace, "# Old\n", ", \"kept_for_reference\": true");
        ReferenceLock.Lock(OldPlace);
        Assert.Null(ReferenceShelfStore.RenameGroup(ReferenceShelf.Place.ForYear(null), "Older courses", Courses, list));

        FactsQuestion question = ReferenceReplacer.QuestionAbout(new ReferenceCourse.TakenName(Old, "ICS3U 2"), Courses)!.Question;
        Assert.Equal(Said("titleInNoYear", ("course", "ICS3U"), ("group", "Older courses")), question.Title);

        string source = Path.Combine(_root, "last-year");
        WriteCourse(Path.Combine(source, "ICS3U"), "# New\n", "");
        ReferenceImport.FoundCourse found = Assert.Single(ReferenceImport.CoursesIn(source, new DateOnly(2026, 9, 20)));
        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, null, ReplaceIt)],
            Courses, ["ICS3U", Old], [new ReferenceCourse.Shelved("ICS3U", null, Old)], "last-year", null, default, list, replaceWorld: World(list)));
        Assert.Equal("Older courses", outcome.Replaced!.Group);
        Assert.Equal(Said("replacedNote", ("course", "ICS3U"), ("group", "Older courses"), ("folder", Old)),
            ReferenceReplaceWording.ReplacedNote(outcome.Replaced.ShownCode, outcome.Replaced.Group, outcome.Replaced.FolderName));
    }

    /// <summary>"in Other" for the group with no school year alone: a group the teacher made keeps "for" (ruling 209.24J).</summary>
    [Theory]
    [InlineData(false, "titleInNoYear", "Other")]
    [InlineData(true, "title", "Robotics")]
    public void ACourseWithNoSchoolYearIsInItsGroup(bool made, string key, string group)
    {
        ReferenceLock.Clear(OldPlace);
        WriteCourse(OldPlace, "# Old\n", ", \"kept_for_reference\": true");
        ReferenceLock.Lock(OldPlace);
        if (made)
            File.WriteAllText(ReferenceShelfStore.FilePath(Courses), "{\"version\":1,\"groups\":[{\"id\":\"g1\",\"name\":\"Robotics\"}],\"placements\":{\"" + Old + "\":\"g1\"}}");
        FactsQuestion question = ReferenceReplacer.QuestionAbout(new ReferenceCourse.TakenName(Old, "ICS3U 2"), Courses)!.Question;
        Assert.Equal(Said(key, ("course", "ICS3U"), ("group", group)), question.Title);
    }

    /// <summary>A course the window still lists but that has gone from the disk, or is a course being taught again, is not in the way.</summary>
    [Fact]
    public void ACourseNoLongerThereIsNotAskedAbout()
    {
        var taken = new ReferenceCourse.TakenName(Old, "ICS3U 2");
        Assert.Equal(new[] { TheOldOne }, OnDisk());
        ReferenceLock.Clear(OldPlace);
        WriteCourse(OldPlace, "# Old\n", "");
        Assert.Empty(OnDisk());
        Directory.Delete(OldPlace, recursive: true);
        Assert.Empty(OnDisk());
        Assert.Null(ReferenceReplacer.QuestionAbout(taken, Courses));
    }

    private List<ReferenceCourse.Shelved> OnDisk() => ReferenceReplacer.ShelvedOnDisk(Courses, new DateOnly(2026, 9, 20));

    /// <summary>A course another window put on the shelf since this one was drawn is asked about, and its folder name is taken.</summary>
    [Fact]
    public void ACourseThatArrivedSinceIsAskedAbout()
    {
        const string arrived = "ICS4U-2025";
        Assert.DoesNotContain(arrived, ReferenceReplacer.FolderNamesOnDisk(Courses));
        WriteCourse(Path.Combine(Courses, arrived), "# New\n", ", \"kept_for_reference\": true, \"reference_school_year\": 2025");

        Assert.Equal(new[] { Old, arrived }, OnDisk().Select(one => one.FolderName));
        Assert.Contains(arrived, ReferenceReplacer.FolderNamesOnDisk(Courses));
        Assert.DoesNotContain(".internal", ReferenceReplacer.FolderNamesOnDisk(Courses));
    }

    // ---- Functions: the answers, at each door --------------------------------------

    /// <summary>Beside the one there, numbered, in one step; that one is not touched, though Obsidian has it open.</summary>
    [Theory]
    [MemberData(nameof(Doors))]
    public void KeepBothArrivesAsTheSecondAndLeavesTheFirstAlone(string door)
    {
        _obsidianHoldsIt = true;
        SortedDictionary<string, string> before = ReferenceFixtures.Manifest(OldPlace);
        string[] foldersBefore = FoldersHere();
        UndoForThisProcess list = List();

        var (made, notMade, _) = ComeThrough(door, new ReferenceReplacer.Answer.KeepBoth(), list);

        Assert.Null(notMade);
        string place = Path.Combine(Courses, made!.FolderName);
        Assert.NotEqual(Old, made.FolderName);
        Assert.Equal("ICS3U 2", ReferenceCourse.KeptOnDisk(place));
        JObject written = JObject.Parse(File.ReadAllText(Path.Combine(place, "course_config.json")));
        Assert.Equal(("ICS3U", 2), ((string?)written["course_code"], (int?)written["reference_copy_number"]));
        Assert.True(ReferenceLock.IsLocked(Path.Combine(place, "section1", "index.md")));
        Assert.Equal(before, ReferenceFixtures.Manifest(OldPlace));
        Assert.False(Directory.Exists(CourseArchiver.BackupsDirectory(Courses, Old)));
        Assert.Single(Steps());

        Assert.Equal(UndoOutcomeKind.Undone, Move(list, backward: true));
        Assert.Equal(foldersBefore, FoldersHere());
        Assert.Equal(before, ReferenceFixtures.Manifest(OldPlace));
    }

    /// <summary>In its place, in its group, backed up, in one step; twice round Undo and Redo, one whole locked course each time.</summary>
    [Theory]
    [MemberData(nameof(Doors))]
    public void ReplaceIsOneStepThatGoesRoundTwice(string door)
    {
        UndoForThisProcess list = List();
        var (made, notMade, replaced) = ComeThrough(door, ReplaceIt, list);

        Assert.Null(notMade);
        Assert.Equal(Old, made!.FolderName);
        Assert.Equal(door == Import, replaced is not null);
        Assert.Equal("ICS3U", ReferenceCourse.KeptOnDisk(OldPlace));   // the first, with no number
        JsonObject step = Assert.Single(Steps())["step"]!.AsObject();
        Assert.Equal("replaceReferenceCourse", (string)step["action"]!["key"]!);
        string backup = Path.GetFileName(Assert.Single(Directory.GetFiles(CourseArchiver.BackupsDirectory(Courses, Old), "*.zip")));
        void OneWholeCourse(string page)
        {
            Assert.Equal(page, File.ReadAllText(OldPage));
            Assert.True(ReferenceLock.IsLocked(OldPage));
            Assert.Equal(new[] { "ICS3U", Old, "_backups" }, FoldersHere());
            Assert.Equal(backup, Path.GetFileName(Assert.Single(Directory.GetFiles(CourseArchiver.BackupsDirectory(Courses, Old), "*.zip"))));
        }
        OneWholeCourse("# New\n");
        for (int round = 0; round < 2; round++)
        {
            Assert.Equal(UndoOutcomeKind.Undone, Move(list, backward: true));
            OneWholeCourse("# Old\n");
            Assert.Equal(UndoOutcomeKind.Redone, Move(list, backward: false));
            OneWholeCourse("# New\n");
        }

        string source = door switch
        {
            KeepACopy => "a copy of ICS3U",
            Import => "a course imported from last-year",
            _ => "a new course made from the ready-made pages",
        };
        Assert.Contains($"replaced {Old} on the reference shelf (ICS3U, 2025–26) with {source}", Trail(), StringComparison.Ordinal);
        ReferenceStaging.Claim claim = ReferenceStaging.TryClaim(Courses, Old, "taken");
        Assert.Equal(ReferenceStaging.Outcome.Claimed, claim.Outcome);   // the name was given back
    }

    /// <summary>Asked again by the act: open in Obsidian, the old course stays and nothing new is left.</summary>
    [Theory]
    [MemberData(nameof(Doors))]
    public void AReplaceThatIsRefusedLeavesTheOldCourseAndSaysWhy(string door)
    {
        _obsidianHoldsIt = true;
        Assert.Equal(Said("openInObsidian", ("course", "ICS3U")), ReferenceReplacer.Refusal(Old, Courses, World(List()))!.Message);
        AssertNothingChanged(door, ReplaceIt, [TheOldOne], Said("openInObsidian", ("course", "ICS3U")));
    }

    /// <summary>The course the question was about must still be the one in the way (<c>replacing.twoAtOnce</c>).</summary>
    [Theory]
    [MemberData(nameof(Doors))]
    public void ACourseNoLongerInTheWayIsNotReplaced(string door)
    {
        AssertNothingChanged(door, ReplaceIt, [], Said("notTheCourseInTheWay", ("course", "ICS3U")));
        AssertNothingChanged(door, ReplaceIt, [new ReferenceCourse.Shelved("ICS3U", 2025, "ICS3U-other")], Said("notTheCourseInTheWay", ("course", "ICS3U")));
    }

    /// <summary>
    /// "That very folder": another course put at the same place, under the same
    /// name, while the question was up is not the one it was about. Known by
    /// the folder's own file ID, never by its name or its dates.
    /// </summary>
    [Theory]
    [MemberData(nameof(Doors))]
    public void AnotherCourseUnderTheSameNameIsNotReplaced(string door)
    {
        var taken = new ReferenceCourse.TakenName(Old, "ICS3U 2");
        ReferenceReplacer.NameIsTaken asked = ReferenceReplacer.QuestionAbout(taken, Courses)!;
        Assert.NotNull(asked.Folder);
        var answer = new ReferenceReplacer.Answer.Replace(asked.FolderName, asked.Folder);
        Assert.Null(ReferenceReplacer.RefusalAtThePress("ICS3U", answer, taken, Courses, World(List())));

        DateTime made = Directory.GetCreationTimeUtc(OldPlace);
        ReferenceLock.Clear(OldPlace);
        Directory.Move(OldPlace, Path.Combine(_root, "moved-away"));
        WriteCourse(OldPlace, "# Another\n", ", \"kept_for_reference\": true, \"reference_school_year\": 2025");
        Directory.SetCreationTimeUtc(OldPlace, made);
        ReferenceLock.Lock(OldPlace);

        string sentence = Said("notTheCourseInTheWay", ("course", "ICS3U"));
        Assert.Equal(sentence, ReferenceReplacer.RefusalAtThePress("ICS3U", answer, taken, Courses, World(List())));
        AssertNothingChanged(door, answer, [TheOldOne], sentence);
    }

    /// <summary>The wizard's setup takes minutes: a course swapped for another of its name meanwhile is not the one replaced.</summary>
    [Fact]
    public void ACourseSwappedWhileTheNewOneIsBeingMadeIsNotReplaced()
    {
        UndoForThisProcess list = List();
        ReferenceReplacer.NameIsTaken asked = ReferenceReplacer.QuestionAbout(new ReferenceCourse.TakenName(Old, "ICS3U 2"), Courses)!;
        var settings = new JObject { ["course_code"] = "ICS3U", ["num_sections"] = 1, ["section_numbers"] = new JArray(1) };
        ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(settings, 2025, Courses, ["ICS3U", Old], [TheOldOne],
            answer: new ReferenceReplacer.Answer.Replace(asked.FolderName, asked.Folder));
        Directory.CreateDirectory(Path.Combine(prepared.Staging, "Concepts"));
        File.WriteAllText(Path.Combine(prepared.Staging, "Concepts", "Loops.md"), "A loop repeats work.\n");

        ReferenceLock.Clear(OldPlace);
        Directory.Move(OldPlace, Path.Combine(_root, "moved-away"));
        WriteCourse(OldPlace, "# Another\n", ", \"kept_for_reference\": true, \"reference_school_year\": 2025");

        var refused = Assert.Throws<ReferenceCreation.NotMade>(() => ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false,
            ReferenceCreation.PagesInstalledMarker, list, replaceWorld: World(list)));
        Assert.Equal(Said("notTheCourseInTheWay", ("course", "ICS3U")), refused.Message);
        Assert.Equal("# Another\n", File.ReadAllText(OldPage));
        Assert.Empty(Steps());
        Assert.False(Directory.Exists(prepared.Staging));
    }

    /// <summary>Stop, or the wizard's Cancel, pressed while the old course is being backed up: nothing is replaced, and it is said as a stop.</summary>
    [Theory]
    [InlineData(Import)]
    [InlineData(Wizard)]
    public void AStopDuringTheBackupReplacesNothing(string door)
    {
        UndoForThisProcess list = List();
        using var stop = new CancellationTokenSource();
        var world = new ReferenceReplacer.World
        {
            ObsidianHoldsIt = _ => false,
            Undo = list,
            CheckTheBackUp = (backup, place) =>
            {
                ReferenceReplacer.BackupCheck check = ReferenceReplacer.CheckTheBackUp(backup, place);
                stop.Cancel();
                return check;
            },
        };
        if (door == Import)
        {
            string source = Path.Combine(_root, "last-year");
            WriteCourse(Path.Combine(source, "ICS3U"), "# New\n", "");
            ReferenceImport.FoundCourse found = Assert.Single(ReferenceImport.CoursesIn(source, new DateOnly(2026, 9, 20)));
            ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025, ReplaceIt)],
                Courses, ["ICS3U", Old], [TheOldOne], "last-year", null, stop.Token, list, replaceWorld: world));
            Assert.True(outcome.WasStopped);
            Assert.Null(outcome.Made);
        }
        else
        {
            var settings = new JObject { ["course_code"] = "ICS3U", ["num_sections"] = 1, ["section_numbers"] = new JArray(1) };
            ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(settings, 2025, Courses, ["ICS3U", Old], [TheOldOne], answer: ReplaceIt);
            Directory.CreateDirectory(Path.Combine(prepared.Staging, "Concepts"));
            File.WriteAllText(Path.Combine(prepared.Staging, "Concepts", "Loops.md"), "A loop repeats work.\n");
            var refused = Assert.Throws<ReferenceCreation.NotMade>(() => ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false,
                ReferenceCreation.PagesInstalledMarker, list, stopWasAsked: () => stop.IsCancellationRequested, replaceWorld: world));
            Assert.Equal(ReferenceCreation.Wording["stopped"], refused.Message);
        }
        Assert.True(stop.IsCancellationRequested);
        Assert.Equal("# Old\n", File.ReadAllText(OldPage));
        Assert.Equal(new[] { "ICS3U", Old, "_backups" }, FoldersHere());
        Assert.Empty(Steps());
    }

    /// <summary>The Undo list held by another change, and a step that could not put back: each says its own sentence.</summary>
    [Theory]
    [InlineData("listIsBusy")]
    [InlineData("aStepLeftPartWay")]
    [InlineData("couldNotPutBackYet")]
    public void ASwapTheUndoListRefusesSaysWhy(string what)
    {
        var world = new ReferenceReplacer.World
        {
            ObsidianHoldsIt = _ => false,
            Undo = List(),
            Swap = _ => throw (what == "couldNotPutBackYet"
                ? (Exception)new UndoStepCouldNotFinishException(1, null)
                : new UndoStepAnotherChangeException(listIsBusy: what == "listIsBusy")),
        };
        var refused = Assert.Throws<ReferenceCopier.NotMade>(() => ReferenceCopier.KeepACopyReplacing(CourseAt(Live),
            (ReferenceReplacer.Answer.Replace)ReplaceIt, 2025, Courses, [TheOldOne], world));
        Assert.Equal(what == "couldNotPutBackYet"
            ? Said("couldNotPutBackYet", ("course", "ICS3U"))
            : RefusedForAnotherChange.Said(RefusedForAnotherChange.ReplaceReferenceCourse("ICS3U", what == "listIsBusy")), refused.Message);
        Assert.Equal("# Old\n", File.ReadAllText(OldPage));
        Assert.Empty(Steps());
    }

    /// <summary>Gone, renamed or moved to another group: said by the window that asked, before anything is made, and never as "only a course kept for reference".</summary>
    [Fact]
    public void AtThePressACourseThatIsNotInTheWayIsSaidSo()
    {
        ReferenceReplacer.World world = World(List());
        string sentence = Said("notTheCourseInTheWay", ("course", "ICS3U"));
        var answer = (ReferenceReplacer.Answer.Replace)ReplaceIt;
        Assert.Null(ReferenceReplacer.RefusalAtThePress("ICS3U", answer, new ReferenceCourse.TakenName(Old, "ICS3U 2"), Courses, world));
        Assert.Equal(sentence, ReferenceReplacer.RefusalAtThePress("ICS3U", answer, null, Courses, world));
        Assert.Equal(sentence, ReferenceReplacer.RefusalAtThePress("ICS3U", answer, new ReferenceCourse.TakenName("ICS3U-other", "ICS3U 2"), Courses, world));
        _obsidianHoldsIt = true;
        Assert.Equal(Said("openInObsidian", ("course", "ICS3U")),
            ReferenceReplacer.RefusalAtThePress("ICS3U", answer, new ReferenceCourse.TakenName(Old, "ICS3U 2"), Courses, world));
    }

    /// <summary>While another replace, or an import, holds its name.</summary>
    [Theory]
    [InlineData(KeepACopy)]
    [InlineData(Wizard)]
    [InlineData(Import)]
    public void ACourseAlreadyBeingReplacedIsLeftToThatReplace(string door)
    {
        ReferenceStaging.ClaimInThisAppForTesting(Courses, Old);
        AssertNothingChanged(door, ReplaceIt, [TheOldOne], door == Import ? ReferenceImport.AlreadyBeingImported : Said("alreadyBeingReplaced", ("folder", Old)));
    }

    /// <summary>With no answer a clash is still refused, whatever window forgot to ask.</summary>
    [Theory]
    [InlineData(Import)]
    [InlineData(Wizard)]
    public void WithNoAnswerTheShelfRuleStillRefuses(string door) =>
        AssertNothingChanged(door, answer: null, [TheOldOne], ReferenceCourse.CodeAlreadyInThatYear("ICS3U", SchoolYear.Label(2025)));

    private void AssertNothingChanged(string door, ReferenceReplacer.Answer? answer, IReadOnlyCollection<ReferenceCourse.Shelved> shelf, string sentence)
    {
        SortedDictionary<string, string> before = ReferenceFixtures.Manifest(OldPlace);
        string[] folders = FoldersHere();
        var (made, notMade, replaced) = ComeThrough(door, answer, List(), shelf);
        Assert.Null(made);
        Assert.Null(replaced);
        Assert.Equal(sentence, notMade);
        Assert.Equal(before, ReferenceFixtures.Manifest(OldPlace));
        Assert.Equal(folders, FoldersHere());
        Assert.Empty(Steps());
    }

    // ---- Functions: the windows, read from their source ------------------------------

    private static string View(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", name)).Replace("\r\n", "\n");

    /// <summary>Primary is Replace, Secondary is Keep Both, anything else is Stop; and each door hands its answer on.</summary>
    [Fact]
    public void EachDoorAsksTheOneQuestionAndHandsTheAnswerOn()
    {
        string shelf = View("SidebarPane.Reference.cs");
        Assert.Contains("ContentDialogResult.Primary => new ReferenceReplacer.Answer.Replace(taken.FolderName, taken.Folder),", shelf);
        Assert.Contains("ContentDialogResult.Secondary => new ReferenceReplacer.Answer.KeepBoth(),", shelf);
        Assert.Equal(2, shelf.Split("answer = await AskAboutTheTakenName(question);").Length - 1);   // Keep a Copy, Import
        Assert.Contains("ReferenceCopier.KeepACopyReplacing(course, replace, year, coursesDirectory, shelf, world, progress)", shelf);
        Assert.Contains("new ReferenceImport.Request(r.Course, ChosenYear(r.Year), answer)", shelf);
        Assert.Contains("ReferenceReplaceWording.ReplacedNote(replaced.ShownCode, replaced.Group, replaced.FolderName)", shelf);
        Assert.Contains("wizard.GoOnWith(await AskAboutTheTakenName(taken));", View("SidebarPane.xaml.cs"));
        string wizard = View("NewCourseDialog.cs");
        Assert.Contains("ReferenceReplacer.ShelvedOnDisk(coursesDirectory, DateOnly.FromDateTime(DateTime.Now)), group,\n                answer, SidebarPane.ReplaceWorld());", wizard);
        // Replace is asked again at each press, before anything is made, of the shelf as the disk holds it.
        Assert.Contains("ReferenceReplacer.RefusalAtThePress(asked.Code, replace, taken, coursesDirectory, world)", wizard);
        Assert.Contains("ReferenceReplacer.RefusalAtThePress(shown, chosen, inTheWayNow, coursesDirectory, world)", shelf);
        Assert.Contains("ReferenceReplacer.RefusalAtThePress(CourseCodeValidator.Normalize(only.Course.CourseCode), replace, inTheWayNow, coursesDirectory, world)", shelf);
        Assert.Contains("Task.Run(() => ReferenceReplacer.ShelvedOnDisk(coursesDirectory, today));", shelf);
    }
}

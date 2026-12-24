using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c> → <c>referenceCourses.importing.whenTheDiskFills</c>
/// (ruling 217.4, #595): a course not imported because the disk filled says so
/// and what to do, and nothing of it is left. The full disk is the error
/// Windows gives for one, thrown where a real one is: part of the way through
/// the copy, and as the list keeps the course's files.
/// </summary>
[Collection(ReferenceDiskCollection.Name)]
public class ReferenceImportDiskFullTests : IDisposable
{
    private const string Landed = "ICS3U-2025";
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-import-full").FullName;

    public ReferenceImportDiskFullTests() => ReferenceStaging.ForgetEveryClaimForTesting();

    public void Dispose()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    // ---- The cases -----------------------------------------------------------------

    [Fact]
    public void EveryCaseGivesItsReason()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["importing"]!["whenTheDiskFills"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 15, $"only {cases.Count}");
        foreach (JsonNode? oneCase in cases)
        {
            string name = oneCase!["name"]!.ToString();
            Exception failure = Error(oneCase["windows"]!.AsObject(), name);
            string said = ReferenceImport.WhyNotImported(failure);
            string expected = oneCase["reason"]!.ToString() switch
            {
                "wording.diskIsFull" => ReferenceImport.DiskIsFull,
                "itsOwn" => failure is ReferenceReplacer.NotReplaced ? failure.Message : ReferenceCourse.CopyCouldNotBeMade(failure.Message),
                string other => throw new InvalidOperationException($"{name}: {other}"),
            };
            Assert.True(expected == said, $"{name}: {said}");
        }
    }

    [Fact]
    public void AHiddenFolderThatCouldNotBeMadeSaysWhetherTheDiskIsFull()
    {
        string courses = Courses();
        ReferenceStaging.Claim full = ReferenceStaging.TryClaim(courses, Landed, "taken", create: _ => (ReferenceStaging.CreateAnswer.NoRoom, "the system's own"));
        Assert.Equal(ReferenceStaging.Outcome.CouldNotStart, full.Outcome);
        Assert.True(full.DiskIsFull);
        ReferenceStaging.Claim another = ReferenceStaging.TryClaim(courses, Landed, "taken", create: _ => (ReferenceStaging.CreateAnswer.Failed, "the system's own"));
        Assert.Equal(ReferenceStaging.Outcome.CouldNotStart, another.Outcome);
        Assert.False(another.DiskIsFull);
        Assert.Equal("the system's own", another.Reason);
    }

    // ---- Whole imports -------------------------------------------------------------

    [Fact]
    public void ACourseThatFillsTheDiskSaysSoAndLeavesNothing()
    {
        string courses = Courses();
        UndoForThisProcess list = List();
        ReferenceImport.FoundCourse first = LastYears("ICS3U"), second = LastYears("ICS4U");
        long mark = ReferenceFixtures.TrailMark();

        List<ReferenceImport.Outcome> outcomes = ReferenceImport.ImportCourses(
            [new ReferenceImport.Request(first, 2025), new ReferenceImport.Request(second, 2025)],
            courses, [], [], "Last year", FillingTheDiskFor("ICS3U"), CancellationToken.None, list);

        Assert.Equal(2, outcomes.Count);
        Assert.Equal(ReferenceImport.DiskIsFull, outcomes[0].NotImportedBecause);
        Assert.Null(outcomes[0].Made);
        Assert.False(outcomes[0].TheDiskFilledForAReplace, "nobody answered Replace: the finished message stays");
        Assert.Equal("ICS4U-2025", outcomes[1].Made!.FolderName);
        Assert.Equal(new[] { "ICS4U-2025" }, NamesIn(courses));
        Assert.Contains(ReferenceFixtures.TrailSince(mark),
            line => line.Contains("could not import ICS3U for reference from Last year — " + ReferenceImport.DiskIsFull, StringComparison.Ordinal));

        // The one step is the course that landed.
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Empty(NamesIn(courses));
        Assert.Equal(UndoOutcomeKind.NothingToUndo, list.Door().Undo().Kind);

        // What the sentence says to do works.
        ReferenceImport.Outcome again = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(first, 2025)],
            courses, [], [], "Last year", null, CancellationToken.None, list));
        Assert.Equal(Landed, again.Made!.FolderName);
    }

    /// <summary>The list keeps every file of a course it takes in, a second whole copy: the disk can fill after the last file is copied.</summary>
    [Fact]
    public void ADiskTheListFillsSaysTheSameAndTheListKeepsNothing() =>
        TheListFillsTheDisk(full => new UndoSeams { OnceTheContentIsKept = full });

    /// <summary>The course's files fit in the list and the line that names them does not.</summary>
    [Fact]
    public void ADiskFullAtTheStepsOwnLineLeavesNothingInTheList() =>
        TheListFillsTheDisk(full => new UndoSeams { AsTheBeginIsWritten = full });

    private void TheListFillsTheDisk(Func<Action, UndoSeams> where)
    {
        string courses = Courses();
        UndoForThisProcess list = List();
        bool contentWasKept = false;
        UndoSeams seams = where(() =>
        {
            contentWasKept = list.Journal.BlobsOnDisk().Count > 0;
            throw Win32(112);
        });
        var door = new UndoDoor(list.Journal, list.Maintainers, seams);

        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(LastYears("ICS3U"), 2025)],
            courses, [], [], "Last year", null, CancellationToken.None, list, door));

        Assert.True(contentWasKept, "the seam was reached before anything was kept, so nothing was proved");
        Assert.Equal(ReferenceImport.DiskIsFull, outcome.NotImportedBecause);
        Assert.Empty(NamesIn(courses));
        Assert.Empty(list.Journal.BlobsOnDisk());
        Assert.Equal(UndoOutcomeKind.NothingToUndo, list.Door().Undo().Kind);
    }

    /// <summary>The teacher answered Replace: the course on the shelf is as it was.</summary>
    [Fact]
    public void AReplaceThatFillsTheDiskLeavesTheOldCourseAsItWas()
    {
        string courses = Courses();
        UndoForThisProcess list = List();
        ReferenceImport.FoundCourse found = LastYears("ICS3U");
        Assert.NotNull(Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025)],
            courses, [], [], "Last year", null, CancellationToken.None, list)).Made);
        SortedDictionary<string, string> before = ReferenceFixtures.Manifest(Path.Combine(courses, Landed));

        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses(
            [new ReferenceImport.Request(found, 2025, new ReferenceReplacer.Answer.Replace(Landed))],
            courses, [Landed], [new ReferenceCourse.Shelved("ICS3U", 2025, Landed)], "Last year", FillingTheDiskFor("ICS3U"),
            CancellationToken.None, list, replaceWorld: new ReferenceReplacer.World { ObsidianHoldsIt = _ => false, Undo = list }));

        Assert.Equal(ReferenceImport.DiskIsFull, outcome.NotImportedBecause);
        Assert.True(outcome.TheDiskFilledForAReplace);
        Assert.Equal(new[] { Landed }, NamesIn(courses));
        Assert.Equal(before, ReferenceFixtures.Manifest(Path.Combine(courses, Landed)));
    }

    /// <summary>Ruling 223.18: once there is room, the same choices pressed again replace the course, with the folder read again as the sheet reads it.</summary>
    [Fact]
    public void OnceThereIsRoomTheSameChoicesReplaceTheCourse()
    {
        string courses = Courses();
        UndoForThisProcess list = List();
        ReferenceImport.FoundCourse found = LastYears("ICS3U");
        Assert.NotNull(Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025)],
            courses, [], [], "Last year", null, CancellationToken.None, list)).Made);
        // Another course than the one already there: two the same change nothing.
        File.WriteAllText(Path.Combine(_root, "Last year", "courses", "ICS3U", "section1", "index.md"), "# Newer\n");
        var choices = new ReferenceImport.Request(found, 2025, new ReferenceReplacer.Answer.Replace(Landed));

        ReferenceImport.Outcome Import(IProgress<ReferenceImport.Progress>? progress) => Assert.Single(ReferenceImport.ImportCourses(
            [choices], courses, ReferenceReplacer.FolderNamesOnDisk(courses), ReferenceReplacer.ShelvedOnDisk(courses, new DateOnly(2026, 9, 20)),
            "Last year", progress, CancellationToken.None, list, replaceWorld: new ReferenceReplacer.World { ObsidianHoldsIt = _ => false, Undo = list }));

        Assert.True(Import(FillingTheDiskFor("ICS3U")).TheDiskFilledForAReplace);
        ReferenceImport.Outcome again = Import(null);
        Assert.True(again.Made is not null, again.NotImportedBecause);
        Assert.NotNull(again.Replaced);
        Assert.Equal(Landed, again.Made!.FolderName);
        Assert.Contains("# Newer", File.ReadAllText(Path.Combine(courses, Landed, "section1", "index.md")));
    }

    // ---- A replace, and the message of its own (whenTheDiskFills.withReplace, ruling 221.11) ---

    [Fact]
    public void TheMessageOfAReplaceIsTheRuledWords()
    {
        Assert.Equal("ICS3U was not imported.", ReferenceImport.DiskIsFullTitle("ICS3U"));
        Assert.Equal("The disk is full. Make some room and import the course again.\n\nThe ICS3U you already have is as it was.",
                     ReferenceImport.DiskIsFullMessage("ICS3U"));
    }

    /// <summary>The backup of the old course fills the disk, at each point its writer has: the store's own seam.</summary>
    [Theory]
    [InlineData(SharedMediaStore.WritePoint.PendingWritten)]
    [InlineData(SharedMediaStore.WritePoint.MediaStored)]
    [InlineData(SharedMediaStore.WritePoint.ZipWritten)]
    [InlineData(SharedMediaStore.WritePoint.ListCopied)]
    public void ABackupThatFillsTheDiskLeavesTheOldCourseAsItWas(SharedMediaStore.WritePoint stopAt)
    {
        var hooks = new SharedMediaStore.Hooks { Reached = point => { if (point == stopAt) throw Win32(112); } };
        CourseArchiver.StoreForTesting.Value = coursesDirectory => new SharedMediaStore(coursesDirectory, hooks: hooks);
        try
        {
            string courses = AReplaceStoppedByAFullDisk(seams: null);
            string backups = CourseArchiver.BackupsDirectory(courses, Landed);
            Assert.Empty(Directory.Exists(backups) ? Directory.GetFiles(backups) : []);
        }
        finally { CourseArchiver.StoreForTesting.Value = null; }
    }

    /// <summary>The swap: the old course's rename aside, and the new one's into its place, each answered as a full disk does.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASwapThatFillsTheDiskLeavesTheOldCourseAsItWas(bool takingTheOldOneOut)
    {
        string refused = Path.Combine(Courses(), takingTheOldOneOut ? Landed : ReferenceStaging.StagingName(Landed));
        AReplaceStoppedByAFullDisk(new UndoSeams { RenameAnswers = (from, _) => string.Equals(from, refused, StringComparison.OrdinalIgnoreCase) ? 112 : null });
    }

    /// <summary>The list has no room for the new course's files.</summary>
    [Fact]
    public void AListWithNoRoomLeavesTheOldCourseAsItWas() =>
        AReplaceStoppedByAFullDisk(new UndoSeams { OnceTheContentIsKept = () => throw Win32(112) });

    /// <summary>Imports ICS3U, replaces it where the disk fills, and checks all that ruling 221.11 says of it. Gives back the courses folder.</summary>
    private string AReplaceStoppedByAFullDisk(UndoSeams? seams)
    {
        string courses = Courses();
        UndoForThisProcess list = List();
        ReferenceImport.FoundCourse found = LastYears("ICS3U");
        Assert.NotNull(Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025)],
            courses, [], [], "Last year", null, CancellationToken.None, list)).Made);
        string old = Path.Combine(courses, Landed);
        SortedDictionary<string, string> before = ReferenceFixtures.Manifest(old);
        // Another course than the one already there: two the same change nothing.
        File.WriteAllText(Path.Combine(_root, "Last year", "courses", "ICS3U", "section1", "index.md"), "# Newer\n");
        long mark = ReferenceFixtures.TrailMark();
        UndoDoor? door = seams is null ? null : new UndoDoor(list.Journal, list.Maintainers, seams);

        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses(
            [new ReferenceImport.Request(found, 2025, new ReferenceReplacer.Answer.Replace(Landed))],
            courses, [Landed], [new ReferenceCourse.Shelved("ICS3U", 2025, Landed)], "Last year", null,
            CancellationToken.None, list, replaceWorld: new ReferenceReplacer.World { ObsidianHoldsIt = _ => false, Undo = list, Door = door }));

        Assert.True(outcome.TheDiskFilledForAReplace, outcome.NotImportedBecause);
        Assert.Null(outcome.Made);
        Assert.Equal(ReferenceImport.DiskIsFull, outcome.NotImportedBecause);
        Assert.Equal(new[] { Landed }, NamesIn(courses).Where(name => name != "_backups"));
        Assert.Equal(before, ReferenceFixtures.Manifest(old));
        Assert.True(ReferenceLock.IsLocked(Path.Combine(old, "section1", "index.md")), "the old course is not locked as it was");
        Assert.Contains(ReferenceFixtures.TrailSince(mark),
            line => line.Contains("could not import ICS3U for reference from Last year — " + ReferenceImport.DiskIsFull, StringComparison.Ordinal));
        // The newest step is still the first import.
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(old));
        return courses;
    }

    // ---- Helpers -------------------------------------------------------------------

    private string Courses()
    {
        string courses = Path.Combine(_root, "This year", "courses");
        Directory.CreateDirectory(Path.Combine(courses, ".internal"));
        return courses;
    }

    private UndoForThisProcess List() => new(Path.Combine(_root, "state", "undo"), null);

    private ReferenceImport.FoundCourse LastYears(string code)
    {
        string course = Path.Combine(_root, "Last year", "courses", code);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            new JsonObject { ["course_code"] = code, ["section_numbers"] = new JsonArray(1), ["num_sections"] = 1 }.ToJsonString());
        File.WriteAllText(Path.Combine(course, "section1", "index.md"), $"# {code}\n");
        return ReferenceImport.Measure(course, new DateOnly(2026, 9, 20));
    }

    /// <summary>Everything in <c>courses</c> but Plantoir's own folder, hidden names too.</summary>
    private static List<string> NamesIn(string courses) =>
        Directory.EnumerateFileSystemEntries(courses).Select(path => Path.GetFileName(path)).Where(name => name != ".internal")
                 .Order(StringComparer.Ordinal).ToList();

    private static IOException Win32(int code) => new("what Windows says", unchecked((int)0x80070000) | code);

    /// <summary>Stands where the copy writes: once something of that course is copied, the disk is full.</summary>
    private static IProgress<ReferenceImport.Progress> FillingTheDiskFor(string course) => new AtOnce(progress =>
    {
        if (progress.Course == course && progress.Copied > 0) throw Win32(112);
    });

    private sealed class AtOnce(Action<ReferenceImport.Progress> report) : IProgress<ReferenceImport.Progress>
    {
        public void Report(ReferenceImport.Progress value) => report(value);
    }

    /// <summary>The error a case's <c>windows</c> column describes.</summary>
    private static Exception Error(JsonObject given, string name)
    {
        if (given["inside"] is JsonObject inside) return new InvalidOperationException("wrapped", Error(inside, name));
        if (given["win32"] is { } code) return Win32(code.GetValue<int>());
        if (given["takingIn"] is { } takingIn)
        {
            return new UndoStepRefusedException(
                new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/" + Landed) { DiskIsFull = takingIn.ToString() == "diskIsFull" }, "refused")
            {
                TheListHadNoRoom = takingIn.ToString() == "listHadNoRoom",
            };
        }
        if (given["replacing"]?.ToString() is { } key)
        {
            string sentence = key switch
            {
                "couldNotReplace" => ReferenceReplaceWording.CouldNotReplace("ICS3U"),
                "couldNotBackUp" => ReferenceReplaceWording.CouldNotBackUp("ICS3U"),
                "aFileIsOpen" => ReferenceReplaceWording.AFileIsOpen("ICS3U"),
                _ => throw new InvalidOperationException($"{name}: {key}"),
            };
            return new ReferenceReplacer.NotReplaced(key, "ICS3U", sentence) { DiskIsFull = given["diskIsFull"]?.GetValue<bool>() ?? false };
        }
        throw new InvalidOperationException($"unknown error in: {name}");
    }
}

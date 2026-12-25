using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// A backup or archive zip read for Import Courses for Reference… (#823), from
/// <c>shared-rules.json → referenceCourses.importing.zips</c>: its names, its
/// size, and each of the contract's zips, made for real and opened.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReferenceZipSourceTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const int UnixLink = 0xA1FF << 16;
    private const long PlentyOfRoom = 100_000_000_000;
    private static readonly DateOnly Today = new(2026, 9, 20);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-zip-" + Guid.NewGuid().ToString("N")[..8]);

    private static JsonNode Zips => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["importing"]!["zips"]!;
    private string Courses => Path.Combine(_root, "wf", "courses");
    private string OpenedHere => Path.Combine(_root, "temporary");
    private string TrailPath => Path.Combine(_root, "trail.log");

    // ---- Initializer ---------------------------------------------------------------

    public ReferenceZipSourceTests()
    {
        Directory.CreateDirectory(Courses);
        Directory.CreateDirectory(OpenedHere);
        ReferenceStaging.ForgetEveryClaimForTesting();
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    private const string Settings = "{\"course_code\": \"ICS3U\", \"course_name\": \"Computer Science\", \"section_numbers\": [1], \"num_sections\": 1}";

    private string AZip(string name, Action<ZipArchive> fill)
    {
        string path = Path.Combine(_root, name + ".zip");
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        fill(zip);
        return path;
    }

    private static ZipArchiveEntry Put(ZipArchive zip, string name, string text)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
        return entry;
    }

    private static void PutACourse(ZipArchive zip, string folder = "ICS3U")
    {
        Put(zip, folder + "/course_config.json", Settings);
        Put(zip, folder + "/section1/index.md", "# Section 1\n");
    }

    /// <summary>The contract's zips, by the word each case names one with.</summary>
    private string Make(string kind)
    {
        if (kind == "notAZip")
        {
            string path = Path.Combine(_root, "notAZip.zip");
            File.WriteAllText(path, "not a zip");
            return path;
        }
        return AZip(kind, zip =>
        {
            switch (kind)
            {
                case "backupOfALiveCourse": PutACourse(zip); break;
                case "climbsOut": PutACourse(zip); Put(zip, "ICS3U/../../escaped.txt", "x"); break;
                case "holdsALink":
                case "holdsALinkFromAnotherSystem": PutACourse(zip); Put(zip, "ICS3U/link", "/etc").ExternalAttributes = UnixLink; break;
                case "twoFolders": PutACourse(zip); Put(zip, "Notes/September.md", "x"); break;
                case "folderWithoutSettings": Put(zip, "section1/index.md", "# Section 1\n"); break;
                case "twoCourses": PutACourse(zip); PutACourse(zip, "ICS4U"); break;
                case "unpacksFarLarger":
                    PutACourse(zip);
                    using (Stream zeros = zip.CreateEntry("ICS3U/zeros.bin").Open())
                    {
                        byte[] block = new byte[1_048_576];
                        for (int index = 0; index < 300; index++) zeros.Write(block);
                    }
                    break;
                case "carriesObsidianAddOns":
                    PutACourse(zip);
                    Put(zip, "ICS3U/.obsidian/plugins/stranger/main.js", "x");
                    Put(zip, "ICS3U/.obsidian/community-plugins.json", "[\"stranger\"]");
                    Put(zip, "ICS3U/.obsidian/snippets/wide.css", "x");
                    Put(zip, "ICS3U/.obsidian/appearance.json", "{}");
                    break;
                case "markerForAnUnlistedSection":
                    PutACourse(zip);
                    Put(zip, "ICS3U/.netlify_sites/section1.json", "{}");
                    Put(zip, "ICS3U/.netlify_sites/section7.json", "{}");
                    break;
                default: Assert.Fail("a zip this suite does not make: " + kind); break;
            }
        });
    }

    private ReferenceZipSource.Outcome Open(string zip, long free = PlentyOfRoom) => ReferenceZipSource.Open(zip, Courses, OpenedHere, _ => free);

    // ---- The checks ----------------------------------------------------------------

    [Fact]
    public void EveryCaseOfTheNamesAnswersAsTheContractSays()
    {
        JsonArray cases = Zips["namesCases"]!.AsArray();
        Assert.True(cases.Count >= 9);
        foreach (JsonNode? one in cases)
        {
            var names = one!["names"]!.AsArray().Select(name => name!.ToString()).ToList();
            Assert.True((bool)one["stayInside"]! == ReferenceZipSource.NamesStayInside(names), string.Join(", ", names));
        }
        Assert.False(ReferenceZipSource.NamesStayInside(["C:/escaped.txt"]));   // Windows' own absolute name
    }

    [Fact]
    public void EveryCaseOfTheSizeAnswersAsTheContractSays()
    {
        Assert.Equal((long)Zips["mostFiles"]!, ReferenceZipSource.MostFiles);
        Assert.Equal((long)Zips["mostBytes"]!, ReferenceZipSource.MostBytes);
        Assert.Equal((long)Zips["mostGrowth"]!, ReferenceZipSource.MostGrowth);
        Assert.Equal((long)Zips["growthAskedAbove"]!, ReferenceZipSource.GrowthAskedAbove);
        Assert.Equal((long)Zips["roomToSpare"]!, ReferenceZipSource.RoomToSpare);
        JsonArray cases = Zips["sizeCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        foreach (JsonNode? one in cases)
        {
            ReferenceZipSource.SizeTrouble? trouble = ReferenceZipSource.SizeTroubleOf((long)one!["files"]!, (long)one["uncompressed"]!,
                (long)one["compressed"]!, Room(one["freeWhereOpened"]), Room(one["freeWhereCopied"]), (bool)one["sameDisk"]!);
            string? said = trouble is null ? null : char.ToLowerInvariant(trouble.ToString()![0]) + trouble.ToString()![1..];
            Assert.True((string?)one["expect"] == said, $"{one["name"]}: {said}");
        }

        // null: the disk will not say (ruling 209.24O), as FreeBytes answers it.
        static long Room(JsonNode? free) => free is null ? ReferenceZipSource.RoomNotSaid : (long)free;
    }

    // ---- The zips ------------------------------------------------------------------

    [Fact]
    public void EveryZipOfTheContractIsOfferedOrRefusedInItsWords()
    {
        JsonArray cases = Zips["cases"]!.AsArray();
        Assert.True(cases.Count >= 11);
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString();
            string zip = Make(one["zip"]!.ToString());
            byte[] before = File.ReadAllBytes(zip);
            ReferenceZipSource.Outcome opened = Open(zip);
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(zip)), name + ": the zip was changed");
            if ((string)one["expect"]! == "refused")
            {
                string sentence = ReferenceImport.Wording[(string)one["said"]!].Replace("{zip}", Path.GetFileName(zip));
                Assert.True(sentence == opened.Refusal, $"{name}: {opened.Refusal}");
                Assert.Null(opened.CourseFolder);
                Assert.Empty(Directory.EnumerateFileSystemEntries(OpenedHere));
                Assert.Contains(sentence, File.ReadAllText(TrailPath), StringComparison.Ordinal);
                continue;
            }
            Assert.True(opened.Refusal is null, $"{name}: {opened.Refusal}");
            ImportAndCheck(one, opened, Path.GetFileName(zip));
            ReferenceZipSource.Remove(opened.OpenedInto);
            Assert.Empty(Directory.EnumerateFileSystemEntries(OpenedHere));
        }
    }

    /// <summary>#824: a course brought in from a backup never reaches the plans the live course still shares.</summary>
    [Fact]
    public void ACourseFromAZipLetsGoOfEveryYearsSharedPlans()
    {
        string zip = AZip("sharedPlans", made =>
        {
            PutACourse(made);
            foreach (string place in PlanMarkerChecks.Places) Put(made, "ICS3U/" + place, PlanMarkerChecks.Marker(Path.GetFileName(place)));
        });
        ReferenceZipSource.Outcome opened = Open(zip);
        Assert.True(opened.Refusal is null, opened.Refusal);
        (ReferenceImport.Source? source, string? refusal) = ReferenceImport.Resolve(opened.CourseFolder!, Path.GetDirectoryName(Courses), Today);
        Assert.True(refusal is null, refusal);
        var list = new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_root, "state-sharedPlans", "undo"), null);

        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses(
            [new ReferenceImport.Request(Assert.Single(source!.Courses), 2025)], Courses, [], [], "sharedPlans.zip", null, default, list));

        PlanMarkerChecks.AssertLetGo(Path.Combine(Courses, outcome.Made!.FolderName));
        ReferenceZipSource.Remove(opened.OpenedInto);
    }

    /// <summary>An offered zip is the one course, landing beside the live one, with what the case says left behind and kept.</summary>
    private void ImportAndCheck(JsonNode one, ReferenceZipSource.Outcome opened, string zipName)
    {
        string name = one["name"]!.ToString();
        string courses = Path.Combine(_root, "wf-" + one["zip"], "courses");
        Directory.CreateDirectory(Path.Combine(courses, "ICS3U"));
        (ReferenceImport.Source? source, string? refusal) = ReferenceImport.Resolve(opened.CourseFolder!, Path.GetDirectoryName(courses), Today);
        Assert.True(refusal is null, $"{name}: {refusal}");
        ReferenceImport.FoundCourse found = Assert.Single(source!.Courses);
        Assert.Equal((string)one["courseCode"]!, found.CourseCode);
        Assert.Contains(found.FolderName, source.TickedWhenOpened);
        var list = new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_root, "state-" + one["zip"], "undo"), null);
        ReferenceImport.Outcome outcome = Assert.Single(ReferenceImport.ImportCourses([new ReferenceImport.Request(found, 2025)], courses,
            ["ICS3U"], [], zipName, null, default, list));
        string made = Path.Combine(courses, outcome.Made!.FolderName);
        Assert.Equal("ICS3U-2025", outcome.Made.FolderName);
        Assert.Contains(zipName, File.ReadAllText(TrailPath), StringComparison.Ordinal);
        foreach (string key in new[] { "addOnsLeftBehind", "markersGone" })
        {
            foreach (JsonNode? gone in one[key]?.AsArray() ?? new JsonArray())
                Assert.False(Path.Exists(Path.Combine(made, gone!.ToString())), $"{name}: {gone} came in");
        }
        foreach (JsonNode? kept in one["kept"]?.AsArray() ?? new JsonArray())
            Assert.True(File.Exists(Path.Combine(made, kept!.ToString())), $"{name}: {kept} did not come");
    }

    [Fact]
    public void AZipWithNothingInItHoldsNoCourseAndOneWithNoRoomSaysSo()
    {
        string empty = AZip("empty", _ => { });
        Assert.Equal(ReferenceImport.ZipHoldsNoCourse("empty.zip"), Open(empty).Refusal);
        string course = Make("backupOfALiveCourse");
        string? refusal = Open(course, free: 1_000).Refusal;
        Assert.Equal(ReferenceImport.ZipNeedsMoreRoom(Path.GetFileName(course)), refusal);
        Assert.DoesNotContain("{", refusal!);
    }

    [Fact]
    public void WhatFindersCompressAddsIsNotCounted()
    {
        string zip = AZip("compressed", archive =>
        {
            PutACourse(archive);
            Put(archive, "__MACOSX/ICS3U/._course_config.json", "x");
            Put(archive, ".DS_Store", "x");
        });
        ReferenceZipSource.Outcome opened = Open(zip);
        Assert.Equal("ICS3U", Path.GetFileName(opened.CourseFolder));
        ReferenceZipSource.Remove(opened.OpenedInto);
    }

    /// <summary>Cancel while the zip is being opened: nothing is left, nothing is said, no trail line.</summary>
    [Fact]
    public void AStopWhileAZipIsOpenedRemovesWhatWasUnpackedAndSaysNothing()
    {
        string zip = Make("backupOfALiveCourse");
        using var stop = new CancellationTokenSource();
        // The room is asked before anything is unpacked: the stop lands there,
        // and is seen before the first file.
        ReferenceZipSource.Outcome opened = ReferenceZipSource.Open(zip, Courses, OpenedHere, _ => { stop.Cancel(); return PlentyOfRoom; }, stop.Token);
        Assert.True(opened.WasStopped);
        Assert.Null(opened.Refusal);
        Assert.Null(opened.CourseFolder);
        Assert.Empty(Directory.EnumerateFileSystemEntries(OpenedHere));
        Assert.False(File.Exists(TrailPath));
    }

    /// <summary>What a quit left is removed at the next start; a folder an import is still reading is not.</summary>
    [Fact]
    public void TheSweepRemovesWhatAQuitLeftAndLeavesAFolderInUse()
    {
        ReferenceZipSource.Outcome opened = Open(Make("backupOfALiveCourse"));
        string left = Path.Combine(OpenedHere, ReferenceZipSource.OpenedFolderPrefix + "left-by-a-quit");
        Directory.CreateDirectory(Path.Combine(left, "ICS3U"));
        File.WriteAllText(Path.Combine(left, "ICS3U", "course_config.json"), Settings);
        string teachers = Path.Combine(OpenedHere, "Notes");
        Directory.CreateDirectory(teachers);

        Assert.Equal(1, ReferenceZipSource.SweepLeftovers(OpenedHere));

        Assert.False(Directory.Exists(left));
        Assert.True(Directory.Exists(teachers));
        Assert.True(File.Exists(Path.Combine(opened.CourseFolder!, "course_config.json")), "the sweep took a folder in use");
        ReferenceZipSource.Remove(opened.OpenedInto);
        Assert.Equal(teachers, Assert.Single(Directory.GetFileSystemEntries(OpenedHere)));
    }

    [Fact]
    public void AnUnpackedPageKeepsItsDateAndSizesPastANumberAreFarTooLarge()
    {
        var september = new DateTimeOffset(2024, 9, 10, 9, 0, 0, TimeSpan.Zero);
        string zip = AZip("dated", archive =>
        {
            Put(archive, "ICS3U/course_config.json", Settings);
            ZipArchiveEntry page = archive.CreateEntry("ICS3U/section1/index.md");
            page.LastWriteTime = september;
            using var writer = new StreamWriter(page.Open());
            writer.Write("# Section 1\n");
        });
        ReferenceZipSource.Outcome opened = Open(zip);
        Assert.Equal(september.DateTime, File.GetLastWriteTime(Path.Combine(opened.CourseFolder!, "section1", "index.md")));
        ReferenceZipSource.Remove(opened.OpenedInto);

        Assert.Equal(long.MaxValue, ReferenceZipSource.Total([long.MaxValue, 5]));
        Assert.Equal(12, ReferenceZipSource.Total([5, 7]));
    }

    [Fact]
    public void OnlyAFolderAZipWasOpenedIntoIsEverRemoved()
    {
        ReferenceZipSource.Remove(Courses);
        ReferenceZipSource.Remove(null);
        Assert.True(Directory.Exists(Courses));
    }
}

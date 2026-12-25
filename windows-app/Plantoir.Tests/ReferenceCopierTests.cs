using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Keep a Copy for Reference… on disk (#241, mac #206 branch A; #287's
/// failure line; #298's add-ons). Mirrors the mac's ReferenceCopierTests by
/// name where one exists. Everything happens under a temp folder, and every
/// lock is removed in <see cref="Dispose"/>.
/// </summary>
[Collection(ReferenceDiskCollection.Name)]
public class ReferenceCopierTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-keep-a-copy").FullName;

    public ReferenceCopierTests() => ReferenceStaging.ForgetEveryClaimForTesting();

    public void Dispose()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ReferenceFixtures.Remove(_root);
    }

    private string Courses => Path.Combine(_root, "courses");

    private Course LiveCourse(string code = "ICS3U")
    {
        string folder = Path.Combine(Courses, code);
        Directory.CreateDirectory(Path.Combine(folder, "Concepts"));
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        Directory.CreateDirectory(Path.Combine(folder, ".netlify_sites"));
        Directory.CreateDirectory(Path.Combine(folder, ".obsidian"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"), JObject.Parse("""
            {"course_code":"CODE","course_name":"Computer Science","section_numbers":[1,2],"num_sections":2,
             "deploy_target":"netlify","custom_domains":{"sections":{"section1":{"netlify":"cs.example.org"}}}}
            """.Replace("CODE", code)).ToString());
        File.WriteAllText(Path.Combine(folder, "course_config.backup.json"), "{}");
        File.WriteAllText(Path.Combine(folder, "Concepts", "Loops.md"), "---\npublishForSection1: true\n---\n# Loops\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(folder, ".netlify_sites", "section1.json"), """{"site_id":"abc"}""");
        File.WriteAllText(Path.Combine(folder, ".obsidian", "app.json"), """{"showLineNumber": true}""");
        return new Course(code, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
    }

    [Fact]
    public void TheCopyIsAFrozenReferenceCourseAndTheLiveOneIsUntouched()
    {
        var live = LiveCourse();
        var before = ReferenceFixtures.Manifest(live.DirectoryPath);
        long mark = ReferenceFixtures.TrailMark();

        var made = ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.Equal(new ReferenceCopier.Made("ICS3U-2025", "ICS3U", 2025, 2), made);
        Assert.Equal(before, ReferenceFixtures.Manifest(live.DirectoryPath));
        string copy = Path.Combine(Courses, "ICS3U-2025");
        var config = CourseConfiguration.Load(Path.Combine(copy, "course_config.json"));
        Assert.True(config.KeptForReference);
        Assert.Equal("ICS3U", config.CourseCode);
        Assert.Equal("local_folder", config.DeployTarget);
        Assert.Null(config.Values["custom_domains"]);
        Assert.False(File.Exists(Path.Combine(copy, ".netlify_sites", "section1.json")));
        Assert.Single(Directory.GetFiles(Path.Combine(copy, ".netlify_sites"), "section1.previous-*.json"));
        Assert.False(File.Exists(Path.Combine(copy, "course_config.backup.json")));
        Assert.True(ReferenceLock.IsLocked(Path.Combine(copy, "Concepts", "Loops.md")));
        Assert.False(ReferenceLock.IsLocked(Path.Combine(copy, "course_config.json")));
        var app = JObject.Parse(File.ReadAllText(Path.Combine(copy, ".obsidian", "app.json")));
        Assert.Equal("preview", (string?)app["defaultViewMode"]);
        Assert.True((bool)app["showLineNumber"]!);
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025"))));

        var trail = ReferenceFixtures.TrailSince(mark);
        Assert.Contains(trail, line => line.EndsWith("kept a copy of ICS3U for reference as ICS3U-2025 — shown as ICS3U, 2025–26, 2 sections"));
        Assert.DoesNotContain(trail, line => line.Contains("could not keep a copy"));
    }

    /// <summary>The name chosen for the live section's next website (#915) stays with it and is not in the copy. MUST FAIL with the file copied.</summary>
    [Fact]
    public void ANameWaitingForTheNextWebsiteIsNotInTheCopy()
    {
        var live = LiveCourse();
        string sites = Path.Combine(live.DirectoryPath, ".cloudflare_sites");
        Directory.CreateDirectory(sites);
        File.WriteAllText(Path.Combine(sites, "section1.address.json"), """{"name": "ics3u-s1-2026-lastname-fall", "word": "fall"}""");

        ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.True(File.Exists(Path.Combine(sites, "section1.address.json")));
        Assert.False(File.Exists(Path.Combine(Courses, "ICS3U-2025", ".cloudflare_sites", "section1.address.json")));
    }

    /// <summary>#824: a copy never reaches this year's shared unit plans, and the live course still does (the mac's testAReferenceCopyMovesEveryYearsMarkerAside).</summary>
    [Fact]
    public void ACopyLetsGoOfEveryYearsSharedPlans()
    {
        var live = LiveCourse();
        PlanMarkerChecks.Share(live.DirectoryPath);
        var before = ReferenceFixtures.Manifest(live.DirectoryPath);
        Assert.Equal(2, PlanSharing.Markers(live.DirectoryPath).Count);

        ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        PlanMarkerChecks.AssertLetGo(Path.Combine(Courses, "ICS3U-2025"));
        Assert.Equal(before, ReferenceFixtures.Manifest(live.DirectoryPath));
        Assert.Equal(2, PlanSharing.Markers(live.DirectoryPath).Count);
    }

    /// <summary>The kept names, exactly, at a moment that is given: one moment for the sections and the plans.</summary>
    [Fact]
    public void TheMarkersAreKeptUnderTheMomentGiven()
    {
        var live = LiveCourse();
        PlanMarkerChecks.Share(live.DirectoryPath);

        ReferenceCopier.ReleaseSiteMarkers(live.DirectoryPath, new DateTime(2025, 9, 1, 8, 0, 0));

        Assert.Equal(new[]
        {
            "plans-2024.previous-2025-06-30_090000.json", "plans-2025.previous-2025-09-01_080000.json",
            "plans-2026.previous-2025-09-01_080000.json", "section1.previous-2025-09-01_080000.json",
        }, PlanMarkerChecks.Names(live.DirectoryPath));
        Assert.Equal("section1.previous-2025-09-01_080000.json",
            Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(live.DirectoryPath, ".netlify_sites")))));
    }

    /// <summary>A plans' marker another program holds for a moment is asked for again; one that stays held stops the course being made, as a section's does.</summary>
    [Fact]
    public void AHeldPlansMarkerIsAskedForAgainAndNeverLeftBehind()
    {
        var live = LiveCourse();
        PlanMarkerChecks.Share(live.DirectoryPath);
        string marker = PlanSharing.MarkerPath(live.DirectoryPath, 2026);
        using (var held = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (HeldFiles.PausingWith(_ => { }))
            Assert.Throws<IOException>(() => PlanSharing.ReleasePlanMarkers(live.DirectoryPath, "2025-09-01_080000"));
        Assert.True(File.Exists(marker));

        var holder = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read);
        using (HeldFiles.PausingWith(_ => holder.Dispose()))
            PlanSharing.ReleasePlanMarkers(live.DirectoryPath, "2025-09-01_080000");
        Assert.Empty(PlanSharing.Markers(live.DirectoryPath));
        Assert.True(File.Exists(Path.Combine(live.DirectoryPath, ".cloudflare_sites", "plans-2026.previous-2025-09-01_080000.json")));
    }

    [Fact]
    public void AFolderNameAlreadyTakenIsRefusedBeforeAnythingIsWritten()
    {
        var live = LiveCourse();
        Directory.CreateDirectory(Path.Combine(Courses, "ICS3U-2025"));
        long mark = ReferenceFixtures.TrailMark();
        var refused = Assert.Throws<ReferenceCopier.NotMade>(() => ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses));
        Assert.Equal(ReferenceCourse.FolderAlreadyThere("ICS3U-2025"), refused.Message);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(Courses, "ICS3U-2025")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025"))));
        var line = Assert.Single(ReferenceFixtures.TrailSince(mark), l => l.Contains("could not keep a copy"));
        Assert.EndsWith("could not keep a copy of ICS3U for reference as ICS3U-2025 — " + refused.Message, line);
    }

    /// <summary>
    /// A copy that fails part way leaves NOTHING behind — not a staging folder,
    /// not a lease — and writes the failure line once, with the full prefix.
    /// The failure here is a page another program holds open exclusively.
    /// </summary>
    [Fact]
    public void AFailedCopyLeavesNothingBehind()
    {
        var live = LiveCourse();
        string held = Path.Combine(live.DirectoryPath, "Concepts", "Held open.md");
        File.WriteAllText(held, "x");
        long mark = ReferenceFixtures.TrailMark();
        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<ReferenceCopier.NotMade>(() => ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses));
        }
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U-2025")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025"))));
        Assert.Empty(Directory.Exists(ReferenceStaging.ActivityDirectory(Courses))
            ? Directory.GetFiles(ReferenceStaging.ActivityDirectory(Courses), "*.lease") : Array.Empty<string>());
        var failures = ReferenceFixtures.TrailSince(mark).Where(l => l.Contains("could not keep a copy")).ToList();
        var line = Assert.Single(failures);
        Assert.Contains("could not keep a copy of ICS3U for reference as ICS3U-2025 — The copy could not be made: ", line);
        Assert.DoesNotContain(ReferenceFixtures.TrailSince(mark), l => l.Contains("kept a copy of"));
    }

    /// <summary>
    /// #912 night-5w (rulings round 3 and pm round 3): a name another window
    /// or copy of Plantoir is making lands under the next free name the
    /// Finder's way, "ICS3U-2025 2"; the copy's code stays "ICS3U"; nothing is
    /// said; the other window's half-made copy is left alone.
    /// </summary>
    [Fact]
    public void ACopyUnderANameAnotherWindowIsMakingLandsAsTheNextName()
    {
        var live = LiveCourse();
        Directory.CreateDirectory(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025")));
        File.WriteAllText(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025"), "half.md"), "being made");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2025");
        long mark = ReferenceFixtures.TrailMark();

        var made = ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.Equal(new ReferenceCopier.Made("ICS3U-2025 2", "ICS3U", 2025, 2), made);
        var config = CourseConfiguration.Load(Path.Combine(Courses, "ICS3U-2025 2", "course_config.json"));
        Assert.Equal("ICS3U", config.CourseCode);
        Assert.True(config.KeptForReference);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U-2025")));
        Assert.True(File.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025"), "half.md")));
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U-2025 2"))));
        var trail = ReferenceFixtures.TrailSince(mark);
        Assert.Contains(trail, line => line.EndsWith("kept a copy of ICS3U for reference as ICS3U-2025 2 — shown as ICS3U, 2025–26, 2 sections"));
        Assert.DoesNotContain(trail, line => line.Contains("could not keep a copy"));
    }

    /// <summary>Both "ICS3U-2025" and "ICS3U-2025 2" being made elsewhere: the copy lands as "ICS3U-2025 3".</summary>
    [Fact]
    public void ACopyWhoseFirstTwoNamesAreBeingMadeLandsAsTheThird()
    {
        var live = LiveCourse();
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2025");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2025 2");

        var made = ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.Equal("ICS3U-2025 3", made.FolderName);
        Assert.Equal("ICS3U", CourseConfiguration.Load(Path.Combine(Courses, "ICS3U-2025 3", "course_config.json")).CourseCode);
    }

    /// <summary>A next name that is already a folder (in any case) is passed over, as the Finder does.</summary>
    [Fact]
    public void TheNextNamePassesOverAFolderAlreadyThere()
    {
        var live = LiveCourse();
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2025");
        Directory.CreateDirectory(Path.Combine(Courses, "ics3u-2025 2"));

        var made = ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.Equal("ICS3U-2025 3", made.FolderName);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(Courses, "ics3u-2025 2")));
    }

    /// <summary>No clash: the copy lands under the name typed (the guard on the rule above).</summary>
    [Fact]
    public void ACopyWithNoClashLandsAsTyped()
    {
        var live = LiveCourse();
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2024");

        var made = ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, Courses);

        Assert.Equal("ICS3U-2025", made.FolderName);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U-2025 2")));
    }

    [Fact]
    public void ACopyOfACopyOfAReferenceCourseArrivesClearedThenLocked()
    {
        // Keep a Copy is never OFFERED on a reference course; this is the
        // import's shape (a source that is itself locked and read-only): the
        // copy must be cleared before its markers can be renamed.
        var live = LiveCourse();
        File.SetAttributes(Path.Combine(live.DirectoryPath, ".netlify_sites", "section1.json"), FileAttributes.ReadOnly);
        ReferenceLock.Lock(live.DirectoryPath);
        try
        {
            var made = ReferenceCopier.KeepACopy(live, "ICS3U-2024", 2024, Courses);
            Assert.Equal("ICS3U-2024", made.FolderName);
            Assert.Single(Directory.GetFiles(Path.Combine(Courses, "ICS3U-2024", ".netlify_sites"), "section1.previous-*.json"));
        }
        finally { ReferenceLock.Clear(live.DirectoryPath); }
    }

    /// <summary><c>referenceCourses.obsidianAddOns.cases</c>, through Keep a Copy (the import runs them too).</summary>
    [Fact]
    public void EveryAddOnCaseThroughKeepACopy()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["obsidianAddOns"]!["cases"]!.AsArray();
        int ran = 0;
        foreach (var c in cases)
        {
            string caseRoot = Path.Combine(_root, $"case{ran}");
            ReferenceFixtures.Build(caseRoot, c!["tree"]!.AsArray());
            var before = ReferenceFixtures.Manifest(caseRoot);
            string courseDir = Path.Combine(caseRoot, c["course"]!.ToString().Replace('/', '\\'));
            var course = new Course(Path.GetFileName(courseDir), courseDir, CourseConfiguration.Load(Path.Combine(courseDir, "course_config.json")));
            string into = Path.Combine(_root, $"into{ran}", "courses");
            Directory.CreateDirectory(into);
            var found = ObsidianAddOns.FoundIn(courseDir);
            var made = ReferenceCopier.KeepACopy(course, course.Code + "-REF", null, into);
            AddOnCaseChecks.Assert(c, Path.Combine(into, made.FolderName), courseDir, found);
            Xunit.Assert.Equal(before, ReferenceFixtures.Manifest(caseRoot));
            ran++;
        }
        Xunit.Assert.True(ran >= 9, $"only {ran} add-on cases ran");
    }

    [Fact]
    public void TheSnapshotAndAddOnSentencesAreSaidOnlyWhenTrue()
    {
        var live = LiveCourse();
        Assert.True(ObsidianAddOns.FoundIn(live.DirectoryPath).IsEmpty);
        Directory.CreateDirectory(Path.Combine(live.DirectoryPath, ".obsidian", "plugins", "digitalgarden"));
        var found = ObsidianAddOns.FoundIn(live.DirectoryPath);
        Assert.False(found.IsEmpty);
        Assert.Equal("; 1 Obsidian add-on left behind (digitalgarden)", ObsidianAddOns.TrailClause(found));
    }

    /// <summary>
    /// #581: Plantoir's own add-ons say nothing on the sheet, and the trail
    /// still names them in the contract's words
    /// (<c>obsidianAddOnsForFigures.referenceCopies.rule</c>).
    /// </summary>
    [Fact]
    public void PlantoirsOwnAddOnsAreNamedOnTheTrailOnly()
    {
        var live = LiveCourse();
        string folder = Path.Combine(live.DirectoryPath, ".obsidian", "plugins", "obsidian-tikzjax");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText("0.5.2"));
        var found = ObsidianAddOns.FoundIn(live.DirectoryPath);
        Assert.True(found.IsEmpty);
        string rule = ContractLoader.LoadJson("shared-rules.json")["obsidianAddOnsForFigures"]!["referenceCopies"]!["rule"]!.ToString();
        string clause = ObsidianAddOns.TrailClause(found);
        Assert.StartsWith("; ", clause);
        Assert.Contains("\"" + clause[2..] + "\"", rule);
    }
}

/// <summary>A course that shares its unit plans, and the check every way of making a reference course makes of what it made (#824).</summary>
internal static class PlanMarkerChecks
{
    /// <summary>Two years shared, a section published, and a year an earlier copy already let go of; each file holds its own name.</summary>
    private static readonly string[] Shared =
        { "plans-2024.previous-2025-06-30_090000.json", "plans-2025.json", "plans-2026.json", "section1.json" };

    /// <summary>Shares still to be put back, the live course's alone (#1181): in no copy.</summary>
    private static readonly string[] Waiting = { "plans-2025.before-kept", "plans-2026.before" };

    public static string Marker(string name) => "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\", \"name\": \"" + name + "\"}";

    /// <summary>The files, by the place each has in a course.</summary>
    public static IEnumerable<string> Places => Shared.Concat(Waiting).Select(name => ".cloudflare_sites/" + name);

    public static void Share(string course)
    {
        string folder = Directory.CreateDirectory(Path.Combine(course, ".cloudflare_sites")).FullName;
        foreach (string name in Shared.Concat(Waiting)) File.WriteAllText(Path.Combine(folder, name), Marker(name));
    }

    public static string[] Names(string course) =>
        Directory.GetFiles(Path.Combine(course, ".cloudflare_sites")).Select(file => Path.GetFileName(file)).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    public static void AssertLetGo(string made)
    {
        string[] names = Names(made);
        Assert.Equal(4, names.Length);
        Assert.Equal(Shared[0], names[0]);
        Assert.Matches(@"^plans-2025\.previous-\d{4}-\d{2}-\d{2}_\d{6}\.json\z", names[1]);
        Assert.Matches(@"^plans-2026\.previous-\d{4}-\d{2}-\d{2}_\d{6}\.json\z", names[2]);
        Assert.Matches(@"^section1\.previous-\d{4}-\d{2}-\d{2}_\d{6}\.json\z", names[3]);
        for (int index = 0; index < names.Length; index++)
            Assert.Equal(Marker(Shared[index]), File.ReadAllText(Path.Combine(made, ".cloudflare_sites", names[index])));
        Assert.Empty(PlanSharing.Markers(made));
    }
}

/// <summary>The checks every add-on case makes of a made course, whichever route made it.</summary>
internal static class AddOnCaseChecks
{
    public static void Assert(JsonNode c, string made, string source, ObsidianAddOns.Found found)
    {
        string name = c["name"]!.ToString();
        foreach (var absent in c["expectAbsent"]!.AsArray())
        {
            string path = Path.Combine(made, absent!.ToString().Replace('/', '\\'));
            Xunit.Assert.False(File.Exists(path) || Directory.Exists(path), $"{name}: {absent} came across");
        }
        foreach (var same in c["expectUnchanged"]!.AsArray())
        {
            string relative = same!.ToString().Replace('/', '\\');
            Xunit.Assert.True(File.Exists(Path.Combine(made, relative)), $"{name}: {same} did not come across");
            Xunit.Assert.Equal(File.ReadAllBytes(Path.Combine(source, relative)), File.ReadAllBytes(Path.Combine(made, relative)));
        }
        foreach (var notALink in c["expectNotALink"]?.AsArray() ?? new JsonArray())
        {
            string path = Path.Combine(made, notALink!.ToString().Replace('/', '\\'));
            Xunit.Assert.False(Directory.Exists(path) && new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint), $"{name}: {notALink} is a link");
        }
        var expected = c["expectFound"]!;
        Xunit.Assert.Equal(expected["addOnNames"]!.AsArray().Select(n => n!.ToString()).ToList(), found.AddOnNames.ToList());
        // #581 (the mac's #495): Plantoir's own add-ons are kept apart by their
        // marker; a case written before them has no key, which means none.
        Xunit.Assert.Equal((expected["plantoirAddOnNames"]?.AsArray() ?? new JsonArray()).Select(n => n!.ToString()).ToList(),
                           found.PlantoirAddOnNames.ToList());
        Xunit.Assert.Equal(expected["addOnsFolderIsALink"]!.GetValue<bool>(), found.AddOnsFolderIsALink);
        Xunit.Assert.Equal(expected["settingsFolderIsALink"]!.GetValue<bool>(), found.SettingsFolderIsALink);
        Xunit.Assert.Equal(expected["publishSiteIsSet"]!.GetValue<bool>(), found.PublishSiteIsSet);
        Xunit.Assert.True(c["expectSaid"]!.GetValue<bool>() == !found.IsEmpty, $"{name}: said is {!found.IsEmpty}");
    }
}

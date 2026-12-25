using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// "Keep this course for reference" (#823; the mac's #572,
/// <c>shared-rules.json → referenceCourses.creating</c>): it makes exactly
/// what Keep a Copy makes, on the shelf in the chosen year, or leaves nothing
/// behind. The setup launcher is a stand-in script, as in
/// <see cref="UndoNewCourseStepTests"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReferenceCreationTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-reference-creation").FullName;

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Creating => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["creating"]!;

    private string Workspace => Path.Combine(_root, "work");
    private string Courses => Path.Combine(Workspace, "courses");
    private string ListFolder => Path.Combine(_root, "list");
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private string SeenBySetup => Path.Combine(_root, "seen.txt");
    private string LiveCourse => Path.Combine(Courses, "ICS3U");
    private string Landed => Path.Combine(Courses, "ICS3U-2026");

    // ---- Initializer -----------------------------------------------------------------

    public ReferenceCreationTests()
    {
        Directory.CreateDirectory(Path.Combine(LiveCourse, "section1"));
        File.WriteAllText(Path.Combine(LiveCourse, "section1", "index.md"), "# Mine\n");
        File.WriteAllText(Path.Combine(LiveCourse, "course_config.json"), "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"num_sections\": 1}");
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceFixtures.Remove(_root);
    }

    private static string Quoted(string path) => "'" + path.Replace("'", "''") + "'";

    /// <summary>A stand-in setup.ps1: records its arguments, fills the staged folder it was named, says the pages are in when asked, waits when asked, and exits.</summary>
    private void Setup(int exitCode, bool withPages = true, bool waits = false)
    {
        string body =
            "$i = [array]::IndexOf($args, '--reference-staging-folder')\n" +
            "$staged = ''\n" +
            $"if ($i -ge 0) {{ $staged = Join-Path {Quoted(Courses)} $args[$i + 1] }}\n" +
            "$settings = ''\n" +
            "if ($staged -ne '') {\n" +
            "  $settings = (Get-Content -Raw -LiteralPath (Join-Path $staged 'course_config.json')) -replace '\\s', ''\n" +
            "  New-Item -ItemType Directory -Force -Path (Join-Path $staged 'section1'), (Join-Path $staged 'Concepts') | Out-Null\n" +
            "  Set-Content -LiteralPath (Join-Path $staged 'section1\\index.md') -Value '# Section 1'\n" +
            (withPages ? "  Set-Content -LiteralPath (Join-Path $staged 'Concepts\\Loops.md') -Value 'A loop repeats work.'\n" : "") +
            "}\n" +
            $"Set-Content -LiteralPath {Quoted(SeenBySetup)} -Value (($args -join '|') + ' ' + $settings)\n" +
            (withPages ? $"Write-Host '{ReferenceCreation.PagesInstalledMarker}'\n" : "") +
            (waits ? "Start-Sleep -Seconds 120\n" : "") +
            $"exit {exitCode}\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
    }

    private UndoForThisProcess List() => new(ListFolder, null);

    private NewCourseCreator Creator() => new(new ScriptRunner(new SynchronizationContext())) { Undo = List() };

    private static JObject Configuration() => new()
    {
        ["course_code"] = "ICS3U",
        ["course_name"] = "Introduction to Computer Science",
        ["num_sections"] = 1,
        ["section_numbers"] = new JArray(1),
        ["prepopulate_example_content"] = false,
        ["use_skeleton"] = true,
        ["deploy_target"] = "cloudflare_pages",
        ["additional_deploy_targets"] = new JArray(new JObject { ["target"] = "netlify" }),
        ["custom_domains"] = new JObject { ["sections"] = new JObject { ["section1"] = "ics.example.org" } },
    };

    private Task Create(NewCourseCreator creator, params ReferenceCourse.Shelved[] shelved) =>
        creator.CreateReferenceCourse(Configuration(), 2026, Workspace,
            Directory.GetDirectories(Courses).Select(folder => Path.GetFileName(folder)!).ToList(), shelved);

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    private void AssertNothingWasLeftBehind(string folderName = "ICS3U-2026")
    {
        Assert.False(Directory.Exists(Path.Combine(Courses, ReferenceStaging.StagingName(folderName))));
        var claim = ReferenceStaging.TryClaim(Courses, folderName, refusalSentence: "taken");
        Assert.Equal(ReferenceStaging.Outcome.Claimed, claim.Outcome);
        ReferenceStaging.Remove(Path.Combine(Courses, ReferenceStaging.StagingName(folderName)));
        ReferenceStaging.GiveBack(Courses, folderName);
    }

    // ---- What the wizard asks --------------------------------------------------------

    [Fact]
    public void EveryCaseOfWhenItIsOfferedAnswersAsTheContractSays()
    {
        JsonArray cases = Creating["whenOffered"]!["cases"]!.AsArray();
        Assert.Equal(8, cases.Count);
        foreach (JsonNode? row in cases)
        {
            ReferenceChoice answer = ReferenceCreation.Offered((string)row!["code"]!, (bool)row["hasReadyMadePages"]!, (bool)row["isClub"]!,
                (bool)row["takenByACourseHere"]!, (bool)row["keepsForReference"]!, (bool)row["cameForReference"]!);
            string name = answer.ToString();
            Assert.True((string)row["expect"]! == char.ToLowerInvariant(name[0]) + name[1..], $"{row.ToJsonString()} answered {name}");
        }
    }

    [Fact]
    public void EveryCaseOfTheCodeCheckAnswersAsTheContractSays()
    {
        JsonArray cases = Creating["codeCheck"]!["cases"]!.AsArray();
        Assert.Equal(7, cases.Count);
        foreach (JsonNode? row in cases)
        {
            string typed = (string)row!["typed"]!;
            string code = CourseCodeValidator.Normalize(typed);
            int? year = (int?)row["schoolYear"];
            List<string> existing = row["existingFolderNames"]!.AsArray().Select(name => (string)name!).ToList();
            List<ReferenceCourse.Shelved> shelved = row["shelved"]!.AsArray()
                .Select(one => new ReferenceCourse.Shelved((string)one!["displayCode"]!, (int?)one["schoolYear"], (string)one["folderName"]!)).ToList();

            string? problem = ReferenceCreation.CourseCodeProblem(typed, existing, (bool)row["keepsForReference"]!);

            string? expected = (string?)row["expect"] switch
            {
                null => null,
                "alreadyTaken" => CourseCodeValidator.AlreadyExists(code),
                // The code rule's own sentence for a code with nothing else against it.
                "keptForPlantoir" or "charactersThatAreNotAllowed" =>
                    CourseCodeValidator.Problem(typed, Array.Empty<string>()) ?? "the code rule no longer refuses this code",
                var unknown => throw new Xunit.Sdk.XunitException($"a new answer in the contract: {unknown}"),
            };
            Assert.Equal(expected, problem);
            // Nothing is said of a name that is taken; it is asked about once Create Reference Course is pressed (#1002).
            Assert.Equal((bool?)row["asks"] ?? false,
                (bool)row["keepsForReference"]! && ReferenceCourse.NameTaken(typed, ReferenceCreation.PlaceFor(year, null), shelved) is not null);
            if ((string?)row["folderName"] is { } folder)
                Assert.Equal(folder, ReferenceCourse.ProposedFolderName(typed, year, existing));
        }
    }

    [Fact]
    public void OnlyACourseOfThatCodeMakesTheCodeTaken()
    {
        Assert.True(ReferenceCreation.IsTakenByACourseHere(" ics3u ", new[] { "ICS3U" }));
        Assert.False(ReferenceCreation.IsTakenByACourseHere("ICS3U", new[] { "ICS3U-2026" }));
        Assert.False(ReferenceCreation.IsTakenByACourseHere("ICS 3U!", new[] { "ICS3U" }));
        Assert.False(ReferenceCreation.IsTakenByACourseHere("", new[] { "ICS3U" }));
    }

    [Fact]
    public void EverySentenceIsTheContracts()
    {
        var contract = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in Creating["wording"]!.AsObject())
            if (key is not ("rule" or "machineryCheck")) contract[key] = (string)value!;
        Assert.Equal(contract, new SortedDictionary<string, string>(ReferenceCreation.Wording.ToDictionary(), StringComparer.Ordinal));
    }

    [Fact]
    public void TheSettingsAreMarkedFiledAndNeutralisedBeforeSetupRuns()
    {
        JObject written = ReferenceCreation.SettingsFor(Configuration(), 2026).Values;
        foreach (var (key, value) in Creating["settingsWritten"]!["expectKeys"]!.AsObject())
            Assert.True(JToken.DeepEquals(JToken.Parse(value!.ToJsonString()), written[key]), $"{key} is {written[key]}");
        foreach (JsonNode? key in Creating["settingsWritten"]!["absentKeys"]!.AsArray())
            Assert.False(written.ContainsKey((string)key!), (string)key!);
        Assert.False(ReferenceCreation.SettingsFor(Configuration(), null).Values.ContainsKey("reference_school_year"));
    }

    // ---- The act ---------------------------------------------------------------------

    [Theory]
    [InlineData("setup finished with the ready-made pages")]
    [InlineData("setup failed")]
    [InlineData("setup finished without the ready-made pages")]
    [InlineData("the teacher pressed Cancel")]
    public async Task EachWayTheActEndsIsTheContracts(string name)
    {
        JsonNode row = Creating["sequence"]!["cases"]!.AsArray().Single(one => (string)one!["name"]! == name)!;
        string how = (string)row["setup"]!;
        Setup(how == "failed" ? 1 : 0, withPages: how != "succeededWithoutPages", waits: how == "stopped");
        SortedDictionary<string, string> liveBefore = ReferenceFixtures.Manifest(LiveCourse);
        var creator = Creator();

        Task making = Create(creator);
        if (how == "stopped")
        {
            // Stopped once setup is really at work in the hidden folder.
            Assert.True(SpinWait.SpinUntil(() => File.Exists(SeenBySetup) || making.IsCompleted, TimeSpan.FromSeconds(60)));
            creator.Runner.StopByUser();
        }
        await making;

        bool onTheShelf = (bool)row["expect"]!["onTheShelf"]!;
        Assert.Equal(onTheShelf, Directory.Exists(Landed));
        Assert.Equal(onTheShelf ? "ICS3U-2026" : null, creator.MadeReferenceFolderName);
        if (onTheShelf)
        {
            Assert.True(ReferenceLock.IsLocked(Path.Combine(Landed, "Concepts", "Loops.md")));
            Assert.Contains("\"defaultViewMode\": \"preview\"", File.ReadAllText(Path.Combine(Landed, ".obsidian", "app.json")), StringComparison.Ordinal);
        }
        string? said = (string?)row["expect"]!["said"];
        Assert.Equal(said is null ? null : ReferenceCreation.Say(said, "ICS3U"), creator.PreparationProblem);
        Assert.Contains(onTheShelf
                ? "created ICS3U for reference as ICS3U-2026 — 2026–27, 1 section, from the ready-made pages written for it"
                : $"could not create ICS3U for reference as ICS3U-2026 — {creator.PreparationProblem}",
            Trail(), StringComparison.Ordinal);
        Assert.DoesNotContain("created ICS3U from", Trail(), StringComparison.Ordinal);
        Assert.Equal(liveBefore, ReferenceFixtures.Manifest(LiveCourse));
        Assert.False(creator.IsCreating);
        AssertNothingWasLeftBehind();
    }

    /// <summary>A Cancel that arrives while the finished course is being locked, before it is put in place, is still a Cancel: <c>creating.rule</c> (7), "nothing is added".</summary>
    [Fact]
    public async Task ACancelAfterSetupHasEndedStillAddsNothing()
    {
        JsonNode row = Creating["sequence"]!["cases"]!.AsArray().Single(one => (string)one!["name"]! == "the teacher pressed Cancel")!;
        Assert.False((bool)row["expect"]!["onTheShelf"]!);
        Setup(0);
        NewCourseCreator creator = Creator();
        int timesTold = 0;
        creator.WhenSetupHasEnded = () =>
        {
            timesTold++;
            Assert.True(creator.IsCreating);
            Assert.False(creator.Runner.IsRunning);
            Assert.False(Directory.Exists(Landed));
            creator.Runner.StopByUser();
        };

        await Create(creator);

        Assert.Equal(1, timesTold);
        Assert.False(Directory.Exists(Landed));
        Assert.Null(creator.MadeReferenceFolderName);
        string said = ReferenceCreation.Say((string)row["expect"]!["said"]!, "ICS3U");
        Assert.Equal(said, creator.PreparationProblem);
        Assert.Contains($"could not create ICS3U for reference as ICS3U-2026 — {said}", Trail(), StringComparison.Ordinal);
        Assert.DoesNotContain("created ICS3U for reference", Trail(), StringComparison.Ordinal);
        AssertNothingWasLeftBehind();
    }

    [Fact]
    public async Task SetupRunsInsideTheHiddenFolderAlreadyMarkedForReference()
    {
        Setup(0);
        await Create(Creator());

        string seen = File.ReadAllText(SeenBySetup);
        Assert.Contains("--reference-staging-folder|" + ReferenceStaging.StagingName("ICS3U-2026"), seen, StringComparison.Ordinal);
        Assert.Contains("\"kept_for_reference\":true", seen, StringComparison.Ordinal);
        Assert.Contains("\"deploy_target\":\"local_folder\"", seen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItIsOneStepThatOneUndoTakesBackAndOneRedoMakesAgain()
    {
        Setup(0);
        await Create(Creator());

        List<JsonObject> begins = WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder).ToList();
        JsonObject step = Assert.Single(begins)["step"]!.AsObject();
        Assert.Equal("newCourse", (string)step["action"]!["key"]!);
        Assert.Equal("ICS3U-2026", (string)step["course"]!);

        Assert.Equal(UndoOutcomeKind.Undone, List().Door().Undo().Kind);
        Assert.False(Directory.Exists(Landed));
        Assert.True(Directory.Exists(LiveCourse));

        Assert.Equal(UndoOutcomeKind.Redone, List().Door().Redo().Kind);
        Assert.Equal("A loop repeats work.", File.ReadAllText(Path.Combine(Landed, "Concepts", "Loops.md")).Trim());
        // Undo lifts the lock with the folder it takes out; the window's read of
        // the folder after a Redo locks the course again, as after any other.
        var course = new Course("ICS3U-2026", Landed, CourseConfiguration.Load(Path.Combine(Landed, "course_config.json")));
        ReferenceCourseUpkeep.BringUpToDate(Workspace, [course]);
        Assert.True(ReferenceLock.IsLocked(Path.Combine(Landed, "Concepts", "Loops.md")));
    }

    [Fact]
    public async Task ACodeAlreadyOnTheShelfInThatYearIsRefusedAtTheActAndNothingRuns()
    {
        Setup(0);
        var creator = Creator();

        await Create(creator, new ReferenceCourse.Shelved("ICS3U", 2026, "ICS3U-2026"));

        Assert.Equal(ReferenceCourse.CodeAlreadyInThatYear("ICS3U", "2026–27"), creator.PreparationProblem);
        Assert.False(File.Exists(SeenBySetup));
        Assert.Contains($"could not create ICS3U for reference — {creator.PreparationProblem}", Trail(), StringComparison.Ordinal);
        AssertNothingWasLeftBehind();
    }

    /// <summary>The teacher answered Keep Both: setup runs, and the course arrives with its number (#1002).</summary>
    [Fact]
    public async Task KeepBothGoesThroughTheCreatorToTheShelf()
    {
        Setup(0);
        NewCourseCreator creator = Creator();
        await creator.CreateReferenceCourse(Configuration(), 2026, Workspace, ["ICS3U", "ICS3U-2026"],
            [new ReferenceCourse.Shelved("ICS3U", 2026, "ICS3U-2026")], answer: new ReferenceReplacer.Answer.KeepBoth());

        Assert.Null(creator.PreparationProblem);
        Assert.Equal("ICS3U 2", ReferenceCourse.KeptOnDisk(Path.Combine(Courses, creator.MadeReferenceFolderName!)));
        Assert.False(Directory.Exists(Landed));   // in a folder of its own, not the other's
    }

    /// <summary>The teacher answered Replace: setup's course takes the old one's place; a setup that fails leaves the old one as it was.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ReplaceGoesThroughTheCreatorToTheOldCoursesPlace(int exitCode)
    {
        Setup(0);
        await Create(Creator());
        string page = Path.Combine(Landed, "section1", "index.md");
        ReferenceLock.Clear(Landed);
        File.WriteAllText(page, "# Old\n");
        ReferenceLock.Lock(Landed);
        Setup(exitCode);
        NewCourseCreator creator = Creator();
        await creator.CreateReferenceCourse(Configuration(), 2026, Workspace, ["ICS3U", "ICS3U-2026"],
            [new ReferenceCourse.Shelved("ICS3U", 2026, "ICS3U-2026")], answer: new ReferenceReplacer.Answer.Replace("ICS3U-2026"),
            replaceWorld: new ReferenceReplacer.World { ObsidianHoldsIt = _ => false, Undo = creator.Undo });

        bool made = exitCode == 0;
        Assert.Equal(made ? null : ReferenceCreation.Say("couldNotBeMade", "ICS3U"), creator.PreparationProblem);
        Assert.Equal(made ? "ICS3U-2026" : null, creator.MadeReferenceFolderName);
        Assert.Equal(made ? "# Section 1" : "# Old", File.ReadAllText(page).Trim());
        Assert.Equal(made, Trail().Contains("replaced ICS3U-2026 on the reference shelf (", StringComparison.Ordinal));
        AssertNothingWasLeftBehind();
    }

    [Fact]
    public async Task BeingMadeInAnotherWindowTakesTheNextNameAndKeepsTheCode()
    {
        Setup(0);
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U-2026");
        try
        {
            var creator = Creator();
            await Create(creator);

            Assert.Equal("ICS3U-2026 2", creator.MadeReferenceFolderName);
            JObject written = JObject.Parse(File.ReadAllText(Path.Combine(Courses, "ICS3U-2026 2", "course_config.json")));
            Assert.Equal("ICS3U", (string?)written["course_code"]);
        }
        finally
        {
            ReferenceStaging.GiveBack(Courses, "ICS3U-2026");
        }
    }

    [Fact]
    public async Task SomethingAtItsPlaceWhenItLandsLeavesThatAloneAndAddsNothing()
    {
        Setup(0);
        string script = File.ReadAllText(Path.Combine(Workspace, "setup.ps1"));
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"),
            $"New-Item -ItemType Directory -Force -Path {Quoted(Landed)} | Out-Null\nSet-Content -LiteralPath {Quoted(Path.Combine(Landed, "mine.md"))} -Value 'mine'\n" + script);
        var creator = Creator();

        await Create(creator);

        Assert.Equal(ReferenceCreation.Say("couldNotBeMade", "ICS3U"), creator.PreparationProblem);
        Assert.Equal(new[] { Path.Combine(Landed, "mine.md") }, Directory.GetFiles(Landed, "*", SearchOption.AllDirectories));
        AssertNothingWasLeftBehind();
    }

    [Fact]
    public void FrontPagesAndHiddenFoldersAreNotTheReadyMadePages()
    {
        string staged = Path.Combine(_root, "staged");
        Directory.CreateDirectory(Path.Combine(staged, "section1"));
        Directory.CreateDirectory(Path.Combine(staged, ".obsidian"));
        File.WriteAllText(Path.Combine(staged, "section1", "index.md"), "# Section 1");
        File.WriteAllText(Path.Combine(staged, ".obsidian", "note.md"), "not a page");
        Assert.False(ReferenceCreation.PagesLanded(staged, ReferenceCreation.PagesInstalledMarker));

        File.WriteAllText(Path.Combine(staged, "section1", "Loops.md"), "A page.");
        Assert.True(ReferenceCreation.PagesLanded(staged, "… " + ReferenceCreation.PagesInstalledMarker + " …"));
        Assert.False(ReferenceCreation.PagesLanded(staged, "setup finished"));
    }

    // ---- The interface, read from its source ------------------------------------------

    /// <summary>Cancel is greyed the moment setup ends, before the course is locked and put in place.</summary>
    [Fact]
    public void CancelIsGreyedOnceSetupHasEnded()
    {
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "NewCourseDialog.cs"));
        Assert.Contains("WhenSetupHasEnded = () => IsSecondaryButtonEnabled = false,", dialog, StringComparison.Ordinal);
    }

    [Fact]
    public void TheShelfsHeadingOpensTheWizardWithTheChoiceMadeAndIsGreyedWithAddACourse()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string shelf = File.ReadAllText(Path.Combine(views, "SidebarPane.ReferenceGroups.cs"));   // the heading's menu, since #827
        string pane = File.ReadAllText(Path.Combine(views, "SidebarPane.xaml.cs"));
        Assert.Contains("ReferenceCreation.Wording[\"newReferenceCourseMenuItem\"]", shelf, StringComparison.Ordinal);
        Assert.Contains("OpenNewCourseWizard(forReference: true)", shelf, StringComparison.Ordinal);
        Assert.Contains("_newReferenceCourseItem.IsEnabled = AddCourseButton.IsEnabled;", shelf, StringComparison.Ordinal);   // each time the menu opens
        Assert.Contains("AddCourseButton.IsEnabled = refusal is null && TheFoldersDriveIsThere;", pane, StringComparison.Ordinal);   // #1068
        Assert.Contains("_newReferenceCourseItem.IsEnabled = AddCourseButton.IsEnabled;", pane, StringComparison.Ordinal);
        Assert.Contains("new NewCourseDialog(_window, forReference)", pane, StringComparison.Ordinal);
    }
}

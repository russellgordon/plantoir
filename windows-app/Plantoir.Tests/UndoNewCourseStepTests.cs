using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// New Course is built in its claimed staged folder and lands as ONE Undo
/// step (#899 Win-6; the mac's U4c-7, <c>UndoNewCourseStepTests</c>): nothing
/// is written under <c>courses/&lt;CODE&gt;</c> while setup runs; setup is run
/// with <c>-- --staging-folder &lt;staged name&gt;</c>; a run that succeeded
/// lands the course as one <c>createTree</c> made by the wizard; a failed run
/// leaves nothing; something at the place refuses with the wizard's sentence;
/// the claim is given back on every path; the <c>course created</c> line is
/// written only once the course has landed. The setup launcher is a stand-in
/// script, as <see cref="NewCourseClaimTests"/> uses.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoNewCourseStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-new-course-step").FullName;

    // ---- Computed properties ---------------------------------------------------------

    private string Workspace => Path.Combine(_root, "work");
    private string Courses => Path.Combine(Workspace, "courses");
    private string ListFolder => Path.Combine(_root, "list");
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private string Staged => Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U"));
    private string SeenBySetup => Path.Combine(_root, "seen.txt");

    // ---- Initializer -----------------------------------------------------------------

    public UndoNewCourseStepTests()
    {
        Directory.CreateDirectory(Courses);
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceFixtures.Remove(_root);
    }

    /// <summary>A stand-in setup.ps1: writes what it saw into <see cref="SeenBySetup"/>, adds a page to the staged folder, then exits with <paramref name="exitCode"/>.</summary>
    private void Setup(int exitCode)
    {
        string seen = SeenBySetup.Replace("'", "''");
        string staged = Staged.Replace("'", "''");
        string place = Path.Combine(Courses, "ICS3U").Replace("'", "''");
        string body =
            $"$line = ($args -join '|') + ' place=' + (Test-Path -LiteralPath '{place}') + ' config=' + (Test-Path -LiteralPath (Join-Path '{staged}' 'course_config.json'))\n" +
            $"Set-Content -LiteralPath '{seen}' -Value $line\n" +
            $"if (Test-Path -LiteralPath '{staged}') {{ New-Item -ItemType Directory -Path (Join-Path '{staged}' 'section1') -Force | Out-Null; Set-Content -LiteralPath (Join-Path '{staged}' 'section1\\index.md') -Value '# Section 1' }}\n" +
            $"exit {exitCode}\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
    }

    private NewCourseCreator Creator() =>
        new(new ScriptRunner(new SynchronizationContext())) { Undo = new UndoForThisProcess(ListFolder, UndoMode.Shadow, null) };

    private static JObject Configuration() => new() { ["course_code"] = "ICS3U", ["course_name"] = "Introduction to Computer Science" };

    private List<JsonObject> AppliedSteps()
    {
        var steps = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return steps;
        foreach (JsonObject begin in WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder)) steps.Add(begin["step"]!.AsObject());
        return steps;
    }

    private bool NameIsFree(string name)
    {
        var claim = ReferenceStaging.TryClaim(Courses, name, refusalSentence: "taken");
        if (claim.Outcome == ReferenceStaging.Outcome.Claimed)
        {
            ReferenceStaging.Remove(Path.Combine(Courses, ReferenceStaging.StagingName(name)));
            ReferenceStaging.GiveBack(Courses, name);
            return true;
        }
        return false;
    }

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    [Fact]
    public async Task ACourseMadeInItsStagedFolderLandsAsOneStep()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Null(creator.PreparationProblem);
        string place = Path.Combine(Courses, "ICS3U");
        Assert.True(File.Exists(Path.Combine(place, "course_config.json")));
        Assert.True(File.Exists(Path.Combine(place, "section1", "index.md")));
        Assert.False(Directory.Exists(Staged));
        List<JsonObject> steps = AppliedSteps();
        Assert.Single(steps);
        JsonObject step = steps[0];
        Assert.Equal("newCourse", (string)step["action"]!["key"]!);
        Assert.Equal("wizard", ((string)step["madeBy"]!).Split(':')[0]);
        Assert.Equal("course", (string)step["holds"]!);
        Assert.Equal("ICS3U", (string)step["course"]!);
        Assert.Null(step["section"]);
        JsonArray ops = step["ops"]!.AsArray();
        Assert.Single(ops);
        Assert.Equal(UndoOp.CreateTree, (string)ops[0]!["kind"]!);
        Assert.Equal("courses/ICS3U", (string)ops[0]!["path"]!);
    }

    [Fact]
    public async Task SetupRunsInTheStagedFolderAndNothingIsUnderTheCourseCodeMeanwhile()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        string seen = File.ReadAllText(SeenBySetup).Trim();
        Assert.Contains("--staging-folder|" + ReferenceStaging.StagingName("ICS3U"), seen, StringComparison.Ordinal);
        Assert.Contains("place=False", seen, StringComparison.Ordinal);
        Assert.Contains("config=True", seen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRunLeavesNothingAndNoStagedFolderAndGivesTheClaimBack()
    {
        Setup(1);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.False(creator.Runner.LastRunSucceeded);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
        Assert.True(NameIsFree("ICS3U"));
        Assert.DoesNotContain("created ICS3U", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRunLandsNoCourseForTheWindowToSelect()
    {
        Setup(1);
        var failed = Creator();
        await failed.CreateCourse(Configuration(), Workspace);
        Assert.Null(failed.LandedCourseCode);

        Setup(0);
        var made = Creator();
        await made.CreateCourse(Configuration(), Workspace);
        Assert.Equal("ICS3U", made.LandedCourseCode);
    }

    [Fact]
    public async Task SomethingAtThePlaceRefusesWithTheWizardsSentenceAndLeavesNothing()
    {
        // Something comes to stand at courses/ICS3U while setup runs: the
        // stand-in makes it, as another program would.
        string place = Path.Combine(Courses, "ICS3U");
        string body =
            $"New-Item -ItemType Directory -Path '{place.Replace("'", "''")}' -Force | Out-Null\n" +
            $"Set-Content -LiteralPath (Join-Path '{place.Replace("'", "''")}' 'mine.md') -Value 'mine'\n" +
            "exit 0\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Equal(
            "A course named ICS3U already exists. If that's last year's, keep a copy of it for reference and then remove it.",
            creator.PreparationProblem);
        Assert.Equal(new[] { Path.Combine(place, "mine.md") }, Directory.GetFiles(place, "*", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
        Assert.True(NameIsFree("ICS3U"));
        Assert.DoesNotContain("created ICS3U", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheClaimIsGivenBackAfterTheCourseLanded()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.True(NameIsFree("ICS3U"));
    }

    [Fact]
    public async Task ACourseLandingAsICS3U2NeverSaysItGotTheReadyMadePages()
    {
        // Win-5 review LOW 1 (the mac's f0c883264): setup finds the ready-made
        // pages by the exact code, so "ICS3U 2" got none.
        Setup(0);
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U");
        try
        {
            var creator = Creator();
            var configuration = Configuration();
            configuration["prepopulate_example_content"] = true;
            configuration["include_curriculum_pages"] = true;

            await creator.CreateCourse(configuration, Workspace);

            Assert.Equal("ICS3U 2", creator.CourseCode);
            Assert.Contains("created ICS3U 2 with empty folders", Trail(), StringComparison.Ordinal);
            Assert.DoesNotContain("ready-made", Trail(), StringComparison.Ordinal);
        }
        finally
        {
            ReferenceStaging.Remove(Staged);
            ReferenceStaging.GiveBack(Courses, "ICS3U");
        }
    }

    [Fact]
    public async Task TheCourseCreatedLineIsWrittenOnlyOnceTheCourseLanded()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Contains("created ICS3U with empty folders", Trail(), StringComparison.Ordinal);
        Assert.Single(AppliedSteps());
    }
    // ---- Install Example Course (#899 Win-12; the mac's U4c-7 install example half) ----

    /// <summary>
    /// A stand-in setup.ps1 for Install Example Course: writes its arguments,
    /// how many entries of <c>courses</c> do not begin with a dot, and whether
    /// the staged folder it was given was there and empty; adds a page to that
    /// staged folder; prints the code line unless <paramref name="code"/> is
    /// null; optionally puts something at <c>courses/&lt;code&gt;</c>; then exits.
    /// </summary>
    private void ExampleSetup(int exitCode, string? code, bool somethingComesToThePlace = false)
    {
        string seen = SeenBySetup.Replace("'", "''");
        string courses = Courses.Replace("'", "''");
        string body =
            "$i = [array]::IndexOf($args, '--staging-folder')\n" +
            "$name = ''\n" +
            "if ($i -ge 0) { $name = $args[$i + 1] }\n" +
            $"$visible = @(Get-ChildItem -LiteralPath '{courses}' -Force | Where-Object {{ -not $_.Name.StartsWith('.') }}).Count\n" +
            "$empty = $false\n" +
            "$staged = ''\n" +
            $"if ($name -ne '') {{ $staged = Join-Path '{courses}' $name; if (Test-Path -LiteralPath $staged) {{ $empty = (@(Get-ChildItem -LiteralPath $staged -Force).Count -eq 0) }} }}\n" +
            $"Set-Content -LiteralPath '{seen}' -Value (($args -join '|') + ' visible=' + $visible + ' empty=' + $empty)\n" +
            "if ($staged -ne '' -and (Test-Path -LiteralPath $staged)) { New-Item -ItemType Directory -Path (Join-Path $staged 'section1') -Force | Out-Null; Set-Content -LiteralPath (Join-Path $staged 'section1\\index.md') -Value '# Section 1' }\n";
        if (somethingComesToThePlace && code is not null)
        {
            string place = Path.Combine(Courses, code).Replace("'", "''");
            body +=
                $"New-Item -ItemType Directory -Path '{place}' -Force | Out-Null\n" +
                $"Set-Content -LiteralPath (Join-Path '{place}' 'mine.md') -Value 'mine'\n";
        }
        if (code is not null) body += $"Write-Output 'EXAMPLE_COURSE_CODE={code}'\n";
        body += $"exit {exitCode}\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
    }

    /// <summary>Every staged folder an example claim made, still under <c>courses</c>.</summary>
    private List<string> StagedExampleFolders()
    {
        var found = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Courses))
        {
            if (Path.GetFileName(entry).StartsWith(ReferenceStaging.StagingName("example_"), StringComparison.Ordinal)) found.Add(entry);
        }
        return found;
    }

    /// <summary>Every lease an example claim took and did not give back.</summary>
    private List<string> ExampleLeases()
    {
        var found = new List<string>();
        string activity = ReferenceStaging.ActivityDirectory(Courses);
        if (!Directory.Exists(activity)) return found;
        foreach (string lease in Directory.EnumerateFiles(activity))
        {
            if (Path.GetFileName(lease).StartsWith("example_", StringComparison.Ordinal)) found.Add(lease);
        }
        return found;
    }

    /// <summary>The staged folder name setup was given, read from what the stand-in wrote.</summary>
    private string StagedNameSetupWasGiven()
    {
        string[] parts = File.ReadAllText(SeenBySetup).Trim().Split(' ')[0].Split('|');
        for (int index = 0; index < parts.Length - 1; index++)
        {
            if (parts[index] == "--staging-folder") return parts[index + 1];
        }
        return "";
    }

    [Fact]
    public async Task AnExampleCourseLandsAsOneStepUnderTheCodeTheRunReported()
    {
        ExampleSetup(0, "EXC2O");
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        Assert.Null(creator.PreparationProblem);
        Assert.Equal("EXC2O", creator.InstalledExampleCode);
        Assert.True(File.Exists(Path.Combine(Courses, "EXC2O", "section1", "index.md")));
        Assert.Empty(StagedExampleFolders());
        List<JsonObject> steps = AppliedSteps();
        Assert.Single(steps);
        JsonObject step = steps[0];
        Assert.Equal("installExampleCourse", (string)step["action"]!["key"]!);
        Assert.Equal("wizard", ((string)step["madeBy"]!).Split(':')[0]);
        Assert.Equal("course", (string)step["holds"]!);
        Assert.Equal("EXC2O", (string)step["course"]!);
        Assert.Null(step["section"]);
        JsonArray ops = step["ops"]!.AsArray();
        Assert.Single(ops);
        Assert.Equal(UndoOp.CreateTree, (string)ops[0]!["kind"]!);
        Assert.Equal("courses/EXC2O", (string)ops[0]!["path"]!);
    }

    [Fact]
    public async Task TheExampleIsCopiedIntoAnEmptyStagedFolderAndNothingIsUnderCoursesMeanwhile()
    {
        ExampleSetup(0, "EXC2O");
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        string seen = File.ReadAllText(SeenBySetup).Trim();
        Assert.Contains("--install-example", seen, StringComparison.Ordinal);
        Assert.Matches("^" + System.Text.RegularExpressions.Regex.Escape(ReferenceStaging.StagingName("example_")) + "[0-9a-f]{8}$", StagedNameSetupWasGiven());
        Assert.Contains("visible=0", seen, StringComparison.Ordinal);
        Assert.Contains("empty=True", seen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheExampleClaimNeverCollidesWithACourseCodesClaim()
    {
        // A window making EXC2O with the wizard holds that code's claim; the
        // example's claim is named apart (an underscore, which no course code
        // may have), so the example still lands.
        ExampleSetup(0, "EXC2O");
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "EXC2O");
        try
        {
            var creator = Creator();

            await creator.InstallExampleCourse(Workspace);

            string claimName = ReferenceStaging.FolderNameFromStaging(StagedNameSetupWasGiven());
            Assert.NotNull(CourseCodeValidator.Problem(claimName, new List<string>()));
            Assert.Equal("EXC2O", creator.InstalledExampleCode);
            Assert.True(Directory.Exists(Path.Combine(Courses, "EXC2O")));
        }
        finally
        {
            ReferenceStaging.GiveBack(Courses, "EXC2O");
        }
    }

    [Fact]
    public async Task AFailedExampleRunLeavesNothingAndNoStagedFolderAndGivesTheClaimBack()
    {
        ExampleSetup(1, "EXC2O");
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        Assert.True(File.Exists(SeenBySetup));
        Assert.Null(creator.InstalledExampleCode);
        Assert.False(Directory.Exists(Path.Combine(Courses, "EXC2O")));
        Assert.Empty(StagedExampleFolders());
        Assert.Empty(AppliedSteps());
        Assert.Empty(ExampleLeases());
        Assert.DoesNotContain("created EXC2O", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExampleRunThatNamesNoCodeLeavesNothingAndNoStagedFolder()
    {
        ExampleSetup(0, null);
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        Assert.True(File.Exists(SeenBySetup));
        Assert.Null(creator.InstalledExampleCode);
        Assert.Empty(StagedExampleFolders());
        Assert.Empty(AppliedSteps());
        Assert.Empty(ExampleLeases());
        Assert.Empty(Directory.GetDirectories(Courses, "EXC*"));
    }

    [Fact]
    public async Task SomethingAtTheExamplesPlaceRefusesWithTheWizardsSentenceAndLeavesNothing()
    {
        ExampleSetup(0, "EXC2O", somethingComesToThePlace: true);
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        string place = Path.Combine(Courses, "EXC2O");
        Assert.Equal(
            "A course named EXC2O already exists. If that's last year's, keep a copy of it for reference and then remove it.",
            creator.PreparationProblem);
        Assert.Null(creator.InstalledExampleCode);
        Assert.Equal(new[] { Path.Combine(place, "mine.md") }, Directory.GetFiles(place, "*", SearchOption.AllDirectories));
        Assert.Empty(StagedExampleFolders());
        Assert.Empty(AppliedSteps());
        Assert.Empty(ExampleLeases());
        Assert.DoesNotContain("created EXC2O", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheExampleClaimIsGivenBackAfterTheCourseLanded()
    {
        ExampleSetup(0, "EXC2O");
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        Assert.True(Directory.Exists(Path.Combine(Courses, "EXC2O")));
        string claimName = ReferenceStaging.FolderNameFromStaging(StagedNameSetupWasGiven());
        Assert.Empty(ExampleLeases());
        Assert.True(NameIsFree(claimName));
    }

    [Fact]
    public async Task TheExamplesCourseCreatedLineIsWrittenOnlyOnceTheCourseLanded()
    {
        ExampleSetup(0, "EXC2O");
        var creator = Creator();

        await creator.InstallExampleCourse(Workspace);

        Assert.Contains("created EXC2O from the ready-made pages written for it", Trail(), StringComparison.Ordinal);
        Assert.Single(AppliedSteps());
    }
    // ---- A stopped run (#899 Win-12 review, LOW 1; the mac's testAStoppedRunLeavesNothing) ----

    // Two named events the stand-in and the test share: the stand-in sets Started once it
    // has written what it saw, then blocks on Go; the test blocks on Started, stops the run
    // and sets Go. No file is polled and nothing sleeps (#899 Win-14 review, LOW 1).
    private readonly string _startedName = "plantoir-test-started-" + Guid.NewGuid().ToString("N");
    private readonly string _goName = "plantoir-test-go-" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Makes the stand-in already written a run the teacher stops that still
    /// exits 0: it treats Control-C as input, sets the started event, and blocks
    /// on the go event before its <c>exit 0</c>, so the run ends succeeded AND stopped.
    /// </summary>
    private void MakeTheRunWaitToBeStopped()
    {
        string path = Path.Combine(Workspace, "setup.ps1");
        string body = File.ReadAllText(path);
        Assert.EndsWith("exit 0\n", body, StringComparison.Ordinal);
        body = "[Console]::TreatControlCAsInput = $true\n" + body[..^"exit 0\n".Length] +
               $"$started = [System.Threading.EventWaitHandle]::OpenExisting('{_startedName}')\n" +
               "[void]$started.Set()\n" +
               $"$go = [System.Threading.EventWaitHandle]::OpenExisting('{_goName}')\n" +
               "[void]$go.WaitOne(60000)\n" +
               "exit 0\n";
        File.WriteAllText(path, body);
    }

    /// <summary>Starts <paramref name="run"/>, stops it once the stand-in has signalled it is running, lets it exit 0, and waits for both.</summary>
    private async Task StopOnceRunning(NewCourseCreator creator, Func<Task> startRun)
    {
        using var started = new EventWaitHandle(false, EventResetMode.ManualReset, _startedName);
        using var go = new EventWaitHandle(false, EventResetMode.ManualReset, _goName);
        Task run = startRun();
        bool standInStarted = await Task.Run(() => started.WaitOne(TimeSpan.FromMinutes(1)));
        Assert.True(standInStarted, "the stand-in never ran");
        Assert.True(File.Exists(SeenBySetup), "the stand-in never ran");
        Task fallback = creator.Runner.CancelByUser();
        go.Set();
        await run;
        await fallback;
        Assert.True(creator.Runner.WasStoppedByUser, "the run was not stopped");
        Assert.True(creator.Runner.LastRunSucceeded, "the stopped run did not exit 0, so it proves nothing about the stop");
    }

    /// <summary>A New Course run the teacher stopped, even one that exits 0: nothing lands, no staged folder, no step, the claim given back, no created line.</summary>
    [Fact]
    public async Task AStoppedRunLeavesNothing()
    {
        Setup(0);
        MakeTheRunWaitToBeStopped();
        var creator = Creator();

        await StopOnceRunning(creator, () => creator.CreateCourse(Configuration(), Workspace));

        Assert.Null(creator.LandedCourseCode);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
        Assert.True(NameIsFree("ICS3U"));
        Assert.DoesNotContain("created ICS3U", Trail(), StringComparison.Ordinal);
    }

    /// <summary>An Install Example Course run the teacher stopped, even one that exits 0 and names its code: the same.</summary>
    [Fact]
    public async Task AStoppedExampleRunLeavesNothing()
    {
        ExampleSetup(0, "EXC2O");
        MakeTheRunWaitToBeStopped();
        var creator = Creator();

        await StopOnceRunning(creator, () => creator.InstallExampleCourse(Workspace));

        Assert.Null(creator.InstalledExampleCode);
        Assert.False(Directory.Exists(Path.Combine(Courses, "EXC2O")));
        Assert.Empty(StagedExampleFolders());
        Assert.Empty(ExampleLeases());
        Assert.Empty(AppliedSteps());
        Assert.DoesNotContain("created EXC2O", Trail(), StringComparison.Ordinal);
    }
}

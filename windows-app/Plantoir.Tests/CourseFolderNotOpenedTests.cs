using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #870 (the mac's <c>CourseFolderNotOpenedTests</c>): a course that holds a
/// folder Plantoir cannot open. Every word and every reading case is
/// <c>shared-rules.json</c> → <c>folderNotOpened</c>'s;
/// <c>scripts/test_folder_not_opened.py</c> checks the build prints them.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CourseFolderNotOpenedTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-folder-not-opened").FullName;
    private readonly FolderStop _launcher = new();

    // ---- Computed properties -------------------------------------------------------

    private string TrailFile => Path.Combine(_root + "-trail", "activity.txt");
    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["folderNotOpened"]!;
    private static JsonNode Words => Rule["words"]!;
    private static JsonArray Cases => Rule["readingCases"]!["cases"]!.AsArray();
    private static string TrailLine => Rule["marker"]!["trailLine"]!.ToString();

    /// <summary>A shared folder's marker line, as a <c>--build-only</c> run prints it: a deploy's.</summary>
    private static string DeployMarker => MarkerLineOf(Cases[0]!);

    // ---- Initializer ---------------------------------------------------------------

    public CourseFolderNotOpenedTests() => ActivityTrail.SetCustomLogPathForTesting(TrailFile);

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(BuildOutputLocation.BuildsRootFor(_root), recursive: true); } catch { }
        try { Directory.Delete(_root, recursive: true); } catch { }
        try { Directory.Delete(_root + "-trail", recursive: true); } catch { }
    }

    private static string MarkerLineOf(JsonNode theCase)
    {
        foreach (string line in theCase["output"]!.ToString().Split('\n'))
        {
            if (line.StartsWith(CourseFolderNotOpened.Marker, StringComparison.Ordinal)) return line;
        }
        throw new InvalidOperationException("the case prints no marker");
    }

    private static CourseFolderNotOpened? FirstIn(string output)
    {
        foreach (string line in output.Split('\n'))
        {
            if (CourseFolderNotOpened.Parse(line) is { } found) return found;
        }
        return null;
    }

    private static string Filled(JsonNode template, string course, string section, string folder) =>
        template.ToString().Replace("{course}", course).Replace("{section}", section).Replace("{folder}", folder);

    /// <summary>The contract's title, reason and advice, a space between them.</summary>
    private static string Ruled(string purpose, string course, string section, string folder)
    {
        JsonNode words = purpose == "preview" ? Words["preview"]! : Words;
        return Filled(words["title"]!, course, section, folder) + " " + Filled(words["reason"]!, course, section, folder)
               + " " + words["advice"]!["windows"]!;
    }

    private string[] TrailLinesOfTheFolder()
    {
        var lines = new List<string>();
        if (!File.Exists(TrailFile)) return [];
        foreach (string line in File.ReadAllLines(TrailFile))
        {
            if (line.Contains("folder", StringComparison.OrdinalIgnoreCase)) lines.Add(line);
        }
        return lines.ToArray();
    }

    // ---- The reader and the words ----------------------------------------------------

    [Fact]
    public void EveryReadingCaseIsReadAsTheContractSays()
    {
        Assert.Equal(8, Cases.Count);
        foreach (JsonNode? theCase in Cases)
        {
            string name = theCase!["name"]!.ToString();
            string output = theCase["output"]!.ToString();
            CourseFolderNotOpened? found = FirstIn(output);
            Assert.True(theCase["folder"]?.ToString() == found?.Folder, name);
            if (found is not null)
            {
                Assert.Equal(theCase["for"]!.ToString(), found.For.ToString().ToLowerInvariant());
                Assert.Equal(theCase["nameShown"]!.ToString(), found.FolderName);
                Assert.Equal(theCase["explained"]!["windows"]!.ToString(), found.Explanation);
            }
            string? explained = theCase["explained"]?["windows"]?.ToString();
            if (explained is not null) Assert.Equal(explained, FailureExplainer.Explanation(output));
            else Assert.Null(CourseFolderNotOpened.ExplanationIn(output));
        }
    }

    [Fact]
    public void EveryWordIsTheContracts()
    {
        Assert.Equal(Rule["marker"]!["prefix"]!.ToString(), CourseFolderNotOpened.Marker);
        Assert.Equal(TrailLine, CourseFolderNotOpened.TrailSentence);
        Assert.Equal(Words["showInFileManager"]!["windows"]!.ToString(), CourseFolderNotOpened.ShowInFileExplorer);
        Assert.Equal(Words["done"]!.ToString(), CourseFolderNotOpened.Done);

        CourseFolderNotOpened deploys = CourseFolderNotOpened.Parse(DeployMarker)!;
        CourseFolderNotOpened previews = deploys.ForAPreview();
        foreach (var (found, words) in new[] { (deploys, Words), (previews, Words["preview"]!) })
        {
            Assert.Equal(Filled(words["title"]!, "ICS3U", "2", ""), found.Title("ICS3U", "2"));
            Assert.Equal(Filled(words["reason"]!, "", "", "Handouts"), found.Reason);
            Assert.Equal(words["advice"]!["windows"]!.ToString(), found.Advice);
        }
        Assert.Equal(Ruled("deploy", "ICS3U", "2", "Handouts"), deploys.Answer("ICS3U", "2"));
        Assert.Equal(Ruled("preview", "ICS3U", "2", "Handouts"), previews.Answer("ICS3U", "2"));
    }

    /// <summary>A line that is not whole is not read, whichever part it is short of.</summary>
    [Theory]
    [InlineData("{\"course\": \"ICS3U\", \"section\": 1, \"folder\": \"Labs\"}")]
    [InlineData("{\"for\": \"copy\", \"course\": \"ICS3U\", \"section\": 1, \"folder\": \"Labs\"}")]
    [InlineData("{\"for\": \"deploy\", \"section\": 1, \"folder\": \"Labs\"}")]
    [InlineData("{\"for\": \"deploy\", \"course\": \"ICS3U\", \"folder\": \"Labs\"}")]
    [InlineData("{\"for\": \"deploy\", \"course\": \"ICS3U\", \"section\": 1, \"folder\": \"\"}")]
    [InlineData("not json")]
    public void ALineThatIsNotWholeIsNotRead(string payload) =>
        Assert.Null(CourseFolderNotOpened.Parse(CourseFolderNotOpened.Marker + " " + payload));

    /// <summary>File Explorer is given the folder's own path in the course, in Windows' separators.</summary>
    [Fact]
    public void TheFolderIsShownWhereItIs()
    {
        CourseFolderNotOpened found = CourseFolderNotOpened.Parse(MarkerLineOf(Cases[1]!))!;
        Assert.Equal(Path.Combine(_root, "ICS3U", "Handouts", "Unit 2", "Labs"), found.FolderPath(Path.Combine(_root, "ICS3U")));
    }

    // ---- The trail -------------------------------------------------------------------

    /// <summary>From the console, from plantoir-mcp's reader and from a scheduled record: one line each, never the folder's name.</summary>
    [Fact]
    public void EveryReaderLeavesTheTrailLineAndNeverTheFoldersName()
    {
        var runner = new ScriptRunner();
        runner.StageARunForTests(null);
        runner.ReceiveOutput(DeployMarker + "\n");
        new LauncherRunner.OutputCapture(null).Take(DeployMarker);
        File.WriteAllText(Path.Combine(_root, TaskScheduling.OldHealthRecordName("ICS3U", 1)), DeployMarker + "\r\n");
        ScheduledHealthFindings.TakeFrom(_root, "ICS3U", 1);

        string[] trail = TrailLinesOfTheFolder();
        Assert.Equal(3, trail.Length);
        foreach (string line in trail)
        {
            Assert.EndsWith("ICS3U/1 · " + TrailLine, line);
            Assert.DoesNotContain("Handouts", line);
        }
    }

    // ---- A run the window watches ------------------------------------------------------

    private static ScriptRunner EndedAt(string output, int exitCode)
    {
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(null);
        runner.ReceiveOutput(output + "\n");
        Assert.Null(CourseFolderNotOpened.Reading(runner));   // still running
        runner.FinishRunNumber(run, exitCode);
        return runner;
    }

    [Fact]
    public void OnlyARunThatEndedByFailingIsRead()
    {
        Assert.Equal("Handouts", CourseFolderNotOpened.Reading(EndedAt(DeployMarker, 1))?.FolderName);
        Assert.Null(CourseFolderNotOpened.Reading(EndedAt(DeployMarker, 0)));
        Assert.Null(CourseFolderNotOpened.Reading(EndedAt("❌ Something else.", 1)));
        Assert.Null(CourseFolderNotOpened.Reading(new ScriptRunner()));
    }

    /// <summary>The marker is the last line a run prints, and the console can hold back its end: one trail line all the same.</summary>
    [Fact]
    public void AMarkerWithoutItsLineEndStillReachesTheTrailOnce()
    {
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(null);
        runner.ReceiveOutput(DeployMarker);
        Assert.Empty(TrailLinesOfTheFolder());
        runner.FinishRunNumber(run, 1);
        Assert.EndsWith("ICS3U/1 · " + TrailLine, Assert.Single(TrailLinesOfTheFolder()));
    }

    /// <summary>A new run on the same runner starts with no folder, whatever becomes of it.</summary>
    [Fact]
    public void TheNextRunForgetsTheLastOnesFolder()
    {
        ScriptRunner runner = EndedAt(DeployMarker, 1);
        Assert.NotNull(runner.FolderNotOpened);
        runner.Run("deploy.ps1", [], _root);   // no launcher here: it ends as it begins
        Assert.Null(runner.FolderNotOpened);
        Assert.Null(CourseFolderNotOpened.Reading(runner));
    }

    [Fact]
    public void TheWindowsAssistantIsAnsweredInADeploysWords()
    {
        var leg = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("netlify", ""), null)
        {
            IsFinished = true, BuildFailed = true,
        };
        int run = leg.Runner.StageARunForTests(null);
        leg.Runner.ReceiveOutput(DeployMarker + "\n");
        leg.Runner.FinishRunNumber(run, 1);

        AssistResult? answer = MultiDestinationDeployRunner.AnswerWhenTheBuildDidNotFinish("ICS4U", "2", leg);
        Assert.Equal(Ruled("deploy", "ICS4U", "2", "Handouts"), answer!.Message);
        Assert.False(answer.Succeeded);
    }

    /// <summary>Held by the section's run until one view has shown it, whichever comes first, and never while a deploy is on its way.</summary>
    [Fact]
    public void ADeploysFolderIsHandedToOneViewOnly()
    {
        var section = new SectionDeployRun(SectionKey.For(_root, "ICS3U", 1), null);
        var leg = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("netlify", ""), null);
        int run = leg.Runner.StageARunForTests(null);
        leg.Runner.ReceiveOutput(DeployMarker + "\n");
        leg.Runner.FinishRunNumber(run, 1);
        section.Runner.SetLegsForTests([leg], 0, running: false, cancelled: false);

        Assert.Null(section.FolderNotOpenedToShow());   // the ending is not announced yet
        section.NoteEnded([]);
        Assert.NotNull(section.FolderNotOpenedToShow());
        section.IsPreparing = true;
        Assert.Null(section.FolderNotOpenedToShow());
        section.IsPreparing = false;

        section.NoteFolderNotOpenedShown();
        Assert.Null(section.FolderNotOpenedToShow());
        section.NoteFolderNotOpenedShown(shown: false);   // another dialog had the slot
        Assert.NotNull(section.FolderNotOpenedToShow());
        section.NoteFolderNotOpenedShown();
        section.NoteEnded([]);
        Assert.NotNull(section.FolderNotOpenedToShow());   // the next deploy that stops there says so again
    }

    /// <summary>The page asks after a preview's end, after a deploy's, and as it appears; it waits for the dialog slot, never on a clock.</summary>
    [Fact]
    public void TheSectionsPageShowsTheDialogForBoth()
    {
        string view = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views",
                                                    "SectionDetailView.xaml.cs")).Replace("\r\n", "\n");
        string Body(string signature)
        {
            int start = view.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(start > 0, "no " + signature);
            return view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        }

        const string Asks = "_ = SayAFolderThatCouldNotBeOpenedAsync();";
        Assert.Contains("if (args.PropertyName == nameof(_previewRunner.IsRunning) && !_previewRunner.IsRunning)\n                " + Asks, view);
        Assert.Contains(Asks, Body("    private void OnLoaded("));
        Assert.Contains(Asks, Body("    private void OnDeployRunChanged("));
        string says = Body("    private async Task SayAFolderThatCouldNotBeOpenedAsync(");
        Assert.Contains("ThePreviewsFolderToShow() ?? _deployRun.FolderNotOpenedToShow()", says);
        Assert.Contains("await DialogGate.ShowInTurnAsync(MarkedAndMade,", says);   // its turn, in the window's one line (#1022)
        Assert.DoesNotContain("WhenFreeAsync", says);
        Assert.Contains("CourseFolderNotOpenedDialog.Make(", says);
        Assert.DoesNotContain("Task.Delay", says);
    }

    // ---- An assistant with no window ---------------------------------------------------

    /// <summary>A launcher whose build stops at the folder, as <c>plantoir-mcp</c>'s reader hands it back.</summary>
    private sealed class FolderStop : ILauncherRunner
    {
        public string Marker { get; set; } = "";
        public string[] Printed { get; set; } = [];
        public List<string> Launchers { get; } = new();

        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation)
        {
            Launchers.Add(launcher);
            var capture = new LauncherRunner.OutputCapture(progress);
            foreach (string line in Printed) capture.Take(line);
            capture.Take(Marker);
            return Task.FromResult(new LaunchOutcome(false, capture.Snapshot().Transcript, ExitCode: 1,
                                                     FolderNotOpened: capture.FolderNotOpened));
        }
    }

    private sealed class Collect : IProgress<string>
    {
        public readonly List<string> Reports = new();
        public void Report(string value) => Reports.Add(value);
    }

    private AssistWorkspace ACourse()
    {
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_root, "deploy.ps1"), "# marker");
        string course = Path.Combine(_root, "courses", "ICS3U");
        Directory.CreateDirectory(Path.Combine(course, "section1", "All Classes"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            """{"course_code": "ICS3U", "course_name": "Computer Science", "deploy_target": "netlify", "num_sections": 1, "per_section_folders": ["All Classes"], "section_numbers": [1]}""");
        Directory.CreateDirectory(Path.Combine(course, ".netlify_sites"));
        File.WriteAllText(Path.Combine(course, ".netlify_sites", "section1.json"), """{"name": "ics3u-s1-2026-gordon"}""");
        File.WriteAllText(Path.Combine(course, "section1", "All Classes", "Unit 2, Day 3.md"), "---\npublish: false\n---\nBody.\n");
        _launcher.Marker = DeployMarker;
        // What a --build-only run prints on Windows: a deploy's words.
        _launcher.Printed =
        [
            "📋 Timetable sections for this course: [1]",
            "❌ " + Filled(Words["reason"]!, "", "", "Handouts"),
            "   " + Words["advice"]!["windows"]!,
        ];
        return new AssistWorkspace(_root, _launcher);
    }

    /// <summary>Gap 5: the ruled words alone, in place of "The build failed, so nothing was deployed.", and nothing is sent.</summary>
    [Fact]
    public async Task ADeployIsAnsweredInADeploysWordsAndSendsNothing()
    {
        AssistWorkspace workspace = ACourse();
        var progress = new Collect();

        AssistResult answer = await workspace.Deploy("ICS3U", 1, progress);

        Assert.False(answer.Succeeded);
        Assert.Equal(Ruled("deploy", "ICS3U", "1", "Handouts"), answer.Message);
        Assert.Equal(new[] { "preview" }, _launcher.Launchers);
        // A deploy's own progress keeps a deploy's words.
        Assert.Contains(Words["advice"]!["windows"]!.ToString(), progress.Reports);
    }

    /// <summary>Gaps 2 and 4: a rebuild says a preview's words though the build printed a deploy's, and nothing in front of them.</summary>
    [Fact]
    public async Task ARebuildIsAnsweredInAPreviewsWordsAndItsProgressSaysNothingOfADeploy()
    {
        AssistWorkspace workspace = ACourse();
        var progress = new Collect();

        AssistResult answer = await workspace.RebuildPreview("ICS3U", 1, progress);

        Assert.False(answer.Succeeded);
        Assert.Equal(Ruled("preview", "ICS3U", "1", "Handouts"), answer.Message);
        Assert.Contains("❌ " + Filled(Words["preview"]!["reason"]!, "", "", "Handouts"), progress.Reports);
        Assert.Contains(Words["preview"]!["advice"]!["windows"]!.ToString(), progress.Reports);
        Assert.Contains("📋 Timetable sections for this course: [1]", progress.Reports);
        foreach (string said in progress.Reports)
        {
            Assert.DoesNotContain("deploy again", said, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("the website was left as it was", said, StringComparison.Ordinal);
        }
    }

    /// <summary>Gap 2, the two callers that changed pages first: what they changed is still said, then a preview's words.</summary>
    [Fact]
    public async Task ARebuildAfterAChangeSaysWhatWasChangedThenAPreviewsWords()
    {
        AssistWorkspace workspace = ACourse();
        AssistResult onePage = await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));
        Assert.Equal("1 page was changed and the course was backed up. " + Ruled("preview", "ICS3U", "1", "Handouts"), onePage.Message);

        AssistResult wholeUnit = await workspace.ApplyWholeUnit("ICS3U", 1, 2, publishing: false, preview: true);
        Assert.False(wholeUnit.Succeeded);
        Assert.EndsWith(". " + Ruled("preview", "ICS3U", "1", "Handouts"), wholeUnit.Message);
    }

    /// <summary>Only the build's two lines are changed; with no one listening there is nothing to wrap.</summary>
    [Fact]
    public void AnotherLinesWordsAreItsOwn()
    {
        Assert.Equal("Then deploy again.", CourseFolderNotOpened.SaidAsAPreview("Then deploy again."));
        Assert.Null(CourseFolderNotOpened.InAPreviewsWords(null));
    }

    /// <summary>Gap 3: plantoir-mcp's real run hands the folder back, its name whole.</summary>
    [Fact]
    public async Task ARunPlantoirMcpStartsHandsTheFolderBackWithItsNameWhole()
    {
        if (!OperatingSystem.IsWindows()) return;
        // The accent and the quotation marks are made in the script, so the file's own encoding plays no part.
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), """
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            $name = 'M' + [char]0xE9 + 'dias ' + [char]0x201C + 'B' + [char]0x201D
            Write-Output ('PLANTOIR_FOLDER_NOT_OPENED: {"for": "deploy", "course": "ICS3U", "section": 1, "folder": "' + $name + '"}')
            exit 1
            """);

        LaunchOutcome outcome = await new LauncherRunner().Run("preview", ["ICS3U", "1", "--build-only"], _root, null, CancellationToken.None);

        Assert.False(outcome.Succeeded);
        Assert.Equal("Médias “B”", outcome.FolderNotOpened?.FolderName);
    }

    // ---- A deploy set for later ----------------------------------------------------------

    /// <summary>Gap 1: the record's fifth line gives the ruled sentence; without a whole one the record says what it always did.</summary>
    [Fact]
    public void AScheduledRecordWithTheFolderSaysTheRuledSentence()
    {
        string four = string.Join("\r\n", ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.BuildDidNotFinish), "", "ICS3U", "1") + "\r\n";
        ScheduledPublishOutcome.Result withFolder = ScheduledPublishOutcome.Parse(four + DeployMarker + "\r\n", DateTime.Now, "X", 9)!;
        Assert.Equal(ScheduledPublishOutcome.Kind.BuildDidNotFinish, withFolder.Outcome);
        Assert.True(ScheduledPublishOutcome.NeedsAttention(withFolder.Outcome));
        CourseFolderNotOpened found = withFolder.FolderNotOpened!;
        string ruled = Rule["scheduled"]!["sentence"]!.ToString()
            .Replace("{title}", found.Title("ICS3U", "1")).Replace("{reason}", found.Reason).Replace("{advice}", found.Advice);
        Assert.Equal(ruled, ScheduledPublishOutcome.Sentence("ICS3U", 1, withFolder));
        Assert.Equal(Ruled("deploy", "ICS3U", "1", "Handouts"), ruled);

        string general = ContractLoader.LoadJson("shared-rules.json")["scheduledPublishStopped"]!["sentences"]!["buildDidNotFinish"]!
            .ToString().Replace("{course}", "ICS3U").Replace("{section}", "1");
        foreach (string text in new[] { four, four + "PLANTOIR_FOLDER_NOT_OPENED: {\"course\":\"ICS3U\",\"sec\r\n" })
        {
            ScheduledPublishOutcome.Result without = ScheduledPublishOutcome.Parse(text, DateTime.Now, "X", 9)!;
            Assert.Null(without.FolderNotOpened);
            Assert.Equal(general, ScheduledPublishOutcome.Sentence("ICS3U", 1, without));
        }
    }
}

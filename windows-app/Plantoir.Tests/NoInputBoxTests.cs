using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1019: no task shows a box asking the teacher to answer a script. A
/// question opens the dialog its name has, or the task ends
/// (<c>app-rules.json</c> → <c>scriptQuestions</c>), and no line of output is
/// taken for a question by its look. The runs here are real ones, of a small
/// <c>deploy.ps1</c> in the real console.
/// </summary>
/// <remarks>In the serialized collection: a finished run writes to the activity trail, whose path is the whole process's.</remarks>
[Collection(SharedActivityState.Name)]
[Trait("Kind", "Process")]
public sealed class NoInputBoxTests : IDisposable
{
    // MARK: - Stored properties

    private const string AsksTheUnknown = "Write-Host 'PLANTOIR_QUESTION: favouriteColour {}'\r\n$answer = Read-Host 'Favourite colour'\r\nexit 0\r\n";

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-1019-no-input-box-");
    private readonly string _trailPath = Path.Combine(Path.GetTempPath(), $"plantoir-trail-{Guid.NewGuid():N}.txt");

    // MARK: - Computed properties

    private static JsonNode Questions => ContractLoader.LoadJson("app-rules.json")["scriptQuestions"]!;

    // MARK: - Initializer

    public NoInputBoxTests() => ActivityTrail.SetCustomLogPathForTesting(_trailPath);

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
        File.Delete(_trailPath);
    }

    private static string AppSource(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>Runs a deploy.ps1 of these lines to its end. One that never ends is ended here, and the test fails.</summary>
    private async Task RunToItsEnd(ScriptRunner runner, string lines, params string[] arguments)
    {
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), lines);
        runner.Run("deploy.ps1", arguments, _folder);
        Assert.Null(runner.LaunchProblem);
        Task<bool> finished = runner.WaitUntilFinished();
        if (await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(60))) == finished) return;
        runner.Terminate();
        await runner.WaitUntilFinishedOrKill(10_000);
        Assert.Fail("the task was left waiting at its question");
    }

    /// <summary>A line that ends in a colon, and then silence for longer than the three seconds that once made it a question.</summary>
    [Fact]
    public async Task AStatusLineInAColonThenSilenceRaisesNothing()
    {
        var runner = new ScriptRunner();
        int raised = 0;
        runner.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ScriptRunner.IsAwaitingInput) && runner.IsAwaitingInput) Interlocked.Increment(ref raised);
        };
        await RunToItsEnd(runner, "Write-Host -NoNewline 'Paste Netlify token:'\r\nStart-Sleep -Seconds 6\r\nexit 0\r\n");
        Assert.Equal(0, Volatile.Read(ref raised));
        Assert.Equal(0, runner.LastExitCode);
        Assert.Contains("Paste Netlify token:", runner.Transcript.DisplayText);
    }

    /// <summary>The words of a prompt choose nothing: the name does.</summary>
    [Fact]
    public void ATokensDialogOpensWhateverItsPromptSays()
    {
        var runner = new ScriptRunner();
        runner.StageARunForTests(null);
        runner.ReceiveOutput("PLANTOIR_QUESTION: netlifyToken {}\r\nSomething worded quite differently> ");
        Assert.True(runner.IsAwaitingInput);
        Assert.Same(CredentialRequests.NetlifyToken, CredentialRequests.For(runner.NamedQuestion?.Id));
    }

    /// <summary>Every row answered by a sheet has a dialog here but the last name, which is asked for before a run; no other row has one.</summary>
    [Fact]
    public void EveryQuestionOfTheContractHasItsDialogOrNone()
    {
        int withADialog = 0;
        foreach (JsonNode? row in Questions["questions"]!.AsArray())
        {
            string id = (string)row!["id"]!;
            var question = new ScriptQuestion(id, new Dictionary<string, string>());
            Assert.True(((string)row["answeredBy"]! == "settings") == question.IsAnsweredByNewCourse, id);
            bool expected = (string)row["answeredBy"]! == "sheet" && id != ScriptQuestion.TeacherSurname;
            Assert.True(expected == (question.HasADialogInATask || question.HasADialogInAShare), id);
            if (expected) withADialog++;
            if (!question.HasADialogInATask) continue;
            bool opens = WebsiteAddressQuestion.For(question, "ICS3U", "1") is not null || CredentialRequests.For(id) is not null;
            Assert.True(opens, $"the task panel says it has a dialog for {id}, and opens none");
        }
        Assert.Equal(10, withADialog);
    }

    /// <summary>New Course answers its own script: naming those questions asks nothing and stops nothing.</summary>
    [Fact]
    public void AQuestionOfNewCourseIsLeftToIt()
    {
        var runner = new ScriptRunner();
        runner.StageAsRunningForCapture([], "Reading the settings\n");
        runner.ReceiveOutput("PLANTOIR_QUESTION: newCourseSettings {\"asks\": \"Course name\"}\r\nCourse name: ");
        Assert.Null(runner.QuestionWithNoDialog);
        Assert.False(runner.IsAwaitingInput);
        Assert.True(runner.IsRunning);
    }

    /// <summary>A setup.ps1 that names each question, as the real one does, is answered to its end.</summary>
    [Fact]
    public async Task NewCourseAnswersAScriptThatNamesItsQuestions()
    {
        File.WriteAllText(Path.Combine(_folder, "setup.ps1"),
            "Write-Host 'PLANTOIR_QUESTION: newCourseSettings {\"asks\": \"Course name\"}'\r\n$name = Read-Host 'Course name'\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: newCourseSettings {\"asks\": \"Header font\"}'\r\n$font = Read-Host 'Header font'\r\n" +
            "Write-Host 'the course is made'\r\nexit 0\r\n");
        var runner = new ScriptRunner();
        var creator = new NewCourseCreator(runner);
        runner.Run("setup.ps1", Array.Empty<string>(), _folder);
        Assert.Null(runner.LaunchProblem);
        Task pump = creator.PumpAnswers();
        if (await Task.WhenAny(pump, Task.Delay(TimeSpan.FromSeconds(60))) != pump)
        {
            runner.Terminate();
            await runner.WaitUntilFinishedOrKill(10_000);
            Assert.Fail("New Course was left waiting at its script's question");
        }
        await runner.WaitUntilFinished();
        Assert.Null(runner.QuestionWithNoDialog);
        Assert.Equal(0, runner.LastExitCode);
        Assert.True(creator.ResponsesSent >= 2, $"answered {creator.ResponsesSent}");
        Assert.Contains("the course is made", runner.Transcript.DisplayText);
    }

    /// <summary>A share of unit plans has its own set: no website's address, and the tables.</summary>
    [Fact]
    public void AShareHasADialogForItsOwnQuestions()
    {
        var share = new PlanShareRunner();
        Assert.True(share.Runner.HasADialogFor(new ScriptQuestion(ScriptQuestion.UnitPlanLists, new Dictionary<string, string>())));
        Assert.False(share.Runner.HasADialogFor(new ScriptQuestion(ScriptQuestion.SiteName, new Dictionary<string, string>())));
    }

    [Fact]
    public async Task ADeployAtAQuestionWithNoDialogEndsAndSaysSoInTheContractsWords()
    {
        ScriptRunner runner = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("netlify", ""), null).Runner;
        await RunToItsEnd(runner, AsksTheUnknown);
        Assert.Equal("favouriteColour", runner.QuestionWithNoDialog);
        Assert.NotEqual(0, runner.LastExitCode);
        Assert.False(runner.WasCancelled || runner.WasStoppedByUser, "it ended as a stop of the teacher's");

        JsonNode words = Questions["deployWithNoSheet"]!;
        var says = new List<string>();
        foreach (JsonNode? paragraph in words["says"]!.AsArray()) says.Add((string)paragraph!);
        Assert.Equal(string.Join("\n\n", says), runner.FailureExplanation);
        // Ruling 340, 9a: the one form.
        Assert.EndsWith("\n\nChoose Deploy again. If it happens again, choose Report a Problem… from the Help menu.", runner.FailureExplanation);
        Assert.Contains($"OutcomeWentWrong(\"{(string)words["title"]!}\", _runner.FailureExplanation)", AppSource("TaskProgressView.xaml.cs"));
        // The Mac's words, and not the question's name, which is a script's own.
        string trail = File.ReadAllText(_trailPath);
        Assert.Contains($"finished deploy.ps1 — stopped at a question nobody was there to answer (exit {runner.LastExitCode})", trail);
        Assert.DoesNotContain("favouriteColour", trail);
    }

    /// <summary>The details open by themselves only under a failure with no words of its own.</summary>
    [Fact]
    public void TheDetailsStayClosedUnderAFailureThatIsExplained() =>
        Assert.Contains("&& _runner.FailureExplanation is null && !_detailsOpen)", AppSource("TaskProgressView.xaml.cs"));

    /// <summary>A preview has no words of its own for it: it ends as any failed task.</summary>
    [Fact]
    public async Task APreviewAtAQuestionWithNoDialogEndsWithNoWordsOfTheDeploys()
    {
        var runner = new ScriptRunner();
        await RunToItsEnd(runner, AsksTheUnknown);
        Assert.Equal("favouriteColour", runner.QuestionWithNoDialog);
        Assert.NotEqual(0, runner.LastExitCode);
        Assert.Null(runner.FailureExplanation);
    }

    /// <summary>A question nobody answers ends its script by itself: its line is the last thing said, and is still read.</summary>
    [Fact]
    public async Task AQuestionNobodyAnswersIsNotedWhenItIsTheLastLine()
    {
        var runner = new ScriptRunner { IsPartOfADeploy = true };
        await RunToItsEnd(runner, "Write-Host 'PLANTOIR_QUESTION: courseCodeZero {\"course\": \"ICS20\", \"suggested\": \"ICS2O\"}'\r\nexit 3\r\n");
        Assert.Equal("courseCodeZero", runner.QuestionWithNoDialog);
        Assert.NotEqual(0, runner.LastExitCode);
        Assert.Equal(ScriptQuestion.DeployWithNoDialog, runner.FailureExplanation);
    }

    /// <summary>A run with nobody there refuses in its own words, which are read as they always were.</summary>
    [Fact]
    public async Task ARunWithNobodyThereRefusesItself()
    {
        var runner = new ScriptRunner { IsPartOfADeploy = true };
        await RunToItsEnd(runner, "Write-Host 'PLANTOIR_QUESTION: favouriteColour {}'\r\nWrite-Host 'refused'\r\nexit 3\r\n", "--non-interactive");
        Assert.Null(runner.QuestionWithNoDialog);
        Assert.Equal(3, runner.LastExitCode);
    }

    /// <summary>The details are the output and Stop: there is no box in them to type in.</summary>
    [Fact]
    public void TheDetailsHaveStopAndNoBox()
    {
        string panel = AppSource("TaskProgressView.xaml");
        Assert.DoesNotContain("<TextBox ", panel);
        Assert.Contains("<Button Content=\"Stop\" HorizontalAlignment=\"Right\" Click=\"ConsoleStop_Click\"", panel);
        Assert.Contains("AutomationProperties.AutomationId=\"consoleStopButton\"", panel);
    }

    [Fact]
    public void TheBoxThatAskedAnyQuestionIsNowhereInTheApp()
    {
        int read = 0;
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
            foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                if (!file.EndsWith(".cs", StringComparison.Ordinal) && !file.EndsWith(".xaml", StringComparison.Ordinal)) continue;
                string relative = Path.GetRelativePath(folder, file);
                if (relative.StartsWith("obj", StringComparison.Ordinal) || relative.StartsWith("bin", StringComparison.Ordinal)) continue;
                read++;
                Assert.False(File.ReadAllText(file).Contains("Input required", StringComparison.Ordinal), $"{relative} still has the box");
            }
        }
        Assert.True(read > 100, $"only {read} files were read");
    }
}

using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1019: a question that stops a deploy is known by the name its script gives
/// it (<c>app-rules.json</c> → <c>scriptQuestions</c>), never by its words;
/// an answer given before the run is typed once; and Stop Deploying ends the
/// run the way its question allows. The output is fed in, and what would be
/// typed is caught: no script runs.
/// </summary>
/// <remarks>In the serialized collection: a finished run writes to the activity trail, whose path is the whole process's.</remarks>
[Collection(SharedActivityState.Name)]
public sealed class NamedQuestionTests : IDisposable
{
    // MARK: - Stored properties

    private const string Deleted = "PLANTOIR_QUESTION: siteName {\"suggested\": \"ics3u-s2-2026-quillfeather\"}\r\n";
    private const string DeletedPrompt = "Enter Netlify site name [ics3u-s2-2026-quillfeather]: ";
    private const string TakenPrompt = "Choose a different Netlify site name (or 'q' to cancel) [ics3u-s2-01]: ";

    private readonly string _trailPath = Path.Combine(Path.GetTempPath(), $"plantoir-trail-{Guid.NewGuid():N}.txt");
    private readonly List<string> _typed = new();

    // MARK: - Initializer

    public NamedQuestionTests() => ActivityTrail.SetCustomLogPathForTesting(_trailPath);

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        File.Delete(_trailPath);
    }

    private static string Taken(string taken, string suggested) =>
        $"PLANTOIR_QUESTION: siteNameConflict {{\"taken\": \"{taken}\", \"suggested\": \"{suggested}\"}}\r\n";

    private ScriptRunner Running(HeldAnswers? answers = null)
    {
        var runner = new ScriptRunner { Answers = answers, TypedForTests = text => _typed.Add(text) };
        runner.StageARunForTests(null);
        return runner;
    }

    /// <summary>A run of a share of unit plans, whose own dialog asks for the password (<see cref="PlanShareRunner"/> makes its runner so); a deploy has no dialog for it.</summary>
    private ScriptRunner Sharing(HeldAnswers answers)
    {
        var runner = new ScriptRunner
        {
            Answers = answers,
            TypedForTests = text => _typed.Add(text),
            HasADialogFor = question => question.HasADialogInAShare,
        };
        runner.StageARunForTests(null);
        return runner;
    }

    private static string Panel() =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "TaskProgressView.xaml.cs"));

    [Fact]
    public void AQuestionIsPutAtOnceByItsName()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Deleted);
        Assert.True(runner.IsAwaitingInput);
        Assert.Equal(ScriptQuestion.SiteName, runner.NamedQuestion?.Id);
        Assert.Equal("ics3u-s2-2026-quillfeather", runner.SuggestedAnswer);
    }

    /// <summary>The panel opens a dialog by the question's name, and has nothing else to open one by.</summary>
    [Fact]
    public void ThePanelOpensEveryDialogByItsName()
    {
        string panel = Panel();
        Assert.Contains("if (runner.NamedQuestion is { } named", panel);
        Assert.Contains("CredentialRequests.For(runner.NamedQuestion?.Id)", panel);
        Assert.Contains("runner.SendLine(field.Address)", panel);
    }

    [Fact]
    public void ALineInTwoPiecesIsReadWhole()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Deleted[..30]);
        Assert.False(runner.IsAwaitingInput);
        runner.ReceiveOutput(Deleted[30..] + DeletedPrompt);
        Assert.True(runner.IsAwaitingInput);
        Assert.Equal("ics3u-s2-2026-quillfeather", runner.NamedQuestion?.Fact("suggested"));
    }

    /// <summary>Made up for this test: the pseudo console draws a blank line as a jump of the cursor (#661).</summary>
    [Fact]
    public void ALineAfterAJumpOfTheCursorIsRead()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput("\u001b[?25l\r\nThis name is shared globally.\u001b[7;1H" + Deleted + DeletedPrompt + "\u001b[?25h");
        Assert.Equal(ScriptQuestion.SiteName, runner.NamedQuestion?.Id);
        Assert.True(runner.IsAwaitingInput);
    }

    [Fact]
    public void ThePromptAfterTheLineDoesNotTakeTheQuestionAway()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Deleted);
        int number = runner.QuestionNumber;
        runner.ReceiveOutput(DeletedPrompt);
        Assert.True(runner.IsAwaitingInput);
        Assert.Equal(ScriptQuestion.SiteName, runner.NamedQuestion?.Id);
        Assert.Equal(number, runner.QuestionNumber);
    }

    [Fact]
    public void AnAddressTakenTwiceIsAskedAboutWithTheSecondName()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Taken("ics3u-s2", "ics3u-s2-01") + TakenPrompt);
        int first = runner.QuestionNumber;
        runner.SendLine("maple-ics3u");
        Assert.False(runner.IsAwaitingInput);
        runner.ReceiveOutput("maple-ics3u\r\n" + Taken("maple-ics3u", "ics3u-s2-02") + TakenPrompt);
        Assert.True(runner.IsAwaitingInput);
        Assert.NotEqual(first, runner.QuestionNumber);
        WebsiteAddressQuestion dialog = WebsiteAddressQuestion.For(runner.NamedQuestion!, "ICS3U", "2")!;
        Assert.Contains("maple-ics3u.netlify.app", dialog.Explanation);
        Assert.Equal("ics3u-s2-02", dialog.Holds);
        Assert.Equal(new[] { "maple-ics3u\r" }, _typed);
    }

    [Fact]
    public void AnAnswerGivenBeforeTheRunIsTypedOnceAndNothingIsShown()
    {
        var answers = new HeldAnswers();
        answers.Hold(ScriptQuestion.SiteName, "maple-ics3u");
        ScriptRunner runner = Running(answers);
        runner.ReceiveOutput(Deleted + DeletedPrompt);
        Assert.Equal(new[] { "maple-ics3u\r" }, _typed);
        Assert.False(runner.IsAwaitingInput);

        runner.ReceiveOutput("maple-ics3u\r\n" + Deleted + DeletedPrompt);
        Assert.Equal(new[] { "maple-ics3u\r" }, _typed);
        Assert.True(runner.IsAwaitingInput);
    }

    private const string AsksForThePassword = "PLANTOIR_QUESTION: unitPlanPassword {\"course\": \"SNC2D\"}\r\n";
    private const string PasswordPrompt = "Choose a password for these unit plans (8 to 64 characters): ";

    private static HeldAnswers HoldingAPassword()
    {
        var answers = new HeldAnswers();
        answers.Hold(ScriptQuestion.UnitPlanPassword, " two spaces ");
        return answers;
    }

    /// <summary>One read without echo is typed when its prompt is there, which has no line end; every space of it is sent.</summary>
    [Fact]
    public void AHeldPasswordWaitsForItsPrompt()
    {
        ScriptRunner runner = Running(HoldingAPassword());
        runner.ReceiveOutput(AsksForThePassword);
        Assert.Empty(_typed);
        runner.ReceiveOutput(PasswordPrompt[..20]);
        Assert.Empty(_typed);
        runner.ReceiveOutput(PasswordPrompt[20..]);
        Assert.Equal(new[] { " two spaces \r" }, _typed);
        runner.ReceiveOutput("************\r\n");
        Assert.False(runner.IsAwaitingInput);
    }

    [Fact]
    public void APasswordAskedForAgainIsPutToTheTeacher()
    {
        ScriptRunner runner = Sharing(HoldingAPassword());
        runner.ReceiveOutput(AsksForThePassword + PasswordPrompt);
        runner.ReceiveOutput("************\r\n" + AsksForThePassword + "Please choose a password of 8 to 64 letters, digits, spaces or symbols: ");
        Assert.Single(_typed);
        Assert.True(runner.IsAwaitingInput);
        Assert.Equal(ScriptQuestion.UnitPlanPassword, runner.NamedQuestion?.Id);
        Assert.Null(runner.QuestionWithNoDialog);
    }

    /// <summary>The words of its prompt may change; its name does not.</summary>
    [Fact]
    public void AHeldPasswordIsTypedWhateverItsPromptSays()
    {
        ScriptRunner runner = Running(HoldingAPassword());
        runner.ReceiveOutput(AsksForThePassword + "Which secret word will colleagues type?: ");
        Assert.Equal(new[] { " two spaces \r" }, _typed);
    }

    /// <summary>The last name is asked for before a run starts, so in one there is no dialog for it: held, it is typed; not held, the run ends.</summary>
    [Fact]
    public void ALastNameHeldIsTypedAndOneNotHeldEndsTheRun()
    {
        const string asks = "PLANTOIR_QUESTION: teacherSurname {}\r\nFirst time setup... what is your last name? (letters only): ";
        var answers = new HeldAnswers();
        answers.Hold("teacherSurname", "Quillfeather");
        ScriptRunner runner = Running(answers);
        runner.ReceiveOutput(asks);
        Assert.Equal(new[] { "Quillfeather\r" }, _typed);
        Assert.False(runner.IsAwaitingInput);
        Assert.Null(runner.QuestionWithNoDialog);

        runner.ReceiveOutput("Quillfeather\r\n" + asks);
        Assert.False(runner.IsAwaitingInput);
        Assert.Equal(ScriptQuestion.TeacherSurname, runner.QuestionWithNoDialog);
        Assert.Single(_typed);
    }

    /// <summary>Each place a deploy goes to is a run of its own (BD-M1): each types the answer once, and a second asking there is the teacher's.</summary>
    [Fact]
    public void EachPlaceOfADeployTypesTheAnswerOnce()
    {
        const string asks = Deleted + DeletedPrompt;
        var given = new HeldAnswers();
        given.Hold(ScriptQuestion.SiteName, "maple-ics3u");
        ScriptRunner first = Running(given.Copy());
        ScriptRunner second = Running(given.Copy());

        first.ReceiveOutput(asks);
        Assert.Equal(new[] { "maple-ics3u\r" }, _typed);
        second.ReceiveOutput(asks);
        Assert.Equal(new[] { "maple-ics3u\r", "maple-ics3u\r" }, _typed);

        foreach (ScriptRunner place in new[] { first, second })
        {
            place.ReceiveOutput("maple-ics3u\r\n" + asks);
            Assert.True(place.IsAwaitingInput);
        }
        Assert.Equal(2, _typed.Count);
    }

    [Fact]
    public void WhatIsHeldIsNeverOnTheTrail()
    {
        var answers = new HeldAnswers();
        answers.Hold("teacherSurname", "Quillfeather");
        answers.Hold(ScriptQuestion.SiteName, "maple-ics3u");
        ScriptRunner runner = Running(answers);
        runner.ReceiveOutput("PLANTOIR_QUESTION: teacherSurname {}\r\nlast name: Quillfeather\r\n" + Deleted + DeletedPrompt + "maple-ics3u\r\n");
        runner.FinishRunNumber(runner.CurrentRunNumber, 0);
        string trail = File.ReadAllText(_trailPath);
        Assert.Contains("finished", trail);
        Assert.DoesNotContain("Quillfeather", trail);
        Assert.DoesNotContain("maple", trail);
    }

    [Theory]
    [InlineData("siteNameConflict")]
    [InlineData("repositoryNameConflict")]
    public void StopDeployingSendsTheWayOutAndTheRunIsTheTeachersStop(string question)
    {
        ScriptRunner runner = Running();
        if (question == ScriptQuestion.SiteNameConflict) runner.ReceiveOutput(Taken("ics3u-s2", "ics3u-s2-01") + TakenPrompt);
        Assert.True(runner.StopDeployingAtTheQuestion(question));
        Assert.Equal(new[] { "q\r" }, _typed);
        Assert.True(runner.WasCancelled);
        Assert.True(runner.WasStoppedByUser);
        Assert.False(runner.IsAwaitingInput);
    }

    /// <summary>There a <c>q</c> would become the website's address: nothing is sent, and the panel stops the task.</summary>
    [Fact]
    public void StopDeployingSendsNothingWhereTheWebsiteWasDeleted()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Deleted + DeletedPrompt);
        Assert.False(runner.StopDeployingAtTheQuestion(ScriptQuestion.SiteName));
        Assert.Empty(_typed);
        string panel = Panel();
        Assert.Contains("if (runner.StopDeployingAtTheQuestion(questionId)) return;", panel);
        Assert.Contains("if (ReferenceEquals(runner, _runner)) StopTheTask();", panel);
    }

    [Fact]
    public void ARunThatEndsAsksNothingMore()
    {
        ScriptRunner runner = Running();
        runner.ReceiveOutput(Deleted);
        runner.FinishRunNumber(runner.CurrentRunNumber, 1);
        Assert.False(runner.IsAwaitingInput);
        Assert.Null(runner.NamedQuestion);
    }

    [Theory]
    [InlineData("PLANTOIR_HEALTH: {}")]
    [InlineData("Enter Netlify site name [ics3u]: ")]
    [InlineData("PLANTOIR_QUESTION:")]
    public void NoOtherLineNamesAQuestion(string line) => Assert.Null(ScriptQuestion.Parse(line));
}

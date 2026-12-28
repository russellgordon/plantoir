using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1022: a run that cannot start says so once, with its reason on the
/// activity trail, and only what the teacher was really shown is marked as
/// shown. The window's side is read from source: the app cannot be loaded here.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ARunThatCannotStartSaysSoOnceTests : IDisposable
{
    // MARK: - Stored properties

    private const string Refusal = "Section 1 of ICS3U is already being previewed in another window. Stop that preview first, or work with it there.";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-tests", "cannot-start-" + Guid.NewGuid().ToString("N"));
    private readonly string _trail;

    // MARK: - Initializer

    public ARunThatCannotStartSaysSoOnceTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "trail"));
        _trail = Path.Combine(_folder, "trail", "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "no " + signature);
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    private static string Page => Source("Views", "SectionDetailView.xaml.cs");

    /// <summary>No tool is called by a rebuild: the window does it.</summary>
    private sealed class NoTools : IToolServer
    {
        public Task<AssistToolAnswer> CallTool(string name, System.Text.Json.Nodes.JsonObject arguments,
                                               Action<string>? progress = null, CancellationToken cancellation = default) =>
            throw new InvalidOperationException("a rebuild called " + name);
    }

    // ---- What is marked as shown ------------------------------------------------------

    /// <summary>A seam that hands back only words cannot say they were shown, so nothing is claimed.</summary>
    [Fact]
    public async Task ARefusalNobodySaysWasShownIsNotMarkedAsShown()
    {
        var runner = new AssistToolRunner(new NoTools(), "ICS3U", 1, AssistSurface.LocalWindow)
        {
            CourseNoun = ClassNoun.Class,
            RebuildPreviewInApp = () => Task.FromResult<string?>(Refusal),
        };
        var (answer, _) = await runner.Run(SectionVerbs.RebuildPreview("ICS3U", 1), CancellationToken.None);
        Assert.Equal(Refusal, answer.Summary);
        Assert.False(answer.ShownInTheWindow);
    }

    /// <summary>One under way is told as rebuilding, and the menu's seam is asked before the others.</summary>
    [Fact]
    public async Task ARebuildUnderWayIsToldAsRebuilding()
    {
        var runner = new AssistToolRunner(new NoTools(), "ICS3U", 1, AssistSurface.Menu)
        {
            CourseNoun = ClassNoun.Class,
            RebuildPreviewInApp = () => throw new InvalidOperationException("the wrong seam"),
            RebuildPreviewAnsweredInApp = () => Task.FromResult(PreviewAnswer.UnderWay),
        };
        var (answer, _) = await runner.Run(SectionVerbs.RebuildPreview("ICS3U", 1), CancellationToken.None);
        Assert.Equal(AssistWording.PreviewIsRebuilding("ICS3U", "1"), answer.Summary);
        Assert.False(answer.ShownInTheWindow);
    }

    /// <summary>A copy that begins while the old preview is stopping is said in the menu's own words, as one already under way is.</summary>
    [Fact]
    public async Task ACopyThatBeganMeanwhileIsSaidInTheMenusWords()
    {
        var runner = new AssistToolRunner(new NoTools(), "ICS3U", 1, AssistSurface.Menu)
        {
            CourseNoun = ClassNoun.Class,
            CourseIsBeingCopied = () => false,
            RebuildPreviewAnsweredInApp = () => Task.FromResult(new PreviewAnswer(AssistWording.CourseIsBeingCopied("ICS3U"))),
        };
        var (answer, _) = await runner.Run(SectionVerbs.RebuildPreview("ICS3U", 1), CancellationToken.None);
        Assert.Equal(AssistWording.CourseIsBeingCopiedFromTheMenu("ICS3U"), answer.Summary);
        Assert.False(answer.ShownInTheWindow);
    }

    /// <summary>The page answers "shown" only from the call that put the dialog up, and "not shown" after it otherwise.</summary>
    [Fact]
    public void ThePageSaysShownOnlyOnceTheDialogIsUp()
    {
        string shows = Body(Page, "    private async Task<ContentDialogResult?> ShowDialogSafelyAsync(");
        int asked = shows.IndexOf("var showing = dialog.ShowAsync();", StringComparison.Ordinal);
        int told = shows.IndexOf("isUp?.Invoke();", StringComparison.Ordinal);
        int waits = shows.IndexOf("return await showing;", StringComparison.Ordinal);
        Assert.True(asked >= 0 && told > asked && waits > told, "the page does not say the dialog is up between showing it and waiting on it");

        string answers = Body(Page, "    private async Task ShowAndAnswerAsync(");
        int shown = answers.IndexOf("isUp: () => decided.TrySetResult(new PreviewAnswer(sentence, IsShownInTheWindow: true))", StringComparison.Ordinal);
        int notShown = answers.IndexOf("decided.TrySetResult(new PreviewAnswer(sentence));", StringComparison.Ordinal);
        Assert.True(shown >= 0 && notShown > shown, "a refusal whose dialog failed is not answered as not shown");
    }

    /// <summary>A folder still being got ready is refused by the window itself, in the same way, wherever it is asked.</summary>
    [Fact]
    public void AFolderGettingReadyIsMarkedAsShownOnlyOnceItsDialogIsUp()
    {
        string shows = Body(Source("MainWindow.xaml.cs"), "    public async Task<bool> RefusedWhileTheFolderIsGettingReady(");
        int told = shows.IndexOf("isUp?.Invoke();", StringComparison.Ordinal);
        Assert.True(told > shows.IndexOf("}.ShowAsync();", StringComparison.Ordinal) && shows.IndexOf("await showing;", StringComparison.Ordinal) > told);
        foreach (string asks in new[] { Body(Page, "    private async void RunTheAutomatedStart("),
                                        Body(Source("MainWindow.Verbs.cs"), "    private Task<PreviewAnswer> RebuildPreviewAnsweredFor(") })
        {
            int shown = asks.IndexOf("isUp: () => decided.TrySetResult(new PreviewAnswer(notReady, IsShownInTheWindow: true))", StringComparison.Ordinal);
            Assert.True(shown >= 0 && asks.IndexOf("decided.TrySetResult(new PreviewAnswer(notReady));", StringComparison.Ordinal) > shown);
        }
    }

    /// <summary>A press nobody else answers for waits its turn, so its refusal is not lost behind another dialog.</summary>
    [Fact]
    public void ThePressesOwnRefusalWaitsItsTurn()
    {
        string answers = Body(Page, "    private async Task ShowAndAnswerAsync(");
        int nobodyElse = answers.IndexOf("if (decided is null)", StringComparison.Ordinal);
        int inTurn = answers.IndexOf("await ShowHealthDialogAsync(() => dialog);", StringComparison.Ordinal);
        Assert.True(nobodyElse >= 0 && inTurn > nobodyElse && inTurn < answers.IndexOf("return;", StringComparison.Ordinal));
    }

    /// <summary>The folder a run stopped at: marked as its dialog is made, and the mark taken back when it was not shown.</summary>
    [Fact]
    public void AFolderNotShownKeepsNoMark()
    {
        string says = Body(Page, "    private async Task SayAFolderThatCouldNotBeOpenedAsync(");
        int again = says.IndexOf("bool IsStillToBeSaid()", StringComparison.Ordinal);
        int back = says.IndexOf("NotShown();", again, StringComparison.Ordinal);
        int read = says.IndexOf("found = ThePreviewsFolderToShow() ?? _deployRun.FolderNotOpenedToShow();", StringComparison.Ordinal);
        Assert.True(again >= 0 && back > again && read > back, "a refused try keeps its mark, so it is never said");
        int shown = says.IndexOf("IsStillToBeSaid) is not null) continue;", StringComparison.Ordinal);
        Assert.True(shown > read && says.IndexOf("NotShown();", shown, StringComparison.Ordinal) > shown, "one not shown is marked as shown");
    }

    /// <summary>What a repair could not start waits once, in the line: no second wait stands before it.</summary>
    [Fact]
    public void TheRepairsRefusalKeptForCoverageWaitsOnlyInTheLine()
    {
        string raises = Body(Source("Views", "SectionDetailView.Coverage.cs"), "    private async void RaiseWhatWaitedForCoverage(");
        Assert.Equal(2, raises.Split("DialogGate.WhenFreeAsync(").Length);   // the preview that did not appear, alone
        Assert.True(raises.IndexOf("DialogGate.WhenFreeAsync(", StringComparison.Ordinal)
                    < raises.IndexOf("await SayAFolderThatCouldNotBeOpenedAsync();", StringComparison.Ordinal));
    }

    // ---- Why, on the trail --------------------------------------------------------------

    /// <summary>A deploy and a set-up, which a new course is, alike: one line, with the reason.</summary>
    [Theory]
    [InlineData("deploy.ps1")]
    [InlineData("setup.ps1")]
    public void ARunWithNoLauncherLeavesItsReasonOnce(string launcher)
    {
        var runner = new ScriptRunner();
        runner.Run(launcher, new[] { "ICS3U" }, _folder);
        Assert.Equal(ScriptRunner.FolderIsMissingAPiece, runner.LaunchProblem);
        string[] lines = File.ReadAllLines(_trail).Where(line => line.Trim().Length > 0).ToArray();
        Assert.EndsWith($"{launcher} could not be launched: the working folder has no {launcher}", Assert.Single(lines));
    }
}

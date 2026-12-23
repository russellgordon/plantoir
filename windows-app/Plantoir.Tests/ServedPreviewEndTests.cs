using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #929: a preview that was showing ends without the teacher stopping it, so
/// what the window held for it goes back. Real runs of a stub
/// <c>preview.ps1</c>, ended for real; the press table is
/// <see cref="PreviewStartRecordTests"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ServedPreviewEndTests : IDisposable
{
    // MARK: - Stored properties
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-tests", "served-end-" + Guid.NewGuid().ToString("N"));

    // MARK: - Initializer
    public ServedPreviewEndTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "trail"));
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail", "activity.txt"));
        CourseActivity.Reset();
        PreviewLeases.Reset();
        // Serves until its input is answered, so the test decides when it ends.
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "$null = [Console]::In.ReadLine()\r\nexit 1\r\n");
    }

    // MARK: - Functions
    public void Dispose()
    {
        CourseActivity.Reset();
        PreviewLeases.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>A start whose page has answered: its record is over and its lease kept, as the window keeps it.</summary>
    private ScriptRunner Serving(object window, List<string> told)
    {
        var began = PreviewStarts.Begin(_folder, "ICS3U", 1, owner: window);
        Assert.Null(began.Refusal);
        var runner = new ScriptRunner();
        runner.Run("preview.ps1", new[] { "ICS3U", "1" }, _folder);
        Assert.True(runner.IsRunning, runner.LaunchProblemDetail);
        began.Record!.Dispose();
        runner.HasBeenServing = true;
        runner.WhenAServedRunEndsByItself = () =>
        {
            told.Add("ended by itself");
            PreviewLeases.Release(began.Lease!);
        };
        return runner;
    }

    [Fact]
    public async Task AServedPreviewThatEndsByItselfHandsItsLeaseBackAndTheNextPressStarts()
    {
        var window = new object();
        var told = new List<string>();
        var runner = Serving(window, told);
        Assert.Single(PreviewLeases.Active);

        runner.Terminate();   // the process ends; nobody pressed Stop
        await runner.WaitUntilFinished();

        Assert.Equal(new[] { "ended by itself" }, told);
        Assert.Empty(PreviewLeases.Active);
        Assert.Null(PreviewStarts.Begin(_folder, "ICS3U", 1, owner: window).Refusal);
    }

    /// <summary>The teacher's own Stop hands the lease back itself, once its sweep has finished.</summary>
    [Fact]
    public async Task APreviewTheTeacherStopsIsNotSaidToHaveEndedByItself()
    {
        var told = new List<string>();
        var runner = Serving(new object(), told);
        runner.StopByUser();
        await runner.WaitUntilFinished();
        Assert.Empty(told);
        Assert.Single(PreviewLeases.Active);
    }

    /// <summary>What one served run set is not told about the next run's end.</summary>
    [Fact]
    public async Task ARunThatNeverServedSaysNothing()
    {
        var told = new List<string>();
        var runner = Serving(new object(), told);
        runner.StopByUser();
        await runner.WaitUntilFinished();

        runner.Run("preview.ps1", new[] { "ICS3U", "1" }, _folder);
        Assert.True(runner.IsRunning, runner.LaunchProblemDetail);
        Assert.Null(runner.WhenAServedRunEndsByItself);
        runner.Terminate();
        await runner.WaitUntilFinished();
        Assert.Empty(told);
    }

    /// <summary>
    /// The window asks for it the moment its page answers, and then ends the
    /// wait and hands the lease back. A source read: the view needs a window.
    /// </summary>
    [Fact]
    public void TheWindowHandsBackWhatTheServedPreviewHeld()
    {
        string source = File.ReadAllText(ViewSource());
        int serving = source.IndexOf("_previewRunner.HasBeenServing = true;", StringComparison.Ordinal);
        int opens = source.IndexOf("await OpenTheSiteAsync(", serving, StringComparison.Ordinal);
        Assert.Contains("_previewRunner.WhenAServedRunEndsByItself = () => AServedPreviewEndedByItself(servedLease);",
                        source[serving..opens]);

        int method = source.IndexOf("private void AServedPreviewEndedByItself(", StringComparison.Ordinal);
        Assert.True(method > 0, "no AServedPreviewEndedByItself");
        string body = source[method..source.IndexOf("\n    }", method, StringComparison.Ordinal)];
        Assert.Contains("if (!ReferenceEquals(_lease, servedLease)) return;", body);
        Assert.Contains("_serverWait?.Cancel();", body);
        Assert.Contains("AbandonWait();", body);
    }

    private static string ViewSource()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "windows-app", "Plantoir", "Views", "SectionDetailView.xaml.cs");
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("SectionDetailView.xaml.cs");
    }
}

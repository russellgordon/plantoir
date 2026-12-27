using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// Waits that once looked again on a clock and are now woken by the thing
/// waited for (#1022 item 2, #1126): a section's stops, the course wizard's
/// prompts, Obsidian's end. The dialogs' are in <see cref="DialogLineTests"/>.
/// </summary>
public class WaitsOnTheThingItselfTests
{
    private static readonly TimeSpan ABackstop = TimeSpan.FromSeconds(20);

    private static TaskCompletionSource AStop() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // MARK: - A section's stops

    [Fact]
    public async Task ABuildWaitsForItsOwnSectionsStopsOnly()
    {
        var sweeps = new StopSweeps();
        var mine = AStop();
        sweeps.Add("ICS3U", 1, mine.Task);
        sweeps.Add("ICS3U", 2, AStop().Task);
        sweeps.Add("MPM2D", 1, AStop().Task);

        Assert.True(await sweeps.UntilNoneIsLeftAsync("SCH3U", 1, ABackstop));
        var wait = sweeps.UntilNoneIsLeftAsync("ics3u", 1, ABackstop);
        Assert.False(wait.IsCompleted);
        mine.SetResult();
        Assert.True(await wait);
    }

    /// <summary>A stop begun during the wait is waited for too, or it would land in the build.</summary>
    [Fact]
    public async Task AStopBegunDuringTheWaitExtendsIt()
    {
        var sweeps = new StopSweeps();
        var first = AStop();
        var second = AStop();
        sweeps.Add("ICS3U", 1, first.Task);
        var wait = sweeps.UntilNoneIsLeftAsync("ICS3U", 1, TimeSpan.FromMilliseconds(400));
        sweeps.Add("ICS3U", 1, second.Task);
        first.SetResult();
        Assert.False(await wait);   // the second never ends: only the bound ends the wait
    }

    [Fact]
    public async Task AStopThatHangsHoldsABuildNoLongerThanTheBound()
    {
        var sweeps = new StopSweeps();
        sweeps.Add("ICS3U", 1, AStop().Task);
        Assert.False(await sweeps.UntilNoneIsLeftAsync("ICS3U", 1, TimeSpan.FromMilliseconds(50)));
    }

    // MARK: - The course wizard's prompts

    /// <summary>Completes when the creator has answered <paramref name="count"/> prompts, on the runner's own news.</summary>
    private static async Task Answered(NewCourseCreator creator, int count)
    {
        using var backstop = new CancellationTokenSource(ABackstop);
        while (creator.ResponsesSent < count)
        {
            Assert.False(backstop.IsCancellationRequested, $"answered {creator.ResponsesSent} of {count}");
            await Task.Yield();
        }
    }

    [Fact]
    public async Task EachPromptIsAnsweredOnceAndTheRunsEndEndsThePump()
    {
        var runner = new ScriptRunner(null);
        var creator = new NewCourseCreator(runner);
        runner.StageAsRunningForCapture([], "Reading the settings\n");
        var pump = creator.PumpAnswers();
        var sinceThePrompt = System.Diagnostics.Stopwatch.StartNew();
        runner.ReceiveOutput("Enter the course code: ");
        await Answered(creator, 1);
        Assert.True(sinceThePrompt.ElapsedMilliseconds >= 500, "answered before the output was quiet");
        runner.ReceiveOutput("\nPick a scheme\nLight Mode:");
        runner.ReceiveOutput("\nDark Mode:\nWriting the pages\n");   // drawn past before it was quiet: no prompt
        runner.ReceiveOutput("Continue?");
        await Answered(creator, 2);
        runner.FinishRunNumber(runner.CurrentRunNumber, 0);
        await pump.WaitAsync(ABackstop);
        Assert.Equal(2, creator.ResponsesSent);
    }

    // MARK: - The app's own places

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", .. parts])).Replace("\r\n", "\n");

    [Fact]
    public void NoneOfThemLooksAgainOnAClock()
    {
        Assert.DoesNotContain("Task.Delay", Source("Plantoir", "Services", "PreviewStopper.cs"));
        Assert.DoesNotContain("await Task.Delay", Source("Plantoir.Core", "Scripting", "NewCourseCreator.cs"));
        string obsidian = Source("Plantoir", "Views", "ObsidianProcesses.cs");
        int start = obsidian.IndexOf("public static async Task<bool> QuitAndWaitAsync()", StringComparison.Ordinal);
        string quitting = obsidian[start..obsidian.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Contains("await WaitUntilClosedAsync(threeSeconds.Token);", quitting);
        Assert.DoesNotContain("Task.Delay", quitting);
    }

    /// <summary>The app's own hooks act once the window is on screen, however long that takes.</summary>
    [Fact]
    public void TheAutomationHooksWaitForTheWindow()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        int start = window.IndexOf("private void RunAutomationHooks()", StringComparison.Ordinal);
        string hooks = window[start..window.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.DoesNotContain("Task.Delay", hooks);
        Assert.Equal(hooks.Split("DispatcherQueue.TryEnqueue(async () =>").Length, hooks.Split("await WindowIsUpAsync();").Length);
        start = window.IndexOf("private Task WindowIsUpAsync()", StringComparison.Ordinal);
        string isUp = window[start..window.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Contains("root.Loaded += Loaded;", isUp);
        Assert.Contains("root.IsLoaded", isUp);
    }
}

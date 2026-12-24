using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1096, the other half: a program that one thread ends while another still
/// uses it. Each test holds one side open itself, so none depends on luck.
/// </summary>
[Trait("Kind", "Process")]
public class ValuesBetweenThreadsTests
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(30);

    /// <summary>A program that stays until it is ended.</summary>
    private const string StaysOpen = "ping.exe -n 600 127.0.0.1";

    // ---- The launcher's program ----------------------------------------------------

    private static void ReadToTheEnd(ConPtyProcess launcher)
    {
        var reader = new Thread(() =>
        {
            var said = new byte[4096];
            while (launcher.ReadOutput(said) > 0) { }
        }) { IsBackground = true };
        reader.Start();
    }

    /// <summary>The run ends between a stop's look and its act: until the stop has acted, the number is still that program's.</summary>
    [Fact]
    public void AStopNeverReachesAnotherProgram()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var launcher = ConPtyProcess.Start(StaysOpen, Path.GetTempPath());
        ReadToTheEnd(launcher);
        bool? wasItsOwn = null;
        launcher.BeforeTheKillForTests = () =>
        {
            launcher.Dispose();
            wasItsOwn = launcher.IsItsNumberItsOwn;
        };
        launcher.Kill();
        Assert.True(wasItsOwn);
        Assert.False(launcher.IsItsNumberItsOwn, "let go once the stop had acted");
    }

    /// <summary>A thread that asks once the run has let the program go is answered, never stopped by an error.</summary>
    [Fact]
    public void AProgramLetGoStillAnswers()
    {
        if (!OperatingSystem.IsWindows()) return;
        var launcher = ConPtyProcess.Start("cmd.exe /c exit 3", Path.GetTempPath());
        ReadToTheEnd(launcher);
        Assert.True(launcher.WaitForExit((int)Longest.TotalMilliseconds));
        Assert.Equal(3, launcher.ExitCode);
        launcher.Dispose();
        Assert.Null(launcher.ExitCode);
        Assert.True(launcher.HasExited);
        Assert.False(launcher.WaitForExit(0));
        launcher.Kill();
    }

    // ---- The assistant's engine ----------------------------------------------------

    /// <summary>An assistant whose engine is a stand-in, and whose health answers when the test says.</summary>
    private sealed class StagedEngine : IDisposable
    {
        private readonly object _guard = new();
        private readonly List<Process> _started = [];
        private readonly List<TaskCompletionSource<bool>> _asked = [];
        private readonly SemaphoreSlim _askedOnceMore = new(0);

        internal LocalModel Model { get; }

        internal StagedEngine() => Model = new LocalModel(AssistModelTier.Small)
        {
            StartsTheServerForTests = info =>
            {
                info.FileName = "ping.exe";
                info.ArgumentList.Clear();
                foreach (string argument in new[] { "-n", "600", "127.0.0.1" }) info.ArgumentList.Add(argument);
                Process started = Process.Start(info)!;
                // A hold of the test's own: the assistant lets its one go. The
                // handle is opened now, while the number is surely its own, and
                // the clean-up ends the program by it, never by the number.
                Process mine = Process.GetProcessById(started.Id);
                _ = mine.SafeHandle;
                lock (_guard) _started.Add(mine);
                return started;
            },
            AnswersItsHealthForTests = () =>
            {
                var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_guard) _asked.Add(answer);
                _askedOnceMore.Release();
                return answer.Task;
            },
        };

        internal Task<bool> Start(CancellationToken closing) =>
            Model.TryStartServerProcessAsync("engine", "model", threads: 2, useGpu: false, closing);

        internal async Task IsAskedForItsHealth() => Assert.True(await _askedOnceMore.WaitAsync(Longest));

        internal void Answers(int asking, bool healthy)
        {
            TaskCompletionSource<bool> answer;
            lock (_guard) answer = _asked[asking];
            answer.SetResult(healthy);
        }

        internal Process Started(int number) { lock (_guard) return _started[number]; }

        public void Dispose()
        {
            Model.Stop();
            lock (_guard)
            {
                foreach (Process one in _started)
                {
                    try { one.Kill(); } catch (InvalidOperationException) { }
                    one.Dispose();
                }
            }
        }
    }

    /// <summary>The window closes while the engine is still starting: the start ends quietly.</summary>
    [Fact]
    public async Task AnEngineStoppedWhileItStartsIsNoFault()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var engine = new StagedEngine();
        Task<bool> starting = engine.Start(CancellationToken.None);
        await engine.IsAskedForItsHealth();
        engine.Model.Stop();
        engine.Answers(0, healthy: false);
        Assert.False(await starting.WaitAsync(Longest));
        Assert.False(engine.Model.IsRunning());
        await engine.Started(0).WaitForExitAsync().WaitAsync(Longest);
    }

    /// <summary>A start called off never leaves its engine running.</summary>
    [Fact]
    public async Task AStartCalledOffEndsItsOwnEngine()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var engine = new StagedEngine();
        using var closing = new CancellationTokenSource();
        Task<bool> starting = engine.Start(closing.Token);
        await engine.IsAskedForItsHealth();
        closing.Cancel();
        engine.Answers(0, healthy: false);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting.WaitAsync(Longest));
        await engine.Started(0).WaitForExitAsync().WaitAsync(Longest);
    }

    /// <summary>An earlier start that ends late lets go of its own engine only.</summary>
    [Fact]
    public async Task AnEarlierStartNeverLetsGoOfALaterEngine()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var engine = new StagedEngine();
        using var closing = new CancellationTokenSource();
        Task<bool> earlier = engine.Start(closing.Token);
        await engine.IsAskedForItsHealth();
        Task<bool> later = engine.Start(CancellationToken.None);
        await engine.IsAskedForItsHealth();
        closing.Cancel();
        engine.Answers(0, healthy: false);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => earlier.WaitAsync(Longest));
        engine.Answers(1, healthy: true);
        Assert.True(await later.WaitAsync(Longest));
        Assert.True(engine.Model.IsRunning(), "the later engine is still kept, so closing the window ends it");
    }

    /// <summary>An engine is looked at and ended by one thread at a time: the start's own ending holds the gate the window's close waits at.</summary>
    [Fact]
    public async Task AnEngineIsEndedByOneThreadAtATime()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var engine = new StagedEngine();
        using var closing = new CancellationTokenSource();
        bool? held = null;
        engine.Model.BeforeTheEngineIsEndedForTests = () => held = engine.Model.IsHeldForAnEnding;
        Task<bool> starting = engine.Start(closing.Token);
        await engine.IsAskedForItsHealth();
        closing.Cancel();
        engine.Answers(0, healthy: false);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting.WaitAsync(Longest));
        Assert.True(held);
    }

    // ---- The assistant's tools -----------------------------------------------------

    private sealed class CountedTools : IAsyncDisposable
    {
        internal int TimesEnded { get; private set; }

        public ValueTask DisposeAsync()
        {
            TimesEnded++;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Tools that answer once the window has closed are ended, and the window goes no further; while it is open they are left alone.</summary>
    [Fact]
    public async Task ToolsThatAnswerAsTheWindowClosesAreEnded()
    {
        var tools = new CountedTools();
        using var closing = new CancellationTokenSource();
        Assert.False(await ToolsThatAnswerTooLate.EndedAsync(tools, closing.Token));
        Assert.Equal(0, tools.TimesEnded);
        closing.Cancel();
        Assert.True(await ToolsThatAnswerTooLate.EndedAsync(tools, closing.Token));
        Assert.Equal(1, tools.TimesEnded);
        Assert.True(await ToolsThatAnswerTooLate.EndedAsync(null, closing.Token), "none answered, and the window is closed all the same");
    }

    /// <summary>The assistant's window asks that as soon as its tools answer, and says nothing of an engine its closing stopped.</summary>
    [Fact]
    public void TheAssistantsWindowAsksWhetherItHasClosed()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "AssistWindow.xaml.cs"));
        int engine = window.IndexOf("!await _model.Start(null, _closing.Token)", StringComparison.Ordinal);
        int closed = window.IndexOf("if (_closing.IsCancellationRequested) return;", engine, StringComparison.Ordinal);
        int blamed = window.IndexOf("engine would not start", engine, StringComparison.Ordinal);
        int start = window.IndexOf("_tools = await McpClient.Start(", engine, StringComparison.Ordinal);
        int asked = window.IndexOf("if (await ToolsThatAnswerTooLate.EndedAsync(_tools, _closing.Token)) return;", start, StringComparison.Ordinal);
        int used = window.IndexOf("await _tools.Tools(", start, StringComparison.Ordinal);
        Assert.True(engine >= 0 && engine < closed && closed < blamed, "a closed window blames no engine");
        Assert.True(blamed < start && start < asked && asked < used, "asked before the tools are used");
    }
}

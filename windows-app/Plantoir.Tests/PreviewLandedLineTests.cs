using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1011: the preview opens when the website builder says its site has landed
/// (<c>app-rules.json → previewPorts.theSiteHasLanded</c>), never on a timer,
/// a look at a file or a guess, and a run that never says so still opens.
///
/// <para>The wait is the app's own (<see cref="PreviewWait"/>), its clock and
/// its waiting handed in, so no test here waits out a real second: a bound
/// passes when the test says so. A timer put back into it turns
/// <c>OnlyTheLineOpensThePreview</c> red.</para>
/// </summary>
/// <remarks>Serialized: a run ending writes a line to the activity trail, whose path is process-wide.</remarks>
[Collection(SharedActivityState.Name)]
public sealed class PreviewLandedLineTests : IDisposable
{
    internal const string Launch = "Launching Quartz preview on http://localhost:8101\r\n";
    internal const string Announced = OutputParsers.PreviewAnnouncementMarker + "http://localhost:8101\r\n";
    internal const string Server = "Started a Quartz server listening at http://localhost:8101\r\n";
    internal const string Landed = "PLANTOIR_SITE_LANDED: {\"course\":\"ICS3U\",\"section\":1}\r\n";

    private static JsonNode Rule => ContractLoader.LoadJson("app-rules.json")["previewPorts"]!["theSiteHasLanded"]!;

    private readonly string _trailPath = Path.Combine(Path.GetTempPath(), $"plantoir-trail-{Guid.NewGuid():N}.txt");

    public PreviewLandedLineTests() => ActivityTrail.SetCustomLogPathForTesting(_trailPath);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { File.Delete(_trailPath); } catch { }
    }

    // ---- The contract -----------------------------------------------------

    [Fact]
    public void TheMarkerIsTheContractsAndWhatTheBuilderPrints()
    {
        Assert.Equal(Rule["marker"]!.ToString(), PreviewLanding.Marker);
        string builder = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "scripts", "build_site.py"));
        Assert.Contains($"SITE_LANDED_MARKER = \"{PreviewLanding.Marker}\"", builder);
        Assert.True(PreviewLanding.SaysThisRunsSiteHasLanded(Rule["shape"]!.ToString(), new[] { "ICS4U", "1" }));
    }

    [Fact]
    public void EveryCaseOfWhatTheWaitDoesNext()
    {
        var cases = Rule["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            string step = PreviewLanding.NextStep(c!["launched"]!.GetValue<bool>(), c["landed"]!.GetValue<bool>(),
                                                  c["runIsOver"]!.GetValue<bool>(), c["secondsOfSilence"]?.GetValue<int>()).ToString();
            Assert.True(c["expect"]!.ToString() == char.ToLowerInvariant(step[0]) + step[1..], $"{c["name"]}: {step}");
        }
    }

    [Fact]
    public void EveryCaseOfWhatTheLineIs()
    {
        var cases = Rule["lineCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var runner = new ScriptRunner();
            foreach (var piece in c!["pieces"]!.AsArray()) runner.ReceiveOutput(piece!.ToString());
            Assert.True(c["landed"]!.GetValue<bool>() == runner.HasAnnouncedSiteLanded, c["name"]!.ToString());
        }
    }

    // ---- The line, as it arrives ------------------------------------------

    [Fact]
    public void TheLineCountsOnceAllOfItIsThereThoughItsEndIsHeldBack()
    {
        // The last line before a quiet server; ConPTY can hold its end back
        // until the next drawing (#623, #661).
        var runner = new ScriptRunner();
        string line = Landed.TrimEnd();
        for (int cut = 1; cut < line.Length; cut++)
            Assert.False(PreviewLanding.SaysThisRunsSiteHasLanded(line[..cut], Array.Empty<string>()), line[..cut]);
        runner.ReceiveOutput(line[..^4]);
        Assert.False(runner.HasAnnouncedSiteLanded);
        runner.ReceiveOutput(line[^4..]);
        Assert.True(runner.HasAnnouncedSiteLanded);
    }

    [Fact]
    public void TheLineWakesTheWatchOnceAndASecondOneChangesNothing()
    {
        var runner = new ScriptRunner();
        using (var watch = runner.WatchTheStanding())
        {
            runner.ReceiveOutput(Landed);
            Assert.True(watch.HasChanged.IsCompleted, "the landed line did not wake the wait");
        }
        DateTime? first = runner.SiteLandedAt;
        using var again = runner.WatchTheStanding();
        runner.ReceiveOutput(Landed);
        Assert.False(again.HasChanged.IsCompleted);
        Assert.Equal(first, runner.SiteLandedAt);
    }

    [Fact]
    public void ANewRunForgetsTheLastRunsLine()
    {
        string emptyFolder = Directory.CreateTempSubdirectory("plantoir-1011-").FullName;
        try
        {
            var runner = new ScriptRunner();
            runner.ReceiveOutput(Landed);
            Assert.True(runner.HasAnnouncedSiteLanded);
            runner.Run("preview.ps1", new[] { "ICS3U", "1" }, emptyFolder);
            Assert.False(runner.HasAnnouncedSiteLanded);
        }
        finally { Directory.Delete(emptyFolder, true); }
    }

    [Fact]
    public void ALineForAnotherSectionIsNotThisRuns()
    {
        string line = Landed.TrimEnd();
        Assert.True(PreviewLanding.SaysThisRunsSiteHasLanded(line, new[] { "ICS3U", "1", "--port", "8101" }));
        Assert.False(PreviewLanding.SaysThisRunsSiteHasLanded(line, new[] { "ICS3U", "2" }));
        Assert.False(PreviewLanding.SaysThisRunsSiteHasLanded(line, new[] { "ICS4U", "1" }));
    }

    [Fact]
    public void TheConsoleLeavesTheLineOut()
    {
        var runner = new ScriptRunner();
        runner.ReceiveOutput(Server + Landed + "Rebuilding\r\n");
        Assert.DoesNotContain("SITE_LANDED", runner.Transcript.DisplayText);
        Assert.Contains("Started a Quartz server", runner.Transcript.DisplayText);
        Assert.Contains("Rebuilding", runner.Transcript.DisplayText);
    }

    [Fact]
    public void TheLauncherHandsTheBuildersOutputStraightThrough()
    {
        string[] launcher = File.ReadAllLines(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"));
        int runs = Array.FindIndex(launcher, line => line.StartsWith("& $py -u ", StringComparison.Ordinal)
                                                     && line.Contains("'build_site.py'", StringComparison.Ordinal));
        Assert.True(runs >= 0, "preview.ps1 no longer runs the builder unbuffered on a line of its own");
        Assert.EndsWith("'build_site.py') @argList", launcher[runs].TrimEnd());   // no pipe, no redirection
    }

    // ---- The wait ---------------------------------------------------------

    /// <summary>The app's wait, run with a clock the test moves.</summary>
    private sealed class WaitUnderTest : IDisposable
    {
        private readonly SemaphoreSlim _waits = new(0);
        private readonly CancellationTokenSource _letGo = new();
        private TaskCompletionSource _boundPassed = new();
        private TimeSpan _ahead;
        private Task<PreviewWait.Outcome>? _outcome;

        public ScriptRunner Runner { get; } = new();
        public Func<bool> Answers { get; set; } = () => true;
        public int Asked { get; private set; }

        /// <summary>How long the wait now under way would last by itself; null: for ever.</summary>
        public TimeSpan? Bound { get; private set; }

        public void Start() => _outcome = PreviewWait.UntilTheSiteAnswersAsync(
            Runner, (address, stop) => { Asked++; return Task.FromResult(Answers()); }, _letGo.Token,
            () => DateTime.UtcNow + _ahead, UntilTheRunChanges);

        private async Task UntilTheRunChanges(ScriptRunner.StandingWatch watch, TimeSpan? bound, CancellationToken stop)
        {
            var passed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stopping = stop.Register(() => passed.TrySetResult());
            _boundPassed = passed;
            Bound = bound;
            _waits.Release();
            await Task.WhenAny(watch.HasChanged, passed.Task);
        }

        /// <summary>True once it waits again; false when it has ended. The minute is only a guard.</summary>
        public async Task<bool> WaitsAgain()
        {
            Task waits = _waits.WaitAsync();
            Task first = await Task.WhenAny(waits, _outcome!, Task.Delay(TimeSpan.FromMinutes(1)));
            Assert.True(first == waits || first == _outcome, "the wait neither waited nor ended");
            return first == waits;
        }

        /// <summary>One line that changes how the run stands, and the wait's answer to it.</summary>
        public async Task<bool> Says(string line)
        {
            Runner.ReceiveOutput(line);
            return await WaitsAgain();
        }

        public async Task<bool> TheBoundPasses()
        {
            Assert.NotNull(Bound);
            _ahead += Bound.Value + TimeSpan.FromSeconds(1);
            _boundPassed.TrySetResult();
            return await WaitsAgain();
        }

        public void LetGo() => _letGo.Cancel();

        public async Task<PreviewWait.Outcome> Ends()
        {
            Assert.True(await Task.WhenAny(_outcome!, Task.Delay(TimeSpan.FromMinutes(1))) == _outcome, "the wait never ended");
            return await _outcome!;
        }

        public void Dispose() { _letGo.Cancel(); _letGo.Dispose(); }
    }

    private static async Task<WaitUnderTest> AWait(params string[] lines)
    {
        var wait = new WaitUnderTest();
        wait.Runner.StageAsRunningForCapture(Array.Empty<TaskMilestone>(), "Checking the course\r\n");
        wait.Start();
        Assert.True(await wait.WaitsAgain());
        foreach (string line in lines) Assert.True(await wait.Says(line), "the wait ended at: " + line);
        return wait;
    }

    [Fact]
    public async Task OnlyTheLineOpensThePreview()
    {
        using var wait = await AWait(Announced, Launch);
        Assert.Null(wait.Bound);   // while it builds, nothing but the run itself wakes it
        Assert.True(await wait.Says(Server));
        // Only the quiet bound, never a look every so often.
        Assert.InRange(wait.Bound!.Value, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(45));
        Assert.Equal(0, wait.Asked);   // the site would have answered: nobody asked

        Assert.False(await wait.Says(Landed));
        var outcome = await wait.Ends();
        Assert.Equal(PreviewWait.Ending.Answers, outcome.Ending);
        Assert.Equal(new Uri("http://127.0.0.1:8101/"), outcome.Address);
        Assert.Equal(1, wait.Asked);
    }

    [Fact]
    public async Task ALineBeforeTheLaunchLineOpensNothingYet()
    {
        using var wait = await AWait(Announced, Landed);
        Assert.Equal(0, wait.Asked);
        Assert.False(await wait.Says(Launch));
        Assert.Equal(PreviewWait.Ending.Answers, (await wait.Ends()).Ending);
    }

    [Fact]
    public async Task AnOlderLaunchersPreviewOpensOnceTheQuietHasRunOut()
    {
        using var wait = await AWait(Announced, Launch, Server);
        Assert.Equal(0, wait.Asked);
        Assert.False(await wait.TheBoundPasses());
        Assert.Equal(PreviewWait.Ending.Answers, (await wait.Ends()).Ending);
        Assert.Equal(1, wait.Asked);
        Assert.False(wait.Runner.HasAnnouncedSiteLanded);
    }

    [Fact]
    public async Task WithNoLineAndNoAnswerItIsAskedOnceThenGivenUp()
    {
        using var wait = await AWait(Announced, Launch, Server);
        var refused = new HttpRequestException("refused");
        wait.Answers = () => throw refused;
        Assert.False(await wait.TheBoundPasses());
        var outcome = await wait.Ends();
        Assert.Equal(PreviewWait.Ending.GaveUp, outcome.Ending);
        Assert.Equal(PreviewReachability.Step.GiveUpSilence, outcome.Why);
        Assert.Same(refused, outcome.LastAttempt);
        Assert.Equal(1, wait.Asked);
    }

    [Fact]
    public async Task ALandedSiteThatDoesNotAnswerYetIsAskedAgain()
    {
        using var wait = await AWait(Announced, Launch, Server);
        int answersAt = 3;
        wait.Answers = () => wait.Asked >= answersAt;
        Assert.True(await wait.Says(Landed));
        Assert.Equal(PreviewWait.BeforeAskingAgain, wait.Bound);
        Assert.True(await wait.TheBoundPasses());
        Assert.False(await wait.TheBoundPasses());
        Assert.Equal(PreviewWait.Ending.Answers, (await wait.Ends()).Ending);
        Assert.Equal(answersAt, wait.Asked);
    }

    [Fact]
    public async Task ALandedSiteThatNeverAnswersIsGivenUpAfterTheQuiet()
    {
        using var wait = await AWait(Announced, Launch, Server);
        wait.Answers = () => false;
        bool waits = await wait.Says(Landed);
        int turns = 0;
        while (waits && turns < 100) { turns++; waits = await wait.TheBoundPasses(); }
        Assert.False(waits, "a site that never answers was asked for ever");
        var outcome = await wait.Ends();
        Assert.Equal(PreviewWait.Ending.GaveUp, outcome.Ending);
        Assert.Equal(PreviewReachability.Step.GiveUpSilence, outcome.Why);
        Assert.True(wait.Asked > 10, $"asked {wait.Asked} times in 45 seconds");
    }

    [Fact]
    public async Task ARunThatEndsBeforeItsLineOpensNothing()
    {
        using var wait = await AWait(Announced, Launch, Server);
        wait.Runner.FinishRunNumber(wait.Runner.CurrentRunNumber, 1);
        Assert.Equal(PreviewWait.Ending.RunIsOver, (await wait.Ends()).Ending);
        Assert.Equal(0, wait.Asked);
    }

    [Fact]
    public async Task ARunThatNeverStartedEndsTheWait()
    {
        string emptyFolder = Directory.CreateTempSubdirectory("plantoir-1011-").FullName;
        try
        {
            using var wait = new WaitUnderTest();
            wait.Runner.Run("preview.ps1", new[] { "ICS3U", "1" }, emptyFolder);
            wait.Start();
            Assert.Equal(PreviewWait.Ending.CouldNotStart, (await wait.Ends()).Ending);
        }
        finally { Directory.Delete(emptyFolder, true); }
    }

    [Fact]
    public async Task AWaitThatIsLetGoOpensNothing()
    {
        using var wait = await AWait(Announced, Launch, Server);
        wait.LetGo();
        Assert.Equal(PreviewWait.Ending.LetGo, (await wait.Ends()).Ending);
        Assert.Equal(0, wait.Asked);
    }
}

/// <summary>
/// #1011 with a real launcher process: a stand-in <c>preview.ps1</c> under the
/// real pseudo console, whose screen can hold a line's end back. The stand-in
/// goes on when the test tells it to, never after a time.
/// </summary>
[Trait("Kind", "Process")]
[Collection(SharedActivityState.Name)]
public sealed class PreviewLandedLineStandInTests : IDisposable
{
    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-1011-stand-in-");
    private readonly string _goOnName = $"plantoir-1011-go-on-{Guid.NewGuid():N}";
    private readonly string _endName = $"plantoir-1011-end-{Guid.NewGuid():N}";
    private readonly EventWaitHandle _goOn;
    private readonly EventWaitHandle _end;
    private readonly ScriptRunner _runner = new();
    private int _asked;

    public PreviewLandedLineStandInTests()
    {
        _goOn = new EventWaitHandle(false, EventResetMode.ManualReset, _goOnName);
        _end = new EventWaitHandle(false, EventResetMode.ManualReset, _endName);
    }

    public void Dispose()
    {
        // A test that failed part way still lets its stand-in go.
        _goOn.Set();
        _end.Set();
        _goOn.Dispose();
        _end.Dispose();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static string Print(string line) => $"Write-Output '{line.TrimEnd()}'\r\n";

    private static string WaitFor(string handle) => $"[void][Threading.EventWaitHandle]::OpenExisting('{handle}').WaitOne()\r\n";

    /// <summary>Starts the stand-in and the app's own wait on it, real clock and all.</summary>
    private Task<PreviewWait.Outcome> Preview(string launcher)
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), launcher + WaitFor(_endName) + "exit 0\r\n");
        _runner.Run("preview.ps1", new[] { "ICS3U", "1" }, _folder);
        Assert.Null(_runner.LaunchProblem);
        return PreviewWait.UntilTheSiteAnswersAsync(_runner, (address, stop) =>
        {
            Interlocked.Increment(ref _asked);
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    private async Task TheServerLineHasBeenRead()
    {
        while (true)
        {
            using var watch = _runner.WatchTheStanding();
            if (_runner.ServerStartedAt is not null) return;
            Assert.True(await watch.UntilItChangesAsync(TimeSpan.FromMinutes(1), CancellationToken.None),
                        "the stand-in's server line never came");
        }
    }

    private async Task OpensOnTheLine(Task<PreviewWait.Outcome> waiting)
    {
        // Two minutes is a guard: without the line the wait itself ends after 45 quiet seconds.
        Assert.True(await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromMinutes(2))) == waiting, "the preview never opened");
        Assert.Equal(PreviewWait.Ending.Answers, (await waiting).Ending);
        Assert.True(_runner.HasAnnouncedSiteLanded, "it opened on the quiet bound: the landed line was not read");
        Assert.True(_runner.IsRunning);
        Assert.Equal(1, Volatile.Read(ref _asked));
        _end.Set();
        Task<bool> finished = _runner.WaitUntilFinished();
        Assert.True(await Task.WhenAny(finished, Task.Delay(TimeSpan.FromMinutes(1))) == finished, "the stand-in never ended");
    }

    [Fact]
    public async Task TheLineIsReadWhenItIsTheLastThingAQuietLauncherSays() =>
        await OpensOnTheLine(Preview(Print(PreviewLandedLineTests.Announced) + Print(PreviewLandedLineTests.Launch)
            + Print(PreviewLandedLineTests.Server) + Print(PreviewLandedLineTests.Landed)));

    [Fact]
    public async Task ALateLineIsWaitedFor()
    {
        var waiting = Preview(Print(PreviewLandedLineTests.Announced) + Print(PreviewLandedLineTests.Launch)
            + Print(PreviewLandedLineTests.Server) + WaitFor(_goOnName) + Print(PreviewLandedLineTests.Landed));
        await TheServerLineHasBeenRead();
        Assert.Equal(0, Volatile.Read(ref _asked));
        _goOn.Set();
        await OpensOnTheLine(waiting);
    }

    [Fact]
    public async Task ALinePrintedTwiceOpensOnce() =>
        await OpensOnTheLine(Preview(Print(PreviewLandedLineTests.Announced) + Print(PreviewLandedLineTests.Launch)
            + Print(PreviewLandedLineTests.Server) + Print(PreviewLandedLineTests.Landed) + Print(PreviewLandedLineTests.Landed)));

    [Fact]
    public async Task ALineForAnotherSectionOpensNothing()
    {
        // The server line comes after it, so once that has been read, so has it.
        string another = PreviewLandedLineTests.Landed.Replace("\"section\":1", "\"section\":2", StringComparison.Ordinal);
        var waiting = Preview(Print(PreviewLandedLineTests.Announced) + Print(PreviewLandedLineTests.Launch) + Print(another)
            + Print(PreviewLandedLineTests.Server) + WaitFor(_goOnName) + Print(PreviewLandedLineTests.Landed));
        await TheServerLineHasBeenRead();
        Assert.False(_runner.HasAnnouncedSiteLanded);
        Assert.Equal(0, Volatile.Read(ref _asked));
        _goOn.Set();
        await OpensOnTheLine(waiting);
    }
}

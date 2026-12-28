using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.Tests;

/// <summary>
/// The set-up engine (#903) in a home folder of the test's own, against a
/// stand-in for everything outside it: no program is run, nothing is
/// downloaded, and the account's own search path is never read or written.
/// </summary>
public class SetUpRunnerTests : IDisposable
{
    private static readonly AssistantSetUpAgent Codex = AssistantSetUp.Codex;
    private static readonly AssistantSetUpAgent Claude = AssistantSetUp.Claude;
    private static readonly AssistantSetUpAgent Copilot = AssistantSetUp.Copilot;
    private const string CopilotProgram = ".local/bin/copilot.exe";
    private static readonly string CopilotArchiveName = Path.GetFileName(Copilot.Recipe!.InstallerAddress.AbsolutePath);
    private const string CodexProgram = "AppData/Local/Programs/OpenAI/Codex/bin/codex.exe";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-set-up-");
    private readonly SetUpPlaces _places;
    private readonly StandIn _world = new();
    private readonly List<SetUpTrailLine> _trail = [];

    public SetUpRunnerTests()
    {
        _places = new SetUpPlaces(Path.Combine(_root, "home"), Path.Combine(_root, "roaming"), "teacher",
                                  Path.Combine(_root, "state"), Path.Combine(_root, "temporary"));
        Directory.CreateDirectory(_places.InHome("AppData/Local"));
        Directory.CreateDirectory(_places.Temporary);
        _world.Run = _ => LikeCodex();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    /// <summary>Everything outside the home folder, and what was asked of it in order.</summary>
    private sealed class StandIn : ISetUpWorld
    {
        public readonly List<string> Asked = [];
        public readonly List<SetUpCommand> Commands = [];
        public string? Silent;
        public SetUpFetched Fetched = SetUpFetched.Of("exit 0"u8.ToArray());
        public Func<CancellationToken, Task<SetUpExit>> RunLater;
        public Func<SetUpCommand, SetUpExit> Run = _ => new SetUpExit(SetUpRunEnding.Exited);
        public Func<string, string, bool> Signed = (_, _) => true;
        public string? UserPath = @"C:\Tools;%USERPROFILE%\bin";

        public StandIn()
        {
            RunLater = _ => Task.FromResult(Run(Commands[^1]));
            Checksums = () => SetUpFetched.Of(Encoding.UTF8.GetBytes($"{new string('0', 64)}  another-{CopilotArchiveName}\n{ChecksumLine()}"));
        }

        public Task<bool> AnswersAsync(string host, CancellationToken stop)
        {
            Asked.Add("ask " + host);
            return Task.FromResult(host != Silent);
        }

        public Func<CancellationToken, Task> WhileFetching = _ => Task.CompletedTask;

        public async Task<SetUpFetched> FetchAsync(Uri address, IReadOnlyList<string> allowedAddresses, CancellationToken stop)
        {
            Asked.Add("fetch " + address);
            await WhileFetching(stop);
            return address == Copilot.Recipe!.Archive!.Checksums ? Checksums() : Fetched;
        }

        private byte[]? _packed;

        /// <summary>GitHub's SHA256SUMS.txt for <see cref="Archive"/>, in its own form (read 2026-12-27): the other PCs' archive first.</summary>
        public Func<SetUpFetched> Checksums;

        /// <summary>The archive's own checksum, and its name as the maker publishes it.</summary>
        public string ChecksumLine()
        {
            _packed = Packed();
            return $"{Convert.ToHexString(SHA256.HashData(_packed)).ToLowerInvariant()}  {CopilotArchiveName}\n";
        }

        private byte[] Packed()
        {
            using var whole = new MemoryStream();
            using (var zip = new ZipArchive(whole, ZipArchiveMode.Create, leaveOpen: true))
                foreach (string name in Archive ?? [])
                {
                    using var words = new StreamWriter(zip.CreateEntry(name).Open());
                    words.Write("a program");
                }
            return whole.ToArray();
        }

        /// <summary>What the maker's archive holds, by name; null for a download that is refused.</summary>
        public string[]? Archive = ["copilot.exe"];
        public SetUpDownload NotDownloaded = new("answer 404");
        public Func<CancellationToken, Task> WhileDownloading = _ => Task.CompletedTask;

        /// <summary>What happens to the archive between its maker and this PC.</summary>
        public Func<byte[], byte[]> OnTheWay = bytes => bytes;

        public async Task<SetUpDownload> DownloadAsync(Uri address, IReadOnlyList<string> allowedAddresses, string toFile, TimeSpan longest, CancellationToken stop)
        {
            Asked.Add("download " + address.AbsolutePath.Split('/')[^1].Split('-')[0]);
            await WhileDownloading(stop);
            if (Archive is null) return NotDownloaded;
            // The bytes the checksum was worked out from: an archive holds the time it was made.
            await File.WriteAllBytesAsync(toFile, OnTheWay(_packed ?? Packed()), stop);
            return new SetUpDownload();
        }

        public Task<SetUpExit> RunAsync(SetUpCommand command, TimeSpan longest, CancellationToken stop)
        {
            Asked.Add("run");
            Commands.Add(command);
            return RunLater(stop);
        }

        public bool IsSignedBy(string program, string organisation)
        {
            Asked.Add("check " + Path.GetFileName(program));
            return Signed(program, organisation);
        }

        public string? ReadUserPath() => UserPath;
        public void WriteUserPath(string? value) => UserPath = value;
    }

    private void Put(string relative)
    {
        string path = _places.InHome(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "a program");
    }

    /// <summary>What OpenAI's set-up leaves (read 2026-12-25): its programs, its package, and its folder first on the search path.</summary>
    private SetUpExit LikeCodex(int code = 0)
    {
        Put(CodexProgram);
        Put("AppData/Local/Programs/OpenAI/Codex/bin/codex-code-mode-host.exe");
        Put(".codex/packages/standalone/releases/1/codex.exe");
        _world.UserPath = _places.InHome("AppData/Local/Programs/OpenAI/Codex/bin") + ";" + _world.UserPath;
        return new SetUpExit(SetUpRunEnding.Exited, code);
    }

    private SetUpRecord Record => new(_places, _world);

    private string[] InTheHome() => Directory.EnumerateFileSystemEntries(_places.Home, "*", SearchOption.AllDirectories)
        .Select(path => Path.GetRelativePath(_places.Home, path)).Order(StringComparer.Ordinal).ToArray();

    private SetUpRunner Runner(AssistantSetUpAgent? agent = null) =>
        new((agent ?? Codex).Recipe!, AssistantSetUp.RecordKind, _places, _world);

    private AssistantSetUpCentre Centre(bool settleIsPending = false, Func<string, bool>? opens = null) =>
        new(_places, _world,
            key => File.Exists(_places.InHome(AssistantSetUp.Agents.Single(agent => agent.Key == key).Recipe!.Programs[0].Path)),
            opens ?? (_ => true), line => { lock (_trail) _trail.Add(line); }, settleIsPending);

    // ---- The steps, in order ------------------------------------------------------

    [Fact]
    public async Task TheStepsAreTheContractsInItsOrder()
    {
        JsonNode? whileRunning = null;
        _world.Run = _ =>
        {
            whileRunning = JsonNode.Parse(File.ReadAllText(Path.Combine(_places.State, "record.json")))![0];
            return LikeCodex();
        };
        var phases = new List<SetUpPhase>();
        SetUpOutcome outcome = await Runner().PerformAsync(phases.Add);

        Assert.Equal(new SetUpOutcome(SetUpEnding.Finished), outcome);
        Assert.Equal(["ask chatgpt.com", "ask releases.openai.com", "fetch https://chatgpt.com/codex/install.ps1", "run",
                      "check codex.exe", "check codex-code-mode-host.exe"], _world.Asked);
        Assert.Equal([SetUpPhase.Checking], phases);
        // The record was there before anything ran, with what was there then.
        Assert.Equal("installing", whileRunning!["state"]!.ToString());
        Assert.Contains("AppData", whileRunning["before"]!["existing"]!.AsArray().Select(path => path!.ToString()));

        SetUpRecordEntry entry = Record.EntryFor("codex")!;
        Assert.Equal(SetUpRecordState.Installed, entry.State);
        Assert.Null(entry.Before);
        Assert.Equal(Codex.Recipe!.Removes, entry.Created);
        Assert.Equal(["AppData/Local/Programs", "AppData/Local/Programs/OpenAI", "AppData/Local/Programs/OpenAI/Codex", ".codex", ".codex/packages"], entry.CreatedFolders);
        Assert.Equal(Codex.Recipe.PathEntries, entry.PathEntries);
        Assert.DoesNotContain("home", File.ReadAllText(Path.Combine(_places.State, "record.json")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
    }

    [Fact]
    public async Task TheSetUpSeesOnlyWhatPlantoirGivesItAndIsTheMakersOwn()
    {
        byte[] theirs = "# the maker's own\r\nexit 0"u8.ToArray();
        _world.Fetched = SetUpFetched.Of(theirs);
        byte[]? run = null;
        _world.Run = command =>
        {
            run = File.ReadAllBytes(Path.Combine(command.WorkingFolder, "set-up.ps1"));
            return LikeCodex();
        };
        await Runner().PerformAsync(_ => { });

        SetUpCommand command = Assert.Single(_world.Commands);
        Assert.Equal(theirs, run);
        Assert.Equal(SetUpRunner.ChildEnvironmentNames.Append("CODEX_NON_INTERACTIVE").Order(StringComparer.Ordinal),
                     command.Environment.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(command.WorkingFolder, command.Environment["TEMP"]);
        Assert.EndsWith(@"\WindowsPowerShell\v1.0\powershell.exe", command.Program);
        Assert.Contains("-NonInteractive", command.Arguments);
        Assert.DoesNotContain(command.Arguments, argument => argument.Contains(_root, StringComparison.OrdinalIgnoreCase));
    }

    // ---- GitHub Copilot: its own program, in an archive (ruling 245.2) --------------------------

    /// <summary>What GitHub's program does the first time it starts (measured on a PC, 2026-12-25).</summary>
    private SetUpExit LikeCopilot(int code = 0)
    {
        Put("AppData/Local/copilot/pkg/win32-x64/1/index.js");
        return new SetUpExit(SetUpRunEnding.Exited, code);
    }

    [Fact]
    public async Task CopilotIsGitHubsProgramAndNothingElse()
    {
        Put(".copilot/config.json");
        string[] before = InTheHome();
        string? path = _world.UserPath;
        _world.Archive = ["copilot.exe", "something-else.exe"];
        string? state = null;
        _world.Run = _ => { state = Record.EntryFor("copilot")!.State.ToString(); return LikeCopilot(); };

        Assert.Equal(new SetUpOutcome(SetUpEnding.Finished), await Runner(Copilot).PerformAsync(_ => { }));

        // GitHub's before it is started, not after; nothing of Windows PowerShell's is run.
        Assert.Equal(["ask github.com", "ask release-assets.githubusercontent.com",
                      "fetch https://github.com/github/copilot-cli/releases/latest/download/SHA256SUMS.txt", "download copilot", "check copilot.exe", "run", "check copilot.exe"], _world.Asked);
        SetUpCommand command = Assert.Single(_world.Commands);
        Assert.Equal((_places.InHome(CopilotProgram), "--version"), (command.Program, Assert.Single(command.Arguments)));
        Assert.Equal(SetUpRunner.ChildEnvironmentNames.Append("COPILOT_HOME").Order(StringComparer.Ordinal), command.Environment.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(command.WorkingFolder, command.Environment["COPILOT_HOME"]);
        Assert.Equal("Installing", state);
        Assert.Equal(path, _world.UserPath);
        Assert.DoesNotContain(InTheHome(), one => one.EndsWith("something-else.exe", StringComparison.Ordinal));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));

        SetUpRecordEntry entry = Record.EntryFor("copilot")!;
        Assert.Equal(Copilot.Recipe!.Removes, entry.Created);
        // An update it has fetched since goes too; the teacher's settings stay.
        Put("AppData/Local/copilot/pkg/win32-x64/2/index.js");
        Assert.True(Record.TakeAway(entry, Copilot.Recipe).FinishedCleanly);
        Assert.Equal(before, InTheHome());
    }

    /// <summary>
    /// Copilot's own update cannot delete the program that is running, so on a
    /// PC it leaves it beside the new one (seen on a PC, 2026-12-26).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // the teacher deleted the program itself first
    public async Task RemoveTakesTheOlderProgramsCopilotsUpdatesLeft(bool programIsStillThere)
    {
        Put(".local/bin/teachers-own.exe");
        // Names the teacher gave: Copilot's own update always writes two numbers.
        foreach (string named in new[] { "mine", "7", "4120-", "4120-mine", "4120-1798261200000.bak" }) Put(CopilotProgram + ".old-" + named);
        string[] before = InTheHome();
        AssistantSetUpCentre centre = Centre();
        _world.Run = _ => LikeCopilot();
        Assert.True(await centre.SetUpAsync(Copilot));
        Put(CopilotProgram + ".old-4120-1798261200000");
        Put(CopilotProgram + ".old-7-1");
        if (!programIsStillThere) File.Delete(_places.InHome(CopilotProgram));
        Assert.True(await centre.RemoveAsync(Copilot));
        Assert.Equal(before, InTheHome());
        Assert.Empty(Record.Read()!);
    }

    /// <summary>One beside a copy Plantoir did not put there is the teacher's.</summary>
    [Fact]
    public async Task AnOlderCopilotOfTheTeachersOwnIsLeftAlone()
    {
        Put(CopilotProgram);
        Put(CopilotProgram + ".old-4120-1798261200000");
        string[] before = InTheHome();
        Assert.Equal(new SetUpOutcome(SetUpEnding.CouldNotStart), await Runner(Copilot).PerformAsync(_ => { }));
        Assert.Equal(before, InTheHome());
    }

    [Fact]
    public async Task EveryFailureOfCopilotsTakesAwayWhatItAdded()
    {
        string[] before = InTheHome();
        var ends = new (Action Arrange, SetUpOutcome Outcome, int Started)[]
        {
            (() => _world.Archive = null, new(SetUpEnding.CouldNotFetch, "answer 404"), 0),
            (() => _world.NotDownloaded = new SetUpDownload("the download failed", TookTooLong: true), new(SetUpEnding.TookTooLong), 0),
            (() => _world.Archive = ["readme.txt"], new(SetUpEnding.LeftNothing, "copilot.exe"), 0),
            (() => { _world.Archive = ["copilot.exe"]; _world.Signed = (_, _) => false; }, new(SetUpEnding.NotFromMaker, "copilot.exe"), 0),
            (() => { _world.Signed = (_, organisation) => organisation == "GitHub, Inc."; _world.Run = _ => LikeCopilot(code: 5); }, new(SetUpEnding.Exited, "5"), 1),
            (() => _world.Run = _ => new SetUpExit(SetUpRunEnding.CouldNotStart), new(SetUpEnding.CouldNotStart), 1),
        };
        foreach (var (arrange, expected, started) in ends)
        {
            arrange();
            _world.Commands.Clear();
            Assert.Equal(expected, await Runner(Copilot).PerformAsync(_ => { }));
            Assert.Equal(started, _world.Commands.Count);
            Assert.Equal(before, InTheHome());
            Assert.Empty(Record.Read() ?? []);
            Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
        }
    }

    // ---- The archive is checked before it is opened (checksums) -----------------------------------

    /// <summary>
    /// One byte changed on the way, in an archive that still opens and whose
    /// program still passes for GitHub's: only the checksum can tell.
    /// </summary>
    [Fact]
    public async Task ACopilotArchiveThatIsNotAsPublishedIsNeverOpened()
    {
        string[] before = InTheHome();
        _world.Run = _ => LikeCopilot();
        _world.OnTheWay = bytes =>
        {
            byte[] changed = [.. bytes];
            // The time the first entry was made, which nothing that opens it checks.
            changed[10] ^= 1;
            using var opened = new ZipArchive(new MemoryStream(changed));
            using var words = new StreamReader(opened.GetEntry("copilot.exe")!.Open());
            Assert.Equal("a program", words.ReadToEnd());
            return changed;
        };
        AssistantSetUpCentre centre = Centre();

        // True says only that it was started: how it ended is the row's state.
        Assert.True(await centre.SetUpAsync(Copilot));

        Assert.Equal(AssistantSetUpState.FailedNotAsPublished, centre.StateOf(Copilot));
        Assert.Contains(_trail, line => line.Text.Contains($"{CopilotArchiveName} was not the file its maker published, so it was taken away", StringComparison.Ordinal));
        Assert.Equal("download copilot", _world.Asked[^1]);   // its program's signature was never even asked
        Assert.Empty(_world.Commands);
        Assert.Equal(before, InTheHome());
        Assert.Empty(Record.Read() ?? []);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));

        // Try Again, on a better network.
        _world.OnTheWay = bytes => bytes;
        Assert.True(await centre.SetUpAsync(Copilot));
        Assert.Equal(AssistantSetUpState.InstalledSignedOut, centre.StateOf(Copilot));
    }

    /// <summary>No checksum, no download: GitHub's own set-up goes on without one, and Plantoir does not.</summary>
    [Fact]
    public async Task WithNoPublishedChecksumNothingIsDownloaded()
    {
        string[] before = InTheHome();
        var given = new (Func<SetUpFetched> Published, string Why)[]
        {
            (() => SetUpFetched.Refused("answer 404"), "its published checksum: answer 404"),
            (() => SetUpFetched.Of(Encoding.UTF8.GetBytes(_world.ChecksumLine().Replace(CopilotArchiveName, "another.zip"))), "no published checksum"),
            (() => SetUpFetched.Of("<html>Sign in to the school network</html>"u8.ToArray()), "no published checksum"),
        };
        foreach (var (published, why) in given)
        {
            _world.Asked.Clear();
            _world.Checksums = published;
            Assert.Equal(new SetUpOutcome(SetUpEnding.CouldNotFetch, why), await Runner(Copilot).PerformAsync(_ => { }));
            Assert.DoesNotContain("download copilot", _world.Asked);
            Assert.Empty(_world.Commands);
            Assert.Equal(before, InTheHome());
            Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
        }
    }

    /// <summary>The line's form is the contract's: the whole name, and nothing that is not a checksum.</summary>
    [Fact]
    public void ThePublishedChecksumIsTheOneBesideTheArchivesOwnName()
    {
        string one = new('a', 64), two = new('B', 64);
        const string name = "copilot-win32-x64.zip";
        Assert.Equal(one, SetUpRunner.PublishedChecksum($"{two}  copilot-win32-arm64.zip\n{one}  {name}\n", name));
        Assert.Equal(two, SetUpRunner.PublishedChecksum($"{two} *{name}\r\n", name));
        Assert.Equal(one, SetUpRunner.PublishedChecksum($"{one}  {name}", name));
        Assert.Null(SetUpRunner.PublishedChecksum($"{one}  my-{name}\n{one}  {name}.sig\n", name));
        Assert.Null(SetUpRunner.PublishedChecksum($"{one[1..]}  {name}\n{one[1..]}g  {name}\n{one}\n", name));
        Assert.Null(SetUpRunner.PublishedChecksum("", name));
    }

    /// <summary>What GitHub did not sign is never in the home folder, not even while it is looked at.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CopilotIsCheckedBeforeItIsPutInItsPlace(bool isGitHubs)
    {
        string[] before = InTheHome();
        var looks = new List<(string Program, string[] Home, int Records)>();
        _world.Signed = (program, _) => { looks.Add((program, InTheHome(), Record.Read()!.Count)); return isGitHubs; };
        _world.Run = _ => LikeCopilot();

        Assert.Equal(isGitHubs ? new(SetUpEnding.Finished) : new SetUpOutcome(SetUpEnding.NotFromMaker, "copilot.exe"),
                     await Runner(Copilot).PerformAsync(_ => { }));

        Assert.StartsWith(_places.Temporary, looks[0].Program, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, looks[0].Home);
        Assert.Equal(0, looks[0].Records);
        Assert.Equal(isGitHubs, File.Exists(_places.InHome(CopilotProgram)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
    }

    /// <summary>A virus scanner has just met the program, and lets it go a moment later.</summary>
    [Fact]
    public async Task CopilotIsPutInItsPlaceWhenAScannerLetsItGo()
    {
        FileStream? scanner = null;
        _world.Signed = (program, _) =>
        {
            scanner ??= new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.Read);
            return true;
        };
        _world.Run = _ => LikeCopilot();
        var pauses = new List<int>();
        try
        {
            using (HeldFiles.PausingWith(milliseconds => { pauses.Add(milliseconds); scanner!.Dispose(); }))
                Assert.Equal(new SetUpOutcome(SetUpEnding.Finished), await Runner(Copilot).PerformAsync(_ => { }));
        }
        finally { scanner?.Dispose(); }
        Assert.Equal([HeldFiles.Pauses[0]], pauses);
        Assert.True(File.Exists(_places.InHome(CopilotProgram)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
    }

    [Fact]
    public async Task AFileAlreadyInCopilotsPlaceIsNeverWrittenOver()
    {
        Put(CopilotProgram);
        File.WriteAllText(_places.InHome(CopilotProgram), "the teacher's own");
        Assert.Equal(new SetUpOutcome(SetUpEnding.CouldNotStart), await Runner(Copilot).PerformAsync(_ => { }));
        Assert.Equal("the teacher's own", File.ReadAllText(_places.InHome(CopilotProgram)));
        Assert.Empty(_world.Commands);
        Assert.Empty(Record.Read()!);
    }

    [Theory]
    [InlineData(true)]    // its published checksum is being asked for
    [InlineData(false)]   // the archive itself is on its way
    public async Task AStopWhileCopilotIsDownloadingLeavesNothing(bool isTheChecksum)
    {
        string[] before = InTheHome();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task UntilStopped(CancellationToken stop)
        {
            var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using CancellationTokenRegistration whenStopped = stop.Register(() => ended.TrySetCanceled(stop));
            started.SetResult();
            await ended.Task;
        }
        if (isTheChecksum) _world.WhileFetching = UntilStopped;
        else _world.WhileDownloading = UntilStopped;
        SetUpRunner runner = Runner(Copilot);
        Task<SetUpOutcome> performing = runner.PerformAsync(_ => { });
        await started.Task;
        runner.Stop();
        // The bound is for a stop that never arrives, which would otherwise be waited on for ever.
        Assert.Equal(new SetUpOutcome(SetUpEnding.Stopped), await performing.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(!isTheChecksum, _world.Asked.Contains("download copilot"));
        Assert.Equal(before, InTheHome());
        Assert.Empty(_world.Commands);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_places.Temporary));
    }

    /// <summary>GitHub has no question that says who is signed in, so its sign-in window's end is the answer.</summary>
    [Fact]
    public async Task CopilotsSignInIsFinishedByItsExitCode()
    {
        string? opened = null;
        AssistantSetUpCentre centre = Centre(opens: file => { opened = file; return true; });
        _world.Run = _ => LikeCopilot();
        Assert.True(await centre.SetUpAsync(Copilot));
        Assert.Equal(AssistantSetUpState.InstalledSignedOut, centre.StateOf(Copilot));
        Assert.Single(_world.Commands);   // nothing is asked of it about signing in
        centre.SignIn(Copilot);
        Assert.Contains("\"%USERPROFILE%\\.local\\bin\\copilot.exe\" login\r\n", File.ReadAllText(opened!));
        File.WriteAllText(Path.Combine(_places.State, "sign-in-copilot.result"), "0\r\n");
        await centre.CheckAgainAsync(Copilot);
        Assert.Equal(AssistantSetUpState.ReadySignInFinished, centre.StateOf(Copilot));
        Assert.True(await centre.RemoveAsync(Copilot));
        Assert.Equal(AssistantSetUpState.NotSetUp, centre.StateOf(Copilot));
    }

    // ---- Every end that is not finished leaves nothing behind -----------------------

    [Fact]
    public async Task EveryFailureTakesAwayWhatItAdded()
    {
        Put(".codex/config.toml");
        string[] before = InTheHome();
        string? path = _world.UserPath;
        var ends = new (Action Arrange, SetUpOutcome Outcome)[]
        {
            (() => _world.Run = _ => LikeCodex(code: 7), new(SetUpEnding.Exited, "7")),
            (() => _world.Run = _ => { LikeCodex(); return new SetUpExit(SetUpRunEnding.TimedOut); }, new(SetUpEnding.TookTooLong)),
            (() => _world.Run = _ => new SetUpExit(SetUpRunEnding.CouldNotStart), new(SetUpEnding.CouldNotStart)),
            (() => _world.Run = _ => { LikeCodex(); File.Delete(_places.InHome(CodexProgram)); return new SetUpExit(SetUpRunEnding.Exited); },
                new(SetUpEnding.LeftNothing, "codex.exe")),
            (() => { _world.Run = _ => LikeCodex(); _world.Signed = (program, _) => !program.EndsWith("host.exe", StringComparison.Ordinal); },
                new(SetUpEnding.NotFromMaker, "codex-code-mode-host.exe")),
        };
        foreach (var (arrange, expected) in ends)
        {
            arrange();
            Assert.Equal(expected, await Runner().PerformAsync(_ => { }));
            Assert.Equal(before, InTheHome());
            Assert.Equal(path, _world.UserPath);
            Assert.Empty(Record.Read()!);
        }
    }

    [Fact]
    public async Task NoConnectionAndARefusedDownloadRunNothing()
    {
        _world.Silent = "releases.openai.com";
        Assert.Equal(new SetUpOutcome(SetUpEnding.NoConnection, "releases.openai.com"), await Runner().PerformAsync(_ => { }));
        Assert.DoesNotContain(_world.Asked, asked => asked.StartsWith("fetch", StringComparison.Ordinal));
        _world.Silent = null;
        _world.Fetched = SetUpFetched.Refused("answer 403");
        Assert.Equal(new SetUpOutcome(SetUpEnding.CouldNotFetch, "answer 403"), await Runner().PerformAsync(_ => { }));
        Assert.Empty(_world.Commands);
        Assert.False(File.Exists(Path.Combine(_places.State, "record.json")));
    }

    [Fact]
    public async Task TheMakersNameIsWhatIsChecked()
    {
        var asked = new List<string>();
        _world.Signed = (_, organisation) => { asked.Add(organisation); return true; };
        await Runner().PerformAsync(_ => { });
        Assert.Equal(["OpenAI OpCo, LLC", "OpenAI OpCo, LLC"], asked);
    }

    [Fact]
    public async Task ARecordThatCannotBeReadRunsNothingAndIsNotWrittenOver()
    {
        Directory.CreateDirectory(_places.State);
        string file = Path.Combine(_places.State, "record.json");
        foreach (string damaged in new[] { "[{", "null", "[null]", """[{"key":"codex","kind":"assistant","state":"somethingNewer","started":"2026-12-25T00:00:00Z","created":[],"createdFolders":[],"pathEntries":[]}]""" })
        {
            File.WriteAllText(file, damaged);
            Assert.Equal(new SetUpOutcome(SetUpEnding.CouldNotRecord), await Runner().PerformAsync(_ => { }));
            Assert.Empty(_world.Commands);
            Assert.Equal(damaged, File.ReadAllText(file));
        }
    }

    // ---- Stop and quit ----------------------------------------------------------------

    /// <summary>A set-up that has added its files and works on until it is ended.</summary>
    private (Task Started, Func<CancellationToken, Task<SetUpExit>> Run) WorksUntilEnded()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return (started.Task, stop =>
        {
            LikeCodex();
            var ended = new TaskCompletionSource<SetUpExit>(TaskCreationOptions.RunContinuationsAsynchronously);
            stop.Register(() => ended.TrySetResult(new SetUpExit(SetUpRunEnding.Exited, 1)));
            started.SetResult();
            return ended.Task;
        });
    }

    [Fact]
    public async Task StopTakesAwayWhatWasAdded()
    {
        string[] before = InTheHome();
        (Task started, _world.RunLater) = WorksUntilEnded();
        SetUpRunner runner = Runner();
        Task<SetUpOutcome> performing = runner.PerformAsync(_ => { });
        await started;
        runner.Stop();
        Assert.Equal(new SetUpOutcome(SetUpEnding.Stopped), await performing);
        Assert.Equal(before, InTheHome());
        Assert.Empty(Record.Read()!);
    }

    [Fact]
    public async Task AStopBeforeItRunsRunsNothing()
    {
        SetUpRunner runner = Runner();
        runner.Stop();
        Assert.Equal(new SetUpOutcome(SetUpEnding.Stopped), await runner.PerformAsync(_ => { }));
        Assert.Empty(_world.Commands);
        Assert.Empty(Record.Read()!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AQuitLeavesItForTheNextLaunchToSettle(bool isTheMakers)
    {
        string[] before = InTheHome();
        string? path = _world.UserPath;
        (Task started, _world.RunLater) = WorksUntilEnded();
        AssistantSetUpCentre quitting = Centre();
        Task<bool> settingUp = quitting.SetUpAsync(Codex);
        await started;
        Assert.Equal(["Codex"], quitting.NamesBeingSetUp);
        quitting.StopEverySetUp();
        await settingUp;
        Assert.Equal(SetUpRecordState.Installing, Record.EntryFor("codex")!.State);

        _world.Signed = (_, _) => isTheMakers;
        AssistantSetUpCentre next = Centre(settleIsPending: true);
        next.Refresh();
        Assert.Equal(AssistantSetUpState.Interrupted, next.StateOf(Codex));
        Assert.False(next.CanSetUp(Codex));
        _trail.Clear();
        await next.SettleAsync();
        Assert.Equal(isTheMakers ? AssistantSetUpState.InstalledSignedOut : AssistantSetUpState.NotSetUp, next.StateOf(Codex));
        Assert.Equal("finished a set-up of Codex that was cut short: " + (isTheMakers
            ? "it was in place and made by OpenAI" : "it was not complete, and what it had added was taken away"), Assert.Single(_trail).Text);
        if (isTheMakers) return;
        Assert.Equal(before, InTheHome());
        Assert.Equal(path, _world.UserPath);
        Assert.True(next.CanSetUp(Codex));
    }

    [Fact]
    public async Task TryAgainSettlesTheOneCutShortFirst()
    {
        string[] before = InTheHome();
        // What a crash leaves: a snapshot from before, and files from after it.
        Record.Store(new SetUpRecordEntry
        {
            Key = "codex", Kind = AssistantSetUp.RecordKind, State = SetUpRecordState.Installing, Started = DateTimeOffset.UtcNow,
            Before = Record.Look(Codex.Recipe!), Created = [], CreatedFolders = [], PathEntries = [],
        });
        Put(".codex/packages/standalone/half");
        AssistantSetUpCentre centre = Centre();
        centre.Refresh();
        Assert.True(await centre.SetUpAsync(Codex));
        Assert.True(await centre.RemoveAsync(Codex));
        Assert.Equal(before, InTheHome());
    }

    // ---- One at a time ------------------------------------------------------------------

    [Fact]
    public async Task OnlyOneIsSetUpAtATimeAndTheOthersSaySo()
    {
        (Task started, _world.RunLater) = WorksUntilEnded();
        AssistantSetUpCentre centre = Centre();
        centre.Refresh();
        Task<bool> settingUp = centre.SetUpAsync(Codex);
        await started;
        Assert.Equal(AssistantSetUpState.Downloading, centre.StateOf(Codex));
        Assert.Equal("Downloading Codex from OpenAI…", centre.LineFor(Codex));
        Assert.False(centre.CanSetUp(Claude));
        Assert.False(await centre.SetUpAsync(Claude));
        Assert.Equal("Plantoir is setting up Codex now. You can set this one up once that has finished.", centre.WaitingLineFor(Claude));
        Assert.Null(centre.WaitingLineFor(Codex));
        centre.Stop(Codex);
        Assert.True(await settingUp);
        Assert.Equal(AssistantSetUpState.Stopped, centre.StateOf(Codex));
        Assert.True(centre.CanSetUp(Claude));
        Assert.Null(centre.WaitingLineFor(Claude));
    }

    [Fact]
    public async Task TheTeachersOwnCopyIsLeftAlone()
    {
        Put(CodexProgram);
        AssistantSetUpCentre centre = Centre();
        centre.Refresh();
        Assert.Equal(AssistantSetUpState.SetUpElsewhere, centre.StateOf(Codex));
        Assert.False(await centre.SetUpAsync(Codex));
        Assert.False(await centre.RemoveAsync(Codex));
        Assert.Empty(_world.Asked);
        Assert.True(File.Exists(_places.InHome(CodexProgram)));
    }

    // ---- Remove -----------------------------------------------------------------------------

    [Fact]
    public async Task RemoveTakesAwayOnlyWhatTheSetUpAdded()
    {
        AssistantSetUpCentre centre = Centre();
        Assert.True(await centre.SetUpAsync(Codex));
        Assert.True(centre.CanRemove(Codex));
        Put(".codex/auth.json");
        _world.UserPath += @";C:\Later";
        _trail.Clear();
        Assert.True(await centre.RemoveAsync(Codex));
        Assert.Equal([".codex", @".codex\auth.json", "AppData", @"AppData\Local"], InTheHome());
        // The rest of the search path stays exactly as it is written.
        Assert.Equal(@"C:\Tools;%USERPROFILE%\bin;C:\Later", _world.UserPath);
        Assert.Empty(Record.Read()!);
        Assert.Equal(AssistantSetUpState.NotSetUp, centre.StateOf(Codex));
        Assert.Equal("removed the copy of Codex Plantoir set up (6 items, 1 start-up blocks)", Assert.Single(_trail).Text);
    }

    /// <summary>The links OpenAI's set-up makes: they go, and so does the package they lead to, and nothing else.</summary>
    [Fact]
    public async Task RemoveTakesTheMakersLinksAndNotWhatALinkLeadsTo()
    {
        string[] before = InTheHome();
        string elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, "kept.txt"), "kept");
        _world.Run = _ =>
        {
            Put(".codex/packages/standalone/releases/1/bin/codex.exe");
            string standalone = _places.InHome(".codex/packages/standalone");
            ReferenceFixtures.Junction(Path.Combine(standalone, "current"), Path.Combine(standalone, "releases", "1"));
            ReferenceFixtures.Junction(Path.Combine(standalone, "other"), elsewhere);
            Directory.CreateDirectory(_places.InHome("AppData/Local/Programs/OpenAI/Codex"));
            ReferenceFixtures.Junction(_places.InHome("AppData/Local/Programs/OpenAI/Codex/bin"), Path.Combine(standalone, "current", "bin"));
            return new SetUpExit(SetUpRunEnding.Exited);
        };
        Assert.Equal(new SetUpOutcome(SetUpEnding.Finished), await Runner().PerformAsync(_ => { }));
        SetUpRemoval removal = Record.TakeAway(Record.EntryFor("codex")!, Codex.Recipe!);
        Assert.True(removal.FinishedCleanly);
        Assert.Equal(before, InTheHome());
        Assert.True(File.Exists(Path.Combine(elsewhere, "kept.txt")));
    }

    /// <summary>Anthropic's set-up tidies nothing when it is stopped: its part of a download goes with the rest.</summary>
    [Fact]
    public async Task AStoppedDownloadOfClaudeCodeIsTakenAway()
    {
        Put(".claude/settings.json");
        string[] before = InTheHome();
        _world.Run = _ => { Put(".claude/downloads/claude-part.exe"); return new SetUpExit(SetUpRunEnding.TimedOut); };
        Assert.Equal(new SetUpOutcome(SetUpEnding.TookTooLong), await Runner(Claude).PerformAsync(_ => { }));
        Assert.Equal(before, InTheHome());
    }

    [Fact]
    public async Task WhatWasThereBeforeIsTheTeachers()
    {
        Put(".codex/packages/standalone/older");
        _world.UserPath = _places.InHome("AppData/Local/Programs/OpenAI/Codex/bin") + @"\;C:\Tools";
        _world.Run = _ => { Put(CodexProgram); return new SetUpExit(SetUpRunEnding.Exited); };
        await Runner().PerformAsync(_ => { });
        SetUpRecordEntry entry = Record.EntryFor("codex")!;
        Assert.Equal(["AppData/Local/Programs/OpenAI/Codex/bin"], entry.Created);
        Assert.Empty(entry.PathEntries);
    }

    [Fact]
    public void ADamagedRecordTakesNothingElseAway()
    {
        Put("Documents/marks.txt");
        Put(".codex/auth.json");
        SetUpRemoval removal = Record.TakeAway(new SetUpRecordEntry
        {
            Key = "codex", Kind = "assistant", State = SetUpRecordState.Installed, Started = DateTimeOffset.UtcNow,
            Created = ["Documents", "../home/Documents", ".codex/auth.json"], CreatedFolders = ["Documents"], PathEntries = ["Tools"],
        }, Codex.Recipe!);
        Assert.Equal(5, removal.Refused);
        Assert.False(removal.FinishedCleanly);
        Assert.True(File.Exists(_places.InHome("Documents/marks.txt")));
        Assert.True(File.Exists(_places.InHome(".codex/auth.json")));
    }

    [Fact]
    public async Task ARemoveThatLeftSomethingSaysSoAndCanBeTriedAgain()
    {
        AssistantSetUpCentre centre = Centre();
        await centre.SetUpAsync(Codex);
        using (File.Open(_places.InHome(CodexProgram), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await centre.RemoveAsync(Codex);
            Assert.Equal("Plantoir couldn’t take away everything it set up for Codex. Try again, or ask for help.", centre.LineFor(Codex));
        }
        Assert.True(centre.CanRemove(Codex));
        await centre.RemoveAsync(Codex);
        Assert.Equal("Not set up.", centre.LineFor(Codex));
    }

    // ---- The record ----------------------------------------------------------------------------

    [Fact]
    public void AnUnreadableRecordIsSetAsideAndWhatWasFoundThenSaysSo()
    {
        Directory.CreateDirectory(_places.State);
        File.WriteAllText(Path.Combine(_places.State, "record.json"), "not a record");
        Put(CodexProgram);
        AssistantSetUpCentre centre = Centre();
        centre.Refresh();
        SetUpTrailLine line = Assert.Single(_trail);
        Assert.Equal("outside assistant set-up record set aside", line.Event);
        string aside = Path.GetFileName(Assert.Single(Directory.EnumerateFiles(_places.State, "record-unreadable-*.json")));
        Assert.EndsWith("as " + aside, line.Text);
        Assert.Equal(AssistantSetUpState.RecordUnreadable, centre.StateOf(Codex));
        // One that comes later is the teacher's own.
        Put(".local/bin/claude.exe");
        centre.Refresh();
        Assert.Equal(AssistantSetUpState.SetUpElsewhere, centre.StateOf(Claude));
        Assert.Single(_trail);
    }

    [Fact]
    public void WritesThatFinishTogetherLoseNothing()
    {
        Parallel.For(0, 40, number => new SetUpRecord(_places, _world).Store(new SetUpRecordEntry
        {
            Key = "k" + number, Kind = "assistant", State = SetUpRecordState.Installed, Started = DateTimeOffset.UtcNow,
            Created = [], CreatedFolders = [], PathEntries = [],
        }));
        Assert.Equal(40, Record.Read()!.Count);
    }

    // ---- Signing in --------------------------------------------------------------------------------

    [Fact]
    public async Task TheSignInKeepsOnlyExitCodes()
    {
        string? opened = null;
        int answer = 1;
        AssistantSetUpCentre centre = Centre(opens: file => { opened = file; return true; });
        _world.Run = command => command.Arguments.Contains("status") ? new SetUpExit(SetUpRunEnding.Exited, answer) : LikeCodex();
        await centre.SetUpAsync(Codex);
        Assert.Equal(["login", "status"], _world.Commands[^1].Arguments);
        Assert.Equal(AssistantSetUpState.InstalledSignedOut, centre.StateOf(Codex));

        centre.SignIn(Codex);
        Assert.Equal(AssistantSetUpState.SigningIn, centre.StateOf(Codex));
        string file = File.ReadAllText(opened!);
        Assert.Contains("\"%USERPROFILE%\\AppData\\Local\\Programs\\OpenAI\\Codex\\bin\\codex.exe\" login\r\n", file);
        Assert.All(file, letter => Assert.True(letter < 128));
        Assert.DoesNotContain(_places.Home, file);

        string result = Path.Combine(_places.State, "sign-in-codex.result");
        File.WriteAllText(result, "3\r\n");
        await centre.CheckAgainAsync(Codex);
        Assert.Equal(AssistantSetUpState.SignInNotConfirmed, centre.StateOf(Codex));
        Assert.Equal("checked Codex’s sign-in: not confirmed (the sign-in ended with 3)", _trail[^1].Text);
        File.WriteAllText(result, "0\r\n");
        answer = 0;
        await centre.CheckAgainAsync(Codex);
        Assert.Equal(AssistantSetUpState.ReadySignedIn, centre.StateOf(Codex));
        Assert.Equal("checked Codex’s sign-in: signed in", _trail[^1].Text);
    }

    // ---- The trail -----------------------------------------------------------------------------------

    [Fact]
    public async Task EveryTrailLineIsAnEventTheContractNames()
    {
        AssistantSetUpCentre centre = Centre();
        await centre.SetUpAsync(Codex);
        centre.SignIn(Codex);
        await centre.CheckAgainAsync(Codex);
        await centre.RemoveAsync(Codex);
        _world.Silent = "releases.openai.com";
        await centre.SetUpAsync(Codex);
        Assert.Matches(@"^set up Codex: in place and made by OpenAI, in \d+ s$",
                       _trail.Single(line => line.Event == "outside assistant set up").Text);
        Assert.Matches(@"^could not set up Codex: no connection to releases\.openai\.com, in \d+ s$", _trail[^1].Text);
        var named = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray().Select(one => one!["event"]!.ToString()).ToHashSet();
        Assert.All(_trail, line =>
        {
            Assert.Contains(line.Event, named);
            Assert.DoesNotContain(_root, line.Text);
        });
    }

    // ---- The fetch, with answers of the test's own --------------------------------------------------

    private sealed class Answers(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(answer(request.RequestUri));
        }
    }

    private static HttpResponseMessage To(string address) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(address, UriKind.RelativeOrAbsolute) } };

    private static async Task<(SetUpFetched Fetched, List<string> Asked)> Fetch(Func<Uri, HttpResponseMessage> answer)
    {
        var answers = new Answers(answer);
        SetUpRecipe recipe = Claude.Recipe!;
        return (await new LiveSetUpWorld(answers).FetchAsync(recipe.InstallerAddress, recipe.AllowedAddresses, CancellationToken.None), answers.Asked);
    }

    [Fact]
    public async Task ARedirectIsFollowedOnlyToTheMakersOwnAddresses()
    {
        const string theirs = "https://downloads.claude.ai/claude-code-releases/bootstrap.ps1";
        var (fetched, asked) = await Fetch(address => address.Host == "claude.ai"
            ? To(theirs) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("exit 0") });
        Assert.Equal("exit 0"u8.ToArray(), fetched.Script);
        Assert.Equal(["https://claude.ai/install.ps1", theirs], asked);

        foreach (string elsewhere in new[]
                 {
                     "https://example.org/bootstrap.ps1", "http://downloads.claude.ai/claude-code-releases/bootstrap.ps1",
                     "https://downloads.claude.ai/claude-code-releases/../other/x.ps1", "https://downloads.claude.ai.example.org/claude-code-releases/x",
                 })
        {
            (fetched, asked) = await Fetch(_ => To(elsewhere));
            Assert.Equal("answered from another host", fetched.Refusal);
            Assert.Null(fetched.Script);
            Assert.Single(asked);
        }
    }

    [Fact]
    public async Task AnArchiveIsWrittenToItsFileFromGitHubsOwnAddressesOnly()
    {
        SetUpRecipe recipe = Copilot.Recipe!;
        string file = Path.Combine(_root, "download.zip");
        Task<SetUpDownload> Download(Func<Uri, HttpResponseMessage> answer) => new LiveSetUpWorld(new Answers(answer))
            .DownloadAsync(recipe.InstallerAddress, recipe.AllowedAddresses, file, TimeSpan.FromMinutes(1), CancellationToken.None);

        foreach (string elsewhere in new[]
                 {
                     "https://github.com/somebody/copilot-cli/releases/download/v1/copilot-win32-x64.zip",
                     "https://release-assets.githubusercontent.com/github-production-release-asset/1/x",
                 })
        {
            Assert.Equal(new SetUpDownload("answered from another host"), await Download(_ => To(elsewhere)));
            Assert.False(File.Exists(file));
        }
        byte[] theirs = new byte[200_000];
        theirs[^1] = 7;
        Assert.Equal(new SetUpDownload(), await Download(address => address.Host == "github.com"
            ? To("https://release-assets.githubusercontent.com/github-production-release-asset/585860664/x?sig=1")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(theirs) }));
        Assert.Equal(theirs, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task AnAnswerThatIsNoSetUpIsRefused()
    {
        Assert.Equal("answer 403", (await Fetch(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))).Fetched.Refusal);
        Assert.Equal("not a set-up", (await Fetch(_ => new HttpResponseMessage(HttpStatusCode.OK))).Fetched.Refusal);
        Assert.Equal("not a set-up", (await Fetch(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(new byte[2_000_001]) })).Fetched.Refusal);
        Assert.Equal("the download failed", (await Fetch(_ => throw new HttpRequestException("no"))).Fetched.Refusal);
    }
}

using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The GitHub Copilot door (#884, the mac's #783): only GitHub's own
/// <c>copilot</c> is offered, its connection file is the contract's, and a
/// Copilot that stops as soon as it starts is told of. What it shares with the
/// other doors is in <c>CodexLauncherTests</c>, <c>OutsideGreetingContractTests</c>
/// and <c>FixWithAssistantContractTests</c>.
/// </summary>
/// <remarks>Serialized with the trail's other writers: it owns PATH, an environment variable and the trail's path while it runs.</remarks>
[Collection(SharedActivityState.Name)]
public sealed class CopilotLauncherTests : IDisposable
{
    private const string NpmsShim = "@\"%~dp0node.exe\" \"%~dp0node_modules\\@github\\copilot\\cli.js\" %*\r\n@exit\r\n";

    private readonly string _scratch = Directory.CreateTempSubdirectory("plantoir-copilot").FullName;
    private readonly string _stubs, _output, _trail, _folder;
    private readonly string? _oldPath, _oldOutput, _oldTrail;

    public CopilotLauncherTests()
    {
        _stubs = Directory.CreateDirectory(Path.Combine(_scratch, "stubs")).FullName;
        _folder = Directory.CreateDirectory(Path.Combine(_scratch, "Teaching")).FullName;
        _output = Path.Combine(_scratch, "argv.txt");
        _trail = Path.Combine(_scratch, "activity.txt");
        _oldPath = Environment.GetEnvironmentVariable("PATH");
        _oldOutput = Environment.GetEnvironmentVariable(StubProgramCollection.OutputVariable);
        _oldTrail = ActivityTrail.CurrentLogPath;
        // The stubs and Windows alone, so that a Copilot this PC really has on PATH is not found first.
        Environment.SetEnvironmentVariable("PATH", _stubs + Path.PathSeparator + Environment.SystemDirectory);
        Environment.SetEnvironmentVariable(StubProgramCollection.OutputVariable, _output);
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _oldPath);
        Environment.SetEnvironmentVariable(StubProgramCollection.OutputVariable, _oldOutput);
        ActivityTrail.SetCustomLogPathForTesting(_oldTrail);
        try { Directory.Delete(_scratch, recursive: true); } catch { }
    }

    private static JsonNode Agent() =>
        ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["agents"]!.AsArray().Single(a => a!["key"]!.ToString() == "copilot")!;

    // ---- What it is handed ------------------------------------------------------

    [Fact]
    public void TheConnectionFileIsTheContracts()
    {
        const string folder = @"C:\Users\r\Russell's ""Courses"" & Français 🎓", server = @"C:\Program Files\Plantoir\plantoir-mcp.exe";
        var expected = Agent()["connectionFile"]!.DeepClone();
        var plantoir = expected["mcpServers"]!["plantoir"]!;
        plantoir["command"] = server;
        plantoir["args"]![1] = folder;
        plantoir["env"]![AssistWorkspace.DoorCourseVariable] = "ICS3U";
        var written = JsonNode.Parse(CopilotLauncher.ConfigText(folder, server, "ICS3U"));
        Assert.True(JsonNode.DeepEquals(expected, written), $"expected {expected}\nwrote {written}");

        string file = Path.GetFileName(CopilotLauncher.ConfigPath("ICS3U"));
        Assert.Equal(new[] { file }, Agent()["writesForTheConnection"]!.AsArray().Select(name => name!.ToString().Replace("{course}", "ICS3U")));
        Assert.NotEqual(ClaudeCodeLauncher.ConfigPath("ICS3U"), CopilotLauncher.ConfigPath("ICS3U"));
    }

    /// <summary>
    /// The real door, through a shim of npm's shape to a program that writes
    /// down what it was given; and a message over the command line's bound
    /// starts nothing and writes no line.
    /// </summary>
    [Fact]
    public void OpenHandsOverTheContractsArgumentsAndLeavesItsLine()
    {
        WriteNpmsCopilot();
        const string message = "I'm a teacher working on ICS3U in Plantoir. Fix 100% of 'this' & that.";

        Assert.False(CopilotLauncher.Open(_folder, "ICS3U", "ICS3U", new string('m', 9_000)).Opened, "the door opened over the bound");
        Assert.False(File.Exists(_output));
        Assert.DoesNotContain(CopilotLauncher.TrailLinePrefix, File.Exists(_trail) ? File.ReadAllText(_trail) : "");

        Assert.True(CopilotLauncher.Open(_folder, "ICS3U", "ICS3U", message).Opened, "the door did not open");
        var argv = ArgumentsWritten();
        Assert.EndsWith("cli.js", argv[0]);
        Assert.Equal(CopilotLauncher.Arguments(CopilotLauncher.ConfigPath("ICS3U"), message), argv.Skip(1));
        Assert.True(File.Exists(CopilotLauncher.ConfigPath("ICS3U")));
        Assert.Contains(Agent()["trailLine"]!.ToString().Replace("{course}", "ICS3U"), File.ReadAllText(_trail));
    }

    /// <summary>
    /// <c>onWindows</c>: a GitHub token in its environment would sign Copilot
    /// in ahead of the teacher. It is started through the shell, which carries
    /// no environment of the door's, and no source of the app names one.
    /// </summary>
    [Fact]
    public void NoGitHubTokenIsEverAddedToItsEnvironment()
    {
        Assert.True(OutsideDoor.StartInfo(@"C:\x\copilot.exe", new[] { "a" }, _folder).UseShellExecute);
        Assert.True(OutsideDoor.StartInfo(@"C:\x\copilot.cmd", new[] { "a" }, _folder).UseShellExecute);
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(file);
                foreach (string token in new[] { "COPILOT_GITHUB_TOKEN", "GH_TOKEN", "GITHUB_TOKEN" })
                    Assert.False(source.Contains("\"" + token + "\"", StringComparison.Ordinal), $"{file} names {token}");
            }
    }

    // ---- Whose program it is ----------------------------------------------------

    [Fact]
    public void WhatMakesItGitHubsIsTheContracts()
    {
        var here = Agent()["identity"]!["onWindows"]!;
        Assert.Equal(here["signedOrganisation"]!.ToString(), CopilotIdentity.SignedOrganisation);
        Assert.Equal(here["npmShimNames"]!.ToString(), CopilotIdentity.NpmShimNames);

        // The contract's own entries, in its own order: the first names the
        // programs looked for in every directory on PATH, each other one place.
        var order = here["searchedForInOrder"]!.AsArray().Select(entry => entry!.ToString()).ToList();
        Assert.EndsWith("each in every directory on PATH", order[0]);
        var expected = new List<string>();
        foreach (Match name in Regex.Matches(order[0], @"copilot\.\w+"))
            foreach (string directory in new[] { @"C:\one", @"C:\two" })
                expected.Add(directory + @"\" + name.Value);
        Assert.Equal(6, expected.Count);
        foreach (string place in order.Skip(1))
            expected.Add(place.Replace("%LOCALAPPDATA%", @"L:\local").Replace("%APPDATA%", @"R:\roaming").Replace("{home}", @"H:\home"));
        Assert.Equal(expected, CopilotLauncher.Candidates(@"C:\one; C:\two ;;", @"L:\local", @"R:\roaming", @"H:\home"));
    }

    /// <summary>
    /// Windows may fetch a root certificate this PC lacks (no 0x1000), or
    /// GitHub's own Copilot would not be offered there; only the question
    /// about a certificate taken back is left out (0x10).
    /// </summary>
    [Fact]
    public void APcWithoutTheRootIsStillOfferedGitHubsCopilot() => Assert.Equal(0x10u, CopilotIdentity.VerifyFlags);

    /// <summary>
    /// No page looks for Copilot on the interface thread: each asks through
    /// the launcher's own Task, and none waits on it. The sidebar's own file
    /// is with whoever holds it (<c>notes/884-copilot.md</c>).
    /// </summary>
    [Fact]
    public void ThePagesLookForCopilotOffTheirThread()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string fix = File.ReadAllText(Path.Combine(views, "SectionDetailView.xaml.cs"));
        string plan = File.ReadAllText(Path.Combine(views, "PlanningTabView.cs"));
        Assert.Contains("_ => await CopilotLauncher.FitsAsync(", fix);
        Assert.Contains("_ => await CopilotLauncher.OpenAsync(", fix);
        Assert.Contains("_ => await CopilotLauncher.OpenAsync(", plan);
        foreach (string source in new[] { fix, plan })
            Assert.DoesNotMatch(@"CopilotLauncher\.(Open|Fits|FindCopilot)\(", source);
    }

    /// <summary>
    /// The answer remembered is let go when the program changes: npm's shim
    /// opens, and the same file as another package's no longer does.
    /// </summary>
    [Fact]
    public void ARememberedCopilotThatChangedIsLookedAtAgain()
    {
        WriteNpmsCopilot();
        string npms = Path.Combine(_stubs, "copilot.cmd");
        Assert.Equal(npms, CopilotLauncher.FindCopilot());
        Assert.Equal(npms, CopilotLauncher.CopilotToStart());
        File.WriteAllText(npms, "@\"%~dp0node_modules\\@somebody\\copilot\\cli.js\" %*\r\n");
        // Not "none": the PC may have a Copilot of its own further on.
        Assert.NotEqual(npms, CopilotLauncher.CopilotToStart());
    }

    [Theory]
    [InlineData("CN=\"GitHub, Inc.\", O=\"GitHub, Inc.\", L=San Francisco, S=California, C=US", "GitHub, Inc.")]
    [InlineData("CN=\"GitHub, Inc.\", O=Somebody Else, C=US", "Somebody Else")]
    [InlineData("CN=\"GitHub, Inc.\", C=US", null)]
    public void TheOrganisationIsReadFromTheWholeName(string subject, string? organisation) =>
        Assert.Equal(organisation, CopilotIdentity.OrganisationOf(subject));

    /// <summary>
    /// A real signed program, .NET's own library: its maker is read, another
    /// maker's name is refused, and one changed byte ends the signature.
    /// </summary>
    [Fact]
    public void ASignatureCountsOnlyWhenItIsValidAndItsMakersOwn()
    {
        string signed = typeof(object).Assembly.Location;
        Assert.True(CopilotIdentity.IsSignedBy(signed, "Microsoft Corporation"), $"{signed} is not read as Microsoft's");
        Assert.False(CopilotIdentity.IsSignedBy(signed, CopilotIdentity.SignedOrganisation));
        Assert.False(CopilotIdentity.IsGitHubs(signed));

        string changed = Path.Combine(_scratch, "changed.dll");
        byte[] bytes = File.ReadAllBytes(signed);
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(changed, bytes);
        Assert.False(CopilotIdentity.IsSignedBy(changed, "Microsoft Corporation"), "a changed program kept its maker");
    }

    /// <summary>A <c>copilot</c> that is not GitHub's is passed over and the search goes on; with none left there is no door.</summary>
    [Fact]
    public void AnotherMakersCopilotIsPassedOver()
    {
        string another = Path.Combine(_stubs, "copilot.exe");
        File.Copy(StubProgramCollection.ProbeExe, another);
        Assert.False(CopilotIdentity.IsGitHubs(another), "an unsigned copilot.exe was taken for GitHub's");
        Assert.False(CopilotIdentity.IsGitHubs(Path.Combine(_stubs, "missing.exe")));
        string theirs = Path.Combine(_scratch, "copilot.cmd");
        File.WriteAllText(theirs, "@\"%~dp0node_modules\\@somebody\\copilot\\cli.js\" %*\r\n");
        Assert.False(CopilotIdentity.IsGitHubs(theirs), "another package's shim was taken for GitHub's");
        Assert.Null(CopilotLauncher.FirstOfGitHubs(new[] { another, theirs }, CopilotIdentity.IsGitHubs));

        WriteNpmsCopilot();
        Assert.Equal(Path.Combine(_stubs, "copilot.cmd"), CopilotLauncher.FindCopilot());
    }

    // ---- Stopped as soon as it started ------------------------------------------

    [Fact]
    public async Task AProgramThatFailsAtOnceIsToldOf_AndOneThatStaysIsNot()
    {
        Assert.Equal(Agent()["stoppedAtOnce"]!["withinSeconds"]!.GetValue<int>(), (int)CopilotLauncher.StoppedAtOnceWithin.TotalSeconds);

        var stops = OutsideDoor.StartAndTell(Quietly(StubProgramCollection.ExitOneExe), TimeSpan.FromSeconds(30));
        Assert.True(stops.Opened);
        Assert.True(await stops.StoppedAtOnce, "a program that exited 1 was not told of");

        var stays = OutsideDoor.StartAndTell(Quietly(StubProgramCollection.StayExe), TimeSpan.FromMilliseconds(250));
        Assert.True(stays.Opened);
        Assert.False(stays.StoppedAtOnce.IsCompleted, "the click waited for the watch");
        Assert.False(await stays.StoppedAtOnce);

        var missing = OutsideDoor.StartAndTell(Quietly(Path.Combine(_scratch, "missing.exe")), TimeSpan.FromSeconds(1));
        Assert.False(missing.Opened);
        Assert.False(await missing.StoppedAtOnce);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(127, true)]
    [InlineData(128, false)]
    [InlineData(130, false)]
    [InlineData(unchecked((int)0xC000013A), false)]   // Ctrl+C, or the window closed
    [InlineData(unchecked((int)0xC0000135), true)]    // a file it needs is missing
    public void AFailureIsTheProgramsOwn(int exitCode, bool isAFailure) =>
        Assert.Equal(isAFailure, OutsideDoor.IsAFailure(exitCode));

    // ---- Helpers ----------------------------------------------------------------

    private static ProcessStartInfo Quietly(string program) => new(program) { UseShellExecute = false, CreateNoWindow = true };

    private void WriteNpmsCopilot()
    {
        File.Copy(StubProgramCollection.ProbeExe, Path.Combine(_stubs, "node.exe"));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_stubs, "node_modules", "@github", "copilot")).FullName, "cli.js"), "");
        File.WriteAllText(Path.Combine(_stubs, "copilot.cmd"), NpmsShim);
    }

    /// <summary>What the stub was given, without the folder it writes first; it writes after <c>Open</c> has returned, so the file is polled for.</summary>
    private List<string> ArgumentsWritten()
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(15))
        {
            try
            {
                if (File.Exists(_output) && File.ReadAllLines(_output).Where(line => line.Length > 0).ToList() is { Count: > 1 } lines)
                    return lines.Skip(1).Select(line => Encoding.UTF8.GetString(Convert.FromBase64String(line))).ToList();
            }
            catch (IOException) { }
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("the door wrote nothing");
    }
}

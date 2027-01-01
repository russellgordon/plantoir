using System.Reflection;
using System.Runtime.CompilerServices;
using Plantoir.Core.Assist;
using Plantoir.Core.Models.SetUp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// No test can find a really installed assistant (#1242). A PC that has all
/// three is made in a scratch folder, and its folder put first on this
/// process's PATH as an installer does; each door must still find only the
/// stand-in, or nothing. Nothing here is started: every program is an empty file.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AssistantStandInsTests : IDisposable
{
    private const string NpmsCopilot = "@\"%~dp0node_modules\\@github\\copilot\\cli.js\" %*\r\n";

    private readonly string _scratch = Directory.CreateTempSubdirectory("plantoir-stand-ins").FullName;
    private readonly string _stubs, _onPath;
    private readonly AssistantSearch _aPcWithAllThree;
    private readonly string? _oldPath = Environment.GetEnvironmentVariable("PATH");

    public AssistantStandInsTests()
    {
        _stubs = Folder("stubs");
        _onPath = Folder("installed", "on-path");
        _aPcWithAllThree = new AssistantSearch(_onPath, Folder("installed", "home"), Folder("installed", "local"), Folder("installed", "roaming"));
        Put(_onPath, "claude.exe");
        Put(_onPath, "codex.exe");
        Put(_onPath, "copilot.cmd", NpmsCopilot);
        Environment.SetEnvironmentVariable("PATH", _onPath + Path.PathSeparator + _oldPath);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _oldPath);
        try { Directory.Delete(_scratch, recursive: true); } catch { }
    }

    private string Folder(params string[] parts) =>
        Directory.CreateDirectory(Path.Combine(new[] { _scratch }.Concat(parts).ToArray())).FullName;

    private static string Put(string folder, string name, string text = "")
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string? Found(string key) => key switch
    {
        "claude" => ClaudeCodeLauncher.FindClaude(),
        "codex" => CodexLauncher.FindCodex(),
        _ => CopilotLauncher.FindCopilot(),
    };

    [Theory]
    [InlineData("claude", "claude.exe")]
    [InlineData("codex", "codex.exe")]
    [InlineData("copilot", "copilot.cmd")]
    public void OnlyTheStandInIsFoundOnAPcThatHasTheAssistant(string key, string installed)
    {
        // The PC made above is a real one to the doors: without the stand-ins it is found.
        using (new AssistantStandIns(_aPcWithAllThree)) Assert.Equal(Path.Combine(_onPath, installed), Found(key));

        // A .cmd each: a codex.exe anywhere on PATH was taken before a codex.cmd in the first folder.
        string standIn = Put(_stubs, key + ".cmd", key == "copilot" ? NpmsCopilot : "");
        using (new AssistantStandIns(_stubs))
        {
            Assert.Equal(standIn, Found(key));
            Assert.True(AssistantSetUp.DoorFindsIt(key));
        }
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("copilot")]
    public void WithNoStandInNothingIsFound(string key)
    {
        using (new AssistantStandIns(_stubs)) Assert.Null(Found(key));
    }

    /// <summary>The suite's own start: a test that forgets the stand-ins finds nothing, and so can start nothing.</summary>
    [Fact]
    public void ATestThatSaysNothingFindsNoAssistant()
    {
        // Set as the suite is loaded, not by whichever test ran before this one.
        MethodInfo start = typeof(AssistantStandIns).GetMethod(nameof(AssistantStandIns.NoneIsFoundUntilATestSaysSo), BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.NotNull(start.GetCustomAttribute<ModuleInitializerAttribute>());
        Assert.StartsWith(TestAppDataRedirect.ScratchRoot, AssistantSearch.Here.Path, StringComparison.OrdinalIgnoreCase);
        foreach (AssistantSetUpAgent agent in AssistantSetUp.Agents)
        {
            Assert.Null(Found(agent.Key));
            Assert.False(AssistantSetUp.DoorFindsIt(agent.Key));
        }
        Assert.False(ClaudeCodeLauncher.IsAvailable || CodexLauncher.IsAvailable || CopilotLauncher.IsAvailable);
    }

    /// <summary>Every place a door looks in under test is inside the test's own folder, the installers' places included.</summary>
    [Fact]
    public void EveryPlaceLookedInIsInTheTestsFolder()
    {
        AssistantSearch only = AssistantSearch.Only(_stubs);
        var places = new List<string> { only.Path };
        places.AddRange(ClaudeCodeLauncher.InstalledPlaces(only.Home, only.LocalAppData));
        places.AddRange(CodexLauncher.InstalledPlaces(only.Home, only.AppData));
        places.AddRange(CopilotLauncher.Candidates(only.Path, only.LocalAppData, only.AppData, only.Home));
        foreach (string place in places) Assert.StartsWith(_stubs, place, StringComparison.OrdinalIgnoreCase);
    }

    // ---- What a teacher's own copy does is unchanged -----------------------------

    /// <summary>Claude Code's places after PATH, in the order they have always had.</summary>
    [Fact]
    public void ClaudeIsLookedForWhereItsInstallersPutIt() =>
        Assert.Equal(new[]
        {
            Path.Combine("h", ".local", "bin", "claude.exe"),
            Path.Combine("l", "Programs", "claude", "claude.exe"),
            Path.Combine("h", "AppData", "Roaming", "npm", "claude.cmd"),
        }, ClaudeCodeLauncher.InstalledPlaces("h", "l"));

    /// <summary>In the app, where nobody has set any, the places are this account's own.</summary>
    [Fact]
    public void TheAppLooksInTheAccountsOwnPlaces() =>
        Assert.Equal(new AssistantSearch(Environment.GetEnvironmentVariable("PATH") ?? "",
                                         Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                         Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
                     AssistantSearch.ThisAccounts);

    /// <summary>The window tests' argument is in a Debug build only, and is read before the set-ups and the windows ask what is installed.</summary>
    [Fact]
    public void TheAppsArgumentExistsOnlyInADebugBuild()
    {
        string app = Source("Plantoir", "App.xaml.cs");
        string argument = "--assistants-only-in" + "-for-tests";
        RenameFolderHeldForTestsTests.OnlyInsideDebug(app, argument, "App.xaml.cs");
        RenameFolderHeldForTestsTests.OnlyInsideDebug(app, "AssistantSearch.LookOnlyInForTests(", "App.xaml.cs");
        RenameFolderHeldForTestsTests.OnlyInsideDebug(Source("Plantoir.Core", "Assist", "AssistantSearch.cs"),
                                                      "public static void LookOnlyInForTests(", "AssistantSearch.cs");
        int read = app.IndexOf("AssistantSearch.LookOnlyInForTests(", StringComparison.Ordinal);
        Assert.True(read < app.IndexOf("SettleSetUpsCutShortAsync();", StringComparison.Ordinal), "the doors are asked before the argument is read");
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));
}

using System;
using System.IO;
using System.Reflection;
using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #971 pair A. The app looked for its tools server (<c>plantoir-mcp.exe</c>)
/// and the local assistant's <c>llama-server.exe</c> only beside the running
/// program. Under a test host on Windows ARM the running program is
/// <c>C:\Program Files\dotnet\dotnet.exe</c>, so the lookup found nothing and
/// Claude's door never opened. The search now takes two roots, the process
/// folder and <see cref="AppContext.BaseDirectory"/>; these tests give it a
/// process folder that holds nothing of Plantoir's (as <c>dotnet.exe</c>'s
/// does) and a base folder that holds the server, on any machine.
/// </summary>
public class ServerLookupRootsTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-971-lookup-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Folder(string name)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Place(string folder, string fileName)
    {
        string path = Path.Combine(folder, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stand-in");
        return path;
    }

    [Fact]
    public void TheToolsServerIsFoundBesideTheBaseFolderWhenTheProcessIsTheDotnetHost()
    {
        string dotnetFolder = Folder("dotnet");
        Place(dotnetFolder, "dotnet.exe");
        string testsFolder = Folder("tests-bin");
        string server = Place(testsFolder, "plantoir-mcp.exe");

        string? found = ClaudeCodeLauncher.FindServer(dotnetFolder, testsFolder, developmentBuild: true);

        Assert.True(found is not null,
            "No tools server was found although one sits in the base folder " + testsFolder +
            " (the process folder, like dotnet.exe's, holds none).");
        Assert.Equal(server, found, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheInstalledAppFindsTheToolsServerBesidePlantoirExe()
    {
        string installed = Folder("Plantoir");
        Place(installed, "Plantoir.exe");
        string server = Place(installed, "plantoir-mcp.exe");

        Assert.Equal(server, ClaudeCodeLauncher.FindServer(installed, installed, developmentBuild: false), StringComparer.OrdinalIgnoreCase);
        // The same app with a trailing separator on its base folder, as AppContext.BaseDirectory gives it.
        Assert.Equal(server, ClaudeCodeLauncher.FindServer(installed, installed + Path.DirectorySeparatorChar, developmentBuild: false),
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheToolsServerBesideTheProcessIsStillFoundWhenTheBaseFolderHasNone()
    {
        string installed = Folder("app");
        string server = Place(installed, "plantoir-mcp.exe");
        string elsewhere = Folder("loaded-from");

        Assert.Equal(server, ClaudeCodeLauncher.FindServer(installed, elsewhere, developmentBuild: false), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoToolsServerUnderEitherRootFindsNone()
    {
        Assert.Null(ClaudeCodeLauncher.FindServer(Folder("dotnet"), Folder("tests-bin"), developmentBuild: true));
    }

    [Fact]
    public void TheDevBuildsServerIsFoundByWalkingUpFromTheBaseFolder()
    {
        // The test host's base folder is Plantoir.Tests\bin\Debug\net9.0-…;
        // the server is the sibling project's output.
        string dotnetFolder = Folder("dotnet");
        string testsBin = Folder(Path.Combine("windows-app", "Plantoir.Tests", "bin", "Debug", "net9.0"));
        string server = Place(_root, Path.Combine("windows-app", "Plantoir.Mcp", "bin", "Debug", "net9.0", "win-x64", "plantoir-mcp.exe"));

        Assert.Equal(server, ClaudeCodeLauncher.FindServer(dotnetFolder, testsBin, developmentBuild: true), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheLocalAssistantsServerIsFoundBesideTheBaseFolderWhenTheProcessIsTheDotnetHost()
    {
        string dotnetFolder = Folder("dotnet");
        Place(dotnetFolder, "dotnet.exe");
        string testsFolder = Folder("tests-bin");
        string server = Place(testsFolder, Path.Combine("llama", "llama-server.exe"));

        Assert.Equal(server, LocalModel.FindServer(dotnetFolder, testsFolder, developmentBuild: true), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheInstalledAppFindsTheLocalAssistantsServerInItsLlamaFolder()
    {
        string installed = Folder("Plantoir");
        Place(installed, "Plantoir.exe");
        string server = Place(installed, Path.Combine("llama", "llama-server.exe"));

        Assert.Equal(server, LocalModel.FindServer(installed, installed, developmentBuild: false), StringComparer.OrdinalIgnoreCase);
    }

    // ---- #1036: an installed app runs only what was installed with it ---------------

    /// <summary>A newer program of the same name in a folder above the installed app is never the one run.</summary>
    [Fact]
    public void AnInstalledAppNeverRunsAToolsServerFoundAboveIt()
    {
        string installed = Folder(Path.Combine("Programs", "Plantoir"));
        string server = Place(installed, "plantoir-mcp.exe");
        File.SetLastWriteTimeUtc(server, DateTime.UtcNow.AddDays(-30));
        string planted = Place(_root, Path.Combine("Plantoir.Mcp", "bin", "Release", "net9.0", "win-x64", "publish", "plantoir-mcp.exe"));

        Assert.Equal(server, ClaudeCodeLauncher.FindServer(installed, installed, developmentBuild: false), StringComparer.OrdinalIgnoreCase);
        File.Delete(server);
        Assert.Null(ClaudeCodeLauncher.FindServer(installed, installed, developmentBuild: false));
        Assert.Equal(planted, ClaudeCodeLauncher.FindServer(installed, installed, developmentBuild: true), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnInstalledAppNeverRunsALocalAssistantsServerFoundAboveIt()
    {
        string installed = Folder(Path.Combine("Programs", "Plantoir"));
        string planted = Place(_root, Path.Combine("Vendor", "llama", "llama-server.exe"));

        Assert.Null(LocalModel.FindServer(installed, installed, developmentBuild: false));
        Assert.Equal(planted, LocalModel.FindServer(installed, installed, developmentBuild: true), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The kind of build is what the compiler was told, and Release, which publish.ps1 builds, is not development.</summary>
    [Fact]
    public void OnlyADebugBuildIsADevelopmentBuild()
    {
        string? configuration = typeof(ClaudeCodeLauncher).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;

        Assert.Equal(configuration == "Debug", DevelopmentBuild.IsThisOne);
    }

    /// <summary>
    /// This suite runs a Debug build, so the kind a Release build is cannot be
    /// asked of the program: it is read from the source (#1036's review). Red
    /// when a Release build would count as a development one, when either lookup
    /// stops asking, or when what teachers install stops being Release.
    /// </summary>
    [Fact]
    public void AReleaseBuildIsNeverADevelopmentBuildAndTeachersGetARelease()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string core = Path.Combine(app, "Plantoir.Core");
        string Source(params string[] place) => File.ReadAllText(Path.Combine([core, .. place])).Replace("\r\n", "\n");

        Assert.Contains("#if DEBUG\n    internal const bool IsThisOne = true;\n#else\n    internal const bool IsThisOne = false;\n#endif",
                        Source("Assist", "DevelopmentBuild.cs"));
        const string asks = "FindServer(Path.GetDirectoryName(Environment.ProcessPath), AppContext.BaseDirectory, DevelopmentBuild.IsThisOne);";
        Assert.Contains("public static string? FindServer() =>\n        " + asks, Source("Assist", "ClaudeCodeLauncher.cs"));
        Assert.Contains("public static string? FindServer() =>\n        " + asks, Source("Assist", "LocalModel.cs"));
        // DEBUG comes from the Debug configuration alone.
        Assert.DoesNotContain("DEBUG", Source("Plantoir.Core.csproj"));

        string publish = InstallerRunningWorkTests.PowerShellWithoutComments(File.ReadAllText(Path.Combine(app, "publish.ps1")));
        string[] builds = publish.Split('\n').Where(line => line.TrimStart().StartsWith("dotnet publish ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, builds.Length);
        Assert.All(builds, line => Assert.Contains(" -c Release ", line));
    }
}

using System.Xml.Linq;

namespace Plantoir.Tests;

/// <summary>
/// Plantoir Help is built in Windows' words and carried as <c>Help\</c> beside
/// Plantoir.exe (#886), so the app shows it from its own files and never
/// fetches a page. What the folder holds is <c>help/tests/test_windows_form.py</c>'s
/// (run by <see cref="PythonToolchainTests"/>); this is that the app's build,
/// its publish and a signed release each make or ask for it.
/// </summary>
public class HelpShipsWithTheAppTests
{
    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    private static XDocument Project() => XDocument.Load(Path.Combine(WindowsApp, "Plantoir", "Plantoir.csproj"));

    [Theory]
    [InlineData("BuildPlantoirHelp", "Build", "$(TargetDir)Help")]
    [InlineData("PublishPlantoirHelp", "Publish", "$(PublishDir)Help")]
    public void TheBuildAndThePublishWriteTheHelpFolder(string target, string after, string folder)
    {
        var element = Assert.Single(Project().Descendants("Target"), t => (string?)t.Attribute("Name") == target);
        Assert.Equal(after, (string?)element.Attribute("AfterTargets"));
        var exec = Assert.Single(element.Elements("Exec"));
        Assert.Equal($"$(_PlantoirHelpBuild) \"{folder}\"", (string?)exec.Attribute("Command"));
        // A page that breaks a check fails the build: nothing here swallows the exit code.
        Assert.Null(exec.Attribute("ContinueOnError"));
        Assert.Null(exec.Attribute("IgnoreExitCode"));
    }

    [Fact]
    public void ItIsBuiltByTheRuntimesPythonInWindowsWords()
    {
        string command = Assert.Single(Project().Descendants("_PlantoirHelpBuild")).Value;
        Assert.Contains(@"Vendor\runtime\python\python.exe", command);
        Assert.Contains(@"help\build_help.py", command);
        Assert.EndsWith("--windows", command);
    }

    /// <summary>The publish always builds it afresh; only an ordinary build may leave an unchanged one.</summary>
    [Fact]
    public void ThePublishNeverKeepsAnOldCopy()
    {
        var publish = Assert.Single(Project().Descendants("Target"), t => (string?)t.Attribute("Name") == "PublishPlantoirHelp");
        Assert.Null(publish.Attribute("Inputs"));
    }

    /// <summary>
    /// publish.ps1 refuses a signed release whose Help is not ready, before the
    /// long build, and any bundle whose published folder has no Help, before packaging.
    /// </summary>
    [Fact]
    public void ABundleWithoutHelpIsRefused()
    {
        string script = File.ReadAllText(Path.Combine(WindowsApp, "publish.ps1"));
        int ready = script.IndexOf("--release-windows $helpTrial", StringComparison.Ordinal);
        int publish = script.IndexOf(@"dotnet publish Plantoir\Plantoir.csproj", StringComparison.Ordinal);
        int there = script.IndexOf("The published folder has no Help", StringComparison.Ordinal);
        int package = script.IndexOf("# ---- Package:", StringComparison.Ordinal);
        Assert.True(ready > 0 && ready < publish, "a signed release does not ask whether Help is ready before the build");
        Assert.True(there > publish && there < package, "the published folder is not checked for Help before it is packaged");
    }
}

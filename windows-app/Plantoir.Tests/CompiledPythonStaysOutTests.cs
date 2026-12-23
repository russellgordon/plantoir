using System.Diagnostics;
using System.Xml.Linq;

namespace Plantoir.Tests;

/// <summary>
/// Compiled Python is not part of the recipe the app carries (#808, the mac's
/// #747): a test run by hand writes <c>__pycache__</c> beside the module it
/// imports, and until #808 only <c>scripts</c>' was left out of the bundle.
/// </summary>
public class CompiledPythonStaysOutTests
{
    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    /// <summary>Each of the four recipe folders leaves out every <c>__pycache__</c> folder and every <c>.pyc</c> and <c>.pyo</c> file.</summary>
    [Theory]
    [InlineData("patches")]
    [InlineData("scripts")]
    [InlineData("support")]
    [InlineData("contracts")]
    public void TheBundleLeavesOutCompiledPython(string folder)
    {
        var project = XDocument.Load(Path.Combine(WindowsApp, "Plantoir", "Plantoir.csproj"));
        var includes = new List<XElement>();
        foreach (var element in project.Descendants("Content"))
        {
            if ((string?)element.Attribute("Include") == $@"..\..\{folder}\**") includes.Add(element);
        }
        var include = Assert.Single(includes);
        string[] excluded = ((string?)include.Attribute("Exclude") ?? "").Split(';');
        Assert.Contains($@"..\..\{folder}\**\__pycache__\**", excluded);
        Assert.Contains($@"..\..\{folder}\**\*.pyc", excluded);
        Assert.Contains($@"..\..\{folder}\**\*.pyo", excluded);
    }

    /// <summary>
    /// The release's own proof, read from the published tree
    /// (<c>check-no-bytecode.ps1</c>, the counterpart of the mac's
    /// <c>release/check-no-bytecode.sh</c>): a tree with none passes, one with
    /// a cache folder or a loose <c>.pyc</c> or <c>.pyo</c> is refused and the file named, and
    /// a folder that holds no recipe is refused too.
    /// </summary>
    [Fact]
    public void ThePublishedTreeIsRefusedWithCompiledPythonInIt()
    {
        string publish = File.ReadAllText(Path.Combine(WindowsApp, "publish.ps1"));
        int check = publish.IndexOf("& (Join-Path $PSScriptRoot 'check-no-bytecode.ps1') $publishDir", StringComparison.Ordinal);
        int sign = publish.IndexOf("# ---- Sign (our own binaries", StringComparison.Ordinal);
        Assert.True(check >= 0 && check < sign, "publish.ps1 checks the published tree before it signs or packages it");

        string root = Path.Combine(Path.GetTempPath(), "plantoir-bytecode-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (none, saidNone) = Check(root);
            Assert.True(none != 0, saidNone);

            string swift = Path.Combine(root, "Toolchain", "support", "swift");
            Directory.CreateDirectory(swift);
            foreach (string folder in new[] { "patches", "scripts", "contracts" })
                Directory.CreateDirectory(Path.Combine(root, "Toolchain", folder));
            File.WriteAllText(Path.Combine(swift, "x.py"), "");
            var (clean, saidClean) = Check(root);
            Assert.True(clean == 0, saidClean);

            foreach (string name in new[] { "loose.pyc", "loose.pyo" })
            {
                string loose = Path.Combine(swift, name);
                File.WriteAllText(loose, "");
                var (withLoose, saidLoose) = Check(root);
                Assert.True(withLoose != 0 && saidLoose.Contains(name, StringComparison.Ordinal), $"{name}: {saidLoose}");
                File.Delete(loose);
            }

            Directory.CreateDirectory(Path.Combine(swift, "__pycache__"));
            var (withCache, saidCache) = Check(root);
            Assert.True(withCache != 0 && saidCache.Contains("__pycache__", StringComparison.Ordinal), saidCache);
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    private static (int ExitCode, string Said) Check(string publishFolder)
    {
        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File",
                                            Path.Combine(WindowsApp, "check-no-bytecode.ps1"), publishFolder })
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        var errors = process.StandardError.ReadToEndAsync();
        string said = process.StandardOutput.ReadToEnd() + errors.GetAwaiter().GetResult();
        process.WaitForExit();
        return (process.ExitCode, said);
    }
}

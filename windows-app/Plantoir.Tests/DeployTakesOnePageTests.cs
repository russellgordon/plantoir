using System.Diagnostics;
using System.Text;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D4b, Windows' copy of the Mac's D4c launcher half: deploy.ps1 takes
/// <c>--one-page &lt;folder&gt;</c> with <c>--target netlify|cloudflare|github</c>,
/// hands the folder to deploy.py's <c>--one-page</c> and does nothing else a
/// deploy does: no build, no build looked for, nothing recorded. With
/// <c>--to-folder</c>, with no <c>--target</c>, or with a folder holding no
/// index.html it refuses (exit 1) in deploy.sh's words. The launcher's own
/// blocks are run as written (lifted between their BEGIN/END markers) through
/// powershell.exe, with stand-ins for the runtime, the build and deploy.py.
/// No host is reached.
/// </summary>
public sealed class DeployTakesOnePageTests : IDisposable
{
    // MARK: - Stored properties

    private const string ToAWebsiteRefusal =
        "--one-page goes to a website: give it with --target netlify, --target cloudflare or --target github. Nothing was uploaded.";

    private const string TheDeployPyLine =
        "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"before\":\"d1\",\"after\":\"d2\"}";

    // A space in every path, as a teacher's folders may hold.
    private readonly string _root = Path.Combine(
        Directory.CreateTempSubdirectory("plantoir-d4b").FullName, "One page 1");

    private readonly string _onePage;

    // MARK: - Initializer

    public DeployTakesOnePageTests()
    {
        Directory.CreateDirectory(_root);
        _onePage = Path.Combine(_root, "the page");
        Directory.CreateDirectory(_onePage);
        File.WriteAllText(Path.Combine(_onePage, "index.html"), "<p>Coming soon</p>");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch
        {
        }
    }

    // MARK: - Functions

    private static string Block(string name)
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        int start = launcher.IndexOf("# BEGIN " + name, StringComparison.Ordinal);
        int end = launcher.IndexOf("# END " + name, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "deploy.ps1 has no " + name + " between its markers.");
        return launcher[start..end];
    }

    private static string Quoted(string text)
    {
        return "'" + text.Replace("'", "''") + "'";
    }

    /// Runs <paramref name="body"/> as a script with <paramref name="arguments"/>;
    /// returns its exit code and what it printed.
    private (int Exit, string Output) Run(string body, string arguments)
    {
        string script = Path.Combine(_root, "run.ps1");
        File.WriteAllText(script, "$ErrorActionPreference = 'Stop'\n" + body, new UTF8Encoding(true));
        var info = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" {arguments}")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd();
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit(120_000);
        File.Delete(script);
        Assert.True(errors.Trim().Length == 0, "powershell.exe wrote errors: " + errors);
        return (process.ExitCode, output.Replace("\r", ""));
    }

    /// The flag parse as deploy.ps1 runs it, then one line saying what it kept.
    private (int Exit, string Output) RunFlags(string arguments)
    {
        string body = "function Show-Help { Write-Host 'HELP' }\n" + Block("Deploy flags")
                      + "\nWrite-Output ('PARSED one=' + $ONE_PAGE + ' target=' + $TARGET)\n";
        return Run(body, arguments);
    }

    /// The native run as deploy.ps1 runs it, with a stand-in runtime whose
    /// "python" is a .cmd that writes each argument it is given to args.txt,
    /// prints deploy.py's line and exits 0. A stand-in build, trail line and
    /// publish record each leave a file behind when called.
    private (int Exit, string Output, List<string> Arguments) RunNative(string target, string onePage, string more = "")
    {
        string argsFile = Path.Combine(_root, "args.txt");
        string python = Path.Combine(_root, "python.cmd");
        File.WriteAllText(python,
            "@echo off\r\n" +
            ":loop\r\n" +
            "if \"%~1\"==\"\" goto done\r\n" +
            ">>\"" + argsFile + "\" echo [%~1]\r\n" +
            "shift\r\n" +
            "goto loop\r\n" +
            ":done\r\n" +
            "echo " + TheDeployPyLine.Replace("\"", "^\"") + "\r\n" +
            "exit /b 0\r\n");
        string prelude =
            "$NATIVE_RUNTIME = $true\n" +
            "$TARGET = " + Quoted(target) + "\n" +
            "$COURSE_CODE = 'ICS3U'\n$SECTION_NUM = '2'\n" +
            "$DIAGNOSE = ''\n$NON_INTERACTIVE = $false\n$TEAM_SLUG = ''\n" +
            "$KEEP_REPLACED_IN = " + Quoted(Path.Combine(_root, "kept")) + "\n" +
            "$ONE_PAGE = " + Quoted(onePage) + "\n" +
            more +
            "$GITHUB_TOKEN_FOR_THIS_DEPLOY = 't'\n$TOKEN = 't'\n$CF_TOKEN = 't'\n$CF_ACCOUNT = 'a'\n$HOST_TZ_OFFSET = '-0500'\n" +
            "$env:PLANTOIR_SCRIPTS_DIR = " + Quoted(_root) + "\n" +
            "function Enter-NativeRuntime { return " + Quoted(python) + " }\n" +
            "function Invoke-BuildFirstWhenAsked($py) { Set-Content -LiteralPath " + Quoted(Path.Combine(_root, "BUILT")) + " 'x' }\n" +
            "function Write-TrailLine($line) { Set-Content -LiteralPath " + Quoted(Path.Combine(_root, "TRAIL")) + " 'x' }\n" +
            "function Record-PublishedPages { Set-Content -LiteralPath " + Quoted(Path.Combine(_root, "RECORDED")) + " 'x' }\n";
        var (exit, output) = Run(prelude + Block("Native deploy run"), "");
        var arguments = new List<string>();
        foreach (string line in File.ReadAllLines(argsFile))
        {
            string trimmed = line.Trim();
            arguments.Add(trimmed.Substring(1, trimmed.Length - 2));
        }
        return (exit, output, arguments);
    }

    [Theory]
    [InlineData("netlify")]
    [InlineData("cloudflare")]
    [InlineData("github")]
    public void TheFolderIsHandedToDeployPyAndNothingIsBuiltOrRecorded(string target)
    {
        var (exit, output, arguments) = RunNative(target, _onePage);

        var expected = new List<string> { "-u", Path.Combine(_root, "deploy.py"), "--host-os", "windows" };
        if (target != "netlify")
        {
            expected.Add("--target");
            expected.Add(target);
        }
        expected.AddRange(new[] { "--course", "ICS3U", "--section", "2", "--one-page", _onePage });
        // GitHub Pages keeps the class website, so that Redo can bring it back (#669).
        if (target == "github") expected.AddRange(new[] { "--keep-replaced-in", Path.Combine(_root, "kept") });
        Assert.Equal(expected, arguments);
        Assert.Equal(0, exit);
        Assert.False(File.Exists(Path.Combine(_root, "BUILT")), "a one-page upload built the site");
        Assert.False(File.Exists(Path.Combine(_root, "TRAIL")), "a one-page upload wrote a trail line");
        Assert.False(File.Exists(Path.Combine(_root, "RECORDED")), "a one-page upload recorded published pages");
        Assert.False(Directory.Exists(Path.Combine(_root, "kept")), "a one-page upload kept something");
    }

    [Fact]
    public void DeployPysLineIsPassedThroughUnchanged()
    {
        var (_, output, _) = RunNative("netlify", _onePage);

        int count = 0;
        foreach (string line in output.Split('\n'))
        {
            if (line.TrimEnd() == TheDeployPyLine) count++;
        }
        Assert.True(count == 1, "deploy.py's line did not come through once, unchanged:\n" + output);
    }

    [Fact]
    public void AnOrdinaryDeployStillAsksForTheBuildAndPassesNoOnePage()
    {
        var (_, _, arguments) = RunNative("netlify", "");

        Assert.True(File.Exists(Path.Combine(_root, "BUILT")), "an ordinary deploy no longer asks for its build");
        Assert.DoesNotContain("--one-page", arguments);
    }

    /// #669: Undo Deploy of a GitHub Pages leg sends a kept version again.
    [Fact]
    public void AVersionPutBackOnGitHubPagesIsHandedToDeployPyAndNothingIsBuilt()
    {
        string before = new('1', 40), after = new('a', 40);
        var (exit, _, arguments) = RunNative("github", "",
            "$PUT_BACK_VERSION = " + Quoted(before) + "\n$REPLACING_VERSION = " + Quoted(after) + "\n");

        Assert.Equal(new List<string>
        {
            "-u", Path.Combine(_root, "deploy.py"), "--host-os", "windows", "--target", "github",
            "--course", "ICS3U", "--section", "2", "--keep-replaced-in", Path.Combine(_root, "kept"),
            "--put-back-version", before, "--replacing", after,
        }, arguments);
        Assert.Equal(0, exit);
        Assert.False(File.Exists(Path.Combine(_root, "BUILT")), "a version put back built the site");
    }

    [Fact]
    public void TheFlagIsTakenInBothSpellings()
    {
        var spaced = RunFlags("ICS3U 2 --target netlify --one-page \"" + _onePage + "\"");
        Assert.Equal(0, spaced.Exit);
        Assert.Contains("PARSED one=" + _onePage + " target=netlify", spaced.Output);

        var joined = RunFlags("ICS3U 2 --target=cloudflare \"--one-page=" + _onePage + "\"");
        Assert.Equal(0, joined.Exit);
        Assert.Contains("PARSED one=" + _onePage + " target=cloudflare", joined.Output);
    }

    [Fact]
    public void WithToFolderItIsRefusedInDeployShsWords()
    {
        var (exit, output) = RunFlags("ICS3U 2 --target netlify --to-folder \"" + _root + "\" --one-page \"" + _onePage + "\"");

        Assert.Equal(1, exit);
        Assert.Equal(ToAWebsiteRefusal, output.Trim());
    }

    [Fact]
    public void WithNoTargetItIsRefusedInDeployShsWords()
    {
        var (exit, output) = RunFlags("ICS3U 2 --one-page \"" + _onePage + "\"");

        Assert.Equal(1, exit);
        Assert.Equal(ToAWebsiteRefusal, output.Trim());
    }

    [Fact]
    public void AFolderWithNoIndexHtmlIsRefusedInDeployShsWords()
    {
        string empty = Path.Combine(_root, "no page");
        Directory.CreateDirectory(empty);

        var (exit, output) = RunFlags("ICS3U 2 --target netlify --one-page \"" + empty + "\"");

        Assert.Equal(1, exit);
        Assert.Equal("No page to upload at " + empty + ". Nothing was uploaded.", output.Trim());
    }

    [Fact]
    public void NoBuiltSiteIsLookedForForTheOnePage()
    {
        string lookUp =
            "$COURSE_CODE = 'ICS3U'\n$SECTION_NUM = '2'\n" +
            "$MERGED_DIR_HOST = " + Quoted(Path.Combine(_root, "merged")) + "\n" +
            "$SECTION_DIR_HOST = " + Quoted(Path.Combine(_root, "merged", "section2")) + "\n" +
            "$PUBLIC_DIR_HOST = " + Quoted(Path.Combine(_root, "merged", "section2", "public")) + "\n";
        string after = "\nWrite-Output 'WENT ON'\n";

        var onePage = Run(lookUp + "$ONE_PAGE = " + Quoted(_onePage) + "\n" + Block("Built site looked for") + after, "");
        Assert.Equal(0, onePage.Exit);
        Assert.Equal("WENT ON", onePage.Output.Trim());

        var ordinary = Run(lookUp + "$ONE_PAGE = ''\n" + Block("Built site looked for") + after, "");
        Assert.Equal(1, ordinary.Exit);
        Assert.DoesNotContain("WENT ON", ordinary.Output);
    }
}

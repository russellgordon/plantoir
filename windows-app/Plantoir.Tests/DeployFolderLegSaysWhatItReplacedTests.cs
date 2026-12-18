using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D1a: deploy.ps1's folder leg, run with <c>--keep-replaced-in &lt;dir&gt;</c>,
/// keeps every file the copy replaces or removes (and makes every folder it
/// removes) before the copy, then mirrors as before, and prints one
/// <c>PLANTOIR_DEPLOY_REPLACED:</c> line, the Mac's folder line. The launcher's
/// copy is run as written (lifted between its BEGIN/END markers) through
/// powershell.exe, and through pwsh too where it is installed, on folders
/// this test makes and removes itself. No host is reached.
/// </summary>
public sealed class DeployFolderLegSaysWhatItReplacedTests : IDisposable
{
    // MARK: - Stored properties

    private const string Marker = "PLANTOIR_DEPLOY_REPLACED: ";

    // Spaces, brackets and a letter outside ASCII, as a teacher's folders may hold.
    private readonly string _root = Path.Combine(
        Directory.CreateTempSubdirectory("plantoir-d1a").FullName, "Cours [été] 1");

    // MARK: - Initializer

    public DeployFolderLegSaysWhatItReplacedTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(_root)!, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch
        {
        }
    }

    // MARK: - Functions

    private static string CopyBlock()
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        int start = launcher.IndexOf("# BEGIN Copy-SiteToFolder", StringComparison.Ordinal);
        int end = launcher.IndexOf("# END Copy-SiteToFolder", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "deploy.ps1 has no Copy-SiteToFolder between its markers.");
        return launcher[start..end];
    }

    private static List<string> ShellsHere()
    {
        var shells = new List<string> { "powershell.exe" };
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string folder in path.Split(Path.PathSeparator))
        {
            if (folder.Length > 0 && File.Exists(Path.Combine(folder, "pwsh.exe")))
            {
                shells.Add(Path.Combine(folder, "pwsh.exe"));
                break;
            }
        }
        return shells;
    }

    private static string Quoted(string text)
    {
        return "'" + text.Replace("'", "''") + "'";
    }

    /// The copy as the folder leg runs it; returns what it printed.
    private string RunCopy(string shell, string source, string target, string keepIn)
    {
        return RunCopy(shell, source, target, keepIn, "");
    }

    /// The copy under the script's own <c>$ErrorActionPreference = 'Stop'</c>
    /// (deploy.ps1's line 3), with <paramref name="standIn"/> defined after the
    /// block, so a stand-in function replaces the block's own.
    private string RunCopy(string shell, string source, string target, string keepIn, string standIn)
    {
        string script = Path.Combine(_root, "run.ps1");
        string keepArgument = keepIn.Length == 0 ? "''" : Quoted(keepIn);
        string call = "\n$copy = Copy-SiteToFolder " + Quoted(source) + " " + Quoted(target) + " " + keepArgument
                      + "\nWrite-Output (\"EXIT=\" + $copy.Exit)\nWrite-Output $copy.Line\n";
        File.WriteAllText(script, "$ErrorActionPreference = 'Stop'\n" + CopyBlock() + "\n" + standIn + call, new UTF8Encoding(true));
        var info = new ProcessStartInfo(shell, $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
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
        Assert.True(errors.Trim().Length == 0, shell + " wrote errors: " + errors);
        return output;
    }

    private static JsonElement TheOneLine(string output)
    {
        string? found = null;
        int count = 0;
        foreach (string line in output.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith(Marker, StringComparison.Ordinal))
            {
                found = trimmed.Substring(Marker.Length);
                count++;
            }
        }
        Assert.True(count == 1, "expected exactly one " + Marker + "line, saw " + count + ":\n" + output);
        return JsonDocument.Parse(found!).RootElement.Clone();
    }

    private static int ExitOf(string output)
    {
        foreach (string line in output.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith("EXIT=", StringComparison.Ordinal)) return int.Parse(trimmed.Substring(5));
        }
        Assert.Fail("no EXIT= line:\n" + output);
        return -1;
    }

    private static List<string> AddedOf(JsonElement line)
    {
        var added = new List<string>();
        foreach (JsonElement item in line.GetProperty("added").EnumerateArray())
        {
            added.Add(item.GetString()!);
        }
        return added;
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// A site published once, then built again: index.html changed, old/ (a page
    /// and a folder inside it) taken down, units/new/ (a page in a new folder) and
    /// fresh.html added, same.html untouched.
    private (string Source, string Target) PublishedThenChanged()
    {
        string source = Path.Combine(_root, "public");
        string target = Path.Combine(_root, "Site [été]", "section1");
        Write(Path.Combine(target, "index.html"), "old front page");
        Write(Path.Combine(target, "same.html"), "same");
        Write(Path.Combine(target, "old", "gone.html"), "taken down");
        Write(Path.Combine(target, "old", "inner", "deep.html"), "taken down too");
        Write(Path.Combine(source, "index.html"), "new front page, longer");
        Write(Path.Combine(source, "fresh.html"), "fresh");
        Write(Path.Combine(source, "units", "new", "lesson é.html"), "lesson");
        File.Copy(Path.Combine(target, "same.html"), Path.Combine(source, "same.html"));
        File.SetLastWriteTimeUtc(Path.Combine(source, "same.html"), File.GetLastWriteTimeUtc(Path.Combine(target, "same.html")));
        return (source, target);
    }

    [Fact]
    public void AReplacedPageIsKeptAndTheNewOneIsPublished()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            string kept = Path.Combine(_root, "kept [1] é " + Path.GetFileNameWithoutExtension(shell));
            JsonElement line = TheOneLine(RunCopy(shell, source, target, kept));
            Assert.Equal("local_folder", line.GetProperty("destination").GetString());
            Assert.Equal(JsonValueKind.Null, line.GetProperty("before").ValueKind);
            Assert.Equal(JsonValueKind.Null, line.GetProperty("after").ValueKind);
            Assert.Equal(kept, line.GetProperty("kept").GetString());
            Assert.Equal("old front page", File.ReadAllText(Path.Combine(kept, "index.html")));
            Assert.Equal("new front page, longer", File.ReadAllText(Path.Combine(target, "index.html")));
            Assert.False(File.Exists(Path.Combine(kept, "same.html")), shell + ": an unchanged page is not kept");
            Assert.False(File.Exists(Path.Combine(kept, "fresh.html")), shell + ": an added page has nothing to keep");
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    [Fact]
    public void ARemovedPageAndFolderAreKeptAndTakenFromTheDestination()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            string kept = Path.Combine(_root, "kept " + Path.GetFileNameWithoutExtension(shell));
            TheOneLine(RunCopy(shell, source, target, kept));
            Assert.Equal("taken down", File.ReadAllText(Path.Combine(kept, "old", "gone.html")));
            Assert.Equal("taken down too", File.ReadAllText(Path.Combine(kept, "old", "inner", "deep.html")));
            Assert.True(Directory.Exists(Path.Combine(kept, "old", "inner")), shell + ": a removed folder is made where it is kept");
            Assert.False(Directory.Exists(Path.Combine(target, "old")), shell + ": the removed folder left the destination");
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    [Fact]
    public void AddedFilesThenFoldersDeepestFirstAreListed()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            string kept = Path.Combine(_root, "kept " + Path.GetFileNameWithoutExtension(shell));
            JsonElement line = TheOneLine(RunCopy(shell, source, target, kept));
            var expected = new List<string> { "fresh.html", "units/new/lesson é.html", "units/new", "units" };
            Assert.Equal(expected, AddedOf(line));
            // What the mirror really added is what the line says it added.
            foreach (string added in expected)
            {
                string onDisk = Path.Combine(target, added.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(onDisk) || Directory.Exists(onDisk), shell + ": " + added + " is in the destination");
            }
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    [Fact]
    public void WithoutTheFlagNothingIsKeptAndKeptIsNull()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            int entriesBefore = Directory.GetFileSystemEntries(_root).Length;
            string output = RunCopy(shell, source, target, "");
            JsonElement line = TheOneLine(output);
            Assert.Equal(JsonValueKind.Null, line.GetProperty("kept").ValueKind);
            Assert.Contains("EXIT=", output, StringComparison.Ordinal);
            Assert.Equal(entriesBefore, Directory.GetFileSystemEntries(_root).Length);
            Assert.Equal("new front page, longer", File.ReadAllText(Path.Combine(target, "index.html")));
            Assert.False(Directory.Exists(Path.Combine(target, "old")));
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    /// A folder's read-only attribute does not stop Windows writing in it, so the
    /// place to keep is a file where the folder should be: making it fails.
    [Fact]
    public void KeepingThatFailsLeavesKeptNullAndTheDeployGoesAhead()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            string kept = Path.Combine(_root, "not a folder " + Path.GetFileNameWithoutExtension(shell));
            File.WriteAllText(kept, "a file, not a folder");
            string output = RunCopy(shell, source, target, kept);
            JsonElement line = TheOneLine(output);
            Assert.Equal(JsonValueKind.Null, line.GetProperty("kept").ValueKind);
            Assert.True(ExitOf(output) < 8, shell + ": the copy went ahead and succeeded:\n" + output);
            Assert.Equal("new front page, longer", File.ReadAllText(Path.Combine(target, "index.html")));
            Assert.False(Directory.Exists(Path.Combine(target, "old")));
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    /// Keeping that fails part way: the first files are kept, then one cannot be
    /// (a read-only file already where it would go), so kept is null and the
    /// deploy goes ahead.
    [Fact]
    public void KeepingThatFailsPartWayLeavesKeptNullAndTheDeployGoesAhead()
    {
        foreach (string shell in ShellsHere())
        {
            var (source, target) = PublishedThenChanged();
            string kept = Path.Combine(_root, "part way " + Path.GetFileNameWithoutExtension(shell));
            Write(Path.Combine(kept, "old", "inner", "deep.html"), "in the way");
            File.SetAttributes(Path.Combine(kept, "old", "inner", "deep.html"), FileAttributes.ReadOnly);
            string output = RunCopy(shell, source, target, kept);
            JsonElement line = TheOneLine(output);
            Assert.Equal(JsonValueKind.Null, line.GetProperty("kept").ValueKind);
            Assert.True(ExitOf(output) < 8, shell + ": the copy went ahead and succeeded:\n" + output);
            Assert.Equal("new front page, longer", File.ReadAllText(Path.Combine(target, "index.html")));
            Assert.False(Directory.Exists(Path.Combine(target, "old")));
            Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
            Directory.Delete(source, recursive: true);
        }
    }

    /// A folder that cannot be read (a subfolder the account may not list, a path
    /// too long for Windows PowerShell, a folder a sync program takes away during
    /// the walk), stood in for by a walk that throws: nothing is kept, nothing is
    /// listed, and robocopy copies as it did before D1a, with or without the flag.
    [Fact]
    public void AFolderThatCannotBeReadStillDeploysWithKeptNullAndNothingAdded()
    {
        const string walkThatThrows = "function Get-FolderEntries([string]$root) { throw 'cannot list a subfolder' }\n";
        foreach (string shell in ShellsHere())
        {
            foreach (bool withFlag in new[] { true, false })
            {
                var (source, target) = PublishedThenChanged();
                string kept = withFlag ? Path.Combine(_root, "unread " + Path.GetFileNameWithoutExtension(shell)) : "";
                string output = RunCopy(shell, source, target, kept, walkThatThrows);
                JsonElement line = TheOneLine(output);
                Assert.Equal(JsonValueKind.Null, line.GetProperty("kept").ValueKind);
                Assert.Empty(AddedOf(line));
                Assert.True(ExitOf(output) < 8, shell + ": the copy went ahead and succeeded:\n" + output);
                Assert.Equal("new front page, longer", File.ReadAllText(Path.Combine(target, "index.html")));
                Assert.False(Directory.Exists(Path.Combine(target, "old")));
                Directory.Delete(Path.Combine(_root, "Site [été]"), recursive: true);
                Directory.Delete(source, recursive: true);
            }
        }
    }

    /// The folder leg itself: the flag is read, the copy goes through the block,
    /// and the line is printed beside Record-PublishedPages, after it.
    [Fact]
    public void TheFolderLegTakesTheFlagAndPrintsTheLineBesideTheRecord()
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        Assert.Contains("'^--keep-replaced-in$'", launcher, StringComparison.Ordinal);
        Assert.Contains("$KEEP_REPLACED_IN = Resolve-PublishFolder $KEEP_REPLACED_IN $ScriptDir", launcher, StringComparison.Ordinal);
        Assert.Contains("$folderCopy = Copy-SiteToFolder $PUBLIC_DIR_HOST $targetDir $KEEP_REPLACED_IN", launcher, StringComparison.Ordinal);
        int record = launcher.IndexOf("Record-PublishedPages $SECTION_DIR_HOST $COURSE_CODE $SECTION_NUM \"folder\"", StringComparison.Ordinal);
        int line = launcher.IndexOf("Write-Host $folderCopy.Line", StringComparison.Ordinal);
        Assert.True(record > 0 && line > record, "the line is printed after Record-PublishedPages");
    }
}

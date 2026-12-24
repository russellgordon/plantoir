using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1152: every program that takes or gives back a lease says so in
/// Plantoir's own folder, which is what an open window listens to
/// (<see cref="LeaseWatcherTests"/>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LeaseNoticeTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Course = "ICS3U";
    private static readonly DateTime LongAgo = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-lease-notice-");

    // ---- Computed properties -------------------------------------------------------

    private string Courses => Path.Combine(_folder, "courses");

    // ---- Initializer ---------------------------------------------------------------

    public LeaseNoticeTests() => Directory.CreateDirectory(Courses);

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        LeaseFiles.OfATest.Value = null;
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>Whether <paramref name="act"/> touched the notice's file.</summary>
    private static bool Says(Action act)
    {
        LeaseNotice.MakeItsFile();
        File.SetLastWriteTimeUtc(LeaseNotice.FilePath, LongAgo);
        act();
        return File.GetLastWriteTimeUtc(LeaseNotice.FilePath) != LongAgo;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TakingALeaseAndGivingItBackAreEachSaid(bool anImports)
    {
        WorkLease.Held? held = null;
        Assert.True(Says(() =>
        {
            if (anImports) ReferenceStaging.TryClaim(Courses, Course, "in use");
            else held = WorkLease.Take(_folder, Course, WorkLease.Publishing);
        }), "a lease was taken and nothing was said");
        Assert.True(Says(() =>
        {
            if (anImports) ReferenceStaging.GiveBack(Courses, Course);
            else held!.Dispose();
        }), "a lease was given back and nothing was said");
    }

    /// <summary>A lease another program held open (a virus scanner) is said to be gone once it is, not before.</summary>
    [Fact]
    public async Task ALeaseThatGoesLateIsSaidWhenItGoes()
    {
        var tried = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkLease.Held held = WorkLease.Take(_folder, Course, WorkLease.Publishing);
        string file = Assert.Single(Directory.GetFiles(_folder, "*.lease", SearchOption.AllDirectories));
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { TriesEnded = tried.SetResult };
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(Says(held.Dispose), "said while the lease was still there");
        }
        await tried.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(File.Exists(file));
        Assert.NotEqual(LongAgo, File.GetLastWriteTimeUtc(LeaseNotice.FilePath));
    }

    /// <summary>
    /// A writer never makes the file: under a packaged assistant a new one
    /// would be private to it, and every later notice of its would go there.
    /// </summary>
    [Fact]
    public void AWriterMakesNoFileWhenNobodyListens()
    {
        File.Delete(Path.Combine(MadeFolder(), LeaseNotice.FileName));
        using (WorkLease.Take(_folder, Course, WorkLease.Publishing))
        {
            Assert.Single(Directory.GetFiles(_folder, "*.lease", SearchOption.AllDirectories));
        }
        Assert.False(File.Exists(LeaseNotice.FilePath));
    }

    private static string MadeFolder() => Directory.CreateDirectory(LeaseNotice.Folder).FullName;

    /// <summary>
    /// A launcher that takes leases of its own (<c>deploy.ps1</c>, #956) says
    /// so as these programs do: once they are taken and once they are given
    /// back, by touching the same file and never making it.
    /// </summary>
    [Fact]
    public void ALauncherThatTakesLeasesSaysSo()
    {
        foreach (string launcher in new[] { "setup.ps1", "preview.ps1", "deploy.ps1" })
        {
            string text = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, launcher));
            string code = Regex.Replace(text, @"^\s*#.*$", "", RegexOptions.Multiline);
            if (!Regex.IsMatch(code, @"\.lease['""]")) continue;
            Assert.Contains($@"'Plantoir\{LeaseNotice.FolderName}\{LeaseNotice.FileName}'", code);
            Assert.Contains("[IO.File]::SetLastWriteTimeUtc(", code);
            Assert.True(Regex.Matches(code, @"\bSend-LeaseNotice\b").Count >= 3,
                        launcher + " takes leases and does not say so both as it takes them and as it gives them back");
        }
    }

    /// <summary>A program keeps the folder it works in open, so the window's own servers work in theirs and not in the teacher's.</summary>
    [Fact]
    public void TheWindowsServersDoNotWorkInTheTeachersFolder()
    {
        string client = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Services", "McpClient.cs"));
        Assert.Contains("WorkingDirectory = Path.GetDirectoryName(serverPath) ?? \"\",", client);
        Assert.True(Regex.Matches(client, @"\bWorkingDirectory\s*=").Count == 1, "a server is started in a second way");
        // The copies it saves are looked for in the teacher's folder, not in the server's own (#1145).
        Assert.Contains("new McpClient(server, registered, workspacePath)", client);
    }
}

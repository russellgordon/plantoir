using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Principal;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// The small backup's walk of Media (#912 W4): it reads exactly what Windows'
/// own whole zip (<c>CourseArchiver.ZipFolder</c>) holds under the course's
/// top-level folder listed as exactly <c>Media</c>, and makes every refusal
/// before anything is written. A translation of the mac's
/// <c>SharedMediaStoreTests</c> (<c>testAFolderSpelledOtherwiseStaysInTheZip</c>,
/// the walk's half of 896 to 930) where NTFS allows; the mac's <c>zip -r</c>
/// link rules do not apply, Windows copies its own whole zip.
/// </summary>
public sealed class SharedMediaWalkTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-walk-");

    private readonly List<string> _deniedFolders = [];

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (string folder in _deniedFolders)
        {
            ListDenyBitesFactAttribute.Allow(folder);
        }
        ReferenceFixtures.Remove(_root);
    }

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void TheWalkHoldsWhatTheWholeZipHolds()
    {
        string course = Path.Combine(_root, "ICS3U");
        Write(Path.Combine(course, "index.md"), "page");
        Write(Path.Combine(course, "Media", "a.png"), "aaa");
        Write(Path.Combine(course, "Media", "unit 2", "graph.png"), "graph");
        Directory.CreateDirectory(Path.Combine(course, "Media", "empty"));
        Write(Path.Combine(course, "Media", ".DS_Store"), "finder");
        Write(Path.Combine(course, "Media", "node_modules", "x.js"), "js");
        string outside = Path.Combine(_root, "elsewhere");
        Write(Path.Combine(outside, "far.png"), "far");
        ReferenceFixtures.Junction(Path.Combine(course, "Media", "linked"), outside);

        string zip = Path.Combine(_root, "whole.zip");
        CourseArchiver.ZipFolder(course, zip);
        List<string> zipped = [];
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.FullName.StartsWith("ICS3U/Media/", StringComparison.Ordinal))
                {
                    zipped.Add(entry.FullName);
                }
            }
        }

        SharedMediaWalked? walked = SharedMediaWalk.Media(course, refusingNamesTheListCannotCarry: true);

        Assert.NotNull(walked);
        List<string> walkedFiles = [];
        foreach (SharedMediaWalkedFile file in walked!.Files)
        {
            walkedFiles.Add("ICS3U/" + file.Path);
        }
        List<string> zippedFiles = [];
        List<string> zippedFolders = [];
        foreach (string name in zipped)
        {
            if (name.EndsWith('/')) zippedFolders.Add(name.Substring("ICS3U/".Length).TrimEnd('/'));
            else zippedFiles.Add(name);
        }
        Assert.Equal(Sorted(zippedFiles), Sorted(walkedFiles));
        Assert.Equal(Sorted(["ICS3U/Media/a.png", "ICS3U/Media/unit 2/graph.png"]), Sorted(walkedFiles));
        List<string> walkedFolders = [];
        foreach (SharedMediaList.MediaFolder folder in walked.Folders)
        {
            walkedFolders.Add(folder.Path);
        }
        Assert.Equal(Sorted(["Media", "Media/empty", "Media/unit 2"]), Sorted(walkedFolders));
        Assert.Equal(Sorted(walkedFolders), Sorted(zippedFolders));
        foreach (SharedMediaWalkedFile file in walked.Files)
        {
            if (file.Path == "Media/unit 2/graph.png")
            {
                Assert.Equal(5, file.Size);
                Assert.Equal(Path.Combine(course, "Media", "unit 2", "graph.png"), file.SourcePath);
                Assert.Equal(File.GetLastWriteTimeUtc(file.SourcePath), file.Modified.UtcDateTime);
            }
        }
    }

    [Fact]
    public void AFolderSpelledOtherwiseIsNotMedia()
    {
        string course = Path.Combine(_root, "ICS3U");
        Write(Path.Combine(course, "media", "a.png"), "aaa");

        Assert.Null(SharedMediaWalk.Media(course, refusingNamesTheListCannotCarry: true));
    }

    [Fact]
    public void TheLimitIsTwoHundredThousandEntries()
    {
        Assert.Equal(200_000, SharedMediaWalk.MostMediaEntries);
    }

    [Fact]
    public void TooManyEntriesIsRefusedBeforeAnythingIsWritten()
    {
        string working = Path.Combine(_root, "working");
        string course = Path.Combine(working, "courses", "ICS3U");
        for (int index = 0; index < 5; index++)
        {
            Write(Path.Combine(course, "Media", "picture" + index + ".png"), "p" + index);
        }
        List<string> before = Everything(working);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => SharedMediaWalk.Media(course, refusingNamesTheListCannotCarry: true, mostEntries: 3));

        Assert.Equal(SharedMediaProblemCase.MediaHasTooManyEntries, problem.Case);
        Assert.Equal(3, problem.Count);
        Assert.Equal(before, Everything(working));
        Assert.False(Directory.Exists(Path.Combine(working, "courses", "_backups")));
    }

    [ListDenyBitesFact]
    public void AFolderThatCannotBeListedIsNamed()
    {
        string course = Path.Combine(_root, "ICS3U");
        Write(Path.Combine(course, "Media", "a.png"), "aaa");
        string locked = Path.Combine(course, "Media", "locked");
        Write(Path.Combine(locked, "inside.png"), "in");
        _deniedFolders.Add(locked);
        ListDenyBitesFactAttribute.Deny(locked);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => SharedMediaWalk.Media(course, refusingNamesTheListCannotCarry: true));

        Assert.Equal(SharedMediaProblemCase.MediaFolderUnreadable, problem.Case);
        Assert.Equal("locked", problem.Named);
        string template = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["mediaFolderUnreadableOnWindows"]!.GetValue<string>();
        Assert.Equal(template.Replace("{PATH}", "locked"), problem.Message);
    }

    /// <summary>A folder deeper inside Media is named by its whole path inside Media, "unit 2/week 1", never with "Media/" (#912 eve-2, the mac's twin).</summary>
    [ListDenyBitesFact]
    public void AFolderDeeperInsideMediaIsNamedByItsPathInsideMedia()
    {
        string course = Path.Combine(_root, "ICS3U");
        Write(Path.Combine(course, "Media", "a.png"), "aaa");
        string locked = Path.Combine(course, "Media", "unit 2", "week 1");
        Write(Path.Combine(locked, "graph.png"), "in");
        _deniedFolders.Add(locked);
        ListDenyBitesFactAttribute.Deny(locked);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => SharedMediaWalk.Media(course, refusingNamesTheListCannotCarry: true));

        Assert.Equal(SharedMediaProblemCase.MediaFolderUnreadable, problem.Case);
        Assert.Equal("unit 2/week 1", problem.Named);
        Assert.DoesNotContain("Media/", problem.Message, StringComparison.Ordinal);
    }

    // ---- Helpers -------------------------------------------------------------------

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static List<string> Sorted(List<string> items)
    {
        List<string> copy = new(items);
        copy.Sort(StringComparer.Ordinal);
        return copy;
    }

    private static List<string> Everything(string folder)
    {
        List<string> paths = [];
        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            paths.Add(path);
        }
        paths.Sort(StringComparer.Ordinal);
        return paths;
    }
}

/// <summary>
/// Runs a test only where a deny of <c>ListDirectory</c> stops this account
/// listing a folder (an account holding the backup privilege would list it
/// anyway); otherwise the test is skipped with the reason, never silently.
/// </summary>
public sealed class ListDenyBitesFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> DenyBites = new(Probe);

    public ListDenyBitesFactAttribute()
    {
        if (!DenyBites.Value)
            Skip = "A deny of ListDirectory does not stop this account listing a folder, so 'a folder that cannot "
                 + "be listed is named' cannot be tried on the disk here.";
    }

    public static void Deny(string folder)
    {
        var info = new DirectoryInfo(folder);
        DirectorySecurity security = info.GetAccessControl();
        security.AddAccessRule(Rule());
        info.SetAccessControl(security);
    }

    public static void Allow(string folder)
    {
        try
        {
            var info = new DirectoryInfo(folder);
            DirectorySecurity security = info.GetAccessControl();
            security.RemoveAccessRule(Rule());
            info.SetAccessControl(security);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static FileSystemAccessRule Rule() => new(WindowsIdentity.GetCurrent().User!,
        FileSystemRights.ListDirectory, AccessControlType.Deny);

    private static bool Probe()
    {
        string folder = RunOwnedTempFolders.Create("plantoir-912-list-deny-");
        string inside = Path.Combine(folder, "inside");
        Directory.CreateDirectory(inside);
        try
        {
            Deny(inside);
            try
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(inside)) { }
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
        finally
        {
            Allow(inside);
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }
}

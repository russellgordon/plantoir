using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// A small backup is written in the write rule's order (#912 W5):
/// <c>course-management.json</c> → <c>backups.sharedMedia.writeRule</c> and the mac's
/// <c>writeSmallBackup</c> steps 0 to 7. A translation of the mac's
/// <c>SharedMediaStoreTests</c>: <c>testASecondBackupAddsOnlyWhatChanged</c>, the stop
/// half of <c>testACrashAtEveryPointLeavesEveryPublishedBackupWhole</c> (W7a adds the
/// sweeps), a copy that does not match, a picture changing while saved, the "next
/// backup mends it" half, a list that could not be read, a folder spelled
/// <c>media</c>, a system error never the sentence, a picture that cannot be written,
/// the writer half of <c>assertRefusedBeforeTheStoreIsTouched</c>, and the write half of
/// a backup of a locked course.
/// </summary>
public sealed class SharedMediaWriterTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-writer-");

    private readonly List<string> _deniedFolders = [];

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (string folder in _deniedFolders)
        {
            CreateDenyBitesFactAttribute.Allow(folder);
        }
        try { ReferenceLock.Unlock(_root); } catch { }
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the tests ------------------------------------------------------

    [Fact]
    public void TheZipHoldsThePagesAndTheListAndNoMedia()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);

        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, Name(0));

        string whole = Path.Combine(_root, "whole.zip");
        CourseArchiver.ZipFolder(course, whole);
        SortedSet<string> expected = new(StringComparer.Ordinal);
        foreach (string entry in EntriesOf(whole))
        {
            if (!entry.StartsWith(Code + "/Media/", StringComparison.Ordinal))
            {
                expected.Add(entry);
            }
        }
        expected.Add(SharedMediaNames.Marker);
        Assert.Equal(expected, new SortedSet<string>(EntriesOf(written.ZipPath), StringComparer.Ordinal));
        Assert.Contains(Code + "/section1/Unit 1/Day 1.md", expected);

        SharedMediaList list = ListInside(written.ZipPath);
        SortedSet<string> walkedPaths = new(StringComparer.Ordinal);
        foreach (SharedMediaWalkedFile file in SharedMediaWalk.Media(course, false)!.Files)
        {
            walkedPaths.Add(file.Path);
        }
        SortedSet<string> listedPaths = new(StringComparer.Ordinal);
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            listedPaths.Add(file.Path);
        }
        Assert.Equal(walkedPaths, listedPaths);
        Assert.Contains("Media/sub/c.jpg", listedPaths);
        Assert.Equal(written.List.Encode(), list.Encode());   // the record keeps its clock's ticks; the list keeps milliseconds
    }

    [Fact]
    public void ASecondBackupAddsOnlyWhatChanged()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);

        SharedMediaStore.Written first = store.WriteSmallBackup(course, Code, Name(0));
        Assert.True(first.FilesAdded > 5, "the first backup adds every distinct file: " + first.FilesAdded);

        SharedMediaStore.Written second = store.WriteSmallBackup(course, Code, Name(1));
        Assert.Equal(0, second.FilesAdded);

        File.WriteAllBytes(Path.Combine(course, "Media", "sub", "c.jpg"), RandomNumberGenerator.GetBytes(4000));
        SharedMediaStore.Written third = store.WriteSmallBackup(course, Code, Name(2));
        Assert.Equal(1, third.FilesAdded);

        File.Move(Path.Combine(course, "Media", "private.png"), Path.Combine(course, "Media", "renamed.png"));
        SharedMediaStore.Written fourth = store.WriteSmallBackup(course, Code, Name(3));
        Assert.Equal(0, fourth.FilesAdded);

        SharedMediaProblem taken = Assert.Throws<SharedMediaProblem>(() => store.WriteSmallBackup(course, Code, Name(3)));
        Assert.Equal(SharedMediaProblemCase.NameAlreadyTaken, taken.Case);
        Assert.Equal(Name(3), taken.Named);

        SharedMediaProblem whole = Assert.Throws<SharedMediaProblem>(
            () => store.WriteSmallBackup(course, Code, "ICS3U_backup_2026-11-13_183804_menu-section1.zip"));
        Assert.Equal(SharedMediaProblemCase.NotASmallBackupName, whole.Case);
    }

    [Fact]
    public void AStopAtEveryPointLeavesNoPublishedZipWithoutItsFiles()
    {
        SharedMediaStore.WritePoint[] points =
        [
            SharedMediaStore.WritePoint.PendingWritten,
            SharedMediaStore.WritePoint.MediaStored,
            SharedMediaStore.WritePoint.ZipWritten,
            SharedMediaStore.WritePoint.ListCopied,
            SharedMediaStore.WritePoint.ZipPublished,
        ];
        foreach (SharedMediaStore.WritePoint point in points)
        {
            string courses = Path.Combine(_root, "stop-" + point, "courses");
            string course = MakeAwkwardCourse(courses);
            var stopping = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
            {
                Reached = (SharedMediaStore.WritePoint reached) =>
                {
                    if (reached == point)
                    {
                        throw new InvalidOperationException("stopped at " + point);
                    }
                },
                TidiesUpAfterAFailure = false,
            });

            Assert.Throws<SharedMediaProblem>(() => stopping.WriteSmallBackup(course, Code, Name(0)));

            string finalZip = Path.Combine(courses, "_backups", Code, Name(0));
            bool published = File.Exists(finalZip);
            Assert.True(published == (point == SharedMediaStore.WritePoint.ZipPublished), point + ": published " + published);
            if (published)
            {
                SharedMediaList list = ListInside(finalZip);
                Assert.NotEmpty(list.Media);
                foreach (string checksum in list.Checksums)
                {
                    string kept = Path.Combine(stopping.StoreFolder, SharedMediaNames.StoreFileOf(checksum));
                    Assert.True(File.Exists(kept), point + ": " + checksum + " is kept");
                    Assert.Equal(checksum, SharedMediaFiles.Checksum(kept));
                }
            }
        }
    }

    [Fact]
    public void ACopyThatDoesNotMatchPublishesNothing()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        var damaging = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            CopiedIntoTheStore = (string temporary) => File.WriteAllText(temporary, "damaged"),
        });

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => damaging.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.StoreCopyDidNotMatch, problem.Case);
        Assert.Empty(Directory.GetFiles(damaging.FilesFolder, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(courses, "_backups", Code)));
        Assert.Empty(Directory.GetFileSystemEntries(damaging.PendingFolder));
    }

    [Fact]
    public void APictureThatChangesWhileBeingSavedIsNamed()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{}");
        string picture = Path.Combine(course, "Media", "unit 2", "graph.png");
        Write(picture, RandomNumberGenerator.GetBytes(5000));
        var changing = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            CopiedIntoTheStore = (string temporary) =>
            {
                File.WriteAllText(temporary, "damaged");
                File.WriteAllText(picture, "changed");
            },
        });

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => changing.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.MediaChangedWhileBeingSaved, problem.Case);
        Assert.Equal("unit 2/graph.png", problem.Named);
    }

    /// <summary>A store copy that did not match names the picture by its path inside Media (#912 eve-2b).</summary>
    [Fact]
    public void ACopyThatDoesNotMatchNamesThePictureByItsPathInsideMedia()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{}");
        Write(Path.Combine(course, "Media", "unit 2", "graph.png"), RandomNumberGenerator.GetBytes(500));
        var damaging = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            CopiedIntoTheStore = (string temporary) => File.WriteAllText(temporary, "damaged"),
        });

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => damaging.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.StoreCopyDidNotMatch, problem.Case);
        Assert.Equal("unit 2/graph.png", problem.Named);
        Assert.DoesNotContain("Media/", problem.Message, StringComparison.Ordinal);
    }

    /// <summary>A picture held by another program once its copy starts is named by its path inside Media (#912 eve-2b).</summary>
    [Fact]
    public void APictureHeldBeforeItsCopyIsNamedByItsPathInsideMedia()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{}");
        string picture = Path.Combine(course, "Media", "unit 2", "graph.png");
        Write(picture, RandomNumberGenerator.GetBytes(500));
        FileStream? holding = null;
        var locking = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.PendingWritten)
                {
                    holding = new FileStream(picture, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
            },
        });

        SharedMediaProblem problem;
        try
        {
            problem = Assert.Throws<SharedMediaProblem>(() => locking.WriteSmallBackup(course, Code, Name(0)));
        }
        finally
        {
            holding?.Dispose();
        }

        Assert.Equal(SharedMediaProblemCase.MediaUnreadable, problem.Case);
        Assert.Equal("unit 2/graph.png", problem.Named);
    }

    [Fact]
    public void ADamagedKeptFileIsMendedByTheNextBackup()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        var store = new SharedMediaStore(courses);
        SharedMediaStore.Written first = store.WriteSmallBackup(course, Code, Name(0));
        string checksum = ChecksumOf("Media/sub/c.jpg", first.List);
        string kept = Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum));
        File.WriteAllBytes(kept, new byte[new FileInfo(kept).Length]);

        SharedMediaStore.Written second = store.WriteSmallBackup(course, Code, Name(1));

        Assert.Equal(1, second.FilesAdded);
        Assert.Equal(checksum, SharedMediaFiles.Checksum(kept));
    }

    [Fact]
    public void AListThatDoesNotReadBackIsNeverPublished()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        var damaging = new SharedMediaStore(courses, hooks: new SharedMediaStore.Hooks
        {
            ZipBeforeItIsReadBack = (string temporaryZip) =>
            {
                using ZipArchive archive = ZipFile.Open(temporaryZip, ZipArchiveMode.Update);
                archive.GetEntry(SharedMediaNames.Marker)!.Delete();
                ZipArchiveEntry replaced = archive.CreateEntry(SharedMediaNames.Marker);
                using Stream stream = replaced.Open();
                byte[] damaged = Encoding.UTF8.GetBytes("{\"format\": 99}");
                stream.Write(damaged, 0, damaged.Length);
            },
        });

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => damaging.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.BackupDidNotReadBack, problem.Case);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(courses, "_backups", Code)));
        Assert.Empty(Directory.GetFileSystemEntries(damaging.ListsFolder));
        Assert.Empty(Directory.GetFileSystemEntries(damaging.PendingFolder));
    }

    [Fact]
    public void ARefusedBackupTouchesNothing()
    {
        string courses = Path.Combine(_root, "fresh", "courses");
        string course = MakeAwkwardCourse(courses);
        string before = TreeOf(Path.Combine(_root, "fresh"));
        var refusing = new SharedMediaStore(courses) { MostMediaEntries = 3 };

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => refusing.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.MediaHasTooManyEntries, problem.Case);
        Assert.Equal(before, TreeOf(Path.Combine(_root, "fresh")));
        Assert.False(Directory.Exists(Path.Combine(courses, "_backups")));

        string otherCourses = Path.Combine(_root, "used", "courses");
        string otherCourse = Path.Combine(otherCourses, "MPM2D");
        Write(Path.Combine(otherCourse, "course_config.json"), "{}");
        Write(Path.Combine(otherCourse, "Media", "g.png"), RandomNumberGenerator.GetBytes(700));
        new SharedMediaStore(otherCourses).WriteSmallBackup(otherCourse, "MPM2D",
            "MPM2D_backup_2026-11-13_183800_menu-section1_shared-media.zip");
        string usedCourse = MakeAwkwardCourse(otherCourses);
        string storeBefore = TreeOf(Path.Combine(otherCourses, "_backups"));
        var refusingThere = new SharedMediaStore(otherCourses) { MostMediaEntries = 3 };

        SharedMediaProblem again = Assert.Throws<SharedMediaProblem>(() => refusingThere.WriteSmallBackup(usedCourse, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.MediaHasTooManyEntries, again.Case);
        Assert.Equal(storeBefore, TreeOf(Path.Combine(otherCourses, "_backups")));
    }

    [Fact]
    public void AFolderSpelledOtherwiseStaysInTheZip()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{}");
        Write(Path.Combine(course, "media", "u", "p.png"), RandomNumberGenerator.GetBytes(300));
        var store = new SharedMediaStore(courses);

        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, Name(0));

        Assert.Empty(written.List.Media);
        Assert.Empty(written.List.Folders);
        Assert.Equal(0, written.FilesAdded);
        Assert.Contains(Code + "/media/u/p.png", EntriesOf(written.ZipPath));
    }

    [Fact]
    public void ASystemErrorIsNeverTheSentence()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        Write(Path.Combine(courses, "_backups", SharedMediaNames.StoreFolder), "a file where the store's folder goes");
        var store = new SharedMediaStore(courses);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => store.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.CouldNotSave, problem.Case);
        Assert.False(string.IsNullOrEmpty(problem.ProgramWords));
        Assert.Equal(SharedMediaWording.CouldNotSave, problem.Message);
        Assert.DoesNotContain(problem.ProgramWords!, problem.Message, StringComparison.Ordinal);
    }

    [CreateDenyBitesFact]
    public void APictureThatCannotBeWrittenIsNotCalledUnreadable()
    {
        string courses = Path.Combine(_root, "courses");
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{}");
        string picture = Path.Combine(course, "Media", "a.png");
        Write(picture, RandomNumberGenerator.GetBytes(900));
        var store = new SharedMediaStore(courses);
        string checksum = SharedMediaFiles.Checksum(picture)!;
        string group = Path.GetDirectoryName(Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum)))!;
        Directory.CreateDirectory(group);
        CreateDenyBitesFactAttribute.Deny(group);
        _deniedFolders.Add(group);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(() => store.WriteSmallBackup(course, Code, Name(0)));

        Assert.Equal(SharedMediaProblemCase.CouldNotSave, problem.Case);
    }

    [Fact]
    public void ABackupOfALockedCourseIsKept()
    {
        string courses = Path.Combine(_root, "courses");
        string course = MakeAwkwardCourse(courses);
        ReferenceLock.Lock(course);
        var store = new SharedMediaStore(courses);

        SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, Name(0));

        Assert.Equal([Name(0)], NamesIn(Path.Combine(courses, "_backups", Code)));
        foreach (string checksum in written.List.Checksums)
        {
            string kept = Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum));
            Assert.True(File.Exists(kept), checksum + " is kept");
            Assert.Equal(0, (int)(File.GetAttributes(kept) & FileAttributes.ReadOnly));
        }
        foreach (string file in Directory.EnumerateFiles(store.StoreFolder, "*", SearchOption.AllDirectories))
        {
            Assert.False(Path.GetFileName(file).StartsWith(SharedMediaFiles.IncomingPrefix, StringComparison.Ordinal), file);
        }
    }

    [Fact]
    public void TheEntryLimitIsTheContracts()
    {
        var store = new SharedMediaStore(Path.Combine(_root, "courses"));

        Assert.Equal(200_000, store.MostMediaEntries);
    }

    // ---- Functions: helpers --------------------------------------------------------

    /// <summary>A small backup's name, one second apart for each <paramref name="second"/>.</summary>
    internal static string Name(int second) =>
        "ICS3U_backup_2026-11-13_1838" + second.ToString("00") + "_menu-section1_shared-media.zip";

    /// <summary>
    /// An awkward course in the Windows sense: pages outside Media, two pictures with
    /// the same bytes, an empty file and folder, hidden files, what the zip leaves out,
    /// and a Plantoir add-on beside the teacher's own.
    /// </summary>
    internal static string MakeAwkwardCourse(string courses)
    {
        string course = Path.Combine(courses, Code);
        Write(Path.Combine(course, "course_config.json"), "{\"courseCode\": \"ICS3U\"}");
        Write(Path.Combine(course, "section1", "Unit 1", "Day 1.md"), "# Day 1\n");
        string media = Path.Combine(course, "Media");
        byte[] picture = RandomNumberGenerator.GetBytes(20_000);
        Write(Path.Combine(media, "a.png"), picture);
        Write(Path.Combine(media, "copy of a.png"), picture);
        Write(Path.Combine(media, "sub", "c.jpg"), RandomNumberGenerator.GetBytes(15_000));
        Write(Path.Combine(media, "private.png"), RandomNumberGenerator.GetBytes(300));
        Write(Path.Combine(media, "unit 2", "d.png"), RandomNumberGenerator.GetBytes(1000));
        Write(Path.Combine(media, "f.svg"), RandomNumberGenerator.GetBytes(600));
        Write(Path.Combine(media, "empty file.txt"), []);
        Directory.CreateDirectory(Path.Combine(media, "empty folder"));
        Write(Path.Combine(media, ".hidden"), "hidden");
        Write(Path.Combine(media, "sub", ".DS_Store"), "ds");
        Write(Path.Combine(media, "build", "left out.png"), RandomNumberGenerator.GetBytes(800));
        string plugins = Path.Combine(course, ".obsidian", "plugins");
        Write(Path.Combine(plugins, "tikzjax", ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText("1.0.0"));
        Write(Path.Combine(plugins, "tikzjax", "main.js"), "// Plantoir's");
        Write(Path.Combine(plugins, "mine", "main.js"), "// the teacher's own");
        return course;
    }

    internal static void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

    internal static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static List<string> EntriesOf(string zip)
    {
        List<string> entries = [];
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            entries.Add(entry.FullName);
        }
        return entries;
    }

    private static SharedMediaList ListInside(string zip)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        using Stream stream = archive.GetEntry(SharedMediaNames.Marker)!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return SharedMediaList.Decode(bytes.ToArray());
    }

    private static string ChecksumOf(string path, SharedMediaList list)
    {
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            if (file.Path == path)
            {
                return file.Sha256;
            }
        }
        throw new InvalidOperationException(path + " is not listed");
    }

    private static List<string> NamesIn(string folder)
    {
        List<string> names = [];
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            names.Add(Path.GetFileName(entry));
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>Every entry under <paramref name="folder"/>, with each file's length and checksum, one line each.</summary>
    private static string TreeOf(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return "(none)";
        }
        List<string> lines = [];
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, entry);
            if (File.Exists(entry))
            {
                lines.Add(relative + " " + new FileInfo(entry).Length + " " + SharedMediaFiles.Checksum(entry));
            }
            else
            {
                lines.Add(relative + "\\");
            }
        }
        lines.Sort(StringComparer.Ordinal);
        return string.Join("\n", lines);
    }
}

/// <summary>
/// Runs a test only where a deny of <c>CreateFiles</c> on a folder stops this account
/// making a file in it (an account holding the restore privilege would make it
/// anyway); otherwise the test is skipped with the reason, never silently.
/// </summary>
public sealed class CreateDenyBitesFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> DenyBites = new(Probe);

    public CreateDenyBitesFactAttribute()
    {
        if (!DenyBites.Value)
            Skip = "A deny of CreateFiles does not stop this account making a file in a folder, so 'a picture that "
                 + "cannot be written is not called unreadable' cannot be tried on the disk here.";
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
        FileSystemRights.CreateFiles, AccessControlType.Deny);

    private static bool Probe()
    {
        string folder = RunOwnedTempFolders.Create("plantoir-912-create-deny-");
        string inside = Path.Combine(folder, "inside");
        Directory.CreateDirectory(inside);
        try
        {
            Deny(inside);
            try
            {
                File.WriteAllText(Path.Combine(inside, "probe.txt"), "x");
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

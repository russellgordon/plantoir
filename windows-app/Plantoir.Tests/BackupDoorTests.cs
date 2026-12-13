using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W13a, the mac's 785b-5b (<c>CourseArchiverTests</c> 163 to 263): the one backup
/// door writes every copy small except the one a teacher presses. Back Up Now's copy is the
/// whole zip of today; every other occasion keeps its pictures once through the store, named
/// by <see cref="CourseArchiver.BackupName"/>; a refused copy throws the store's own sentence
/// and publishes nothing; the trail says what was saved by counts only, and a copy that could
/// not be saved puts the system's words there and never in the sentence.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class BackupDoorTests : IDisposable
{
    // MARK: - Stored properties

    private readonly SectionSwapFixture _fixture = new();

    private readonly List<string> _deniedFolders = [];

    private readonly byte[] _firstPicture = RandomNumberGenerator.GetBytes(4_000);

    private readonly byte[] _secondPicture = RandomNumberGenerator.GetBytes(3_000);

    // MARK: - Computed properties

    private string BackupsOfTheCourse => CourseArchiver.BackupsDirectory(_fixture.CoursesDir, "ICS3U");

    private string StoreFolder => Path.Combine(_fixture.CoursesDir, "_backups", SharedMediaNames.StoreFolder);

    // MARK: - Initializer

    public BackupDoorTests()
    {
        string media = Path.Combine(_fixture.CourseDir, "Media");
        Directory.CreateDirectory(media);
        File.WriteAllBytes(Path.Combine(media, "diagram.png"), _firstPicture);
        File.WriteAllBytes(Path.Combine(media, "photo.jpg"), _secondPicture);
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
    }

    public void Dispose()
    {
        foreach (string folder in _deniedFolders)
        {
            ListDenyBitesFactAttribute.Allow(folder);
        }
        CourseArchiver.StoreForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(null);
        _fixture.Dispose();
    }

    // MARK: - Functions: the tests

    /// <summary>The pressed Back Up is the same whole zip as before: no ending, both pictures in it, no store. A guard: green on the base.</summary>
    [Fact]
    public void ThePressedBackUpIsAWholeZip()
    {
        string made = CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.TeacherPressedBackUp());
        string name = Path.GetFileName(made);

        Assert.Matches(@"^ICS3U_backup_\d{4}-\d{2}-\d{2}_\d{6}\.zip$", name);
        Assert.False(SharedMediaNames.IsSmallBackupName(name), name);
        List<string> entries = EntriesOf(made);
        Assert.Contains("ICS3U/Media/diagram.png", entries);
        Assert.Contains("ICS3U/Media/photo.jpg", entries);
        Assert.False(Directory.Exists(StoreFolder), "the pressed Back Up never touches the store");
    }

    /// <summary>Every other occasion writes a small backup: the ending after the maker's piece, no Media in the zip, the list at its root, each picture once in the store.</summary>
    [Fact]
    public void EveryOtherOccasionWritesASmallBackup()
    {
        var occasions = new (BackupOccasion Occasion, string Ending)[]
        {
            (new BackupOccasion.BeforeAnAction(), @"\d{6}_shared-media\.zip$"),
            (new BackupOccasion.Assistant(1), @"\d{6}_assistant-section1_shared-media\.zip$"),
            (new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section), @"\d{6}_menu-section2_shared-media\.zip$"),
        };
        var names = new List<string>();
        foreach (var (occasion, ending) in occasions)
        {
            string made = CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, occasion);
            string name = Path.GetFileName(made);
            names.Add(name);

            Assert.Matches(@"^ICS3U_backup_\d{4}-\d{2}-\d{2}_" + ending, name);
            List<string> entries = EntriesOf(made);
            foreach (string entry in entries)
            {
                Assert.False(entry.StartsWith("ICS3U/Media/", StringComparison.Ordinal), $"{occasion}: the zip holds {entry}");
            }
            Assert.Contains(SharedMediaNames.Marker, entries);
            Assert.Contains("ICS3U/section1/All Classes/Unit 1, Day 1.md", entries);

            BackupItem? item = BackupItem.From(made, "ICS3U");
            Assert.NotNull(item);
            Assert.True(item!.IsSmall, $"{name} is listed as small");
            Assert.Equal(occasion.Maker, item.Maker);
        }

        List<string> kept = FilesInTheStore();
        Assert.Equal(2, kept.Count);
        var keptBytes = new List<string>();
        foreach (string file in kept)
        {
            keptBytes.Add(Convert.ToHexString(File.ReadAllBytes(file)));
        }
        Assert.Contains(Convert.ToHexString(_firstPicture), keptBytes);
        Assert.Contains(Convert.ToHexString(_secondPicture), keptBytes);

        names.Sort(StringComparer.Ordinal);
        Assert.Equal(names, ZipNamesOf(BackupsOfTheCourse));
    }

    /// <summary>Two copies in one second: the second takes the counter, after the time and before the maker's piece and the ending.</summary>
    [Fact]
    public void TwoCopiesInOneSecondTakeTheCounter()
    {
        string folder = Path.Combine(_fixture.Folder, "names");
        Directory.CreateDirectory(folder);
        var occasion = new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Classes);

        string first = CourseArchiver.BackupName("ICS3U", "2026-11-13_183800", occasion, folder);
        Assert.Equal("ICS3U_backup_2026-11-13_183800_classes-section2_shared-media.zip", first);
        File.WriteAllText(Path.Combine(folder, first), "planted");
        string second = CourseArchiver.BackupName("ICS3U", "2026-11-13_183800", occasion, folder);
        Assert.Equal("ICS3U_backup_2026-11-13_183800-2_classes-section2_shared-media.zip", second);
        File.WriteAllText(Path.Combine(folder, second), "planted");
        Assert.Equal("ICS3U_backup_2026-11-13_183800-3_classes-section2_shared-media.zip",
                     CourseArchiver.BackupName("ICS3U", "2026-11-13_183800", occasion, folder));

        foreach (string name in new[] { first, second })
        {
            BackupItem? item = BackupItem.From(Path.Combine(folder, name), "ICS3U");
            Assert.NotNull(item);
            Assert.True(item!.IsSmall, $"{name} is listed as small");
            Assert.Equal(occasion.Maker, item.Maker);
        }
    }

    /// <summary>A copy the store refuses throws its own sentence and publishes nothing: no small zip, no store file, no whole zip instead.</summary>
    [ListDenyBitesFact]
    public void ARefusedCopyThrowsTheStoresSentenceAndPublishesNothing()
    {
        string locked = Path.Combine(_fixture.CourseDir, "Media", "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "inside.png"), "in");
        _deniedFolders.Add(locked);
        ListDenyBitesFactAttribute.Deny(locked);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.Assistant(1)));

        Assert.Equal(SharedMediaProblemCase.MediaFolderUnreadable, problem.Case);
        string template = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["mediaFolderUnreadableOnWindows"]!.GetValue<string>();
        Assert.Equal(template.Replace("{PATH}", "locked"), problem.Message);
        Assert.Empty(ZipNamesOf(BackupsOfTheCourse));
        Assert.Empty(FilesInTheStore());
        Assert.DoesNotContain("could not save", _fixture.Trail(), StringComparison.Ordinal);
    }

    /// <summary>A picture another program holds still says the file's sentence (#912 night-6w guard): pm-1's words, not the folder's ending.</summary>
    [Fact]
    public void AHeldPictureStillSaysTheFilesSentence()
    {
        string held = Path.Combine(_fixture.CourseDir, "Media", "diagram.png");
        SharedMediaProblem problem;
        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            problem = Assert.Throws<SharedMediaProblem>(
                () => CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.Assistant(1)));
        }

        Assert.Equal(SharedMediaProblemCase.MediaUnreadable, problem.Case);
        string template = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["mediaUnreadable"]!.GetValue<string>();
        // Named by its path inside Media, as the morning ruling's words name it (#912 eve-2b).
        Assert.Equal("diagram.png", problem.Named);
        Assert.Equal(template.Replace("{PATH}", "diagram.png"), problem.Message);
        Assert.DoesNotContain("Media/", problem.Message, StringComparison.Ordinal);
        Assert.Empty(ZipNamesOf(BackupsOfTheCourse));
    }

    /// <summary>A small copy leaves one trail line: the course, the real name, and counts only; never a picture's name or a size.</summary>
    [Fact]
    public void ASmallCopyLeavesOneTrailLineWithCountsOnly()
    {
        string first = Path.GetFileName(CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.BeforeAnAction()));
        Assert.Equal(["ICS3U · saved " + first + ": 0 pictures already saved, 2 added"], SavedLines());

        string second = Path.GetFileName(CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.Assistant(1)));
        Assert.Equal(["ICS3U · saved " + first + ": 0 pictures already saved, 2 added",
                      "ICS3U · saved " + second + ": 2 pictures already saved, 0 added"], SavedLines());

        string trail = _fixture.Trail();
        foreach (string word in new[] { "diagram", "photo", ".png", ".jpg", " 4000", "4,000", " 3000", "3,000", " 7000", "7,000", "bytes", " KB", " MB" })
        {
            Assert.DoesNotContain(word, trail, StringComparison.Ordinal);
        }
    }

    /// <summary>A copy ended by the system after the walk throws the plain sentence; its words, and the real name, go to the trail only.</summary>
    [Fact]
    public void ACopyThatCouldNotBeSavedTrailsTheWordsNotTheTeacher()
    {
        var hooks = new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.MediaStored) throw new IOException("disk said no");
            },
        };
        CourseArchiver.StoreForTesting.Value = (string coursesDirectory) => new SharedMediaStore(coursesDirectory, hooks: hooks);

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section)));

        Assert.Equal(SharedMediaProblemCase.CouldNotSave, problem.Case);
        string couldNotSave = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["couldNotSave"]!.GetValue<string>();
        Assert.Equal(couldNotSave, problem.Message);
        Assert.DoesNotContain("disk said no", problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ICS3U_backup_", problem.Message, StringComparison.Ordinal);
        Assert.Empty(ZipNamesOf(BackupsOfTheCourse));

        var failed = new List<string>();
        foreach (string line in TrailLines())
        {
            if (line.Contains(" · could not save ", StringComparison.Ordinal)) failed.Add(line);
        }
        string only = Assert.Single(failed);
        Assert.Matches(@"ICS3U · could not save ICS3U_backup_\d{4}-\d{2}-\d{2}_\d{6}_menu-section1_shared-media\.zip: disk said no$", only);
        Assert.Empty(SavedLines());
    }

    /// <summary>Exactly the contract's whole occasion keeps a whole zip; the three small groups keep their pictures once.</summary>
    [Fact]
    public void EveryOccasionIsInTheContractsList()
    {
        var sharedMedia = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!;
        var whole = new List<string>();
        foreach (var maker in sharedMedia["wholeWhenMadeBy"]!.AsArray()) whole.Add(maker!.GetValue<string>());
        Assert.Equal(["the teacher pressing Back Up"], whole);
        Assert.False(new BackupOccasion.TeacherPressedBackUp().KeepsPicturesOnce);

        foreach (var maker in sharedMedia["smallWhenMadeBy"]!.AsArray())
        {
            string text = maker!.GetValue<string>();
            BackupOccasion occasion;
            if (text.StartsWith("the assistant", StringComparison.Ordinal)) occasion = new BackupOccasion.Assistant(1);
            else if (text.Contains("menus", StringComparison.Ordinal)) occasion = new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Classes);
            else if (text.StartsWith("Plantoir, before ", StringComparison.Ordinal)) occasion = new BackupOccasion.BeforeAnAction();
            else throw new Xunit.Sdk.XunitException($"smallWhenMadeBy names a maker no occasion stands for: {text}");
            Assert.True(occasion.KeepsPicturesOnce, $"{occasion} ({text}) keeps its pictures once");
        }
        Assert.True(new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section).KeepsPicturesOnce);
    }

    // MARK: - Functions: helpers

    private static List<string> EntriesOf(string zip)
    {
        var entries = new List<string>();
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            entries.Add(entry.FullName);
        }
        return entries;
    }

    private static List<string> ZipNamesOf(string folder)
    {
        var names = new List<string>();
        if (!Directory.Exists(folder)) return names;
        foreach (string file in Directory.GetFiles(folder))
        {
            names.Add(Path.GetFileName(file));
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private List<string> FilesInTheStore()
    {
        var files = new List<string>();
        string filesFolder = Path.Combine(StoreFolder, SharedMediaNames.FilesFolder);
        if (!Directory.Exists(filesFolder)) return files;
        foreach (string file in Directory.GetFiles(filesFolder, "*", SearchOption.AllDirectories))
        {
            files.Add(file);
        }
        return files;
    }

    private List<string> TrailLines()
    {
        var lines = new List<string>();
        foreach (string line in _fixture.Trail().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            lines.Add(line.TrimEnd('\r'));
        }
        return lines;
    }

    /// <summary>Each <c>backup kept its Media files once</c> line of this course, from the course on (the stamp taken off).</summary>
    private List<string> SavedLines()
    {
        var saved = new List<string>();
        foreach (string line in TrailLines())
        {
            int at = line.IndexOf("ICS3U · saved ", StringComparison.Ordinal);
            if (at >= 0) saved.Add(line[at..]);
        }
        return saved;
    }
}

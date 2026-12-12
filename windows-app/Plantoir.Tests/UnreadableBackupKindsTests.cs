using System.IO.Compression;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 night 1w (the mac's night-1 <c>WholeCourseRestoreDoorTests</c>
/// <c>testABackupHoldingNoCopyOfTheCourseSaysSo</c>, <c>testABackupWhoseSettingsCannotBeReadSaysSo</c>,
/// <c>testASmallBackupWhosePictureListCannotBeReadSaysSo</c> and the review's M1 guards): Restore…
/// refuses a backup that (a) holds no copy of the course, (b) whose course settings do not read,
/// or (c) whose list of pictures does not read, and the one alert function for a refused restore
/// says "This backup could not be opened." over that case's three paragraphs, told apart by the
/// failure's kind. The exception's own message stays the old sentence, which is what Restore from
/// Archived shows, letter for letter.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UnreadableBackupKindsTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string ZipName = "ICS3U_backup_2026-12-12_101500.zip";
    private const string SmallZipName = "ICS3U_backup_2026-12-12_101600_menu-section1_shared-media.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-n1w-");

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Shelf => CourseArchiver.BackupsDirectory(Courses, Code);

    // MARK: - Initializer

    public UnreadableBackupKindsTests()
    {
        CourseActivity.Reset();
        WriteCourse(CourseFolder, Code, "LIVE");
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: the tests

    /// <summary>(a) A backup holding two other courses, none of them ICS3U.</summary>
    [Fact]
    public async Task ABackupHoldingNoCopyOfTheCourseSaysSo()
    {
        string other = Path.Combine(_root, "other");
        WriteCourse(Path.Combine(other, "HIST2O"), "HIST2O", "OTHER");
        WriteCourse(Path.Combine(other, "MPM2D"), "MPM2D", "OTHER");
        string zip = ZipOf(other, ZipName);

        Exception refused = await RefusedRestore(zip);

        AssertTheAlert(RestoreWholeCourseWording.BackupHoldsNoCopy(Code), refused);
        Assert.Equal("The archive could not be opened: it does not contain ICS3U", refused.Message);
    }

    /// <summary>(b) A backup whose course settings are not JSON.</summary>
    [Fact]
    public async Task ABackupWhoseSettingsCannotBeReadSaysSo()
    {
        string other = Path.Combine(_root, "other");
        WriteCourse(Path.Combine(other, Code), Code, "BACKUP");
        File.WriteAllText(Path.Combine(other, Code, "course_config.json"), "not json at all");
        string zip = ZipOf(other, ZipName);

        Exception refused = await RefusedRestore(zip);

        AssertTheAlert(RestoreWholeCourseWording.BackupSettingsUnreadable(Code), refused);
        Assert.Equal("The archive could not be opened: its course settings could not be read", refused.Message);
    }

    /// <summary>(c) A small backup whose list of pictures is not JSON; the list's own sentence stays the exception's.</summary>
    [Fact]
    public async Task ASmallBackupWhosePictureListCannotBeReadSaysSo()
    {
        Write(Path.Combine(CourseFolder, "Media", "diagram.png"), "diagram\n");
        string zip = new SharedMediaStore(Courses).WriteSmallBackup(CourseFolder, Code, SmallZipName).ZipPath;
        ReplaceEntriesNamed(zip, SharedMediaNames.Marker, "not a list");

        Exception refused = await RefusedRestore(zip);

        AssertTheAlert(RestoreWholeCourseWording.BackupPictureListUnreadable(Code), refused);
        Assert.Equal(SharedMediaProblem.ListUnreadable(SmallZipName).Message, refused.Message);
    }

    /// <summary>
    /// Guard (the mac's review M1): Restore from Archived keeps the archive's own words for an
    /// archived section with no folder and an archived course with no copy or unreadable settings.
    /// </summary>
    [Fact]
    public void RestoreFromArchivedKeepsTheArchivesWords()
    {
        Assert.Equal("The archive could not be opened: it does not contain section1",
            new CourseRestorer.BackupHoldsNoCopy("section1").Message);
        Assert.Equal("The archive could not be opened: it does not contain ICS3U",
            new CourseRestorer.BackupHoldsNoCopy(Code).Message);
        Assert.Equal("The archive could not be opened: its course settings could not be read",
            new CourseRestorer.BackupSettingsUnreadable().Message);
    }

    // MARK: - Functions: helpers

    private async Task<Exception> RefusedRestore(string zip)
    {
        string shelved = Path.Combine(Shelf, Path.GetFileName(zip));
        if (!string.Equals(Path.GetFullPath(zip), Path.GetFullPath(shelved), StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(Shelf);
            File.Move(zip, shelved);
        }
        BackupItem item = BackupItem.From(shelved, Code)!;
        Course current = FindCourse();
        SortedDictionary<string, string> before = FilesIn(CourseFolder);
        Exception? refused = null;
        try { await CourseRestorer.RestoreWholeCourse(item, current, Courses); }
        catch (Exception error) { refused = error; }
        Assert.NotNull(refused);
        Assert.Equal(before, FilesIn(CourseFolder));
        return refused!;
    }

    private static void AssertTheAlert(string expectedMessage, Exception refused)
    {
        (string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore(Code, refused);
        Assert.Equal(RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle, title);
        Assert.Equal(expectedMessage, message);
    }

    private Course FindCourse()
    {
        foreach (Course found in Workspace.DiscoverCourses(Folder))
        {
            if (found.Code == Code) return found;
        }
        throw new InvalidOperationException("the course is not in the working folder");
    }

    private string ZipOf(string folder, string name)
    {
        string zip = Path.Combine(_root, name);
        ZipFile.CreateFromDirectory(folder, zip);
        return zip;
    }

    private static void ReplaceEntriesNamed(string zip, string entryName, string text)
    {
        using ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Update);
        var named = new List<string>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.Name == entryName) named.Add(entry.FullName);
        }
        Assert.NotEmpty(named);
        foreach (string fullName in named)
        {
            archive.GetEntry(fullName)!.Delete();
            using StreamWriter writer = new(archive.CreateEntry(fullName).Open());
            writer.Write(text);
        }
    }

    private static SortedDictionary<string, string> FilesIn(string folder)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(folder, path)] = File.ReadAllText(path);
        return files;
    }

    private static void WriteCourse(string folder, string code, string tag)
    {
        Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{code}\", \"tag\": \"{tag}\"}}");
        Write(Path.Combine(folder, "index.md"), tag + " front page\n");
        Write(Path.Combine(folder, "section1", "All Classes", "Unit 1, Day 1.md"), tag + " class\n");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

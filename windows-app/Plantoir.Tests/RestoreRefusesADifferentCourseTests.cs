using System.IO.Compression;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #912 n1aw (Russell, round 8 Q11 of 2026-12-12; the mac's n1a
/// <c>RestoreRefusesADifferentCourseTests</c>): Restore from Backup… of ICS3U,
/// and Restore Section N of ICS3U, from a backup whose one course folder is a
/// different course (HIST2O) is refused before anything changes, with the 2a
/// alert; a backup of ICS3U made before a Rename Course still restores as
/// ICS3U, and the course's own backup restores.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreRefusesADifferentCourseTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string ZipName = "ICS3U_backup_2026-12-12_101500.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-n1aw-");

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Shelf => CourseArchiver.BackupsDirectory(Courses, Code);
    private string Restoring => Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);

    // MARK: - Initializer

    public RestoreRefusesADifferentCourseTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: the tests

    [Fact]
    public async Task RestoringICS3UFromABackupOfHIST2OIsRefused()
    {
        WriteCourse(CourseFolder, Code, "LIVE");
        BackupItem item = Shelved(ZipOfOneCourse("HIST2O", "HIST2O", "OTHER"));
        SortedDictionary<string, string> before = FilesIn(CourseFolder);

        Exception? refused = null;
        try { await CourseRestorer.RestoreWholeCourse(item, FindCourse(Code), Courses); }
        catch (Exception error) { refused = error; }

        Assert.NotNull(refused);
        (string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore(Code, refused!);
        Assert.Equal(RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle, title);
        Assert.Equal(RestoreWholeCourseWording.BackupHoldsNoCopy(Code), message);
        Assert.Equal(before, FilesIn(CourseFolder));
        Assert.False(SomethingIsStaged(), "a refused restore left something staged");
    }

    [Fact]
    public void RestoringSectionOneOfICS3UFromABackupOfHIST2OIsRefusedFromTheMenu()
    {
        WriteCourse(CourseFolder, Code, "LIVE");
        BackupItem item = Shelved(ZipOfOneCourse("HIST2O", "HIST2O", "OTHER"));
        SortedDictionary<string, string> before = FilesIn(CourseFolder);

        Exception? refused = Record.Exception(() => CourseRestorer.RestoreSectionFromTheMenu(1, item, Courses));

        Assert.IsType<CourseRestorer.BackupHoldsNoCopy>(refused);
        Assert.Equal(before, FilesIn(CourseFolder));
        Assert.False(SomethingIsStaged(), "a refused Restore Section 1 left something staged");
    }

    [Fact]
    public void RestoringSectionOneOfICS3UFromABackupOfHIST2OIsRefusedForTheAssistant()
    {
        WriteCourse(CourseFolder, Code, "LIVE");
        BackupItem item = Shelved(ZipOfOneCourse("HIST2O", "HIST2O", "OTHER"));
        SortedDictionary<string, string> before = FilesIn(CourseFolder);

        Exception? refused = Record.Exception(() => CourseRestorer.RestoreSection(1, item, Courses));

        Assert.IsType<CourseRestorer.BackupHoldsNoCopy>(refused);
        Assert.Equal(before, FilesIn(CourseFolder));
        Assert.False(SomethingIsStaged(), "a refused section restore left something staged");
    }

    /// <summary>Guard: ICS3U was renamed ICS4U; its old backup, filed under ICS3U, restores as ICS3U and ICS4U is left as it was.</summary>
    [Fact]
    public async Task ABackupMadeBeforeARenameCourseStillRestores()
    {
        string renamed = Path.Combine(Courses, "ICS4U");
        WriteCourse(renamed, "ICS4U", "RENAMED");
        BackupItem item = Shelved(ZipOfOneCourse(Code, Code, "BEFORE THE RENAME"));
        SortedDictionary<string, string> renamedBefore = FilesIn(renamed);

        await CourseRestorer.RestoreWholeCourse(item, null, Courses);

        Assert.Equal("BEFORE THE RENAME front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
        Assert.Equal(renamedBefore, FilesIn(renamed));
    }

    /// <summary>Guard: the course's own backup restores, whole and one section.</summary>
    [Fact]
    public async Task TheCoursesOwnBackupRestores()
    {
        WriteCourse(CourseFolder, Code, "LIVE");
        BackupItem item = Shelved(ZipOfOneCourse(Code, Code, "BACKUP"));

        CourseRestorer.RestoreSectionFromTheMenu(1, item, Courses);
        Assert.Equal("BACKUP class\n", File.ReadAllText(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md")));

        await CourseRestorer.RestoreWholeCourse(item, FindCourse(Code), Courses);
        Assert.Equal("BACKUP front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
    }

    /// <summary>
    /// The settings' course_code is trimmed before it is compared, as the mac's
    /// RestoreSwap.holdsADifferentCourse trims it (am1 review, LOW C1): a padded
    /// code is the course, and spaces alone are no code at all.
    /// </summary>
    [Theory]
    [InlineData(" ICS3U")]
    [InlineData("ICS3U \n")]
    [InlineData("   ")]
    public void APaddedSettingsCodeIsReadAsTheMacReadsIt(string settingsCode) =>
        Assert.False(CourseRestorer.HoldsADifferentCourse("ICS3U copy", settingsCode, Code));

    // MARK: - Functions: helpers

    private string ZipOfOneCourse(string folderName, string settingsCode, string tag)
    {
        string holder = Path.Combine(_root, "zip-" + Guid.NewGuid().ToString("N"));
        WriteCourse(Path.Combine(holder, folderName), settingsCode, tag);
        string zip = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".zip");
        ZipFile.CreateFromDirectory(holder, zip);
        return zip;
    }

    private BackupItem Shelved(string zip)
    {
        Directory.CreateDirectory(Shelf);
        string shelved = Path.Combine(Shelf, ZipName);
        File.Move(zip, shelved);
        return BackupItem.From(shelved, Code)!;
    }

    private bool SomethingIsStaged()
    {
        if (!Directory.Exists(Restoring)) return false;
        return Directory.EnumerateFileSystemEntries(Restoring).Any();
    }

    private Course FindCourse(string code)
    {
        foreach (Course found in Workspace.DiscoverCourses(Folder))
        {
            if (found.Code == code) return found;
        }
        throw new InvalidOperationException("the course is not in the working folder");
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

using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W10 (the mac's <c>SmallSectionBackupFixture</c>, 785b-6c): on a
/// <see cref="SectionSwapFixture"/>'s course, Section 2 holds a class page
/// and the shared <c>Notes/Syllabus.md</c> carries Section 2's key, with
/// <c>Media/diagram.png</c>; a whole backup of it (<see cref="CourseArchiver.BackUpCourse"/>,
/// the fixture's own) and then a small backup of the same course (W5's
/// <see cref="SharedMediaStore.WriteSmallBackup"/>); then the live course
/// changed: the class page edited, Section 2's key changed and the picture
/// replaced by other bytes. Both twins are handed to the doors as a
/// <see cref="BackupItem"/> built on the path directly, with the same time
/// and maker, since <see cref="BackupItem.From"/> refuses every small name
/// until W11.
/// </summary>
internal sealed class SmallSectionBackupTwins
{
    // MARK: - Stored properties

    public const string SmallZipName = "ICS3U_backup_2026-12-06_101500_assistant-section2_shared-media.zip";
    public const string ClassPage = "section2\\All Classes\\Unit 1, Day 2.md";
    public const string BackedUpClassPage = "---\ntitle: Unit 1, Day 2\npublish: true\n---\nAs it was backed up.\n";
    public const string BackedUpDiagram = "BACKUP diagram bytes\n";
    public const string LiveDiagram = "LIVE diagram, replaced since the backup\n";
    public const string Diagram = "Media\\diagram.png";

    private readonly SectionSwapFixture _sections;

    public BackupItem Whole { get; }
    public BackupItem Small { get; }

    /// <summary>The course as changed since both backups, put back before each restore so each starts from the same course.</summary>
    private readonly string _changedCourseCopy;

    // MARK: - Computed properties

    private string SyllabusPath => Path.Combine(_sections.CourseDir, "Notes", "Syllabus.md");

    // MARK: - Initializer

    /// <param name="sections">The course to back up.</param>
    /// <param name="thirdSection">Adds a Section 3 to the course before both backups.</param>
    public SmallSectionBackupTwins(SectionSwapFixture sections, bool thirdSection = false)
    {
        _sections = sections;
        if (thirdSection) AddSectionThree();
        WriteInCourse(ClassPage, BackedUpClassPage);
        WriteInCourse("Notes\\Syllabus.md", "---\ntitle: Syllabus\npublishForSection2: true\n---\nThe syllabus.\n");
        WriteInCourse(Diagram, BackedUpDiagram);

        Whole = sections.BackUp();
        SharedMediaStore.Written written = new SharedMediaStore(sections.CoursesDir).WriteSmallBackup(sections.CourseDir, "ICS3U", SmallZipName);
        Small = new BackupItem("ICS3U", Whole.BackedUpAt, written.ZipPath, Whole.Maker);

        // The course changed since both backups.
        WriteInCourse(ClassPage, "Changed tonight.\n");
        WriteInCourse("Notes\\Syllabus.md", "---\ntitle: Syllabus\npublishForSection2: false\n---\nThe syllabus.\n");
        WriteInCourse(Diagram, LiveDiagram);
        _changedCourseCopy = Path.Combine(sections.Folder, "changed-course-copy");
        CopyFolder(sections.CourseDir, _changedCourseCopy);
    }

    // MARK: - Functions

    /// <summary>Puts the changed course back, restores Section 2 from <paramref name="item"/> through the Section menu's door, and returns the result with the course's files.</summary>
    public (MenuSectionRestore.Result Result, SortedDictionary<string, string> Course) RestoredByTheMenu(BackupItem item)
    {
        PutTheChangedCourseBack();
        MenuSectionRestore.Result result = MenuSectionRestore.Run(2, item, _sections.Course(), OneSectionRestore.ReadFacts(item.FilePath),
            _sections.CoursesDir, () => null);
        return (result, SectionSwapFixture.Snapshot(_sections.CourseDir));
    }

    /// <summary>The same through the assistant window's engine (<c>AssistSectionRestore</c> → <c>RestoreSectionSayingWhatWasKept</c>).</summary>
    public (CourseRestorer.SectionPutBack Put, SortedDictionary<string, string> Course) RestoredByTheWindow(BackupItem item)
    {
        PutTheChangedCourseBack();
        CourseRestorer.SectionPutBack put = CourseRestorer.RestoreSectionSayingWhatWasKept(2, item, _sections.CoursesDir,
            Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(_sections.CoursesDir));
        return (put, SectionSwapFixture.Snapshot(_sections.CourseDir));
    }

    /// <summary>The class page and Section 2's key are the backup's; the picture is the live one; no marker anywhere.</summary>
    public void AssertTheSectionIsTheBackupsAndMediaIsLive(SortedDictionary<string, string> course, string door)
    {
        Assert.True(course[ClassPage] == Hash(BackedUpClassPage), "from " + door + ": the class page is the backup's");
        string syllabus = File.ReadAllText(SyllabusPath);
        Assert.True(syllabus.Contains("publishForSection2: true", StringComparison.Ordinal),
            "from " + door + ": Section 2's key is the backup's; got " + syllabus);
        Assert.True(course[Diagram] == Hash(LiveDiagram), "from " + door + ": Media\\diagram.png is the live picture");
        foreach (string path in course.Keys)
        {
            Assert.False(Path.GetFileName(path) == SharedMediaNames.Marker, "from " + door + ": " + path + " is in the course");
        }
    }

    /// <summary>Equal path for path, each difference named.</summary>
    public static void AssertSameFiles(SortedDictionary<string, string> fromTheSmallBackup, SortedDictionary<string, string> fromTheWholeBackup)
    {
        SortedSet<string> allPaths = new(fromTheSmallBackup.Keys, StringComparer.Ordinal);
        allPaths.UnionWith(fromTheWholeBackup.Keys);
        foreach (string path in allPaths)
        {
            fromTheSmallBackup.TryGetValue(path, out string? small);
            fromTheWholeBackup.TryGetValue(path, out string? whole);
            Assert.True(small == whole, path + " differs between the small backup's restore and its whole twin's");
        }
    }

    private void PutTheChangedCourseBack()
    {
        if (Directory.Exists(_sections.CourseDir)) CourseRestorer.DeleteTree(_sections.CourseDir);
        CopyFolder(_changedCourseCopy, _sections.CourseDir);
    }

    private void AddSectionThree()
    {
        string config = Path.Combine(_sections.CourseDir, "course_config.json");
        string text = File.ReadAllText(config)
            .Replace("\"num_sections\": 2", "\"num_sections\": 3", StringComparison.Ordinal)
            .Replace("\"section_numbers\": [1, 2]", "\"section_numbers\": [1, 2, 3]", StringComparison.Ordinal);
        File.WriteAllText(config, text);
        WriteInCourse("section3\\All Classes\\Unit 1, Day 1.md", "---\ntitle: Unit 1, Day 1\n---\nThree.\n");
    }

    private void WriteInCourse(string relative, string text)
    {
        string path = Path.Combine(_sections.CourseDir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Hash(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        foreach (string folder in Directory.EnumerateDirectories(from, "*", options))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        foreach (string file in Directory.EnumerateFiles(from, "*", options))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }
}

using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #873 R5w (Russell's rulings 5 and 9): the safety copy a restore makes of
/// the whole course before it begins, refused because another program holds a
/// file of the course open. The whole-course restore throws
/// <see cref="SafetyCopyBlockedException"/> naming the file by its own name;
/// Restore Section N returns a result carrying it; in both, nothing in the
/// course has moved and no archive is left. Any other failure of the copy is
/// said as it always was. The file is held by this test with
/// <see cref="FileShare.None"/> and released in tear-down.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SafetyCopyHeldFileTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private readonly SectionSwapFixture _fixture = new();

    private static readonly BackupOccasion MenuForSection2 = new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section);

    /// <summary>The file another program holds open, while the test holds it.</summary>
    private FileStream? _held;

    // MARK: - Computed properties

    private string HeldPath => Path.Combine(_fixture.CourseDir, "section1", "notes.md");

    private static JsonObject Wording =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["wording"]!.AsObject();

    // MARK: - Initializer

    public SafetyCopyHeldFileTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
        File.WriteAllText(HeldPath, "Notes for section 1.\n");
    }

    public void Dispose()
    {
        Release();
        ActivityTrail.SetCustomLogPathForTesting(null);
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(BuildOutputLocation.BuildsRootFor(_fixture.Folder)); } catch { }
        _fixture.Dispose();
    }

    // MARK: - Functions: the whole course

    [Fact]
    public async Task AWholeCourseRestoreNamesTheHeldFileAndChangesNothing()
    {
        var backup = _fixture.BackUp(new BackupOccasion.TeacherPressedBackUp());
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        var archivedBefore = Archived();
        Hold();

        var error = await Record.ExceptionAsync(() => CourseRestorer.RestoreWholeCourse(backup, _fixture.Course(), _fixture.CoursesDir));

        Release();
        var blocked = Assert.IsType<SafetyCopyBlockedException>(error);
        Assert.Equal("notes.md", blocked.FileName);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Equal(archivedBefore, Archived());
    }

    [Fact]
    public async Task TheSentenceIsTheContractsAndNamesNoPath()
    {
        var backup = _fixture.BackUp(new BackupOccasion.TeacherPressedBackUp());
        Hold();

        var error = await Record.ExceptionAsync(() => CourseRestorer.RestoreWholeCourse(backup, _fixture.Course(), _fixture.CoursesDir));

        Release();
        Assert.NotNull(error);
        Assert.Equal(Filled("safetyCopyBlockedByAnOpenFile"), error!.Message);
        Assert.DoesNotContain("\\", error.Message);
    }

    [Fact]
    public void TheTitleAndTheButtonAreTheContracts()
    {
        Assert.Equal(Filled("notRestoredTitle"), RestoreWholeCourseWording.NotRestoredTitle(Code));
        Assert.Equal(Wording["tryAgainButton"]!.GetValue<string>(), RestoreWholeCourseWording.TryAgainButton);
        Assert.Equal(Filled("safetyCopyBlockedByAnOpenFile"), RestoreWholeCourseWording.SafetyCopyBlockedByAnOpenFile(Code, "notes.md"));
    }

    // MARK: - Functions: Restore Section N (ruling 9)

    [Fact]
    public void RestoreSectionCarriesTheHeldFileAndChangesNothing()
    {
        _fixture.Write("a.md", "a");
        var backup = _fixture.BackUp(MenuForSection2);
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        var archivedBefore = Archived();
        Hold();

        var result = MenuSectionRestore.Run(2, backup, _fixture.Course(), OneSectionRestore.ReadFacts(backup.FilePath), _fixture.CoursesDir, () => null);

        Release();
        Assert.Equal("notes.md", result.HeldFile);
        Assert.False(result.Finished);
        Assert.Null(result.ArchivePath);
        Assert.Equal(Filled("notRestoredTitle"), result.Title);
        Assert.Equal(Filled("safetyCopyBlockedByAnOpenFile"), result.Message);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Equal(archivedBefore, Archived());
    }

    // MARK: - Functions: every other cause is said as before

    /// <summary>A file where the backups folder should be: the copy fails for a reason that is not a held file.</summary>
    [Fact]
    public async Task AnotherFailureOfTheCopyIsSaidAsBefore()
    {
        var backup = _fixture.BackUp(MenuForSection2);
        var facts = OneSectionRestore.ReadFacts(backup.FilePath);
        string shelf = CourseArchiver.BackupsDirectory(_fixture.CoursesDir, Code);
        string movedShelf = shelf + " moved";
        Directory.Move(shelf, movedShelf);
        File.WriteAllText(shelf, "not a folder");
        var item = BackupItem.From(Path.Combine(movedShelf, Path.GetFileName(backup.FilePath)), Code)!;

        var error = await Record.ExceptionAsync(() => CourseRestorer.RestoreWholeCourse(item, _fixture.Course(), _fixture.CoursesDir));
        var result = MenuSectionRestore.Run(2, item, _fixture.Course(), facts, _fixture.CoursesDir, () => null);

        Assert.NotNull(error);
        Assert.IsNotType<SafetyCopyBlockedException>(error);
        Assert.Null(result.HeldFile);
        Assert.Equal(BackupProblemTitle.Restoring(Code), result.Title);
        Assert.False(result.Finished);
    }

    // MARK: - Functions: helpers

    private void Hold() => _held = new FileStream(HeldPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private void Release()
    {
        _held?.Dispose();
        _held = null;
    }

    private List<string> Archived() =>
        Workspace.FindArchivedItems(_fixture.Folder).Select(item => item.FilePath).OrderBy(path => path).ToList();

    private static string Filled(string key) =>
        Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{NAME}", "notes.md");
}

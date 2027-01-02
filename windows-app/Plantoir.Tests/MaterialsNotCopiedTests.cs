using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1257: what a teacher meets when a course's materials cannot be copied
/// (<c>course-management.json</c> → <c>backups.materials.notCopied</c>): nothing
/// is changed, and the alert has Cancel and Try Again, which does the same again.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MaterialsNotCopiedTests : MaterialsFixture
{
    private static string Sidebar(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    private static string Method(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + signature);
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheTitlesAndButtonsAreTheContracts()
    {
        JsonNode titles = Wording["notCopied"]!["titles"]!;
        Assert.Equal(Spelled(titles["removeCourse"]), MaterialsNotCopiedException.NotRemovedTitle(Code));
        Assert.Equal(Spelled(titles["backUpNow"]), MaterialsNotCopiedException.NotBackedUpTitle(Code));
        Assert.Equal(Spelled(titles["restore"]), RestoreWholeCourseWording.NotRestoredTitle(Code));
        Assert.Equal(titles["removeGroup"]!.ToString().Replace("{GROUP}", "Old ones"), MaterialsNotCopiedException.GroupNotRemovedTitle("Old ones"));
        Assert.Equal(Wording["notCopied"]!["tryAgainButton"]!.ToString(), RestoreWholeCourseWording.TryAgainButton);
        Assert.Contains($"\"{Wording["notCopied"]!["cancelButton"]}\")", Method(Sidebar("SidebarPane.xaml.cs"), "private async Task<bool> AskToTryAgainAfterTheMaterials("));
    }

    /// <summary>The activity record has the contract's own reason, naming the course, for a folder found at the copy to hold the courses.</summary>
    [Fact]
    public void AFolderThatHoldsTheCoursesIsRecordedInTheContractsWords()
    {
        Record(Courses);
        var stopped = Assert.Throws<MaterialsNotCopiedException>(() => MaterialsInAZip.FolderFor(Place, _ => false));
        Assert.Equal(MaterialsNotCopiedException.Cause.HoldsTheCourses, stopped.Why);
        Assert.Equal(Spelled(Wording["greyed"]!["removeButton"]!["holdsTheCourses"]), stopped.Message);
        Assert.Equal([stopped.Message], stopped.Paragraphs);
    }

    /// <summary>Each command asks by the one alert, and on Try Again does itself again.</summary>
    [Theory]
    [InlineData("SidebarPane.xaml.cs", "private async Task Remove(Course course, int? sectionNumber)", "await Remove(course, sectionNumber);")]
    [InlineData("SidebarPane.xaml.cs", "private async Task BackUpCourse(Course course)", "await BackUpCourse(course);")]
    [InlineData("SidebarPane.xaml.cs", "private async Task RestoreOneSection(", "await RestoreOneSection(section, item, facts);")]
    [InlineData("SidebarPane.xaml.cs", "private async Task RestoreWholeCourse(BackupItem item)", "await RestoreWholeCourse(item);")]
    [InlineData("SidebarPane.xaml.cs", "private async Task RestoreFromTheArchive(ArchivedItem item)", "await RestoreFromTheArchive(item);")]
    [InlineData("SidebarPane.ReferenceGroups.cs", "private async Task RemoveReferenceGroup(", "await RemoveReferenceGroup(groupId, title, isTryAgain: true);")]
    public void TryAgainDoesTheSameAgain(string file, string signature, string again)
    {
        string method = Method(Sidebar(file), signature);
        int asked = method.IndexOf("if (await AskToTryAgainAfterTheMaterials(", StringComparison.Ordinal);
        Assert.True(asked >= 0, signature + " never asks");
        int lineEnd = method.IndexOf('\n', asked);
        Assert.Equal(again, method[(lineEnd + 1)..method.IndexOf('\n', lineEnd + 1)].Trim());
    }

    /// <summary>The look at the drive has greyed the group by the time Try Again is pressed: the copy answers, not the look (review L3).</summary>
    [Fact]
    public void TryAgainForAGroupAsksTheDiskAndNotTheLastLook()
    {
        string groups = Sidebar("SidebarPane.ReferenceGroups.cs");
        Assert.Contains("!MayRemoveGroup(groupId, askingTheMaterials: !isTryAgain)", Method(groups, "private async Task RemoveReferenceGroup("));
        Assert.Contains("(askingTheMaterials && MaterialsHoldOf(course.Code) != MaterialsHold.None)", Method(groups, "internal bool MayRemoveGroup("));
    }

    [Fact]
    public void AGroupStoppedByItsSecondCourseIsLeftWholeWithNoArchive()
    {
        foreach (string code in new[] { "ICS3U-2025", "ICS4U-2025" })
        {
            MakeTheCourse(code);
            Write(Path.Combine(Courses, code, "course_config.json"),
                "{\"course_code\": \"" + code[..5] + "\", \"section_numbers\": [1], \"kept_for_reference\": true, \"reference_school_year\": 2025}");
        }
        Record(FolderOnADriveThatIsAway("Handouts"), "ICS4U-2025");
        File.WriteAllText(ReferenceShelfStore.FilePath(Courses),
            "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"Old ones\"}], \"placements\": {\"ICS3U-2025\": \"g-1\", \"ICS4U-2025\": \"g-1\"}}");
        var leaving = new List<Course> { TheCourse("ICS3U-2025"), TheCourse("ICS4U-2025") };

        var stopped = Assert.Throws<MaterialsNotCopiedException>(() => CourseArchiver.RemoveReferenceGroup("g-1", leaving, Courses, List()));
        Assert.Equal(MaterialsNotCopiedException.Cause.DriveIsNotConnected, stopped.Why);
        foreach (Course course in leaving) Assert.True(Directory.Exists(course.DirectoryPath));
        Assert.Single(ReferenceShelfStore.Read(Courses).Arrangement.Groups);
        Assert.Empty(InArchived());
    }

    [Fact]
    public async Task ARestoreOverTheCourseStopsBeforeAnythingMoves()
    {
        string backup = CourseArchiver.BackUpCourse(TheCourse(), Courses, new BackupOccasion.TeacherPressedBackUp());
        // One section is put back only from a backup made for it.
        string sectionsBackup = CourseArchiver.BackUpCourse(TheCourse(), Courses, new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section));
        Write(Path.Combine(Place, "section1", "index.md"), "# As it is now\n");
        Record(FolderOnADriveThatIsAway("Handouts"));
        BackupItem item = BackupItem.From(backup, Code)!;
        await Assert.ThrowsAsync<MaterialsNotCopiedException>(() => CourseRestorer.RestoreWholeCourse(item, TheCourse(), Courses, List()));
        Assert.Equal("# As it is now\n", File.ReadAllText(Path.Combine(Place, "section1", "index.md")));
        Assert.Empty(InArchived());

        MenuSectionRestore.Result result = MenuSectionRestore.Run(1, BackupItem.From(sectionsBackup, Code)!, TheCourse(),
                                                                  OneSectionRestore.ReadFacts(sectionsBackup), Courses, () => null);
        Assert.NotNull(result.MaterialsNotCopied);
        Assert.Equal(RestoreWholeCourseWording.NotRestoredTitle(Code), result.Title);
        Assert.False(result.Finished);
        Assert.Equal("# As it is now\n", File.ReadAllText(Path.Combine(Place, "section1", "index.md")));
        Assert.Empty(InArchived());
    }

    /// <summary>The activity record has the first paragraph; the alert has the rest.</summary>
    [Fact]
    public void AFailedBackUpNowLeavesItsLine()
    {
        CourseArchiver.NoteAFailedBackUpNow(Code, new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.DriveIsNotConnected, @"E:\Handouts"));
        string trail = File.ReadAllText(Path.Combine(Root, "activity.txt"));
        Assert.Contains("on a drive that is not connected", trail);
        Assert.DoesNotContain("Try Again", trail);
    }
}

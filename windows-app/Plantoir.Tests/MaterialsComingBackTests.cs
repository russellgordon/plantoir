using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1257: a course's materials coming back with it, by every door
/// (<c>course-management.json</c> → <c>backups.materials</c>, <c>restore</c>,
/// <c>restoreFromArchived</c> and <c>restoreInstead</c>; the mac's
/// <c>MaterialsInAZipTests</c>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MaterialsComingBackTests : MaterialsFixture
{
    private string Handout => Path.Combine(Materials, "Unit 1", "Day 1.docx");

    private ArchivedItem RemoveTheCourse() =>
        Archived(CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, List("removal")));

    private MaterialsNews? RestoreIt(ArchivedItem item, UndoForThisProcess list)
    {
        MaterialsNews? told = null;
        CourseRestorer.Restore(item, Courses, TheCourses(), list, tellOfMaterials: news => told = news);
        return told;
    }

    private static void Move(UndoForThisProcess list, bool backward)
    {
        UndoOutcome outcome = backward ? list.Door().Undo() : list.Door().Redo();
        Assert.Equal(backward ? UndoOutcomeKind.Undone : UndoOutcomeKind.Redone, outcome.Kind);
    }

    private static string RecordedIn(string course) =>
        JsonNode.Parse(File.ReadAllText(MaterialsFolder.FilePath(course)))!["folder"]!.ToString();

    // ---- From Archived, the course gone ------------------------------------------------

    [Fact]
    public void TheyGoBackWhereTheyWereInTheRestoresOneStep()
    {
        Write(Handout, "a handout");
        ArchivedItem item = RemoveTheCourse();
        Directory.Delete(Materials, recursive: true);
        UndoForThisProcess list = List();

        Assert.Null(RestoreIt(item, list));
        Assert.Equal("a handout", File.ReadAllText(Handout));
        Assert.Empty(InArchived());

        Move(list, backward: true);
        Assert.False(Directory.Exists(Materials));
        Assert.Single(InArchived());
        Move(list, backward: false);
        Assert.Equal("a handout", File.ReadAllText(Handout));
        Assert.True(Directory.Exists(Place));
    }

    [Fact]
    public void AFolderThereIsKeptAndAnArchiveThatHoldsNoMoreIsUsedUp()
    {
        Write(Handout, "a handout");
        ArchivedItem item = RemoveTheCourse();
        Write(Path.Combine(Materials, "newer.docx"), "made since");
        Assert.Null(RestoreIt(item, List()));
        Assert.True(File.Exists(Path.Combine(Materials, "newer.docx")));
        Assert.Empty(InArchived());
    }

    [Fact]
    public void AnArchiveThatHoldsOtherMaterialsStaysInArchived()
    {
        Write(Handout, "as archived");
        ArchivedItem item = RemoveTheCourse();
        Write(Handout, "changed since");
        UndoForThisProcess list = List();

        MaterialsNews told = Assert.IsType<MaterialsNews>(RestoreIt(item, list));
        Assert.True(told.ArchiveIsKept);
        Assert.Equal(Spelled(Wording["archiveKept"], folder: "ICS3U Materials"), told.Sentence);
        Assert.Equal("changed since", File.ReadAllText(Handout));
        Assert.Equal(Path.GetFileName(item.FilePath), Assert.Single(InArchived()));
        // The step holds the course by the archive where it is, both ways.
        Move(list, backward: true);
        Assert.False(Directory.Exists(Place));
        Move(list, backward: false);
        Assert.True(Directory.Exists(Place));
        Assert.Single(InArchived());
    }

    [Fact]
    public void APlaceThatCannotBeMadeGivesThemANewFolderTheCourseRecords()
    {
        string file = Path.Combine(Outside, "Handouts");
        Record(file);
        Write(Path.Combine(file, "Day 1.docx"), "a handout");
        ArchivedItem item = RemoveTheCourse();
        Directory.Delete(file, recursive: true);
        File.WriteAllText(file, "a file in its place");
        // The name it would have is taken, so it has the next.
        Write(Path.Combine(Materials, "another.txt"), "not these");
        UndoForThisProcess list = List();

        MaterialsNews told = Assert.IsType<MaterialsNews>(RestoreIt(item, list));
        Assert.False(told.ArchiveIsKept);
        Assert.Equal(Spelled(Wording["putInstead"], folder: "ICS3U Materials 2"), told.Sentence);
        Assert.Equal("a handout", File.ReadAllText(Path.Combine(Folder, "ICS3U Materials 2", "Day 1.docx")));
        Assert.Equal("ICS3U Materials 2", RecordedIn(Place));

        Move(list, backward: true);
        Assert.False(Directory.Exists(Path.Combine(Folder, "ICS3U Materials 2")));
        Move(list, backward: false);
        Assert.Equal("ICS3U Materials 2", RecordedIn(Place));
        Assert.True(File.Exists(Path.Combine(Folder, "ICS3U Materials 2", "Day 1.docx")));
    }

    /// <summary>A full path a Mac wrote names no folder on this computer.</summary>
    [Fact]
    public void AMacsPathIsNotMadeOnThisComputer()
    {
        string payload = Path.Combine(Root, "unpacked", Code);
        Write(Path.Combine(Root, "unpacked", "_Materials", "Day 1.docx"), "a handout");
        Write(MaterialsFolder.FilePath(payload), new JsonObject { ["folder"] = "/Volumes/Plantoir Test/Handouts" }.ToJsonString());
        MaterialsComingBack materials = Assert.IsType<MaterialsComingBack>(MaterialsComingBack.Plan(payload, Place));
        Assert.True(materials.IsInstead);
        Assert.Equal(Materials, materials.Place);
    }

    [Fact]
    public void OneOutsideTheWorkingFolderGoesBackAndUndoLeavesIt()
    {
        string handouts = Path.Combine(Outside, "Handouts");
        Record(handouts);
        Write(Path.Combine(handouts, "Day 1.docx"), "a handout");
        ArchivedItem item = RemoveTheCourse();
        Directory.Delete(handouts, recursive: true);
        UndoForThisProcess list = List();
        Assert.Null(RestoreIt(item, list));
        Assert.True(File.Exists(Path.Combine(handouts, "Day 1.docx")));
        Move(list, backward: true);
        Assert.False(Directory.Exists(Place));
        Assert.True(File.Exists(Path.Combine(handouts, "Day 1.docx")));
    }

    // ---- From Backups, and over a course that is there ---------------------------------

    [Fact]
    public async Task ARestoreFromABackupPutsThemBackInItsOneStep()
    {
        Write(Handout, "a handout");
        BackupItem backup = BackupItem.From(CourseArchiver.BackUpCourse(TheCourse(), Courses, new BackupOccasion.TeacherPressedBackUp()), Code)!;
        Directory.Delete(Materials, recursive: true);
        UndoForThisProcess list = List();
        RestoreSwap.Restored restored = await CourseRestorer.RestoreWholeCourse(backup, TheCourse(), Courses, list);
        Assert.Null(restored.Materials);
        Assert.Equal("a handout", File.ReadAllText(Handout));
        Move(list, backward: true);
        Assert.False(Directory.Exists(Materials));
        Assert.True(Directory.Exists(Place));
        Move(list, backward: false);
        Assert.Equal("a handout", File.ReadAllText(Handout));
    }

    [Fact]
    public async Task ABackupThatGetsANewFolderSaysSoUnderWhatWasKept()
    {
        string handouts = Path.Combine(Outside, "Handouts");
        Record(handouts);
        Write(Path.Combine(handouts, "Day 1.docx"), "a handout");
        BackupItem backup = BackupItem.From(CourseArchiver.BackUpCourse(TheCourse(), Courses, new BackupOccasion.TeacherPressedBackUp()), Code)!;
        Directory.Delete(handouts, recursive: true);
        File.WriteAllText(handouts, "a file in its place");
        UndoForThisProcess list = List();
        RestoreSwap.Restored restored = await CourseRestorer.RestoreWholeCourse(backup, TheCourse(), Courses, list);
        Assert.Equal(Spelled(Wording["putInstead"], folder: "ICS3U Materials"), RestoreWholeCourseWording.WhatWasKept(restored, Code));
        Assert.Equal("ICS3U Materials", RecordedIn(Place));
        Move(list, backward: true);
        Assert.Equal(handouts, RecordedIn(Place));
        Move(list, backward: false);
        Assert.Equal("ICS3U Materials", RecordedIn(Place));
    }

    [Fact]
    public async Task OverACourseAnArchiveThatHoldsMoreStaysInArchived()
    {
        Write(Handout, "as archived");
        ArchivedItem item = RemoveTheCourse();
        MakeTheCourse(Code);
        Write(Handout, "changed since");
        (RestoreSwap.Restored restored, _) = await CourseRestorer.RestoreOverTheCourseThere(item, TheCourse(), Courses, List(), theArchiveOffThisThread: false);
        Assert.Equal(Spelled(Wording["archiveKept"], folder: "ICS3U Materials"), restored.Materials?.Sentence);
        Assert.Contains(Path.GetFileName(item.FilePath), InArchived());
        Assert.Equal("changed since", File.ReadAllText(Handout));
    }

    // ---- A group -----------------------------------------------------------------------

    [Fact]
    public void AGroupsCoursesThatShareAFolderBringItBackOnce()
    {
        var leaving = new List<Course>();
        foreach (string code in new[] { "ICS3U-2025", "ICS4U-2025" })
        {
            MakeTheCourse(code);
            Write(Path.Combine(Courses, code, "course_config.json"),
                "{\"course_code\": \"" + code[..5] + "\", \"section_numbers\": [1], \"kept_for_reference\": true, \"reference_school_year\": 2025}");
            Record("Shared/Handouts", code);
            leaving.Add(TheCourse(code));
        }
        string handout = Path.Combine(Folder, "Shared", "Handouts", "Day 1.docx");
        Write(handout, "a handout");
        File.WriteAllText(ReferenceShelfStore.FilePath(Courses),
            "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"Old ones\"}], \"placements\": {\"ICS3U-2025\": \"g-1\", \"ICS4U-2025\": \"g-1\"}}");
        UndoForThisProcess removal = List("removal");
        Assert.Null(CourseArchiver.RemoveReferenceGroup("g-1", leaving, Courses, removal).Refusal);
        Directory.Delete(Path.Combine(Folder, "Shared"), recursive: true);

        ArchivedShelf.Group group = Assert.Single(ArchivedShelf.Rows(Workspace.FindArchivedItems(Folder),
            ReferenceShelfStore.Read(Courses).Arrangement.ArchivedGroups).OfType<ArchivedShelf.Group>());
        UndoForThisProcess list = List();
        Assert.Empty(CourseRestorer.RestoreGroup(group, Courses, list));
        Assert.Equal("a handout", File.ReadAllText(handout));
        Assert.Empty(InArchived());
        Move(list, backward: true);
        Assert.False(File.Exists(handout));
        Assert.Equal(2, InArchived().Count);
    }

    // ---- When it does not go ahead -----------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatWasPutIsTakenAwayAgainUnlessItWasChanged(bool byCopying)
    {
        string payload = Path.Combine(Root, "staging", "backup", Code);
        Write(Path.Combine(Root, "staging", "backup", "_Materials", "Day 1.docx"), "a handout");
        Write(MaterialsFolder.FilePath(payload), new JsonObject { ["folder"] = "Shared/Handouts" }.ToJsonString());
        MaterialsComingBack materials = Assert.IsType<MaterialsComingBack>(MaterialsComingBack.Plan(payload, Place));
        materials.Put(byCopying);
        string handout = Path.Combine(Folder, "Shared", "Handouts", "Day 1.docx");
        Assert.True(File.Exists(handout));
        if (byCopying)
        {
            File.WriteAllText(handout, "the teacher's own since");
            materials.TakeAway();
            Assert.True(File.Exists(handout));
            return;
        }
        materials.TakeAway();
        Assert.False(Directory.Exists(Path.Combine(Folder, "Shared")));
    }

    /// <summary>Plantoir stopped during a copy to another disk: whoever clears the staging folder clears the half-made copy.</summary>
    [Fact]
    public void ACopyLeftHalfMadeGoesWithItsStagingFolder()
    {
        string staging = Path.Combine(Root, "staging");
        string copy = Path.Combine(Outside, ".plantoir-materials-left");
        Write(Path.Combine(copy, "half.docx"), "half");
        Write(Path.Combine(staging, MaterialsComingBack.CopyNoteName), copy);
        RestoreSwap.RemoveStaging(staging);
        Assert.False(Directory.Exists(copy));
        Assert.False(Directory.Exists(staging));
    }

    /// <summary>The alert is the one every restore that kept something has, and its second button shows the folder.</summary>
    [Fact]
    public void EveryDoorSaysItWithTheFolderToShow()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string sidebar = File.ReadAllText(Path.Combine(views, "SidebarPane.xaml.cs"));
        Assert.Contains("if (restored.Materials is { } materials) folders.Add(materials.Folder);", sidebar);
        Assert.Contains("if (back.Materials is { } materials) await SayOfTheMaterials([materials], item.CourseCode);", sidebar);
        Assert.Contains("await SayOfTheMaterials(told, group.Title);", File.ReadAllText(Path.Combine(views, "SidebarPane.ArchivedGroups.cs")));
    }
}

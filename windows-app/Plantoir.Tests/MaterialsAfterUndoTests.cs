using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1257: the materials of a course an Undo or a Redo brings back, and the zip
/// that alone holds them (<c>course-management.json</c> →
/// <c>backups.materials.afterUndo</c> and <c>wording.notPutBack</c>; the mac's
/// <c>MaterialsInAZipTests</c>, from <c>testUndoOfARemovalBringsTheMaterialsBack</c>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MaterialsAfterUndoTests : MaterialsFixture
{
    private string Handout => Path.Combine(Materials, "Unit 1", "Day 1.docx");

    /// <summary>A file here leaves no room to unpack: what a full disk does.</summary>
    private string WhereItUnpacks => Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);

    /// <summary>Removed as one step of <paramref name="list"/>; the archive's file name.</summary>
    private string RemoveTheCourse(UndoForThisProcess list, string code = Code) =>
        Path.GetFileName(CourseArchiver.ArchiveAndRemoveCourse(TheCourse(code), Courses, list));

    /// <summary>The whole way the menu goes: the courses held, the step moved, and the materials put back.</summary>
    private static MaterialsAfterUndo? Move(UndoForThisProcess list, bool backward)
    {
        UndoOutcome outcome = UndoLeaseTaking.Move(list, backward, list.Door().JudgeForTheMenu(backward).Seq!.Value);
        Assert.Equal(backward ? UndoOutcomeKind.Undone : UndoOutcomeKind.Redone, outcome.Kind);
        return outcome.Materials;
    }

    /// <summary>Another course removed: what was undone leaves the list.</summary>
    private void AnotherChange(UndoForThisProcess list)
    {
        MakeTheCourse("ADA1O");
        RemoveTheCourse(list, "ADA1O");
    }

    private List<string> Held()
    {
        var names = new List<string>();
        if (Directory.Exists(HeldPlace))
            foreach (string zip in Directory.GetFiles(HeldPlace, "*.zip")) names.Add(Path.GetFileName(zip));
        return names;
    }

    private static string Codes(JsonNode? text, string codes, string code = Code) =>
        text!.ToString().Replace("{CODES}", codes).Replace("{CODE}", code);

    // ---- Put back ----------------------------------------------------------------------

    [Fact]
    public void AnUndoOfARemovalBringsThemBackAndTheArchiveGoesWithItsStep()
    {
        Write(Handout, "a handout");
        UndoForThisProcess list = List();
        string archive = RemoveTheCourse(list);
        Directory.Delete(Materials, recursive: true);

        Assert.Null(Move(list, backward: true));
        Assert.Equal("a handout", File.ReadAllText(Handout));
        Assert.False(Directory.Exists(WhereItUnpacks) && Directory.GetFileSystemEntries(WhereItUnpacks).Length > 0, "the staging folder was left");

        Assert.Null(Move(list, backward: false));
        Assert.True(File.Exists(Handout), "the folder is not the step's: it stays");
        Assert.Contains(archive, InArchived());

        Assert.Null(Move(list, backward: true));
        AnotherChange(list);
        Assert.Empty(Held());
        Assert.DoesNotContain(archive, InArchived());
    }

    [Fact]
    public void ARedoOfARestoreBringsBackOnesKeptOutsideTheWorkingFolder()
    {
        string handouts = Path.Combine(Outside, "Handouts");
        Record(handouts);
        Write(Path.Combine(handouts, "Day 1.docx"), "a handout");
        ArchivedItem item = Archived(CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, List("removal")));
        UndoForThisProcess list = List();
        CourseRestorer.Restore(item, Courses, TheCourses(), list);
        Move(list, backward: true);
        Directory.Delete(handouts, recursive: true);

        Assert.Null(Move(list, backward: false));
        Assert.Equal("a handout", File.ReadAllText(Path.Combine(handouts, "Day 1.docx")));
    }

    [Fact]
    public void OneWhosePlaceIsLostGetsANewFolderAndItIsSaid()
    {
        string handouts = Path.Combine(Outside, "Handouts");
        Record(handouts);
        Write(Path.Combine(handouts, "Day 1.docx"), "a handout");
        UndoForThisProcess list = List();
        RemoveTheCourse(list);
        Directory.Delete(handouts, recursive: true);
        File.WriteAllText(handouts, "a file in its place");
        Write(Path.Combine(Materials, "another.txt"), "not these");

        MaterialsAfterUndo after = Assert.IsType<MaterialsAfterUndo>(Move(list, backward: true));
        MaterialsTold told = Assert.Single(after.Told);
        Assert.Empty(after.NotPutBack);
        Assert.Equal(Code, told.Course);
        Assert.Equal(Spelled(Wording["putInstead"], folder: "ICS3U Materials 2"), told.News.Sentence);
        Assert.Equal("a handout", File.ReadAllText(Path.Combine(Folder, "ICS3U Materials 2", "Day 1.docx")));
        Assert.Equal("ICS3U Materials 2", MaterialsFolder.LocationOf(Place).Path[(Folder.Length + 1)..]);
    }

    // ---- The only copy is never deleted ------------------------------------------------

    /// <summary>Newer work in a folder still there is kept by the Undo, and the archive, which alone has the older, goes back to Archived.</summary>
    [Fact]
    public void AnUndoneRemovalNeverEndsTheOnlyCopy()
    {
        Write(Handout, "as archived");
        UndoForThisProcess list = List();
        string archive = RemoveTheCourse(list);
        Write(Handout, "newer");
        Assert.Null(Move(list, backward: true));
        Assert.Equal("newer", File.ReadAllText(Handout));
        AnotherChange(list);
        Assert.Empty(Held());
        Assert.Contains(archive, InArchived());
    }

    /// <summary>A restore's archive, let go with its step: back to Archived when a file it holds is no longer in the folder, and not for one changed since.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARestoresArchiveGoesBackWhenItAloneHoldsAFile(bool isDeleted)
    {
        Write(Handout, "as archived");
        Write(Path.Combine(Materials, "notes.txt"), "as archived");
        ArchivedItem item = Archived(CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, List("removal")));
        UndoForThisProcess list = List();
        CourseRestorer.Restore(item, Courses, TheCourses(), list);
        Assert.Single(Held());
        Write(Path.Combine(Materials, "notes.txt"), "the teacher's own later work");
        if (isDeleted) File.Delete(Handout);
        UndoStep step = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;

        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, Folder);

        Assert.Empty(Held());
        Assert.Equal(isDeleted ? 1 : 0, InArchived().Count);
    }

    /// <summary>It cannot go back to Archived, where another file has its name: it stays, and nothing else in the step deletes it.</summary>
    [Fact]
    public void ARestoresArchiveThatCannotGoBackStaysWhereItIs()
    {
        Write(Handout, "as archived");
        ArchivedItem item = Archived(CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, List("removal")));
        UndoForThisProcess list = List();
        CourseRestorer.Restore(item, Courses, TheCourses(), list);
        File.Delete(Handout);
        File.WriteAllText(item.FilePath, "another file");
        UndoStep step = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;
        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, Folder);
        Assert.Single(Held());
    }

    /// <summary>With the course gone, the folder is read from the record in the zip itself.</summary>
    [Fact]
    public void AZipIsReadForTheFolderOfACourseThatIsGone()
    {
        string handouts = Path.Combine(Outside, "Handouts");
        Record(handouts);
        Write(Path.Combine(handouts, "Day 1.docx"), "a handout");
        string zip = CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses);
        Directory.Delete(Place, recursive: true);
        Assert.False(MaterialsInAZip.AreOnlyIn(zip, Place, orDiffer: true));
        Write(Path.Combine(handouts, "Day 1.docx"), "A HANDOUT");
        Assert.True(MaterialsInAZip.AreOnlyIn(zip, Place, orDiffer: true));
        Assert.False(MaterialsInAZip.AreOnlyIn(zip, Place, orDiffer: false));
        Directory.Delete(handouts, recursive: true);
        Assert.True(MaterialsInAZip.AreOnlyIn(zip, Place, orDiffer: false));
    }

    // ---- When they cannot be put back --------------------------------------------------

    /// <summary>The course is back, it is said, Try Again says the same while there is no room, and then puts them back with no step of its own.</summary>
    [Fact]
    public async Task OnesThatCannotBePutBackAreSaidAndTriedAgain()
    {
        Write(Handout, "a handout");
        UndoForThisProcess list = List();
        RemoveTheCourse(list);
        Directory.Delete(Materials, recursive: true);
        Write(WhereItUnpacks, "no room");

        MaterialsAfterUndo after = Assert.IsType<MaterialsAfterUndo>(Move(list, backward: true));
        Assert.True(Directory.Exists(Place));
        Assert.False(Directory.Exists(Materials));
        Assert.Empty(after.Told);
        Assert.Equal([Code], after.NotPutBack);

        after = Assert.IsType<MaterialsAfterUndo>(await after.TryAgain());
        Assert.Equal([Code], after.NotPutBack);

        File.Delete(WhereItUnpacks);
        Assert.Null(await after.TryAgain());
        Assert.Equal("a handout", File.ReadAllText(Handout));
        Assert.Single(list.Journal.Read().Folded.Steps);
    }

    /// <summary>Not Now, and then another change: the copy is in Archived.</summary>
    [Fact]
    public void OnesNotPutBackAreInArchivedAfterAnotherChange()
    {
        Write(Handout, "a handout");
        UndoForThisProcess list = List();
        string archive = RemoveTheCourse(list);
        Directory.Delete(Materials, recursive: true);
        Write(WhereItUnpacks, "no room");
        Assert.NotNull(Move(list, backward: true));
        File.Delete(WhereItUnpacks);
        Assert.DoesNotContain(archive, InArchived());
        AnotherChange(list);
        Assert.Contains(archive, InArchived());
        Assert.Empty(Held());
    }

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonNode words = Wording["notPutBack"]!;
        foreach ((string key, string[] courses, string codes) in new[]
                 {
                     ("one", new[] { Code }, Code), ("several", new[] { Code, "ADA1O" }, "ICS3U and ADA1O"),
                 })
        {
            Assert.Equal(Codes(words["title"], codes), MaterialsAfterUndo.NotPutBackTitle(courses));
            var expected = new List<string>();
            foreach (JsonNode? paragraph in words[key]!.AsArray()) expected.Add(Codes(paragraph, codes));
            Assert.Equal(expected, MaterialsAfterUndo.NotPutBackParagraphs(courses));
        }
        Assert.Equal(words["notNowButton"]!.ToString(), Plantoir.Core.Assist.ChangeLeftPartWay.NotNowButton);
        Assert.Equal(words["tryAgainButton"]!.ToString(), RestoreWholeCourseWording.TryAgainButton);
        Assert.Equal("ICS3U is restored.", RestoreWholeCourseWording.RestoredTitle(new[] { Code }));
        Assert.Equal("ICS3U, ADA1O and MPM2D are restored.", RestoreWholeCourseWording.RestoredTitle(new[] { Code, "ADA1O", "MPM2D" }));
    }

    /// <summary>Both ways in say it, in a window that shows the folder, before the offer to deploy; and Try Again asks which folder that window shows.</summary>
    [Fact]
    public void TheWindowSaysItBeforeItOffersToDeploy()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string edit = File.ReadAllText(Path.Combine(app, "MainWindow.EditMenu.cs"));
        string chosen = Between(edit, "private async void ChooseEditItem(", "internal async Task<AssistEditUndoAnswer> UndoFromTheAssistantWindow(");
        // In this window, and for one that has closed.
        Assert.Equal(3, chosen.Split("await SayOfTheMaterials(choice);").Length);
        Assert.True(chosen.LastIndexOf("await SayOfTheMaterials(choice);", StringComparison.Ordinal)
                    < chosen.IndexOf("AskThenOfferToDeploy(", StringComparison.Ordinal));
        string assistant = Between(edit, "private async Task OfferWithoutWaiting(", "private async Task SayOfTheMaterials(");
        int said = assistant.IndexOf("await SayOfTheMaterials(choice);", StringComparison.Ordinal);
        Assert.True(said > 0 && said < assistant.IndexOf("AskThenOfferToDeploy(", StringComparison.Ordinal));
        string sidebar = Between(File.ReadAllText(Path.Combine(app, "Views", "SidebarPane.xaml.cs")),
                                 "internal async Task SayOfTheMaterialsAfterAnUndo(", "private async Task SayWhatArchivedLeftOut(");
        int asked = sidebar.IndexOf("await AskToTryAgain(title, message, ChangeLeftPartWay.NotNowButton)", StringComparison.Ordinal);
        int still = sidebar.IndexOf("if (TheFolderMovedUnderThisConfirmation(askedIn)) return;", StringComparison.Ordinal);
        Assert.True(asked > 0 && still > asked && still < sidebar.IndexOf("await now.TryAgain()", StringComparison.Ordinal));
    }

    private static string Between(string source, string from, string to)
    {
        int start = source.IndexOf(from, StringComparison.Ordinal);
        int end = source.IndexOf(to, start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, from);
        return source[start..end];
    }
}

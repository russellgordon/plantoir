using System.Text;
using System.Text.Json;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-36 (the mac's u7-22; Round 15 rulings 2 and 3, Round 18, Round 23
/// number 3, Round 27 item 2): an action refused because the Undo list is held
/// by another change says its own sentence from
/// <c>undo.wording.refusedForAnotherChange</c>, names filled in, then
/// <c>waitAMoment</c> as a second short paragraph; never the door's bare
/// clause. The list's lock is held by the test itself, so the door waits its
/// own two seconds and gives up; nothing here waits on a clock of its own.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RefusedForAnotherChangeTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Created = "2026-09-08T07:00:00.000-0400";
    private const string Clause = "another change to this folder is under way";
    private const string DayOne = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n";
    private const string ConfigBefore = "{\n  \"course_code\" : \"ICS3U\",\n  \"course_name\" : \"Introduction to Computer Science\",\n  \"num_sections\" : 1,\n  \"per_section_files\" : [\n\n  ],\n  \"per_section_folders\" : [\n    \"All Classes\"\n  ],\n  \"section_numbers\" : [\n    1\n  ],\n  \"shared_folders\" : [\n    \"Concepts\"\n  ]\n}";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-899-win-36").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CoursesFolder => Path.Combine(_root, "courses");
    private string CourseFolder => Path.Combine(CoursesFolder, "ICS3U");
    private string ConfigFile => Path.Combine(CourseFolder, "course_config.json");

    // ---- Initializer -----------------------------------------------------------------

    public RefusedForAnotherChangeTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    private Course MakeCourse()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Plantoir"));
        Course course = SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);
        string page = Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllBytes(page, new UTF8Encoding(false).GetBytes(DayOne));
        return course;
    }

    /// <summary>The list's lock, held as another change holds it, from another process's memory.</summary>
    private static UndoLock HoldTheList(UndoForThisProcess list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        return UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory());
    }

    // ---- Functions: the words --------------------------------------------------------

    /// <summary>
    /// Every key of <c>refusedForAnotherChange</c>, read by name, is the C#
    /// sentence with its placeholders; a key Windows does not say fails here.
    /// </summary>
    [Fact]
    public void TheContractsKeysAreTheSentencesSaidHere()
    {
        JsonElement refused = UndoContract.Undo.GetProperty("wording").GetProperty("refusedForAnotherChange");
        var contract = new Dictionary<string, string>();
        foreach (JsonProperty key in refused.EnumerateObject())
        {
            if (key.Name is "note" or "whenTheListIsBusy") continue;
            contract[key.Name] = key.Value.GetString()!;
        }
        string N(string sentence) => sentence.Replace("Section 0", "Section {N}");
        var ours = new Dictionary<string, string>
        {
            ["waitAMoment"] = RefusedForAnotherChange.WaitAMoment,
            ["addClass"] = RefusedForAnotherChange.AddClass("{noun}", "{CODE}", false),
            ["addSection"] = N(RefusedForAnotherChange.AddSection(0, "{CODE}", false)),
            ["unitWord"] = RefusedForAnotherChange.UnitWord("{CODE}", false),
            ["restoreSection"] = N(RefusedForAnotherChange.RestoreSection(0, "{CODE}", false)),
            ["restoreCourse"] = RefusedForAnotherChange.RestoreCourse("{CODE}", false),
            ["renameCourse"] = RefusedForAnotherChange.RenameCourse("{CODE}", false),
            ["renameCourseWhenTheListIsBusy"] = RefusedForAnotherChange.RenameCourse("{CODE}", true),
            ["removeCourse"] = RefusedForAnotherChange.RemoveCourse("{CODE}", false),
            ["replaceReferenceCourse"] = RefusedForAnotherChange.ReplaceReferenceCourse("{CODE}", false),
            ["removeGroup"] = RefusedForAnotherChange.RemoveGroup("{group}", false),
            ["removeSection"] = N(RefusedForAnotherChange.RemoveSection(0, "{CODE}", false)),
            ["copyPage"] = RefusedForAnotherChange.CopyPage("{page}", "{CODE}", false),
            ["newCourse"] = RefusedForAnotherChange.NewCourse("{CODE}"),
            ["deployLaterSet"] = N(RefusedForAnotherChange.DeployLaterSet(0, "{CODE}", false)),
            ["deployLaterCancelled"] = N(RefusedForAnotherChange.DeployLaterCancelled(0, "{CODE}", false)),
            ["timetable"] = N(RefusedForAnotherChange.Timetable(0, "{CODE}", false)),
            ["renameFolder"] = RefusedForAnotherChange.RenameFolder("{folder}", "{CODE}", false),
            ["saveCourseSettings"] = RefusedForAnotherChange.SaveCourseSettings("{CODE}", false),
            ["redateClasses"] = N(RefusedForAnotherChange.RedateClasses("{nouns}", 0, "{CODE}", false)),
            ["makeRoomForClasses"] = N(RefusedForAnotherChange.MakeRoomForClasses("{nouns}", 0, "{CODE}", false)),
            ["publishPages"] = RefusedForAnotherChange.PublishPages("{what}", "{CODE}", false),
            ["hidePages"] = RefusedForAnotherChange.HidePages("{what}", "{CODE}", false),
            ["duplicatePage"] = RefusedForAnotherChange.DuplicatePage("{CODE}", false),
            ["getReadyForTheStartOfTheYear"] = N(RefusedForAnotherChange.GetReadyForTheStartOfTheYear(0, "{CODE}", false)),
            ["restoreCourseTrailLine"] = RefusedForAnotherChange.RestoreCourseTrailLine("{CODE}", false),
            ["restoreSectionTrailLine"] = N(RefusedForAnotherChange.RestoreSectionTrailLine(0, "{CODE}", false)),
            ["restoreCourseTrailLineWhenTheListIsBusy"] = RefusedForAnotherChange.RestoreCourseTrailLine("{CODE}", true),
            ["restoreSectionTrailLineWhenTheListIsBusy"] = N(RefusedForAnotherChange.RestoreSectionTrailLine(0, "{CODE}", true)),
            ["endingForTheCourse"] = RefusedForAnotherChange.Ending("{CODE}", false),
            ["endingWhenTheListIsBusy"] = RefusedForAnotherChange.Ending("{CODE}", true),
        };
        // Held by name until its feature is built; none is today.
        foreach (string held in NamedGapLedger.GapsIn(NamedGapLedger.RefusedForAnotherChangeWording, contract.Keys, ours.Keys)) contract.Remove(held);
        Assert.Equal(contract.OrderBy(pair => pair.Key), ours.OrderBy(pair => pair.Key));
    }

    /// <summary>With the list's lock held no course can be named: the ending is <c>endingWhenTheListIsBusy</c>, the class word the course's own.</summary>
    [Fact]
    public void TheFourNewSentencesEndWithoutACourseWhenTheListIsBusy()
    {
        Assert.Equal("\u201cHandouts\u201d could not be renamed because another change is still being made.",
                     RefusedForAnotherChange.RenameFolder("Handouts", "ICS3U", true));
        Assert.Equal("The settings for ICS3U could not be saved because another change to ICS3U is still being made.",
                     RefusedForAnotherChange.SaveCourseSettings("ICS3U", false));
        Assert.Equal("The meetings in Section 2 could not be re-dated because another change is still being made.",
                     RefusedForAnotherChange.RedateClasses("meetings", 2, "ICS3U", true));
        Assert.Equal("Room for new classes could not be made in Section 2 because another change to ICS3U is still being made.",
                     RefusedForAnotherChange.MakeRoomForClasses("classes", 2, "ICS3U", false));
    }

    // ---- Functions: the door ---------------------------------------------------------

    /// <summary>A held lock is another change, said as one, never "could not be recorded"; a held lock names no course.</summary>
    [Fact]
    public void AHeldListIsAnotherChangeThatNamesNoCourse()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        SectionAdder.SectionAddException refused;
        using (HoldTheList(list))
        {
            refused = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(2, course, Created, list, list.Door()));
        }
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.AddSection(2, "ICS3U", listIsBusy: true)), refused.Message);
        Assert.DoesNotContain(Clause, refused.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section2")), "the section was made");
    }

    // ---- Functions: each action ------------------------------------------------------

    /// <summary>Add Section with the list held: its two short paragraphs, the second the wait.</summary>
    [Fact]
    public void AddSectionSaysItsTwoParagraphs()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        SectionAdder.SectionAddException refused;
        using (HoldTheList(list))
        {
            refused = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(2, course, Created, list, list.Door()));
        }
        string[] paragraphs = refused.Message.Split("\n\n");
        Assert.Equal(2, paragraphs.Length);
        Assert.Equal("Section 2 could not be added because another change is still being made.", paragraphs[0]);
        Assert.Equal(RefusedForAnotherChange.WaitAMoment, paragraphs[1]);
    }

    /// <summary>The unit word's Rename with the list held: its sentence, nothing renamed.</summary>
    [Fact]
    public void TheUnitWordSaysItsTwoParagraphs()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        UnitWordRenameProblem refused;
        using (HoldTheList(list))
        {
            refused = Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(plan, course, CoursesFolder, list, list.Door()));
        }
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.UnitWord("ICS3U", listIsBusy: true)), refused.Message);
        Assert.True(File.Exists(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md")), "a page was renamed");
    }

    /// <summary>Course Settings' Save refused for another change: <c>saveCourseSettings</c> in two paragraphs; another failure keeps its words.</summary>
    [Fact]
    public void CourseSettingsSaveSaysItsTwoParagraphsAndOtherFailuresKeepTheirWords()
    {
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.SaveCourseSettings("ICS3U", listIsBusy: true)),
                     CourseConfiguration.SaveFailureLine(new UndoStepAnotherChangeException(listIsBusy: true), "ICS3U"));
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.SaveCourseSettings("ICS3U", listIsBusy: false)),
                     CourseConfiguration.SaveFailureLine(new UndoStepAnotherChangeException(listIsBusy: false), "ICS3U"));
        Assert.Equal(CourseConfiguration.SaveFailureLine(new UndoStepNotMadeException()),
                     CourseConfiguration.SaveFailureLine(new UndoStepNotMadeException(), "ICS3U"));
        Assert.Equal("Could not save: the disk is full", CourseConfiguration.SaveFailureLine(new IOException("the disk is full"), "ICS3U"));
    }

    /// <summary>Rename Folder of a special folder with the list held: Round 27 item 2's sentence, the folder by its old name; nothing renamed.</summary>
    [Fact]
    public void RenameFolderSaysItsTwoParagraphs()
    {
        MakeCourse();
        string concepts = Path.Combine(CourseFolder, "Concepts", "Loops.md");
        Directory.CreateDirectory(Path.GetDirectoryName(concepts)!);
        File.WriteAllText(concepts, "Loops.\n");
        File.WriteAllText(Path.Combine(_root, Workspace.MarkerLauncher), "");
        UndoForThisProcess list = List();
        var configuration = CourseConfiguration.Load(ConfigFile);
        var settings = SpecialFolderRenamer.RenamingTheSettings(configuration, ConfigFile, "Concepts", "Ideas", FolderScope.Shared, CourseFolder);
        SpecialFolderRenamer.RenameException refused;
        using (HoldTheList(list))
        {
            refused = Assert.Throws<SpecialFolderRenamer.RenameException>(() => SpecialFolderRenamer.Rename(
                "Concepts", "Ideas", FolderScope.Shared, CourseFolder, new[] { 1 }, settings, false, list, list.Door()));
        }
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameFolder("Concepts", "ICS3U", listIsBusy: true)), refused.Message);
        Assert.True(File.Exists(concepts), "the folder was renamed");
    }

    /// <summary>Rename Course with the list held: the reason alone, naming no course, since the title names it (ruling 227.6); the folder where it was.</summary>
    [Fact]
    public void RenameCourseSaysItsTwoParagraphs()
    {
        Course course = MakeCourse();
        File.WriteAllText(Path.Combine(_root, Workspace.MarkerLauncher), "");
        using var scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        UndoForThisProcess list = List();
        CourseRenameStopped refused;
        try
        {
            using (HoldTheList(list))
            {
                refused = Assert.Throws<CourseRenameStopped>(() => CourseRenamer.Rename(course, "ICS3X", CoursesFolder, new[] { "ICS3U" }, list));
            }
        }
        finally
        {
            TaskScheduling.ForgetTheList();
        }
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameCourse("ICS3U", listIsBusy: true)), refused.Message);
        Assert.Equal(CourseRenameCause.AnotherChange, refused.Cause);
        Assert.True(Directory.Exists(CourseFolder), "the course's folder moved");
    }

    /// <summary>The timetable's Save with the list held: <c>timetable</c> in two paragraphs, in the sheet's place for "could not save"; nothing remembered.</summary>
    [Fact]
    public void TheTimetableSaysItsTwoParagraphs()
    {
        MakeCourse();
        UndoForThisProcess list = List();
        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) };
        TimetableWriteOutcome written;
        using (HoldTheList(list))
        {
            written = TimetableMemory.WriteDown(_root, "ICS3U", 1, dates, "test sheet", new DateOnly(2026, 9, 1),
                new UndoActionStep(new UndoStepMaker("sheet", "rememberTimetable"), _root, "ICS3U", 1, undo: list, door: list.Door()));
        }
        Assert.False(written.Remembered);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.Timetable(1, "ICS3U", listIsBusy: true)), written.RefusedForAnotherChange);
    }

    /// <summary>A timetable not saved for any other reason keeps the sheet's own words (no sentence of another change).</summary>
    [Fact]
    public void ATimetableNotSavedForAnotherReasonKeepsItsWords()
    {
        Assert.Null(TimetableWriteOutcome.NotSaved.RefusedForAnotherChange);
    }

    /// <summary>New Course's landing refused for another change: <c>newCourse</c>, which names no other course; another refusal keeps its words.</summary>
    [Fact]
    public void NewCourseSaysItsTwoParagraphs()
    {
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.NewCourse("ICS3U")),
                     NewCourseCreator.ProblemAfterLanding(new UndoStepAnotherChangeException(listIsBusy: true), "ICS3U", CoursesFolder));
        Assert.Equal("the list of changes could not be written",
                     NewCourseCreator.ProblemAfterLanding(new IOException("the list of changes could not be written"), "ICS3U", CoursesFolder));
    }

    /// <summary>Add Class… with the list held (#1068): its own ruled sentence, the teacher's in the course's own word, and no page made.</summary>
    [Theory]
    [InlineData(ClassNoun.Class)]
    [InlineData(ClassNoun.Meeting)]
    public void AddClassSaysItsSentence(ClassNoun noun)
    {
        MakeCourse();
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_root, "deploy.ps1"), "# marker");
        if (noun == ClassNoun.Meeting)
        {
            File.WriteAllText(ConfigFile, ConfigBefore.Replace("\"course_code\" : \"ICS3U\",",
                "\"course_code\" : \"ICS3U\",\n  \"class_noun\" : \"meeting\","));
        }
        var dates = new List<DateOnly>();
        for (int day = 0; day < 8; day++) dates.Add(new DateOnly(2026, 9, 8).AddDays(day * 2));
        TimetableMemory.Write(_root, "ICS3U", 1, dates.ToArray(), "typed in by hand", new DateOnly(2026, 9, 8));
        UndoForThisProcess list = List();
        var workspace = new AssistWorkspace(_root, new FakeLauncher()) { Surface = AssistSurface.LocalWindow, UndoList = list };
        NewClassesPlan plan = workspace.PlanAddClasses("ICS3U", 1, 2, 1, 1);
        string classes = Path.Combine(CourseFolder, "section1", "All Classes");
        string[] before = Directory.GetFiles(classes);

        AssistRefusal refusal;
        using (HoldTheList(list)) refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyAddClasses(plan));

        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.AddClass(ClassNoun.Class, 1, "ICS3U", listIsBusy: true)), refusal.Message);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.AddClass(noun, 1, "ICS3U", listIsBusy: true)), refusal.ForTheTeacher);
        Assert.Equal(RefusedForAnotherChange.AddClass(noun, 1, "ICS3U", listIsBusy: true), refusal.SaveStopped?.Title);
        Assert.Equal(before, Directory.GetFiles(classes));
    }

    /// <summary>Re-date Classes and Make Room for Classes with the list held: Round 27 item 2's sentences, as the mac's recordings run them.</summary>
    [Theory]
    [InlineData("reDateClasses")]
    [InlineData("makeRoomForClasses")]
    public void ReDateAndMakeRoomSayTheirTwoParagraphs(string stepName)
    {
        string folder = Path.Combine(_root, "wf");
        WindowsActionsOnTheMacFixture.Lay(folder, WindowsActionsOnTheMacFixture.Recorded(stepName));
        UndoForThisProcess list = new(Path.Combine(_root, "state", "undo"), null);
        var workspace = new AssistWorkspace(folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow, UndoList = list };
        string answered;
        using (HoldTheList(list))
        {
            answered = WindowsActionsOnTheMacFixture.Run(stepName, workspace);
        }
        string expected = stepName == "reDateClasses"
            ? RefusedForAnotherChange.RedateClasses("classes", 1, "ICS3U", listIsBusy: true)
            : RefusedForAnotherChange.MakeRoomForClasses("classes", 1, "ICS3U", listIsBusy: true);
        Assert.Contains(RefusedForAnotherChange.Said(expected), answered, StringComparison.Ordinal);
        Assert.DoesNotContain(Clause, answered, StringComparison.Ordinal);
    }
}

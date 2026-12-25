using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-26 (the Windows copy of U4d-6 and U4d-6y; the mac's
/// <c>UndoRenameCourseStepTests</c> by meaning): Rename Course is ONE step,
/// action <c>renameCourse</c>, made by the menu, holding <c>course</c>, its
/// course the NEW code and no section: the course folder's <c>move</c>, then
/// <c>course_code</c> as one <c>editJSON</c> named at the new place, then each
/// scheduled publish of the course in this working folder one
/// <c>external</c> op <c>scheduledDeploy:&lt;task name&gt;</c> to nothing.
/// Whole or not at all; the built site goes with the course's folder, there
/// and back (#1156), and the trail lines come only after it lands.
/// Through the fake scheduler: nothing is ever scheduled for real.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRenameCourseStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-w26-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly FakeScheduler _scheduler;
    private readonly List<string> _buildsMade = [];

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2],\n  \"deploy_target\" : \"netlify\"\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string TrailFile => Path.Combine(_root, "activity.txt");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRenameCourseStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailFile);
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        Directory.CreateDirectory(Path.Combine(Courses, "ICS3U", "section1"));
        File.WriteAllText(Path.Combine(Courses, "ICS3U", "course_config.json"), Settings);
        File.WriteAllText(Path.Combine(Courses, "ICS3U", "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# stub");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        foreach (string made in _buildsMade)
        {
            try { if (Directory.Exists(made)) Directory.Delete(made, recursive: true); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private Course TheCourse() => new ScheduledRunCourse(Folder).Read();

    private CourseRenamer.Outcome Rename(UndoForThisProcess list) =>
        CourseRenamer.Rename(TheCourse(), "ICS3X", Courses, new[] { "ICS3U" }, list);

    private string Config(string code) => Path.Combine(Courses, code, "course_config.json");

    /// <summary>
    /// A section's task as the fake scheduler's, with a definition whose
    /// program is there, so it is read and removed (Win-25's fix round 2: a
    /// definition whose program is not there is cannot tell; found by Win-28).
    /// </summary>
    private string Scheduled(int section, DateTimeOffset? when = null)
    {
        string name = _scheduler.AddNew(Folder, "ICS3U", section, when);
        string program = Path.Combine(Folder, "deploy.ps1");
        _scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
        return name;
    }

    private string TrailText() => File.Exists(TrailFile) ? File.ReadAllText(TrailFile) : "";

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    /// <summary>The course's built site, laid where the builds folder keeps it, and removed by the test.</summary>
    private string LayABuiltSite()
    {
        string buildsRoot = CourseArchiver.BuildsRootOf(Courses)!;
        string old = BuildOutputLocation.ForCourse(buildsRoot, "ICS3U");
        _buildsMade.Add(old);
        _buildsMade.Add(BuildOutputLocation.ForCourse(buildsRoot, "ICS3X"));
        _buildsMade.Add(BuildOutputLocation.WorkspaceForCourse(buildsRoot, "ICS3U"));
        _buildsMade.Add(BuildOutputLocation.WorkspaceForCourse(buildsRoot, "ICS3X"));
        Directory.CreateDirectory(Path.Combine(old, "section1"));
        File.WriteAllText(Path.Combine(old, "section1", "index.html"), "<html></html>");
        return buildsRoot;
    }

    /// <summary>1. One step: the move, the member at the new place, each schedule; the course named by its new code.</summary>
    [Fact]
    public void RenameCourseIsOneStepOfTheMoveTheMemberAndEachSchedule()
    {
        string one = Scheduled(1);
        string two = Scheduled(2);

        CourseRenamer.Outcome outcome = Rename(List());

        Assert.Equal(new[] { 1, 2 }, outcome.StoppedScheduledSections);
        Assert.Empty(outcome.UnstoppedScheduledSections);
        JsonObject step = TheStep();
        Assert.Equal("renameCourse", (string?)step["action"]!["key"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Equal("ICS3X", (string?)step["course"]);
        Assert.Null(step["section"]);
        JsonArray ops = step["ops"]!.AsArray();
        Assert.Equal(4, ops.Count);
        Assert.Equal("move", (string?)ops[0]!["kind"]);
        Assert.Equal("courses/ICS3U", (string?)ops[0]!["from"]);
        Assert.Equal("courses/ICS3X", (string?)ops[0]!["to"]);
        Assert.Equal("editJSON", (string?)ops[1]!["kind"]);
        Assert.Equal("courses/ICS3X/course_config.json", (string?)ops[1]!["path"]);
        Assert.Equal("course_code", (string?)ops[1]!["keyPath"]![0]);
        var targets = new List<string>();
        for (int index = 2; index < 4; index++)
        {
            Assert.Equal("external", (string?)ops[index]!["kind"]);
            Assert.NotNull(ops[index]!["before"]);
            Assert.Null(ops[index]!["after"]);
            targets.Add((string)ops[index]!["target"]!);
        }
        Assert.Equal(new[] { "scheduledDeploy:" + one, "scheduledDeploy:" + two }, targets);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        Assert.False(_scheduler.Tasks.ContainsKey(two));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.Equal(Settings.Replace("\"ICS3U\"", "\"ICS3X\""), File.ReadAllText(Config("ICS3X")));
    }

    /// <summary>2. A hand-spaced settings file keeps its spacing: only the code changes, byte for byte.</summary>
    [Fact]
    public void AHandSpacedSettingsFileKeepsItsSpacing()
    {
        string spaced = "{\"course_code\":   \"ICS3U\",\n\n\t\"section_numbers\": [1,2], \"deploy_target\":\"netlify\" }";
        File.WriteAllText(Config("ICS3U"), spaced);

        Rename(List());

        Assert.Equal(spaced.Replace("\"ICS3U\"", "\"ICS3X\""), File.ReadAllText(Config("ICS3X")));
    }

    /// <summary>
    /// 2b. (Win-26 review, LOW 4.) A settings file in the app's own spelling
    /// (what <c>CourseConfiguration.Write</c> writes, the Mac's spelling)
    /// comes out of a rename byte for byte as today's write for the new code.
    /// </summary>
    [Fact]
    public void ASettingsFileInTheAppsOwnSpellingComesOutAsTodaysWriteForTheNewCode()
    {
        TheCourse().Configuration.Write(Config("ICS3U"));
        Course expected = TheCourse();
        expected.Configuration.SetCourseCode("ICS3X");
        string expectedPath = Path.Combine(_root, "expected_config.json");
        expected.Configuration.Write(expectedPath);

        Rename(List());

        Assert.Equal(File.ReadAllBytes(expectedPath), File.ReadAllBytes(Config("ICS3X")));
    }

    /// <summary>
    /// 3. A refused step leaves the folder, the settings and the schedules as
    /// they were; no built site moves, no trail line is written, and the
    /// caller is told with today's could-not-rename sentence.
    /// </summary>
    [Fact]
    public void ARefusedStepChangesNothingAndSaysSo()
    {
        string one = Scheduled(1);
        string buildsRoot = LayABuiltSite();
        string page = Path.Combine(Courses, "ICS3U", "section1", "index.md");

        InvalidOperationException refused;
        using (new FileStream(page, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            refused = Assert.Throws<InvalidOperationException>(() => Rename(List()));
        }

        Assert.StartsWith("The course's folder could not be renamed: ", refused.Message);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.Equal(Settings, File.ReadAllText(Config("ICS3U")));
        Assert.True(_scheduler.Tasks.ContainsKey(one));
        Assert.Empty(_scheduler.Deleted);
        Assert.True(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3U")), "the built site moved before the step");
        Assert.DoesNotContain("the course was renamed to", TrailText());
    }

    /// <summary>4. A schedule the scheduler will not remove is dropped from the step and named; the rest is made.</summary>
    [Fact]
    public void AScheduleThatCannotBeRemovedIsDroppedAndNamed()
    {
        string one = Scheduled(1);
        string two = Scheduled(2);
        _scheduler.RefusesToDelete.Add(two);

        CourseRenamer.Outcome outcome = Rename(List());

        Assert.Equal(new[] { 1 }, outcome.StoppedScheduledSections);
        Assert.Equal(new[] { 2 }, outcome.UnstoppedScheduledSections);
        Assert.True(_scheduler.Tasks.ContainsKey(two));
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        JsonArray ops = TheStep()["ops"]!.AsArray();
        Assert.Equal(3, ops.Count);
        Assert.Equal("scheduledDeploy:" + one, (string?)ops[2]!["target"]);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));
    }

    /// <summary>5. After the step lands: the built site follows, and today's trail line is written per schedule turned off.</summary>
    [Fact]
    public void TheBuiltSiteAndTheTrailFollowTheStep()
    {
        Scheduled(1);
        string buildsRoot = LayABuiltSite();

        Rename(List());

        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3U")));
        Assert.True(File.Exists(Path.Combine(BuildOutputLocation.ForCourse(buildsRoot, "ICS3X"), "section1", "index.html")));
        Assert.Contains("turned off: the course was renamed to ICS3X", TrailText());
    }

    /// <summary>6. Undo puts the folder, the code and the schedule back; Redo renames again.</summary>
    [Fact]
    public void UndoPutsTheFolderTheCodeAndTheScheduleBack()
    {
        string one = Scheduled(1);
        UndoForThisProcess list = List();
        Rename(list);
        Assert.False(_scheduler.Tasks.ContainsKey(one));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.Equal(Settings, File.ReadAllText(Config("ICS3U")));
        Assert.True(_scheduler.Tasks.ContainsKey(one), "Undo did not set the schedule again");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    // ---- The built site goes with the course (#1156, the mac's #1074) ----------------

    private void AssertTheBuiltSiteIsUnder(string buildsRoot, string code, string notUnder)
    {
        Assert.True(File.Exists(Path.Combine(BuildOutputLocation.ForCourse(buildsRoot, code), "section1", "index.html")),
                    $"the built site is not under {code}");
        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, notUnder)), $"a built site is left under {notUnder}");
    }

    /// <summary>The list as the next opening finds it, every process that wrote in it gone; recovery run once.</summary>
    private void RecoverAsTheNextOpeningDoes()
    {
        var gone = new UndoJournal(ListFolder, TimeProvider.System, _ => false,
                                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System),
                                   memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
        gone.WithLock(writer => { UndoRecovery.Run(writer, gone, true, false, null, null, null); });
    }

    private static UndoDoor DoorStoppingAt(UndoForThisProcess list, string point) =>
        new(list.Journal, list.Maintainers, seams: new UndoSeams { StopsHere = (at, _) => at == point }, trail: list.Trail);

    /// <summary>
    /// #1193: once a Rename Course is undone, its Redo is held while the old
    /// code is deployed, and not by a deploy under neither code. MUST FAIL
    /// with the step holding its new code alone.
    /// </summary>
    [Fact]
    public void RedoIsHeldWhileTheOldCodeIsDeployed()
    {
        UndoForThisProcess list = List();
        Rename(list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        UndoMenuJudged redo = list.Door().JudgeForTheMenu(backward: false);
        Assert.True(redo.IsEnabled);

        var deployingTheOldCode = new UndoHoldsInThisCopy([UndoStepLease.ForWork(Folder, "ICS3U", 1)]);
        UndoMenuJudged held = UndoMenuReading.WithHolds(redo, deployingTheOldCode);
        Assert.True(held.IsHeldElsewhere);
        Assert.False(held.IsEnabled);
        Assert.Equal(redo.Seq, held.Seq);

        var deployingAnotherCourse = new UndoHoldsInThisCopy([UndoStepLease.ForWork(Folder, "SNC2D", 1)]);
        Assert.True(UndoMenuReading.WithHolds(redo, deployingAnotherCourse).IsEnabled);
    }

    /// <summary>#1193: a recovery that may move a Rename Course holds both codes. MUST FAIL with the step holding its new code alone.</summary>
    [Fact]
    public void RecoveryOfAStoppedRenameHoldsBothCodes()
    {
        StopAt(List(), "rename", "beforeApplied");
        var gone = new UndoJournal(ListFolder, TimeProvider.System, _ => false,
                                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System),
                                   memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

        var held = new List<string>();
        foreach (UndoStepLease lease in UndoRecoveryLeases.StepsRecoveryMayMove(gone))
        {
            Assert.Null(lease.Section);
            held.Add(lease.CourseCode);
        }

        held.Sort(StringComparer.Ordinal);
        Assert.Equal(new[] { "ICS3U", "ICS3X" }, held);
    }

    /// <summary>7. Undo carries the built site back to the old code, Redo forward again (the mac's <c>testUndoAndRedoCarryTheBuiltSiteWithTheCourse</c>).</summary>
    [Fact]
    public void UndoAndRedoCarryTheBuiltSiteWithTheCourse()
    {
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3X", notUnder: "ICS3U");

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3U", notUnder: "ICS3X");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3X", notUnder: "ICS3U");
    }

    /// <summary>8. With no built site, Undo and Redo land and make none (the mac's guard).</summary>
    [Fact]
    public void WithNoBuiltSiteUndoAndRedoLandAndMakeNoSite()
    {
        string buildsRoot = CourseArchiver.BuildsRootOf(Courses)!;
        UndoForThisProcess list = List();
        Rename(list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3U")));
        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3X")));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3U")));
        Assert.False(Directory.Exists(BuildOutputLocation.ForCourse(buildsRoot, "ICS3X")));
    }

    /// <summary>9. An Undo, or a Redo, cut off once the course has moved is finished at the next opening, the built site with it.</summary>
    [Theory]
    [InlineData("beforeUndone")]
    [InlineData("beforeRedone")]
    public void AStopAfterTheCourseMovedStillCarriesTheBuiltSite(string stop)
    {
        bool isUndo = stop == "beforeUndone";
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);
        if (!isUndo) Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        UndoDoor stopping = DoorStoppingAt(list, stop);
        UndoOutcome stopped = isUndo ? stopping.Undo() : stopping.Redo();
        Assert.Equal(UndoOutcomeKind.StoppedByATest, stopped.Kind);
        string current = isUndo ? "ICS3U" : "ICS3X";
        string left = isUndo ? "ICS3X" : "ICS3U";
        Assert.True(Directory.Exists(Path.Combine(Courses, current)));

        RecoverAsTheNextOpeningDoes();

        AssertTheBuiltSiteIsUnder(buildsRoot, current, notUnder: left);
    }

    /// <summary>10. The rename itself, cut off once the course has moved: the same.</summary>
    [Fact]
    public void ARenameStoppedAfterTheCourseMovedStillCarriesTheBuiltSite()
    {
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Assert.Throws<UndoStepStoppedByATestException>(() =>
            CourseRenamer.Rename(TheCourse(), "ICS3X", Courses, new[] { "ICS3U" }, list, DoorStoppingAt(list, "beforeApplied")));
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));

        RecoverAsTheNextOpeningDoes();

        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3X", notUnder: "ICS3U");
    }

    /// <summary>
    /// 11. A preview left up runs inside the workspace of the code being left:
    /// Undo lands, the site goes with the course, and the workspace keeps
    /// every file, so that code's next build is not a broken one (#1156's
    /// review, M1). Once nothing is in it, it goes whole.
    /// </summary>
    [Fact]
    public void AWorkspaceInUseIsLeftWholeAndOneThatIsNotGoes()
    {
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);
        string workspace = BuildOutputLocation.WorkspaceForCourse(buildsRoot, "ICS3X");
        string[] files = ["section1/content/a.md", "section1/node_modules/b.js", "section1/server.js", "section2/z.txt"];
        foreach (string file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(workspace, file))!);
            File.WriteAllText(Path.Combine(workspace, file), file);
        }

        using (new FileStream(Path.Combine(workspace, "section1/server.js"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3U", notUnder: "ICS3X");
            foreach (string file in files) Assert.True(File.Exists(Path.Combine(workspace, file)), file + " was deleted under the preview");
        }

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        foreach (string file in files) Assert.True(File.Exists(Path.Combine(workspace, file)), file);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(workspace));
    }

    // ---- A deploy set for later as well (#1158, #1180) -------------------------------

    /// <summary>Runs one of the three moves on a course already set up for it, stopped at <paramref name="point"/>.</summary>
    private void StopAt(UndoForThisProcess list, string move, string point)
    {
        UndoDoor stopping = DoorStoppingAt(list, point);
        if (move == "rename")
        {
            Assert.Throws<UndoStepStoppedByATestException>(() =>
                CourseRenamer.Rename(TheCourse(), "ICS3X", Courses, new[] { "ICS3U" }, list, stopping));
            return;
        }
        UndoOutcome stopped = move == "undo" ? stopping.Undo() : stopping.Redo();
        Assert.Equal(UndoOutcomeKind.StoppedByATest, stopped.Kind);
    }

    private void AssertTheCourseIsUnder(string code, string notUnder)
    {
        Assert.True(File.Exists(Config(code)), $"the course is not under {code}");
        Assert.False(Directory.Exists(Path.Combine(Courses, notUnder)), $"a course folder is left under {notUnder}");
        Assert.Contains($"\"{code}\"", File.ReadAllText(Config(code)));
    }

    /// <summary>12. Undo puts the course, its built site and its deploy set for later back together, and Redo takes all three forward.</summary>
    [Fact]
    public void TheCourseItsSiteAndItsDeployForLaterGoTogether()
    {
        string one = Scheduled(1);
        UndoExternalReading set = new UndoScheduledDeployPlaces().Read(UndoScheduledDeployPlaces.Family + one);
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        AssertTheCourseIsUnder("ICS3U", notUnder: "ICS3X");
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3U", notUnder: "ICS3X");
        Assert.True(new UndoScheduledDeployPlaces().Read(UndoScheduledDeployPlaces.Family + one).Matches(set.Value), "the deploy is not as it was");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        AssertTheCourseIsUnder("ICS3X", notUnder: "ICS3U");
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3X", notUnder: "ICS3U");
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>13. With a deploy set for later, a move cut off just before or just after the site's is finished at the next opening, all three together.</summary>
    [Theory]
    [InlineData("rename", "beforeApplied")]
    [InlineData("rename", "afterTheBuiltSiteMoved")]
    [InlineData("undo", "beforeUndone")]
    [InlineData("undo", "afterTheBuiltSiteMoved")]
    [InlineData("redo", "beforeRedone")]
    [InlineData("redo", "afterTheBuiltSiteMoved")]
    public void AStopWithADeployForLaterIsFinishedWithAllThreeTogether(string move, string point)
    {
        string one = Scheduled(1);
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        if (move != "rename") Rename(list);
        if (move == "redo") Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        StopAt(list, move, point);
        RecoverAsTheNextOpeningDoes();

        string current = move == "undo" ? "ICS3U" : "ICS3X";
        string left = move == "undo" ? "ICS3X" : "ICS3U";
        AssertTheCourseIsUnder(current, notUnder: left);
        AssertTheBuiltSiteIsUnder(buildsRoot, current, notUnder: left);
        Assert.Equal(move == "undo", _scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>
    /// 14. An Undo that left alone a deploy whose moment had gone by, cut off
    /// before its closing line: the next opening puts the course back under
    /// the new code, and its built site with it.
    /// </summary>
    [Theory]
    [InlineData("beforeUndone")]
    [InlineData("afterTheBuiltSiteMoved")]
    public void AnUndoPutBackAtTheNextOpeningBringsTheBuiltSiteBackToo(string point)
    {
        string one = Scheduled(1, DateTimeOffset.Now.AddMinutes(-5));
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);

        StopAt(list, "undo", point);
        AssertTheCourseIsUnder("ICS3U", notUnder: "ICS3X");
        RecoverAsTheNextOpeningDoes();

        AssertTheCourseIsUnder("ICS3X", notUnder: "ICS3U");
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3X", notUnder: "ICS3U");
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>
    /// 15. A rename put back at the next opening (one of its two deploys still
    /// set) with the other's moment gone by: that one stays off, and the
    /// course and its built site go back.
    /// </summary>
    [Fact]
    public void ARenamePutBackLeavesOffADeployWhoseMomentHasGoneBy()
    {
        string goneBy = Scheduled(1, DateTimeOffset.Now.AddMinutes(-5));
        string toCome = Scheduled(2);
        string target = UndoScheduledDeployPlaces.Family + toCome;
        UndoExternalReading set = new UndoScheduledDeployPlaces().Read(target);
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();

        StopAt(list, "rename", "afterTheBuiltSiteMoved");
        Assert.True(new UndoScheduledDeployPlaces().Write(target, set.Value));
        RecoverAsTheNextOpeningDoes();

        AssertTheCourseIsUnder("ICS3U", notUnder: "ICS3X");
        AssertTheBuiltSiteIsUnder(buildsRoot, "ICS3U", notUnder: "ICS3X");
        Assert.False(_scheduler.Tasks.ContainsKey(goneBy), "a deploy whose moment has gone by was set again");
        Assert.True(_scheduler.Tasks.ContainsKey(toCome));
    }

    /// <summary>16. A put-back takes no site from the other code when the course's own never left.</summary>
    [Fact]
    public void APutBackLeavesAnotherSiteWhereItIsWhenTheCoursesOwnNeverLeft()
    {
        Scheduled(1, DateTimeOffset.Now.AddMinutes(-5));
        string buildsRoot = LayABuiltSite();
        UndoForThisProcess list = List();
        Rename(list);
        string another = Path.Combine(BuildOutputLocation.ForCourse(buildsRoot, "ICS3U"), "section1", "index.html");

        StopAt(list, "undo", "beforeUndone");
        Directory.CreateDirectory(Path.GetDirectoryName(another)!);
        File.WriteAllText(another, "another");
        RecoverAsTheNextOpeningDoes();

        AssertTheCourseIsUnder("ICS3X", notUnder: "ICS3U");
        Assert.Equal("<html></html>", File.ReadAllText(Path.Combine(BuildOutputLocation.ForCourse(buildsRoot, "ICS3X"), "section1", "index.html")));
        Assert.Equal("another", File.ReadAllText(another));
    }

    /// <summary>The course as the app reads it from the working folder.</summary>
    private sealed class ScheduledRunCourse(string folder)
    {
        internal Course Read() => ScheduledRun.ReadCourse(folder, "ICS3U")!;
    }
}

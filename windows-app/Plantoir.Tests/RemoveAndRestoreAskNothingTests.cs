using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1002 (Round 42 numbers 3, 4, 22 and 24): Remove Course, Remove Section and
/// Restore from Archive happen at once; a removal that turned off a deploy set
/// for later says so in a band that stays until dismissed or undone (Round 43 number 67); what was restored
/// is selected where it can be seen. The mac's
/// <c>RemoveAndRestoreAskNothingTests.swift</c>. The window is WinUI, so what
/// it puts up is read from its source, as <see cref="RemovalQuestionsContractTests"/> does.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RemoveAndRestoreAskNothingTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-ask-nothing").FullName;
    private readonly FakeScheduler _scheduler;

    // ---- Computed properties ---------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private static JsonNode Words => ContractLoader.LoadJson("shared-rules.json")["scheduledDeployCancellation"]!["wording"]!;

    // ---- Initializer -----------------------------------------------------------

    public RemoveAndRestoreAskNothingTests() => _scheduler = new FakeScheduler(_root);

    // ---- Functions -------------------------------------------------------------

    public void Dispose()
    {
        _scheduler.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private Course ACourse(params int[] sections)
    {
        FakeScheduler.WorkingFolderWith(_root, "wf", "ICS3U",
            $$"""{ "course_code": "ICS3U", "section_numbers": [{{string.Join(",", sections)}}], "deploy_target": "netlify" }""");
        foreach (int section in sections) Directory.CreateDirectory(Path.Combine(Courses, "ICS3U", "section" + section));
        return ScheduledRun.ReadCourse(Folder, "ICS3U")!;
    }

    private void Schedule(int section)
    {
        string program = Path.Combine(_root, "deploy.ps1");
        File.WriteAllText(program, "# stub");
        _scheduler.Definitions[_scheduler.AddNew(Folder, "ICS3U", section)] =
            "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
    }

    private WindowFolderState AWindow(SidebarSelection? selection)
    {
        var window = new WindowFolderState();
        window.PointAt(Folder);
        window.Selection = selection;
        return window;
    }

    private static string Banner(string what) => Words["turnedOffBanner"]!.ToString().Replace("{what}", what);

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    private static string Method(string source, string opening)
    {
        int from = source.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(from >= 0, opening + " is not in the source");
        return source[from..source.IndexOf("\n    }\n", from, StringComparison.Ordinal)];
    }

    [Fact]
    public void ARemovedCourseWithDeploysSetSaysSoOnceNamedAsTheCourse()
    {
        Course course = ACourse(1, 2);
        Schedule(1);
        Schedule(2);
        WindowFolderState window = AWindow(new SidebarSelection.SectionItem("ICS3U", 2));

        CourseRemoval removal = CourseRemoval.Of(course, null);
        window.NoteRemoved(removal, "ICS3U", removal.Run(course, Courses));

        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.Equal(Banner("ICS3U"), Assert.Single(window.TurnedOffDeployBanners).Sentence);
        Assert.Null(window.Selection);
    }

    [Fact]
    public void ARemovedSectionIsNamedWithItsCourseAndOnlyItsOwnDeployCounts()
    {
        Course course = ACourse(1, 2, 3);
        Schedule(1);
        Schedule(2);
        WindowFolderState window = AWindow(new SidebarSelection.CourseItem("ICS3U"));

        CourseRemoval third = CourseRemoval.Of(course, 3);
        window.NoteRemoved(third, "ICS3U", third.Run(course, Courses));
        Assert.Empty(window.TurnedOffDeployBanners);

        course = ScheduledRun.ReadCourse(Folder, "ICS3U")!;
        CourseRemoval second = CourseRemoval.Of(course, 2);
        window.NoteRemoved(second, "ICS3U", second.Run(course, Courses));
        Assert.Equal(Banner("ICS3U Section 2"), Assert.Single(window.TurnedOffDeployBanners).Sentence);
        Assert.Equal(new SidebarSelection.CourseItem("ICS3U"), window.Selection);
    }

    [Fact]
    public void RemovingTheOnlySectionRemovesTheCourse()
    {
        Course course = ACourse(1);
        Schedule(1);

        CourseRemoval removal = CourseRemoval.Of(course, 1);

        Assert.Equal(new CourseRemoval("ICS3U", null), removal);
        Assert.Equal([1], removal.Run(course, Courses));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
    }

    /// <summary>A removal refused turns nothing off and can be tried again.</summary>
    [Fact]
    public void ARemovalRefusedNamesNoDeployAndWorksWhenTriedAgain()
    {
        Course course = ACourse(1, 2);
        Schedule(2);
        CourseRemoval removal = CourseRemoval.Of(course, 2);
        _scheduler.DeletingFails = true;
        Assert.ThrowsAny<Exception>(() => removal.Run(course, Courses));
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U", "section2")));

        _scheduler.DeletingFails = false;
        Assert.Equal([2], removal.Run(course, Courses));
    }

    [Fact]
    public void ABandStaysThroughAnotherRowAndGoesByItsOwnDismissOrTheFolder()
    {
        ACourse(1);
        WindowFolderState window = AWindow(null);
        window.NoteRemoved(new CourseRemoval("ICS3U", null), "ICS3U", [1]);
        window.NoteRemoved(new CourseRemoval("ICS4U", 2), "ICS4U", [2]);
        window.Selection = new SidebarSelection.CourseItem("MPM2D");
        window.PointAt(Folder);
        Assert.Equal(2, window.TurnedOffDeployBanners.Count);

        window.Dismiss(window.TurnedOffDeployBanners[0]);
        Assert.Equal(Banner("ICS4U Section 2"), Assert.Single(window.TurnedOffDeployBanners).Sentence);

        window.PointAt(Path.Combine(_root, "another"));
        Assert.Empty(window.TurnedOffDeployBanners);
        Assert.Equal(Words["turnedOffBannerDismiss"]!.ToString(), TurnedOffDeployBanner.DismissButton);
    }

    // ---- Undo takes a removal's band away, Redo shows it again (Round 43 number 67) ----

    /// <summary>A window on a folder, as an Undo's result is shown in it, holding its bands in the app's own <see cref="WindowFolderState"/>.</summary>
    private sealed class AnOpenWindow : IWindowShowingAnUndo
    {
        public AnOpenWindow(string folder)
        {
            State.PointAt(folder);
            Courses = Workspace.DiscoverCourses(folder);
        }

        public WindowFolderState State { get; } = new();
        public string? WorkingFolder => State.FolderPath;
        public IReadOnlyList<Course> Courses { get; private set; }
        public SidebarSelection? Selection { get => State.Selection; set => State.Selection = value; }
        public string[] Sentences => [.. State.TurnedOffDeployBanners.Select(banner => banner.Sentence)];

        public void ReadTheCoursesAgainKeepingUnsavedEdits() => Courses = Workspace.DiscoverCourses(WorkingFolder!);
        public void MoveTheRemovalBanner(RemovalBannerMove move, string shownCode) => State.Follow(move, shownCode);
        public void TellTheUndoResultWasShown() { }
    }

    private UndoForThisProcess? _list;

    private UndoForThisProcess List => _list ??= new UndoForThisProcess(Path.Combine(_root, "undo-list"), null);

    private void MakeACourse(string code, params int[] sections)
    {
        FakeScheduler.WorkingFolderWith(_root, "wf", code,
            $$"""{ "course_code": "{{code}}", "section_numbers": [{{string.Join(",", sections)}}], "deploy_target": "netlify" }""");
        foreach (int section in sections) Directory.CreateDirectory(Path.Combine(Courses, code, "section" + section));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
    }

    private void SetADeploy(string code, int section)
    {
        string program = Path.Combine(_root, "deploy.ps1");
        File.WriteAllText(program, "# stub");
        _scheduler.Definitions[_scheduler.AddNew(Folder, code, section, DateTimeOffset.Now.AddDays(3))] =
            "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
    }

    private void RemoveIn(AnOpenWindow window, string code, int? section)
    {
        Course course = ScheduledRun.ReadCourse(Folder, code)!;
        CourseRemoval removal = CourseRemoval.Of(course, section);
        var turnedOff = new List<int>();
        if (removal.SectionNumber is int number) CourseArchiver.ArchiveAndRemoveSection(course, number, Courses, List, deploysTurnedOff: turnedOff);
        else CourseArchiver.ArchiveAndRemoveCourse(course, Courses, List, deploysTurnedOff: turnedOff);
        window.State.NoteRemoved(removal, ReferenceCourse.ShownCode(course), turnedOff);
        window.ReadTheCoursesAgainKeepingUnsavedEdits();
    }

    /// <summary>Edit ▸ Undo or Redo as the window chooses it: the menu's own move, then its result in every window.</summary>
    private async Task Choose(bool backward, params AnOpenWindow[] windows)
    {
        var menu = new EditMenuUndo(new EditUndoMenu(() => Folder, _ => List), null);
        await menu.Refresh();
        (EditMenuItemShown undo, EditMenuItemShown redo) = menu.Shown(Folder, null, null);
        EditMenuChoice choice = await menu.Choose(backward, backward ? undo : redo, null);
        Assert.True(choice.MovedTheStep, $"{(backward ? "Undo" : "Redo")} moved nothing: {choice.Said?.Message}");
        UndoResultShown.ShowTheResult(choice.WorkingFolder, choice.Course, (int?)choice.Section, windows[0], windows, choice.RemovalBanners);
    }

    /// <summary>
    /// Every window on the folder follows, one that dismissed the band or
    /// never had it included; another removal's band and a window on another
    /// folder do not. MUST FAIL with only the choosing window moved.
    /// </summary>
    [Fact]
    public async Task UndoTakesARemovalsBandAwayAndRedoShowsItInEveryWindowOnTheFolder()
    {
        MakeACourse("ICS3U", 1);
        MakeACourse("ICS4U", 1, 2);
        SetADeploy("ICS3U", 1);
        SetADeploy("ICS4U", 2);
        var first = new AnOpenWindow(Folder);
        var second = new AnOpenWindow(Folder);
        var elsewhere = new AnOpenWindow(Path.Combine(_root, "another"));
        AnOpenWindow[] all = [first, second, elsewhere];
        string course = Banner("ICS3U"), section = Banner("ICS4U Section 2");
        RemoveIn(first, "ICS3U", null);
        RemoveIn(first, "ICS4U", 2);
        Assert.Equal([course, section], first.Sentences);

        await Choose(true, all);
        Assert.Equal([course], first.Sentences);

        await Choose(false, all);
        Assert.Equal([course, section], first.Sentences);
        Assert.Equal([section], second.Sentences);
        Assert.Empty(elsewhere.Sentences);

        first.State.Dismiss(first.State.TurnedOffDeployBanners[1]);
        await Choose(true, all);
        Assert.Equal([course], first.Sentences);
        Assert.Empty(second.Sentences);
        await Choose(false, all);
        Assert.Equal([course, section], first.Sentences);
    }

    /// <summary>A course code with a space, which the deploy's own name writes as a dash. MUST FAIL with the course read from the deploy's name.</summary>
    [Fact]
    public async Task ACourseWithASpaceInItsCodeIsFollowedByItsOwnName()
    {
        MakeACourse("CS CLUB", 1);
        SetADeploy("CS CLUB", 1);
        var window = new AnOpenWindow(Folder);
        RemoveIn(window, "CS CLUB", null);
        Assert.Equal([Banner("CS CLUB")], window.Sentences);

        await Choose(true, window);
        Assert.Empty(window.Sentences);
        await Choose(false, window);
        Assert.Equal([Banner("CS CLUB")], window.Sentences);
    }

    /// <summary>
    /// Remove Group (#827): a band for each of its courses that had a deploy
    /// set for later, taken away by Undo and shown again by Redo, and none for
    /// the course that had none.
    /// </summary>
    [Fact]
    public async Task ARemovedGroupsBandsFollowUndoAndRedoOneForEachCourse()
    {
        foreach (string code in new[] { "ICS3U", "ICS4U", "MPM2D" })
        {
            MakeACourse(code, 1);
            string settings = Path.Combine(Courses, code, "course_config.json");
            var values = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(settings));
            values["kept_for_reference"] = true;
            File.WriteAllText(settings, values.ToString());
        }
        SetADeploy("ICS3U", 1);
        SetADeploy("MPM2D", 1);
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(ReferenceShelfStore.FilePath(Courses),
            "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"Mine\"}], \"placements\": {\"ICS3U\": \"g-1\", \"ICS4U\": \"g-1\", \"MPM2D\": \"g-1\"}}");
        var window = new AnOpenWindow(Folder);
        CourseArchiver.GroupRemoval removal = CourseArchiver.RemoveReferenceGroup("g-1", window.Courses, Courses, List);
        Assert.Null(removal.Refusal);
        foreach (Course course in removal.CoursesWithDeploysTurnedOff)
            window.State.NoteRemoved(new CourseRemoval(course.Code, null), ReferenceCourse.ShownCode(course), course.SectionNumbers);
        string[] bands = [Banner("ICS3U"), Banner("MPM2D")];
        Assert.Equal(bands, window.Sentences.Order(StringComparer.Ordinal));

        await Choose(true, window);
        Assert.Empty(window.Sentences);
        await Choose(false, window);
        Assert.Equal(bands, window.Sentences.Order(StringComparer.Ordinal));
    }

    /// <summary>A removal that turned nothing off has no band to show again.</summary>
    [Fact]
    public async Task ARedoneRemovalThatTurnedNothingOffShowsNoBand()
    {
        MakeACourse("ICS3U", 1);
        var window = new AnOpenWindow(Folder);
        RemoveIn(window, "ICS3U", null);
        await Choose(true, window);
        await Choose(false, window);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.Empty(window.Sentences);
    }

    /// <summary>
    /// The window draws its bands again when it is told of an Undo, and every
    /// call that shows an Undo's result hands its move on. The one call with no
    /// move is not an Undo's: <c>ReadTheCoursesAgain</c> (#957) shows the
    /// settings again after Delete Website, once the Undo before it has moved
    /// the band.
    /// </summary>
    [Fact]
    public void TheWindowDrawsTheBandsAgainAfterAnUndo()
    {
        string edit = Source("MainWindow.EditMenu.cs");
        Assert.Contains("RefreshTurnedOffDeployNotices();", Method(edit, "private void ShowTheUndoResultHere()"));

        const string shows = "UndoResultShown.ShowTheResult(";
        const string rereading = "private static void ReadTheCoursesAgain(string? folder) =>\n"
            + "        UndoResultShown.ShowTheResult(folder, null, null, null, WorkspaceViewModel.WindowModels);";
        Assert.Equal(2, edit.Split(rereading).Length);
        // After Edit > Undo, and after the assistant's "undo that", each handed
        // to the question about the new website; named nowhere else but where it is made.
        Assert.Equal(3, edit.Split("new OfferToDeployHere(this),\n                                                                   () => ReadTheCoursesAgain(choice.WorkingFolder));").Length);
        Assert.Equal(4, edit.Split("ReadTheCoursesAgain(").Length);
        string[] undoCalls = edit.Replace(rereading, "").Split(shows)[1..];
        Assert.NotEmpty(undoCalls);
        Assert.All(undoCalls, call =>
        {
            string arguments = call[..call.IndexOf(';')];
            Assert.StartsWith("choice.WorkingFolder, ", arguments);
            Assert.EndsWith("WorkspaceViewModel.WindowModels, choice.RemovalBanners)", arguments);
        });
    }

    /// <summary>Only Obsidian is asked about, and a restore asks nothing.</summary>
    [Fact]
    public void TheSidebarAsksOnlyAboutObsidian()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string remove = Method(sidebar, "private async Task Remove(Course course, int? sectionNumber)");
        Assert.Equal(2, remove.Split("new ContentDialog").Length);
        Assert.True(remove.IndexOf("RemoveCourseObsidianQuestion.Asks(", StringComparison.Ordinal) < remove.IndexOf("new ContentDialog", StringComparison.Ordinal));
        Assert.Contains("ShowRemoved(removal, course, stoppedWithIt);", remove);
        Assert.Contains("ShowRemoved(removal, course, deploysTurnedOff);", remove);

        string restore = Method(sidebar, "private async Task RestoreFromTheArchive(ArchivedItem item)");
        Assert.DoesNotContain("ContentDialog", restore);
        Assert.True(restore.IndexOf("_window.ApplyState();", StringComparison.Ordinal) < restore.IndexOf("RevealTheSelection();", StringComparison.Ordinal));
    }

    /// <summary>The band is information, not a warning, with Dismiss its one way to go.</summary>
    [Fact]
    public void TheWindowDrawsTheBandsAsInformation()
    {
        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("RefreshTurnedOffDeployNotices();", Method(window, "public void ApplyState()"));
        string drawn = Method(window, "private void RefreshTurnedOffDeployNotices()");
        Assert.Contains("Severity = InfoBarSeverity.Informational", drawn);
        Assert.Contains("IsClosable = false", drawn);
        Assert.Contains("Content = TurnedOffDeployBanner.DismissButton", drawn);
        Assert.Contains("Workspace.Dismiss(banner);", drawn);
        Assert.Contains("x:Name=\"TurnedOffDeployNotices\"", Source("MainWindow.xaml"));
    }

    [Fact]
    public void AnItemThatAsksNothingHasNoDots()
    {
        string all = Source("MainWindow.Menus.cs") + Source("Views", "SidebarPane.xaml.cs") + Source("Views", "SidebarPane.Reference.cs");
        Assert.DoesNotContain("\"Remove Course…\"", all);
        Assert.DoesNotContain("\"Restore from Archive…\"", all);
        Assert.Contains("\"Restore from Backup…\"", Source("MainWindow.Menus.cs"));
    }

    private sealed record Row(string Name, params Row[] Below);

    [Fact]
    public void TheWayToARowIsEveryGroupAboveItOutermostFirst()
    {
        var section = new Row("section 2");
        var course = new Row("ICS3U", new Row("section 1"), section);
        var year = new Row("2025", course);
        var reference = new Row("Reference", new Row("2024"), year);
        Row[] roots = [new Row("Courses", new Row("ICS4U")), reference];

        Assert.Equal([reference, year, course, section], SidebarTreePath.To(roots, row => row.Below, row => ReferenceEquals(row, section)));
        Assert.Empty(SidebarTreePath.To(roots, row => row.Below, row => row.Name == "gone"));
    }

    private sealed record Node(Row Shows, params Node[] Below);

    /// <summary>A course just made has a node, and its sections have none until the course has been drawn (#1165).</summary>
    [Fact]
    public void ARowIsInTheTreeOnlyOnceItsGroupHasBeenDrawn()
    {
        var section = new Row("section 1");
        var course = new Row("MFM2P", section);
        var courses = new Row("Courses", course);
        Row[] way = [courses, course, section];

        static bool IsIn(Row[] path, params Node[] nodes) => SidebarTreePath.IsInTheTree(path, nodes, node => node.Shows, node => node.Below);
        Assert.False(IsIn(way, new Node(courses, new Node(course))), "the course was not drawn yet, and its section counts as in the tree");
        Assert.True(IsIn([courses, course], new Node(courses, new Node(course))));
        Assert.True(IsIn(way, new Node(courses, new Node(new Row("ICS4U")), new Node(course, new Node(section)))));
        // A row made again is another row, though it reads the same.
        Assert.False(IsIn(way, new Node(courses, new Node(course, new Node(new Row("section 1"))))));
        Assert.False(IsIn([], new Node(courses)));
    }
}

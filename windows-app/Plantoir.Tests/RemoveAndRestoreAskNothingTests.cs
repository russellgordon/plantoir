using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1002 (Round 42 numbers 3, 4, 22 and 24): Remove Course, Remove Section and
/// Restore from Archive happen at once; a removal that turned off a deploy set
/// for later says so in a band that stays until dismissed; what was restored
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
    public void ABandStaysThroughAnotherRowAndGoesOnlyByItsOwnDismissOrTheFolder()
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

    /// <summary>Only Obsidian is asked about, and a restore asks nothing.</summary>
    [Fact]
    public void TheSidebarAsksOnlyAboutObsidian()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string remove = Method(sidebar, "private async Task Remove(Course course, int? sectionNumber)");
        Assert.Equal(2, remove.Split("new ContentDialog").Length);
        Assert.True(remove.IndexOf("RemoveCourseObsidianQuestion.Asks(", StringComparison.Ordinal) < remove.IndexOf("new ContentDialog", StringComparison.Ordinal));
        Assert.Contains("ShowRemoved(removal, course, stoppedWithIt);", remove);
        Assert.Contains("ShowRemoved(removal, course, removal.Run(course, coursesDirectory));", remove);

        string restore = Method(sidebar, "public async void RestoreArchived(ArchivedItem item)");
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
}

using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-27 (the Windows copy of the mac's pm-5, <c>CourseRenameInterfaceTests</c>
/// by meaning): Rename Course plans and makes its step off the calling (UI)
/// thread; before its first wait it claims the course under BOTH the old and
/// the new code in the store a Rename folder uses, swap begun from the start,
/// so everything a Rename folder greys or refuses is greyed or refused, in
/// the course's own words, and a quit waits; the claim is given back however
/// the rename ends, and a refusal decided before planning takes none. No
/// timed waits: the test awaits the rename's own task and reads the claim
/// from inside the plan through <see cref="CourseRenamer.WhilePlanning"/>.
/// Through the fake scheduler: nothing is ever scheduled for real.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CourseRenameUnderWayTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-w27-");
    private readonly FakeScheduler _scheduler;

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2],\n  \"deploy_target\" : \"netlify\"\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string TrailFile => Path.Combine(_root, "activity.txt");

    // ---- Initializer ---------------------------------------------------------------

    public CourseRenameUnderWayTests()
    {
        CourseActivity.Reset();
        CourseRenamer.WhilePlanning = null;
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
        CourseRenamer.WhilePlanning = null;
        CourseActivity.Reset();
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _ => { });

    private Course TheCourse() => ScheduledRun.ReadCourse(Folder, "ICS3U")!;

    private Task<CourseRenamer.UnderWay> RenameTo(string requested) =>
        CourseRenamer.RenameUnderWayAsync(TheCourse(), requested, Courses, new[] { "ICS3U" }, List());

    private static string Wording(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]![key]!.ToString();

    private static string WindowsSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));

    /// <summary>What the plan saw of the claim store, read from inside the plan.</summary>
    private sealed class SeenWhilePlanning
    {
        public int Count;
        public int ThreadId;
        public bool ClaimedUnderTheOldCode;
        public bool ClaimedUnderTheNewCode;
        public bool AQuitWaits;
        public string? RowSays;
    }

    private SeenWhilePlanning WatchThePlan()
    {
        var seen = new SeenWhilePlanning();
        CourseRenamer.WhilePlanning = coursesDirectory =>
        {
            if (!string.Equals(coursesDirectory, Courses, StringComparison.OrdinalIgnoreCase)) return;
            seen.Count += 1;
            seen.ThreadId = Environment.CurrentManagedThreadId;
            seen.ClaimedUnderTheOldCode = CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U");
            seen.ClaimedUnderTheNewCode = CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3X");
            seen.AQuitWaits = !CourseActivity.WhenEveryFolderRenameSwapEnds().IsCompleted;
            seen.RowSays = CourseActivity.WorkUnderWay(Folder, "ICS3U", zippingHere: false);
        };
        return seen;
    }

    /// <summary>1. The step is planned and made off the calling thread, so the UI thread keeps answering.</summary>
    [Fact]
    public async Task TheStepIsPlannedAndMadeOffTheCallingThread()
    {
        SeenWhilePlanning seen = WatchThePlan();
        // A thread of its own stands for the UI thread: it starts the rename
        // and is free again at once; a pool thread can never share its id.
        Task<CourseRenamer.UnderWay>? started = null;
        var uiThread = new Thread(() => started = RenameTo("ICS3X"));
        uiThread.Start();
        uiThread.Join();
        int caller = uiThread.ManagedThreadId;

        using (CourseRenamer.UnderWay run = await started!)
        {
            Assert.Equal("ICS3X", run.Outcome.NewCode);
        }

        Assert.Equal(1, seen.Count);
        Assert.NotEqual(caller, seen.ThreadId);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));
    }

    /// <summary>2. The course is claimed under both codes while it renames, and a quit waits; the claim goes back once the run is given back.</summary>
    [Fact]
    public async Task TheCourseIsClaimedUnderBothCodesAndAQuitWaits()
    {
        SeenWhilePlanning seen = WatchThePlan();

        CourseRenamer.UnderWay run = await RenameTo("ICS3X");
        Assert.True(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3X"), "still claimed until the course shows under its new code");
        run.Dispose();

        Assert.True(seen.ClaimedUnderTheOldCode, "claimed under the old code");
        Assert.True(seen.ClaimedUnderTheNewCode, "claimed under the new code");
        Assert.True(seen.AQuitWaits, "a quit waits for the rename");
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"));
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3X"));
        Assert.True(CourseActivity.WhenEveryFolderRenameSwapEnds().IsCompleted);
    }

    /// <summary>
    /// #899 Win-37 (Win-27's review, LOW 2): a Rename Course refused because a
    /// restore of the course holds it never says the course "is being renamed
    /// right now"; it says the restore's own reason.
    /// </summary>
    [Fact]
    public async Task ARenameRefusedDuringARestoreSaysTheRestoresReason()
    {
        using (CourseActivity.BeginRestore(Folder, "ICS3U"))
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => RenameTo("ICS3X"));
            Assert.Equal(Wording("restoreCourseUnderWayMenuReason"), refused.Message);
            Assert.DoesNotContain("is being renamed", refused.Message);
        }
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3X")));
    }

    /// <summary>3. A rename refused before planning (a code that cannot be used, a folder already there) takes no claim.</summary>
    [Fact]
    public async Task ARefusedRenameTakesNoClaim()
    {
        SeenWhilePlanning seen = WatchThePlan();
        int changes = 0;
        void Changed() => changes += 1;
        CourseActivity.FolderRenameChanged += Changed;
        try
        {
            Directory.CreateDirectory(Path.Combine(Courses, "ICS3X"));
            var there = await Assert.ThrowsAsync<InvalidOperationException>(() => RenameTo("ICS3X"));
            Assert.Equal("There is already something called ICS3X in this working folder.", there.Message);

            await Assert.ThrowsAsync<InvalidOperationException>(() => RenameTo("ICS3U!!!"));
        }
        finally
        {
            CourseActivity.FolderRenameChanged -= Changed;
        }

        Assert.Equal(0, changes);
        Assert.Equal(0, seen.Count);
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"));
    }

    /// <summary>
    /// 3b. A Rename Unit Word that begins as the rename takes its claim
    /// (#1070): the rename asks again with the claim held, is refused before
    /// anything is planned, and gives the claim back. Begun from inside the
    /// claim's own event, never by a timed wait. MUST FAIL with the rename not
    /// asking again.
    /// </summary>
    [Fact]
    public async Task AUnitWordRenameThatBeginsAsTheClaimIsTakenRefusesTheRename()
    {
        SeenWhilePlanning seen = WatchThePlan();
        IDisposable? unitWord = null;
        bool begun = false;
        void BeginTheUnitWord()
        {
            // Beginning it raises the same event: once only.
            if (begun) return;
            begun = true;
            unitWord = CourseActivity.BeginUnitWordRename(Folder, "ICS3U");
        }
        CourseActivity.FolderRenameChanged += BeginTheUnitWord;
        CourseRenameStopped refused;
        try
        {
            refused = await Assert.ThrowsAsync<CourseRenameStopped>(() => RenameTo("ICS3X"));
        }
        finally
        {
            CourseActivity.FolderRenameChanged -= BeginTheUnitWord;
            unitWord?.Dispose();
        }

        Assert.True(begun, "the rename never took its claim");
        Assert.Equal(CourseRenameCause.AnotherChange, refused.Cause);
        Assert.Equal(0, seen.Count);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"));
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3X"));
    }

    /// <summary>4. A step that fails gives the claim back before the failure reaches the caller, with its cause.</summary>
    [Fact]
    public async Task AFailedStepGivesTheClaimBack()
    {
        SeenWhilePlanning seen = WatchThePlan();
        string page = Path.Combine(Courses, "ICS3U", "section1", "index.md");

        CourseRenameStopped failed;
        using (new FileStream(page, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            failed = await Assert.ThrowsAsync<CourseRenameStopped>(() => RenameTo("ICS3X"));
        }

        Assert.Equal(CourseRenameCause.InUse, failed.Cause);
        Assert.Equal(1, seen.Count);
        Assert.True(seen.ClaimedUnderTheOldCode);
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"));
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3X"));
        Assert.True(CourseActivity.WhenEveryFolderRenameSwapEnds().IsCompleted);
    }

    /// <summary>5. The three sentences are the contract's, and a claimed course says them under either code.</summary>
    [Fact]
    public void TheCourseRenameUnderWaySentencesAreTheContracts()
    {
        Assert.Equal(Wording("renameCourseUnderWay"), SpecialNames.RenameCourseUnderWay);
        Assert.Equal(Wording("renameCourseUnderWayMenuReason"), SpecialNames.RenameCourseUnderWayMenuReason);
        Assert.Equal(Wording("renameCourseUnderWaySidebarRow"), SpecialNames.RenameCourseUnderWaySidebarRow);

        using (CourseActivity.BeginCourseRename(Folder, "ICS3U", "ICS3X")!)
        {
            foreach (string code in new[] { "ICS3U", "ICS3X" })
            {
                Assert.Equal(Wording("renameCourseUnderWay").Replace("{course}", code), CourseActivity.FolderRenameRefusal(Folder, code));
                Assert.Equal(Wording("renameCourseUnderWayMenuReason"), CourseActivity.BusyReason(Folder, code));
                Assert.True(CourseActivity.FolderRenameUnderWayOn(SubjectMenuRules.Row.Course, Folder, code));
                Assert.True(CourseActivity.FolderRenameUnderWayOn(SubjectMenuRules.Row.Section, Folder, code));
            }
            Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "MPM2D"));
            Assert.Null(CourseActivity.BeginFolderRename(Folder, "ICS3X"));
        }

        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3X"));
    }

    /// <summary>6. The row's ring says "Renaming the course", under either code, while the rename plans and makes its step.</summary>
    [Fact]
    public async Task TheRowsRingSaysTheCourseIsRenaming()
    {
        SeenWhilePlanning seen = WatchThePlan();

        using (await RenameTo("ICS3X"))
        {
            Assert.Equal(Wording("renameCourseUnderWaySidebarRow"), CourseActivity.WorkUnderWay(Folder, "ICS3X", zippingHere: false));
        }

        Assert.Equal(Wording("renameCourseUnderWaySidebarRow"), seen.RowSays);
        Assert.Null(CourseActivity.WorkUnderWay(Folder, "ICS3X", zippingHere: false));
    }

    /// <summary>7. The sidebar's Rename Course awaits the rename's task and never makes the step on the UI thread.</summary>
    [Fact]
    public void TheSidebarAwaitsTheRenameAndNeverRenamesOnTheUiThread()
    {
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");

        Assert.Contains("await CourseRenamer.RenameUnderWayAsync(", pane);
        Assert.DoesNotContain("CourseRenamer.Rename(", pane);
    }

    /// <summary>
    /// 8. A working folder chosen while the course renames (File > Open
    /// Working Folder, Ctrl+O: the window is live during the step) is never
    /// reloaded, selected in or refreshed by this rename: the folder is asked
    /// again straight after the await, the claim is given back on that path
    /// too, and what happened (the notice, or a failure) is still told, as
    /// Get Ready and the links checklist tell what their press did.
    /// </summary>
    [Fact]
    public void AFolderChosenWhileTheCourseRenamesIsNotTouchedByIt()
    {
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");

        int step = pane.IndexOf("await CourseRenamer.RenameUnderWayAsync(", StringComparison.Ordinal);
        Assert.True(step >= 0);
        string after = pane.Substring(step);
        int guard = after.IndexOf("bool folderMoved = TheFolderMovedUnderThisConfirmation(askedIn);", StringComparison.Ordinal);
        int reload = after.IndexOf("Workspace.Reload();", StringComparison.Ordinal);
        Assert.True(guard >= 0 && guard < reload, "the folder is asked again after the step and before the reload");
        Assert.Contains("if (!folderMoved)\n            {\n                Workspace.Reload();", after.Replace("\r\n", "\n"));
        int shown = after.IndexOf("NoticeAfterRenaming(outcome)", StringComparison.Ordinal);
        int giveBack = after.IndexOf("run.Dispose();", StringComparison.Ordinal);
        Assert.True(giveBack >= 0 && giveBack < shown, "the claim goes back before the notice on both paths");
        Assert.Contains("await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), ex.Message, waitForTheSlot: true);", after);
    }

    /// <summary>
    /// 9. Every refusal of a rename that trying again would not help, the three
    /// at the click and the failure after it, has the one title that names the
    /// course by the code it still has (ruling 225.9), and OK alone: no report
    /// is offered. Those with Try Again are CourseRenameStoppedTests'. MUST FAIL with
    /// "Course is busy." back at any of them, or the new code in the title.
    /// </summary>
    [Fact]
    public void EveryRefusalOfARenameNamesTheCourse()
    {
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        int start = pane.IndexOf("public async Task OpenRenameCourseDialog(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        string rename = pane.Substring(start);

        foreach (string message in new[]
        {
            "renaming);",
            "$\"{course.Code} is previewing or deploying right now. Stop that first, then rename.\");",
            "held);",
            "ex.Message, waitForTheSlot: true);",
        })
        {
            Assert.Contains("await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), " + message, rename);
        }
        Assert.Equal(5, rename.Split("CourseRenamer.CouldNotRenameTitle(").Length);
        Assert.DoesNotContain("AlertTitles.CourseBusy", rename);

        int shown = pane.IndexOf("private async Task ShowError(", StringComparison.Ordinal);
        string showError = pane.Substring(shown, start - shown);
        string dialog = showError.Substring(0, showError.IndexOf("await ShowDialogSafelyAsync(dialog);", StringComparison.Ordinal));
        Assert.Contains("CloseButtonText = \"OK\",", dialog);
        Assert.DoesNotContain("PrimaryButtonText", dialog);
    }
}

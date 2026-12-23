using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 E4 (the mac's M4, Round 26): when Edit ▸ Undo or Redo moves a step,
/// every open window on that step's working folder reads its courses again at
/// once, keeping a course with unsaved Course Settings edits as the same
/// object re-based on its file; the step's course is selected only in the
/// window the command was chosen in; a selection that names a course or
/// section now gone names nothing; no window is brought forward; the preview
/// is not rebuilt; a window on another folder is not touched. Windows'
/// copy of <c>mac-app/Tests/QuartzTeachersTests/UndoEveryWindowShowsItTests.swift</c>,
/// on models standing in for windows (no window shown).
/// </summary>
public sealed class UndoEveryWindowShowsItTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("every-window-").FullName;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // ---- A window, as the function sees one ------------------------------------------

    /// <summary>A window's model: its folder, its courses read as the view model reads them, its selection, how often it was told.</summary>
    private sealed class AWindow : IWindowShowingAnUndo
    {
        public AWindow(string folder)
        {
            WorkingFolder = folder;
            Courses = Workspace.DiscoverCourses(folder);
        }

        public string? WorkingFolder { get; set; }
        public List<Course> Courses { get; private set; }
        IReadOnlyList<Course> IWindowShowingAnUndo.Courses => Courses;
        public SidebarSelection? Selection { get; set; }
        public int ReadAgain { get; private set; }
        public int Told { get; private set; }

        public void ReadTheCoursesAgainKeepingUnsavedEdits()
        {
            ReadAgain++;
            Courses = CourseRereading.KeepingUnsavedEdits(Workspace.DiscoverCourses(WorkingFolder!), Courses);
        }

        public void MoveTheRemovalBanner(RemovalBannerMove move, string shownCode) => Assert.Fail("no removal is moved in these tests");

        public void TellTheUndoResultWasShown() => Told++;

        public Course Ics3u => Courses.Single(c => c.Code == "ICS3U");
    }

    private string WorkingFolderWith(string name, string courseName, int[] sections)
    {
        string root = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.Combine(root, "courses", "ICS3U"));
        File.WriteAllText(Path.Combine(root, Workspace.MarkerLauncher), "");
        WriteSettings(root, courseName, sections);
        return root;
    }

    /// <summary>The course's settings file as a Save or an Undo leaves it.</summary>
    private static void WriteSettings(string root, string courseName, int[] sections, bool showReadingTime = false)
    {
        var values = new JObject
        {
            ["course_code"] = "ICS3U",
            ["course_name"] = courseName,
            ["section_numbers"] = new JArray(sections),
            ["show_reading_time"] = showReadingTime,
        };
        File.WriteAllText(Path.Combine(root, "courses", "ICS3U", "course_config.json"), values.ToString());
    }

    private static void Show(string? folder, string? course, int? section, AWindow? chosen, params AWindow[] windows) =>
        UndoResultShown.ShowTheResult(folder, course, section, chosen, windows);

    // ---- Tests -----------------------------------------------------------------------

    /// <summary>(1) Undo of a Save Course Settings, chosen in B: A shows the old value at once. MUST FAIL with only the chosen window read again.</summary>
    [Fact]
    public void AnUndoChosenInBShowsTheOldSettingsInA()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        Assert.Equal("Saved Name", a.Ics3u.Configuration.CourseName);
        WriteSettings(root, "Old Name", [1]);
        Show(root, "ICS3U", null, b, a, b);
        Assert.Equal("Old Name", a.Ics3u.Configuration.CourseName);
        Assert.Equal("Old Name", b.Ics3u.Configuration.CourseName);
    }

    /// <summary>(2) A holds unsaved edits: kept on the same object the form edits, the file is the undone one. MUST FAIL with the re-read made over the edits.</summary>
    [Fact]
    public void UnsavedEditsInTheOtherWindowAreKept()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        Course edited = a.Ics3u;
        edited.Configuration.CourseName = "Typed, not saved";
        Assert.True(edited.Configuration.HasUnsavedChanges);
        WriteSettings(root, "Old Name", [1]);
        Show(root, "ICS3U", null, b, a, b);
        Assert.Same(edited, a.Ics3u);
        Assert.Equal("Typed, not saved", a.Ics3u.Configuration.CourseName);
        Assert.True(a.Ics3u.Configuration.HasUnsavedChanges);
        Assert.Equal("Old Name", CourseConfiguration.Load(a.Ics3u.ConfigFilePath).CourseName);
        Assert.Equal("Old Name", b.Ics3u.Configuration.CourseName);
    }

    /// <summary>(2b) An unsaved edit of one key kept AND the undone key shown, on the same object (M4's review, MEDIUM 1). MUST FAIL with the whole old copy kept.</summary>
    [Fact]
    public void AnUnsavedEditOfAnotherKeyIsKeptAndTheUndoIsShown()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        WriteSettings(root, "Saved Name", [1], showReadingTime: true);
        var a = new AWindow(root);
        var b = new AWindow(root);
        Course edited = a.Ics3u;
        Assert.True(edited.Configuration.ShowReadingTime);
        edited.Configuration.CourseName = "Typed, not saved";
        WriteSettings(root, "Saved Name", [1], showReadingTime: false);
        Show(root, "ICS3U", null, b, a, b);
        Assert.Same(edited, a.Ics3u);
        Assert.Equal("Typed, not saved", a.Ics3u.Configuration.CourseName);
        Assert.False(a.Ics3u.Configuration.ShowReadingTime);
        Assert.True(a.Ics3u.Configuration.HasUnsavedChanges);
    }

    /// <summary>(2c) Undo of Add Section in a window with unsaved edits: its sidebar lists the file's sections, the typing kept. MUST FAIL with the whole old copy kept.</summary>
    [Fact]
    public void AnUndoOfAddSectionShowsInAWindowWithUnsavedEdits()
    {
        string root = WorkingFolderWith("wf", "Course", [1, 2]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        Course edited = a.Ics3u;
        edited.Configuration.CourseName = "Typed, not saved";
        WriteSettings(root, "Course", [1]);
        Show(root, "ICS3U", null, b, a, b);
        Assert.Same(edited, a.Ics3u);
        Assert.Equal(new[] { 1 }, a.Ics3u.SectionNumbers);
        Assert.Equal("Typed, not saved", a.Ics3u.Configuration.CourseName);
    }

    /// <summary>(3) Undo of Add Section: both sidebars list the sections as before. MUST FAIL with the other window skipped.</summary>
    [Fact]
    public void AnUndoOfAddSectionShowsInBothSidebars()
    {
        string root = WorkingFolderWith("wf", "Course", [1, 2]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        WriteSettings(root, "Course", [1]);
        Show(root, "ICS3U", null, a, a, b);
        Assert.Equal(new[] { 1 }, a.Ics3u.SectionNumbers);
        Assert.Equal(new[] { 1 }, b.Ics3u.SectionNumbers);
    }

    /// <summary>
    /// (4) No window is brought forward (Round 26: "The window the teacher is
    /// in stays in front; the other is not brought forward"): neither the
    /// function nor the window's handling of being told activates a window.
    /// MUST FAIL with Activate() on the other window.
    /// </summary>
    [Fact]
    public void NoWindowIsBroughtForward()
    {
        string core = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo", "UndoResultShown.cs"));
        Assert.DoesNotContain("Activate", core);
        string told = TheWindowsToldHandler();
        Assert.DoesNotContain("Activate(", told);
        Assert.DoesNotContain("BringToFront", told);
        Assert.DoesNotContain("SetForegroundWindow", told);
    }

    /// <summary>(5) The step's course selected only in the chosen window. MUST FAIL with the course selected in every window.</summary>
    [Fact]
    public void TheCourseIsSelectedOnlyInTheChosenWindow()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        var a = new AWindow(root) { Selection = new SidebarSelection.SectionItem("ICS3U", 1) };
        var b = new AWindow(root) { Selection = null };
        Show(root, "ICS3U", null, b, a, b);
        Assert.Equal(new SidebarSelection.CourseItem("ICS3U"), b.Selection);
        Assert.Equal(new SidebarSelection.SectionItem("ICS3U", 1), a.Selection);
    }

    /// <summary>The step's section, when the course still has it, is selected in the chosen window (E1's rule kept).</summary>
    [Fact]
    public void TheStepsSectionIsSelectedInTheChosenWindow()
    {
        string root = WorkingFolderWith("wf", "Course", [1, 2]);
        var a = new AWindow(root);
        Show(root, "ICS3U", 2, a, a);
        Assert.Equal(new SidebarSelection.SectionItem("ICS3U", 2), a.Selection);
        WriteSettings(root, "Course", [1]);
        Show(root, "ICS3U", 2, a, a);
        Assert.Equal(new SidebarSelection.CourseItem("ICS3U"), a.Selection);
    }

    /// <summary>
    /// (6) The preview is not rebuilt (Round 26: "Refresh can happen
    /// manually"): no preview starts, and the window, told, keeps its section
    /// page (where a preview lives) rather than making a new one.
    /// MUST FAIL with a new section page made on being told.
    /// </summary>
    [Fact]
    public void ThePreviewIsNotRebuilt()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        var a = new AWindow(root) { Selection = new SidebarSelection.SectionItem("ICS3U", 1) };
        var b = new AWindow(root);
        Show(root, "ICS3U", null, b, a, b);
        // E4's review, LOW 6: no runner exists here, so only the handler's
        // source carries this test.
        string told = TheWindowsToldHandler();
        Assert.DoesNotContain("new SectionDetailView", told);
        Assert.DoesNotContain("Preview", told.Replace("// The preview is not rebuilt", "", StringComparison.Ordinal));
    }

    /// <summary>(7) Every window on the folder told, none other; a window on another folder not read again. MUST FAIL with a window on another folder read again.</summary>
    [Fact]
    public void EveryWindowOnTheFolderIsToldAndNoOther()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        string other = WorkingFolderWith("other", "Elsewhere", [1]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        var c = new AWindow(other);
        WriteSettings(other, "Changed outside", [1]);
        Show(root, null, null, b, a, b, c);
        Assert.Equal(1, a.Told);
        Assert.Equal(1, b.Told);
        Assert.Equal(0, c.Told);
        Assert.Equal(0, c.ReadAgain);
        Assert.Equal("Elsewhere", c.Ics3u.Configuration.CourseName);
    }

    /// <summary>The same folder spelled another way (case) is the same folder (WorkingFolder.Comparer).</summary>
    [Fact]
    public void TheFolderIsMatchedAsTheSameFolder()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        var a = new AWindow(root);
        WriteSettings(root, "Old Name", [1]);
        Show(root.ToUpperInvariant(), null, null, null, a);
        if (OperatingSystem.IsWindows()) Assert.Equal("Old Name", a.Ics3u.Configuration.CourseName);
    }

    /// <summary>(8) A course the Undo took away is selected in no window. MUST FAIL with a selection of a removed course left as it was.</summary>
    [Fact]
    public void ACourseTakenAwayIsSelectedNowhere()
    {
        string root = WorkingFolderWith("wf", "New", [1]);
        var a = new AWindow(root) { Selection = new SidebarSelection.CourseItem("ICS3U") };
        var b = new AWindow(root) { Selection = new SidebarSelection.CourseItem("ICS3U") };
        Directory.Delete(Path.Combine(root, "courses", "ICS3U"), true);
        Show(root, null, null, b, a, b);
        Assert.Null(a.Selection);
        Assert.Null(b.Selection);
    }

    /// <summary>A section the Undo took away is selected nowhere; a selection of a section still there, or of a backup, stays.</summary>
    [Fact]
    public void ASectionTakenAwayIsSelectedNowhere()
    {
        string root = WorkingFolderWith("wf", "Course", [1, 2]);
        var a = new AWindow(root) { Selection = new SidebarSelection.SectionItem("ICS3U", 2) };
        var c = new AWindow(root) { Selection = new SidebarSelection.SectionItem("ICS3U", 1) };
        var d = new AWindow(root) { Selection = new SidebarSelection.BackupEntry("x") };
        var b = new AWindow(root);
        WriteSettings(root, "Course", [1]);
        Show(root, "ICS3U", null, b, a, b, c, d);
        Assert.Null(a.Selection);
        Assert.Equal(new SidebarSelection.SectionItem("ICS3U", 1), c.Selection);
        Assert.Equal(new SidebarSelection.BackupEntry("x"), d.Selection);
    }

    /// <summary>
    /// (Sweep 32, LOW 3) The chosen window is moved to another folder while
    /// the Undo runs: the first folder's other windows still show the result,
    /// and the moved window, on a folder the step is not in, is left alone.
    /// </summary>
    [Fact]
    public void TheChosenWindowMovedToAnotherFolderMidUndo()
    {
        string root = WorkingFolderWith("wf", "Saved Name", [1]);
        string other = WorkingFolderWith("other", "Elsewhere", [1]);
        var a = new AWindow(root);
        var b = new AWindow(root);
        WriteSettings(root, "Old Name", [1]);
        // The teacher pointed B at another folder before the Undo ended.
        b.WorkingFolder = other;
        b.Selection = null;
        Show(root, "ICS3U", null, b, a, b);
        Assert.Equal("Old Name", a.Ics3u.Configuration.CourseName);
        Assert.Equal(1, a.Told);
        Assert.Equal(0, b.ReadAgain);
        Assert.Equal(0, b.Told);
        Assert.Null(b.Selection);
    }

    /// <summary>
    /// A Settings step (Round 24): <c>FollowTheStore</c>, run on the Undo's
    /// own thread, gives each listener its notice on the thread it listened
    /// from (the review of Win-32, LOW). MUST FAIL with the notice raised
    /// on the Undo's thread.
    /// </summary>
    [Fact]
    public async Task TheSettingsNoticeReachesEachListenerOnItsOwnThread()
    {
        var settings = new AppSettings();
        var interfaceThread = new PostedOnly();
        var heard = new List<StopQuestion>();
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(interfaceThread);
        try { settings.StopQuestionSettingChanged += question => heard.Add(question); }
        finally { SynchronizationContext.SetSynchronizationContext(before); }

        await Task.Factory.StartNew(() => settings.FollowTheStore(nameof(AppSettings.AsksBeforeStoppingADeploy)),
                                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        Assert.Empty(heard);
        Assert.Equal(1, interfaceThread.Waiting);
        interfaceThread.RunWhatWasPosted();
        Assert.Equal(new[] { StopQuestion.Deploy }, heard);
    }

    /// <summary>A notice given on the listener's own thread is heard at once, as before.</summary>
    [Fact]
    public void ANoticeOnTheListenersOwnThreadIsHeardAtOnce()
    {
        var settings = new AppSettings();
        var heard = new List<StopQuestion>();
        settings.StopQuestionSettingChanged += question => heard.Add(question);
        settings.FollowTheStore(nameof(AppSettings.AsksBeforeStoppingAShare));
        Assert.Equal(new[] { StopQuestion.Share }, heard);
    }

    /// <summary>A thread that only keeps what is posted to it, until the test runs it.</summary>
    private sealed class PostedOnly : SynchronizationContext
    {
        private readonly List<(SendOrPostCallback Callback, object? State)> _posted = new();
        public int Waiting { get { lock (_posted) return _posted.Count; } }
        public override void Post(SendOrPostCallback d, object? state) { lock (_posted) _posted.Add((d, state)); }
        public override void Send(SendOrPostCallback d, object? state) => throw new InvalidOperationException("never sent");
        public void RunWhatWasPosted()
        {
            List<(SendOrPostCallback Callback, object? State)> now;
            lock (_posted) { now = _posted.ToList(); _posted.Clear(); }
            foreach (var (callback, state) in now) callback(state);
        }
    }

    // ---- The window's side -----------------------------------------------------------

    /// <summary>The window's ShowTheResult calls the one function with every window's model.</summary>
    [Fact]
    public void TheWindowShowsTheResultThroughTheOneFunction()
    {
        string edit = AppFile("MainWindow.EditMenu.cs");
        Assert.Contains("UndoResultShown.ShowTheResult(", edit);
        Assert.Contains("WorkspaceViewModel.WindowModels", edit);
        Assert.DoesNotContain("if (!WorkingFolder.Comparer.Equals(choice.WorkingFolder, shownFolder)) return;", edit);
    }

    /// <summary>
    /// E4's review, LOW 2 and LOW 1: the window listens for being told, its
    /// handler has the page on screen read again, and a window closed while
    /// its Undo ran still has the folder's other windows shown the result.
    /// </summary>
    [Fact]
    public void TheWindowListensAndItsPageReadsAgain()
    {
        string edit = AppFile("MainWindow.EditMenu.cs").Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("Workspace.UndoResultShownHere += ShowTheUndoResultHere;", edit);
        string told = TheWindowsToldHandler();
        Assert.Contains("settings.ShowTheSettingsReadAgain();", told);
        Assert.Contains("section.ShowTheUndoResult(course);", told);
        int closed = edit.IndexOf("        if (IsClosed)\n        {", edit.IndexOf("private async void ChooseEditItem(", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(closed >= 0, "the closed window's path is there");
        int end = edit.IndexOf("            return;\n        }", closed, StringComparison.Ordinal);
        Assert.Contains("UndoResultShown.ShowTheResult(", edit.Substring(closed, end - closed));
    }

    private static string AppFile(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", name));

    /// <summary>The body of the window's handler for being told an Undo's result was shown.</summary>
    private static string TheWindowsToldHandler()
    {
        string edit = AppFile("MainWindow.EditMenu.cs").Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = edit.IndexOf("private void ShowTheUndoResultHere(", StringComparison.Ordinal);
        Assert.True(start >= 0, "the window's handler is there");
        int end = edit.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start);
        return edit.Substring(start, end - start);
    }
}

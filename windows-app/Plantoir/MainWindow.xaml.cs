using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Plantoir.ViewModels;
using Plantoir.Views;
using Windows.Graphics;

namespace Plantoir;

public sealed partial class MainWindow : Window
{
    public WorkspaceViewModel Workspace { get; }

    /// <summary>When this window last came in front (<see cref="App.NextActivation"/>); 0 before it ever did (#899 Win-32).</summary>
    internal long InFrontAt { get; private set; }

    /// <summary>The sidebar pane, reachable from sibling views.</summary>
    public Views.SidebarPane SidebarPane => Sidebar;

    /// <summary>Detail area presenter.</summary>
    public ContentPresenter DetailPresenter => DetailHost;

    public MainWindow(string? folderPath, RememberedWindow? frame)
    {
        App.LogDiagnostic("MainWindow ctor: starting InitializeComponent");
        InitializeComponent();
        App.LogDiagnostic("MainWindow ctor: InitializeComponent done");
        StatusColour.WearItsSign(GettingReadyNotice);
        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch { }
        WindowTheme.Apply(this);   // the title bar follows dark/light mode
        App.LogDiagnostic("MainWindow ctor: creating WorkspaceViewModel");
        Workspace = new WorkspaceViewModel(App.Settings);
        App.LogDiagnostic("MainWindow ctor: WorkspaceViewModel created");

        // A remembered window restores exactly; a first run opens at a share of
        // the display's work area, not a fixed pixel count. AppWindow sizes are
        // raw pixels, so a fixed 1100×720 looks postage-stamp small on a 200%
        // display — a proportion of the work area is right at any scale. Clamped
        // so it never dwarfs a small screen or sprawls across a huge one.
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int defaultWidth = Math.Clamp((int)(workArea.Width * 0.62), 1000, 2000);
        int defaultHeight = Math.Clamp((int)(workArea.Height * 0.72), 680, 1400);
        int width = frame is { Width: > 200 } ? (int)frame.Width : defaultWidth;
        int height = frame is { Height: > 200 } ? (int)frame.Height : defaultHeight;
        // The minimum goes on BEFORE the first Resize, and the size is clamped
        // up to it (#542). Setting a minimum does not grow a window that is
        // already narrower, so the old order opened a first run at 1190 px on a
        // 1920 work area, 793 epx at 150%, under the 900 epx minimum: the
        // section title cut to "MP…" until the teacher touched the edge.
        //
        // The window is MOVED first, so the scale and the work area are read
        // from the display it will be sized for: a remembered frame to where it
        // was (kept in pixels, a frame from a 150% screen is narrower in epx on
        // a 225% one), a first run to the primary work area it is sized from
        // (WinUI may have created the window on another monitor), and centred
        // there after the Resize.
        //
        // A remembered frame is first put ON a display (#558): kept exactly
        // where it was when its title bar can still be grabbed on one, and
        // otherwise — its monitor unplugged, the resolution shrunk — fitted to
        // and centred on the nearest one (WindowFrameFit says why that rule).
        // Before #558 it opened wherever it was, off every screen: measured
        // 2026-10-22, a frame seeded at X = 5000 opened at (5009, 200) beside a
        // 1920 × 1008 work area, with a taskbar button and no window.
        bool remembered = frame is { X: > -10000, Y: > -10000 };
        bool refitted = false;
        RectInt32 nearestWorkArea = workArea;
        if (remembered)
        {
            var asRemembered = new WindowFrameFit.Frame((int)frame!.X, (int)frame.Y, width, height);
            // Never let putting the frame on a display stop the window opening:
            // the frame is only re-saved by a window that opened, so a throw
            // here would fail every later launch too. On any failure the
            // remembered frame is used as it is (the path before #558).
            WindowFrameFit.Frame fitted;
            try { fitted = OnADisplay(asRemembered, out nearestWorkArea); }
            catch (Exception ex)
            {
                App.LogDiagnostic($"MainWindow ctor: could not check the remembered frame against the displays ({ex.GetType().Name}: {ex.Message}); opening it as remembered");
                fitted = asRemembered;
                nearestWorkArea = workArea;
            }
            refitted = fitted != asRemembered;
            if (refitted)
                App.LogDiagnostic($"MainWindow ctor: remembered frame {asRemembered} is on no display; opening at {fitted}");
            width = fitted.Width;
            height = fitted.Height;
            AppWindow.Move(new PointInt32(fitted.X, fitted.Y));
        }
        else
        {
            AppWindow.Move(new PointInt32(workArea.X, workArea.Y));
        }
        var (minWidth, minHeight) = ApplyMinimumSize(ScaleOfDisplay());
        width = Math.Max(width, minWidth);
        height = Math.Max(height, minHeight);
        AppWindow.Resize(new SizeInt32(width, height));
        if (!remembered)   // First run: sit centred on the work area rather than at (0,0).
            AppWindow.Move(new PointInt32(
                workArea.X + (workArea.Width - width) / 2,
                workArea.Y + (workArea.Height - height) / 2));
        else if (refitted)   // Centred again at the size the minimum may have grown it to.
        {
            var centred = WindowFrameFit.Centred(width, height,
                new WindowFrameFit.Frame(nearestWorkArea.X, nearestWorkArea.Y, nearestWorkArea.Width, nearestWorkArea.Height));
            AppWindow.Move(new PointInt32(centred.X, centred.Y));
        }
        // Once the content has a XamlRoot, and whenever its scale changes (a
        // monitor move, a display-scale change), the minimum is re-applied AND
        // a window left below it is grown to it, since the minimum alone does
        // not grow one. That path and the move between monitors are held by
        // reading the code (the UiFacts run on one display at one scale); the
        // geometry of putting a remembered frame on a display is held by
        // WindowFrameFitTests, and its use here by WindowOnScreenUiTests.
        bool watchingScale = false;
        if (Content is FrameworkElement rootElement)
            rootElement.Loaded += (_, _) =>
            {
                // #1084: the report offered after a crash or End task, once this first window is up.
                OfferTheReportWhenFree();
                if (watchingScale || Content?.XamlRoot is not { } xamlRoot) return;
                watchingScale = true;
                EnforceMinimumSize(xamlRoot.RasterizationScale);
                double applied = xamlRoot.RasterizationScale;
                xamlRoot.Changed += (root, _) =>
                {
                    if (root.RasterizationScale == applied) return;
                    applied = root.RasterizationScale;
                    EnforceMinimumSize(applied);
                };
            };

        // Title-bar and Alt-Tab icon. The exe's ApplicationIcon covers
        // Explorer and pinned taskbar buttons; a live window wants its own.
        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Plantoir.ico")); }
        catch { /* a missing icon must never stop the window */ }

        // Quitting asks first when work is under way (#231, the mac's #220/#232).
        // Quitting here is closing the LAST window. Never when Windows itself
        // is ending the session: SessionEnding hears WM_QUERYENDSESSION first.
        Services.SessionEnding.Watch(WinRT.Interop.WindowNative.GetWindowHandle(this));
        Services.DriveChanges.Watch(WinRT.Interop.WindowNative.GetWindowHandle(this));
        AppWindow.Closing += AskBeforeQuittingThroughWork;

        Picker.Attach(this);
        Sidebar.Attach(this);
        BuildMenuBar();   // MainWindow.Menus.cs (#488)
        AttachTheTips();   // MainWindow.Tips.cs (#851)

        Activated += (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
            {
                InFrontAt = App.NextActivation();
                Workspace.NoteBecameKey();
                WorkingFolderDrive.LookAt(Workspace.WorkspacePath);   // #1068
                MaterialsHolds.LookAtAll(Workspace.Courses, Workspace.ArchivedItems);   // #1257
                _ = LookAtTheArchivesMaterials(again: true);
                // Subscribed before any SectionDetailView exists, so this runs
                // before that view's own OnWindowActivated on the SAME
                // activation — a scheduled deploy that finished overnight is
                // reflected in the " — Edited" marker the first time the
                // teacher looks, not one activation later. See
                // ScheduledDeployCompletion and documentation/05-build-pipeline.md, "A
                // scheduled deploy needs its own path to the same record".
                _ = System.Threading.Tasks.Task.Run(ScheduledDeployCompletion.ConsumePending);
                // The sidebar's own clock badge (SidebarRow.ScheduledDeploy)
                // comes from Task Scheduler, not from anything stored of ours:
                // a deploy scheduled through the assistant, or taken away in
                // Task Scheduler, shows once the list is read again, off this
                // thread (ScheduledListChanged below).
                TaskScheduling.ReadInTheBackground();
                if (Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();
                RefreshPathBar();   // the same folder: its crumbs are looked at again
                ApplyMenuEnablement();
                // #1152: what another program holds, for anything its watch
                // could not see; the page and the menus are drawn again after.
                Plantoir.Core.Assist.LeaseWatcher.LookAgain();
                // Before Windows 10 2004 nothing says that Animation effects
                // changed: the rings are looked at as the teacher comes back (#1089).
                Sidebar.RefreshRings();
                // #734: a build this window did not watch — the MCP server's, a
                // terminal's, a scheduled run's — may have rewritten a section's
                // Problems record. Activated fires often (focus moving between
                // this window and a dialog of its own fires it again), so it is
                // read at most every few seconds, and off this thread.
                ReadTheProblems(throttled: true);
                // #736: whether Claude and Codex are on this PC, for the
                // Problems tab's Fix with… buttons — asked here and at launch,
                // off this thread, never while the tab draws.
                _ = System.Threading.Tasks.Task.Run(OutsideAssistantPresence.Refresh);
            }
        };
        _ = System.Threading.Tasks.Task.Run(OutsideAssistantPresence.Refresh);
        // Covers app launch itself, in case the window's first Activated
        // fires before this runs (or does not fire at all on some launch
        // paths) — cheap and idempotent when there is nothing pending.
        _ = System.Threading.Tasks.Task.Run(ScheduledDeployCompletion.ConsumePending);
        // A teacher who dismisses a stopped publish's notice inside a section
        // has finished with it, and the warning beside that section in the tree
        // has to go at the same moment. Without this the badge stayed up until
        // the next Refresh() — which is the Activated handler above, so it
        // cleared when they alt-tabbed away and back, and not before: the
        // section open, the notice gone, and the sidebar still saying it needs
        // attention.
        //
        // UNSUBSCRIBED on close, and that is not tidiness: the event is static,
        // so a subscription left behind roots this window and its whole visual
        // tree for the life of the process, and every window ever opened would
        // answer.
        void OutcomeDismissed(string course, int section)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!IsClosed && Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();
            });
        }
        Views.SectionDetailView.SectionOutcomeDismissed += OutcomeDismissed;

        // A scheduled run finished while this window was open and in front
        // (#218): the one app-wide watch says a record changed, and the band
        // and the badge are re-read together, on this window's own thread.
        // A burst of events (create, then size) is one refresh, not three.
        bool refreshQueued = false;
        void ScheduledRecordsChanged()
        {
            if (IsClosed || refreshQueued) return;
            refreshQueued = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                refreshQueued = false;
                if (IsClosed || Workspace.State != WorkspaceState.Ready) return;
                Sidebar.Refresh();
                if (DetailHost.Content is Views.SectionDetailView detail) detail.ShowHowTheScheduledPublishTurnedOut();
                ReadTheProblems(throttled: false);   // #734: the run built, so its record moved
            });
        }
        Plantoir.Core.Assist.ScheduledPublishWatcher.RecordsChanged += ScheduledRecordsChanged;

        // Windows' list of scheduled deploys came back different (#1164): the
        // clocks, the rows' menus and the menu bar are drawn from it again.
        void ScheduledListChanged()
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() => { if (!IsClosed && Workspace.State == WorkspaceState.Ready) Sidebar.Refresh(); });
        }
        TaskScheduling.ListChanged += ScheduledListChanged;

        // #734: a section's Problems record. Its sidebar marker follows the
        // store, which says when it read something new; a run in this app that
        // printed PLANTOIR_PROBLEMS: has the course read again for this
        // window's folder. Static events, so let go on close.
        void ProblemsChanged(string folder, string course)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() => { if (!IsClosed) Sidebar.RefreshProblemMarkers(); });
        }
        void ProblemsMarkerArrived(SectionProblemsMarker marker)
        {
            if (IsClosed || Workspace.WorkspacePath is not { } folder) return;
            if (Workspace.Courses.FirstOrDefault(c => c.Code.Equals(marker.Course, StringComparison.OrdinalIgnoreCase)) is not { } course) return;
            _ = SectionProblems.ReloadAsync(folder, course.Code, course.SectionNumbers.ToList());
        }
        SectionProblems.Changed += ProblemsChanged;
        // #1222: pages were published or hidden here, by a sheet or the
        // assistant, on its own thread: a link on a page now hidden is no
        // problem, so the course's records are read again without a build.
        void ProblemPagesChanged(string folder, string code)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (IsClosed || Workspace.WorkspacePath is not { } shown || !WorkingFolder.IsTheSame(folder, shown)) return;
                if (Workspace.Courses.FirstOrDefault(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) is { } course)
                    _ = SectionProblems.ReloadAsync(shown, course.Code, course.SectionNumbers.ToList());
            });
        }
        SectionProblems.PagesChanged += ProblemPagesChanged;
        // #991: the links checklist's marker, the same way, for the section's line.
        void LinksMarkerArrived(Plantoir.Core.Assist.LinksChecklistMarker marker)
        {
            if (IsClosed || Workspace.WorkspacePath is not { } folder) return;
            if (Workspace.Courses.FirstOrDefault(c => c.Code.Equals(marker.Course, StringComparison.OrdinalIgnoreCase)) is { } course)
                SectionProblems.ReloadTheHiddenPages(folder, course, marker.Section);
        }
        SectionProblems.MarkerArrived += ProblemsMarkerArrived;
        SectionProblems.LinksMarkerArrived += LinksMarkerArrived;

        // #473: the folder's copy of the tools started or ended — on the
        // copy's own thread, so carried to this window's. Static like the two
        // above, and let go of on close for the same reason.
        void ReadinessChanged(string folder)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() => { if (!IsClosed) RefreshReadiness(); });
        }
        ToolchainReadiness.Changed += ReadinessChanged;
        AttachGuidance();   // #496: MainWindow.Guidance.cs

        // Ruling 225.5 (#1068): a drive coming or going has the folder's own
        // looked at, off this thread; news greys or ungreys what needs the
        // folder: the menus, the sidebar's + and −, and the page of a backup,
        // an archive or a folder with no course. The section's page and Course
        // Settings listen for themselves. Static, so let go on close.
        void LookAtTheFoldersDrive()
        {
            if (IsClosed) return;
            WorkingFolderDrive.LookAt(Workspace.WorkspacePath);
            MaterialsHolds.LookAtAll(Workspace.Courses, Workspace.ArchivedItems);   // #1257: a course's materials may be on the drive
        }
        bool folderWasAway = false;
        void FolderDriveLookedAt()
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (IsClosed) return;
                bool isAway = WorkingFolderDrive.IsAway(Workspace.WorkspacePath);
                if (isAway == folderWasAway) return;   // another window's folder, or a first look that found nothing wrong
                folderWasAway = isAway;
                if (!isAway) Workspace.ReadTheFolderIfOwed();
                JudgeTheEditMenuAgain();
                RefreshReadiness();   // + and the menus, − with them
                if (DetailHost.Content is ReferenceSummaryView reference) reference.ShowWhetherTheFolderIsThere();
                Picker.ShowWhetherTheFolderIsThere();   // Set Up This Folder
                if (Workspace.Selection is SidebarSelection.BackupEntry or SidebarSelection.ArchivedEntry or SidebarSelection.ArchivedGroup
                    || (Workspace.Selection is null && Workspace.Courses.Count == 0)) ShowDetailForSelection();
            });
        }
        Services.DriveChanges.Changed += LookAtTheFoldersDrive;
        WorkingFolderDrive.Looks.Changed += FolderDriveLookedAt;
        AttachTheModifier();   // #514: MainWindow.Modifier.cs

        // #489: a menu change or the assistant's work on a section greys the
        // Section menu's functions in every window. Static, so let go on close.
        // Several at once are one redraw (#1152).
        var menuRedraw = new RedrawOnce(work => DispatcherQueue.TryEnqueue(() => work()),
                                        () => { if (!IsClosed) ApplyMenuEnablement(); });
        void ActivityChanged()
        {
            if (!IsClosed) menuRedraw.Ask();
        }
        SectionMenuActivity.Changed += ActivityChanged;
        AssistActivity.Changed += ActivityChanged;
        // #899 W8b-19b1: a Rename folder's claim beginning, swapping or ending
        // greys or ungreys what it holds, in every window; #1067 B: and so
        // does a deploy from this app beginning or ending; #1076: and a
        // preview, or this app's assistant holding the course, starting or ending.
        CourseActivity.FolderRenameChanged += ActivityChanged;
        CourseActivity.PublishChanged += ActivityChanged;
        CourseActivity.PreviewChanged += ActivityChanged;
        CourseActivity.AssistChanged += ActivityChanged;
        // #1152: and another program's deploy, build or conversation.
        Plantoir.Core.Assist.LeaseWatcher.Changed += ActivityChanged;
        // #949 E2b: and an Undo or Redo of this copy beginning or ending.
        CourseActivity.UndoHoldsChanged += ActivityChanged;
        // #899 W8b-19b2b: and the backup or archived pane's Restore… is drawn
        // again, greyed or not, as Restore…'s question does (ShowBackupPane).
        void RestorePaneChanged()
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!IsClosed && RestorePaneIsStale()) ShowDetailForSelection();
            });
        }
        CourseActivity.FolderRenameChanged += RestorePaneChanged;
        // #1162: the archived pane's Restore waits for a preview, a deploy, a session and an Undo too.
        CourseActivity.PublishChanged += RestorePaneChanged;
        CourseActivity.PreviewChanged += RestorePaneChanged;
        CourseActivity.AssistChanged += RestorePaneChanged;
        CourseActivity.UndoHoldsChanged += RestorePaneChanged;
        Plantoir.Core.Assist.LeaseWatcher.Changed += RestorePaneChanged;
        // #899 W8b-19b3: and each course row's spinner shows or goes.
        void RowWorkChanged()
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() => { if (!IsClosed) Sidebar.RefreshWorkUnderWay(); });
        }
        CourseActivity.FolderRenameChanged += RowWorkChanged;
        // 873-9d1: a copy of a course begun or ended in any window of this process (Back Up Now, a restore's
        // archive) greys or ungreys what reads the copy mark, redraws a stale Restore… pane, and sets the rows'
        // "Saving a copy" spinners, in every window, as a Rename folder's claim does.
        SidebarPane.CopyMarkChanged += ActivityChanged;
        SidebarPane.CopyMarkChanged += RestorePaneChanged;
        // #1257: what the last look found of a course's materials greys what would copy them, here and on the two pages.
        MaterialsHolds.Looks.Changed += ActivityChanged;
        MaterialsHolds.Looks.Changed += RestorePaneChanged;
        MaterialsHolds.ReferenceArchives.Changed += ActivityChanged;
        MaterialsHolds.ReferenceArchives.Changed += RestorePaneChanged;
        SidebarPane.CopyMarkChanged += RowWorkChanged;
        // #1087: a course's plans may still be open, or have been seen closed.
        Plantoir.Core.Models.PlanShareWatcher.Shared.Changed += RowWorkChanged;
        // #1089: and each section row's one mark is worked out again when a
        // deploy, a preview or its build begins or ends, in this copy or in
        // another program, and when a deploy has been seen in any window.
        var rowMarksRedraw = new RedrawOnce(work => DispatcherQueue.TryEnqueue(() => work()),
                                            () => { if (!IsClosed) Sidebar.RefreshRowMarks(); });
        void RowMarksChanged()
        {
            if (!IsClosed) rowMarksRedraw.Ask();
        }
        CourseActivity.PublishChanged += RowMarksChanged;
        CourseActivity.PreviewChanged += RowMarksChanged;
        CourseActivity.UndoHoldsChanged += RowMarksChanged;
        Plantoir.Core.Assist.LeaseWatcher.Changed += RowMarksChanged;
        SectionVisits.Shared.Changed += RowMarksChanged;
        // The notice is Windows 10 2004's; before it (1809 is the oldest), a ring follows the setting when this window is next activated.
        void AnimationsChanged(Windows.UI.ViewManagement.UISettings sender, Windows.UI.ViewManagement.UISettingsAnimationsEnabledChangedEventArgs args)
        {
            if (!IsClosed) DispatcherQueue.TryEnqueue(() => { if (!IsClosed) Sidebar.RefreshRings(); });
        }
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) SidebarRow.WindowsSettings.AnimationsEnabledChanged += AnimationsChanged;
        // #827: the groups on the reference shelf changed, here or in another
        // window: the shelf, the Course menu and a reference course's summary
        // are drawn again in every window on the folder.
        void ShelfChanged(string coursesDirectory)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (IsClosed || Workspace.WorkspacePath is null || !WorkingFolder.Comparer.Equals(Workspace.CoursesDirectory(), coursesDirectory)) return;
                Sidebar.Refresh();
                if (DetailHost.Content is ReferenceSummaryView summary && Workspace.Courses.FirstOrDefault(c => c.Code == summary.CourseCode) is { } shown)
                    DetailHost.Content = new ReferenceSummaryView(this, shown);
            });
        }
        ReferenceShelfStore.Changed += ShelfChanged;

        Closed += (_, _) =>
        {
            IsClosed = true;
            // Let go EXPLICITLY (#728 implementation review): the section
            // view's Unloaded is what lets go of the section's shared deploy
            // run and hands on a question it has up, and nothing measured that
            // WinUI raises it when a Window closes. Called on the view rather
            // than by emptying the pane (`DetailHost.Content = null`), so the
            // closing window's visual tree is not changed under it. A deploy
            // started here runs on regardless — it is its run's, held by its
            // own task — and the quit question was asked before Closed.
            try { (DetailHost.Content as SectionDetailView)?.LetGoAsTheWindowCloses(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: the section view could not let go: {ex.Message}"); }
            // A deploy waiting for an answer here is cancelled (#1068), before Plantoir quits with its last window.
            AnswerTheDeployThatWaitsAsTheWindowCloses();
            // Every dialog still waiting its turn here goes with the window (#1022),
            // after a script's question was handed on above.
            try
            {
                DialogGate.EmptyTheLine(_dialogRoot);
                if (_dialogRoot is not null) Views.PlanShareDialog.ComeBack(_dialogRoot);   // one that had given way ends
            }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: the dialogs waiting could not let go: {ex.Message}"); }
            // Course Settings the same way (#899 W8b-19b review 1, MEDIUM 1):
            // its static notices would otherwise root this closed window.
            try { (DetailHost.Content as CourseSettingsView)?.HaltTheRenameStillPlanningAsTheWindowCloses(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: Course Settings could not halt its rename: {ex.Message}"); }
            try { (DetailHost.Content as CourseSettingsView)?.LetGo(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: Course Settings could not let go: {ex.Message}"); }
            // Then whatever this window still holds (#928 review 2, L10): a
            // row a replaced view left behind, whose Unloaded never ran, would
            // otherwise outlive its window and refuse every other window's
            // preview of that section until relaunch.
            // #1067 B: and any right-click menu still open, which listens to
            // the rename and deploy notices.
            try { Sidebar.LetGoOfOpenMenusAsTheWindowCloses(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: an open menu could not let go: {ex.Message}"); }
            // #823: a zip opened for an import goes with the window that was reading it.
            try { Sidebar.LetGoOfTheZipAsTheWindowCloses(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: an opened zip could not be removed: {ex.Message}"); }
            // #1008: with the window goes the only Cancel its wait for Obsidian has.
            try { Sidebar.CancelTheObsidianWaitAsTheWindowCloses(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: the wait for Obsidian could not be cancelled: {ex.Message}"); }
            try { LetGoOfThePreviewsThisWindowStillHolds(); }
            catch (Exception ex) { App.LogDiagnostic($"MainWindow.Closed: a preview lease could not be let go: {ex.Message}"); }
            SectionMenuActivity.Changed -= ActivityChanged;
            AssistActivity.Changed -= ActivityChanged;
            CourseActivity.FolderRenameChanged -= ActivityChanged;
            CourseActivity.PublishChanged -= ActivityChanged;
            CourseActivity.PreviewChanged -= ActivityChanged;
            CourseActivity.AssistChanged -= ActivityChanged;
            Plantoir.Core.Assist.LeaseWatcher.Changed -= ActivityChanged;
            _leaseWatch?.Dispose();
            _leaseWatch = null;
            CourseActivity.UndoHoldsChanged -= ActivityChanged;
            CourseActivity.FolderRenameChanged -= RestorePaneChanged;
            CourseActivity.PublishChanged -= RestorePaneChanged;
            CourseActivity.PreviewChanged -= RestorePaneChanged;
            CourseActivity.AssistChanged -= RestorePaneChanged;
            CourseActivity.UndoHoldsChanged -= RestorePaneChanged;
            Plantoir.Core.Assist.LeaseWatcher.Changed -= RestorePaneChanged;
            CourseActivity.FolderRenameChanged -= RowWorkChanged;
            SidebarPane.CopyMarkChanged -= ActivityChanged;
            SidebarPane.CopyMarkChanged -= RestorePaneChanged;
            _archivedLine.Stop();
            MaterialsHolds.Looks.Changed -= ActivityChanged;
            MaterialsHolds.Looks.Changed -= RestorePaneChanged;
            MaterialsHolds.ReferenceArchives.Changed -= ActivityChanged;
            MaterialsHolds.ReferenceArchives.Changed -= RestorePaneChanged;
            SidebarPane.CopyMarkChanged -= RowWorkChanged;
            Plantoir.Core.Models.PlanShareWatcher.Shared.Changed -= RowWorkChanged;
            CourseActivity.PublishChanged -= RowMarksChanged;
            CourseActivity.PreviewChanged -= RowMarksChanged;
            CourseActivity.UndoHoldsChanged -= RowMarksChanged;
            Plantoir.Core.Assist.LeaseWatcher.Changed -= RowMarksChanged;
            SectionVisits.Shared.Changed -= RowMarksChanged;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) SidebarRow.WindowsSettings.AnimationsEnabledChanged -= AnimationsChanged;
            ReferenceShelfStore.Changed -= ShelfChanged;
            DropVerbs();   // this window's menu server stops; its undo list goes with it (#489)
            ToolchainReadiness.Changed -= ReadinessChanged;
            Services.DriveChanges.Changed -= LookAtTheFoldersDrive;
            WorkingFolderDrive.Looks.Changed -= FolderDriveLookedAt;
            Views.SectionDetailView.SectionOutcomeDismissed -= OutcomeDismissed;
            // The event is static: a subscription left behind would root this window.
            Plantoir.Core.Assist.ScheduledPublishWatcher.RecordsChanged -= ScheduledRecordsChanged;
            TaskScheduling.ListChanged -= ScheduledListChanged;   // static too (#1164)
            SectionProblems.Changed -= ProblemsChanged;
            SectionProblems.PagesChanged -= ProblemPagesChanged;
            SectionProblems.MarkerArrived -= ProblemsMarkerArrived;
            SectionProblems.LinksMarkerArrived -= LinksMarkerArrived;
            OpenRecentList.Changed -= OpenRecentChanged;   // static too (#488)
            OutsideAssistantPresence.Changed -= AssistantPresenceChanged;   // static too (#990)
            StopWatchingForStoppedShares();
            Workspace.UnregisterWindow();
        };

        // The menu bar tracks whichever section window or Course Settings is
        // shown — one callback registered once, rather than a refresh call
        // threaded through every place DetailHost.Content is assigned.
        DetailHost.RegisterPropertyChangedCallback(ContentPresenter.ContentProperty, (_, _) => TrackDetailForMenus());

        // Restore…'s question greys every Restore… from the press until the
        // answer (#911), and a one-section restore's zip greys them again
        // while it runs: the menu bar, and the backup pane's button, which is
        // drawn again with the button greyed or not (keyboard focus carried
        // across, ShowBackupPane).
        Sidebar.RestoreAvailabilityChanged += (_, _) =>
        {
            if (IsClosed) return;
            if (Workspace.Selection is SidebarSelection.BackupEntry) ShowDetailForSelection();
            ApplyMenuEnablement();
        };

        Workspace.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(WorkspaceViewModel.State)
                or nameof(WorkspaceViewModel.WorkspacePath)
                or nameof(WorkspaceViewModel.WorkspaceProblem)) ApplyState();
            // Another folder: the old folder's menu server, and its undo list, go (#489).
            if (args.PropertyName is nameof(WorkspaceViewModel.WorkspacePath)
                && _verbs is not null && !WorkingFolder.IsTheSame(_verbsFolder, Workspace.WorkspacePath)) DropVerbs();
            if (args.PropertyName is nameof(WorkspaceViewModel.WorkspacePath)) WatchTheLeases();
            if (args.PropertyName is nameof(WorkspaceViewModel.WorkspacePath))
            {
                FolderDriveLookedAt();    // what is known of the new folder's drive already
                LookAtTheFoldersDrive();
            }
            if (args.PropertyName is nameof(WorkspaceViewModel.Selection)
                or nameof(WorkspaceViewModel.Courses)) { ShowDetailForSelection(); ShowTitle(); ApplyMenuEnablement(); }
            // #734: the folder's courses loaded (or changed): read their records.
            if (args.PropertyName is nameof(WorkspaceViewModel.Courses)) ReadTheProblems(throttled: false);
            // A folder opened, or read again: what is scheduled in it (#1164).
            if (args.PropertyName is nameof(WorkspaceViewModel.Courses)) TaskScheduling.ReadInTheBackground();
            // #992: and look for shares of unit plans still to be put back.
            if (args.PropertyName is nameof(WorkspaceViewModel.Courses)) WatchForStoppedShares();
            // The selection is part of the window's memory (row 99).
            if (args.PropertyName is nameof(WorkspaceViewModel.Selection)) App.RememberOpenWindows();
        };

        // Decide the folder BEFORE first paint so the picker never flashes.
        // The sidebar memory seeds first, so the very first Refresh builds
        // the tree the way this window left it (row 99).
        Workspace.ExpandedCourseCodes = WindowMemoryCodec.ParseExpandedCourses(frame?.ExpandedCourses);
        Workspace.IsShowingArchived = frame?.ShowsArchived ?? false;
        Workspace.IsShowingBackups = frame?.ShowsBackups ?? false;
        if (folderPath is not null)
        {
            // Reopened, or the picker with one sentence saying why not (#320).
            bool windowsOwn = frame is not null;
            if (LastWorkingFolder.WhyItCannotBeReopened(folderPath) is { } reason)
            {
                Workspace.NoteNotReopened(reason, folderPath, windowsOwn);
            }
            else
            {
                App.LogDiagnostic($"MainWindow ctor: AdoptRestoredPath('{folderPath}') starting");
                Workspace.AdoptRestoredPath(folderPath, windowsOwn);
                App.LogDiagnostic("MainWindow ctor: AdoptRestoredPath done");
                ShowSyncNoticeIfNeeded();
            }
        }
        App.LogDiagnostic("MainWindow ctor: ApplyState starting");
        ApplyState();
        App.LogDiagnostic("MainWindow ctor: ApplyState done; RestoreRememberedSelection starting");
        RestoreRememberedSelection(frame?.Selection);
        App.LogDiagnostic("MainWindow ctor: RestoreRememberedSelection done; RunAutomationHooks starting");
        RunAutomationHooks();
        WatchForStoppedShares();
        // The window is shown by App.OpenWindow the moment this returns, so
        // the banner's one-second delay counts from here (#473).
        _shownAt = DateTime.UtcNow;
        RefreshReadiness();
        App.LogDiagnostic($"MainWindow ctor: complete (tools copy {ToolchainReadiness.StateOf(Workspace.WorkspacePath)})");
    }

    // ---- Shares of unit plans still to be put back (#992) --------------------

    /// <summary>The watch over this window's folder, until the folder or its courses change or the window closes.</summary>
    private System.Threading.CancellationTokenSource? _stoppedSharesWatch;

    /// <summary>What that watch is for: the folder and the codes of its courses.</summary>
    private string _stoppedSharesWatched = "";

    /// <summary>
    /// Goes through the folder's courses now and every three minutes for a
    /// share that was stopped part way (<c>stopPutsBack.laterTries</c>), and
    /// begins afresh only when the folder, or which courses it has, changes: a
    /// reload that finds the same ones is not another opening (the mac's
    /// <c>PlanShareWatchedFolder</c>).
    /// </summary>
    private void WatchForStoppedShares()
    {
        string? folder = Workspace.WorkspacePath;
        string watched = folder is null || Workspace.Courses.Count == 0
            ? "" : string.Join("\n", Workspace.Courses.Select(course => course.Code).Prepend(folder));
        if (watched == _stoppedSharesWatched || IsClosed) return;
        StopWatchingForStoppedShares();
        _stoppedSharesWatched = watched;
        if (watched.Length == 0) return;
        var watch = new System.Threading.CancellationTokenSource();
        _stoppedSharesWatch = watch;
        _ = WatchForStoppedShares(folder!, watch.Token);
    }

    private async Task WatchForStoppedShares(string folder, System.Threading.CancellationToken closed)
    {
        try
        {
            // The launcher runs from the folder's copy of the tools, which can
            // still be on its way: this joins that copy, as the folder's own
            // opening began it.
            await ToolchainReadiness.Ensure(folder, BundledToolchain.Root);
            await Plantoir.Core.Scripting.PlanShareLaterTries.Shared.Watch(
                folder, () => Workspace.Courses, () => Workspace.Settings.CloudflareAccountId, closed,
                look: courses => Plantoir.Core.Models.PlanShareWatcher.Shared.Round(
                    folder, courses, new Plantoir.Core.Models.PlanAddressAskingOverHttps(Workspace.Settings.CloudflareAccountId), closed),
                wentWrong: problem => App.LogDiagnostic($"a later try or look at a share of unit plans went wrong: {problem}"));
        }
        catch (Exception ex) { App.LogDiagnostic($"the watch for stopped shares ended: {ex.Message}"); }
    }

    private void StopWatchingForStoppedShares()
    {
        _stoppedSharesWatched = "";
        _stoppedSharesWatch?.Cancel();
        _stoppedSharesWatch?.Dispose();
        _stoppedSharesWatch = null;
    }

    // ---- Getting the folder ready (#473) -----------------------------------

    /// <summary>When the window was about to be shown; the banner's delay counts from it.</summary>
    private DateTime? _shownAt;

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _bannerTimer;

    /// <summary>The folder whose opening last had the token store asked (#1129).</summary>
    private string? _tokensReadIn;

    /// <summary>
    /// The window's half of #473: the banner, the readiness status UI
    /// Automation reads, and the New Course entry point, all from
    /// <see cref="ToolchainReadiness"/> for the folder on screen. Called on
    /// this window's thread whenever the copy starts or ends, the folder
    /// changes, or the banner's delay runs out. Preview and Deploy follow it
    /// in <c>SectionDetailView.RefreshChrome</c>.
    /// </summary>
    private void RefreshReadiness()
    {
        var state = ToolchainReadiness.StateOf(Workspace.WorkspacePath);
        AutomationProperties.SetItemStatus(AppMenuBar, ToolchainReadiness.AutomationStatus(state));

        bool pastTheDelay = _shownAt is { } shown && DateTime.UtcNow - shown >= ToolchainReadiness.BannerDelay;
        // A close held open for a copy says so whichever folder is copying
        // (the batch 4 review's M2): the copy waited for may be another
        // window's folder, and this one would otherwise show nothing.
        var banner = _waitingForCopies ? ToolchainReadiness.BannerWhileClosing(state)
                                       : ToolchainReadiness.BannerFor(state, pastTheDelay);
        GettingReadyNotice.Title = banner.Title ?? "";
        GettingReadyNotice.Message = banner.Message ?? "";
        GettingReadyNotice.Severity = banner.IsError ? InfoBarSeverity.Error : InfoBarSeverity.Informational;
        GettingReadyNotice.IsOpen = banner.IsOpen;

        // The token store is asked once as a folder opens, when its tools are
        // ready, off this thread (#1129); a deploy asks again.
        if (Workspace.WorkspacePath is { } opened && ToolchainReadiness.Refusal(opened) is null
            && !string.Equals(opened, _tokensReadIn, StringComparison.OrdinalIgnoreCase))
        {
            _tokensReadIn = opened;
            _ = Task.Run(() => DeployTokenStates.Shared.ReadAsync(opened));
        }

        // Still copying, and the delay not yet run out: look again when it has.
        if (state == ToolchainReadiness.State.Copying && !pastTheDelay && _shownAt is { } since)
        {
            _bannerTimer ??= DispatcherQueue.CreateTimer();   // timed: the ruled delay before the getting-ready banner shows
            _bannerTimer.IsRepeating = false;
            _bannerTimer.Interval = ToolchainReadiness.BannerDelay - (DateTime.UtcNow - since) + TimeSpan.FromMilliseconds(50);
            _bannerTimer.Tick -= BannerDelayRanOut;
            _bannerTimer.Tick += BannerDelayRanOut;
            _bannerTimer.Start();
        }

        Sidebar.ShowWhetherCoursesCanBeAdded(ToolchainReadiness.Refusal(Workspace.WorkspacePath));
        ApplyMenuEnablement();   // New Course… waits for the copy too (subjectMenus.folderGettingReady)
        RefreshGuidance();       // #496: the folder on screen may have changed
    }

    private void BannerDelayRanOut(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (!IsClosed) RefreshReadiness();
    }


    /// <summary>
    /// Test hooks: "--auto-select CODE N" selects a section on launch;
    /// "--auto-preview" additionally presses Preview — the same code path
    /// as the button, so smoke tests exercise the real flow.
    /// </summary>
    private void RunAutomationHooks()
    {
        string[] args = Environment.GetCommandLineArgs();

        // --auto-course CODE : open a course's settings.  --auto-wizard : the
        // New Course dialog.  --auto-addsection CODE : the Add Section dialog.
        int courseIndex = Array.IndexOf(args, "--auto-course");
        if (courseIndex >= 0 && courseIndex + 1 < args.Length)
        {
            string courseCode = args[courseIndex + 1];
            DispatcherQueue.TryEnqueue(async () =>
            {
                await WindowIsUpAsync();
                if (!await FolderIsReadyForAutomation()) return;
                Workspace.Selection = new SidebarSelection.CourseItem(courseCode);
            });
            return;
        }
        if (args.Contains("--auto-wizard"))
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                await WindowIsUpAsync();
                if (!await FolderIsReadyForAutomation()) return;
                await Sidebar.OpenNewCourseWizard();
            });
            return;
        }
        int createIndex = Array.IndexOf(args, "--auto-createcourse");
        if (createIndex >= 0 && createIndex + 1 < args.Length)
        {
            string createCode = args[createIndex + 1];
            string? createSections = createIndex + 2 < args.Length && !args[createIndex + 2].StartsWith("--")
                ? args[createIndex + 2] : null;
            DispatcherQueue.TryEnqueue(async () =>
            {
                await WindowIsUpAsync();
                if (!await FolderIsReadyForAutomation()) return;
                await Sidebar.OpenNewCourseWizard(createCode, createSections);
            });
            return;
        }
        int addIndex = Array.IndexOf(args, "--auto-addsection");
        if (addIndex >= 0 && addIndex + 1 < args.Length)
        {
            string addCode = args[addIndex + 1];
            DispatcherQueue.TryEnqueue(async () =>
            {
                await WindowIsUpAsync();
                if (!await FolderIsReadyForAutomation()) return;
                if (Workspace.Courses.FirstOrDefault(c => c.Code == addCode) is { } course)
                    await Sidebar.OpenAddSectionDialog(course);
            });
            return;
        }

        int index = Array.IndexOf(args, "--auto-select");
        if (index < 0) index = Array.IndexOf(args, "--auto-preview");
        if (index < 0) index = Array.IndexOf(args, "--auto-deploy");
        if (index < 0 || index + 2 >= args.Length) return;
        string code = args[index + 1];
        if (!int.TryParse(args[index + 2], out int section)) return;
        bool preview = args.Contains("--auto-preview");
        bool deploy = args.Contains("--auto-deploy");
        DispatcherQueue.TryEnqueue(async () =>
        {
            await WindowIsUpAsync();
            if (!await FolderIsReadyForAutomation()) return;
            Workspace.Selection = new SidebarSelection.SectionItem(code, section);
            if (DetailHost.Content is not SectionDetailView detail) return;
            if (preview) detail.StartPreviewForAutomation();
            else if (deploy) detail.StartDeployForAutomation();
            // Open before the run is shown or after it: the panel draws what it is given (#1126).
            if (args.Contains("--details")) detail.ShowDetailsForAutomation();
        });
    }

    /// <summary>
    /// For the automation hooks above (#1126): completes when this window's
    /// content is on screen, so a dialog has somewhere to be shown.
    /// </summary>
    private Task WindowIsUpAsync()
    {
        if (Content is not FrameworkElement root || root.IsLoaded) return Task.CompletedTask;
        var isUp = new TaskCompletionSource();
        void Loaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= Loaded;
            isUp.TrySetResult();
        }
        root.Loaded += Loaded;
        return isUp.Task;
    }

    /// <summary>
    /// #473, for the automation hooks above (smoke tests): wait for this
    /// launch's own copy of the tools into the folder — joining it, never
    /// starting another — so a hook's Preview, Deploy or New Course is not
    /// refused by it. False, with the sentence in startup.log as
    /// "refused: …", when the copy failed.
    /// </summary>
    private async Task<bool> FolderIsReadyForAutomation()
    {
        if (Workspace.WorkspacePath is not { } folder) return true;
        await ToolchainReadiness.Ensure(folder, BundledToolchain.Root);
        if (ToolchainReadiness.Refusal(folder) is not { } notReady) return true;
        App.LogDiagnostic($"automation hook refused: {notReady}");
        return false;
    }

    /// <summary>Set once the teacher chose Quit Anyway, so the close that follows is not asked about again.</summary>
    private bool _quitConfirmed;

    /// <summary>This window is being held open until the folder's tools copy has finished (#484).</summary>
    private bool _waitingForCopies;

    /// <summary>While the last window's close waits for a Rename folder's swap to end (#899 W8b-20b1): a second close asks nothing.</summary>
    private bool _waitingForSwaps;

    /// <summary>While the last window's close waits for the start of the year's Go to end (#912 C): a second close asks nothing.</summary>
    private bool _waitingForGo;

    /// <summary>While the last window's close waits for the restore of a course to end (#1257): a second close asks nothing.</summary>
    private bool _waitingForRestores;

    /// <summary>While the last window's close waits for a Settings change in hand to be made (#949 E1d): a second close asks nothing.</summary>
    private bool _waitingForSettings;

    /// <summary>While the last window's close waits for shares of unit plans to be put back (#992): a second close asks nothing.</summary>
    private bool _waitingForShares;

    /// <summary>The close now coming back has waited for the settings' writes (#986 c): one that failed is not begun again by it.</summary>
    private bool _settingsWaitedFor;

    /// <summary>What is still being typed in this window's Course Settings is finished, as Enter does; the write goes on after this returns.</summary>
    internal void FinishWhatIsTypedInCourseSettings(bool afterTheWait = false) =>
        (DetailHost.Content as CourseSettingsView)?.WriteWhatIsBeingTyped(afterTheWait);

    /// <summary>The wait for the tools copy has been done once; the close that follows does not wait again.</summary>
    private bool _copiesWaitedFor;

    /// <summary>
    /// The quit question (#231; <c>quittingWhileWorkIsUnderWay</c>). Only when
    /// closing THIS window quits the app, only for the teacher's own quit, and
    /// only for a publish or a preview being BUILT — never a preview merely
    /// open. No button is the default (#987, <c>buttons.default</c> is null):
    /// Enter pressed without reading does nothing, and Escape is Cancel, which
    /// keeps working. Until #987 Keep Working was the default.
    ///
    /// <para>Then, since #484 (Russell's ruling 2026-10-15, the mac's #476): a
    /// close that quits while the tools are being COPIED into a folder keeps
    /// the window up, with its "Getting this folder ready…" banner, until the
    /// copy has finished, and then quits. Ended part-way, the copy leaves
    /// <c>.toolchain\</c> half old and half new for a scheduled run or a
    /// launcher typed at a prompt to build from. The question comes FIRST, so
    /// Cancel still leaves everything as it was; Quit Anyway skips only
    /// the question, never the wait (the plan review's H1). Never while
    /// Windows is ending the session: it ends the process at sign-out whatever
    /// the window does, and holding the close only shows "this app is
    /// preventing shutdown". A window that is not the last never waits — the
    /// copy carries on in the windows that remain.</para>
    /// </summary>
    private async void AskBeforeQuittingThroughWork(Microsoft.UI.Windowing.AppWindow sender,
                                                    Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        // One pass of this close (#928, the review's M1): the quit goes ahead
        // in ONE place (pass.GoAhead) and is taken back in ONE place, the
        // pass's end. A pass that does not say the close went through, was
        // handed to the next pass, or was no quit at all takes the quit back
        // (and lets held copies go), so no way out that leaves the window up
        // can leave Preview starting nothing.
        using var pass = Plantoir.Core.Models.QuitGoingAhead.Shared.BeginPass(whenTakenBack: LetHeldCopiesGo, window: this);
        try
        {
            // What is still being typed in this window's Course Settings is
            // finished (#986): its write begins here, and a quit waits for it.
            // Coming back from that wait, a write that failed is not begun again.
            bool afterTheWait = _settingsWaitedFor;
            _settingsWaitedFor = false;
            FinishWhatIsTypedInCourseSettings(afterTheWait);
            // A second close while this one waits does nothing new.
            // A second close while this one waits (another close, a sign-out)
            // asks nothing and refuses nothing: this close finishes as it
            // would have (#899 W8b-20b1; the mac's answerWhileAQuitGoesAhead).
            if (_waitingForCopies || _waitingForSwaps) { args.Cancel = true; pass.NotAQuit(); return; }
            // The same for the wait for the start of the year's Go (#912 C).
            if (_waitingForGo) { args.Cancel = true; pass.NotAQuit(); return; }
            // The same for the wait for the restore of a course (#1257).
            if (_waitingForRestores) { args.Cancel = true; pass.NotAQuit(); return; }
            // The same for the wait for a Settings change in hand (#949 E1d).
            if (_waitingForSettings) { args.Cancel = true; pass.NotAQuit(); return; }
            // The same for the wait for a share of unit plans to be put back (#992).
            if (_waitingForShares) { args.Cancel = true; pass.NotAQuit(); return; }
            if (!App.ClosingThisQuits(this)) { pass.NotAQuit(); return; }

            // The question cancelled this close, so this pass closes the window.
            bool closesTheWindowItself = false;
            if (!_quitConfirmed)
            {
                // A copy being saved off the window's thread counts too (873-9d1f; the mac's activeCopies).
                var underWay = CourseActivity.UnderWay() with { Copies = SidebarPane.CopiesBeingSaved(Workspace.Courses), SetUps = App.AssistantSetUps.NamesBeingSetUp };
                var reason = Services.SessionEnding.IsEnding
                    ? QuitConfirmation.Reason.TheSystemIsEnding
                    : QuitConfirmation.Reason.TheTeacherAskedToQuit;
                if (QuitConfirmation.ShouldAsk(underWay, reason))
                {
                    args.Cancel = true;
                    // Asked for once: a second press of Close while the
                    // question is up, or waits its turn, adds nothing.
                    if (_quitQuestionUp) { pass.NotAQuit(); return; }
                    // The guidance question (#496), if it is up, comes down
                    // unanswered first: one ContentDialog per window (M8) —
                    // and stays down until this question has closed (H-1).
                    // Any other dialog is waited for: its closing shows this one.
                    bool quit;
                    bool asked = false;
                    _quitQuestionUp = true;
                    try
                    {
                        TakeTheGuidanceQuestionDown();
                        Views.PlanShareDialog.GiveWay(Content.XamlRoot);
                        quit = (await DialogGate.InTurnAsync(() => IsClosed ? null : Content?.XamlRoot, () => !IsClosed, () =>
                        {
                            // Read again: work may have ended, or begun, while this waited. Never quits unasked.
                            underWay = CourseActivity.UnderWay() with { Copies = SidebarPane.CopiesBeingSaved(Workspace.Courses), SetUps = App.AssistantSetUps.NamesBeingSetUp };
                            return QuitConfirmation.GoesAheadAtItsTurnAsync(underWay, reason, AskAsync);
                        })).Answer;

                        async Task<bool> AskAsync()
                        {
                            asked = true;
                            var (title, message) = QuitConfirmation.Question(underWay);
                            var rows = QuitConfirmation.Rows(underWay);
                            ContentDialog dialog;
                            if (rows.Count > 0)
                            {
                                // Two or more kinds of work: a row for each (#992, ruling 207).
                                dialog = FactsQuestionDialog.Make(
                                    new FactsQuestion(title, message, rows, QuitConfirmation.QuitAnyway, QuitConfirmation.KeepWorking),
                                    "quitQuestionDialog");
                                dialog.XamlRoot = Content.XamlRoot;
                            }
                            else
                            {
                                dialog = new ContentDialog
                                {
                                    Title = title,
                                    Content = message,
                                    PrimaryButtonText = QuitConfirmation.QuitAnyway,
                                    CloseButtonText = QuitConfirmation.KeepWorking,
                                    XamlRoot = Content.XamlRoot,
                                };
                                // quittingWhileWorkIsUnderWay.buttons: default null, escape keepWorking (#987).
                                // No default, and the focus starts on Cancel, so Enter never quits (#979).
                                DialogButtons.AskWithNoDefault(dialog);
                                AutomationProperties.SetAutomationId(dialog, "quitQuestionDialog");
                            }
                            DialogHelp.Give(dialog, DialogHelpPages.Quitting);
                            return await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary;
                        }
                    }
                    finally { _quitQuestionUp = false; }
                    // The work ended while this waited, and a later close went through: that one decides.
                    if (IsClosed) { pass.NotAQuit(); return; }
                    // The share of unit plans went on under the question; its
                    // dialog shows again, on the step it is on now.
                    if (!quit) Views.PlanShareDialog.ComeBack(Content.XamlRoot);
                    if (asked) ActivityTrail.Note(ActivityTrail.Event.QuitAskedAboutWorkUnderWay, QuitConfirmation.TrailLine(underWay, quit));
                    if (!quit)
                    {
                        // The guidance question taken down for this one is asked now.
                        _ = AskAboutTheNextFileAsync();
                        // Kept working, on the first pass or when asked again
                        // after the wait (a preview began meanwhile): the pass
                        // ends taking the quit back, and the copies held back
                        // for it go ahead (the batch 4 review's M1).
                        return;
                    }
                    _quitConfirmed = true;
                    // Quit Anyway goes on to the waits below in this same pass (#992).
                    // Close() raises no AppWindow.Closing, which is for the system's
                    // own close alone, so it would skip every one of them.
                    closesTheWindowItself = true;
                    // A window opened while it asked: this close no longer quits.
                    if (!App.ClosingThisQuits(this)) { pass.NotAQuit(); Close(); return; }
                }
            }

            // Past the question: the quit goes ahead (#928). A preview start
            // parked behind an old stop, or a repair's Preview Again, starts
            // nothing from here on.
            // In the same step (#899 W8b-20b1): every Rename folder still
            // planning is halted, and whether a swap begun must be waited for.
            pass.GoAhead();
            bool waitsForSwaps = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(Plantoir.Core.Models.QuitGoingAhead.Shared, Services.SessionEnding.IsEnding);
            // The start of the year's Go from the Get Ready sheet is waited
            // for too, as a swap is (#912 C, Russell's ruling of 2026-12-12),
            // never while Windows ends the session (the copy's rule).
            bool waitsForGo = !Services.SessionEnding.IsEnding && StartOfYearGoing.AnyIsRunning;
            // The restore of a course is waited for too, as a swap is (#1257):
            // it runs off this thread, and a quit in the middle would leave the
            // course not restored, with nothing said. Every Restore is grey from here on.
            bool waitsForRestores = !Services.SessionEnding.IsEnding && CourseActivity.AnyRestoreHoldsAQuit();
            // A Settings change is made off the window's thread (#949 E1d): the
            // quit waits for one in hand as it waited for the step itself. An
            // Account ID typed and not committed is committed first.
            Views.SettingsWindow.NoteBeforeQuit();
            bool waitsForSettings = App.Settings.AChangeIsInHand || SettingsAutosave.AnyIsWriting;
            bool waitsForCopies = ToolchainReadiness.ClosingWaitsForTheCopy(closingQuits: true, ToolchainReadiness.AnyCopyIsWriting,
                                                                            Services.SessionEnding.IsEnding, _copiesWaitedFor);
            // A share of unit plans is put back first (#992, ruling 191), as the
            // question promised: about ten seconds. Never while Windows ends
            // the session, and never one past its point of no return: the next
            // opening does those.
            bool putsSharesBack = Plantoir.Core.Scripting.PlanShareRunner.AQuitPutsSomethingBack(
                Services.SessionEnding.IsEnding ? QuitConfirmation.Reason.TheSystemIsEnding : QuitConfirmation.Reason.TheTeacherAskedToQuit);
            if (!waitsForCopies && !waitsForSwaps && !waitsForGo && !waitsForRestores && !waitsForSettings && !putsSharesBack)
            {
                pass.TheCloseGoesThrough();
                if (closesTheWindowItself) Close();
                return;
            }

            // Cancelled synchronously, before any await, or the close goes ahead.
            args.Cancel = true;
            SidebarPane.TheQuitChanged();   // the window stays up a while: its Restore buttons go grey (#1257)
            if (putsSharesBack)
            {
                _waitingForShares = true;
                App.LogDiagnostic("closing waits for a share of unit plans to be put back");
                try
                {
                    // The share's dialog, taken down for the question, says what is
                    // being done meanwhile, as the mac's sheet does.
                    Views.PlanShareDialog.ComeBack(Content.XamlRoot);   // after Quit Anyway
                    await Plantoir.Core.Scripting.PlanShareRunner.PutBackEveryShareForAQuit();
                }
                catch (Exception ex) { App.LogDiagnostic($"closing: putting a share of unit plans back: {ex.Message}"); }
                _waitingForShares = false;   // before Close(), as the copy's flag
                App.LogDiagnostic("closing: the shares of unit plans have been put back, or left for the next opening");
            }
            if (waitsForCopies)
            {
                _waitingForCopies = true;
                App.LogDiagnostic("closing waits for the tools copy to finish");
                // The banner shows at once, delay or no delay: the window staying
                // up is the thing the teacher must be able to read.
                _shownAt = DateTime.UtcNow - ToolchainReadiness.BannerDelay;
                RefreshReadiness();
                try { await ToolchainReadiness.WhenWritingCopiesFinish(); }
                catch (Exception ex) { App.LogDiagnostic($"closing: waiting for the tools copy: {ex.Message}"); }
                _copiesWaitedFor = true;
                _waitingForCopies = false;   // before Close(), or the close below cancels itself (the review's H2)
                App.LogDiagnostic("closing: the tools copy has finished");
            }
            if (waitsForSwaps)
            {
                // Shows nothing new: the rename's own sheet keeps its ring (19b3).
                _waitingForSwaps = true;
                App.LogDiagnostic("closing waits for a Rename folder's swap to end");
                await CourseActivity.WhenEveryFolderRenameSwapEnds();
                _waitingForSwaps = false;   // before Close(), as the copy's flag
                App.LogDiagnostic("closing: the Rename folder's swap has ended");
            }
            if (waitsForGo)
            {
                // Shows nothing new: the Get Ready sheet keeps its wheel and greyed Cancel (#912 W14).
                _waitingForGo = true;
                App.LogDiagnostic("closing waits for the start of the year's Go to end");
                await StartOfYearGoing.WhenEveryGoEnds();
                _waitingForGo = false;   // before Close(), as the swap's flag
                App.LogDiagnostic("closing: the start of the year's Go has ended");
            }
            if (waitsForRestores)
            {
                // Shows nothing new: the course's row keeps its spinner.
                _waitingForRestores = true;
                App.LogDiagnostic("closing waits for the restore of a course to end");
                await CourseActivity.WhenNoRestoreHoldsAQuit();
                _waitingForRestores = false;   // before Close(), as the swap's flag
                App.LogDiagnostic("closing: the restore of a course has ended");
            }
            if (waitsForSettings)
            {
                // Shows nothing new: Settings keeps the choice shown.
                _waitingForSettings = true;
                App.LogDiagnostic("closing waits for a Settings change to be made");
                await App.Settings.WhenTheChangesInHandEnd();
                await SettingsAutosave.WhenEveryWriteEnds();
                _settingsWaitedFor = true;
                _waitingForSettings = false;   // before Close(), as the swap's flag
                App.LogDiagnostic("closing: the Settings change has been made");
            }
            // A window opened while this one waited: this close no longer
            // quits, so the pass ends taking the quit back and the copies held
            // back for it go ahead after all. Otherwise Plantoir goes: Close()
            // raises no Closing, so nothing is asked or waited for again.
            if (App.ClosingThisQuits(this)) pass.HandOnToTheNextPass();
            Close();
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"AskBeforeQuittingThroughWork exception: {ex}");
            // Whatever failed, the window is still up: a hold left set would
            // keep every later copy waiting for the life of the process.
            _waitingForCopies = false;
            _waitingForSwaps = false;
            _waitingForGo = false;
            _waitingForRestores = false;
            _waitingForSettings = false;
            _waitingForShares = false;
            pass.TakeBack();
        }
    }

    /// <summary>
    /// A close that waited for the copy did not quit after all (Cancel
    /// when asked again, another window opened meanwhile, or the handler
    /// failed): release the copies its wait held back, and let a later close
    /// wait again. Without this the hold stays set for the life of the process
    /// — every later copy waits its turn for ever, the banner stays up, Preview,
    /// Deploy and New Course stay greyed, and the folder's marker stays live
    /// (the batch 4 review's M1).
    /// </summary>
    private void LetHeldCopiesGo()
    {
        SidebarPane.TheQuitChanged();   // Restore may begin again (#1257)
        if (!_copiesWaitedFor) return;
        _copiesWaitedFor = false;
        ToolchainReadiness.ReleaseWaitingCopies();
        if (!IsClosed) RefreshReadiness();
    }

    /// <summary>True once this window has closed; a closed window cannot show anything.</summary>
    public bool IsClosed { get; private set; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    /// <summary>
    /// A remembered frame put on a display (#558, <see cref="WindowFrameFit"/>):
    /// every display's work area, the one nearest the frame, and that
    /// display's scale for the title-bar strip (32 epx) and the width a
    /// teacher needs to grab (100 epx) — epx, since 100 raster pixels is only
    /// 50 epx at 200%. Several windows from one vanished monitor all come back
    /// centred on the same display, one over another: the rule says where a
    /// window can be reached, not how to cascade them.
    /// </summary>
    private static WindowFrameFit.Frame OnADisplay(WindowFrameFit.Frame remembered, out RectInt32 nearestWorkArea)
    {
        nearestWorkArea = DisplayArea.GetFromRect(
            new RectInt32(remembered.X, remembered.Y, remembered.Width, remembered.Height),
            DisplayAreaFallback.Nearest).WorkArea;
        // Count and the indexer, never foreach: enumerating FindAll's
        // projection throws in some Windows App SDK versions.
        var displays = DisplayArea.FindAll();
        var workAreas = new List<WindowFrameFit.Frame>();
        for (int i = 0; i < displays.Count; i++)
        {
            var work = displays[i].WorkArea;
            workAreas.Add(new WindowFrameFit.Frame(work.X, work.Y, work.Width, work.Height));
        }
        var rect = new NativeRect
        {
            Left = remembered.X, Top = remembered.Y, Right = remembered.Right, Bottom = remembered.Bottom,
        };
        double scale = GetDpiForMonitor(MonitorFromRect(ref rect, 2 /* nearest */), 0 /* effective */, out uint dpi, out _) == 0 && dpi > 0
            ? dpi / 96.0 : 1.0;
        var nearest = new WindowFrameFit.Frame(nearestWorkArea.X, nearestWorkArea.Y, nearestWorkArea.Width, nearestWorkArea.Height);
        return WindowFrameFit.Fit(remembered, workAreas, nearest,
                                  titleBarHeight: (int)Math.Round(32 * scale), minimumGrabWidth: (int)Math.Round(100 * scale));
    }

    /// <summary>The scale of the display the window is on NOW, read from the
    /// monitor rather than the window: before the window is shown, a Move to
    /// another monitor need not have changed the window's own DPI yet.</summary>
    private double ScaleOfDisplay()
    {
        IntPtr monitor = MonitorFromWindow(WinRT.Interop.WindowNative.GetWindowHandle(this), 2 /* nearest */);
        return GetDpiForMonitor(monitor, 0 /* effective */, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
    }

    /// <summary>Re-applies the minimum for this scale and grows a window
    /// that is below it — unless it is maximised, where the display decides
    /// the size, or minimised, where a Resize would act on an icon.</summary>
    private void EnforceMinimumSize(double scale)
    {
        var (minWidth, minHeight) = ApplyMinimumSize(scale);
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized or OverlappedPresenterState.Minimized }) return;
        var size = AppWindow.Size;
        if (size.Width < minWidth || size.Height < minHeight)
            AppWindow.Resize(new SizeInt32(Math.Max(size.Width, minWidth), Math.Max(size.Height, minHeight)));
    }

    /// <summary>
    /// The window's minimum, 900 × 600 epx (the mac's 900 × 600 points,
    /// <c>WindowChrome.minimumWindowWidth</c>), clamped to the work area of the
    /// display the window is on, and returned in PHYSICAL pixels for sizing.
    /// </summary>
    /// <remarks>
    /// <para><c>PreferredMinimumWidth</c>/<c>Height</c> are effectively epx:
    /// MEASURED 2026-10-16 (i5-8365U, Windows 11 Pro 26200, 1920 × 1080 at
    /// 150%), a UI Automation resize to 400 × 400 px stopped at 1350 × 900 px
    /// read by a per-monitor-aware <c>GetWindowRect</c>, which is 900 × 600
    /// epx. #542 was filed on the reading that they are pixels; what was
    /// actually wrong is the ORDER in the constructor (see the call site).</para>
    ///
    /// <para>The clamp is the one thing a scale changes: 900 epx is 2025 px at
    /// 225%, wider than a 1920 work area, and a minimum wider than the screen
    /// would trap the window. So it is re-applied, and a window below it is
    /// grown (<see cref="EnforceMinimumSize"/>), when the XamlRoot's scale
    /// changes (a monitor move or a display-scale change). That path is held
    /// by reading the code, not by a test: there is one screen here, and the
    /// display scale is not changed by a test. At 225% and above the clamped
    /// window is narrower than 900 epx, so the toolbar can still be cut there
    /// (doc 12, "Toolbar width").</para>
    ///
    /// <para>REJECTED: <c>900 × scale</c> as the minimum, which #542 proposed.
    /// The presenter scales it already, so that would ask for 1350 epx (2025 px)
    /// at 150%. NOT TAKEN: buttons that shrink to their glyphs, which the mac
    /// does not have; at 200% and below nothing needs them, and at 225% and
    /// above they are the remaining option.</para>
    /// </remarks>
    private (int width, int height) ApplyMinimumSize(double scale)
    {
        if (scale <= 0) scale = 1;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int minWidth = Math.Min(900, (int)(work.Width / scale));
        int minHeight = Math.Min(600, (int)(work.Height / scale));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = minWidth;
            presenter.PreferredMinimumHeight = minHeight;
        }
        return ((int)Math.Round(minWidth * scale), (int)Math.Round(minHeight * scale));
    }

    /// <summary>
    /// Bring this window onto the screen ONLY if it is not already there —
    /// minimised, or hidden. A window the teacher can already see is left
    /// exactly as it is, and in particular is NOT activated: the assistant is
    /// a separate window they may still be typing in, and stealing keyboard
    /// focus mid-sentence to show them a build that was already in view is a
    /// worse trade than the mac's unconditional bring-to-front (row 300).
    ///
    /// <para>"Not already there" is decided by two cheap, honest tests —
    /// <c>OverlappedPresenter.State == Minimized</c>, and
    /// <c>AppWindow.IsVisible</c> being false. A window fully covered by
    /// another window is NOT detected: there is no cheap answer to occlusion
    /// on WinUI, and guessing wrong would steal focus. Recorded in
    /// documentation/12-windows-app.md as a chosen divergence rather than an oversight.</para>
    /// </summary>
    private void ComeForwardIfHidden()
    {
        bool minimised = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        if (!minimised && AppWindow.IsVisible) return;
        if (minimised && AppWindow.Presenter is OverlappedPresenter presenter) presenter.Restore();
        if (!AppWindow.IsVisible) AppWindow.Show();
        Activate();
    }

    /// <summary>
    /// Bring a section's preview onto the screen, for the assistant.
    ///
    /// The assistant's tools build the section's site, and a build nobody can
    /// see might as well not have happened — a teacher approved a rebuild,
    /// watched it finish, and had nothing to look at. So after a tool that
    /// leaves a fresh build behind, the assistant's window asks this one to
    /// select the section and start its preview. If a preview is already
    /// serving, starting is skipped — live reload is showing the change. The
    /// window comes forward only when it is minimised or hidden
    /// (<see cref="ComeForwardIfHidden"/>); one the teacher can already see is
    /// not activated, so the assistant window keeps keyboard focus. Until
    /// 2026-09-07 nothing here activated at all, and this comment described
    /// a behaviour that had never been built. May be called from any thread.
    /// </summary>
    public void ShowPreviewFor(string courseCode, int section, bool isAskedFor = false)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                // #473: before the selection moves, so a refused preview
                // leaves the window where the teacher had it.
                if (await RefusedWhileTheFolderIsGettingReady(Workspace.WorkspacePath, "Cannot Preview Yet")) return;
                if (DetailHost.Content is not SectionDetailView existing ||
                    !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                    existing.SectionNumber != section)
                {
                    Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                }
                if (DetailHost.Content is SectionDetailView detail) detail.StartPreviewIfIdle(isAskedFor);
                ComeForwardIfHidden();
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"ShowPreviewFor exception: {ex}");
            }
        });
    }

    /// <summary>
    /// Deploy a section through this window's own flow — console, milestones,
    /// needs-rebuild decision and all — for the assistant. The assistant
    /// automates Plantoir; it does not deploy behind its back.
    /// </summary>
    public void DeployFor(string courseCode, int section)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                if (await RefusedWhileTheFolderIsGettingReady(Workspace.WorkspacePath, "Cannot Deploy Yet")) return;   // #473
                if (DetailHost.Content is not SectionDetailView existing ||
                    !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                    existing.SectionNumber != section)
                {
                    Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                }
                if (DetailHost.Content is SectionDetailView detail) detail.StartDeployForAutomation();
                ComeForwardIfHidden();
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"DeployFor exception: {ex}");
            }
        });
    }

    /// <summary>
    /// The in-app assistant's deploy asks about classes dated after the next
    /// class HERE, in the section's window (#475), before it stops anything:
    /// the section is shown, the window comes forward if it was hidden, and
    /// the window's own question is put. Null when this window cannot show
    /// the section — it is on another folder, or the section is not there —
    /// which the caller answers as "no window", never by throwing.
    /// </summary>
    public async Task<LaterClassesAtADeploy?> AskAboutClassesDatedLaterFor(string folder, string courseCode, int section)
    {
        var answered = new TaskCompletionSource<LaterClassesAtADeploy?>();
        if (!DispatcherQueue.TryEnqueue(() => _ = AskOnTheInterfaceThread())) return null;
        return await answered.Task;

        async Task AskOnTheInterfaceThread()
        {
            try
            {
                if (ShowTheSection(folder, courseCode, section) is not { } detail)
                {
                    answered.TrySetResult(null);
                    return;
                }
                ComeForwardIfHidden();
                answered.TrySetResult(await detail.AskAboutClassesDatedLaterForTheAssistantAsync());
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"AskAboutClassesDatedLaterFor exception: {ex}");
                answered.TrySetResult(null);
            }
        }
    }

    /// <summary>
    /// Shows a section in this window, where another is showing: what a deploy
    /// of it asks or says is never over another section, whose "index" is not
    /// the one meant (#1175's W1). On the window's own thread. Null when this
    /// window cannot: it has closed, is on another folder, or the section is
    /// not there.
    /// </summary>
    internal SectionDetailView? ShowTheSection(string folder, string courseCode, int section)
    {
        if (IsClosed || !WorkingFolder.IsTheSame(Workspace.WorkspacePath, folder)) return null;
        if (Shown() is { } already) return already;
        Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
        return Shown();

        SectionDetailView? Shown() =>
            DetailHost.Content is SectionDetailView detail &&
            string.Equals(detail.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) &&
            detail.SectionNumber == section ? detail : null;
    }

    /// <summary>
    /// The page a section's preview shows now (#681), or null when that
    /// section is not the one on screen: Windows shows one section per main
    /// window, and a section not shown has no preview page to name, so null
    /// (<c>noPageShowing</c>) is the honest answer for it.
    /// </summary>
    internal string? PreviewedAddressFor(string courseCode, int section) =>
        DetailHost.Content is SectionDetailView detail &&
        string.Equals(detail.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) &&
        detail.SectionNumber == section
            ? detail.PreviewedAddress()
            : null;

    /// <summary>
    /// The in-app assistant's Open in Obsidian (#690; the mac's #610): presses
    /// THIS window's own Open in Obsidian for the section - the sidebar's one
    /// route, #681's page and all - and says what the press came to as soon as
    /// that is known. The order is <see cref="AssistantsObsidianPress"/>'s: a
    /// question of an earlier press for the course, or any other dialog up in
    /// this window, is answered first (WaitingForAnAnswer), and the section is
    /// shown only once no dialog is up, so nothing on screen changes under an
    /// open dialog; the press runs after that dialog closes, within
    /// <see cref="AssistantsObsidianPress.LongestWait"/>. The window comes
    /// forward only when it was hidden or minimised, never taking focus from
    /// the assistant's window (the recorded choice of <see cref="ShowPreviewFor"/>);
    /// a freshly shown section has no page on screen yet, so it opens the
    /// section and says why. NoWindow when this window is on another folder
    /// or the section is not here; DidNotOpen when the press failed.
    /// </summary>
    public async Task<OpenInObsidianPress> PressOpenInObsidianFor(string folder, string courseCode, int section)
    {
        var pressed = new TaskCompletionSource<OpenInObsidianPress>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(() => _ = PressOnTheInterfaceThread())) return new OpenInObsidianPress.NoWindow();
        return await pressed.Task;

        Course? TheCourse() =>
            IsClosed || !WorkingFolder.IsTheSame(Workspace.WorkspacePath, folder)
                ? null
                : Workspace.Courses.FirstOrDefault(c => string.Equals(c.Code, courseCode, StringComparison.OrdinalIgnoreCase)
                                                        && c.SectionNumbers.Contains(section));

        void ShowTheSection()
        {
            if (DetailHost.Content is not SectionDetailView existing ||
                !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                existing.SectionNumber != section)
            {
                Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
            }
            ComeForwardIfHidden();
        }

        async Task PressOnTheInterfaceThread()
        {
            try
            {
                await AssistantsObsidianPress.RunAsync(new AssistantsObsidianPress.Window(
                    CoursePath: () => TheCourse()?.DirectoryPath,
                    DialogIsOpen: () => DialogGate.IsOpen(Content?.XamlRoot),
                    UntilNoDialogIsUp: () => DialogGate.WhenFreeAsync(() => IsClosed ? null : Content?.XamlRoot),
                    IsClosed: () => IsClosed,
                    BringUp: ShowTheSection,
                    Press: () => TheCourse() is { } course
                        ? SidebarPane.OpenInObsidian(course, section)
                        : Task.FromResult<OpenInObsidianPress>(new OpenInObsidianPress.NoWindow())), pressed);
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"PressOpenInObsidianFor exception: {ex}");
                pressed.TrySetResult(new OpenInObsidianPress.DidNotOpen());
            }
        }
    }

    /// <summary>
    /// Deploy through the section's own flow and AWAIT the real outcome —
    /// success, failure, or a multi-destination partial — rather than only
    /// the moment the click was dispatched. Returns null if no section view
    /// was open to deploy through, or an exception struck before the deploy
    /// even started; callers word that as "did not finish", never as
    /// success.
    /// </summary>
    public async Task<string?> DeployForAsync(string courseCode, int section)
    {
        var tcs = new TaskCompletionSource<string?>();
        DispatcherQueue.TryEnqueue(() => _ = RunOnUIThreadAsync());

        async Task RunOnUIThreadAsync()
        {
            try
            {
                // #473: the assistant is told the same sentence the window shows.
                if (ToolchainReadiness.Refusal(Workspace.WorkspacePath) is { } notReady)
                {
                    await RefusedWhileTheFolderIsGettingReady(Workspace.WorkspacePath, "Cannot Deploy Yet");
                    tcs.TrySetResult(notReady);
                    return;
                }
                if (DetailHost.Content is not SectionDetailView existing ||
                    !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                    existing.SectionNumber != section)
                {
                    Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                }
                ComeForwardIfHidden();
                if (DetailHost.Content is SectionDetailView detail)
                {
                    string? outcome = await detail.StartDeployForAutomationAsync();
                    tcs.TrySetResult(outcome);
                }
                else
                {
                    tcs.TrySetResult(null);
                }
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"DeployForAsync exception: {ex}");
                tcs.TrySetResult(null);
            }
        }

        return await tcs.Task;
    }

    /// <summary>
    /// #473: whether a build must be refused because the app is still copying
    /// what it needs into <paramref name="folder"/> (or could not finish) —
    /// and if so, saying why in a dialog titled <paramref name="title"/>.
    /// Asked at every way into a preview or a deploy, BEFORE any lease is
    /// taken or question asked; <c>ScriptRunner.Run</c> is only the backstop.
    /// Returns true when refused.
    /// </summary>
    /// <param name="isUp">Told once the window has taken the dialog, never when it could not be shown (#1022).</param>
    public async Task<bool> RefusedWhileTheFolderIsGettingReady(string? folder, string title, Action? isUp = null)
    {
        if (ToolchainReadiness.Refusal(folder) is not { } notReady) return false;
        App.LogDiagnostic($"{title}: refused, the folder's tools are {ToolchainReadiness.StateOf(folder)}");
        if (Content?.XamlRoot is { } root)
        {
            try
            {
                var showing = new ContentDialog
                {
                    Title = title,
                    Content = notReady,
                    CloseButtonText = "OK",
                    XamlRoot = root,
                }.ShowAsync();
                isUp?.Invoke();
                await showing;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"RefusedWhileTheFolderIsGettingReady could not say so: {ex.Message}");
            }
        }
        return true;
    }

    /// <summary>
    /// Whether this window is the one showing a given working folder, asked
    /// with the app's single comparison so two spellings of one folder are one
    /// folder (<c>Plantoir.Core.Models.WorkingFolder</c>, #162).
    /// </summary>
    private bool ThisWindowIsShowing(string folderPath) =>
        WorkingFolder.IsTheSame(Workspace.WorkspacePath, folderPath);

    /// <summary>
    /// Stop a section's preview, for the assistant — the first half of
    /// stop, edit, start again. No Activate: a stop is not the moment to
    /// pull the teacher away from the conversation.
    ///
    /// <para>The fallback half of a pair: <c>AssistAgent</c> calls this only
    /// where no async wiring is set (<c>StopPreviewInApp</c> rather than
    /// <c>StopPreviewInAppAsync</c>), before a deploy hand-back and before a
    /// page edit. Both callers rely on the same thing — that the preview is no
    /// longer serving or building out of this section's output folder, because
    /// the very next thing they do is rewrite the pages it is serving or start
    /// a build into the same place. So this must do what
    /// <see cref="StopPreviewForAsync"/> does, and for the same folder;
    /// the two differ only in whether they WAIT for the processes to go.</para>
    /// </summary>
    /// <param name="sectionFolder">
    /// The working folder the SECTION lives in — the assistant window's own,
    /// passed by the caller. Never this window's, and the difference is not
    /// hypothetical: nothing closes an assistant window when the main window
    /// is pointed at another folder, so by the time a stop arrives this window
    /// may be showing a different folder entirely (#162).
    /// </param>
    public void StopPreviewFor(string sectionFolder, string courseCode, int section)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                // Only when this window is still the section's own. Otherwise
                // its detail pane holds a DIFFERENT folder's section, and
                // stopping that one would take down a preview the teacher is
                // watching, while selecting into it would name a course this
                // folder has never had.
                if (ThisWindowIsShowing(sectionFolder))
                {
                    if (DetailHost.Content is not SectionDetailView existing ||
                        !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                        existing.SectionNumber != section)
                    {
                        Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                    }
                    if (DetailHost.Content is SectionDetailView detail) detail.StopPreviewIfRunning();
                }

                // OUTSIDE the branch, exactly as the async twin does it, and
                // this is the half that was missing. Two ways the view's own
                // stop above reclaims nothing: this window may not be the
                // section's at all, and even when it is, selecting the section
                // REPLACES DetailHost.Content synchronously — so the view asked
                // to stop is a freshly built one with no preview in it, while
                // the instance that owns the running preview is only unloaded a
                // dispatcher tick later. Either way the sweep and the release
                // here name the SECTION's folder and are safe to run twice.
                PreviewStopper.StopSectionProcesses(sectionFolder, courseCode, section);
                PreviewLeases.Release(sectionFolder, courseCode, section);
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"StopPreviewFor exception: {ex}");
            }
        });
    }

    /// <summary>
    /// The window is closing (L10): each preview lease it still holds is swept
    /// as a stop sweeps (registered first, so a start elsewhere waits for it),
    /// then released by reference. The current view let go just before, so
    /// these are only rows views replaced in this window left behind.
    /// </summary>
    private void LetGoOfThePreviewsThisWindowStillHolds()
    {
        foreach (PreviewLeases.Lease left in PreviewLeases.HeldBy(this))
        {
            App.LogDiagnostic($"MainWindow.Closed: let go of the preview of {left.CourseCode} Section {left.SectionNumber} a replaced view left behind");
            PreviewStopper.StopSectionProcesses(left.FolderPath, left.CourseCode, left.SectionNumber);
            PreviewLeases.Release(left);
        }
    }

    /// <param name="sectionFolder">
    /// The SECTION's working folder, as <see cref="StopPreviewFor"/> — and
    /// read from the caller rather than from this window, which may since have
    /// been pointed elsewhere. It is also why the capture cannot simply be
    /// taken at the top of the lambda: the lambda runs when the dispatcher
    /// gets to it, not when the assistant asked.
    /// </param>
    public async Task StopPreviewForAsync(string sectionFolder, string courseCode, int section)
    {
        var tcs = new TaskCompletionSource();
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                // Only when this window is still the section's own window.
                // Otherwise its detail pane holds a DIFFERENT folder's section,
                // and stopping that one would take down a preview the teacher
                // is watching; selecting into it would name a course this
                // folder has never had, which is the defect #162 exists to
                // remove. The container sweep and the lease release below still
                // run, against the SECTION's folder, so its preview is
                // reclaimed either way.
                if (ThisWindowIsShowing(sectionFolder))
                {
                    if (DetailHost.Content is not SectionDetailView existing ||
                        !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                        existing.SectionNumber != section)
                    {
                        Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                    }

                    if (DetailHost.Content is SectionDetailView detail)
                    {
                        await detail.StopPreviewIfRunningAsync();
                    }
                }

                await PreviewStopper.StopSectionProcessesAsync(sectionFolder, courseCode, section);
                PreviewLeases.Release(sectionFolder, courseCode, section);
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"StopPreviewForAsync exception: {ex}");
            }
            finally
            {
                tcs.TrySetResult();
            }
        });
        await tcs.Task;
    }

    /// <summary>
    /// Restore the remembered selection — but only when its target still
    /// exists, so a course removed between sessions never greets the teacher
    /// with "Course Not Found". Unrecognized stored forms restore none.
    /// </summary>
    private void RestoreRememberedSelection(string? stored)
    {
        switch (SidebarSelection.Parse(stored))
        {
            case SidebarSelection.CourseItem(var code)
                when Workspace.Courses.Any(c => c.Code == code):
                Workspace.Selection = new SidebarSelection.CourseItem(code);
                break;
            case SidebarSelection.SectionItem(var code, var number)
                when Workspace.Courses.FirstOrDefault(c => c.Code == code)?.SectionNumbers.Contains(number) == true:
                Workspace.Selection = new SidebarSelection.SectionItem(code, number);
                break;
            case SidebarSelection.ArchivedEntry(var id)
                when Workspace.ArchivedItems.Any(a => a.Id == id):
                Workspace.Selection = new SidebarSelection.ArchivedEntry(id);
                break;
            case SidebarSelection.ArchivedGroup archivedGroup
                when Sidebar.ArchivedGroupNamed(archivedGroup) is not null:
                Workspace.Selection = archivedGroup;
                break;
            case SidebarSelection.ArchivedSection archivedSection
                when Workspace.ArchivedItems.Any(a => a.Id == archivedSection.ArchiveId):
                Workspace.Selection = archivedSection;
                break;
            case SidebarSelection.BackupEntry(var id)
                when Workspace.BackupItems.Any(b => b.Id == id):
                Workspace.Selection = new SidebarSelection.BackupEntry(id);
                break;
            case SidebarSelection.ReferenceGroup group
                when Sidebar.ReferenceGroupNamed(group) is not null:
                Workspace.Selection = group;
                break;
        }
    }

    public RememberedWindow? RememberedEntry()
    {
        if (Workspace.WorkspacePath is null) return null;
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        return new RememberedWindow(Workspace.WorkspacePath, position.X, position.Y, size.Width, size.Height,
            WindowMemoryCodec.EncodeExpandedCourses(Workspace.ExpandedCourseCodes),
            Workspace.IsShowingArchived,
            Workspace.Selection?.Serialized,
            Workspace.IsShowingBackups);
    }

    private DateTime _problemsReadAt = DateTime.MinValue;

    /// <summary>
    /// Reads every course's Problems record for this window's folder, on a
    /// worker (#734, <see cref="SectionProblems.ReloadAllAsync"/>). Throttled
    /// for window activation, which fires on every return of focus: at most
    /// once in three seconds. A record that has not moved costs a stat.
    /// </summary>
    private void ReadTheProblems(bool throttled)
    {
        if (IsClosed || Workspace.State != WorkspaceState.Ready || Workspace.WorkspacePath is not { } folder) return;
        var now = DateTime.UtcNow;
        if (throttled && now - _problemsReadAt < TimeSpan.FromSeconds(3)) return;
        _problemsReadAt = now;
        _ = SectionProblems.ReloadAllAsync(folder, Workspace.Courses.ToList());
        // A deploy that ran with Plantoir closed is checked now, and every
        // section's website found for Section ▸ Check Website (#1233).
        if (!WorkingFolderDrive.IsAway(folder)) _ = WebsiteChecks.Shared.StartTheOwedAsync(folder, Workspace.Courses.ToList());
    }

    /// <summary>
    /// The unfinished-restore alert's Check Again (#873 R10w, ruling 10): runs
    /// after the alert has closed, so what the look says is a new alert (the
    /// same words and buttons while the restore is still unfinished), and a
    /// finished restore's course appears in the sidebar.
    /// </summary>
    internal void CheckAgain()
    {
        Workspace.CheckAgain(ReloadCoursesFromTheMenu);
    }

    // ---- State switching -------------------------------------------------

    /// <summary>
    /// Whether a working folder is open: a folder only chosen, not set up yet
    /// or with a problem, is not, and the window asks for one instead.
    /// </summary>
    private bool HasAWorkingFolderOpen => Workspace.State == WorkspaceState.Ready && Workspace.WorkspaceProblem is null;

    /// <summary>The watch on what other programs hold in this window's folder (#1152): one a folder, begun again when the folder changes, let go on close.</summary>
    private IDisposable? _leaseWatch;

    private void WatchTheLeases()
    {
        // The new one first, so the same folder opened again is never unwatched between.
        IDisposable? watch = !IsClosed && Workspace.WorkspacePath is { } folder ? Plantoir.Core.Assist.LeaseWatcher.Watch(folder) : null;
        _leaseWatch?.Dispose();
        _leaseWatch = watch;
    }

    public void ApplyState()
    {
        bool ready = HasAWorkingFolderOpen;
        Picker.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        SplitView.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        PathBar.Visibility = Workspace.WorkspacePath is null ? Visibility.Collapsed : Visibility.Visible;
        if (!ready) Picker.Refresh();
        else
        {
            Sidebar.Refresh();
            ShowDetailForSelection();
        }
        ShowTitle();
        RefreshPathBar();
        RefreshTurnedOffDeployNotices();
        RefreshReadiness();   // and with it the menu bar's enablement
        App.RememberOpenWindows();
    }

    /// <summary>
    /// One band for each removal that turned off a deploy set for later
    /// (#1002, <c>scheduledDeployCancellation.wording.turnedOffBanner</c>).
    /// Informational, not a warning: the teacher chose the removal. Dismiss is
    /// its one way to go (no X beside it). A band already up is left as it is,
    /// so a screen reader is told of it once.
    /// </summary>
    private void RefreshTurnedOffDeployNotices()
    {
        var banners = Workspace.TurnedOffDeployBanners;
        var shown = TurnedOffDeployNotices.Children;
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            if (((InfoBar)shown[index]).Tag is not TurnedOffDeployBanner banner || !banners.Contains(banner)) shown.RemoveAt(index);
        }
        foreach (var banner in banners.Skip(shown.Count))
        {
            var dismiss = new Button { Content = TurnedOffDeployBanner.DismissButton, HorizontalAlignment = HorizontalAlignment.Right };
            AutomationProperties.SetAutomationId(dismiss, "dismissTurnedOffDeploy");
            dismiss.Click += (_, _) =>
            {
                Workspace.Dismiss(banner);
                RefreshTurnedOffDeployNotices();
            };
            var notice = new InfoBar
            {
                Tag = banner,
                Margin = new Thickness(12, 8, 12, 0),
                Severity = InfoBarSeverity.Informational,
                IsClosable = false,
                Message = banner.Sentence,
                ActionButton = dismiss,
            };
            AutomationProperties.SetAutomationId(notice, "turnedOffDeployNotice");
            shown.Add(notice);
            notice.IsOpen = true;   // opened in the tree, so it is announced
        }
    }

    private void RefreshPathBar()
    {
        if (Workspace.WorkspacePath is null) return;
        WorkingFolderTrail.Show(Workspace.WorkspacePath);
    }

    // ---- Detail routing --------------------------------------------------

    /// <summary>
    /// The settings page now showing the course <paramref name="course"/> was
    /// read from, or null (#986): an Undo may have read the course again and
    /// made its page anew since.
    /// </summary>
    internal CourseSettingsView? CourseSettingsOnScreen(Course course) =>
        !IsClosed && DetailHost.Content is CourseSettingsView page
        && string.Equals(page.Course.DirectoryPath, course.DirectoryPath, StringComparison.OrdinalIgnoreCase) ? page : null;

    /// <summary>The section a course's page opens on, until that page is made.</summary>
    private (string Code, int Section)? _sectionToOpenOn;

    /// <summary>Opens Course Settings with this section chosen: the custom domain banner's button (ruling 209.4).</summary>
    internal void OpenCourseSettings(string code, int section)
    {
        _sectionToOpenOn = (code, section);
        Workspace.Selection = new SidebarSelection.CourseItem(code);
    }

    /// <summary>The section the page of <paramref name="code"/> was asked to open on, once.</summary>
    private int? TakeTheSectionToOpenOn(string code)
    {
        var asked = _sectionToOpenOn;
        _sectionToOpenOn = null;
        return asked is { } one && string.Equals(one.Code, code, StringComparison.OrdinalIgnoreCase) ? one.Section : null;
    }

    public void ShowDetailForSelection()
    {
        if (Workspace.Selection is not (SidebarSelection.BackupEntry or SidebarSelection.ArchivedEntry or SidebarSelection.ArchivedGroup)) ForgetRestoreFocus();
        if (Workspace.Selection is not SidebarSelection.ArchivedEntry) _archivedLine.Stop();
        // A group of the shelf has no page of its own (ruling 210): what
        // nothing selected shows, never "Course Not Found".
        switch ((Workspace.Selection is SidebarSelection.ReferenceGroup) ? null : Workspace.Selection)
        {
            case SidebarSelection.SectionItem(var code, var number)
                when Workspace.Courses.FirstOrDefault(c => c.Code == code) is { } course:
                if (DetailHost.Content is SectionDetailView current &&
                    string.Equals(current.CourseCode, code, StringComparison.OrdinalIgnoreCase) &&
                    current.SectionNumber == number)
                {
                    break;
                }
                // Fresh identity per selection: preview runners and local
                // state must never leak between sections.
                DetailHost.Content = new SectionDetailView(this, course, number);
                break;
            case SidebarSelection.CourseItem(var code)
                when Workspace.Courses.FirstOrDefault(c => c.Code == code) is { } course:
                // A reference course's row opens a short READ-ONLY summary,
                // never the settings form (#241, interface.theReadOnlySummary).
                if (ReferenceCourse.IsKeptForReference(course))
                {
                    if (DetailHost.Content is ReferenceSummaryView summary &&
                        string.Equals(summary.CourseCode, code, StringComparison.OrdinalIgnoreCase)) break;
                    DetailHost.Content = new ReferenceSummaryView(this, course);
                    break;
                }
                if (DetailHost.Content is CourseSettingsView currentSettings &&
                    string.Equals(currentSettings.CourseCode, code, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                DetailHost.Content = new CourseSettingsView(this, course, TakeTheSectionToOpenOn(code));
                break;
            case SidebarSelection.ArchivedEntry(var id)
                when Workspace.ArchivedItems.FirstOrDefault(a => a.Id == id) is { } item:
                // Restore is disabled while anything it waits for runs
                // (#899 W8b-19b2b, #1162, the mac's restoreFromArchivedWaits);
                // no reason shown, as on the mac.
                // Its Restore carries the keyboard focus across a greying as
                // the backup pane's does (#899 W8b-19b3, 19b2b's parked LOW).
                bool archivedEnabled = ArchivedRestoreEnabled(item);
                _deleteArchiveWaitsAsDrawn = Sidebar.DeleteArchiveWaits(item);
                ShowRestorePane("archived:" + item.Id, archivedEnabled, made => EmptyState(item.Title, LineOfAnArchive(item),
                    "Restore", () => Sidebar.RestoreArchived(item),
                    // The SAME delete the sidebar's menu makes: asks nothing,
                    // to the Recycle Bin as one Undo step (#899 W9e).
                    BackupDeleteWording.DeleteArchiveTitle, () => Sidebar.DeleteArchive(item),
                    actionEnabled: archivedEnabled,
                    secondEnabled: !_deleteArchiveWaitsAsDrawn,
                    actionMade: made, descriptionMade: line => _archivedLineShown = line));
                _ = LookAtTheArchivesMaterials(again: false);
                break;
            case SidebarSelection.ArchivedSection(var archiveId, var archivedNumber)
                when Workspace.ArchivedItems.FirstOrDefault(a => a.Id == archiveId) is { } itsCourse:
                // Read about here, and restored only with its course: no button (#1002 d).
                DetailHost.Content = EmptyState(ArchivedItem.TitleOf(itsCourse.CourseCode, archivedNumber),
                    $"{itsCourse.Subtitle}. {RestoreWholeCourseWording.RestoreTheCourseForThisSection(itsCourse.CourseCode)}", null, null);
                break;
            case SidebarSelection.ArchivedGroup
                when Sidebar.ArchivedGroupNamed(Workspace.Selection) is { } group:
                // An archived course's page with the group's name, and Delete with the number of archives (#1002, ruling 269.2).
                bool groupEnabled = !Sidebar.RestoreOfAnArchivedGroupWaits(group);
                _deleteArchiveWaitsAsDrawn = Sidebar.DeleteArchivedGroupWaits(group);
                ShowRestorePane("archivedGroup:" + group.Id, groupEnabled, made => EmptyState(group.Title,
                    $"{group.Subtitle}. It is not part of your courses until you restore it.",
                    "Restore", () => Sidebar.RestoreArchivedGroup(group),
                    BackupDeleteWording.DeleteArchivesCommand(group.Items.Count), () => Sidebar.DeleteArchivedGroup(group),
                    actionEnabled: groupEnabled,
                    secondEnabled: !_deleteArchiveWaitsAsDrawn,
                    actionMade: made));
                break;
            case SidebarSelection.BackupEntry(var backupId)
                when Workspace.BackupItems.FirstOrDefault(b => b.Id == backupId) is { } backup:
                ShowBackupPane(backup);
                break;
            case null when Workspace.Courses.Count == 0:
                DetailHost.Content = EmptyState("No Courses Yet",
                    "Add your first course, or start from the example course to see how everything fits together.",
                    // File ▸ New Course…'s own words (#488, mac #491 item 8): one name per command.
                    "New Course…", () => _ = SidebarPane.OpenNewCourseWizard(),
                    actionEnabled: !WorkingFolderDrive.IsAway(Workspace.WorkspacePath));
                break;
            case null:
                DetailHost.Content = EmptyState("Select a Course or Section",
                    "Choose a course to edit its settings, or a section to preview and deploy its website.",
                    null, null);
                break;
            default:
                DetailHost.Content = EmptyState("Course Not Found",
                    "Reload courses from the File menu, or choose a different working folder.", null, null);
                break;
        }
    }

    /// <summary>
    /// The backup or archived pane's Restore… button as last drawn, and the
    /// keyboard focus it held when it was greyed (#911, review 3's LOW; the
    /// archived pane since #899 W8b-19b3). The entry id carries its kind
    /// ("backup:" or "archived:"), so a backup and an archive never share one.
    /// </summary>
    private Button? _restorePaneButton;

    /// <summary>Whether the archive's or the group's page on show was drawn with its Delete greyed (#1257).</summary>
    private bool _deleteArchiveWaitsAsDrawn;
    /// <summary>What the page on show said of the materials: the drive can come back while something else still greys Restore (#1257).</summary>
    private MaterialsHold _restorePaneHold;
    /// <summary>The line on an archive's page that the folder for its materials decides, and where it is drawn (#1257).</summary>
    private readonly ArchivedItemLine _archivedLine = new();
    private TextBlock? _archivedLineShown;
    private string? _restoreFocusEntryId;
    private FocusState _restoreFocus = FocusState.Unfocused;

    private void ForgetRestoreFocus()
    {
        _restoreFocusEntryId = null;
        _restoreFocus = FocusState.Unfocused;
    }

    /// <summary>
    /// Draws a backup's pane. It is drawn again whenever every Restore…
    /// greys or ungreys (a question asked or answered, a restore's zip
    /// started or finished, a Rename folder of the course begun or ended),
    /// through <see cref="ShowRestorePane"/>, and a replaced or greyed button takes the
    /// keyboard focus with it, so a teacher who pressed Restore… from the
    /// keyboard would come back to nothing focused. So the focus the old
    /// button held is kept for this backup while the button is greyed and
    /// given to the new button, in the same FocusState, once it is enabled
    /// and in the tree (its Loaded event). Choosing any other row forgets it.
    /// </summary>
    private void ShowBackupPane(BackupItem backup)
    {
        // And while a Rename folder of the course runs (#899 W8b-19b2b, the
        // mac's MainWindowView 214, restoreOfABackupWaits); no reason shown, as on the mac.
        bool enabled = BackupRestoreEnabled(backup);
        ShowRestorePane("backup:" + backup.Id, enabled, made => EmptyState(backup.Title, "",
            "Restore…", () => Sidebar.ConfirmRestoreBackup(backup),
            BackupDeleteWording.DeleteBackupsCommand(1), () => Sidebar.DeleteBackup(backup),
            actionEnabled: enabled,
            secondEnabled: !WorkingFolderDrive.IsAway(Workspace.WorkspacePath),
            actionMade: made,
            facts: backup.PaneRowsFor(Workspace.ClassNounOf(backup.CourseCode)),
            lineUnderTheFacts: MaterialsHolds.RestoreLine(Sidebar.MaterialsHoldOf(backup.CourseCode), backup.CourseCode)));
    }

    /// <summary>One backup as rows (ruling 200, page nine 6a): each label beside its value, the values lined up.</summary>
    private static Grid FactRows(IReadOnlyList<(string Label, string Value)> facts)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(grid, "backupFacts");
        for (int row = 0; row < facts.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = facts[row].Label, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Right };
            var value = new TextBlock { Text = facts[row].Value, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, row);
            Grid.SetRow(value, row);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }
        return grid;
    }

    /// <summary>Whether a backup's pane draws its Restore… enabled: no question or zip, and no Rename folder of its course.</summary>
    private bool BackupRestoreEnabled(BackupItem backup)
    {
        bool enabled = !Sidebar.RestoreWaits(backup.CourseCode) && !Sidebar.RenameHolds(SubjectMenuRules.Row.Backup, backup.CourseCode) && Sidebar.MaterialsHoldOf(backup.CourseCode) == MaterialsHold.None;
        return enabled;
    }

    /// <summary>Whether an archive's pane draws its Restore enabled: nothing under way that a restore of its course waits for (#1162).</summary>
    private bool ArchivedRestoreEnabled(ArchivedItem item)
    {
        bool archivedEnabled = !CourseActivity.ASectionWithoutItsCourse(item, Workspace.Courses) && !Sidebar.RestoreWaits(item.CourseCode) && !Sidebar.RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode) && MaterialsHolds.OnRestoring(item, Workspace.Courses) == MaterialsHold.None;
        return archivedEnabled;
    }

    /// <summary>The line under the name on an archive's page: why Restore is greyed, or how to get its materials (#1257), or the usual one.</summary>
    private string LineOfAnArchive(ArchivedItem item)
    {
        if (CourseActivity.ASectionWithoutItsCourse(item, Workspace.Courses)) return RestoreWholeCourseWording.SectionNeedsItsCourse(item.CourseCode);
        return MaterialsHolds.RestoreLine(MaterialsHolds.OnRestoring(item, Workspace.Courses), item.CourseCode)
               ?? _archivedLine.Text(item, ArchivedItemLine.CourseThere(item, Workspace.Courses),
                                     usual: $"{item.Subtitle}. It is not part of your courses until you restore it.");
    }

    /// <summary>
    /// Compares the archive whose page is shown with its course's materials
    /// folder, when the page is shown and when this window comes to the front
    /// (<c>backups.materials.restoreFromArchived</c>). Only the line changes:
    /// the page is not drawn again, and the keyboard focus stays.
    /// </summary>
    private async Task LookAtTheArchivesMaterials(bool again)
    {
        if (ArchiveOnShow() is not { } item) return;
        bool isAnswered = await _archivedLine.Look(item, ArchivedItemLine.CourseThere(item, Workspace.Courses), again);
        if (isAnswered && !IsClosed && ArchiveOnShow() is { } shown && shown.FilePath == item.FilePath && _archivedLineShown is { } line)
            line.Text = LineOfAnArchive(shown);
    }

    private ArchivedItem? ArchiveOnShow() =>
        Workspace.Selection is SidebarSelection.ArchivedEntry(var id) ? Workspace.ArchivedItems.FirstOrDefault(a => a.Id == id) : null;

    /// <summary>What a backup's or an archived course's page says of the materials (#1257), or null where neither is shown.</summary>
    private MaterialsHold? MaterialsHoldOfThePane() => Workspace.Selection switch
    {
        SidebarSelection.BackupEntry(var id) when Workspace.BackupItems.FirstOrDefault(b => b.Id == id) is { } backup => Sidebar.MaterialsHoldOf(backup.CourseCode),
        SidebarSelection.ArchivedEntry(var id) when Workspace.ArchivedItems.FirstOrDefault(a => a.Id == id) is { } item => MaterialsHolds.OnRestoring(item, Workspace.Courses),
        _ => null,
    };

    /// <summary>
    /// Whether the backup or archived pane on show would now draw its
    /// Restore… otherwise than it did. Only then does a Rename folder's change
    /// notice draw it again, so a rename of another course leaves the pane,
    /// and the keyboard focus on its Delete Backup, alone (#899 W8b-19b review 1,
    /// LOW 3). False when no such pane is shown.
    /// </summary>
    private bool RestorePaneIsStale()
    {
        if (MaterialsHoldOfThePane() is { } hold && hold != _restorePaneHold) return true;
        bool enabled;
        switch (Workspace.Selection)
        {
            case SidebarSelection.BackupEntry(var backupId)
                when Workspace.BackupItems.FirstOrDefault(b => b.Id == backupId) is { } backup:
                enabled = BackupRestoreEnabled(backup);
                break;
            case SidebarSelection.ArchivedEntry(var id)
                when Workspace.ArchivedItems.FirstOrDefault(a => a.Id == id) is { } item:
                enabled = ArchivedRestoreEnabled(item);
                if (Sidebar.DeleteArchiveWaits(item) != _deleteArchiveWaitsAsDrawn) return true;
                break;
            case SidebarSelection.ArchivedGroup
                when Sidebar.ArchivedGroupNamed(Workspace.Selection) is { } group:
                enabled = !Sidebar.RestoreOfAnArchivedGroupWaits(group);
                if (Sidebar.DeleteArchivedGroupWaits(group) != _deleteArchiveWaitsAsDrawn) return true;
                break;
            default:
                return false;
        }
        return _restorePaneButton?.IsEnabled != enabled;
    }

    /// <summary>
    /// Draws a backup's or an archive's pane, carrying its Restore…'s keyboard
    /// focus across a greying (see <see cref="ShowBackupPane"/>): the focus the
    /// old button held is kept for this entry while the button is greyed and
    /// given to the new one, in the same FocusState, once it is enabled and in
    /// the tree. <paramref name="drawn"/> makes the pane, handing its Restore…
    /// button to the callback it is given.
    /// </summary>
    private void ShowRestorePane(string entryId, bool enabled, Func<Action<Button>, UIElement> drawn)
    {
        if (_restoreFocusEntryId != entryId) ForgetRestoreFocus();
        if (_restorePaneButton is { } old && old.FocusState != FocusState.Unfocused
            && DetailHost.Content is DependencyObject shown && IsUnder(old, shown))
        {
            _restoreFocusEntryId = entryId;
            _restoreFocus = old.FocusState;
        }
        _restorePaneButton = null;
        _restorePaneHold = MaterialsHoldOfThePane() ?? MaterialsHold.None;
        DetailHost.Content = drawn(made => _restorePaneButton = made);
        if (enabled && _restoreFocus != FocusState.Unfocused && _restorePaneButton is { } restore)
        {
            // Remembered until this button has loaded and is given it (873-9b): a pane drawn again, greyed, before it
            // loads (a one-section restore's zip, marked as its question goes) keeps the focus for the next one.
            FocusState give = _restoreFocus;
            void GiveFocus(object sender, RoutedEventArgs args)
            {
                restore.Loaded -= GiveFocus;
                if (!ReferenceEquals(_restorePaneButton, restore) || !restore.IsEnabled) return;
                ForgetRestoreFocus();
                restore.Focus(give);
            }
            restore.Loaded += GiveFocus;
        }
    }

    private static bool IsUnder(DependencyObject element, DependencyObject root)
    {
        for (DependencyObject? at = element; at is not null; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at))
            if (ReferenceEquals(at, root)) return true;
        return false;
    }

    /// <summary>
    /// A centred title, a sentence, and up to two buttons — the second only
    /// ever beside a first: the accented one is the thing this pane is for,
    /// the plain one beside it the other thing a teacher might have come here
    /// to do (the mac's own archived and
    /// backup panes, `Restore…` prominent and `Delete …` plain).
    /// </summary>
    private UIElement EmptyState(string title, string description, string? actionLabel, Action? action,
                                        string? secondLabel = null, Action? secondAction = null,
                                        bool actionEnabled = true, Action<Button>? actionMade = null, bool secondEnabled = true,
                                        IReadOnlyList<(string Label, string Value)>? facts = null, string? lineUnderTheFacts = null,
                                        Action<TextBlock>? descriptionMade = null)
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8,
            MaxWidth = 460,
        };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 22,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        if (facts is not null)
        {
            panel.Children.Add(FactRows(facts));
            if (lineUnderTheFacts is not null)
            {
                var line = new TextBlock { Text = lineUnderTheFacts, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7 };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(line, "backupMaterialsLine");
                panel.Children.Add(line);
            }
        }
        else
        {
            var line = new TextBlock
            {
                Text = description,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Opacity = 0.7,
            };
            descriptionMade?.Invoke(line);
            panel.Children.Add(line);
        }
        if (actionLabel is not null && action is not null)
        {
            var button = new Button
            {
                Content = actionLabel,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = Application.Current.Resources["AccentButtonStyle"] as Style,
                Margin = new Thickness(0, 8, 0, 0),
                IsEnabled = actionEnabled,
            };
            button.Click += (_, _) => WhenTheFolderIsThere(action);   // every one needs it (#1068, ruling 225.5)
            actionMade?.Invoke(button);
            if (secondLabel is not null && secondAction is not null)
            {
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 0),
                };
                button.Margin = new Thickness(0);
                var second = new Button { Content = secondLabel, IsEnabled = secondEnabled };
                second.Click += (_, _) => WhenTheFolderIsThere(secondAction);
                row.Children.Add(button);
                row.Children.Add(second);
                panel.Children.Add(row);
            }
            else
            {
                panel.Children.Add(button);
            }
        }
        return panel;
    }

    // ---- Menu commands ---------------------------------------------------

    public async void OpenWorkingFolder_Click(object sender, RoutedEventArgs e)
    {
        // Looped, because "Choose a Different Folder…" in the synced-folder
        // note reopens the OS picker rather than stranding the teacher on the
        // picker view: they have already said what they want. Cancelling the
        // picker ends the loop.
        while (true)
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            if (IsTheOpenFolder(folder.Path))
            {
                // A restore, not a choice: the notice form, never the
                // picker's — and a notice already showing stays exactly as it
                // is, so their courses are not hidden behind the picker.
                Workspace.ChooseWorkspace(folder.Path);
                return;
            }
            switch (await SyncedFolderChoiceAsync(folder.Path))
            {
                case SyncedFolderChoice.GoAhead:
                    Workspace.ChooseWorkspace(folder.Path);
                    ShowSyncNoticeIfNeeded();
                    return;
                case SyncedFolderChoice.ChooseAnother:
                    continue;
            }
        }
    }

    // ---- A working folder a cloud service keeps in sync -------------------
    //
    // Explained, never refused — contracts/shared-rules.json ->
    // cloudSyncedFolders. Two moments: a choice at the picker for a folder
    // just chosen (a dialog, two buttons, neither the default), and a quiet
    // notice for a folder the window restored (the InfoBar under the menu
    // bar). Going ahead from either is remembered for that folder. The one
    // question both moments ask — should this folder be talked about at all
    // — is answered in ONE place, SyncNoteWanted, so the two cannot drift.

    private enum SyncedFolderChoice { GoAhead, ChooseAnother }

    /// <summary>
    /// Folders a note has been SHOWN for in this process, keyed by resolved
    /// path, so a second window on the same folder does not repeat it before
    /// the teacher has answered. Added only once a note is actually on
    /// screen — a dialog that could not be shown must not count as told. The
    /// remembered answer itself is in <see cref="AppSettings.AcceptedSyncedFolders"/>.
    /// </summary>
    private static readonly HashSet<string> _syncNoticedThisProcess = new(StringComparer.OrdinalIgnoreCase);

    // Both of these used to be this window's own private idea of folder
    // sameness, and the view model had a second, ORDINAL one. Two notions of
    // "the same folder" is one too many: re-choosing the open folder answered
    // "yes, the same" here and "no, a change" there, and the change path
    // stopped the container of the folder still on screen (#162). One rule,
    // in Plantoir.Core.Models.WorkingFolder, and everything asks it.
    private static string ResolvedFolder(string path) => WorkingFolder.Resolved(path);

    private bool IsTheOpenFolder(string path) =>
        WorkingFolder.IsTheSame(Workspace.WorkspacePath, path);

    /// <summary>
    /// The service to name, or null when there is nothing to say: the folder
    /// is not synced, was already accepted, has already had its note in this
    /// process (in any window), or cannot be used anyway — neither a working
    /// folder nor empty, so the teacher is about to choose again, and a note
    /// about a folder they cannot use is noise beside the guidance that says
    /// what to choose. The mac's <c>noticeCloudSync</c>, in one place.
    /// </summary>
    private static string? SyncNoteWanted(string path)
    {
        if (CloudSyncedFolder.ServiceFor(path) is not { } service) return null;
        if (App.Settings.HasAcceptedSyncFor(path)) return null;
        if (_syncNoticedThisProcess.Contains(ResolvedFolder(path))) return null;
        if (Plantoir.Core.Models.Workspace.Classify(path) == WorkspaceState.Unrecognized) return null;
        return service;
    }

    /// <summary>The picker moment.</summary>
    private async Task<SyncedFolderChoice> SyncedFolderChoiceAsync(string path)
    {
        if (SyncNoteWanted(path) is not { } service) return SyncedFolderChoice.GoAhead;

        // The path FIRST, then the headline, then the explanation: the
        // sentences say "this folder", and a teacher reads that and looks for
        // which folder. The dialog's own title stays empty for that reason.
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        body.Children.Add(new TextBlock
        {
            Text = CloudSyncWording.Headline(service),
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"],
        });
        foreach (string paragraph in CloudSyncWording.Explanation(service))
            body.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap });

        var dialog = new ContentDialog
        {
            Content = new ScrollViewer { Content = body, MaxHeight = 440 },
            PrimaryButtonText = CloudSyncWording.UseAnywayButton,
            CloseButtonText = CloudSyncWording.ChooseDifferentFolderButton,
            XamlRoot = Content.XamlRoot,
        };
        // Neither button is the default: this is the one moment the choice
        // is free, and a Return pressed out of habit must not decide it. The
        // focus starts on Choose a Different Folder, so Enter is that (#979).
        DialogButtons.AskWithNoDefault(dialog);
        AutomationProperties.SetAutomationId(dialog, "syncedFolderChoice");
        ContentDialogResult answer;
        try { answer = await DialogButtons.ShowAsync(dialog); }
        catch (Exception ex)
        {
            // A dialog that could not be shown (another dialog holds the one
            // slot WinUI allows) must not block the folder — "explained,
            // never refused" — and must not be recorded as told, either.
            App.LogDiagnostic($"synced-folder dialog: {ex.Message}");
            return SyncedFolderChoice.GoAhead;
        }
        // Told, now — the line the contract asks for carries the service and
        // the folder, which the trail redacts on the way in.
        _syncNoticedThisProcess.Add(ResolvedFolder(path));
        ActivityTrail.Note(ActivityTrail.Event.SyncedFolderNoticed,
            $"noticed that the folder just chosen is kept in sync with {service} — {path}");
        // Escape or the close box are read as "choose a different folder":
        // the teacher arrived from the picker and gets it back.
        if (answer != ContentDialogResult.Primary) return SyncedFolderChoice.ChooseAnother;

        RememberSyncAccepted(path, service, "chose to use the folder anyway");
        return SyncedFolderChoice.GoAhead;
    }

    private void RememberSyncAccepted(string path, string service, string how)
    {
        App.Settings.RememberAcceptedSyncFor(path);
        try { App.Settings.Save(); } catch (Exception ex) { App.LogDiagnostic($"settings: {ex.Message}"); }
        ActivityTrail.Note(ActivityTrail.Event.SyncedFolderAccepted,
            $"{how} — a folder kept in sync with {service} — {path}");
        // Once is information; twice is nagging: a notice still open in
        // another window on the same folder goes with this answer.
        App.HideSyncNoticesFor(path, except: this);
    }

    private string? _syncNoticeService;
    private string? _syncNoticePath;

    /// <summary>
    /// The restored moment: the headline, the one-line summary, a way to open
    /// the full explanation in place, and a button to dismiss it — once per
    /// folder, in this window or any other. Called whenever a working folder
    /// is adopted, because folders move into cloud services after they are
    /// made and the check costs nothing.
    /// </summary>
    public void ShowSyncNoticeIfNeeded()
    {
        // Forget the previous notice BEFORE closing it: Closed fires for a
        // programmatic close too, and must not read as the teacher dismissing
        // a note about the folder this window has just moved on from.
        _syncNoticeService = null;
        _syncNoticePath = null;
        SyncNotice.IsOpen = false;
        if (Workspace.WorkspacePath is not { } path) return;
        if (SyncNoteWanted(path) is not { } service) return;

        _syncNoticeService = service;
        _syncNoticePath = path;
        SyncNotice.Title = CloudSyncWording.Headline(service);
        SyncNotice.Message = CloudSyncWording.Summary;
        SyncNoticeDetails.Children.Clear();
        foreach (string paragraph in CloudSyncWording.Explanation(service))
            SyncNoticeDetails.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap });
        SyncNoticeDetails.Visibility = Visibility.Collapsed;
        SyncNoticeDetailsButton.Content = CloudSyncWording.ShowDetailsButton;
        SyncNoticeDismissButton.Content = CloudSyncWording.DismissNoticeButton;
        SyncNotice.IsOpen = true;
        _syncNoticedThisProcess.Add(ResolvedFolder(path));
        ActivityTrail.Note(ActivityTrail.Event.SyncedFolderNoticed,
            $"noticed that the working folder is kept in sync with {service} — {path}");
    }

    /// <summary>
    /// Another window answered for this folder, or this one's set-up went
    /// ahead: the notice leaves without being counted as a dismissal.
    /// </summary>
    public void HideSyncNoticeFor(string path)
    {
        if (_syncNoticePath is not { } shown) return;
        if (!WorkingFolder.IsTheSame(shown, path)) return;
        _syncNoticeService = null;
        _syncNoticePath = null;
        SyncNotice.IsOpen = false;
    }

    /// <summary>
    /// Setting up an empty synced folder IS going ahead: the notice showing
    /// over the picker's guidance is answered by the set-up, not left
    /// floating over the freshly set-up window.
    /// </summary>
    public void SyncNoticeAnsweredBySetUp()
    {
        if (_syncNoticeService is not { } service || _syncNoticePath is not { } path) return;
        _syncNoticeService = null;
        _syncNoticePath = null;
        SyncNotice.IsOpen = false;
        RememberSyncAccepted(path, service, "set up the folder");
    }

    private void SyncNoticeDetails_Click(object sender, RoutedEventArgs e)
    {
        bool showing = SyncNoticeDetails.Visibility == Visibility.Visible;
        SyncNoticeDetails.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;
        SyncNoticeDetailsButton.Content = showing ? CloudSyncWording.ShowDetailsButton : CloudSyncWording.HideDetailsButton;
    }

    private void SyncNoticeDismiss_Click(object sender, RoutedEventArgs e) => SyncNotice.IsOpen = false;

    /// <summary>Dismissing — "Got It" or the close box — IS going ahead: remembered for the folder.</summary>
    private void SyncNotice_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (_syncNoticeService is not { } service || _syncNoticePath is not { } path) return;
        _syncNoticeService = null;
        _syncNoticePath = null;
        RememberSyncAccepted(path, service, "dismissed the note about the working folder");
    }

    private async void ReportProblem_Click(object sender, RoutedEventArgs e) => await ShowReportDialogs(null);

    /// <summary>
    /// #1084: the report offered after a run ended by itself, once the first
    /// window is up and never over another dialog: if one is open, it waits
    /// for that one to close.
    /// </summary>
    private void OfferTheReportWhenFree()
    {
        if (App.PendingReportOffer is not { } offer || Content?.XamlRoot is not { } xamlRoot) return;
        foreach (var popup in Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
        {
            if (popup.Child is ContentDialog)
            {
                void Retry(object? sender, object args)
                {
                    popup.Closed -= Retry;
                    OfferTheReportWhenFree();
                }
                popup.Closed += Retry;
                return;
            }
        }
        App.PendingReportOffer = null;
        _ = ShowReportDialogs(offer);
    }

    /// <summary>
    /// Help ▸ Report a Problem… (<paramref name="offer"/> null) and the offer
    /// after a crash or End task: one code, the contract's words
    /// (<see cref="ReportOffer"/>). After the save a second dialog stays
    /// until Done, with the address as a link and Show in File Explorer.
    /// </summary>
    private async Task ShowReportDialogs(EndedByItself.Offer? offer)
    {
        if (offer is not null) ReportOffer.NoteOffered(offer.Run);
        var store = ProblemReportStore.Standard;
        if (!store.HasAnythingToReport)
        {
            if (offer is not null)
            {
                ReportOffer.NoteAnswered(ReportOffer.NothingToReport);
                return;
            }
            await SayThereIsNothingToReport();
            return;
        }

        var contentPanel = new StackPanel { Spacing = 12 };
        string text = ReportOffer.UsualParagraphs;
        if (offer is not null) text = ReportOffer.HappenedParagraph(offer.EndedAt) + "\n\n" + text;
        contentPanel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

        CheckBox? promptCheckbox = null;
        if (store.HasAssistantPrompts)
        {
            promptCheckbox = new CheckBox
            {
                Content = ProblemReportBuilder.IncludePromptsLabel,
                IsChecked = false,
            };
            contentPanel.Children.Add(promptCheckbox);
        }

        var dialog = new ContentDialog
        {
            Title = ReportOffer.Title(offer?.Ending),
            Content = contentPanel,
            PrimaryButtonText = ReportOffer.SaveReportButton,
            CloseButtonText = offer is null ? ReportOffer.CancelButton : ReportOffer.NotNowButton,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };

        DialogHelp.Give(dialog, DialogHelpPages.Report);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            if (offer is not null) ReportOffer.NoteAnswered(ReportOffer.NotNow);
            return;
        }

        bool includePrompts = promptCheckbox?.IsChecked == true;

        var picker = new Windows.Storage.Pickers.FileSavePicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker,
            WinRT.Interop.WindowNative.GetWindowHandle(this));
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Desktop;
        picker.FileTypeChoices.Add("Zip Archive", new List<string> { ".zip" });
        picker.SuggestedFileName = ProblemReportBuilder.SuggestedFileName(DateTime.Now).Replace(".zip", "");

        var file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            if (offer is not null) ReportOffer.NoteAnswered(ReportOffer.SavePanelClosed);
            return;
        }

        string chosen = file.Path;
        ProblemReportBuilder.SaveEnding ending = await Task.Run(() => new ProblemReportBuilder(store).SaveAt(chosen, includePrompts));
        if (ending == ProblemReportBuilder.SaveEnding.NothingToReport)
        {
            if (offer is not null) ReportOffer.NoteAnswered(ReportOffer.NothingToReport);
            await SayThereIsNothingToReport();
            return;
        }
        if (ending == ProblemReportBuilder.SaveEnding.CouldNotBeSaved)
        {
            if (offer is not null) ReportOffer.NoteAnswered(ReportOffer.CouldNotBeSaved);
            await ShowOnceTheOtherDialogHasGone(() => DialogHelp.With(new ContentDialog
            {
                Title = ReportOffer.CouldNotBeSavedTitle,
                Content = "Nothing was written. Try saving it somewhere else — your Desktop is usually a safe choice.",
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = Content.XamlRoot,
            }, DialogHelpPages.Report));
            return;
        }
        if (offer is not null) ReportOffer.NoteAnswered(ReportOffer.Saved(file.Name));

        if (IsClosed) return;

        var savedPanel = new StackPanel { Spacing = 12 };
        savedPanel.Children.Add(new TextBlock { Text = ReportOffer.SavedText(file.Name), TextWrapping = TextWrapping.Wrap });
        savedPanel.Children.Add(new HyperlinkButton
        {
            Content = ProblemReportBuilder.SupportEmail,
            NavigateUri = ProblemReportBuilder.SupportMailUri,
            Padding = new Thickness(0),
        });
        var savedDialog = new ContentDialog
        {
            Title = ReportOffer.SavedTitle,
            Content = savedPanel,
            PrimaryButtonText = ReportOffer.ShowInFileExplorerButton,
            CloseButtonText = ReportOffer.DoneButton,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        DialogHelp.Give(savedDialog, DialogHelpPages.Report);
        // Show in File Explorer leaves the dialog open: it stays until Done.
        savedDialog.PrimaryButtonClick += (_, args) =>
        {
            args.Cancel = true;
            FolderActions.ShowInFileExplorer(chosen);
        };
        await ShowOnceTheOtherDialogHasGone(() => savedDialog);
    }

    /// <summary>One of the report's last dialogs, in its turn; not shown in a window that closed meanwhile.</summary>
    private Task ShowOnceTheOtherDialogHasGone(Func<ContentDialog> make) =>
        DialogGate.ShowInTurnAsync(make, () => IsClosed ? null : Content?.XamlRoot, () => !IsClosed);

    private Task SayThereIsNothingToReport() => ShowOnceTheOtherDialogHasGone(() => DialogHelp.With(new ContentDialog
    {
        Title = ReportOffer.NothingToReportYetTitle,
        Content = "Plantoir has not run any tasks or recorded any actions on this computer yet, so there is nothing to gather.",
        CloseButtonText = "OK",
        DefaultButton = ContentDialogButton.Close,
        XamlRoot = Content.XamlRoot,
    }, DialogHelpPages.Report));

    /// <summary>
    /// File ▸ Settings…: the one Settings window (#491), on the section last
    /// chosen. A window rather than a dialog — see <see cref="SettingsWindow"/>.
    /// </summary>
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsWindow.Show(SettingsWindow.LastChosen());

    private async void About_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AboutDialog { XamlRoot = Content.XamlRoot };
        await dialog.ShowAsync();
    }

    // ---- Following what the detail pane shows (#488) -----------------------

    private SectionDetailView? _trackedDetail;

    /// <summary>
    /// The menu bar's Preview, Deploy and View items follow the section window
    /// on screen: one subscription, let go of when it is replaced.
    /// </summary>
    private void TrackDetailForMenus()
    {
        if (_trackedDetail is { } previous) previous.PreviewChromeChanged -= DetailChanged;
        _trackedDetail = DetailHost.Content as SectionDetailView;
        if (_trackedDetail is { } current) current.PreviewChromeChanged += DetailChanged;
        ApplyMenuEnablement();
    }

    private void DetailChanged(object? sender, EventArgs e) => ApplyMenuEnablement();
}

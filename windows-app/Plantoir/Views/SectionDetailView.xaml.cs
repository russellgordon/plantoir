using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// One section: preview it in an embedded browser, publish it, watch either
/// as a layered progress task. Created fresh per selection so the preview's
/// runner and leases never leak between sections. The DEPLOY is not the
/// view's: it is the section's <see cref="SectionDeployRun"/>, owned by the
/// app, so coming back to a section mid-deploy shows that deploy (#728, the
/// mac's #706; <c>shared-rules.json</c> → <c>returningToASectionMidDeploy</c>).
/// </summary>
public sealed partial class SectionDetailView : UserControl
{
    private readonly MainWindow _window;
    private Course _course;
    private readonly int _sectionNumber;
    private readonly ScriptRunner _previewRunner = new(SynchronizationContext.Current);

    /// <summary>
    /// The section's deploy run (<see cref="SectionRuns"/>), keyed by the
    /// folder this view was BUILT in — the same object for every view of the
    /// section in every window, never replaced. <see cref="DeployAsync"/> takes
    /// its own run once, from the folder it checked, and uses only that.
    /// </summary>
    private readonly SectionDeployRun _deployRun;

    /// <summary>The section's deploy runner, for the readers outside <see cref="DeployAsync"/>.</summary>
    private MultiDestinationDeployRunner DeployRunner => _deployRun.Runner;

    /// <summary>
    /// The ending this view hid as it appeared — one some other view had
    /// already shown (#706's M1: a finished deploy is shown only until one view
    /// has displayed how it ended).
    /// </summary>
    private int? _endingHiddenHere;   // also the one the teacher pressed Done on (#723)
    private PreviewLeases.Lease? _lease;

    /// <summary>
    /// The working folder a preview or a deploy was STARTED in — noted where
    /// the folder is DECIDED (the two preview starts, and the deploy once its
    /// own preview stop is over), and read by everything that unwinds that
    /// work.
    ///
    /// <para>The alternative — asking <c>_window.Workspace.WorkspacePath</c>
    /// at teardown — names whatever folder the window happens to be showing
    /// by then, which is the wrong one exactly when it matters: a window
    /// pointed at a different working folder replaces the detail pane, and
    /// <c>Unloaded</c> → <see cref="StopPreview"/> is dispatched a layout pass
    /// later, with the window already naming the NEW folder. The stop would
    /// then run against a folder this view never worked in.</para>
    ///
    /// <para>Null means no work has started, so there is nothing to stop.
    /// Every reader is already guarded by a runner being live or a preview
    /// having been up, so null never reaches one of them with work
    /// outstanding.</para>
    ///
    /// <para>Mac parity: <c>SectionDetailView.swift</c> notes the folder at
    /// the same three moments rather than at appearance — see
    /// documentation/12-windows-app.md, "Which folder a teardown names".</para>
    /// </summary>
    private string? _folderThisSectionWorksIn;

    /// <summary>
    /// The working folder this view was BUILT in, and the key its lease rows
    /// are filed under. Kept separately from
    /// <see cref="_folderThisSectionWorksIn"/> and written exactly once (the
    /// compiler enforces it): a deploy started in the one render pass between
    /// a folder change and the teardown moves the WORK folder, and if the
    /// registration rode along with it the old folder's lease row would be
    /// stranded — the mac's own finding, from the review of issue #93.
    /// </summary>
    private readonly string? _folderThisSectionRegisteredIn;

    // The on-disk half of the same claims. In-memory leases are invisible to
    // the MCP server, which is a different process entirely. A DEPLOY's claims
    // are its run's (SectionDeployRun.Hold), not these: this view gives its own
    // back when it is taken off screen, and a deploy outlives it (#728).
    private WorkLease.Held? _previewWork;

    /// <summary>
    /// Held only while a build is actually running, and dropped the moment the
    /// preview server answers. The preview lease beside it lasts as long as the
    /// SERVER does, which is a different question: serving is not a conflict,
    /// building is.
    /// </summary>
    private WorkLease.Held? _buildWork;

    /// <summary>
    /// This view's preview being BUILT, on the app's own record — what the
    /// quit question counts (#231). Ends with the build claim.
    /// </summary>
    private IDisposable? _previewBuildRecord;
    /// <summary>
    /// The window's latest preview start (#928, the mac's
    /// <c>previewStartID</c>): a start parked while old stops finish runs its
    /// launcher only if it is still this one.
    /// </summary>
    private Guid? _latestPreviewStart;
    /// <summary>This page's own key in <see cref="PreviewAgainPresses"/> (#928 item 7, the mac's <c>previewAgainOwner</c>).</summary>
    private readonly Guid _previewAgainOwner = Guid.NewGuid();
    /// <summary>
    /// The site's ROOT, as the launcher announced it, while it is shown —
    /// never the page on screen (#514): the capture resolves pages against
    /// it, and the remembered path is cut from it. (The mac calls its root
    /// <c>previewRoot</c> and the page <c>previewURL</c>; here the root kept
    /// the old name.)
    /// </summary>
    private Uri? _previewUrl;
    private Uri? _lastLoadedUrl;

    /// <summary>The app's own loads in the pane, told from the teacher's (#514).</summary>
    private readonly PreviewNavigationLedger _ledger = new();
    /// <summary>The pane's browser whose moves are followed. The pane makes another when one has died (#1206).</summary>
    private Microsoft.Web.WebView2.Core.CoreWebView2? _watchedBrowser;
    private bool _isWaitingForServer;
    private CancellationTokenSource? _serverWait;

    // "Preparing to deploy" (press → RunAsync taking over, row 318a) and "the
    // question about classes dated later is up" are the RUN's since #728:
    // SectionDeployRun.IsPreparing and .IsAsking, so every view of the
    // section — in any window — sees them.

    /// <summary>
    /// Guards <see cref="RefreshPublishedMarker"/> against an out-of-order
    /// result: several triggers (window activation, a run finishing) can
    /// fire in quick succession, and a walk started before a publish must
    /// not overwrite one started after it. Mirrors the mac's generation
    /// counter — see "The refresh triggers" in documentation/05-build-pipeline.md.
    /// </summary>
    private int _publishMarkerGeneration;

    // ---- The section's problems (#734, the mac's #717) ---------------------
    //
    // The section's Problems RECORD is the one list (SectionProblems, read
    // from disk at the moments it can have changed): its tab, its sidebar
    // marker, and a line in the band at the top of this page while a new one is
    // unanswered (#991). Nothing a build found opens a dialog.

    /// <summary>True while what a repair did is on screen.</summary>
    private bool _healthDialogIsUp;

    /// <summary>The Problems tab, over the site and the console (never instead of them).</summary>
    private readonly SectionProblemsView _problemsView;

    /// <summary>Set while this view moves the tab bar itself, so its SelectionChanged is not read as the teacher's.</summary>
    private bool _settingTheTab;

    /// <summary>
    /// Set the moment this view is taken off screen, so an operation that was
    /// awaiting something slow can tell that it is now working on behalf of a
    /// section nobody is looking at.
    ///
    /// <para><b>It is not earlier than <c>IsLoaded</c>, and an earlier comment
    /// here claimed it was.</b> Both change on <c>Unloaded</c>, which WinUI
    /// dispatches rather than raising the instant
    /// <c>DetailHost.Content</c> is reassigned — so a just-replaced view
    /// briefly reports itself loaded, and this flag does not close that
    /// window. What it buys is a signal that can be checked from a background
    /// continuation without touching a XAML property, and one place to put the
    /// reason. The window is a dispatcher tick against awaits measured in
    /// seconds, which is why it is left as it is rather than replaced with a
    /// visual-tree walk.</para>
    /// </summary>
    private bool _isTornDown;

    public string CourseCode => _course.Code;
    public int SectionNumber => _sectionNumber;

    /// <summary>
    /// Raised whenever the browser-chrome state (back/forward/reload
    /// availability) may have changed, so the app's Preview menu — which
    /// tracks whichever section is currently shown — can refresh without
    /// polling. Mirrors mac's PreviewCommands, which reads the same state
    /// via @FocusedValue instead of an event.
    /// </summary>
    public event EventHandler? PreviewChromeChanged;

    /// <summary>Whether a preview is loaded at all — mirrors mac's disabling Reload when there is no controller.</summary>
    public bool HasPreview => _previewUrl is not null;
    public bool CanGoBack => HasPreview && PreviewTakesCommands && Preview.CanGoBack;
    public bool CanGoForward => HasPreview && PreviewTakesCommands && Preview.CanGoForward;

    /// <summary>Menu-bar equivalents of Back_Click/Forward_Click/Reload_Click, for the Preview menu.</summary>
    public void PreviewGoBack() { if (CanGoBack) Preview.GoBack(); }
    public void PreviewGoForward() { if (CanGoForward) Preview.GoForward(); }
    public void PreviewReload() { if (HasPreview && PreviewTakesCommands) _ = ReloadAsAppAsync(); }

    /// <summary>
    /// Whether THIS app has a deploy of the section on its way — the run
    /// preparing, running or asking its question in any window, or the
    /// in-process publish record (<see cref="SectionDeployRun.UnderWay"/>).
    /// Every reader below asks this, never a runner of its own: a view that
    /// came back mid-deploy must not offer Deploy, Preview or the links
    /// checklist (#728 plan review, finding 2).
    /// </summary>
    private bool DeployIsUnderWay => SectionDeployRun.UnderWay(_deployRun, _folderThisSectionRegisteredIn, _course.Code, _sectionNumber);

    internal bool IsBusy => _previewRunner.IsRunning || DeployIsUnderWay;
    // What "busy" means to a DEPLOY since the deploy-during-preview port: a
    // running preview no longer stands in the way (Deploy stops it itself),
    // so only a deploy already on its way does. Mac parity: deployAndWait()'s
    // check, evaluated after the stop.
    internal bool IsDeploying => DeployIsUnderWay;
    private string TitleText => $"{ReferenceCourse.ShownCode(_course)}-S{_sectionNumber}";

    /// <summary>
    /// After an Edit ▸ Undo or Redo, chosen in any window on this folder,
    /// read the courses again (#949 E4, the mac's <c>undoResultsShown</c>):
    /// this page follows the course as now listed and reads again what it
    /// reads from disk (its title, the " — Edited" marker, the Problems
    /// record). Nothing else is made again: what runs here goes on.
    /// </summary>
    internal void ShowTheUndoResult(Course course)
    {
        if (_isTornDown) return;
        _course = course;
        // E4's review, LOW 3: an Undo may change where Deploy goes.
        if (!ReferenceCourse.IsKeptForReference(course)) ShowWhereDeployGoes(course);
        _problemsView.FollowTheCourse(course);
        SectionTitle.Text = TitleText;
        LookAtTheDeployFolders();
        RefreshChrome();
        _ = RefreshPublishedMarker();
        ReadTheProblems();
        ReadTheHiddenPages();   // #991: a Dismiss taken back brings its line back here
        ReadTheCoverage();
    }

    /// <summary>The empty state's sentence, by where this course's Deploy goes.</summary>
    private void ShowWhereDeployGoes(Course course) =>
        NoPreviewDetail.Text = course.Configuration.DeploysToLocalFolder
            ? "Click Preview to build this section's website and see it here, or Deploy to copy it to your deploy folder."
            : "Click Preview to build this section's website and see it here, or Deploy to put it online.";

    public SectionDetailView(MainWindow window, Course course, int sectionNumber)
    {
        InitializeComponent();
        StatusColour.WearItsSign(ScheduledPublishNotice);
        StatusColour.WearItsSign(DeployAccountNotice);
        StatusColour.WearItsSign(DeployTokenEndNotice);
        StatusColour.WearItsSign(CustomAddressNotice);
        // #1009: the console's visible Cancel holds Escape (a preview stops at
        // once, a deploy asks "Stop the deploy?" first).
        Progress.GiveCancelTheEscapeKey();
        _window = window;
        _course = course;
        _sectionNumber = sectionNumber;
        Progress.Website = (course.Code, sectionNumber.ToString());   // whose address a deploy asks for (#1019)
        _leasesRedraw = new RedrawOnce(draw => DispatcherQueue?.TryEnqueue(() => draw()) ?? false, DrawWhatTheLeasesHold);
        // #828: the pointer reaching Deploy has the leases looked at again. The
        // frame's, since a greyed button hears no pointer.
        DeployFrame.PointerEntered += (_, _) => LeaseWatcher.LookAgain();
        _folderThisSectionRegisteredIn = window.Workspace.WorkspacePath;
        // On the interface thread, so a run made here binds its runner to it.
        _deployRun = SectionRuns.Deploy(_folderThisSectionRegisteredIn, course.Code, sectionNumber);
        SectionTitle.Text = TitleText;
        ObsidianButton.IsEnabled = FolderActions.ObsidianIsInstalled && !TheFolderIsAway;

        // #734: Website | Problems, and the Problems tab over the content.
        WebsiteTab.Text = SectionProblemsWording.TabWebsite;
        CoverageTabItem.Text = CoverageTabWording.Sentence("tabCoverage");
        ProblemsTab.Text = SectionProblemsWording.TabProblems;
        NewProblemsShow.Content = SectionProblemsWording.Show;
        NewProblemsDismiss.Content = SectionProblemsWording.Dismiss;
        HiddenPagesReview.Content = LinksChecklistWording.Review;
        HiddenPagesDismiss.Content = SectionProblemsWording.Dismiss;
        _problemsView = new SectionProblemsView(course, sectionNumber, () => _window.Workspace.WorkspacePath,
                                                row => _window.WhenTheFolderIsThere(() => _ = RepairFromTheProblemsTabAsync(row), chosen: (this, row.Id)),
                                                press => _window.WhenTheFolderIsThere(() => _ = FixWithAsync(press), chosen: (this, press)))
        {
            Visibility = Visibility.Collapsed,
        };
        ContentArea.Children.Add(_problemsView);
        PutTheWebsiteCheckAboveTheTabs();   // #1233

        // The empty-state invitation follows the course's destination —
        // "to Netlify" would be wrong twice over for a folder-publishing course.
        // A course kept for reference (#241): the Deploy button is WITHHELD,
        // not greyed — a control that can never become available is an
        // invitation to wonder what is wrong — and the empty state says what
        // the course is for instead.
        if (ReferenceCourse.IsKeptForReference(course))
        {
            DeployButton.Visibility = Visibility.Collapsed;
            DeployFrame.Visibility = Visibility.Collapsed;
            NoPreviewDetail.Text = ReferenceCourse.NeverDeployed(ReferenceCourse.ShownCode(course));
        }
        else ShowWhereDeployGoes(course);

        // Each runner is bound to the progress view exactly once — its
        // question dialog and outcome states follow whichever runner the
        // view is currently showing, chosen in RefreshChrome via Show().
        // The deploy run's leg runners are registered lazily, as each
        // becomes active — see RefreshChrome's Progress.Show call, which
        // registers idempotently. Only one leg is ever running at a time,
        // so there is never a moment a question from an un-registered leg
        // could be missed.
        Progress.Register(_previewRunner);
        _previewRunner.PropertyChanged += (_, args) =>
        {
            RefreshChrome();
            if (args.PropertyName == nameof(_previewRunner.IsRunning) && !_previewRunner.IsRunning)
            {
                _ = RefreshPublishedMarker();
                // A preview that had been serving and has ended holds the
                // course no longer (fix round ruling 2): WorkLease.LetGoWhenAServingPreviewEnds.
                _previewWork = WorkLease.LetGoWhenAServingPreviewEnds(_previewWork, _previewRunner.IsRunning,
                    _previewRunner.HasBeenServing, _previewRunner.WasClosedForADeploy, _course.Code, _sectionNumber);
            }
            // #734: the build wrote the section's Problems record — mid-build,
            // before Quartz (#153: a
            // missing front page stops the preview ever finishing, so waiting
            // for the runner to END would hold the line for ever).
            if (args.PropertyName == nameof(_previewRunner.ProblemsMarker) && _previewRunner.ProblemsMarker is not null)
            {
                ReadTheProblems();
                ReadTheCoverage(afterThisRunsMarker: true);
            }
            if (args.PropertyName == nameof(_previewRunner.IsRunning)) ReadTheCoverage();   // #811: a run starts or ends
            // #991: a run that ends has said all it will about the band. The
            // links checklist's own marker, mid-build, is the window's to follow
            // (SectionProblems.LinksMarkerArrived), whichever run printed it.
            if (args.PropertyName == nameof(_previewRunner.IsRunning) && !_previewRunner.IsRunning)
            {
                ReadTheProblems();
                ReadTheHiddenPages();
            }
            // #870: a preview that stopped at a folder it could not open says which.
            if (args.PropertyName == nameof(_previewRunner.IsRunning) && !_previewRunner.IsRunning)
                _ = SayAFolderThatCouldNotBeOpenedAsync();
        };
        // The section's deploy run is SHARED (#728), so it is hooked on Loaded
        // and let go on Unloaded (OnLoaded / OnUnloaded): a view taken off
        // screen and left subscribed would be kept alive by the run for good
        // and would go on deciding the links checklist.
        Preview.CoreWebView2Initialized += (_, args) =>
        {
            if (args.Exception is not null) return;
            HandPagesToTheBrowser();
            AskWhereToSaveACircuit();
            WatchTheTeachersNavigations();
        };
        Preview.NavigationCompleted += (_, args) =>
        {
            // The print shim again, on the page now showing (#496): a
            // registration made while the very first navigation was already
            // under way may miss that one document.
            if (args.IsSuccess && Preview.CoreWebView2 is { } core)
                core.ExecuteScriptAsync(PreviewBrowserHandoff.PrintShim).AsTask().ContinueWith(_ => { }, TaskScheduler.Default);
            // For a test run ONLY (--state-dir): what the preview pane actually
            // loaded, readable through UI Automation, so the UI suite can tell
            // the teacher's page from a blank one, an error page or another
            // folder's port (bundle 11, V2). Never in a teacher's run: a screen
            // reader would read an address aloud. On Open in Browser, not on the
            // WebView2: the web view's automation peer hands its properties to
            // Chromium, and an ItemStatus set on it was measured EMPTY.
            if (AppDataRoot.IsRedirected)
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(BrowserButton,
                    $"{(args.IsSuccess ? "loaded" : "failed")} {args.HttpStatusCode} {Preview.Source}");
            RefreshChrome();
        };
        _window.Activated += OnWindowActivated;
        // #514: the pointer has to reach the button, or focus it, to press
        // it — so Alt is read again there too (MainWindow.Modifier.cs).
        PreviewButton.PointerEntered += (_, _) => _window.ReadTheModifierAgain();
        // #889 offeredWhen: the pointer reaches the button (lane B review, low 2).
        // The frame's, since a greyed button hears no pointer.
        BrowserFrame.PointerEntered += (_, _) => ReadTheOfferAgain();
        PreviewButton.GotFocus += (_, _) => _window.ReadTheModifierAgain();
        // Anything last night's scheduled deploy found. It ran with the app
        // closed, so this is the first moment there is anywhere to say it.
        // On Loaded rather than in the constructor: presenting needs a
        // XamlRoot, and the view has none until it is in the tree.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        // #889: Open in Browser beside the folder button under a finished folder deploy.
        Progress.OpenDeployedFolder = () => OpenDeployedFolder(DeployedFolderFrom.Result);
        // #723: the message that Cloudflare has no room. Done hides this
        // ending here, as one some view had already shown, never the next.
        Progress.WorkingFolder = () => _window.Workspace.WorkspacePath;
        Progress.OnDoneWithTheFullAccount = () =>
        {
            _endingHiddenHere = _deployRun.Endings;
            RefreshChrome();
        };
        RefreshChrome();
        _ = RefreshPublishedMarker();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // #473: the buttons follow the folder's readiness as the copy of
        // the tools starts and ends. Subscribed here and let go on
        // Unloaded: the event is static, and a view is replaced on every
        // change of selection, so one left subscribed is rooted for good.
        ToolchainReadiness.Changed -= OnReadinessChanged;
        ToolchainReadiness.Changed += OnReadinessChanged;
        // #514: the button's title follows File ▸ Settings ▸ Preview live.
        AppSettings.PreviewOpensAtChanged -= OnPreviewOpensAtChanged;
        AppSettings.PreviewOpensAtChanged += OnPreviewOpensAtChanged;
        // #728: the section's deploy, whoever in this app started it. Coming
        // back asks the run and starts NOTHING (selectingStartsALauncher).
        _deployRun.PropertyChanged -= OnDeployRunChanged;
        _deployRun.PropertyChanged += OnDeployRunChanged;
        _deployRun.Runner.PropertyChanged -= OnDeployRunnerChanged;
        _deployRun.Runner.PropertyChanged += OnDeployRunnerChanged;
        // An ending some view has already shown is hidden here — decided
        // BEFORE this view takes anything, or it would hide its own (#706, M1).
        _endingHiddenHere = _deployRun.EndingToHideOnAppearing();
        TakeWhatTheDeployLeft();
        // #734: the section's Problems record, whoever built it — a scheduled
        // deploy, the assistant, the MCP server, a terminal. Subscribed
        // here and let go on Unloaded: the event is static.
        SectionProblems.Changed -= OnProblemsChanged;
        SectionProblems.Changed += OnProblemsChanged;
        // #1233: the section's website check, whichever view began it. Held
        // for the life of the app, so let go on Unloaded.
        WebsiteChecks.Shared.Changed -= OnWebsiteCheckMoved;
        WebsiteChecks.Shared.Changed += OnWebsiteCheckMoved;
        ShowTheWebsiteCheck();
        // #889: a deployed folder shown or stopped (from any place, or on its own).
        DeployedFolderShows.Shared.Changed -= OnDeployedFolderShowsChanged;
        DeployedFolderShows.Shared.Changed += OnDeployedFolderShowsChanged;
        // #1068: a change left part way, settled, or being settled. Static, so let go on Unloaded.
        ChangesLeftPartWay.Current.Changed -= OnChangesLeftPartWayChanged;
        ChangesLeftPartWay.Current.Changed += OnChangesLeftPartWayChanged;
        ShowTheChangeLeftPartWay();
        // #899 W8b-19b2: a Rename folder's claim beginning or ending greys or
        // ungreys Preview and Deploy. Static, so let go on Unloaded.
        CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;
        CourseActivity.FolderRenameChanged += OnFolderRenameChanged;
        // #991: a deploy of any section of the course greys Review…, as it
        // greys the menu's item. Static, so let go on Unloaded.
        CourseActivity.PublishChanged -= OnPublishChanged;
        CourseActivity.PublishChanged += OnPublishChanged;
        // And the assistant's window starting or ending a turn, or its server
        // going: its deploy is another process's, and ends with one of these.
        AssistActivity.Changed -= OnPublishChanged;
        AssistActivity.Changed += OnPublishChanged;
        CourseActivity.AssistChanged -= OnPublishChanged;
        CourseActivity.AssistChanged += OnPublishChanged;
        // #1152: another program's deploy or build of the course beginning or
        // ending, with this window still in front. Static, let go on Unloaded.
        LeaseWatcher.Changed -= OnLeasesChanged;
        LeaseWatcher.Changed += OnLeasesChanged;
        // #949 E2b: an Undo or Redo of this copy beginning or ending greys or
        // ungreys Preview and Deploy. Static, so let go on Unloaded.
        CourseActivity.UndoHoldsChanged -= OnUndoHoldsChanged;
        CourseActivity.UndoHoldsChanged += OnUndoHoldsChanged;
        // 873-9d3: this app's copy of the course (9d1's mark) beginning or
        // ending greys or ungreys Preview and Deploy. Static, so let go on Unloaded.
        SidebarPane.CopyMarkChanged -= OnCopyMarkChanged;
        SidebarPane.CopyMarkChanged += OnCopyMarkChanged;
        // #986: a deploy folder found gone or back greys or ungreys Deploy, and
        // a drive coming or going has it looked at. Static, so let go on Unloaded.
        DeployFolders.Looks.Changed -= OnDeployFoldersLookedAt;
        DeployFolders.Looks.Changed += OnDeployFoldersLookedAt;
        // #1129: an account or a token given, changed or turned away greys or
        // ungreys Deploy. Static, so let go on Unloaded.
        DeployTokenStates.Shared.Changed -= OnDeployAccountsChanged;
        DeployTokenStates.Shared.Changed += OnDeployAccountsChanged;
        AppSettings.CloudflareAccountIdChanged -= OnDeployAccountsChanged;
        AppSettings.CloudflareAccountIdChanged += OnDeployAccountsChanged;
        Services.DriveChanges.Changed -= LookAtTheDeployFolders;
        Services.DriveChanges.Changed += LookAtTheDeployFolders;
        // #1068: and the working folder's own drive, which the window has looked at.
        WorkingFolderDrive.Looks.Changed -= OnTheFoldersDriveLookedAt;
        WorkingFolderDrive.Looks.Changed += OnTheFoldersDriveLookedAt;
        _folderWasAway = TheFolderIsAway;
        LookAtTheDeployFolders();
        ReadTheOfferAgain();   // #889 offeredWhen: the section shows
        FollowTheCoverage(true);
        ShowTheProblems();
        ReadTheProblems();
        RefreshChrome();
        TakeAnythingTheScheduledDeployFound();
        _ = SayAFolderThatCouldNotBeOpenedAsync();   // #870: a deploy that ended with nobody here
        ReadTheHiddenPages();
    }

    /// <summary>
    /// The window is closing (MainWindow.Closed): let go as Unloaded would,
    /// without relying on WinUI to raise it (#728 implementation review).
    /// Safe twice — every step is an unsubscribe or a stop of nothing.
    /// </summary>
    internal void LetGoAsTheWindowCloses()
    {
        // The panel first: it is what hands a question on and lets go of the
        // shared runners, and the Unloaded work below redraws a window that is
        // closing, which must not be able to skip it by throwing.
        Progress.LetGo();
        OnUnloaded(this, new RoutedEventArgs());
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isTornDown = true;
        // The page's repair press first (#928 item 7): a Preview Again waiting
        // on its stop must start nothing on a page that has gone.
        PreviewAgainPresses.Shared.Abandon(_previewAgainOwner);
        // Before StopPreview below: Make the Map (Again)'s press the same way.
        FollowTheCoverage(false);
        ToolchainReadiness.Changed -= OnReadinessChanged;
        AppSettings.PreviewOpensAtChanged -= OnPreviewOpensAtChanged;
        _deployRun.PropertyChanged -= OnDeployRunChanged;
        _deployRun.Runner.PropertyChanged -= OnDeployRunnerChanged;
        SectionProblems.Changed -= OnProblemsChanged;
        WebsiteChecks.Shared.Changed -= OnWebsiteCheckMoved;
        DeployedFolderShows.Shared.Changed -= OnDeployedFolderShowsChanged;
        CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;
        ChangesLeftPartWay.Current.Changed -= OnChangesLeftPartWayChanged;
        CourseActivity.PublishChanged -= OnPublishChanged;
        AssistActivity.Changed -= OnPublishChanged;
        CourseActivity.AssistChanged -= OnPublishChanged;
        LeaseWatcher.Changed -= OnLeasesChanged;
        CourseActivity.UndoHoldsChanged -= OnUndoHoldsChanged;
        SidebarPane.CopyMarkChanged -= OnCopyMarkChanged;
        DeployFolders.Looks.Changed -= OnDeployFoldersLookedAt;
        DeployTokenStates.Shared.Changed -= OnDeployAccountsChanged;
        AppSettings.CloudflareAccountIdChanged -= OnDeployAccountsChanged;
        Services.DriveChanges.Changed -= LookAtTheDeployFolders;
        WorkingFolderDrive.Looks.Changed -= OnTheFoldersDriveLookedAt;
        // A preview being built still stops when its section is left
        // (#706 kept it so: its port, its web view and the quit record are the
        // window's). The DEPLOY goes on — it is the run's, claims and all.
        StopPreview();
        _window.Activated -= OnWindowActivated;
        StopWatchingTheHistory();
    }

    // ---- The course's deploy folders (#986) --------------------------------

    /// <summary>
    /// Has the folders this course's SAVED settings deploy to looked at again,
    /// off this thread: as the page shows, as the window comes to the front,
    /// as a drive comes or goes and after an Undo. Never on a timer.
    /// </summary>
    private void LookAtTheDeployFolders()
    {
        if (!_isTornDown) DeployFolders.LookAt(_course.Configuration.SavedDeployDestinations);
    }

    /// <summary>An answer that is news, on a thread of its own.</summary>
    private void OnDeployFoldersLookedAt() => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_isTornDown) RefreshChrome();
    });

    // ---- The working folder's drive (#1068, ruling 225.5) -------------------

    /// <summary>The working folder is on a drive that is not connected, as last found: what needs the folder is greyed, a running preview's Stop is not.</summary>
    private bool TheFolderIsAway => WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);

    private bool _folderWasAway;

    /// <summary>An answer that is news, on a thread of its own. Once the drive is back, the hidden pages' line is read again.</summary>
    private void OnTheFoldersDriveLookedAt() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_isTornDown || TheFolderIsAway == _folderWasAway) return;
        _folderWasAway = TheFolderIsAway;
        RefreshChrome();
        ShowTheChangeLeftPartWay();
        _problemsView.ShowWhetherTheFolderIsThere();
        if (_coverageView is { Visibility: Visibility.Visible } coverage) coverage.Draw();
        if (_folderWasAway) return;
        ReadTheHiddenPages();
        ReadTheCoverage();
    });

    // ---- What a deploy needs from Settings (#1129) --------------------------

    private void OnDeployAccountsChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_isTornDown) RefreshChrome();
    });

    /// <summary>What a deploy pressed now would be short of: the one rule, on the SAVED destinations and the last answers kept.</summary>
    private static DeployAccountNeed? AccountNeedOf(Course course, AppSettings settings) =>
        DeployAccountNeed.First(course.Configuration.SavedDeployDestinations, settings.CloudflareAccountId, DeployTokenStates.Shared.Tokens);

    private bool _isReadingTheTokens;

    /// <summary>
    /// Asks the token store what it holds. BEFORE a deploy asks whether the
    /// course is free, never after: nothing may wait between that answer and
    /// the deploy's claim. A course that deploys only to folders asks nothing.
    /// </summary>
    private async Task ReadTheTokenStoreAsync()
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        if (DeployTokenStates.ServicesOf(_course.Configuration.SavedDeployDestinations) is { Count: > 0 } services)
            await DeployTokenStates.Shared.ReadAsync(folder, services);
    }

    /// <summary>The three banners a deploy's account and address have.</summary>
    private void ShowWhatADeployNeeds(DeployAccountNeed? need)
    {
        if (ReferenceCourse.IsKeptForReference(_course)) need = null;
        DeployAccountOpenSettings.Content = DeployTokenEndOpenSettings.Content = DeployTokenWording.OpenSettingsButton;
        CustomAddressOpenCourseSettings.Content = DeployAccountWording.CustomAddressButton;
        ShowNotice(DeployAccountNotice, need?.Title, need?.Message);

        // Not beside a banner that already asks for Cloudflare's token.
        var saved = _course.Configuration.AsSavedToRead();
        bool warns = !ReferenceCourse.IsKeptForReference(_course)
                     && need?.Destination != DeployTokenDestination.Cloudflare
                     && saved.AllDeployDestinations.Any(destination => destination.Type == "cloudflare_pages");
        ShowNotice(DeployTokenEndNotice, null, warns
            ? DeployTokenWording.DeployScreenWarning(_window.Workspace.Settings.CloudflareTokenEndsOn, DateTimeOffset.Now, TimeZoneInfo.Local)
            : null);

        bool wrongAddress = !ReferenceCourse.IsKeptForReference(_course)
                            && DeployAccountWording.HasACustomAddressThatIsNotValid(saved, _course, _sectionNumber);
        ShowNotice(CustomAddressNotice,
            wrongAddress ? DeployAccountWording.CustomAddressTitleFor(ReferenceCourse.ShownCode(_course), _sectionNumber) : null,
            wrongAddress ? DeployAccountWording.CustomAddressMessage : null);
    }

    /// <summary>Shown while there is something to say. Closed and opened again for new words, so a screen reader hears them.</summary>
    private static void ShowNotice(InfoBar notice, string? title, string? message)
    {
        bool says = title is not null || message is not null;
        if (notice.IsOpen == says && (!says || (notice.Title == (title ?? "") && notice.Message == (message ?? "")))) return;
        notice.IsOpen = false;
        if (!says) return;
        notice.Title = title ?? "";
        notice.Message = message ?? "";
        notice.IsOpen = true;
    }

    private void OpenDeployingSettings_Click(object sender, RoutedEventArgs e) => SettingsWindow.Show(SettingsSection.Deploying);

    private void CustomAddressOpenCourseSettings_Click(object sender, RoutedEventArgs e) =>
        _window.OpenCourseSettings(_course.Code, _sectionNumber);

    // ---- The section's deploy, shared (#728) ------------------------------

    private void OnDeployRunnerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (_isTornDown) return;
        RefreshChrome();
        if (args.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning)) return;
        ReadTheCoverage();
        if (!DeployRunner.IsRunning) _ = RefreshPublishedMarker();
    }

    /// <summary>
    /// The run changed: preparing, asking, or a deploy ENDED. An ending is
    /// announced after the publish record has ended, while the runner's own
    /// IsRunning=false arrived before it — so this redraws, or Deploy would
    /// stay greyed after the deploy (#728 plan review, finding 4).
    /// </summary>
    private void OnDeployRunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (_isTornDown) return;
        if (args.PropertyName == nameof(SectionDeployRun.Endings))
        {
            TakeWhatTheDeployLeft();
            ReadTheOfferAgain();   // #889 offeredWhen: a deploy ends
            _ = SayAFolderThatCouldNotBeOpenedAsync();   // #870
        }
        RefreshChrome();
    }

    /// <summary>
    /// What a finished deploy left — its folder problems and the offer of
    /// links to hidden pages — taken by exactly ONE view (read-and-clear), the one showing
    /// the section when it ended or the first to show it afterwards. The view
    /// that started a deploy and was left only deposits.
    /// </summary>
    private void TakeWhatTheDeployLeft()
    {
        if (_isTornDown || _deployRun.IsUnderWayHere) return;
        if (_deployRun.TakeEnding() is null) return;
        _ = RefreshPublishedMarker();
        // What the build found is read again here, for the band (#734, #991). A
        // deploy's record says students still see the old site, so a repair
        // made from it says so.
        ReadTheHiddenPages();
        ReadTheProblems();
        _deployRun.NoteEndingShown();
    }

    // ---- A folder of the course that could not be opened (#870) -----------

    /// <summary>The start of the preview whose folder this view has put in front of the teacher.</summary>
    private DateTime? _previewWhoseFolderWasSaid;

    /// <summary>True while this view waits for the window's one dialog slot, or has the folder's dialog up in it.</summary>
    private bool _isSayingAFolder;

    /// <summary>The folder this view's last preview stopped at, until its dialog has been shown.</summary>
    private CourseFolderNotOpened? ThePreviewsFolderToShow() =>
        _previewRunner.StartedAt == _previewWhoseFolderWasSaid ? null : CourseFolderNotOpened.Reading(_previewRunner);

    /// <summary>
    /// Says which of the course's folders a preview or a deploy stopped at
    /// (<c>folderNotOpened.sheet</c>): once each, when its turn for the
    /// window's one slot comes (#1022). A deploy's is kept by the section's run and
    /// marked before it is shown, so of two windows on the section one says
    /// it; a preview's is this view's own, as its runner is.
    /// </summary>
    private async Task SayAFolderThatCouldNotBeOpenedAsync()
    {
        if (_isSayingAFolder) return;
        _isSayingAFolder = true;
        try
        {
            // Not over the Coverage tab (alertsWait): asked again as the teacher leaves it.
            while (!_isTornDown && !SectionTabBar.AlertsWait(ShownTab) && (ThePreviewsFolderToShow() ?? _deployRun.FolderNotOpenedToShow()) is not null)
            {
                CourseFolderNotOpened? found = null;
                Action? takeBackTheMark = null;
                void NotShown()
                {
                    takeBackTheMark?.Invoke();
                    takeBackTheMark = null;
                }

                // Read again as its turn comes: another window may have said it, or a new run begun, while this one waited.
                bool IsStillToBeSaid()
                {
                    NotShown();   // a try another dialog kept from showing
                    if (_isTornDown || !IsLoaded || SectionTabBar.AlertsWait(ShownTab)) return false;
                    found = ThePreviewsFolderToShow() ?? _deployRun.FolderNotOpenedToShow();
                    return found is not null;
                }

                ContentDialog MarkedAndMade()
                {
                    if (ThePreviewsFolderToShow() is not null)
                    {
                        DateTime? saidBefore = _previewWhoseFolderWasSaid;
                        _previewWhoseFolderWasSaid = _previewRunner.StartedAt;
                        takeBackTheMark = () => _previewWhoseFolderWasSaid = saidBefore;
                    }
                    else
                    {
                        _deployRun.NoteFolderNotOpenedShown();
                        takeBackTheMark = () => _deployRun.NoteFolderNotOpenedShown(shown: false);
                    }
                    return CourseFolderNotOpenedDialog.Make(found!, ReferenceCourse.ShownCode(_course), _course.DirectoryPath);
                }

                if (await DialogGate.ShowInTurnAsync(MarkedAndMade, () => _window.IsClosed ? null : EffectiveXamlRoot,
                                                     IsStillToBeSaid) is not null) continue;
                NotShown();   // kept for the next time this page is asked
                return;
            }
        }
        finally
        {
            _isSayingAFolder = false;
        }
    }

    // ---- The " — Edited" marker -------------------------------------------

    /// <summary>What the last look at the files said; the window's title bar shows it (<c>MainWindow.ShowTitle</c>).</summary>
    internal bool HasUnpublishedEdits { get; private set; }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated) return;
        LookAtTheDeployFolders();
        _ = RefreshPublishedMarker();
        // Also here, not only on Loaded. A teacher who leaves Plantoir open
        // overnight — which the scheduled-deploy feature itself suggests, to
        // keep the machine awake — keeps the SAME view instance on the same
        // section, so Loaded never fires again and last night's findings would
        // wait until they clicked away and back. It is a File.Exists when
        // nothing is waiting.
        TakeAnythingTheScheduledDeployFound();
        // The records are read by the window on activation (MainWindow,
        // throttled); the hidden pages' line here (#991), and whether another
        // process is deploying the course (LeaseWatcher looks again too).
        ReadTheHiddenPages();
        RefreshReview();
        ReadTheCoverage();
        _ = SayAFolderThatCouldNotBeOpenedAsync();   // #870: one that could not be shown before
    }

    /// <summary>
    /// Recomputes whether this section has unpublished edits and has the
    /// window's title bar say so, " — Edited" after "ICS3U Section 1" (#996).
    /// The title bar only, as on the mac: this page's heading and every
    /// sentence that NAMES the section (deploy progress, dialogs) use the bare
    /// <see cref="TitleText"/>, and the marker must never leak into one of
    /// those — a real report read "Deploying
    /// ICS3U-S1 — Edited" as though "Edited" were being published.
    ///
    /// Runs the file walk off the UI thread so a course on a slow network
    /// volume cannot stutter the window coming to the front, and applies the
    /// result only if this is still the most recent request.
    /// </summary>
    private async Task RefreshPublishedMarker()
    {
        int generation = ++_publishMarkerGeneration;
        string courseDirectory = _course.DirectoryPath;
        int sectionNumber = _sectionNumber;
        var excluded = SectionPublishState.SelfPublishingSubpaths(
            courseDirectory, _course.Configuration.AllDeployDestinations);

        bool edited;
        try
        {
            edited = await Task.Run(() =>
                SectionPublishState.HasUnpublishedEdits(courseDirectory, sectionNumber, excluded));
        }
        catch { return; } // never let this stand in for a real failure elsewhere

        if (generation != _publishMarkerGeneration) return; // superseded by a newer refresh
        HasUnpublishedEdits = edited;
        _window.ShowTitle();
    }

    // ---- Chrome state ----------------------------------------------------

    /// <summary>
    /// A folder's copy of the tools started or ended (#473), on whatever thread
    /// the copy runs on: redraw the buttons on this view's own thread.
    /// </summary>
    private void OnReadinessChanged(string folder)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshChrome();
        });
    }

    /// <summary>The setting changed, on the thread that changed it: redraw the title on this view's own.</summary>
    private void OnPreviewOpensAtChanged()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshChrome();
        });
    }

    /// <summary>
    /// Raised on any thread: re-applied on this view's own (#899 W8b-19b2). The window's menu reads the buttons, so
    /// it is set again after them (873-9d3f), as <see cref="OnDeployedFolderShowsChanged"/> does.
    /// </summary>
    private void OnFolderRenameChanged()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshChrome();
            _window.ApplyMenuEnablement();
        });
    }

    /// <summary>
    /// Raised on the thread that changed the copy mark (873-9d3): re-applied on this view's own. The window's own
    /// menu refresh for the mark runs before this redraw, so the menu is set again after the buttons it reads
    /// (873-9d3f): Section > Preview and Deploy..., and their keys, come back the moment the copy ends.
    /// </summary>
    private void OnCopyMarkChanged()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshChrome();
            _window.ApplyMenuEnablement();
        });
    }

    /// <summary>
    /// Whether this app is saving a copy of this section's course (873-9d3): 9d1's one mark, set by Back Up Now,
    /// the one-section restore and the whole-course restore's archive. The mac's <c>WorkspaceModel.isBeingCopied</c>
    /// (2446 to 2451), which reads this program's own mark only; another program's copy lease keeps its own refusal.
    /// </summary>
    private bool CourseIsBeingCopied =>
        _window.Workspace.WorkspacePath is { } copyingIn && SidebarPane.IsZipping(copyingIn, _course.Code);

    /// <summary>
    /// Whether an Undo or Redo of this copy is moving this section, or the
    /// whole course (#949 E2b, the mac's u7-12b <c>isBeingUndone</c>): Preview
    /// and Deploy are greyed with no reason added, and a press that got past
    /// them starts nothing.
    /// </summary>
    private bool ThisSectionIsBeingUndone =>
        _window.Workspace.WorkspacePath is { } undoneIn && CourseActivity.SectionIsBeingUndone(undoneIn, _course.Code, _sectionNumber);

    /// <summary>Raised on any thread (#949 E2b): re-applied on this view's own, and the menu after the buttons it reads.</summary>
    private void OnUndoHoldsChanged()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshChrome();
            _window.ApplyMenuEnablement();
        });
    }

    /// <summary>
    /// Raised on a pool thread (#1152): what another program holds can have
    /// changed. Preview, Deploy and Review… are drawn again on this view's own,
    /// and the menu after the buttons it reads; several at once are one redraw.
    /// </summary>
    private void OnLeasesChanged() => _leasesRedraw.Ask();

    private readonly RedrawOnce _leasesRedraw;

    private void DrawWhatTheLeasesHold()
    {
        if (_isTornDown) return;
        RefreshChrome();
        ShowTheChangeLeftPartWay();
        _window.ApplyMenuEnablement();
        // #811: another program's build began, or has ended and left its map. The
        // leases are looked at far oftener than that, and a reading walks the course.
        if (_window.Workspace.WorkspacePath is { } folder && SectionCoverage.Shared.AnotherProgramBeganOrEnded(folder, _course.Code, _sectionNumber))
            ReadTheCoverage();
    }

    /// <summary>
    /// Gives <paramref name="element"/> its tooltip, only when its words are
    /// not the ones it has. A tooltip given again is a new one: the pointer
    /// resting there is not told it, and one that shows goes. The pointer
    /// reaching Deploy has the leases looked at (#828), and reaching Open in
    /// Browser has its offer read (#889): each draws this page again.
    /// </summary>
    private static void SetTheTip(FrameworkElement element, string? words)
    {
        if (Equals(ToolTipService.GetToolTip(element), words)) return;
        ToolTipService.SetToolTip(element, words);
    }

    /// <summary>Alt went down or up in this view's window (#514): only the button's title can change.</summary>
    internal void RefreshPreviewTitle()
    {
        if (_isTornDown) return;
        RefreshChrome();
    }

    private void RefreshChrome()
    {
        bool previewShown = _previewUrl is not null;
        BackButton.IsEnabled = CanGoBack;
        ForwardButton.IsEnabled = CanGoForward;
        ReloadButton.IsEnabled = previewShown && PreviewTakesCommands;
        RefreshOpenInBrowser(previewShown);
        RefreshReview();

        // Previewing DURING a conversation is the point of the assistant, not
        // a conflict with it: the teacher reads the preview to judge the change
        // they just asked for. So a session being open changes nothing here.
        // Only a build actually in flight stands in the way, and only for the
        // seconds it runs, because two builds clear the same output folder.
        bool building = _window.Workspace.WorkspacePath is { } folder &&
                        CourseActivity.IsBuildingElsewhere(folder, _course.Code, _sectionNumber);
        // Another program's deploy greys Preview with its own reason (#1152).
        bool deployingElsewhere = _window.Workspace.WorkspacePath is { } deployedIn &&
                                  CourseActivity.IsBeingDeployedElsewhere(deployedIn, _course.Code, _sectionNumber);
        // Deploy greys for whatever would refuse its press (#828): another
        // program's work on this section, or on the whole course, by the last look.
        DeployHold heldElsewhere = _window.Workspace.WorkspacePath is { } heldIn
                                       ? LeaseWatcher.HoldOn(heldIn, _course.Code, _sectionNumber)
                                       : DeployHold.Nothing;
        // Deploying WHILE a preview runs is allowed (parity with the mac,
        // commit "Allow Deploy button to stop active preview before
        // publishing"): Deploy_Click stops the preview itself and waits for
        // the stop — sweep included — before building. Only a deploy already
        // on its way — from ANY view or window of this app (#728), or the
        // question about classes dated later up anywhere — disables the button.
        // #473: while the app is still copying what it needs into this folder
        // (or could not finish), nothing here may build from it. Disabled, not
        // queued (Russell's decision), with the banner's own sentence as the
        // reason. Read from the folder on screen, like `building` above.
        string? notReady = ToolchainReadiness.Refusal(_window.Workspace.WorkspacePath);
        // #899 W8b-19b2: a Rename folder of the course, in any window, greys
        // both, said after the folder's readiness (the mac's greyedReason);
        // #899 Win-37: and a Rename Course or a whole-course restore of it,
        // each with its own reason (rename, then restore).
        string? held = _window.Workspace.WorkspacePath is { } renamingIn
                       ? CourseActivity.LongChangeMenuReason(renamingIn, _course.Code)
                       : null;
        bool renaming = held is not null;
        // 873-9d3: a copy of the course being saved greys both, with no reason
        // added (Russell's ruling 7); a running preview stays live as Stop Preview.
        bool copying = CourseIsBeingCopied;
        // #949 E2b: an Undo moving this section greys both the same way, with
        // no reason added (no sentence names an Undo under way).
        bool undoing = ThisSectionIsBeingUndone;
        // Ruling 225.5: and a drive that is not connected, with their ordinary help.
        bool away = TheFolderIsAway;
        ObsidianButton.IsEnabled = FolderActions.ObsidianIsInstalled && !away;
        // A press is seen at once: asking the token store starts a program.
        DeployRing.IsActive = _isReadingTheTokens;
        DeployRing.Visibility = _isReadingTheTokens ? Visibility.Visible : Visibility.Collapsed;
        DeployIcon.Visibility = _isReadingTheTokens ? Visibility.Collapsed : Visibility.Visible;
        var accountNeed = AccountNeedOf(_course, _window.Workspace.Settings);
        ShowWhatADeployNeeds(accountNeed);
        var deploy = SectionButtons.Deploy(DeployIsUnderWay || _isReadingTheTokens, heldElsewhere, notReady, renaming, copying || undoing || away, _course.Code, held,
                                           DeployFolders.AllUsable(_course.Configuration.SavedDeployDestinations), accountNeed, _sectionNumber);
        DeployButton.IsEnabled = deploy.Enabled;
        SetTheTip(DeployFrame, deploy.Tip);

        bool running = _previewRunner.IsRunning;
        // #514: titled by what a press will do — the setting, or the other
        // while Alt is held in THIS window (the one function, titles.cases).
        PreviewLabel.Text = PreviewStartPage.Words(PreviewStartPage.TitleFor(
            PreviewStartPage.Read(App.Settings.PreviewOpensAt), _window.ModifierHeldForTitles, running));
        AutomationProperties.SetName(PreviewButton, PreviewLabel.Text);
        PreviewIcon.Glyph = running ? Glyphs.Stop : Glyphs.Play;
        // Stopping a preview already under way is always allowed.
        var preview = SectionButtons.Preview(running, IsBusy, building, notReady, renaming, copying || undoing || away, _course.Code, held, deployingElsewhere);
        SetTheTip(PreviewButton, preview.Tip);
        PreviewButton.IsEnabled = preview.Enabled;
        // The reason, where a screen reader reads it too (a tooltip is not).
        AutomationProperties.SetHelpText(PreviewButton, preview.HelpText);
        AutomationProperties.SetHelpText(DeployButton, deploy.HelpText);

        // Which task owns the console: the running one, else the most recent.
        // Bind ONCE per runner (in the constructor) and only swap which is
        // shown here — re-subscribing on every event could swallow the
        // IsAwaitingInput transition that raises the question dialog.
        // The deploy's when the section's run says so (#728): always while it
        // is under way; afterwards only for an ending this view did not hide,
        // and never over a preview of the section that started after the
        // deploy did — this view's own preview start, or, for a view that
        // came back and has none, the section's last (the mac's M1 and L3).
        bool showDeploy = !_previewRunner.IsRunning &&
            _deployRun.IsShown(_endingHiddenHere, _previewRunner.StartedAt);
        var deployRunner = DeployRunner;
        if (showDeploy)
        {
            // Preparing: nothing is running on the runner yet — ActiveRunner
            // would either be blank (a fresh leg has never rendered) or the
            // PREVIOUS deploy's stale outcome. Neither is what is actually
            // happening right now (row 318a).
            if (_deployRun.IsPreparing && !deployRunner.IsRunning)
            {
                Progress.ShowPreparing($"Deploying {TitleText}");
            }
            else
            {
                // Multi-destination courses get a leg count in the title, so a
                // teacher watching the progress bar knows it is running a
                // sequence rather than a single deploy that is unusually slow.
                string title = deployRunner.Legs.Count > 1
                    ? $"Deploying {TitleText} — destination {Math.Min(deployRunner.CurrentLegIndex + 1, deployRunner.Legs.Count)} of {deployRunner.Legs.Count}"
                    : $"Deploying {TitleText}";
                Progress.Show(deployRunner.ActiveRunner, title, onCancel: CancelDeploy, multiRunner: deployRunner,
                              stopQuestion: StopQuestion.Deploy, websiteCheck: WebsiteCheckHere);
            }
        }
        else
            Progress.Show(_previewRunner,
                _previewRunner.IsRunning || _isWaitingForServer
                    ? $"Preparing the preview of {TitleText}"
                    : $"Preview of {TitleText}",
                onCancel: CancelPreview);

        // A deploy's output counts only while the deploy is the one shown: an
        // ending already shown elsewhere leaves the section's ordinary state.
        bool anyOutput = _previewRunner.Transcript.Lines.Count > 0 || (showDeploy && deployRunner.HasAnyOutput)
                         || _previewRunner.Transcript.CurrentLine.Length > 0;
        // A run that never started keeps its sentence on screen (#1022 item 1):
        // it has no output, and the console used to come down with it.
        bool showConsole = _isWaitingForServer || _previewRunner.IsRunning || showDeploy || anyOutput
                           || _previewRunner.LaunchProblem is not null;
        Progress.Visibility = showConsole ? Visibility.Visible : Visibility.Collapsed;
        NoPreviewState.Visibility = showConsole ? Visibility.Collapsed : Visibility.Visible;
        // #734, #811: while the Coverage or the Problems tab shows, what is under it is COLLAPSED as
        // well as covered — the console, the empty state and the web view —
        // so none of it is in the Tab order or the UI Automation tree. The web
        // view is collapsed, never removed or re-sourced: measured to keep its
        // page, its scroll and its history (documentation/12-windows-app.md →
        // "A section's Problems tab").
        var tab = ShownTab;
        bool websiteShown = tab == SectionProblems.Tab.Website;
        BaseLayer.Visibility = websiteShown ? Visibility.Visible : Visibility.Collapsed;
        Preview.Visibility = previewShown && websiteShown ? Visibility.Visible : Visibility.Collapsed;
        // #1009: the site drawn over the console holds no stop key.
        Progress.IsCovered = Preview.Visibility == Visibility.Visible;
        _problemsView.Visibility = tab == SectionProblems.Tab.Problems ? Visibility.Visible : Visibility.Collapsed;
        DrawTheCoverageTab(tab == SectionProblems.Tab.Coverage);

        PreviewChromeChanged?.Invoke(this, EventArgs.Empty);
    }

    private XamlRoot? EffectiveXamlRoot => XamlRoot ?? _window.Content?.XamlRoot;

    /// <param name="isUp">
    /// Told once the window has taken the dialog, before the teacher answers
    /// it (#1022). Never told when another dialog holds the window's one
    /// place: WinUI refuses the second in the call itself.
    /// </param>
    private async Task<ContentDialogResult?> ShowDialogSafelyAsync(ContentDialog dialog, Action? isUp = null)
    {
        if (EffectiveXamlRoot is { } root)
        {
            dialog.XamlRoot = root;
            try
            {
                var showing = dialog.ShowAsync();
                isUp?.Invoke();
                return await showing;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"ShowDialogSafelyAsync for '{dialog.Title}' exception: {ex.Message}");
                return null;
            }
        }
        else
        {
            App.LogDiagnostic($"Cannot show dialog '{dialog.Title}': No XamlRoot available.");
            return null;
        }
    }

    // ---- What last night's scheduled deploy left ---------------------------

    /// <summary>
    /// Read out whatever last night's scheduled deploy left for this section:
    /// how it turned out (an InfoBar, below), and its copy of the folder
    /// problems, which is TAKEN so it does not pile up. Since #734 those
    /// problems have no dialog of their own — the run's build wrote the
    /// section's Problems record, and the band's line comes from that.
    /// </summary>
    private void TakeAnythingTheScheduledDeployFound()
    {
        // No longer racing the folder-problem dialog for the one ContentDialog
        // WinUI allows: the scheduled publish's outcome is an InfoBar in this
        // view now, so the two can both be on screen and neither can lose.
        ShowHowTheScheduledPublishTurnedOut();
        try
        {
            // #734: the overnight run's copy of its findings is still TAKEN, so
            // it does not pile up, and its trail lines are written as it is
            // read (ScheduledHealthFindings). It has no dialog of its own any
            // more: the run's build wrote the section's Problems record, which
            // holds the same problems one row each, and its line shown
            // from that record — from OnLoaded and the window's activation.
            if (_window.Workspace.WorkspacePath is { } folder)
                _ = ScheduledHealthFindings.Take(_course.Code, _sectionNumber, folder);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"TakeAnythingTheScheduledDeployFound exception: {ex}");
        }
    }

    /// <summary>
    /// Show the teacher how last night's scheduled publish turned out — it
    /// stopped for a question, it did not finish, or it went out.
    /// </summary>
    /// <remarks>
    /// <para>Read here for the same reason the folder problems are: the run
    /// happened with the app closed, so this is the first moment there is
    /// anybody to say it to.</para>
    ///
    /// <para><b>Reading does not consume it, and the notice is not a
    /// dialog.</b> Both changed on 2026-09-09 and they are the same change: the
    /// record now stands until the teacher dismisses it or a run that gets all
    /// the way through replaces it (shared-rules.json,
    /// scheduledPublishStopped.clearedBy), which is only possible if it can be
    /// shown more than once. It also removes a real hole — WinUI allows one
    /// ContentDialog at a time, so an overnight run that produced BOTH a folder
    /// problem and a stopped publish had already destroyed the second record by
    /// the time it found it could not show it.</para>
    ///
    /// <para><b>The trail line is NOT written here.</b> It is written by the
    /// startup sweep in App.OnLaunched, so a teacher who never opens this
    /// section still gets one — and that teacher is precisely the one who
    /// writes in to say their site did not update.</para>
    /// </remarks>
    internal void ShowHowTheScheduledPublishTurnedOut()
    {
        ScheduledPublishOutcome.Result? outcome;
        try
        {
            // THIS working folder's record (#309): another folder's ICS3U
            // section 1 is a different alarm with its own news.
            outcome = _window.Workspace.WorkspacePath is { } folder
                ? ScheduledPublishOutcome.Read(_course.Code, _sectionNumber, folder)
                : null;
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"ShowHowTheScheduledPublishTurnedOut exception: {ex}");
            return;
        }

        if (outcome is null)
        {
            ScheduledPublishNotice.IsOpen = false;
            return;
        }

        // Green for the good news, the red circle for a deploy that failed, the
        // triangle for one Plantoir did not start (ruling 278.2). The last two
        // also get their mark beside their section in the list; a success does
        // not, because a badge on every section that published fine overnight
        // is a badge nobody reads by Wednesday (shared-rules.json,
        // scheduledPublishStopped.attention).
        bool wrong = ScheduledPublishOutcome.NeedsAttention(outcome.Outcome);
        ScheduledPublishNotice.Severity = !wrong ? InfoBarSeverity.Success
            : ScheduledPublishOutcome.IsAFailure(outcome.Outcome) ? InfoBarSeverity.Error
            : InfoBarSeverity.Warning;
        ScheduledPublishNotice.Title = wrong
            ? "Your scheduled deploy did not go out"
            : "Your scheduled deploy went out";
        ScheduledPublishNotice.Message =
            ScheduledPublishOutcome.NoticeMessage(_course.Code, _sectionNumber, outcome);
        ScheduledPublishNotice.IsOpen = true;
    }

    /// <summary>
    /// The teacher has finished with last night's news, so the record goes.
    /// </summary>
    /// <remarks>
    /// A decision rather than a convenience: clearing only on a scheduled run
    /// that got through leaves the message standing after somebody has already
    /// put the problem right by hand, and the next run that would clear it
    /// could be a week away.
    /// </remarks>
    private void ScheduledPublishNoticeDismiss_Click(object sender, RoutedEventArgs e)
    {
        DismissTheScheduledPublishNotice();
        ScheduledPublishNotice.IsOpen = false;
    }

    /// <summary>
    /// The bar's own close button means the same thing as Dismiss.
    /// </summary>
    /// <remarks>
    /// <para>Two ways to say "I have read this" that did different things
    /// would be the worse kind of surprise: the X is the one most people reach
    /// for, and a teacher who presses it and finds the same notice tomorrow
    /// morning learns to distrust the notice.</para>
    ///
    /// <para><b>Only a real close, though.</b> InfoBar raises Closed for a
    /// PROGRAMMATIC close as well as a clicked one, and this view closes the
    /// bar itself twice — once in the Dismiss handler above, and once when a
    /// section is opened that has no record waiting. Without the reason check
    /// the first fired the dismissal twice and the second fired one for a
    /// teacher who had done nothing, which raises SectionOutcomeDismissed and
    /// makes the sidebar rebuild for no reason. Found by review before either
    /// could be noticed, because the second delete is a no-op on a file that
    /// is already gone.</para>
    /// </remarks>
    private void ScheduledPublishNotice_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (args.Reason != InfoBarCloseReason.CloseButton) return;
        DismissTheScheduledPublishNotice();
    }

    private void DismissTheScheduledPublishNotice()
    {
        try
        {
            // The record AND its notification in Notification Center (#464).
            if (_window.Workspace.WorkspacePath is { } folder)
                ScheduledRunAnnouncement.TeacherDismissed(
                    new ScheduledPublishToast.Target(_course.Code, _sectionNumber, folder),
                    new Services.ScheduledPublishNotifier.SystemToasts(), diagnostic: App.LogDiagnostic);
            SectionOutcomeDismissed?.Invoke(_course.Code, _sectionNumber);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"DismissTheScheduledPublishNotice exception: {ex}");
        }
    }

    /// <summary>
    /// Raised when a teacher clears a scheduled publish's notice, so the
    /// sidebar can take the warning off that section at the same moment.
    /// </summary>
    /// <remarks>
    /// An event rather than a direct call into the sidebar: this view is hosted
    /// by the window and knows nothing about the tree beside it, and a badge
    /// that stayed up after the notice was dismissed would say a section still
    /// needs attention when nothing does.
    /// </remarks>
    public static event Action<string, int>? SectionOutcomeDismissed;

    // ---- The section's problems: the tab and the band (#734, #991) -------------

    /// <summary>The store read a record again: this course's, on any window's thread.</summary>
    private void OnProblemsChanged(string folder, string courseCode)
    {
        if (!courseCode.Equals(_course.Code, StringComparison.OrdinalIgnoreCase)) return;
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown || !WorkingFolder.IsTheSame(folder, _window.Workspace.WorkspacePath)) return;
            ShowTheProblems();
        });
    }

    /// <summary>
    /// Reads this course's records again, off the interface thread — every
    /// section's, because one section's build decides what another's rows say
    /// — then shows them.
    /// </summary>
    private async void ReadTheProblems()
    {
        try { await ReadTheProblemsNowAsync(); }
        catch (Exception ex) { App.LogDiagnostic($"ReadTheProblems: {ex.Message}"); }
        if (_isTornDown) return;
        ShowTheProblems();
    }

    private Task ReadTheProblemsNowAsync() =>
        _window.Workspace.WorkspacePath is { } folder
            ? SectionProblems.ReloadAsync(folder, _course.Code, _course.SectionNumbers.ToList())
            : Task.CompletedTask;

    /// <summary>
    /// The bar and the tab it shows, from the stores (<see cref="DrawTheTabs"/>), and the table's rows. When the
    /// last row clears with the keyboard inside the table, focus goes to
    /// Preview — the act that shows what the teacher was working on — rather
    /// than to nowhere (review change 3).
    /// </summary>
    private void ShowTheProblems()
    {
        string? folder = _window.Workspace.WorkspacePath;
        var record = SectionProblems.Record(folder, _course.Code, _sectionNumber);
        bool has = SectionProblemsRules.HasMarker(record);
        bool focusWasInTheTable = _problemsView.ContainsFocus();
        var tab = SectionProblems.TabFor(folder, _course.Code, _sectionNumber);
        // The rows are made when the tab SHOWS, not when the record is read:
        // 300 rows took 522 ms to make on this PC (review change 4), which a
        // section opening on its Website tab must not pay.
        if (record is not null && has && tab == SectionProblems.Tab.Problems)
            _problemsView.Show(record, SectionProblems.OtherRecords(folder, _course, _sectionNumber));
        DrawTheTabs();
        ShowTheFindingsBand();
        RefreshChrome();
        if (!has && focusWasInTheTable) PreviewButton.Focus(FocusState.Programmatic);
    }

    /// <summary>Whether Edit ▸ Copy has a problem to copy: the Problems tab shows, with a row chosen (#1235, ruling 306.4).</summary>
    internal bool HasAProblemToCopy => _problemsView.Visibility == Visibility.Visible && _problemsView.HasAChosenProblem;

    /// <summary>Edit ▸ Copy, for that problem.</summary>
    internal void CopyTheChosenProblem() => _problemsView.CopyTheChosenProblem();

    /// <summary>The teacher chose a tab (a click, or the arrow keys on the bar): focus stays on the bar.</summary>
    private void SectionTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_settingTheTab || _isTornDown) return;
        SectionProblems.Tab chosen = TabOf(sender.SelectedItem);
        if (chosen == SectionProblems.Tab.Coverage) App.Tips.Used("seeWhatYourCourseCovers");
        SectionProblems.Show(chosen, _window.Workspace.WorkspacePath, _course.Code, _sectionNumber);
        ShowTheProblems();
    }

    /// <summary>Shows a tab from code — Show in the band — and, for Problems, puts the keyboard in the table.</summary>
    private void ShowTab(SectionProblems.Tab tab, bool focusTheTable)
    {
        SectionProblems.Show(tab, _window.Workspace.WorkspacePath, _course.Code, _sectionNumber);
        ShowTheProblems();
        if (tab != SectionProblems.Tab.Problems || !focusTheTable) return;
        // After the table has been laid out, and after the band's line that
        // was pressed has gone. Low priority, so it runs after both.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!_isTornDown) _problemsView.FocusTheTable();
        });
    }

    // ---- The band about what the last build found (#991, the mac's SectionDetailFindings) ----
    //
    // Two lines under Plantoir's other notices and above the tabs. Nothing here
    // opens a dialog except the press of Review….

    /// <summary>Draws the band's two lines from memory (<see cref="SectionProblems"/>), and tells Narrator once of a line that is new.</summary>
    private void ShowTheFindingsBand()
    {
        string? folder = _window.Workspace.WorkspacePath;
        string? problems = SectionProblemsWording.BandLine(
            SectionProblems.UnansweredCount(folder, _course.Code, _sectionNumber), ReferenceCourse.ShownCode(_course), _sectionNumber);
        string? hiddenPages = LinksChecklistWording.BandLine(SectionProblems.HiddenPagesCount(folder, _course.Code, _sectionNumber));
        object? focused = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) : null;
        bool focusGoes = (problems is null && (ReferenceEquals(focused, NewProblemsShow) || ReferenceEquals(focused, NewProblemsDismiss)))
                         || (hiddenPages is null && (ReferenceEquals(focused, HiddenPagesReview) || ReferenceEquals(focused, HiddenPagesDismiss)));
        ShowALine(NewProblemsLine, NewProblemsText, NewProblemsDismiss, problems, "problems");
        ShowALine(HiddenPagesLine, HiddenPagesText, HiddenPagesDismiss, hiddenPages, "hidden pages");
        // The keyboard is never left on a button that has gone: the other
        // line's Dismiss, else Preview, as when the Problems table empties.
        if (!focusGoes) return;
        if (problems is not null) NewProblemsDismiss.Focus(FocusState.Programmatic);
        else if (hiddenPages is not null && HiddenPagesDismiss.IsEnabled) HiddenPagesDismiss.Focus(FocusState.Programmatic);
        else PreviewButton.Focus(FocusState.Programmatic);
    }

    private void ShowALine(FrameworkElement line, TextBlock text, Button dismiss, string? sentence, string name)
    {
        if (sentence is not null)
        {
            text.Text = sentence;
            // Both lines have a Dismiss: by ear each says which line it answers.
            AutomationProperties.SetName(dismiss, SectionProblemsWording.DismissNamed(sentence));
        }
        line.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
        if (SectionProblems.IsNewToNarrator(sentence, name, _window.Workspace.WorkspacePath, _course.Code, _sectionNumber))
            FrameworkElementAutomationPeer.CreatePeerForElement(text)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.All, sentence, "sectionFindings");
    }

    /// <summary>
    /// Review… is greyed in every case its menu item is: one rule (<see cref="CourseActivity.TheHiddenPagesListWaits"/>).
    /// It and Dismiss are both greyed while a press of either is being answered (#1208).
    /// </summary>
    private void RefreshReview()
    {
        HiddenPagesReview.IsEnabled = _window.Workspace.WorkspacePath is { } folder && !TheFolderIsAway
                                      && !CourseActivity.TheHiddenPagesListWaits(folder, _course.Code, _sectionNumber)
                                      && !_reviewIsUp;
        // Its answer is kept in the folder (#1068, ruling 225.5).
        HiddenPagesDismiss.IsEnabled = !TheFolderIsAway && !_reviewIsUp;
    }

    /// <summary>
    /// Review… or Dismiss was pressed, or that press has been answered. The
    /// list has left the screen a moment before its press has ended, so a
    /// Dismiss lit then did nothing when it was pressed (#1208).
    /// </summary>
    private void TheReviewIsUp(bool isUp, Control pressed)
    {
        if (isUp)
        {
            // With no tabs, Preview: where the keyboard goes when the line itself does.
            Control standIn = SectionTabs.Visibility == Visibility.Visible && SectionTabs.SelectedItem is { } chosen ? chosen : PreviewButton;
            _bandKeyboard.MoveOff(HiddenPagesReview, standIn, comesBack: true);
            _bandKeyboard.MoveOff(HiddenPagesDismiss, standIn, comesBack: true);
        }
        _reviewIsUp = isUp;
        RefreshReview();
        // Before the line is read again: one that goes sends the keyboard on itself.
        if (!isUp) _bandKeyboard.GiveBackTo(pressed);
    }

    /// <summary>Raised on any thread: a deploy of this course can have begun or ended, from any window or the assistant.</summary>
    private void OnPublishChanged() =>
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isTornDown) return;
            RefreshReview();
            ShowTheChangeLeftPartWay();
        });

    /// <summary>Reads the hidden pages' line again, for every window showing the section.</summary>
    private void ReadTheHiddenPages()
    {
        if (_isTornDown || _window.Workspace.WorkspacePath is not { } folder) return;
        // Left as it is while the drive is not connected (#1068).
        if (!TheFolderIsAway) SectionProblems.ReloadTheHiddenPages(folder, _course, _sectionNumber);
        ShowTheFindingsBand();
    }

    /// <summary>Show: the Problems tab, which names each problem.</summary>
    private void NewProblemsShow_Click(object sender, RoutedEventArgs e)
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        SectionProblems.Answer(SectionProblemsRules.AnsweredShow, folder, _course.Code, _sectionNumber);
        ShowTab(SectionProblems.Tab.Problems, focusTheTable: true);
    }

    private void NewProblemsDismiss_Click(object sender, RoutedEventArgs e)
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        SectionProblems.Answer(SectionProblemsRules.AnsweredDismiss, folder, _course.Code, _sectionNumber);
        ShowTheFindingsBand();
    }

    /// <summary>Dismiss on the hidden pages' line: one step on the Undo list, "Undo Dismiss" (ruling 152).</summary>
    private async void HiddenPagesDismiss_Click(object sender, RoutedEventArgs e)
    {
        if (_reviewIsUp || _window.Workspace.WorkspacePath is not { } folder || TheFolderIsAway) return;
        TheReviewIsUp(true, HiddenPagesDismiss);   // one press at a time, Review…'s with it
        try
        {
            WhereTheFolderIs asked = await _window.AskForTheFolderAsync();
            while (asked != WhereTheFolderIs.Away)
            {
                bool isAnswered = false;
                try
                {
                    isAnswered = new AssistWorkspace(folder, new NoLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.LocalWindow }
                        .DismissTheHiddenPagesLine(_course.Code, _sectionNumber);
                }
                catch (Exception ex) { App.LogDiagnostic($"Dismiss on the hidden pages' line: {ex.Message}"); }
                if (isAnswered) break;
                // Not answered: the folder may have gone since (#1068, ruling 225.5).
                asked = await _window.AskForTheFolderAsync();
                if (asked == WhereTheFolderIs.Here) break;
            }
            // Read from a folder that is not there, the line would go without being answered.
            if (asked == WhereTheFolderIs.Away) return;
        }
        catch (Exception ex) { App.LogDiagnostic($"Dismiss on the hidden pages' line: {ex.Message}"); }
        finally { TheReviewIsUp(false, HiddenPagesDismiss); }
        ReadTheHiddenPages();
    }

    /// <summary>
    /// The Problems tab's own repair button: for one problem,
    /// its outcome shown in a dialog — and then the keyboard
    /// back on that problem's row (review change 3), which stays until the
    /// next build; the table is never left with focus nowhere.
    /// </summary>
    private async Task RepairFromTheProblemsTabAsync(SectionProblemRow row)
    {
        if (_healthDialogIsUp) return;
        try
        {
            var record = SectionProblems.Record(_window.Workspace.WorkspacePath, _course.Code, _sectionNumber);
            var outcome = SiteHealthRepair.OutcomeOfRepairing(new[] { row.AsFinding(_course.Code, _sectionNumber) }, _course,
                record?.CameFromADeploy == true ? SiteHealthRepair.Occasion.Publishing : SiteHealthRepair.Occasion.Building);
            _ = RefreshPublishedMarker();
            if (outcome is null) return;
            if (outcome.CanRebuild && WhyTheRepairCannotBePreviewedNow() is { } instead) outcome = instead;
            await PresentRepairOutcomeAsync(outcome);
        }
        catch (Exception ex) { App.LogDiagnostic($"Repair from the Problems tab: {ex.Message}"); }
        if (!_isTornDown && !_problemsView.FocusRow(row.Id) && _problemsView.Visibility == Visibility.Visible)
            _problemsView.FocusTheTable();
    }

    /// <summary>
    /// Fix with Claude… / Codex… / GitHub Copilot… (#736, the mac's #717 part two):
    /// the rows ticked at the press that are still this section's problem, handed to the
    /// same door as Revise With ▸ with a message that lists them
    /// (<see cref="FixWithAssistant"/>). Revise With's refusal is made first
    /// and opens nothing; a door that does not open says so in its own words;
    /// the trail's line is written only once it has opened, after the door's
    /// own "assistant opened" line, and carries counts and kinds, never a page.
    /// </summary>
    private async Task FixWithAsync(FixWithAssistant.Press press)
    {
        FixWithAssistant.Assistant assistant = press.Assistant;
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        var record = SectionProblems.Record(folder, _course.Code, _sectionNumber);
        if (record is null || _problemsView.HandoverOf(press) is not { HasRows: true } handover) return;
        if (OutsideDoorWording.RefusedWhileRevised(folder, _course.Code) is { } refusal)
        {
            await ShowDialogSafelyAsync(new ContentDialog { Title = refusal.Title, Content = refusal.Message, CloseButtonText = "OK" });
            return;
        }
        var fits = assistant switch
        {
            FixWithAssistant.Assistant.Claude => ClaudeCodeLauncher.Fits(_course.Code),
            FixWithAssistant.Assistant.Codex => CodexLauncher.Fits(folder, _course.Code),
            _ => await CopilotLauncher.FitsAsync(_course.Code),
        };
        var greeting = FixWithAssistant.GreetingFor(handover.Rows, _course.Code, _course.Configuration.ShownCourseName,
                                                    _sectionNumber, record.Occasion, fits);
        if (greeting is null) return;
        string name = _course.Configuration.ShownCourseName;
        OutsideDoor.Opening opening = assistant switch
        {
            FixWithAssistant.Assistant.Claude => OutsideDoor.Opening.Of(ClaudeCodeLauncher.Open(folder, _course.Code, name, greeting.Text)),
            FixWithAssistant.Assistant.Codex => OutsideDoor.Opening.Of(CodexLauncher.Open(folder, _course.Code, name, greeting.Text)),
            _ => await CopilotLauncher.OpenAsync(folder, _course.Code, name, greeting.Text),
        };
        if (!opening.Opened)
        {
            await ShowDialogSafelyAsync(new ContentDialog
            {
                Title = OutsideDoorWording.DidNotOpenTitle(assistant),
                Content = OutsideDoorWording.CouldNotStart(assistant, _course.Code),
                CloseButtonText = "OK",
            });
            return;
        }
        FixWithAssistant.NoteOnTheTrail(assistant, handover, greeting, _course.Code, _sectionNumber);
        if (await opening.StoppedAtOnce && !_isTornDown)
            await ShowDialogSafelyAsync(new ContentDialog
            {
                Title = OutsideDoorWording.DidNotOpenTitle(assistant),
                Content = OutsideDoorWording.CopilotStoppedAtOnce,
                CloseButtonText = "OK",
            });
    }

    // ---- The links checklist (#392, #399, #405) ---------------------------

    /// <summary>The list is up, or a press of Review… or Dismiss is being answered; changed only by <see cref="TheReviewIsUp"/>.</summary>
    private bool _reviewIsUp;

    /// <summary>The keyboard, while the band's two buttons are greyed by a press of one of them.</summary>
    private readonly KeyboardWhileGreyed _bandKeyboard = new();

    /// <summary>
    /// Review… in the band: the list of those pages, as the section's menu
    /// opens it. The ONLY thing on this page that opens the list (#991).
    /// </summary>
    private async void HiddenPagesReview_Click(object sender, RoutedEventArgs e)
    {
        if (_reviewIsUp || TheFolderIsAway || _window.Workspace.WorkspacePath is not { } folder) return;
        TheReviewIsUp(true, HiddenPagesReview);
        bool isAway = false;
        try
        {
            WhereTheFolderIs asked = await _window.AskForTheFolderAsync();
            // Nothing found, in a folder that has just gone, says nothing of the section (#1068, ruling 225.5).
            while (asked != WhereTheFolderIs.Away
                   && (LinksChecklistShowing.Offer(_course, _sectionNumber) is null || !LinksChecklistShowing.IsFresh(_course, _sectionNumber)))
            {
                asked = await _window.AskForTheFolderAsync();
                if (asked == WhereTheFolderIs.Here) break;
            }
            isAway = asked == WhereTheFolderIs.Away;
            if (isAway) return;
            if (LinksChecklistShowing.Offer(_course, _sectionNumber) is not { } offer) return;
            LinksChecklistSaid? said = LinksChecklistShowing.IsFresh(_course, _sectionNumber)
                ? await LinksChecklistDialog.OfferAsync(folder, _course, _sectionNumber, offer, LinksChecklistShowing.FromTheBand, sheet => ShowHealthDialogAsync(() => sheet))
                : new LinksChecklistSaid(LinksChecklistWording.Fill(LinksChecklistWording.NeedsAPreviewFirst,
                    new Dictionary<string, string> { ["course"] = _course.Code, ["section"] = _sectionNumber.ToString() }));
            if (said is not null) await SayAsync(said);
            _ = RefreshPublishedMarker();
        }
        catch (Exception ex) { App.LogDiagnostic($"Links checklist: {ex.Message}"); }
        finally
        {
            TheReviewIsUp(false, HiddenPagesReview);
            // Publish answered it, or the build since has nothing to list. From a folder that is not there the line would go unanswered.
            if (!isAway)
                ReadTheHiddenPages();
        }
    }

    /// <summary>
    /// A front page left refused, by Done or by an assistant, is changed before
    /// a preview or a deploy somebody asked for (#1175, rulings 227.5 and
    /// 230.1), with nothing said. Off this thread, since another program may
    /// hold the page.
    /// </summary>
    /// <returns>Whether it was waited for: then what the caller asked before may have changed. False, at once, when nothing is remembered.</returns>
    private async Task<bool> AFrontPageLeftBehindIsChangedAsync(string folder)
    {
        string code = _course.Code;
        int section = _sectionNumber;
        if (!FrontPageLeftBehind.IsRemembered(_course.DirectoryPath, section)) return false;
        await Task.Run(() => SectionVerbs.ChangeTheFrontPageLeftBehind(folder, code, section));
        return true;
    }

    /// <summary>Today's-class question launches nothing; anything that tries is refused.</summary>
    private sealed class NoLauncher : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation) =>
            Task.FromResult(new LaunchOutcome(false, "Not from the front page question."));
    }

    /// <returns>True only when Show on Front Page WROTE the page (#514: the
    /// press then opens the front page, whatever it asked for).</returns>
    private async Task<bool> OfferTodaysClassAsync(string folder)
    {
        var askedOn = DateOnly.FromDateTime(DateTime.Now);
        AssistWorkspace workspace;
        TodaysClassOnTheFrontPage.Offering? offer;
        try
        {
            // Inside the try (#1022 item 1): a folder with no launcher was
            // refused here and only logged, and the press did nothing. Now the
            // press goes on, the run cannot start, and the wait says so under
            // "Cannot Preview Yet" (WaitForPreviewServer), one path for a
            // launcher gone before the press and one gone after its checks.
            workspace = new AssistWorkspace(folder, new NoLauncher(), undo: new UndoHistory())
                { Surface = AssistSurface.LocalWindow };   // in-process: Plantoir's own, never an outside assistant (fix round ruling 7)
            offer = workspace.TodaysClassOffer(_course.Code, _sectionNumber, askedOn);
        }
        catch (Exception ex) { App.LogDiagnostic($"Today's class: {ex.Message}"); return false; }
        if (offer is null) return false;

        var noun = _course.Configuration.ClassNoun;
        try
        {
            // The words are set once and never reset on dismissal (the mac
            // flashed "Cannot Preview Yet" while the question closed).
            var answer = await ShowDialogSafelyAsync(new ContentDialog
            {
                Title = TodaysClassOnTheFrontPage.Question(offer.Show),
                Content = new TextBlock { Text = TodaysClassOnTheFrontPage.Because(noun, offer.Shows), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = TodaysClassOnTheFrontPage.Show,
                CloseButtonText = TodaysClassOnTheFrontPage.NotToday,   // Escape is Not Today
                DefaultButton = ContentDialogButton.Primary,
            });
            if (answer is null) return false;   // never shown: nothing was answered, nothing is written
            if (answer != ContentDialogResult.Primary)
            {
                workspace.DeclineTodaysClass(_course.Code, _sectionNumber, askedOn, offer);
                return false;
            }

            // Each try: busy checks again, then decided again for the day ASKED.
            TodaysClassOnTheFrontPage.Offering asked = offer;
            TodaysClassOnTheFrontPage.Outcome TryOnce()
            {
                bool busy = IsDeploying || CourseActivity.IsBuildingElsewhere(folder, _course.Code, _sectionNumber);
                if (!busy) return workspace.ShowTodaysClass(_course.Code, _sectionNumber, askedOn, asked);
                ActivityTrail.Note(ActivityTrail.Event.LeftTheFrontPageAsItWas,
                    $"{_course.Code}/{_sectionNumber} · left the front page as it was — it changed while the teacher was asked: {asked.Show} offered, it showed {asked.Shows}");
                return new TodaysClassOnTheFrontPage.Outcome.NoLongerOffered();
            }
            var outcome = await TodaysClassOnTheFrontPage.ShowWithTryAgainAsync(
                asked, noun, ReferenceCourse.ShownCode(_course), _sectionNumber, TryOnce, ShowAlertAsync);
            if (outcome is TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange landed)
            {
                var alert = TodaysClassOnTheFrontPage.AnotherChangeAlertFor(offer, landed, noun, ReferenceCourse.ShownCode(_course), _sectionNumber);
                await alert.PressedAsync(await ShowAlertAsync(alert.Shows), ShowAlertAsync, FolderActions.OpenFolder);
            }
            // The page shows the class either way.
            return outcome is TodaysClassOnTheFrontPage.Outcome.Written or TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange;
        }
        catch (Exception ex) { App.LogDiagnostic($"Today's class: {ex.Message}"); return false; }
    }

    /// <summary>
    /// Renders an alert's plain description (<see cref="TodaysClassOnTheFrontPage.AlertDescription"/>)
    /// and nothing more: what it shows, which button is the default and what a
    /// press does are the description's, tested without a screen
    /// (W7b2-9 review 1, MEDIUM 1). Answers the button pressed, or null when
    /// the alert could not be shown.
    /// </summary>
    private async Task<TodaysClassOnTheFrontPage.AlertButton?> ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription alert)
    {
        var dialog = new ContentDialog
        {
            Title = alert.Title,
            Content = new TextBlock { Text = alert.Message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = alert.CloseButton,
            DefaultButton = alert.Default == TodaysClassOnTheFrontPage.AlertButton.Action ? ContentDialogButton.Primary : ContentDialogButton.Close,
        };
        if (alert.ActionButton is { } action) dialog.PrimaryButtonText = action;
        return await ShowDialogSafelyAsync(dialog) switch
        {
            ContentDialogResult.Primary => TodaysClassOnTheFrontPage.AlertButton.Action,
            ContentDialogResult.None => TodaysClassOnTheFrontPage.AlertButton.Close,
            _ => null,
        };
    }

    private async Task SayAsync(LinksChecklistSaid said)
    {
        await ShowHealthDialogAsync(() => new ContentDialog
        {
            Title = LinksChecklistWording.MenuItem.TrimEnd('…'),
            Content = LinksChecklistDialog.WhatWasSaid(said),
            CloseButtonText = "OK",
        });
    }

    /// <param name="readAgain">Read when its turn comes: what to say by then, or null for nothing. None: <paramref name="outcome"/> as it is.</param>
    private async Task PresentRepairOutcomeAsync(SiteHealthRepair.Outcome outcome, Func<SiteHealthRepair.Outcome?>? readAgain = null)
    {
        SiteHealthRepair.Outcome? now = outcome;
        _healthDialogIsUp = true;
        ContentDialogResult? choice;
        try
        {
            choice = await ShowHealthDialogAsync(() => FolderProblemsDialog.RepairOutcome(now!),
                                                 () => readAgain is null || (now = readAgain()) is not null);
        }
        finally { _healthDialogIsUp = false; }
        if (choice == ContentDialogResult.Primary) await PreviewAgainAfterRepairAsync();
    }

    /// <summary>
    /// Why "Preview Again" would not work just now, or null when it would.
    ///
    /// <para>Say so rather than swallowing the press. Every other gated control
    /// here disables itself or explains; a button that quietly does nothing is
    /// the silence this whole feature exists to remove, arriving in the button
    /// meant to end it.</para>
    ///
    /// <para>The publish question is asked of <see cref="CourseActivity"/>, not
    /// of this view's own deploy runner: the assistant publishes the same
    /// section in the same process and is invisible to it. And it says "this
    /// course", not "this section", because the check matches on the folder and
    /// the course code and deliberately ignores the section number — publishing
    /// section 2 would otherwise be reported as section 1 publishing.</para>
    /// </summary>
    /// <param name="notesIt">False when the answer is only read again, so the trail has the press once.</param>
    private SiteHealthRepair.Outcome? WhyTheRepairCannotBePreviewedNow(bool notesIt = true)
    {
        if (_window.Workspace.WorkspacePath is not { } workspacePath) return null;

        // Never while a Rename folder of the course is under way, in any
        // window (#899 W8b-19a2): asked at the press, so the preview is
        // neither stopped nor started, and again after the stop.
        if (CourseActivity.FolderRenameRefusal(workspacePath, _course.Code) is { } renaming)
            return new SiteHealthRepair.Outcome("Cannot Preview Yet", renaming, false);

        // Said in the same shape as the other two rather than through
        // AnotherProgramStandsInTheWay()'s own dialog: that one is a second
        // ContentDialog raised while the outcome dialog is still closing,
        // which WinUI refuses — and its refusal is swallowed, so the press
        // would do nothing and say nothing. Silence, in the button meant to
        // end silence. The same rule as Preview itself (#289): another
        // program's build, publish or preview of this section declines it.
        if (WorkLease.InTheWay(WorkLease.Asker.ABuild, workspacePath, _course.Code, claim: null, section: _sectionNumber) is { } other)
        {
            if (notesIt)
                ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
                    WorkLease.DeclineTrailLine("Preview after a repair", other, _sectionNumber), _course.Code, _sectionNumber);
            return new SiteHealthRepair.Outcome(
                "Cannot Preview Yet",
                WhyAPreviewIsDeclined(workspacePath, other),
                false);
        }

        if (_lease is null && PreviewLeases.Active.Any(
                lease => WorkingFolder.IsTheSame(lease.FolderPath, workspacePath)
                         && lease.CourseCode == _course.Code
                         && lease.SectionNumber == _sectionNumber))
        {
            return new SiteHealthRepair.Outcome(
                "This section is open in another window.",
                "Preview it from there to see the change.",
                false);
        }

        if (DeployIsUnderWay
            || CourseActivity.IsPublishing(workspacePath, _course.Code))
        {
            return new SiteHealthRepair.Outcome(
                "Plantoir is deploying this course just now.",
                // Deliberately not "press Preview Again": this is the outcome
                // whose button is withheld, and naming a button that is not on
                // screen is worse than saying nothing.
                "You can preview it again once that has finished, and the change will be there.",
                false);
        }
        return null;
    }

    /// <summary>
    /// Build the site again after a repair, so the teacher can see it.
    ///
    /// <para>A preview that is already up is stopped and started again rather
    /// than left alone: <c>content/</c> is a one-off copy made during the
    /// build, and the only watcher in preview mode syncs the built site out to
    /// this PC — nothing carries a folder restored on disk into a preview that
    /// is already serving. Live reload does not cover this.</para>
    ///
    /// <para>The LEASE decides whether to stop, not the window's appearance: a
    /// preview whose wait timed out has cleared <c>_isWaitingForServer</c> and
    /// never set <c>_previewUrl</c> while still holding the port, so asking
    /// those two would skip the stop and then be refused the lease — raising a
    /// refusal dialog out of a repair.</para>
    ///
    /// <para>One consequence worth knowing: a preview build is never
    /// deploy-fresh (<c>app-rules.json</c> -&gt; <c>buildFreshness</c>), so
    /// previewing after a successful publish means the NEXT publish rebuilds.
    /// Correct rather than unfortunate, and largely moot — the repair puts
    /// content back, which forces a rebuild anyway.</para>
    /// </summary>
    private async Task PreviewAgainAfterRepairAsync()
    {
        // Recorded AT ONCE, before anything is awaited (#928 item 7, the
        // mac's #813): the press is this page's token, which leaving the page
        // abandons (OnUnloaded), the quit abandons (QuitGoingAhead's pass)
        // and a later press replaces. The start after the stop runs only if
        // the token survived it; a press that starts nothing says why on the
        // trail (preview again abandoned).
        Guid press = PreviewAgainPresses.Shared.Press(_previewAgainOwner);
        try
        {
            // Asked AGAIN, at the press. The button was offered when the
            // outcome dialog was built, and a teacher reads for as long as
            // they like — a publish can start in that time, from the assistant
            // as easily as from this window, and starting a build into a
            // course being published is the race DeployAsync spends thirty
            // lines avoiding. Withheld here means saying so, in the same
            // dialog shape, rather than swallowing the press.
            if (WhyTheRepairCannotBePreviewedNow() is { } instead)
            {
                await PresentTheRepairsRefusalAsync(instead);
                return;
            }

            // The stop can take ~20 seconds with the dialog already gone, and
            // the teacher is free to click another section meanwhile — which
            // replaces this view and abandons the press. Starting a preview
            // from a view nobody can see leaves a running preview.ps1 on a
            // runner with no window and a lease that refuses the section's
            // own Preview button afterwards.
            bool previewIsUp = _lease is not null || _previewRunner.IsRunning;
            await PreviewAgainPresses.CarryOutAsync(PreviewAgainPresses.Shared, _previewAgainOwner, press,
                                                    _course.Code, _sectionNumber, previewIsUp,
                                                    stop: StopPreviewAsync,
                                                    start: StartPreviewAgainAfterTheStop);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"PreviewAgainAfterRepairAsync exception: {ex}");
        }
        finally
        {
            PreviewAgainPresses.Shared.Finish(press, _previewAgainOwner);
        }
    }

    /// <summary>
    /// Why Preview Again could not start: at the press, or after the stop,
    /// where it is shown without holding up the press's end (the review's L5),
    /// so it has its own catch. Over the Coverage tab it waits until the
    /// teacher leaves the tab (<c>alertsWait</c>, the mac's
    /// <c>pendingRepairOutcome</c>).
    /// </summary>
    private async Task PresentTheRepairsRefusalAsync(SiteHealthRepair.Outcome outcome)
    {
        if (SectionTabBar.AlertsWait(ShownTab))
        {
            _repairRefusalHeldOnCoverage = outcome;
            return;
        }
        try { await PresentRepairOutcomeAsync(outcome, TheRepairsRefusalAsItStandsNow); }
        catch (Exception ex) { App.LogDiagnostic($"Preview Again's refusal could not be shown: {ex}"); }
    }

    /// <summary>
    /// The refusal, read again when its turn to be shown comes: another dialog
    /// may have been up for long. Null when nothing stands in the way any
    /// more; kept for later when the Coverage tab is up by then.
    /// </summary>
    private SiteHealthRepair.Outcome? TheRepairsRefusalAsItStandsNow()
    {
        if (_isTornDown || WhyTheRepairCannotBePreviewedNow(notesIt: false) is not { } stands) return null;
        if (!SectionTabBar.AlertsWait(ShownTab)) return stands;
        _repairRefusalHeldOnCoverage = stands;
        return null;
    }

    /// <summary>The repair's start, once its press has survived the stop.</summary>
    private void StartPreviewAgainAfterTheStop()
    {
        if (_isTornDown || !IsLoaded) return;
        // Asked AGAIN after the stop, for the reason DeployAsync gives at
        // the same point in its own sequence: the leases came off with the
        // preview and the stop takes long enough for somebody else to
        // start. WorkLease is an announcement, not a refusal, so nothing
        // downstream would stop a build landing on top of the assistant's.
        if (WhyTheRepairCannotBePreviewedNow() is { } nowInstead)
        {
            _ = PresentTheRepairsRefusalAsync(nowInstead);
            return;
        }
        _ = StartAutomatedPreview(isAskedFor: true);   // Preview Again, pressed (#1175)
    }

    /// <summary>
    /// <see cref="ShowDialogSafelyAsync"/>, for a report that must not be lost
    /// because another dialog is up or still closing: it waits its turn (#1126).
    /// </summary>
    private Task<ContentDialogResult?> ShowHealthDialogAsync(Func<ContentDialog> make, Func<bool>? isStillWanted = null) =>
        DialogGate.ShowInTurnAsync(make, () => _window.IsClosed ? null : EffectiveXamlRoot,
                                   () => !_window.IsClosed && (isStillWanted is null || isStillWanted()));

    // ---- Preview ---------------------------------------------------------

    /// <summary>
    /// Smoke-test entry: the same path the Preview button takes — at the
    /// FRONT page, whatever the setting says (#514): a smoke run or a
    /// marketing picture must not depend on what a teacher last read.
    /// </summary>
    public void StartPreviewForAutomation() => _ = PressPreviewAsync(atLastViewed: false);

    /// <summary>
    /// Start the preview if nothing is currently previewing. If a preview
    /// is already serving, starting is skipped — live reload will catch the
    /// edit on its own, and starting again would tear down and rebuild the
    /// very thing the teacher was being shown.
    /// </summary>
    /// <param name="isAskedFor">Somebody asked for it (<see cref="AFrontPageLeftBehindIsChangedAsync"/>).</param>
    public void StartPreviewIfIdle(bool isAskedFor = false)
    {
        try
        {
            if (_previewRunner.IsRunning || _isWaitingForServer || _previewUrl is not null) return;
            _ = StartAutomatedPreview(isAskedFor);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"StartPreviewIfIdle exception: {ex}");
        }
    }

    /// <summary>
    /// Start a preview for the assistant, the menu or a repair, and answer
    /// as soon as the start is DECIDED (#928 review 2, M3): no sentence when
    /// the run has started (or this window's own start was already under way),
    /// otherwise the refusal's, or "did not finish building" where nothing
    /// started and there is no other sentence (#1125). A refusal is answered
    /// once its dialog is up or could not be shown, and says which (#1022);
    /// nobody waits on the OK. The caller
    /// reports from this answer, so nobody says "rebuilding" for a start that
    /// was refused or failed. The build and its wait for the page go on after
    /// the answer.
    /// </summary>
    /// <param name="isAskedFor">Somebody asked for it (<see cref="AFrontPageLeftBehindIsChangedAsync"/>); not a rebuild Plantoir makes by itself.</param>
    private Task<PreviewAnswer> StartAutomatedPreview(bool isAskedFor = false)
    {
        var decided = new TaskCompletionSource<PreviewAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        RunTheAutomatedStart(decided, forTheMap: null, isAskedFor);
        return decided.Task;
    }

    /// <param name="forTheMap">Make the Map (Again)'s own start (#811): its refusals are said in the Coverage tab, never in a dialog.</param>
    private async void RunTheAutomatedStart(TaskCompletionSource<PreviewAnswer> decided, StartForTheMap? forTheMap, bool isAskedFor = false)
    {
        // What this start took, for the catch below (the review's L2).
        PreviewLeases.Lease? heldLease = null;
        Guid heldStart = Guid.Empty;
        try
        {
            // FIRST (#928, the mac's #812): the window's own start, waiting
            // for a stop or building, is the build; this start does nothing.
            // It used to release that start's lease and overwrite its build
            // record, which nothing then ended, so quitting asked for ever.
            var meets = _stopsUnderWay > 0 ? PreviewStarts.PressMeets.AStopUnderWay : PreviewStarts.PressMeets.AStartUnderWay;
            if (SaidAStartIsAlreadyUnderWay())
            {
                decided.TrySetResult(new PreviewAnswer(PreviewStarts.AnswerToARebuildThatMet(meets, _course.Code, _sectionNumber.ToString())));
                return;
            }
            // Never while this app saves a copy of the course (873-9d3, the mac's
            // AssistToolRunner 2794): the sentence handed back, no dialog, before
            // anything is stopped or started.
            if (CourseIsBeingCopied)
            {
                decided.TrySetResult(new PreviewAnswer(AssistWording.CourseIsBeingCopied(_course.Code)));
                return;
            }
            // #949 E2b: never while an Undo moves this section; the ruled
            // "did not build" handed back, no dialog, nothing stopped or started.
            if (ThisSectionIsBeingUndone)
            {
                decided.TrySetResult(new PreviewAnswer(AssistWording.PreviewDidNotBuild(_course.Code, _sectionNumber.ToString())));
                return;
            }
            // Never while a Rename folder of the course is under way, in any
            // window (#899 W8b-19a2): before anything is stopped or started.
            if (_window.Workspace.WorkspacePath is { } renamingIn
                && CourseActivity.FolderRenameRefusal(renamingIn, _course.Code) is { } renaming)
            {
                if (SaidInTheTab(forTheMap, renaming, decided)) return;
                await ShowPreviewRefusal(renaming, decided);
                return;
            }
            if (_previewRunner.IsRunning) { StopPreview(); return; }
            if (_window.Workspace.WorkspacePath is not { } workspacePath) return;
            // Before any lease is released or taken (#386).
            if (await RefusedWhileThisSectionDeploys(workspacePath, forTheMap, decided)) return;
            // #473; answered without waiting on the OK, as the refusals below (#1125).
            if (ToolchainReadiness.Refusal(workspacePath) is { } notReady)
            {
                if (SaidInTheTab(forTheMap, notReady, decided)) return;
                await _window.RefusedWhileTheFolderIsGettingReady(workspacePath, "Cannot Preview Yet",
                    isUp: () => decided.TrySetResult(new PreviewAnswer(notReady, IsShownInTheWindow: true)));
                decided.TrySetResult(new PreviewAnswer(notReady));   // when it could not be shown
                return;
            }
            // Nothing is taken yet, so another start may begin meanwhile.
            if (isAskedFor && await AFrontPageLeftBehindIsChangedAsync(workspacePath))
            {
                if (_isTornDown) return;
                if (SaidAStartIsAlreadyUnderWay())
                {
                    decided.TrySetResult(new PreviewAnswer(PreviewStarts.AnswerToARebuildThatMet(
                        _stopsUnderWay > 0 ? PreviewStarts.PressMeets.AStopUnderWay : PreviewStarts.PressMeets.AStartUnderWay,
                        _course.Code, _sectionNumber.ToString())));
                    return;
                }
            }
            // Decided here, so the stop that follows names the same folder.
            _folderThisSectionWorksIn = workspacePath;

            // A lease this window left behind is its own to clear; a start
            // under way returned above.
            ReleaseLease();

            var began = PreviewStarts.Begin(workspacePath, _course.Code, _sectionNumber, owner: _window);
            if (began.Refusal is { } refusal)
            {
                App.LogDiagnostic($"StartAutomatedPreview refused for {_course.Code} Section {_sectionNumber}: {refusal}");
                // Shown as the press shows it, and the caller is told the
                // same sentence, so it never says "rebuilding" (M3).
                if (SaidInTheTab(forTheMap, refusal, decided)) return;
                await ShowPreviewRefusal(refusal, decided);
                return;
            }
            if (!TookTheStart(workspacePath, began, forTheMap is null ? "the assistant's rebuild" : "Preview", out var ownLease, out Guid thisStart, out WorkLease.Other? declinedBy))
            {
                if (declinedBy is not null)
                {
                    string declined = WhyAPreviewIsDeclined(workspacePath, declinedBy);
                    if (SaidInTheTab(forTheMap, declined, decided)) return;
                    await ShowPreviewRefusal(declined, decided);
                }
                return;
            }
            heldLease = ownLease;
            heldStart = thisStart;

            // The same stop-sweep race the deploy path guards against: a
            // just-stopped preview's sweep would kill this one's build.
            await PreviewStopper.WaitForStopsToFinish(_course.Code, _sectionNumber);
            if (!TheParkedStartStillBelongs(thisStart, ownLease)) return;
            // Nothing is awaited from here to the launch: a press abandoned
            // while the stops finished launches nothing.
            if (forTheMap is not null && !forTheMap.MayLaunch())
            {
                ReleaseLease();
                RefreshChrome();
                return;
            }

            _previewUrl = null;
            _lastLoadedUrl = null;
            _isWaitingForServer = true;
            _previewRunner.Milestones = TaskMilestones.Preview;
            ShowAnotherProgramsDeployAsAClosing(workspacePath);
            // The build reports what it would change in the course (found
            // folders, class dates, a front page's title quotes) in a file of
            // this run's own in the builds folder, and it lands here as ONE
            // step of its own, Undo Preview (#899 Win-19).
            var preflightReport = PreflightReport.ForAPreview(workspacePath, _course, "sheet");
            _previewRunner.Run("preview.ps1",
                PreviewCommand.PreviewArguments(_course.Code, _sectionNumber, ownLease.Port, preflightReport.FilePath),
                workspacePath, preflightReport: preflightReport);
            // Answered from what the run did (#1125): at once when it started,
            // otherwise by the wait below, which shows why it could not.
            if (_previewRunner.LaunchProblem is null) decided.TrySetResult(PreviewAnswer.UnderWay);
            // The section's last preview start, for a view that comes back with
            // none of its own: a later preview wins over a finished deploy (#728).
            _deployRun.NotePreviewStarted(_previewRunner.StartedAt ?? DateTime.UtcNow);
            if (forTheMap is not null && _previewRunner.LaunchProblem is { } problem)
            {
                // The wait below would say it in a dialog. What the start holds
                // goes back here, and not as the end of a build that had begun.
                NoteThePreviewCouldNotStart(problem, _previewRunner.LaunchProblemDetail);
                SaidInTheTab(forTheMap, problem, decided);
                _isWaitingForServer = false;
                ReleaseLease();
                RefreshChrome();
                return;
            }
            RefreshChrome();
            await WaitForPreviewServer(forTheMap?.OpensAt, decided);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"StartAutomatedPreview exception: {ex}");
            HandBackAfterAFailure(heldLease, heldStart);
        }
        finally
        {
            // Every way out not answered above started nothing (#1125).
            decided.TrySetResult(new PreviewAnswer(AssistWording.PreviewDidNotBuild(_course.Code, _sectionNumber.ToString())));
        }
    }

    /// <summary>
    /// REBUILD the preview (#489, Q1): stop a serving one, then start it
    /// again — or start one. Section ▸ Rebuild Preview and the in-app
    /// assistant's rebuild_preview both come here; before, they reached
    /// <see cref="StartPreviewIfIdle"/>, which returns at once while a preview
    /// serves, so "rebuilding" was said and nothing was rebuilt.
    /// </summary>
    /// <returns>The start's answer (<see cref="StartAutomatedPreview"/>): no sentence only when a build is under way.</returns>
    /// <param name="isAskedFor">Somebody asked for it (<see cref="AFrontPageLeftBehindIsChangedAsync"/>); not a rebuild Plantoir makes by itself after a change.</param>
    public async Task<PreviewAnswer> RebuildPreviewAsync(bool isAskedFor = false)
    {
        try
        {
            // Never while a Rename folder of the course is under way, in any
            // window (#899 W8b-19a2, the mac's AssistToolRunner 2797): asked
            // before the serving preview is stopped, and said under "Cannot
            // Preview Yet" as the start's other refusals are. Answered once
            // its dialog is up, or could not be (as RunTheAutomatedStart does, #928
            // review 2 M3): the runner and the assistant never wait on the OK.
            // A copy of the course being saved comes first (873-9d3, the mac's
            // AssistSiteWork 155): the sentence handed back, no dialog.
            if (CourseIsBeingCopied) return new PreviewAnswer(AssistWording.CourseIsBeingCopied(_course.Code));
            if (_window.Workspace.WorkspacePath is { } renamingIn
                && CourseActivity.FolderRenameRefusal(renamingIn, _course.Code) is { } renaming)
            {
                var answered = new TaskCompletionSource<PreviewAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
                _ = ShowPreviewRefusal(renaming, answered);
                return await answered.Task;
            }
            // #949 E2b: never while an Undo moves this section, before the
            // serving preview is stopped; the ruled "did not build", no dialog.
            if (ThisSectionIsBeingUndone) return new PreviewAnswer(AssistWording.PreviewDidNotBuild(_course.Code, _sectionNumber.ToString()));
            await StopPreviewIfRunningAsync();
            // The stop can take a while; a view replaced meanwhile must not
            // start a preview nobody can see (PreviewAgainAfterRepairAsync's reason).
            if (_isTornDown || !IsLoaded) return new PreviewAnswer(AssistWording.PreviewDidNotBuild(_course.Code, _sectionNumber.ToString()));
            return await StartAutomatedPreview(isAskedFor);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"RebuildPreviewAsync exception: {ex}");
            return new PreviewAnswer(AssistWording.PreviewDidNotBuild(_course.Code, _sectionNumber.ToString()));
        }
    }

    /// <summary>Stop the preview if one is up — the assistant's half of stop, edit, start again.</summary>
    public void StopPreviewIfRunning()
    {
        if (_previewRunner.IsRunning || _isWaitingForServer || _previewUrl is not null || _lease is not null)
        {
            StopPreview();
        }
    }

    /// <summary>Asynchronously stop the preview if running, awaiting container process termination.</summary>
    public async Task StopPreviewIfRunningAsync()
    {
        if (_previewRunner.IsRunning || _isWaitingForServer || _previewUrl is not null || _lease is not null)
        {
            await StopPreviewAsync();
        }
    }

    /// <summary>Smoke-test entry: open the console details pane.</summary>
    public void ShowDetailsForAutomation() => Progress.ExpandDetailsForAutomation();

    /// <summary>Smoke-test entry: the same path the Deploy button takes.</summary>
    public void StartDeployForAutomation() => Deploy_Click(this, new RoutedEventArgs());

    /// <summary>
    /// The assistant's entry point: the same path as the Deploy button, but
    /// AWAITS the real outcome instead of returning the moment the click was
    /// dispatched. Returns <see cref="DeployAsync"/>'s own return value
    /// directly — deliberately NOT correlated through a shared field, so a
    /// second call in flight at the same time (the busy branch in
    /// <c>AssistAgent.RunTool</c> fires one of these even while a deploy is
    /// already running, to nudge the app forward) gets its OWN outcome and
    /// can never steal or orphan another caller's pending await.
    /// </summary>
    /// <remarks>
    /// The assistant's runner has ALREADY put the question about classes
    /// dated after the next class (#475) through
    /// <see cref="AskAboutClassesDatedLaterForTheAssistantAsync"/>, before it
    /// stopped the preview — so it is not asked twice here (the plan review's M4).
    /// </remarks>
    public Task<string?> StartDeployForAutomationAsync()
    {
        // 873-9d3: the assistant's deploy while this app saves a copy of the
        // course hands the sentence back with no dialog (the mac's
        // AssistSiteWork 271); DeployWillBeRefused kept the preview and the
        // question about later classes from being touched first.
        if (CourseIsBeingCopied)
            return Task.FromResult<string?>(AssistWording.CourseIsBeingCopied(_course.Code));
        return DeployAsync(alreadyAsked: true);
    }

    /// <summary>
    /// Refuse to start a build while the assistant is running one.
    ///
    /// Checked at the CLICK, not just when the buttons were last drawn: a
    /// build can start at any moment in the other process, and the chrome only
    /// redraws when a runner or the browser says something. The disabled
    /// button is the courtesy; this is the guarantee.
    ///
    /// Both would otherwise build into
    /// <c>.merged_output/section&lt;N&gt;/</c>, which the build clears before
    /// writing — so the loser serves a half-written site, or deploys files
    /// the other just deleted.
    ///
    /// It waits on a BUILD, never on the conversation. Waiting on the whole
    /// session made a teacher choose between watching their preview and
    /// talking about it, and those two things belong together.
    /// </summary>
    /// <remarks>
    /// Since #289 (mac #156) ANOTHER program's build, publish or PREVIEW of
    /// this section, or work that names no section (#868), declines a build here — every build first ends that
    /// section's serving preview — and a publish set for later is one of
    /// those programs, since it now writes leases too. This first look is
    /// the quick answer; the guarantee is <see cref="DeclinedAfterTaking"/>.
    /// </remarks>
    /// <param name="aPreview">Whether a preview was asked for, rather than a deploy: it chooses the sentence, as on the mac.</param>
    private async Task<string?> AnotherProgramStandsInTheWay(string asked, string title, bool aPreview)
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return null;
        if (WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, _course.Code, claim: null, section: _sectionNumber) is not { } other) return null;

        ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
            WorkLease.DeclineTrailLine(asked, other, _sectionNumber), _course.Code, _sectionNumber);
        string sentence = aPreview ? WhyAPreviewIsDeclined(folder, other) : WorkLease.DeclinedInTheWindow(_course.Code, other.Kind);
        var dialog = new ContentDialog
        {
            Title = title,
            Content = sentence,
            CloseButtonText = "OK",
        };
        await ShowDialogSafelyAsync(dialog);
        RefreshChrome();
        return sentence;
    }

    /// <summary>
    /// A preview of a section cannot start while THIS copy of the app is
    /// deploying that same section — from this window or another (#386 / mac
    /// #381, <c>shared-rules.json → previewWhileItsSectionDeploys</c>, layer
    /// <c>window</c>). Asked FIRST on every way into a preview (the button,
    /// the assistant and the restart path), from the in-process publish record
    /// every Deploy writes. The disabled button was the only thing in the way
    /// before, and it covered only this window's own Deploy. Another
    /// program's deploy is refused by its work lease; a command
    /// line's by preview.ps1 reading the process table.
    /// </summary>
    private async Task<bool> RefusedWhileThisSectionDeploys(string workspacePath, StartForTheMap? forTheMap = null,
                                                            TaskCompletionSource<PreviewAnswer>? decided = null)
    {
        if (!CourseActivity.IsPublishingSection(workspacePath, _course.Code, _sectionNumber)) return false;
        ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
                           "declined Preview \u00b7 this section is being deployed by this copy of Plantoir",
                           _course.Code, _sectionNumber);
        string sentence = AssistWording.SectionIsBeingDeployed(_course.Code, _sectionNumber.ToString());
        if (SaidInTheTab(forTheMap, sentence, decided)) return true;
        var dialog = new ContentDialog
        {
            Title = "Cannot Preview Yet",
            Content = sentence,
            CloseButtonText = "OK",
        };
        await ShowAndAnswerAsync(dialog, sentence, decided);
        return true;
    }

    /// <summary>
    /// Take-then-check (#289): called right AFTER this view has taken its own
    /// build lease, with nothing awaited in between. Counts only leases taken
    /// before <paramref name="claim"/>, so of two programs that race exactly
    /// one goes ahead. Declined: this view's preview leases are given back and
    /// the trail says why; the caller says the sentence (or, for the
    /// assistant's restart, nothing — its tool answer already went).
    /// </summary>
    private WorkLease.Other? DeclinedAfterTaking(string folder, WorkLease.Claim claim, string asked)
    {
        if (WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, _course.Code, claim, _sectionNumber) is not { } other) return null;
        ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
            WorkLease.DeclineTrailLine(asked, other, _sectionNumber), _course.Code, _sectionNumber);
        ReleaseLease();
        RefreshChrome();
        return other;
    }

    /// <summary>
    /// What a preview of this section is told when another program's lease
    /// declined it. The leases are read again for the sentence only: the
    /// decision is made.
    /// </summary>
    private string WhyAPreviewIsDeclined(string folder, WorkLease.Other inTheWay) =>
        WorkLease.PreviewDeclinedInTheWindow(_course.Code, _sectionNumber, inTheWay, WorkLease.LiveLeasesOfOthers(folder));

    /// <summary>
    /// The toolbar button. Where the press opens is read HERE, at the click
    /// and before any question (#514: the setting, or the other while Alt —
    /// and not Ctrl+Alt, which is AltGr — is held); the menu's two items pass
    /// their own instead and never read the keyboard.
    /// </summary>
    private async void PreviewOrStop_Click(object sender, RoutedEventArgs e)
    {
        bool atLastViewed = PreviewStartPage.OpensAtLastViewed(
            PreviewStartPage.Read(App.Settings.PreviewOpensAt),
            PreviewStartPage.ModifierHeld(MainWindow.KeyIsDown(Windows.System.VirtualKey.Menu),
                                          MainWindow.KeyIsDown(Windows.System.VirtualKey.Control)));
        await PressPreviewAsync(atLastViewed);
    }

    /// <summary>A teacher's press of Preview (or of Stop Preview), asking for the page last viewed or not.</summary>
    private async Task PressPreviewAsync(bool atLastViewed)
    {
        // What this start took, for the catch below (the review's L2).
        PreviewLeases.Lease? heldLease = null;
        Guid heldStart = Guid.Empty;
        try
        {
            if (_previewRunner.IsRunning) { StopPreview(); return; }
            // 873-9d3: a press that got past the greyed button while this app
            // saves a copy of the course returns, saying nothing (the mac's
            // previewButtonPressed 2462 to 2464).
            if (CourseIsBeingCopied) return;
            // #949 E2b: and while an Undo moves this section, the same way.
            if (ThisSectionIsBeingUndone) return;
            // #928 (the mac's #812): a second press while this window's own
            // start waits for a stop or builds does nothing. It used to reach
            // PreviewLeases.Take and be refused by the window's own lease with
            // the sentence about another window.
            if (SaidAStartIsAlreadyUnderWay()) return;
            // A Rename folder of the course under way, in any window (#899
            // W8b-19a2): refused at the click, before any question or lease.
            if (_window.Workspace.WorkspacePath is { } renamingIn
                && CourseActivity.FolderRenameRefusal(renamingIn, _course.Code) is { } renaming)
            {
                await ShowPreviewRefusal(renaming);
                return;
            }
            // Before any lease is taken or anything stopped (#386).
            if (_window.Workspace.WorkspacePath is { } deployingFolder &&
                await RefusedWhileThisSectionDeploys(deployingFolder)) return;
            // #473: the folder's tools still being copied — also before any
            // lease, and before today's-class question below (#406's order).
            if (await _window.RefusedWhileTheFolderIsGettingReady(_window.Workspace.WorkspacePath, "Cannot Preview Yet")) return;
            if (await AnotherProgramStandsInTheWay("Preview", "Cannot Preview Yet", aPreview: true) is not null) return;
            if (_window.Workspace.WorkspacePath is not { } workspacePath) return;

            // #406 (mac #397): today's class for the front page — asked HERE,
            // on the Preview button and nowhere else, after the refusals above
            // (a preview that is going to be refused is refused with no
            // question first) and BEFORE anything is taken. The preview starts
            // after the question has gone, whatever the answer.
            // First a front page left refused (#1175): the question reads the
            // page as it then is. Where the preview opens does not change.
            if (await AFrontPageLeftBehindIsChangedAsync(workspacePath) && (_isTornDown || SaidAStartIsAlreadyUnderWay())) return;
            bool frontPageWasJustChanged = await OfferTodaysClassAsync(workspacePath);
            if (_isTornDown) return;

            // Decided here, so the stop that follows names the same folder.
            _folderThisSectionWorksIn = workspacePath;

            // The lease, then this start's own build record (PreviewStarts.Begin):
            // a refused lease writes no record, so it ends nobody's.
            var began = PreviewStarts.Begin(workspacePath, _course.Code, _sectionNumber, owner: _window);
            if (began.Refusal is { } refusal)
            {
                App.LogDiagnostic($"Preview refused for {_course.Code} Section {_sectionNumber}: {refusal}");
                await ShowPreviewRefusal(refusal);
                return;
            }
            if (!TookTheStart(workspacePath, began, "Preview", out var ownLease, out Guid thisStart, out WorkLease.Other? declinedBy))
            {
                if (declinedBy is not null)
                    await ShowPreviewRefusal(WhyAPreviewIsDeclined(workspacePath, declinedBy));
                return;
            }
            heldLease = ownLease;
            heldStart = thisStart;
#if DEBUG
            // #1076's UI case: the lease is held until the test's release file
            // exists, then the preview ends as a stop does. A Debug build only.
            if (PreviewHoldsItsLeaseForTestsUntil is { } release)
            {
                App.LogDiagnostic($"a preview of {_course.Code} Section {_sectionNumber} held for a test until {release}");
                await HoldThePreviewForTests(release);
                StopPreview();
                App.LogDiagnostic($"the held preview of {_course.Code} Section {_sectionNumber} ended for a test; still previewing: {PreviewLeases.Active.Count}");
                return;
            }
#endif

            // The same stop-sweep race the deploy path guards against: a
            // just-stopped preview's sweep would kill this one's build.
            await PreviewStopper.WaitForStopsToFinish(_course.Code, _sectionNumber);
            if (!TheParkedStartStillBelongs(thisStart, ownLease)) return;

            _previewUrl = null;
            _lastLoadedUrl = null;
            _isWaitingForServer = true;
            _previewRunner.Milestones = TaskMilestones.Preview;
            ShowAnotherProgramsDeployAsAClosing(workspacePath);
            // The build reports what it would change in the course (found
            // folders, class dates, a front page's title quotes) in a file of
            // this run's own in the builds folder, and it lands here as ONE
            // step of its own, Undo Preview (#899 Win-19).
            var preflightReport = PreflightReport.ForAPreview(workspacePath, _course, "sheet");
            _previewRunner.Run("preview.ps1",
                PreviewCommand.PreviewArguments(_course.Code, _sectionNumber, ownLease.Port, preflightReport.FilePath),
                workspacePath, preflightReport: preflightReport);
            // The section's last preview start, for a view that comes back with
            // none of its own: a later preview wins over a finished deploy (#728).
            _deployRun.NotePreviewStarted(_previewRunner.StartedAt ?? DateTime.UtcNow);
            RefreshChrome();
            await WaitForPreviewServer(new StartPageRequest(atLastViewed, frontPageWasJustChanged));
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"PressPreviewAsync exception: {ex}");
            HandBackAfterAFailure(heldLease, heldStart);
        }
    }

    /// <summary>
    /// The window's own start is under way (#928, the mac's
    /// <c>aStartIsUnderWay</c>): it has begun, by its build record or its wait
    /// for the page, and holds its own lease. Then this start does nothing
    /// and the trail says so.
    /// </summary>
    private bool SaidAStartIsAlreadyUnderWay()
    {
        var meets = PreviewStarts.WhatAPressMeets(aStopIsUnderWay: _stopsUnderWay > 0,
                                                  startHasBegun: _previewBuildRecord is not null || _isWaitingForServer,
                                                  heldLease: _lease);
        if (meets == PreviewStarts.PressMeets.Nothing) return false;
        if (meets == PreviewStarts.PressMeets.AStopUnderWay)
        {
            // The window's own stop still holds the lease and the wait until
            // it has finished; nothing is starting (the review's L1). No trail
            // event names this, so the line goes to the diagnostic log.
            App.LogDiagnostic($"asked to preview {_course.Code} Section {_sectionNumber} while this window's preview was still stopping: nothing was started");
            return true;
        }
        ActivityTrail.Note(ActivityTrail.Event.PreviewAlreadyStarting,
                           "asked to preview while this window's preview was still starting: the start already under way goes on, and nothing else was started",
                           _course.Code, _sectionNumber);
        return true;
    }

    /// <summary>The teacher's sentence under "Cannot Preview Yet", and the trail's line with what they were not shown.</summary>
    private async Task SayThePreviewCouldNotStart(string sentence, string? detail, TaskCompletionSource<PreviewAnswer>? decided)
    {
        NoteThePreviewCouldNotStart(sentence, detail);
        await ShowPreviewRefusal(sentence, decided);
    }

    private void NoteThePreviewCouldNotStart(string sentence, string? detail) =>
        ActivityTrail.Note(ActivityTrail.Event.PreviewCouldNotStart,
                           PreviewStarts.CouldNotStartLine(sentence, detail), _course.Code, _sectionNumber);

    /// <summary>
    /// A start that cannot go ahead, shown (the mac's <c>showPreviewRefusal</c>):
    /// the press, the menu's and the assistant's rebuild, and a run that never
    /// started all show it here, so they show it the same way.
    /// </summary>
    private async Task ShowPreviewRefusal(string sentence, TaskCompletionSource<PreviewAnswer>? decided = null)
    {
        await ShowAndAnswerAsync(new ContentDialog
        {
            Title = "Cannot Preview Yet",
            Content = sentence,
            CloseButtonText = "OK",
        }, sentence, decided);
    }

    /// <summary>
    /// Shows a refusal once (#1022). Whoever asked for the preview
    /// (<paramref name="decided"/>) is answered as soon as the window has
    /// taken the dialog, or could not, and then says it itself: the menu in
    /// its own dialog when its turn comes, the assistant in the conversation.
    /// With nobody asking but the teacher's own press, the dialog waits its
    /// turn here.
    /// </summary>
    private async Task ShowAndAnswerAsync(ContentDialog dialog, string sentence, TaskCompletionSource<PreviewAnswer>? decided)
    {
        if (decided is null)
        {
            await ShowHealthDialogAsync(() => dialog);
            return;
        }
        await ShowDialogSafelyAsync(dialog, isUp: () => decided.TrySetResult(new PreviewAnswer(sentence, IsShownInTheWindow: true)));
        decided.TrySetResult(new PreviewAnswer(sentence));   // when it could not be shown
    }

    /// <summary>
    /// Hold what <see cref="PreviewStarts.Begin"/> took — the lease and this
    /// start's own build record — then the work leases, then look (#289,
    /// takeThenCheck). False when an outside build declined it, with every
    /// one of them handed back. The start becomes the window's latest.
    /// </summary>
    private bool TookTheStart(string workspacePath, PreviewStarts.Outcome began, string asked,
                              out PreviewLeases.Lease ownLease, out Guid thisStart, out WorkLease.Other? declinedBy)
    {
        ownLease = began.Lease!;
        thisStart = Guid.NewGuid();
        _lease = ownLease;
        _previewBuildRecord = began.Record;
        _latestPreviewStart = thisStart;
        // Say so on disk as well as in memory: an assistant is a separate
        // process and cannot see the in-memory lease. The BUILD lease
        // first, then the preview's (#289, takeThenCheck), so a Preview
        // and an outside build that race cannot both back off.
        // Dropped as soon as the server answers — see ReleaseBuildClaim.
        // A holder never let go keeps its file until Plantoir quits (873-9d2),
        // so whatever this view still holds is let go of first (873-9d3f).
        _buildWork?.Dispose();
        _previewWork?.Dispose();
        _buildWork = WorkLease.Take(workspacePath, _course.Code, WorkLease.Building, _sectionNumber);
        _previewWork = WorkLease.Take(workspacePath, _course.Code, WorkLease.Previewing, _sectionNumber, ownLease.Port);
        declinedBy = DeclinedAfterTaking(workspacePath, _buildWork.Claim, asked);
        // #811: this start makes the map, so the tab's button greys from here,
        // not only once the launcher runs.
        if (declinedBy is null) DrawTheCoverageTab(ShownTab == SectionProblems.Tab.Coverage);
        return declinedBy is null;
    }

    /// <summary>
    /// A start parked in <c>WaitForStopsToFinish</c> runs its launcher only
    /// while it still belongs (#928 item 6, the mac's
    /// <c>theStartStillBelongs</c>): the page is still there, the quit has not
    /// gone ahead, it still holds its own lease and it is the window's latest
    /// start. Otherwise it hands back only what is still its own.
    /// </summary>
    private bool TheParkedStartStillBelongs(Guid thisStart, PreviewLeases.Lease ownLease)
    {
        bool holdsItsOwnLease = ReferenceEquals(_lease, ownLease);
        if (holdsItsOwnLease && PreviewStarts.TheStartStillBelongs(_latestPreviewStart, thisStart,
                                                                  viewIsGone: _isTornDown,
                                                                  appIsQuitting: App.QuitHasGoneAhead))
            return true;
        App.LogDiagnostic($"a parked preview start of {_course.Code} Section {_sectionNumber} started nothing: it no longer belonged");
        if (PreviewStarts.TheStartStillHoldsItsOwn(_lease, ownLease, _latestPreviewStart, thisStart))
        {
            ReleaseLease();
            if (!_isTornDown) RefreshChrome();
        }
        return false;
    }

    /// <summary>
    /// An exception escaped a start after it took its lease (the review's L2):
    /// if the start still holds what it took, it is stopped the way Stop
    /// stops it, so the run, the wait, the record and the lease all go back
    /// and the next press is not swallowed. A start a stop or a later start
    /// has already dealt with is left alone.
    /// </summary>
#if DEBUG
    /// <summary>A UI test's: every Preview holds once its lease is taken, until this file exists, then ends. Set only by the Debug build's <c>--preview-holds-its-lease-for-tests</c>.</summary>
    public static string? PreviewHoldsItsLeaseForTestsUntil { get; set; }

    /// <summary>The hold itself: waits on the release file's creation, never a sleep or a poll, and never blocks this window's thread.</summary>
    private static async Task HoldThePreviewForTests(string release)
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(release))!, Path.GetFileName(release));
        // Held in a static field while it waits, as CourseRestorer's HeldReleaseWatchers (n9cw review MEDIUM 1): .NET's
        // watcher on Windows reaches itself only weakly from its pending read, and nothing else holds this awaited
        // chain, so a garbage collection during the hold took the watcher, the release was never seen and the preview
        // never ended (Add Section stayed grey in the UI case). One per held preview, each removes its own.
        lock (HeldPreviewReleaseWatchers) HeldPreviewReleaseWatchers.Add(watcher);
        try
        {
            watcher.Created += (_, _) => released.TrySetResult();
            watcher.Renamed += (_, _) => released.TrySetResult();
            // Watching first, then looking once: a file made in between is seen by one or the other.
            watcher.EnableRaisingEvents = true;
            if (!File.Exists(release)) await released.Task;
        }
        finally
        {
            lock (HeldPreviewReleaseWatchers) HeldPreviewReleaseWatchers.Remove(watcher);
            watcher.Dispose();
        }
    }

    /// <summary>Each held preview's release watcher, kept alive while it waits (<see cref="HoldThePreviewForTests"/>); each removes its own.</summary>
    private static readonly HashSet<FileSystemWatcher> HeldPreviewReleaseWatchers = new();
#endif

    private void HandBackAfterAFailure(PreviewLeases.Lease? ownLease, Guid thisStart)
    {
        if (ownLease is null || !PreviewStarts.TheStartStillHoldsItsOwn(_lease, ownLease, _latestPreviewStart, thisStart)) return;
        App.LogDiagnostic($"a preview start of {_course.Code} Section {_sectionNumber} failed part way: what it held was handed back");
        try { StopPreview(); }
        catch (Exception ex) { App.LogDiagnostic($"HandBackAfterAFailure: {ex.Message}"); }
    }

    /// <summary>
    /// Wait for THIS run's preview to answer, and give up honestly when it
    /// cannot (#233 / mac #225, #278 / mac #235). The rules are
    /// <see cref="PreviewReachability.NextStep"/>'s, the waiting is
    /// <see cref="PreviewWait"/>'s; this only acts on how it ends:
    ///
    /// <para>The address is the one the launcher ANNOUNCED — never a port
    /// guessed from the lease (the old start value was the port inside the
    /// builder, wrong for every folder after the first). It is not asked
    /// until the website builder says the site has landed (#1011): a stale
    /// server from a previous preview can answer first, and this run's own
    /// answers while the site is still being checked and copied.</para>
    ///
    /// <para>The QUIET is bounded, not the run: a first build takes minutes on
    /// this PC too. When the wait gives up, the run is STOPPED the way the
    /// Stop button stops it — so nothing serves a site nobody can see, the
    /// section stops saying it is building, and the port goes back — then the
    /// trail gets <c>preview did not appear</c> and the teacher gets the
    /// contract's sentence. A preview the teacher stopped meanwhile gets
    /// neither.</para>
    /// </summary>
    /// <summary>What a teacher's press asked for (#514), carried to the moment the site answers. Every other start passes none: the front page.</summary>
    private sealed record StartPageRequest(bool AtLastViewed, bool FrontPageWasJustChanged);

    /// <param name="decided">Whoever asked for the preview, answered here only when the run could not start (#1022).</param>
    private async Task WaitForPreviewServer(StartPageRequest? request = null, TaskCompletionSource<PreviewAnswer>? decided = null)
    {
        _serverWait?.Cancel();
        var cancel = new CancellationTokenSource();
        _serverWait = cancel;

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var outcome = await PreviewWait.UntilTheSiteAnswersAsync(_previewRunner, async (address, letGo) =>
            {
                using var response = await client.GetAsync(address, letGo);
                return response.IsSuccessStatusCode;
            }, cancel.Token);
            if (cancel.IsCancellationRequested) return;
            switch (outcome.Ending)
            {
                case PreviewWait.Ending.LetGo:
                    return;
                case PreviewWait.Ending.CouldNotStart:
                    // The wait, the record and the lease go back at once and
                    // the teacher is told, the console keeping its sentence
                    // (#928 item 5, #1022 item 1). It used to wait on with
                    // them held, and the next press did nothing.
                    string sentence = _previewRunner.LaunchProblem!;
                    string? detail = _previewRunner.LaunchProblemDetail;
                    AbandonWait();
                    await SayThePreviewCouldNotStart(sentence, detail, decided);
                    return;
                case PreviewWait.Ending.RunIsOver:
                    if (!_previewRunner.WasStoppedByUser) AbandonWait();
                    return;
                case PreviewWait.Ending.GaveUp:
                    await GiveUpOnThePreview(cancel, outcome.Why, PreviewReachability.VerdictFrom(outcome.LastAttempt),
                                             _previewRunner.ServerStartedAt);
                    return;
            }
            App.LogDiagnostic(_previewRunner.SiteLandedAt is { } landedAt
                ? $"preview: the site answered {(DateTime.UtcNow - landedAt).TotalMilliseconds:F0} ms after its landed line"
                : "preview: the run never said its site had landed; it was asked for after the quiet, and answered");
            // The site is up, so the build is over: the assistant may build
            // again from here on, while this preview stays on screen for the
            // teacher to read.
            ReleaseBuildClaim();
            // Serving from here: a later end may be another program's deploy
            // closing it (#436).
            _previewRunner.HasBeenServing = true;
            // And one nobody here stopped hands back what this preview held
            // (#929).
            var servedLease = _lease;
            _previewRunner.WhenAServedRunEndsByItself = () => AServedPreviewEndedByItself(servedLease);
            await OpenTheSiteAsync(outcome.Address!, request, cancel);
        }
        finally
        {
            if (_serverWait == cancel) _serverWait = null;
        }
    }

    /// <summary>
    /// The honest ending: stop the run, record why, tell the teacher — in
    /// that order, and only while this wait is still the current one.
    /// Stopping first means the alert never sits over a run still serving.
    /// </summary>
    private async Task GiveUpOnThePreview(CancellationTokenSource thisWait, PreviewReachability.Step why,
                                          PreviewReachability.Verdict verdict, DateTime? serverStartedAt)
    {
        // The teacher can press Stop while this wait was deciding; a preview
        // they ended themselves is not one that "did not appear".
        if (thisWait.IsCancellationRequested || _previewRunner.WasStoppedByUser) return;
        if (why == PreviewReachability.Step.GiveUpNoAddress) verdict = PreviewReachability.Verdict.PlantoirCouldNotTell;
        DateTime quietSince = serverStartedAt is { } started && started > _previewRunner.LastOutputAt
            ? started : _previewRunner.LastOutputAt;
        int quietSeconds = (int)Math.Max(0, (DateTime.UtcNow - quietSince).TotalSeconds);
        ActivityTrail.Note(ActivityTrail.Event.PreviewDidNotAppear,
                           PreviewReachability.TrailLine(why, verdict, quietSeconds), _course.Code, _sectionNumber);
        await StopPreviewAsync();
        string sentence = PreviewReachability.Sentence(verdict);
        if (WaitsForCoverage(sentence)) return;
        await ShowThePreviewDidNotAppearAsync(sentence);
    }

    /// <returns>False when it was not shown: another dialog holds the window's one slot.</returns>
    private async Task<bool> ShowThePreviewDidNotAppearAsync(string sentence)
    {
        var dialog = new ContentDialog
        {
            Title = PreviewReachability.AlertTitle,
            Content = sentence,
            CloseButtonText = "OK",
        };
        return await ShowDialogSafelyAsync(dialog) is not null;
    }

    /// <summary>
    /// The site answered: open the front page, or — when the teacher's press
    /// asked for it — the page last viewed, after asking this run's server
    /// whether it is still there (#514; <see cref="PreviewStartPage"/>).
    /// "Preparing the preview…" stays up while it asks (up to three tries of
    /// five seconds: a request made during a rebuild WAITS for it). Falling
    /// back is silent on screen and says why on the trail.
    /// </summary>
    private async Task OpenTheSiteAsync(Uri root, StartPageRequest? request, CancellationTokenSource thisWait)
    {
        string? remembered = null;
        PreviewStartPage.Answer? answer = null;
        Uri? page = null;
        if (request is not null)
        {
            // Read at the root's answer, as the mac does.
            if (_folderThisSectionWorksIn is { } folder)
                remembered = LastViewedPages.PageFor(folder, _course.Code, _sectionNumber);
            if (PreviewStartPage.PathToAsk(request.AtLastViewed, request.FrontPageWasJustChanged, remembered) is { } path)
            {
                page = PreviewStartPage.PageAddress(root, path);
                if (page is null) answer = PreviewStartPage.Answer.Gone;   // not a page of this site
                else
                {
                    using var asker = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    try
                    {
                        var address = page;
                        answer = await PreviewStartPage.AskAsync(
                            ask => PreviewStartPage.StatusOfAsync(asker, address, ask),
                            (pause, ask) => Task.Delay(pause, ask),   // timed: the pace between tries of a page over HTTP, from the contract
                            thisWait.Token);
                    }
                    catch (OperationCanceledException) { return; }   // stopped while asking: nothing opens
                }
            }
        }

        // The same run, still: a stop, another start or a view torn down
        // while it asked opens nothing and writes nothing.
        if (thisWait.IsCancellationRequested || _serverWait != thisWait || _isTornDown) return;
        // The server ended during the ask without anybody pressing Stop: there
        // is nothing to open, and loading its dead port would put the blame on
        // the page in the trail. Left the way the wait leaves a run that is over.
        if (!_previewRunner.IsRunning || _previewRunner.WasStoppedByUser)
        {
            if (!_previewRunner.WasStoppedByUser) AbandonWait();
            return;
        }

        var opens = PreviewStartPage.Opens.FrontPage;
        string? trail = null;
        if (request is not null)
            (opens, trail) = PreviewStartPage.Decide(request.AtLastViewed, remembered, answer, request.FrontPageWasJustChanged,
                                                      _course.Configuration.ClassNoun);

        _isWaitingForServer = false;
        _previewUrl = root;   // the ROOT, always — never the page opened
        // The line and the chrome BEFORE the navigation runs, so a teardown
        // during it cannot lose either.
        if (trail is not null)
            ActivityTrail.Note(ActivityTrail.Event.PreviewStartedAtThePageLastViewed, trail, _course.Code, _sectionNumber);
        NoteTheMapsBuildEnded();   // #811: the map is written before the site is served
        // Obsidian's add-ons for diagrams and graphs (#581): after the
        // teacher's yes, a fresh preview adds what the course needs —
        // silently, off the UI thread, never into a course open in Obsidian.
        _ = AddObsidianAddOnsAfterAPreview();
        RefreshChrome();
        LoadIfNeeded(opens == PreviewStartPage.Opens.RememberedPage && page is not null ? page : root);
    }

    private async Task AddObsidianAddOnsAfterAPreview()
    {
        try { await new ObsidianOpenRoute(new ObsidianWorld(show: null)).AfterAPreviewAsync(_course); }
        catch (Exception error) { App.LogDiagnostic($"Obsidian add-ons after a preview of {_course.Code}: {error.Message}"); }
    }

    /// <summary>Interface updates must never yank the teacher back from a page they navigated to.</summary>
    private void LoadIfNeeded(Uri url)
    {
        if (_lastLoadedUrl == url) return;
        _lastLoadedUrl = url;
        _ = NavigateAsAppAsync(url);
    }

    // ---- The app's own loads, told from the teacher's (#514) --------------
    //
    // Every load the APP makes goes through these two: the site's first page,
    // Reload, the marketing capture. Each is marked in the ledger from its
    // request until its content starts to arrive (ContentLoading, WebView2's
    // counterpart of the mac's didCommit), and an address change meanwhile is
    // not the teacher's, so it is not remembered. CoreWebView2.Navigate rather
    // than setting Preview.Source: one route for every app load. (Measured on
    // WebView2 155, setting the same address again DOES navigate, so this is
    // not about a trap: documentation/12 → "Preview at Last Viewed on Windows".)

    /// <summary>
    /// The pane's browser, on the preview's own environment (crash reports
    /// kept on the computer) and with SmartScreen's check of the pages shown
    /// turned off, before the first page is asked for (#913, Russell's
    /// rulings; PreviewBrowserEnvironment says what each costs and cites
    /// Microsoft's pages). The only place the pane's browser is made.
    /// </summary>
    private async Task EnsurePreviewBrowserAsync()
    {
        await Preview.EnsureCoreWebView2Async(await PreviewBrowserEnvironment.GetAsync());
        PreviewBrowserEnvironment.ApplyViewSettings(Preview.CoreWebView2);
    }

    private async Task NavigateAsAppAsync(Uri url)
    {
        try
        {
            await EnsurePreviewBrowserAsync();
            WatchTheTeachersNavigations();
            _ledger.AppLoadRequested(DateTime.UtcNow);
            Preview.CoreWebView2.Navigate(url.AbsoluteUri);
        }
        catch (Exception ex) { App.LogDiagnostic($"NavigateAsAppAsync: {ex.Message}"); }
    }

    private async Task ReloadAsAppAsync()
    {
        try
        {
            await EnsurePreviewBrowserAsync();
            WatchTheTeachersNavigations();
            _ledger.AppLoadRequested(DateTime.UtcNow);
            Preview.CoreWebView2.Reload();
        }
        catch (Exception ex) { App.LogDiagnostic($"ReloadAsAppAsync: {ex.Message}"); }
    }

    /// <summary>
    /// Feeds the ledger from the pane's own events and remembers where the
    /// teacher goes: a click, Back, Forward, Quartz's own pushState links and
    /// fragments (SourceChanged with IsNewDocument false), all of them. Once
    /// for each browser: the pane makes a new one after its browser has died.
    /// </summary>
    private void WatchTheTeachersNavigations()
    {
        if (Preview.CoreWebView2 is not { } core || core == _watchedBrowser) return;
        StopWatchingTheHistory();
        _watchedBrowser = core;
        core.NavigationStarting += (_, args) => _ledger.NavigationStarting(args.NavigationId, args.IsRedirected);
        core.ContentLoading += (_, args) => _ledger.ContentLoading(args.NavigationId);
        core.NavigationCompleted += (_, args) => _ledger.NavigationCompleted(args.NavigationId);
        core.SourceChanged += (_, _) => RememberWhereTheTeacherIs(core.Source);
        core.HistoryChanged += OnPreviewHistoryChanged;
    }

    /// <summary>Lets go of the followed browser's history (#1206). One that has died may refuse it, which skips nothing else.</summary>
    private void StopWatchingTheHistory()
    {
        try { if (_watchedBrowser is { } core) core.HistoryChanged -= OnPreviewHistoryChanged; }
        catch (Exception ex) { App.LogDiagnostic($"letting go of the preview's history: {ex.Message}"); }
    }

    /// <summary>
    /// Where the preview can go has changed (#1206): Back and Forward, here and
    /// in the View menu, are judged again at once. The site follows its own
    /// links without a load, so NavigationCompleted never comes for one. The
    /// mac's canGoBack and canGoForward observations. WebView2 raises its events
    /// on the thread that made it, the window's own, so this may draw.
    /// </summary>
    private void OnPreviewHistoryChanged(Microsoft.Web.WebView2.Core.CoreWebView2 sender, object args)
    {
        if (!_isTornDown) RefreshChrome();
    }

    /// <summary>
    /// The page the pane shows now, remembered for this section when it was
    /// the teacher's doing. Nothing while no site is shown (during the ask,
    /// after a stop), and only against the folder this section decided on,
    /// never the window's live one.
    /// </summary>
    private void RememberWhereTheTeacherIs(string? address)
    {
        if (_isTornDown || _previewUrl is not { } root || _folderThisSectionWorksIn is not { } folder) return;
        if (PreviewStartPage.Remember(address, root, _ledger.AppLoadUnderWay(DateTime.UtcNow)) is { } path)
            LastViewedPages.Remember(folder, _course.Code, _sectionNumber, path);
    }

    /// <summary>
    /// The page the preview shows NOW, for Open in Obsidian (#681): WebView2's
    /// own address at the moment of the press, through the same normaliser
    /// (the path below the preview's root, query and fragment stripped; '' for
    /// the front page). Null when no site is shown (building, stopped, or
    /// Rebuild Preview under way, all of which clear the root). Deliberately
    /// NOT <see cref="LastViewedPages"/>: that ignores the app's own loads and
    /// so can name a page no longer on screen (the contract's <c>rejected</c>).
    /// </summary>
    internal string? PreviewedAddress() =>
        _isTornDown || _previewUrl is not { } root || Preview.CoreWebView2?.Source is not { } shown
            ? null
            : PreviewStartPage.Remember(shown, root, appLoadUnderWay: false);

    // ---- Teardown ---------------------------------------------------------
    //
    // Everything from here to END TEARDOWN REGION unwinds work that has
    // already started: it stops container-side processes, releases preview
    // leases and gives back claims. All of it must name the folder the work
    // STARTED in — which is not necessarily the folder the window is pointing
    // at by the time the teardown runs.
    //
    // A window pointed at a different working folder replaces the detail
    // pane, and `Unloaded` → StopPreview() is dispatched a layout pass later,
    // with `_window.Workspace.WorkspacePath` already naming the NEW folder.
    // Reading it here would stop the new folder's container — which is
    // another window's preview of the same course and section — and delete
    // that window's lease row, while the folder being left carried on
    // serving. The intended behaviour is the opposite: a preview running in
    // folder A when the window switches to B is stopped against A and A's
    // lease row released, and nothing of B's is touched.
    //
    // So no read of the window's LIVE working folder is allowed below this
    // line. `_folderThisSectionWorksIn` and `_folderThisSectionRegisteredIn`
    // are the only folders named here, and
    // SectionDetailTeardownSourceTests asserts that this region contains ZERO
    // reads of `_window.Workspace` — a test naming five known methods would
    // go stale the moment somebody added a sixth.
    //
    // ONE EXCEPTION, and it is named rather than tidied away: the scan is
    // LEXICAL, and every method here ends in RefreshChrome(), which reads the
    // live folder itself (at the `building` line near the top of the file).
    // That read is harmless — it decides whether the Deploy button is enabled
    // and what its tooltip says, for the folder now on screen, which is the
    // right folder for a question about what the teacher may click next. It
    // stops nothing and releases nothing. The scan asserts that RefreshChrome
    // is the ONLY method called from here whose body reads the live folder,
    // so a second one cannot arrive unnoticed.
    //
    // ==== BEGIN TEARDOWN REGION ===========================================

    private void AbandonWait()
    {
        _isWaitingForServer = false;
        ReleaseLease();
        NoteTheMapsBuildEnded();
        RefreshChrome();
    }

    /// <summary>
    /// The run behind the preview this window was showing ended and the
    /// teacher did not stop it (#929): another program's deploy closed it, or
    /// its server ended. Any wait ends and the lease that served goes back.
    /// Without this the next press was refused by the window's own lease, with
    /// the sentence about another window. The wait is cancelled first, so an
    /// opening still asking for a page cannot hand back a later start's lease.
    /// </summary>
    private void AServedPreviewEndedByItself(PreviewLeases.Lease? servedLease)
    {
        if (!ReferenceEquals(_lease, servedLease)) return;
        _serverWait?.Cancel();
        AbandonWait();
    }

    private void CancelPreview()
    {
        if (_previewRunner.IsRunning && _folderThisSectionWorksIn is { } workspacePath)
            PreviewStopper.StopSectionProcesses(workspacePath, _course.Code, _sectionNumber);
        _previewRunner.CancelByUser();
        _previewUrl = null;
        _isWaitingForServer = false;
        ReleaseLease();
        NoteTheMapsBuildEnded();
        RefreshChrome();
    }

    /// <summary>
    /// The section's deploy, cancelled from whichever view shows it (#728):
    /// aimed at the folder the deploy noted for its work, never the window's.
    /// </summary>
    private void CancelDeploy()
    {
        if (_deployRun.Runner.IsRunning && _deployRun.Folder is { } workspacePath)
            PreviewStopper.StopSectionProcesses(workspacePath, _course.Code, _sectionNumber);
        _deployRun.Runner.Cancel();
    }

    /// <summary>
    /// For a test run ONLY, as where it is set: the page a stopped preview
    /// loaded is no answer to whether the next preview's page has.
    /// </summary>
    private void ForgetWhatThePaneLoaded()
    {
        if (AppDataRoot.IsRedirected) Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(BrowserButton, "");
    }

    private void StopPreview()
    {
        // Whenever a preview was actually running (or still building),
        // reclaim its container-side processes too — ending the host
        // launcher alone leaves the serve chain alive inside the container.
        // The sweep launches BEFORE the runner is told to stop (mac order):
        // registering it at the first instant of the stop is what lets
        // WaitForStopsToFinish in every other caller see it — registered
        // late, a deploy could honestly find nothing to wait for and start
        // a build the sweep then kills.
        bool hadPreview = _previewRunner.IsRunning || _isWaitingForServer || _previewUrl is not null;
        _serverWait?.Cancel();
        if (hadPreview && _folderThisSectionWorksIn is { } workspacePath)
            PreviewStopper.StopSectionProcesses(workspacePath, _course.Code, _sectionNumber);
        if (_previewRunner.IsRunning) _previewRunner.StopByUser();
        ForgetWhatThePaneLoaded();
        _previewUrl = null;
        _lastLoadedUrl = null;
        _isWaitingForServer = false;
        ReleaseLease();
        NoteTheMapsBuildEnded();
        RefreshChrome();
    }

    public async Task StopPreviewAsync()
    {
        // Counted while the stop finishes, so a press meanwhile is not read
        // as a start under way (the review's L1).
        _stopsUnderWay++;
        try { await StopPreviewAndWaitAsync(); }
        finally { _stopsUnderWay--; }
    }

    /// <summary>The stops still finishing in this window; see <see cref="StopPreviewAsync"/>.</summary>
    private int _stopsUnderWay;

    private async Task StopPreviewAndWaitAsync()
    {
        bool hadPreview = _previewRunner.IsRunning || _isWaitingForServer || _previewUrl is not null;
        _serverWait?.Cancel();
        // Sweep first, registered synchronously, THEN stop the host runner
        // (mac order — see StopPreview). A second sweep after the runner
        // dies catches whatever the first missed while the server was still
        // spawning, and the awaited wait covers both.
        if (hadPreview && _folderThisSectionWorksIn is { } workspacePath)
            PreviewStopper.StopSectionProcesses(workspacePath, _course.Code, _sectionNumber);
        if (_previewRunner.IsRunning)
        {
            _previewRunner.StopByUser();
            // Bounded, and force-finished past the deadline: the process was
            // just told to die, so hanging here is the only failure left.
            await _previewRunner.WaitUntilFinishedOrKill(5000);
        }
        if (hadPreview && _folderThisSectionWorksIn is { } workspacePathAgain)
        {
            await PreviewStopper.StopSectionProcessesAsync(workspacePathAgain, _course.Code, _sectionNumber);
        }
        ForgetWhatThePaneLoaded();
        _previewUrl = null;
        _lastLoadedUrl = null;
        _isWaitingForServer = false;
        ReleaseLease();
        NoteTheMapsBuildEnded();
        RefreshChrome();
    }

    /// <summary>
    /// A deploy another program runs — an outside assistant's deploy_section,
    /// or one set for later — ends this preview when it builds the section
    /// (build_site.stop_preview_serving). The teacher asked for that deploy,
    /// so the end is shown as "Closed for a deploy", not as a failure (#436,
    /// mac #433's stack review). Asked of the leases at the moment the run
    /// ends; ScriptRunner.EndIsAClosingForADeploy holds the other conditions.
    /// </summary>
    private void ShowAnotherProgramsDeployAsAClosing(string workspacePath)
    {
        string course = _course.Code;
        int section = _sectionNumber;
        _previewRunner.EndedForAnotherProgramsBuild = () => WorkLease.IsHeld(workspacePath, course, WorkLease.Building, section);
    }

    /// <summary>
    /// Give up the build claim. Safe to call twice, and called on every path
    /// that stops waiting — a claim left behind would lock the assistant out
    /// of building for as long as Plantoir stayed open.
    /// </summary>
    private void ReleaseBuildClaim()
    {
        _buildWork?.Dispose();
        _buildWork = null;
        _previewBuildRecord?.Dispose();
        _previewBuildRecord = null;
    }

    /// <summary>
    /// Give the preview lease back, both the exact row and any row for this
    /// section that a previous view IN THIS WINDOW left behind.
    ///
    /// <para>The exact release already names the right folder on its own —
    /// <c>PreviewLeases.Lease</c> carries the <c>FolderPath</c> it was taken
    /// with — and removes that lease by reference, so a start that already let
    /// go never removes a later, equal one. The sweep beside it is filed under
    /// the folder this view was REGISTERED in rather than under the window's
    /// current one, and takes only rows this window owns (#928 item 4, the
    /// review's M2): another window's lease of the same section is that
    /// window's preview, still running, and sweeping it let Rebuild Preview
    /// here take its port.</para>
    /// </summary>
    private void ReleaseLease()
    {
        ReleaseBuildClaim();
        _previewWork?.Dispose();
        _previewWork = null;
        if (_lease is { } lease) PreviewLeases.Release(lease);
        if (_folderThisSectionRegisteredIn is { } wp)
        {
            PreviewLeases.ReleaseLeftBehind(_window, wp, _course.Code, _sectionNumber);
        }
        _lease = null;
    }

    // ==== END TEARDOWN REGION =============================================

    // ---- Classes dated after the next class (#475) ---------------------------

    /// <summary>
    /// Whether this section's deploy would be refused right now — the
    /// deploy's own refusals, read WITHOUT claiming anything, showing anything
    /// or writing a line (the mac's <c>deployWillBeRefused</c>; the plan
    /// review's H1), in the order <see cref="DeployAsync"/> meets them: a
    /// deploy already preparing or running (or this question already up), a
    /// course kept for reference, a folder still getting ready, another
    /// program working on the section, saved settings that cannot be read, a
    /// destination that cannot be deployed to.
    /// </summary>
    /// <remarks>
    /// The in-app assistant's deploy asks the question about classes dated
    /// later BEFORE it presses Deploy, so without this a teacher could Hide
    /// Ticked — a copy of the course and a write — and then be refused, which
    /// breaks "a refusal never follows a change". When one of these will
    /// refuse, nothing is asked: the deploy goes on to its own refusal, which
    /// shows its dialog here and is the sentence the assistant relays.
    /// <see cref="DeployAsync"/> itself meets the same refusals, with their
    /// dialogs, before it asks, so the button needs no second reading.
    /// </remarks>
    internal bool DeployWillBeRefused()
    {
        // A deploy on its way from ANY view or window of this app, the question
        // up in any of them, or the publish record (#728, the mac's M2: the
        // question must not be asked before a refusal).
        if (DeployIsUnderWay) return true;
        // 873-9d3: a copy of the course being saved (the mac's deployWillBeRefused,
        // SectionDetailVerbs 569).
        if (CourseIsBeingCopied) return true;
        if (ReferenceCourse.KeptOnDisk(_course.DirectoryPath) is not null) return true;
        if (ToolchainReadiness.Refusal(_window.Workspace.WorkspacePath) is not null) return true;
        if (_window.Workspace.WorkspacePath is not { } folder) return true;
        if (WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, _course.Code, claim: null, section: _sectionNumber) is not null) return true;
        if (SavedSettings.Read(_course) is not { } saved) return true;
        return MultiDestinationDeployRunner.RefusalReason(saved.Configuration.AllDeployDestinations,
                   _window.Workspace.Settings.CloudflareAccountId.Trim(), DeployTokenStates.Shared.Tokens) is not null;
    }

    // From the moment the question is put until it is answered, a second
    // Deploy waits for it — in ANY window: SectionDeployRun.IsAsking (#728).

    /// <summary>Where the trail says the in-app assistant's deploy was asked (<c>activityTrail</c> → "asked about classes…").</summary>
    internal const string TheInAppAssistantsDeploy = "the in-app assistant's deploy";

    /// <summary>
    /// The in-app assistant's deploy asks here, BEFORE it stops the preview.
    /// A window with a dialog (or this very question) already up is not
    /// waited on: <see cref="LaterClassesAnswer.CannotAsk"/>, refused with
    /// <c>deployWaitsForAnOpenQuestion</c>, nothing stopped
    /// (<c>shared-rules.json</c> → <c>classesDatedLater.whenTheWindowIsBusy</c>).
    /// That check comes FIRST: <see cref="DeployWillBeRefused"/> also reads
    /// the open question as a refusal, and answering it there let the runner
    /// stop the preview and press a Deploy that returned at once (2C's
    /// implementation review, M-A). Nothing is asked when the deploy will be
    /// refused anyway; the answer says so, so the preview is kept and the
    /// deploy's own refusal speaks.
    /// </summary>
    internal async Task<LaterClassesAtADeploy> AskAboutClassesDatedLaterForTheAssistantAsync()
    {
        // Before the look below, so a token found missing refuses before the question.
        await ReadTheTokenStoreAsync();
        if (_deployRun.IsAsking || DialogGate.IsOpen(EffectiveXamlRoot)) return LaterClassesAnswer.CannotAsk;
        if (DeployWillBeRefused()) return new LaterClassesAtADeploy(LaterClassesAnswer.NothingToAsk, WillBeRefused: true);
        // The website's address first (#1019), before the question that can hide pages: Cancel changes nothing.
        if (_window.Workspace.WorkspacePath is { } folder && SavedSettings.Read(_course) is { } saved)
        {
            LaterClassesAnswer address = await AskForTheWebsiteAddressAsync(_deployRun, folder, saved);
            if (address is LaterClassesAnswer.Cancelled or LaterClassesAnswer.CannotAsk) return address;
            // Something may stand in the deploy's way since the dialog went up.
            if (DeployWillBeRefused())
            {
                _deployRun.GivenAtDeploy = null;
                return new LaterClassesAtADeploy(LaterClassesAnswer.NothingToAsk, WillBeRefused: true);
            }
        }
        // The same answer, waited for as the Deploy button's is: a hide left part way and a front page left behind among it.
        LaterClassesAnswer answer = await AskAboutClassesDatedLaterAsync(TheInAppAssistantsDeploy);
        if (answer is LaterClassesAnswer.Cancelled or LaterClassesAnswer.CannotAsk) _deployRun.GivenAtDeploy = null;
        return answer;
    }

    /// <summary>
    /// A section's first deploy asks for its website's address, for the last
    /// name when none is saved, or for the last name alone (#1019;
    /// <c>shared-rules.json</c> → <c>websiteAddress.whenItIsAsked</c>): after
    /// every refusal, before the question about classes dated later, and before
    /// anything is stopped or built. The answers wait on <paramref name="run"/>
    /// for the deploy to take. What was typed is on no trail and in no log.
    /// </summary>
    /// <param name="saved">The course as its file says now.</param>
    private async Task<LaterClassesAnswer> AskForTheWebsiteAddressAsync(SectionDeployRun run, string folder, Course saved)
    {
        run.GivenAtDeploy = null;
        if (WebsiteAddressAtDeploy.For(folder, saved, _sectionNumber) is not { } asks) return LaterClassesAnswer.NothingToAsk;
        if (run.IsAsking || DialogGate.IsOpen(EffectiveXamlRoot)) return LaterClassesAnswer.CannotAsk;
        var (dialog, given) = WebsiteAddressAtDeployDialog.Make(asks, _course.Code, _sectionNumber);
        run.IsAsking = true;
        RefreshChrome();
        try
        {
            var pressed = await _window.UnlessItCloses(ShowDialogSafelyAsync(dialog), ContentDialogResult.None);
            ActivityTrail.Note(ActivityTrail.Event.WebsiteAddressAskedAtDeploy,
                asks.AnsweredLine(pressed == ContentDialogResult.Primary), _course.Code, _sectionNumber);
            if (_window.IsClosed || pressed != ContentDialogResult.Primary) return LaterClassesAnswer.Cancelled;
            // The folder may have been moved away, or the window to another folder, while it was up.
            if (await _window.UnlessItCloses(_window.AskForTheFolderAsync(), WhereTheFolderIs.Away) == WhereTheFolderIs.Away
                || _window.Workspace.WorkspacePath != folder)
                return LaterClassesAnswer.Cancelled;
            run.GivenAtDeploy = given();
            return LaterClassesAnswer.GoAhead;
        }
        finally
        {
            run.IsAsking = false;
            if (!_window.IsClosed) RefreshChrome();
        }
    }

    /// <summary>
    /// The question about classes dated after the next class (#475;
    /// <c>shared-rules.json</c> → <c>classesDatedLater</c>), put in this
    /// window. Every flagged class is listed TICKED TO GO OUT, with one button
    /// beside Cancel: Deploy Ticked, the default (#726, the mac's #694: a
    /// ticked box always means included). Keep All and Deploy went — with
    /// every row ticked it only repeated Return.
    /// </summary>
    /// <param name="route">Where it was asked, as the trail line names it: "Deploy", or the in-app assistant's deploy.</param>
    /// <returns>
    /// <see cref="LaterClassesAnswer.NothingToAsk"/> when nothing is flagged;
    /// <see cref="LaterClassesAnswer.GoAhead"/> once answered;
    /// <see cref="LaterClassesAnswer.Cancelled"/> for Cancel, Escape, the window
    /// closing, or a hide that left an unticked class visible; <see cref="LaterClassesAnswer.CannotAsk"/>
    /// when a dialog is already up.
    /// </returns>
    /// <remarks>
    /// <para>The list is decided ONCE, when the question is put, on this
    /// computer's day: an answer given after midnight acts on the classes it
    /// listed, never on a list worked out afresh.</para>
    /// <para>Deploy Ticked hides the UNTICKED with Hide Pages…'s OWN call
    /// through this window's runner
    /// (<see cref="MainWindow.HideClassesForTheDeploy"/>) — backed up,
    /// undoable — with no preview either side, so the preview is left as the
    /// deployed site will be (Russell's ruling 2 on #694); then, and never before
    /// the deploy goes ahead, it records the TICKED as kept at their dates
    /// (<see cref="LaterClassesKept"/>). A hide
    /// stopped with nothing changed keeps the deploy waiting on Try Again or
    /// Cancel (ruling 225.10); so does one left part way, on Finish (ruling
    /// 228.2), and a front page that could not follow, where Cancel takes back
    /// the hide (ruling 227.2). It is answered once (<see cref="DeployThatWaits"/>). An unticked class
    /// that the hide left visible stops the deploy, and the teacher is shown what
    /// the hide said; one seen again later keeps it waiting on Try Again or Cancel.
    /// What is said first is <see cref="ClassesDatedLater.WhatComesAfterTheHide"/>'s. Return with every row ticked keeps them all and hides nothing. The split is <see cref="ClassesDatedLater.AnswerAtDeploy"/>.</para>
    /// </remarks>
    internal async Task<LaterClassesAnswer> AskAboutClassesDatedLaterAsync(string route)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var pages = ClassesDatedLater.ClassPages(_course, _sectionNumber);
        IReadOnlyList<ClassesDatedLater.Page> flagged = ReferenceCourse.IsKeptForReference(_course)
            ? Array.Empty<ClassesDatedLater.Page>()
            : ClassesDatedLater.Flagged(pages, today, LaterClassesKept.Read(_course.DirectoryPath, _sectionNumber));
        if (flagged.Count == 0 || ClassesDatedLater.NextClassDay(today, pages) is not { } nextDay)
            return LaterClassesAnswer.NothingToAsk;
        if (DialogGate.IsOpen(EffectiveXamlRoot)) return LaterClassesAnswer.CannotAsk;
        // Another window put the question while this deploy was awaiting its
        // refusals (#728): never a second question, and nothing changed.
        if (_deployRun.IsAsking) return LaterClassesAnswer.CannotAsk;

        bool meeting = _course.Configuration.ClassNoun == ClassNoun.Meeting;
        string title = meeting ? AssistWording.LaterClassesTitleForAMeeting : AssistWording.LaterClassesTitle;
        // A table, the picker's shape (#634, the mac's #608): Page with its
        // box, and Date; Space ticks the row, Return is Deploy Ticked.
        var table = TickTable.ForLaterClasses(flagged, title);
        var boxes = table.Rows.Select(row => (Page: flagged[row.Index], row.Box)).ToList();
        var content = new StackPanel { Spacing = 12, MinWidth = 460 };
        content.Children.Add(new TextBlock
        {
            Text = meeting ? AssistWording.LaterClassesAtDeployForAMeeting(nextDay) : AssistWording.LaterClassesAtDeploy(nextDay),
            // A book's width in a dialog that may be 848 wide, left-aligned, as
            // the Section menu's question says it (SectionVerbDialog.Words).
            TextWrapping = TextWrapping.Wrap, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left,
        });
        content.Children.Add(table.Panel);
        content.Children.Add(new TextBlock
        {
            Text = meeting ? AssistWording.LaterClassesKeptNoteForAMeeting : AssistWording.LaterClassesKeptNote,
            TextWrapping = TextWrapping.Wrap, Opacity = 0.8, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left,
        });
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = AssistWording.DeployTickedButton,
            CloseButtonText = AssistWording.MenuCancelButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(dialog, DialogHelpPages.LaterClasses);
        // The width follows the window (#634, the mac's #621): 548 — its width
        // before — at the window's 900-epx minimum, up to 300 more; the content
        // carries it, since the template reads ContentDialogMaxWidth once.
        dialog.Resources["ContentDialogMaxWidth"] = 100000.0;
        dialog.Resources["ContentDialogMaxHeight"] = 100000.0;
        void Fit(XamlRoot? root)
        {
            double width = root is { Size.Width: > 0 }
                ? PageTableLayout.DialogWidth(PageTableLayout.DeployQuestionWidth, root.Size.Width)
                : PageTableLayout.DeployQuestionWidth;
            content.Width = width - 2 * PageTableLayout.DialogPadding;
            double height = root is { Size.Height: > 0 } ? root.Size.Height : PlanTableLayout.DialogMaxHeight;
            table.SetRows(PageTableLayout.PickerRows(height, flagged.Count));
        }
        Fit(EffectiveXamlRoot);
        Windows.Foundation.TypedEventHandler<XamlRoot, XamlRootChangedEventArgs> refit = (root, _) => Fit(root);
        dialog.Opened += (_, _) => { if (dialog.XamlRoot is { } root) { root.Changed += refit; Fit(root); } };
        dialog.Closed += (_, _) => { if (dialog.XamlRoot is { } root) root.Changed -= refit; };
        // Return with a row selected is the main button: the list keeps Return
        // for itself (measured for #548), so the table catches it and the
        // dialog closes as if Deploy Ticked had been pressed.
        bool returnPressed = false;
        table.Enter = () =>
        {
            returnPressed = true;
            dialog.Hide();
        };
        AutomationProperties.SetAutomationId(dialog, "laterClassesDialog");

        _deployRun.IsAsking = true;
        RefreshChrome();
        // Answered once, however it ends: every way out below that has not gone
        // on is a cancel, and so is this window closing, whatever is at work.
        var waits = new DeployThatWaits(() => ActivityTrail.Note(ActivityTrail.Event.LaterClassesAsked,
            ClassesDatedLater.CancelledLine(route, flagged.Count, _course.Configuration.ClassNoun), _course.Code, _sectionNumber));
        bool isTakenBack = false;
        string folder = _window.Workspace.WorkspacePath ?? "";   // with none the hide says that it could not be done
        _window.DeploysThatWait.Add(waits);
        try
        {
            var chosen = await _window.UnlessItCloses(ShowDialogSafelyAsync(dialog), ContentDialogResult.None);
            if (returnPressed) chosen = ContentDialogResult.Primary;
            if (_window.IsClosed || chosen != ContentDialogResult.Primary) return LaterClassesAnswer.Cancelled;

            // Ticked goes out and is kept; unticked is hidden first (#726).
            var (keeping, hiding) = ClassesDatedLater.AnswerAtDeploy(flagged, boxes.Select(row => row.Box.IsChecked == true).ToList());
            // Nothing to hide, so nothing below asks for the folder, and one that
            // was moved would never be spoken of: the record is refused there, and
            // KeepAtDeploy says nothing (#1068, ruling 225.5).
            if (hiding.Count == 0 && await AsksForTheFolderAsync() == WhereTheFolderIs.Away) return LaterClassesAnswer.Cancelled;
            if (hiding.Count > 0)
            {
                var places = hiding.Select(page => page.Place).ToList();
                string? frontPageBefore = await SectionVerbs.TheFrontPageBeforeTheHide(folder, _course.Code, _sectionNumber);
                AfterTheHide next;
                do
                {
                    // Stopped with nothing changed, the deploy waits: Try Again hides the same classes, Cancel ends both
                    // (ruling 225.10), and so does OK for a working folder that was moved (ruling 225.5). Only some hidden,
                    // whichever they are: a row for each page (ruling 224.1), and Finish goes on (ruling 228.2).
                    ClassesDatedLater.HideAtDeploy hid = await ClassesDatedLater.HideUntilAnswered(
                        tryingAgain => _window.HideClassesForTheDeploy(_course.Code, _sectionNumber, places, tryingAgain),
                        stopped => HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, stopped), AsksForTheFolderAsync,
                        left => _window.ShowTheHideLeftPartWay(_course, _sectionNumber, title, places, left));
                    if (hid.Cancelled) return LaterClassesAnswer.Cancelled;
                    next = await ClassesDatedLater.WhatComesAfterTheHide(hid, new MessagesAtDeploy(
                        raced => Task.WhenAny(AnotherProgramChangedAPageDialog.SayInTurn(_window, raced), _window.UntilItCloses),
                        () => ClassesDatedLater.StillSeen(hiding, ClassesDatedLater.ClassPages(_course, _sectionNumber)),
                        AsksAboutThoseSeenAgainAsync, () => SaysWhatTheHideSaidAsync(hid), () => TheFrontPageFollowsAsync(hid, frontPageBefore, hiding)));
                }
                while (next == AfterTheHide.HidesAgain);
                if (next == AfterTheHide.IsCancelled) return LaterClassesAnswer.Cancelled;

                // Seen again since the hide (rulings 226.1 and 225.10): the pages are left as they are, whatever is chosen.
                Task<bool> AsksAboutThoseSeenAgainAsync(int seen)
                {
                    waits.LeavesTheHide();
                    return HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, ClassesDatedLater.AskWhenSeenAgain(
                        hiding, seen, ClassesDatedLater.ClassPages(_course, _sectionNumber),
                        _course.Configuration.Naming, _course.Configuration.UnitWord, _course.Configuration.ClassNoun));
                }

                // The hide itself left one visible: nothing is deployed, and the sheet says what it said.
                async Task SaysWhatTheHideSaidAsync(ClassesDatedLater.HideAtDeploy hid)
                {
                    waits.LeavesTheHide();
                    waits.Cancel();   // its line before the teacher reads why
                    ShowsThisSection();
                    var said = new ContentDialog
                    {
                        Title = title,
                        Content = new TextBlock
                        {
                            Text = hid.Said,
                            TextWrapping = TextWrapping.Wrap, MaxWidth = 520, IsTextSelectionEnabled = true,
                        },
                        CloseButtonText = AssistWording.MenuDoneButton,
                    };
                    DialogHelp.Give(said, DialogHelpPages.LaterClasses);
                    await _window.UnlessItCloses(ShowDialogSafelyAsync(said), ContentDialogResult.None);
                }
            }

            // Only now that the deploy goes ahead (#1068, the Mac's order): a hide
            // that stopped, or a Cancel after it, keeps nothing, so the next Deploy
            // asks about these classes again. ONE step of the record (#899 W7b2-7),
            // made by this sheet; one that cannot be written costs the question once more.
            if (!waits.GoesOn()) return LaterClassesAnswer.Cancelled;
            LaterClassesKept.KeepAtDeploy(_window.Workspace.WorkspacePath, _course.Code, _course.DirectoryPath, _sectionNumber, keeping);
            ActivityTrail.Note(ActivityTrail.Event.LaterClassesAsked,
                ClassesDatedLater.AskedLine(route, flagged.Count, hiding.Count, keeping.Count, _course.Configuration.ClassNoun), _course.Code, _sectionNumber);
            return LaterClassesAnswer.GoAhead;
        }
        finally
        {
            // Nothing when it went on, or was cancelled already. Off this thread: it may write the pages again.
            try
            {
                await Task.Run(waits.Cancel);
                if (isTakenBack) await _window.TheHideWasTakenBack(_course.Code, _sectionNumber);
            }
            finally
            {
                // Whatever went wrong above: Deploy would stay grey until Plantoir is opened again.
                _window.DeploysThatWait.Remove(waits);
                _deployRun.IsAsking = false;
                if (!_window.IsClosed) RefreshChrome();
            }
        }

        // Every class hidden, and the front page still shows one of them: before anything is deployed, and
        // Cancel publishes them again (ruling 227.2). Where the hide says nothing of it, after a Finish too,
        // it is looked at now: one that cannot be read has not followed.
        async Task<bool> TheFrontPageFollowsAsync(ClassesDatedLater.HideAtDeploy hid, string? before, IReadOnlyList<ClassesDatedLater.Page> unticked)
        {
            FrontPageAtDeploy frontPage = await ClassesDatedLater.TheFrontPageAfterTheHide(hid,
                count => SectionVerbs.TheFrontPageAfterTheHide(folder, _course.Code, _sectionNumber, count, before), AsksForTheFolderAsync);
            if (frontPage.HasFollowed) return true;
            Course course = _course;
            int section = _sectionNumber;
            if (hid.Step is { } step)
            {
                waits.TakesBackTheHide(() =>
                {
                    isTakenBack = MainWindow.TakeBackTheHide(folder, course.Code, section, step);
                    ClassesDatedLater.NoteAfterCancel(isTakenBack, unticked, course, section);
                });
            }
            return await ClassesDatedLater.TheFrontPageFollows(frontPage, still => FrontPageStillShowsDialog.AskInTurn(_window, ShowsThisSection, still),
                                                               still => _window.TryTheFrontPageAgainAtDeploy(folder, still));
        }

        // Its messages come up over this section, whichever was chosen while the hide was at work.
        void ShowsThisSection() => _window.ShowTheSection(folder, _course.Code, _sectionNumber);

        Task<WhereTheFolderIs> AsksForTheFolderAsync() => _window.UnlessItCloses(_window.AskForTheFolderAsync(), WhereTheFolderIs.Away);
    }

    // ---- Deploy ----------------------------------------------------------

    private void Deploy_Click(object sender, RoutedEventArgs e) => _window.WhenTheFolderIsThere(() => _ = DeployAsync());

    /// <summary>
    /// The whole Deploy flow, returning the sentence that describes what
    /// actually happened. Every CALL gets its own return value — nothing is
    /// shared across concurrent invocations — so <see cref="Deploy_Click"/>
    /// (fire-and-forget, for the button and for the assistant's mere
    /// "bring it forward" nudge) and
    /// <see cref="StartDeployForAutomationAsync"/> (awaited for the real
    /// outcome) can safely both be in flight at once without one starving
    /// or stealing the other's answer.
    /// </summary>
    /// <param name="alreadyAsked">
    /// True when the in-app assistant's deploy has already asked about classes
    /// dated after the next class (#475); the button and Section ▸ Deploy… ask
    /// here, after every refusal below and before anything is claimed or stopped.
    /// </param>
    private async Task<string?> DeployAsync(bool alreadyAsked = false)
    {
        // Overwritten only on the path that actually calls RunAsync and
        // gets a real outcome back — every early return and the catch block
        // below leave this as "did not finish", which is true of all of
        // them: refused, already deploying, the assistant is building, or
        // an exception before the deploy started.
        string? outcomeMessage = AssistWording.DeployDidNotFinish(_course.Code, _sectionNumber.ToString());
        // This deploy's claim, taken before the preview stop (#289). Given back
        // in the finally unless handed to the run (#728).
        WorkLease.Held? deployBuild = null;
        WorkLease.Held? deployPublish = null;
        // The section's run, taken ONCE below from the folder this deploy
        // checked, and the only one used after that (#728; the mac's plan
        // review H1: a window re-pointed at another folder mid-await must not
        // split one deploy across two runs).
        SectionDeployRun? run = null;
        bool ranTheRunner = false;
        // Where a website check follows (#1233), once this deploy holds the section.
        (string Folder, Course Course)? checksAfter = null;
        try
        {
            // The token store first (#1129): nothing below waits between
            // "is the course free?" and this deploy's claim on it. Deploy is
            // greyed meanwhile, so a second press cannot begin another.
            if (_isReadingTheTokens) return outcomeMessage;
            string? askedIn = _window.Workspace.WorkspacePath;
            _isReadingTheTokens = true;
            RefreshChrome();
            try { await ReadTheTokenStoreAsync(); }
            finally
            {
                _isReadingTheTokens = false;
                if (!_isTornDown) RefreshChrome();
            }
            // The window moved to another working folder while the store answered.
            if (_window.Workspace.WorkspacePath != askedIn) return outcomeMessage;
            // A deploy on its way in ANY view or window of this app: preparing
            // (press → RunAsync, row 318a — a second click there would race
            // the first's stop-preview-then-deploy sequence), running, the
            // question below up (M4), or the publish record (#728).
            if (DeployIsUnderWay) return outcomeMessage;
            // #949 E2b: an Undo moving this section, before anything is
            // stopped, built or asked; the button is greyed, so no dialog.
            if (ThisSectionIsBeingUndone) return outcomeMessage;
            // 873-9d3: this app saving a copy of the course, before anything is
            // stopped, built or asked (the mac's deployAndWait 2977 to 2980, its
            // "Cannot Deploy Yet" alert 1125).
            if (CourseIsBeingCopied)
            {
                string copying = AssistWording.CourseIsBeingCopied(_course.Code);
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = "Cannot Deploy Yet",
                    Content = copying,
                    CloseButtonText = "OK",
                });
                return copying;
            }
            // A Rename folder of the course under way, in any window (#899
            // W8b-19a2): refused before anything is stopped, built or asked.
            if (_window.Workspace.WorkspacePath is { } renamingIn
                && CourseActivity.FolderRenameRefusal(renamingIn, _course.Code) is { } renaming)
            {
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = "Cannot Deploy Yet",
                    Content = renaming,
                    CloseButtonText = "OK",
                });
                return renaming;
            }
            // FIRST, before anything is stopped, built or uploaded (#241, door
            // 1): a course kept for reference is never deployed. The button is
            // not drawn on one; this is what the assistant's hand-back, or a
            // course marked while this window was open, meets. The marker as
            // SAVED, and never whether the pages are locked.
            if (ReferenceCourse.KeptOnDisk(_course.DirectoryPath) is { } kept)
            {
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = AlertTitles.SectionNotDeployed,
                    Content = ReferenceCourse.RefusalSentence(kept),
                    CloseButtonText = "OK",
                });
                return AssistWording.DeployRefusedForAReferenceCourse(kept);
            }
            // #473: nothing is stopped or built while the folder's tools are
            // still being copied in, and the assistant hears the same sentence.
            if (ToolchainReadiness.Refusal(_window.Workspace.WorkspacePath) is { } notReady)
            {
                await _window.RefusedWhileTheFolderIsGettingReady(_window.Workspace.WorkspacePath, "Cannot Deploy Yet");
                return notReady;
            }
            if (await AnotherProgramStandsInTheWay("Deploy", "Cannot Deploy Yet", aPreview: false) is { } declined)
                return declined;
            if (_window.Workspace.WorkspacePath is not { } workspacePath) return outcomeMessage;
            run = SectionRuns.Deploy(workspacePath, _course.Code, _sectionNumber);

            // The SAVED settings, read at the press (#357 / mac #335): the
            // launcher, the approval card and the scheduled run all read the
            // file, so a deploy from the window's unsaved copy was half from
            // each. Unreadable: refuse; the window's copy is never the fallback.
            if (SavedSettings.Read(_course) is not { } saved)
            {
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = AlertTitles.SectionNotDeployedYet,
                    Content = SavedSettings.CouldNotBeReadToDeploy(_course.Code),
                    CloseButtonText = "OK",
                });
                return SavedSettings.CouldNotBeReadToDeploy(_course.Code);
            }
            var destinations = saved.Configuration.AllDeployDestinations;
            string cloudflareAccount = _window.Workspace.Settings.CloudflareAccountId.Trim();

            var tokens = DeployTokenStates.Shared.Tokens;

            // Refuses up front, against EVERY configured destination, rather
            // than discovering a missing credential halfway through a
            // redundancy run — exactly the surprise redundancy exists to
            // prevent (row 305's RefusalReason).
            if (MultiDestinationDeployRunner.RefusalReason(destinations, cloudflareAccount, tokens) is { } problem)
            {
                // An account or a token (#1129): nothing pops up. The banner
                // says it, Deploy is greyed, and the assistant hears the text.
                var need = DeployAccountNeed.First(destinations, cloudflareAccount, tokens);
                if (need is not null && problem == need.AsText)
                {
                    // On the trail by KIND when it is the Account ID's (#739); never the ID.
                    if (!need.IsAboutTheToken
                        && PublishingDestinations.AccountIdRefusalTrailLine(destinations, cloudflareAccount) is { } line)
                        ActivityTrail.Note(ActivityTrail.Event.DeployRefusedForTheCloudflareAccountId, line,
                                           _course.Code, _sectionNumber);
                    return problem;
                }
                // A folder's is put right in the course's own settings.
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = AlertTitles.SectionNotDeployedYet,
                    Content = problem,
                    CloseButtonText = "OK",
                    DefaultButton = ContentDialogButton.Close,
                });
                return outcomeMessage;
            }

            // #1019: a first deploy's address, or the last name, before anything
            // can be changed. The in-app assistant's deploy asked already; only
            // where it could not (no window then) is it asked here.
            HeldAnswers? givenAtDeploy = alreadyAsked ? run.TakeGivenAtDeploy() : null;
            if (givenAtDeploy is null)
            {
                var address = await AskForTheWebsiteAddressAsync(run, workspacePath, saved);
                if (address is LaterClassesAnswer.Cancelled or LaterClassesAnswer.CannotAsk)
                    return AssistWording.DeployWasCancelled;
                givenAtDeploy = run.TakeGivenAtDeploy();
                // Another deploy may have begun while the dialog was up.
                if (SectionDeployRun.UnderWay(run, workspacePath, _course.Code, _sectionNumber)) return outcomeMessage;
            }

            // #475: AFTER every refusal above, so a refusal never follows a
            // change (hiding is one), and BEFORE the console is claimed or the
            // preview stopped, so Cancel leaves the preview the teacher was
            // reading. The in-app assistant's deploy asked already (M4).
            if (!alreadyAsked)
            {
                var answer = await AskAboutClassesDatedLaterAsync("Deploy");
                if (answer is LaterClassesAnswer.Cancelled or LaterClassesAnswer.CannotAsk)
                    return AssistWording.DeployWasCancelled;
                // Another deploy may have begun while the question was up.
                if (SectionDeployRun.UnderWay(run, workspacePath, _course.Code, _sectionNumber)) return outcomeMessage;
            }

            // Claim the console for the deploy panel BEFORE touching the
            // preview runner below. Stopping a running preview sets its own
            // WasStoppedByUser and flips IsRunning false without touching the
            // deploy runner's StartedAt — until ClaimConsole() gives it a real
            // timestamp, RefreshChrome's comparison kept picking the
            // just-stopped preview panel, flashing "Stopped" for a beat
            // before the deploy panel took over (row 317). IsPreparing
            // covers what the timestamp alone does not: the runner's Legs
            // still hold the PREVIOUS deploy's runners until RunAsync
            // replaces them with fresh ones a little further down.
            run.Runner.ClaimConsole();
            run.IsPreparing = true;   // every view of the section redraws

            // The claim is taken BEFORE the preview stop, and looked at at once
            // (#289, takeThenCheck): the stop ends builds by working directory,
            // so no other program may be told this course is free while it
            // runs. Its own fields, not _buildWork — the stop below releases
            // the PREVIEW's build claim, which lives there.
            deployBuild = WorkLease.Take(workspacePath, _course.Code, WorkLease.Building, _sectionNumber);
            deployPublish = WorkLease.Take(workspacePath, _course.Code, WorkLease.Publishing, _sectionNumber);
            if (WorkLease.InTheWay(WorkLease.Asker.ABuild, workspacePath, _course.Code, deployBuild.Claim, _sectionNumber) is { } other)
            {
                ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
                    WorkLease.DeclineTrailLine("Deploy", other, _sectionNumber), _course.Code, _sectionNumber);
                run.IsPreparing = false;
                await ShowDialogSafelyAsync(new ContentDialog
                {
                    Title = "Cannot Deploy Yet",
                    Content = WorkLease.DeclinedInTheWindow(_course.Code, other.Kind),
                    CloseButtonText = "OK",
                });
                return WorkLease.DeclinedInTheWindow(_course.Code, other.Kind);
            }

            // Stop any running or building preview before deploying, and
            // wait for the container-side stop sweep to finish so it cannot
            // kill or race the deploy build (the sweep kills by WORKING
            // DIRECTORY, the same one the quiet build works in). Mac parity:
            // deployAndWait() in SectionDetailView.swift does exactly this.
            if (_previewRunner.IsRunning)
                await StopPreviewAsync();
            else
                await PreviewStopper.WaitForStopsToFinish(_course.Code, _sectionNumber);

            // AFTER the preview stop, never before it: the stop is unwinding
            // the PREVIEW's work and must keep naming the folder that preview
            // started in. Only once it is over does this deploy become the
            // work this view is doing.
            run.Folder = workspacePath;

            // After the question above and any hide, and before anything looks
            // at what there is to build (#1175). This deploy holds the section.
            await AFrontPageLeftBehindIsChangedAsync(workspacePath);

            // Said AFTER the stop, as on the mac: a deploy that began while
            // we were waiting is the one thing that still stands in the way.
            if (run.Runner.IsRunning) return outcomeMessage;
            // No second look after the stop any more (#289). It used to ask
            // again because the leases came off with the preview and the stop
            // can take ~20 s; now this deploy's own build lease has been up
            // through the whole stop, so any program that takes and then
            // looks sees it as earlier and backs off.

            // Where THIS working folder's built websites are kept. The app
            // has to be able to name that path to answer the question at all;
            // until 2026-09-06 nothing in the app could, so this asked about
            // <course>\.merged_output, which Windows stopped writing to when
            // builds moved out of the working folder.
            // WHY it builds, or null to deploy the last build (#799,
            // buildFreshness.reuseTheLastBuild); the reason goes on the trail
            // once the build has gone through.
            string? buildReason = BuildFreshness.WhyRebuild(
                saved, _sectionNumber, BuildOutputLocation.BuildsRootFor(workspacePath));

            // The publish is on the books for its WHOLE life — the quiet build
            // included — and comes off them on every exit path: the normal
            // end and the catch. On the RUN, with this deploy's leases: the
            // view is thrown away when the teacher clicks another section,
            // and until #728 the build lease rode on the view's preview build
            // claim, which it gives back on Unloaded — mid-deploy.
            run.EndPublish();   // anything a previous deploy left (never expected)
            run.Hold(CourseActivity.BeginPublish(workspacePath, _course.Code, _sectionNumber));
            // A check of the website stops: it is about to be replaced (#1233).
            WebsiteChecks.Shared.ADeployBegins(workspacePath, saved, _sectionNumber);
            checksAfter = (workspacePath, saved);
            // Handed over to the run, which gives them back in EndPublish. A
            // deploy builds and then uploads, and both end together, so the
            // build claim can simply run its whole length.
            run.Hold(deployPublish, deployBuild);
            // The PREVIOUS build claim — a preview's, or the assistant's
            // rebuild — is let go here, as before; never the deploy's own
            // (#728 plan review, finding 3).
            ReleaseBuildClaim();
            deployPublish = null;
            deployBuild = null;

            // The whole sequence — an optional shared build, then each
            // destination's own deploy — happens inside RunAsync, which
            // also resolves each leg's own milestones and custom domain.
            // For the overwhelming majority of courses (one destination)
            // this behaves exactly as a single deploy always did.
            //
            // STARTED before IsPreparing is cleared: RunAsync's synchronous
            // prefix gives the runner fresh legs and sets IsRunning, so the
            // redraw that clearing IsPreparing causes shows THIS deploy's legs,
            // never the previous one's stale outcome (row 318a's beat).
            ranTheRunner = true;
            var running = run.Runner.RunAsync(saved, _sectionNumber, destinations, cloudflareAccount,
                workspacePath, buildReason, givenAtDeploy);
            run.IsPreparing = false;
            await running;
            // The single place that decides which sentence a teacher (or the
            // assistant, relaying it) hears — success, all-destinations,
            // partial, or every-destination-failed — from what actually
            // happened, not from having reached this line.
            // The build first (the mac's deployAndWait): nothing was sent
            // anywhere, so "did not finish" would name the upload - and a
            // build refused while the section was still being deployed is
            // said as itself (#467 / mac #439).
            var result = MultiDestinationDeployRunner.AnswerWhenTheBuildDidNotFinish(
                                  _course.Code, _sectionNumber.ToString(), run.Runner.Legs.FirstOrDefault())
                              ?? MultiDestinationDeployRunner.Result(
                                  _course.Code, _sectionNumber.ToString(), destinations.Count, run.Runner.CurrentOutcome);
            outcomeMessage = result.Message;
            run.EndPublish();

            // What the build said about this course's folders, taken from the
            // FIRST leg: every destination publishes the same built site, so a
            // second leg only repeats the findings. A deploy that skipped the
            // build (nothing had changed) reports none, which is correct — the
            // checks run inside the build.
            //
            // Handed to the RUN, announced AFTER EndPublish (so a view redrawing
            // on it sees Deploy available again), and taken by exactly one view
            // — the one showing the section, or the first to show it later
            // (#728). NOT awaited: the assistant awaits DeployAsync for its
            // answer, and it must not wait on a teacher reading a dialog.
            run.NoteEnded(run.Runner.Legs.FirstOrDefault()?.Runner.HealthFindings ?? Array.Empty<SiteHealthFinding>());
            // A token turned away while the deploy ran is gone from the store:
            // read again, not waited for, so the banner follows.
            _ = DeployTokenStates.Shared.ReadAsync(workspacePath, DeployTokenStates.ServicesOf(destinations));
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Deploy_Click exception: {ex}");
            // An exception between BeginPublish and the normal end would
            // otherwise leave the course registered as publishing — holding
            // the publish and build claims — for as long as the app runs.
            run?.EndPublish();
            if (ranTheRunner) run?.NoteEnded(Array.Empty<SiteHealthFinding>());
        }
        finally
        {
            // A claim taken and never handed over (declined, or a return
            // between the take and RunAsync) must not outlive this call, or it
            // would decline every other program's build of the course.
            deployBuild?.Dispose();
            deployPublish?.Dispose();

            // A safety net for every early-return path above (the refusal
            // dialog, "already deploying", "the assistant is building",
            // an exception before the flag was cleared): IsPreparing must
            // never survive past this method, or the Deploy button and the
            // console stay stuck showing "Preparing to deploy…" in every view
            // of the section until quit. Clearing it redraws them.
            if (run is { IsPreparing: true }) run.IsPreparing = false;

            // The deploy is finished first and the section given back; then the
            // website it put up is checked, whichever way this method ended
            // (#1233). Begun here and never waited for.
            if (checksAfter is { } after) WebsiteChecks.Shared.ADeployEnded(after.Folder, after.Course, _sectionNumber);
        }
        return outcomeMessage;
    }

    // ---- Browser chrome --------------------------------------------------

    private void Back_Click(object sender, RoutedEventArgs e) => PreviewGoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => PreviewGoForward();
    private void Reload_Click(object sender, RoutedEventArgs e) => _ = ReloadAsAppAsync();

    // ---- The preview hands pages to the browser (#496) ---------------------

    /// <summary>
    /// The preview pane's two doors to the teacher's web browser
    /// (<see cref="PreviewBrowserHandoff"/>): a link that asks for a new
    /// window, and the page's own Print, which posts through the injected
    /// <c>plantoirPrint</c> shim. Each hand-over is one trail line naming the
    /// page the teacher was on and only the KIND of link
    /// (<c>preview page opened in the web browser</c>).
    /// </summary>
    private void HandPagesToTheBrowser()
    {
        var core = Preview.CoreWebView2;
        if (core is null) return;
        _ = core.AddScriptToExecuteOnDocumentCreatedAsync(PreviewBrowserHandoff.PrintShim);
        core.NewWindowRequested += (_, args) =>
        {
            // Never a bare popup owned by Plantoir: handled, and opened in the
            // teacher's own browser, or dropped (any scheme but http, https
            // and mailto).
            args.Handled = true;
            if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var target)) return;
            if (!PreviewBrowserHandoff.IsHandedOver(target)) return;
            Uri? page = Preview.Source;
            HandOver(PreviewBrowserHandoff.ForTheBrowser(target),
                PreviewBrowserHandoff.TrailWords(page, target, PreviewBrowserHandoff.Why.NewWindow));
        };
        core.WebMessageReceived += (_, args) =>
        {
            // Only the preview's own pages may ask (served from this PC).
            if (!Uri.TryCreate(args.Source, UriKind.Absolute, out var source) || !PreviewBrowserHandoff.IsThePreviews(source)) return;
            if (PreviewBrowserHandoff.FromMessage(args.WebMessageAsJson) is not { } request) return;
            HandOver(PreviewBrowserHandoff.ForTheBrowser(request.Address),
                PreviewBrowserHandoff.TrailWords(request.Address, request.Address,
                    PreviewBrowserHandoff.Why.PrintHandout, request.Mode, request.Paper));
        };
    }

    private void HandOver(Uri address, string trailWords)
    {
        if (!Plantoir.Services.ExternalLinks.Open(address)) return;
        _previewIsInTheBrowser = true;
        ActivityTrail.Note(ActivityTrail.Event.PreviewPageOpenedInBrowser, trailWords, _course.Code, _sectionNumber);
    }

    // ---- Open in Browser: the preview, or the deployed folder (#889) -----------

    /// <summary>
    /// One Open in Browser for both (#889, the mac's #850, Russell
    /// 2026-11-13): the preview while one shows, the section's deployed folder
    /// otherwise. Its tooltip and Narrator name say which, or why it is
    /// dimmed (<c>deployedFolderInBrowser.offeredCases</c>). Read on events,
    /// never on a clock: the section showing, a deploy ending, a menu opening,
    /// the pointer reaching the button, a show starting or stopping
    /// (<see cref="ReadTheOfferAgain"/>). A redraw only draws the last answer
    /// read, so a deploy folder on a share that does not answer never stalls
    /// the window (lane B review, low 3). Named "Open in Browser" for
    /// Narrator, as the Mac labels it, with the sentence as its help text
    /// (lane B review, low 7).
    /// </summary>
    private void RefreshOpenInBrowser(bool previewShown)
    {
        string help = DeployedFolderWording.PreviewHelp;
        bool enabled = previewShown;
        if (!previewShown && _offer is { } read)
        {
            var decision = read.Decision;
            if (decision.Kind == DeployedFolderOffer.Kind.Offered)
            {
                enabled = true;
                help = DeployedFolderWording.Help;
            }
            else if (decision.Kind == DeployedFolderOffer.Kind.Greyed && DeployedFolderOffer.Sentence(decision.ReasonKey) is { } why)
                help = why;
        }
        BrowserButton.IsEnabled = enabled;
        SetTheTip(BrowserFrame, help);
        _window.LookAtTheTipsSoon();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(BrowserButton, DeployedFolderWording.MenuItem);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(BrowserButton, help);
        RefreshDeployedFolderNotice();
    }

    /// <summary>The offer as last read, off the window's thread; null until the first read ends.</summary>
    private DeployedFolderOffer.Lookup? _offer;
    private bool _offerReading;
    private bool _offerAgain;

    /// <summary>
    /// Reads the deployed folder's offer again, off the window's thread
    /// (it opens the folder's handles and reads the settings and leases), then
    /// redraws. Called on <c>deployedFolderInBrowser.offeredWhen</c>'s events
    /// only, never on a clock; a call while a read is under way asks for one
    /// more read after it, so the last event is always the one drawn.
    /// </summary>
    internal void ReadTheOfferAgain()
    {
        if (_isTornDown || _window.Workspace.WorkspacePath is not { } folder) return;
        if (_offerReading)
        {
            _offerAgain = true;
            return;
        }
        _offerReading = true;
        var course = _course;
        int section = _sectionNumber;
        _ = Task.Run(() =>
        {
            try { return DeployedFolderOpening.Offer(course, section, folder); }
            catch (Exception ex) { App.LogDiagnostic($"Open in Browser could not read the offer: {ex.Message}"); return null; }
        }).ContinueWith(reading => DispatcherQueue?.TryEnqueue(() =>
        {
            _offerReading = false;
            if (_isTornDown) return;
            _offer = reading.Result;
            if (_offerAgain)
            {
                _offerAgain = false;
                ReadTheOfferAgain();
            }
            RefreshChrome();
            _window.ApplyMenuEnablement();
        }), TaskScheduler.Default);
    }

    /// <summary>Whether the section's deployed folder can be opened, as last read (<c>deployedFolderReady</c>).</summary>
    internal bool DeployedFolderReadyAsLastRead => _offer?.Decision.Kind == DeployedFolderOffer.Kind.Offered;

    /// <summary>Whether Open in Browser opens the deployed folder now (no preview shows, and the last read offers it).</summary>
    internal bool DeployedFolderIsOffered =>
        _previewUrl is null && _offer?.Decision.Kind == DeployedFolderOffer.Kind.Offered;

    /// <summary>The notice: shown with Stop while the folder is shown; stoppedFolderGone with Dismiss once it went away.</summary>
    private void RefreshDeployedFolderNotice()
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        bool shown = DeployedFolderOpening.IsShown(_course, _sectionNumber, folder);
        bool gone = !shown && DeployedFolderShows.Shared.FolderWentAway(_course.Code, _sectionNumber, folder);
        DeployedFolderNotice.IsOpen = shown || gone;
        if (!shown && !gone) return;
        DeployedFolderNotice.Message = shown ? DeployedFolderWording.Notice(_sectionNumber) : DeployedFolderWording.StoppedFolderGone;
        DeployedFolderNoticeButton.Content = shown ? DeployedFolderWording.StopButton : DeployedFolderWording.DismissButton;
        ToolTipService.SetToolTip(DeployedFolderNoticeButton, shown ? DeployedFolderWording.StopHint : null);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(DeployedFolderNoticeButton, shown ? DeployedFolderWording.StopHint : "");
    }

    private void DeployedFolderNoticeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        if (DeployedFolderOpening.IsShown(_course, _sectionNumber, folder)) DeployedFolderOpening.Stop(_course, _sectionNumber, folder);
        else DeployedFolderShows.Shared.DismissFolderWentAway(_course.Code, _sectionNumber, folder);
        RefreshChrome();
    }

    /// <summary>A show started or stopped, a folder went away: on whatever thread, so carried to this view's.</summary>
    private void OnDeployedFolderShowsChanged() => DispatcherQueue?.TryEnqueue(() =>
    {
        if (_isTornDown) return;
        ReadTheOfferAgain();   // #889 offeredWhen: a show starts or stops
        RefreshChrome();
        _window.ApplyMenuEnablement();
    });

    /// <summary>Open the deployed folder from <paramref name="from"/> (the toolbar, the Section menu, the result).</summary>
    internal async Task OpenDeployedFolder(DeployedFolderFrom from)
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        await DeployedFolderOpening.OpenAsync(_course, _sectionNumber, folder, from, XamlRoot);
        ReadTheOfferAgain();   // a press is an event: a refused one redraws dimmed (#1027's review, low 2)
    }

    private void OpenInBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_previewUrl is null)
        {
            _ = OpenDeployedFolder(DeployedFolderFrom.Toolbar);
            return;
        }
        // The page currently shown, not the site root; localhost is rewritten
        // to 127.0.0.1 (browsers try IPv6 first; the container is IPv4 only).
        Uri? current = Preview.Source ?? _previewUrl;
        if (current is null) return;
        var builder = new UriBuilder(current);
        if (builder.Host == "localhost") builder.Host = "127.0.0.1";
        try
        {
            Process.Start(new ProcessStartInfo(builder.Uri.AbsoluteUri) { UseShellExecute = true });
            _previewIsInTheBrowser = true;
        }
        catch { }
    }

    /// <summary>
    /// The one Obsidian route (#488): the SECTION's folder revealed, and on a
    /// course kept for reference the calm note first — which this button used
    /// to skip, going straight to Obsidian (the plan's finding 0.9).
    /// </summary>
    private void Obsidian_Click(object sender, RoutedEventArgs e) =>
        _window.WhenTheFolderIsThere(() => _ = _window.SidebarPane.OpenInObsidian(_course, _sectionNumber));

    // ---- What the menu bar reads and presses (#488) ---------------------

    /// <summary>Section > Preview is live exactly when this Preview button is (subjectMenus.previewButtonEnabled).</summary>
    internal bool PreviewButtonIsEnabled => PreviewButton.IsEnabled;

    /// <summary>Section > Deploy… reads the Deploy button: enabled, and drawn (it is not on a course kept for reference).</summary>
    internal bool DeployButtonIsEnabled => DeployButton.IsEnabled && DeployButton.Visibility == Visibility.Visible;

    /// <summary>The Preview button reads Stop Preview: the menu item says the same.</summary>
    internal bool PreviewButtonStops => _previewRunner.IsRunning;

    /// <summary>A preview of this section is building, waiting for its server, or showing (subjectMenus.previewIsRunning).</summary>
    internal bool PreviewIsRunning => _previewRunner.IsRunning || _isWaitingForServer || HasPreview;

    /// <summary>
    /// Section > Preview / Stop Preview (<paramref name="opposite"/> false)
    /// and its second item, which opens at the other start page (#514): the
    /// toolbar button's own path, so today's-class question (#406) is asked
    /// from the menu too. Each item passes its own start page; neither reads
    /// the keyboard. The second item NEVER stops a preview (a menu drawn
    /// before a preview started elsewhere could otherwise offer it): it
    /// answers false, so the menu is redrawn instead.
    /// </summary>
    internal bool PressPreview(bool opposite)
    {
        if (!PreviewButton.IsEnabled) return true;
        if (opposite && _previewRunner.IsRunning) return false;
        bool atLastViewed = PreviewStartPage.OpensAtLastViewed(PreviewStartPage.Read(App.Settings.PreviewOpensAt), opposite);
        _ = PressPreviewAsync(atLastViewed);
        return true;
    }

    /// <summary>
    /// Whether a section's Deploy would be greyed now, read without its page
    /// (#949 E6, the mac's <c>sectionDeployIsGreyed</c>): withheld for a
    /// course kept for reference, else the button's own inputs and rule
    /// (<see cref="SectionButtons.Deploy"/>) as <c>RefreshChrome</c> reads them.
    /// </summary>
    internal static bool DeployIsGreyedFor(string folder, Course course, int section)
    {
        if (ReferenceCourse.IsKeptForReference(course)) return true;
        bool underWay = SectionDeployRun.UnderWay(SectionRuns.Deploy(folder, course.Code, section), folder, course.Code, section);
        DeployHold heldElsewhere = LeaseWatcher.HoldOn(folder, course.Code, section);
        string? notReady = ToolchainReadiness.Refusal(folder);
        string? held = CourseActivity.LongChangeMenuReason(folder, course.Code);
        bool copying = SidebarPane.IsZipping(folder, course.Code);
        bool undoing = CourseActivity.SectionIsBeingUndone(folder, course.Code, section);
        return !SectionButtons.Deploy(underWay, heldElsewhere, notReady, held is not null, copying || undoing, course.Code, held,
                                     DeployFolders.AllUsable(course.Configuration.SavedDeployDestinations),
                                     AccountNeedOf(course, App.Settings), section).Enabled;
    }

    /// <summary>Section > Deploy…: the toolbar button's own handler, on its own predicate, asked again now; false when it was greyed (nothing pressed).</summary>
    internal bool PressDeploy()
    {
        if (!DeployButtonIsEnabled) return false;
        Deploy_Click(DeployButton, new RoutedEventArgs());
        return true;
    }

    /// <summary>Section > Open in Browser: the toolbar button's own handler.</summary>
    internal void PressOpenInBrowser()
    {
        if (!BrowserButton.IsEnabled) return;
        if (_previewUrl is null) _ = OpenDeployedFolder(DeployedFolderFrom.SectionMenu);
        else OpenInBrowser_Click(BrowserButton, new RoutedEventArgs());
    }

    /// <summary>
    /// For the marketing pictures only (<c>--stage-scene two-maps</c>,
    /// <c>both-curricula</c>): show one page of the REAL preview this view is
    /// already serving, scrolled to <paramref name="anchor"/>'s heading when
    /// one is given. Null once the page has loaded and, with an anchor, its
    /// heading is near the top of the page (or, for a heading at the very end
    /// of a page too short to scroll it there, wholly in view with the page at
    /// its bottom); otherwise why not, so the scene
    /// refuses rather than photographing the wrong page. (This replaced
    /// StagePreviewForCapture, which laid a PICTURE of a site where the
    /// preview goes, with nothing serving it.)
    /// </summary>
    public async Task<string?> ShowPreviewPageForCaptureAsync(string path, string? anchor = null)
    {
        if (_previewUrl is null) return "no preview is being served";
        var target = new Uri(_previewUrl, path);
        var loaded = new TaskCompletionSource<string?>();
        void Done(WebView2 sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args)
        {
            if (sender.Source is { } shown && !string.Equals(shown.AbsolutePath, target.AbsolutePath, StringComparison.OrdinalIgnoreCase)) return;
            loaded.TrySetResult(args.IsSuccess && args.HttpStatusCode is 0 or 200 ? null : $"{target} answered {args.HttpStatusCode} ({args.WebErrorStatus})");
        }
        Preview.NavigationCompleted += Done;
        try
        {
            await NavigateAsAppAsync(target);
            if (await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(45))) != loaded.Task) return $"{target} did not finish loading";   // timed: only the bound; the page's own loading ends the wait
            if (loaded.Task.Result is { } failed) return failed;
        }
        finally { Preview.NavigationCompleted -= Done; }
        await Task.Delay(TimeSpan.FromSeconds(4));   // timed: pictures for the website only; nothing reports that mathematics and diagrams are drawn
        if (anchor is null) return null;
        string id = System.Text.Json.JsonSerializer.Serialize(anchor);
        await Preview.CoreWebView2.ExecuteScriptAsync(
            $"(() => {{ const h = document.getElementById({id}); if (h) {{ h.scrollIntoView({{block: 'start'}}); window.scrollBy(0, -24); }} }})()");
        await Task.Delay(1500);   // timed: pictures for the website only; nothing reports that the scroll is drawn
        string top = await Preview.CoreWebView2.ExecuteScriptAsync(
            $"(() => {{ const h = document.getElementById({id}); if (!h) return -1; const b = h.getBoundingClientRect(); const left = b.left < window.innerWidth * 0.6; const end = Math.ceil(window.scrollY + window.innerHeight) >= document.documentElement.scrollHeight - 2; return ((b.top >= -2 && b.top < window.innerHeight * 0.3 && left) || (end && b.top >= 0 && b.bottom <= window.innerHeight && left)) ? 1 : 0; }})()");
        return top.Trim() == "1" ? null : $"the heading #{anchor} is not at the top of {target}";
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Plantoir.Core.Models;
using Plantoir.Services;
using Plantoir.ViewModels;

namespace Plantoir;

public partial class App : Application
{
    /// <summary>#1084: the report to offer once the first window is up (a crash or End task last time), or null.</summary>
    public static Plantoir.Core.Scripting.EndedByItself.Offer? PendingReportOffer { get; set; }

    public static AppSettings Settings { get; private set; } = null!;

    /// <summary>Setting up Claude Code and Codex, one for the whole app (#903): it outlives the Settings window.</summary>
    public static Plantoir.Core.Models.SetUp.AssistantSetUpCentre AssistantSetUps { get; private set; } = null!;
    private static readonly List<MainWindow> _windows = new();

    /// <summary>Tips (#851): one for the run, over <see cref="Settings"/>. The first window asks first, once the launch has settled the teacher's first release.</summary>
    public static Plantoir.Core.Models.TipsModel Tips => s_tips.Value;

    private static readonly Lazy<Plantoir.Core.Models.TipsModel> s_tips = new(() => new Plantoir.Core.Models.TipsModel(
        () => Settings,
        Plantoir.Core.Assist.AppUpdates.Spell((System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly).GetName().Version ?? new Version(0, 0)),
        Plantoir.Core.Models.TipRules.IsHeld(AppDataRoot.IsRedirected, Environment.GetCommandLineArgs().Contains("--stage-scene"), Environment.GetCommandLineArgs()),
        () => DateTime.UtcNow));

    /// <summary>
    /// The update engine (#337), or null in a development build (no feed at
    /// all, decision 5). Constructed and started in every Release build since
    /// v1.4.2, the first release to set AppUpdates.ConfiguredFeed and its key.
    /// </summary>
    public static Plantoir.Core.Assist.AppUpdater? Updater { get; private set; }

    /// <summary>The windows open now, as a copy (a handler may open or close one).</summary>
    public static IReadOnlyList<MainWindow> OpenWindows => _windows.ToList();

    /// <summary>Counts activations, so the window most recently in front is the one with the highest <see cref="MainWindow.InFrontAt"/>.</summary>
    private static long _activations;

    /// <summary>The next activation's number (UI thread only).</summary>
    internal static long NextActivation()
    {
        long now = ++_activations;
        AWindowCameToTheFront?.Invoke();
        return now;
    }

    /// <summary>A folder window came in front: Settings ▸ Backups counts the front one's (#1063). Raised before that window has noted it, so a listener reads later.</summary>
    internal static event Action? AWindowCameToTheFront;

    /// <summary>
    /// The working folder a Settings change joins (#899 Win-32, Round 24): the
    /// folder of the main window most recently in front among those with a
    /// folder open; with Settings in front, the window behind it. Null with no
    /// folder window open.
    /// </summary>
    internal static string? FrontmostWorkingFolder()
    {
        var windows = new List<(string? Folder, long InFrontAt)>();
        foreach (MainWindow window in _windows)
        {
            string? folder = !window.IsClosed && window.Workspace.State == WorkspaceState.Ready ? window.Workspace.WorkspacePath : null;
            windows.Add((folder, window.InFrontAt));
        }
        return AppSettings.FolderInFront(windows);
    }

    /// <summary>The window of <see cref="FrontmostWorkingFolder"/>: the one of that folder last in front; null with no folder window open.</summary>
    internal static MainWindow? FrontmostFolderWindow()
    {
        if (FrontmostWorkingFolder() is not { } folder) return null;
        MainWindow? front = null;
        foreach (MainWindow window in _windows)
        {
            if (window.IsClosed || window.Workspace.State != WorkspaceState.Ready || window.Workspace.WorkspacePath != folder) continue;
            if (front is null || window.InFrontAt > front.InFrontAt) front = window;
        }
        return front;
    }

    /// <summary>Whether windows are open on more than one working folder.</summary>
    internal static bool SeveralFoldersAreOpen()
    {
        string? first = null;
        foreach (MainWindow window in _windows)
        {
            if (window.IsClosed || window.Workspace.State != WorkspaceState.Ready || window.Workspace.WorkspacePath is not { } folder) continue;
            if (first is null) first = folder;
            else if (!WorkingFolder.IsTheSame(first, folder)) return true;
        }
        return false;
    }

    public App()
    {
        InitializeComponent();
        UnhandledException += (sender, e) =>
        {
            LogDiagnostic($"App.UnhandledException: {e.Message}\n{e.Exception}");
            Plantoir.Core.Scripting.EndedByItself.WriteCrashRecord(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
        {
            LogDiagnostic($"AppDomain.UnhandledException: {e.ExceptionObject}");
            Plantoir.Core.Scripting.EndedByItself.WriteCrashRecord(e.ExceptionObject as Exception);
        };
    }

    public static void LogDiagnostic(string message)
    {
        try
        {
            string dir = Plantoir.Core.Models.AppDataRoot.Current;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "startup.log"), $"[{Plantoir.Core.Models.DateText.Invariant(DateTime.Now, "yyyy-MM-dd HH:mm:ss.fff")}] {message}\n");
        }
        catch { }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // FIRST, before the diagnostic line, before the trail line, and before
        // anything reads settings — each of those resolves its location the
        // moment it is touched, so a redirect applied afterwards is a redirect
        // that missed the first write.
        //
        // `--state-dir` moves this run's ENTIRE Plantoir folder — settings,
        // the breadcrumb trail, the startup log, scheduled-deploy sentinels,
        // models, built sites. A UI test drives the REAL shipped executable,
        // and without it the test would rewrite the teacher's working folder,
        // remembered windows and window geometry, file its fixture courses in
        // the trail as though a person had opened them, and — the one that
        // took an adversarial review to spot — CONSUME their pending
        // scheduled-deploy sentinels on launch, writing publish state into
        // their real course folders while the line explaining it went to the
        // redirected trail where nobody would look.
        //
        // Redirecting %LOCALAPPDATA% for the child process does not work and
        // was tried: GetFolderPath asks Windows for the known folder and
        // ignores the variable.
        //
        // Also read in Program.Main, which logs before this runs.
        //
        // QUOTE the path when passing it. `ArgumentAfter`'s raw-string
        // fallback splits on spaces, so an unquoted path containing one is
        // read as two arguments.
        string stateDir = ArgumentAfter(
            Environment.GetCommandLineArgs(), args.Arguments ?? "", "--state-dir");
        if (!string.IsNullOrEmpty(stateDir)) AppDataRoot.RedirectTo(stateDir);

        LogDiagnostic("App.OnLaunched starting");
        if (!string.IsNullOrEmpty(stateDir)) LogDiagnostic($"State redirected to {stateDir}");
        // #155: AFTER the redirect, so the line lands in the run's own
        // startup.log. For the developer only — never on the trail.
        if (Plantoir.Core.Scripting.StdioState.Describe(Plantoir.Core.Scripting.StdioState.FileTypeOf) is { } redirected)
            LogDiagnostic(redirected);

        // #1068: what shows a section as its pages are, once a change left part way is settled.
        Views.ChangeLeftPartWayDialog.ShowTheSectionsFrom(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());

        // The windows opened below read what the token store says (#1129).
        Plantoir.Core.Models.DeployTokenStates.AskTheRealLauncher();

        // #1084: judged before this run's own opened line; never under a test's --state-dir.
        if (string.IsNullOrEmpty(stateDir)) PendingReportOffer = Plantoir.Core.Scripting.EndedByItself.JudgeAtLaunch();
        Plantoir.Core.Scripting.ActivityTrail.NoteLaunch();

        // The tools copy's start and finish (#473), for whoever measures the
        // first launch after an update: "tools copy started" and "tools copy
        // finished" bracket the copy, and "MainWindow.Activate called" is when
        // the window appeared. Developer-only, never on the trail (the trail
        // has its own line, written by ToolchainReadiness).
        // A copy that waited for another program's copy of the folder, or
        // gave up waiting (#477), says so here too.
        Plantoir.Core.Models.ToolchainReadiness.Diagnostic = LogDiagnostic;
        Plantoir.Core.Models.ToolchainReadiness.Changed += folder =>
        {
            var state = Plantoir.Core.Models.ToolchainReadiness.StateOf(folder);
            if (state == Plantoir.Core.Models.ToolchainReadiness.State.Copying)
            {
                LogDiagnostic($"tools copy started for '{folder}'");
                return;
            }
            var last = Plantoir.Core.Models.ToolchainReadiness.LastCopyOf(folder);
            LogDiagnostic($"tools copy finished for '{folder}': {state}, {last?.FilesChanged ?? 0} changed, " +
                          $"{last?.FilesFailed ?? 0} failed, {last?.FilesCompared ?? 0} compared, {last?.FilesReadInFull ?? 0} read in full, {(last?.Seconds ?? 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s" +
                          (last?.Problem is { Length: > 0 } problem ? $" ({problem})" : ""));
        };

        // Say on the trail how every scheduled publish since the last launch
        // turned out — the ones that stopped, and the ones that went out.
        //
        // HERE, and not in MainWindow or SectionDetailView, for two separate
        // reasons. The contract asks for a line a teacher gets whether or not
        // they open the section that failed, because that teacher is exactly
        // the one who writes in to say their site did not update; and this runs
        // ONCE per process, where RememberOpenWindows can restore several
        // MainWindows and MainWindow already fires ConsumePending from two
        // places, so a sweep hosted there would run N times a launch.
        //
        // After --state-dir has been applied, so a test run reads its own
        // folder rather than the teacher's. Best-effort and silent: it writes
        // trail lines and shows nothing.
        try { Plantoir.Core.Assist.ScheduledPublishOutcome.NoteFinishedRunsOnTrail(); }
        catch (Exception ex) { LogDiagnostic($"Scheduled-publish trail sweep failed: {ex}"); }

        // ONE watch on the records' folder for the whole app (#218): a run that
        // finishes while Plantoir is open reaches every window at once, and its
        // trail line is written then rather than at the next launch (the sweep
        // is idempotent — each record's line is written once).
        Plantoir.Core.Assist.ScheduledPublishWatcher.RecordsChanged += () =>
        {
            Plantoir.Core.Assist.TaskScheduling.ReadInTheBackground();   // the deploy that ran is no longer to come (#1164)
            try { Plantoir.Core.Assist.ScheduledPublishOutcome.NoteFinishedRunsOnTrail(); } catch { }
        };
        Plantoir.Core.Assist.ScheduledPublishWatcher.Start();

        // A deploy whose time passed and that Windows has not started by itself
        // goes out now (#1179, ruling 257.3). Off the window's thread: it asks
        // Task Scheduler, which can take seconds. Once per launch, and after
        // --state-dir, so a test run finds no job of the teacher's.
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try { Plantoir.Core.Assist.TaskScheduling.StartWhatWasMissed(DateTimeOffset.Now); }
            catch (Exception ex) { LogDiagnostic($"Starting a missed scheduled deploy failed: {ex}"); }
        });

        try
        {
            Settings = AppSettings.Load();
            // One copy for the whole app (#899 Win-32): an Undo's set of a
            // setting is given to AppSettings.Current, so it must be the copy
            // every window shows and saves.
            AppSettings.Current = Settings;
            LogDiagnostic($"Settings loaded. WorkspacePath={Settings.WorkspacePath}, RememberedWindows={Settings.RememberedWindows.Count}");
        }
        catch (Exception ex)
        {
            LogDiagnostic($"Error loading settings: {ex}");
            Settings = new AppSettings();
            AppSettings.Current = Settings;
        }

        // #903: a set-up a quit or a crash cut short is settled first, off this
        // thread, then the doors are asked again. The pane offers nothing until then.
        string pretendSetUps = "";
#if DEBUG
        // #1242: the doors look for an assistant in this folder alone, so a window test can never start one this PC really has.
        string assistantsOnlyIn = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--assistants-only-in-for-tests");
        if (assistantsOnlyIn.Length > 0) Plantoir.Core.Assist.AssistantSearch.LookOnlyInForTests(assistantsOnlyIn);
        // Nothing is downloaded and no program is run: the engine works in this folder of the test's own.
        pretendSetUps = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--assistant-set-ups-pretend-in-for-tests");
        if (pretendSetUps.Length > 0) AssistantSetUps = Services.PretendSetUps.Centre(pretendSetUps, Plantoir.Core.Models.SetUp.AssistantSetUpTrail.Note);
#endif
        if (pretendSetUps.Length == 0)
            AssistantSetUps = new Plantoir.Core.Models.SetUp.AssistantSetUpCentre(
                Plantoir.Core.Models.SetUp.SetUpPlaces.Live, new Plantoir.Core.Models.SetUp.LiveSetUpWorld(),
                Plantoir.Core.Models.SetUp.AssistantSetUp.DoorFindsIt, Plantoir.Core.Models.SetUp.AssistantSetUpCentre.OpenSignInWindow,
                Plantoir.Core.Models.SetUp.AssistantSetUpTrail.Note, settleIsPending: true);
        _ = SettleSetUpsCutShortAsync();

        // A token known not to work is remembered across a quit (ruling 209),
        // so Deploy is grey from the first window. Written on this thread only.
        var settingsThread = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        DeployTokenStates.Shared.RememberIn(new KeptTokenStates(() => Settings, write =>
        {
            if (settingsThread.HasThreadAccess) write();
            else settingsThread.TryEnqueue(() => write());
        }));
        AppSettings.CloudflareAccountIdStored += DeployTokenStates.Shared.AccountIdChanged;

        // #1233: what the website check opens pages with, and asks the internet with.
        var reaching = new WebsiteCheckReachingOverHttps();
        WebsiteChecks.Shared.Tools = new WebsiteCheckRun.Tools(new Views.WebsiteCheckBrowser(
            Views.PreviewBrowserEnvironment.GetAsync, Views.PreviewBrowserEnvironment.ApplyViewSettings,
            WebsiteCheckScripts.ReadFrom(System.IO.Path.Combine(AppContext.BaseDirectory, WebsiteCheckScripts.FolderName)), reaching), reaching);

        Settings.FrontmostWorkingFolder = FrontmostWorkingFolder;
        BackupSpaceNews.Listen(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());

        // `app updated` (#337): the first launch of a new version, whoever
        // installed it. "By its own updater" when the installer left its
        // marker for THIS version (#428 item 1); the marker is read and
        // removed at every launch, so it can never speak for a later one.
        try
        {
            // One spelling, "1.4.3", the feed's (#465); a stored "1.4 (3)" is read in either.
            var runningVersion = (System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly).GetName().Version ?? new Version(0, 0);
            string running = Plantoir.Core.Assist.AppUpdates.Spell(runningVersion);
            bool byItself = Plantoir.Core.Assist.AppUpdates.ConsumeUpdatedByItselfMarker(AppDataRoot.Current, runningVersion);
            if (Plantoir.Core.Assist.AppUpdates.AppUpdatedLine(Settings.LastLaunchedVersion, running, byItsOwnUpdater: byItself) is { } line)
                Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.AppUpdated, line);
            Settings.NoteThisLaunch(running);
        }
        catch (Exception ex) { LogDiagnostic($"app updated: {ex.Message}"); }

        // The installer refused the update (#700): its marker in the state
        // folder says why and which version waited, whether or not it reopened
        // us (an at-quit refusal does not). Without one, ruling 12's argument.
        try
        {
            var runningNow = (System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly).GetName().Version ?? new Version(0, 0);
            string? notInstalled = Plantoir.Core.Assist.AppUpdates.ConsumeNotInstalledMarker(AppDataRoot.Current, runningNow, DateTime.UtcNow)
                                   ?? Plantoir.Core.Assist.AppUpdates.NotInstalledLine(Environment.GetCommandLineArgs());
            if (notInstalled is not null)
                Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.UpdateHeldWhileWorkIsUnderWay, notInstalled);
        }
        catch (Exception ex) { LogDiagnostic($"update not installed: {ex.Message}"); }

#if DEBUG
        const bool developmentBuild = true;
#else
        const bool developmentBuild = false;
#endif
        // #632: a DEBUG build has no updater, so a UI test that must drive the
        // daily check's offer names its own feed and key here. Compiled out of
        // a Release build: no argument can point a teacher's copy elsewhere.
        string testFeed = "", testKey = "", testFirstLook = "";
#if DEBUG
        testFeed = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--update-feed-for-tests");
        testKey = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--update-key-for-tests");
        testFirstLook = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--update-first-look-for-tests");
        // #899 W8c-2b: Get Ready's Go stops part way, so a UI test can drive its three buttons (#1068).
        if (Environment.GetCommandLineArgs().Contains("--start-of-year-stops-part-way-for-tests")
            || (args.Arguments ?? "").Contains("--start-of-year-stops-part-way-for-tests", StringComparison.Ordinal))
            Views.StartOfYearDialog.StopsPartWayForUiTests = true;
        // #1068, 224-B: a change from the menus stops part way in the window's own server, until a button of the dialog is pressed.
        string stopsUntil = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--menu-change-stops-part-way-for-tests");
        if (stopsUntil.Length > 0)
        {
            Environment.SetEnvironmentVariable(Plantoir.Core.Assist.AssistWorkspace.StopsPartWayVariable, stopsUntil);
            Plantoir.Core.Assist.ChangesLeftPartWay.AButtonIsPressedForTests = () => System.IO.File.WriteAllText(stopsUntil, "");
        }
        // #1070: the change of a course's Curriculum connections stops part way, until a button is pressed.
        if (Environment.GetCommandLineArgs().Contains("--connections-change-stops-part-way-for-tests")
            || (args.Arguments ?? "").Contains("--connections-change-stops-part-way-for-tests", StringComparison.Ordinal))
            Plantoir.Core.Assist.AssistWorkspace.AWholeCoursesChangeStopsPartWayForUiTests();
        // #912 C: Get Ready's Go holds once marked, before it changes anything, until this file exists.
        string goRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--start-of-year-go-holds-for-tests");
        if (goRelease.Length > 0) Plantoir.Core.Models.StartOfYearGoing.HoldsForTestsUntil = goRelease;
        // #1079: the links checklist's Publish holds, its wheel turning, before anything is saved or changed, until this file exists.
        string linksCopyRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--links-checklist-copy-holds-for-tests");
        if (linksCopyRelease.Length > 0) Views.LinksChecklistDialog.CopyHoldsForTestsUntil = linksCopyRelease;
        // #1064: Copy a Page's copy holds, before anything is saved or written, until this file exists.
        string pageCopyRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--copy-a-page-holds-for-tests");
        if (pageCopyRelease.Length > 0) Views.CopyAPageDialog.CopyHoldsForTestsUntil = pageCopyRelease;
        // #886: a section command's plan or change holds, its wheel turning, before it is asked for, until this file exists.
        string commandRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--section-command-holds-for-tests");
        if (commandRelease.Length > 0) Views.SectionVerbDialog.HoldsForTestsUntil = commandRelease;
        // #1064: Class Dates' Google Sheet answers with this file's lines once it exists, and Google is never asked.
        string sheetAnswer = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--class-dates-sheet-answers-from-for-tests");
        if (sheetAnswer.Length > 0) Views.SectionScheduleDialog.SheetAnswersFromForTests = sheetAnswer;
        // #873 R3w: every Show in File Explorer and Open Folder is written to this file, never to File Explorer.
        string fileExplorerRecords = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--file-explorer-records-to-for-tests");
        if (fileExplorerRecords.Length > 0) Views.FolderActions.RecordsForTests = fileExplorerRecords;
        // #899 W8b-19a4a: every Rename folder holds after its claim, before its plan, until this file exists.
        string renameRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--rename-folder-holds-its-plan-for-tests");
        if (renameRelease.Length > 0) Plantoir.Core.Models.SpecialFolderRenamer.HoldsItsPlanForTestsUntil = renameRelease;
        // #899 Win-27: every Rename Course holds on its worker after its claim, before its plan, until this file exists.
        string courseRenameRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--rename-course-holds-its-plan-for-tests");
        if (courseRenameRelease.Length > 0) Plantoir.Core.Models.CourseRenamer.HoldsItsPlanForTestsUntil = courseRenameRelease;
        // #899 W8b-20b2: every Rename folder holds once its swap has begun, before the door's swap, until this file exists.
        string swapRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--rename-folder-holds-its-swap-for-tests");
        if (swapRelease.Length > 0) Plantoir.Core.Models.SpecialFolderRenamer.HoldsItsSwapForTestsUntil = swapRelease;
        // 873-9d1: every whole-course restore's archive holds, once written, until this file exists.
        string archiveRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--whole-course-restore-holds-its-archive-for-tests");
        if (archiveRelease.Length > 0) Plantoir.Core.Models.CourseRestorer.HoldTheArchiveForTestsUntil(archiveRelease);
        // #1076: every Preview holds once its lease is taken, until this file exists, then ends.
        string previewRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--preview-holds-its-lease-for-tests");
        if (previewRelease.Length > 0) Views.SectionDetailView.PreviewHoldsItsLeaseForTestsUntil = previewRelease;
        // #770: the disk's answer about the working folder holds until this file exists.
        string diskRelease = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--folder-check-holds-for-tests");
        if (diskRelease.Length > 0) MainWindow.TheDisksAnswerHoldsForTestsUntil = diskRelease;
        // #723: an old website's deleting is answered by this file, and Cloudflare is never asked.
        string oldWebsiteAnswers = ArgumentAfter(Environment.GetCommandLineArgs(), args.Arguments ?? "", "--old-websites-answer-from-for-tests");
        if (oldWebsiteAnswers.Length > 0) Views.DeleteAnOldWebsiteDialog.AnswersFromForTests = oldWebsiteAnswers;
#endif
        bool feedForTests = testFeed.Length > 0 && testKey.Length > 0;
        if (feedForTests) LogDiagnostic($"update feed for tests: {testFeed}");
        if (Plantoir.Core.Assist.AppUpdates.FeedFor(developmentBuild) is not null || feedForTests)
        {
            Updater = new Plantoir.Core.Assist.AppUpdater(
                feedForTests ? testFeed : Plantoir.Core.Assist.AppUpdates.ConfiguredFeed,
                feedForTests ? testKey : Plantoir.Core.Assist.AppUpdates.PublicKey,
                new Services.UpdatePrompts(), Services.UpdatePrompts.Snapshot,
                Plantoir.Core.Assist.MachineWork.RunningAssistantServers,
                Plantoir.Core.Assist.AppUpdates.Spell(
                    (System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly).GetName().Version ?? new Version(0, 0)),
                feedForTests || Plantoir.Core.Assist.AppUpdates.IsPerUserInstall(AppContext.BaseDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
                Settings.SkippedUpdateVersion,
                skipped => { Settings.SkippedUpdateVersion = skipped; try { Settings.Save(); } catch { } },
                _ => QuitConfirmation.WhatIsUnderWay(CourseActivity.UnderWay()));
            Updater.RememberingDailyChecksIn(
                () => Settings.LastUpdateCheckUtc,
                when => { Settings.LastUpdateCheckUtc = when; try { Settings.Save(); } catch { } });
            Updater.Diagnostic = LogDiagnostic;
            // #700: setup's own log beside the trail (two kept), and a
            // redirected state folder for its markers.
            Updater.InstallerLog = () => Plantoir.Core.Assist.AppUpdates.NextInstallerLog(
                Plantoir.Core.Scripting.ActivityTrail.CurrentLogDirectory, DateTime.UtcNow);
            if (AppDataRoot.IsRedirected) Updater.InstallerStateFolder = AppDataRoot.Current;
            if (int.TryParse(testFirstLook, out int firstLookSeconds) && firstLookSeconds > 0)
                Updater.FirstLook = TimeSpan.FromSeconds(firstLookSeconds);
            // Started below, once the first window is up (#465) - not here.
        }

        // Name every builds folder this app can name, then sweep the ones
        // whose working folder is gone. Once per process, here, never per
        // window. Both are best-effort and silent: a teacher cannot see
        // either, so neither leaves a trail line.
        try
        {
            var known = new List<string>();
            if (Settings.WorkspacePath is { } open) known.Add(open);
            foreach (var rememberedWindow in Settings.RememberedWindows) known.Add(rememberedWindow.Path);
            BuildOutputLocation.AdoptWorkingFolderMarkers(known);
            var swept = BuildOutputLocation.DiscardBuildsForMissingWorkingFolders();
            if (swept.Count > 0) LogDiagnostic($"Swept {swept.Count} builds folder(s) whose working folder is gone");
        }
        catch (Exception ex) { LogDiagnostic($"builds sweep: {ex.Message}"); }

        // #735 (mac #683): toolchain indexes unused for ninety days, and
        // leftover temporary ones, once a launch and off the UI thread. Never,
        // by age, the index of a folder the settings still name: before 1.9.3
        // an index's time was its last CHANGE, not its last use. Silent like
        // the sweep above: a teacher cannot see a cache being pruned.
        string indexFolder = ToolchainMirror.IndexFolder;
        string settingsPath = AppSettings.DefaultPath;
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var keep = ToolchainMirror.IndexIdsToKeep(settingsPath);
                if (keep is null) LogDiagnostic("The settings could not be read, so no mirror index is removed for its age this launch");
                int pruned = ToolchainMirror.PruneIndexes(indexFolder, DateTime.UtcNow, keep);
                if (pruned > 0) LogDiagnostic($"Pruned {pruned} mirror index file(s) unused for 90 days or left over");
            }
            catch (Exception ex) { LogDiagnostic($"index prune: {ex.Message}"); }
        });

        // #823: a zip opened for Import Courses for Reference… that a quit or a
        // crash left in the temporary folder, whole course and all.
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                int removed = ReferenceZipSource.SweepLeftovers();
                if (removed > 0) LogDiagnostic($"Removed {removed} opened zip folder(s) an import left behind");
            }
            catch (Exception ex) { LogDiagnostic($"opened zip sweep: {ex.Message}"); }
        });

        string rawArgs = args.Arguments ?? "";
        string[] cmdArgs = Environment.GetCommandLineArgs();

        // The pictures on plantoir.app (#380): one scene staged in a REAL
        // window and held open, for website/shots/app_scenes_windows.py to
        // photograph whole and then end. Replaces --capture-marketing-shots
        // (content rendered with no window round it) and --hero-window (now
        // the scene called "hero"). Read from the parsed arguments only: the
        // capture script starts the app with a plain argument list.
        Plantoir.Core.Models.MarketingScene? scene = null;
        try { scene = Plantoir.Core.Models.MarketingScene.Parse(cmdArgs); }
        catch (ArgumentException problem) { MarketingShotCapturer.Log(problem.Message); Exit(); return; }
        if (scene is not null)
        {
            _ = MarketingShotCapturer.StageAsync(scene);
            return;
        }

        // The scheduled-publish toast (#324): a click while Plantoir runs
        // arrives on a background thread and is carried to this one; a click
        // that STARTED Plantoir is routed once its windows are open. Before the
        // Licence Agreement step: Windows waits only so long for the program a
        // click started to say it is there, and a teacher may read for longer.
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _uiThread = dispatcher;
        Services.ScheduledPublishNotifier.Register(argument =>
            dispatcher.TryEnqueue(() => RouteAToastsClick(argument)));
        if (Services.ScheduledPublishNotifier.LaunchedFromAToast() is { } launchedBy) _clickWaitingForWindows = launchedBy;

        // #1018: a teacher who has not agreed to the Licence Agreement, in the
        // installer or here, answers it before anything is opened: before
        // Undo's recovery below, which may put a folder's files right. A
        // deploy set for later never gets this far (Program.Main), so it never
        // waits for the answer; nor does a marketing scene (above).
        if (LicenceAgreement.MustAsk(LicenceAgreement.Opening.Window, LicenceAgreement.HasAgreed(AppDataRoot.Current)))
        {
            LogDiagnostic("Asking the teacher to agree to the Licence Agreement");
            Views.LicenceAgreementWindow.Ask(agreed: OpenPlantoir, closedWithoutAgreeing: QuitTime);
            return;
        }
        OpenPlantoir();
    }

    /// <summary>A click on a deploy's notification that came before any window was open (UI thread only).</summary>
    private static string? _clickWaitingForWindows;
    private static bool _windowsAreOpen;

    /// <summary>On the UI thread: shows the section of the notification clicked, or keeps the click until the windows are open.</summary>
    private static void RouteAToastsClick(string? argument)
    {
        if (_windowsAreOpen) Services.ScheduledPublishNotifier.Route(argument);
        else _clickWaitingForWindows = argument;
    }

    /// <summary>The rest of a launch, once the teacher has agreed (#1018): Undo's recovery, then the windows.</summary>
    private static void OpenPlantoir()
    {
        // Undo's list (#899 W4): recovery at launch, on a thread of its own so
        // the window never waits on the list's lock. Once per process, here,
        // after --state-dir is applied and after the marketing scenes (which
        // stage a window and must never open the list); a deploy set for later
        // never gets this far (Program.Main), so it runs no recovery here, but
        // it does open the list to record its step (#1071 D6a2). With
        // the switch off it only records what it finds; it never stops, slows
        // or changes the launch, and says only in the startup log.
        Plantoir.Core.Undo.UndoAtLaunch.UseTheAppsWebsiteHost(LogDiagnostic);
        _ = Plantoir.Core.Undo.UndoAtLaunch.Recover(LogDiagnostic);

        // Windows has no system restoration: the remembered list is the
        // mechanism. Replay it when the preference asks; otherwise one
        // window, which shows the picker when no folder is remembered.
        // The rule is LastWorkingFolder.FoldersToOpen (#320): the remembered
        // windows when they come back, otherwise ONE window on the last
        // working folder — kept even when it cannot be reached, so the window
        // can say which folder and why.
        var remembered = Settings.RestoreWindowsOnLaunch ? Settings.RememberedWindows.ToList()
                                                         : new List<RememberedWindow>();
        var folders = LastWorkingFolder.FoldersToOpen(
            Settings.RestoreWindowsOnLaunch, remembered.Select(entry => entry.Path).ToList(), Settings.WorkspacePath);

        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        // #889 (the mac's #850): a deployed folder shown in the browser. Its
        // ports are remembered in the settings, written on this thread only;
        // its trail lines come from the registry's Happened event (counts
        // only, never a path or an address), whatever thread raised it.
        Plantoir.Core.Models.DeployedFolderShows.Diagnostic = LogDiagnostic;
        Plantoir.Core.Undo.UndoReach.Diagnostic = LogDiagnostic;   // #949 E8: Round 30's line for a folder not reached
        Plantoir.Core.Models.DeployedFolderShows.Shared.RememberPortsIn(Settings, action => dispatcher.TryEnqueue(() => action()));
        Plantoir.Core.Models.DeployedFolderShows.Shared.Happened += happening =>
            Plantoir.Core.Scripting.ActivityTrail.Note(happening switch
            {
                Plantoir.Core.Models.DeployedFolderHappening.Opened => Plantoir.Core.Scripting.ActivityTrail.Event.DeployedFolderOpenedInTheWebBrowser,
                Plantoir.Core.Models.DeployedFolderHappening.Stopped => Plantoir.Core.Scripting.ActivityTrail.Event.DeployedFolderNoLongerShown,
                _ => Plantoir.Core.Scripting.ActivityTrail.Event.DeployedFolderCouldNotBeOpened,
            }, happening.TrailLine, happening.CourseCode, happening.SectionNumber);
        if (remembered.Count == 0)
            OpenWindow(folders[0], null);
        else
            foreach (var entry in remembered)
                OpenWindow(entry.Path, entry);

        // The daily update check starts HERE, once a window exists (#465).
        // OpenWindow is synchronous, and the first launch after an update
        // used to spend about two minutes inside it copying the bundled tools
        // into the working folder (measured, i5-8365U); a check started in the
        // block above fired at one minute, found no window to show its offer
        // in, and wrote "not now" for an offer nobody saw. Since #473 that copy
        // runs in the background after the window appears, but the order
        // stays: a window first, then the check. Here, and not inside
        // OpenWindow: the marketing captures open windows through OpenWindow
        // and must never check. The scheduled run (Program.Main) and
        // plantoir-mcp never construct an updater at all.
        Updater?.Start();

        _windowsAreOpen = true;
        if (_clickWaitingForWindows is { } click)
        {
            _clickWaitingForWindows = null;
            dispatcher.TryEnqueue(() => Services.ScheduledPublishNotifier.Route(click));
        }
    }

    /// <summary>
    /// The value following a command-line flag. Windows hands the same
    /// arguments over twice -- once parsed in <c>Environment.GetCommandLineArgs</c>
    /// and once as one raw string on <c>LaunchActivatedEventArgs</c> -- and
    /// which one carries them depends on how the app was started, so both are
    /// searched.
    /// </summary>
    private static string ArgumentAfter(string[] cmdArgs, string rawArgs, string flag)
    {
        int index = Array.IndexOf(cmdArgs, flag);
        if (index >= 0 && index + 1 < cmdArgs.Length) return cmdArgs[index + 1].Trim('"');

        if (!rawArgs.Contains(flag)) return "";
        string[] parts = rawArgs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        index = Array.IndexOf(parts, flag);
        if (index >= 0 && index + 1 < parts.Length) return parts[index + 1].Trim('"');
        return "";
    }

    public static MainWindow OpenWindow(string? folderPath, RememberedWindow? frame)
    {
        LogDiagnostic($"App.OpenWindow for folderPath='{folderPath}'");
        try
        {
            var window = new MainWindow(folderPath, frame);
            _windows.Add(window);
            window.Closed += (_, _) =>
            {
                LogDiagnostic($"MainWindow.Closed. Remaining windows count={_windows.Count - 1}");
                _windows.Remove(window);
                // A mid-session close updates the remembered list; the LAST
                // close reads as quitting and must NOT shrink it — the list
                // keeps the configuration from before the exit began, which is
                // what relaunch should bring back.
                if (_windows.Count == 0) QuitTime();
                else RememberOpenWindows();
            };
            LogDiagnostic("App.OpenWindow: calling window.Activate()");
            window.Activate();
            LogDiagnostic($"MainWindow.Activate called. Total windows={_windows.Count}");
            RememberOpenWindows();
            return window;
        }
        catch (Exception ex)
        {
            LogDiagnostic($"CRITICAL EXCEPTION in OpenWindow: {ex}");
            throw;
        }
    }


    /// <summary>
    /// An open main window showing this working folder, or null. For the
    /// assistant, whose own main window may have been closed under it: the
    /// build then goes to another window on the same folder rather than to
    /// a second one opened beside it.
    /// </summary>
    public static MainWindow? WindowFor(string folderPath)
    {
        foreach (var window in _windows)
        {
            if (window.IsClosed || window.Workspace.WorkspacePath is not { } open) continue;
            try
            {
                // The app's single comparison (#162), so this answers the same
                // way as every other "is that the same folder?" in the app.
                if (WorkingFolder.IsTheSame(open, folderPath)) return window;
            }
            catch (Exception) { /* a malformed stored path is "no window", not a crash in the tool loop */ }
        }
        return null;
    }

    /// <summary>A synced-folder note answered in one window leaves every other window showing that folder.</summary>
    public static void HideSyncNoticesFor(string path, MainWindow? except)
    {
        foreach (var window in _windows)
            if (!ReferenceEquals(window, except) && !window.IsClosed) window.HideSyncNoticeFor(path);
    }

    /// <summary>Ctrl+N: inherit the key window's folder; alone → the picker.</summary>
    public static MainWindow OpenNewWindow()
    {
        var window = OpenWindow(null, null);
        window.Workspace.AdoptFolderForNewWindow();
        window.ShowSyncNoticeIfNeeded();
        return window;
    }

    /// <summary>
    /// The teacher's quit has gone ahead (#928 items 6 and 7): see
    /// <see cref="Plantoir.Core.Models.QuitGoingAhead"/>, which the closing
    /// handler sets and clears through one pass per close.
    /// </summary>
    public static bool QuitHasGoneAhead => Plantoir.Core.Models.QuitGoingAhead.Shared.HasGoneAhead;

    /// <summary>Whether closing this window quits the app: it is the last one still open (#231).</summary>
    public static bool ClosingThisQuits(MainWindow window) =>
        _windows.Where(open => !open.IsClosed).All(open => ReferenceEquals(open, window));

    /// <summary>Recorded while the windows still exist — a list rewritten as they close shrinks to nothing.</summary>
    public static void RememberOpenWindows()
    {
        Settings.RememberedWindows = _windows
            .Where(w => w.Workspace.WorkspacePath is not null)
            .Select(w => w.RememberedEntry())
            .Where(e => e is not null)
            .Select(e => e!)
            .ToList();
        Settings.Save();
    }

    /// <summary>The update engine's exit: the installer is already started.</summary>
    /// <remarks>
    /// #632: carried to the UI thread when it is called from anywhere else.
    /// It runs on the thread that started the check (observed; the likely
    /// mechanism is the download's async continuation resuming on its
    /// caller's context): the daily check starts on a timer thread, and there
    /// <c>Current.Exit()</c> returns having done nothing — measured:
    /// "QuitForUpdate on thread 5, UI thread: no", then "Current.Exit
    /// returned", and the old window stayed up while the installer met it and
    /// gave up. On the UI thread (Check for Updates…) the call is the same
    /// direct one it always was.
    /// </remarks>
    public static void QuitForUpdate()
    {
        _installerStarted = true;   // stays true if the quit below never happens; the installer has started either way
        bool onUiThread = _uiThread is null || _uiThread.HasThreadAccess;
        LogDiagnostic($"QuitForUpdate on thread {Environment.CurrentManagedThreadId}, UI thread: {(onUiThread ? "yes" : "no, so the quit is handed to it")}");
        if (onUiThread) QuitTime();
        else if (!_uiThread!.TryEnqueue(QuitTime)) LogDiagnostic("QuitForUpdate: the UI thread would not take the quit");
    }

    /// <summary>
    /// Finishes what is being typed in every window's Course Settings and in
    /// the Settings window (an Account ID), and
    /// returns once every write has ended (#986 c): the quit an update asks
    /// for raises no window's Closing, where a close does the same. A write
    /// that fails has ended too. Callable on any thread; the fields are read
    /// on the windows' own.
    /// </summary>
    public static async Task FinishWhatIsTypedInEveryWindow()
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void finish()
        {
            foreach (MainWindow window in OpenWindows)
            {
                try { window.FinishWhatIsTypedInCourseSettings(); }
                catch (Exception ex) { LogDiagnostic($"finishing what is typed before an update: {ex.Message}"); }
            }
            // The Settings window's own change, as a close commits it.
            Views.SettingsWindow.CommitWhatIsTyped();
            finished.SetResult();
        }
        if (_uiThread is null || _uiThread.HasThreadAccess) finish();
        else if (!_uiThread.TryEnqueue(finish))
        {
            LogDiagnostic("FinishWhatIsTypedInEveryWindow: the UI thread would not take it");
            finished.SetResult();
        }
        await finished.Task;
        await Settings.WhenTheChangesInHandEnd();
        await SettingsAutosave.WhenEveryWriteEnds();
    }

    private static async Task SettleSetUpsCutShortAsync()
    {
        try
        {
            await AssistantSetUps.SettleAsync().ConfigureAwait(false);
            Plantoir.Core.Assist.OutsideAssistantPresence.Refresh();
        }
        catch (Exception ex) { LogDiagnostic($"settling an assistant's set-up: {ex.Message}"); }
    }

    /// <summary>The UI thread's queue, kept by OnLaunched: the quit an update asks for is carried to it (#632).</summary>
    private static Microsoft.UI.Dispatching.DispatcherQueue? _uiThread;

    private static bool _installerStarted;

    private static void QuitTime()
    {
        LogDiagnostic("QuitTime called");
        // First: Exit below may end the process without raising the Settings
        // window's Closed, and a changed Account ID would never reach the trail.
        Views.SettingsWindow.NoteBeforeQuit();
        // atQuit (#337): never refuses; a prepared update is set aside when
        // work is under way, or installed as Plantoir quits without reopening.
        try
        {
            if (!_installerStarted && Updater is { } updater)
            {
                // The same gate as the install (ruling 7), not only this app's own work.
                if (updater.AtQuitGated() is { } install)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(install.Path, install.Arguments) { UseShellExecute = false });
            }
        }
        catch (Exception ex) { LogDiagnostic($"update at quit: {ex.Message}"); }
        // The trail's last line from this process (#565): why it closed, with
        // the pid of its "Plantoir opened". Once — WM_ENDSESSION may already
        // have written it — and only after the opened line.
        try { Plantoir.Core.Scripting.ActivityTrail.NoteClosed(Services.SessionEnding.ClosingReason(_installerStarted)); }
        catch (Exception ex) { LogDiagnostic($"closing line: {ex.Message}"); }
        WorkspaceViewModel.IsTerminating = true;
        // #903: a set-up under way ends before Plantoir does, and the next
        // opening finishes it or takes it away, as the quit question said.
        try { AssistantSetUps.StopEverySetUp(); }
        catch (Exception ex) { LogDiagnostic($"assistants' set-ups at quit: {ex.Message}"); }
        // #889: every deployed folder shown stops with Plantoir, never asked
        // about (quittingWhileWorkIsUnderWay: nothing is built or written).
        try { Plantoir.Core.Models.DeployedFolderShows.Shared.StopEverything(); }
        catch (Exception ex) { LogDiagnostic($"deployed folders at quit: {ex.Message}"); }
        FolderContainers.ReleaseEverythingAtQuit(
            Settings.RememberedWindows.Select(w => w.Path).Distinct().ToList());
        LogDiagnostic("QuitTime: calling Current.Exit");
        Current.Exit();
        LogDiagnostic("Current.Exit returned");
    }
}

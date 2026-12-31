using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// A conversation about one section, in a window of its own.
///
/// Its own window rather than a pane, because of what the teacher needs to be
/// doing while it runs: looking at the preview of the very section being
/// changed. A pane inside the main window would put the conversation and the
/// thing it is about in competition for the same screen.
///
/// The safety story is not implemented here — it is inherited. The window
/// drives <see cref="AssistAgent"/>, which drives the same
/// <c>plantoir-mcp</c> that Claude Code drives, so the plan-before-write rule,
/// the backups, the refusals and the course lock are the tools' behaviour and
/// not a second copy of it. What this window owns is the last step: showing
/// the teacher what is about to happen and waiting to be told yes.
/// </summary>
public sealed partial class AssistWindow : Window
{
    private readonly string _folder;
    private readonly Course _course;
    private readonly int _section;
    private readonly MainWindow? _main;

    private readonly LocalModel _model = new();
    private McpClient? _tools;
    private AssistAgent? _agent;
    private readonly CancellationTokenSource _closing = new();
    private AssistPromptHistory _history;
    private string? _lastRecalled;

    // ---- What the engine itself has said, sampled onto the trail ---------
    private long _engineLogMark;
    private int _engineLinesRecorded;
    private Task? _engineWatch;
    private string HistoryKey => $"AssistPromptHistory-{_course.Code}-{_section}";

    public AssistWindow(string workspacePath, Course course, int section, MainWindow? main = null)
    {
        InitializeComponent();
        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch { }
        WindowTheme.Apply(this);   // the title bar follows dark/light mode
        _folder = workspacePath;
        _course = course;
        _section = section;
        _main = main;

        string? stored = null;
        if (App.Settings.AssistPromptHistories.TryGetValue(HistoryKey, out var s))
        {
            stored = s;
        }
        _history = AssistPromptHistory.Read(stored);

        Input.TextChanged += Input_TextChanged;

        Title = $"Revise {course.Code} Section {section}";
        Heading.Text = $"Revising {course.Code} Section {section}";
        Subheading.Text = "Ask for a change in plain words. Every change is backed up and can be undone, " +
                          "and nothing reaches students until the section deploys — which always waits for your OK.";

        RestorePlacement();
        // Sampled while the window is alive: reading AppWindow inside its own
        // Closed handler is the one thing the rest of this app avoids
        // (App.OpenWindow drops a closing window before remembering the rest).
        AppWindow.Changed += (sender, args) => { if (args.DidPositionChange) _lastPosition = sender.Position; };
        Closed += (_, _) => { RememberPlacement(); _backupHold?.Dispose(); Shutdown(); };

        // #899 W8b-19b2: Restore Section N… waits for a Rename folder of the
        // course, in any window (the mac's waitsForARename). Static, so let go
        // on close.
        CourseActivity.FolderRenameChanged += OnFolderRenameChanged;
        Closed += (_, _) => CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;

        // Started on Loaded, not here: the download offer is a ContentDialog,
        // and a dialog needs a XamlRoot, which does not exist until the
        // window's content has actually been loaded. Raised once.
        Root.Loaded += OnceLoaded;
    }

    /// <summary>
    /// #949 E5: Edit ▸ Undo or Redo on this window's folder, through the
    /// window on it. This turn's own hold is let go while it runs: the
    /// window's assistant is idle for its own Undo (Round 22 number 3), so a
    /// step on its own section is not greyed by the turn that asked for it.
    /// </summary>
    private async Task<AssistEditUndoAnswer> EditUndoFromThisWindow(bool backward)
    {
        if (MainWindowForBuilds() is not { } main)
            return new AssistEditUndoAnswer(backward ? AssistWording.NothingToUndoInThisWorkingFolder : AssistWording.NothingToRedoInThisWorkingFolder, false);
        AssistActivity.ReportWork(_folder, _course.Code, _section, working: false);
        try
        {
            return await main.UndoFromTheAssistantWindow(backward, _folder, _course.Code);
        }
        finally
        {
            AssistActivity.ReportWork(_folder, _course.Code, _section, working: true);
        }
    }

    /// <summary>
    /// A window already showing THIS section's folder, or null.
    ///
    /// <para><c>_main</c> only counts while it still shows <c>_folder</c>.
    /// Nothing closes an assistant window when the main window is pointed at
    /// another working folder, so it can outlive the folder it was opened
    /// beside — and a hand-back into a window showing something else presses
    /// buttons about a course that folder has never had (#162).</para>
    /// </summary>
    private MainWindow? MainWindowShowingThisSection()
    {
        if (_main is { IsClosed: false } main && App.WindowFor(_folder) == main) return main;
        return App.WindowFor(_folder);
    }

    /// <summary>
    /// The in-app assistant's deploy meets the question about classes dated
    /// after the next class (#475) in the section's window. Nothing flagged:
    /// nothing to ask, and no window is brought forward for it. No window that
    /// can show the section: the deploy is held back, the classes named.
    /// </summary>
    private async Task<LaterClassesAtADeploy> AskAboutClassesDatedLaterInTheWindow()
    {
        var course = Workspace.DiscoverCourses(_folder)
            .FirstOrDefault(found => found.Code.Equals(_course.Code, StringComparison.OrdinalIgnoreCase)) ?? _course;
        var flagged = ClassesDatedLater.FlaggedIn(course, _section, DateOnly.FromDateTime(DateTime.Now));
        // A first deploy's website address is asked for in the same place (#1019).
        bool asksForAnAddress = WebsiteAddressAtDeploy.For(_folder, course, _section) is not null;
        if (flagged.Count == 0 && !asksForAnAddress) return LaterClassesAnswer.NothingToAsk;
        if (MainWindowForBuilds() is { } main &&
            await main.AskAboutClassesDatedLaterFor(_folder, _course.Code, _section) is { } answer)
            return answer;
        // Only the address, and no window yet: the deploy asks for it in the window it finds.
        if (flagged.Count == 0) return LaterClassesAnswer.NothingToAsk;
        ActivityTrail.Note(ActivityTrail.Event.LaterClassesHeldADeployBack,
            ClassesDatedLater.HeldBackLine(flagged.Count, course.Configuration.ClassNoun), _course.Code, _section);
        return new LaterClassesAtADeploy(LaterClassesAnswer.NoWindow, flagged.Select(page => page.Title).ToList());
    }

    /// <summary>
    /// Where a build or a deploy this conversation asked for is carried out —
    /// a window on this section's own folder, opened if there is none.
    ///
    /// <para>The main window a build or deploy should run in. The one this window
    /// was opened from, while it is still open; otherwise another window on
    /// the same working folder; otherwise a NEW one, opened here so that a
    /// teacher who closed the main window and kept revising still sees the
    /// build they approved (mac row 300's case). The fresh window is used by
    /// IDENTITY — the object just returned — never looked up by the folder
    /// it will end up showing, which is the trap row 300 records. Must be
    /// called on the UI thread, which every caller here is.</para>
    /// </summary>
    private MainWindow? MainWindowForBuilds()
    {
        if (MainWindowShowingThisSection() is { } showing) return showing;
        try { return App.OpenWindow(_folder, null); }
        catch (Exception ex) { App.LogDiagnostic($"AssistWindow could not open a main window: {ex}"); return null; }
    }

    // ---- Where this window sits -------------------------------------------

    private string PlacementKey => AppSettings.AssistWindowKey(_folder, _course.Code, _section);
    private Windows.Graphics.PointInt32? _lastPosition;

    /// <summary>
    /// Put the window where this SECTION's assistant was last left —
    /// placement only, the size is the window's own — and only if that point
    /// is still on a display. A remembered monitor that is gone would put
    /// the window where a teacher cannot find it, so the point is checked
    /// against the displays that exist now and the default placement wins
    /// otherwise (the clamp MainWindow applies to its own frame).
    /// </summary>
    private void RestorePlacement()
    {
        try
        {
            if (!App.Settings.AssistWindowPlacements.TryGetValue(PlacementKey, out var placement)) return;
            var point = new Windows.Graphics.PointInt32((int)placement.X, (int)placement.Y);
            var display = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(point, Microsoft.UI.Windowing.DisplayAreaFallback.None);
            if (display is null) return;
            var area = display.WorkArea;
            // Some of the title bar must be inside the work area, or there is nothing to grab.
            if (point.X > area.X + area.Width - 120 || point.Y > area.Y + area.Height - 60) return;
            AppWindow.Move(point);
            _lastPosition = point;
        }
        catch (Exception ex) { App.LogDiagnostic($"AssistWindow placement not restored: {ex.Message}"); }
    }

    private void RememberPlacement()
    {
        try
        {
            if (_lastPosition is not { } position) return;     // never moved, nothing new to remember
            App.Settings.AssistWindowPlacements[PlacementKey] = new RememberedPlacement(position.X, position.Y);
            App.Settings.Save();
        }
        catch (Exception ex) { App.LogDiagnostic($"AssistWindow placement not remembered: {ex.Message}"); }
    }

    // ---- The way back for the whole conversation ---------------------------

    /// <summary>
    /// The copy saved before this conversation's first change, learned from
    /// the tools' answers. Null while the conversation has only read — and a
    /// conversation that only PUBLISHED counts as changed, because the tools
    /// save the copy before a publish too and publishing state is part of
    /// what a restore puts back.
    /// </summary>
    private string? _conversationBackupPath;
    private IDisposable? _backupHold;

    private void ShowRestoreBanner()
    {
        if (_conversationBackupPath is null) return;
        RestoreBannerTitle.Text = AssistSectionRestore.BannerTitle(_section);
        RestoreBannerDetail.Text = AssistSectionRestore.BannerDetail();
        RestoreSectionButton.Content = AssistSectionRestore.ButtonTitle(_section);
        RefreshRestoreButton();
        RestoreBanner.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Disabled while a Rename folder of the course runs (#899 W8b-19b2;
    /// 19a3's review, LOW 3: the confirmation no longer opens first). No
    /// reason is shown here, as on the mac; the click's refusal stays.
    /// </summary>
    private void RefreshRestoreButton() =>
        RestoreSectionButton.IsEnabled = !_isRestoring && !AssistSectionRestore.WaitsForARename(_course.Code, Workspace.CoursesDirectory(_folder));

    /// <summary>Whether the restore is running off the window's thread: the button is greyed meanwhile (#949 S5d).</summary>
    private bool _isRestoring;

    private void OnFolderRenameChanged() => DispatcherQueue?.TryEnqueue(RefreshRestoreButton);

    /// <summary>
    /// Put the section back at once, with no question first (#949 S5d, the
    /// mac's M6, Round 27 number 1): it is one step on the folder's Undo list,
    /// so Edit ▸ Undo Restore Section takes it back. The refusals run here, on
    /// the window's thread; the restore runs off it, the button greyed while it
    /// does. The outcome goes into the transcript either way. Nothing is
    /// rebuilt afterwards; the sentence tells them to ask.
    /// </summary>
    private async void RestoreSection_Click(object sender, RoutedEventArgs e)
    {
        string? coursesDirectory = Workspace.CoursesDirectory(_folder);
        // In use from the press until the restore has ended (#1063). The window
        // holds the copy too, but only while it is open, and the restore goes on
        // after it is closed.
        using IDisposable? inUse = _conversationBackupPath is { } copy ? BackupHolds.Hold(copy) : null;
        try { AssistSectionRestore.CheckBeforeRestoring(_conversationBackupPath, _course.Code, _section, coursesDirectory); }
        catch (AssistSectionRestore.Problem problem)
        {
            SayWhatFailed("Nothing was put back: " + problem.Message);
            return;
        }

        string? backupPath = _conversationBackupPath;
        string courseCode = _course.Code;
        int section = _section;
        _isRestoring = true;
        RefreshRestoreButton();
        CourseRestorer.SectionPutBack put;
        try
        {
            put = await Task.Run(() => AssistSectionRestore.RestoreSayingWhatWasKept(backupPath, courseCode, section, coursesDirectory));
        }
        catch (AssistSectionRestore.StoppedPartWay stopped)
        {
            // Something WAS changed, so "Nothing was put back:" would not be
            // true (#911; the mac's window says it the same way).
            SayWhatFailed(stopped.Message);
            return;
        }
        catch (Exception error)
        {
            SayWhatFailed("Nothing was put back: " + error.Message);
            return;
        }
        finally
        {
            _isRestoring = false;
            RefreshRestoreButton();
        }
        ActivityTrail.Note(ActivityTrail.Event.SectionRestored,
            "put the section back to how it was when this conversation started, from " +
            Path.GetFileName(_conversationBackupPath!), _course.Code, _section);
        // 873-7b: what backups leave out, kept, on the trail after section restored (no unit test reaches this window).
        ActivityTrail.NoteSectionRestoreKeptFiles(put.LeftOutFoldersKeptAt, put.LeftOutFoldersKept.Count, _course.Code, _section);
        Say("Assistant", AssistSectionRestore.DoneMessage(_course.Code, _section, put.PagesNotPutBack));
        // What backups leave out, kept beside the backups: a line of its own after the frozen success sentence (#909, 873-3c).
        if (OneSectionRestoreWording.LeftOutKept(put.LeftOutFoldersKept, put.LeftOutFoldersKeptAt) is { } kept)
            Say("Assistant", kept);
    }

    private void OnceLoaded(object sender, RoutedEventArgs e)
    {
        Root.Loaded -= OnceLoaded;
        _ = Begin();
    }

    // ---- What the engine itself said --------------------------------------

    /// <summary>How often to look in on the engine while the window is open.</summary>
    private static readonly TimeSpan EngineWatchInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Guards <see cref="_engineLogMark"/> and <see cref="_engineLinesRecorded"/>.
    ///
    /// On mac, <c>recordWhatTheEngineSaid</c> is always called on the same
    /// actor, so the equivalent Swift properties need no lock of their own.
    /// Here the periodic watch deliberately runs on a background thread (see
    /// <see cref="WatchWhatTheEngineSays"/>) while <see cref="Shutdown"/>'s
    /// own last look runs on the UI thread and does not wait for an
    /// in-flight background iteration to finish — cancelling <c>_closing</c>
    /// only stops the loop's *next* iteration. Without this lock the two
    /// could race on the ref-parameter mark and the non-atomic increment,
    /// losing or double-recording lines right at teardown.
    /// </summary>
    private readonly object _engineLogGate = new();

    /// <summary>
    /// Put what the engine has said since the last look onto the trail.
    ///
    /// <paramref name="keepingEverything"/> is for the one case where the
    /// ordinary filter is wrong: an engine that never became ready. There,
    /// every line is the diagnosis, including the perfectly ordinary ones it
    /// got through before it stopped. Mirrors mac's
    /// <c>AssistSession.recordWhatTheEngineSaid</c>.
    /// </summary>
    private void RecordWhatTheEngineSaid(bool keepingEverything)
    {
        lock (_engineLogGate)
        {
            var since = _model.LinesSinceLastLook(ref _engineLogMark);
            var toRecord = AssistEngineLog.LinesWorthRecording(
                since, keepingEverything, _engineLinesRecorded);
            foreach (var line in toRecord)
            {
                _engineLinesRecorded++;
                ActivityTrail.Note(ActivityTrail.Event.AssistantEngineSaid,
                    $"the assistant's engine said: {line}", _course.Code, _section);
            }
        }
    }

    /// <summary>
    /// Look in on the engine every so often, so a report made while the
    /// window is still open carries what it said.
    ///
    /// Sampling only at teardown would miss the case this exists for: a
    /// teacher whose assistant is misbehaving RIGHT NOW, filing a report
    /// without closing anything. The loop ends itself once the cap is
    /// reached, so a badly behaved engine costs a fixed amount of work
    /// rather than a permanent one. Mirrors mac's
    /// <c>AssistSession.watchWhatTheEngineSays</c>.
    /// </summary>
    private void WatchWhatTheEngineSays()
    {
        _engineWatch = Task.Run(async () =>
        {
            while (!_closing.IsCancellationRequested)
            {
                // Touches only ActivityTrail (its own lock) and _model's
                // server-log buffer (its own lock) — no XAML element is
                // read or written here, so this runs on the background
                // thread rather than being marshalled through the
                // dispatcher.
                RecordWhatTheEngineSaid(keepingEverything: false);
                if (_engineLinesRecorded >= AssistEngineLog.MostEngineLinesOnTheTrail)
                {
                    return;
                }
                try
                {
                    await Task.Delay(EngineWatchInterval, _closing.Token);   // timed: a sparse sample of the engine's log, not a wait for anything
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        });
    }

    // ---- Starting up -----------------------------------------------------

    /// <summary>
    /// Get the assistant to the point where it can answer: the model running,
    /// the tools connected, and the teacher told what those two words mean.
    ///
    /// Each step reports failure in the teacher's terms and stops. A half
    /// started session that accepts typing and cannot act on it would be worse
    /// than one that plainly says it is not available.
    /// </summary>
    private async Task Begin()
    {
        // Claimed as the window opens, not once the engine is ready — a
        // teacher three minutes into a download still has the assistant open
        // as far as Settings' "may I remove this model" question is
        // concerned. Mirrors the mac's AssistSession.prepare().
        AssistActivity.Begin(_folder, _course.Code, _section);

        ActivityTrail.Note(ActivityTrail.Event.AssistantOpened,
            "assistant opened", _course.Code, _section);
        var startingAt = DateTime.UtcNow;

        if (ClaudeCodeLauncher.FindServer() is not { } server)
        {
            ActivityTrail.Note(ActivityTrail.Event.AssistantWouldNotStart,
                "the assistant’s tools were missing", _course.Code, _section);
            SayWhatFailed("The Plantoir tools couldn’t be found, so there is nothing for the " +
                          "assistant to work with. Reinstalling Plantoir should put them back.");
            return;
        }

        if (_stagedModel is null && !_model.IsInstalled())
        {
            // Shared with Settings' own housekeeping list through
            // AssistModelStores, rather than downloaded straight into
            // _model here — a teacher who pressed Download in Settings and
            // then opened the assistant while it ran used to get a SECOND
            // download racing the first onto the same file, each undoing
            // the other. Joining the same store means this window sees
            // (and can show progress for) a download started anywhere.
            var store = AssistModelStores.Store(_model.Tier);

            // Whether the download in flight was started from THIS window —
            // decides what closing the window does. A teacher who shuts
            // this window has finished with IT, but since the stores are
            // shared (AssistModelStores), the download this window can see
            // may have been started in Settings, where the whole point was
            // to fetch it ahead of time and get on with something else.
            // Closing a window that merely WATCHED must not cancel that —
            // mac parity, AssistSession.startedTheDownload; see
            // GUI-IMPROVEMENTS.md row 219 for the bug this exists to avoid
            // repeating.
            bool startedByThisWindow = false;

            // The one place a teacher gets to refuse it — but only when
            // nothing is already running. A download already in flight
            // (started from Settings, or from another assistant window on
            // this tier) was already agreed to once; asking again here
            // would be asking a question the teacher already answered.
            if (store.State != AssistModelStoreState.Downloading && !store.IsReady)
            {
                var offer = new ContentDialog
                {
                    Title = "Download the assistant?",
                    Content = "The assistant runs on this computer — nothing you write is sent anywhere. " +
                              "It needs a one-time download of about 1.1 GB, and then it works offline.",
                    PrimaryButtonText = "Download",
                    CloseButtonText = "Not Now",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = Root.XamlRoot,
                };
                if (await offer.ShowAsync() != ContentDialogResult.Primary)
                {
                    Say("Assistant", "No assistant, then — close this window whenever you like.");
                    return;
                }
                store.Download();
                startedByThisWindow = true;
            }

            var note = SayWithBar("Assistant", "Downloading the assistant…");

            // Reports arrive on the store's own thread; this handler is
            // POSTED to this window's thread, so one can still be in the
            // queue when the download finishes — and it would land after the
            // closing message and overwrite it with a stale byte count. The
            // flag makes anything arriving after the end a no-op.
            bool finished = false;
            var completion = new TaskCompletionSource();
            void OnStoreChanged()
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (finished) return;
                    if (store.State == AssistModelStoreState.Downloading)
                    {
                        var fetching = new LocalModel.Fetching(store.ReceivedBytes, store.TotalBytes);
                        note.Text.Text = fetching.Describe();
                        note.Bar.IsIndeterminate = !fetching.Known;
                        if (fetching.Known) note.Bar.Value = fetching.Percent;
                    }
                    else
                    {
                        completion.TrySetResult();
                    }
                });
            }
            store.Changed += OnStoreChanged;
            using (_closing.Token.Register(() =>
            {
                // Cancel the SHARED download only when this window is the
                // one that started it. A window that merely joined an
                // in-flight download (started from Settings, or another
                // assistant window) just stops watching on close — the
                // download itself keeps running for whoever else is
                // looking at it.
                if (startedByThisWindow) store.Cancel();
                completion.TrySetResult();
            }))
            {
                if (store.IsReady) completion.TrySetResult();   // already finished before we subscribed
                await completion.Task;
            }
            store.Changed -= OnStoreChanged;

            finished = true;
            note.Bar.Visibility = Visibility.Collapsed;
            if (!store.IsReady)
            {
                note.Text.Text = "The download didn’t finish. Check the network and try opening this window again.";
                StatusColour.Wear(note.Text, StatusKind.Blocking);
                StatusColour.PutItsMarkBefore(note.Row, note.Text);
                return;
            }
            note.Text.Text = "The assistant is downloaded.";
        }

        if (_stagedModel is null && !await _model.Start(null, _closing.Token))
        {
            // The teacher closed the window: nothing went wrong with the engine.
            if (_closing.IsCancellationRequested) return;
            ActivityTrail.Note(ActivityTrail.Event.AssistantWouldNotStart,
                "the assistant’s engine would not start", _course.Code, _section);
            // The engine never became ready, so every line it managed to
            // write before giving up is the diagnosis — the ordinary filter
            // would be wrong here.
            RecordWhatTheEngineSaid(keepingEverything: true);
            SayWhatFailed("The assistant wouldn’t start. Restarting Plantoir usually settles it.");
            return;
        }

        _tools = await McpClient.Start(server, _folder, _course.Code, _section, _closing.Token);
        // The window may have closed as the tools answered (#1096).
        if (await ToolsThatAnswerTooLate.EndedAsync(_tools, _closing.Token)) return;
        if (_tools is null)
        {
            ActivityTrail.Note(ActivityTrail.Event.AssistantWouldNotStart,
                "the assistant’s tools did not answer", _course.Code, _section);
            RecordWhatTheEngineSaid(keepingEverything: true);
            SayWhatFailed("The assistant started, but Plantoir’s tools didn’t answer. Try opening this window again.");
            return;
        }

        // Narrowed before the model ever sees them — see AssistAgent for the
        // measurements. Fewer tools is both better routing and a shorter
        // prompt, and the prompt is what makes the first answer slow.
        var served = await _tools.Tools(_closing.Token);
        var schemas = AssistAgent.NarrowToLocal(served, _course.Code);

        _agent = new AssistAgent(_stagedModel ?? _model, _tools, schemas, _course.Code, _section)
        {
            // A club's "make room for one meeting at Week 5" matches only in
            // a numbered course, on its own page word (#274).
            NumberedPageWord = _course.Configuration.Naming is { IsNumbered: true } naming ? naming.Word : null,
            CourseNoun = _course.Configuration.ClassNoun,
            // #899 W8b-19a3: the runner refuses site work while a Rename folder holds the course.
            WorkingFolder = _folder,
            // The full surface, so a tool the model names but was not shown
            // is refused rather than run (#350 / mac #327).
            ServedTools = served
                .Select(tool => tool?["function"]?["name"]?.GetValue<string>())
                .OfType<string>()
                .ToList(),
            // A tool that narrates gets its words on the thinking indicator,
            // where "Thinking" alone would be a lie minutes long.
            OnToolProgress = NoteToolProgress,
            // Building and deploying automate the main window's own flows —
            // once, on screen — rather than running again behind the chat.
            ShowPreviewInApp = () => MainWindowForBuilds()?.ShowPreviewFor(_course.Code, _section),
            ShowPreviewAskedForInApp = () => MainWindowForBuilds()?.ShowPreviewFor(_course.Code, _section, isAskedFor: true),
            // "Rebuild" means rebuild (#489, Q1): a serving preview is stopped
            // and started again, where ShowPreviewFor would leave it as it was.
            RebuildPreviewInApp = () => MainWindowForBuilds()?.RebuildPreviewFor(_course.Code, _section) ?? Task.FromResult<string?>(null),
            RebuildPreviewAskedForInApp = () => MainWindowForBuilds()?.RebuildPreviewFor(_course.Code, _section, isAskedFor: true) ?? Task.FromResult<string?>(null),
            // #949 E5: "undo that" and "redo that" are Edit > Undo and Redo on
            // this window's folder (Round 24), through a window on it.
            EditUndoFromThisWindow = EditUndoFromThisWindow,
            // The Section menu's claim (#489): this window's change to a
            // section the menu is changing right now is refused, never interleaved.
            SectionIsChangingFromTheMenu = () => SectionMenuActivity.IsChanging(_folder, _course.Code, _section),
            // #475: the question about classes dated after the next class, in
            // the section's window, before the deploy stops anything. On this
            // side the assistant always gets a window (MainWindowForBuilds
            // opens one), so "no window" is reached only when none can show
            // the section — and is said, never thrown.
            AskAboutClassesDatedLaterInApp = AskAboutClassesDatedLaterInTheWindow,
            // #690: "Open this in Obsidian" presses the section window's own
            // Open in Obsidian (#681's route, the page its preview shows) in a
            // window on THIS conversation's folder - opened if there is none -
            // and the reply is made from what that press came to.
            ObsidianIsInstalled = () => FolderActions.ObsidianIsInstalled,
            OpenInObsidianInApp = async () => MainWindowForBuilds() is { } window
                ? await window.PressOpenInObsidianFor(_folder, _course.Code, _section)
                : new OpenInObsidianPress.NoWindow(),
            ShownCourseCode = () => ReferenceCourse.ShownCode(_course),
            StartDeployInApp = () => MainWindowForBuilds()?.DeployFor(_course.Code, _section),
            StartDeployInAppAsync = async () =>
            {
                // The path a real deploy_section takes (the sync one above is
                // the busy-section fallback), so it must find a window too.
                if (MainWindowForBuilds() is not { } main) return null;
                return await main.DeployForAsync(_course.Code, _section);
            },
            // Every hand-back names THIS section's folder, never the main
            // window's: nothing closes an assistant window when the main
            // window is pointed somewhere else, so `_main` may by now be
            // showing a different folder entirely (#162).
            StopPreviewInApp = () => _main?.StopPreviewFor(_folder, _course.Code, _section),
            StopPreviewInAppAsync = async () =>
            {
                if (_main is not null) await _main.StopPreviewForAsync(_folder, _course.Code, _section);
            },
            // Asked app-wide, of the section's run and the in-process publish
            // record by THIS section's folder, never of a window: with no
            // window showing the section, its deploy running in this app is
            // still busy (#769 item 2; the mac's deployIsUnderWay, #706).
            SectionIsBusy = () => SectionRuns.DeployIsUnderWay(_folder, _course.Code, _section),
            // Same process as every window's Deploy, so the in-memory publish
            // record is the truth about this section being deployed (#386).
            SectionIsBeingDeployed = () => CourseActivity.IsPublishingSection(_folder, _course.Code, _section),
            // Same process as the previews, so the in-memory leases are the
            // truth about whether one is on screen.
            PreviewIsShowing = () => PreviewLeases.Active.Any(lease =>
                WorkingFolder.IsTheSame(lease.FolderPath, _folder) &&
                string.Equals(lease.CourseCode, _course.Code, StringComparison.OrdinalIgnoreCase) &&
                lease.SectionNumber == _section),
            ConfirmationMode = () => App.Settings.AssistantAsksBeforeChanging,
            // Asked only when the model names another course, to say whether
            // that course is here to be opened (#180).
            CoursesInTheFolder = () => Workspace.DiscoverCourses(_folder)
                .Where(c => !ReferenceCourse.IsKeptForReference(c)).Select(c => c.Code).ToList(),
            // A course kept for reference is named by the name a teacher reads,
            // and only when no course being taught answers to it (#241).
            ReferenceCourseNamed = named => ReferenceCourse.NamedForReference(named, Workspace.DiscoverCourses(_folder)),
            // Read from disk at the call: a course marked by hand while this
            // window was open is refused all the same (doors 2-4).
            CourseIsKeptForReference = () => Workspace.CourseIsKeptForReference(_folder, _course.Code),
            // "What does Unit 2, Day 3 in SPH3U link to?": SPH3U is a course
            // because it is a code in the shipped lists, not because of its
            // shape (#305 / mac #167).
            IsACourseCode = code => Plantoir.Services.CourseNameCatalogs.Shared.Names(code) is not null,
            // What a scheduled card would replace, read by task name (#261).
            ScheduleDeployItWouldReplace = when =>
                TaskScheduling.MomentItWouldReplace(_folder, _course.Code, _section, when, DateTime.Now),
            OnPlanAccepted = () =>
            {
                App.Settings.PlansAcceptedCount++;
                try { App.Settings.Save(); } catch { }
            },
            OnConversationBackup = path => DispatcherQueue.TryEnqueue(() =>
            {
                _conversationBackupPath = path;
                // Held while this window is open, so All Backups keeps it (#283).
                // The new hold first: the same copy, said again, is never free between.
                IDisposable? before = _backupHold;
                _backupHold = HeldBackups.HoldWhileOpen(path);
                before?.Dispose();
                ShowRestoreBanner();
            }),
            // Every destination, by type, in the saved order (#400): the card
            // for a course deploying to Netlify AND Cloudflare Pages said
            // "Netlify" alone.
            // Read from disk at the call, never from this window's snapshot
            // (#344 / mac #322): a destination changed in Course Settings
            // after the window opened must be the one the card names.
            DestinationProvider = () => DeployCommand.EveryDestinationByTypeAtTheCall(_folder, _course.Code, _course.Configuration),
        };

        // Mount the prompt shelf at the top of the window with clickable cards.
        var shelf = new AssistPromptShelfView(phrasing =>
        {
            ShowRecalled(phrasing);
            _history.StopBrowsing();
            Input.Focus(FocusState.Programmatic);
        },
        // A club's own shelf, in its own noun (#274).
        groups: AssistPromptShelf.GroupsFor(_course.Configuration.Naming, _course.Configuration.ClassNoun));
        PromptShelfHost.Content = shelf;
        PromptShelfArea.Visibility = Visibility.Visible;

        ActivityTrail.Note(ActivityTrail.Event.AssistantReady,
            $"the assistant was ready after {(DateTime.UtcNow - startingAt).TotalSeconds:F1}s",
            _course.Code, _section);
        // Fifteen plans said yes to in earlier conversations, and not answered.
        ShowTheStopAskingCardIfDue();
        if (_stagedModel is not null)
        {
            // A marketing scene: the request is typed and sent the way a
            // teacher sends it, and nothing else of the engine's is started.
            Input.IsEnabled = true;
            SendButton.IsEnabled = true;
            Input.Text = _stagedRequest ?? "";
            await SendWhatIsTyped();
            return;
        }
        WatchWhatTheEngineSays();
        // Typing is available from here.
        Input.IsEnabled = true;
        SendButton.IsEnabled = true;
        Input.Focus(FocusState.Programmatic);
        // Handed to the agent so the FIRST turn awaits it instead of racing
        // it into a timeout on the model's single slot.
        _agent.Priming = WarmUp(schemas);
    }

    /// <summary>
    /// Prime the model with the tool definitions in the background while the
    /// teacher reads the briefing and decides what to type.
    ///
    /// llama.cpp caches the prompt prefix in memory, so every turn starts warm.
    /// On the host GPU/CPU this takes a couple seconds and is fire-and-forget:
    /// if it fails, the first real message simply evaluates the prefix itself.
    /// </summary>
    private async Task WarmUp(JsonArray schemas)
    {
        try
        {
            if (_agent is not null)
            {
                await _model.Ask(_agent.PrimingMessages(), schemas, _closing.Token);
            }
        }
        catch
        {
            // Non-fatal: first turn evaluates prefix if warmup didn't complete
        }
    }

    // The opening menu of example requests lives on
    // AssistAgent.ExampleRequests, beside the loop that keeps its promises,
    // where the tests pin the two together.

    // ---- One turn --------------------------------------------------------

    private async void Send_Click(object sender, RoutedEventArgs e) => await SendWhatIsTyped();

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_history.IsBrowsing && Input.Text != _lastRecalled)
        {
            _history.StopBrowsing();
        }
    }

    private void ShowRecalled(string text)
    {
        _lastRecalled = text;
        Input.Text = text;
        Input.SelectionStart = text.Length;
        Input.SelectionLength = 0;
    }

    private async void Input_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await SendWhatIsTyped();
            return;
        }

        if (e.Key == VirtualKey.Up)
        {
            if (Input.Text.Contains('\n')) return;
            string? recalled = _history.Earlier(Input.Text);
            if (recalled is null) return;
            ShowRecalled(recalled);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.Down)
        {
            if (Input.Text.Contains('\n')) return;
            string? recalled = _history.Later();
            if (recalled is null) return;
            ShowRecalled(recalled);
            e.Handled = true;
            return;
        }
    }

    private async Task SendWhatIsTyped()
    {
        if (_agent is null) return;
        string said = Input.Text.Trim();
        if (said.Length == 0) return;

        _history.Remember(said);
        App.Settings.AssistPromptHistories[HistoryKey] = _history.Stored;
        try { App.Settings.Save(); } catch { }
        _lastRecalled = null;

        Input.Text = "";
        Say("You", said);
        await Turn(() => _agent.Say(said, _closing.Token));
    }

    private async void Approve_Click(object sender, RoutedEventArgs e)
    {
        if (_agent is null) return;
        string word = ApproveButton.Content?.ToString()
            ?? (AssistAgent.NeedsApproval(_agent.PendingTool ?? "")
                ? AssistWording.DeployAccepted : AssistWording.PlanAccepted);
        HideApproval();
        Say("You", word);
        await Turn(() => _agent.Approve(_closing.Token));
    }

    private async void Decline_Click(object sender, RoutedEventArgs e)
    {
        if (_agent is null) return;
        string word = DeclineButton.Content?.ToString() ?? AssistWording.Cancelled;
        HideApproval();
        Say("You", word);
        await Turn(() => _agent.Decline(_closing.Token));
    }

    /// <summary>
    /// Run one exchange and put it on screen.
    ///
    /// The input is disabled throughout — not for tidiness, but because a
    /// second request arriving mid-turn would interleave two conversations
    /// through one set of tools against one course.
    /// </summary>
    private async Task Turn(Func<Task<List<AssistAgent.Line>>> exchange)
    {
        Input.IsEnabled = false;
        SendButton.IsEnabled = false;
        // The switch may have been turned off in Settings since the last turn.
        ShowTheStopAskingCardIfDue();
        ShowThinking();
        // The Section menu's writing items grey while this window works on
        // its section (#489, verbIsRunning): every turn, approval and decline
        // comes through here.
        AssistActivity.ReportWork(_folder, _course.Code, _section, working: true);
        try
        {
            foreach (var line in await exchange())
            {
                SayALine(line);
                if (line.NeedsApproval) ShowApproval(line.Text);
                // In either noun (#1027 round 4), and for Duplicate and a day's class too (#1198).
                if (ClassDatesDialogWords.OffersTheDates(line.Text, _folder, _course, _section))
                    ShowDatesOffer(ClassDatesDialogWords.ReasonFor(line.Text, _course, _section));
            }
        }
        catch (OperationCanceledException) { /* the window is closing */ }
        catch (Exception error)
        {
            SayWhatFailed($"Something went wrong there: {error.Message}");
        }
        finally
        {
            AssistActivity.ReportWork(_folder, _course.Code, _section, working: false);
            HideThinking();
            ShowTheStopAskingCardIfDue();
            // Never re-enable typing under a question that is still waiting —
            // the answer to "shall I go ahead?" is a button, not a sentence.
            bool waiting = _agent?.IsAwaitingApproval == true;
            Input.IsEnabled = _agent is not null && !waiting;
            SendButton.IsEnabled = Input.IsEnabled;
            if (Input.IsEnabled) Input.Focus(FocusState.Programmatic);
        }
    }

    // One name for everything on the assistant's side. Tool results used to
    // say "Plantoir" while the model said "Assistant", and a teacher reading
    // the conversation saw two strangers where there is one helper.
    private static string Speaker(string raw) => raw switch
    {
        "assistant" => "Assistant",
        "tools" => "Assistant",
        _ => raw,
    };

    // ---- The transcript --------------------------------------------------

    /// <summary>Add a turn and scroll to it. Returns its text block so slow work can update in place.</summary>
    private TextBlock Say(string speaker, string text)
    {
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Write(body, text);
        AddCard(speaker, body);
        return body;
    }

    /// <summary>
    /// A line of the assistant's, with the pages it published or hid under it
    /// when there is more than one (#1001, ruling 304.11): the house's one
    /// table for a list of pages (<see cref="PageListTable"/>).
    /// </summary>
    private void SayALine(AssistAgent.Line line)
    {
        if (line.ChangedPages.Count == 0)
        {
            Say(Speaker(line.Speaker), line.Text);
            return;
        }
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Write(body, line.Text);
        var rows = new List<IReadOnlyList<string>>();
        foreach (AssistChangedPages.Row page in line.ChangedPages) rows.Add([page.Title, page.Folder]);
        var table = new PageListTable(
            "assistChangedPages", [AssistWording.MenuPlanPageColumn, AssistWording.MenuPlanFolderColumn], rows,
            [new GridLength(3, GridUnitType.Star), new GridLength(2, GridUnitType.Star)]);
        // The list is known by the answer it belongs to.
        AutomationProperties.SetName(table.List, line.Text);
        // As wide as a bubble's words may be: a star column takes no width of its own in a bubble that fits its content.
        table.Table.Width = PageTableLayout.AssistantsTableWidth;
        AddCard(Speaker(line.Speaker), body, table.Table);
    }

    /// <summary>Say that something failed: in red, after the red circle, as every status line does (#1029).</summary>
    private void SayWhatFailed(string text)
    {
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Write(body, text);
        StatusColour.Wear(body, StatusKind.Blocking);
        AddCard("Assistant", StatusColour.WithItsMark(body));
    }

    /// <summary>
    /// Put text on a TextBlock with <c>**bold**</c> actually bold.
    ///
    /// The tools write for a Markdown reader — the briefing emphasises the two
    /// words it exists to distinguish, and the approval line emphasises the
    /// tool about to run. Setting <c>.Text</c> renders the asterisks literally,
    /// so the one visual cue in the most important sentence in the window was
    /// showing up as punctuation.
    ///
    /// This is not a Markdown parser and should not become one. It handles the
    /// one construct the tools actually emit; anything else is left exactly as
    /// written, which for a teacher's own page titles is the safer failure.
    /// </summary>
    private static void Write(TextBlock block, string text)
    {
        block.Inlines.Clear();

        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int line = 0; line < lines.Length; line++)
        {
            if (line > 0) block.Inlines.Add(new LineBreak());

            // Odd-numbered pieces sit between a pair of markers, so they are
            // the emphasised ones. An unpaired marker leaves a final piece with
            // an even index, and it stays plain — text, not an error.
            string[] pieces = lines[line].Split("**");
            for (int piece = 0; piece < pieces.Length; piece++)
            {
                if (pieces[piece].Length == 0) continue;
                bool emphasised = piece % 2 == 1 && piece < pieces.Length - 1;
                block.Inlines.Add(new Run
                {
                    Text = pieces[piece],
                    FontWeight = emphasised ? FontWeights.SemiBold : FontWeights.Normal,
                });
            }
        }
    }

    // ---- Marketing scenes ---------------------------------------------------

    /// <summary>Set only by <see cref="StageForCapture"/>; null for every teacher's window.</summary>
    private IChatModel? _stagedModel;
    private string? _stagedRequest;

    /// <summary>
    /// For the marketing pictures only (<c>--stage-scene assistant</c>): open
    /// this window the way a teacher's opens, with Plantoir's real tools, and
    /// send <paramref name="request"/> as though it had been typed. The
    /// request must be one of the promise card's phrasings, which are matched
    /// in code and never reach the model (<c>AssistAgent.CardCommand</c>), so
    /// the plan and its Go and Cancel buttons are the app's own words and no
    /// assistant has to be downloaded or started. <paramref name="model"/>
    /// answers nothing: were the request ever sent to it, the window would say
    /// the engine could not be reached, and the scene refuses that picture.
    /// Called before the window is shown.
    /// </summary>
    public void StageForCapture(IChatModel model, string request)
    {
        _stagedModel = model;
        _stagedRequest = request;
    }

    /// <summary>The plan has been shown and Go is waiting — what the scene photographs.</summary>
    public bool IsWaitingForApproval => _agent?.IsAwaitingApproval == true;

    /// <summary>
    /// The one place a turn is built, so every bubble is the same bubble.
    ///
    /// Laid out the way every messaging app a teacher already uses lays it
    /// out: what they said on the right, what the assistant said on the left.
    /// Nobody has to learn that, and at a glance down the transcript the two
    /// voices separate without reading a word of it.
    ///
    /// Bubbles stop well short of the full width. A line of text running the
    /// whole way across a maximised window is hard to read and, worse here,
    /// makes the two sides indistinguishable — which is the one thing this
    /// layout exists to prevent.
    /// </summary>
    private void AddCard(string speaker, params UIElement[] contents)
    {
        bool fromTeacher = speaker == "You";

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock
        {
            Text = speaker,
            Opacity = 0.7,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        });
        foreach (var element in contents) panel.Children.Add(element);

        // The teacher's bubble is filled with the accent colour, so its text
        // has to be the ON-accent one. Left as the default it is dark ink on a
        // dark blue ground in the light theme — unreadable, and only in the
        // half of the conversation they wrote themselves.
        if (fromTeacher)
        {
            var onAccent = (Brush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"];
            foreach (var child in panel.Children)
            {
                if (child is TextBlock block)
                {
                    block.Foreground = onAccent;
                    foreach (var inline in block.Inlines)
                    {
                        if (inline is Microsoft.UI.Xaml.Documents.TextElement te) te.Foreground = onAccent;
                    }
                }
            }
        }

        Transcript.Children.Add(new Border
        {
            Padding = new Thickness(12),
            // The tail corner is squared off on the side the bubble comes
            // from, which is what gives a chat its direction.
            CornerRadius = fromTeacher
                ? new CornerRadius(12, 12, 4, 12)
                : new CornerRadius(12, 12, 12, 4),
            HorizontalAlignment = fromTeacher ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            MaxWidth = 620,
            Background = (Brush)Application.Current.Resources[
                fromTeacher ? "AccentFillColorDefaultBrush" : "CardBackgroundFillColorDefaultBrush"],
            Child = panel,
        });
        TranscriptScroller.UpdateLayout();
        TranscriptScroller.ChangeView(null, TranscriptScroller.ScrollableHeight, null);
    }

    // ---- "It is still thinking" -------------------------------------------

    private Border? _thinking;
    private TextBlock? _thinkingLabel;
    private DispatcherTimer? _tick;
    private DateTime _thinkingSince;

    /// <summary>
    /// Put a running tool's latest progress line in the thinking indicator.
    ///
    /// The thinking indicator carries the latest progress line while the tool
    /// is active, so the teacher sees what is happening without polluting the
    /// transcript with intermediate backup and finished messages.
    /// </summary>
    private void NoteToolProgress(string message)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_thinkingLabel is not null) _thinkingLabel.Text = message;
        });
    }

    /// <summary>
    /// Show that the assistant is working, and for how long.
    ///
    /// Without this the window sits perfectly still while the model chews
    /// through a six-thousand-token prompt at twenty-one tokens a second,
    /// which on the first question of a session is minutes. Silence and a
    /// crash look identical, and a teacher who cannot tell them apart will
    /// reasonably close the window.
    ///
    /// The elapsed count is deliberate rather than decorative. Animated dots
    /// alone say "something is happening"; a number climbing past thirty
    /// seconds also says "this one is slow, and it is not stuck", which is the
    /// honest description of a first answer on two CPU cores.
    /// </summary>
    private void ShowThinking()
    {
        HideThinking();
        _thinkingSince = DateTime.Now;

        var label = new TextBlock { Text = "Thinking", Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
        _thinkingLabel = label;
        var dots = new TextBlock { Text = "", Opacity = 0.8, MinWidth = 24 };
        var elapsed = new TextBlock { Text = "", Opacity = 0.55 };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.Add(label);
        row.Children.Add(dots);
        row.Children.Add(elapsed);

        // Left, like everything else the assistant says — it IS the assistant
        // speaking, and a centred or full-width indicator would break the line
        // the eye follows down the conversation.
        _thinking = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(12, 12, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            Child = row,
        };
        Transcript.Children.Add(_thinking);
        TranscriptScroller.UpdateLayout();
        TranscriptScroller.ChangeView(null, TranscriptScroller.ScrollableHeight, null);

        int step = 0;
        _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };   // timed: the thinking dots' own animation
        _tick.Tick += (_, _) =>
        {
            step++;
            dots.Text = new string('.', step % 4);
            int seconds = (int)(DateTime.Now - _thinkingSince).TotalSeconds;
            // Quiet for the first few seconds; a stopwatch on every quick
            // answer would make the app feel slower than it is.
            elapsed.Text = seconds >= 5 ? $"  {seconds}s" : "";
        };
        _tick.Start();
    }

    private void HideThinking()
    {
        _tick?.Stop();
        _tick = null;
        if (_thinking is not null) Transcript.Children.Remove(_thinking);
        _thinking = null;
        _thinkingLabel = null;
    }

    /// <summary>A turn that carries a progress bar as well as words.</summary>
    private sealed record Reporting(Grid Row, TextBlock Text, ProgressBar Bar);

    /// <summary>
    /// Say something that will take a while, with a bar under it.
    ///
    /// The bar is added to a panel this method built and still holds, rather
    /// than to whatever <c>body.Parent</c> reports. Parent is a visual-tree
    /// property and is not reliably set the instant an element is put in a
    /// Children collection, so the first attempt silently added the bar to
    /// nothing at all: the download ran with no bar on screen, which is the
    /// very thing it was there to show.
    ///
    /// It starts indeterminate. The total arrives from the server a moment
    /// after the download begins, and a determinate bar pinned at zero in the
    /// meantime is exactly what "frozen" looks like.
    /// </summary>
    private Reporting SayWithBar(string speaker, string text)
    {
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var bar = new ProgressBar
        {
            IsIndeterminate = true,
            Minimum = 0,
            Maximum = 100,
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        // The grid is there for the red circle, should it fail.
        var row = new Grid { Children = { body } };
        AddCard(speaker, row, bar);
        return new Reporting(row, body, bar);
    }

    private void ShowApproval(string question)
    {
        // A DEPLOY and a PLAN read differently to a teacher and should look
        // different: a deploy puts work in front of students straight away
        // (Undo Deploy takes it back, but not what they have already seen),
        // while a plan is the assistant checking it understood. A deploy set
        // for half six tomorrow is still a deploy.
        bool isDeploy = AssistAgent.NeedsApproval(_agent?.PendingTool ?? "");
        ApproveButton.Content = isDeploy ? AssistWording.DeployAccepted : AssistWording.PlanAccepted;
        ApprovalBar.Visibility = Visibility.Visible;
    }

    private void HideApproval() => ApprovalBar.Visibility = Visibility.Collapsed;

    // ---- "There is a setting for this" (#1220) -----------------------------

    private readonly AssistStopAskingOffer _stopAskingOffer = new(App.Settings);

    /// <summary>
    /// Show the card while <see cref="AssistStopAskingOffer.IsShown"/> says
    /// so, below the last thing said, and take it away when it does not.
    /// </summary>
    private void ShowTheStopAskingCardIfDue()
    {
        bool wasShown = StopAskingCard.Visibility == Visibility.Visible;
        bool isShown = _stopAskingOffer.IsShown;
        StopAskingCard.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
        if (!isShown || wasShown) return;
        StopAskingTitle.Text = AssistWording.StopAskingOfferTitle;
        StopAskingMessage.Text = AssistWording.StopAskingOffer();
        StopAskingButton.Content = AssistWording.StopAskingOfferJustDoIt;
        KeepAskingButton.Content = AssistWording.StopAskingOfferKeepChecking;
        TranscriptScroller.UpdateLayout();
        TranscriptScroller.ChangeView(null, TranscriptScroller.ScrollableHeight, null);
    }

    private async void StopAsking_Click(object sender, RoutedEventArgs e) =>
        await AnswerTheStopAskingCard(_stopAskingOffer.JustDoItAsync);

    private async void KeepAsking_Click(object sender, RoutedEventArgs e) =>
        await AnswerTheStopAskingCard(_stopAskingOffer.KeepCheckingAsync);

    /// <summary>The card goes at the press, and the next thing typed goes in the box.</summary>
    private async Task AnswerTheStopAskingCard(Func<Task<bool>> answer)
    {
        StopAskingCard.Visibility = Visibility.Collapsed;
        if (Input.IsEnabled) Input.Focus(FocusState.Programmatic);
        await answer();
    }

    /// <summary>
    /// Presents an inline card asking whether the teacher would like to enter class dates,
    /// with Add Dates… (opens SectionScheduleDialog; "Enter Class Dates" until #987) and Not Now buttons, title case
    /// and on the trailing end (#491 item 9), the commit button first as Windows orders them.
    /// </summary>
    /// <param name="reason">Why the dates are needed, which Class Dates then says (#1192).</param>
    private void ShowDatesOffer(string reason)
    {
        var box = new StackPanel { Spacing = 10, Margin = new Thickness(0, 4, 0, 4) };

        var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        headerRow.Children.Add(new FontIcon { Glyph = "\uE787", FontSize = 16 });
        headerRow.Children.Add(new TextBlock
        {
            Text = AssistWording.MayIAskForYourDates,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
        });
        box.Children.Add(headerRow);

        var subtext = new TextBlock
        {
            Text = "They can be typed in, chosen from a file, or read from a shared sheet.",
            FontSize = 13,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
        };
        box.Children.Add(subtext);

        // On the trailing end, as every other card and dialog puts its buttons
        // (#491 item 9; the mac moved Yes last on its side of the same sweep).
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var enterBtn = new Button
        {
            Content = AssistWording.GiveDatesButton,
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
        };
        var notNowBtn = new Button
        {
            Content = AssistWording.DeclineDatesButton,
        };

        enterBtn.Click += async (_, _) =>
        {
            buttons.Visibility = Visibility.Collapsed;
            Say("You", AssistWording.GiveDatesButton);
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var xamlRoot = Root.XamlRoot ?? Content?.XamlRoot;
            if (xamlRoot is null)
            {
                SayWhatFailed(ClassDatesDialogWords.CouldNotOpen(_course));
                return;
            }
            var dialog = new SectionScheduleDialog(_folder, _course, _section, hwnd, reason)
            {
                XamlRoot = xamlRoot,
            };
            try
            {
                await dialog.ShowWithTheFirstFocusInTheBoxAsync();
                // What is on disk, however the sheet was closed: a sheet that
                // said the dates are remembered with what their file held
                // kept stays open, and a Cancel after that leaves them
                // remembered (#899 W7b1 review 2, LOW 1).
                if (dialog.SavedDates is { Count: > 0 } dates)
                {
                    Say("Assistant", ClassDatesDialogWords.Remembered(dates.Count, _course, _section));
                }
                else
                {
                    Say("Assistant", ClassDatesDialogWords.NoneRecorded(_course));
                }
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"SectionScheduleDialog ShowAsync exception: {ex.Message}");
                Say("Assistant", ClassDatesDialogWords.NoneRecorded(_course));
            }
        };

        notNowBtn.Click += (_, _) =>
        {
            buttons.Visibility = Visibility.Collapsed;
            Say("You", AssistWording.DeclineDatesButton);
            Say("Assistant", ClassDatesDialogWords.NotGivenYet(_course));
        };

        buttons.Children.Add(enterBtn);
        buttons.Children.Add(notNowBtn);
        box.Children.Add(buttons);

        AddCard("Assistant", box);
    }

    // ---- Ending ----------------------------------------------------------

    /// <summary>
    /// Closing the window ends the session, and ending the session must give
    /// the machine its memory back and the course its freedom back: the model
    /// container stops, and the server exits, which drops the assist lease
    /// that has been holding Preview and Deploy off this course.
    /// </summary>
    private void Shutdown()
    {
        try { _closing.Cancel(); } catch { }

        // Released unconditionally, even if Begin() never got this far (the
        // server was missing, or the teacher declined a download): if this
        // does not run, Settings stays locked out of removing anything until
        // the app restarts, which is worse than briefly under-counting.
        try { AssistActivity.End(_folder, _course.Code, _section); } catch { }

        // The last look comes before the model is stopped and its log
        // buffer goes with it — same order as mac's `finish()`.
        RecordWhatTheEngineSaid(keepingEverything: false);

        // WAITED ON, not fired and forgotten. The old version started this on
        // a background task and returned, so closing the window — or closing
        // Plantoir straight after — could end the process before the container
        // was removed and the WSL keepalive released. Two conversations left
        // four keepalives behind that way.
        //
        // Bounded, because a shutdown that hangs is worse than one that leaks:
        // if Docker is wedged, the keepalive now ends by itself anyway.
        var cleanup = Task.Run(async () =>
        {
            if (_tools is not null) await _tools.DisposeAsync();
            _model.Stop();
        });
        try { cleanup.Wait(TimeSpan.FromSeconds(8)); } catch { }
    }
}

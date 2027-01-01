using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Windows.System;
using Windows.UI;

namespace Plantoir.Views;

/// <summary>
/// Layered progress: a determinate bar with milestone labels by default, the
/// raw output one click away behind "Show Details", questions asked in a
/// native dialog, and outcomes that distinguish Done / Stopped / Cancelled /
/// failed-with-explanation.
/// </summary>
public sealed partial class TaskProgressView : UserControl
{
    private readonly System.Collections.Generic.List<ScriptRunner> _registered = new();

    /// <summary>
    /// Each registered runner's handler, so it can be let go (#728). A
    /// section's deploy runner is SHARED by every view of the section now
    /// (<c>SectionRuns</c>), and a handler left on it would keep a view taken
    /// off screen alive and raising dialogs for good. Hooked on Loaded,
    /// unhooked on Unloaded.
    /// </summary>
    private readonly System.Collections.Generic.Dictionary<ScriptRunner, System.ComponentModel.PropertyChangedEventHandler> _hooked = new();

    // One asker per question (#728): QuestionAskers in Core holds who is
    // asking, hands a question on when its asker leaves, and decides what a
    // closing dialog does — so the rule is tested without a window.

    private ScriptRunner? _askingFor;

    /// <summary>The question dialog this view has up, so leaving can close it before handing the question on.</summary>
    private ContentDialog? _openQuestion;
    private bool _leaving;
    /// <summary>Takes a question of this view's out of the window's line as the view leaves; a fresh one each time it comes back.</summary>
    private System.Threading.CancellationTokenSource _leaves = new();
    private ScriptRunner? _runner;
    private MultiDestinationDeployRunner? _multiRunner;
    /// <summary>The section's whole deploy, with one destination or several; null for anything else the panel shows. Working is drawn until the whole run has ended (#1148).</summary>
    private MultiDestinationDeployRunner? _deployRun;
    private string _title = "";
    private bool _detailsOpen;
    private bool _questionDialogShowing;
    /// <summary>The number of the question this view last put (<see cref="ScriptRunner.QuestionNumber"/>), so an answer never goes to the one after it.</summary>
    private int _questionPut;
    private long _renderedTranscriptVersion = -1;
    private readonly DispatcherTimer _tick;
    /// <summary>
    /// The run whose question could not be shown though no other dialog was
    /// up: nothing announces when it can be, so it is asked again at the
    /// panel's next tick, a second later, for as long as the script waits.
    /// </summary>
    private ScriptRunner? _questionRefused;

    public TaskProgressView()
    {
        InitializeComponent();
        DisclosureLabel.Text = TaskDetailsWording.For(isOpen: false);
        StatusColour.PutItsMarkBefore(LaunchProblemRow, LaunchProblemText);
        StatusColour.FollowTheTheme(this, ColourTheOutcome);
        // #889: the note under a finished folder deploy (renderNote), and the
        // button beside the folder button, in the contract's words.
        FolderResultRenderNote.Text = DeployedFolderWording.RenderNote;
        FolderResultBrowserButton.Content = DeployedFolderWording.ResultButton;
        // #723: the buttons of the message that Cloudflare has no room.
        Titled(OpenCloudflareButton, FullCloudflareAccountWording.OpenCloudflareButton);
        Titled(DeleteAnOldWebsiteButton, FullCloudflareAccountWording.DeleteAnOldWebsiteButton);
        Titled(FullAccountDoneButton, FullCloudflareAccountWording.DoneButton);
        // Re-renders once a second while a task runs, so the "still working…"
        // timer keeps moving even when the script itself is momentarily quiet.
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };   // timed: the seconds counted on screen
        _tick.Tick += (_, _) =>
        {
            bool isWorking = MultiDestinationDeployRunner.ShownTaskShowsAsWorking(_runner, _deployRun);
            if (isWorking) Render();
            if (_questionRefused is not { } refused) return;
            _questionRefused = null;
            if (!isWorking) EnsureTicking(false);
            AskIfStillWaiting(refused);
        };
        Loaded += (_, _) =>
        {
            _leaving = false;
            if (_leaves.IsCancellationRequested) _leaves = new System.Threading.CancellationTokenSource();
            foreach (var runner in _registered) Hook(runner);
            QuestionAskers.LeftUnanswered -= AskIfStillWaiting;
            QuestionAskers.LeftUnanswered += AskIfStillWaiting;
            // A question asked while no view showed the section is asked now.
            foreach (var runner in _registered)
                if (runner.IsAwaitingInput) _ = AskQuestion(runner);
        };
        Unloaded += (_, _) => LetGo();
    }

    /// <summary>
    /// Let go of every runner and hand on a question this view has up — on
    /// Unloaded, and from a closing window (#728), so safe twice.
    /// </summary>
    internal void LetGo()
    {
        {
            _tick.Stop();
            _questionRefused = null;   // asked when a view next shows the section
            _leaving = true;
            // A stop question up as the view goes: it is taken down and counts
            // as Cancel, so nothing is stopped or remembered unasked.
            if (_openStopQuestion is { } stopQuestion)
            {
                _stopAsking?.ChooseCancel();
                try { stopQuestion.Hide(); } catch { }
            }
            _oldWebsiteDialog?.Close();
            QuestionAskers.LeftUnanswered -= AskIfStillWaiting;
            foreach (var (runner, handler) in _hooked) runner.PropertyChanged -= handler;
            _hooked.Clear();
            // Leaving with a question up — a window closing, or the assistant
            // changing the selection under a credential dialog: close this
            // view's dialog (it sits on the window, not in the view, so it
            // would otherwise stay up) and hand the question on rather than
            // cancel it. The dialog's own ending then sends nothing (_leaving).
            //
            // With a dialog UP, the hand-on waits until that dialog has
            // CLOSED (AskQuestion's finally → QuestionAskers.Done): the next
            // view is usually in this same window, and WinUI refuses a second
            // ContentDialog while the first is still closing — handed on at
            // once, the next ShowAsync threw and nobody asked again (#728's
            // third review). With none up yet, it is handed on at once.
            if (_askingFor is { } asked)
            {
                if (_openQuestion is { } open)
                {
                    QuestionAskers.HandOnWhenDone(asked, this);
                    try { open.Hide(); } catch { }
                }
                else
                {
                    _askingFor = null;
                    QuestionAskers.HandOn(asked, this);
                }
            }
            // Last: the question is handed on by now, so what a question that
            // was still waiting its turn does as it goes finds nothing to undo.
            _leaves.Cancel();
        }
    }

    private void AskIfStillWaiting(ScriptRunner runner)
    {
        if (_registered.Contains(runner) && runner.IsAwaitingInput) _ = AskQuestion(runner);
    }

    private void Hook(ScriptRunner runner)
    {
        if (_hooked.ContainsKey(runner)) return;
        System.ComponentModel.PropertyChangedEventHandler handler = (sender, e) => RunnerChanged((ScriptRunner)sender!, e);
        _hooked[runner] = handler;
        runner.PropertyChanged += handler;
    }

    private void EnsureTicking(bool on)
    {
        if (on && !_tick.IsEnabled) _tick.Start();
        else if (!on && _tick.IsEnabled) _tick.Stop();
    }

    /// <summary>
    /// Subscribe to a runner ONCE. Its question dialog fires whenever this
    /// runner awaits input — even when it is not the runner currently shown,
    /// so a background deploy's prompt is never missed.
    /// </summary>
    public void Register(ScriptRunner runner)
    {
        if (_registered.Contains(runner)) return;
        _registered.Add(runner);
        if (_leaving) return;   // hooked when this view is loaded again
        Hook(runner);
        // A runner met already waiting — a deploy that asked while nobody was
        // looking at its section (#728) — is asked now, not never.
        if (runner.IsAwaitingInput) _ = AskQuestion(runner);
    }

    public Action? OnCancel { get; set; }

    /// <summary>The course and the section whose website a deploy shown here asks an address for (#1019).</summary>
    public (string CourseCode, string Section) Website { get; set; } = ("", "");

    /// <summary>
    /// The question asked before the shown task stops (#1009, the mac's #988):
    /// "Stop the deploy?" for a deploy, none for a preview, which stops at once.
    /// </summary>
    private StopQuestion? _stopQuestion;

    /// <summary>The stop question this view has up, and its model, so a task that ends under it, or a view that leaves, takes it down.</summary>
    private ContentDialog? _openStopQuestion;
    private StopQuestionAsking? _stopAsking;

    /// <summary>
    /// True while something is drawn over this panel in its own place: a
    /// section's preview site, once it serves, covers the console though the
    /// preview still runs. Escape on a web page never stops the preview (the
    /// mac's <c>progressPanelTakesTheCancelKeys</c>); the toolbar's Stop
    /// Preview does.
    /// </summary>
    public bool IsCovered { get; set; }

    /// <summary>The run a stop was last sent to, so a repeating key or a second press stops it once (the mac's <c>CancelOncePerRun</c>).</summary>
    private (ScriptRunner Runner, DateTime? StartedAt)? _stopSentTo;

    /// <summary>
    /// Choose which registered runner the panel displays.
    /// <paramref name="multiRunner"/>, when set and carrying more than one
    /// leg, adds the destination checklist, the combined console (every leg
    /// that has produced output, not just whichever is current — see
    /// documentation/13-windows-port-archive.md), and every succeeded leg's own link
    /// once the whole run is finished (entry 306). Left null — the default —
    /// for every caller with a single runner: the wizard's preview, and a
    /// single-destination deploy behave byte-for-byte as before.
    /// </summary>
    public void Show(ScriptRunner runner, string title, Action? onCancel = null, MultiDestinationDeployRunner? multiRunner = null,
                     StopQuestion? stopQuestion = null, WebsiteCheckRun? websiteCheck = null)
    {
        _stopQuestion = stopQuestion;
        _websiteCheck = websiteCheck;
        Register(runner);
        if (!ReferenceEquals(_runner, runner)) _renderedTranscriptVersion = -1;
        _runner = runner;
        _multiRunner = multiRunner is { Legs.Count: > 1 } ? multiRunner : null;
        _deployRun = multiRunner;
        _title = title;
        OnCancel = onCancel;
        TakeDownTheStopQuestionIfTheTaskEnded();
        Render();
    }

    /// <summary>Single-runner callers (the wizard) register-and-show in one call.</summary>
    public void Bind(ScriptRunner runner, string title, Action? onCancel = null) => Show(runner, title, onCancel);

    /// <summary>
    /// A dedicated placeholder for the span between a deploy being clicked
    /// and <c>MultiDestinationDeployRunner.RunAsync</c> actually taking
    /// over — there is no runner to bind to yet that is not either blank
    /// (a brand-new <see cref="ScriptRunner"/> renders neither the running
    /// branch nor the outcome branch of <see cref="Render"/>) or stale (the
    /// PREVIOUS deploy's finished leg, still sitting in
    /// <c>MultiDestinationDeployRunner.ActiveRunner</c> until <c>RunAsync</c>
    /// replaces <c>Legs</c> with fresh ones) — neither is what is actually
    /// happening right now. Mirrors the mac's
    /// `preparingToDeployPlaceholder` (documentation/13-windows-port-archive.md, row 318a).
    /// Sets the currently-shown runner to null (not unregistered — a
    /// runner, once <see cref="Register"/>ed, stays registered for its own
    /// question dialog for the life of this view) so a stray notification
    /// from a leftover leg runner cannot re-render over the placeholder:
    /// <see cref="RunnerChanged"/> only calls <see cref="Render"/> when the
    /// notifying runner is reference-equal to the one currently shown.
    /// </summary>
    public void ShowPreparing(string title)
    {
        _runner = null;
        _multiRunner = null;
        _deployRun = null;
        _websiteCheck = null;
        ShowTheWebsiteCheck();
        OnCancel = null;
        _stopQuestion = null;
        EnsureTicking(_questionRefused is not null);

        TitleText.Text = title;
        DestinationChecklist.Visibility = Visibility.Collapsed;
        OutcomeIcon.Visibility = Visibility.Collapsed;
        OutcomeMark.Visibility = Visibility.Collapsed;
        MakeTheLineBold(false);
        PhaseText.Text = "Preparing to deploy…";
        FilesTooLarge.Visibility = Visibility.Collapsed;
        _outcomeColour = Secondary;
        ColourTheOutcome();
        Bar.IsIndeterminate = true;
        Bar.Visibility = Visibility.Visible;
        MilestoneText.Visibility = Visibility.Collapsed;
        OutcomeDetail.Visibility = Visibility.Collapsed;
        LiveLink.Visibility = Visibility.Collapsed;
        FolderResult.Visibility = Visibility.Collapsed;
        DestinationLinks.Visibility = Visibility.Collapsed;
        RunningActionsRow.Visibility = Visibility.Collapsed;
        AwaitingNotice.Visibility = Visibility.Collapsed;
        LaunchProblemText.Visibility = Visibility.Collapsed;
        ConsoleStopRow.Visibility = Visibility.Collapsed;
        ShowTheFullAccount(null);
    }

    // ---- The website check after a deploy (#1233) --------------------------

    /// <summary>The section's website check; null for every other task.</summary>
    private WebsiteCheckRun? _websiteCheck;
    private WebsiteCheckLines? _websiteCheckLines;

    /// <summary>
    /// Under the ended deploy's address, only the check that deploy began: one
    /// asked for from the menu has a place of its own (<see cref="WebsiteCheckBand"/>).
    /// </summary>
    internal void ShowTheWebsiteCheck()
    {
        bool isUnderAnEndedDeploy = _runner is { LastExitCode: not null } runner && _websiteCheck is { Why: WebsiteCheckReason.Deploy }
                                    && !MultiDestinationDeployRunner.ShownTaskShowsAsWorking(runner, _deployRun);
        if (isUnderAnEndedDeploy && _websiteCheckLines is null)
        {
            _websiteCheckLines = new WebsiteCheckLines(() => DisclosureButton.Focus(FocusState.Programmatic));
            WebsiteCheckPlace.Children.Add(_websiteCheckLines);
        }
        _websiteCheckLines?.Show(isUnderAnEndedDeploy ? _websiteCheck : null);
        WebsiteCheckPlace.Visibility = _websiteCheckLines?.Visibility ?? Visibility.Collapsed;
    }

    private void RunnerChanged(ScriptRunner runner, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScriptRunner.IsAwaitingInput) && runner.IsAwaitingInput)
            _ = AskQuestion(runner);
        // The question went away under its dialog — the deploy was cancelled
        // from another window, or it ended: close the stale dialog. Its ending
        // sends nothing, because the runner no longer waits (WhatToDo).
        if (e.PropertyName is nameof(ScriptRunner.IsAwaitingInput) or nameof(ScriptRunner.IsRunning)
            && (!runner.IsAwaitingInput || !runner.IsRunning)
            && ReferenceEquals(_askingFor, runner) && _openQuestion is { } stale)
        {
            try { stale.Hide(); } catch { }
        }
        if (e.PropertyName == nameof(ScriptRunner.LastExitCode) && !runner.IsRunning
            && ReferenceEquals(runner, _runner))
            AutoExpandOnUnexplainedFailure();
        // The task ended under its stop question: nothing is left to stop.
        // Ended, not merely between its build and its deploy (#1009's
        // review) or between two destinations (its second review): the
        // question stays up across either change.
        // Or its website is out everywhere (#1136): nothing is left to stop.
        if (e.PropertyName is nameof(ScriptRunner.IsRunning) or nameof(ScriptRunner.IsBetweenPhases) or nameof(ScriptRunner.DeployReplacedLines)
            && ReferenceEquals(runner, _runner))
            TakeDownTheStopQuestionIfTheTaskEnded();
        if (ReferenceEquals(runner, _runner)) Render();
    }

    /// <summary>
    /// A stop question up over a task that can no longer be stopped is taken
    /// down and counts as nothing chosen. Asked by the one rule
    /// (<see cref="TaskIsUnderWay"/>) when the shown runner changes state, and
    /// when the section shows the panel again: the whole deploy run ending
    /// reaches this view only that way.
    /// </summary>
    private void TakeDownTheStopQuestionIfTheTaskEnded()
    {
        if (TaskIsUnderWay || _openStopQuestion is not { } stopQuestion) return;
        _stopAsking?.TaskEnded();
        try { stopQuestion.Hide(); } catch { }
    }

    private void Render()
    {
        if (_runner is null) return;
        TitleText.Text = _title;
        RenderDestinationChecklist();

        bool hasMilestones = _runner.Milestones.Count > 0;
        // IsBetweenPhases: this runner has already finished the build half
        // of a build-then-deploy leg (IsRunning is false) but the deploy
        // half is about to start on it — rendering the outcome branch here
        // would flash "Done"/a failure for the gap before the caller's wait
        // resumes (a turn of the window's thread since #1016) and starts the
        // deploy queued up on it. See
        // ScriptRunner.IsBetweenPhases (row 318b). And while the whole
        // deploy run can still be stopped (#1009's third review): in the gap
        // between two destinations the shown runner is the leg that just
        // ended, and drawing its outcome put a "Done" or "Something went
        // wrong" badge beside a Cancel that still stops the deploy.
        if (MultiDestinationDeployRunner.ShownTaskShowsAsWorking(_runner, _deployRun))
        {
            OutcomeIcon.Visibility = Visibility.Collapsed;
            OutcomeMark.Visibility = Visibility.Collapsed;
            MakeTheLineBold(false);
            PhaseText.Text = hasMilestones ? _runner.StepDescription : "Working…";
            Bar.IsIndeterminate = !hasMilestones;
            if (hasMilestones) Bar.Value = _runner.ProgressFraction * 100;
            Bar.Visibility = Visibility.Visible;
            string detail = _runner.StepDetail;
            string label = _runner.CurrentMilestoneLabel;
            if (detail.Length > 0)
                MilestoneText.Text = $"{label} {detail}";
            else
            {
                // When a step reports its own count (uploads, build steps) that
                // count IS the movement. Otherwise, if a step has gone quiet for
                // a few seconds — long npm installs are the usual culprit — show
                // a live "still working…" timer so it never looks frozen.
                int quiet = (int)(DateTime.UtcNow - _runner.LastOutputAt).TotalSeconds;
                MilestoneText.Text = quiet >= 4 ? $"{label} still working… ({quiet}s)" : label;
            }
            MilestoneText.Visibility = hasMilestones ? Visibility.Visible : Visibility.Collapsed;
            OutcomeDetail.Visibility = Visibility.Collapsed;
            LiveLink.Visibility = Visibility.Collapsed;
            FolderResult.Visibility = Visibility.Collapsed;
            EnsureTicking(true);
        }
        else if (_runner.LastExitCode is { } exitCode)
        {
            Bar.IsIndeterminate = false;
            Bar.Visibility = Visibility.Visible;
            // A Cancel that landed when the website was already out everywhere
            // stopped nothing: the deploy ends as any other does, whatever
            // exit code that Cancel gave it (#1136).
            bool wasCancelledInTime = _runner.WasCancelled && !CancelIsGrey;
            bool wasStoppedInTime = _runner.WasStoppedByUser && !CancelIsGrey;
            bool endedAsDone = !wasCancelledInTime && (exitCode == 0 || _runner.WasCancelled);
            Bar.Value = wasCancelledInTime || wasStoppedInTime ? Bar.Value : 100;
            MilestoneText.Visibility = Visibility.Collapsed;

            if (_multiRunner is { } multi)
            {
                // The badge reflects the WHOLE run's outcome, not just
                // whichever leg happened to run last — a course whose FIRST
                // destination failed and second succeeded must never read
                // as "Done" just because the last leg to run was fine.
                var outcome = multi.CurrentOutcome;
                // The run's own mark too: a cancel between two destinations
                // reaches no leg's runner (#1009's second review).
                if (wasCancelledInTime || (multi.WasCancelled && !CancelIsGrey)) Outcome("Cancelled", Glyphs.Cancel, Primary, $"{_title} was cancelled.");
                else if (wasStoppedInTime) Outcome("Stopped", Glyphs.Stop, Secondary, null);
                else if (outcome.AllSucceeded) Outcome("Done", Glyphs.CheckMark, Success, null);
                // Stopped at a question with no dialog, the deploy says so (the
                // last line here) whatever the places before it did.
                else if (outcome.AnySucceeded && _runner.QuestionWithNoDialog is null)
                {
                    var failedNames = outcome.FailedDestinations.Select(DeployCommand.DestinationDescription).ToList();
                    OutcomeWentWrong("Some destinations failed",
                        $"Deployed to some destinations, but not {MultiDestinationDeployRunner.JoinedWithAnd(failedNames)}.");
                }
                else OutcomeWentWrong("Something went wrong", _runner.FailureExplanation);

                LiveLink.Visibility = Visibility.Collapsed;
                FolderResult.Visibility = Visibility.Collapsed;
                RenderDestinationLinks(outcome);
            }
            else
            {
                // An ending the teacher asked for is not a fault.
                if (wasCancelledInTime) Outcome("Cancelled", Glyphs.Cancel, Primary, $"{_title} was cancelled.");
                else if (wasStoppedInTime) Outcome("Stopped", Glyphs.Stop, Secondary, null);
                // Another program's deploy ended a serving preview (#436): the
                // teacher asked for that deploy, so it is not a fault.
                else if (_runner.WasClosedForADeploy) Outcome(ScriptRunner.ClosedForADeployOutcome, Glyphs.Stop, Secondary, null);
                else if (endedAsDone) Outcome("Done", Glyphs.CheckMark, Success, null);
                else OutcomeWentWrong("Something went wrong", _runner.FailureExplanation);

                DestinationLinks.Visibility = Visibility.Collapsed;

                if (endedAsDone && _runner.PublishedFolder is { } folder)
                {
                    // Folder publishing ends at a folder, not a live link.
                    FolderResult.Visibility = Visibility.Visible;
                    _publishedFolder = folder;
                }
                else if (endedAsDone && _runner.PublishedSiteUrl is { } url)
                {
                    LiveLink.Visibility = Visibility.Visible;
                    LiveLinkButton.Content = GitHubPagesAddress.Shown(url.AbsoluteUri);
                    LiveLinkButton.NavigateUri = url;
                    bool saysTenMinutes = GitHubPagesTenMinutes.IsShown(_runner.DeployReplacedLines);
                    GitHubPagesTenMinutesNote.Text = saysTenMinutes ? GitHubPagesTenMinutes.Line : "";
                    GitHubPagesTenMinutesNote.Visibility = saysTenMinutes ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }
        else
        {
            DestinationLinks.Visibility = Visibility.Collapsed;
        }

        ShowTheFilesTooLarge(_runner);
        ShowWhatWasNotDownloaded(_runner);
        ShowTheWebsiteCheck();
        ShowTheFullAccount(FullCloudflareAccountMessage.Paragraphs(_runner, _deployRun));

        if (_questionRefused is null && !MultiDestinationDeployRunner.ShownTaskShowsAsWorking(_runner, _deployRun)) EnsureTicking(false);

        // Under way, so Cancel stays on screen, and holds its key, between a
        // leg's build and its deploy (#1009's review).
        // Grey once every place has the new website, and on screen until the
        // panel says how the deploy ended (#1136).
        bool showsAGreyCancel = CancelIsGrey && MultiDestinationDeployRunner.ShownTaskShowsAsWorking(_runner, _deployRun);
        RunningActionsRow.Visibility = TaskIsUnderWay || showsAGreyCancel ? Visibility.Visible : Visibility.Collapsed;
        TaskCancelButton.IsEnabled = ConsoleStopButton.IsEnabled = !CancelIsGrey;
        AwaitingNotice.Visibility = _runner.IsAwaitingInput ? Visibility.Visible : Visibility.Collapsed;
        LaunchProblemText.Text = _runner.LaunchProblem ?? "";
        LaunchProblemText.Visibility = _runner.LaunchProblem is null ? Visibility.Collapsed : Visibility.Visible;
        ConsoleStopRow.Visibility = _runner.IsUnderWay ? Visibility.Visible : Visibility.Collapsed;

        long combinedVersion = _multiRunner is { } forVersion
            ? forVersion.Legs.Sum(leg => leg.Runner.Transcript.Version)
            : _runner.Transcript.Version;
        if (_detailsOpen && combinedVersion != _renderedTranscriptVersion)
        {
            _renderedTranscriptVersion = combinedVersion;
            // Terminal behaviour: keep the newest line in view as older lines
            // scroll up out of the frame — but only while the reader is already
            // at the bottom. Judge that against the extent BEFORE the text
            // grows, so scrolling up to read back is never yanked away.
            bool follow = ConsoleScroll.ScrollableHeight - ConsoleScroll.VerticalOffset <= BottomThreshold;
            string text = CombinedTranscriptText();
            ConsoleText.Text = text.Length == 0 ? "Starting…" : text;
            if (follow) ScrollConsoleToEnd();
        }
    }

    /// <summary>
    /// The console text to show: a single runner's own transcript, or —
    /// for a multi-destination deploy — every leg that has produced any
    /// output so far, each under its own heading, joined in deploy order.
    /// Without this, the moment a second destination started, the FIRST
    /// destination's own console output was simply gone — not scrolled
    /// past, gone (documentation/13-windows-port-archive.md). A leg the run never
    /// reached (stopped by a cancel, or an earlier failed shared build) is
    /// filtered out rather than shown as an empty, confusing section.
    /// </summary>
    private string CombinedTranscriptText()
    {
        if (_multiRunner is not { } multi) return _runner!.Transcript.DisplayText;
        var sections = multi.Legs
            .Where(leg => leg.Runner.Transcript.Lines.Count > 0 || leg.Runner.Transcript.CurrentLine.Length > 0)
            .Select(leg => $"── {DeployCommand.DestinationDescription(leg.Destination)} ──\n{leg.Runner.Transcript.DisplayText}");
        return string.Join("\n\n", sections);
    }

    /// <summary>
    /// One row per configured destination, with a symbol showing whether it
    /// is still to come, currently running, done, or failed — shown only
    /// for a multi-destination deploy, so a teacher can see the whole
    /// sequence rather than a bar that looks stuck between legs.
    /// </summary>
    private void RenderDestinationChecklist()
    {
        if (_multiRunner is not { } multi)
        {
            DestinationChecklist.Visibility = Visibility.Collapsed;
            return;
        }
        DestinationChecklist.Children.Clear();
        for (int index = 0; index < multi.Legs.Count; index++)
        {
            var leg = multi.Legs[index];
            string symbol = leg.IsFinished
                ? (leg.Succeeded ? "✓" : "✗")   // ✓ / ✗
                : index == multi.CurrentLegIndex && multi.IsRunning ? "•" : "○";   // • / ○
            DestinationChecklist.Children.Add(new TextBlock
            {
                Text = $"{symbol} {DeployCommand.DestinationDescription(leg.Destination)}",
                FontSize = 13,
                Opacity = leg.IsFinished || (index == multi.CurrentLegIndex) ? 1.0 : 0.6,
            });
        }
        DestinationChecklist.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Every SUCCEEDED destination's own link (or "Show in File Explorer"
    /// button, for a folder), once the whole run is finished — occupying
    /// the same slot a single destination's own link would. A destination
    /// the run never reached, or that failed, is simply not listed here;
    /// its absence is already explained by the checklist above and the
    /// outcome line.
    /// </summary>
    private void RenderDestinationLinks(MultiDestinationDeployRunner.Outcome outcome)
    {
        DestinationLinks.Children.Clear();
        if (_multiRunner is not { IsRunning: false } multi || !outcome.AnySucceeded)
        {
            DestinationLinks.Visibility = Visibility.Collapsed;
            return;
        }
        foreach (var leg in multi.Legs.Where(l => l.Succeeded))
        {
            var block = new StackPanel { Spacing = 2 };
            block.Children.Add(new TextBlock
            {
                Text = DeployCommand.DestinationDescription(leg.Destination),
                FontSize = 12,
                Opacity = 0.7,
            });
            if (leg.Runner.PublishedFolder is { } folder)
            {
                var button = new Button { Content = "Show in File Explorer" };
                button.Click += (_, _) => FolderActions.ShowInFileExplorer(folder);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                buttons.Children.Add(button);
                if (DestinationBrowserButton() is { } browser) buttons.Children.Add(browser);
                block.Children.Add(buttons);
                block.Children.Add(new TextBlock
                {
                    Text = DeployedFolderWording.RenderNote, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap,
                });
            }
            else if (leg.Runner.PublishedSiteUrl is { } url)
            {
                var link = new HyperlinkButton { Content = GitHubPagesAddress.Shown(url.AbsoluteUri), NavigateUri = url, Padding = new Thickness(0) };
                block.Children.Add(link);
                if (GitHubPagesTenMinutes.IsShown(leg.Runner.DeployReplacedLines))
                {
                    var note = new TextBlock { Text = GitHubPagesTenMinutes.Line, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
                    AutomationProperties.SetAutomationId(note, "githubPagesTenMinutesNote");
                    block.Children.Add(note);
                }
            }
            else continue;
            DestinationLinks.Children.Add(block);
        }
        DestinationLinks.Visibility = DestinationLinks.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The failure <c>FilesTooLarge</c> is drawn for: drawn once, so the table keeps its place as this view is drawn again.</summary>
    private string? _filesTooLargeDrawnFor;

    /// <summary>
    /// A deploy to GitHub Pages stopped by files that are too large: the
    /// failure's first paragraphs stay where every failure's words are, with
    /// the files in a table under them, then what to do (#669, ruling 190).
    /// Nothing when the failure is not what this view is showing.
    /// </summary>
    private void ShowTheFilesTooLarge(ScriptRunner runner)
    {
        GitHubPagesFailure? failure = OutcomeDetail.Visibility == Visibility.Visible ? runner.GitHubFilesTooLarge : null;
        if (failure is null || OutcomeDetail.Text != failure.Text)
        {
            FilesTooLarge.Visibility = Visibility.Collapsed;
            return;
        }
        OutcomeDetail.Text = string.Join("\n\n", failure.Paragraphs);
        FilesTooLarge.Visibility = Visibility.Visible;
        if (_filesTooLargeDrawnFor == failure.Text) return;
        _filesTooLargeDrawnFor = failure.Text;
        FilesTooLarge.Children.Clear();
        FilesTooLarge.Children.Add(new PageListTable("filesTooLargeForGitHub", ["File", "Size"], failure.Files).Table);
        foreach (string words in new[] { failure.FilesNotListed, string.Join("\n\n", failure.ParagraphsAfterTheFiles) })
        {
            if (words.Length > 0) FilesTooLarge.Children.Add(new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        }
    }

    /// <summary>The stop <c>NotDownloaded</c> is drawn for: drawn once, as the files too large are.</summary>
    private string? _notDownloadedDrawnFor;

    /// <summary>
    /// A build stopped for a sound or a science simulation that could not be
    /// downloaded: its paragraphs stay where every failure's words are, with
    /// what is missing in a table under them (#679, #936, rulings 190 and 325).
    /// Nothing when the failure is not what this view is showing.
    /// </summary>
    private void ShowWhatWasNotDownloaded(ScriptRunner runner)
    {
        KeptDownloadsStop? stop = OutcomeDetail.Visibility == Visibility.Visible ? runner.NotDownloaded : null;
        if (stop is null || stop.Rows.Count == 0 || OutcomeDetail.Text != stop.Text)
        {
            NotDownloaded.Visibility = Visibility.Collapsed;
            return;
        }
        OutcomeDetail.Text = string.Join("\n\n", stop.Paragraphs);
        NotDownloaded.Visibility = Visibility.Visible;
        if (_notDownloadedDrawnFor == stop.Text) return;
        _notDownloadedDrawnFor = stop.Text;
        NotDownloaded.Children.Clear();
        // A page's place in the course is longer than a sound's name.
        NotDownloaded.Children.Add(new PageListTable("notDownloaded", stop.Headings, stop.Rows,
            widths: [new GridLength(1, GridUnitType.Star), new GridLength(2, GridUnitType.Star)]).Table);
        if (stop.RowsNotListed.Length > 0)
            NotDownloaded.Children.Add(new TextBlock { Text = stop.RowsNotListed, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
    }

    private const double BottomThreshold = 24;

    /// <summary>
    /// Pin the console to its last line. The immediate call handles the common
    /// case; the deferred one covers the moment right after the text grows,
    /// when the ScrollViewer has not yet recomputed ScrollableHeight and an
    /// immediate ChangeView would stop short of the newest line.
    /// </summary>
    private void ScrollConsoleToEnd()
    {
        ConsoleScroll.UpdateLayout();
        ConsoleScroll.ChangeView(null, ConsoleScroll.ScrollableHeight, null, disableAnimation: true);
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            ConsoleScroll.ChangeView(null, ConsoleScroll.ScrollableHeight, null, disableAnimation: true));
    }

    private void Outcome(string label, string glyph, Func<Brush> colour, string? detail)
    {
        OutcomeIcon.Glyph = glyph;
        OutcomeIcon.Visibility = Visibility.Visible;
        OutcomeMark.Visibility = Visibility.Collapsed;
        MakeTheLineBold(false);
        PhaseText.Text = label;
        _outcomeColour = colour;
        ColourTheOutcome();
        OutcomeDetail.Text = detail ?? "";
        OutcomeDetail.Visibility = detail is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// An outcome that is a problem: the red circle with an exclamation mark, in
    /// place of a glyph (ruling 222.8), then the words, bold and in the ordinary
    /// text colour (ruling 278.4), as the share's sheet has them.
    /// </summary>
    private void OutcomeWentWrong(string label, string? detail)
    {
        Outcome(label, "", Primary, detail);
        MakeTheLineBold(true);
        OutcomeIcon.Visibility = Visibility.Collapsed;
        OutcomeMark.Children.Clear();
        OutcomeMark.Children.Add(RefusedEntry.Mark(OutcomeIcon.FontSize));
        OutcomeMark.Visibility = Visibility.Visible;
    }

    /// <summary>The line is one text for every state: bold, and not faded, only while it says that a task ended badly.</summary>
    private void MakeTheLineBold(bool bold)
    {
        PhaseText.FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        PhaseText.Opacity = bold ? 1 : 0.7;
    }

    /// <summary>The colour of the outcome on screen: asked for again as the theme changes.</summary>
    private Func<Brush>? _outcomeColour;

    private void ColourTheOutcome()
    {
        if (_outcomeColour is null) return;
        OutcomeIcon.Foreground = PhaseText.Foreground = _outcomeColour();
    }

    /// <summary>"Cancelled" is a state and no problem, so it is in the ordinary text colour (the mac's #1005).</summary>
    private Brush Primary() => (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
    private Brush Success() => (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"];
    private Brush Secondary() => (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

    /// <summary>Only fall back to the raw output when the app has nothing better to say.</summary>
    private void AutoExpandOnUnexplainedFailure()
    {
        if (_runner is null || _runner.LastExitCode is not { } exitCode) return;
        if (exitCode != 0 && !_runner.WasCancelled && !_runner.WasStoppedByUser && !_runner.WasClosedForADeploy
            && _runner.FailureExplanation is null && !_detailsOpen)
            ToggleDetails(open: true);
    }

    // ---- Question dialog -------------------------------------------------

    private async System.Threading.Tasks.Task AskQuestion(ScriptRunner runner)
    {
        if (_questionDialogShowing || XamlRoot is null || _leaving) return;
        if (!QuestionAskers.TryClaim(runner, this)) return;   // another view is asking it
        _questionDialogShowing = true;
        _questionPut = runner.QuestionNumber;
        _askingFor = runner;
        var leaves = _leaves.Token;
        try
        {
            // Another dialog up in this window (a question handed on as it
            // closes, a folder problem, a refusal): its closing shows this one
            // — WinUI shows one ContentDialog at a time and throws for a second.
            await Plantoir.Services.DialogGate.InTurnAsync(
                () => XamlRoot, () => !_leaving && runner.IsAwaitingInput && XamlRoot is not null,
                () => PutTheQuestionAsync(runner), leaves);
        }
        catch (Exception ex)
        {
            // Not for another dialog, which it would have waited for. The
            // script must not be left waiting with nobody asking.
            App.LogDiagnostic($"The question dialog could not be shown: {ex.Message}");
            if (!_leaving && runner.IsAwaitingInput)
            {
                _questionRefused = runner;
                EnsureTicking(true);
            }
        }
        finally
        {
            _questionDialogShowing = false;
            _openQuestion = null;
            if (ReferenceEquals(_askingFor, runner)) _askingFor = null;
            // Lets the claim go and, if this view left with the dialog up,
            // hands the question on NOW — after the dialog has closed.
            QuestionAskers.Done(runner, this);
        }
        // This view left and came back before the asking above had ended, so
        // its Loaded could not ask: it is asked now.
        if (leaves.IsCancellationRequested && !_leaving && runner.IsAwaitingInput) _ = AskQuestion(runner);
        // A question named while the last one's dialog was still closing (#1019).
        else if (!_leaving && runner.IsAwaitingInput && runner.QuestionNumber != _questionPut) _ = AskQuestion(runner);
    }

    /// <summary>
    /// Builds and shows the question <paramref name="runner"/> is waiting on
    /// now, its turn having come, and sends the answer. Throws when another
    /// dialog took the window's one place: the caller's turn waits for it.
    /// </summary>
    private async System.Threading.Tasks.Task<bool> PutTheQuestionAsync(ScriptRunner runner)
    {
        int asked = _questionPut = runner.QuestionNumber;
        try
        {
            if (runner.NamedQuestion is { } named
                && WebsiteAddressQuestion.For(named, Website.CourseCode, Website.Section) is { } address)
            {
                await AskForAnAddressAsync(runner, address, asked);
                return true;
            }
            if (CredentialRequests.For(runner.NamedQuestion?.Id) is { } req) await AskForACredentialAsync(runner, req, asked);
        }
        catch
        {
            _openQuestion = null;   // it never came up
            throw;
        }
        return true;
    }

    /// <summary>
    /// The dialog for a token, Cloudflare's account ID or another name for a
    /// GitHub repository. One that cannot be made ends the task: the script is
    /// sitting on its question, and nobody could answer it.
    /// </summary>
    private async System.Threading.Tasks.Task AskForACredentialAsync(ScriptRunner runner, CredentialRequest req, int asked)
    {
        ActivityTrail.Note(ActivityTrail.Event.AskedForACredential, $"asked for the {req.FieldLabel}");
        ContentDialog dialog;
        Func<string> getAnswer;
        try
        {
            (dialog, getAnswer) = MakeTheCredentialDialog(req, runner.SuggestedAnswer);
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"The dialog for {req.Name} could not be made: {problem}");
            runner.EndAtAQuestionWithNoDialog(req.Name);
            return;
        }
        _openQuestion = dialog;
        ContentDialogResult result = await dialog.ShowAsync();
        // Cancel lets the script's own clean-up run; a dialog closed because
        // this view left sends nothing: the question was handed on.
        switch (QuestionAskers.WhatToDo(result == ContentDialogResult.Primary, _leaving, StillAsks(runner, asked)))
        {
            case QuestionAskers.Answer.Send: runner.SendLine(getAnswer()); break;
            case QuestionAskers.Answer.Cancel when req.StopButton is not null: StopDeploying(runner, req.Name); break;
            case QuestionAskers.Answer.Cancel: runner.CancelPendingQuestion(); break;
        }
    }

    /// <summary>The dialog a credential is asked for in, and what reads its box.</summary>
    private (ContentDialog Dialog, Func<string> Answer) MakeTheCredentialDialog(CredentialRequest req, string suggested)
    {
        var panel = CredentialRequestPanel.Build(req);

        // The label above the field says what it is; the field's own
        // placeholder says what to do, rather than repeating the label back
        // (mac parity: CredentialRequestSheet).
        var fieldColumn = new StackPanel { Spacing = 4 };
        fieldColumn.Children.Add(new TextBlock { Text = req.FieldLabel });
        string placeholder = req.FieldPlaceholder.Length > 0 ? req.FieldPlaceholder : req.FieldLabel;
        Control inputControl;
        Func<string> getAnswer;
        if (req.IsSecret)
        {
            var pw = new PasswordBox { PlaceholderText = placeholder, Password = suggested };
            inputControl = pw;
            getAnswer = () => pw.Password;
        }
        else
        {
            var tb = new TextBox { PlaceholderText = placeholder, Text = suggested };
            inputControl = tb;
            getAnswer = () => tb.Text;
        }
        // Named by the label printed above it, as the mac's credential field
        // is (#1012, #1020): the placeholder is a hint and goes when the
        // teacher types.
        AutomationProperties.SetName(inputControl, req.FieldLabel);
        AutomationProperties.SetAutomationId(inputControl, "credentialField");
        fieldColumn.Children.Add(inputControl);
        panel.Children.Add(fieldColumn);

        var dialog = new ContentDialog
        {
            Title = req.Title,
            Content = panel,
            PrimaryButtonText = "Continue",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        DialogHelp.Give(dialog, DialogHelpPages.ForCredential(req.Name));
        if (req.GoOnButton is { } goOn) dialog.PrimaryButtonText = goOn;
        if (req.StopButton is { } stop) dialog.CloseButtonText = stop;
        // An empty box saves nothing and stops the deploy, so Continue waits
        // for a token (the mac's sheet does too).
        if (inputControl is PasswordBox token)
        {
            void GreyContinue() => DialogButtons.EnablePrimary(dialog, token.Password.Trim().Length > 0);
            token.PasswordChanged += (_, _) => GreyContinue();
            GreyContinue();
        }
        inputControl.Loaded += (_, _) => inputControl.Focus(FocusState.Programmatic);
        return (dialog, getAnswer);
    }

    /// <summary>
    /// The dialog for a Netlify address a deploy stopped to ask for (#1019),
    /// opened by the question's name.
    /// </summary>
    private async System.Threading.Tasks.Task AskForAnAddressAsync(ScriptRunner runner, WebsiteAddressQuestion question, int asked)
    {
        ActivityTrail.Note(ActivityTrail.Event.AskedForACredential, $"asked for the {WebsiteAddress.AddressLabel}");
        var (dialog, field) = WebsiteAddressDialog.Make(question, XamlRoot);
        _openQuestion = dialog;
        ContentDialogResult pressed = await dialog.ShowAsync();
        switch (QuestionAskers.WhatToDo(pressed == ContentDialogResult.Primary, _leaving, StillAsks(runner, asked)))
        {
            case QuestionAskers.Answer.Send: runner.SendLine(field.Address); break;
            case QuestionAskers.Answer.Cancel: StopDeploying(runner, question.QuestionId); break;
        }
    }

    /// <summary>Whether the run still waits at the question a dialog was opened for, and not at the next one.</summary>
    private static bool StillAsks(ScriptRunner runner, int asked) => runner.IsAwaitingInput && runner.QuestionNumber == asked;

    /// <summary>
    /// Stop Deploying (#1019, <c>websiteAddress.duringADeploy.stopDeploying</c>):
    /// the whole run stops, and "Stop the deploy?" is not asked over it. A
    /// question with no way out of its own is sent nothing.
    /// </summary>
    private void StopDeploying(ScriptRunner runner, string questionId)
    {
        if (runner.StopDeployingAtTheQuestion(questionId)) return;
        if (ReferenceEquals(runner, _runner)) StopTheTask();
        else runner.CancelByUser();
    }

    // ---- Details disclosure ----------------------------------------------

    /// <summary>Smoke-test entry: open the details pane the way the button does.</summary>
    public void ExpandDetailsForAutomation() => ToggleDetails(true);

    private void Disclosure_Click(object sender, RoutedEventArgs e) => ToggleDetails(!_detailsOpen);

    private void ToggleDetails(bool open)
    {
        _detailsOpen = open;
        ConsolePane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DisclosureChevron.Glyph = open ? Glyphs.ChevronDown : Glyphs.ChevronRight;
        DisclosureLabel.Text = TaskDetailsWording.For(open);
        _renderedTranscriptVersion = -1;
        Render();
    }

    /// <summary>
    /// The console's own Stop, under its text: the same path as Cancel
    /// (#1009's review, ruled: stopping a deploy asks first by every route), so
    /// a deploy asks "Stop the deploy?", is swept by the section's
    /// <c>CancelDeploy</c> and ends "Cancelled"; a preview still stops at once.
    /// </summary>
    private void ConsoleStop_Click(object sender, RoutedEventArgs e) => _ = PressCancelAsync();

    private string? _publishedFolder;

    private void TaskCancel_Click(object sender, RoutedEventArgs e) => _ = PressCancelAsync();

    // ---- Stopping, by click, by UI Automation and by Escape (#1009) ---------

    /// <summary>
    /// Gives the visible Cancel the Escape key (#1009, the mac's #988): a
    /// <c>KeyboardAccelerator</c> on the button itself, which WinUI shows in
    /// the button's tooltip ("Cancel (Esc)"), and no hidden control or key
    /// handler anywhere. Called once by a section's view; the New Course
    /// wizard's panel keeps Escape for its dialog (#979).
    /// </summary>
    /// <remarks>
    /// An app accelerator with no <c>ScopeOwner</c> is looked for only after
    /// the key has bubbled from the focused element to the root unhandled
    /// (Microsoft, "Keyboard accelerators", Resolving accelerators), so a
    /// control that uses Escape itself (an open flyout, a dialog, a list's
    /// drop-down) has it first. The key is then decided as it arrives
    /// (<see cref="StopKey.GoesToCancel"/>). <c>Handled</c> is set whatever
    /// is decided: an accelerator left unhandled goes on to press the button
    /// through its Invoke pattern, which would stop the task from a text box.
    /// </remarks>
    public void GiveCancelTheEscapeKey()
    {
        var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escape.Invoked += (pressed, args) =>
        {
            args.Handled = true;
            bool goesToCancel = StopKey.GoesToCancel(
                cancelIsShown: !IsCovered && IsOnScreen(TaskCancelButton),
                taskIsRunning: TaskIsUnderWay,
                aDialogIsOpen: Plantoir.Services.DialogGate.IsOpen(XamlRoot),
                anEditableTextBoxHasTheFocus: IsEditableText(XamlRoot is { } root ? FocusManager.GetFocusedElement(root) : null));
            if (goesToCancel) _ = PressCancelAsync();
        };
        TaskCancelButton.KeyboardAccelerators.Add(escape);
    }

    /// <summary>An editable text box: the key is its own. Read-only text (the console's output) is not one.</summary>
    internal static bool IsEditableText(object? focused) => focused switch
    {
        TextBox box => !box.IsReadOnly,
        PasswordBox => true,
        RichEditBox rich => !rich.IsReadOnly,
        _ => false,
    };

    /// <summary>Whether an element and every one of its parents is shown.</summary>
    private static bool IsOnScreen(UIElement element)
    {
        DependencyObject? at = element;
        while (at is not null)
        {
            if (at is UIElement shown && shown.Visibility != Visibility.Visible) return false;
            at = VisualTreeHelper.GetParent(at);
        }
        return true;
    }

    /// <summary>
    /// The panel's Cancel, however it was pressed. A preview, or a task whose
    /// question is off, stops at once; a deploy asks "Stop the deploy?" first
    /// (<see cref="StopQuestionAsking"/>).
    /// </summary>
    private async System.Threading.Tasks.Task PressCancelAsync()
    {
        if (_openStopQuestion is not null) return;
        var asking = new StopQuestionAsking(_stopQuestion, App.Settings);
        if (asking.PressCancel(TaskIsUnderWay))
        {
            StopTheTask();
            return;
        }
        if (asking.IsAsking && asking.Question is { } question) await AskBeforeStoppingAsync(asking, question);
    }

    /// <summary>
    /// The one rule this panel's stopping decides by (#1009's reviews): the
    /// shown task is under way (running, or between its build and its deploy)
    /// and not already cancelled, or the whole deploy run is still going (the
    /// gap between two destinations), as
    /// <see cref="MultiDestinationDeployRunner.ShownTaskIsUnderWay"/> says.
    /// The key, a click, the console's Stop, the question's Stop Deploy, the
    /// Cancel row's showing and the question's taking down all read it.
    /// Nothing can be stopped once every place has the new website (#1136).
    /// </summary>
    private bool TaskIsUnderWay => !CancelIsGrey && MultiDestinationDeployRunner.ShownTaskIsUnderWay(_runner, _multiRunner);

    /// <summary>Every place the deploy goes to has the new website (#1136, ruling 350.3, <c>stopQuestions.tooLateToCancel</c>).</summary>
    private bool CancelIsGrey => _deployRun is { EveryPlaceHasTheNewWebsite: true };

    private void StopTheTask()
    {
        // Once per run: a held Escape repeats (Microsoft: an accelerator
        // auto-repeats, and that cannot be changed), and a second stop of a
        // run already stopping does nothing a teacher asked for.
        if (_runner is { } runner)
        {
            if (_stopSentTo is { } sent && ReferenceEquals(sent.Runner, runner) && sent.StartedAt == runner.StartedAt) return;
            _stopSentTo = (runner, runner.StartedAt);
        }
        if (OnCancel is not null)
        {
            OnCancel.Invoke();
        }
        else
        {
            _runner?.CancelByUser();
        }
    }

    /// <summary>
    /// "Stop the deploy?": Stop Deploy is the default, so Enter stops (the
    /// mac's ruling 1, plain, not destructive), and Cancel is WinUI's Close
    /// button, rightmost, which Escape presses (Windows' own order, ruled on
    /// #979). The box counts only with Stop Deploy; Cancel remembers nothing.
    /// </summary>
    private async System.Threading.Tasks.Task AskBeforeStoppingAsync(StopQuestionAsking asking, StopQuestion question)
    {
        if (XamlRoot is null || Plantoir.Services.DialogGate.IsOpen(XamlRoot))
        {
            asking.ChooseCancel();
            return;
        }
        var dontAskAgain = new CheckBox { Content = StopQuestionWording.DontAskAgain, IsChecked = false };
        AutomationProperties.SetAutomationId(dontAskAgain, "stopQuestionDontAskAgain");
        var content = new StackPanel();
        content.Children.Add(FormBuilders.DialogExplanation(StopQuestionWording.Message(question)));
        content.Children.Add(dontAskAgain);
        var dialog = new ContentDialog
        {
            Title = StopQuestionWording.Title(question),
            Content = content,
            PrimaryButtonText = StopQuestionWording.StopButton(question),
            CloseButtonText = StopQuestionWording.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        // A held Escape: the press that asked repeats while the key is held
        // (Microsoft: an accelerator auto-repeats), and a repeat reaching the
        // open question pressed its Cancel (measured in the VM, 1 run in 3).
        // The question takes Escape only as a fresh press: a repeat
        // (KeyStatus.WasKeyDown) is swallowed on its way down, as TickTable
        // swallows a held Space's. On the visible question itself, for its
        // own key; every other key, and a fresh Escape, is the dialog's as
        // before.
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape && args.KeyStatus.WasKeyDown) args.Handled = true;
        };
        _openStopQuestion = dialog;
        _stopAsking = asking;
        try
        {
            var result = await dialog.ShowAsync();
            if (!asking.IsAsking) return;   // the task ended, or the view left, under it
            if (result == ContentDialogResult.Primary)
            {
                asking.DontAskAgain = dontAskAgain.IsChecked == true;
                _ = asking.ChooseStop();   // the setting's step goes on off this thread (#949 E1d)
                if (TaskIsUnderWay) StopTheTask();
            }
            else
            {
                asking.ChooseCancel();
            }
        }
        catch (Exception ex)
        {
            // Not shown (another dialog opened in the same beat): nothing stops.
            App.LogDiagnostic($"The stop question could not be shown: {ex.Message}");
            asking.ChooseCancel();
        }
        finally
        {
            _openStopQuestion = null;
            _stopAsking = null;
        }
    }

    // ---- Cloudflare has no room for another website (#723) ------------------

    /// <summary>The run whose message is up, so that the old websites are read once as it appears.</summary>
    private (ScriptRunner Runner, DateTime? StartedAt)? _fullAccountShownFor;

    /// <summary>The list or the question, while the teacher is deleting an old website.</summary>
    private DeleteAnOldWebsiteDialog? _oldWebsiteDialog;

    /// <summary>The working folder whose old websites are offered, set by the section's view.</summary>
    internal Func<string?>? WorkingFolder { get; set; }

    /// <summary>What the message's Done does, set by the section's view: takes this ending off the screen.</summary>
    internal Action? OnDoneWithTheFullAccount { get; set; }

    /// <summary>A button whose words wrap where there is no room for them on one line.</summary>
    private static void Titled(Button button, string words)
    {
        button.Content = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        AutomationProperties.SetName(button, words);
    }

    /// <summary>
    /// Puts the message's title in place of the heading and its outcome mark,
    /// with <paramref name="paragraphs"/> in the ordinary colour and the three
    /// buttons; null draws none of it.
    /// </summary>
    private void ShowTheFullAccount(string? paragraphs)
    {
        bool shows = paragraphs is not null;
        FullAccountButtons.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        PhaseText.Visibility = shows ? Visibility.Collapsed : Visibility.Visible;
        OutcomeDetail.Opacity = shows ? 1 : 0.8;
        if (!shows || _runner is not { } runner)
        {
            _fullAccountShownFor = null;
            return;
        }
        TitleText.Text = FullCloudflareAccountWording.MessageTitle;
        OutcomeIcon.Visibility = Visibility.Collapsed;
        OutcomeMark.Visibility = Visibility.Collapsed;
        Bar.Visibility = Visibility.Collapsed;
        OutcomeDetail.Text = paragraphs;
        OutcomeDetail.Visibility = Visibility.Visible;
        var shownFor = (runner, runner.StartedAt);
        if (_fullAccountShownFor == shownFor) return;
        _fullAccountShownFor = shownFor;
        _ = OfferTheOldWebsitesAsync();
    }

    /// <summary>
    /// Delete an Old Website… is greyed when there is none (the contract's
    /// <c>deleteAnOldWebsiteIsGreyedWhen</c>), until that is known, and while
    /// one is being deleted.
    /// </summary>
    private async Task OfferTheOldWebsitesAsync()
    {
        DeleteAnOldWebsiteButton.IsEnabled = false;
        var asked = _fullAccountShownFor;
        if (asked is null || WorkingFolder?.Invoke() is not { } folder) return;
        bool any = await Task.Run(() => OldWebsites.In(folder).Count > 0);
        // Another run's message, or none, by now: that one reads its own.
        if (_fullAccountShownFor != asked) return;
        DeleteAnOldWebsiteButton.IsEnabled = any && _oldWebsiteDialog is null;
    }

    private void OpenCloudflare_Click(object sender, RoutedEventArgs e) =>
        Plantoir.Services.ExternalLinks.Open(new Uri(FullCloudflareAccountWording.OpenCloudflareAddress));

    private async void DeleteAnOldWebsite_Click(object sender, RoutedEventArgs e)
    {
        if (_oldWebsiteDialog is not null || WorkingFolder?.Invoke() is not { } folder) return;
        var askedFrom = _fullAccountShownFor;
        var dialog = new DeleteAnOldWebsiteDialog(() => XamlRoot, () => !_leaving && XamlRoot is not null && _fullAccountShownFor == askedFrom);
        _oldWebsiteDialog = dialog;
        DeleteAnOldWebsiteButton.IsEnabled = false;
        try
        {
            await dialog.RunAsync(folder);
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"Delete an Old Website ended: {problem.Message}");
        }
        finally
        {
            _oldWebsiteDialog = null;
            await OfferTheOldWebsitesAsync();
        }
    }

    private void FullAccountDone_Click(object sender, RoutedEventArgs e) => OnDoneWithTheFullAccount?.Invoke();

    private void FolderResult_Click(object sender, RoutedEventArgs e)
    {
        if (_publishedFolder is { } folder) FolderActions.ShowInFileExplorer(folder);
    }

    /// <summary>
    /// Opens the section's deployed folder in the browser (#889), set by the
    /// section's window, which knows the course; null, and no button, where
    /// no section owns this view.
    /// </summary>
    internal Func<Task>? OpenDeployedFolder
    {
        get => _openDeployedFolder;
        set
        {
            _openDeployedFolder = value;
            FolderResultBrowserButton.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
    private Func<Task>? _openDeployedFolder;

    private void FolderResultBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_openDeployedFolder is { } open) _ = open();
    }

    /// <summary>The Open in Browser button under a folder leg of a multi-destination deploy (#889).</summary>
    private Button? DestinationBrowserButton()
    {
        if (_openDeployedFolder is not { } open) return null;
        var button = new Button { Content = DeployedFolderWording.ResultButton };
        AutomationProperties.SetAutomationId(button, "destinationFolderBrowserButton");
        button.Click += (_, _) => _ = open();
        return button;
    }
}

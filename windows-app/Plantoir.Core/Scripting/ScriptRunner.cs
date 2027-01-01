using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace Plantoir.Core.Scripting;

/// <summary>
/// Runs one launcher script under a pseudo console and turns its output into
/// interface state: transcript, milestone progress, questions, outcomes.
///
/// Everything the interface learns arrives through <see cref="ReceiveOutput"/>
/// — tests feed simulated output through the same door. Progress is tracked
/// incrementally as output arrives, never by re-scanning the transcript on a
/// timer (the lesson of the blank-window saga).
/// </summary>
public sealed class ScriptRunner : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly SynchronizationContext? _ui;
    private ConPtyProcess? _process;
    private string _runFolder = "";
    private Thread? _readerThread;
    private Thread? _exitThread;
    // Which run is current (#1016 review): bumped by every start, and carried
    // by each finish posted, so a finish that
    // arrives after the next run has started (a build's late second finish
    // landing on its deploy leg) finishes nothing.
    private int _runNumber;
    // The run that is started and not yet finished, 0 when none. A finish
    // claims it in ONE step (compare and exchange to 0), so "is this still the
    // current run" and "has nobody finished it yet" cannot be split by a
    // start in between (second review of #1016).
    private int _unfinishedRun;
    // Completed by FinishRun with "succeeded" (#1016): what WaitUntilFinished
    // hands out, so a wait ends the moment the run does instead of at its
    // next 100 ms look. A new one for every run, made before IsRunning is set.
    private TaskCompletionSource<bool> _runEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // Volatile: a wait may ask from another thread than the one finishing the
    // run, and must see _endBeingTold once it has seen this go false.
    private volatile bool _isRunning;
    // The end of a run that is over but has not yet told everybody (#1142):
    // set before IsRunning goes false, null again once all are told. A wait
    // asked for in between is handed this, never "it is over".
    private volatile Task<bool>? _endBeingTold;
    // Puts back the line breaks ConPTY draws as cursor jumps (#661). One per
    // PROCESS: what it holds back (half an escape, whether the line has text)
    // belongs to the output of the process that printed it. Initialised here
    // as well as in Run, because tests feed ReceiveOutput on a runner that
    // never launched anything.
    private CursorMoveLineBreaks _lineBreaks = new();
    private readonly StringBuilder _pendingOutput = new();
    private readonly object _outputGate = new();
    // Held while a piece of output is read, so the finish waits for a piece
    // another thread is still reading. Always taken before _outputGate.
    private readonly object _receivingGate = new();
    private bool _flushScheduled;
    private string _unscannedOutput = "";
    private int _reachedMilestoneCount;
    private string _unscannedHealthOutput = "";
    private readonly List<Plantoir.Core.Models.SiteHealthFinding> _healthFindings = new();
    private readonly HashSet<string> _healthFindingsSeen = new(StringComparer.Ordinal);
    // The report file this run's caller named for its build (#899 Win-19):
    // its line is handed once, and the file is finished when the run ends.
    private PreflightReport? _preflightReport;
    // The run's PLANTOIR_DATED: and PLANTOIR_REPAIRED: lines, in the order
    // printed, held while its report goes to the preview step (#899 Win-20,
    // the mac's heldStepTrailLines): written once the step is made, dropped
    // otherwise, forgotten when the next run begins.
    private readonly List<string> _heldStepTrailLines = new();
    // The run's PLANTOIR_DEPLOY_REPLACED: lines (#1071 D2a, the mac's
    // deployReplacedLines), read here before the transcript hides them.
    private readonly List<string> _deployReplacedLines = new();

    /// <summary>The run's <c>PLANTOIR_DEPLOY_REPLACED:</c> lines, in the order printed; what its deploy's step reads.</summary>
    public IReadOnlyList<string> DeployReplacedLines => _deployReplacedLines.ToList();

    public TranscriptBuilder Transcript { get; private set; } = new();

    public bool IsRunning { get => _isRunning; private set => _isRunning = value; }
    public int? LastExitCode { get; private set; }
    public string? LaunchProblem { get; private set; }

    /// <summary>
    /// What a teacher never reads about a run that could not start: the
    /// launcher's file name, or the system's own description of the error
    /// (#928 items 8 and 9, the mac's <c>launchProblemDetail</c>). The
    /// section's preview writes it to the trail after the sentence
    /// (<c>preview could not start</c>); <see cref="LaunchProblem"/> names no
    /// file and carries no system text. Every run writes it itself as well
    /// (<c>run could not be launched</c>, #930), so a deploy, a set-up and the
    /// assistant's rebuild keep it too.
    /// </summary>
    public string? LaunchProblemDetail { get; private set; }

    /// <summary>The launch itself failed (a pseudo console that would not open, a process that would not start), in Plantoir's words for Windows.</summary>
    public const string CouldNotGetStarted =
        "Could not get started. Try again, or restart this computer if it happens again.";

    /// <summary>The launcher a run needs is not in the working folder; the file's name goes to <see cref="LaunchProblemDetail"/>.</summary>
    public const string FolderIsMissingAPiece =
        "This working folder is missing a piece it needs. Try choosing your working folder again from the File menu.";
    public DateTime LastOutputAt { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public bool IsAwaitingInput { get; private set; }

    /// <summary>
    /// The question the script named and waits at (#1019, <c>app-rules.json</c>
    /// → <c>scriptQuestions</c>); null while it asks nothing, and once it is
    /// answered. It stands from its line, before its prompt has been printed,
    /// so output does not take it away: only an answer, a stop, the next
    /// question or the end does.
    /// </summary>
    public ScriptQuestion? NamedQuestion { get; private set; }

    /// <summary>Whether what shows this run has a dialog for a question. A deploy's by default; a share of unit plans has its own.</summary>
    public Func<ScriptQuestion, bool> HasADialogFor { get; init; } = question => question.HasADialogInATask;

    /// <summary>
    /// The name of the question that ended this run, because there is no dialog
    /// to answer it in (<c>app-rules.json</c> → <c>scriptQuestions.deployWithNoSheet</c>);
    /// null for every other run.
    /// </summary>
    public string? QuestionWithNoDialog { get; private set; }

    /// <summary>This run is one place of a section's deploy, its build included: ended by a question with no dialog, it says so in the contract's words.</summary>
    public bool IsPartOfADeploy { get; init; }

    /// <summary>Goes up with every question put, so a dialog can tell its own from the next one.</summary>
    public int QuestionNumber { get; private set; }

    /// <summary>The answers the teacher gave before this run (#1019); null when none was asked for. This runner's own, never shared with another place of the same deploy (<see cref="HeldAnswers.Copy"/>). Set before the run, and kept from a build to its deploy.</summary>
    public HeldAnswers? Answers { get; set; }

    /// <summary>The question read without echo whose held answer waits for its prompt; null when none does.</summary>
    private string? _waitsForItsPrompt;

    /// <summary>What is typed to the script, for a test that has no script.</summary>
    internal Action<string>? TypedForTests { get; set; }

    public string SuggestedAnswer { get; private set; } = "";
    public string PendingCancelToken { get; private set; } = "";
    public bool WasCancelled { get; private set; }
    public bool WasStoppedByUser { get; private set; }

    // ---- "Closed for a deploy" (#436, mac #433's stack review) ------------

    /// <summary>
    /// A preview that another program's deploy ended — an outside assistant's
    /// deploy_section, or a deploy set for later — rather than one that failed.
    /// Decided once, as the run ends, BEFORE <see cref="LastExitCode"/> is set,
    /// so a view never shows the end as a failure first.
    /// </summary>
    public bool WasClosedForADeploy { get; private set; }

    /// <summary>
    /// Set by the section's view the moment its preview answers — the site is
    /// SERVING. A preview that ends before this is a failed build, whatever
    /// else is happening on the computer. Reset by <see cref="Run"/>.
    /// </summary>
    public bool HasBeenServing { get; set; }

    /// <summary>
    /// Told once, as a run that had been serving ends and the teacher did not
    /// stop it (#929, the mac's <c>whenAServedRunEndsByItself</c>): another
    /// program's deploy closed the preview, or its server ended. Set by the
    /// section's view when its page first answers, to hand back what the
    /// preview held. Let go of at the run's end, and by <see cref="Run"/>.
    /// </summary>
    public Action? WhenAServedRunEndsByItself { get; set; }

    /// <summary>
    /// Asked once as the run ends: does another program hold a build lease on
    /// this course right now? Set by the section's view; null means never.
    /// </summary>
    public Func<bool>? EndedForAnotherProgramsBuild { get; set; }

    /// <summary>The badge a closed-for-a-deploy preview shows instead of a failure (the mac's words).</summary>
    public const string ClosedForADeployOutcome = "Closed for a deploy";

    /// <summary>
    /// What <c>build_site.stop_preview_serving</c> leaves in a serving preview's
    /// output on THIS platform: Python's own CalledProcessError sentence for the
    /// node server it ended. Windows has no SIGKILL, so the stop is
    /// <c>os.kill(pid, SIGTERM)</c> — TerminateProcess with exit code 15 — and
    /// the server's <c>check=True</c> parent prints "returned non-zero exit
    /// status 15." MEASURED on this PC (Python 3.14, Windows 11 26200) with the
    /// same kill the stop uses; the mac's marker is "died with
    /// &lt;Signals.SIGKILL: 9&gt;". Read, not added — the launchers are unchanged.
    /// </summary>
    public const string KilledServerMarker = "returned non-zero exit status 15.";

    /// <summary>
    /// Whether a preview's end is "Closed for a deploy" rather than a failure.
    /// ALL of: it ended non-zero and not by the teacher; it had been SERVING;
    /// its output shows the server ended the way the stop ends it; and another
    /// program holds a build lease on the section. PURE.
    /// </summary>
    /// <remarks>
    /// The residual: a lease that names no section holds every one, so
    /// coinciding work on the whole course could mask this section's own
    /// serving failure of exactly that shape. Accepted; the output stays one
    /// click away.
    /// </remarks>
    public static bool EndIsAClosingForADeploy(int exitCode, bool wasStoppedByUser, bool wasCancelled,
                                               bool hasBeenServing, string output, bool anotherProgramIsBuilding) =>
        exitCode != 0 && !wasStoppedByUser && !wasCancelled && hasBeenServing &&
        output.Contains(KilledServerMarker, StringComparison.Ordinal) && anotherProgramIsBuilding;

    private IReadOnlyList<string> _runArguments = Array.Empty<string>();

    /// <summary>
    /// True for the span between one script on this runner exiting and the
    /// NEXT one being launched on it — set only by
    /// <see cref="MultiDestinationDeployRunner"/>'s build-then-deploy leg,
    /// which reuses one runner for both scripts. Without this,
    /// <see cref="IsRunning"/> goes false the instant the build exits and
    /// stays false until <c>Run</c> is called again for the deploy, and
    /// <c>TaskProgressView</c> — which only ever checks <c>IsRunning</c> —
    /// reads that gap as "finished" and flashes the outcome badge for the
    /// span before the caller's wait on <see cref="WaitUntilFinished"/>
    /// resumes (a post to the window's thread since #1016). Mirrors the mac's `ScriptRunner.isBetweenPhases` (row 318b).
    /// Reset to false at the top of every <see cref="Run"/>, the same as
    /// <see cref="WasCancelled"/> and <see cref="WasStoppedByUser"/>.
    /// </summary>
    private bool _isBetweenPhases;
    public bool IsBetweenPhases
    {
        get => _isBetweenPhases;
        set { _isBetweenPhases = value; Notify(); }
    }

    /// <summary>
    /// The run is under way: its script is running, or it is between the
    /// build and the deploy of one leg (<see cref="IsBetweenPhases"/>). The
    /// one rule for "can this still be stopped?" (#1009's review, the mac's
    /// <c>isRunning || isBetweenPhases</c>): the task panel's Cancel, its
    /// key, its stop question and <see cref="MultiDestinationDeployRunner.Cancel"/>
    /// all read this, never <see cref="IsRunning"/> alone, so a stop that
    /// lands in the gap still asks and still stops.
    /// </summary>
    public bool IsUnderWay => IsRunning || IsBetweenPhases;
    public string StepDetail { get; private set; } = "";
    public string? CustomDomainForLinks { get; set; }

    private IReadOnlyList<TaskMilestone> _milestones = Array.Empty<TaskMilestone>();
    public IReadOnlyList<TaskMilestone> Milestones
    {
        get => _milestones;
        set
        {
            _milestones = value;
            _reachedMilestoneCount = 0;
            _unscannedOutput = "";
            Notify(nameof(MilestonesReached));
            Notify(nameof(ProgressFraction));
            Notify(nameof(CurrentMilestoneLabel));
            Notify(nameof(StepDescription));
        }
    }

    private string _launchedScriptName = "";

    /// <summary>
    /// The launcher and all it starts are held together (#992,
    /// <see cref="LauncherTree"/>): the run is over only once every one of them
    /// has gone, however the launcher itself ended, so what follows it (putting
    /// a share of unit plans back) never meets a program of it still at work.
    /// Off for every other run.
    /// </summary>
    public bool HoldsItsTree { get; init; }

    /// <summary>False when some program of the last run could not be ended in time: nothing may be started beside it.</summary>
    internal bool ItsTreeHasGone { get; private set; } = true;

    /// <summary>
    /// Set for a later try at a stopped share whose last one failed (#992, the
    /// mac's <c>isRecordedOnlyIfItSucceeds</c>): it is on the trail and in the
    /// problem report's records only if it succeeds. Offline there is one every
    /// three minutes.
    /// </summary>
    public bool IsRecordedOnlyIfItSucceeds { get; set; }

    /// <summary>
    /// Told each line of the output once it is whole, and at the run's end the
    /// line it left unfinished, before the run is over: how a share of unit
    /// plans reads its own machine lines (<see cref="PlanShareRunner"/>).
    /// </summary>
    internal Action<string>? EachLine { get; set; }

    public ScriptRunner(SynchronizationContext? uiContext = null)
    {
        _ui = uiContext ?? SynchronizationContext.Current;
    }

    // ---- Launch ---------------------------------------------------------

    /// <summary>
    /// One argument as a Windows command line must carry it so the program
    /// reads it back unchanged - the rule CommandLineToArgvW and the C runtime
    /// (and so powershell.exe -File) read by. An argument with no space, tab or
    /// quote is passed as it is; any other, or an empty one, is quoted, every
    /// run of backslashes before a quote is doubled and the quote escaped, and
    /// the backslashes before the closing quote are doubled.
    ///
    /// <para>Until #749's third review this wrapped an argument holding a space
    /// in quotes and escaped nothing, so a saved folder like
    /// <c>C:\Sites\pub one\</c> reached deploy.ps1 as <c>C:\Sites\pub one"</c>
    /// (its last backslash escaped the closing quote), a tab split an
    /// argument in two, and an empty one vanished. deploy.ps1's own legs had
    /// the same fault, fixed there (documentation/12-windows-app.md →
    /// "Publishing: the destination is an argument").</para>
    /// </summary>
    public static string QuotedArgument(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"', '\n', '\v' }) < 0)
            return argument;
        var quoted = new StringBuilder("\"");
        int backslashes = 0;
        foreach (char character in argument)
        {
            if (character == '\\') { backslashes++; continue; }
            if (character == '"')
            {
                quoted.Append('\\', backslashes * 2 + 1).Append('"');
            }
            else
            {
                quoted.Append('\\', backslashes).Append(character);
            }
            backslashes = 0;
        }
        quoted.Append('\\', backslashes * 2).Append('"');
        return quoted.ToString();
    }

    /// <summary>
    /// Runs &lt;workingDirectory&gt;\&lt;scriptName&gt; via Windows PowerShell under a
    /// pseudo console (docker exec -it needs a real TTY). keepTranscript
    /// continues an earlier run's output so build-then-publish reads as one job.
    /// </summary>
    /// <param name="preflightReport">A preview's report file (#899 Win-19), named by the caller that passed
    /// <c>--report-preflight-changes</c>: the run hands its one report line to it, shows its sentences
    /// once its step is made, and finishes it when the run ends.</param>
    public void Run(string scriptName, IReadOnlyList<string> arguments, string workingDirectory,
                    bool keepTranscript = false, PreflightReport? preflightReport = null)
    {
        // A run that never starts never reads its report: it is finished at once.
        if (IsRunning) { preflightReport?.Finish(); return; }
        if (!keepTranscript) { Transcript = new TranscriptBuilder(); Notify(nameof(Transcript)); }
        LastExitCode = null;
        // Started by a handler of the last run's end: a wait is about this
        // run now, also when it cannot start (#1142).
        _endBeingTold = null;
        LaunchProblem = null;
        LaunchProblemDetail = null;
        WasCancelled = false;
        WasStoppedByUser = false;
        WasClosedForADeploy = false;
        HasBeenServing = false;
        WhenAServedRunEndsByItself = null;
        NamedQuestion = null;
        QuestionWithNoDialog = null;
        _waitsForItsPrompt = null;
        _runArguments = arguments.ToArray();
        _runFolder = workingDirectory;
        // IsBetweenPhases is cleared only once this run is running, or has
        // failed to start (#1009's review): cleared here, the next line's
        // notification would read as the run having ENDED between the build
        // and the deploy, and a stop question open across the change was taken
        // down while the deploy carried on.
        StepDetail = "";
        if (!keepTranscript)
        {
            _announcedPreviewAddress = null;
            _unfinishedPreviewLine = "";
            HasAnnouncedQuartzLaunch = false;
            ServerStartedAt = null;
            SiteLandedAt = null;
        }
        // Findings follow the transcript: a build-then-publish reads as one
        // job, so its folder problems do too. The half-line left over when the
        // previous process ended is dead either way.
        _unscannedHealthOutput = "";
        if (!keepTranscript)
        {
            _healthFindings.Clear();
            _healthFindingsSeen.Clear();
            Notify(nameof(HealthFindings));
            LinksChecklistMarker = null;
            ProblemsMarker = null;
            FolderNotOpened = null;
        }
        NotifyRunState();

        // The BACKSTOP for #473: every way into a build asks
        // ToolchainReadiness first and says why, before any lease is taken or
        // any question asked; this catches a way nobody thought of. Refuses
        // only a folder whose copy of the tools is RUNNING or FAILED — never
        // one no Reload ensured (tests, the marketing captures). Sets
        // LastExitCode as well as LaunchProblem, so nothing waiting on this
        // run — the preview's wait for its server, a deploy leg — waits for a
        // process that never started. A stop is never refused.
        if (!arguments.Contains("--stop") && Plantoir.Core.Models.ToolchainReadiness.Refusal(workingDirectory) is { } notReady)
        {
            LaunchProblem = notReady;
            LastExitCode = -1;
            Notify(nameof(LaunchProblem));
            Notify(nameof(LastExitCode));
            if (!IsRecordedOnlyIfItSucceeds)
                ActivityTrail.Note(ActivityTrail.Event.TaskFinished,
                    $"could not start {scriptName} — {notReady}");
            IsBetweenPhases = false;
            preflightReport?.Finish();
            return;
        }

        string scriptPath = Path.Combine(workingDirectory, scriptName);
        if (!File.Exists(scriptPath))
        {
            LaunchProblem = FolderIsMissingAPiece;
            // A task that never started still happened to the teacher — a
            // launch that fails silently is how a problem report arrives
            // carrying "the last 0 tasks" after three visible failures.
            LaunchProblemDetail = NoteItCouldNotBeLaunched(
                scriptName, ActivityTrail.NoSuchLauncher(scriptName));
            Notify(nameof(LaunchProblem));
            IsBetweenPhases = false;
            preflightReport?.Finish();
            return;
        }

        var commandLine = new StringBuilder("powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File ");
        commandLine.Append(QuotedArgument(scriptPath));
        foreach (string argument in arguments)
        {
            commandLine.Append(' ').Append(QuotedArgument(argument));
        }

        // When the app carries the native runtime (node, python, Quartz,
        // wrangler in its own folder), tell the launcher where it is: the
        // launcher then builds directly on this PC — no WSL2, no container,
        // no administrator rights. And always hand it the app's own trail
        // folder (#682), so a --state-dir run keeps the launcher's refusal
        // lines. Every launcher child must get both: see LauncherEnvironment
        // for the sweep that once did not. ConPTY merges these over the
        // inherited environment, the extra value winning.
        IReadOnlyDictionary<string, string> extraEnvironment = LauncherEnvironment.Current;

        try
        {
            // Wide, so a long machine line is not split on its way (#662).
            _process = ConPtyProcess.Start(commandLine.ToString(), workingDirectory,
                                           ConPtyProcess.LauncherColumns, rows: 30,
                                           extraEnvironment, KeepsTheOutputPipeOpenForTests, HoldsItsTree);
        }
        catch (Exception error)
        {
            LaunchProblem = CouldNotGetStarted;
            LaunchProblemDetail = NoteItCouldNotBeLaunched(
                scriptName, ActivityTrail.WhatTheSystemSaid(error));
            Notify(nameof(LaunchProblem));
            IsBetweenPhases = false;
            preflightReport?.Finish();
            return;
        }

        _runEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int thisRun = BeginRunNumber();
        IsRunning = true;
        IsBetweenPhases = false;
        StartedAt = DateTime.UtcNow;
        // A new process, so a new stage - even for a keepTranscript leg. Its
        // first line starts with no text of its own, whatever the previous
        // leg left unfinished in Transcript.CurrentLine (#661).
        _lineBreaks = new CursorMoveLineBreaks();
        _launchedScriptName = scriptName;
        _preflightReport = preflightReport;
        // "started preview.ps1 COMP 1" — the sentence a teacher would
        // recognise; Note() redacts the arguments on the way in.
        string argumentText = arguments.Count > 0 ? " " + string.Join(" ", arguments) : "";
        if (!IsRecordedOnlyIfItSucceeds)
            ActivityTrail.Note(ActivityTrail.Event.TaskStarted, $"started {scriptName}{argumentText}");
        NotifyRunState();

        var process = _process;
        var reading = new OutputReading();
        var readerThread = new Thread(() => ReadLoop(process, thisRun, reading)) { IsBackground = true };
        _readerThread = readerThread;
        readerThread.Start();

        // Watch the CHILD PROCESS handle directly. The ConPTY output pipe is
        // NOT reliably closed when the child exits — WSL leaves a background
        // process holding it open — so waiting on end-of-stream alone can hang
        // forever and the "Done" state would never appear. When the process
        // exits we close the pseudo console: what it still holds is passed on
        // and the reader comes to the end of the stream, and the reader
        // finishes the run (#1100), so the last line is never lost. On
        // Windows 11 24H2 and later the close returns at once, and the end of
        // the stream comes only when every program on that console has gone;
        // each is told to close. ExitWatch has the one last resort, for a
        // stream whose end never comes.
        _exitThread = new Thread(() => ExitWatch(process, thisRun, reading)) { IsBackground = true };
        _exitThread.Start();
    }

    /// <summary>The trail's line for a run that could not be launched, and the detail it keeps.</summary>
    private string NoteItCouldNotBeLaunched(string scriptName, string detail) =>
        IsRecordedOnlyIfItSucceeds ? detail : ActivityTrail.NoteRunCouldNotBeLaunched(scriptName, detail);

    /// <summary>
    /// Where a run's reader is, as its exit watcher sees it (#1100): waiting at
    /// the pipe with nothing there, or busy with what it has read. Written by
    /// the reader's thread and read by the watcher's.
    /// </summary>
    private sealed class OutputReading
    {
        private int _reads;
        private int _isWaiting;

        /// <summary>Set once the reader has come to the end of the stream.</summary>
        internal readonly ManualResetEventSlim Ended = new();

        /// <summary>How many reads have begun.</summary>
        internal int Reads => Volatile.Read(ref _reads);

        /// <summary>Whether the reader is at the pipe now, waiting for something to be there.</summary>
        internal bool IsWaiting => Volatile.Read(ref _isWaiting) == 1;

        internal void GoesToThePipe()
        {
            Interlocked.Increment(ref _reads);
            Volatile.Write(ref _isWaiting, 1);
        }

        internal void HasWhatItWaitedFor() => Volatile.Write(ref _isWaiting, 0);
    }

    private void ReadLoop(ConPtyProcess process, int runNumber, OutputReading reading)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        var buffer = new byte[8192];
        var chars = new char[16384];
        while (true)
        {
            BeforeEachOutputReadForTests?.Invoke();
            reading.GoesToThePipe();
            int count = process.ReadOutput(buffer);
            reading.HasWhatItWaitedFor();
            if (count <= 0) break;
            int charCount = decoder.GetChars(buffer, 0, count, chars, 0);
            BufferOutput(new string(chars, 0, charCount));
        }
        // End of stream: everything the script said has been read, so the run
        // may finish. Every run that can be read to its end finishes here.
        reading.Ended.Set();
        process.WaitForExit(10_000);
        int exitCode = process.ExitCode ?? -1;
        process.EndWhatIsLeft();          // of a launcher whose tree is held (#992)
        Post(() => FinishRunNumber(runNumber, exitCode));
    }

    private void ExitWatch(ConPtyProcess process, int runNumber, OutputReading reading)
    {
        process.WaitForExit(-1);          // block until the child actually exits
        int exitCode = process.ExitCode ?? -1;
        process.EndWhatIsLeft();          // of a launcher whose tree is held (#992): what it started may have outlived it
        process.ClosePty();               // the reader reads what is left, then its end of stream finishes the run
        if (!TheOutputStaysOpenWithNothingInIt(runNumber, reading)) return;
        Post(() =>
        {
            _outputWasHeldOpen = Volatile.Read(ref _unfinishedRun) == runNumber;
            FinishRunNumber(runNumber, exitCode);
        });
    }

    /// <summary>
    /// The last resort (#1100's review): the script has gone and its console is
    /// closed, but the output pipe never ends, because some other program holds
    /// its writing end. One can by accident: Windows makes a copy of that end
    /// that new programs take with them, for the moment the console is being
    /// made. Without this the run would show as running for as long as that
    /// program lives, and Cancel could not end it.
    ///
    /// <para>True only when the reader has been waiting at an empty pipe for
    /// <see cref="QuietSecondsBeforeTheLastResort"/> looks in a row, a second
    /// apart (five once the teacher has asked it to stop): each thing read
    /// starts the count again, and a reader that is merely slow is not waiting
    /// at the pipe, so what the script said last is never left unread. Nothing
    /// tells Plantoir that another program holds the pipe, so there is no event
    /// to wait for; looks are counted, not the clock, so a computer that slept
    /// has not been quiet. False once the run has finished in any other way.</para>
    /// </summary>
    private bool TheOutputStaysOpenWithNothingInIt(int runNumber, OutputReading reading)
    {
        int quietLooks = 0;
        int readsSeen = reading.Reads;
        while (!reading.Ended.Wait(TimeSpan.FromSeconds(1)))
        {
            if (Volatile.Read(ref _unfinishedRun) != runNumber) return false;
            int reads = reading.Reads;
            if (reading.IsWaiting && reads == readsSeen) quietLooks++;
            else quietLooks = 0;
            readsSeen = reads;
            bool wasAskedToStop = WasStoppedByUser || WasCancelled;
            int enough = wasAskedToStop
                ? Math.Min(QuietSecondsOnceAskedToStop, QuietSecondsBeforeTheLastResort)
                : QuietSecondsBeforeTheLastResort;
            if (quietLooks >= enough) return true;
        }
        return false;
    }

    /// <summary>How long an ended script's output stays quiet and open before the run finishes without its end (#1100).</summary>
    internal int QuietSecondsBeforeTheLastResort { get; init; } = 30;

    /// <summary>The same once the teacher has pressed Cancel or Stop.</summary>
    private const int QuietSecondsOnceAskedToStop = 5;

    /// <summary>Whether the run now finishing ended by the last resort: its trail line says so.</summary>
    private bool _outputWasHeldOpen;

    /// <summary>#1100: a test keeps the output pipe's writing end open, as a program that inherited it does.</summary>
    internal bool KeepsTheOutputPipeOpenForTests { get; init; }

    /// <summary>The current run's process, for a test to wait on.</summary>
    internal ConPtyProcess? ProcessForTests => _process;

    /// <summary>#1100: a test holds the reader back here, as a busy computer can.</summary>
    internal Action? BeforeEachOutputReadForTests { get; set; }

    /// <summary>Makes the next run the current one and returns its number.</summary>
    private int BeginRunNumber()
    {
        // What the previous run held for its step is never this run's
        // (#899 Win-20, the mac's forgetWhatThePreviousRunSaid).
        _heldStepTrailLines.Clear();
        _deployReplacedLines.Clear();
        int number = Interlocked.Increment(ref _runNumber);
        Volatile.Write(ref _unfinishedRun, number);
        return number;
    }

    /// <summary>The number of the current (or last) run; tests post stale finishes with an older one.</summary>
    internal int CurrentRunNumber => Volatile.Read(ref _runNumber);

    /// <summary>
    /// Finishes run <paramref name="runNumber"/> if it is still the current
    /// run, and does nothing if another has started since (#1016 review):
    /// the reader's finish of a run already force-finished
    /// (<see cref="WaitUntilFinishedOrKill"/>) can arrive after a deploy leg
    /// has started on this runner. Without the
    /// check it finished the deploy with the build's exit code, disposed the
    /// deploy's process and let its leg report success.
    /// </summary>
    internal void FinishRunNumber(int runNumber, int exitCode) => FinishRun(runNumber, exitCode);

    /// <summary>Coalesces chunks so the interface never redraws per byte (0.15 s cadence).</summary>
    private void BufferOutput(string text)
    {
        bool schedule;
        lock (_outputGate)
        {
            _pendingOutput.Append(text);
            schedule = !_flushScheduled;
            _flushScheduled = true;
        }
        if (schedule)
            Task.Delay(150).ContinueWith(_ => Post(FlushBufferedOutput));   // timed: how often the console is redrawn
    }

    private void FlushBufferedOutput()
    {
        // A runner with no window has no one thread to take turns on: without
        // this the run could be over between the taking and the reading, and
        // the script's last line was lost.
        lock (_receivingGate)
        {
            string text;
            lock (_outputGate)
            {
                text = _pendingOutput.ToString();
                _pendingOutput.Clear();
                _flushScheduled = false;
            }
            if (text.Length > 0) ReceiveOutput(text);
        }
    }

    // ---- The single entry point -----------------------------------------

    /// <summary>Feed output into the runner — the process does, and so do tests.</summary>
    /// <remarks>
    /// The FIRST thing done to it is <see cref="CursorMoveLineBreaks"/> (#661):
    /// under ConPTY a blank line in the first screenful arrives as a cursor
    /// jump, and the stripper would glue the lines either side of it into one
    /// — in the console, in the saved transcript, in the dialogs' facts, and in
    /// a PLANTOIR_HEALTH line that then no longer parses. Every reader below
    /// sees the restored breaks, and none keeps a copy from before the stage.
    /// </remarks>
    public void ReceiveOutput(string text) => ReceiveProcessedOutput(_lineBreaks.Process(text));

    private void ReceiveProcessedOutput(string text)
    {
        Transcript.Append(text);
        AdvanceMilestones(text);
        CollectHealthFindings(text);
        // Capture the announced preview address the instant it is printed. It
        // appears early (before the build), so by the time the site is serving
        // it has long scrolled out of the recent-text window — relying on that
        // window left the app polling the wrong host port when a second folder
        // got a different port block, and its preview never appeared (issue 7).
        CapturePreviewAddress(text);
        LastOutputAt = DateTime.UtcNow;
        TypeWhatWaitedForThisPrompt();
        Notify(nameof(Transcript));
    }

    /// <summary>
    /// Make a runner that never launched anything LOOK like one in the middle
    /// of a task, so the marketing captures photograph the real progress view
    /// instead of a blank one.
    ///
    /// Capture-only: nothing in the product calls it. Without it the staged
    /// window rendered neither branch of <c>TaskProgressView.Render</c> — no
    /// step counter and no plain-language line — which made the Windows
    /// "progress" screenshot contradict its own caption ("Progress is
    /// described in words") by showing no words at all. The quiet seconds are
    /// backdated deliberately: four is what makes the view show its
    /// "still working…" timer, which is the state worth photographing.
    /// </summary>
    public void StageAsRunningForCapture(IReadOnlyList<TaskMilestone> milestones,
                                         string output,
                                         int quietSeconds = 4)
    {
        Milestones = milestones;
        _runEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        BeginRunNumber();
        IsRunning = true;
        StartedAt = DateTime.UtcNow;
        ReceiveOutput(output);
        LastOutputAt = DateTime.UtcNow.AddSeconds(-quietSeconds);
        NotifyRunState();
    }

    // ---- Questions -------------------------------------------------------

    /// <summary>
    /// The script's line that names the question it is about to ask (#1019):
    /// the only thing that raises a question. An answer the teacher gave before
    /// the run is typed at once, and nothing is shown; it is used once, so the
    /// same question asked again is put to the teacher. One read without echo
    /// waits for its prompt (<see cref="TypeWhatWaitedForThisPrompt"/>). Any
    /// other question with a dialog is put at once, and one with none ends the
    /// run, which would otherwise wait for ever.
    /// </summary>
    private void TakeTheNamedQuestion(ScriptQuestion question)
    {
        // A run that was told to stop asks nothing more, and one with nobody
        // to answer refuses the question itself, in its own words.
        if (WasCancelled || WasStoppedByUser || _runArguments.Contains("--non-interactive")) return;
        if (question.IsAnsweredByNewCourse) return;
        bool isOver = Volatile.Read(ref _unfinishedRun) == 0;
        bool isHeld = Answers?.Holds(question.Id) == true;
        if (!isHeld && !HasADialogFor(question))
        {
            // Noted for a run that is over as well: a question nobody answers
            // ends its script by itself, and its line can be the last one read.
            EndAtAQuestionWithNoDialog(question.Id);
            return;
        }
        if (isOver) return;
        LetGoOfTheQuestion();
        _waitsForItsPrompt = null;
        if (isHeld && question.IsReadWithoutEcho)
        {
            _waitsForItsPrompt = question.Id;
            return;
        }
        if (Answers?.Take(question.Id) is { } held)
        {
            TypeAHeldAnswer(held);
            return;
        }
        NamedQuestion = question;
        SuggestedAnswer = question.Fact("suggested");
        PendingCancelToken = ScriptQuestion.WayOutOf(question.Id) ?? "";
        QuestionNumber++;
        IsAwaitingInput = true;
        Notify(nameof(SuggestedAnswer));
        Notify(nameof(IsAwaitingInput));
    }

    /// <summary>
    /// A question the teacher cannot be shown: the run is ended, and ends as a
    /// failure, not as a stop of the teacher's. Also for a dialog that could
    /// not be made.
    /// </summary>
    public void EndAtAQuestionWithNoDialog(string questionId)
    {
        QuestionWithNoDialog = questionId;
        LetGoOfTheQuestion();
        _waitsForItsPrompt = null;
        if (Volatile.Read(ref _unfinishedRun) != 0) Terminate();
    }

    private void TypeAHeldAnswer(string held)
    {
        try
        {
            SendLine(held);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            // The script has gone already: its end is on its way.
        }
    }

    /// <summary>
    /// Types the answer that waited for its prompt, once that prompt is on the
    /// line being written. The words of the prompt are not looked at: the
    /// script names a question directly before it asks, so what stands on the
    /// line after that is its prompt, and it is whole at the colon, which
    /// PowerShell's own <c>Read-Host</c> writes after any words. It has no line
    /// end, so it is looked for in each piece of output.
    /// </summary>
    private void TypeWhatWaitedForThisPrompt()
    {
        if (_waitsForItsPrompt is not { } questionId) return;
        if (Volatile.Read(ref _unfinishedRun) == 0 || WasCancelled || WasStoppedByUser) return;
        if (!Transcript.CurrentLine.TrimEnd().EndsWith(':')) return;
        _waitsForItsPrompt = null;
        if (Answers?.Take(questionId) is { } held) TypeAHeldAnswer(held);
    }

    /// <summary>Nothing is asked any more: the question's dialog, if it is still up, goes.</summary>
    private void LetGoOfTheQuestion()
    {
        NamedQuestion = null;
        if (!IsAwaitingInput) return;
        IsAwaitingInput = false;
        Notify(nameof(IsAwaitingInput));
    }

    // ---- Input ----------------------------------------------------------

    public void SendLine(string line)
    {
        LetGoOfTheQuestion();
        SendRaw(line + "\r");
    }

    public void SendRaw(string text)
    {
        TypedForTests?.Invoke(text);
        _process?.WriteInput(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Stop Deploying, in a dialog that asks for a website's address
    /// (<c>shared-rules.json</c> → <c>websiteAddress.duringADeploy.stopDeploying</c>):
    /// the teacher's own stop of the whole run. The question's own way out is
    /// sent, known from its name, and the run ends as cancelled. False, with
    /// nothing sent and nothing marked, for a question that has no way out:
    /// the caller stops the task, as Stop does.
    /// </summary>
    public bool StopDeployingAtTheQuestion(string questionId)
    {
        if (ScriptQuestion.WayOutOf(questionId) is not { } wayOut) return false;
        // Marked before it is sent: the end can come at once.
        WasCancelled = true;
        WasStoppedByUser = true;
        SendLine(wayOut);
        Notify(nameof(WasCancelled));
        Notify(nameof(WasStoppedByUser));
        return true;
    }

    /// <summary>
    /// Cancel means what it says: send the script's own cancel key so its
    /// clean-up runs; when it offered no way out, stopping the task is the
    /// only way to honour the button.
    /// </summary>
    public void CancelPendingQuestion()
    {
        WasCancelled = true;
        LetGoOfTheQuestion();
        Notify(nameof(WasCancelled));
        if (PendingCancelToken.Length == 0) Terminate();
        else SendLine(PendingCancelToken);
    }

    /// <summary>
    /// Cancels the task because the teacher asked to cancel it.
    /// Sends an interrupt signal (Control-C) through the pseudo-terminal
    /// so foreground process groups and traps terminate cleanly, falling back
    /// to direct termination after two seconds.
    ///
    /// <para>The fallback belongs to the run it was set for (#1026): it
    /// remembers that run's number and process and terminates only while
    /// that run is still the current one. A preview started on this runner
    /// inside the two seconds (Stop, then Preview again) is a different run;
    /// the old fallback asked only <see cref="IsRunning"/> and killed it,
    /// with the stop flags already reset, so it ended "Something went
    /// wrong". The two seconds are Control-C's grace, the behaviour, not a
    /// wait for anything. The returned task completes when the fallback has
    /// decided, which a test awaits instead of a clock.</para>
    /// </summary>
    public Task CancelByUser(Action? onCleanup = null)
    {
        WasCancelled = true;
        WasStoppedByUser = true;
        LetGoOfTheQuestion();
        Notify(nameof(WasCancelled));
        Notify(nameof(WasStoppedByUser));
        onCleanup?.Invoke();
        int cancelledRun = CurrentRunNumber;
        ConPtyProcess? cancelledProcess = _process;
        try
        {
            SendRaw("\x03");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            // The script and its console have gone already: there is nobody to
            // interrupt, and ExitWatch ends the run (#1100).
        }
        return Task.Delay(ControlCGrace).ContinueWith(_ =>   // timed: Control-C's grace before the run is ended
        {
            if (TheFallbackStillOwnsTheRun(cancelledRun))
            {
                Interlocked.Increment(ref _fallbackTerminations);
                cancelledProcess?.Kill();
            }
        }, TaskScheduler.Default);
    }

    /// <summary>Control-C's grace before the stop's fallback terminates the run (behaviour, #1026).</summary>
    internal static readonly TimeSpan ControlCGrace = TimeSpan.FromSeconds(2);

    private int _fallbackTerminations;

    /// <summary>How many times a stop's fallback has terminated a run (#1026's test reads it).</summary>
    internal int FallbackTerminations => Volatile.Read(ref _fallbackTerminations);

    /// <summary>The fallback set for run <paramref name="cancelledRun"/> may act only while that run is still the current one and still running.</summary>
    private bool TheFallbackStillOwnsTheRun(int cancelledRun) =>
        IsRunning && CurrentRunNumber == cancelledRun;

    /// <summary>An ending the teacher asked for is not a fault.</summary>
    public void StopByUser()
    {
        WasStoppedByUser = true;
        Notify(nameof(WasStoppedByUser));
        Terminate();
    }

    public void Terminate() => _process?.Kill();

    /// <summary>
    /// Waits for the run to end, however long it takes. UNBOUNDED on
    /// purpose, as on the mac: a build or deploy runs for minutes, and a
    /// default timeout here once force-killed every deploy five seconds in
    /// — the console died between two launcher lines and the failure read
    /// as the toolchain's, not the app's. A bound belongs only where the
    /// caller has already asked the process to die: see
    /// <see cref="WaitUntilFinishedOrKill"/>.
    /// Over means that everybody has been told, the window of a served
    /// preview included: asked while a run is still telling its end, it waits
    /// for that too (#1142).
    /// </summary>
    public Task<bool> WaitUntilFinished() =>
        IsRunning ? _runEnded.Task : _endBeingTold ?? Task.FromResult(LastExitCode == 0);

    /// <summary>
    /// Bounded wait for a process that has been TOLD to stop (StopByUser /
    /// Terminate): if it has not died by the deadline, force-finish it so a
    /// wedged teardown cannot hang its caller. Never use this to wait on
    /// live work — the force-finish kills the run it waits on. Ends the
    /// moment the run does (#1016); only the deadline is a clock.
    /// </summary>
    public async Task<bool> WaitUntilFinishedOrKill(int timeoutMs)
    {
        int waitedOn = CurrentRunNumber;
        Task<bool> ended = WaitUntilFinished();
        if (!ended.IsCompleted)
        {
            using var deadline = new CancellationTokenSource();
            Task bound = Task.Delay(Math.Max(0, timeoutMs), deadline.Token);   // timed: only the bound; the run's own end ends the wait
            await Task.WhenAny(ended, bound);
            deadline.Cancel();
        }
        if (IsRunning)
        {
            // Only the run this wait was for: one started since is live work.
            FinishRunNumber(waitedOn, -1);
        }
        return LastExitCode == 0;
    }

    private void FinishRun(int runNumber, int exitCode)
    {
        // The reader (end of stream) or a bounded wait's force-finish can get
        // here first; only the first one finishes, and only while its run is current.
        if (runNumber == 0 || Interlocked.CompareExchange(ref _unfinishedRun, 0, runNumber) != runNumber) return;
        // Nobody else will finish this run now, so it ends even when showing
        // its last output goes wrong: a wait for it would never end.
        try { TakeInTheLastOutput(exitCode); }
        finally { EndTheRun(exitCode); }
    }

    private void TakeInTheLastOutput(int exitCode)
    {
        LetGoOfTheQuestion();
        FlushBufferedOutput();
        // Whatever the line-break stage still holds (an escape the process
        // never finished), BEFORE anything below reads the transcript.
        string heldBack = _lineBreaks.Flush();
        if (heldBack.Length > 0) ReceiveProcessedOutput(heldBack);
        FlushUnfinishedPreviewLine();
        // A machine line can come without its end: ConPTY holds a line's end
        // back until the next drawing, and there is none after a stop.
        if (_unscannedHealthOutput is { Length: > 0 } unfinishedLine)
        {
            _unscannedHealthOutput = "";
            EachLine?.Invoke(unfinishedLine);
            // The last thing a deploy says: its Undo step needs it. And the
            // last thing a build that could not open a folder says (#870): the
            // dialog, the trail and the assistant's answer need it. And the
            // question a script names and stops at by itself (#1019).
            if (Plantoir.Core.Undo.UndoDeployRecord.IsTheLine(unfinishedLine)
                || ScriptQuestion.Parse(unfinishedLine) is not null
                || Plantoir.Core.Models.CourseFolderNotOpened.Parse(unfinishedLine) is not null)
                RecordHealthFinding(unfinishedLine);
        }
        // A report file the line never came to read (#899 Win-19): in the
        // builds folder, outside every course, so not a course write.
        _preflightReport?.Finish();
        _preflightReport = null;
        // Asked BEFORE LastExitCode is set, which is what the views watch, so
        // they never see a preview another program's deploy ended as a failure.
        bool anotherIsBuilding = false;
        if (EndedForAnotherProgramsBuild is { } check && exitCode != 0 && HasBeenServing)
        {
            try { anotherIsBuilding = check(); } catch { anotherIsBuilding = false; }
        }
        if (EndIsAClosingForADeploy(exitCode, WasStoppedByUser, WasCancelled, HasBeenServing,
                                    Transcript.DisplayText, anotherIsBuilding))
        {
            WasClosedForADeploy = true;
            string course = _runArguments.Count >= 1 ? _runArguments[0] : "";
            int section = _runArguments.Count >= 2 && int.TryParse(_runArguments[1], out int number) ? number : 0;
            const string line = "the preview closed — another program on this computer was building the course for a deploy";
            if (course.Length > 0 && section > 0)
                ActivityTrail.Note(ActivityTrail.Event.PreviewClosedForADeploy, line, course, section);
            else
                ActivityTrail.Note(ActivityTrail.Event.PreviewClosedForADeploy, line);
        }
    }

    private void EndTheRun(int exitCode)
    {
        LastExitCode = exitCode;
        // Taken BEFORE the run is over for anybody: the next run may start from
        // then on (a handler starts it synchronously) and replaces _runEnded,
        // and completing the new one would strand everyone waiting on this run
        // (#1016 review).
        TaskCompletionSource<bool> thisRunEnded = _runEnded;
        // Taken before it for the same reason: the next run clears them.
        Action? tellTheWindow = HasBeenServing && !WasStoppedByUser ? WhenAServedRunEndsByItself : null;
        WhenAServedRunEndsByItself = null;
        // Before IsRunning goes false (#1142): from here to the last line a
        // wait is handed this run's end, not told that it is already over.
        _endBeingTold = thisRunEnded.Task;
        try
        {
            // Asked before the process is let go, and before IsRunning says so (#992).
            ItsTreeHasGone = _process?.NothingIsLeft ?? true;
            // A launcher ended outright could not remove its own lease files (#962).
            // Before IsRunning goes false: the next run replaces both fields. Before
            // the handle goes: while it is open no other program has this id.
            if (_process is { HasExited: true } ended) Plantoir.Core.Assist.MachineWork.SweepLeasesOf(ended.ProcessId, new[] { _runFolder });
            IsRunning = false;
            _process?.Dispose();
            _process = null;
            NoteTaskFinished(exitCode);
            NotifyRunState();
            tellTheWindow?.Invoke();
        }
        finally
        {
            thisRunEnded.TrySetResult(exitCode == 0);
            // Only its own: a run started by a handler may have ended by now.
            Interlocked.CompareExchange(ref _endBeingTold, null, thisRunEnded.Task);
        }
    }

    /// <summary>
    /// The outcome the trail line and the run's record carry. It distinguishes
    /// a failure from a stop the teacher asked for and from backing out at a
    /// question (shared-rules.json → activityTrail.mustRecord, "task
    /// finished"), and a stop is told as a stop whatever the launcher exited
    /// with: Escape or Cancel on a preview sends Control-C, preview.ps1 ends
    /// its serve and exits 0, and checking the exit code first recorded a stop
    /// as "succeeded" (#1009's fifth review). The mac's order
    /// (<c>ScriptRunner.outcomeDescription</c>): stopped, closed for a deploy,
    /// backed out, then the exit code. Exit 3 is a script that refused at a
    /// question nobody could answer; a run this app ended at one ends with
    /// whatever code being ended gave it. The question's own name is a
    /// script's, and is on no line a teacher could read.
    /// </summary>
    public static string FinishedOutcome(int exitCode, bool wasStoppedByUser, bool wasCancelled, bool wasClosedForADeploy, bool stoppedAtAQuestion = false) =>
        wasStoppedByUser ? "stopped by the teacher"
        : wasClosedForADeploy ? "closed for a deploy"
        : wasCancelled ? "backed out at a question"
        : exitCode == 0 ? "succeeded"
        : exitCode == 3 || stoppedAtAQuestion ? ActivityTrail.StoppedAtAQuestionNobodyCouldAnswer(exitCode)
        : $"failed (exit code {exitCode})";

    private void NoteTaskFinished(int exitCode)
    {
        string outcome = FinishedOutcome(exitCode, WasStoppedByUser, WasCancelled, WasClosedForADeploy, stoppedAtAQuestion: QuestionWithNoDialog is not null);
        string duration = "";
        if (StartedAt is { } startedAt)
        {
            TimeSpan elapsed = DateTime.UtcNow - startedAt;
            duration = elapsed.TotalSeconds < 60
                ? $" after {Math.Max(1, (int)elapsed.TotalSeconds)}s"
                : $" after {(int)elapsed.TotalMinutes}m {elapsed.Seconds}s";
        }
        string heldOpen = _outputWasHeldOpen ? " (another program still held its output open)" : "";
        _outputWasHeldOpen = false;
        if (IsRecordedOnlyIfItSucceeds && exitCode != 0) return;
        ActivityTrail.Note(ActivityTrail.Event.TaskFinished,
            $"finished {_launchedScriptName} — {outcome}{duration}{heldOpen}");
        SaveRunTranscript(outcome + duration);
    }

    /// <summary>
    /// Every finished task leaves its transcript in the problem-report store,
    /// success and failure alike — the 2026-08-19 report arrived with "the
    /// last 0 tasks" after three failed setups, and the guessing that caused
    /// is what this line ends. A transcript that cannot be written must never
    /// break the task it records.
    /// </summary>
    private void SaveRunTranscript(string outcomeWithDuration)
    {
        try
        {
            var lines = new List<string>(Transcript.Lines);
            string unfinished = Transcript.CurrentLine;
            if (unfinished.Length > 0) lines.Add(unfinished);
            DateTime startedLocal = StartedAt is { } startedAt
                ? startedAt.ToLocalTime()
                : DateTime.Now;
            ProblemReportStore.Standard.SaveRunTranscript(
                _launchedScriptName, outcomeWithDuration, startedLocal, lines);
        }
        catch
        {
        }
    }

    // ---- Milestones ------------------------------------------------------

    /// <summary>
    /// Takes the HIGHEST milestone the new output reveals — a later marker
    /// implies the earlier steps, so varying output never stalls or reverses
    /// the bar. A count belongs to the step that reported it, so stepDetail
    /// clears on every advance.
    /// </summary>
    private void AdvanceMilestones(string newText)
    {
        if (_milestones.Count == 0) { UpdateStepDetail(newText); return; }
        _unscannedOutput += newText;
        while (_reachedMilestoneCount < _milestones.Count)
        {
            int matchedIndex = -1;
            int matchedEnd = -1;
            for (int i = _reachedMilestoneCount; i < _milestones.Count; i++)
            {
                int index = _unscannedOutput.IndexOf(_milestones[i].Marker, StringComparison.Ordinal);
                if (index >= 0) { matchedIndex = i; matchedEnd = index + _milestones[i].Marker.Length; }
            }
            if (matchedIndex < 0) break;
            _reachedMilestoneCount = matchedIndex + 1;
            _unscannedOutput = _unscannedOutput[matchedEnd..];
            StepDetail = "";
            Notify(nameof(StepDetail));
            Notify(nameof(MilestonesReached));
            Notify(nameof(ProgressFraction));
            Notify(nameof(CurrentMilestoneLabel));
            Notify(nameof(StepDescription));
        }
        UpdateStepDetail(newText);
        if (_unscannedOutput.Length > 8000)
            _unscannedOutput = _unscannedOutput[^4000..];
    }

    /// <summary>
    /// Every folder problem this run's build reported, in the order it
    /// reported them.
    ///
    /// <para><b>No dialog shows these since #734.</b> What a teacher is shown
    /// is the section's Problems record (<see cref="ProblemsMarker"/>, the
    /// tab and its alert). What this collection is for now: the "folder
    /// problem found" line each finding leaves on the activity trail, the
    /// #333 finding the links checklist is routed by, and what a deploy's
    /// ending hands to the view that takes it.</para>
    ///
    /// <para>A SNAPSHOT, not the live list: the list behind it is appended to
    /// as output arrives and cleared at the start of an unrelated run, so
    /// handing it out directly would let a reader be emptied under them, or
    /// throw mid-enumeration.</para>
    /// </summary>
    public IReadOnlyList<Plantoir.Core.Models.SiteHealthFinding> HealthFindings =>
        _healthFindings.ToArray();

    /// <summary>
    /// Pull <c>PLANTOIR_HEALTH:</c> lines out of the output as it arrives, and
    /// record each new one on the activity trail.
    ///
    /// <para><b>Line-buffered, not chunk-scanned.</b> A pseudo console hands
    /// over whatever bytes happened to be ready, so a health line can be split
    /// across two flushes — scanning each chunk on its own would drop exactly
    /// the findings that arrived at a boundary, silently and only sometimes.
    /// The tail of a chunk is carried forward until its newline turns up.</para>
    ///
    /// <para>Recorded when the BUILD reports it, not when anything displays
    /// it: the trail's job is to answer "what was happening when it went
    /// wrong", and nothing on Windows displays findings at all yet. The line
    /// carries the check's stable NAME and never the product wording — see
    /// <c>SiteHealthFinding.TrailSentence</c>.</para>
    /// </summary>
    private void CollectHealthFindings(string newText)
    {
        _unscannedHealthOutput += TranscriptBuilder.StripControlSequences(newText);

        int lineEnd;
        while ((lineEnd = _unscannedHealthOutput.IndexOf('\n')) >= 0)
        {
            string line = _unscannedHealthOutput[..lineEnd].TrimEnd('\r');
            _unscannedHealthOutput = _unscannedHealthOutput[(lineEnd + 1)..];
            EachLine?.Invoke(line);
            RecordHealthFinding(line);
        }

        // After that loop the carry holds no newline, so it is the HEAD of one
        // unterminated line — and the marker, if there is one, is at that
        // head. Keeping a tail here (which is what the milestone scanner's
        // sliding window does, a few lines up) would throw the marker away and
        // drop the finding: the exact failure the line buffering exists to
        // prevent. So a carry that has outgrown any plausible line is dropped
        // only when it cannot become a finding.
        // Any machine line counts (#660: BuildMachineLines.MayHoldOne is the
        // contract's one PLANTOIR_ rule), so a marker added tomorrow is kept
        // too rather than having to be listed here by hand.
        if (_unscannedHealthOutput.Length > 8000 && !BuildMachineLines.MayHoldOne(_unscannedHealthOutput))
            _unscannedHealthOutput = "";
    }

    /// <summary>
    /// The last <c>PLANTOIR_LINKS_CHECKLIST:</c> line this run printed (#392):
    /// the build wrote its links checklist BEFORE printing it, so the window
    /// reads the file when this arrives — mid-build, never on the #333 finding.
    /// </summary>
    public Plantoir.Core.Assist.LinksChecklistMarker? LinksChecklistMarker { get; private set; }

    /// <summary>
    /// The last <c>PLANTOIR_PROBLEMS:</c> line this run printed (#734): the
    /// build wrote the section's <c>.problems.json</c> before printing it.
    /// </summary>
    public Plantoir.Core.Models.SectionProblemsMarker? ProblemsMarker { get; private set; }

    /// <summary>
    /// The course's folder this run's build could not open (#870). Said once
    /// the run has ended, by <see cref="Plantoir.Core.Models.CourseFolderNotOpened.Reading"/>.
    /// </summary>
    public Plantoir.Core.Models.CourseFolderNotOpened? FolderNotOpened { get; private set; }

    private void RecordHealthFinding(string line)
    {
        if (ScriptQuestion.Parse(line) is { } question)
        {
            TakeTheNamedQuestion(question);
            return;
        }
        if (Plantoir.Core.Undo.UndoDeployRecord.IsTheLine(line))
        {
            _deployReplacedLines.Add(line.Trim());
            Notify(nameof(DeployReplacedLines));   // the website is out: the panel greys its Cancel (#1136)
            return;
        }
        // One dispatch for every machine line a build prints (#660): the
        // same helper reads plantoir-mcp's runs and a scheduled publish's
        // record, so a marker cannot be known to one reader and not another.
        // It writes the trail lines itself; what the window keeps is here.
        if (_preflightReport is { } report && PreflightReport.IsTheLine(line))
        {
            // A deploy's build (#1071 D2c): held for the deploy's step,
            // never landed on its own and never shown here.
            if (report.HoldsForADeploy) { report.Hold(line); return; }
            HandThePreflightReport(report, line);
            return;
        }
        // On a preview whose report lands as a step, the dated pages and the
        // front page's quotes are in that step: their trail lines wait for it
        // (#899 Win-20) and are written by HandThePreflightReport. Every
        // other run records them at once, as before.
        if (_preflightReport is { } holding && BuildMachineLines.IsAStepsTrailLine(line))
        {
            if (holding.HoldsForADeploy) { holding.HoldTrailLine(line); return; }
            _heldStepTrailLines.Add(line);
            return;
        }
        // The end date of the token a deploy is using (#921). Kept on the
        // interface's thread, where this app's settings are changed.
        if (Plantoir.Core.Models.DeployTokenEndReport.SaidIn(line) is { } tokenEnd)
        {
            Post(() => Plantoir.Core.Models.DeployTokenEndReport.Keep(
                tokenEnd, Plantoir.Core.Models.DeployTokenEndSource.Deploy, Plantoir.Core.Models.AppSettings.Current));
            return;
        }
        var read = BuildMachineLines.Record(line);
        if (read.FolderNotOpened is { } folder)
        {
            FolderNotOpened = folder;
            return;
        }
        if (read.Problems is { } problems)
        {
            // #734: mid-build, before Quartz (the #153 timing), so the line
            // in the band shows while the build still runs (#991). Raised for the
            // whole app too, so the sidebar and a view whose own runner this
            // is not (a deploy that outlived its view, the in-app assistant's
            // build) read the record again.
            ProblemsMarker = problems;
            Notify(nameof(ProblemsMarker));
            Plantoir.Core.Models.SectionProblems.NoteMarker(problems);
            return;
        }
        if (read.Checklist is { } offered)
        {
            LinksChecklistMarker = offered;
            Notify(nameof(LinksChecklistMarker));
            // #991: the band on every window showing the section reads the offer
            // again, whichever run in this app built it.
            Plantoir.Core.Models.SectionProblems.NoteLinksMarker(offered);
            return;
        }
        if (read.Finding is not { } finding) return;
        if (!BuildMachineLines.AddFinding(finding, _healthFindingsSeen)) return;
        _healthFindings.Add(finding);
        Notify(nameof(HealthFindings));
    }

    /// <summary>
    /// Hands a build's <c>PLANTOIR_PREFLIGHT_CHANGES:</c> line to this run's
    /// report, which lands it once (#899 Win-19). The line itself is
    /// machinery and never reaches the console. Only when the preview's step
    /// was made are the report's <c>console</c> sentences shown, each its own
    /// finished line after the chunk that carried the line; a step the door
    /// stopped part way, or could not finish, shows the door's own sentence
    /// the same way, so a failure is never silent. Nothing else is shown,
    /// and the preview carries on.
    /// </summary>
    private void HandThePreflightReport(PreflightReport report, string line)
    {
        Plantoir.Core.Models.PreviewReportLanding landing = report.Hand(line);
        // The held lines, whole and in the order printed, through the same
        // reader a run without a step uses, only when the step was made; a
        // step not made drops them silently (the next preview reports the
        // same pages again).
        List<string> held = new(_heldStepTrailLines);
        _heldStepTrailLines.Clear();
        if (landing.Made)
        {
            foreach (string heldLine in held) BuildMachineLines.Record(heldLine);
        }
        if (landing.Console is { } sentences && sentences.Count > 0)
            Transcript.AppendFinishedLines(sentences);
        else if (!landing.Made && landing.Said is { } said)
            Transcript.AppendFinishedLines(new[] { said });
        Notify(nameof(Transcript));
    }

    /// <summary>
    /// Stands a run up with no process, for a test that drives the output
    /// itself (#899 Win-19): the run's number, to end it with
    /// <see cref="FinishRunNumber"/> and await <see cref="WaitUntilFinished"/>.
    /// </summary>
    internal int StageARunForTests(PreflightReport? preflightReport)
    {
        _runEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int thisRun = BeginRunNumber();
        IsRunning = true;
        StartedAt = DateTime.UtcNow;
        _preflightReport = preflightReport;
        return thisRun;
    }

    private void UpdateStepDetail(string newText)
    {
        if (OutputParsers.UploadProgress(newText) is { } progress)
            StepDetail = $"{progress.Done} of {progress.Total}";
        else if (OutputParsers.UploadTotal(newText) is { } total)
            StepDetail = $"0 of {total}";
        else if (OutputParsers.BuildStepProgress(newText) is { } step)
            StepDetail = $"step {step.Done} of {step.Total}";
        else return;
        Notify(nameof(StepDetail));
    }

    /// <summary>A finished successful task has completed everything.</summary>
    public int MilestonesReached =>
        _milestones.Count == 0 ? 0
        : !IsRunning && LastExitCode == 0 ? _milestones.Count
        : _reachedMilestoneCount;

    public double ProgressFraction =>
        _milestones.Count == 0 ? 0 : (double)MilestonesReached / _milestones.Count;

    /// <summary>The milestone AFTER the last one reached; the final label when done.</summary>
    public string CurrentMilestoneLabel =>
        _milestones.Count == 0 ? ""
        : _milestones[Math.Min(MilestonesReached, _milestones.Count - 1)].Label;

    public string StepDescription =>
        _milestones.Count == 0 ? ""
        : $"Step {Math.Min(MilestonesReached + 1, _milestones.Count)} of {_milestones.Count}";

    // ---- Derived answers -------------------------------------------------

    private Uri? _announcedPreviewAddress;

    /// <summary>
    /// The HEAD of a line whose end has not arrived yet (#278, mac #235).
    /// Output arrives in pieces that ignore line breaks, and a piece cut
    /// after <c>:8</c>, <c>:81</c> or <c>:810</c> of the announcement parses
    /// as a valid address on the WRONG port; the rest then arrives without
    /// the marker and the wrong port stays. So only COMPLETE lines are read,
    /// colour codes are taken out a whole line at a time, and the unfinished
    /// tail waits for the next piece (or the end of the run).
    /// </summary>
    private string _unfinishedPreviewLine = "";

    private static readonly char[] LineBreaks = { '\r', '\n' };

    /// <summary>
    /// The address the launcher announced — captured as each line arrives, so
    /// it survives a long build. NEVER read back off the end of the output:
    /// on a real first build the announcement is ~6,000 characters in with
    /// ~11,000 after it, so a tail read had lost it (contract:
    /// app-rules.json → previewPorts.announcedAddress). Null until announced.
    /// </summary>
    public Uri? PreviewAddress => _announcedPreviewAddress;

    private void CapturePreviewAddress(string newText)
    {
        string text = _unfinishedPreviewLine + newText;
        int lastBreak = text.LastIndexOfAny(LineBreaks);
        if (lastBreak < 0)
        {
            // The preview's own lines are read in the unfinished line too
            // (#1016 review): "Started a Quartz server" is the last line
            // before a quiet server, and ConPTY can hold a line's end back
            // until the next drawing (#623, #661), so waiting for the end
            // left ServerStartedAt null and the quiet bound never ran (#233).
            // Read before the carry may be dropped below.
            NoteThePreviewsOwnLines(text);
            // A carry with no line end that has outgrown any plausible line
            // cannot become an announcement unless it holds the marker.
            _unfinishedPreviewLine = text.Length > 16_000 &&
                                     !text.Contains(OutputParsers.PreviewAnnouncementMarker, StringComparison.Ordinal)
                ? "" : text;
            return;
        }
        _unfinishedPreviewLine = text[(lastBreak + 1)..];
        ReadCompleteLinesForTheAddress(text[..lastBreak]);
        // The same for the unfinished tail after the last line end. The
        // ADDRESS still waits for its line to end: a half-printed port reads
        // as the wrong port; a half-printed sentence simply does not match yet.
        if (_unfinishedPreviewLine.Length > 0) NoteThePreviewsOwnLines(_unfinishedPreviewLine);
    }

    private void FlushUnfinishedPreviewLine()
    {
        string rest = _unfinishedPreviewLine;
        _unfinishedPreviewLine = "";
        if (rest.Length > 0) ReadCompleteLinesForTheAddress(rest);
    }

    private void ReadCompleteLinesForTheAddress(string completeLines)
    {
        foreach (string line in completeLines.Split(LineBreaks))
        {
            NoteThePreviewsOwnLines(line);
            if (!line.Contains(OutputParsers.PreviewAnnouncementMarker, StringComparison.Ordinal)) continue;
            // Last announcement wins.
            if (OutputParsers.PreviewAddress(TranscriptBuilder.StripControlSequences(line)) is { } address
                && address != _announcedPreviewAddress)
            {
                _announcedPreviewAddress = address;
                Notify(nameof(PreviewAddress));
            }
        }
    }

    // ---- The preview's own lines, collected as they arrive (#1016) -------

    /// <summary>
    /// build_site.py's line, printed before <c>quartz build --serve</c> starts.
    /// It is the contract's progress marker of the same words
    /// (<c>contracts/app-rules.json</c> → <c>markerOrigins.origins</c>, a
    /// "shared-python" marker), and the app reads no contract at run time, so
    /// <c>QuartzLaunchLineIsTheContractsMarkerAndWhatTheBuilderPrints</c> pins
    /// this text to that key and to build_site.py's print: a change to either
    /// fails it.
    /// </summary>
    public const string QuartzLaunchLine = "Launching Quartz preview";

    /// <summary>
    /// "Launching Quartz preview" has been printed in this run. Collected as
    /// lines arrive, like the address, so the preview's wait is woken by it
    /// instead of searching the whole transcript once a second (#1016, the
    /// mac's <c>hasAnnouncedQuartzLaunch</c>, #998).
    /// </summary>
    public bool HasAnnouncedQuartzLaunch { get; private set; }

    /// <summary>
    /// When <see cref="Models.PreviewReachability.ServerStartedLine"/> first
    /// arrived in this run; null before. The 45 s quiet bound counts from here.
    /// </summary>
    public DateTime? ServerStartedAt { get; private set; }

    /// <summary>
    /// When the website builder first said this run's site has landed: built,
    /// checked, copied and being served (#1011); null before. The preview
    /// opens on this.
    /// </summary>
    public DateTime? SiteLandedAt { get; private set; }

    /// <summary>This run has said its site has landed (<see cref="Models.PreviewLanding"/>).</summary>
    public bool HasAnnouncedSiteLanded => SiteLandedAt is not null;

    private void NoteThePreviewsOwnLines(string line)
    {
        bool mayBeTheLandedLine = line.Contains(Plantoir.Core.Models.PreviewLanding.Marker, StringComparison.Ordinal);
        if (!mayBeTheLandedLine && !line.Contains("Quartz", StringComparison.Ordinal)) return;
        string text = TranscriptBuilder.StripControlSequences(line);
        if (mayBeTheLandedLine && !HasAnnouncedSiteLanded &&
            Plantoir.Core.Models.PreviewLanding.SaysThisRunsSiteHasLanded(text, _runArguments))
        {
            SiteLandedAt = DateTime.UtcNow;
            Notify(nameof(HasAnnouncedSiteLanded));
        }
        if (!HasAnnouncedQuartzLaunch && text.Contains(QuartzLaunchLine, StringComparison.Ordinal))
        {
            HasAnnouncedQuartzLaunch = true;
            Notify(nameof(HasAnnouncedQuartzLaunch));
        }
        if (ServerStartedAt is null && text.Contains(Plantoir.Core.Models.PreviewReachability.ServerStartedLine, StringComparison.Ordinal))
        {
            ServerStartedAt = DateTime.UtcNow;
            Notify(nameof(ServerStartedAt));
        }
    }

    // ---- Waiting on the run's standing (#1016) ---------------------------

    /// <summary>
    /// The properties a wait on the run cares about: whether it runs, how it
    /// ended, and the preview's own announcements. NOT the transcript or
    /// <see cref="LastOutputAt"/>, which change with every piece of output —
    /// a wait woken by those would be the once-a-second poll again, faster.
    /// </summary>
    public static readonly IReadOnlySet<string> StandingProperties = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(IsRunning), nameof(LastExitCode), nameof(LaunchProblem), nameof(WasStoppedByUser),
        nameof(PreviewAddress), nameof(HasAnnouncedQuartzLaunch), nameof(ServerStartedAt),
        nameof(HasAnnouncedSiteLanded),
    };

    /// <summary>
    /// Starts watching the run's standing NOW. Take it before reading the
    /// state you decide on, then await <see cref="StandingWatch.UntilItChangesAsync"/>:
    /// a change that lands between the reading and the await is not lost.
    /// Dispose it when done.
    /// </summary>
    public StandingWatch WatchTheStanding() => new(this);

    /// <summary>One wait on <see cref="StandingProperties"/>; see <see cref="WatchTheStanding"/>.</summary>
    public sealed class StandingWatch : IDisposable
    {
        private readonly ScriptRunner _runner;
        private readonly TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal StandingWatch(ScriptRunner runner)
        {
            _runner = runner;
            runner.PropertyChanged += Changed;
        }

        /// <summary>Completed by the first change of standing since the watch began.</summary>
        public Task HasChanged => _changed.Task;

        /// <summary>
        /// Waits for the first change of standing, at most <paramref name="bound"/>
        /// (null: no bound but the change or <paramref name="cancel"/>).
        /// True when it changed; false at the bound or on cancel.
        /// </summary>
        public async Task<bool> UntilItChangesAsync(TimeSpan? bound, CancellationToken cancel)
        {
            if (_changed.Task.IsCompleted) return true;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            TimeSpan wait = bound is { } limit ? (limit < TimeSpan.Zero ? TimeSpan.Zero : limit) : Timeout.InfiniteTimeSpan;
            Task clock = Task.Delay(wait, stop.Token);   // timed: only the bound; the change waited for ends the wait
            await Task.WhenAny(_changed.Task, clock).ConfigureAwait(true);
            stop.Cancel();   // the clock's timer goes with the wait
            return _changed.Task.IsCompleted;
        }

        public void Dispose() => _runner.PropertyChanged -= Changed;

        private void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is { } name && StandingProperties.Contains(name)) _changed.TrySetResult();
        }
    }

    public Uri? PublishedSiteUrl
    {
        get
        {
            Uri? url = OutputParsers.PublishedSiteUrl(Transcript.RecentText(8000));
            return url is null ? null : OutputParsers.ApplyingCustomDomain(CustomDomainForLinks, url);
        }
    }

    /// <summary>The folder a folder-mode publish landed in, or null (a Netlify publish).</summary>
    public string? PublishedFolder => OutputParsers.PublishedFolder(Transcript.RecentText(8000));

    public string? FailureExplanation => QuestionWithNoDialog is not null && IsPartOfADeploy
        ? ScriptQuestion.DeployWithNoDialog
        : FailureExplainer.Explanation(Transcript.RecentText(8000));

    /// <summary>A deploy to GitHub Pages stopped by files that are too large, for the table that lists them (#669); null for any other ending.</summary>
    public GitHubPagesFailure? GitHubFilesTooLarge =>
        GitHubPagesFailures.Read(Transcript.RecentText(8000)) is { Files.Count: > 0 } failure ? failure : null;

    /// <summary>
    /// A build stopped for a sound or a science simulation that could not be
    /// downloaded, for the table that lists them (#679, #936); null for any
    /// other ending, and when another reason is the one being told.
    /// </summary>
    public KeptDownloadsStop? NotDownloaded =>
        KeptDownloadsStops.Read(Transcript.RecentText(8000)) is { } stop && stop.Text == FailureExplanation ? stop : null;

    public bool LastRunSucceeded => LastExitCode == 0;

    // ---- Plumbing --------------------------------------------------------

    private void Post(Action action)
    {
        if (_ui is not null) _ui.Post(_ => action(), null);
        else action();
    }

    private void NotifyRunState()
    {
        Notify(nameof(IsRunning));
        Notify(nameof(LastExitCode));
        Notify(nameof(WasCancelled));
        Notify(nameof(WasStoppedByUser));
        Notify(nameof(MilestonesReached));
        Notify(nameof(ProgressFraction));
        Notify(nameof(CurrentMilestoneLabel));
        Notify(nameof(StepDescription));
    }

    private void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

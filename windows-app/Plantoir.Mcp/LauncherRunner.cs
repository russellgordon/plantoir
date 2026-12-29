using System.Diagnostics;
using System.Text;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

namespace Plantoir.Mcp;

/// <summary>
/// Runs the working folder's own launchers — the same <c>preview</c> and
/// <c>deploy</c> scripts the GUI shells and a teacher can run by hand.
///
/// This is the whole reason the MCP server is a thin thing: publishing is
/// already a script that both apps call, so the server is just another caller
/// of it, exactly like the standalone-CLI use we already protect. Nothing here
/// reimplements a publish.
///
/// **stdin is closed deliberately.** deploy.ps1 prompts for a Netlify or
/// Cloudflare token when it cannot find one stored. A prompt nobody can answer
/// would hang the tool call for as long as the client is willing to wait, and
/// an assistant reports that as "still working" indefinitely. With stdin at
/// EOF the launcher fails immediately and we can say the useful thing instead:
/// publish once from Plantoir so the token gets stored.
/// </summary>
public sealed class LauncherRunner : ILauncherRunner
{
    /// <summary>Only the last of a long build is worth reporting back.</summary>
    private const int KeptLines = 12;

    public async Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments,
                                         string workingFolder, IProgress<string>? progress,
                                         CancellationToken cancellation)
    {
        string script = Path.Combine(workingFolder, launcher + (OperatingSystem.IsWindows() ? ".ps1" : ".sh"));
        var task = new TrailedTask(Path.GetFileName(script), arguments);
        if (!File.Exists(script))
            return task.CouldNotBeLaunched(new LaunchOutcome(false, $"This working folder has no {Path.GetFileName(script)}."),
                                           ActivityTrail.NoSuchLauncher(Path.GetFileName(script)));
        // #473: Plantoir is copying its tools into this folder right now (the
        // first window after an update does, in the background), so a build
        // started here would read a half-copied folder. The app's marker file
        // says so; a marker whose program is gone counts for nothing.
        if (Plantoir.Core.Models.ToolchainReadiness.AnotherProgramIsGettingReady(workingFolder))
            return task.CouldNotStart(new LaunchOutcome(false, Plantoir.Core.Models.ToolchainReadiness.GettingReadyMessage));

        var info = new ProcessStartInfo
        {
            WorkingDirectory = workingFolder,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            // Both launchers print UTF-8. Read as anything else, a folder's own
            // name in the build's words (#870) would reach the teacher garbled.
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // The MCP server ships beside the app, so the same bundled runtime
        // sits beside this executable too - point the launcher at it, or it
        // takes the container branch (see NativeRuntime) - and hand it this
        // server's own trail folder (#682): the window's server, started
        // with --state-dir, keeps the launcher's lines in the redirected
        // trail; one Claude Code or Codex started hands over the real one.
        Plantoir.Core.Scripting.LauncherEnvironment.Apply(info);

        if (OperatingSystem.IsWindows())
        {
            info.FileName = "powershell.exe";
            foreach (string argument in new[] { "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script })
                info.ArgumentList.Add(argument);
        }
        else
        {
            info.FileName = "/bin/sh";
            info.ArgumentList.Add(script);
        }
        foreach (string argument in arguments) info.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var running = new Running(process, workingFolder, launcher, arguments);
        lock (RunningGate) { RunningNow.Add(running); }
        try
        {
            // A run that names a preview's report file holds its dated-pages
            // and repair lines for the step (#899 Win-20).
            bool namesAReport = arguments.Contains(Plantoir.Core.Scripting.PreflightReport.Flag);
            return await RunStarted(process, script, task, progress, cancellation, namesAReport);
        }
        finally
        {
            lock (RunningGate) { RunningNow.Remove(running); }
            RemoveTheLeasesOfAnEndedRun(process, workingFolder);
        }
    }

    /// <summary>
    /// A launcher ended outright could not remove its own lease files (#962).
    /// Called while its handle is open, so no other program has its id yet.
    /// </summary>
    private static void RemoveTheLeasesOfAnEndedRun(Process process, string workingFolder)
    {
        try
        {
            if (process.HasExited) Plantoir.Core.Assist.MachineWork.SweepLeasesOf(process.Id, new[] { workingFolder });
        }
        catch (InvalidOperationException) { /* it was never started */ }
    }

    // ---- Leaving mid-build (#289) -----------------------------------------

    private sealed record Running(Process Process, string WorkingFolder, string Launcher, IReadOnlyList<string> Arguments);

    private static readonly object RunningGate = new();
    private static readonly List<Running> RunningNow = new();

    /// <summary>
    /// Stop every launcher this server started and is still waiting on, and
    /// then the section's own processes — BEFORE its leases are given back.
    /// </summary>
    /// <remarks>
    /// <para>#289 (mac #156, <c>AssistMCPServer.stopOwnWorkBeforeLeaving</c>).
    /// When the client closes stdin mid-build, the host shuts down, and the
    /// lease files go with it — telling Plantoir the course is free while a
    /// <c>--build-only</c> this process started is still writing the section's
    /// build folder. A Preview pressed in that moment would build over it.</para>
    ///
    /// <para>Killing the launcher's tree is not the whole job: the build's
    /// node and python children can outlive a <c>powershell.exe</c> killed from
    /// outside, which is why <c>preview.ps1 --stop</c> exists (it ends the
    /// section's processes by working directory). Each stop is waited for, up to
    /// fifteen seconds — the ceiling PreviewStopper uses — so a wedged stop
    /// cannot hold the exit for ever. A KILL of this process skips all of it,
    /// on both platforms; that is the known limit.</para>
    /// </remarks>
    public static void StopEverythingItStarted() => StopEverythingItStarted(null);

    /// <summary>Whether this thread holds the list of runs, for a test.</summary>
    internal static bool IsHoldingTheRuns => Monitor.IsEntered(RunningGate);

    /// <param name="beforeEachEnd">A test's look, just before each launcher is ended.</param>
    internal static void StopEverythingItStarted(Action? beforeEachEnd)
    {
        List<Running> running;
        lock (RunningGate) { running = RunningNow.ToList(); }

        foreach (var run in running)
        {
            // Under the gate, and only while it is still listed (#1096): a run
            // takes itself off under it before it lets its program go, so what
            // is ended here is never another program.
            lock (RunningGate)
            {
                if (!RunningNow.Contains(run)) continue;
                beforeEachEnd?.Invoke();
                try { if (!run.Process.HasExited) run.Process.Kill(entireProcessTree: true); } catch { }
            }
        }

        foreach (var run in running.Where(run => run.Arguments.Count >= 2)
                                   .DistinctBy(run => (run.WorkingFolder, run.Arguments[0], run.Arguments[1])))
        {
            string script = Path.Combine(run.WorkingFolder, "preview.ps1");
            if (!OperatingSystem.IsWindows() || !File.Exists(script)) continue;
            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    WorkingDirectory = run.WorkingFolder,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                Plantoir.Core.Scripting.LauncherEnvironment.Apply(info);
                foreach (string argument in new[] { "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script,
                                                    run.Arguments[0], run.Arguments[1], "--stop" })
                    info.ArgumentList.Add(argument);
                using var stop = Process.Start(info);
                if (stop is null) continue;
                stop.OutputDataReceived += (_, _) => { };
                stop.ErrorDataReceived += (_, _) => { };
                stop.BeginOutputReadLine();
                stop.BeginErrorReadLine();
                if (!stop.WaitForExit(15_000)) { try { stop.Kill(entireProcessTree: true); } catch { } }
            }
            catch { /* leaving anyway: a stop that cannot start must not keep the server alive */ }
        }
    }

    private async Task<LaunchOutcome> RunStarted(Process process, string script, TrailedTask task,
                                                 IProgress<string>? progress, CancellationToken cancellation,
                                                 bool namesAReport = false)
    {
        var capture = new OutputCapture(progress, holdsTheStepsTrailLines: namesAReport);

        process.OutputDataReceived += (_, e) => capture.Take(e.Data);
        process.ErrorDataReceived += (_, e) => capture.Take(e.Data);

        try { process.Start(); }
        catch (Exception error)
        {
            return task.CouldNotBeLaunched(new LaunchOutcome(false, $"{Path.GetFileName(script)} could not be started: {error.Message}"),
                                           ActivityTrail.WhatTheSystemSaid(error));
        }
        task.Started();

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.StandardInput.Close();   // see the note above: no prompt may hang this

        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            // Waited for, so its lease files can go; the bound is for a program Windows cannot end.
            try { if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(15_000); } } catch { }
            task.Finished(ActivityTrail.StoppedBeforeItFinished);
            // With its replaced lines: a deploy stopped once its website had
            // gone out is judged by them (#1136, UndoDeployRecord.WebsiteWentOut).
            return new LaunchOutcome(false, "This was stopped before it finished.", DeployReplacedLines: capture.DeployReplacedLines);
        }
        task.Finished(ActivityTrail.HeadlessOutcome(process.ExitCode));

        var (transcript, found, linksChecklist) = capture.Snapshot();

        string? preflightLine = capture.PreflightChangesLine;

        IReadOnlyList<string> held = capture.HeldStepTrailLines;

        return process.ExitCode == 0
            ? new LaunchOutcome(true, transcript, found, 0, linksChecklist, preflightLine, held, capture.DeployReplacedLines,
                                capture.FolderNotOpened)
            : new LaunchOutcome(false, Explain(process.ExitCode, transcript), found, process.ExitCode, linksChecklist, preflightLine, held,
                                capture.DeployReplacedLines, capture.FolderNotOpened);
    }

    /// <summary>
    /// <c>task started</c> and <c>task finished</c> for one headless run (#774,
    /// <c>activityTrail.mustRecord</c>): the window writes both through its
    /// <c>ScriptRunner</c>, and before this an assistant's deploy or build
    /// through <c>plantoir-mcp.exe</c> left neither. The words are the
    /// window's (<see cref="ActivityTrail.TaskStartedWords"/>,
    /// <see cref="ActivityTrail.TaskFinishedWords"/>), each line carries the
    /// course and section the arguments name through
    /// <see cref="ActivityTrail.Place"/>, and the arguments are redacted with
    /// the line on the way in, so <c>--account</c> and a token never reach
    /// the file. A run that could not be launched writes
    /// <c>run could not be launched</c> instead (#930), as the window does; one
    /// held back while the folder's tools are copied writes "could not start …".
    /// </summary>
    private sealed class TrailedTask
    {
        // MARK: - Stored properties
        private readonly string _launcherFile;
        private readonly IReadOnlyList<string> _arguments;
        private readonly string _course;
        private readonly int _section;
        private readonly Stopwatch _clock = new();

        // MARK: - Initializer
        public TrailedTask(string launcherFile, IReadOnlyList<string> arguments)
        {
            _launcherFile = launcherFile;
            _arguments = arguments;
            (_course, _section) = ActivityTrail.PlaceOfLauncherArguments(arguments);
        }

        // MARK: - Functions
        public void Started()
        {
            _clock.Start();
            ActivityTrail.Note(ActivityTrail.Event.TaskStarted,
                ActivityTrail.TaskStartedWords(_launcherFile, _arguments), _course, _section);
        }

        public void Finished(string outcome) =>
            ActivityTrail.Note(ActivityTrail.Event.TaskFinished,
                ActivityTrail.TaskFinishedWords(_launcherFile, outcome, _clock.Elapsed), _course, _section);

        public LaunchOutcome CouldNotBeLaunched(LaunchOutcome outcome, string detail)
        {
            ActivityTrail.NoteRunCouldNotBeLaunched(_launcherFile, detail, _course, _section);
            return outcome;
        }

        public LaunchOutcome CouldNotStart(LaunchOutcome outcome)
        {
            ActivityTrail.Note(ActivityTrail.Event.TaskFinished,
                $"could not start {_launcherFile} — {outcome.Message}", _course, _section);
            return outcome;
        }
    }

    /// <summary>
    /// Turn a non-zero exit into something a teacher can act on. The token
    /// case is worth naming explicitly because it is the one failure the
    /// server structurally cannot fix for itself.
    /// </summary>
    private static string Explain(int exitCode, string transcript)
    {
        var message = new StringBuilder();
        if (transcript.Contains("token", StringComparison.OrdinalIgnoreCase) ||
            transcript.Contains("log in", StringComparison.OrdinalIgnoreCase))
            message.Append("This looks like a missing deploy token. Deploy this section once from Plantoir " +
                           "so the token is stored, then try again. ");
        message.Append($"(The launcher exited with code {exitCode}.)");
        if (transcript.Length > 0) message.Append("\n\nLast output:\n").Append(transcript);
        return message.ToString();
    }

    /// <summary>
    /// What a run's output becomes (#660): every line through the one
    /// dispatch, the folder problems and the links checklist kept, the last
    /// lines of narration kept for the outcome, and narration - never a
    /// machine line - reported as progress. Its own type so a test can feed
    /// it lines (<c>LauncherRunnerCaptureTests</c>).
    /// </summary>
    internal sealed class OutputCapture
    {
        private readonly IProgress<string>? _progress;
        private readonly object _gate = new();
        private readonly Queue<string> _tail = new();
        private readonly List<Plantoir.Core.Models.SiteHealthFinding> _findings = new();
        private readonly HashSet<string> _findingsSeen = new(StringComparer.Ordinal);
        private Plantoir.Core.Assist.LinksChecklistMarker? _linksChecklist;
        private string? _preflightChangesLine;
        private Plantoir.Core.Models.CourseFolderNotOpened? _folderNotOpened;

        /// <summary>The course's folder the run's build could not open (#870), or null.</summary>
        internal Plantoir.Core.Models.CourseFolderNotOpened? FolderNotOpened
        {
            get { lock (_gate) return _folderNotOpened; }
        }

        private readonly bool _holdsTheStepsTrailLines;
        private readonly List<string> _heldStepTrailLines = new();
        private string[]? _linesOfTheNewestReport;
        private readonly List<string> _deployReplacedLines = new();

        /// <summary>The run's PLANTOIR_DEPLOY_REPLACED: lines, in the order printed (#1071 D2a): what its deploy's step reads.</summary>
        internal IReadOnlyList<string> DeployReplacedLines
        {
            get { lock (_gate) return _deployReplacedLines.ToArray(); }
        }

        /// <param name="holdsTheStepsTrailLines">The run names a preview's report
        /// file (#899 Win-20): its dated-pages and repair lines are held for the
        /// caller, which writes them only when the step was made.</param>
        internal OutputCapture(IProgress<string>? progress, bool holdsTheStepsTrailLines = false)
        {
            _progress = progress;
            _holdsTheStepsTrailLines = holdsTheStepsTrailLines;
        }

        /// <summary>
        /// The dated-pages and repair lines held for the step, in the order
        /// printed (#899 Win-20): those of the build whose report line is the
        /// newest, printed before it (#1097), or all so far while there is none.
        /// </summary>
        internal IReadOnlyList<string> HeldStepTrailLines
        {
            get { lock (_gate) return _linesOfTheNewestReport ?? _heldStepTrailLines.ToArray(); }
        }

        internal void Take(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;

            // Every machine line goes through the ONE dispatch the app's
            // console and the scheduled record use (#660), which writes the
            // build's trail lines itself (the maps, My Progress, Swift, the
            // dated pages, a How I Teach page kept off, a repair, a remade
            // Cloudflare project) - before #660 this door read four of the
            // nine and a build the assistant started left the other five
            // nowhere. Kept here: the links checklist (#392), so the
            // assistant can say the checklist WILL be offered only when this
            // build made one, and the folder problems, which the caller
            // reports out of Findings. Recorded here rather than by whatever
            // displays them, because this process is headless and a teacher
            // who asks the assistant to publish leaves no console behind.
            // A build's report line (#899 Win-19): the newest one is kept
            // for the caller, which named the report file, to hand over once
            // the run has ended: a deploy may build more than once (#1097),
            // and the file is as the newest wrote it. Machinery: never
            // progress, never the tail.
            if (Plantoir.Core.Scripting.BuildMachineLines.IsADeployReplacedLine(line))
            {
                lock (_gate) _deployReplacedLines.Add(line.Trim());
                return;
            }
            if (Plantoir.Core.Scripting.PreflightReport.IsTheLine(line))
            {
                lock (_gate)
                {
                    _preflightChangesLine = line.Trim();
                    _linesOfTheNewestReport = _heldStepTrailLines.ToArray();
                    _heldStepTrailLines.Clear();
                }
                return;
            }
            // Held for the step, never written here (#899 Win-20): the caller
            // that names the report writes them once the step is made.
            if (_holdsTheStepsTrailLines && Plantoir.Core.Scripting.BuildMachineLines.IsAStepsTrailLine(line))
            {
                lock (_gate) _heldStepTrailLines.Add(line);
                return;
            }
            var read = Plantoir.Core.Scripting.BuildMachineLines.Record(line);
            if (read.FolderNotOpened is { } folder)
            {
                lock (_gate) _folderNotOpened = folder;
                return;
            }
            if (read.Checklist is { } checklist)
            {
                lock (_gate) _linksChecklist = checklist;
                return;
            }
            if (read.Finding is { } finding)
            {
                lock (_gate)
                {
                    // The same problem in one run is one problem, keyed the
                    // record's own way, as ScriptRunner keys it.
                    if (Plantoir.Core.Scripting.BuildMachineLines.AddFinding(finding, _findingsSeen))
                        _findings.Add(finding);
                }
                return;
            }

            // Any machine line - one read above, or a marker the shared
            // Python adds tomorrow - is JSON, not narration, and NEVER reaches
            // the assistant's progress text or the kept tail: both are read
            // by a teacher through the assistant (CLAUDE.md rule 1,
            // transcriptStripping.machineLines' one rule, as the app's
            // console applies it).
            if (read.WasMachineLine || Plantoir.Core.Scripting.TranscriptBuilder.IsMachineLine(line)) return;

            // Redacted BEFORE it is kept or reported (#739): both leave this
            // process for an outside assistant's conversation, and since the
            // headless deploy passes --account, a failing wrangler call prints
            // the Account ID inside its resource path
            // (problemReportRedaction → accountPath). The same rules as every
            // file the app writes.
            line = Plantoir.Core.Scripting.LogRedactor.Redacting(line);

            lock (_gate)
            {
                _tail.Enqueue(line);
                while (_tail.Count > KeptLines) _tail.Dequeue();
            }
            // The launchers narrate with emoji-led milestone lines; passing
            // them straight through means the assistant's progress messages
            // are the toolchain's own words, not a paraphrase of them.
            _progress?.Report(line.Trim());
        }

        internal (string Transcript, Plantoir.Core.Models.SiteHealthFinding[] Findings,
                  Plantoir.Core.Assist.LinksChecklistMarker? LinksChecklist) Snapshot()
        {
            lock (_gate) return (string.Join("\n", _tail), _findings.ToArray(), _linksChecklist);
        }

        /// <summary>The run's newest <c>PLANTOIR_PREFLIGHT_CHANGES:</c> line, or null.</summary>
        internal string? PreflightChangesLine
        {
            get { lock (_gate) return _preflightChangesLine; }
        }
    }
}

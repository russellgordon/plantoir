import Foundation
import Observation
import OSLog
import Synchronization

/// Runs one of the toolchain's shell scripts and streams its output.
///
/// The app never re-implements toolchain behaviour: everything happens by
/// running the same `setup.sh` / `preview.sh` / `deploy.sh` a teacher would
/// run in Terminal, attached to a pseudo-terminal so interactive steps
/// (like `docker exec -it`) behave exactly as they do on the command line.
@Observable
class ScriptRunner {

    // MARK: - Stored properties

    /// Clean, display-ready output of the running (or finished) script.
    var transcript: TranscriptBuilder = TranscriptBuilder()

    /// True from launch until the script exits.
    var isRunning: Bool = false

    /// The exit code of the most recent run, once it has finished.
    var lastExitCode: Int32?

    /// A launch failure message, if the script could not start at all.
    /// Always a sentence a teacher can read: it reaches the console, the
    /// preview's "Cannot Preview Yet" alert and the assistant, so it never
    /// carries the system's own description of an error (#812's review).
    var launchProblem: String?

    /// What lies behind a launch problem, for the trail and never for a
    /// teacher: which piece the folder is missing, or what the system said
    /// when a run could not get started. Nil for every other launch
    /// problem, and cleared at the start of every run. Every run writes it
    /// to the trail (`run could not be launched`, #930); a section window's
    /// preview adds it to its own `preview could not start` as well.
    var launchProblemDetail: String?

    /// When output last arrived — used to sense a stalled prompt.
    var lastOutputAt: Date = Date()

    /// True when the script appears to be waiting for an answer, with the
    /// question it is waiting on. Maintained HERE rather than in a view,
    /// so nothing decides it while a view body is being evaluated.
    var isAwaitingInput: Bool = false
    var pendingQuestion: String = ""

    /// When this runner last began a task. Lets the interface tell which
    /// of several tasks is the current one once they have all finished.
    var startedAt: Date?

    /// What the script itself accepts as "cancel" at this question, when
    /// it offered one. Sending it lets the script wind itself down and
    /// tidy up, rather than being killed mid-step.
    var pendingCancelToken: String = ""

    /// True when the teacher backed out of a question and the script was
    /// told to stop the way it stops itself.
    var wasCancelled: Bool = false

    /// How far through the current step the task has reported getting —
    /// "125 of 234" while pages are uploading. A slow connection can sit on
    /// one step for minutes, and a bar that does not move reads as a hang.
    var stepDetail: String = ""

    /// What the launcher is waiting for before it sets the folder up again,
    /// as the status line says it — "Waiting for Revise with Claude to finish
    /// deploying MPM2D section 2…" — or empty (GitHub #378, decision 3).
    /// Read from its `PLANTOIR_WAITING_FOR:` lines (`WorkspaceWait`), and
    /// given back by `PLANTOIR_WAITING_FOR: over`, by the next milestone, and
    /// by the run ending, so a launcher killed mid-wait never leaves the line
    /// stuck on a wait that is not happening.
    var waitingSentence: String = ""

    /// When the current wait began, for the status line's counter. Kept
    /// when what is waited for changes: the counter is the whole wait.
    var waitingSince: Date?

    /// True when the teacher stopped the task themselves. Ending a task
    /// on purpose makes it exit non-zero, which is not a failure and
    /// must not be reported as one.
    var wasStoppedByUser: Bool = false

    /// True when a PREVIEW ended because another program deployed (or
    /// built) the course — an outside assistant's deploy, or a publish set
    /// for later — whose build ends that section's serving preview
    /// (`build_site.stop_preview_serving`). The teacher asked for that deploy,
    /// so the end is not a failure and is not shown as one (#433's stack
    /// review, item 6). Decided in `finishRun` by `endedForAnotherProgramsBuild`.
    var wasClosedForADeploy: Bool = false

    /// Asked when a run ends non-zero: is another program building this
    /// course right now? Set by the section window for its preview only
    /// (`WorkLeaseRegistry.anotherProgramIsBuilding`); nil for every other run.
    var endedForAnotherProgramsBuild: (@MainActor () -> Bool)?

    /// Handed a build's `PLANTOIR_PREFLIGHT_CHANGES:` line (#899 U4d-5), once
    /// per run, by the caller that passed `--report-preflight-changes`; it
    /// answers the report file's console sentences when the preview's step
    /// was made, nil when it was not (U4d-5b2, U4d-P2). Only after a step are
    /// the activity record's lines this run held written, whole, and the
    /// sentences shown.
    var whenPreflightReports: (@MainActor (String) -> [String]?)?

    /// Set by a deploy's caller (#1071 D3b): the line is handed over as a
    /// preview's is, but its step is made only when the legs finish, so
    /// the activity lines held for it wait until `answerTheHeldPreflight`.
    /// Every such line of the run is handed over, not the first alone: a
    /// deploy may build again, and the newest report stands (#1097). The
    /// caller answers nil for a report it could not read.
    var answersThePreflightLater: Bool = false

    /// The report file this run's caller named for the build (#899 U4d-P2),
    /// in the working folder's builds folder. Removed when the run ends if
    /// the line never came to read it.
    var preflightReportFile: URL?

    /// The report file's console sentences, once its step is made, waiting
    /// to be added to the transcript after the chunk that carried the line.
    private var sentencesAfterTheStep: [String] = []

    /// Whether this run has handed its preflight line over already: once
    /// per run, so a line seen again lands nothing twice.
    private var hasHandedPreflightReport: Bool = false

    /// The `PLANTOIR_DATED:` and `PLANTOIR_REPAIRED:` lines of a run whose
    /// report line goes to `whenPreflightReports` (#899 U4d-5b2): the pages
    /// they name are in the preview's step, so their activity lines wait
    /// for it, in the order printed, and are dropped when no step is made.
    private var heldStepTrailLines: [String] = []

    /// The lines among them that belong to the newest report a deploy's
    /// caller took (`answersThePreflightLater`, #1097).
    private var reportedStepTrailLines: [String] = []

    /// Set by the section window once its preview has finished building and
    /// answers — the moment it shows the site. A preview that ends BEFORE
    /// this is a failed build, whatever else is happening on the Mac.
    var hasBeenServing: Bool = false

    /// Told once, when a run that had been serving ends and the teacher did
    /// not stop it (#929): another program's deploy closed the preview, or
    /// its server ended. The section window hands back what the preview
    /// held. Set when the page first answers, and let go of at the run's end.
    @ObservationIgnored
    var whenAServedRunEndsByItself: (() -> Void)?

    /// What `build_site.stop_preview_serving` leaves in a serving preview's
    /// output when it SIGKILLs the server: Python's own CalledProcessError
    /// sentence for a child killed by that signal, in the traceback the
    /// uncaught error prints. Read, not added — the launchers are unchanged.
    nonisolated static let killedServerMarker: String = "died with <Signals.SIGKILL: 9>"

    /// Whether a preview's end is "Closed for a deploy" rather than a failure
    /// (#433's stack review, the de80da2f ruling). ALL of: it ended non-zero
    /// and not by the teacher; it had been SERVING; its output shows the
    /// server killed the way `stop_preview_serving` kills it; and another
    /// program holds a build lease on the course.
    ///
    /// The residual, accepted: a lease that names no section (Windows, an
    /// older Plantoir) holds the whole course, so a section-2 deploy there coinciding with a section-1 preview
    /// whose server was SIGKILLed for some other reason reads as closed. It
    /// needs a serving preview's server killed by that exact signal while
    /// another program builds the same course; and even then the output stays
    /// one click away and the trail says what was decided.
    nonisolated static func endIsAClosingForADeploy(
        exitCode: Int32,
        wasStoppedByUser: Bool,
        wasCancelled: Bool,
        hasBeenServing: Bool,
        output: String,
        anotherProgramIsBuilding: Bool
    ) -> Bool {
        if exitCode == 0 || wasStoppedByUser || wasCancelled {
            return false
        }
        if !hasBeenServing {
            return false
        }
        if !output.contains(ScriptRunner.killedServerMarker) {
            return false
        }
        return anotherProgramIsBuilding
    }

    /// True for the moment a caller has this runner finish one script and
    /// immediately start another on it — a multi-destination deploy that
    /// needs a fresh build runs "preview.sh --build-only" then `deploy.sh`
    /// back to back on the SAME runner, so the build's own real exit code
    /// briefly leaves `isRunning == false` with `lastExitCode == 0` before
    /// the deploy script starts. Read literally, that is indistinguishable
    /// from the whole leg being done — `TaskProgressView` treats this flag
    /// as "still running" so the console keeps showing progress instead of
    /// flashing "Done" for a leg that has a second script still to run.
    /// Set by the caller before it waits on the first script's exit; reset
    /// by `run()` itself, so starting anything new always clears it.
    var isBetweenPhases: Bool = false

    /// Set when the pending question is a launcher asking for a
    /// publishing credential, so the interface can explain how to get one
    /// rather than repeating the launcher's one-line prompt. Nil for every
    /// ordinary question.
    var pendingCredentialRequest: CredentialRequest?

    /// The question the script named and is waiting on (#1019): set by its
    /// `PLANTOIR_QUESTION:` line, and let go of when it is answered or the
    /// run is stopped or ends. Nil while an answer already given is typed.
    private(set) var pendingNamedQuestion: NamedQuestion?

    /// Answers the teacher gave before the run began, by question name, each
    /// typed once, when its question is asked. Never on the trail: one may be
    /// a password.
    @ObservationIgnored
    private var answersAlreadyGiven: [String: String] = [:]

    /// The question whose answer is already given, from its line until the
    /// words that ask it: a script asking for a password throws away
    /// anything typed before those words.
    @ObservationIgnored
    private var questionToAnswer: String?

    /// How many questions this runner's scripts have named.
    @ObservationIgnored
    private var questionsNamed: Int = 0

    /// The open share's two lists (#709), read from the launcher's marker
    /// lines as they arrive, and whether the question waiting now is the one
    /// they come before: that question is answered only in the lists' own
    /// sheet, never the plain question alert (fix review H1).
    var planShareLists: PlanShareLists?
    var isAskingAboutPlanShareLists: Bool = false

    /// The two tables made from those lists as their question is asked
    /// (#992): kept here, not in the step that draws them, so the teacher's
    /// moves outlive the step.
    var planShareTables: PlanShareTablesModel?

    /// Where the teacher had moved each document in a share that failed, put
    /// back into the tables of the share Try Again starts.
    var planShareKeptPlaces: [String: PlanShareTable] = [:]

    /// Set by `PlanShareRunner` for a share of unit plans (#833): the
    /// course's folder, whose year's marker the tables' choices are written
    /// into before the question is answered, and whether Share must show the
    /// public-address warning first. Nil and false for every other run.
    var planShareCourseDirectory: URL?
    var planShareWarns: Bool = false

    /// What `PLANTOIR_PLAN_PASSWORD_SAVED:` said in this run (#833):
    /// "waiting" when the dialog after Change Password is owed.
    var planPasswordSaved: String?

    /// What the share's sheet says when this run ended with an address still
    /// open, or not checked (#1087, ruling 187), read from the year's marker
    /// as the run said so; nil otherwise.
    var planStillOpenNotice: PlanSharing.Notice?

    /// The school year this run shares or stops sharing, set by
    /// `PlanShareRunner` beside the course's folder.
    var planShareYear: Int = 0

    /// Set for a later try at a stopped share whose last one failed (#992):
    /// it is on the trail and in the records only if it succeeds. Offline
    /// there is one every three minutes, and problem reports carry both.
    var isRecordedOnlyIfItSucceeds: Bool = false

    /// How far this run's share, or its putting back, has got (#992).
    var planShareSteps: [PlanShareStep] = []

    /// Whether this run said that a program of a stopped share is still in
    /// the way of putting it back (#992).
    var planShareIsStillInUse: Bool = false

    /// Every `PLANTOIR_DEPLOY_REPLACED:` line this run printed (#1071 D1),
    /// whole and trimmed, in order: what a deploy leg replaced, read by
    /// `MultiDestinationDeployRunner` to record the deploy's step (D3a).
    /// A machine line, so the transcript never shows it.
    var deployReplacedLines: [String] = []

    /// The answer the script would use if the teacher simply agreed —
    /// what it showed in square brackets. Offered in the answer field
    /// rather than left in the wording of the question.
    var suggestedAnswer: String = ""

    /// What the current (or most recent) run was, kept so that a record of
    /// it can be written once it finishes. Held here rather than passed
    /// through the termination handler because the handler runs on whatever
    /// thread the process died on, and this is read on the main actor.
    private var runScriptName: String = ""
    private var runArguments: [String] = []
    private var runWorkingFolderPath: String = ""

    /// When this run's record was last written to disk, so a long task
    /// refreshes its record occasionally rather than on every chunk.
    private var recordWrittenAt: Date?

    /// The pending "output has gone quiet, write the record" work.
    private var recordWrite: Task<Void, Never>?

    /// Where a finished task's record is written. Replaceable so a test can
    /// point it at a folder of its own rather than at the real one.
    var reportStore: ProblemReportStore = ProblemReportStore.standard

    private var promptCheck: Task<Void, Never>?

    private var process: Process?
    private var terminal: PseudoTerminal?

    /// Callers of `waitUntilFinished()` parked here until the script
    /// actually exits — see that function for why this replaced polling.
    private var finishedContinuations: [CheckedContinuation<Bool, Never>] = []

    /// Output that has arrived but not yet been shown. Chunks land on a
    /// background queue and reach the interface at a fixed, modest rate.
    nonisolated private let outputBuffer: OutputBuffer = OutputBuffer()

    /// How often buffered output reaches the interface.
    nonisolated private static let flushInterval: TimeInterval = 0.15

    /// A test's hook, run on the reading thread before each read of the
    /// script's output, so a test can hold the reader back past the
    /// script's exit (#1099). Nil, and so nothing, outside a test.
    nonisolated static let beforeEachOutputReadForTests: Mutex<(@Sendable () -> Void)?> = Mutex(nil)

    // MARK: - Computed properties

    /// The waiting question, when the website address sheet asks it.
    var websiteAddressQuestion: NamedQuestion? {
        guard let pendingNamedQuestion, pendingNamedQuestion.asksForAWebsiteAddress else {
            return nil
        }
        return pendingNamedQuestion
    }

    /// True when the last run finished with exit code 0.
    var lastRunSucceeded: Bool {
        if let lastExitCode {
            return lastExitCode == 0
        }
        return false
    }

    // MARK: - Every run in flight, across every window

    /// The runners with a script actually running, in any window.
    ///
    /// A runner is `@State` on the view that started it, so nothing outside
    /// that view can reach one — which was fine until quitting needed to end
    /// a preview the way the Stop button does. Registered here for the whole
    /// life of a run and taken out again when it finishes, so nothing has to
    /// be reset between tests either.
    private(set) static var runsInFlight: [ScriptRunner] = []

    /// Set once a process has begun to leave — the MCP server whose client
    /// went away (#156) — so no launcher starts after the ones in flight have
    /// been stopped. A deploy's next leg would otherwise begin the moment its
    /// build was stopped, and outlive the process with no lease saying so.
    static var refusesNewRuns: Bool = false

    /// What a teacher reads when the system would not open a terminal for a
    /// run, or would not launch it (#812's review). It used to be followed
    /// by the system's own description, which named the app's internal
    /// module and error type ("QuartzTeachers.PseudoTerminalError error 0")
    /// and gave nothing to act on; that description is kept in
    /// `launchProblemDetail` instead, which `run` writes to the trail
    /// (#930). The remedy is the one the launchers
    /// already give when the website builder will not start
    /// (`hostBlockClash.saysWhenAStartIsRefused` in `app-rules.json`):
    /// both failures are the Mac running short of something, which a
    /// restart puts right.
    static let couldNotGetStarted: String =
        "Could not get started. Try again, or restart this Mac if it happens again."

    /// What a teacher reads when the launcher a run needs is not in the
    /// working folder. It used to name the launcher's file in brackets
    /// ("(preview.sh)"), which since #812 reached the "Cannot Preview Yet"
    /// alert and named a piece of the machinery there (rule 1 of the
    /// repository's CLAUDE.md). The file's name is kept in
    /// `launchProblemDetail` instead.
    static let folderIsMissingAPiece: String =
        "This working folder is missing a piece it needs. Try choosing your working folder again from the File menu."

    /// The shell every launcher runs under. A variable only so a test can
    /// point it at a program that is not there and meet the launch failure
    /// for real (`ScriptRunnerLaunchProblemTests`); nothing else sets it.
    static var shell: URL = URL(fileURLWithPath: "/bin/bash")

    /// The launcher's process id while it runs, or nil.
    var processIdentifier: Int32? {
        guard let process else {
            return nil
        }
        if !process.isRunning {
            return nil
        }
        return process.processIdentifier
    }

    /// Ends every live PREVIEW, host side, the way the Stop button does.
    ///
    /// Called at quit, and deliberately narrow. A preview server's launcher
    /// keeps running for as long as the preview is up, and — measured — a
    /// child on a pseudo-terminal is reparented rather than killed when the
    /// app goes, so without this the launcher can outlive the app, the quit
    /// script's host-side check sees it, and the quit frees neither the
    /// container nor the machine under it. That is the common case, not a
    /// corner of one.
    ///
    /// A publish is NOT ended here, and that is a decision rather than an
    /// oversight: the teacher was asked and chose to quit anyway, and
    /// Plantoir should not then be the thing that kills their publish. It
    /// will very likely stop on its own regardless — `deploy.sh` runs under
    /// `set -euo pipefail` and its pseudo-terminal goes with the app, so its
    /// next line of output fails (measured) — which is why the question says
    /// quitting "could leave it unfinished" rather than promising either
    /// outcome. `--build-only` is excluded for the same reason, being a
    /// publish's own build, and `--stop` because a stop is the thing being
    /// asked for.
    static func stopEveryLivePreview() {
        for runner in runsInFlight {
            if runner.isALivePreview {
                runner.stopByUser()
            }
        }
    }

    /// The names of the report files the runs in flight have named for
    /// their builds (#899 U4d-P2), so the sweep of a builds folder keeps
    /// them and removes any other (#899 U4d-Q).
    static func reportFileNamesInUse() -> [String] {
        var names: [String] = []
        for runner in runsInFlight {
            if let reportFile = runner.preflightReportFile {
                names.append(reportFile.lastPathComponent)
            }
        }
        return names
    }

    /// Adds a runner to the list, once.
    private static func rememberInFlight(_ runner: ScriptRunner) {
        for existing in runsInFlight where existing === runner {
            return
        }
        runsInFlight.append(runner)
    }

    /// Takes a runner out of the list when its script has finished.
    private static func forgetInFlight(_ runner: ScriptRunner) {
        var remaining: [ScriptRunner] = []
        for existing in runsInFlight where existing !== runner {
            remaining.append(existing)
        }
        runsInFlight = remaining
    }

    /// Whether this run is a preview server rather than a build or a publish.
    var isALivePreview: Bool {
        if runScriptName != "preview.sh" {
            return false
        }
        for argument in runArguments {
            if argument == "--stop" || argument == "--build-only" {
                return false
            }
        }
        return isRunning
    }

    // MARK: - Functions

    /// Starts a script (e.g. "preview.sh") from the working folder.
    ///
    /// `keepingTranscript` continues an earlier run's output, so a task
    /// made of two scripts (build, then publish) reads as one job.
    func run(
        scriptNamed scriptName: String,
        arguments: [String],
        workingDirectory: URL,
        keepingTranscript: Bool = false
    ) {
        if isRunning {
            return
        }
        launchProblemDetail = nil
        if ScriptRunner.refusesNewRuns {
            launchProblem = "Plantoir is closing, so nothing new was started."
            return
        }
        // The BACKSTOP for a way in nobody thought of (#476): while the
        // folder's tools are still being copied, or that copy failed and
        // has not been retried, nothing builds from them. The buttons that
        // can start a run are greyed with this sentence first, and the
        // app's own robots (the assistant's server, a headless rebuild or
        // deploy) wait for the copy instead of meeting this. Asked here,
        // before the transcript is cleared, as the closing check above is.
        if let reason = ToolchainReadiness.shared.reasonToWait(workingDirectory) {
            launchProblem = reason
            return
        }

        if !keepingTranscript {
            transcript = TranscriptBuilder()
        }
        lastExitCode = nil
        launchProblem = nil
        // Every run answers for itself. This runner is `@State` on the section
        // window and is reused for every preview in it, so keeping findings
        // across runs meant a teacher who fixed the problem in Obsidian and
        // previewed again was shown the SAME dialog — the nagging this whole
        // feature is supposed to avoid, produced by the feature itself.
        //
        // Guarded exactly as the transcript above is, and for the same reason:
        // a deploy runs `preview.sh --build-only` and then `deploy.sh` on THIS
        // runner with `keepingTranscript: true`, and only the build phase
        // announces health. Clearing unconditionally emptied the array between
        // the two, so a deploy threw away the findings it had just collected.
        // The preview's announced address is collected the same way and
        // forgotten by the same call, for the same reason.
        forgetWhatThePreviousRunSaid(keepingTranscript: keepingTranscript)
        wasCancelled = false
        wasStoppedByUser = false
        forgetTheNamedQuestion()
        wasClosedForADeploy = false
        hasBeenServing = false
        isBetweenPhases = false
        stepDetail = ""
        waitingSentence = ""
        waitingSince = nil

        let scriptURL: URL = workingDirectory.appendingPathComponent(scriptName)
        if !FileManager.default.fileExists(atPath: scriptURL.path) {
            launchProblem = ScriptRunner.folderIsMissingAPiece
            noteItCouldNotBeLaunched(scriptName, because: "the working folder has no " + scriptName)
            return
        }

        var newTerminal: PseudoTerminal
        do {
            newTerminal = try PseudoTerminal()
        } catch {
            launchProblem = ScriptRunner.couldNotGetStarted
            noteItCouldNotBeLaunched(scriptName, because: "the system said: " + error.localizedDescription)
            return
        }

        let newProcess: Process = Process()
        newProcess.executableURL = ScriptRunner.shell
        var fullArguments: [String] = [scriptURL.path]
        for argument in arguments {
            fullArguments.append(argument)
        }
        newProcess.arguments = fullArguments
        newProcess.currentDirectoryURL = workingDirectory

        // GUI apps inherit a minimal PATH; the launchers need to find docker
        // and colima the way a Terminal session does. One definition, shared
        // with the quit path and with a scheduled publish — see
        // `HelperPrograms`, which also explains why the pinned copies
        // Plantoir downloaded come FIRST.
        var environment: [String: String] = HelperPrograms.environment(
            basedOn: ProcessInfo.processInfo.environment
        )
        environment["TERM"] = "xterm-256color"
        newProcess.environment = environment

        newProcess.standardInput = newTerminal.slaveHandle
        newProcess.standardOutput = newTerminal.slaveHandle
        newProcess.standardError = newTerminal.slaveHandle

        // The run finishes only after its output has been read to the end
        // of what the script wrote (#1099): the exit reads what is left,
        // in order with the reader, before the finish is queued. See
        // `PseudoTerminalReader`.
        let reader: PseudoTerminalReader = PseudoTerminalReader(handle: newTerminal.masterHandle)
        reader.start(delivering: { text in
            self.bufferOutput(text)
        })

        newProcess.terminationHandler = { finishedProcess in
            let exitCode: Int32 = finishedProcess.terminationStatus
            reader.readToTheEnd(delivering: { text in
                self.bufferOutput(text)
            })
            Task { @MainActor in
                self.finishRun(exitCode: exitCode)
            }
        }

        do {
            try newProcess.run()
        } catch {
            launchProblem = ScriptRunner.couldNotGetStarted
            noteItCouldNotBeLaunched(scriptName, because: "the system said: " + error.localizedDescription)
            // Nothing will read this terminal, so give it back (#930).
            newTerminal.masterHandle.readabilityHandler = nil
            try? newTerminal.masterHandle.close()
            try? newTerminal.slaveHandle.close()
            return
        }

        process = newProcess
        terminal = newTerminal
        isRunning = true
        startedAt = Date()
        // The quiet timer measures silence from THIS task's start, not
        // from whenever the runner happened to be created. A runner is
        // built when its window or sheet appears, so without this the
        // first "still working… (Ns)" counted the time the teacher spent
        // filling in the form — opening at 35s and reading like a stall.
        lastOutputAt = Date()
        runScriptName = scriptName
        runArguments = arguments
        runWorkingFolderPath = workingDirectory.path
        ScriptRunner.rememberInFlight(self)
        // Redacted even here. The arguments carry a Cloudflare Account ID
        // and a folder path with the teacher's account name in it, and
        // `.public` in a Logger means exactly that — written out in full,
        // to a log this app does not own and cannot clean up afterwards.
        let describedArguments: String = LogRedactor.redacting(arguments.joined(separator: " "))
        AppLog.output.info("Started \(scriptName, privacy: .public) \(describedArguments, privacy: .public)")
        // A record exists from the first moment, not only at the end. A
        // PREVIEW never ends on its own — it serves until the teacher stops
        // it — so waiting for the finish meant the likeliest thing anybody
        // reports ("the preview is stuck") was the one thing that left no
        // trace at all.
        recordWrittenAt = nil
        // A process that never passed through the app's launch — the one
        // Claude Code starts with `--mcp-stdio` — has not asked the helper
        // programs anything yet. Ask now, in the background, so the record
        // this task writes when it finishes carries a measurement rather
        // than "not checked yet".
        if ProblemReportEnvironment.measuredHelperDescription == nil {
            ScriptRunner.refreshHelperVersions()
        }
        writeRecordOfRun(exitCode: nil)
        if isRecordedOnlyIfItSucceeds {
            return
        }
        ActivityTrail.note(.taskStarted, "started " + LogRedactor.redacting(([scriptName] + arguments).joined(separator: " ")))
    }

    /// Keeps what lies behind a run that could not be launched, for the
    /// trail and never for the console (#930): the one place every kind of
    /// run comes through.
    private func noteItCouldNotBeLaunched(_ scriptName: String, because detail: String) {
        launchProblemDetail = detail
        if isRecordedOnlyIfItSucceeds {
            return
        }
        ActivityTrail.note(
            .runCouldNotBeLaunched,
            LogRedactor.redacting(scriptName + " could not be launched: " + detail)
        )
    }

    /// Waits for the current run to finish; true when it succeeded.
    /// Waits for the script to end. The result says whether it succeeded;
    /// callers that only need to sequence work after the script (whatever
    /// its outcome) are free to ignore it.
    ///
    /// Event-driven rather than polled: `finishRun()` resumes every parked
    /// caller the instant it sets `isRunning = false`, instead of a caller
    /// noticing only on its next poll. That gap used to be visible — a
    /// multi-destination deploy that builds before its first leg runs this
    /// TWICE on the same runner (build, then deploy), back to back with no
    /// suspension point between them; with polling at 300ms, the runner's
    /// freshly-"finished" state (a real exit code, nothing left running)
    /// could sit on screen for up to 300ms and render as "Done" before the
    /// very next line put it back to work — indistinguishable from the
    /// whole leg finishing early. Resuming immediately collapses that gap
    /// to effectively nothing.
    @discardableResult
    func waitUntilFinished() async -> Bool {
        if !isRunning {
            return lastExitCode == 0
        }
        return await withCheckedContinuation { continuation in
            finishedContinuations.append(continuation)
        }
    }

    /// Sends one line of input to the script, as if typed in Terminal.
    func send(line: String) {
        isAwaitingInput = false
        forgetTheNamedQuestion()
        pendingCredentialRequest = nil
        isAskingAboutPlanShareLists = false
        guard let terminal else {
            return
        }
        let data: Data = Data((line + "\n").utf8)
        try? terminal.masterHandle.write(contentsOf: data)
    }

    /// Keeps an answer the teacher has already given, to be typed the first
    /// time the script asks the question of that name (`scriptQuestions`).
    /// Give it before the run begins.
    func holdAnswer(_ answer: String, toQuestionNamed name: String) {
        answersAlreadyGiven[name] = answer
    }

    /// Whether an answer to this question is still to be typed.
    func holdsAnAnswer(toQuestionNamed name: String) -> Bool {
        return answersAlreadyGiven[name] != nil
    }

    /// Lets go of every answer still to be typed: one may be a password.
    func forgetTheAnswersAlreadyGiven() {
        answersAlreadyGiven = [:]
        questionToAnswer = nil
    }

    private func forgetTheNamedQuestion() {
        pendingNamedQuestion = nil
        questionToAnswer = nil
    }

    /// Backs out of the question the way the script's own cancel option
    /// would, so its clean-up runs. Without such an option there is
    /// nothing safe to send, so the question is simply dismissed.
    func cancelPendingQuestion() {
        wasCancelled = true
        isAwaitingInput = false
        forgetTheNamedQuestion()
        pendingCredentialRequest = nil
        if pendingCancelToken.isEmpty {
            // No option to decline, so the only way to honour Cancel is
            // to stop the task itself.
            terminate()
            return
        }
        send(line: pendingCancelToken)
    }

    /// Sends raw text (no newline added) to the script.
    func send(rawText: String) {
        guard let terminal else {
            return
        }
        let data: Data = Data(rawText.utf8)
        try? terminal.masterHandle.write(contentsOf: data)
    }

    /// Stops the task because the teacher asked it to stop.
    func stopByUser() {
        wasStoppedByUser = true
        stopWaitingForAnAddress()
        terminate()
    }

    /// Cancels the task because the teacher asked to cancel it.
    ///
    /// Sends an interrupt signal (Control-C) through the pseudo-terminal
    /// so the foreground process group can handle signal traps and exit
    /// cleanly, falling back to a direct process termination after two seconds.
    func cancelByUser(onCleanup: (() -> Void)? = nil) {
        wasCancelled = true
        wasStoppedByUser = true
        stopWaitingForAnAddress()
        onCleanup?()
        send(rawText: "\u{03}")
        // Two seconds for the script to end by itself, then this run and no
        // other is ended: a new run may have begun on this runner (#1033).
        let cancelledProcess: Process? = process
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(2))
            guard let self, let cancelledProcess, self.process === cancelledProcess else {
                return
            }
            self.terminate()
        }
    }

    /// Cancels the task at a question that has its own way out: the script is
    /// told, and stops the way it stops itself.
    func cancelByUser(answering wayOut: String) {
        wasCancelled = true
        wasStoppedByUser = true
        send(line: wayOut)
    }

    /// Closes the address sheet as the run is stopped.
    private func stopWaitingForAnAddress() {
        if websiteAddressQuestion != nil {
            isAwaitingInput = false
        }
        forgetTheNamedQuestion()
    }

    /// Stops the running script.
    ///
    /// Note: this terminates the script process itself. A Quartz preview
    /// server left behind inside the container is cleaned up by the
    /// toolchain on the next preview run (it frees port 8081 first).
    func terminate() {
        guard let process else {
            return
        }
        if process.isRunning {
            process.terminate()
        }
    }

    /// The milestones for whatever this runner was started to do, set by
    /// the view that launches it. Drives the deterministic progress bar.
    var milestones: [TaskMilestone] = [] {
        didSet {
            reachedMilestoneCount = 0
            unscannedOutput = ""
        }
    }

    /// Milestones detected so far. Tracked as output ARRIVES rather than
    /// by re-reading the whole transcript on every refresh, which stalls
    /// the main thread once a long publish fills it.
    private var reachedMilestoneCount: Int = 0

    /// Output not yet scanned for markers (kept small).
    private var unscannedOutput: String = ""

    /// How many milestones have been reached (0…milestones.count).
    var milestonesReached: Int {
        if milestones.isEmpty {
            return 0
        }
        // A finished, successful task has completed everything.
        if !isRunning && lastExitCode == 0 {
            return milestones.count
        }
        return reachedMilestoneCount
    }

    /// Runs the test's hook, if a test set one.
    nonisolated static func runTheReadHookForTests() {
        let hook: (@Sendable () -> Void)? = beforeEachOutputReadForTests.withLock { storedHook in
            return storedHook
        }
        hook?()
    }

    /// Takes a chunk from the reading queue and schedules a flush.
    /// Runs OFF the main actor, so it must not touch observed state.
    nonisolated private func bufferOutput(_ text: String) {
        let needsScheduling: Bool = outputBuffer.add(text)
        if !needsScheduling {
            return
        }
        // The delay is the behaviour: chunks arriving close together reach
        // the interface as one update.
        Task { @MainActor in
            try? await Task.sleep(for: .seconds(ScriptRunner.flushInterval))
            self.flushBufferedOutput()
        }
    }

    /// Hands everything buffered to the interface in one update.
    private func flushBufferedOutput() {
        let buffered: (text: String, chunkCount: Int) = outputBuffer.take()
        let text: String = buffered.text
        let chunkCount: Int = buffered.chunkCount

        if text.isEmpty {
            return
        }
        let started: Date = Date()
        receiveOutput(text)
        refreshRecordIfDue()
        let elapsed: TimeInterval = Date().timeIntervalSince(started)
        if elapsed > 0.05 || chunkCount > 200 {
            AppLog.output.warning("""
                Slow flush: \(chunkCount) chunks, \(text.count) characters, \
                \(elapsed, format: .fixed(precision: 3))s, transcript now \
                \(self.transcript.lines.count) lines
                """)
        }
    }

    /// The single entry point for output arriving from a running script:
    /// records it and folds it into the milestone count. (Tests feed
    /// simulated output through here too, so both paths behave alike.)
    func receiveOutput(_ text: String) {
        // Findings are read from the RAW text first: the transcript drops the
        // machine-readable lines on the way in (they are machinery, and a
        // teacher reads that console), so anything that wants them must take
        // them before they are filtered out. The preview's address is read
        // from the same complete lines, as they arrive — see
        // `announcedPreviewAddress` for why it cannot wait.
        collectCompleteLines(in: text)
        transcript.append(rawText: text)
        // A preview's step decided by a line in this chunk: its sentences
        // follow the chunk's text (#899 U4d-P2).
        showTheSentencesAfterTheStep()
        advanceMilestones(with: text)
        lastOutputAt = Date()

        // Fresh output means the script is working, not waiting.
        isAwaitingInput = false
        pendingCredentialRequest = nil
        if websiteAddressQuestion != nil {
            // Known by its name: no waiting for quiet, and no reading of the
            // words that ask it.
            promptCheck?.cancel()
            isAwaitingInput = true
            return
        }
        schedulePromptCheck()
    }

    /// After a quiet spell, decide whether the script is sitting at a
    /// question and, if so, publish it for the interface to ask.
    private func schedulePromptCheck() {
        promptCheck?.cancel()
        // The delay is the behaviour: three seconds with nothing said.
        promptCheck = Task { @MainActor in
            try? await Task.sleep(for: .seconds(3))
            if Task.isCancelled {
                return
            }
            if !self.isRunning {
                return
            }
            let line: String = self.transcript.currentLine.trimmingCharacters(in: .whitespaces)
            if line.isEmpty {
                return
            }
            if ScriptRunner.looksLikeQuestion(line) {
                let asked = ScriptRunner.separateDefaultAnswer(from: line)
                self.pendingQuestion = asked.question
                self.suggestedAnswer = asked.suggestedAnswer
                self.pendingCancelToken = asked.cancelToken
                self.isAskingAboutPlanShareLists = PlanShareLists.isTheListsQuestion(asked.question)
                if self.isAskingAboutPlanShareLists {
                    self.readyThePlanShareTables()
                }
                self.pendingCredentialRequest = self.isAskingAboutPlanShareLists
                    ? nil : CredentialRequest.matching(asked.question)
                if let request = self.pendingCredentialRequest {
                    // A first publish that "never finished" is usually
                    // this: a task waiting behind a dialog nobody saw.
                    // The line names WHICH credential; the answer to it
                    // is a secret and is never recorded.
                    let asked: String = CredentialRequest.isForSharedUnitPlans(named: request.name)
                        ? PlanShareAnswersWording.trailName : request.fieldLabel
                    ActivityTrail.note(.askedForACredential, "asked for the " + asked)
                }
                self.isAwaitingInput = true
            }
        }
    }

    /// Makes the two tables, once a run, when the lists' question is asked.
    func readyThePlanShareTables() {
        if planShareTables != nil {
            return
        }
        planShareTables = PlanShareTablesModel(
            lists: planShareLists ?? PlanShareLists(), keeping: planShareKeptPlaces
        )
    }

    /// A deploy to GitHub Pages stopped by files that are too large, for the
    /// table that lists them (#669); nil for any other ending.
    var gitHubFilesTooLarge: GitHubPagesFailure? {
        let recent: String = transcript.recentText(maximumCharacters: 8000)
        guard let failure = FailureExplainer.gitHubPagesFailure(in: recent), !failure.files.isEmpty else {
            return nil
        }
        return failure
    }

    /// A plain-language reason the task failed, when its output shows a
    /// trouble the app recognises. Nil means show the output instead.
    var failureExplanation: String? {
        return FailureExplainer.explanation(in: transcript.recentText(maximumCharacters: 8000))
    }

    /// The local address the preview will serve at, once the launcher has
    /// announced it. The host port belongs to this folder's container and
    /// is not knowable in advance, so the announcement is the truth — and
    /// nil means nothing has been announced, never "try the usual port".
    var previewAddress: URL? {
        return announcedPreviewAddress
    }

    /// Reads "Preview will be available at: http://localhost:8091/" from
    /// the output, taking the LAST announcement.
    ///
    /// Give it whole lines with the control sequences already taken out —
    /// `rememberPreviewAnnouncement(in:)` does. Handed a raw chunk of
    /// terminal output it can return an address with the RIGHT port and a
    /// garbage path: Swift folds "\r\n" into one Character, so the split
    /// below does not split terminal text at all, the "line" runs on to the
    /// end of the chunk, and `URL(string:)` percent-encodes the rest into the
    /// path (`http://127.0.0.1:8101/%0D%0A…`, measured on a real first
    /// preview, GitHub #235).
    static func previewAddress(in text: String) -> URL? {
        let marker: String = "Preview will be available at: "
        var found: URL?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine)
            guard let markerRange = line.range(of: marker) else {
                continue
            }
            let address: String = String(line[markerRange.upperBound...]).trimmingCharacters(in: .whitespaces)
            // Poll by numeric address: Safari-style localhost/IPv6 quirks
            // do not apply to URLSession, but consistency costs nothing.
            let numeric: String = address.replacingOccurrences(of: "localhost", with: "127.0.0.1")
            if let url = URL(string: numeric), url.port != nil {
                found = url
            }
        }
        return found
    }

    /// The published site's address, if the output announced one.
    /// The teacher's own domain for the section being published, applied
    /// to the live-site link when set.
    var customDomainForLinks: String?

    var publishedSiteURL: URL? {
        guard let parsed = ScriptRunner.publishedSiteURL(in: transcript.recentText(maximumCharacters: 8000)) else {
            return nil
        }
        return ScriptRunner.applyingCustomDomain(customDomainForLinks, to: parsed)
    }

    /// What the build said was wrong with this course's folders.
    ///
    /// Collected as output ARRIVES rather than read back off the transcript,
    /// which is the one thing about this that is easy to get wrong: every
    /// other structured-line reader here works from
    /// `transcript.recentText(maximumCharacters: 8000)`, and that is a TAIL.
    /// The health lines are printed in the middle of a build — before Quartz
    /// runs — so on any real build they have scrolled well past the end of an
    /// 8,000-character window by the time anybody asks.
    private(set) var healthFindings: [SiteHealthFinding] = []

    /// The folder this run's build could not open (#870), kept as its line
    /// arrives because the console leaves every machine line out.
    private(set) var folderNotOpened: CourseFolderNotOpened?

    /// The build's word that it has written (or removed) the links checklist
    /// offer (#379), collected as it arrives for the reason `healthFindings`
    /// is. The window acts on THIS, never on the #333 finding alone: the
    /// finding is announced before the offer can exist.
    private(set) var linksChecklistMarkers: [LinksChecklistMarker] = []

    /// The build's word that a section's Problems record changed (#717),
    /// collected as it arrives for the reason `healthFindings` is. The window
    /// reloads the record and decides the alert from THIS, never from the
    /// findings, which are said before the record is written.
    private(set) var problemsMarkers: [SectionProblemsMarker] = []

    /// The address the launcher announced for this run's preview — the last
    /// one, when there is more than one — and nil until it has announced one.
    ///
    /// Collected as output ARRIVES, for the reason `healthFindings` is (read
    /// its comment above). This used to be read back off
    /// `recentText(maximumCharacters: 8000)`, and the announcement is printed
    /// EARLY: on a real first preview it had scrolled out of that tail by the
    /// time Quartz said its server had started — found at the first of the
    /// preview wait's three phases, nil by the second — and survived only
    /// because the wait happened to remember what it had seen (GitHub #235).
    ///
    /// Deliberately no fallback to the tail, and none to a port: nothing
    /// reaches this runner by any road but `receiveOutput`, so a second
    /// reader could only ever find a staler or a wronger answer.
    ///
    /// Read it only WHILE the run is going. A run that ends in the middle of
    /// the announcement — right after `…localhost:8`, say — has that half
    /// line read as finished when the run ends, and it parses as an address.
    /// Harmless today (measured by the review: the preview wait returns on
    /// the run's end before it looks), and written here so nobody trusts it
    /// after the fact.
    private(set) var announcedPreviewAddress: URL?

    /// True once this run has printed the builder's "Launching Quartz
    /// preview" line: the build script has freed the preview's port and is
    /// starting ITS server, so an answer from the address from now on can
    /// only be this run's (`SectionDetailView.waitForPreviewServer`, phase 1).
    ///
    /// Collected as output arrives, like the address above, so the preview
    /// wait can wait ON it (`ScriptRunnerWait`) rather than reading the
    /// whole transcript once a second to find out (#998).
    private(set) var hasAnnouncedQuartzLaunch: Bool = false

    /// The words of that line, as `build_site.py` prints them.
    static let quartzLaunchLine: String = "Launching Quartz preview"

    /// True once this run has printed Quartz's "Started a Quartz server"
    /// line, which is when the quiet bound starts (#225). Collected as it
    /// arrives, so the preview's wait is woken by it.
    private(set) var hasAnnouncedServerStarted: Bool = false

    /// True once this run has said its site has landed (#1011): built,
    /// checked, copied and being served. The preview opens on this.
    private(set) var hasAnnouncedSiteLanded: Bool = false

    /// Whatever arrived after the last newline, kept until the rest of the
    /// line turns up.
    ///
    /// Output arrives in PTY-sized chunks, not lines — which is why
    /// `TranscriptBuilder` keeps a `currentLine` at all. The health payload is
    /// the LONGEST line a build prints, so it is the likeliest of all to
    /// straddle a read boundary; without this, a split marker line failed both
    /// the prefix test and the JSON parse and was dropped silently, and the
    /// finding never reached the dialog, the assistant, or the trail.
    ///
    /// The preview's announcement needs it just as much, and fails worse
    /// without it: cut after `…localhost:8`, `:81` or `:810`, the first half
    /// is a VALID address on the wrong port, and the rest of the line arrives
    /// in the next chunk without the words that mark it — measured by cutting
    /// the real line at every point.
    private var pendingLine: String = ""

    /// Reads whatever is left in the carry-over buffer as a finished line.
    /// Seams for the tests, which cannot start a real script but must be able
    /// to prove that a finding survives the END of a run and the SECOND phase
    /// of a deploy — the two places findings were being silently dropped.
    func simulateFinishForTesting(exitCode: Int32) {
        finishRun(exitCode: exitCode)
    }

    func prepareForContinuationForTesting(keepingTranscript: Bool) {
        forgetWhatThePreviousRunSaid(keepingTranscript: keepingTranscript)
    }

    /// The one implementation, so the test seam above exercises what `run()`
    /// actually does rather than a copy of it. A duplicated reset would pass
    /// while the real path regressed — which is precisely how the scheduled
    /// log's append bug got through its own test.
    private func forgetWhatThePreviousRunSaid(keepingTranscript: Bool) {
        if keepingTranscript {
            return
        }
        healthFindings = []
        folderNotOpened = nil
        linksChecklistMarkers = []
        problemsMarkers = []
        announcedPreviewAddress = nil
        hasAnnouncedQuartzLaunch = false
        hasAnnouncedServerStarted = false
        hasAnnouncedSiteLanded = false
        planShareLists = nil
        planShareTables = nil
        isAskingAboutPlanShareLists = false
        planPasswordSaved = nil
        planStillOpenNotice = nil
        planShareSteps = []
        planShareIsStillInUse = false
        deployReplacedLines = []
        hasHandedPreflightReport = false
        heldStepTrailLines = []
        reportedStepTrailLines = []
        sentencesAfterTheStep = []
        pendingLine = ""
    }

    private func flushPendingLine() {
        let leftover: String = pendingLine
        pendingLine = ""
        if leftover.isEmpty {
            return
        }
        rememberHealthFindings(in: leftover)
        handPreflightReport(in: [leftover])
        rememberPreviewAnnouncement(in: [leftover])
        rememberWhatIsWaitedFor(in: [leftover])
    }

    private func rememberHealthFindings(in text: String) {
        // On a preview whose report line lands as a step, the dated pages
        // and the front page's quotes are in that step: their lines wait
        // for it (#899 U4d-5b2), and are written by `handPreflightReport`.
        let holdsTheStepsLines: Bool = whenPreflightReports != nil
        if holdsTheStepsLines {
            holdTheStepsTrailLines(in: text)
        } else {
            // The pages the build gave their class's date (#275, #276), by
            // name. Read here because this is where finished lines of output
            // arrive, carried over a chunk boundary like the health lines below.
            ScriptRunner.noteThePagesDated(from: text)
        }
        // Which curriculum maps the build wrote (#128), read the same way.
        CoverageMapsBuilt.noteOnTheTrail(from: text)
        // What the build did about My Progress (#545), read the same way.
        MyProgressBuilt.noteOnTheTrail(from: text)
        // A launcher that waited for, or refused on, something running in
        // the folder's workspace before remaking it (#94).
        WorkspaceInUseReport.noteOnTheTrail(from: text)
        // Work left in the workspace by a program that had closed, which the
        // launcher ended before setting the folder up again (#378).
        LeftoverWorkReport.noteOnTheTrail(from: text)
        // A section's Cloudflare project made again because it was not in
        // the account any more (2026-09-30).
        CloudflareProjectRemadeReport.noteOnTheTrail(from: text)
        // The Cloudflare token's end date a deploy read (#696), kept for the
        // section's Deploy screen.
        DeployTokenEndReport.remember(from: text, source: .deploy)
        // A share of a course's unit plans: shared, refused or stopped (#709).
        PlanShareReport.noteOnTheTrail(from: text)
        // A preview whose address was held by something else on this Mac,
        // or whose look could not be made (#310).
        PreviewAddressHeldReport.noteOnTheTrail(from: text)
        // A folder whose workspace was made again, and why (#684).
        FolderSetUpAgainReport.noteOnTheTrail(from: text)
        // The helper programs installed and the website builder created on
        // a first run, and where each came from (#312).
        HelperBootstrapReport.noteOnTheTrail(from: text)
        // How getting Swift ready ended, when this preview built the Swift
        // image or could not (#635).
        SwiftGotReadyReport.noteOnTheTrail(from: text)
        // What this build downloaded for its pages the first time they used
        // it, or why it stopped without it (#674).
        KeptDownloadsReport.noteOnTheTrail(from: text)
        // Which course files this build's site leaves off, and anything the
        // check after the build put back or took out (#901).
        SiteFilesReport.noteOnTheTrail(from: text)
        // A folder this run's build could not open, so it stopped (#870).
        if let found = CourseFolderNotOpened.reading(text) {
            folderNotOpened = found
        }
        CourseFolderNotOpened.noteOnTheTrail(from: text)
        // A How I Teach page the course had listed for the website, kept off
        // it by this build (#209).
        HowITeachKeptOffReport.noteOnTheTrail(from: text)
        // How many files and folders kept by Undo this build left off the
        // website (#1068).
        KeptByUndoLeftOffReport.noteOnTheTrail(from: text)
        // Why this build could not set up the site's diagrams (#566), which
        // the build's own message leaves out.
        DiagramsNotSetUpReport.noteOnTheTrail(from: text)
        // Something the build put right in the teacher's own files, such as
        // a front page's title it quoted (#584).
        if !holdsTheStepsLines {
            BuildRepairReport.noteOnTheTrail(from: text)
        }
        for marker in LinksChecklistMarker.markers(in: text) {
            linksChecklistMarkers.append(marker)
            // The build has written what the band's line about hidden pages
            // reads, after its problems line (#991).
            SectionProblems.shared.noteAMarkerArrived()
        }
        for marker in SectionProblemsMarker.markers(in: text) {
            problemsMarkers.append(marker)
            // Whichever run printed it — a preview, a deploy that outlived
            // its view, the assistant's — the sidebar reads the records again.
            SectionProblems.shared.noteAMarkerArrived()
        }
        for finding in SiteHealthFinding.findings(in: text) {
            if healthFindings.contains(finding) {
                continue
            }
            healthFindings.append(finding)
            // The sentence and why it is shaped so: `trailSentence`, which the
            // scheduled run writes too.
            ActivityTrail.note(
                .folderProblemFound, finding.trailSentence,
                course: finding.course, section: finding.section
            )
        }
    }

    /// The activity lines for the pages the build dated, one per report.
    /// The one place they are written, whether at once or after a step.
    private static func noteThePagesDated(from text: String) {
        for report in PagesDatedByTheBuild.reports(in: text) {
            noteThePagesDated(report)
        }
    }

    private static func noteThePagesDated(_ report: PagesDatedByTheBuild) {
        ActivityTrail.note(
            .pagesDatedByTheBuild, report.trailSentence,
            course: report.course, section: report.section
        )
    }

    /// Keeps each dated-pages or repair line of `text` for the step.
    private func holdTheStepsTrailLines(in text: String) {
        for line in SiteHealthFinding.linesOf(text) {
            if PagesDatedByTheBuild.isMarkerLine(line) || BuildRepairReport.isMarkerLine(line) {
                heldStepTrailLines.append(line)
            }
        }
    }

    /// Writes the held lines, whole, in the order the build printed them,
    /// through the same readers a run without a step uses, then forgets
    /// them: the step landed every page the report file carried.
    private func writeTheHeldStepTrailLines() {
        let held: [String] = heldStepTrailLines
        heldStepTrailLines = []
        for line in held {
            ScriptRunner.noteThePagesDated(from: line)
            BuildRepairReport.noteOnTheTrail(from: line)
        }
    }

    /// Adds the report file's console sentences to the transcript, each as
    /// a finished line of its own (`TranscriptBuilder.appendFinishedLines`),
    /// so none is glued onto a line the build has not finished.
    private func showTheSentencesAfterTheStep() {
        if sentencesAfterTheStep.isEmpty {
            return
        }
        transcript.appendFinishedLines(sentencesAfterTheStep)
        sentencesAfterTheStep = []
    }

    /// Hands a build's `PLANTOIR_PREFLIGHT_CHANGES:` line, whole, to
    /// `whenPreflightReports`, once per run (#899 U4d-5). The transcript
    /// drops the line itself, being a machine line. The activity lines held
    /// for the step are written once it answers that the step was made, and
    /// dropped otherwise (U4d-5b2); the sentences it answers are shown after
    /// the chunk that carried the line (U4d-P2).
    private func handPreflightReport(in lines: [String]) {
        if hasHandedPreflightReport {
            return
        }
        for line in lines {
            let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.hasPrefix(PreviewSettingsStep.markerPrefix + " ") {
                if answersThePreflightLater {
                    // The lines held so far are this build's: they go with
                    // its report, in place of an earlier build's.
                    if whenPreflightReports?(trimmed) != nil {
                        reportedStepTrailLines = heldStepTrailLines
                    }
                    heldStepTrailLines = []
                    continue
                }
                hasHandedPreflightReport = true
                if let sentences = whenPreflightReports?(trimmed) {
                    writeTheHeldStepTrailLines()
                    sentencesAfterTheStep.append(contentsOf: sentences)
                } else {
                    heldStepTrailLines = []
                }
                return
            }
        }
    }

    /// A deploy's answer about its held report (#1071 D3b): the console
    /// sentences when its step landed the report, nil when it did not.
    /// The held activity lines are written, whole, and the sentences shown
    /// only on a landing; otherwise both are dropped.
    func answerTheHeldPreflight(_ sentences: [String]?) {
        heldStepTrailLines = reportedStepTrailLines
        reportedStepTrailLines = []
        guard let sentences else {
            heldStepTrailLines = []
            return
        }
        writeTheHeldStepTrailLines()
        if !sentences.isEmpty {
            transcript.appendFinishedLines(sentences)
        }
    }

    /// Reads every line that is now complete, keeping the unfinished one for
    /// the next chunk.
    private func collectCompleteLines(in text: String) {
        let combined: String = pendingLine + text
        // Scalar-based, via the same splitter the parser uses: Swift folds
        // "\r\n" into ONE Character, so splitting on "\n" does not split PTY
        // output at all.
        var pieces: [String] = SiteHealthFinding.linesOf(combined)
        var completeLines: [String] = []
        var carried: String = ""
        if !pieces.isEmpty {
            carried = pieces.removeLast()
            completeLines = pieces
        }
        // `carried` is now whatever followed the final newline — an unfinished
        // line, unless the chunk happened to end on one.
        pendingLine = carried
        rememberHealthFindings(in: completeLines.joined(separator: "\n"))
        handPreflightReport(in: completeLines)
        rememberPreviewAnnouncement(in: completeLines)
        rememberWhatIsWaitedFor(in: completeLines)
        PlanShareLists.read(completeLines, into: &planShareLists)
        if let outcome = PlanSharing.passwordSavedOutcome(in: completeLines.joined(separator: "\n")) {
            planPasswordSaved = outcome
        }
        if let course = planShareCourseDirectory,
           PlanSharing.saysAnAddressMayBeOpen(in: completeLines.joined(separator: "\n")) {
            // The marker is written before the line is printed.
            planStillOpenNotice = PlanSharing.sheetNotice(courseDirectory: course, year: planShareYear)
        }
        planShareSteps.append(contentsOf: PlanShareStep.steps(in: completeLines))
        if PlanSharing.saysItIsStillInUse(in: completeLines) {
            planShareIsStillInUse = true
        }
        for line in completeLines {
            let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.hasPrefix(UndoDeployRecord.markerPrefix + " ") {
                deployReplacedLines.append(trimmed)
            }
        }
        rememberTheNamedQuestion(in: completeLines, unfinished: carried)
    }

    /// Reads the questions the script names (#1019). The words that ask one
    /// come after its line, and do not put it away.
    private func rememberTheNamedQuestion(in lines: [String], unfinished: String) {
        for line in lines {
            guard var question = NamedQuestion.reading(line) else {
                answerWhatIsAlreadyKnown(asItsWordsArriveIn: line)
                continue
            }
            if wasCancelled || wasStoppedByUser {
                continue
            }
            questionsNamed += 1
            question.asking = questionsNamed
            if answersAlreadyGiven[question.name] != nil {
                pendingNamedQuestion = nil
                questionToAnswer = question.name
                continue
            }
            questionToAnswer = nil
            pendingNamedQuestion = question
            if question.asksForAWebsiteAddress {
                ActivityTrail.note(.askedForACredential, "asked for the " + WebsiteAddressWording.addressLabel)
            }
        }
        answerWhatIsAlreadyKnown(asItsWordsArriveIn: unfinished)
    }

    /// Types the answer already given, once, when the words that ask for it
    /// begin to arrive.
    private func answerWhatIsAlreadyKnown(asItsWordsArriveIn text: String) {
        guard let name = questionToAnswer, !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return
        }
        questionToAnswer = nil
        if let answer = answersAlreadyGiven.removeValue(forKey: name) {
            send(line: answer)
        }
    }

    /// Turns the launcher's `PLANTOIR_WAITING_FOR:` lines into the status
    /// line (#378). Read line by line, in order, so a wait that changes and
    /// then ends inside one chunk ends.
    private func rememberWhatIsWaitedFor(in lines: [String]) {
        for wait in WorkspaceWait.waits(in: lines) {
            if wait.isOver {
                waitingSentence = ""
                waitingSince = nil
                continue
            }
            if waitingSince == nil {
                waitingSince = Date()
            }
            waitingSentence = wait.statusSentence
        }
    }

    /// Takes the address out of any complete line that announces one; the
    /// last announcement wins, as it always has.
    ///
    /// The colour codes come out one WHOLE line at a time, never a chunk at a
    /// time: a chunk can end in the middle of an escape sequence, and half of
    /// one left in front of the address would be read as part of it.
    private func rememberPreviewAnnouncement(in lines: [String]) {
        for line in lines {
            let plainLine: String = TranscriptBuilder.strippingControlSequences(from: line)
            if let address = ScriptRunner.previewAddress(in: plainLine) {
                announcedPreviewAddress = address
            }
            if !hasAnnouncedQuartzLaunch && plainLine.contains(ScriptRunner.quartzLaunchLine) {
                hasAnnouncedQuartzLaunch = true
            }
            if !hasAnnouncedServerStarted
                && plainLine.contains(PreviewReachability.theBuilderSaysItsServerStarted) {
                hasAnnouncedServerStarted = true
            }
            if !hasAnnouncedSiteLanded && plainLine.contains(PreviewLanding.marker) {
                hasAnnouncedSiteLanded = true
            }
        }
    }

    /// The folder a local-folder deploy published into, if the output
    /// announced one — the deployer prints `PUBLISHED_FOLDER=<path>`.
    var publishedFolderURL: URL? {
        return ScriptRunner.publishedFolderURL(in: transcript.recentText(maximumCharacters: 8000))
    }

    static func publishedFolderURL(in text: String) -> URL? {
        let marker: String = "PUBLISHED_FOLDER="
        var found: String?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine).trimmingCharacters(in: .whitespaces)
            if let markerRange = line.range(of: marker) {
                let path: String = String(line[markerRange.upperBound...]).trimmingCharacters(in: .whitespaces)
                if !path.isEmpty {
                    found = path
                }
            }
        }
        guard let found else {
            return nil
        }
        return URL(fileURLWithPath: found)
    }

    /// The same address on the teacher's own domain: the host swapped, the
    /// rest untouched. Without a domain the address passes through as-is.
    static func applyingCustomDomain(_ domain: String?, to url: URL) -> URL {
        guard let domain, !domain.isEmpty else {
            return url
        }
        guard var components = URLComponents(url: url, resolvingAgainstBaseURL: false) else {
            return url
        }
        components.host = domain
        components.scheme = "https"
        components.port = nil
        return components.url ?? url
    }

    /// Reads the site's address out of a publish's output.
    ///
    /// The deployer announces it under a label — "Live URL:" when it
    /// creates a site, "Site:" and "Site URL:" for one that already
    /// exists — so the label is what to look for. Judging by the address
    /// alone missed repeat publishes, which quote the site record's
    /// plain-http `url` rather than the `ssl_url` a new site reports.
    static func publishedSiteURL(in text: String) -> URL? {
        var announced: String?
        var anyNetlifyAddress: String?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine).trimmingCharacters(in: .whitespaces)
            // Netlify's own dashboard is not the teacher's website.
            if line.hasPrefix("Admin:") {
                continue
            }
            let namesTheSite: Bool = line.hasPrefix("Site URL:") || line.hasPrefix("Live URL:") || line.hasPrefix("Site:")
            for rawToken in line.split(whereSeparator: { character in character.isWhitespace }) {
                let token: String = ScriptRunner.tidiedAddress(String(rawToken))
                if !ScriptRunner.isWebAddress(token) {
                    continue
                }
                if token.contains("app.netlify.com") || token.contains("docs.netlify.com") {
                    continue
                }
                if namesTheSite {
                    announced = token
                } else if token.contains(".netlify.app") {
                    anyNetlifyAddress = token
                }
            }
        }
        guard let chosen = announced ?? anyNetlifyAddress else {
            return nil
        }
        return URL(string: ScriptRunner.preferringSecure(chosen))
    }

    /// Strips the punctuation that ends a sentence, not an address.
    static func tidiedAddress(_ token: String) -> String {
        var address: String = token
        while let last = address.last, last == "." || last == "," || last == ")" {
            address.removeLast()
        }
        return address
    }

    /// True when this looks like something a browser can open.
    static func isWebAddress(_ token: String) -> Bool {
        return token.hasPrefix("https://") || token.hasPrefix("http://")
    }

    /// Netlify serves every site over https and redirects plain http, so
    /// offer the secure address even when the record quotes the other.
    static func preferringSecure(_ address: String) -> String {
        let insecurePrefix: String = "http://"
        if address.hasPrefix(insecurePrefix) && address.contains(".netlify.app") {
            return "https://" + String(address.dropFirst(insecurePrefix.count))
        }
        return address
    }

    /// Prompt shapes the toolchain's scripts actually use.
    ///
    /// Never a marker line (#153): half a health payload cut after
    /// `"sentence":` ends in a colon, and would otherwise be offered to the
    /// teacher as something to answer, raw JSON and all.
    static func looksLikeQuestion(_ line: String) -> Bool {
        // Every marker, by the one rule (#128) that subsumes each reader's own
        // `isMarkerLine`.
        if BuildMarkerLine.isMachineLine(line) {
            return false
        }
        if HelperBootstrapReport.isMarkerLine(line) {
            return false
        }
        if line.hasSuffix(":") || line.hasSuffix("?") || line.hasSuffix(">") {
            return true
        }
        if line.contains("(y/n)") || line.contains("[Y/n]") || line.contains("[Default:") {
            return true
        }
        return false
    }

    /// Splits a question into the wording to show and the default answer
    /// to offer, when the script named one in square brackets.
    ///
    /// "Enter Netlify site name [ics3u-s3-2026-quillfeather]:" becomes
    /// "Enter Netlify site name:" with "ics3u-s3-2026-quillfeather" waiting in
    /// the answer field, ready to accept or type over. That reads as a
    /// filled-in form rather than as instructions to follow.
    static func separateDefaultAnswer(from question: String) -> AskedQuestion {
        guard let openIndex = question.lastIndex(of: "["), let closeIndex = question.lastIndex(of: "]") else {
            return AskedQuestion(question: ScriptRunner.asked(question), suggestedAnswer: "", cancelToken: ScriptRunner.cancelToken(in: question))
        }
        if openIndex >= closeIndex {
            return AskedQuestion(question: ScriptRunner.asked(question), suggestedAnswer: "", cancelToken: ScriptRunner.cancelToken(in: question))
        }
        var offered: String = String(question[question.index(after: openIndex)..<closeIndex]).trimmingCharacters(in: .whitespaces)

        // Some prompts name what they are offering: "[Default: foo]".
        let defaultLabel: String = "Default:"
        if offered.hasPrefix(defaultLabel) {
            offered = String(offered.dropFirst(defaultLabel.count)).trimmingCharacters(in: .whitespaces)
        }
        if offered.isEmpty {
            return AskedQuestion(question: ScriptRunner.asked(question), suggestedAnswer: "", cancelToken: ScriptRunner.cancelToken(in: question))
        }
        // "[Y/n]" lists choices rather than naming a value, so the
        // wording keeps it and nothing is filled in.
        if offered.contains("/") {
            return AskedQuestion(question: ScriptRunner.asked(question), suggestedAnswer: "", cancelToken: ScriptRunner.cancelToken(in: question))
        }

        var wording: String = String(question[question.startIndex..<openIndex]).trimmingCharacters(in: .whitespaces)
        let afterBracket: String = String(question[question.index(after: closeIndex)...]).trimmingCharacters(in: .whitespaces)
        wording += afterBracket
        return AskedQuestion(question: ScriptRunner.asked(wording), suggestedAnswer: offered, cancelToken: ScriptRunner.cancelToken(in: question))
    }

    /// The key the script offered as a way out, such as the "q" in
    /// "(or 'q' to cancel)". Empty when it offered none.
    static func cancelToken(in question: String) -> String {
        var token: String = ""
        var aside: String = ""
        var depth: Int = 0
        for character in question {
            if character == "(" {
                depth += 1
                if depth == 1 {
                    aside = ""
                    continue
                }
            }
            if character == ")" && depth > 0 {
                depth -= 1
                if depth == 0 {
                    if ScriptRunner.offersAWayOut(aside) {
                        let quoted: String = ScriptRunner.quotedText(in: aside)
                        if !quoted.isEmpty {
                            token = quoted
                        }
                    }
                    continue
                }
            }
            if depth > 0 {
                aside.append(character)
            }
        }
        return token
    }

    /// True when a parenthetical offers a way to abandon the task.
    static func offersAWayOut(_ aside: String) -> Bool {
        let wording: String = aside.lowercased()
        if wording.contains("cancel") || wording.contains("quit") {
            return true
        }
        return false
    }

    /// The text between the first pair of quotation marks.
    static func quotedText(in text: String) -> String {
        var collected: String = ""
        var isInsideQuotes: Bool = false
        for character in text {
            if character == "\'" || character == "\"" {
                if isInsideQuotes {
                    return collected
                }
                isInsideQuotes = true
                continue
            }
            if isInsideQuotes {
                collected.append(character)
            }
        }
        return ""
    }

    /// The wording as a dialog should ask it.
    static func asked(_ question: String) -> String {
        return ScriptRunner.tidyingSpacing(in: ScriptRunner.removingKeystrokeAside(from: question))
    }

    /// Removes a parenthetical that names a key to type, such as
    /// "(or 'q' to cancel)". The dialog has a Cancel button, so telling
    /// a teacher to type a letter is both wrong and puzzling here.
    static func removingKeystrokeAside(from question: String) -> String {
        var result: String = ""
        var aside: String = ""
        var depth: Int = 0
        for character in question {
            if character == "(" {
                depth += 1
                if depth == 1 {
                    aside = ""
                    continue
                }
            }
            if character == ")" && depth > 0 {
                depth -= 1
                if depth == 0 {
                    if !ScriptRunner.namesAKeyToType(aside) {
                        result += "(" + aside + ")"
                    }
                    continue
                }
            }
            if depth > 0 {
                aside.append(character)
            } else {
                result.append(character)
            }
        }
        // An unclosed bracket is not an aside; keep what was written.
        if depth > 0 {
            result += "(" + aside
        }
        return result
    }

    /// True when a parenthetical is an escape hatch for a typist, rather
    /// than information the question needs (such as "(y/n)").
    static func namesAKeyToType(_ aside: String) -> Bool {
        let wording: String = aside.lowercased()
        if wording.contains("cancel") || wording.contains("quit") || wording.contains("skip") {
            return true
        }
        return false
    }

    /// Closes up the gaps left behind by a removed aside.
    static func tidyingSpacing(in text: String) -> String {
        var result: String = ""
        var previousWasSpace: Bool = false
        for character in text {
            if character == " " {
                if previousWasSpace {
                    continue
                }
                previousWasSpace = true
                result.append(character)
                continue
            }
            let closesTheSentence: Bool = character == ":" || character == "?"
            if closesTheSentence && previousWasSpace {
                result.removeLast()
            }
            previousWasSpace = false
            result.append(character)
        }
        return result.trimmingCharacters(in: .whitespaces)
    }

    /// Folds newly arrived output into the milestone count.
    private func advanceMilestones(with newText: String) {
        if milestones.isEmpty {
            return
        }
        unscannedOutput += newText
        let reachedBefore: Int = reachedMilestoneCount

        // Take the HIGHEST milestone the new output reveals: a later
        // marker implies the earlier steps, so varying output never
        // stalls or reverses the bar.
        while reachedMilestoneCount < milestones.count {
            var matchedIndex: Int?
            var matchedEnd: String.Index?
            for index in reachedMilestoneCount..<milestones.count {
                if let range = unscannedOutput.range(of: milestones[index].marker) {
                    matchedIndex = index
                    matchedEnd = range.upperBound
                }
            }
            guard let matchedIndex, let matchedEnd else {
                break
            }
            reachedMilestoneCount = matchedIndex + 1
            unscannedOutput = String(unscannedOutput[matchedEnd...])
            // A count belongs to the step that reported it.
            stepDetail = ""
        }

        // A later step means any wait is over, even if its "over" line was
        // lost (#378) — unless the wait began AFTER that step in this same
        // stretch of output, which is the usual order: the step "Starting
        // the website builder" is reached, then the launcher finds it must
        // wait.
        if reachedMilestoneCount > reachedBefore && !waitingSentence.isEmpty {
            let marker: String = milestones[reachedMilestoneCount - 1].marker
            let milestoneAt: Range<String.Index>? = newText.range(of: marker, options: .backwards)
            let waitAt: Range<String.Index>? = newText.range(of: WorkspaceWait.markerPrefix, options: .backwards)
            var stepCameLast: Bool = waitAt == nil
            if let milestoneAt, let waitAt, milestoneAt.lowerBound > waitAt.lowerBound {
                stepCameLast = true
            }
            if stepCameLast {
                waitingSentence = ""
                waitingSince = nil
            }
        }

        if let progress = ScriptRunner.uploadProgress(in: newText) {
            stepDetail = "\(progress.done) of \(progress.total)"
        } else if let total = ScriptRunner.uploadTotal(in: newText) {
            stepDetail = "0 of \(total)"
        } else if let step = ScriptRunner.buildStepProgress(in: newText) {
            stepDetail = "step \(step.done) of \(step.total)"
        }

        // Keep only enough tail for a marker split across two chunks.
        if unscannedOutput.count > 8000 {
            unscannedOutput = String(unscannedOutput.suffix(4000))
        }
    }

    /// Reads "uploaded 125/234 required files" from newly arrived output,
    /// taking the LAST such line: several may arrive in one chunk.
    static func uploadProgress(in text: String) -> (done: Int, total: Int)? {
        var found: (done: Int, total: Int)?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine)
            guard let marker = line.range(of: "uploaded ") else {
                continue
            }
            let rest: Substring = line[marker.upperBound...]
            guard let counts = rest.split(separator: " ").first else {
                continue
            }
            let parts: [Substring] = counts.split(separator: "/")
            if parts.count == 2, let done = Int(parts[0]), let total = Int(parts[1]) {
                found = (done, total)
            }
        }
        return found
    }

    /// Reads "[ 7/15]" from the image build's own output ("#12 [ 7/15]
    /// RUN …"), so the minutes-long first build shows movement.
    static func buildStepProgress(in text: String) -> (done: Int, total: Int)? {
        var found: (done: Int, total: Int)?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine)
            if !line.hasPrefix("#") {
                continue
            }
            guard let open = line.firstIndex(of: "["), let close = line.firstIndex(of: "]") else {
                continue
            }
            let inside: String = String(line[line.index(after: open)..<close]).replacingOccurrences(of: " ", with: "")
            let parts: [Substring] = inside.split(separator: "/")
            if parts.count == 2, let done = Int(parts[0]), let total = Int(parts[1]) {
                found = (done, total)
            }
        }
        return found
    }

    /// Reads the total from "Netlify requires 234 file(s) for this deploy."
    /// so the count appears before the first batch finishes.
    static func uploadTotal(in text: String) -> Int? {
        var found: Int?
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine)
            guard let marker = line.range(of: "requires ") else {
                continue
            }
            let rest: Substring = line[marker.upperBound...]
            guard let word = rest.split(separator: " ").first else {
                continue
            }
            if let total = Int(word) {
                found = total
            }
        }
        return found
    }

    /// Progress from 0 to 1 for the bar.
    var progressFraction: Double {
        if milestones.isEmpty {
            return 0
        }
        return Double(milestonesReached) / Double(milestones.count)
    }

    /// The step currently under way, e.g. "Building your site" — the
    /// milestone AFTER the last one reached, or the final one when done.
    var currentMilestoneLabel: String {
        if milestones.isEmpty {
            return friendlyPhase
        }
        let reached: Int = milestonesReached
        if reached >= milestones.count {
            return milestones[milestones.count - 1].label
        }
        return milestones[reached].label
    }

    /// The milestone label with reassurance for slow, quiet steps. A
    /// step that reports its own count (uploads, build steps) shows that
    /// count — the count IS the movement. Otherwise, when the script has
    /// gone quiet for a few seconds — long npm installs are the usual
    /// culprit — a live "still working… (Ns)" timer counts up so the
    /// step never looks frozen. Mirrors the Windows app's behaviour.
    ///
    /// `taskGoesOn`: the task is still working though its launcher has ended,
    /// as a deploy is while its Undo step is made (#1148). It counts then too.
    func milestoneText(asOf now: Date, taskGoesOn: Bool = false) -> String {
        // What a launcher is waiting for names itself, with the wait's own
        // counter, in place of "still working…" (#378, decision 3).
        if isRunning && !waitingSentence.isEmpty, let since = waitingSince {
            let seconds: Int = max(0, Int(now.timeIntervalSince(since)))
            return WorkspaceWait.withCounter(waitingSentence, seconds: seconds)
        }
        if !stepDetail.isEmpty {
            return "\(currentMilestoneLabel) \(stepDetail)"
        }
        let quietSeconds: Int = Int(now.timeIntervalSince(lastOutputAt))
        if (isRunning || taskGoesOn) && quietSeconds >= 4 {
            return "\(currentMilestoneLabel) still working… (\(quietSeconds)s)"
        }
        return currentMilestoneLabel
    }

    /// "Step 2 of 6" for the label beside the bar.
    var stepDescription: String {
        if milestones.isEmpty {
            return ""
        }
        let currentStep: Int = min(milestonesReached + 1, milestones.count)
        return "Step \(currentStep) of \(milestones.count)"
    }

    /// A friendly description of what is happening right now, derived
    /// from markers in the output — used when no milestones are set.
    var friendlyPhase: String {
        // A run with no milestones shows its phase in the heading instead;
        // a named wait (#378) is the phase while it lasts.
        if isRunning && !waitingSentence.isEmpty {
            return waitingSentence
        }
        let recentText: String = String(transcript.recentText(maximumCharacters: 4000))
        let phases: [(marker: String, label: String)] = [
            ("Launching Quartz preview", "Starting the preview…"),
            ("Building static site", "Building your site…"),
            ("Emitting files", "Building your site…"),
            ("Parsing input files", "Building your site…"),
            ("Installing dependencies", "Preparing your site (first time can take a few minutes)…"),
            ("Pulling", "Downloading components (first time can take a few minutes)…"),
            // The launchers print "▶️  Starting the website builder…" here;
            // it said "Starting Colima…" until 2026-09-23 (GitHub #228).
            ("Starting the website builder", "Starting up (first time can take a few minutes)…"),
            // "⏳ Waiting for the website builder to be ready…"; it said
            // "Waiting for the container runtime…" until GitHub #263.
            ("Waiting for the website builder", "Starting up…"),
            ("delta deploy", "Deploying your site…"),
            ("Uploaded", "Deploying your site…"),
            ("Deploying", "Deploying your site…"),
        ]
        // The LAST marker to appear in the output is the current phase.
        var bestLabel: String = "Working…"
        var bestPosition: String.Index? = nil
        for phase in phases {
            var searchRange: Range<String.Index>? = nil
            // Find the last occurrence of this marker.
            var lastFound: Range<String.Index>? = nil
            while let found = recentText.range(of: phase.marker, options: [], range: searchRange) {
                lastFound = found
                searchRange = found.upperBound..<recentText.endIndex
            }
            if let lastFound {
                if bestPosition == nil || lastFound.lowerBound > bestPosition! {
                    bestPosition = lastFound.lowerBound
                    bestLabel = phase.label
                }
            }
        }
        return bestLabel
    }

    /// True when the task appears stuck at a question: the current line
    /// is prompt-shaped and no output has arrived for a few seconds.
    /// (Normally the app answers questions itself; this is the safety
    /// net that tells the teacher to look at the details.)
    func mayBeWaitingForInput(asOf now: Date) -> Bool {
        if !isRunning {
            return false
        }
        if now.timeIntervalSince(lastOutputAt) < 4 {
            return false
        }
        let line: String = transcript.currentLine.trimmingCharacters(in: .whitespaces)
        if line.isEmpty {
            return false
        }
        if line.hasSuffix(":") || line.hasSuffix("?") || line.hasSuffix(">") {
            return true
        }
        if line.contains("(y/n)") || line.contains("[Y/n]") || line.contains("[Default:") {
            return true
        }
        return false
    }

    private func finishRun(exitCode: Int32) {
        promptCheck?.cancel()
        recordWrite?.cancel()
        isAwaitingInput = false
        // Show anything still buffered when the script ended.
        flushBufferedOutput()
        // And read the last line even if it never got a newline. The carry-over
        // buffer is only drained by a LATER chunk containing one, so a finding
        // printed as the very last output would otherwise be lost — the exact
        // failure the buffer was added to prevent, surviving at the end of the
        // run instead of in the middle of it.
        flushPendingLine()
        // Nothing is left to answer, a question in that last output included.
        forgetTheNamedQuestion()
        isAwaitingInput = false
        showTheSentencesAfterTheStep()
        // A report file the line never came to read (#899 U4d-P2): in the
        // builds folder, outside every working folder, so not a course write.
        if let reportFile = preflightReportFile {
            try? FileManager.default.removeItem(at: reportFile)
            preflightReportFile = nil
        }
        waitingSentence = ""
        waitingSince = nil
        AppLog.output.info("Finished with exit code \(exitCode), transcript \(self.transcript.lines.count) lines")
        // Asked BEFORE `lastExitCode` is set, which is what the views watch,
        // so they never see the end as a failure first.
        if let check = endedForAnotherProgramsBuild,
           ScriptRunner.endIsAClosingForADeploy(
               exitCode: exitCode, wasStoppedByUser: wasStoppedByUser, wasCancelled: wasCancelled,
               hasBeenServing: hasBeenServing, output: transcript.displayText,
               anotherProgramIsBuilding: check()
           ) {
            wasClosedForADeploy = true
            var course: String = ""
            var section: Int = 0
            if runArguments.count >= 2 {
                course = runArguments[0]
                section = Int(runArguments[1]) ?? 0
            }
            ActivityTrail.note(
                .previewClosedForADeploy,
                "the preview closed — another program on this Mac was building the course for a deploy",
                course: course, section: section
            )
        }
        lastExitCode = exitCode
        isRunning = false
        ScriptRunner.forgetInFlight(self)
        let tellTheWindow: (() -> Void)? = whenAServedRunEndsByItself
        whenAServedRunEndsByItself = nil
        if hasBeenServing && !wasStoppedByUser {
            tellTheWindow?()
        }
        terminal?.masterHandle.readabilityHandler = nil
        process = nil
        terminal = nil
        writeRecordOfRun(exitCode: exitCode)
        // A task can change the answer: a first setup downloads the programs
        // it did not find. Ask again, so every LATER record says what is
        // there now. (This task's own record keeps the earlier answer, which
        // was true when it was taken.)
        ScriptRunner.refreshHelperVersions()
        if !isRecordedOnlyIfItSucceeds || exitCode == 0 {
            ActivityTrail.note(
                .taskFinished,
                runScriptName + " — "
                + ScriptRunner.outcomeDescription(
                    exitCode: exitCode,
                    wasStoppedByUser: wasStoppedByUser,
                    wasCancelled: wasCancelled,
                    wasClosedForADeploy: wasClosedForADeploy
                ).lowercased()
                + String(format: " after %.1fs", Date().timeIntervalSince(startedAt ?? Date()))
            )
        }

        // Wake every `waitUntilFinished()` caller now, on this same
        // synchronous step — not on their next poll. See that function's
        // comment for why the gap mattered.
        let outcome: Bool = exitCode == 0
        let waitingCallers: [CheckedContinuation<Bool, Never>] = finishedContinuations
        finishedContinuations = []
        for continuation in waitingCallers {
            continuation.resume(returning: outcome)
        }
    }

    /// Rewrites this run's record if enough time has passed.
    ///
    /// Tied to output arriving rather than to a timer, so a preview that has
    /// been sitting quietly for an hour costs nothing. The record is written
    /// under the same name each time — it is named after the task's START —
    /// so this replaces the file rather than filling the folder.
    private func refreshRecordIfDue(now: Date = Date()) {
        if ScriptRunner.shouldWriteRecordNow(lastWrittenAt: recordWrittenAt, now: now) {
            writeRecordOfRun(exitCode: nil)
        }
        scheduleRecordWriteWhenOutputGoesQuiet()
    }

    /// Whether a running task's record is old enough to be worth rewriting.
    ///
    /// This is the ceiling for a CHATTY task — one printing steadily for an
    /// hour still has a record no more than this far behind.
    nonisolated static func shouldWriteRecordNow(lastWrittenAt: Date?, now: Date) -> Bool {
        guard let lastWrittenAt else {
            return true
        }
        return now.timeIntervalSince(lastWrittenAt) >= ScriptRunner.recordRefreshInterval
    }

    /// Writes the record shortly after output STOPS.
    ///
    /// The throttle above is not enough on its own, and the reason is worth
    /// keeping because it took a real run to see. A preview with a warm
    /// container prints for about five seconds and then serves in silence
    /// for as long as the teacher leaves it open. Output therefore stopped
    /// BEFORE the ten-second throttle expired, every refresh declined, and
    /// the record kept its opening lines and nothing else — which is the
    /// exact case the whole feature exists for. Measured on a real preview:
    /// 19 flushes inside 5.2 seconds, zero refreshes, a 466-byte record.
    ///
    /// So the tail is caught by waiting for quiet instead: each flush pushes
    /// this back, and two seconds after the last one the record is written
    /// whole.
    private func scheduleRecordWriteWhenOutputGoesQuiet() {
        recordWrite?.cancel()
        // The delay is the behaviour: it measures how long output is quiet.
        recordWrite = Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(ScriptRunner.recordQuietInterval))
            if Task.isCancelled {
                return
            }
            guard let self, self.isRunning else {
                return
            }
            self.writeRecordOfRun(exitCode: nil)
        }
    }

    /// How often a running task's record is brought up to date. Ten seconds
    /// loses at most ten seconds of output if the app is force-quit, and a
    /// hang — the case this is for — is not usually decided in that window.
    nonisolated static let recordRefreshInterval: TimeInterval = 10

    /// How long output must be quiet before the record is written whole.
    /// MUST be shorter than the refresh interval, or a task whose output
    /// stops before the throttle expires keeps a record with nothing in it.
    nonisolated static let recordQuietInterval: TimeInterval = 2

    /// What a task that has not finished is called.
    nonisolated static let stillRunningOutcome: String = "Still running"

    /// Keeps a record of the task, so a problem can still be looked into
    /// after the window showing it has gone.
    ///
    /// Written for EVERY task, not only failures. Half of what makes a
    /// failure legible is the run before it that worked — and a task that
    /// "succeeded" while doing the wrong thing leaves no other trace at all.
    private func writeRecordOfRun(exitCode: Int32?) {
        if runScriptName.isEmpty || (isRecordedOnlyIfItSucceeds && exitCode != 0) {
            return
        }
        let transcriptText: String = transcript.displayText
        let wasFailure: Bool
        if let exitCode {
            wasFailure = exitCode != 0 && !wasStoppedByUser && !wasCancelled && !wasClosedForADeploy
        } else {
            wasFailure = false
        }
        var explanation: String?
        if wasFailure {
            explanation = FailureExplainer.explanation(in: transcriptText)
        }
        let record: RunRecord = RunRecord(
            startedAt: startedAt ?? Date(),
            finishedAt: Date(),
            scriptName: runScriptName,
            arguments: runArguments,
            workingFolderPath: runWorkingFolderPath,
            outcome: ScriptRunner.outcomeDescription(
                exitCode: exitCode,
                wasStoppedByUser: wasStoppedByUser,
                wasCancelled: wasCancelled,
                wasClosedForADeploy: wasClosedForADeploy
            ),
            wasFailure: wasFailure,
            explanation: explanation,
            transcript: transcriptText,
            appDescription: ProblemReportEnvironment.appDescription,
            systemDescription: ProblemReportEnvironment.systemDescription,
            helperDescription: ProblemReportEnvironment.helperDescription
        )
        reportStore.write(record)
        recordWrittenAt = Date()
    }

    /// Asks the helper programs their versions again, in the background.
    ///
    /// Never under the test suite: the suite runs real launchers through
    /// this class, and a background check finishing in the middle of a test
    /// would both probe the machine the suite runs on and change what a
    /// later test's record says.
    static func refreshHelperVersions() {
        if WorkspaceModel.isRunningTests {
            return
        }
        ProblemReportEnvironment.refreshHelpers()
    }

    /// How a finished task is described in its record.
    ///
    /// Stopping a task on purpose makes it exit non-zero, and so does
    /// backing out of a question. Neither is a failure, and a record that
    /// called them one would send somebody looking for a bug that is a
    /// teacher changing their mind.
    /// What a preview closed by another program's deploy is called — in the
    /// console's header, the run's record and the trail (#433's stack review).
    nonisolated static let closedForADeployOutcome: String = "Closed for a deploy"

    nonisolated static func outcomeDescription(
        exitCode: Int32?,
        wasStoppedByUser: Bool,
        wasCancelled: Bool,
        wasClosedForADeploy: Bool = false
    ) -> String {
        guard let exitCode else {
            return ScriptRunner.stillRunningOutcome
        }
        if wasStoppedByUser {
            return "Stopped on purpose"
        }
        if wasClosedForADeploy {
            return ScriptRunner.closedForADeployOutcome
        }
        if wasCancelled {
            return "Backed out of a question"
        }
        if exitCode == 0 {
            return "Finished"
        }
        // Exit 3 means one thing in both launchers and deploy.py: run with
        // --non-interactive, or run by the app at a question the app has no
        // answer for (#1019), it reached a question and refused rather than
        // wait for an answer nobody could give (#378 — an assistant's deploy
        // from another app, or a deploy set for later).
        if exitCode == 3 {
            return "Stopped at a question nobody was there to answer (exit 3)"
        }
        return "Failed (exit \(exitCode))"
    }
}

import AppKit
import OSLog
import SwiftUI

/// The friendly face of a running task: an indeterminate progress bar
/// with a plain-language phase description, and the detailed output
/// tucked behind a "Show details" toggle.
///
/// Layout contract: the header is pinned and fixed; the output area is
/// a FIXED-HEIGHT scroll view that is clipped, so no amount of output
/// can ever push the header (or anything else) out of reach.
struct TaskProgressView: View {

    // MARK: - Stored properties

    let runner: ScriptRunner
    let title: String
    let canCancel: Bool
    /// True only for a multi-destination deploy, where this view is bound
    /// to whichever leg ran LAST — showing that one leg's own "Your website
    /// is live" link would read as though it were the whole story.
    /// `DeployDestinationLinks` shows every succeeded destination's own
    /// link instead; a single-destination deploy (the overwhelming
    /// majority) never sets this and looks exactly as it always has.
    let hidesSiteLink: Bool

    /// What a share of unit plans says when it ended with their address
    /// still open, in place of "Something went wrong" (#1087, ruling 187);
    /// nil for every other task and every other ending.
    let stillOpenNotice: PlanSharing.Notice?

    /// Every leg of a multi-destination deploy, in order — used TWICE:
    /// rendered as `DeployDestinationLinks` in place of the single-leg link
    /// section (right where `hidesSiteLink` skips it), and passed through
    /// unchanged to `TaskConsoleView` so "Show details" can show EVERY
    /// destination's own output so far, not just whichever leg happens to
    /// be `runner` right now. `nil` for everything else (a single
    /// destination, a preview), which looks exactly as it always has.
    let allLegs: [MultiDestinationDeployRunner.Leg]?
    let onCancel: (() -> Void)?

    /// What a share of unit plans is doing, in words of its own, in place of
    /// the phase beside the title (#992); empty for every other task.
    let statusLines: [String]

    /// Whether Cancel is shown grey: a share that can no longer be stopped,
    /// or one being put back (#992).
    let cancelIsGrey: Bool

    /// What a stopped share says when it could not be put back, in place of
    /// how the run ended (#992).
    let notPutBackNotice: PlanSharing.Notice?

    /// True while this panel is the thing in front, so Escape and
    /// Command-Period press its Cancel (#988, the HIG review's D6).
    /// Keyboards: "Esc: Cancel the current action or process";
    /// "Command-Period: Cancel an operation." Progress indicators: "When
    /// it's feasible, let people halt processing."
    ///
    /// False where something else covers the panel: the section window's
    /// preview draws its site OVER this panel while the preview serves, and
    /// there Escape belongs to the web page (a page's own Escape, a video
    /// leaving full screen), never to stopping the preview underneath it.
    /// `SectionDetailView.progressPanelTakesTheCancelKeys` decides it there;
    /// everywhere else the panel is in front whenever it shows.
    let takesTheCancelKeys: Bool

    /// The question stopping this task asks first, by click or by key
    /// (Russell's rulings on #988, 2026-11-19): "Stop the deploy?" for a
    /// section's deploy, "Stop this share?" for a share of unit plans, each
    /// because a task stopped part way can leave things partly done. `nil`
    /// for a preview, which stops at once.
    let stopQuestion: StopQuestion?

    /// Where whether `stopQuestion` is still asked is read and remembered.
    /// The app's own settings; a test passes its own, so ticking "Don't ask
    /// again" there never reaches the teacher's.
    let settings: AppSettings

    /// TESTS ONLY: told the height the folder publish's render note was
    /// actually drawn at, so a test can say whether it kept every line
    /// (#213). Nothing else can: the accessibility tree does not reach a
    /// hosted `Text` in process, and `sizeThatFits` answers for the whole
    /// view, not for one line of it. `nil` everywhere in the app.
    let reportsRenderNoteHeight: ((CGFloat) -> Void)?

    /// Opens a folder the deploy named in the web browser (#850): the
    /// section window's own action, so the result panel and Section ▸ Open
    /// in Browser open the same show. Nil where no deploy is shown.
    let openFolderInBrowser: ((URL) -> Void)?

    /// What the teacher asked for, for the sentences about their course when
    /// the website builder cannot be used (#969).
    let taskForBuilderTrouble: BuilderTrouble.Task

    /// A section's deploy only (#723): what its message needs when
    /// Cloudflare has no room for another website.
    let fullCloudflareAccount: FullCloudflareAccountPanel?

    /// The section's deploy `runner` is a leg of; nil for every other task.
    /// Its ending is not drawn until this whole deploy has ended (#1148).
    let deployRun: SectionDeployRun?

    @State var isShowingDetails: Bool = false
    @State var isShowingWhyTakingLong: Bool = false

    // MARK: - Initializer

    init(
        runner: ScriptRunner,
        title: String,
        showingDetailsForTesting: Bool = false,
        canCancel: Bool = true,
        takesTheCancelKeys: Bool = true,
        stopQuestion: StopQuestion? = nil,
        settings: AppSettings = AppSettings.shared,
        hidesSiteLink: Bool = false,
        stillOpenNotice: PlanSharing.Notice? = nil,
        allLegs: [MultiDestinationDeployRunner.Leg]? = nil,
        onCancel: (() -> Void)? = nil,
        statusLines: [String] = [],
        cancelIsGrey: Bool = false,
        notPutBackNotice: PlanSharing.Notice? = nil,
        reportsRenderNoteHeight: ((CGFloat) -> Void)? = nil,
        openFolderInBrowser: ((URL) -> Void)? = nil,
        taskForBuilderTrouble: BuilderTrouble.Task = .other,
        fullCloudflareAccount: FullCloudflareAccountPanel? = nil,
        deployRun: SectionDeployRun? = nil
    ) {
        self.runner = runner
        self.title = title
        self.canCancel = canCancel
        self.takesTheCancelKeys = takesTheCancelKeys
        self.stopQuestion = stopQuestion
        self.settings = settings
        self._asking = State(initialValue: StopQuestionAsking(question: stopQuestion, settings: settings))
        self.hidesSiteLink = hidesSiteLink
        self.stillOpenNotice = stillOpenNotice
        self.allLegs = allLegs
        self.onCancel = onCancel
        self.statusLines = statusLines
        self.cancelIsGrey = cancelIsGrey
        self.notPutBackNotice = notPutBackNotice
        self.reportsRenderNoteHeight = reportsRenderNoteHeight
        self.openFolderInBrowser = openFolderInBrowser
        self.taskForBuilderTrouble = taskForBuilderTrouble
        self.fullCloudflareAccount = fullCloudflareAccount
        self.deployRun = deployRun
        _isShowingDetails = State(initialValue: showingDetailsForTesting)
    }

    /// The answer being typed into the question alert.
    @State var answer: String = ""

    /// When the header last refreshed, so a stalled main thread shows up
    /// in the log as a gap rather than only as a blank window.
    ///
    /// Held in a plain class, NOT in @State: writing observed state while
    /// a body is being evaluated invalidates the view and re-evaluates
    /// the body, which spins the main thread forever.
    @State var refreshTracker: RefreshTracker = RefreshTracker()

    /// Makes Cancel act once per run, however it is pressed (#988 review).
    @State var cancelOnce: CancelOncePerRun = CancelOncePerRun()

    /// The stop question while it is asked: whether it is showing, and its
    /// "Don't ask again" box, unticked each time it opens and read only when
    /// the teacher chooses to stop (ruling 3). A model of its own so what
    /// each of the question's buttons remembers is tested in every suite
    /// (`StopQuestionTests`, the fourth #988 review).
    @State var asking: StopQuestionAsking

    /// Whether this panel's window is the key window. A sheet or an alert
    /// in front of it (one of its own questions included) is the key window
    /// then, so Escape there is the sheet's and never stops the task behind
    /// it.
    @Environment(\.controlActiveState) var controlActiveState

    // MARK: - Computed properties

    /// Why the website builder could not be used, once a task has failed for
    /// that reason: its words then take the place of "Something went wrong"
    /// (#969). Nil for every other ending.
    var builderTrouble: BuilderTrouble? {
        return TaskProgressView.builderTrouble(of: runner)
    }

    /// The same for any runner, for a sheet that says more beside it.
    static func builderTrouble(of runner: ScriptRunner) -> BuilderTrouble? {
        guard !runner.isRunning, !runner.isBetweenPhases, let exitCode = runner.lastExitCode, exitCode != 0 else {
            return nil
        }
        if runner.wasCancelled || runner.wasStoppedByUser || runner.wasClosedForADeploy {
            return nil
        }
        return BuilderTrouble.reading(runner.transcript.recentText(maximumCharacters: 8000))
    }

    /// Whether stopping this task asks first now: it has a question, and
    /// the teacher has not turned that question off. While it is off,
    /// Cancel, Escape and Command-Period stop the task at once, as a
    /// preview's do.
    var asksBeforeStopping: Bool {
        if let stopQuestion {
            return stopQuestion.isAsked(in: settings)
        }
        return false
    }

    /// The question the alert shows. Only ever presented when
    /// `asksBeforeStopping`, so `stopQuestion` is set then; the deploy's
    /// words stand in otherwise, never shown.
    var questionShown: StopQuestion {
        if let stopQuestion {
            return stopQuestion
        }
        return StopQuestion.deploy
    }

    /// Whether the task's launcher is still under way, so there is something
    /// for Cancel to stop.
    var runIsUnderWay: Bool {
        return runner.isRunning || runner.isBetweenPhases
    }

    /// Whether the panel draws the task as working rather than how it ended.
    /// A deploy goes on after its last launcher: its Undo step is still to
    /// make, which takes a while for a large site. Until the deploy has ended
    /// Deploy is greyed, and a "Done" drawn then stood beside it (#1148).
    var showsAsWorking: Bool {
        if let deployRun, deployRun.isBusy {
            return true
        }
        return runIsUnderWay
    }

    /// Whether the Cancel button is showing.
    var cancelIsShowing: Bool {
        if canCancel && cancelIsGrey {
            return true
        }
        if !canCancel || runner.wasCancelled {
            return false
        }
        return !cancelOnce.hasBeenPressed(forRunStartedAt: runner.startedAt)
    }

    /// Whether the visible Cancel holds Escape and Command-Period now
    /// (#988): while it shows, the run is under way, nothing covers the
    /// panel, no question about stopping is open, and the panel's window is
    /// the key window. Whether a box is being typed in is read by the
    /// button itself when a key arrives (`CancelKeyNSButton`), so it is
    /// never out of date.
    var cancelKeysAreLive: Bool {
        return TaskProgressView.cancelHoldsTheKeys(
            takesTheCancelKeys: takesTheCancelKeys,
            cancelIsShowing: cancelIsShowing && !cancelIsGrey,
            runIsUnderWay: runIsUnderWay,
            isAskingToStop: asking.isAsking,
            windowIsKey: controlActiveState == .key
        )
    }

    /// Drives the question alert without writing state during a body.
    ///
    /// A request for a publishing credential is deliberately excluded: it
    /// gets a sheet of its own, because "Paste Netlify token:" is not a
    /// question anybody can answer without being told where tokens come
    /// from.
    var awaitingInputBinding: Binding<Bool> {
        return Binding(
            get: { TaskProgressView.questionSurface(for: runner) == .plainQuestion },
            set: { isPresented in
                if !isPresented {
                    runner.isAwaitingInput = false
                }
            }
        )
    }

    /// Drives the credential sheet, on the same terms.
    var awaitingCredentialBinding: Binding<Bool> {
        return Binding(
            get: { TaskProgressView.questionSurface(for: runner) == .credential },
            set: { isPresented in
                if !isPresented {
                    runner.isAwaitingInput = false
                }
            }
        )
    }

    /// Drives the open share's lists sheet (#709).
    var awaitingPlanShareListsBinding: Binding<Bool> {
        return Binding(
            get: { TaskProgressView.questionSurface(for: runner) == .planShareLists },
            set: { isPresented in
                if !isPresented {
                    runner.isAwaitingInput = false
                }
            }
        )
    }

    /// Where a waiting question is answered. One answer per question, so the
    /// open share's question can never reach the plain alert.
    enum QuestionSurface: Equatable {
        case none
        case plainQuestion
        case credential
        case planShareLists
    }

    /// Writes the tables' choices into the year's marker; false when there
    /// is no course folder to write them in or the write failed.
    static func writeTheChoices(of model: PlanShareTablesModel, runner: ScriptRunner) -> Bool {
        guard let course = runner.planShareCourseDirectory, model.lists.year > 0 else {
            return false
        }
        let markerURL: URL = PlanSharing.markerURL(courseDirectory: course, year: model.lists.year)
        let previous: [String: String] = PlanSharing.rememberedChoices(markerURL: markerURL)
        return PlanSharing.writeChoices(model.choicesToWrite(previous: previous), to: markerURL)
    }

    static func questionSurface(for runner: ScriptRunner) -> QuestionSurface {
        if !runner.isAwaitingInput {
            return .none
        }
        if runner.isAskingAboutPlanShareLists {
            return .planShareLists
        }
        if runner.pendingCredentialRequest != nil {
            return .credential
        }
        return .plainQuestion
    }

    // MARK: - Functions

    /// The line under the bar, which counts for as long as the panel draws
    /// the task as working, its launcher ended or not (#1148).
    func milestoneLine(asOf now: Date) -> String {
        return runner.milestoneText(asOf: now, taskGoesOn: showsAsWorking)
    }

    /// The rule `cancelKeysAreLive` reads, on its own so a test can read
    /// every case of it without drawing the panel.
    static func cancelHoldsTheKeys(
        takesTheCancelKeys: Bool,
        cancelIsShowing: Bool,
        runIsUnderWay: Bool,
        isAskingToStop: Bool,
        windowIsKey: Bool
    ) -> Bool {
        if !takesTheCancelKeys || !cancelIsShowing || !runIsUnderWay {
            return false
        }
        if isAskingToStop || !windowIsKey {
            return false
        }
        return true
    }

    /// Cancel, clicked or pressed from the keyboard: once per run. A plan
    /// share's cancel never sets `wasCancelled`, so without this the button
    /// stayed live, and a held Escape repeating within one frame ran Cancel
    /// three times (#988 review).
    ///
    /// Nothing here asks what pressed the button: a key typed in a box never
    /// reaches it (`CancelKeyNSButton.performKeyEquivalent` refuses it when
    /// it arrives), and a click or an accessibility press always stops the
    /// task. (The fifth #988 review: reading `NSApp.currentEvent` here took
    /// a VoiceOver press after a typed key for that key.)
    func pressCancel() {
        let taskCanStillBeStopped: Bool = runIsUnderWay && !cancelIsGrey && !cancelOnce.hasBeenPressed(forRunStartedAt: runner.startedAt)
        asking.question = stopQuestion
        let stopsNow: Bool = asking.pressCancel(taskCanStillBeStopped: taskCanStillBeStopped)
        if stopsNow {
            stopTheTask()
        }
    }

    /// The stopping button in the question: a ticked "Don't ask again"
    /// turns this question off (only now, never on Cancel), then the task
    /// stops.
    func chooseStop() {
        asking.chooseStop()
        stopTheTask()
    }

    /// Stops the task: what Cancel does for a preview, and what Stop Deploy
    /// or Stop Share does in its question. Once per run, and never for a run that
    /// has already ended while the question was open.
    func stopTheTask() {
        if !runIsUnderWay || cancelIsGrey {
            return
        }
        if !cancelOnce.pressOnce(forRunStartedAt: runner.startedAt) {
            return
        }
        if let onCancel {
            onCancel()
        } else {
            runner.cancelByUser()
        }
    }

    /// Records each refresh; a long gap means the interface was stalled.
    /// Also reports window geometry, because a blank window with a
    /// RESPONSIVE app means the content is being laid out somewhere
    /// other than inside the window.
    func noteRefresh(at date: Date) {
        let gap: TimeInterval = date.timeIntervalSince(refreshTracker.lastRefreshAt)
        if gap > 3 {
            AppLog.interface.error("Interface stalled for \(gap, format: .fixed(precision: 1))s (task: \(title, privacy: .public))")
        }
        refreshTracker.lastRefreshAt = date
    }

    /// The accepted sheet of #1087 spells it as a button; everywhere else it
    /// is as it was.
    var detailsButtonTitle: String {
        if stillOpenNotice != nil {
            return isShowingDetails ? "Hide Details" : "Show Details"
        }
        return isShowingDetails ? "Hide details" : "Show details"
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            TimelineView(.periodic(from: .now, by: 1)) { context in
                let _ = noteRefresh(at: context.date)
                VStack(alignment: .leading, spacing: 10) {
                    // `isBetweenPhases`: this runner has already finished
                    // one script and is about to start a second on the
                    // same leg (a build, then its deploy) — treated as
                    // still running so the console keeps showing progress
                    // rather than flashing "Done" for a leg with a script
                    // still queued up on it. See `ScriptRunner.isBetweenPhases`.
                    // A deploy's own ending is later still: `showsAsWorking`.
                    if showsAsWorking {
                        HStack(spacing: 8) {
                            Text(title)
                                .font(.headline)
                            Spacer()
                            if statusLines.isEmpty {
                                Text(runner.milestones.isEmpty ? runner.friendlyPhase : runner.stepDescription)
                                    .foregroundStyle(.secondary)
                                    .accessibilityIdentifier("taskPhaseLabel")
                            }
                        }
                        if !statusLines.isEmpty {
                            PlanShareStatusLines(lines: statusLines)
                        }
                        if runner.milestones.isEmpty {
                            ProgressView()
                                .progressViewStyle(.linear)
                        } else {
                            ProgressView(value: runner.progressFraction)
                                .progressViewStyle(.linear)
                                .animation(.easeInOut(duration: 0.4), value: runner.progressFraction)
                        }

                        HStack(alignment: .center) {
                            VStack(alignment: .leading, spacing: 4) {
                                if !runner.milestones.isEmpty {
                                    // The TimelineView above ticks once a second,
                                    // so the "still working… (Ns)" timer counts up
                                    // even while the script itself is quiet.
                                    Text(milestoneLine(asOf: context.date))
                                        .foregroundStyle(.secondary)
                                        .accessibilityIdentifier("taskMilestoneLabel")
                                }

                                Button {
                                    isShowingWhyTakingLong.toggle()
                                } label: {
                                    Label("Why might this take a while?", systemImage: "questionmark.circle")
                                        .font(.caption)
                                        .foregroundStyle(.secondary)
                                }
                                .buttonStyle(.plain)
                                .popover(isPresented: $isShowingWhyTakingLong, arrowEdge: .bottom) {
                                    WhyTakingLongView()
                                }
                                .accessibilityIdentifier("whyTakingLongButton")
                            }

                            Spacer()

                            // Nothing is left to stop once the launcher has
                            // ended, though the deploy has not (#1148).
                            if cancelIsShowing && runIsUnderWay {
                                // The visible button holds Escape and
                                // Command-Period itself (#988), and lets go
                                // of them whenever something else has a use
                                // for them: `cancelKeysAreLive`, and a box
                                // being typed in, read when the key arrives.
                                TaskCancelButton(
                                    title: "Cancel",
                                    accessibilityIdentifier: "taskCancelButton",
                                    holdsTheCancelKeys: cancelKeysAreLive,
                                    isEnabled: !cancelIsGrey,
                                    action: {
                                        pressCancel()
                                    }
                                )
                                // Stopping a deploy or a share asks first (Russell's rulings on
                                // #988, 2026-11-19). Stop Deploy and Stop Share are plain buttons
                                // and the default, so Return stops the task; Alerts: "Always place
                                // the default button on the trailing side of a row or at the top
                                // of a stack", and the destructive style is for "a destructive
                                // action people didn't deliberately choose", which this is not.
                                // The other button is Cancel ("Always use 'Cancel' to title a
                                // button that cancels the alert's action"), with Escape and
                                // Command-Period.
                                .alert(questionShown.title, isPresented: $asking.isAsking) {
                                    Button(questionShown.stopButton) {
                                        chooseStop()
                                    }
                                    .keyboardShortcut(.defaultAction)
                                    .accessibilityIdentifier(questionShown.stopButtonIdentifier)
                                    // Cancel remembers nothing, the box included (ruling 3).
                                    Button(questionShown.cancelButton, role: .cancel) {
                                        asking.chooseCancel()
                                    }
                                    .keyboardShortcut(.cancelAction)
                                    .accessibilityIdentifier(questionShown.cancelButtonIdentifier)
                                } message: {
                                    Text(questionShown.message)
                                }
                                .alertLook(.stopADeployOrShare)
                                // "macOS alerts can add a suppression checkbox" (Alerts). On
                                // this button, so it reaches this question and no other: a
                                // suppression toggle applies to every dialog presented within
                                // the view it is on (#731), and the panel's other questions are
                                // presented from the panel as a whole.
                                .dialogSuppressionToggle(StopQuestionSettingsWording.dontAskAgain, isSuppressed: $asking.dontAskAgain)
                            }
                        }
                    } else if let notPutBackNotice {
                        PlanNotPutBackSummary(notice: notPutBackNotice)
                        if let builderTrouble {
                            BuilderTroubleView(trouble: builderTrouble, task: taskForBuilderTrouble)
                        }
                    } else if let builderTrouble {
                        BuilderTroubleView(trouble: builderTrouble, task: taskForBuilderTrouble)
                        if hidesSiteLink, let allLegs {
                            DeployDestinationLinks(legs: allLegs, openFolderInBrowser: openFolderInBrowser)
                        }
                    } else if let stillOpenNotice, runner.lastExitCode != nil {
                        PlanStillOpenSummary(notice: stillOpenNotice)
                    } else if let fullCloudflareAccount, let paragraphs = fullCloudflareAccount.paragraphs(shown: runner) {
                        FullCloudflareAccountMessage(
                            paragraphs: paragraphs,
                            workingFolder: fullCloudflareAccount.workingFolder,
                            done: fullCloudflareAccount.done
                        )
                    } else if let exitCode = runner.lastExitCode {
                        HStack(spacing: 8) {
                            Text(title)
                                .font(.headline)
                            Spacer()
                            if runner.wasCancelled {
                                // A state, not a problem (#994): the primary
                                // label colour, readable everywhere (#1005).
                                Label("Cancelled", systemImage: "xmark.circle.fill")
                                    .foregroundStyle(.primary)
                                    .accessibilityIdentifier("cancelledNotice")
                            } else if runner.wasStoppedByUser {
                                Label("Stopped", systemImage: "stop.circle.fill")
                                    .foregroundStyle(.secondary)
                                    .accessibilityIdentifier("stoppedNotice")
                            } else if runner.wasClosedForADeploy {
                                Label(ScriptRunner.closedForADeployOutcome, systemImage: "stop.circle.fill")
                                    .foregroundStyle(.secondary)
                                    .accessibilityIdentifier("closedForADeployNotice")
                            } else if exitCode == 0 {
                                Label("Done", systemImage: "checkmark.circle.fill")
                                    .foregroundStyle(StatusColour.finished.style)
                            } else {
                                Label("Something went wrong", systemImage: StatusColour.blocking.filledSymbolName)
                                    .foregroundStyle(StatusColour.blocking.style)
                            }
                        }

                        if runner.wasCancelled {
                            Text("\(title) was cancelled.")
                                .foregroundStyle(.secondary)
                        }

                        // Say what went wrong in words, so the output
                        // underneath is there to consult, not to decode.
                        if !runner.wasCancelled, !runner.wasStoppedByUser, !runner.wasClosedForADeploy,
                           exitCode != 0, let explanation = runner.failureExplanation {
                            Text(explanation)
                                .foregroundStyle(.secondary)
                                .accessibilityIdentifier("failureExplanation")
                        }

                        // Finish with something to click: the live site,
                        // or — for folder deploys — the published folder.
                        // A multi-destination deploy (`hidesSiteLink` set)
                        // shows `DeployDestinationLinks` here instead —
                        // every succeeded destination's own link, not just
                        // this one (the last) leg's — in the SAME spot a
                        // single destination's own link would sit, above
                        // "Show details", never down past the console.
                        if hidesSiteLink {
                            if let allLegs {
                                DeployDestinationLinks(legs: allLegs, openFolderInBrowser: openFolderInBrowser)
                            }
                        } else if !runner.wasCancelled, exitCode == 0, let siteURL = runner.publishedSiteURL {
                            VStack(alignment: .leading, spacing: 4) {
                                Text("Your website is live.")
                                Link(siteURL.absoluteString, destination: siteURL)
                                    .accessibilityIdentifier("publishedSiteLink")
                            }
                        } else if !runner.wasCancelled, exitCode == 0, let folderURL = runner.publishedFolderURL {
                            VStack(alignment: .leading, spacing: 4) {
                                Text("Your website was deployed to a folder — upload it to your web host whenever you're ready.")
                                // No `fixedSize` on this note, on purpose —
                                // the rule `CloudSyncNoticeView` and
                                // `WebPreviewView.sizeThatFits` already state:
                                // never make a wrapping text's height RIGID
                                // inside a view a split-view column can
                                // measure. A text told to keep its vertical
                                // size answers with the lines it needs at the
                                // width it is PROPOSED, and the split view
                                // measures a column by proposing next to no
                                // width at all — where this sentence wraps to
                                // a character per line and claims 1,907
                                // points. The column took that as its height,
                                // the window's content grew past the window,
                                // and the whole interface — sidebar included —
                                // slid out of the visible band the moment a
                                // folder publish said "Done". Measured, and
                                // pinned by `ProgressViewSizeTests`.
                                // #850: the note says how to see the pages working,
                                // and promises nothing about a web host (#849).
                                Text(DeployedFolderWording.renderNote)
                                    .font(.callout)
                                    .foregroundStyle(.secondary)
                                    .accessibilityIdentifier("publishedFolderRenderNote")
                                    .onGeometryChange(for: CGFloat.self) { proxy in
                                        return proxy.size.height
                                    } action: { renderedHeight in
                                        reportsRenderNoteHeight?(renderedHeight)
                                    }
                                HStack(spacing: 8) {
                                    if let openFolderInBrowser {
                                        Button(DeployedFolderWording.resultButton, systemImage: "safari") {
                                            openFolderInBrowser(folderURL)
                                        }
                                        .help(DeployedFolderWording.help)
                                        .accessibilityIdentifier("publishedFolderOpenInBrowserButton")
                                    }
                                    Button("Show in Finder", systemImage: "finder") {
                                        NSWorkspace.shared.activateFileViewerSelecting([folderURL])
                                    }
                                    .accessibilityIdentifier("publishedFolderButton")
                                }
                            }
                        }
                    }

                    if runner.isAwaitingInput {
                        // A state, not a problem (#994), in the primary label colour (#1005).
                        Label("Waiting for your answer…", systemImage: "questionmark.bubble")
                            .foregroundStyle(.primary)
                            .accessibilityIdentifier("awaitingInputNotice")
                    }

                    // The task is stopping itself; say so while it does.
                    if runner.wasCancelled && runner.isRunning && statusLines.isEmpty {
                        // A state, not a problem (#994), in the primary label colour (#1005).
                        Label("Cancelling…", systemImage: "xmark.circle")
                            .foregroundStyle(.primary)
                            .accessibilityIdentifier("cancellingNotice")
                    }

                    if let problem = runner.launchProblem {
                        StatusColour.blocking.sentence(problem)
                    }
                }
                .padding(12)
            }

            Divider()

            Button {
                isShowingDetails.toggle()
            } label: {
                HStack(spacing: 4) {
                    Image(systemName: isShowingDetails ? "chevron.down" : "chevron.right")
                        .font(.caption)
                    Text(detailsButtonTitle)
                        .font(.callout)
                }
                .foregroundStyle(.secondary)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .padding(.horizontal, 12)
            .padding(.vertical, 6)
            .accessibilityIdentifier("taskDetailsDisclosure")

            if isShowingDetails {
                // Fill the space below the pinned header — but declare a
                // small IDEAL height. Without it, an unbounded height
                // proposal resolves to the ideal size, and a scroll
                // view's ideal size is its entire content: a long
                // transcript then demanded tens of thousands of points,
                // growing the window's content past the window itself
                // and sliding the interface out of sight.
                TaskConsoleView(runner: runner, allLegs: allLegs)
                    .frame(minHeight: 200, idealHeight: 260, maxHeight: .infinity)
                    .clipped()
            }
        }
        // Ask the question outright rather than making a teacher open
        // the details and type into a console.
        // Neutral wording: a task may ask several questions in a row, so
        // the title must not promise how many are coming.
        .alert("Input required", isPresented: awaitingInputBinding) {
            TextField("Your answer", text: $answer)
                // Inside an .alert AppKit draws the field and ignores
                // SwiftUI's styles, so this changes nothing on screen. It is
                // here so the rule has no exemptions (#457): a field that
                // ever moves out of the alert is bordered without anybody
                // having to remember.
                .borderedTextField()
                .accessibilityIdentifier("taskAnswerField")
            Button("Send") {
                runner.send(line: answer)
                answer = ""
            }
            Button("Cancel", role: .cancel) {
                // Let the task stop the way it stops itself, so its own
                // clean-up runs.
                runner.cancelPendingQuestion()
            }
        } message: {
            Text(runner.pendingQuestion)
        }
        .alertLook(.taskNeedsAnAnswer)
        // A launcher asking for a Netlify or Cloudflare credential gets a
        // dialog that explains where one comes from, with the page to make
        // it on offered as a link rather than opened for them.
        .sheet(isPresented: awaitingCredentialBinding) {
            if let request = runner.pendingCredentialRequest {
                CredentialRequestSheet(
                    request: request,
                    initialAnswer: runner.suggestedAnswer,
                    onSend: { typed in
                        runner.send(line: typed)
                    },
                    onCancel: {
                        runner.cancelPendingQuestion()
                    }
                )
            }
        }
        // The open share's question (#709): both lists in full, in a sheet
        // of their own, and Cancel the default.
        .sheet(isPresented: awaitingPlanShareListsBinding) {
            PlanShareListsSheet(
                lists: runner.planShareLists ?? PlanShareLists(),
                warnsBeforeSharing: runner.planShareWarns,
                onShare: { (model: PlanShareTablesModel) in
                    // The places the teacher settled go into the year's
                    // marker BEFORE the yes (rememberedChoices); a marker
                    // that cannot be written is a no, never a share that
                    // ignores the moves.
                    runner.send(line: TaskProgressView.writeTheChoices(of: model, runner: runner) ? "y" : "n")
                },
                onCancel: {
                    runner.send(line: "n")
                }
            )
        }
        .onChange(of: runIsUnderWay) {
            // A deploy that ends while its question is open has nothing
            // left to stop: the question goes.
            if !runIsUnderWay {
                asking.taskEnded()
            }
        }
        .onChange(of: cancelIsGrey) {
            // The share can no longer be stopped: an open question goes (#992).
            if cancelIsGrey {
                asking.taskEnded()
            }
        }
        .onChange(of: runner.isAwaitingInput) {
            // Start from the answer the task would have used anyway, so
            // agreeing is one keystroke and changing it is still easy.
            if runner.isAwaitingInput {
                answer = runner.suggestedAnswer
            }
        }
        .onChange(of: runner.lastExitCode) {
            // A failure is worth reading about: open the details.
            if let exitCode = runner.lastExitCode {
                // Only fall back to the raw output when the app has
                // nothing better to say.
                if exitCode != 0 && !runner.wasCancelled && !runner.wasStoppedByUser && !runner.wasClosedForADeploy
                    && runner.failureExplanation == nil {
                    isShowingDetails = true
                }
            }
        }
    }
}

/// What a share's sheet says when it ended with the plans' address still open
/// (#1087, ruling 187): the notice's title in bold with no sign (ruling
/// 221.3), then its sentences, a paragraph each.
struct PlanStillOpenSummary: View {

    // MARK: - Stored properties

    let notice: PlanSharing.Notice

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(notice.title)
                .bold()
            ForEach(notice.lines, id: \.self) { (line: String) in
                Text(line)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planStillOpenSummary")
    }
}

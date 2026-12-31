import Foundation
import Observation

/// Runs one share of a course's unit plans (#709): `deploy.sh <CODE> --plans
/// …` through a `ScriptRunner`, shown in the share sheet's console, where the
/// launcher asks for a Cloudflare token or the plans' username and password
/// the way it asks for a section's deploy.
///
/// The course is held under a work lease of kind `publish` while it runs
/// (review M7: the kind that already means "sending something somewhere"),
/// so Quit asks first, Rename, Back Up, Start of Year and Archive wait, and
/// an outside assistant's deploy waits, all as they do for a section's
/// deploy. The trail lines come from the markers through `PlanShareReport`,
/// which every run of a launcher reads.
@MainActor
@Observable
final class PlanShareRunner {

    // MARK: - Stored properties

    /// Every share, or putting back of one, that this Plantoir runs now, for
    /// the quit, which puts them back first (#992).
    private(set) static var sharesUnderWay: [PlanShareRunner] = []

    /// The console's runner, reused for every share from this tab.
    let runner: ScriptRunner = ScriptRunner()

    /// What stopping the current share has come to (#992).
    enum Stopping: Equatable {
        /// It is not being stopped.
        case no
        /// Cancel was pressed: the launcher is ending.
        case endingTheShare
        /// Everything is being put back as it was.
        case puttingBack
        /// It could not be put back yet.
        case notPutBack
    }

    var stopping: Stopping = .no

    /// What the current or last share was.
    var choice: PlanSharing.Choice = .shareOpen

    /// The school year the current or last run was for.
    var year: Int = 0

    /// True from the click until the sheet is closed.
    var isShowingSheet: Bool = false

    /// Why a share could not start at all, for the bar's alert.
    var couldNotStart: String?

    /// True once Change Password saved a new password for plans that have
    /// an address (changePasswordCases), until the teacher answers the
    /// dialog: Share Again or Later.
    var isAskingAboutNewPassword: Bool = false

    /// Whether the teacher went on from the files to "Share without a
    /// password?" (#992). Back takes it away.
    private(set) var isAtThePasswordQuestion: Bool = false

    /// What the teacher has typed for the question the launcher is asking,
    /// here and not in the step that draws it: a line of output takes the
    /// step away for a moment.
    var typedAnswer: String = ""

    /// Which of the launcher's questions `typedAnswer` belongs to.
    private var questionBeingAnswered: String = ""

    /// Whether the sheet asks for the last name before it starts (#1019).
    private(set) var isAskingForTheLastName: Bool = false

    /// What the teacher has typed in the steps that ask for something of their
    /// own (#1019), kept here for the reason `typedAnswer` is. The password is
    /// let go of the moment it is handed on, on Cancel and at the end.
    var typedLastName: String = ""
    var typedUsername: String = ""
    var typedPassword: String = ""

    /// The last name given for a share. Try Again uses it and does not ask
    /// again; `share_plan.py` is what saves it.
    private var lastNameGiven: String = ""

    /// Whether the teacher's choices could not be written beside the marker,
    /// so the share was declined rather than go without them.
    private var choicesWereNotKept: Bool = false

    /// Whether the last run ended with nothing for the sheet to say: it was
    /// cancelled, or everything is as it was, and the sheet closes.
    private var endedWithNothingToTell: Bool = false

    /// Whether the year's plans were already shared as the run began.
    private var wasSharedBefore: Bool = false

    /// Whether the sheet is the size of the two tables: settled as a run
    /// starts, and kept to its end.
    private(set) var isTheSizeOfTheFiles: Bool = false

    /// Whether an earlier school year of the course is still shared, for
    /// the dialog's earlier-years row; set by the bar before each start.
    var earlierYearShared: Bool = false

    /// What the last start was given, so Share Again from the dialog goes
    /// through the bar's own path.
    private var lastCourse: Course?
    private var lastFolder: URL?
    private var lastIncludeAnswerKeys: Bool = false
    private var lastAccountID: String = ""
    private var lastWarns: Bool = false

    /// Whether Plantoir started what runs by itself (`PlanShareLaterTries`):
    /// a quit neither asks about it nor waits for it (ruling 209.11).
    private(set) var isALaterTry: Bool = false

    /// Whether a run has started whose end `finished` has not settled yet,
    /// so an end is settled once, whoever notices it first.
    private var owesAnEnd: Bool = false

    /// Whether a quit is going ahead: what is put back then does not wait out
    /// the minute the address may take.
    private var isForAQuit: Bool = false

    /// Whether what is being put back was stopped by the teacher.
    private var putsBackACancel: Bool = true

    /// Whether the stopped share asked for a password, for what may be open.
    private var stoppedShareAskedForProtection: Bool = false

    /// The course this runner holds a lease for while it runs.
    private var heldCourseCode: String?
    private var heldFolderPath: String?

    // MARK: - Computed properties

    /// The sheet's one title, by what was pressed: the same from the start to
    /// the end (unitPlanning.share.oneSheet.titles).
    var sheetTitle: String {
        var title: String = PlanSharingWording.sharingSheetTitle
        switch CourseActivity.PlanWork.of(choice) {
        case .sharing:
            break
        case .changingPassword:
            title = PlanSharingWording.changingPasswordSheetTitle
        case .stopping:
            title = PlanSharingWording.stoppingSheetTitle
        }
        return title.replacingOccurrences(of: "{year}", with: PlanSharing.yearLabel(year))
    }

    /// The step the sheet shows now.
    var step: PlanShareSheetStep {
        return PlanShareSheetStep.of(PlanShareSheetStep.Situation(
            asksForTheLastName: isAskingForTheLastName,
            isUnderWay: runner.isRunning || isPuttingBack || owesAnEnd,
            isPuttingBack: isPuttingBack,
            isAwaitingInput: runner.isAwaitingInput,
            asksAboutTheFiles: runner.isAskingAboutPlanShareLists,
            asksForACredential: runner.pendingCredentialRequest != nil,
            asksForTheUsernameAndPassword: plansQuestion != nil,
            isAtThePasswordQuestion: isAtThePasswordQuestion,
            asksAboutTheNewPassword: isAskingAboutNewPassword
        ))
    }

    /// How the last run ended, for the sheet's last step.
    var outcome: PlanShareOutcome {
        if let couldNotStart {
            // Nothing ran, and its own words say what did not happen.
            return .failed(says: nil, why: couldNotStart)
        }
        if endedWithNothingToTell {
            return .nothingToTell
        }
        if let launchProblem = runner.launchProblem {
            return .failed(says: PlanShareOutcome.sentence(for: choice, wasShared: wasSharedBefore), why: launchProblem)
        }
        if choicesWereNotKept {
            return .failed(says: PlanShareOutcome.sentence(for: choice, wasShared: wasSharedBefore), why: nil)
        }
        guard let exitCode = runner.lastExitCode else {
            return .nothingToTell
        }
        if exitCode != 0 {
            return PlanShareOutcome.failure(
                choice: choice, wasShared: wasSharedBefore,
                output: runner.transcript.recentText(maximumCharacters: 8000)
            )
        }
        return .done
    }

    /// Whether the launcher listed what needs fixing in the plans, which only
    /// the details hold.
    var theDetailsListWhatToFix: Bool {
        if case .failed(_, let why) = outcome, let why {
            return why == PlanShareOutcome.thingsToFix(in: runner.transcript.recentText(maximumCharacters: 8000))
        }
        return false
    }

    /// The plans' address, once a share has succeeded.
    var sharedAddress: String? {
        guard isAShare, outcome == .done, runner.lastExitCode == 0, let course = lastCourse else {
            return nil
        }
        for marker in PlanSharing.markers(courseDirectory: course.directoryURL) {
            if marker.year == year {
                return marker.address
            }
        }
        return nil
    }

    /// Whether the launcher has its username and asks for the password again.
    /// Both were checked before they were sent, so it should never be.
    var asksForThePasswordAlone: Bool {
        return plansQuestion == NamedQuestion.unitPlanPassword
    }

    /// Which of the plans' two questions the launcher waits at, nil for
    /// neither. Known by its words too: a password that was typed and not
    /// taken leaves its question standing, with its name already answered.
    private var plansQuestion: String? {
        let asked: String? = runner.pendingNamedQuestion?.name ?? runner.pendingCredentialRequest?.name
        if let asked, CredentialRequest.isForSharedUnitPlans(named: asked) {
            return asked
        }
        return nil
    }

    /// Whether Continue may go on from the username and password.
    var theUsernameAndPasswordCanBeUsed: Bool {
        return PlanPasswordCheck.canBeUsed(typedPassword)
            && (asksForThePasswordAlone || PlanUsernameCheck.canBeUsed(typedUsername))
    }

    /// Whether Continue may go on from the last name.
    var theLastNameCanBeUsed: Bool {
        return WebsiteAddress.hasALetterLeft(inLastName: typedLastName)
    }

    var isPuttingBack: Bool {
        return stopping == .endingTheShare || stopping == .puttingBack
    }

    /// Whether the share itself is putting something back: one never proved
    /// within a minute (ruling 204), or one stopped earlier.
    var theSharePutsBack: Bool {
        return isAShare && runner.isRunning && PlanShareStep.isPuttingBack(runner.planShareSteps)
    }

    /// The shares under way that the teacher started. A later try is none of
    /// a quit's business (ruling 209.11): it is not asked about or waited
    /// for, and the next opening finishes it.
    private static var sharesAQuitMeets: [PlanShareRunner] {
        var met: [PlanShareRunner] = []
        for share in sharesUnderWay {
            if !share.isALaterTry {
                met.append(share)
            }
        }
        return met
    }

    /// The question Cancel asks first now; nil for a Stop Sharing or a Change
    /// Password, which it puts back at once (ruling 209.13).
    var questionBeforeStopping: StopQuestion? {
        return StopQuestion.beforeStopping(choice)
    }

    /// Whether any share is past its point of no return: a quit leaves it for
    /// the next opening to finish.
    static var anyShareIsPastTakingBack: Bool {
        for share in sharesAQuitMeets {
            if share.isPastTakingBack {
                return true
            }
        }
        return false
    }

    /// Whether what runs is a share, and not a Stop Sharing or a Change
    /// Password. A Cancel puts each of them back (#992, #1153).
    var isAShare: Bool {
        return CourseActivity.PlanWork.of(choice) == .sharing
    }

    /// The lines under the sheet's title.
    var statusLines: [String] {
        return PlanSharing.statusLines(
            steps: runner.planShareSteps,
            isPuttingBack: (isPuttingBack || theSharePutsBack) && !isPastTakingBack,
            isAShare: isAShare && stopping == .no
        )
    }

    /// Whether the new version is proved: the share is finished from here,
    /// by a putting back as well, and never taken back.
    ///
    /// The file beside the marker says so before the launcher's line can be
    /// read, and a putting back that finishes a share takes seconds to print
    /// it. The file is this run's own only once the share sends, or while a
    /// share is put back: before that it may be an earlier share's.
    ///
    /// A Stop Sharing has the same moment, when Cloudflare is told to delete:
    /// nothing deleted can be put back (#1153).
    var isPastTakingBack: Bool {
        if runner.planShareSteps.contains(.tooLateToCancel) {
            return true
        }
        if !isAShare {
            if !isPuttingBack && !theBuilderHasTheWork {
                return false
            }
            return phaseInTheFile == .stopping
        }
        if !isPuttingBack && !runner.planShareSteps.contains(.sending) {
            return false
        }
        return phaseInTheFile == .closing
    }

    /// Whether the website builder was given this Stop Sharing or Change
    /// Password. Until then it has changed nothing.
    private var theBuilderHasTheWork: Bool {
        return runner.planShareSteps.contains(.handedOver)
    }

    private var phaseInTheFile: PlanShareBefore.Phase? {
        guard let course = lastCourse else {
            return nil
        }
        return PlanShareBefore.read(courseDirectory: course.directoryURL, year: year)?.phase
    }

    /// Cancel is grey while things are put back, and from the moment the new
    /// version is proved.
    var cancelIsGrey: Bool {
        return isPuttingBack || isPastTakingBack || theSharePutsBack
    }

    /// Whether a later try has this sheet's course now: the sheet's Try Again
    /// is grey meanwhile, as the share bar's is.
    var aLaterTryHasTheCourse: Bool {
        guard let course = lastCourse else {
            return false
        }
        return PlanShareLaterTries.shared.courseFolder == course.directoryURL.path
    }

    /// What the sheet says when it could not be put back.
    var notPutBackNotice: PlanSharing.Notice? {
        if stopping != .notPutBack {
            return nil
        }
        return PlanSharing.notPutBackNotice(
            askedForProtection: stoppedShareAskedForProtection, inTheSheet: true,
            cause: whyItIsNotPutBack
        )
    }

    /// Why the last run could not put the share back. The website builder's
    /// own trouble comes first: its words follow the notice and give the cause
    /// (`TaskProgressView`).
    private var whyItIsNotPutBack: PlanSharing.NotPutBackCause {
        if TaskProgressView.builderTrouble(of: runner) != nil {
            return .websiteBuilder
        }
        if runner.planShareIsStillInUse {
            return .stillInUse
        }
        return .cloudflare
    }

    // MARK: - Functions

    /// Starts a share. `includeAnswerKeys` is only read by a share without a
    /// password; the arguments say nothing of a username or a password.
    func start(
        course: Course,
        folder: URL,
        choice: PlanSharing.Choice,
        includeAnswerKeys: Bool,
        year: Int,
        cloudflareAccountID: String,
        warns: Bool = false,
        keeping keptPlaces: [String: PlanShareTable] = [:],
        isTheSameAgain: Bool = false
    ) {
        if runner.isRunning {
            return
        }
        lastCourse = course
        lastFolder = folder
        lastIncludeAnswerKeys = includeAnswerKeys
        lastAccountID = cloudflareAccountID
        // Before the course is held: when another program has it, Try Again
        // is for this, and not for what ran before it.
        self.choice = choice
        lastWarns = warns
        var asksForTheLastName: Bool = PlanSharing.asksForTheLastName(
            choice: choice, courseDirectory: course.directoryURL, year: year, workingFolder: folder
        )
        let theShareWillAskForIt: Bool = asksForTheLastName
        if isTheSameAgain && !lastNameGiven.isEmpty {
            asksForTheLastName = false
        }
        if asksForTheLastName {
            // Nothing starts yet, so nothing is held; a share that would be
            // refused asks nothing.
            if WorkLeaseRegistry.whatBlocksABuild(
                folderPath: folder.path, courseCode: course.code, afterTaking: false, section: PlanSharing.leaseSection
            ) != nil {
                couldNotStart = PlanSharingWording.courseBusy
                return
            }
        } else if !holdTheCourse(course, folder: folder, work: CourseActivity.PlanWork.of(choice), isALaterTry: false) {
            return
        }
        stopping = .no
        self.year = year
        wasSharedBefore = PlanShareRunner.isShared(course: course, year: year)
        forgetTheLastRun()
        if !isTheSameAgain {
            typedUsername = ""
        }
        isTheSizeOfTheFiles = isAShare
        isShowingSheet = true
        // The tables write the teacher's choices into this course's marker,
        // and the public-address warning comes after them (#833).
        runner.planShareCourseDirectory = course.directoryURL
        runner.planShareWarns = warns
        runner.planShareKeptPlaces = keptPlaces
        runner.planShareYear = year
        if asksForTheLastName {
            typedLastName = ""
            isAskingForTheLastName = true
            return
        }
        if theShareWillAskForIt {
            runner.holdAnswer(lastNameGiven, toQuestionNamed: NamedQuestion.teacherSurname)
        }
        runTheLauncher(for: course, in: folder)
    }

    /// Runs what `start` was asked for, once the course is held.
    private func runTheLauncher(for course: Course, in folder: URL) {
        let arguments: [String] = PlanSharing.arguments(
            courseCode: course.code,
            choice: choice,
            includeAnswerKeys: lastIncludeAnswerKeys,
            year: year,
            cloudflareAccountID: lastAccountID
        )
        runner.run(scriptNamed: "deploy.sh", arguments: arguments, workingDirectory: folder)
        owesAnEnd = runner.isRunning
        if !runner.isRunning {
            // The launcher did not start (a missing launcher, the app
            // closing): the lease goes now, and the console says why.
            releaseTheCourse()
        }
    }

    /// Called when the runner stops running: the lease goes, and a new
    /// password that waits for a share asks the teacher what to do.
    func finished() {
        if runner.isRunning || !owesAnEnd {
            return
        }
        owesAnEnd = false
        forgetWhatWasTyped()
        if stopping == .endingTheShare && runner.lastExitCode != 0 && !isAShare && !theBuilderHasTheWork {
            // Nothing was changed, so there is nothing to put back.
            stopping = .no
            runner.isBetweenPhases = false
            // Without this the sheet would say "Something went wrong" as it
            // closes.
            runner.lastExitCode = nil
            releaseTheCourse()
            closeWithNothingToTell()
            return
        }
        if stopping == .endingTheShare && runner.lastExitCode != 0 && !isLeftForTheNextOpening {
            // The course stays held: the putting back is the same work.
            runThePuttingBack()
            return
        }
        if stopping == .endingTheShare {
            // It had finished before the Cancel reached it: it is shared, or
            // stopped, or the password is saved, and the sheet says so.
            runner.wasCancelled = false
            runner.wasStoppedByUser = false
        }
        let wasPuttingBack: Bool = stopping == .puttingBack || isLeftForTheNextOpening
        stopping = .no
        runner.isBetweenPhases = false
        releaseTheCourse()
        if wasPuttingBack {
            afterThePuttingBack()
            return
        }
        if isAShare && runner.lastExitCode != 0 {
            // It put itself back, or says in the same words that it could not.
            noteWhatIsNotPutBack()
        }
        if PlanShareRunner.owesTheNewPasswordDialog(choice: choice, outcome: runner.planPasswordSaved) {
            isAskingAboutNewPassword = true
        }
    }

    /// changePasswordCases: the dialog follows a Change Password that saved
    /// a password for plans with an address, and nothing else.
    static func owesTheNewPasswordDialog(choice: PlanSharing.Choice, outcome: String?) -> Bool {
        return choice == .changePassword && outcome == "waiting"
    }

    /// Share Again, from the dialog after Change Password: the same path
    /// as the bar's button, the two tables first.
    func shareAgain() {
        isAskingAboutNewPassword = false
        startAgain(.shareAgain)
    }

    /// Try Again after a failure: the same thing once more, in the same sheet,
    /// with the options and the teacher's moves as they were.
    func tryAgain() {
        startAgain(
            choice, warns: lastWarns, keeping: runner.planShareTables?.places ?? runner.planShareKeptPlaces
        )
    }

    /// Runs a choice for the course and year of the last run: Share Again
    /// and Try Again, which keeps the teacher's choices (oneSheet.failed).
    func startAgain(
        _ choice: PlanSharing.Choice, warns: Bool = false, keeping keptPlaces: [String: PlanShareTable] = [:]
    ) {
        guard let course = lastCourse, let folder = lastFolder else {
            return
        }
        start(
            course: course,
            folder: folder,
            choice: choice,
            includeAnswerKeys: lastIncludeAnswerKeys,
            year: year,
            cloudflareAccountID: lastAccountID,
            warns: warns,
            keeping: keptPlaces,
            isTheSameAgain: true
        )
    }

    // MARK: - Functions: the sheet's steps

    /// Continue on the last name: the share starts, and the name is typed when
    /// the script asks for it.
    func goOnFromTheLastName() {
        guard step == .lastName, theLastNameCanBeUsed, let course = lastCourse, let folder = lastFolder else {
            return
        }
        lastNameGiven = typedLastName.trimmingCharacters(in: .whitespacesAndNewlines)
        typedLastName = ""
        let isHeld: Bool = holdTheCourse(
            course, folder: folder, work: CourseActivity.PlanWork.of(choice), isALaterTry: false
        )
        isAskingForTheLastName = false
        if !isHeld {
            return
        }
        runner.holdAnswer(lastNameGiven, toQuestionNamed: NamedQuestion.teacherSurname)
        runTheLauncher(for: course, in: folder)
    }

    /// Cancel and Escape on the last name: the sheet closes, and nothing has
    /// started.
    func cancelAtTheLastName() {
        if step != .lastName {
            return
        }
        closeWithNothingToTell()
        isAskingForTheLastName = false
        typedLastName = ""
    }

    /// Continue on the username and password: the username is sent, and the
    /// password is typed when the launcher asks for it, a moment later.
    func sendTheUsernameAndPassword() {
        if step != .usernameAndPassword || !theUsernameAndPasswordCanBeUsed {
            return
        }
        let password: String = typedPassword
        typedPassword = ""
        if asksForThePasswordAlone {
            sendTheAnswer(password)
            return
        }
        runner.holdAnswer(password, toQuestionNamed: NamedQuestion.unitPlanPassword)
        sendTheAnswer(PlanUsernameCheck.answerToSend(typedUsername))
    }

    /// Lets go of what was typed for this run, wherever it is: a password is
    /// kept no longer than the run needs it. The username stays for Try Again,
    /// until the sheet closes.
    private func forgetWhatWasTyped() {
        typedAnswer = ""
        typedPassword = ""
        runner.forgetTheAnswersAlreadyGiven()
    }

    /// Share or Continue on the files.
    func goOnFromTheFiles() {
        if runner.planShareWarns {
            isAtThePasswordQuestion = true
            return
        }
        shareTheFiles()
    }

    /// Back, on the password question: the tables are as they were left.
    func goBackToTheFiles() {
        isAtThePasswordQuestion = false
    }

    /// Answers yes, once the places the teacher settled are in the year's
    /// marker (rememberedChoices). A marker that cannot be written is a no,
    /// never a share that ignores the moves.
    func shareTheFiles() {
        guard step == .files || step == .passwordQuestion, let tables = runner.planShareTables else {
            return
        }
        isAtThePasswordQuestion = false
        if writeTheChoices(of: tables) {
            runner.send(line: "y")
        } else {
            choicesWereNotKept = true
            runner.send(line: "n")
        }
    }

    /// Writes the tables' choices into the year's marker; false when there is
    /// no course folder to write them in or the write failed.
    func writeTheChoices(of tables: PlanShareTablesModel) -> Bool {
        guard let courseDirectory = runner.planShareCourseDirectory, tables.lists.year > 0 else {
            return false
        }
        let markerURL: URL = PlanSharing.markerURL(courseDirectory: courseDirectory, year: tables.lists.year)
        let previous: [String: String] = PlanSharing.rememberedChoices(markerURL: markerURL)
        return PlanSharing.writeChoices(tables.choicesToWrite(previous: previous), to: markerURL)
    }

    /// Begins the answer to the question the launcher asks now, unless it is
    /// the one being answered already.
    func beginTheAnswer() {
        if !step.isAQuestionOfTheLauncher || questionBeingAnswered == runner.pendingQuestion {
            return
        }
        questionBeingAnswered = runner.pendingQuestion
        typedAnswer = runner.suggestedAnswer
    }

    /// Continue on a token or an Account ID, and Send on any other question.
    func sendTheAnswer(_ answer: String) {
        if !step.isAQuestionOfTheLauncher {
            return
        }
        typedAnswer = ""
        questionBeingAnswered = ""
        runner.send(line: answer)
    }

    /// Cancel and Escape while the launcher asks something: the whole share
    /// ends and the sheet closes. Nothing has been sent, so nothing is asked.
    func cancelAtAQuestion() {
        let asked: PlanShareSheetStep = step
        if !asked.isAQuestionOfTheLauncher {
            return
        }
        closeWithNothingToTell()
        forgetWhatWasTyped()
        if asked == .files || asked == .passwordQuestion {
            isAtThePasswordQuestion = false
            runner.send(line: "n")
        } else {
            runner.cancelPendingQuestion()
        }
    }

    /// Done, Not Now, or the system closing the sheet at its last step.
    func closeTheSheet() {
        if couldNotStart != nil {
            // Nothing ran, so an earlier run's ending is not drawn either.
            endedWithNothingToTell = true
        }
        isShowingSheet = false
        typedUsername = ""
        isAskingAboutNewPassword = false
        couldNotStart = nil
    }

    /// Closes the sheet on a run that was cancelled or put back: it neither
    /// draws nor says how that ended as it goes.
    private func closeWithNothingToTell() {
        endedWithNothingToTell = true
        couldNotStart = nil
        isShowingSheet = false
        typedUsername = ""
    }

    /// Whether the year's plans are shared now: an address, and neither a
    /// share nor a Stop Sharing left part way.
    static func isShared(course: Course, year: Int) -> Bool {
        for marker in PlanSharing.markers(courseDirectory: course.directoryURL) {
            if marker.year == year {
                return marker.state != "sending" && marker.state != "stopping"
            }
        }
        return false
    }

    private func forgetTheLastRun() {
        couldNotStart = nil
        isAtThePasswordQuestion = false
        isAskingAboutNewPassword = false
        choicesWereNotKept = false
        endedWithNothingToTell = false
        questionBeingAnswered = ""
        forgetWhatWasTyped()
    }

    // MARK: - Functions: stopping and putting back

    /// Cancel, from the console, of a share, a Stop Sharing or a Change
    /// Password. It is ended where it runs, in the
    /// website builder, by the ^C a deploy's Cancel types (SIGTERM to the
    /// launcher alone never reached it, and the share went on to the end:
    /// measured, #992), and then everything is put back (`finished`).
    func cancel() {
        if !runner.isRunning || cancelIsGrey {
            return
        }
        putsBackACancel = true
        stopping = .endingTheShare
        runner.isBetweenPhases = true
        forgetWhatWasTyped()
        runner.cancelByUser()
    }

    /// A share stopped by a quit just after its point of no return is not
    /// finished then, which can take over a minute: the next opening does it.
    private var isLeftForTheNextOpening: Bool {
        return isForAQuit && phaseInTheFile == .closing
    }

    /// Whether Quit Anyway has a share to put back before Plantoir goes. A
    /// log out, restart or shutdown is never held up: the next opening does it.
    static func aQuitPutsSomethingBack(reason: QuitConfirmation.Reason) -> Bool {
        if reason == .theMacIsLoggingOutOrShuttingDown {
            return false
        }
        for share in sharesAQuitMeets {
            if !share.isPastTakingBack {
                return true
            }
        }
        return false
    }

    /// Quit Anyway (#992, ruling 191): every share under way is ended and put
    /// back, all at once, before Plantoir goes. One that cannot be, and one
    /// Plantoir was putting back by itself, is left for the next opening.
    static func putBackEveryShareForAQuit() async {
        var puttingBack: [Task<Void, Never>] = []
        for share in sharesAQuitMeets {
            puttingBack.append(Task { @MainActor in
                await share.putBackForAQuit()
            })
        }
        for one in puttingBack {
            await one.value
        }
    }

    /// One share's part of a quit. What is being put back already is begun
    /// again without its wait for the address.
    private func putBackForAQuit() async {
        isForAQuit = true
        if isPastTakingBack {
            return
        }
        if stopping == .no {
            putsBackACancel = true
            stopping = .endingTheShare
            runner.isBetweenPhases = true
            runner.cancelByUser()
        } else if stopping == .puttingBack && runner.isRunning {
            stopping = .endingTheShare
            runner.isBetweenPhases = true
            runner.cancelByUser()
        }
        while owesAnEnd {
            _ = await runner.waitUntilFinished()
            finished()
        }
    }

    /// Puts a stopped share back: Try Again in the Planning tab, and what a
    /// later try calls (`PlanShareLaterTries`, #992: at the working folder's
    /// next opening, and every three minutes while Plantoir is open).
    /// False when it could not start. `showsTheSheet` is false for a try
    /// nobody asked for.
    @discardableResult
    func putBack(course: Course, folder: URL, year: Int, cloudflareAccountID: String, showsTheSheet: Bool) -> Bool {
        if runner.isRunning {
            return false
        }
        if !holdTheCourse(course, folder: folder, work: .sharing, isALaterTry: !showsTheSheet) {
            if !showsTheSheet {
                couldNotStart = nil
            }
            return false
        }
        lastCourse = course
        lastFolder = folder
        lastAccountID = cloudflareAccountID
        self.year = year
        if !isAShare {
            choice = .shareAgain
        }
        let before: PlanShareBefore? = PlanShareBefore.read(courseDirectory: course.directoryURL, year: year)
        putsBackACancel = before?.wasCancelled ?? false
        forgetTheLastRun()
        if !isShowingSheet {
            isTheSizeOfTheFiles = false
        }
        isShowingSheet = showsTheSheet
        runner.planShareCourseDirectory = course.directoryURL
        runner.planShareYear = year
        runThePuttingBack()
        return true
    }

    /// Try Again, on the sheet.
    func tryPuttingBackAgain() {
        guard let course = lastCourse, let folder = lastFolder else {
            return
        }
        putBack(
            course: course, folder: folder, year: year, cloudflareAccountID: lastAccountID, showsTheSheet: true
        )
    }

    /// Reads the year's files again after a later try or a look, for a sheet
    /// still open on a share that could not be put back, or on an address
    /// that was still open. Once that is no longer so the sheet closes by
    /// itself, as it does after a putting back.
    func lookAgain() {
        if runner.isRunning || isPuttingBack || isAskingForTheLastName {
            return
        }
        guard let course = lastCourse else {
            return
        }
        if stopping == .notPutBack {
            if noteWhatIsNotPutBack() {
                return
            }
            stopping = .no
        } else if runner.planStillOpenNotice != nil {
            runner.planStillOpenNotice = PlanSharing.sheetNotice(courseDirectory: course.directoryURL, year: year)
            if runner.planStillOpenNotice != nil {
                return
            }
        } else {
            return
        }
        // That run's ending is no longer anything to tell: without this the
        // sheet would say "Something went wrong" as it closes.
        runner.lastExitCode = nil
        closeWithNothingToTell()
    }

    private func runThePuttingBack() {
        guard let course = lastCourse, let folder = lastFolder else {
            stopping = .no
            releaseTheCourse()
            return
        }
        stopping = .puttingBack
        runner.run(
            scriptNamed: "deploy.sh",
            arguments: PlanSharing.putBackArguments(
                courseCode: course.code, year: year, wasCancelled: putsBackACancel, waits: !isForAQuit,
                cloudflareAccountID: lastAccountID
            ),
            workingDirectory: folder
        )
        owesAnEnd = runner.isRunning
        if !runner.isRunning {
            // The launcher did not start: nothing was put back.
            stopping = .no
            runner.isBetweenPhases = false
            releaseTheCourse()
            afterThePuttingBack()
        }
    }

    /// What the file beside the marker says decides, never the launcher's
    /// status alone: one that could not start left everything as it was.
    private func afterThePuttingBack() {
        if noteWhatIsNotPutBack() {
            return
        }
        if runner.lastExitCode == 0 && !isPastTakingBack {
            closeWithNothingToTell()
        }
    }

    /// Whether the year's share is still to be put back, for the sheet to say.
    @discardableResult
    private func noteWhatIsNotPutBack() -> Bool {
        guard let course = lastCourse,
              let before = PlanShareBefore.read(courseDirectory: course.directoryURL, year: year),
              before.phase == .sending else {
            return false
        }
        stoppedShareAskedForProtection = before.askedForProtection
        stopping = .notPutBack
        return true
    }

    /// Holds the course for this run's work; false, and why, when another
    /// program has it.
    private func holdTheCourse(
        _ course: Course, folder: URL, work: CourseActivity.PlanWork, isALaterTry: Bool
    ) -> Bool {
        let holding = WorkLeaseRegistry.claimAPublish(
            folderPath: folder.path, courseCode: course.code, sectionNumber: PlanSharing.leaseSection
        )
        if holding != nil {
            couldNotStart = PlanSharingWording.courseBusy
            return false
        }
        heldCourseCode = course.code
        heldFolderPath = folder.path
        // What this run is doing, for the quit question (#863): the lease
        // alone cannot tell a share from a Change Password or a Stop Sharing.
        CourseActivity.beginPlanWork(
            folderPath: folder.path, courseCode: course.code, work: work, isALaterTry: isALaterTry
        )
        self.isALaterTry = isALaterTry
        if work == .sharing {
            PlanShareRunner.sharesUnderWay.append(self)
        }
        return true
    }

    private func releaseTheCourse() {
        guard let code = heldCourseCode, let path = heldFolderPath else {
            return
        }
        CourseActivity.endPublish(folderPath: path, courseCode: code, sectionNumber: PlanSharing.leaseSection)
        CourseActivity.endPlanWork(folderPath: path, courseCode: code)
        heldCourseCode = nil
        heldFolderPath = nil
        var others: [PlanShareRunner] = []
        for share in PlanShareRunner.sharesUnderWay {
            if share !== self {
                others.append(share)
            }
        }
        PlanShareRunner.sharesUnderWay = others
    }
}

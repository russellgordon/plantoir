import Foundation

/// The note about a reference course's locked pages, asked for before
/// Obsidian opens: the course, and the folder Obsidian reveals once the note
/// is answered (the section's own when asked from a section) — or the page
/// the section's preview was showing at the press (#518), which opens
/// instead.
struct LockedPagesNoteRequest: Identifiable {

    // MARK: - Stored properties

    let course: Course
    let folder: URL
    var page: URL? = nil

    // MARK: - Computed properties

    var id: String {
        return course.code + "|" + folder.path
    }
}

/// Obsidian's add-ons question (#495), or the reopen question, waiting to
/// be shown before Obsidian opens: the course, the folder Obsidian reveals
/// afterwards, the add-ons the course needs, and whether the course is open
/// in Obsidian right now, as far as Plantoir can tell (#742) — and the page
/// the section's preview was showing at the press (#518), which opens
/// instead of the folder once answered.
struct ObsidianAddOnsRequest: Identifiable {

    // MARK: - Stored properties

    let course: Course
    let folder: URL
    let needed: [ObsidianFigureAddOn]
    let openState: ObsidianFigureAddOnsOffer.CourseOpenState
    var page: URL? = nil

    // MARK: - Computed properties

    /// Open, or cannot tell: what the app DOES treats both as open.
    var courseIsOpen: Bool {
        return openState != .closed
    }

    /// The offer's yes: "Close Obsidian and Add Them" whenever that yes
    /// closes Obsidian, "Add Them" otherwise (#995, D21).
    var addButtonTitle: String {
        if courseIsOpen {
            return ObsidianClosingWording.offerAddClosingObsidian
        }
        return ObsidianFigureAddOnsWording.offerAdd
    }

    var id: String {
        return course.code + "|" + folder.path
    }
}

/// What one press of a section window's Open in Obsidian came to, for the
/// assistant's `open_in_obsidian` (#610), which has to SAY what happened.
///
/// The page in `.opened` is the answer read ONCE, at the press — the same
/// answer that chose what Obsidian was handed — so the reply can never name a
/// page other than the one that opened (a second read of the web view could).
enum OpenInObsidianPress: Equatable {

    /// Obsidian was handed the page the preview showed, or the section as
    /// before, and why.
    case opened(PreviewedPageSource.Answer)

    /// A question is up in the section window (the locked-pages note, the
    /// add-ons offer or the reopen question); Obsidian opens once it is
    /// answered.
    case waitingForAnAnswer

    /// An earlier press is still looking the course over; this one did
    /// nothing, as a second click on the button does.
    case alreadyOpening

    /// No window answered the press — the default for a window that does
    /// not register one.
    case noWindow

    /// The press went ahead but Obsidian was never handed anything — the
    /// add-ons scan, the add-ons pass or the open itself failed (#698,
    /// Windows' `DidNotOpen` from #690).
    case didNotOpen
}

/// What came of handing Obsidian something to open (#721).
enum ObsidianHandOver: Equatable, Sendable {

    /// The link was handed over and the Mac took it.
    case handedOver

    /// Nothing was handed over: Obsidian is running and has never seen the
    /// course, so it would have to close first (#995). The route asks.
    case mustCloseFirst

    /// Nothing was handed over: Obsidian is not running, and the course could
    /// not be added to its list, so a link would only show Obsidian's own
    /// error (#1008). The route tries again, then tells the teacher.
    case notAdded

    /// The Mac refused the link, so nothing opened. The button stays quiet,
    /// as it always has; the assistant says so (`OpenInObsidianPress.didNotOpen`).
    case refused
}

/// What the route did with one press, for its two callers (#610).
struct OpenInObsidianPressed {

    // MARK: - Stored properties

    /// What came of handing Obsidian the course now; nil when nothing was
    /// tried yet (a question is up first, or the scan decides).
    let handOver: ObsidianHandOver?

    /// The press went ahead (and left its trail line); false only for a
    /// second press while the add-ons scan of the first is running.
    let wentAhead: Bool

    /// The add-ons scan, when it started: it decides once it is back, and
    /// answers as `handOver` does.
    let scanWork: Task<ObsidianHandOver?, Never>?

    /// The page on screen at the press, or why the section opens; nil for a
    /// course press.
    let answer: PreviewedPageSource.Answer?

    // MARK: - Computed properties

    /// Obsidian was handed something now.
    var opened: Bool {
        return handOver == .handedOver
    }
}

/// Everything Open in Obsidian asks of the world outside the app — Obsidian
/// itself, its registry, the disk — in one replaceable place, so a test can
/// drive the route without ever reaching the teacher's Obsidian (#495).
/// The defaults are the real thing.
struct ObsidianOpening {

    // MARK: - Stored properties

    /// Whether anything answers `obsidian://`.
    var isInstalled: @MainActor () -> Bool = {
        return FolderActions.obsidianIsInstalled
    }

    /// Whether Obsidian is running at all — hidden, minimised, full-screen
    /// or on another Space included.
    var isRunning: @MainActor () -> Bool = {
        return FolderActions.obsidianIsRunning
    }

    /// Obsidian's registry, as it is on disk now: nil ONLY when there is no
    /// such file, which `ObsidianFigureAddOnsOffer.courseOpenState` reads as
    /// no vault open (#742). A file that is there but cannot be read gives
    /// empty data, which reads as "cannot tell".
    var registryData: @MainActor () -> Data? = {
        return ObsidianOpening.readRegistry(at: FolderActions.obsidianRegistryFileURL)
    }

    /// Opens a folder in Obsidian — registering the course first when
    /// Obsidian has never seen it and is not running.
    var open: @MainActor (_ folder: URL, _ vault: URL) -> ObsidianHandOver = { folder, vault in
        return FolderActions.openInObsidian(revealing: folder, vaultURL: vault)
    }

    /// Opens one page in Obsidian (#518) — the page's own door, since the
    /// folder door looks for `<page>/index.md` and opens the vault instead.
    var openPage: @MainActor (_ page: URL, _ vault: URL) -> ObsidianHandOver = { page, vault in
        return FolderActions.openPageInObsidian(page, vaultURL: vault)
    }

    /// The address below its root of the page a section's preview is
    /// showing right now, or nil when none is (#518) — asked of the section
    /// window itself, which owns the web view.
    var previewedAddress: @MainActor (_ workingFolderPath: String?, _ courseCode: String, _ sectionNumber: Int) -> String? = { workingFolderPath, courseCode, sectionNumber in
        guard let workingFolderPath else {
            return nil
        }
        let controller: SectionWindowControllers.Controller? = SectionWindowControllers.shared.controller(
            folderPath: workingFolderPath, courseCode: courseCode, sectionNumber: sectionNumber
        )
        return controller?.previewedPage()
    }

    /// Quits Obsidian and waits for it to be gone.
    var quitAndWait: @MainActor () async -> Void = {
        await FolderActions.quitObsidianAndWait()
    }

    /// Asks Obsidian to quit, and returns at once (#1008). Called only from
    /// the answer "Close Obsidian and Open" (#995), never on a press.
    var askToQuit: @MainActor () -> Void = {
        FolderActions.askObsidianToQuit()
    }

    /// Returns once Obsidian has closed, however long that takes.
    var untilClosed: @MainActor () async -> Void = {
        await FolderActions.waitUntilObsidianHasClosed()
    }

    /// Adds the course to Obsidian's list, only ever while Obsidian is
    /// closed; throws when it could not be added.
    var register: @MainActor (_ vault: URL) throws -> Void = { vault in
        try FolderActions.registerWithDefaults(vaultURL: vault)
    }

    /// The time Obsidian has to close before the waiting sheet comes up.
    var beforeTheWaitingSheet: @MainActor () async -> Void = {
        try? await Task.sleep(for: .seconds(ObsidianWaitingWording.secondsBeforeTheSheet))
    }

    /// How long after Cancel the wait goes on behind the sheet: a real limit,
    /// after which Obsidian's closing is the teacher's own (ruling 157).
    var afterCancel: @MainActor (_ seconds: Double) async -> Void = { seconds in
        try? await Task.sleep(for: .seconds(seconds))
    }

    /// The pause before adding the course is tried again.
    var betweenTries: @MainActor () async -> Void = {
        try? await Task.sleep(for: .seconds(ObsidianWaitingWording.secondsBetweenTries))
    }

    /// Opens these vaults again, in order.
    var reopen: @MainActor (_ vaultPaths: [String]) -> Void = { vaultPaths in
        FolderActions.reopenVaults(vaultPaths)
    }

    /// Which add-ons a course needs and which a pass would add — off the
    /// main actor.
    var scan: @Sendable (_ coursePath: String) async -> (needed: [ObsidianFigureAddOn], wouldAdd: [ObsidianFigureAddOn]) = { coursePath in
        return await ObsidianFigureAddOns.scan(courseAt: coursePath)
    }

    /// Where the app carries the add-ons, and the course defaults.
    var carriedFolder: URL? = Bundle.main.resourceURL?.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName)
    var defaultsFolder: URL? = Bundle.main.resourceURL?.appendingPathComponent("support/obsidian_defaults/.obsidian")

    /// The answer's home; nil is `AppSettings.shared`.
    var settings: AppSettings?

    // MARK: - Functions

    /// Obsidian's registry at `registryURL`: nil only when there is no such
    /// file, and empty data when the file is there but cannot be read, so
    /// that the second reads as "cannot tell" rather than as no list (#742).
    nonisolated static func readRegistry(at registryURL: URL) -> Data? {
        if !FileManager.default.fileExists(atPath: registryURL.path) {
            return nil
        }
        if let contents = try? Data(contentsOf: registryURL) {
            return contents
        }
        return Data()
    }
}

extension WorkspaceModel {

    // MARK: - Functions

    /// Open in Obsidian — the ONE function every route calls: the section
    /// window's toolbar button, Course Settings' toolbar button, a row's
    /// context menu, Course ▸ / Section ▸ Open in Obsidian (#457), and the
    /// in-app assistant's `open_in_obsidian` (#610), which presses the section
    /// window's own through `openInObsidianAndWait` below.
    ///
    /// `atThePreviewedPage` is true for a SECTION's press — the section
    /// window's button, Section ▸ Open in Obsidian and a section row's menu
    /// (#518, ruling 3): while that section's preview shows a page, the file
    /// behind it opens instead of the section's front page
    /// (`PreviewedPageSource`), and the press leaves a trail line either way
    /// (ruling 5). Course presses leave it false and open what they always
    /// did.
    ///
    /// On a course kept for reference it locks the pages again first (a
    /// folder back from another Mac or a backup is not locked until somebody
    /// asks) and, the first time, asks for the calm note BEFORE Obsidian
    /// opens rather than after the teacher has typed. Until the HIG sweep the
    /// toolbar called `FolderActions.openInObsidian` directly and skipped
    /// both — one command, two behaviours (deferred from batch A). A
    /// reference course is never scanned and never offered add-ons (#255's
    /// line, #495).
    ///
    /// Any other course may need Obsidian's add-ons for diagrams and graphs
    /// (#495): unless the answer is no (or Not Now this run, or there is no
    /// Obsidian), the course is scanned off the main actor and
    /// `ObsidianFigureAddOnsOffer.decision` says whether to ask, add them,
    /// ask to reopen Obsidian, or just open — all BEFORE Obsidian opens, so
    /// in the common case Obsidian reads them on its first load and nothing
    /// is reopened.
    ///
    /// Returns whether Obsidian was opened now; `false` means the Mac refused
    /// to open it (#721), a question is
    /// waiting (`lockedPagesNoteRequest`, `obsidianAddOnsOfferRequest`,
    /// `obsidianReopenRequest`, `obsidianClosingRequest`) or the scan is still running — a second
    /// click then does nothing (plan review N7). `lockAgain` is replaced
    /// only by a test, whose temporary course must stay deletable.
    @discardableResult
    func openInObsidian(
        course: Course,
        sectionNumber: Int?,
        atThePreviewedPage: Bool = false,
        lockAgain: @MainActor (Course) -> Void = ReferenceLock.ensureLockedInBackground
    ) -> Bool {
        let pressed: OpenInObsidianPressed = pressOpenInObsidian(
            course: course, sectionNumber: sectionNumber,
            atThePreviewedPage: atThePreviewedPage, lockAgain: lockAgain
        )
        return pressed.opened
    }

    /// A SECTION's press of Open in Obsidian, for the assistant (#610): the
    /// same route the button takes (`openInObsidian` above, with
    /// `atThePreviewedPage`), and then — because the assistant has to say
    /// what happened — waits for the add-ons scan when one started, and
    /// reports what the press came to.
    ///
    /// Called by the section window's controller on the WINDOW's own model:
    /// the questions this route can ask are presented only by the window
    /// that owns the model, so a press on any other model would set a
    /// request nobody shows.
    func openInObsidianAndWait(
        course: Course,
        sectionNumber: Int,
        lockAgain: @MainActor (Course) -> Void = ReferenceLock.ensureLockedInBackground
    ) async -> OpenInObsidianPress {
        let pressed: OpenInObsidianPressed = pressOpenInObsidian(
            course: course, sectionNumber: sectionNumber,
            atThePreviewedPage: true, lockAgain: lockAgain
        )
        guard pressed.wentAhead, let answer = pressed.answer else {
            return .alreadyOpening
        }
        if pressed.opened {
            return .opened(answer)
        }
        var handOver: ObsidianHandOver? = pressed.handOver
        if let scanWork = pressed.scanWork {
            handOver = await scanWork.value
        }
        if handOver == .notAdded, let adding = obsidianAddingWork {
            // Being tried again (#1008): what comes of that is the answer.
            handOver = await adding.value
        }
        if handOver == .refused || handOver == .notAdded {
            return .didNotOpen
        }
        if lockedPagesNoteRequest != nil || obsidianAddOnsOfferRequest != nil || obsidianReopenRequest != nil || obsidianClosingRequest != nil {
            return .waitingForAnAnswer
        }
        return .opened(answer)
    }

    /// A click on a code on a section's Coverage tab (#793): the
    /// expectation's page, which `CoverageItem.resolve` has already checked
    /// is a page inside the course folder, opened through the SAME route as
    /// Open in Obsidian, so the reference course's note, the add-ons offer
    /// and registering a course Obsidian has never seen all come along
    /// unchanged. `trailWords` is the click's line ("page opened in
    /// Obsidian"), written once the press goes ahead, as every press's is.
    @discardableResult
    func openExpectationInObsidian(
        course: Course,
        sectionNumber: Int,
        page: URL,
        trailWords: String,
        lockAgain: @MainActor (Course) -> Void = ReferenceLock.ensureLockedInBackground
    ) -> OpenInObsidianPressed {
        return pressOpenInObsidian(
            course: course, sectionNumber: sectionNumber,
            atThePreviewedPage: false, lockAgain: lockAgain,
            chosen: (page: page, trailWords: trailWords)
        )
    }

    /// The route itself, shared by every caller above: what it did, and the
    /// answer read at the press. `chosen` is a page a caller has already
    /// decided on (a Coverage tab click), with its trail line; nil for every
    /// other press, which opens what it always did.
    private func pressOpenInObsidian(
        course: Course,
        sectionNumber: Int?,
        atThePreviewedPage: Bool,
        lockAgain: @MainActor (Course) -> Void,
        chosen: (page: URL, trailWords: String)? = nil
    ) -> OpenInObsidianPressed {
        let folder: URL = FolderActions.obsidianFolder(for: course, sectionNumber: sectionNumber)
        // Read at the press (the page on screen now), but written to the
        // trail only once the press goes ahead: a second press while the
        // add-ons scan runs does nothing, so it says nothing.
        var answer: PreviewedPageSource.Answer? = nil
        if atThePreviewedPage, let sectionNumber {
            answer = previewedPageAnswer(course: course, sectionNumber: sectionNumber)
        }
        var pageChosen: URL? = WorkspaceModel.pageToOpen(answer)
        if let chosen {
            pageChosen = chosen.page
        }
        let page: URL? = pageChosen
        let noteThePress: () -> Void = {
            if let chosen, let sectionNumber {
                ActivityTrail.note(.pageOpenedInObsidian, chosen.trailWords, course: course.code, section: sectionNumber)
                return
            }
            self.notePreviewedPress(answer, course: course, sectionNumber: sectionNumber)
        }
        if course.isKeptForReference {
            noteThePress()
            lockAgain(course)
            if !LockedPagesNote.hasBeenShown(courseCode: course.code) {
                lockedPagesNoteRequest = LockedPagesNoteRequest(course: course, folder: folder, page: page)
                return OpenInObsidianPressed(handOver: nil, wentAhead: true, scanWork: nil, answer: answer)
            }
            // Not opened when the closing question is waiting instead (#995).
            let handOver: ObsidianHandOver = openObsidian(folder, page: page, course: course)
            return OpenInObsidianPressed(handOver: handOver, wentAhead: true, scanWork: nil, answer: answer)
        }
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        if !ObsidianFigureAddOnsOffer.scans(
            reference: false,
            obsidianInstalled: obsidianOpening.isInstalled(),
            answer: settings.obsidianFigureAddOns,
            suppressedThisRun: ObsidianFigureAddOnsThisRun.suppressed
        ) {
            noteThePress()
            // Not opened when the closing question is waiting instead (#995).
            let handOver: ObsidianHandOver = openObsidian(folder, page: page, course: course)
            return OpenInObsidianPressed(handOver: handOver, wentAhead: true, scanWork: nil, answer: answer)
        }
        let coursePath: String = course.directoryURL.path
        if ObsidianFigureAddOnsThisRun.beingOpened.contains(coursePath) {
            return OpenInObsidianPressed(handOver: nil, wentAhead: false, scanWork: nil, answer: answer)
        }
        noteThePress()
        ObsidianFigureAddOnsThisRun.beingOpened.insert(coursePath)
        let scan = obsidianOpening.scan
        let scanWork: Task<ObsidianHandOver?, Never> = Task { @MainActor in
            let scanned: (needed: [ObsidianFigureAddOn], wouldAdd: [ObsidianFigureAddOn]) = await scan(coursePath)
            let handOver: ObsidianHandOver? = await self.openInObsidian(course: course, folder: folder, page: page, needed: scanned.needed, wouldAdd: scanned.wouldAdd)
            ObsidianFigureAddOnsThisRun.beingOpened.remove(coursePath)
            return handOver
        }
        obsidianAddOnsWork = Task { @MainActor in
            _ = await scanWork.value
        }
        return OpenInObsidianPressed(handOver: nil, wentAhead: true, scanWork: scanWork, answer: answer)
    }

    /// The note was answered "Open in Obsidian": remember it was shown, and
    /// open the folder it was asked for.
    func openInObsidianAfterTheNote(_ request: LockedPagesNoteRequest) {
        LockedPagesNote.remember(courseCode: request.course.code)
        lockedPagesNoteRequest = nil
        openObsidian(request.folder, page: request.page, course: request.course)
    }

    /// The offer was answered (#495). Obsidian opens after every answer.
    func answerObsidianAddOnsOffer(_ request: ObsidianAddOnsRequest, _ answered: ObsidianFigureAddOnsTrail.Answered) async {
        obsidianAddOnsOfferRequest = nil
        ActivityTrail.note(.obsidianAddOnsOffered, ObsidianFigureAddOnsTrail.offered(course: request.course.code, answered: answered))
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        switch answered {
        case .addThem:
            // Shown at once and held: the choice rides in the Add Figure
            // Add-Ons step this press starts, so one press is one Undo, and
            // is a step of its own if nothing is added after all (#899
            // U4d-7b, released at every end of the press).
            settings.holdTheFigureAddOnsChoice(.yes)
            // The offer was shown with "Close Obsidian and Add Them": that
            // answer closes Obsidian.
            if request.courseIsOpen {
                await reopenObsidianWithAddOns(request)
                settings.releaseTheFigureAddOnsChoice()
                return
            }
            // Asked again NOW: the teacher may have opened the course in
            // Obsidian while the question was up (fixes review N2). The
            // button they pressed said "Add Them", not that Obsidian would
            // close, so the reopen question asks first (#995).
            if courseIsOpenInObsidian(request.course.directoryURL.path) {
                obsidianReopenRequest = request
                return
            }
            await addObsidianAddOns(toCourse: request.course, request.needed, trigger: .openInObsidian)
            settings.releaseTheFigureAddOnsChoice()
        case .notNow:
            ObsidianFigureAddOnsThisRun.suppressed = true
        case .notNowDontAskAgain:
            settings.obsidianFigureAddOns = .no
        }
        openObsidian(request.folder, page: request.page, course: request.course)
    }

    /// "Close Obsidian to open {course}?" was answered (#995). Close Obsidian
    /// and Open closes it, adds the course to its list and opens what was
    /// asked for; Cancel opens nothing and closes nothing.
    ///
    /// Asked again at the answer: if Obsidian has quit meanwhile, or now
    /// knows the course, it simply opens, and nothing is closed.
    ///
    /// Then Plantoir waits for Obsidian to close, on the Mac's own notice
    /// that it has (#1008, Russell's rulings 127 and 132; `afterClosing` in
    /// the contract). If it takes a while, "Waiting for Obsidian to close"
    /// comes up, and goes by itself. Nothing is written while Obsidian runs,
    /// and it is never forced. Cancel leaves the course unopened, and if
    /// Obsidian closes within a minute, what it had open opens again.
    func answerObsidianClosing(_ request: ObsidianClosingRequest, closeObsidian: Bool) async {
        obsidianClosingRequest = nil
        let code: String = request.course.code
        if !closeObsidian {
            ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(.cancelled, course: code))
            return
        }
        let target: URL = WorkspaceModel.obsidianTarget(request.folder, page: request.page, course: request.course)
        if !mustCloseObsidian(toOpen: target) {
            openObsidian(request.folder, page: request.page, course: request.course, lineOnceOpened: .notNeeded)
            return
        }
        ObsidianWait.forgetTheCancelledOne()
        let wait: ObsidianWait = ObsidianWait(vaultsToOpenAgain: vaultsOpenInObsidian())
        // One wait in a window: a second press, before the first one's sheet
        // came up, takes its place and opens what was asked for last.
        obsidianWait?.end()
        obsidianWaitingRequest = nil
        obsidianWait = wait
        obsidianOpening.askToQuit()
        wait.showTheSheet(after: obsidianOpening.beforeTheWaitingSheet) {
            self.obsidianWaitingRequest = request
        }
        await wait.untilClosed(obsidianOpening.untilClosed)
        switch wait.state {
        case .over:
            return
        case .cancelled:
            let opensAgain: Bool = wait.opensAgain
            wait.end()
            if opensAgain {
                ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(.openedAgainAfterCancel, course: code))
                openAgainInObsidian(wait.vaultsToOpenAgain)
            }
        case .waiting:
            wait.end()
            obsidianWaitingRequest = nil
            await addToObsidianAndOpen(request, vaultsToOpenAgain: wait.vaultsToOpenAgain, lineOnceOpened: .opened)
        }
    }

    /// Cancel on "Waiting for Obsidian to close" (#1008): the course does
    /// not open. Obsidian has been asked to quit and still may, so the wait
    /// goes on behind the sheet for a minute, to open again what it had open
    /// if it does (ruling 157).
    func cancelWaitingForObsidian() {
        guard let request = obsidianWaitingRequest, let wait = obsidianWait else {
            return
        }
        obsidianWaitingRequest = nil
        if wait.state != .waiting {
            return
        }
        let afterCancel: @MainActor (Double) async -> Void = obsidianOpening.afterCancel
        wait.cancel(limit: {
            await afterCancel(ObsidianWaitingWording.secondsReopenedAfterCancel)
        })
        ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(.didNotClose, course: request.course.code))
    }

    /// "Could not open {course} in Obsidian" was answered (#1008). Try Again
    /// does all of it again; if Obsidian has been opened meanwhile, it is
    /// not closed without asking. Cancel opens again what Obsidian had open,
    /// as the closing question said it would.
    func answerObsidianNotAdded(_ request: ObsidianNotAddedRequest, tryAgain: Bool) async {
        obsidianNotAddedRequest = nil
        if !tryAgain {
            openAgainInObsidian(request.vaultsToOpenAgain)
            return
        }
        if obsidianOpening.isRunning() {
            openObsidian(request.opening.folder, page: request.opening.page, course: request.opening.course)
            return
        }
        await addToObsidianAndOpen(
            request.opening, vaultsToOpenAgain: request.vaultsToOpenAgain, lineOnceOpened: request.lineOnceOpened
        )
    }

    /// Course Settings' How I Teach row (#329): the page, through the same
    /// question as every other open (#995), but without the add-ons scan or
    /// the reference course's note, which that row never had.
    func openHowITeachPageInObsidian(_ page: URL, course: Course) {
        openObsidian(course.directoryURL, page: page, course: course)
    }

    /// The reopen question was answered (#495): Reopen closes Obsidian, adds
    /// the add-ons while it is closed and opens it again; Later opens it as
    /// it is and asks no more about this course until Plantoir next starts.
    func answerObsidianReopen(_ request: ObsidianAddOnsRequest, reopen: Bool) async {
        obsidianReopenRequest = nil
        // A choice "Add Them" held while this question was up is a step of
        // its own if no add-ons step carried it (#899 U4d-7b).
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        if reopen {
            await reopenObsidianWithAddOns(request)
            settings.releaseTheFigureAddOnsChoice()
            return
        }
        settings.releaseTheFigureAddOnsChoice()
        ObsidianFigureAddOnsThisRun.reopenDeclined.insert(request.course.directoryURL.path)
        ActivityTrail.note(.obsidianReopenedForAddOns, ObsidianFigureAddOnsTrail.reopenDeclined(course: request.course.code))
        openObsidian(request.folder, page: request.page, course: request.course)
    }

    /// A section's preview has just shown a fresh build (#495's second
    /// trigger): with the answer yes, add what the course needs, silently —
    /// unless the course is open in Obsidian, which is never written into
    /// (plan review S3); the next Open in Obsidian asks to reopen instead.
    /// This covers teachers who start Obsidian from the Dock.
    func addObsidianAddOnsAfterAPreview(course: Course) {
        if course.isKeptForReference {
            return
        }
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        if settings.obsidianFigureAddOns != .yes {
            return
        }
        if !obsidianOpening.isInstalled() {
            return
        }
        let coursePath: String = course.directoryURL.path
        let scan = obsidianOpening.scan
        obsidianAddOnsWork = Task { @MainActor in
            let scanned: (needed: [ObsidianFigureAddOn], wouldAdd: [ObsidianFigureAddOn]) = await scan(coursePath)
            let decision: ObsidianFigureAddOnsOffer.PreviewDecision = ObsidianFigureAddOnsOffer.afterAPreview(
                reference: course.isKeptForReference,
                obsidianInstalled: true,
                answer: settings.obsidianFigureAddOns,
                wouldAdd: !scanned.wouldAdd.isEmpty,
                vaultIsTheCourse: ObsidianFigureAddOnsOffer.vaultIsTheCourse(
                    targetPath: coursePath, coursePath: coursePath, registryData: self.obsidianOpening.registryData()
                ),
                courseOpenInObsidian: self.courseIsOpenInObsidian(coursePath)
            )
            if decision == .install {
                await self.addObsidianAddOns(toCourse: course, scanned.needed, trigger: .afterAPreview)
            }
        }
    }

    // MARK: - Private helpers

    /// Obsidian is closed (#1008): adds the course to its list, trying
    /// again a few times by itself when another program has hold of the
    /// list, then opens again what Obsidian had open and opens the course.
    /// Only when it keeps failing is the teacher told. `triesAlreadyMade`
    /// counts the open that found it could not be added; `lineOnceOpened` is
    /// the trail line once it opens, nil when no question led here.
    @discardableResult
    private func addToObsidianAndOpen(
        _ request: ObsidianClosingRequest,
        vaultsToOpenAgain: [String],
        triesAlreadyMade: Int = 0,
        lineOnceOpened: ObsidianClosingTrail.Outcome?
    ) async -> ObsidianHandOver {
        let code: String = request.course.code
        var added: Bool = false
        var triesMade: Int = triesAlreadyMade
        while !added && triesMade < ObsidianWaitingWording.tries {
            if triesMade > 0 {
                await obsidianOpening.betweenTries()
                // Opened meanwhile: it holds its list in memory again, so
                // it is asked about like any running Obsidian.
                if obsidianOpening.isRunning() {
                    return openObsidian(
                        request.folder, page: request.page, course: request.course, lineOnceOpened: lineOnceOpened
                    )
                }
            }
            triesMade += 1
            do {
                try obsidianOpening.register(request.course.directoryURL)
                added = true
            } catch {
                added = false
            }
        }
        if !added {
            ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(.notAdded, course: code))
            obsidianNotAddedRequest = ObsidianNotAddedRequest(
                opening: request, vaultsToOpenAgain: vaultsToOpenAgain, lineOnceOpened: lineOnceOpened ?? .notNeeded
            )
            return .notAdded
        }
        openAgainInObsidian(vaultsToOpenAgain)
        let handOver: ObsidianHandOver = handToObsidian(request.folder, page: request.page, course: request.course)
        if handOver == .mustCloseFirst || handOver == .notAdded {
            // Added, and yet not in the list Obsidian now has.
            ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(.notAdded, course: code))
            obsidianNotAddedRequest = ObsidianNotAddedRequest(
                opening: request, vaultsToOpenAgain: [], lineOnceOpened: lineOnceOpened ?? .notNeeded
            )
            return .notAdded
        }
        if let lineOnceOpened {
            ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(lineOnceOpened, course: code))
        }
        return handOver
    }

    /// Opens again what Obsidian had open, when it had anything.
    private func openAgainInObsidian(_ vaultPaths: [String]) {
        if !vaultPaths.isEmpty {
            obsidianOpening.reopen(vaultPaths)
        }
    }

    /// Every open in the route comes here (#995, D21): when handing Obsidian
    /// the file means closing a running Obsidian first — a course it has
    /// never seen — nothing is opened or closed, and the question
    /// "Close Obsidian to open {course}?" waits instead
    /// (`obsidianClosingRequest`). Plantoir never closes Obsidian unasked.
    ///
    /// Obsidian starting between this check and the open is caught too: the
    /// open then hands nothing over and answers `.mustCloseFirst`, and the question is
    /// asked instead of the press doing nothing.
    ///
    /// `.notAdded`: Obsidian is not running and its list did not take the
    /// course (#1008). `obsidianAddingWork` is then trying again, and shows
    /// "Could not open {course} in Obsidian" if it keeps failing.
    /// `lineOnceOpened` is the trail line of an answer that led here.
    @discardableResult
    private func openObsidian(
        _ folder: URL,
        page: URL?,
        course: Course,
        lineOnceOpened: ObsidianClosingTrail.Outcome? = nil
    ) -> ObsidianHandOver {
        let request: ObsidianClosingRequest = ObsidianClosingRequest(course: course, folder: folder, page: page)
        let target: URL = WorkspaceModel.obsidianTarget(folder, page: page, course: course)
        if mustCloseObsidian(toOpen: target) {
            obsidianClosingRequest = request
            return .mustCloseFirst
        }
        let handOver: ObsidianHandOver = handToObsidian(folder, page: page, course: course)
        switch handOver {
        case .mustCloseFirst:
            obsidianClosingRequest = request
        case .notAdded:
            obsidianAddingWork = Task { @MainActor in
                return await self.addToObsidianAndOpen(
                    request, vaultsToOpenAgain: [], triesAlreadyMade: 1, lineOnceOpened: lineOnceOpened
                )
            }
        case .handedOver, .refused:
            if let lineOnceOpened {
                ActivityTrail.note(.obsidianClosingAsked, ObsidianClosingTrail.line(lineOnceOpened, course: course.code))
            }
        }
        return handOver
    }

    /// The file Obsidian is handed: the page, or the folder's own page.
    private static func obsidianTarget(_ folder: URL, page: URL?, course: Course) -> URL {
        if let page {
            return FolderActions.pageTarget(page, vaultURL: course.directoryURL)
        }
        return FolderActions.obsidianTarget(forFolder: folder, vaultURL: course.directoryURL)
    }

    /// `ObsidianClosingRule.mustAsk`, read now.
    private func mustCloseObsidian(toOpen target: URL) -> Bool {
        return ObsidianClosingRule.mustAsk(
            targetPath: target.path,
            obsidianRunning: obsidianOpening.isRunning(),
            registryData: obsidianOpening.registryData()
        )
    }

    /// The one place Open in Obsidian hands Obsidian something: the page the
    /// section's preview was showing when there is one (#518), the folder
    /// (its front page, or the course) otherwise.
    /// `.mustCloseFirst`: nothing was handed over, because Obsidian would have
    /// to close. `.refused`: the Mac did not take the link (#721).
    @discardableResult
    private func handToObsidian(_ folder: URL, page: URL?, course: Course) -> ObsidianHandOver {
        if let page {
            return obsidianOpening.openPage(page, course.directoryURL)
        }
        return obsidianOpening.open(folder, course.directoryURL)
    }

    /// A section's press (#518): the file behind the page its preview is
    /// showing, or why the section opens as before. Writes nothing; the
    /// trail line is `notePreviewedPress`'s, once the press goes ahead.
    private func previewedPageAnswer(course: Course, sectionNumber: Int) -> PreviewedPageSource.Answer {
        let address: String? = obsidianOpening.previewedAddress(workspaceURL?.path, course.code, sectionNumber)
        var listData: Data? = nil
        if address != nil {
            listData = try? Data(contentsOf: PreviewedPageSource.listURL(
                courseFolder: course.directoryURL, sectionNumber: sectionNumber
            ))
        }
        return PreviewedPageSource.resolve(
            address: address, listData: listData, courseFolder: course.directoryURL
        )
    }

    /// The file a section's press opens, or nil for the section as before
    /// (and for every course press, which has no answer).
    private static func pageToOpen(_ answer: PreviewedPageSource.Answer?) -> URL? {
        guard let answer else {
            return nil
        }
        if case .page(let file, _, _) = answer {
            return file
        }
        return nil
    }

    /// The trail line for a section's press that goes ahead — the page, or
    /// why the section opened instead (ruling 5). A course press has no
    /// answer and writes nothing.
    private func notePreviewedPress(_ answer: PreviewedPageSource.Answer?, course: Course, sectionNumber: Int?) {
        guard let answer, let sectionNumber else {
            return
        }
        ActivityTrail.note(
            .pageOpenedInObsidian, PreviewedPageSource.trailWords(answer),
            course: course.code, section: sectionNumber
        )
    }

    /// What Open in Obsidian does once the scan is back.
    private func openInObsidian(course: Course, folder: URL, page: URL?, needed: [ObsidianFigureAddOn], wouldAdd: [ObsidianFigureAddOn]) async -> ObsidianHandOver? {
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        let coursePath: String = course.directoryURL.path
        // The file Obsidian is handed, which decides which vault opens it.
        var target: URL = FolderActions.obsidianTarget(forFolder: folder, vaultURL: course.directoryURL)
        if let page {
            target = FolderActions.pageTarget(page, vaultURL: course.directoryURL)
        }
        let openState: ObsidianFigureAddOnsOffer.CourseOpenState = courseOpenStateInObsidian(coursePath)
        let situation: ObsidianFigureAddOnsOffer.Situation = ObsidianFigureAddOnsOffer.Situation(
            reference: course.isKeptForReference,
            obsidianInstalled: true,
            answer: settings.obsidianFigureAddOns,
            suppressedThisRun: ObsidianFigureAddOnsThisRun.suppressed,
            wouldAdd: !wouldAdd.isEmpty,
            vaultIsTheCourse: ObsidianFigureAddOnsOffer.vaultIsTheCourse(
                targetPath: target.path, coursePath: coursePath, registryData: obsidianOpening.registryData()
            ),
            courseOpenInObsidian: openState != .closed,
            reopenDeclinedThisRun: ObsidianFigureAddOnsThisRun.reopenDeclined.contains(coursePath)
        )
        switch ObsidianFigureAddOnsOffer.decision(situation) {
        case .justOpen:
            return openObsidian(folder, page: page, course: course)
        case .notTheVault:
            let line: String = ObsidianFigureAddOnsTrail.notTheVault(course: course.code)
            if !ObsidianFigureAddOnsThisRun.linesWritten.contains(line) {
                ObsidianFigureAddOnsThisRun.linesWritten.insert(line)
                ActivityTrail.note(.obsidianAddOnsOffered, line)
            }
            return openObsidian(folder, page: page, course: course)
        case .offer, .offerWhileOpen:
            obsidianAddOnsOfferRequest = ObsidianAddOnsRequest(course: course, folder: folder, needed: needed, openState: openState, page: page)
            return nil
        case .installThenOpen:
            await addObsidianAddOns(toCourse: course, needed, trigger: .openInObsidian)
            return openObsidian(folder, page: page, course: course)
        case .askReopen:
            obsidianReopenRequest = ObsidianAddOnsRequest(course: course, folder: folder, needed: needed, openState: openState, page: page)
            return nil
        }
    }

    /// Closes Obsidian, adds the add-ons while it is closed, and opens every
    /// vault that was open again, this course last — the registration path's
    /// own quit-and-reopen (`FolderActions.open`). If Obsidian does not close
    /// (a question of its own on screen), nothing is written.
    private func reopenObsidianWithAddOns(_ request: ObsidianAddOnsRequest) async {
        let wereOpen: [String] = vaultsOpenInObsidian()
        await obsidianOpening.quitAndWait()
        // Write only once Obsidian is GONE — not merely without a window on
        // screen (#495 implementation review B1).
        if obsidianOpening.isRunning() {
            ActivityTrail.note(.obsidianReopenedForAddOns, ObsidianFigureAddOnsTrail.didNotClose(course: request.course.code))
            openObsidian(request.folder, page: request.page, course: request.course)
            return
        }
        await addObsidianAddOns(toCourse: request.course, request.needed, trigger: .afterReopening)
        ActivityTrail.note(.obsidianReopenedForAddOns, ObsidianFigureAddOnsTrail.reopened(course: request.course.code))
        obsidianOpening.reopen(wereOpen)
        openObsidian(request.folder, page: request.page, course: request.course)
    }

    /// The vaults #495 treats as open: Obsidian is running and its registry
    /// marks them open. Windows are NOT counted (implementation review B1,
    /// measured: Russell's hidden Obsidian had 16 vault windows and 0 on
    /// screen, so `FolderActions.openVaultPathsNow` — which needs a window on
    /// screen, for the rename feature's sake — read every course as closed).
    /// Over-reporting is the safe direction here: the preview pass waits and
    /// Open in Obsidian asks to reopen.
    private func vaultsOpenInObsidian() -> [String] {
        return ObsidianFigureAddOnsOffer.vaultsOpen(
            obsidianRunning: obsidianOpening.isRunning(),
            registryData: obsidianOpening.registryData()
        )
    }

    /// Whether this course counts as open in Obsidian right now
    /// (`ObsidianFigureAddOnsOffer.courseIsOpen`): open, or cannot tell.
    private func courseIsOpenInObsidian(_ coursePath: String) -> Bool {
        return courseOpenStateInObsidian(coursePath) != .closed
    }

    /// Whether this course is open in Obsidian right now, as far as Plantoir
    /// can tell (`ObsidianFigureAddOnsOffer.courseOpenState`, #742): the
    /// offer's words follow it, and what the app does follows `courseIsOpen`.
    private func courseOpenStateInObsidian(_ coursePath: String) -> ObsidianFigureAddOnsOffer.CourseOpenState {
        return ObsidianFigureAddOnsOffer.courseOpenState(
            coursePath: coursePath,
            obsidianRunning: obsidianOpening.isRunning(),
            registryData: obsidianOpening.registryData()
        )
    }

    /// One pass, through the queue, and its trail line.
    private func addObsidianAddOns(toCourse course: Course, _ needed: [ObsidianFigureAddOn], trigger: ObsidianFigureAddOnsTrail.Trigger) async {
        if course.isKeptForReference || needed.isEmpty {
            return
        }
        let settings: AppSettings = obsidianOpening.settings ?? AppSettings.shared
        let results: [ObsidianFigureAddOns.Result] = await ObsidianFigureAddOnsQueue.shared.install(
            needed,
            inCourseAt: course.directoryURL.path,
            carriedFrom: obsidianOpening.carriedFolder,
            defaultsFrom: obsidianOpening.defaultsFolder,
            riding: settings.handOverTheFigureAddOnsChoice()
        )
        ObsidianFigureAddOnsThisRun.notePass(course: course.code, trigger: trigger, results: results)
    }
}

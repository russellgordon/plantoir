import AppKit
import SwiftUI

/// A continuation that is resumed exactly once, whichever way the question
/// ends — the default button, Cancel, Escape, or the sheet going away.
@MainActor
final class LaterClassesAnswerOnce {

    // MARK: - Stored properties

    private var continuation: CheckedContinuation<LaterClassesAnswer, Never>?

    // MARK: - Initializer

    init(_ continuation: CheckedContinuation<LaterClassesAnswer, Never>) {
        self.continuation = continuation
    }

    // MARK: - Functions

    func give(_ answer: LaterClassesAnswer) {
        continuation?.resume(returning: answer)
        continuation = nil
    }
}

/// The section window's half of the Section menu's functions (#457 batch B)
/// and of #475's question at Deploy. In its own file because
/// `SectionDetailView.swift` is long enough already; the state it keeps is
/// declared there (`verbSheet`, `afterTheVerbSheet`).
extension SectionDetailView {

    // MARK: - Computed properties

    /// One of the assistant's functions is running on this section — from
    /// this window, from another window's menu, or in the assistant's own
    /// window. The menu greys them all while it is.
    var verbIsRunningHere: Bool {
        if workspace.sectionVerbsIfMade?.isRunning == true {
            return true
        }
        guard let folder = workspace.workspaceURL else {
            return false
        }
        if SectionMenuActivity.isChanging(folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber) {
            return true
        }
        return AssistActivity.isWorking(folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber)
    }

    /// Something is already on this window that a sheet may not go over.
    var somethingIsUpOnThisWindow: Bool {
        return verbSheet != nil || addressQuestion != nil || linksChecklist != nil || previewAlertIsUp || repairOutcomeIsUp
            || deployRefusal != nil || folderNotOpened != nil
            || anotherProgramsChange != nil || versionsKept != nil || workspace.sheetIsUp
    }

    // MARK: - Running a function

    /// A command asked for from the menu bar or from this section's context
    /// menu, when it is this window's to answer.
    func takeAVerbRequestIfItIsMine() {
        guard let request = workspace.sectionVerbRequest else {
            return
        }
        if request.courseCode.lowercased() != course.code.lowercased() || request.sectionNumber != sectionNumber {
            return
        }
        workspace.sectionVerbRequest = nil
        // Every command goes one way, whichever menu it was chosen in: the
        // buttons' own calls and greying for Preview, Deploy…, Open in
        // Browser and Stop (#850, #899 u7-15), `performVerb` for the rest.
        performSiteMenuItem(request)
    }

    /// Whether `item` may run now — asked again at the click, because the
    /// menu may have been drawn before something started (`MenuRoute`'s
    /// rule), the context menu included, which leaves the functions out by
    /// the same answer (`WorkspaceModel.sectionFunctionsWait`, #1014).
    ///
    /// `afterTheDates` is the one call made as a sheet closes — the class
    /// dates, written down, running the function they were asked for — when
    /// the window may not yet have heard that its sheet has ended
    /// (`sheetIsUp` follows AppKit's own notification), so that one flag is
    /// not asked; everything else is.
    func verbMayRunNow(_ item: SubjectMenuRules.Item, afterTheDates: Bool = false) -> Bool {
        if workspace.sectionIsHeld(course.code, section: sectionNumber) || workspace.folderIsAway {
            return false
        }
        if verbSheet != nil || addressQuestion != nil || linksChecklist != nil || previewAlertIsUp
            || repairOutcomeIsUp || deployRefusal != nil {
            return false
        }
        if workspace.sheetIsUp && !afterTheDates {
            return false
        }
        if item == .rebuildPreview {
            return previewRunner.isRunning && previewButtonIsEnabled
        }
        if course.isKeptForReference {
            return false
        }
        if let folder = workspace.workspaceURL,
           CourseActivity.courseIsBeingDeployedAtThePress(folderPath: folder.path, courseCode: course.code) {
            return false
        }
        return true
    }

    /// Section ▸ Publish Pages… and the rest: what each one opens or does.
    ///
    /// Not while the working folder is away (#1068, ruling 225.5): the window
    /// says so, and Try Again comes back here.
    func performVerb(_ item: SubjectMenuRules.Item, afterTheDates: Bool = false) {
        if !verbMayRunNow(item, afterTheDates: afterTheDates) {
            NSSound.beep()
            return
        }
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: { performVerb(item) }) {
            return
        }
        guard let verbs = workspace.sectionVerbs() else {
            return
        }
        switch item {
        case .publishPages, .hidePages:
            let model: SectionVerbSheetModel = SectionVerbSheetModel.choosingPages(
                publishing: item == .publishPages, course: course, sectionNumber: sectionNumber,
                workspaceURL: workspace.workspaceURL
            )
            // No page to list, from a folder that has just gone, is not a
            // section with none.
            if model.pageRows.isEmpty && workspace.stopsBecauseTheFolderIsAway(goingOnWith: { performVerb(item) }) {
                return
            }
            verbSheet = model
        case .publishClassForADate:
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .publishClass, course: course, sectionNumber: sectionNumber,
                title: AssistWording.menuPublishClassTitle(
                    course: course.displayCode, section: String(sectionNumber), noun: course.configuration.classNoun
                ),
                item: item
            )
            let first: CalendarDay = SectionVerbSheetModel.firstDayOffered(
                course: course, sectionNumber: sectionNumber, today: CalendarDay.today()
            )
            model.day = SectionVerbSheetModel.noon(of: first)
            verbSheet = model
        case .reDateClasses:
            if askForDatesFirst(before: item) {
                return
            }
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .reDateClasses, course: course, sectionNumber: sectionNumber,
                title: AssistWording.menuReDateTitle(
                    course: course.displayCode, section: String(sectionNumber), noun: course.configuration.classNoun
                ),
                item: item, stage: .working
            )
            verbSheet = model
            planTheChoice(model)
        case .makeRoomForClasses:
            if askForDatesFirst(before: item) {
                return
            }
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .makeRoom, course: course, sectionNumber: sectionNumber,
                title: AssistWording.menuMakeRoomTitle(
                    course: course.displayCode, section: String(sectionNumber), noun: course.configuration.classNoun
                ),
                item: item
            )
            model.classRows = SectionVerbSheetModel.classRows(course: course, sectionNumber: sectionNumber)
            if model.classRows.isEmpty && workspace.stopsBecauseTheFolderIsAway(goingOnWith: { performVerb(item) }) {
                return
            }
            model.chosenClass = model.classRows.first?.title ?? ""
            verbSheet = model
        case .addClass:
            // #897: how the class is added, then (for a copy) which class and
            // the plan. Each way is one change, and Undo Last Change takes it
            // away whole.
            if askForDatesFirst(before: item) {
                return
            }
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .addClass, course: course, sectionNumber: sectionNumber,
                title: AssistWording.menuAddClassTitle(
                    course: course.displayCode, section: String(sectionNumber), noun: course.configuration.classNoun
                ),
                item: item
            )
            model.addClassFacts = SectionVerbs.addClassFacts(forSection: sectionNumber, in: course)
            model.way = model.availableWays.first
            model.sourceRows = SectionVerbSheetModel.sourceRows(course: course, sectionNumber: sectionNumber)
            verbSheet = model
        case .rollOverToANewYear:
            // #897 piece B: the dates, the website question where there is a
            // website (nothing chosen), then the plan.
            if askForDatesFirst(before: item) {
                return
            }
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .rollOver, course: course, sectionNumber: sectionNumber,
                title: AssistWording.menuRollOverTitle(course: course.displayCode, section: String(sectionNumber)),
                item: item
            )
            model.rollOver = RollOverFromTheMenu.choice(forSection: sectionNumber, in: course, today: CalendarDay.today())
            verbSheet = model
        case .rebuildPreview:
            runAtOnce(SectionVerbs.rebuildPreview(course: course.code, section: sectionNumber), item: item, verbs: verbs,
                      title: AssistWording.menuRebuildPreviewTitle)
        case .classDates:
            SectionVerbs.noteRan(item, ending: "opened", counts: "", courseCode: course.code, sectionNumber: sectionNumber,
                                 noun: course.configuration.classNoun)
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .classDates, course: course, sectionNumber: sectionNumber, title: "", item: item
            )
            verbSheet = model
        default:
            break
        }
    }

    /// Add Class…, Re-date Classes…, Roll Over… and Make Room for Classes… need the
    /// section's class dates. With none on file, THIS window asks for them
    /// first — its own Class Dates sheet, never the assistant's prompt, which
    /// only the assistant's window shows (#457's plan review, blocker 1) —
    /// and the function runs once they are written down. True when it asked.
    func askForDatesFirst(before item: SubjectMenuRules.Item) -> Bool {
        if !SectionVerbs.hasNoTimetable(forSection: sectionNumber, in: course) {
            return false
        }
        // No dates on file, in a folder that has just gone.
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: { performVerb(item) }) {
            return true
        }
        let noun: ClassNoun = course.configuration.classNoun
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .classDates, course: course, sectionNumber: sectionNumber, title: "", item: .classDates
        )
        switch item {
        case .addClass:
            model.reason = AssistWording.datesForTheNextPage(noun: noun)
        case .reDateClasses, .rollOverToANewYear:
            model.reason = AssistWording.datesToReDate(noun: noun)
        default:
            model.reason = AssistWording.datesToMakeRoom(noun: noun)
        }
        model.afterTheDates = {
            afterTheVerbSheet = {
                performVerb(item, afterTheDates: true)
            }
        }
        verbSheet = model
        return true
    }

    /// Undo Last Change and Rebuild Preview: no plan, so they
    /// run at once, and what they said is shown — except a Rebuild Preview
    /// that is rebuilding, which the teacher is watching happen.
    ///
    /// Undo Last Change shows its sheet AT ONCE, working
    /// — a copy of the course is saved first, seconds for a big one (#351) —
    /// and it turns into the answer. Rebuild Preview shows nothing while it
    /// rebuilds: the teacher is watching that happen.
    ///
    /// An answer is never dropped (#457 batch B's review, note 4): one that
    /// arrives while something else is on the window waits
    /// (`pendingVerbResult`) and is shown when that has gone
    /// (`showAVerbResultIfWaiting`).
    func runAtOnce(_ call: AssistToolCall, item: SubjectMenuRules.Item, verbs: SectionVerbs, title: String) {
        var working: SectionVerbSheetModel? = nil
        if item != .rebuildPreview && !somethingIsUpOnThisWindow {
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .result, course: course, sectionNumber: sectionNumber, title: title, item: item, stage: .working
            )
            verbSheet = model
            working = model
        }
        Task { @MainActor in
            let outcome: AssistToolOutcome = await verbs.perform(
                call, item: item, courseCode: course.code, sectionNumber: sectionNumber
            )
            refreshEditedMarker()
            if let away = outcome.folderAway {
                if working != nil && verbSheet?.id == working?.id {
                    verbSheet = nil
                }
                // Kept until nothing is on the window, its own sheet
                // included: an alert asked for while a sheet is closing can
                // be lost.
                folderAwayToSay = {
                    workspace.say(away, goingOnWith: { performVerb(item) })
                }
                showAVerbResultIfWaiting()
                return
            }
            if SectionDetailView.theTeacherHasSeenTheAnswer(
                outcome, item: item, courseCode: course.code, sectionNumber: sectionNumber
            ) {
                return
            }
            let ownSheetIsUp: Bool = working != nil && verbSheet?.id == working?.id
            switch SectionDetailView.whereAnAnswerGoes(ownSheetIsUp: ownSheetIsUp, somethingIsUp: somethingIsUpOnThisWindow) {
            case .intoItsOwnSheet:
                working?.body = outcome.summary
                working?.stage = .finished
            case .now, .whenTheWindowIsFree:
                let model: SectionVerbSheetModel = SectionVerbSheetModel(
                    kind: .result, course: course, sectionNumber: sectionNumber, title: title, item: item, stage: .finished
                )
                model.body = outcome.summary
                if somethingIsUpOnThisWindow {
                    pendingVerbResult = model
                } else {
                    verbSheet = model
                }
            }
        }
    }

    /// Whether Rebuild Preview's answer needs no sheet: the teacher is
    /// watching the rebuild, or the window has just shown the refusal in its
    /// own alert and would say it twice (#1033).
    static func theTeacherHasSeenTheAnswer(
        _ outcome: AssistToolOutcome, item: SubjectMenuRules.Item, courseCode: String, sectionNumber: Int
    ) -> Bool {
        if item != .rebuildPreview {
            return false
        }
        if outcome.isShownInTheWindow {
            return true
        }
        return outcome.summary == AssistWording.previewIsRebuilding(course: courseCode, section: String(sectionNumber))
    }

    /// Where the answer to a function with no sheet of its own goes.
    enum AnswerGoes: Equatable {
        case intoItsOwnSheet
        case now
        case whenTheWindowIsFree
    }

    static func whereAnAnswerGoes(ownSheetIsUp: Bool, somethingIsUp: Bool) -> AnswerGoes {
        if ownSheetIsUp {
            return .intoItsOwnSheet
        }
        if somethingIsUp {
            return .whenTheWindowIsFree
        }
        return .now
    }

    /// An answer that waited for the window to be free, shown now that it is:
    /// the working folder being away first, which says why nothing else could
    /// be done (#1068), then a folder the last preview or deploy could not
    /// open (#870), then a function's own.
    func showAVerbResultIfWaiting() {
        if somethingIsUpOnThisWindow {
            return
        }
        if let sayTheFolderIsAway = folderAwayToSay {
            folderAwayToSay = nil
            sayTheFolderIsAway()
            return
        }
        // A build's sheet waits while Coverage shows (`alertsWait`); an answer
        // to the teacher's own act does not.
        if !alertsWaitForCoverage, let folder = folderThePreviewCouldNotOpen {
            folderThePreviewCouldNotOpen = nil
            folderNotOpened = folder
            return
        }
        if !alertsWaitForCoverage, let folder = deployRun.folderNotOpenedToShow() {
            deployRun.noteFolderNotOpenedShown()
            folderNotOpened = folder
            return
        }
        guard let waiting = pendingVerbResult else {
            return
        }
        pendingVerbResult = nil
        verbSheet = waiting
    }

    /// The sheet's default button, at whatever stage it is.
    ///
    /// Publish Pages… goes straight from its choice to its plan, whatever the
    /// pages' dates (#694): publishing changes only the local preview, where
    /// a teacher publishes next week's classes precisely to check them, so
    /// the question about classes dated later is asked at Deploy and only
    /// there — and nothing is recorded as kept here, or a class published
    /// for a preview check would skip that question.
    func pressDefault(in model: SectionVerbSheetModel) {
        switch model.stage {
        case .choosing:
            planTheChoice(model)
        case .askingAboutLaterClasses:
            answerAtDeploy(model)
        case .planned:
            goAhead(model)
        case .finished:
            verbSheet = nil
        case .working, .leftPartWay, .versionsKept:
            // Each table of pages has buttons of its own.
            break
        }
    }

    /// The plan twin, run with nothing written: the three page plans show its
    /// rows (`planTable`, #524), Re-date, Roll Over and Make Room theirs
    /// (`reDateTable`, #1118, #1151), and Go then runs the write with the same
    /// arguments. A twin that refuses, or finds nothing to do, ends the sheet
    /// with its sentence.
    func planTheChoice(_ model: SectionVerbSheetModel) {
        guard let verbs = workspace.sectionVerbs() else {
            return
        }
        var names: [String] = []
        for row in model.tickedRows {
            names.append(row.name)
        }
        let code: String = course.code
        var planCall: AssistToolCall
        switch model.kind {
        case .publishPages:
            planCall = SectionVerbs.publishPages(course: code, section: sectionNumber, names: names, planning: true)
            model.pendingCall = SectionVerbs.publishPages(course: code, section: sectionNumber, names: names, planning: false)
        case .hidePages:
            planCall = SectionVerbs.hidePages(course: code, section: sectionNumber, names: names, planning: true)
            model.pendingCall = SectionVerbs.hidePages(course: code, section: sectionNumber, names: names, planning: false)
        case .publishClass:
            let day: CalendarDay = CalendarDay.today(model.day)
            planCall = SectionVerbs.publishClass(course: code, section: sectionNumber, on: day, planning: true)
            model.pendingCall = SectionVerbs.publishClass(course: code, section: sectionNumber, on: day, planning: false)
        case .reDateClasses:
            planCall = SectionVerbs.reDateClasses(course: code, section: sectionNumber, planning: true)
            model.pendingCall = SectionVerbs.reDateClasses(course: code, section: sectionNumber, planning: false)
        case .rollOver:
            if model.rollOver.theAddressChanged(
                now: RollOverFromTheMenu.choice(forSection: sectionNumber, in: course, today: CalendarDay.today())
            ) {
                return
            }
            if model.rollOver.mustLookAgain(
                atThePlan: false, now: RollOverCustomDomain.questions(forSection: sectionNumber, in: course.configuration)
            ) {
                return
            }
            guard let website = model.rollOver.websiteSent else {
                return
            }
            // The custom domain's step comes first, one for each (#957).
            if model.rollOver.anotherDomainFollows {
                model.rollOver.showTheNextDomain()
                return
            }
            let domains: [String: [String: String]] = model.rollOver.domainsSent
            planCall = SectionVerbs.rollOver(
                course: code, section: sectionNumber, website: website, word: model.rollOver.wordSent,
                domains: domains, planning: true
            )
            model.pendingCall = SectionVerbs.rollOver(
                course: code, section: sectionNumber, website: website, word: model.rollOver.wordSent,
                domains: domains, planning: false
            )
        case .makeRoom:
            var unit: Int = 1
            var atDay: Int = 1
            for row in model.classRows where row.title == model.chosenClass {
                unit = row.unit
                atDay = row.day
            }
            planCall = SectionVerbs.makeRoom(
                course: code, section: sectionNumber, unit: unit, atDay: atDay, howMany: model.howMany, planning: true
            )
            model.pendingCall = SectionVerbs.makeRoom(
                course: code, section: sectionNumber, unit: unit, atDay: atDay, howMany: model.howMany, planning: false
            )
        case .addClass:
            // The next class in this unit and a new unit have no plan: each
            // is added at once, as Add Next Class was (Russell's decision 11:
            // the page arrives hidden and can be undone), and the sheet
            // shows the answer.
            if model.way == .nextInThisUnit {
                model.pendingCall = SectionVerbs.addNextClass(course: code, section: sectionNumber)
                goAhead(model)
                return
            }
            if model.way == .inANewUnit {
                model.pendingCall = SectionVerbs.addNextClassInANewUnit(course: code, section: sectionNumber)
                goAhead(model)
                return
            }
            guard model.way == .asACopyOfAClass, let sourcePath = model.chosenSource else {
                return
            }
            planCall = SectionVerbs.duplicateAsNextClass(
                course: code, section: sectionNumber, sourcePath: sourcePath, planning: true
            )
            model.pendingCall = SectionVerbs.duplicateAsNextClass(
                course: code, section: sectionNumber, sourcePath: sourcePath, planning: false
            )
        default:
            return
        }
        model.planningCall = planCall
        model.stage = .working
        Task { @MainActor in
            show(await verbs.plan(planCall), in: model)
        }
    }

    /// Try Again on a rollover a held record stopped (#958): the same
    /// answers, planned again first. A plan the teacher has read is carried
    /// out; one that differs is shown, since the pages changed meanwhile.
    /// A page that could not be saved is tried again the same way (#1068),
    /// and so is a backup that could not be, which is then made afresh;
    /// a class added at once was shown no plan, so it is simply added. At
    /// Deploy the same classes are hidden, and the deploy still waits for it.
    func tryAgain(_ model: SectionVerbSheetModel) {
        if let behind = model.stoppedChange?.frontPage {
            tryTheFrontPageAgain(behind, in: model)
            return
        }
        let theSaveStopped: Bool = model.saveStopped != nil
        model.letGoOfTheStop()
        if model.answerAtDeploy != nil {
            answerAtDeploy(model, isTryingAgain: theSaveStopped)
            return
        }
        if model.hasNoPlanToTryAgain {
            goAhead(model, isTryingAgain: theSaveStopped)
            return
        }
        guard let verbs = workspace.sectionVerbs(), let planCall = model.planningCall else {
            verbSheet = nil
            return
        }
        model.stage = .working
        Task { @MainActor in
            let outcome: AssistToolOutcome = await verbs.plan(planCall, isTryingAgain: true)
            if model.hasShown(outcome) {
                goAhead(model, isTryingAgain: theSaveStopped)
                return
            }
            show(outcome, in: model)
        }
    }

    /// Try Again when only the front page is behind (#1175): no page is
    /// published or hidden again. At Deploy the deploy then goes on.
    private func tryTheFrontPageAgain(_ behind: FrontPageStillShows, in model: SectionVerbSheetModel) {
        guard let verbs = workspace.sectionVerbs() else {
            cancelVerbSheet(model)
            return
        }
        if model.kind == .laterClassesAtDeploy {
            Task { @MainActor in
                endTheWait(model, await model.tryTheFrontPageAgainAtDeploy(behind, with: verbs))
            }
            return
        }
        guard let item = model.item else {
            verbSheet = nil
            return
        }
        Task { @MainActor in
            await model.tryTheFrontPageAgain(behind) {
                return await verbs.tryTheFrontPageAgain(behind, item: item)
            }
            refreshEditedMarker()
        }
    }

    /// The plan twin's answer: its plan, or the sentence it refused with.
    private func show(_ outcome: AssistToolOutcome, in model: SectionVerbSheetModel) {
        if outcome.isPlan {
            model.show(planned: outcome)
        } else {
            model.show(finished: outcome)
            if let item = model.item {
                SectionVerbs.noteRan(item, ending: "changed nothing", counts: countsLine(model),
                                     courseCode: course.code, sectionNumber: sectionNumber,
                                     noun: course.configuration.classNoun)
            }
        }
    }

    /// Go: the write, with the arguments the plan was made from.
    func goAhead(_ model: SectionVerbSheetModel, isTryingAgain: Bool = false) {
        guard let verbs = workspace.sectionVerbs(), let call = model.pendingCall, let item = model.item else {
            verbSheet = nil
            return
        }
        if model.kind == .rollOver && model.rollOver.theAddressChanged(
            now: RollOverFromTheMenu.choice(forSection: sectionNumber, in: course, today: CalendarDay.today())
        ) {
            model.stage = .choosing
            return
        }
        if model.kind == .rollOver && model.rollOver.mustLookAgain(
            atThePlan: true, now: RollOverCustomDomain.questions(forSection: sectionNumber, in: course.configuration)
        ) {
            // An answer is about one domain, and the settings hold another now.
            model.stage = .choosing
            return
        }
        model.stage = .working
        Task { @MainActor in
            let outcome: AssistToolOutcome = await verbs.perform(
                call, item: item, courseCode: course.code, sectionNumber: sectionNumber, counts: countsLine(model),
                isTryingAgain: isTryingAgain || model.wasStoppedForAnotherChange
            )
            model.show(finished: outcome)
            refreshEditedMarker()
        }
    }

    /// Cancel, at whatever stage — and for #475's question at Deploy, the
    /// answer that nothing goes.
    func cancelVerbSheet(_ model: SectionVerbSheetModel) {
        if model.kind == .laterClassesAtDeploy {
            model.cancelTheDeploy()
        } else if model.stage == .planned, model.stoppedChange == nil, let item = model.item {
            // After a stop the trail has said already that nothing changed.
            workspace.sectionVerbsIfMade?.noteCancelled(
                item, courseCode: course.code, sectionNumber: sectionNumber, counts: countsLine(model)
            )
        }
        verbSheet = nil
    }

    /// The sheet has gone: an unanswered #475 question is a Cancel, a
    /// function waiting on the class dates runs, and anything held behind
    /// the sheet is shown.
    func verbSheetWentAway() {
        refreshEditedMarker()
        if let next = afterTheVerbSheet {
            afterTheVerbSheet = nil
            next()
            return
        }
        showAnythingWaiting()
        showAVerbResultIfWaiting()
    }

    /// The counts for the trail line — never a title.
    func countsLine(_ model: SectionVerbSheetModel) -> String {
        switch model.kind {
        case .publishPages, .hidePages:
            let count: Int = model.ticked.count
            let line: String = count == 1 ? "1 page ticked" : "\(count) pages ticked"
            // #900: how many of them a unit's or a folder's box ticked, so a
            // report of pages published unmeant can be read. Never a title.
            let byAGroupsBox: Int = model.tickedByAGroupsBoxCount
            if byAGroupsBox == 0 {
                return line
            }
            return line + ", \(byAGroupsBox) by a group's box"
        case .makeRoom:
            return model.howMany == 1 ? "room for 1" : "room for \(model.howMany)"
        case .rollOver:
            return RollOverFromTheMenu.counts(model.rollOver.website, sent: model.rollOver.websiteSent ?? "")
        case .addClass:
            // How it was added, never the class's title (#897).
            return SectionVerbs.addClassCounts(model.way, noun: course.configuration.classNoun)
        default:
            return ""
        }
    }

    // MARK: - The website address at Deploy (#1019)

    /// The section's website address, and the last name when none is saved,
    /// asked before the question about classes dated later and before
    /// anything is stopped (`shared-rules.json` →
    /// `websiteAddress.whenItIsAsked`). A deploy that will be refused asks
    /// nothing and goes on to its refusal.
    func askForTheWebsiteAddress(askedByTheAssistant: Bool = false) async -> WebsiteAddressAnswer {
        let nothingAsked: WebsiteAddressAnswer = .goAhead(AnswersAtDeploy.nothingAsked)
        guard let workingFolder = workspace.workspaceURL, let saved = try? course.asSavedNow(),
              let sheet = WebsiteAddressAtDeploy.sheet(for: saved, section: sectionNumber, workingFolder: workingFolder)
        else {
            return nothingAsked
        }
        // The deploy reads the tokens before it refuses, so this does too.
        await DeployTokenStates.shared.read(in: workingFolder)
        let run: SectionDeployRun = deployRun
        switch SectionDetailView.whatDeployDoesFirst(
            willBeRefused: deployWillBeRefused(), flagged: 1,
            somethingIsUp: somethingIsUpOnThisWindow || run.waitsForAnAnswer
        ) {
        case .goStraightOn:
            return nothingAsked
        case .cannotAsk:
            return .cannotAsk
        case .ask:
            break
        }
        let question: WebsiteAddressQuestionAtDeploy = WebsiteAddressQuestionAtDeploy(
            courseName: course.displayCode,
            entry: WebsiteAddressEntry(
                sheet: sheet, course: course.code, section: String(sectionNumber),
                year: WebsiteAddressAtDeploy.thisYear(),
                savedLastName: WebsiteAddressAtDeploy.savedLastName(in: workingFolder)
            )
        )
        if SectionDetailView.bringsItsWindowForward(askedByTheAssistant: askedByTheAssistant) {
            bringThisWindowForward()
        }
        run.waitsForAnAnswer = true
        let answer: WebsiteAddressAnswer = await withCheckedContinuation { continuation in
            question.wait(on: continuation)
            addressQuestionToFinish = question
            addressQuestion = question
        }
        run.waitsForAnAnswer = false
        return answer
    }

    /// Gives the deploy its answer once the sheet has left the window. SwiftUI
    /// says the sheet is dismissed and AppKit says it has ended, in either
    /// order; the next question needs both, or it finds the window busy.
    func goOnOnceTheAddressSheetHasGone() {
        if addressQuestion != nil || workspace.sheetIsUp {
            return
        }
        let question: WebsiteAddressQuestionAtDeploy? = addressQuestionToFinish
        addressQuestionToFinish = nil
        question?.finish()
    }

    // MARK: - Classes dated after the next class (#475)

    /// What Deploy does first, decided purely (`shared-rules.json` →
    /// `classesDatedLater.order`): a deploy that is going to be REFUSED is
    /// refused with no question first — a refusal never follows a change,
    /// and hiding pages before a refusal would be one; with nothing flagged
    /// it goes straight on; with something on the window already the
    /// question cannot be put; otherwise it asks.
    enum DeployFirst: Equatable {
        case goStraightOn
        case ask
        case cannotAsk
    }

    static func whatDeployDoesFirst(willBeRefused: Bool, flagged: Int, somethingIsUp: Bool) -> DeployFirst {
        if willBeRefused || flagged == 0 {
            return .goStraightOn
        }
        if somethingIsUp {
            return .cannotAsk
        }
        return .ask
    }

    /// Whether `deployAndWait` would refuse before deploying — read, never
    /// claimed: the same checks in the same order, with nothing written and
    /// no lease taken, so the question is never asked of a deploy that is
    /// going to be refused.
    func deployWillBeRefused() -> Bool {
        if SectionDetailView.refusalForAReferenceCourse(course) != nil {
            return true
        }
        guard let workspaceURL = workspace.workspaceURL else {
            return true
        }
        // `deployAndWait`'s own busy check (#706): this section's run, and
        // any deploy of it this app has under way, from any window or none.
        let run: SectionDeployRun = SectionRuns.shared.deploy(
            folder: workspaceURL, courseCode: course.code, sectionNumber: sectionNumber
        )
        if SectionDetailView.deployIsUnderWay(
            run: run, folderPath: workspaceURL.path, courseCode: course.code, sectionNumber: sectionNumber
        ) {
            return true
        }
        if CourseActivity.courseIsBeingCopied(folderPath: workspaceURL.path, courseCode: course.code) {
            return true
        }
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspaceURL.path, courseCode: course.code) {
            return true
        }
        if CourseActivity.courseIsBeingRestored(folderPath: workspaceURL.path, courseCode: course.code) {
            return true
        }
        // Nor while its Unit word is being renamed (#899 u7-19c).
        if CourseActivity.anotherChangeHoldsTheCourse(folderPath: workspaceURL.path, courseCode: course.code) {
            return true
        }
        let uses: (
            course: Course?, destinations: [CourseConfiguration.DeployDestination], refusal: String?
        ) = SectionDetailView.whatADeployUses(
            windowCourse: course,
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens
        )
        if uses.course == nil || uses.refusal != nil {
            return true
        }
        if WorkLeaseRegistry.whatBlocksABuild(
            folderPath: workspaceURL.path, courseCode: course.code, afterTaking: false, section: sectionNumber
        ) != nil {
            return true
        }
        return false
    }

    /// The question at Deploy — the button, Section ▸ Deploy…, and the
    /// in-app assistant's deploy — before anything is stopped, claimed or
    /// built. Decided for the day it was ASKED: an answer given after
    /// midnight hides the classes that were on the list.
    ///
    /// `askedByTheAssistant`: the in-app assistant's deploy is asked from
    /// the ASSISTANT's window, which is usually in front, so this window is
    /// brought to the front before the question goes up — otherwise the chat
    /// waits, "working", on a sheet behind it that nothing points at (#457
    /// batch B's review, note 8b).
    func askAboutClassesDatedLater(route: String, askedByTheAssistant: Bool = false) async -> LaterClassesAnswer {
        let today: CalendarDay = CalendarDay.today()
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(
            forSection: sectionNumber, in: course, today: today
        )
        let first: DeployFirst = SectionDetailView.whatDeployDoesFirst(
            willBeRefused: deployWillBeRefused(), flagged: flagged.count, somethingIsUp: somethingIsUpOnThisWindow
        )
        let run: SectionDeployRun = deployRun
        if run.waitsForAnAnswer && !deployWillBeRefused() {
            // Another window of this section is asking, its classes perhaps
            // hidden already with the front page still to follow.
            return .cannotAsk
        }
        switch first {
        case .goStraightOn:
            return .nothingToAsk
        case .cannotAsk:
            return .cannotAsk
        case .ask:
            break
        }
        let nextDay: CalendarDay? = ClassesDatedLater.nextClassDay(
            after: today, among: ClassesDatedLater.classPages(forSection: sectionNumber, in: course)
        )
        if SectionDetailView.bringsItsWindowForward(askedByTheAssistant: askedByTheAssistant) {
            bringThisWindowForward()
        }
        return await withCheckedContinuation { continuation in
            let once: LaterClassesAnswerOnce = LaterClassesAnswerOnce(continuation)
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .laterClassesAtDeploy, course: course, sectionNumber: sectionNumber,
                title: AssistWording.laterClassesTitle(noun: course.configuration.classNoun), item: nil
            )
            model.ask(about: flagged, nextDay: nextDay)
            model.dayAsked = today
            model.route = route
            model.answerAtDeploy = { answer in
                run.waitsForAnAnswer = false
                once.give(answer)
                model.answerAtDeploy = nil
            }
            run.waitsForAnAnswer = true
            verbSheet = model
        }
    }

    /// Whether the question at Deploy brings its window to the front first:
    /// only when the in-app assistant asked — a teacher who pressed Deploy is
    /// already looking at this window.
    static func bringsItsWindowForward(askedByTheAssistant: Bool) -> Bool {
        return askedByTheAssistant
    }

    /// The window this section is showing in, in front and key.
    func bringThisWindowForward() {
        NSApp.activate(ignoringOtherApps: true)
        workspace.window?.makeKeyAndOrderFront(nil)
    }

    /// Deploy Ticked (#694): the TICKED classes are kept at their dates and
    /// go out — every class is ticked to begin with, so Return deploys them
    /// all, and a course that publishes its term ahead, as every
    /// pre-populated one does, is asked once. The ones the teacher UNticked
    /// are hidden first, so the preview is left showing what the deployed
    /// site will (Russell's ruling 2). While they could not be hidden the
    /// deploy waits (`LaterClassesAtDeployAnswer.swift`, rulings 225.10, 227.2), and
    /// Try Again comes back here. With every class left ticked nothing is
    /// hidden, and the folder is asked for here, before they are kept (#1068).
    func answerAtDeploy(_ model: SectionVerbSheetModel, isTryingAgain: Bool = false) {
        if model.laterHidden.isEmpty {
            if let folderPath = workspace.workspaceURL?.path, let away = workspace.lookForTheFolder(folderPath) {
                // Keeping the ticked classes would make the folder anew.
                model.stoppedChange = StoppedChange.theFolderIsAway(away)
                return
            }
            model.letTheDeployGoAhead()
            verbSheet = nil
            return
        }
        guard let verbs = workspace.sectionVerbs() else {
            model.cancelTheDeploy()
            verbSheet = nil
            return
        }
        model.stage = .working
        Task { @MainActor in
            endTheWait(model, await model.hideTheUntickedClasses(with: verbs, isTryingAgain: isTryingAgain))
        }
    }

    /// Finish hid the rest of the classes unticked at Deploy, or what another
    /// program did to the one hidden has been read.
    func goOnWithTheDeploy(_ model: SectionVerbSheetModel) {
        guard let verbs = workspace.sectionVerbs() else {
            cancelVerbSheet(model)
            return
        }
        Task { @MainActor in
            endTheWait(model, await model.goOnAfterFinish(with: verbs))
        }
    }

    /// The deploy goes on, waits, or is over: the one place that lets it go
    /// ahead after a hide.
    private func endTheWait(_ model: SectionVerbSheetModel, _ ending: SectionVerbSheetModel.AfterTheHideAtDeploy) {
        refreshEditedMarker()
        switch ending {
        case .waits:
            return
        case .goesOn:
            model.letTheDeployGoAhead()
            verbSheet = nil
        case .isOver:
            verbSheet = nil
        }
    }
}

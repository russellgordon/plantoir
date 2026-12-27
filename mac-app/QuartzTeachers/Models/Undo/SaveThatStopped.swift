import Foundation

/// What a teacher reads when a change of several pages could not be saved and
/// every page was put back (#1068; page four, drawings 25 and 26): what was
/// not done, that nothing was changed, and the page that stood in the way, or
/// why, whenever Plantoir knows: a page locked or read-only, a full disk, or
/// another change still being made (rulings 216, 220.1 and 220.2). The section's
/// front page is named as the Finder shows it, and an assistant, which has no
/// Try Again, is told what to do as well (rulings 221.6 and 221.7).
/// In the contract as `shared-rules.json` → `undo.savesOfSeveralPages`.
nonisolated struct SaveThatStopped: Equatable, Sendable {

    // MARK: - Types

    /// The words, retyped from the contract and pinned key by key
    /// (`SaveThatStoppedTests`).
    enum Wording {

        // MARK: - Stored properties

        static let pagesYouTicked: String = "The pages you ticked"
        static let pagesYouNamed: String = "The pages you named"
        static let duplicated: String = "The page was not duplicated."
        static let nothingChanged: String = "Nothing was changed."

        /// `curriculumRules.connectionForms.courseChange.message.titles`.
        static let connectionsNotFolded: String = "The curriculum connections were not folded into a box."
        static let connectionsNotListed: String = "The curriculum connections were not listed in full."
        static let inUse: String = "In use"
        static let couldNotBeSaved: String = "Could not be saved"
        static let frontPage: String = "Front page"
        static let diskIsFull: String = "This Mac’s disk is full. Make some room, then choose Try Again."
        static let diskIsFullAskAgain: String = "This Mac’s disk is full. Make some room, then ask again."
        static let frontPageLocked: String = "The section’s front page is locked. " + frontPageLockedSteps
        static let frontPageReadOnly: String = "The section’s front page is read-only. " + frontPageReadOnlySteps
        static let frontPageLockedAskAgain: String = "The section’s front page is locked. " + frontPageLockedStepsAskAgain
        static let frontPageReadOnlyAskAgain: String =
            "The section’s front page is read-only. " + frontPageReadOnlyStepsAskAgain

        /// How to put the front page right, for `FrontPageStillShows` too.
        static let frontPageLockedSteps: String =
            "To unlock it, select “index” in the section’s folder in the Finder, "
            + "choose File ▸ Get Info, and clear the Locked checkbox. Then choose Try Again."
        static let frontPageReadOnlySteps: String =
            "To change that, select “index” in the section’s folder in the Finder, "
            + "choose File ▸ Get Info, and under Sharing & Permissions set your own name to Read & Write. Then choose Try Again."
        static let frontPageLockedStepsAskAgain: String =
            "To unlock it, select “index” in the section’s folder in the Finder, "
            + "choose File ▸ Get Info, and clear the Locked checkbox. Then ask again."
        static let frontPageReadOnlyStepsAskAgain: String =
            "To change that, select “index” in the section’s folder in the Finder, "
            + "choose File ▸ Get Info, and under Sharing & Permissions set your own name to Read & Write. Then ask again."
        static let cancelButton: String = "Cancel"
        static let tryAgainButton: String = "Try Again"

        // MARK: - Functions

        /// At Deploy (ruling 226.1).
        static func classesYouUnticked(nouns: String) -> String {
            return "The \(nouns) you unticked"
        }

        static func published(_ what: String, several: Bool) -> String {
            return several ? "\(what) were not published." : "\(what) was not published."
        }

        static func hidden(_ what: String, several: Bool) -> String {
            return several ? "\(what) were not hidden." : "\(what) was not hidden."
        }

        static func madeRoom(nouns: String) -> String {
            return "Room was not made for \(nouns)."
        }

        static func reDated(nouns: String) -> String {
            return "The \(nouns) were not re-dated."
        }

        static func added(noun: String) -> String {
            return "The \(noun) was not added."
        }

        static func severalAdded(nouns: String) -> String {
            return "The \(nouns) were not added."
        }

        static func madeReady(course: String, section: String) -> String {
            return "\(course) Section \(section) was not made ready for the start of the year."
        }

        static func inUseBy(page: String, program: String) -> String {
            return "\(page), by \(program)"
        }

        /// `curriculumRules.connectionForms.courseChange.message.wording`.
        static func pageCouldNotBeRead(_ page: String) -> String {
            return "“\(page)” could not be read. The working folder may still be syncing. "
                + "Wait for it to finish, then choose Try Again."
        }

        static func folderCouldNotBeOpened(_ folder: String) -> String {
            return "The folder “\(folder)” could not be opened. The working folder may still be syncing. "
                + "Wait for it to finish, then choose Try Again."
        }

        static func pageLockedAskAgain(_ page: String) -> String {
            return "“\(page)” is locked. To unlock it, select it in the Finder, choose File ▸ Get Info, "
                + "and clear the Locked checkbox. Then ask again."
        }

        static func pageReadOnlyAskAgain(_ page: String) -> String {
            return "“\(page)” is read-only. To change that, select it in the Finder, choose File ▸ Get Info, "
                + "and under Sharing & Permissions set your own name to Read & Write. Then ask again."
        }
    }

    /// What was asked for.
    enum Change: Equatable, Sendable {
        case published(WhatWasAsked)
        case hidden(WhatWasAsked)
        case duplicated
        case madeRoom(section: Int)
        case reDated(section: Int)
        case added(count: Int)
        case madeReady(course: String, section: Int)

        /// A whole course's curriculum connections, to this form (#1070).
        case curriculumConnections(CurriculumConnectionForm)

        // MARK: - Functions

        func title(noun: ClassNoun) -> String {
            switch self {
            case .published(let asked):
                return Wording.published(asked.what, several: asked.isSeveral)
            case .hidden(let asked):
                return Wording.hidden(asked.what, several: asked.isSeveral)
            case .duplicated:
                return Wording.duplicated
            case .madeRoom:
                return Wording.madeRoom(nouns: noun.plural)
            case .reDated:
                return Wording.reDated(nouns: noun.plural)
            case .added(let count):
                return count > 1 ? Wording.severalAdded(nouns: noun.plural) : Wording.added(noun: noun.singular)
            case .madeReady(let course, let section):
                return Wording.madeReady(course: course, section: String(section))
            case .curriculumConnections(.folded):
                return Wording.connectionsNotFolded
            case .curriculumConnections(.listed):
                return Wording.connectionsNotListed
            }
        }

        /// What is said in place of the title when another change is still
        /// being made (rulings 220.2 and 223.10), in the course's own word.
        func refusedForAnotherChange(course: String, noun: ClassNoun, listIsBusy: Bool) -> String {
            switch self {
            case .published(let asked):
                return RefusedForAnotherChange.publishPages(what: asked.what, course: course, listIsBusy: listIsBusy)
            case .hidden(let asked):
                return RefusedForAnotherChange.hidePages(what: asked.what, course: course, listIsBusy: listIsBusy)
            case .duplicated:
                return RefusedForAnotherChange.duplicatePage(course: course, listIsBusy: listIsBusy)
            case .madeReady(let shownCourse, let section):
                return RefusedForAnotherChange.getReadyForTheStartOfTheYear(
                    section: section, course: shownCourse, listIsBusy: listIsBusy
                )
            case .madeRoom(let section):
                return RefusedForAnotherChange.makeRoomForClasses(
                    section: section, course: course, noun: noun, listIsBusy: listIsBusy
                )
            case .reDated(let section):
                return RefusedForAnotherChange.redateClasses(
                    section: section, course: course, noun: noun, listIsBusy: listIsBusy
                )
            case .added(let count):
                return RefusedForAnotherChange.addClass(noun: noun, count: count, course: course, listIsBusy: listIsBusy)
            case .curriculumConnections:
                return RefusedForAnotherChange.saveCourseSettings(course: course, listIsBusy: listIsBusy)
            }
        }
    }

    /// The pages a publish or a hide was asked for, as its title names them.
    struct WhatWasAsked: Equatable, Sendable {

        // MARK: - Stored properties

        let what: String

        /// "were" rather than "was".
        let isSeveral: Bool

        /// Whether `what` is a unit, every class of it (drawing 25b).
        var isAWholeUnit: Bool = false

        /// Whether the one page of `what` was chosen in a sheet: pages it
        /// links to may be changed with it.
        var isFromASheet: Bool = false

        /// Whether `what` was unticked in the question about classes dated
        /// later at Deploy, not ticked.
        var isUntickedAtDeploy: Bool = false

        // MARK: - Computed properties

        /// Whether the pages are those ticked in a sheet, not those an
        /// assistant named.
        var isWhatWasTicked: Bool {
            return isFromASheet || what == Wording.pagesYouTicked
        }
    }

    // MARK: - Stored properties

    /// What was not done; with `isForAnotherChange`, that change's own
    /// sentence, which says why as well.
    let title: String

    /// The page that could not be saved, or none when there is no page a
    /// teacher can see to name.
    let row: FactsQuestionRow?

    /// Whether the page itself is locked or read-only.
    var problem: UndoWriteProblem = .notTold

    /// Whether that page is the section's own front page, told from its place:
    /// a teacher may have a page really called Front page.
    var isTheFrontPage: Bool = false

    /// Whether the disk was full, at the page or at the Undo list, which is
    /// written before any page: then there is no row.
    var diskIsFull: Bool = false

    /// Whether another change was still being made (ruling 220.2): `title`
    /// and `RefusedForAnotherChange.waitAMoment` are then the whole of it,
    /// and "Nothing was changed." is not said.
    var isForAnotherChange: Bool = false

    /// What is said of a page that could not be read, or a folder that could
    /// not be opened, before anything was written (#1070).
    var couldNotBeRead: String?

    // MARK: - Computed properties

    /// For a full disk, and for a page that is locked or read-only, which it
    /// is and how to put it right (rulings 216 and 220.1): the sheet's alert
    /// says it in place of the row, and its last words are the alert's Try Again.
    var howToPutItRight: String? {
        if diskIsFull {
            return Wording.diskIsFull
        }
        if let couldNotBeRead {
            return couldNotBeRead
        }
        guard let row else {
            return nil
        }
        switch problem {
        case .locked:
            return isTheFrontPage ? Wording.frontPageLocked : AssistWording.rollOverPageLocked(row.value)
        case .readOnly:
            return isTheFrontPage ? Wording.frontPageReadOnly : AssistWording.rollOverPageReadOnly(row.value)
        case .notTold:
            return nil
        }
    }

    /// The same reason for an assistant, which has no Try Again (ruling
    /// 221.7): sentences of their own, ending "ask again".
    var howToPutItRightAndAskAgain: String? {
        if diskIsFull {
            return Wording.diskIsFullAskAgain
        }
        guard let row else {
            return nil
        }
        switch problem {
        case .locked:
            return isTheFrontPage ? Wording.frontPageLockedAskAgain : Wording.pageLockedAskAgain(row.value)
        case .readOnly:
            return isTheFrontPage ? Wording.frontPageReadOnlyAskAgain : Wording.pageReadOnlyAskAgain(row.value)
        case .notTold:
            return nil
        }
    }

    /// What a sheet's alert says under the title, a paragraph each: that
    /// nothing was changed, then how to put it right or the row as a line.
    /// For another change still being made, `waitAMoment` alone.
    var paragraphsUnderTheTitle: [String] {
        if isForAnotherChange {
            return [RefusedForAnotherChange.waitAMoment]
        }
        var paragraphs: [String] = [Wording.nothingChanged]
        if let howToPutItRight {
            paragraphs.append(howToPutItRight)
        } else if let row {
            paragraphs.append("\(row.label): \(row.value)")
        }
        return paragraphs
    }

    /// The same facts for an assistant, which has no sheet.
    var asSentences: String {
        if isForAnotherChange {
            return RefusedForAnotherChange.said(title)
        }
        var said: String = title + " " + Wording.nothingChanged
        if let howToPutItRightAndAskAgain {
            said += " " + howToPutItRightAndAskAgain
        } else if let row {
            said += " \(row.label): \(row.value)."
        }
        return said
    }

    // MARK: - Functions

    /// What to say for `error`, or nil when this is not a change whose every
    /// page was put back: a step left part way or not finished, and any error
    /// that is not the door's, keep their own sentences. The page is looked
    /// at in `workingFolder`, to say when it is locked or read-only. `course`
    /// is the course's code as the sidebar shows it.
    static func from(
        _ error: Error, change: Change, noun: ClassNoun = .class, course: String, workingFolder: URL
    ) -> SaveThatStopped? {
        if error is NoRoomToRecordTheStep {
            return SaveThatStopped(title: change.title(noun: noun), row: nil, diskIsFull: true)
        }
        if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
            return forAnotherChange(
                change, noun: noun, course: course, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
            )
        }
        if let unread = error as? CurriculumConnectionChangeProblem {
            return SaveThatStopped(
                title: change.title(noun: noun), row: nil, couldNotBeRead: whatCouldNotBeRead(unread)
            )
        }
        guard let stepError = error as? JournaledStepError else {
            return nil
        }
        switch stepError {
        case .refused(let refusal, _):
            let path: String = JournaledStep.path(in: refusal)
            return SaveThatStopped(
                title: change.title(noun: noun), row: row(forPath: path, program: nil),
                problem: refusal.problemOfTheFileItself(at: workingFolder.appendingPathComponent(path)),
                isTheFrontPage: isTheFrontPage(atPath: path),
                diskIsFull: FullDisk.isTheReason(for: stepError)
            )
        case .couldNotRecordTheStep, .anotherChangeIsUnderWay, .theListIsBusy:
            return SaveThatStopped(title: change.title(noun: noun), row: nil)
        case .leftPartWay, .couldNotFinish, .notMade, .stoppedByATest, .aStepWithNoWorkingFolderNamesAPath:
            return nil
        }
    }

    /// `change` not begun or not made because another change is still being
    /// made.
    static func forAnotherChange(
        _ change: Change, noun: ClassNoun = .class, course: String, listIsBusy: Bool
    ) -> SaveThatStopped {
        return SaveThatStopped(
            title: change.refusedForAnotherChange(course: course, noun: noun, listIsBusy: listIsBusy),
            row: nil, isForAnotherChange: true
        )
    }

    /// What an assistant says after its own opening when Roll Over, curriculum
    /// mentions or How I Teach was stopped by a full disk or by a page of the
    /// teacher's that is itself locked or read-only (rulings 222.1 and 222.15,
    /// `anAssistantsOtherChanges`). Nil for anything else, which keeps what is
    /// said of it: a file that is not a page, any other cause, and a step left
    /// part way.
    static func whatToDoAndAskAgain(_ error: Error, workingFolder: URL) -> String? {
        // Which change it was decides the title alone, which is not said here.
        let stopped: SaveThatStopped? = SaveThatStopped.from(
            error, change: .duplicated, course: "", workingFolder: workingFolder
        )
        return stopped?.howToPutItRightAndAskAgain
    }

    /// The page, named as in a row, or the folder a change of form could not
    /// read, and what to do.
    private static func whatCouldNotBeRead(_ problem: CurriculumConnectionChangeProblem) -> String {
        switch problem {
        case .pageCannotBeRead(let page):
            let name: String = pageName(atPath: page.path) ?? page.deletingPathExtension().lastPathComponent
            return Wording.pageCouldNotBeRead(name)
        case .folderCouldNotBeOpened(let folder):
            return Wording.folderCouldNotBeOpened(folder.lastPathComponent)
        }
    }

    /// The row for the page at `path`, a step's path. `program` is the one
    /// program holding it: nothing on a Mac holds a page against a save, so
    /// the Mac always passes nil; Windows can name one.
    static func row(forPath path: String, program: String?) -> FactsQuestionRow? {
        guard let page = pageName(atPath: path) else {
            return nil
        }
        if let program {
            return FactsQuestionRow(label: Wording.inUse, value: Wording.inUseBy(page: page, program: program))
        }
        return FactsQuestionRow(label: Wording.couldNotBeSaved, value: page)
    }

    /// A page as Obsidian shows it, without `.md`; nil for anything else and
    /// for a page in a hidden folder.
    static func pageName(atPath path: String) -> String? {
        let parts: [String] = partsOf(path)
        guard let fileName = parts.last, fileName.lowercased().hasSuffix(".md") else {
            return nil
        }
        for part in parts where part.hasPrefix(".") {
            return nil
        }
        if isTheFrontPage(atPath: path) {
            return Wording.frontPage
        }
        return String(fileName.dropLast(3))
    }

    /// Whether `path`, a step's path, is a section's own front page.
    static func isTheFrontPage(atPath path: String) -> Bool {
        let parts: [String] = partsOf(path)
        guard parts.count > 1, parts.last == "index.md" else {
            return false
        }
        return isASectionFolder(parts[parts.count - 2])
    }

    private static func partsOf(_ path: String) -> [String] {
        var parts: [String] = []
        for part in path.split(separator: "/") {
            parts.append(String(part))
        }
        return parts
    }

    private static func isASectionFolder(_ name: String) -> Bool {
        guard name.hasPrefix("section") else {
            return false
        }
        return Int(name.dropFirst("section".count)) != nil
    }

    /// The pages asked for, as the title names them: a whole unit by its own
    /// name, one page by its own, and otherwise the pages ticked or named, or
    /// the classes unticked at Deploy. On the main actor, where the class pages
    /// are read.
    @MainActor
    static func whatWasAsked(
        for pageFiles: [URL], classes: [ClassPageSummary], unitWord: String, fromASheet: Bool,
        untickedAtDeploy: Bool = false, noun: ClassNoun = .class
    ) -> WhatWasAsked {
        var asked: Set<String> = []
        for file in pageFiles {
            asked.insert(file.standardizedFileURL.path)
        }
        if asked.count == 1, let only = pageFiles.first {
            return WhatWasAsked(
                what: only.deletingPathExtension().lastPathComponent, isSeveral: false, isFromASheet: fromASheet,
                isUntickedAtDeploy: untickedAtDeploy
            )
        }
        if let unit = theWholeUnit(asked, classes: classes) {
            return WhatWasAsked(what: "\(unitWord) \(unit)", isSeveral: false, isAWholeUnit: true)
        }
        if untickedAtDeploy {
            return WhatWasAsked(
                what: Wording.classesYouUnticked(nouns: noun.plural), isSeveral: true, isUntickedAtDeploy: true
            )
        }
        return WhatWasAsked(what: fromASheet ? Wording.pagesYouTicked : Wording.pagesYouNamed, isSeveral: true)
    }

    /// The one unit whose classes are exactly the pages asked for.
    @MainActor
    private static func theWholeUnit(_ asked: Set<String>, classes: [ClassPageSummary]) -> Int? {
        var unitAsked: Int?
        var classesAsked: Int = 0
        for page in classes where asked.contains(page.fileURL.standardizedFileURL.path) {
            // A numbered course has no units: every page of it reads as unit 1.
            guard !page.naming.isNumbered, let unit = page.unitAndDay?.unit else {
                return nil
            }
            if let unitAsked, unitAsked != unit {
                return nil
            }
            unitAsked = unit
            classesAsked += 1
        }
        guard let unitAsked, classesAsked == asked.count else {
            return nil
        }
        for page in classes where page.unitAndDay?.unit == unitAsked {
            if !asked.contains(page.fileURL.standardizedFileURL.path) {
                return nil
            }
        }
        return unitAsked
    }
}

nonisolated extension JournaledStep {

    // MARK: - Computed properties

    /// The last change left part way in this step's section.
    private var newestLeftPartWay: UndoLeftPartWay? {
        guard let courseCode, let root = workingFolderURL else {
            return nil
        }
        return UndoLeftPartWay.newest(course: courseCode, section: section, inWorkingFolderAt: root)
    }

    // MARK: - Types

    /// How long a refused step is made again by itself before the teacher is
    /// told (`undo.savesOfSeveralPages.retry`).
    struct Patience: Equatable, Sendable {

        // MARK: - Stored properties

        let tryFor: Duration
        let between: Duration

        static let aFewSeconds: Patience = Patience(tryFor: .seconds(3), between: .milliseconds(250))
    }

    // MARK: - Stored properties

    /// The patience of the task a step is made in; a test gives less.
    @TaskLocal static var patience: Patience = Patience.aFewSeconds

    // MARK: - Functions

    /// `makeOffTheMainActor()`, the whole step made again for a few seconds
    /// when a page could not be saved. A refused step has put every page back,
    /// so each try begins from the teacher's own pages, and the door checks
    /// each of them again. The pause is the point here, not a wait for
    /// something to settle: another program lets go of a page when it is done.
    /// A list with no room for the step throws `NoRoomToRecordTheStep`, so
    /// what the teacher reads can say so. A step left part way is put back in
    /// the same way before anything is said, and is then a refused one; when
    /// it cannot be, or another program's version of a page is beside it, it
    /// is thrown as left part way (`whenPuttingBackFails`).
    ///
    /// `settlingARaceOnOnePage`: for a caller that says so when another
    /// program saved the one page the step changes as it went in. The step is
    /// then made, and the answer is what became of that page.
    @discardableResult
    func makeTryingAgain(settlingARaceOnOnePage: Bool = false) async throws -> UndoRaceOnOnePage? {
        let clock: ContinuousClock = ContinuousClock()
        let patience: Patience = JournaledStep.patience
        let giveUpAt: ContinuousClock.Instant = clock.now.advanced(by: patience.tryFor)
        let leftBefore: String? = newestLeftPartWay?.key
        while true {
            do {
                return try await makeOffTheMainActorSettlingARaceOnOnePage(settlingARaceOnOnePage)
            } catch JournaledStepError.refused(let refusal, let fileName) {
                guard JournaledStep.mayPassByItself(refusal), clock.now < giveUpAt, !Task.isCancelled else {
                    throw JournaledStepError.refused(refusal, fileName: fileName)
                }
            } catch JournaledStepError.leftPartWay(let refusal, let fileName, let keptOriginals) {
                guard await everythingIsPutBack(otherThan: leftBefore, before: giveUpAt, patience: patience) else {
                    // The tries tidy away a hidden file the list holds, so the
                    // error names only those still there.
                    guard let left = newestLeftPartWay, left.key != leftBefore else {
                        throw JournaledStepError.leftPartWay(refusal, fileName: fileName, keptOriginals: keptOriginals)
                    }
                    let named: UndoLeftPartWay = left.namingOnlyWhatIsThere()
                    named.remember()
                    throw JournaledStepError.leftPartWay(
                        refusal, fileName: fileName, keptOriginals: named.keptOriginalsNamed
                    )
                }
                guard JournaledStep.mayPassByItself(refusal), clock.now < giveUpAt, !Task.isCancelled else {
                    throw JournaledStepError.refused(refusal, fileName: fileName)
                }
            } catch JournaledStepError.couldNotRecordTheStep where theListHadNoRoom {
                throw NoRoomToRecordTheStep()
            }
            try? await Task.sleep(for: patience.between)
        }
    }

    /// `error`, or `NoRoomToRecordTheStep` when the list could not take this
    /// step because the disk was full, so what is said can say so. For a
    /// caller that makes the step once; `makeTryingAgain()` does it itself.
    func sayingWhenTheListHadNoRoom(_ error: Error) -> Error {
        if case JournaledStepError.couldNotRecordTheStep = error, theListHadNoRoom {
            return NoRoomToRecordTheStep()
        }
        return error
    }

    /// Puts back what this step left part way, trying once at least and then
    /// until `giveUpAt`. False when it could not be, or may not be silently.
    /// `leftBefore` is an earlier change's, still standing on its banner.
    private func everythingIsPutBack(
        otherThan leftBefore: String?, before giveUpAt: ContinuousClock.Instant, patience: Patience
    ) async -> Bool {
        guard let left = newestLeftPartWay, left.key != leftBefore,
              !left.isOnAListOfItsOwn, left.mayBePutBackSilently else {
            return false
        }
        let clock: ContinuousClock = ContinuousClock()
        while true {
            if await left.settleOffTheMainActor(.everythingBack, silently: true) != nil {
                left.forget()
                return true
            }
            if clock.now >= giveUpAt || Task.isCancelled {
                return false
            }
            try? await Task.sleep(for: patience.between)
        }
    }

    /// Whether the same step may go in a moment later.
    static func mayPassByItself(_ refusal: UndoRefusal) -> Bool {
        switch refusal {
        case .fileIsInUse, .cannotTellNow:
            return true
        case .couldNotWrite(let path, let diskIsFull, let problem):
            // A page locked in the Finder, or one that is read-only, stays so;
            // a deploy set for later is no page, and its caller goes on
            // without it.
            return !diskIsFull && problem == .notTold && !path.hasPrefix(UndoOp.scheduledDeployFamily + ":")
        case .changedSince, .contentMissing, .notReadable, .websiteBeforeUnknown:
            return false
        }
    }

    /// The path a refusal names, empty for one that names none.
    static func path(in refusal: UndoRefusal) -> String {
        switch refusal {
        case .changedSince(let firstPath, _):
            return firstPath
        case .fileIsInUse(let named), .cannotTellNow(let named), .couldNotWrite(let named, _, _), .contentMissing(let named):
            return named
        case .websiteBeforeUnknown, .notReadable:
            return ""
        }
    }
}

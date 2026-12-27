import Foundation
import Synchronization

/// Who makes a step and what it is called: the step's `madeBy` and its
/// action key (`undoJournal.stepKeys`). The menu, a sheet, the built-in
/// window and an outside assistant each pass their own; a planner called
/// with none is a sheet's.
nonisolated struct UndoStepMaker: Equatable, Sendable {

    // MARK: - Stored properties

    /// `menu`, `sheet` or `builtInAssistant:<id>`.
    let madeBy: String

    /// True for an outside assistant's change (Claude, Codex or Copilot,
    /// through `--mcp-stdio`; #899 M7, Round 27 numbers 3 and 5): it goes
    /// through the same door, staged and swapped in whole, and appends
    /// nothing to the working folder's Undo list. Its own `undo_last_change`
    /// takes it back, from the conversation's `AssistChangeHistory`.
    let appendsNothing: Bool

    /// True for a change of a whole course made outside Undo (#1070, ruling
    /// 231): it appends nothing to the folder's list either, and its own is
    /// kept where recovery looks (`OutsideUndoLists`), so a crash cannot
    /// split it.
    let isOutsideUndo: Bool

    /// The action's wording key (U7 names the words): `publishPages`,
    /// `makeRoomForClasses` and the rest (documentation 09, "U3").
    let actionKey: String

    // MARK: - Initializer

    init(madeBy: String, action actionKey: String, appendsNothing: Bool = false, isOutsideUndo: Bool = false) {
        self.madeBy = madeBy
        self.actionKey = actionKey
        self.appendsNothing = appendsNothing
        self.isOutsideUndo = isOutsideUndo
    }

    // MARK: - Functions

    /// A sheet's step: what a planner records when its caller names nobody.
    static func sheet(_ actionKey: String) -> UndoStepMaker {
        return UndoStepMaker(madeBy: "sheet", action: actionKey)
    }

    /// An outside assistant's change: no step (#899 M7). Its `madeBy` is
    /// never written, because nothing is.
    static func outsideAssistant(_ actionKey: String) -> UndoStepMaker {
        return UndoStepMaker(madeBy: "", action: actionKey, appendsNothing: true)
    }

    /// A change of a whole course made outside Undo (#1070). Its name and
    /// `madeBy` are only ever on its own list. Made by `ChangeOutsideUndo`,
    /// which holds the course meanwhile.
    static func outsideUndo(_ actionKey: String) -> UndoStepMaker {
        return UndoStepMaker(madeBy: "sheet", action: actionKey, appendsNothing: true, isOutsideUndo: true)
    }

    /// The same maker, for another action.
    func making(_ actionKey: String) -> UndoStepMaker {
        return UndoStepMaker(madeBy: madeBy, action: actionKey, appendsNothing: appendsNothing, isOutsideUndo: isOutsideUndo)
    }
}

/// Why an action's step did not go in. Each says what a failed write of
/// the action said before U3 (Foundation's "could not be saved"), so a
/// teacher reads the same sentence on the same failure: the difference is
/// that nothing of the step was written (`undo.rule.stagedThenSwapped`).
nonisolated enum JournaledStepError: Error, LocalizedError, Equatable {

    /// The door refused: a page in the way, a file in use, no room.
    case refused(UndoRefusal, fileName: String)

    /// Live only: the list could not be written, so nothing changed.
    case couldNotRecordTheStep

    /// Live only: a step left part way must be settled first.
    case anotherChangeIsUnderWay

    /// Live only: the list's lock is held by another change still being
    /// made, to any course (#899 u7-22): nothing changed.
    case theListIsBusy

    /// A test stopped the step at a kill point, as a process that died.
    case stoppedByATest

    /// Refused PART WAY: a file could not be put back after the step was
    /// refused, so it holds the new content while what it held before is
    /// kept beside it under each name in `keptOriginals` (hidden, in the
    /// page's own folder, never tidied away while it differs from the page).
    /// Never said as "Nothing was changed": a caller says only part was
    /// (`AssistWording.publishStoppedPartWay`).
    case leftPartWay(UndoRefusal, fileName: String, keptOriginals: [String])

    /// A one-file JSON step stopped part way and could not be finished at
    /// once (#899): left in flight as step `seq`, which the caller offers to
    /// put back (`UndoStoppedStep.putBackAtOnce`).
    case couldNotFinish(seq: Int, fileName: String)

    /// A one-file JSON step stopped part way and was closed without the
    /// change, its file holding neither value (#899, fix round one): nothing
    /// is offered, and the caller says its own failure sentence. Never
    /// retried, so nothing is written over what another program wrote.
    case notMade

    /// A step made with `JournaledStep(maker:)`, which has no working
    /// folder, was planned with an op that names a path (a file, a move, a
    /// folder, a file kept true by a rule): a programming error, refused at
    /// `make()` before anything is written or recorded, in every mode
    /// (#899 U4d-7a). No teacher ever meets it, so it has no sentence of its
    /// own.
    case aStepWithNoWorkingFolderNamesAPath

    // MARK: - Computed properties

    var errorDescription: String? {
        switch self {
        case .refused(_, let fileName):
            return CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: fileName]).localizedDescription
        case .leftPartWay(_, let fileName, let keptOriginals):
            var said: String = CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: fileName]).localizedDescription
            for kept in keptOriginals {
                said += " " + JournaledStepError.keptSentence(place: JournaledStepError.placeName(ofKept: kept), kept: kept)
            }
            return said
        case .couldNotRecordTheStep, .anotherChangeIsUnderWay, .theListIsBusy, .couldNotFinish, .notMade, .aStepWithNoWorkingFolderNamesAPath:
            // Never the file's name: a teacher reads these (#899, the first
            // review's MEDIUM 2), and a caller that can says its own
            // sentence instead.
            return CocoaError(.fileWriteUnknown).localizedDescription
        case .stoppedByATest:
            return "stopped by a test"
        }
    }

    // MARK: - Functions

    /// One kept original, said after a step refused part way:
    /// `shared-rules.json` → `undo.wording.keptBesideIt` (the U3 sweep,
    /// finding 5). `place` is already quoted.
    static func keptSentence(place: String, kept: String) -> String {
        return "What \(place) held before is kept beside it as the hidden file “\(kept)”."
    }

    /// The page a kept original stands beside, quoted: “Unit 1, Day 2.md”.
    static func placeName(ofKept name: String) -> String {
        return "“" + (UndoSwap.placeOfStagedName(name) ?? name) + "”"
    }
}

/// ONE action's writes, gathered and then made through the door as ONE step
/// (#899, U3). The action plans every file it will write here instead of
/// writing it; it reads through this too, so a page it renamed or rewrote a
/// moment ago reads as it will be (`readText`, `fileExists`). `make()` then
/// hands the whole step to `JournaledWrite.perform`, which writes it down
/// first and then stages every file beside its target and swaps them in
/// together: all of them or none (`undo.rule.stagedThenSwapped`).
///
/// A step the list cannot take, and one that cannot be named in a step (a
/// course that is not inside a working folder, with no `courses` folder
/// above it; a file outside its working folder through a link; a target
/// that is not a plain file, such as a folder or a file that cannot be
/// read), is refused before anything changes, because an unrecorded change
/// above the head would be passed over by the next Undo (one mode since
/// M0, Round 25 number 2).
///
/// A page that is a LINK is planned at the file the link leads to
/// (`placeALinkLeadsTo`, Russell's ruling on #899, 2026-11-25): its
/// `before`, staging, swap and any kept file are all at that file, and the
/// link stays a link, as U4a's Save of a linked settings file does. Before
/// that ruling the Mac refused a linked page from U3 on.
///
/// Each file's `before` is what it held when it was FIRST planned, never a
/// second read at `make()`: a file another program changed in between
/// refuses the step instead of being written over.
///
/// A step is `Sendable` (#1094): it is planned on the main actor and on the
/// task or thread it is handed to, and made on the door's own thread, so
/// everything planned is held in one `Mutex` (`planned`). Every read and
/// write of the plan goes through it, and the compiler checks that no
/// thread can reach the plan any other way.
nonisolated final class JournaledStep: Sendable {

    // MARK: - Stored properties

    /// The course the step belongs to; nil for a step with no course (U4c-2:
    /// a file of the working folder that belongs to no course, such as
    /// `courses/.internal/reference-shelf.json`).
    let courseCode: String?

    /// The course's folder; nil for a step with no course.
    let courseDirectory: URL?

    let section: Int?

    let maker: UndoStepMaker

    /// `section` or `course`: which lease an undo of it takes. Nil for a
    /// step with no course, whose begin carries no `holds`
    /// (`undoJournal.stepKeys.holds`).
    let holds: String?

    /// The working folder a step with no course was given; nil for a
    /// course's step, whose working folder is worked out from its course.
    private let givenWorkingFolder: URL?

    /// True for a step made with `init(maker:)` (#899 U4d-7a): it has no
    /// working folder at all, and holds `external` ops only.
    let hasNoWorkingFolder: Bool

    /// Everything planned so far, under one lock (#1094): a step is planned on
    /// the main actor and on the task or thread it is handed to, so every read
    /// and write of the plan goes through `planned`. No body run under it
    /// calls a method of the step itself (the lock is not re-entrant), and
    /// no disk is read under it.
    private let planned: Mutex<Planned> = Mutex(Planned())

    /// Whether the disk was full when the list was asked to take this step
    /// (`theListHadNoRoom`).
    private let noRoomInTheList: Mutex<Bool> = Mutex(false)

    /// Where the step stands on its list, once it is made.
    private let madeAs: Mutex<UndoStepOnItsList?> = Mutex(nil)

    // MARK: - Computed properties

    /// Why `make()` threw `couldNotRecordTheStep`, when it was a full disk
    /// (#595, #1068): the list keeps what the pages held, and the files of a
    /// folder it takes in.
    var theListHadNoRoom: Bool {
        return noRoomInTheList.withLock { (hadNoRoom: inout Bool) -> Bool in
            return hadNoRoom
        }
    }

    /// The step on its list, for whoever may take it back; nil until it is
    /// made, and for a change that changed nothing.
    var stepOnItsList: UndoStepOnItsList? {
        return madeAs.withLock { (made: inout UndoStepOnItsList?) -> UndoStepOnItsList? in
            return made
        }
    }

    /// Whether nothing has been planned.
    var isEmpty: Bool {
        return planned.withLock { (plan: inout Planned) -> Bool in
            return plan.isEmpty
        }
    }

    /// Whether the step holds a move, an external op, a JSON file planned
    /// member by member or a folder to make, and so is made as ops
    /// (`JournaledWrite.perform(ops:)`) rather than as files.
    var isMixed: Bool {
        return planned.withLock { (plan: inout Planned) -> Bool in
            return plan.isMixed
        }
    }

    /// Whether anything planned names a path: a file, a move, a folder to
    /// make or move, or a file kept true by a rule. Everything but an
    /// `external` op does.
    var plansAnythingThatNamesAPath: Bool {
        return planned.withLock { (plan: inout Planned) -> Bool in
            return plan.plansAnythingThatNamesAPath
        }
    }

    /// Each planned file's place, in the order first planned.
    var plannedOrder: [String] {
        return planned.withLock { (plan: inout Planned) -> [String] in
            return plan.plannedOrder
        }
    }

    /// Files kept true by a rule, re-derived after the step.
    var recomputeURLs: [(url: URL, maintainer: String, section: Int?)] {
        return planned.withLock { (plan: inout Planned) -> [(url: URL, maintainer: String, section: Int?)] in
            return plan.recomputeURLs
        }
    }

    /// Each file planned to be moved, in the order planned.
    var plannedMoves: [(from: URL, to: URL, sha: String, kind: UndoOpKind)] {
        return planned.withLock { (plan: inout Planned) -> [(from: URL, to: URL, sha: String, kind: UndoOpKind)] in
            return plan.plannedMoves
        }
    }

    /// Each `external` op planned, in order.
    var plannedExternals: [UndoOp] {
        return planned.withLock { (plan: inout Planned) -> [UndoOp] in
            return plan.plannedExternals
        }
    }

    /// Each op the action already made outside the door, in order.
    var alreadyMade: [UndoOp] {
        return planned.withLock { (plan: inout Planned) -> [UndoOp] in
            return plan.alreadyMade
        }
    }

    /// #1071 D6: the deploy set for later whose run this step records.
    var scheduledDeployThatRan: String? {
        get {
            return planned.withLock { (plan: inout Planned) -> String? in
                return plan.scheduledDeployThatRan
            }
        }
        set {
            planned.withLock { (plan: inout Planned) -> Void in
                plan.scheduledDeployThatRan = newValue
            }
        }
    }

    /// Where the step's `external` ops read and write.
    var places: any UndoExternalPlaces {
        get {
            return planned.withLock { (plan: inout Planned) -> any UndoExternalPlaces in
                return plan.places
            }
        }
        set {
            planned.withLock { (plan: inout Planned) -> Void in
                plan.places = newValue
            }
        }
    }

    /// Each folder planned to be made with what is in it, in order.
    var plannedTrees: [(url: URL, listing: UndoTreeListing, contents: [String: Data], takenInFrom: URL?, rule: UndoTreeListing.Rule)] {
        return planned.withLock { (plan: inout Planned) -> [(
            url: URL, listing: UndoTreeListing, contents: [String: Data], takenInFrom: URL?, rule: UndoTreeListing.Rule
        )] in
            return plan.plannedTrees
        }
    }

    /// Each folder planned to be moved whole, in order.
    var plannedFolderMoves: [(from: URL, to: URL, listingSha: String)] {
        return planned.withLock { (plan: inout Planned) -> [(from: URL, to: URL, listingSha: String)] in
            return plan.plannedFolderMoves
        }
    }

    /// Each folder planned to be taken out whose content a zip holds.
    var plannedHeldRemovals: [(
        url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, zip: URL, identity: UndoFileIdentity, inZip: String,
        leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]
    )] {
        return planned.withLock { (plan: inout Planned) -> [(
            url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, zip: URL, identity: UndoFileIdentity, inZip: String,
            leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]
        )] in
            return plan.plannedHeldRemovals
        }
    }

    /// Each folder planned to be taken in whose content a zip holds.
    var plannedHeldTakeIns: [(
        url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, stagedURL: URL,
        zipPath: URL, identity: UndoFileIdentity, inZip: String
    )] {
        return planned.withLock { (plan: inout Planned) -> [(
            url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, stagedURL: URL,
            zipPath: URL, identity: UndoFileIdentity, inZip: String
        )] in
            return plan.plannedHeldTakeIns
        }
    }

    /// Each folder planned to be replaced by a staged folder, in order.
    var plannedReplacements: [(
        url: URL, rule: UndoTreeListing.Rule,
        removal: (listing: UndoTreeListing, zip: URL, identity: UndoFileIdentity, inZip: String,
                  leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]),
        creation: (listing: UndoTreeListing, stagedURL: URL)
    )] {
        return planned.withLock { (plan: inout Planned) -> [(
            url: URL, rule: UndoTreeListing.Rule,
            removal: (listing: UndoTreeListing, zip: URL, identity: UndoFileIdentity, inZip: String,
                      leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]),
            creation: (listing: UndoTreeListing, stagedURL: URL)
        )] in
            return plan.plannedReplacements
        }
    }

    /// The working folder: the one a step with no course was given, else
    /// the folder holding the course's `courses` folder, or nil when the
    /// course is not inside one.
    var workingFolderURL: URL? {
        if let givenWorkingFolder {
            return givenWorkingFolder.standardizedFileURL
        }
        guard let courseDirectory else {
            return nil
        }
        return JournaledStep.workingFolder(ofCourseAt: courseDirectory)
    }

    // MARK: - Initializer

    init(courseCode: String, courseDirectory: URL, section: Int?, maker: UndoStepMaker, holds: String = "section") {
        self.courseCode = courseCode
        self.courseDirectory = courseDirectory
        self.section = section
        self.maker = maker
        self.holds = holds
        self.givenWorkingFolder = nil
        self.hasNoWorkingFolder = false
    }

    /// A step with no course (#899 U4c-2): a change to a file of the working
    /// folder that belongs to no course, such as the Reference Courses
    /// shelf's `courses/.internal/reference-shelf.json`. Its begin has no
    /// `course`, no `section` and no `holds`; every file is planned with the
    /// same calls and named relative to `workingFolder`, and it is always
    /// made as ops (`UndoOpsDraft` takes no course).
    init(workingFolder: URL, maker: UndoStepMaker) {
        self.courseCode = nil
        self.courseDirectory = nil
        self.section = nil
        self.maker = maker
        self.holds = nil
        self.givenWorkingFolder = workingFolder
        self.hasNoWorkingFolder = false
    }

    /// A step with no working folder (#899 U4d-7a): a change to something
    /// outside every working folder, such as one choice in Plantoir ▸
    /// Settings (7b's Settings changes, each one `preference:<key>`). Its
    /// begin has no `course`, no `section`, no `holds` and no
    /// `workingFolder`, and it holds `external` ops alone (`setExternal`),
    /// which are read, undone, redone and recovered with no folder
    /// (`UndoCheck.root`). Planning anything that names a path into it is a
    /// programming error: `make()` refuses it, with nothing written
    /// (`JournaledStepError.aStepWithNoWorkingFolderNamesAPath`).
    init(maker: UndoStepMaker) {
        self.courseCode = nil
        self.courseDirectory = nil
        self.section = nil
        self.maker = maker
        self.holds = nil
        self.givenWorkingFolder = nil
        self.hasNoWorkingFolder = true
    }

    @MainActor
    convenience init(course: Course, section: Int?, maker: UndoStepMaker, holds: String = "section") {
        self.init(
            courseCode: course.code, courseDirectory: course.directoryURL,
            section: section, maker: maker, holds: holds
        )
    }

    /// A step for a course known only by a file inside it: the course's
    /// folder is the one named `courseCode` under a `courses` folder above
    /// the file, or the file's own folder when there is none (and the step
    /// then cannot be named: `workingFolderURL` is nil).
    convenience init(courseCode: String, fileInside url: URL, section: Int?, maker: UndoStepMaker, holds: String = "section") {
        var courseDirectory: URL = url.deletingLastPathComponent()
        var folder: URL = url.standardizedFileURL.deletingLastPathComponent()
        while folder.path != "/" {
            if folder.lastPathComponent == courseCode && folder.deletingLastPathComponent().lastPathComponent == "courses" {
                courseDirectory = folder
                break
            }
            folder = folder.deletingLastPathComponent()
        }
        self.init(courseCode: courseCode, courseDirectory: courseDirectory, section: section, maker: maker, holds: holds)
    }

    // MARK: - Functions: planning

    /// Called as each read ahead starts, so a test can see that a sheet
    /// reads ahead (the second review of U3a, LOW 4). Nil in the app. A
    /// read ahead runs off the main actor while a test sets this on it, so
    /// it is kept in an `UndoSeam` (#1094).
    static let readAheadHookSeam: UndoSeam<(@Sendable () -> Void)?> = UndoSeam(nil)

    /// `readAheadHookSeam`'s value, read and written under its lock.
    static var readAheadHook: (@Sendable () -> Void)? {
        get {
            return readAheadHookSeam.value
        }
        set {
            readAheadHookSeam.value = newValue
        }
    }

    /// The step being planned right now, while `whilePlanning` runs: the
    /// readers a plan is built from (`AssistSectionGraph.read`,
    /// `ClassPages.list`) read a page through it, so an action that plans
    /// several times in one step (a whole unit published class by class)
    /// sees what it planned a moment ago, as it saw what it had written
    /// before U3. Nil otherwise; on the main actor, where the actions run.
    ///
    /// Kept per thread (#1094): `whilePlanning` runs its body at once on the
    /// thread that called it, so the reads that should see the plan are on
    /// that thread. A reader on another thread (`AssistSectionGraph` is not
    /// tied to the main actor) reads the disk, rather than racing to read a
    /// step another thread is setting and clearing.
    static var planning: JournaledStep? {
        get {
            return Thread.current.threadDictionary[JournaledStep.planningKey] as? JournaledStep
        }
        set {
            Thread.current.threadDictionary[JournaledStep.planningKey] = newValue
        }
    }

    /// Where `planning` is kept in a thread's own dictionary.
    static let planningKey: String = "PlantoirJournaledStepBeingPlanned"

    /// Runs `body` with this step as the one being planned.
    func whilePlanning<Result>(_ body: () throws -> Result) rethrows -> Result {
        let previous: JournaledStep? = JournaledStep.planning
        JournaledStep.planning = self
        defer {
            JournaledStep.planning = previous
        }
        return try body()
    }

    /// A page's text as the step being planned will leave it, or the disk's
    /// when no step is being planned (`String(contentsOf:encoding:)`).
    static func textAsPlanned(at url: URL) -> String? {
        if let planning {
            return planning.readText(url)
        }
        return try? String(contentsOf: url, encoding: .utf8)
    }

    /// Plans the file at `url` to hold `text`, as `String.write` encodes it.
    func write(_ text: String, to url: URL) {
        write(Data(text.utf8), to: url)
    }

    /// Plans the file at `url` to hold these bytes.
    func write(_ data: Data, to url: URL) {
        plan(data, at: url)
    }

    /// Plans a NEW file at `url`: one that must not be there when the step
    /// is made (`.withoutOverwriting`). A file that is there by then, even
    /// one that appeared after this was planned, refuses the step
    /// (`changedSince`), so it is never written over.
    func writeNew(_ data: Data, to url: URL) {
        plan(data, at: url, throughALink: false)
        let key: String = JournaledStep.key(of: url)
        planned.withLock { (plan: inout Planned) -> Void in
            plan.mustBeNew.insert(key)
        }
    }

    /// Plans the file at `url` to be removed. A link is never followed
    /// here: removing what a link leads to would leave the teacher's link
    /// pointing at nothing, so a link to remove is still refused as not a
    /// plain file.
    func remove(_ url: URL) {
        plan(nil, at: url, throughALink: false)
    }

    /// `remove`, for a page this step writes at `newURL` under a new name.
    func remove(_ url: URL, nowAt newURL: URL) {
        plan(nil, at: url, throughALink: false)
        let key: String = JournaledStep.key(of: url)
        planned.withLock { (plan: inout Planned) -> Void in
            plan.newPlaces[key] = newURL
        }
    }

    /// Plans the file at `from` to be MOVED to `to` (one rename that never
    /// replaces, made with the rest of the step), judged as a pair by its
    /// bytes now. False, planning nothing, when it cannot be read now. A
    /// move that `standsApart` is left as it is by an Undo or a Redo that
    /// finds the pair changed since, and the rest of the step goes ahead.
    @discardableResult
    func move(_ from: URL, to: URL, standsApart: Bool = false) -> Bool {
        return planAMove(from, to: to, kind: standsApart ? .moveApart : .move)
    }

    /// Plans a LEFTOVER no deploy reads to be set aside (`setAside`, #899
    /// U3b): moved as `move` is, standing apart on its own, never one of the
    /// group of website records (`moveApart`), so a leftover that is changed
    /// or missing since is left as it is and named by an Undo or a Redo,
    /// and never decides where the section's records go (the review of U3b's
    /// fixes, LOW 3). False, planning nothing, when it cannot be read now.
    @discardableResult
    func setAside(_ from: URL, to: URL) -> Bool {
        return planAMove(from, to: to, kind: .setAside)
    }

    /// Plans the FOLDER at `from` to be moved whole to `to` (#899 U4b), one
    /// rename that never replaces, judged as a pair by its listing:
    /// `listingSha` when the caller read the listing itself (off the main
    /// actor, by `JournaledStep.rule(forFolderMoveFrom:to:workingFolder:)`),
    /// else the listing now, by the rule the op's two paths decide (#899
    /// U4d-6x). False, planning nothing, when it cannot be read. Plan every
    /// edit inside the folder AFTER this, at its new place: the move carries
    /// it (`undoJournal.opKinds.wholeOps`).
    @discardableResult
    func moveFolder(_ from: URL, to: URL, listingSha: String? = nil) -> Bool {
        let paths: (from: String, to: String) = pathsAFolderMoveCarries(from: from, to: to)
        let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forMove(from: paths.from, to: paths.to)
        guard let sha = listingSha ?? UndoTreeReading.read(at: from, rule: rule).listingSha else {
            return false
        }
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedFolderMoves.append((from: from, to: to, listingSha: sha))
        }
        return true
    }

    /// The two paths a planned folder move's op carries (#899 U4d-6x), the
    /// ones its listing's rule is decided from: inside the working folder
    /// as `recordableFolderMoves` names them, else each place's own path
    /// (a step that cannot be named; such a path is never a course's own
    /// folder, so it lists every item).
    func pathsAFolderMoveCarries(from: URL, to: URL) -> (from: String, to: String) {
        guard let root = workingFolderURL else {
            return (from: from.path, to: to.path)
        }
        let fromPath: String = UndoFolderPlaces.relativePath(of: from, under: root) ?? from.path
        let toPath: String = namedPath(of: to, under: root) ?? to.path
        return (from: fromPath, to: toPath)
    }

    /// The rule a folder move's listing is read by when the caller reads it
    /// itself, before any step (Rename folder's plan, off the main actor):
    /// decided by `UndoTreeListing.Rule.forMove` from the two places inside
    /// `workingFolder` (#899 U4d-6x).
    nonisolated static func rule(forFolderMoveFrom from: URL, to: URL, workingFolder: URL?) -> UndoTreeListing.Rule {
        var fromPath: String = from.path
        var toPath: String = to.path
        if let workingFolder {
            fromPath = UndoFolderPlaces.relativePath(of: from, under: workingFolder) ?? from.path
            toPath = UndoFolderPlaces.relativePath(of: to, under: workingFolder) ?? to.path
        }
        return UndoTreeListing.Rule.forMove(from: fromPath, to: toPath)
    }

    /// The working folder of the course whose own folder is
    /// `courseDirectory`: the folder holding its `courses` folder, or nil
    /// when the course is not inside one.
    nonisolated static func workingFolder(ofCourseAt courseDirectory: URL) -> URL? {
        let coursesFolder: URL = courseDirectory.standardizedFileURL.deletingLastPathComponent()
        if coursesFolder.lastPathComponent != "courses" {
            return nil
        }
        return coursesFolder.deletingLastPathComponent()
    }

    /// A planned folder move as its op, between the paths given, judged by
    /// its listing.
    static func folderMoveOp(
        from: String, to: String, planned: (from: URL, to: URL, listingSha: String)
    ) -> UndoOp {
        return UndoOp.moveFolder(from: from, to: to, listingSha: planned.listingSha)
    }

    /// Plans the file at `url` to hold these bytes, from `read`: the bytes
    /// the caller's plan was built from, read by the caller (off the main
    /// actor), which are the step's `before` for it. A file another program
    /// changed after that read refuses the step instead of being written
    /// over.
    func write(_ data: Data, to url: URL, plannedFrom read: Data) {
        let place: URL = placeALinkLeadsTo(url)
        let key: String = JournaledStep.key(of: place)
        planned.withLock { (plan: inout Planned) -> Void in
            if plan.plannedURL[key] == nil {
                plan.plannedOrder.append(key)
                plan.plannedURL[key] = place
                plan.plannedBefore[key] = .file(read)
            }
            plan.plannedAfter[key] = data
        }
    }

    /// Where a place is on the disk while the step is planned: under a
    /// planned folder move's `from` when the place is at or inside its `to`
    /// (U4b), else the place itself.
    func placeOnDiskNow(_ url: URL) -> URL {
        return planned.withLock { (plan: inout Planned) -> URL in
            return plan.placeOnDiskNow(url)
        }
    }

    /// Whether a planned edit is named at a planned file move's `to`, so the
    /// move carries it and goes before it in the step (#899 U4d-3,
    /// `undoJournal.opKinds.wholeOps`: "the same order serves a folder move
    /// and a file move alike"). A move that carries nothing keeps its place
    /// after the files.
    static func moveCarriesAChange(_ move: UndoOp, in changes: [UndoFileChange]) -> Bool {
        guard move.knownKind == .move, let to = move.to else {
            return false
        }
        for change in changes where change.before != change.after {
            if UndoOp.partInside(to, of: change.relativePath) == "" {
                return true
            }
        }
        return false
    }

    /// The path a step names for a place, inside the working folder: a
    /// place at or inside a planned folder move's `to` is named from the
    /// folder above `to`, with `to`'s own spelling, so a capitalisation-only
    /// rename (`Media` to `media`) is not named by the spelling the disk
    /// lists now (`realpath` would give `Media`).
    func namedPath(of url: URL, under root: URL) -> String? {
        // From a copy of the plan, since naming a place may ask the disk
        // (`UndoFolderPlaces.relativePath`) and no disk is read under the lock.
        let plan: Planned = copyOfThePlan()
        return plan.namedPath(of: url, under: root)
    }

    /// Plans one move of the given kind, judged by its bytes now.
    private func planAMove(_ from: URL, to: URL, kind: UndoOpKind) -> Bool {
        guard case .file(let data) = UndoItem.read(at: from) else {
            return false
        }
        let sha: String = UndoHash.sha256(of: data)
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedMoves.append((from: from, to: to, sha: sha, kind: kind))
        }
        return true
    }

    /// Records one op whose change the action has ALREADY made, outside
    /// the door (#1071 D3a: a deploy's legs and the fragments its launcher
    /// wrote), with the blobs it names. Written in the step's begin before
    /// every planned op and never planned forward
    /// (`UndoOpsDraft.opsAlreadyMade`).
    func recordAlreadyMade(_ op: UndoOp, blobs: [Data] = []) {
        planned.withLock { (plan: inout Planned) -> Void in
            plan.alreadyMade.append(op)
            for blob in blobs {
                plan.alreadyMadeBlobs.append(blob)
            }
        }
    }

    /// Plans one `external` op: the target set from `before` to `after`
    /// (nil: not set), made after the step's files and moves.
    func setExternal(_ target: String, from before: UndoJSON?, to after: UndoJSON?) {
        let op: UndoOp = UndoOp.external(target: target, before: before, after: after)
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedExternals.append(op)
        }
    }

    /// Takes an external op back out of the plan (a rollover whose schedule
    /// could not be removed makes the rest of its step without it).
    func forgetExternal(_ target: String) {
        planned.withLock { (plan: inout Planned) -> Void in
            var kept: [UndoOp] = []
            for op in plan.plannedExternals where op.target != target {
                kept.append(op)
            }
            plan.plannedExternals = kept
        }
    }

    /// Plans a JSON file's change as one `editJSON` per member it changes
    /// (#899 U4a), from the bytes the caller's plan was built from (`read`,
    /// the step's `before` for the file: read when planned, never at
    /// `make()`, the U3a trap) to the bytes those members leave it holding
    /// (`after`, which the caller worked out with `UndoJSONMember.moved`).
    /// Made, each member is moved in the file as it is THEN, so a member
    /// another window or a build changed meanwhile is kept, and one of this
    /// step's members changed meanwhile refuses the step (`changedSince`).
    /// A file already planned in this step is planned whole instead.
    func editJSON(
        at url: URL, read: Data, members: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)], leaving after: Data
    ) {
        let place: URL = placeALinkLeadsTo(url)
        let key: String = JournaledStep.key(of: place)
        // Checked and planned under one lock, so a file is planned member by
        // member only while nothing else has planned it.
        let wasAlreadyPlanned: Bool = planned.withLock { (plan: inout Planned) -> Bool in
            if plan.plannedURL[key] != nil {
                return true
            }
            plan.plannedOrder.append(key)
            plan.plannedURL[key] = place
            plan.plannedBefore[key] = .file(read)
            plan.plannedAfter[key] = after
            if !members.isEmpty {
                plan.plannedMembers[key] = members
            }
            return false
        }
        if wasAlreadyPlanned {
            plan(after, at: place)
        }
    }

    /// Plans a NEW folder at `url` holding exactly these folders and files
    /// (paths inside it, forward slashes), made whole as one `createTree`
    /// (#899 U4a): built beside its place and renamed in, never over
    /// anything, so a place taken by the time the step is made refuses it.
    func makeTree(at url: URL, folders: [String], files: [String: Data]) {
        var listed: [UndoTreeListing.File] = []
        var paths: [String] = []
        for (path, _) in files {
            paths.append(path)
        }
        paths.sort { first, second in
            return first.utf8.lexicographicallyPrecedes(second.utf8)
        }
        for path in paths {
            if let data = files[path] {
                listed.append(UndoTreeListing.File(path: path, sha: UndoHash.sha256(of: data)))
            }
        }
        let listing: UndoTreeListing = UndoTreeListing(folders: folders, files: listed)
        let rule: UndoTreeListing.Rule = rule(forTreeAt: url)
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedTrees.append((url: url, listing: listing, contents: files, takenInFrom: nil, rule: rule))
        }
    }

    /// Plans the folder already made on disk at `stagedURL` to be taken in
    /// at `url` as one `createTree` (#899 U4c-1).
    ///
    /// The listing is read now, each file hashed as it is read and nothing
    /// held (`UndoTreeReading.read`, `.DS_Store` left out as always, and a
    /// course's built site at the top of a course's own folder, by the rule
    /// for `url`'s path, #899 U4c-5): it is
    /// the listing the step records, so a file changed between now and
    /// `make()` no longer hashes to it and refuses the step. Forward, the
    /// door renames the staged folder onto `url`, which never replaces
    /// anything; refused or not recorded, the staged folder stays where it
    /// is, untouched, for the caller to tidy. Throws, planning nothing,
    /// when the staged folder cannot be listed just now.
    func takeInTree(from stagedURL: URL, at url: URL) throws {
        let rule: UndoTreeListing.Rule = rule(forTreeAt: url)
        guard case .tree(let listing, _) = UndoTreeReading.read(at: stagedURL, rule: rule) else {
            let refusal: UndoRefusal = .cannotTellNow(path: stagedURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedTrees.append((url: url, listing: listing, contents: [:], takenInFrom: stagedURL, rule: rule))
        }
    }

    /// Plans the folder at `url` to be TAKEN OUT as one `removeTree` whose
    /// content the zip at `zipURL` holds, at `inZip` inside it (#899 u7-3,
    /// u7-2's `heldBy`): Remove Course and Remove Section, whose archive
    /// is made first and stays in Archived. The listing is read now, by the
    /// rule for `url`'s path, and it is the listing the step records, so a
    /// file changed between now and `make()` refuses the step; the zip's
    /// identity is read now too, so Undo makes the folder from that very
    /// zip and greys when it is gone or replaced. A locked reference course
    /// is taken out whole inside the door (U4c-4). Throws, planning nothing,
    /// when the folder cannot be listed or the zip cannot be read just now.
    ///
    /// What the zip leaves out (Russell's Round 14, "Back exactly"):
    /// `leftOutZipURL`, the zip in the held place holding the rest of what
    /// it leaves out, laid out as the zip is, and `addOns`, Plantoir's own
    /// figure add-ons, put back from the app's carried copy. The listing is
    /// the whole folder's, so Undo brings it back exactly.
    func takeOutTree(at url: URL, heldBy zipURL: URL, inZip: String, leftOut leftOutZipURL: URL? = nil, addOns: [String] = []) throws {
        let rule: UndoTreeListing.Rule = rule(forTreeAt: url)
        guard case .tree(let listing, _) = UndoTreeReading.read(at: url, rule: rule) else {
            let refusal: UndoRefusal = .cannotTellNow(path: url.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        guard case .file(let identity) = UndoFileIdentity.read(atPath: zipURL.path) else {
            let refusal: UndoRefusal = .cannotTellNow(path: zipURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        var leftOut: (zip: URL, identity: UndoFileIdentity)?
        if let leftOutZipURL {
            guard case .file(let leftOutIdentity) = UndoFileIdentity.read(atPath: leftOutZipURL.path) else {
                let refusal: UndoRefusal = .cannotTellNow(path: leftOutZipURL.lastPathComponent)
                throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
            }
            leftOut = (zip: leftOutZipURL, identity: leftOutIdentity)
        }
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedHeldRemovals.append((
                url: url, listing: listing, rule: rule, zip: zipURL, identity: identity, inZip: inZip,
                leftOut: leftOut, addOns: addOns
            ))
        }
    }

    /// Plans the folder at `url` to be REPLACED by the folder staged at
    /// `stagedURL` (#899 u7-7b: Replace Reference Course), as one
    /// replacement pair (`undoJournal.opKinds.wholeOps`' second exception):
    /// the folder there taken out as a `removeTree` whose content the zip at
    /// `zipURL` holds, at `inZip` inside it, with what that zip leaves out
    /// (`leftOutZipURL`, `addOns`, Round 14), as `takeOutTree` plans one;
    /// then the staged folder taken in at the same place as a `createTree`,
    /// as `takeInTree(from:at:)` plans one. Forward, the door takes the
    /// folder out, renames the staged folder in, and only then deletes the
    /// folder taken out, locked files included (`UndoSwap`). Both listings
    /// and the zips' identities are read now. Throws, planning nothing,
    /// when either folder or a zip cannot be read just now.
    func replaceTree(
        at url: URL, heldBy zipURL: URL, inZip: String, leftOut leftOutZipURL: URL? = nil, addOns: [String] = [],
        withStagedAt stagedURL: URL
    ) throws {
        let rule: UndoTreeListing.Rule = rule(forTreeAt: url)
        guard case .tree(let oldListing, _) = UndoTreeReading.read(at: url, rule: rule) else {
            let refusal: UndoRefusal = .cannotTellNow(path: url.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        guard case .tree(let newListing, _) = UndoTreeReading.read(at: stagedURL, rule: rule) else {
            let refusal: UndoRefusal = .cannotTellNow(path: stagedURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        guard case .file(let identity) = UndoFileIdentity.read(atPath: zipURL.path) else {
            let refusal: UndoRefusal = .cannotTellNow(path: zipURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        var leftOut: (zip: URL, identity: UndoFileIdentity)?
        if let leftOutZipURL {
            guard case .file(let leftOutIdentity) = UndoFileIdentity.read(atPath: leftOutZipURL.path) else {
                let refusal: UndoRefusal = .cannotTellNow(path: leftOutZipURL.lastPathComponent)
                throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
            }
            leftOut = (zip: leftOutZipURL, identity: leftOutIdentity)
        }
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedReplacements.append((
                url: url, rule: rule,
                removal: (listing: oldListing, zip: zipURL, identity: identity, inZip: inZip, leftOut: leftOut, addOns: addOns),
                creation: (listing: newListing, stagedURL: stagedURL)
            ))
        }
    }

    /// Plans the folder already made on disk at `stagedURL` to be taken in
    /// at `url` as one `createTree` whose content the zip at `zipURL` holds,
    /// at `inZip` inside it (#899 u7-4, u7-2's `heldBy`): Restore from
    /// Archived, which unpacked that zip into `stagedURL` and moves the zip
    /// to `heldZipURL` in the same step (`move`), so the op names the zip
    /// where the step leaves it. The listing is read now, by the rule for
    /// `url`'s path, and so is the zip's identity, which a rename keeps.
    /// Forward, the door renames the staged folder onto `url`; refused or
    /// not recorded, the staged folder stays for the caller to tidy.
    /// Throws, planning nothing, when the staged folder cannot be listed or
    /// the zip cannot be read just now.
    func takeInTree(from stagedURL: URL, at url: URL, heldBy zipURL: URL, heldAt heldZipURL: URL, inZip: String) throws {
        let rule: UndoTreeListing.Rule = rule(forTreeAt: url)
        guard case .tree(let listing, _) = UndoTreeReading.read(at: stagedURL, rule: rule) else {
            let refusal: UndoRefusal = .cannotTellNow(path: stagedURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        guard case .file(let identity) = UndoFileIdentity.read(atPath: zipURL.path) else {
            let refusal: UndoRefusal = .cannotTellNow(path: zipURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        }
        planned.withLock { (plan: inout Planned) -> Void in
            plan.plannedHeldTakeIns.append((
                url: url, listing: listing, rule: rule, stagedURL: stagedURL,
                zipPath: heldZipURL, identity: identity, inZip: inZip
            ))
        }
    }

    /// How a folder made at `url` is listed (#899 U4c-5): by the rule for
    /// its path inside the working folder, the one every later reader of
    /// its `createTree` derives from the op's path. Every item when the
    /// step has no working folder (it cannot be named then anyway).
    private func rule(forTreeAt url: URL) -> UndoTreeListing.Rule {
        guard let root = workingFolderURL, let path = UndoFolderPlaces.relativePath(of: url, under: root) else {
            return .everyItem
        }
        return UndoTreeListing.Rule.forPlace(path)
    }

    /// Records that a file kept true by a rule (`sectionFrontPage`) follows
    /// this step: written by its maintainer after the step, never as content.
    func keepsTheFrontPageTrue(of sectionNumber: Int, at url: URL) {
        planned.withLock { (plan: inout Planned) -> Void in
            for kept in plan.recomputeURLs where kept.url.standardizedFileURL == url.standardizedFileURL {
                return
            }
            plan.recomputeURLs.append((url: url, maintainer: "sectionFrontPage", section: sectionNumber))
        }
    }

    /// A page the action was asked for that is as it asked already, so
    /// nothing is planned for it: once the step is made, or
    /// `setAsideWhatIsRightAlready()` is called for want of one, an earlier
    /// change left part way no longer takes it back (`UndoLaterChange`).
    func isRightAlready(_ url: URL) {
        planned.withLock { (plan: inout Planned) -> Void in
            plan.foundRight.append(url)
        }
    }

    /// For an action that had nothing to change, and so makes no step. An
    /// outside assistant's has no place on the list, and does nothing.
    @concurrent
    func setAsideWhatIsRightAlready() async {
        let plan: Planned = copyOfThePlan()
        guard !maker.appendsNothing, let root = workingFolderURL else {
            return
        }
        UndoLaterChange.setAsideWhatIsRightAlready(plan.foundRightPaths(under: root), workingFolder: root)
    }

    // MARK: - Functions: reading through the plan

    /// The file's bytes as the step will leave them: planned, or on the disk.
    func readData(_ url: URL) -> Data? {
        let plan: Planned = copyOfThePlan()
        let key: String = plan.plannedKey(of: url)
        if let plannedData = plan.plannedAfter[key] {
            return plannedData
        }
        return try? Data(contentsOf: plan.placeOnDiskNow(url))
    }

    /// The file's text as the step will leave it, read the way the actions
    /// read a page (`String(contentsOf:encoding:)`, which drops a leading
    /// byte-order mark) when it is still the disk's.
    func readText(_ url: URL) -> String? {
        let plan: Planned = copyOfThePlan()
        let key: String = plan.plannedKey(of: url)
        if let plannedData = plan.plannedAfter[key] {
            guard let data = plannedData else {
                return nil
            }
            return String(data: data, encoding: .utf8)
        }
        return try? String(contentsOf: plan.placeOnDiskNow(url), encoding: .utf8)
    }

    /// `readText`, throwing as `String(contentsOf:)` does when the disk's
    /// file cannot be read.
    func readTextOrThrow(_ url: URL) throws -> String {
        let plan: Planned = copyOfThePlan()
        let key: String = plan.plannedKey(of: url)
        if let plannedData = plan.plannedAfter[key] {
            guard let data = plannedData, let text = String(data: data, encoding: .utf8) else {
                throw CocoaError(.fileReadNoSuchFile, userInfo: [NSFilePathErrorKey: url.path])
            }
            return text
        }
        return try String(contentsOf: plan.placeOnDiskNow(url), encoding: .utf8)
    }

    /// Whether a file will be there once the step is made.
    func fileExists(_ url: URL) -> Bool {
        let plan: Planned = copyOfThePlan()
        let key: String = plan.plannedKey(of: url)
        if let plannedData = plan.plannedAfter[key] {
            return plannedData != nil
        }
        return FileManager.default.fileExists(atPath: plan.placeOnDiskNow(url).path)
    }

    /// The `.md` files under a folder, at any depth, once the step is made:
    /// the disk's (`onDisk`, as a lister found them), without those the step
    /// removes, with those it makes, sorted by path as the listers sort.
    func markdownFiles(under folderURL: URL, onDisk: [URL]) -> [URL] {
        let plan: Planned = copyOfThePlan()
        var result: [URL] = []
        var seen: Set<String> = []
        for url in onDisk {
            let key: String = JournaledStep.key(of: url)
            if let plannedData = plan.plannedAfter[key], plannedData == nil {
                continue
            }
            seen.insert(key)
            result.append(url)
        }
        let folderPrefix: String = JournaledStep.key(of: folderURL) + "/"
        for key in plan.plannedOrder where !seen.contains(key) && key.hasPrefix(folderPrefix) {
            guard let url = plan.plannedURL[key], let plannedData = plan.plannedAfter[key], plannedData != nil else {
                continue
            }
            if url.pathExtension.lowercased() != "md" {
                continue
            }
            result.append(url)
        }
        result.sort(by: ClassPages.isInPathOrder)
        return result
    }

    /// One copy of everything planned, taken under the lock in one go: the
    /// readers above and `make()` work from it with no lock held (#1094).
    private func copyOfThePlan() -> Planned {
        return planned.withLock { (plan: inout Planned) -> Planned in
            return plan
        }
    }

    // MARK: - Functions: making it

    /// Reads the app's list OFF the main actor, so the step an action makes
    /// next, on the main actor, reads on from there instead of reading the
    /// whole list (100 to 380 ms at a year's 2 to 6 MB, the core review of
    /// U1's second round; `UndoFoldCache`). The director's ruling 8 on U1's
    /// third round: the window is never held for that read. Called by the
    /// runner before every tool, by Get Ready before its write, and by every
    /// sheet that makes a step while the teacher reads it (the links
    /// checklist, today's class and Not Today, the classes dated later, the
    /// class dates, Course Settings for How I Teach), unawaited, so the
    /// order of effects is unchanged. Nothing of the step waits on the main
    /// actor: a main-actor caller awaits `makeOffTheMainActor()`, and the
    /// lock (up to 2 s to begin and 10 s to finish) is waited for on the
    /// step's own thread (#899 u7-11; documentation 09).
    ///
    /// The list read is the one of the working folder at `root` (#899 M1),
    /// or the no-folder list when `root` is nil; a folder with no
    /// identifier yet has no list to read, and none is made for a reading.
    @concurrent
    static func readTheListAhead(forWorkingFolderAt root: URL?) async {
        JournaledStep.readAheadHook?()
        var journal: UndoJournal = UndoJournalLocation.noFolderJournal()
        if let root {
            guard let folderList = UndoJournalLocation.existingJournal(forWorkingFolderAt: root) else {
                return
            }
            journal = folderList
        }
        _ = try? journal.read()
    }

    /// `make()` for a caller on the main actor (#899 u7-11): the step is
    /// made on a thread of its own and the caller awaits its answer, which
    /// that thread gives through a continuation, exactly once. The list's
    /// lock is asked for as `make()` asks for it (the same kernel-queued
    /// `UndoLock` request, at most `lockWaitSeconds` to begin and
    /// `finishWaitSeconds` to finish live), so the window stays responsive
    /// for the whole of a live wait, and the caller's next effect comes after
    /// the step, as with `make()`. A thread, not a task: the waits never hold
    /// a thread of the cooperative pool. Since u7-11b-1 the assistant
    /// runner's step makers all await this; the sheets' and buttons' makers
    /// (u7-11b part 2), the steps writing the app's settings and the doors
    /// taking the lock themselves still call `make()` on the main actor
    /// (`windows-app/notes/899-u7-11-no-lock-wait.md` lists them). Once
    /// u7-11b is in, no caller on the main actor uses `make()`.
    ///
    /// The step goes to the thread as it is: it is `Sendable`, its plan under
    /// its own lock (#1094), so the compiler checks the hand-over. The caller
    /// plans it, then awaits this before it plans or reads it again.
    func makeOffTheMainActor() async throws {
        _ = try await makeOffTheMainActor(settlingARace: false)
    }

    /// `makeOffTheMainActor()`, for a caller that says what became of
    /// another program's change to the step's one file (#1068): the answer
    /// is nil when there was none.
    func makeOffTheMainActor(settlingARace: Bool) async throws -> UndoRaceLanding? {
        return try await onAThreadOfItsOwn {
            return try self.make(settlingARace: settlingARace)
        }
    }

    /// `makeOffTheMainActor()`, for a caller that says what became of another
    /// program's change to the one PAGE the step changes, whatever other
    /// files it holds (`whenAnotherProgramChangedAPage.onePageAlone`): the
    /// answer is nil when there was none.
    func makeOffTheMainActorSettlingARaceOnOnePage(_ settles: Bool) async throws -> UndoRaceOnOnePage? {
        return try await onAThreadOfItsOwn {
            var race: UndoRaceOnOnePage? = nil
            _ = try self.make(settlingARace: false, whenLeftPartWay: { (left: UndoLeftPartWay) -> Bool in
                race = settles ? left.settleARaceOnItsOnePage() : nil
                return race != nil
            })
            return race
        }
    }

    private func onAThreadOfItsOwn<Answer: Sendable>(
        _ makeTheStep: @escaping @Sendable () throws -> Answer?
    ) async throws -> Answer? {
        if isEmpty {
            return nil
        }
        return try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Answer?, Error>) in
            let thread: Thread = Thread {
                do {
                    let landing: Answer? = try makeTheStep()
                    continuation.resume(returning: landing)
                } catch {
                    continuation.resume(throwing: error)
                }
            }
            thread.name = "Plantoir: a step through the door"
            thread.start()
        }
    }

    /// Makes the step through the door: written down first, then every
    /// planned file staged and swapped in together. Throws, having written nothing, when the door refuses.
    /// Off the main actor only: a main-actor caller awaits
    /// `makeOffTheMainActor()`.
    func make() throws {
        _ = try make(settlingARace: false)
    }

    /// `make()`, for a caller that says what became of another program's
    /// change to the step's one file (`undo.rule.aRaceOnOneFile`, #1068): the
    /// answer is nil when there was none. Such a step is made and is on the
    /// Undo list like any other. `whenLeftPartWay` is given a step left part
    /// way while its list is still there, and answers whether it finished it.
    func make(
        settlingARace: Bool, whenLeftPartWay finishes: (UndoLeftPartWay) -> Bool = { (_: UndoLeftPartWay) in false }
    ) throws -> UndoRaceLanding? {
        // One copy of the plan, made from with no lock held (#1094): nothing
        // plans into a step while it is made.
        let plan: Planned = copyOfThePlan()
        if plan.isEmpty {
            return nil
        }
        // A step with no working folder holds external ops alone: anything
        // that names a path is refused before anything is written (#899
        // U4d-7a).
        if hasNoWorkingFolder && plan.plansAnythingThatNamesAPath {
            throw JournaledStepError.aStepWithNoWorkingFolderNamesAPath
        }
        // A step with no course is always made as ops: the files draft
        // carries a course, the ops draft may not (U4c-2).
        guard !plan.isMixed, let courseCode, let holds else {
            try makeAsOps(plan)
            return nil
        }
        guard let root = workingFolderURL, let changes = plan.recordableChanges(under: root) else {
            noteAPathThatCannotBeNamed()
            throw JournaledStepError.couldNotRecordTheStep
        }
        var recomputes: [UndoOp] = []
        for kept in plan.recomputeURLs {
            if let path = UndoFolderPlaces.relativePath(of: kept.url, under: root) {
                recomputes.append(UndoOp.recompute(path: path, maintainer: kept.maintainer, section: kept.section))
            }
        }
        var changedFiles: Int = 0
        for change in changes where change.before != change.after {
            changedFiles += 1
        }
        let draft: UndoStepDraft = UndoStepDraft(
            action: UndoAction(key: maker.actionKey, arguments: ["pageCount": String(changedFiles)]),
            madeBy: maker.madeBy,
            workingFolderURL: root,
            workingFolderPath: FolderIdentity.canonicalPath(root.path),
            course: courseCode,
            section: section,
            actionClass: "A",
            holds: holds,
            changes: changes,
            recomputes: recomputes,
            foundRight: plan.foundRightPaths(under: root)
        )
        // The step's own working folder's list (#899 M1), or, for a change
        // that appends nothing, a list of its own that is gone once it is
        // made (#899 M7).
        let journal: UndoJournal
        if maker.isOutsideUndo {
            journal = try listOutsideUndo(root: root)
        } else if maker.appendsNothing {
            journal = JournaledStep.listOfItsOwn()
        } else {
            guard let folderList = try? UndoJournalLocation.standardJournal(forWorkingFolderAt: root) else {
                throw JournaledStepError.couldNotRecordTheStep
            }
            journal = folderList
        }
        var leavesItsList: Bool = false
        defer {
            JournaledStep.removeIfItsOwn(journal, maker: maker, leavingItsList: leavesItsList)
        }
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(
            draft, in: journal, settlingARace: settlingARace,
            whenItCannotBegin: noteWhetherTheListHadRoom
        )
        leavesItsList = JournaledStep.leavesSomethingToSettle(outcome)
        switch outcome {
        case .applied(let seq):
            noteThatItWasMade(seq, in: journal)
            return nil
        case .changedNothing:
            return nil
        case .appliedOverAnotherChange(let seq, let landing):
            noteThatItWasMade(seq, in: journal)
            return landing
        case .inTheTrashWithoutAStep:
            // Only the door's trash call answers this (a step of moves and
            // writes never does); it was made, without a record, as above.
            return nil
        case .refused(let refusal):
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        case .leftPartWay(let refusal, let keptOriginals):
            let left: UndoLeftPartWay? = UndoLeftPartWay(
                in: journal, root: root, course: courseCode, section: section,
                changes: changes, keptOriginals: keptOriginals, isOnAListOfItsOwn: maker.appendsNothing && !maker.isOutsideUndo
            )
            if let left, finishes(left) {
                noteThatItWasMade(left.seq, in: journal)
                leavesItsList = false
                return nil
            }
            if maker.appendsNothing, let left, left.mayBePutBackSilently, left.settle(.everythingBack) != nil {
                // Its list goes with this call, so now is the only time; a
                // change outside Undo keeps its own, and is whole again now.
                leavesItsList = false
                throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
            }
            left?.remember()
            throw JournaledStepError.leftPartWay(
                refusal, fileName: JournaledStep.fileName(in: refusal), keptOriginals: keptOriginals
            )
        case .couldNotRecordTheStep:
            throw JournaledStepError.couldNotRecordTheStep
        case .anotherChangeIsUnderWay:
            throw JournaledStepError.anotherChangeIsUnderWay
        case .theListIsBusy:
            throw JournaledStepError.theListIsBusy
        case .couldNotFinish(let seq, let refusal):
            throw JournaledStepError.couldNotFinish(seq: seq, fileName: JournaledStep.fileName(in: refusal))
        case .notMade:
            throw JournaledStepError.notMade
        case .stoppedByATest:
            throw JournaledStepError.stoppedByATest
        }
    }

    /// Where a change that appends nothing (#899 M7: an outside
    /// assistant's) is made through the door: a list of its own in the
    /// temporary folder, never a working folder's, so the door that stages
    /// and swaps it is the one every step uses (no second write path) and
    /// nothing is added to the teacher's Undo list.
    static func listOfItsOwn() -> UndoJournal {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-change-\(UUID().uuidString)", isDirectory: true)
        return UndoJournal(folderURL: folder)
    }

    /// Where a change made outside Undo keeps its list (#1070). Refused,
    /// with nothing changed, when it cannot be made.
    private func listOutsideUndo(root: URL?) throws -> UndoJournal {
        guard let root else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        do {
            return try OutsideUndoLists.newList(forWorkingFolderAt: root)
        } catch {
            noteWhetherTheListHadRoom(error)
            throw JournaledStepError.couldNotRecordTheStep
        }
    }

    /// Whether the door left something a recovery has to settle, so the list
    /// of a change made outside Undo must stay.
    static func leavesSomethingToSettle(_ outcome: JournaledWriteOutcome) -> Bool {
        switch outcome {
        case .leftPartWay, .couldNotFinish, .stoppedByATest:
            return true
        default:
            return false
        }
    }

    /// Takes away a list of its own once its change is made. One of a change
    /// outside Undo stays while something of it is left part way.
    static func removeIfItsOwn(_ journal: UndoJournal, maker: UndoStepMaker, leavingItsList: Bool = false) {
        if maker.isOutsideUndo {
            let diesHere: Bool = UndoKillPoints.stopsHere(.beforeAnOutsideUndoListGoes)
            OutsideUndoLists.theChangeHasEnded(on: journal, leavingItsList: leavingItsList || diesHere)
            return
        }
        if maker.appendsNothing {
            try? FileManager.default.removeItem(at: journal.folderURL)
            UndoFoldCache.forgetAListGone(journal.folderURL)
        }
    }

    /// The action, its `pageCount` counting every file the step changes
    /// or moves. (A rollover's legacy marker is brought into the working
    /// folder before its step, `DeployCommand.moveTheLegacyMarkerIn`, so no
    /// argument says a marker was moved outside the step.)
    private func action(changedFiles: Int) -> UndoAction {
        return UndoAction(key: maker.actionKey, arguments: ["pageCount": String(changedFiles)])
    }

    /// A step holding moves or external ops (U3b), made through the door
    /// that takes every kind (`JournaledWrite.perform(ops:)`): its files as
    /// `editLine` or `writeFile` ops by the door's own rule, then its moves,
    /// then its external ops, then its `recompute` ops, under ONE begin, and
    /// all of it or none (the door plans the ops forward and swaps them in
    /// together, setting back what went in when a later change cannot).
    ///
    /// A list that cannot take the step, and a step that cannot be named (no
    /// working folder, a place through a link out of it), refuse before
    /// anything changes.
    ///
    /// A step with no working folder (#899 U4d-7a, `init(maker:)`) reaches
    /// here holding external ops alone (`make()` refused anything else), so
    /// it is named under no folder: its draft and begin carry no
    /// `workingFolder` and no identity file is read or written. Its planned
    /// files, moves and trees are all empty, so naming them under the file
    /// system's root (the root `UndoCheck.root` answers for such a step)
    /// names nothing.
    /// A page the change writes cannot be named inside the working folder
    /// (a course folder that is a link to somewhere outside it), so the step
    /// cannot be recorded and the change is refused before anything moves:
    /// #1083's line, the action's key and fixed words, never the path
    /// (Round 30).
    private func noteAPathThatCannotBeNamed() {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: JournaledStep.recordingAChange, step: JournaledStep.namingAPageInTheWorkingFolder,
            about: maker.actionKey, errorKind: nil, next: "The change is left as it was."
        )
        if let courseCode {
            ActivityTrail.note(.actionMetAnError, line, course: courseCode, section: section ?? 0)
        } else {
            ActivityTrail.note(.actionMetAnError, line)
        }
    }

    /// The action and the step of `noteAPathThatCannotBeNamed`'s line.
    static let recordingAChange: String = "recording a change"

    static let namingAPageInTheWorkingFolder: String = "naming a page in the working folder"

    /// Remembers whether the disk was full when the list could not take this
    /// step (`theListHadNoRoom`).
    private func noteWhetherTheListHadRoom(_ problem: Error) {
        let diskIsFull: Bool = FullDisk.isTheReason(for: problem)
        noRoomInTheList.withLock { (hadNoRoom: inout Bool) in
            hadNoRoom = diskIsFull
        }
    }

    private func noteThatItWasMade(_ seq: Int, in journal: UndoJournal) {
        madeAs.withLock { (made: inout UndoStepOnItsList?) in
            made = UndoStepOnItsList(seq: seq, list: journal)
        }
    }

    private func makeAsOps(_ plan: Planned) throws {
        let root: URL? = hasNoWorkingFolder ? nil : workingFolderURL
        let namingRoot: URL = root ?? URL(fileURLWithPath: "/", isDirectory: true)
        guard root != nil || hasNoWorkingFolder,
              let changes = plan.recordableChanges(under: namingRoot),
              let moveOps = plan.recordableMoves(under: namingRoot),
              let treeOps = plan.recordableTrees(under: namingRoot),
              let folderMoveOps = plan.recordableFolderMoves(under: namingRoot) else {
            noteAPathThatCannotBeNamed()
            throw JournaledStepError.couldNotRecordTheStep
        }
        var ops: [UndoOp] = []
        var blobs: [Data] = []
        var blobFiles: [UndoBlobFile] = []
        var takenIn: [String: URL] = [:]
        var changedFiles: Int = 0
        var changeIndex: Int = -1
        // A folder's move goes first: every edit inside it, named at its new
        // place, comes after it in the step and is carried by it (U4b,
        // `opKinds.wholeOps`' order).
        for op in folderMoveOps {
            ops.append(op)
            changedFiles += 1
        }
        // So does a file's move that carries an edit of its own (U4d-3).
        var movesAfterTheFiles: [UndoOp] = []
        for op in moveOps {
            if JournaledStep.moveCarriesAChange(op, in: changes) {
                ops.append(op)
                changedFiles += 1
            } else {
                movesAfterTheFiles.append(op)
            }
        }
        for change in changes {
            changeIndex += 1
            if change.before == change.after {
                continue
            }
            changedFiles += 1
            // A JSON file planned member by member: its `editJSON` ops, and
            // no blob (U4a).
            if let members = plan.plannedMembers[plan.plannedOrder[changeIndex]] {
                for member in members {
                    ops.append(UndoOp.editJSON(
                        path: change.relativePath, keyPath: member.keyPath, before: member.before, after: member.after
                    ))
                }
                continue
            }
            for op in JournaledWrite.ops(for: change) {
                ops.append(op)
                if op.knownKind != .writeFile {
                    continue
                }
                if let before = change.before {
                    blobs.append(before)
                }
                if let after = change.after {
                    blobs.append(after)
                }
            }
        }
        for op in movesAfterTheFiles {
            ops.append(op)
            changedFiles += 1
        }
        for tree in treeOps {
            ops.append(tree.op)
            changedFiles += 1
            for blob in tree.blobs {
                blobs.append(blob)
            }
            for blobFile in tree.blobFiles {
                blobFiles.append(blobFile)
            }
            if let stagedFolder = tree.takenInFrom, let path = tree.op.path {
                takenIn[path] = stagedFolder
            }
        }
        for op in plan.plannedExternals {
            ops.append(op)
        }
        for kept in plan.recomputeURLs {
            if let path = UndoFolderPlaces.relativePath(of: kept.url, under: namingRoot) {
                ops.append(UndoOp.recompute(path: path, maintainer: kept.maintainer, section: kept.section))
            }
        }
        // No folder, no folder path: the begin carries no `workingFolder`.
        var workingFolderPath: String? = nil
        if let root {
            workingFolderPath = FolderIdentity.canonicalPath(root.path)
        }
        var draft: UndoOpsDraft = UndoOpsDraft(
            action: action(changedFiles: changedFiles),
            madeBy: maker.madeBy,
            workingFolderURL: root,
            workingFolderPath: workingFolderPath,
            course: courseCode,
            section: section,
            actionClass: "A",
            holds: holds,
            ops: ops,
            blobs: blobs + plan.alreadyMadeBlobs,
            blobFiles: blobFiles,
            takenIn: takenIn,
            opsAlreadyMade: plan.alreadyMade
        )
        draft.scheduledDeployThatRan = plan.scheduledDeployThatRan
        if let root {
            draft.foundRight = plan.foundRightPaths(under: root)
        }
        // The step's own working folder's list, or the no-folder list for a
        // step with none (#899 M1).
        // A change that appends nothing: a list of its own (#899 M7).
        var journal: UndoJournal = UndoJournalLocation.noFolderJournal()
        if maker.isOutsideUndo {
            journal = try listOutsideUndo(root: root)
        } else if maker.appendsNothing {
            journal = JournaledStep.listOfItsOwn()
        } else if let root {
            guard let folderList = try? UndoJournalLocation.standardJournal(forWorkingFolderAt: root) else {
                throw JournaledStepError.couldNotRecordTheStep
            }
            journal = folderList
        }
        var leavesItsList: Bool = false
        defer {
            JournaledStep.removeIfItsOwn(journal, maker: maker, leavingItsList: leavesItsList)
        }
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(
            ops: draft, in: journal, places: plan.places,
            whenItCannotBegin: noteWhetherTheListHadRoom
        )
        leavesItsList = JournaledStep.leavesSomethingToSettle(outcome)
        switch outcome {
        case .applied(let seq), .appliedOverAnotherChange(let seq, _):
            noteThatItWasMade(seq, in: journal)
            return
        case .changedNothing:
            return
        case .inTheTrashWithoutAStep:
            // Only the door's trash call answers this (a step of moves and
            // writes never does); it was made, without a record, as above.
            return
        case .refused(let refusal):
            throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
        case .leftPartWay(let refusal, let keptOriginals):
            // Whole again at once when nothing but Plantoir's own is kept
            // beside its pages, as `make` does for a step of files alone.
            if maker.isOutsideUndo, let root, let courseCode {
                let left: UndoLeftPartWay? = UndoLeftPartWay(
                    in: journal, root: root, course: courseCode, section: section,
                    changes: changes, keptOriginals: keptOriginals, isOnAListOfItsOwn: false
                )
                if let left, left.mayBePutBackSilently, left.settle(.everythingBack) != nil {
                    leavesItsList = false
                    throw JournaledStepError.refused(refusal, fileName: JournaledStep.fileName(in: refusal))
                }
                left?.remember()
            }
            throw JournaledStepError.leftPartWay(
                refusal, fileName: JournaledStep.fileName(in: refusal), keptOriginals: keptOriginals
            )
        case .couldNotRecordTheStep:
            throw JournaledStepError.couldNotRecordTheStep
        case .anotherChangeIsUnderWay:
            throw JournaledStepError.anotherChangeIsUnderWay
        case .theListIsBusy:
            throw JournaledStepError.theListIsBusy
        case .couldNotFinish(let seq, let refusal):
            throw JournaledStepError.couldNotFinish(seq: seq, fileName: JournaledStep.fileName(in: refusal))
        case .notMade:
            throw JournaledStepError.notMade
        case .stoppedByATest:
            throw JournaledStepError.stoppedByATest
        }
    }

    /// The moves as ops inside the working folder, each place's path
    /// relative to it; nil when any cannot be named in a step.
    func recordableMoves(under root: URL) -> [UndoOp]? {
        let plan: Planned = copyOfThePlan()
        return plan.recordableMoves(under: root)
    }

    /// The folder moves as ops inside the working folder (U4b); nil when
    /// any cannot be named in a step.
    func recordableFolderMoves(under root: URL) -> [UndoOp]? {
        let plan: Planned = copyOfThePlan()
        return plan.recordableFolderMoves(under: root)
    }

    /// Each folder to make as a `createTree` op inside the working folder,
    /// with the blobs it needs; nil when any cannot be named in a step.
    func recordableTrees(
        under root: URL
    ) -> [(op: UndoOp, blobs: [Data], blobFiles: [UndoBlobFile], takenInFrom: URL?)]? {
        let plan: Planned = copyOfThePlan()
        return plan.recordableTrees(under: root)
    }

    /// Every planned file as a change inside the working folder, its before
    /// the bytes it held when it was FIRST planned; nil when any cannot be
    /// named in a step.
    func recordableChanges(under root: URL) -> [UndoFileChange]? {
        let plan: Planned = copyOfThePlan()
        return plan.recordableChanges(under: root)
    }

    // MARK: - Functions: helpers

    /// Plans one file. A page that is a link is planned at the file it
    /// leads to (`throughALink`, the default), unless its own place is
    /// already planned in this step.
    private func plan(_ data: Data?, at url: URL, throughALink: Bool = true) {
        var place: URL = url
        if throughALink {
            let ownKey: String = JournaledStep.key(of: url)
            let ownPlaceIsPlanned: Bool = planned.withLock { (plan: inout Planned) -> Bool in
                return plan.plannedURL[ownKey] != nil
            }
            if !ownPlaceIsPlanned {
                place = placeALinkLeadsTo(url)
            }
        }
        let key: String = JournaledStep.key(of: place)
        // Where to read the file's `before`, only when it is not planned yet.
        let placeToRead: URL? = planned.withLock { (plan: inout Planned) -> URL? in
            if plan.plannedURL[key] != nil {
                return nil
            }
            return plan.placeOnDiskNow(place)
        }
        // The disk is read with no lock held (#1094).
        var before: UndoItem? = nil
        var permissions: String? = nil
        if let placeToRead {
            before = UndoItem.read(at: placeToRead)
            permissions = UndoFilePermissions.read(at: placeToRead)
        }
        // Checked again under the lock: a file's `before` is what it held
        // when FIRST planned, even had another planner planned it meanwhile.
        planned.withLock { (plan: inout Planned) -> Void in
            if plan.plannedURL[key] == nil, let before {
                plan.plannedOrder.append(key)
                plan.plannedURL[key] = place
                plan.plannedBefore[key] = before
                plan.plannedPermissions[key] = permissions
            }
            plan.plannedAfter[key] = data
        }
    }

    /// The place a daily action writes for `url` (Russell's ruling on #899,
    /// 2026-11-25): the file a link leads to, followed link by link as
    /// U4a's Save follows one (`CourseConfiguration.fileALinkLeadsTo`, the
    /// folders above named as the caller named them), or `url` itself when
    /// it is not a link. A place carried by a planned folder move is named
    /// as the caller named it: the move decides where it is. From a copy of
    /// the plan, since following a link reads the disk.
    func placeALinkLeadsTo(_ url: URL) -> URL {
        let plan: Planned = copyOfThePlan()
        return plan.placeALinkLeadsTo(url)
    }

    /// One spelling per place, so a page planned twice is one file.
    static func key(of url: URL) -> String {
        return url.standardizedFileURL.path
    }

    /// The last part of the path a refusal names.
    static func fileName(in refusal: UndoRefusal) -> String {
        return (JournaledStep.path(in: refusal) as NSString).lastPathComponent
    }
}

// MARK: - The plan

extension JournaledStep {

    /// Everything a step has planned (#1094), held under the step's one lock
    /// (`planned`). A value: the step copies it out to read it, so making the
    /// step (`make()`) works from one copy, with no lock, exactly as it
    /// worked from the step's own fields before.
    nonisolated struct Planned: Sendable {

        // MARK: - Stored properties

        /// Each planned file's place, in the order first planned.
        var plannedOrder: [String] = []

        var plannedURL: [String: URL] = [:]

        /// The bytes each planned file is left holding (nil: removed).
        var plannedAfter: [String: Data?] = [:]

        /// What each planned file held when it was FIRST planned: the bytes the
        /// action's plan was built from. They are the step's `before`, so a file
        /// another program changed between planning and `make()` (an Obsidian
        /// edit, a page that appeared at a new page's place) refuses the step
        /// (`changedSince`) instead of being written over; a file that was not
        /// there is never written over either, even by `writePlainly`.
        var plannedBefore: [String: UndoItem] = [:]

        /// The permissions each planned file had when it was first planned,
        /// for one the step removes (#961); none for the plain ones.
        var plannedPermissions: [String: String] = [:]

        /// Each file planned with `writeNew`: recorded as absent before, so the
        /// door refuses rather than replaces one that is there.
        var mustBeNew: Set<String> = []

        /// Where the page of a file the step removes is written under its new
        /// name (`remove(_:nowAt:)`).
        var newPlaces: [String: URL] = [:]

        /// Files kept true by a rule, re-derived after the step
        /// (`undoJournal.opKinds.recompute`).
        var recomputeURLs: [(url: URL, maintainer: String, section: Int?)] = []

        /// Pages asked for and right already (`isRightAlready`): no part of
        /// the change, so they never make a plan one that holds something.
        var foundRight: [URL] = []

        /// Each file planned to be MOVED (U3b: the rollover's record fragments
        /// and markers), in the order planned: where it is, where it goes, the
        /// SHA-256 of its bytes when planned, and the kind of op it is: `move`,
        /// `moveApart` (a website record a deploy reads, which stands apart from
        /// the rest of the step with the other records, as a group: Russell's
        /// ruling of 2026-11-19 on Q3, the director's decision of 2026-11-20),
        /// or `setAside` (a leftover no deploy reads, which stands apart ALONE).
        var plannedMoves: [(from: URL, to: URL, sha: String, kind: UndoOpKind)] = []

        /// Each `external` op planned (U3b: the deploy set for later a rollover
        /// removes), in order.
        var plannedExternals: [UndoOp] = []

        /// Each op the action already made outside the door (#1071 D3a), in
        /// order (`recordAlreadyMade`).
        var alreadyMade: [UndoOp] = []

        /// #1071 D6: the deploy set for later whose run this step records; its
        /// Schedule Deploy step leaves the list as this step is made.
        var scheduledDeployThatRan: String?

        /// The blobs `alreadyMade` names.
        var alreadyMadeBlobs: [Data] = []

        /// Where the step's `external` ops read and write: the app's
        /// preferences and, given the action's launchd runner, its deploys set
        /// for later (`UndoAppPlaces`).
        var places: any UndoExternalPlaces = UndoAppPlaces()

        /// Each JSON file planned MEMBER BY MEMBER (U4a: `course_config.json`),
        /// by its key: the `editJSON` ops' key paths and values, in order. The
        /// file is still in `plannedOrder` with the bytes the members leave it
        /// holding (`plannedAfter`), so a step that cannot be recorded writes
        /// those bytes whole, all or none, exactly as the ops would have.
        var plannedMembers: [String: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)]] = [:]

        /// Each folder planned to be MADE with what is in it (U4a: Add folder's
        /// folder and its two pages), as one `createTree`, in the order planned.
        /// A folder TAKEN IN (#899 U4c-1: one already made on disk under a
        /// staged name) has `takenInFrom`, its staged place, and no `contents`:
        /// its files' bytes are read from the disk one at a time as the step is
        /// recorded, never held here.
        var plannedTrees: [(
            url: URL, listing: UndoTreeListing, contents: [String: Data], takenInFrom: URL?, rule: UndoTreeListing.Rule
        )] = []

        /// Each FOLDER planned to be moved whole (#899 U4b: Rename folder), in
        /// the order planned, with the SHA-256 of its listing when planned. A
        /// file planned at or inside a folder move's `to` is an edit the move
        /// carries (`undoJournal.opKinds.wholeOps`): its `before` is read where
        /// the file is now, under `from`, and its op goes after the move.
        var plannedFolderMoves: [(from: URL, to: URL, listingSha: String)] = []

        /// Each folder planned to be TAKEN OUT whose content a zip Plantoir has
        /// just made holds (#899 u7-3: Remove Course and Remove Section), as
        /// one `removeTree` carrying `heldBy` (u7-2), in the order planned. The
        /// list keeps only the folder's listing; Undo makes it from the zip.
        var plannedHeldRemovals: [(
            url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, zip: URL, identity: UndoFileIdentity, inZip: String,
            leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]
        )] = []

        /// Each folder already made on disk planned to be TAKEN IN whose
        /// content a zip Plantoir made holds (#899 u7-4: Restore from Archived),
        /// as one `createTree` carrying `heldBy`, in the order planned. The list
        /// keeps only the folder's listing; Redo makes it again from the zip.
        var plannedHeldTakeIns: [(
            url: URL, listing: UndoTreeListing, rule: UndoTreeListing.Rule, stagedURL: URL,
            zipPath: URL, identity: UndoFileIdentity, inZip: String
        )] = []

        /// Each folder planned to be REPLACED by a staged folder at one place
        /// (#899 u7-7b: Replace Reference Course), as one u7-7a replacement
        /// pair: a `removeTree` held by a zip Plantoir has just made, then the
        /// staged folder's `createTree`, adjacent, in the order planned.
        var plannedReplacements: [(
            url: URL, rule: UndoTreeListing.Rule,
            removal: (listing: UndoTreeListing, zip: URL, identity: UndoFileIdentity, inZip: String,
                      leftOut: (zip: URL, identity: UndoFileIdentity)?, addOns: [String]),
            creation: (listing: UndoTreeListing, stagedURL: URL)
        )] = []

        // MARK: - Computed properties

        /// Whether nothing has been planned.
        var isEmpty: Bool {
            return plannedOrder.isEmpty && plannedMoves.isEmpty && plannedExternals.isEmpty && plannedTrees.isEmpty
                && plannedFolderMoves.isEmpty && plannedHeldRemovals.isEmpty && plannedHeldTakeIns.isEmpty
                && plannedReplacements.isEmpty && alreadyMade.isEmpty
        }

        /// Whether the step holds a move, an external op, a JSON file planned
        /// member by member or a folder to make, and so is made as ops
        /// (`JournaledWrite.perform(ops:)`) rather than as files.
        var isMixed: Bool {
            return !plannedMoves.isEmpty || !plannedExternals.isEmpty || !plannedMembers.isEmpty || !plannedTrees.isEmpty
                || !plannedFolderMoves.isEmpty || !plannedHeldRemovals.isEmpty || !plannedHeldTakeIns.isEmpty
                || !plannedReplacements.isEmpty || !alreadyMade.isEmpty
        }

        /// Whether anything planned names a path: a file, a move, a folder to
        /// make or move, or a file kept true by a rule. Everything but an
        /// `external` op does.
        var plansAnythingThatNamesAPath: Bool {
            return !plannedOrder.isEmpty || !plannedMoves.isEmpty || !plannedTrees.isEmpty
                || !plannedFolderMoves.isEmpty || !recomputeURLs.isEmpty || !plannedHeldRemovals.isEmpty
                || !plannedHeldTakeIns.isEmpty || !plannedReplacements.isEmpty || !alreadyMade.isEmpty
        }

        // MARK: - Functions

        /// Where a place is on the disk while the step is planned: under a
        /// planned folder move's `from` when the place is at or inside its `to`
        /// (U4b), else the place itself.
        func placeOnDiskNow(_ url: URL) -> URL {
            // The place's own String, never through a URL, so a place found
            // inside a move keeps its bytes (#899 U4d-0b).
            let path: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: url.path))
            for move in plannedFolderMoves {
                // At or inside `to` by the one comparison (`UndoOp.partInside`,
                // without regard to case), as `moveCarries` judges the step
                // (review 1 of U4b2-9, L2).
                let movedTo: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: move.to.path))
                guard let inside = UndoOp.partInside(movedTo, of: path) else {
                    continue
                }
                if inside.isEmpty {
                    return move.from
                }
                return UndoPlacePath.url(root: move.from, relative: inside)
            }
            // A file's own move (#899 U4d-3): the file planned at its `to` is
            // where its `from` is now, by the same one comparison.
            for move in plannedMoves where move.kind == .move {
                let movedTo: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: move.to.path))
                if UndoOp.partInside(movedTo, of: path) == "" {
                    return move.from
                }
            }
            return url
        }

        /// The path a step names for a place, inside the working folder: a
        /// place at or inside a planned folder move's `to` is named from the
        /// folder above `to`, with `to`'s own spelling, so a capitalisation-only
        /// rename (`Media` to `media`) is not named by the spelling the disk
        /// lists now (`realpath` would give `Media`).
        func namedPath(of url: URL, under root: URL) -> String? {
            // Both sides from the Strings' own parts, never through a URL, so
            // the part inside a moved folder keeps its bytes (the review of
            // U4d-0, MEDIUM 1), as `placeOnDiskNow` does.
            let path: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: url.path))
            for move in plannedFolderMoves {
                let movedTo: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: move.to.path))
                guard let inside = UndoOp.partInside(movedTo, of: path) else {
                    continue
                }
                // The String's own parts, never the URL's (#899 U4d-0a).
                let toPath: String = move.to.path
                guard let above = UndoPlacePath.relative(of: UndoPlacePath.parent(of: toPath), under: root) else {
                    return nil
                }
                let named: String = above + "/" + UndoPlacePath.lastPart(of: toPath)
                return inside.isEmpty ? named : named + "/" + inside
            }
            // A file's own move (U4d-3): its `to`, and an edit planned there, are
            // named with `to`'s own last part, so a capitalisation-only rename
            // ("Unit 1, Day 1.md" to "unit 1, Day 1.md") is not named by the
            // spelling the disk lists now.
            for move in plannedMoves where move.kind == .move {
                let toPath: String = UndoPlacePath.path(fromParts: UndoPlacePath.parts(of: move.to.path))
                if UndoOp.partInside(toPath, of: path) != "" {
                    continue
                }
                guard let above = UndoPlacePath.relative(of: UndoPlacePath.parent(of: toPath), under: root) else {
                    return nil
                }
                return above + "/" + UndoPlacePath.lastPart(of: toPath)
            }
            return UndoFolderPlaces.relativePath(of: url, under: root)
        }

        /// The place a daily action writes for `url` (Russell's ruling on #899,
        /// 2026-11-25): the file a link leads to, followed link by link as
        /// U4a's Save follows one (`CourseConfiguration.fileALinkLeadsTo`, the
        /// folders above named as the caller named them), or `url` itself when
        /// it is not a link. A place carried by a planned folder move is named
        /// as the caller named it: the move decides where it is.
        func placeALinkLeadsTo(_ url: URL) -> URL {
            if placeOnDiskNow(url) != url {
                return url
            }
            return CourseConfiguration.fileALinkLeadsTo(url)
        }

        /// The pages right already, each named as its op would name it.
        func foundRightPaths(under root: URL) -> [String] {
            var paths: [String] = []
            for url in foundRight {
                if let path = namedPath(of: placeALinkLeadsTo(url), under: root), !paths.contains(path) {
                    paths.append(path)
                }
            }
            return paths
        }

        /// The key a read finds a planned file by: `url`'s own when it is
        /// planned, else the file a link at `url` leads to.
        func plannedKey(of url: URL) -> String {
            let key: String = JournaledStep.key(of: url)
            if plannedAfter[key] != nil {
                return key
            }
            return JournaledStep.key(of: placeALinkLeadsTo(url))
        }

        /// The moves as ops inside the working folder, each place's path
        /// relative to it; nil when any cannot be named in a step.
        func recordableMoves(under root: URL) -> [UndoOp]? {
            var result: [UndoOp] = []
            for planned in plannedMoves {
                // A file's own move names its `to` as `namedPath` does (U4d-3).
                let toNamed: String? = planned.kind == .move
                    ? namedPath(of: planned.to, under: root)
                    : UndoFolderPlaces.relativePath(of: planned.to, under: root)
                guard let from = UndoFolderPlaces.relativePath(of: planned.from, under: root), let to = toNamed else {
                    return nil
                }
                switch planned.kind {
                case .moveApart:
                    result.append(UndoOp.moveFileApart(from: from, to: to, sha: planned.sha))
                case .setAside:
                    result.append(UndoOp.setFileAside(from: from, to: to, sha: planned.sha))
                default:
                    result.append(UndoOp.moveFile(from: from, to: to, sha: planned.sha))
                }
            }
            return result
        }

        /// The folder moves as ops inside the working folder (U4b); nil when
        /// any cannot be named in a step.
        func recordableFolderMoves(under root: URL) -> [UndoOp]? {
            var result: [UndoOp] = []
            for planned in plannedFolderMoves {
                guard let from = UndoFolderPlaces.relativePath(of: planned.from, under: root), let to = namedPath(of: planned.to, under: root) else {
                    return nil
                }
                result.append(JournaledStep.folderMoveOp(from: from, to: to, planned: planned))
            }
            return result
        }

        /// Each folder to make as a `createTree` op inside the working folder,
        /// with the blobs it needs (its listing and every file's bytes); nil
        /// when any cannot be named in a step. A folder taken in (U4c-1) gives
        /// its files as `blobFiles`, read from the staged folder one at a time
        /// as the begin is written, and names its staged place.
        func recordableTrees(
            under root: URL
        ) -> [(op: UndoOp, blobs: [Data], blobFiles: [UndoBlobFile], takenInFrom: URL?)]? {
            var result: [(op: UndoOp, blobs: [Data], blobFiles: [UndoBlobFile], takenInFrom: URL?)] = []
            for tree in plannedTrees {
                // Recorded only where the op's path gives the rule it was read by.
                guard let path = UndoFolderPlaces.relativePath(of: tree.url, under: root),
                      UndoTreeListing.Rule.forPlace(path) == tree.rule else {
                    return nil
                }
                // The listing read when the step was planned, never one read now.
                let listing: UndoTreeListing = tree.listing
                var blobs: [Data] = [listing.data]
                var blobFiles: [UndoBlobFile] = []
                for listedFile in listing.files {
                    if let stagedFolder = tree.takenInFrom {
                        blobFiles.append(UndoBlobFile(
                            sha: listedFile.sha, url: stagedFolder.appendingPathComponent(listedFile.path), place: path
                        ))
                    } else if let data = tree.contents[listedFile.path] {
                        blobs.append(data)
                    }
                }
                result.append((
                    op: UndoOp.tree(.createTree, path: path, listing: listing),
                    blobs: blobs, blobFiles: blobFiles, takenInFrom: tree.takenInFrom
                ))
            }
            // A folder taken in whose content its zip holds (#899 u7-4): the
            // listing alone is kept, its files are the zip's; forward, the
            // staged folder goes in by one rename.
            for takeIn in plannedHeldTakeIns {
                guard let path = UndoFolderPlaces.relativePath(of: takeIn.url, under: root),
                      UndoTreeListing.Rule.forPlace(path) == takeIn.rule,
                      let zipPath = UndoFolderPlaces.relativePath(of: takeIn.zipPath, under: root) else {
                    return nil
                }
                var op: UndoOp = UndoOp.tree(.createTree, path: path, listing: takeIn.listing)
                op.blobs = [takeIn.listing.sha]
                op.heldBy = UndoHeldBy(zip: zipPath, identity: takeIn.identity, inZip: takeIn.inZip)
                result.append((op: op, blobs: [takeIn.listing.data], blobFiles: [], takenInFrom: takeIn.stagedURL))
            }
            // A folder taken out whose content its zip holds (#899 u7-3): the
            // listing alone is kept, its files are the zip's.
            for removal in plannedHeldRemovals {
                guard let path = UndoFolderPlaces.relativePath(of: removal.url, under: root),
                      UndoTreeListing.Rule.forPlace(path) == removal.rule,
                      let zipPath = UndoFolderPlaces.relativePath(of: removal.zip, under: root) else {
                    return nil
                }
                var op: UndoOp = UndoOp.tree(.removeTree, path: path, listing: removal.listing)
                op.blobs = [removal.listing.sha]
                var heldBy: UndoHeldBy = UndoHeldBy(zip: zipPath, identity: removal.identity, inZip: removal.inZip)
                if let leftOut = removal.leftOut {
                    guard let leftOutPath = UndoFolderPlaces.relativePath(of: leftOut.zip, under: root) else {
                        return nil
                    }
                    heldBy.leftOut = UndoHeldLeftOut(zip: leftOutPath, identity: leftOut.identity)
                }
                if !removal.addOns.isEmpty {
                    heldBy.addOns = removal.addOns
                }
                op.heldBy = heldBy
                result.append((op: op, blobs: [removal.listing.data], blobFiles: [], takenInFrom: nil))
            }
            // A folder replaced by a staged one (#899 u7-7b): the pair, its
            // removal held by its zip and its creation's files read from the
            // staged folder, adjacent and in that order.
            for replacement in plannedReplacements {
                guard let path = UndoFolderPlaces.relativePath(of: replacement.url, under: root),
                      UndoTreeListing.Rule.forPlace(path) == replacement.rule,
                      let zipPath = UndoFolderPlaces.relativePath(of: replacement.removal.zip, under: root) else {
                    return nil
                }
                var removal: UndoOp = UndoOp.tree(.removeTree, path: path, listing: replacement.removal.listing)
                removal.blobs = [replacement.removal.listing.sha]
                var heldBy: UndoHeldBy = UndoHeldBy(
                    zip: zipPath, identity: replacement.removal.identity, inZip: replacement.removal.inZip
                )
                if let leftOut = replacement.removal.leftOut {
                    guard let leftOutPath = UndoFolderPlaces.relativePath(of: leftOut.zip, under: root) else {
                        return nil
                    }
                    heldBy.leftOut = UndoHeldLeftOut(zip: leftOutPath, identity: leftOut.identity)
                }
                if !replacement.removal.addOns.isEmpty {
                    heldBy.addOns = replacement.removal.addOns
                }
                removal.heldBy = heldBy
                result.append((op: removal, blobs: [replacement.removal.listing.data], blobFiles: [], takenInFrom: nil))
                let newListing: UndoTreeListing = replacement.creation.listing
                var blobFiles: [UndoBlobFile] = []
                for listedFile in newListing.files {
                    blobFiles.append(UndoBlobFile(
                        sha: listedFile.sha,
                        url: replacement.creation.stagedURL.appendingPathComponent(listedFile.path),
                        place: path
                    ))
                }
                result.append((
                    op: UndoOp.tree(.createTree, path: path, listing: newListing),
                    blobs: [newListing.data], blobFiles: blobFiles, takenInFrom: replacement.creation.stagedURL
                ))
            }
            return result
        }

        /// Every planned file as a change inside the working folder, its before
        /// the bytes it held when it was FIRST planned (`plannedBefore`, never a
        /// second read now); nil when any cannot be named in a step.
        func recordableChanges(under root: URL) -> [UndoFileChange]? {
            var result: [UndoFileChange] = []
            for key in plannedOrder {
                guard let url = plannedURL[key], let after = plannedAfter[key] else {
                    continue
                }
                guard let relative = namedPath(of: url, under: root) else {
                    return nil
                }
                if mustBeNew.contains(key) {
                    result.append(UndoFileChange(relativePath: relative, before: nil, after: after))
                    continue
                }
                // As it was when planned, never re-read here (the first review
                // of U3a, MEDIUM 2): re-reading at `make()` took in whatever
                // another program wrote meanwhile as the step's before, and the
                // door then wrote over it.
                switch plannedBefore[key] ?? UndoItem.read(at: url) {
                case .absent:
                    result.append(UndoFileChange(relativePath: relative, before: nil, after: after))
                case .file(let data):
                    var change: UndoFileChange = UndoFileChange(
                        relativePath: relative, before: data, after: after, permissions: plannedPermissions[key]
                    )
                    // A name another page took since is that page's file now.
                    if after == nil, let newURL = newPlaces[key] {
                        change.newPlace = namedPath(of: newURL, under: root)
                    }
                    result.append(change)
                case .notAFile, .unreadable:
                    return nil
                }
            }
            return result
        }
    }
}

/// A place inside a working folder, as a step names it.
nonisolated enum UndoFolderPlaces {

    // MARK: - Functions

    /// The path inside the working folder, with forward slashes, or nil.
    /// Both sides have their links resolved the same way, so a folder
    /// reached through `/var` or a linked folder is still the same folder
    /// (the core review of U1: a differently spelled root recorded nothing).
    ///
    /// Read from `url.path` once and worked on as a String
    /// (`UndoPlacePath.relative`, #899 U4d-0a), so a name keeps the bytes
    /// the caller gave it (`undo.namesAreBytes`).
    static func relativePath(of url: URL, under root: URL) -> String? {
        return UndoPlacePath.relative(of: url.path, under: root)
    }

    /// A place inside `folder` spelled the one way, its links resolved only
    /// ABOVE the folder (U4b2-12; review 2 of U4b2-11, LOW B): the folder's
    /// own path made canonical (`canonicalPath`, so `/var` and
    /// `/private/var` are one), then every part of `url` below it as written.
    /// A link inside the folder, a linked page or a linked folder, keeps its
    /// own place and is never replaced by its target's. The part below is
    /// found by walking up `url` to the first folder whose canonical path is
    /// `folder`'s; nil when `url` is not inside it.
    static func placeResolvingOnlyAbove(_ folder: URL, of url: URL) -> String? {
        let folderPath: String = canonicalPath(of: folder)
        var placeParts: [String] = UndoPlacePath.parts(of: url.path)
        var below: [String] = []
        while !placeParts.isEmpty {
            below.insert(placeParts.removeLast(), at: 0)
            if UndoPlacePath.canonical(UndoPlacePath.path(fromParts: placeParts)) == folderPath {
                var resolved: String = folderPath
                for part in below {
                    resolved = UndoPlacePath.join(root: resolved, relative: part)
                }
                return resolved
            }
        }
        return nil
    }

    /// A path with every link resolved, for a file that may not exist yet:
    /// its deepest existing folder is resolved by `realpath`, and the parts
    /// below it are added back as written. Foundation's
    /// `resolvingSymlinksInPath` resolves nothing in a path that does not
    /// exist, so a section whose front page is not there yet, reached
    /// through a linked folder, fell outside its own working folder and its
    /// `recompute` op was not recorded (measured in U1's third round).
    static func canonicalPath(of url: URL) -> String {
        return UndoPlacePath.canonical(url.path)
    }
}

/// A file kept true by a rule (`undoJournal.opKinds.recompute`), written by
/// its maintainer: the section's front page, repointed at its newest visible
/// class after a publish, a re-date or the start of the year. Never content
/// of a step: the step that set it off names it as a `recompute` op, and an
/// Undo or a Redo re-derives it from the pages as they then stand
/// (`UndoSectionFrontPage`), so its write is the rule's, through here.
nonisolated enum UndoKeptFiles {

    // MARK: - Functions

    /// Writes the maintainer's text in place, as the front page was always
    /// written (`String.write`, atomically).
    static func write(_ text: String, to url: URL) throws {
        try text.write(to: url, atomically: true, encoding: .utf8)
    }
}

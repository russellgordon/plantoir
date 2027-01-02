import Foundation

/// A work lease an Undo or Redo of a step takes while it runs (#899 u7-12,
/// `shared-rules.json` → `undo.holdCases`): the step's `holds`
/// (`undoJournal.stepKeys.holds`) names it, or, for a step with no course,
/// each course folder the step removes or brings back does (#1127, #1002).
/// A Rename Course's step takes one for each of its two codes (#1193).
nonisolated struct UndoStepLease: Equatable, Sendable {

    // MARK: - Stored properties

    /// The working folder, in the disk's own spelling.
    let folderPath: String

    let courseCode: String

    /// The section, or nil for the whole course.
    let section: Int?

    // MARK: - Functions

    /// The leases `step` names, taken all or none: `section`, that section
    /// of its course; `course` (or a section step with no section), the
    /// whole course; for a Rename Course, the whole course under its old code
    /// and its new one (#1193); for a step with no course, the whole of every
    /// course its tree ops take out or bring back (#1127, #1002). None for a
    /// folder that cannot be reached.
    static func of(_ step: UndoStep, resolveRoot: (UndoWorkingFolder) -> URL?) -> [UndoStepLease] {
        guard let course = step.course else {
            return ofEveryCourseMoved(by: step, resolveRoot: resolveRoot)
        }
        guard let folder = step.workingFolder, let root = resolveRoot(folder) else {
            return []
        }
        var section: Int? = nil
        if step.holds == "section", let stepSection = step.section, stepSection > 0 {
            section = stepSection
        }
        let folderPath: String = FolderIdentity.canonicalPath(root.path)
        var leases: [UndoStepLease] = [UndoStepLease(folderPath: folderPath, courseCode: course.uppercased(), section: section)]
        // Its course is the new code alone, and the course is under the old
        // one whenever the rename is undone.
        if let codes = BuildOutputLocation.codesOfARename(step.ops) {
            for code in [codes.old, codes.new] {
                let lease: UndoStepLease = UndoStepLease(folderPath: folderPath, courseCode: code.uppercased(), section: nil)
                if !leases.contains(lease) {
                    leases.append(lease)
                }
            }
        }
        return leases
    }

    /// The whole-course lease of each course a step with no course removes or
    /// brings back.
    private static func ofEveryCourseMoved(by step: UndoStep, resolveRoot: (UndoWorkingFolder) -> URL?) -> [UndoStepLease] {
        let courses: [String] = coursesMoved(byAStepWithNoCourse: step)
        if courses.isEmpty {
            return []
        }
        guard let folder = step.workingFolder, let root = resolveRoot(folder) else {
            return []
        }
        let folderPath: String = FolderIdentity.canonicalPath(root.path)
        var leases: [UndoStepLease] = []
        for course in courses {
            let lease: UndoStepLease = UndoStepLease(folderPath: folderPath, courseCode: course.uppercased(), section: nil)
            if !leases.contains(lease) {
                leases.append(lease)
            }
        }
        return leases
    }

    /// The course folders (`courses/<name>`) a step with no course names in
    /// its `removeTree` ops (Remove Group: its Redo takes them out and its Undo
    /// brings them back, #1127) and its `createTree` ops (Restore on a group in
    /// Archived, the other way round, #1002), in the step's order. None for a
    /// step with a course, whose own `holds` says what it takes.
    static func coursesMoved(byAStepWithNoCourse step: UndoStep) -> [String] {
        if step.course != nil {
            return []
        }
        var courses: [String] = []
        for op in step.ops where op.knownKind == .removeTree || op.knownKind == .createTree {
            if let path = op.path, let course = UndoMenuJudgedAnswer.courseFolderName(path) {
                courses.append(course)
            }
        }
        return courses
    }

    /// `of(_:resolveRoot:)` off the main actor: finding the working folder
    /// reads the disk.
    @concurrent
    static func readOffTheMainActor(
        _ step: UndoStep, resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> [UndoStepLease] {
        return of(step, resolveRoot: resolveRoot)
    }

    /// True when work on `courseCode` in `folderPath` (of `section`, or of
    /// the whole course when nil) and this lease cannot both go ahead.
    func meets(folderPath otherFolder: String, courseCode otherCourse: String, section otherSection: Int?) -> Bool {
        if otherCourse.uppercased() != courseCode {
            return false
        }
        if !FolderIdentity.isSameFolder(otherFolder, folderPath) {
            return false
        }
        guard let section, let otherSection else {
            return true
        }
        return section == otherSection
    }
}

/// What this copy of Plantoir is doing to courses right now, read on the main
/// actor, so an Undo's answer can be judged off it.
nonisolated struct UndoHoldsInThisCopy: Equatable, Sendable {

    // MARK: - Stored properties

    /// Each piece of work, as the lease it would stand in the way of.
    var held: [UndoStepLease] = []

    // MARK: - Computed properties

    static var nothing: UndoHoldsInThisCopy {
        return UndoHoldsInThisCopy()
    }

    // MARK: - Functions

    /// Every preview build, deploy, whole-course restore, copy of a course
    /// being zipped, rename (Rename Course, Rename folder, Rename Unit
    /// Word), working in-app assistant and Undo or Redo of this copy, now.
    /// A preview that is up and only being looked at is not among them
    /// (#899 M4, Round 26): it serves pages already built and reads none of
    /// the course's files until the teacher asks for it again, so settings
    /// changed in one window can be undone from a second one previewing.
    /// `excluding` is every lease an Undo has just taken, each left out
    /// once, so the look after taking does not find the Undo itself.
    @MainActor static func now(excluding: [UndoStepLease] = []) -> UndoHoldsInThisCopy {
        var found: UndoHoldsInThisCopy = UndoHoldsInThisCopy()
        for build in CourseActivity.activePreviewBuilds {
            found.add(build.folderPath, build.courseCode, build.sectionNumber)
        }
        for publish in CourseActivity.activePublishes {
            found.add(publish.folderPath, publish.courseCode, publish.sectionNumber)
        }
        for restore in CourseActivity.activeRestores {
            found.add(restore.folderPath, restore.courseCode, nil)
        }
        // A course being copied into a backup, or zipped before a restore or
        // a removal, holds the whole course (#351: busy for every reader), so
        // the copy never catches a half-moved section (#899 u7-12b).
        for copy in CourseActivity.activeCopies {
            found.add(copy.folderPath, copy.courseCode, nil)
        }
        // A Rename Course holds a record for each code, old and new; a
        // Rename folder one for its course.
        for rename in CourseActivity.store.activeFolderRenames {
            found.add(rename.folderPath, rename.courseCode, nil)
        }
        // A Rename Unit Word holds its course (#899 M2, the sweep of tree
        // 31, item 5), as its claim bars the course's other changes.
        for rename in CourseActivity.store.activeUnitWordRenames {
            found.add(rename.folderPath, rename.courseCode, nil)
        }
        // A change of a whole course made outside Undo (#1070).
        for change in CourseActivity.activeChangesOutsideUndo {
            found.add(change.folderPath, change.courseCode, nil)
        }
        if let assistant = AssistActivity.active,
           AssistActivity.isWorking(folderPath: assistant.folderPath, courseCode: assistant.courseCode, sectionNumber: assistant.sectionNumber) {
            found.add(assistant.folderPath, assistant.courseCode, assistant.sectionNumber)
        }
        var toLeaveOut: [UndoStepLease] = excluding
        for move in CourseActivity.activeUndoMoves {
            if let place = toLeaveOut.firstIndex(of: move) {
                toLeaveOut.remove(at: place)
                continue
            }
            found.held.append(move)
        }
        return found
    }

    /// One piece of work: a section of 0 or less, or none, is the course.
    mutating func add(_ folderPath: String, _ courseCode: String, _ section: Int?) {
        var heldSection: Int? = nil
        if let section, section > 0 {
            heldSection = section
        }
        held.append(UndoStepLease(folderPath: FolderIdentity.canonicalPath(folderPath), courseCode: courseCode.uppercased(), section: heldSection))
    }
}

/// Whether a step's lease is held by anything else.
nonisolated enum UndoLeaseCheck {

    // MARK: - Functions

    /// True when any of `leases` is held: a step takes all of its leases or
    /// none, so one held course is enough (#1127).
    static func isAnyHeld(_ leases: [UndoStepLease], inThisCopy: UndoHoldsInThisCopy, ownPID: Int32 = getpid()) -> Bool {
        for lease in leases where isHeld(lease, inThisCopy: inThisCopy, ownPID: ownPID) {
            return true
        }
        return false
    }

    /// True when `lease` is held by this copy's own work (`inThisCopy`) or
    /// by another live program's lease file of any kind but a preview.
    static func isHeld(_ lease: UndoStepLease, inThisCopy: UndoHoldsInThisCopy, ownPID: Int32 = getpid()) -> Bool {
        for work in inThisCopy.held where lease.meets(folderPath: work.folderPath, courseCode: work.courseCode, section: work.section) {
            return true
        }
        // Another program's lease of any kind but a preview: a build, a deploy,
        // or an assistant's session (which names no sections, so it holds
        // the whole course). One that names no sections holds every one.
        let coursesDirectory: URL = URL(fileURLWithPath: lease.folderPath, isDirectory: true)
            .appendingPathComponent("courses", isDirectory: true)
        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(
            courseCode: lease.courseCode, coursesDirectory: coursesDirectory, ownPID: ownPID
        )
        for holding in holdings where holding.holds(section: lease.section) {
            // A preview only up holds nothing, there as here (#899 M4); its
            // build is a build lease.
            if holding.kind.lowercased() == WorkLeaseFiles.previewKind {
                continue
            }
            return true
        }
        return false
    }
}

/// An Undo or Redo as the app runs it: every lease of the step taken for as
/// long as the move runs, all or none, through `CourseActivity` and so
/// `WorkLeaseRegistry`, and let go however it ends.
@MainActor
enum UndoLeaseTaking {

    // MARK: - Stored properties

    /// A test's seam between the judging and the take (#899 u7-12b): what
    /// it does lands in the gap the look after taking exists for.
    static var afterTheJudging: (() -> Void)? = nil

    // MARK: - Functions

    static func move(
        _ direction: UndoDirection,
        in journal: UndoJournal,
        named: UndoJudgedStep = .notJudged,
        ownPID: Int32 = getpid(),
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) async -> UndoOutcome {
        // 0. Recovery first, holding what it moves (#899 u7-10c, LOW 1):
        // a dead process's newest step is settled before the judging, so
        // the step judged is the step the move finds, and its lease is the
        // one taken.
        await UndoRecoveryLeases.recoverHolding(journal, resolveRoot: resolveRoot, places: places)
        // 1. What the menu would answer now, judged off the main actor.
        let answer: UndoAvailability = await judge(
            direction, in: journal, inThisCopy: UndoHoldsInThisCopy.now(), ownPID: ownPID, resolveRoot: resolveRoot
        )
        if let afterTheJudging {
            afterTheJudging()
        }
        // The step the menu named alone (#899 u7-14c, MEDIUM 4): when the
        // newest step is another, nothing moves and the menu is read again,
        // so the teacher chooses from a true title.
        if case .numbered(let namedSeq) = named, case .step(let record) = answer, record.step.seq != namedSeq {
            return .anotherChangeIsUnderWay
        }
        var leases: [UndoStepLease] = []
        var judged: UndoJudgedStep = .noStep
        switch answer {
        case .heldElsewhere:
            // Taken between the menu and the choice: the backstop.
            return .anotherChangeIsUnderWay
        case .step(let record):
            leases = await UndoStepLease.readOffTheMainActor(record.step, resolveRoot: resolveRoot)
            judged = .numbered(record.step.seq)
        default:
            // Nothing to take: the move gives its own answer, and finds
            // no step either, or answers that another change is under way.
            leases = []
        }
        // 2. Take, then look again with nothing awaited between but the read.
        // All or none: one held lets every one go (#1127).
        if !leases.isEmpty {
            for lease in leases {
                CourseActivity.beginUndoMove(lease)
            }
            let others: UndoHoldsInThisCopy = UndoHoldsInThisCopy.now(excluding: leases)
            let heldNow: Bool = await lookAgain(leases, inThisCopy: others, ownPID: ownPID)
            if heldNow {
                for lease in leases {
                    CourseActivity.endUndoMove(lease)
                }
                return .anotherChangeIsUnderWay
            }
        }
        // 2b. A web host's live version read now, under the step's lease and
        // before the list's lock is taken (#1071 D4a's review, MEDIUM 2):
        // inside the lock only the roll-back itself reaches the host.
        if let moving = places as? UndoMovePlaces, case .step(let record) = answer {
            await moving.readAhead(record.step, standingIn: direction == .backward)
        }
        // 3. The move of the step judged alone, and every lease let go
        // however it ended.
        let outcome: UndoOutcome
        if direction == .backward {
            outcome = await journal.undoNewestAndRederive(judged: judged, resolveRoot: resolveRoot, places: places)
        } else {
            outcome = await journal.redoNewestAndRederive(judged: judged, resolveRoot: resolveRoot, places: places)
        }
        // 4. A reference course brought back is locked while it is still
        // held, before anything else can reach it (#1127).
        var hasMoved: Bool = false
        switch outcome {
        case .undone, .redone:
            hasMoved = true
        default:
            break
        }
        if hasMoved, case .step(let record) = answer {
            // The materials of a course brought back, when their folder is
            // gone: while the course is held, and before it is locked.
            await putTheMaterialsBack(byAMoveOf: record.step, direction, resolveRoot: resolveRoot)
            await ReferenceCourseUpkeep.lockCoursesBroughtBack(byAMoveOf: record.step, resolveRoot: resolveRoot)
        }
        // 5. A removal's banner goes with an Undo and comes back with a
        // Redo, in every window on the folder (Round 43 number 67). Finding
        // the folder reads the disk, so only a step with a banner asks.
        if case .step(let record) = answer,
           !WorkspaceModel.removalsThatTurnedADeployOff(in: record.step).isEmpty,
           let folder = record.step.workingFolder, let root = resolveRoot(folder) {
            WorkspaceModel.moveTheRemovalBanners(after: outcome, of: record.step, folderPath: root.path)
        }
        for lease in leases {
            CourseActivity.endUndoMove(lease)
        }
        return outcome
    }

    /// Puts back the materials of the courses a move brought back, and says
    /// what there is to say. The courses are held by whoever calls it.
    private static func putTheMaterialsBack(
        byAMoveOf step: UndoStep, _ direction: UndoDirection,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async {
        let result: MaterialsAfterUndo.Result = await MaterialsAfterUndo.putBack(
            byAMoveOf: step, direction, resolveRoot: resolveRoot
        )
        if result.told.isEmpty && result.notPutBack.isEmpty {
            return
        }
        guard let folder = step.workingFolder, let root = resolveRoot(folder) else {
            return
        }
        WorkspaceModel.sayOfMaterials(result.told, folderPath: root.path)
        sayNotPutBack(result.notPutBack, byAMoveOf: step, direction, root: root, resolveRoot: resolveRoot)
    }

    private static func sayNotPutBack(
        _ names: [String], byAMoveOf step: UndoStep, _ direction: UndoDirection, root: URL,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) {
        WorkspaceModel.sayMaterialsNotPutBack(ofCourses: names, folderPath: root.path, putBackAgain: {
            Task { @MainActor in
                await putTheMaterialsBackAgain(
                    ofCourses: names, byAMoveOf: step, direction, root: root, resolveRoot: resolveRoot
                )
            }
        })
    }

    /// Try Again under the alert that says the materials could not be put
    /// back: those alone, with the courses held as the move held them. Said
    /// again when one of them is at work.
    static func putTheMaterialsBackAgain(
        ofCourses names: [String], byAMoveOf step: UndoStep, _ direction: UndoDirection, root: URL,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?, ownPID: Int32 = getpid()
    ) async {
        let leases: [UndoStepLease] = await UndoStepLease.readOffTheMainActor(step, resolveRoot: resolveRoot)
        for lease in leases {
            CourseActivity.beginUndoMove(lease)
        }
        defer {
            for lease in leases {
                CourseActivity.endUndoMove(lease)
            }
        }
        let others: UndoHoldsInThisCopy = UndoHoldsInThisCopy.now(excluding: leases)
        if await lookAgain(leases, inThisCopy: others, ownPID: ownPID) {
            sayNotPutBack(names, byAMoveOf: step, direction, root: root, resolveRoot: resolveRoot)
            return
        }
        await putTheMaterialsBack(byAMoveOf: step, direction, resolveRoot: resolveRoot)
    }

    /// The menu's answer, off the main actor (the list's lock is waited for).
    @concurrent
    nonisolated static func judge(
        _ direction: UndoDirection,
        in journal: UndoJournal,
        inThisCopy: UndoHoldsInThisCopy,
        ownPID: Int32,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> UndoAvailability {
        return journal.availability(direction, inThisCopy: inThisCopy, ownPID: ownPID, resolveRoot: resolveRoot)
    }

    /// The look after taking, off the main actor (it reads the lease files).
    @concurrent
    nonisolated static func lookAgain(_ leases: [UndoStepLease], inThisCopy: UndoHoldsInThisCopy, ownPID: Int32) async -> Bool {
        return UndoLeaseCheck.isAnyHeld(leases, inThisCopy: inThisCopy, ownPID: ownPID)
    }
}

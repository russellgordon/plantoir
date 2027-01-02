import Foundation
import Observation
import Synchronization

/// Which courses are doing something right now, across every window:
/// previewing (known via `PreviewLeases`) or publishing (recorded here).
/// Previews still being BUILT are recorded here too, for the one question
/// that has to tell a build from a preview that is merely open — ⌘Q.
///
/// Every change here ends by asking `WorkLeaseRegistry` to bring this
/// process's lease FILES into line (#156), so another process — an assistant
/// working from another app, a publish set for later, another copy of
/// Plantoir — can see what this one is building. What is recorded here stays
/// in-process; the files are derived from it.
///
/// Re-running the course setup rewrites a course's folders and files, so
/// actions like "Add Section…" must decline while one of the course's
/// sections is previewing or publishing — the setup run and the build
/// could stomp on each other's files.
@MainActor
enum CourseActivity {

    // MARK: - Types

    struct PublishRecord: Equatable {
        let folderPath: String
        let courseCode: String
        let sectionNumber: Int
    }

    /// A preview of one section that is still being BUILT — from the press
    /// until its page first answers, or the run ends.
    ///
    /// Its own type rather than a second use of `PublishRecord`, whose shape
    /// is identical: a preview build filed under a name that says "publish"
    /// would be read as one by the next person to count them.
    struct PreviewBuildRecord: Equatable {
        let folderPath: String
        let courseCode: String
        let sectionNumber: Int
    }

    /// One start's hold on a section's preview-build record (#812).
    ///
    /// Several things can say the same section is being built at once: the
    /// window whose start is waiting for a stop, another window on the same
    /// section whose press is about to be refused, and the assistant's own
    /// rebuild with no window. Each holds its own claim and ends only that
    /// claim, so the one that ends first never takes the record away from
    /// one still building. A section is being built while ANY claim on it
    /// is held. This is the shape the Windows app has had from the start
    /// (`CourseActivity.BeginPreviewBuild` there returns one token per start).
    struct PreviewBuildClaim: Equatable {
        let record: PreviewBuildRecord
        let owner: UUID
    }

    /// A course whose folder is being ZIPPED — a backup, or the archive made
    /// before a restore or a removal (#351). Recorded because the zip runs
    /// off the main actor now: the window stays live for the minute it can
    /// take, and nothing must change the course under it — no second Back
    /// Up, Restore or Remove of the same course, no preview started, and ⌘Q
    /// asks first.
    /// One run of Get Ready for the Start of the Year, by the course it
    /// changes (#912 n2c): the quit waits for it, and its copy is not asked
    /// about.
    struct StartOfYearRunRecord: Equatable {
        let folderPath: String
        let courseCode: String
        let owner: UUID
    }

    struct CopyRecord: Equatable {
        let folderPath: String
        let courseCode: String
        /// The name a teacher reads (`Course.displayCode`) — the quit
        /// question says it; `courseCode` is the folder's.
        let displayCode: String
    }

    /// What a run of the unit plans' launcher is doing (#863): sharing,
    /// changing the plans' password, or stopping sharing. All three hold the
    /// same lease, a publish under `PlanSharing.leaseSection`, so the quit
    /// question reads this to name the one that is under way.
    enum PlanWork: String, Equatable {
        case sharing
        case changingPassword
        case stopping

        // MARK: - Functions

        /// The work a choice on the Planning tab's share bar starts.
        static func of(_ choice: PlanSharing.Choice) -> PlanWork {
            switch choice {
            case .changePassword:
                return .changingPassword
            case .stop:
                return .stopping
            case .shareOpen, .shareProtected, .shareAgain, .removePassword, .addPassword:
                return .sharing
            }
        }
    }

    /// A whole course being restored from a backup (#909), from the click
    /// until the restore has happened or stopped. It writes a course-wide
    /// `build` lease (`WorkLeaseRegistry.reconcile`), so another program's
    /// build of the course declines and a publish set for later waits
    /// (`workLeases.declining`), for the whole of the archive, the unpack
    /// and the swap. It does NOT make the course busy for this process's own
    /// questions: the archive's `CopyRecord` does that while the window can
    /// still act, and the rest runs without yielding.
    struct RestoreRecord: Equatable {
        let folderPath: String
        let courseCode: String
    }

    /// One course's unit plans being shared, re-passworded or stopped.
    struct PlanWorkRecord: Equatable {
        let folderPath: String
        let courseCode: String
        let work: PlanWork

        /// Whether Plantoir started it by itself (`PlanShareLaterTries`).
        let isALaterTry: Bool
    }

    /// A Rename folder under way on one course (#899 U4b), from any window:
    /// its plan, check and swap run off the main actor, so the app is live
    /// while it runs. Recorded HERE, for every window and for ⌘Q, because
    /// a window's own `Course` is only that window's copy of the course.
    /// `isSwapping` turns true once the step's check and swap begin: from
    /// then on the rename can no longer be halted (its plan writes nothing,
    /// and can).
    struct FolderRenameRecord: Equatable {
        let folderPath: String
        let courseCode: String
        let owner: UUID
        var isSwapping: Bool
        /// The code a Rename Course is moving the course to (#899 pm-5), or
        /// nil for a Rename folder. A course rename holds two records, one
        /// owner: one under the old code, one under the new.
        var renamingCourseTo: String? = nil
    }

    /// A Rename Unit Word under way on one course (#899 u7-19b), from any
    /// window: the one signal every window, the assistant and another
    /// program read while the word is renamed, live or shadow, as
    /// `FolderRenameRecord` is for a Rename folder. Taken before the
    /// rename's plan and let go on every way out of it. It writes a
    /// course-wide `build` lease (`WorkLeaseRegistry.reconcile`), so another
    /// program's build of the course declines meanwhile.
    struct UnitWordRenameClaim: Equatable {
        let folderPath: String
        let courseCode: String
        let owner: UUID
    }

    /// A change of a whole course made outside Undo (#1070,
    /// `ChangeOutsideUndo`), from any window: taken before anything is asked
    /// or read, and let go on every way out. It writes a course-wide `build`
    /// lease, holds an Undo of the course, and greys what an Undo of it
    /// greys, with no line of its own, for the moment it lasts.
    struct ChangeOutsideUndoClaim: Equatable {
        let folderPath: String
        let courseCode: String
        let owner: UUID
    }

    /// The backing store is observable for the same reason as
    /// `PreviewLeases.Store`: views reading `courseIsBusy` must
    /// re-render the moment a publish begins or ends.
    @Observable
    final class Store {
        var activePublishes: [PublishRecord] = []
        /// Every claim on a preview-build record, one per start that holds
        /// one (#812). Read as `activePreviewBuilds`, the distinct records.
        var previewBuildClaims: [PreviewBuildClaim] = []
        var activeCopies: [CopyRecord] = []
        var activePlanWork: [PlanWorkRecord] = []
        var activeRestores: [RestoreRecord] = []
        var activeFolderRenames: [FolderRenameRecord] = []
        /// Every Rename Unit Word under way (#899 u7-19b).
        var activeUnitWordRenames: [UnitWordRenameClaim] = []
        /// Every change of a whole course made outside Undo (#1070).
        var activeChangesOutsideUndo: [ChangeOutsideUndoClaim] = []
        /// The lease each Undo or Redo running now holds (#899 u7-12).
        var activeUndoMoves: [UndoStepLease] = []
        /// Whoever waits for an Undo or Redo of their section to end (#899 u7-12b).
        @ObservationIgnored var undoMoveWaiters: [CheckedContinuation<Void, Never>] = []
        /// Whoever waits for every rename's swap to end: the quit (#899 U4b).
        @ObservationIgnored var folderRenameWaiters: [CheckedContinuation<Void, Never>] = []
        /// Every run of Get Ready for the Start of the Year under way, the
        /// sheet's Go or the assistant's, from its copy to its trail line
        /// (#912 pm-7, eve-b; round 7 Q8).
        @ObservationIgnored var startOfYearRuns: [StartOfYearRunRecord] = []
        /// Whoever waits for every such Go run to end: the quit (#912 pm-7).
        @ObservationIgnored var startOfYearWaiters: [CheckedContinuation<Void, Never>] = []
        /// Whoever waits for restores of whole courses to end: the quit (#1257).
        @ObservationIgnored var restoreWaiters: [CheckedContinuation<Void, Never>] = []
    }

    // MARK: - Stored properties

    static let store: Store = Store()

    // MARK: - Computed properties

    /// The publishes currently running, across all windows.
    static var activePublishes: [PublishRecord] {
        return store.activePublishes
    }

    /// The previews still being built, across all windows and the
    /// assistant's own rebuilds (issue #232).
    ///
    /// Read by nothing but the quit question. `busyDescription`,
    /// `courseIsBusy` and `coursePublishIsRunning` deliberately do not look
    /// here: a preview already counts for those through its lease, and a
    /// menu item greyed out "until preview completed" is about the lease.
    ///
    /// One record per section however many claims it has (#812): one section
    /// being built is one fact to a teacher who asks to quit.
    static var activePreviewBuilds: [PreviewBuildRecord] {
        var records: [PreviewBuildRecord] = []
        for claim in store.previewBuildClaims {
            if !records.contains(claim.record) {
                records.append(claim.record)
            }
        }
        return records
    }

    /// The courses being zipped right now, across all windows (#351).
    static var activeCopies: [CopyRecord] {
        return store.activeCopies
    }

    /// What each run of the unit plans' launcher is doing (#863).
    static var activePlanWork: [PlanWorkRecord] {
        return store.activePlanWork
    }

    /// The whole courses being restored right now (#909).
    static var activeRestores: [RestoreRecord] {
        return store.activeRestores
    }

    /// Records that a whole course has started being restored, and takes
    /// its course-wide `build` lease.
    static func beginRestore(folderPath: String, courseCode: String) {
        store.activeRestores.append(RestoreRecord(folderPath: folderPath, courseCode: courseCode))
        WorkLeaseRegistry.reconcile()
    }

    /// True while a whole course is being restored from Backups, in any
    /// window (#909): a Rename folder of it may not begin its swap then
    /// (`FolderRenameRun.swapBegins`).
    static func courseIsBeingRestored(folderPath: String, courseCode: String) -> Bool {
        for restore in store.activeRestores {
            if restore.courseCode == courseCode && FolderIdentity.isSameFolder(restore.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// The Rename Unit Words under way now, in any window (#899 u7-19b).
    static var activeUnitWordRenames: [UnitWordRenameClaim] {
        return store.activeUnitWordRenames
    }

    /// Records that a Rename Unit Word of the course has begun, and returns
    /// its claim, or nil when one is already under way for the course, in
    /// any window: one rename of the word at a time per course.
    static func beginUnitWordRename(folderPath: String, courseCode: String) -> UnitWordRenameClaim? {
        if anotherChangeHoldsTheCourse(folderPath: folderPath, courseCode: courseCode) {
            return nil
        }
        let claim: UnitWordRenameClaim = UnitWordRenameClaim(folderPath: folderPath, courseCode: courseCode, owner: UUID())
        store.activeUnitWordRenames.append(claim)
        WorkLeaseRegistry.reconcile()
        return claim
    }

    /// Records that a Rename Unit Word has ended, however it ended. Safe to
    /// call twice.
    static func endUnitWordRename(_ claim: UnitWordRenameClaim) {
        var remaining: [UnitWordRenameClaim] = []
        for existing in store.activeUnitWordRenames {
            if existing.owner != claim.owner {
                remaining.append(existing)
            }
        }
        store.activeUnitWordRenames = remaining
        WorkLeaseRegistry.reconcile()
    }

    /// Whether a Rename Unit Word of this course is under way, in any window
    /// (#899 u7-19b).
    static func courseIsRenamingItsUnitWord(folderPath: String, courseCode: String) -> Bool {
        for rename in store.activeUnitWordRenames {
            if rename.courseCode == courseCode && FolderIdentity.isSameFolder(rename.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// The changes of a whole course being made outside Undo now, in any
    /// window (#1070).
    static var activeChangesOutsideUndo: [ChangeOutsideUndoClaim] {
        return store.activeChangesOutsideUndo
    }

    /// Records that a change of the whole course outside Undo has begun, and
    /// returns its claim, or nil when the course already has one. What else
    /// may be under way is asked once this is held
    /// (`ChangeOutsideUndo.somethingElseIsUnderWay`), never before.
    static func beginChangeOutsideUndo(folderPath: String, courseCode: String) -> ChangeOutsideUndoClaim? {
        if courseIsChangingOutsideUndo(folderPath: folderPath, courseCode: courseCode) {
            return nil
        }
        let claim: ChangeOutsideUndoClaim = ChangeOutsideUndoClaim(folderPath: folderPath, courseCode: courseCode, owner: UUID())
        store.activeChangesOutsideUndo.append(claim)
        WorkLeaseRegistry.reconcile()
        return claim
    }

    /// Records that such a change has ended, however it ended, and lets go on
    /// whoever waited for it as for an Undo. Safe to call twice.
    static func endChangeOutsideUndo(_ claim: ChangeOutsideUndoClaim) {
        var remaining: [ChangeOutsideUndoClaim] = []
        for existing in store.activeChangesOutsideUndo {
            if existing.owner != claim.owner {
                remaining.append(existing)
            }
        }
        store.activeChangesOutsideUndo = remaining
        WorkLeaseRegistry.reconcile()
        wakeWhoeverWaitsForAnUndoMove()
    }

    /// Whether a change of this course outside Undo is under way, in any
    /// window (#1070).
    static func courseIsChangingOutsideUndo(folderPath: String, courseCode: String) -> Bool {
        for change in store.activeChangesOutsideUndo {
            if change.courseCode.uppercased() == courseCode.uppercased()
                && FolderIdentity.isSameFolder(change.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// Whether a rename of the course's Unit word, or a change of the whole
    /// course outside Undo, is under way in any window: what an act on the
    /// course is refused for at the click with "another change to … is still
    /// being made" (`RefusedForAnotherChange`), which is true of both.
    static func anotherChangeHoldsTheCourse(folderPath: String, courseCode: String) -> Bool {
        return courseIsRenamingItsUnitWord(folderPath: folderPath, courseCode: courseCode)
            || courseIsChangingOutsideUndo(folderPath: folderPath, courseCode: courseCode)
    }

    /// The leases the Undos and Redos running now hold (#899 u7-12).
    static var activeUndoMoves: [UndoStepLease] {
        return store.activeUndoMoves
    }

    /// Records that an Undo or Redo has taken its step's lease, and writes
    /// it (a `build` lease of the section, or course-wide).
    static func beginUndoMove(_ lease: UndoStepLease) {
        store.activeUndoMoves.append(lease)
        WorkLeaseRegistry.reconcile()
    }

    /// True while an Undo or Redo of this copy is moving `section` of the
    /// course (nil: any part of it), or the whole course (#899 u7-12b).
    ///
    /// Read from `CourseActivity.store`, which is observable, so a button or
    /// menu that asks it redraws the moment the move begins and ends, as the
    /// rename's claim does. Nothing that asks it says why: no sentence names
    /// an Undo under way, and the move lasts a moment. A change of the whole
    /// course outside Undo counts as one (#1070): it is as short, and no
    /// sentence names it either.
    static func sectionIsBeingUndone(folderPath: String, courseCode: String, section: Int?) -> Bool {
        var asked: Int? = nil
        if let section, section > 0 {
            asked = section
        }
        for move in store.activeUndoMoves {
            if move.meets(folderPath: folderPath, courseCode: courseCode, section: asked) {
                return true
            }
        }
        return courseIsChangingOutsideUndo(folderPath: folderPath, courseCode: courseCode)
    }

    /// True while an Undo or Redo of this copy is moving any part of the course.
    static func courseIsBeingUndone(folderPath: String, courseCode: String) -> Bool {
        return sectionIsBeingUndone(folderPath: folderPath, courseCode: courseCode, section: nil)
    }

    /// Returns once no Undo or Redo of this copy is moving `section` (nil:
    /// any part of the course).
    ///
    /// Each way into work that a greyed button or menu item only usually
    /// keeps out (a menu drawn a moment before the Undo began, the
    /// assistant's own call) waits here rather than being refused: the move
    /// lasts a moment and no sentence names it. Woken by `endUndoMove`, and
    /// asks again, since another Undo of the section may have begun.
    static func untilNoUndoMoveMeets(folderPath: String, courseCode: String, section: Int?) async {
        while sectionIsBeingUndone(folderPath: folderPath, courseCode: courseCode, section: section) {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                store.undoMoveWaiters.append(continuation)
            }
        }
    }

    /// Lets one Undo or Redo's lease go, however the move ended.
    static func endUndoMove(_ lease: UndoStepLease) {
        var remaining: [UndoStepLease] = []
        var didRemoveOne: Bool = false
        for existing in store.activeUndoMoves {
            if existing == lease && !didRemoveOne {
                didRemoveOne = true
                continue
            }
            remaining.append(existing)
        }
        store.activeUndoMoves = remaining
        WorkLeaseRegistry.reconcile()
        wakeWhoeverWaitsForAnUndoMove()
    }

    /// Wakes whoever waits in `untilNoUndoMoveMeets`: each asks again.
    private static func wakeWhoeverWaitsForAnUndoMove() {
        let waiters: [CheckedContinuation<Void, Never>] = store.undoMoveWaiters
        store.undoMoveWaiters = []
        for waiter in waiters {
            waiter.resume()
        }
    }

    /// Records that one restore of a course has ended, however it ended.
    static func endRestore(folderPath: String, courseCode: String) {
        var remaining: [RestoreRecord] = []
        var didRemoveOne: Bool = false
        for existing in store.activeRestores {
            if existing.folderPath == folderPath && existing.courseCode == courseCode && !didRemoveOne {
                didRemoveOne = true
                continue
            }
            remaining.append(existing)
        }
        store.activeRestores = remaining
        WorkLeaseRegistry.reconcile()
        wakeWhoeverWaitsForARestore()
    }

    /// Whether a quit waits for the restore of a whole course, in any window
    /// (#1257): it runs off the main actor, so a quit could land in the middle
    /// of it. Not while the copy of the course as it is is being zipped: the
    /// quit asks about that copy, as about any other, and nothing has moved.
    static var anyRestoreHoldsAQuit: Bool {
        for restore in store.activeRestores {
            if !courseIsBeingCopied(folderPath: restore.folderPath, courseCode: restore.courseCode) {
                return true
            }
        }
        return false
    }

    /// Waits until no restore holds a quit: the quit path, as
    /// `waitForEveryFolderRenameSwap` is for a rename. Woken by `endRestore`,
    /// an event, and asks again, since another restore may be under way.
    static func waitForEveryRestore() async {
        while anyRestoreHoldsAQuit {
            await withCheckedContinuation { (waiter: CheckedContinuation<Void, Never>) in
                store.restoreWaiters.append(waiter)
            }
        }
    }

    /// Wakes whoever waits in `waitForEveryRestore`: each asks again.
    private static func wakeWhoeverWaitsForARestore() {
        let waiters: [CheckedContinuation<Void, Never>] = store.restoreWaiters
        store.restoreWaiters = []
        for waiter in waiters {
            waiter.resume()
        }
    }

    /// Whether any Rename folder has begun its check and swap, in any window
    /// (#899 U4b): asked at quit, which waits for it. A rename that is only
    /// planning has written nothing, so a quit does not wait for it; it
    /// halts it (`FolderRenameRun.haltEveryRunStillPlanning`, U4b2-7).
    static var anyFolderRenameSwapIsUnderWay: Bool {
        return folderRenameSwapsUnderWay() > 0
    }

    /// Whether a Go of Get Ready for the Start of the Year is carrying out
    /// its changes, in any window (#912 pm-7): asked at quit, which waits
    /// for it, as it waits for a Rename folder's swap.
    static var anyStartOfYearRunIsUnderWay: Bool {
        return !store.startOfYearRuns.isEmpty
    }

    /// The copies a quit asks about ("saving a copy of …", Cancel / Quit
    /// Anyway): every copy being zipped except one of a course whose start-
    /// of-year run is under way. That copy is part of the run, which the
    /// quit waits for whole, asking nothing (Russell, 2026-12-12, round 7
    /// Q8: "Quit waits for the whole of Go, the copy included").
    static var copiesAQuitAsksAbout: [CopyRecord] {
        var asked: [CopyRecord] = []
        for copy in store.activeCopies {
            var partOfARun: Bool = false
            for run in store.startOfYearRuns {
                if run.courseCode == copy.courseCode && FolderIdentity.isSameFolder(run.folderPath, copy.folderPath) {
                    partOfARun = true
                }
            }
            if !partOfARun {
                asked.append(copy)
            }
        }
        return asked
    }

    /// The publishes a quit asks about: every one except a stopped share of
    /// unit plans that Plantoir is putting back by itself. The teacher did
    /// not start it, and the next opening finishes it (Russell, 2026-12-24,
    /// ruling 209.11: "Do not ask."). Installing an update still waits for
    /// it (`UpdateGate`).
    static var publishesAQuitAsksAbout: [PublishRecord] {
        var asked: [PublishRecord] = []
        for publish in store.activePublishes {
            var isALaterTry: Bool = false
            if publish.sectionNumber == PlanSharing.leaseSection {
                for record in store.activePlanWork {
                    if record.isALaterTry && record.courseCode == publish.courseCode && record.folderPath == publish.folderPath {
                        isALaterTry = true
                    }
                }
            }
            if !isALaterTry {
                asked.append(publish)
            }
        }
        return asked
    }

    /// The menu-length reason while a Rename folder of the course is under
    /// way (#899 U4b), said under every item it greys.
    static let availableOnceTheFolderIsRenamed: String = "Available once the folder rename has finished"

    /// What VoiceOver says for the Rename sheet's spinner while the rename
    /// runs (#899 U4b2-9; `undo.wording.renameFolderUnderWaySpinner`).
    static let renamingSpinnerLabel: String = "Renaming"

    /// The menu-length reason while the course itself is being renamed
    /// (#899 pm-5; `undo.wording.renameCourseUnderWayMenuReason`).
    static let availableOnceTheCourseIsRenamed: String = "Available once the course rename has finished"

    /// The menu-length reason while the course is being restored from a
    /// backup (#899 u7-23, Round 17;
    /// `undo.wording.restoreCourseUnderWayMenuReason`), said under every item
    /// a Rename Course of it would grey.
    static let availableOnceTheCourseIsRestored: String = "Available once the course restore has finished"

    /// The menu-length reason while the course's Unit word is being renamed
    /// (#899 u7-19c, Round 19 number 1;
    /// `undo.wording.unitWordRenameUnderWayMenuReason`), said under every
    /// item a Rename folder of it would grey, and under Restore Whole Course,
    /// Rename Course and the assistant's Put Back.
    static let availableOnceTheUnitWordIsRenamed: String = "Available once the Unit word has been renamed"

    /// Every course code a Rename Course holds right now, old and new (#899
    /// pm-5), behind a lock because the refusal's sentence
    /// (`folderRenameIsUnderWay(course:)`) is asked from any thread.
    nonisolated static let codesBeingRenamed: Mutex<Set<String>> = Mutex([])

    // MARK: - Functions

    /// The sentence an act on a course is refused with while the course
    /// itself is being renamed (#899 pm-5; `undo.wording.renameCourseUnderWay`).
    nonisolated static func courseIsBeingRenamed(course: String) -> String {
        return "\(course) is being renamed right now. Try again once the rename has finished."
    }

    /// The sentence an act on a course is refused with at the click while a
    /// Rename folder of that course is under way (#899 U4b).
    ///
    /// One sentence for every act a rename holds back: when the course
    /// itself is being renamed (#899 pm-5), the course's own sentence.
    nonisolated static func folderRenameIsUnderWay(course: String) -> String {
        let courseItselfIsRenaming: Bool = codesBeingRenamed.withLock { (codes: inout Set<String>) -> Bool in
            return codes.contains(course)
        }
        if courseItselfIsRenaming {
            return courseIsBeingRenamed(course: course)
        }
        return "A folder in \(course) is being renamed right now. Try again once the rename has finished."
    }

    /// Records that a Rename folder of the course has begun, and returns its
    /// claim, or nil when one is already under way for the course, from any
    /// window (#899 U4b): one rename at a time per course folder, so a second
    /// can neither overwrite nor clear the first's interrupted-rename record.
    static func beginFolderRename(folderPath: String, courseCode: String) -> FolderRenameRecord? {
        if courseIsRenamingAFolder(folderPath: folderPath, courseCode: courseCode) {
            return nil
        }
        let claim: FolderRenameRecord = FolderRenameRecord(
            folderPath: folderPath, courseCode: courseCode, owner: UUID(), isSwapping: false
        )
        store.activeFolderRenames.append(claim)
        return claim
    }

    /// Records that the course itself is being renamed (#899 pm-5) and
    /// returns its claim, or nil when either code is already held, in any
    /// window. The course is claimed under its old code and its new one, so
    /// every act on either greys or is refused, and the claim counts as a
    /// swap from the start: a quit waits for the whole rename, whose plan is
    /// short and whose step cannot be halted part way.
    static func beginCourseRename(folderPath: String, from oldCode: String, to newCode: String) -> FolderRenameRecord? {
        if courseIsRenamingAFolder(folderPath: folderPath, courseCode: oldCode)
            || courseIsRenamingAFolder(folderPath: folderPath, courseCode: newCode) {
            return nil
        }
        let owner: UUID = UUID()
        let claim: FolderRenameRecord = FolderRenameRecord(
            folderPath: folderPath, courseCode: oldCode, owner: owner, isSwapping: true, renamingCourseTo: newCode
        )
        let twin: FolderRenameRecord = FolderRenameRecord(
            folderPath: folderPath, courseCode: newCode, owner: owner, isSwapping: true, renamingCourseTo: newCode
        )
        store.activeFolderRenames.append(claim)
        store.activeFolderRenames.append(twin)
        codesBeingRenamed.withLock { (codes: inout Set<String>) in
            codes.insert(oldCode)
            codes.insert(newCode)
        }
        return claim
    }

    /// The code the course is being renamed to, while a Rename Course of it
    /// is under way in any window (#899 pm-5), or nil.
    static func courseRenameTarget(folderPath: String, courseCode: String) -> String? {
        for rename in store.activeFolderRenames {
            if rename.courseCode == courseCode && FolderIdentity.isSameFolder(rename.folderPath, folderPath) {
                if let target = rename.renamingCourseTo {
                    return target
                }
            }
        }
        return nil
    }

    /// The reason under an item a rename greys: the course's own words while
    /// the course itself is being renamed (#899 pm-5), the folder's
    /// otherwise.
    static func renameUnderWayMenuReason(folderPath: String, courseCode: String) -> String {
        if courseRenameTarget(folderPath: folderPath, courseCode: courseCode) != nil {
            return availableOnceTheCourseIsRenamed
        }
        return availableOnceTheFolderIsRenamed
    }

    /// Records that a rename's check and swap have begun: from here it can
    /// no longer be halted, so its sheet's Cancel is disabled. Returns false,
    /// and marks nothing, when the claim is no longer held: an ended claim is
    /// never taken up again, so a rename whose claim was given back (at
    /// Cancel, U4b part seven's review, M1) can never reach its swap.
    static func folderRenameSwapBegins(_ claim: FolderRenameRecord) -> Bool {
        var updated: [FolderRenameRecord] = []
        var found: Bool = false
        for existing in store.activeFolderRenames {
            var record: FolderRenameRecord = existing
            if existing.owner == claim.owner {
                record.isSwapping = true
                found = true
            }
            updated.append(record)
        }
        if !found {
            return false
        }
        store.activeFolderRenames = updated
        return true
    }

    /// Records that a rename has ended, however it ended, and lets the quit
    /// go on once no rename's swap is left. Safe to call twice.
    static func endFolderRename(_ claim: FolderRenameRecord) {
        var remaining: [FolderRenameRecord] = []
        for existing in store.activeFolderRenames {
            if existing.owner != claim.owner {
                remaining.append(existing)
            }
        }
        store.activeFolderRenames = remaining
        if let newCode = claim.renamingCourseTo {
            codesBeingRenamed.withLock { (codes: inout Set<String>) in
                codes.remove(claim.courseCode)
                codes.remove(newCode)
            }
        }
        if folderRenameSwapsUnderWay() == 0 {
            let waiters: [CheckedContinuation<Void, Never>] = store.folderRenameWaiters
            store.folderRenameWaiters = []
            for waiter in waiters {
                waiter.resume()
            }
        }
    }

    /// Waits until no Rename folder's check and swap is under way: the quit
    /// path (#899 U4b), as `ToolchainReadiness.waitForAllCopies` is for a
    /// tools copy. A rename killed part way through its swap leaves a course
    /// half renamed; one still planning has written nothing and is not
    /// waited for (U4b2-7).
    static func waitForEveryFolderRenameSwap() async {
        if folderRenameSwapsUnderWay() == 0 {
            return
        }
        await withCheckedContinuation { (waiter: CheckedContinuation<Void, Never>) in
            store.folderRenameWaiters.append(waiter)
        }
    }

    /// Records that a run of Get Ready for the Start of the Year has begun,
    /// before its copy is saved (#912 pm-7, eve-b; round 7 Q8). Ended by
    /// `endStartOfYearRun`, on every way out.
    static func beginStartOfYearRun(folderPath: String, courseCode: String) -> StartOfYearRunRecord {
        let run: StartOfYearRunRecord = StartOfYearRunRecord(folderPath: folderPath, courseCode: courseCode, owner: UUID())
        store.startOfYearRuns.append(run)
        return run
    }

    /// Records that one run has ended, however it ended; once none is left,
    /// whoever waits (the quit) goes on.
    static func endStartOfYearRun(_ run: StartOfYearRunRecord) {
        var remaining: [StartOfYearRunRecord] = []
        for existing in store.startOfYearRuns {
            if existing != run {
                remaining.append(existing)
            }
        }
        store.startOfYearRuns = remaining
        if store.startOfYearRuns.isEmpty {
            let waiters: [CheckedContinuation<Void, Never>] = store.startOfYearWaiters
            store.startOfYearWaiters = []
            for waiter in waiters {
                waiter.resume()
            }
        }
    }

    /// Waits until no Go is carrying out start-of-year changes: the quit
    /// path (#912 pm-7), as `waitForEveryFolderRenameSwap` is for a rename.
    /// A Go killed part way leaves pages in draft and the undo unheld.
    static func waitForEveryStartOfYearRun() async {
        if store.startOfYearRuns.isEmpty {
            return
        }
        await withCheckedContinuation { (waiter: CheckedContinuation<Void, Never>) in
            store.startOfYearWaiters.append(waiter)
        }
    }

    /// How many renames, in any window, have begun their check and swap.
    static func folderRenameSwapsUnderWay() -> Int {
        var swapping: Int = 0
        for rename in store.activeFolderRenames {
            if rename.isSwapping {
                swapping += 1
            }
        }
        return swapping
    }

    /// True while a Rename folder of the course is under way, in any window.
    static func courseIsRenamingAFolder(folderPath: String, courseCode: String) -> Bool {
        for rename in store.activeFolderRenames {
            if rename.courseCode == courseCode && FolderIdentity.isSameFolder(rename.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// True once a rename of the course has begun its check and swap.
    static func folderRenameIsSwapping(folderPath: String, courseCode: String) -> Bool {
        for rename in store.activeFolderRenames {
            if rename.isSwapping && rename.courseCode == courseCode
                && FolderIdentity.isSameFolder(rename.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// Records what a run of the unit plans' launcher is doing, beside the
    /// lease it holds (#863), and whether nobody asked for it.
    static func beginPlanWork(folderPath: String, courseCode: String, work: PlanWork, isALaterTry: Bool = false) {
        store.activePlanWork.append(PlanWorkRecord(
            folderPath: folderPath, courseCode: courseCode, work: work, isALaterTry: isALaterTry
        ))
    }

    /// Records that a run of the unit plans' launcher has ended.
    static func endPlanWork(folderPath: String, courseCode: String) {
        var remaining: [PlanWorkRecord] = []
        var didRemoveOne: Bool = false
        for existing in activePlanWork {
            if existing.folderPath == folderPath && existing.courseCode == courseCode && !didRemoveOne {
                didRemoveOne = true
                continue
            }
            remaining.append(existing)
        }
        store.activePlanWork = remaining
    }

    /// Records that a course's folder has started being zipped (#351). One
    /// record per zip, so two at once of one course end one at a time.
    static func beginCopy(folderPath: String, courseCode: String, displayCode: String? = nil) {
        store.activeCopies.append(CopyRecord(
            folderPath: folderPath, courseCode: courseCode, displayCode: displayCode ?? courseCode
        ))
    }

    /// Records that one zip of a course has finished, however it finished.
    static func endCopy(folderPath: String, courseCode: String) {
        var remaining: [CopyRecord] = []
        var didRemoveOne: Bool = false
        for existing in activeCopies {
            if existing.folderPath == folderPath && existing.courseCode == courseCode && !didRemoveOne {
                didRemoveOne = true
                continue
            }
            remaining.append(existing)
        }
        store.activeCopies = remaining
    }

    /// True while a copy of the course is being zipped (#351).
    static func courseIsBeingCopied(folderPath: String, courseCode: String) -> Bool {
        for copy in activeCopies {
            if copy.courseCode == courseCode && FolderIdentity.isSameFolder(copy.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// Records that a publish of one section has begun.
    static func beginPublish(folderPath: String, courseCode: String, sectionNumber: Int) {
        let record: PublishRecord = PublishRecord(
            folderPath: folderPath,
            courseCode: courseCode,
            sectionNumber: sectionNumber
        )
        store.activePublishes.append(record)
        WorkLeaseRegistry.reconcile()
    }

    /// Records that a publish has finished, however it finished.
    static func endPublish(folderPath: String, courseCode: String, sectionNumber: Int) {
        let finished: PublishRecord = PublishRecord(
            folderPath: folderPath,
            courseCode: courseCode,
            sectionNumber: sectionNumber
        )
        var remaining: [PublishRecord] = []
        var didRemoveOne: Bool = false
        for existing in activePublishes {
            if existing == finished && !didRemoveOne {
                didRemoveOne = true
                continue
            }
            remaining.append(existing)
        }
        store.activePublishes = remaining
        WorkLeaseRegistry.reconcile()
    }

    /// Records that a preview of one section has started building, and
    /// returns this start's own claim on the record (#812): end it with
    /// `endPreviewBuild(_:)`, which leaves every other claim alone.
    ///
    /// Every start that can be refused, or can outlive another start of the
    /// same section, takes a claim: a section window's wait
    /// (`PreviewBuildWait`) and the assistant's rebuild with no window
    /// (`AssistSiteWork.rebuildPreview`).
    static func beginPreviewBuildClaim(folderPath: String, courseCode: String, sectionNumber: Int) -> PreviewBuildClaim {
        let claim: PreviewBuildClaim = PreviewBuildClaim(
            record: PreviewBuildRecord(
                folderPath: folderPath,
                courseCode: courseCode,
                sectionNumber: sectionNumber
            ),
            owner: UUID()
        )
        store.previewBuildClaims.append(claim)
        WorkLeaseRegistry.reconcile()
        return claim
    }

    /// Ends one start's claim, however that start ended. Safe to call twice,
    /// and when the claim has already gone: ending a claim that is not held
    /// changes nothing.
    static func endPreviewBuild(_ claim: PreviewBuildClaim) {
        var remaining: [PreviewBuildClaim] = []
        var found: Bool = false
        for existing in store.previewBuildClaims {
            if existing == claim {
                found = true
            } else {
                remaining.append(existing)
            }
        }
        if !found {
            return
        }
        store.previewBuildClaims = remaining
        WorkLeaseRegistry.reconcile()
    }

    /// Records that a preview of one section has started building, with a
    /// claim nobody keeps.
    ///
    /// Recording the same section twice keeps ONE record. For tests and for
    /// a caller that ends the section's build as a whole; product code that
    /// can be refused, or outlive another start, uses
    /// `beginPreviewBuildClaim` instead (#812).
    static func beginPreviewBuild(folderPath: String, courseCode: String, sectionNumber: Int) {
        _ = beginPreviewBuildClaim(folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber)
    }

    /// Records that a section's preview is no longer being built by ANYONE:
    /// every claim on it is ended. Safe to call when nothing was recorded,
    /// or twice.
    ///
    /// **Not for a start ending.** This used to be the only way to end a
    /// record, and a start that was refused (a second press, or a press in
    /// another window) ended the record of the start that was still
    /// building, so ⌘Q quit through that build without asking (#812). A
    /// start ends its own claim with `endPreviewBuild(_:)`.
    static func endPreviewBuild(folderPath: String, courseCode: String, sectionNumber: Int) {
        let finished: PreviewBuildRecord = PreviewBuildRecord(
            folderPath: folderPath,
            courseCode: courseCode,
            sectionNumber: sectionNumber
        )
        var remaining: [PreviewBuildClaim] = []
        for existing in store.previewBuildClaims {
            if existing.record != finished {
                remaining.append(existing)
            }
        }
        store.previewBuildClaims = remaining
        WorkLeaseRegistry.reconcile()
    }

    /// True while any section of the course is PUBLISHING — previews do not
    /// count.
    ///
    /// `courseIsBusy` answers "previewing or publishing", which is right for
    /// disabling a menu item and wrong for anything that needs to know whether
    /// somebody is publishing. Asking the wrong one of these made the repair
    /// dialog's "Preview Again" refuse whenever a preview was running, which is
    /// every time it is offered.
    static func coursePublishIsRunning(folderPath: String, courseCode: String) -> Bool {
        for publish in activePublishes {
            // One folder however it is spelled (#189); the code is asked first
            // because it is the cheaper question.
            if publish.courseCode == courseCode && FolderIdentity.isSameFolder(publish.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// True while any section of the course is being deployed, by this app or
    /// by another program: an outside assistant, a deploy set for later, a
    /// deploy typed in Terminal (#1152, ruling 202). What a control is greyed
    /// by: the other program's deploy is read from the folder's
    /// `LeaseWatcher`, which is observable, so the control greys and un-greys
    /// as that deploy begins and ends, and nothing is read from disk while
    /// drawing.
    static func courseIsBeingDeployed(folderPath: String, courseCode: String) -> Bool {
        if coursePublishIsRunning(folderPath: folderPath, courseCode: courseCode) {
            return true
        }
        let folder: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
        guard let watcher = LeaseWatchers.shared.watcher(forFolder: folder) else {
            return false
        }
        return watcher.aDeployIsRunning(forCourse: courseCode)
    }

    /// The same question of ONE section, for Rebuild Preview (#1152, ruling
    /// 209.19): a deploy of this section by this app, or by another program
    /// that names it or names none. A sibling's deploy is not one (#835).
    static func sectionIsBeingDeployed(folderPath: String, courseCode: String, sectionNumber: Int) -> Bool {
        if sectionPublishIsRunning(folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber) {
            return true
        }
        let folder: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
        guard let watcher = LeaseWatchers.shared.watcher(forFolder: folder) else {
            return false
        }
        return watcher.aDeployIsRunning(forCourse: courseCode, section: sectionNumber)
    }

    /// The same question asked at a press, with the leases read from disk at
    /// that moment: the backstop for a deploy that began after the control
    /// was drawn.
    static func courseIsBeingDeployedAtThePress(folderPath: String, courseCode: String) -> Bool {
        if coursePublishIsRunning(folderPath: folderPath, courseCode: courseCode) {
            return true
        }
        let coursesDirectory: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
            .appendingPathComponent("courses", isDirectory: true)
        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(
            courseCode: courseCode, coursesDirectory: coursesDirectory
        )
        return WorkLeaseFiles.aDeployIsRunning(among: holdings, section: nil)
    }

    /// True while a preview of THIS section is being built by this copy of
    /// the app, from any window or by the assistant with no window (#1089).
    static func sectionPreviewIsBeingBuilt(folderPath: String, courseCode: String, sectionNumber: Int) -> Bool {
        for claim in store.previewBuildClaims {
            let build: PreviewBuildRecord = claim.record
            if build.courseCode == courseCode
                && build.sectionNumber == sectionNumber
                && FolderIdentity.isSameFolder(build.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// True while THIS section is being deployed by this copy of the app —
    /// from any window, or by the assistant with no window (GitHub #381).
    ///
    /// Asked by the one function every preview a window starts goes through
    /// (`SectionDetailView.startPreview`), because a preview of a section
    /// must not start while that same section deploys. The section, not the
    /// course: previewing section 1 while section 2 deploys from the same
    /// app works, and Russell's rule names the same section. Other programs
    /// are refused through their work leases, and a deploy typed at a
    /// command line by `preview.sh` itself —
    /// `shared-rules.json` → `previewWhileItsSectionDeploys`.
    static func sectionPublishIsRunning(folderPath: String, courseCode: String, sectionNumber: Int) -> Bool {
        for publish in activePublishes {
            if publish.courseCode == courseCode
                && publish.sectionNumber == sectionNumber
                && FolderIdentity.isSameFolder(publish.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    /// True while any section of the course is previewing or publishing, or
    /// a copy of the course is being zipped (#351).
    static func courseIsBusy(folderPath: String, courseCode: String) -> Bool {
        return busyDescription(folderPath: folderPath, courseCode: courseCode) != nil
    }

    /// A short reason the course is busy — naming whichever activity is
    /// in the way — or nil when it isn't. Menu-length on purpose: it
    /// sits under a disabled menu item.
    /// The menu-length reason while only a deploy is in the way — also said
    /// under "Get Ready for the Start of the Year…" (#96), so it is written once.
    static let availableOnceDeployCompleted: String = "Available once deploy completed"

    /// The menu-length reason while a copy of the course is being zipped
    /// (#351) — a backup, or the archive before a restore or a removal.
    static let availableOnceTheCopyIsSaved: String = "Available once the copy is saved"

    /// Said when another program is at work on the course and it is not a
    /// preview, a deploy or a copy: a lease does not say which of the others
    /// it is (`courseSettings.whyGreyed.wording`, ruling 240.2).
    static let availableOnceAnotherProgramHasFinished: String =
        "Available once another program has finished with this course"

    /// The menu-length reasons while a preview is in the way, alone or with
    /// a deploy (`courseSettings.whyGreyed.wording`).
    static let availableOncePreviewCompleted: String = "Available once preview completed"
    static let availableOncePreviewAndDeployCompleted: String = "Available once preview and deploy completed"

    /// The line for a preview, a deploy, or both; nil for neither.
    static func availableOnce(isPreviewing: Bool, isDeploying: Bool) -> String? {
        if isPreviewing && isDeploying {
            return availableOncePreviewAndDeployCompleted
        }
        if isPreviewing {
            return availableOncePreviewCompleted
        }
        return isDeploying ? availableOnceDeployCompleted : nil
    }

    /// Whether this copy of Plantoir has a preview of any section of the
    /// course open.
    static func coursePreviewIsOpen(folderPath: String, courseCode: String) -> Bool {
        for lease in PreviewLeases.active {
            if lease.courseCode == courseCode && FolderIdentity.isSameFolder(lease.folderPath, folderPath) {
                return true
            }
        }
        return false
    }

    static func busyDescription(folderPath: String, courseCode: String) -> String? {
        // A copy being zipped makes the course busy for EVERY reader (#351's
        // second review, SF1): the assistant's preview and deploy, the
        // Deploy button, a removal, the assistant's rebuild with no window,
        // the unit-word rename. Named first: it is the shortest wait, and
        // the one a restore or removal is waiting on.
        if courseIsBeingCopied(folderPath: folderPath, courseCode: courseCode) {
            return availableOnceTheCopyIsSaved
        }
        return availableOnce(
            isPreviewing: coursePreviewIsOpen(folderPath: folderPath, courseCode: courseCode),
            isDeploying: coursePublishIsRunning(folderPath: folderPath, courseCode: courseCode)
        )
    }

    // MARK: - A Claude, Codex or GitHub Copilot session holding the course (#458)

    /// Which Revise item is asking (`reviseUnavailableReason`).
    enum ReviseItem: Equatable {
        case claude
        case codex
        case copilot
        case localAssistant
    }

    /// The Revise item an outside door's button stands for, so Fix with and
    /// Plan a Unit make the same click-time check as Revise With ▸.
    static func reviseItem(for assistant: FixWithAssistant.Assistant) -> ReviseItem {
        switch assistant {
        case .claude:
            return .claude
        case .codex:
            return .codex
        case .copilot:
            return .copilot
        }
    }

    /// What a teacher is told when an outside door did not open.
    static func couldNotStartSentence(for assistant: FixWithAssistant.Assistant, courseCode: String) -> String {
        switch assistant {
        case .claude:
            return ClaudeCodeLauncher.couldNotStartSentence(courseCode: courseCode)
        case .codex:
            return CodexLauncher.couldNotStartSentence(courseCode: courseCode)
        case .copilot:
            return CopilotLauncher.couldNotStartSentence(courseCode: courseCode)
        }
    }

    /// True while ANOTHER live program holds an `assist` lease on this course
    /// — on the mac, a Claude, Codex or GitHub Copilot session opened from Plantoir, through its
    /// `Plantoir --mcp-stdio` (#458); on a folder Windows also opens,
    /// `plantoir-mcp`. Read from disk, because that program has a memory of
    /// its own. This process's own lease never counts (`heldElsewhere`), and
    /// neither does one whose owner has gone.
    static func isRevisedElsewhere(folderPath: String, courseCode: String) -> Bool {
        return revisingAssistant(folderPath: folderPath, courseCode: courseCode) != nil
    }

    /// Who is revising this course elsewhere, as the busy sentences' slot
    /// says it (#783): the assistant each live `assist` lease on the course
    /// records (`WorkLeaseFiles.Holding.assistant`), through
    /// `AssistWording.outsideAssistantNamed`, so a hold that names none
    /// gives all three. Nil when nothing holds the course.
    static func revisingAssistant(folderPath: String, courseCode: String) -> String? {
        let coursesDirectory: URL = URL(fileURLWithPath: folderPath)
            .appendingPathComponent("courses", isDirectory: true)
        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(
            courseCode: courseCode, coursesDirectory: coursesDirectory
        )
        var keys: [String?] = []
        for holding in holdings where holding.kind.lowercased() == WorkLeaseFiles.assistKind {
            keys.append(holding.assistant)
        }
        if keys.isEmpty {
            return nil
        }
        return AssistWording.outsideAssistantNamed(keys)
    }

    /// The short line naming what stands in the way of STRUCTURAL work on a
    /// course — Rename Course, Add Section…, restoring a backup — or nil when
    /// it is free: `busyDescription`, and then a Claude, Codex or GitHub Copilot session open on the
    /// course elsewhere (#458; Windows' `BusyReason`, which includes it).
    ///
    /// **Separate from `busyDescription` on purpose.** That one is also the
    /// question a BUILD asks (`AssistSiteWork`), and an `assist` lease never
    /// declines a build (`workLeases.declining`) — a teacher previewing while
    /// Claude revises is the intended way to use both. Removing a course or a
    /// section, and the unit-word rename, are NOT held either: Windows holds
    /// neither (#458's ruling 2), so they stay on `busyDescription`.
    ///
    /// `revisedElsewhere` is the answer already read, for a menu drawn from
    /// a window's snapshot (`WorkspaceModel.coursesRevisedElsewhere`), with
    /// `revisingAssistant` the snapshot's name for who (nil lists all three);
    /// nil reads the disk now, which is what every click-time check does.
    static func structuralHoldReason(
        folderPath: String,
        courseCode: String,
        revisedElsewhere: Bool? = nil,
        revisingAssistant: String? = nil
    ) -> String? {
        if let longChange = longChangeHoldReason(folderPath: folderPath, courseCode: courseCode) {
            return longChange
        }
        if let busy = busyDescription(folderPath: folderPath, courseCode: courseCode) {
            return busy
        }
        // A deploy by another program (#1152, ruling 209.19): this app's own
        // is in `busyDescription`.
        if courseIsBeingDeployed(folderPath: folderPath, courseCode: courseCode) {
            return availableOnceDeployCompleted
        }
        if let revisedElsewhere {
            if revisedElsewhere {
                return AssistWording.availableOnceYouFinishRevising(
                    with: revisingAssistant ?? AssistWording.anyOutsideAssistant
                )
            }
            return nil
        }
        if let named = CourseActivity.revisingAssistant(folderPath: folderPath, courseCode: courseCode) {
            return AssistWording.availableOnceYouFinishRevising(with: named)
        }
        return nil
    }

    /// The reason line of one of the long changes that hold a course, in
    /// any window, or nil: a Rename folder or Rename Course, a restore of the
    /// whole course, or a rename of its Unit word. Everything a rename greys
    /// is greyed while one holds (#899 Round 16 ruling 1, Round 19 number 1),
    /// Add Section's sheet among them (u7-19d).
    static func longChangeHoldReason(folderPath: String, courseCode: String) -> String? {
        // A Rename folder moves folders inside the course and rewrites its
        // settings (#899 U4b): no Rename Course, Add Section, archive or
        // restore meanwhile, from any window.
        if courseIsRenamingAFolder(folderPath: folderPath, courseCode: courseCode) {
            return renameUnderWayMenuReason(folderPath: folderPath, courseCode: courseCode)
        }
        // A restore of the whole course from a backup, in any window (#899
        // u7-23, Round 16 ruling 1): it greys what a rename greys. A rename
        // and a restore never both hold one course: each refuses the other
        // (`FolderRenameRun`, `WholeCourseRestore.refusal`).
        if courseIsBeingRestored(folderPath: folderPath, courseCode: courseCode) {
            return availableOnceTheCourseIsRestored
        }
        // A Rename Unit Word of the course, in any window (#899 u7-19c,
        // Round 19 number 1): it greys what a Rename folder greys.
        if courseIsRenamingItsUnitWord(folderPath: folderPath, courseCode: courseCode) {
            return availableOnceTheUnitWordIsRenamed
        }
        return nil
    }

    /// Why a Revise item cannot be used on this course right now, in the
    /// words that go under it — or nil when it can (#458).
    ///
    /// Two causes, each said as itself (ruling 7):
    /// - a Claude, Codex or GitHub Copilot session open on the course elsewhere greys EVERY Revise item
    ///   (Windows' `CanReviseNow`): a second session on one course would
    ///   have two conversations writing the same pages;
    /// - the in-app assistant open on this course greys the outside DOORS, with
    ///   the sentence that names the window to close — the same symmetry
    ///   Windows gets from its window taking the lease too. The local item
    ///   keeps its own one-window rule (`AssistActivity.reasonItIsUnavailable`).
    static func reviseUnavailableReason(
        item: ReviseItem,
        folderPath: String,
        courseCode: String,
        sectionNumber: Int?,
        revisedElsewhere: Bool,
        revisingAssistant: String? = nil,
        active: AssistActivity.Session?
    ) -> String? {
        if revisedElsewhere {
            return AssistWording.availableOnceYouFinishRevising(
                with: revisingAssistant ?? AssistWording.anyOutsideAssistant
            )
        }
        guard let active else {
            return nil
        }
        switch item {
        case .claude, .codex, .copilot:
            if active.courseCode.lowercased() == courseCode.lowercased()
                && FolderIdentity.isSameFolder(active.folderPath, folderPath) {
                return AssistActivity.closeTheAssistantFirst(active)
            }
            return nil
        case .localAssistant:
            guard let sectionNumber else {
                return nil
            }
            let asked: AssistActivity.Session = AssistActivity.Session(
                folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber
            )
            if asked == active {
                return nil
            }
            return AssistActivity.closeTheAssistantFirst(active)
        }
    }

    /// Starts from nothing — for tests.
    static func reset() {
        store.activePublishes = []
        store.previewBuildClaims = []
        store.activeCopies = []
        store.activePlanWork = []
        store.activeRestores = []
        store.activeFolderRenames = []
        store.activeUnitWordRenames = []
        store.activeChangesOutsideUndo = []
        store.activeUndoMoves = []
        let undoWaiters: [CheckedContinuation<Void, Never>] = store.undoMoveWaiters
        store.undoMoveWaiters = []
        for waiter in undoWaiters {
            waiter.resume()
        }
        codesBeingRenamed.withLock { (codes: inout Set<String>) in
            codes.removeAll()
        }
        let waiters: [CheckedContinuation<Void, Never>] = store.folderRenameWaiters
        store.folderRenameWaiters = []
        for waiter in waiters {
            waiter.resume()
        }
        store.startOfYearRuns = []
        let startOfYearWaiters: [CheckedContinuation<Void, Never>] = store.startOfYearWaiters
        store.startOfYearWaiters = []
        for waiter in startOfYearWaiters {
            waiter.resume()
        }
        wakeWhoeverWaitsForARestore()
        WorkLeaseRegistry.reconcile()
    }
}

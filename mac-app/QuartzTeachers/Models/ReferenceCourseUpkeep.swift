import Foundation

/// Keeping a reference course the way it says it is — asserted, verified, and
/// RE-ASSERTED.
///
/// Two things are true of a reference course and have to stay true whatever
/// else happened to the folder since Plantoir last saw it: its pages are
/// locked, and nothing is set to deploy it on its own.
///
/// **Neither can be assumed once, and both are measured rather than argued.**
/// A working folder kept in iCloud Drive comes back from a second Mac with no
/// locks at all — the file provider models the locked bit itself, does not
/// store it, and clears it locally about a second after an upload starts. A
/// restored backup comes back unlocked too, because a zip round trip carries
/// the mode and not the flag. And a course can be marked by hand, in an editor,
/// while an alarm it set last term is still sitting in `~/Library/LaunchAgents`.
///
/// So this runs whenever a working folder is read, and again whenever a
/// reference course is made. It is quiet when there is nothing to do, which is
/// the ordinary case; it leaves a line on the trail only when it actually did
/// something, and that line is how "my reference course let me edit a page"
/// gets explained months later.
///
/// **No timers and no waiting.** Where the lock does not take — which is what
/// a folder mid-upload does — the file is left for the next pass rather than
/// retried after a guessed delay. A delay chosen to let something settle is a
/// guess that stops working on a slower machine.
@MainActor
enum ReferenceCourseUpkeep {

    // MARK: - Types

    /// Which refused turn-offs the trail already carries, so a deploy that
    /// goes on refusing is said once per launch and not at every reading of
    /// the folder (`contracts/shared-rules.json` → `activityTrail.mustRecord`,
    /// "scheduled deploy could not be turned off", `oncePerLaunch`).
    struct RefusedTurnOffsSaid {

        /// One section of one course in one working folder.
        private struct Place: Hashable {

            // MARK: - Stored properties

            let workingFolderPath: String
            let courseCode: String
            let sectionNumber: Int
        }

        // MARK: - Stored properties

        private var places: Set<Place> = []

        // MARK: - Functions

        /// The sections to say now, each once, remembering them. Every other
        /// section of the course is forgotten: its deploy is no longer set,
        /// so a later refusal is news again.
        mutating func sectionsToSay(
            stillSet sections: [Int], courseCode: String, workingFolderURL: URL
        ) -> [Int] {
            let workingFolderPath: String = FolderIdentity.canonicalPath(workingFolderURL.path)
            var placesToKeep: Set<Place> = []
            for place in places {
                let isThisCourse: Bool = place.workingFolderPath == workingFolderPath
                    && place.courseCode == courseCode
                if !isThisCourse || sections.contains(place.sectionNumber) {
                    placesToKeep.insert(place)
                }
            }
            places = placesToKeep

            var sectionsToSay: [Int] = []
            for sectionNumber in sections {
                let place: Place = Place(
                    workingFolderPath: workingFolderPath,
                    courseCode: courseCode,
                    sectionNumber: sectionNumber
                )
                // `sections` can name one twice: a job set before #237 beside
                // one set after.
                if places.contains(place) {
                    continue
                }
                places.insert(place)
                sectionsToSay.append(sectionNumber)
            }
            return sectionsToSay
        }
    }

    // MARK: - Stored properties

    /// One for the whole app, because two windows can read one folder. A test
    /// replaces it to stand for a new launch.
    static var refusedTurnOffsSaid: RefusedTurnOffsSaid = RefusedTurnOffsSaid()

    // MARK: - Functions

    /// The whole upkeep, with the LOCK WALK off the main actor.
    ///
    /// What stays on the main actor is what must: reading the courses, and
    /// the scheduled-deploy cancel, which touches `launchctl` through an
    /// injected runner a test replaces. The walk — a `stat` per file, ~24 ms
    /// with nothing to do and ~80 ms on a full pass — is what a teacher would
    /// otherwise wait for after every sheet, and it goes to the pool.
    ///
    /// The synchronous version below is kept for the copier, which locks as
    /// its LAST step and must know it happened, and for the tests.
    static func bringUpToDateInBackground(
        _ courses: [Course],
        inWorkingFolder workingFolderURL: URL?,
        runner: LaunchControlRunning = LaunchControl()
    ) {
        for course in courses where course.isKeptForReference {
            ReferenceLock.ensureLockedInBackground(course)
            guard let workingFolderURL else {
                continue
            }
            ReferenceCourseUpkeep.turnOffItsScheduledDeploys(
                of: course, inWorkingFolder: workingFolderURL, runner: runner
            )
        }
    }

    /// Turns off every deploy a reference course still has set. A section
    /// whose deploy would not go is said on the trail (#890) and nowhere
    /// else: nothing can go out of it, because the run refuses itself, and
    /// the next reading of the folder tries again.
    ///
    /// The line is written here and not in `ScheduledDeployCleanup.cancel`,
    /// because a refused removal says so on screen and writes no such line.
    private static func turnOffItsScheduledDeploys(
        of course: Course,
        inWorkingFolder workingFolderURL: URL,
        runner: LaunchControlRunning
    ) {
        // Asked of the AGENTS rather than of the course, for the reason
        // `agentsOwnedBy` gives: a section removed on an earlier build can
        // have left one behind that the settings no longer mention.
        let agents: [ScheduledDeploy.Agent] = ScheduledDeployCleanup.agentsOwnedBy(
            courseCode: course.code, sectionNumber: nil, inWorkingFolder: workingFolderURL
        )
        let reason: ScheduledDeployCleanup.Reason = .theCourseIsKeptForReference
        let outcome: ScheduledDeployCleanup.Outcome = ScheduledDeployCleanup.cancel(
            agents: agents, because: reason, runner: runner
        )
        // Asked even when no deploy was set: that is how a section turned off
        // some other way is forgotten.
        let sectionsToSay: [Int] = refusedTurnOffsSaid.sectionsToSay(
            stillSet: outcome.unstopped, courseCode: course.code, workingFolderURL: workingFolderURL
        )
        for sectionNumber in sectionsToSay {
            ActivityTrail.note(
                .scheduledDeployCouldNotBeTurnedOff,
                "could not turn off a scheduled deploy " + reason.trailPhrase,
                course: course.code,
                section: sectionNumber
            )
        }
    }

    /// After an Undo or a Redo of `step` (#899 u7-7b): the course at the
    /// step's place locked again when it is kept for reference. The list
    /// keeps no lock, so a reference course made again from its backup (an
    /// Undo of Replace Reference Course) or from the list (its Redo) comes
    /// back unlocked; the door locks it before the teacher sees it, as
    /// Replace locked it, never waiting for the next reading of the folder.
    static func lockAfterAnUndoOrRedo(of step: UndoStep, inWorkingFolder workingFolderURL: URL) {
        guard let folderName = step.course else {
            return
        }
        let coursesDirectoryURL: URL = workingFolderURL.appendingPathComponent("courses", isDirectory: true)
        guard let course = ReferenceReplacer.courseOnTheShelf(folderName: folderName, coursesDirectoryURL: coursesDirectoryURL) else {
            return
        }
        ReferenceCourseUpkeep.bringUpToDate([course], inWorkingFolder: workingFolderURL)
    }

    /// After an Undo or a Redo of a step with no course (#1127; Redo of a
    /// group's Restore from Archive, #1002): every reference course it
    /// brought back locked again, as `lockAfterAnUndoOrRedo` locks
    /// the one course of any other step. The walk is off the main actor; its
    /// caller still holds every one of these courses, so nothing else opens
    /// one before it is locked.
    static func lockCoursesBroughtBack(
        byAMoveOf step: UndoStep, resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async {
        for courseName in UndoStepLease.coursesMoved(byAStepWithNoCourse: step) {
            guard let folder = step.workingFolder,
                  let locked = await lockIfKeptForReference(courseName, in: folder, resolveRoot: resolveRoot),
                  !locked.outcome.isQuiet else {
                continue
            }
            ActivityTrail.note(
                .referenceCoursePagesLockedAgain,
                ReferenceCourseUpkeep.trailLine(for: locked.outcome, course: locked.displayCode)
            )
        }
    }

    /// Locks the course folder of that name when its settings on the disk
    /// say it is kept for reference: what the walk did and what the course
    /// is called; nil for an ordinary course, or none there.
    @concurrent
    private nonisolated static func lockIfKeptForReference(
        _ courseName: String, in folder: UndoWorkingFolder, resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> (outcome: ReferenceLock.Outcome, displayCode: String)? {
        guard let root = resolveRoot(folder) else {
            return nil
        }
        let courseURL: URL = root
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(courseName, isDirectory: true)
        guard let kept = ReferenceLock.frozenCourseOnDisk(at: courseURL) else {
            return nil
        }
        return (outcome: ReferenceLock.lock(courseDirectory: courseURL), displayCode: kept.displayCode)
    }

    /// Brings every reference course among these back to what it claims to
    /// be, and reports what it had to do.
    @discardableResult
    static func bringUpToDate(
        _ courses: [Course],
        inWorkingFolder workingFolderURL: URL?,
        runner: LaunchControlRunning = LaunchControl()
    ) -> ReferenceLock.Outcome {
        var lockedInAll: Int = 0
        var didNotTakeInAll: Int = 0
        var shouldBeLockedInAll: Int = 0
        var lockedOnDiskInAll: Int = 0

        for course in courses where course.isKeptForReference {
            let outcome: ReferenceLock.Outcome = ReferenceLock.ensureLocked(course)
            lockedInAll += outcome.locked
            didNotTakeInAll += outcome.didNotTake
            shouldBeLockedInAll += outcome.shouldBeLocked
            lockedOnDiskInAll += outcome.lockedOnDisk
            if !outcome.isQuiet {
                ActivityTrail.note(
                    .referenceCoursePagesLockedAgain,
                    ReferenceCourseUpkeep.trailLine(for: outcome, course: course.displayCode)
                )
            }

            guard let workingFolderURL else {
                continue
            }
            ReferenceCourseUpkeep.turnOffItsScheduledDeploys(
                of: course, inWorkingFolder: workingFolderURL, runner: runner
            )
        }

        return ReferenceLock.Outcome(
            locked: lockedInAll,
            didNotTake: didNotTakeInAll,
            shouldBeLocked: shouldBeLockedInAll,
            lockedOnDisk: lockedOnDiskInAll
        )
    }

    /// The line the trail carries when a pass really did something.
    ///
    /// Says the count, because the count is the whole diagnostic value: "37
    /// pages" after a restore is a backup coming back unlocked, and a handful
    /// that would not take, over and over, is a folder that syncs.
    static func trailLine(for outcome: ReferenceLock.Outcome, course displayCode: String) -> String {
        var line: String = ""
        if outcome.locked > 0 {
            let pages: String = outcome.locked == 1 ? "1 page" : "\(outcome.locked) pages"
            line = "locked \(pages) of \(displayCode) again — it is kept for reference"
        } else {
            line = "checked that \(displayCode)’s pages are locked — it is kept for reference"
        }
        if !outcome.everythingThatShouldBeLockedIs {
            // BOTH numbers, because the gap is the diagnostic: 842 against
            // 934 is a walk that stopped early, and 0 against 934 is a volume
            // that cannot carry the flag at all. This line is the only place
            // either of those becomes visible.
            line += "; \(outcome.lockedOnDisk) of \(outcome.shouldBeLocked) are locked"
        }
        if outcome.didNotTake > 0 {
            let pages: String = outcome.didNotTake == 1 ? "1 page" : "\(outcome.didNotTake) pages"
            // The COUNT and nothing else. This used to name a cause — "which
            // is what a folder kept in iCloud Drive does while it is
            // uploading" — and that is a confident wrong diagnosis on the one
            // other case that produces the same count: a volume with no
            // support for the flag at all, where NOTHING can ever be locked.
            // Say what happened; let whoever reads the report work out why.
            line += "; \(pages) would not stay locked this time"
        }
        return line
    }
}

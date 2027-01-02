import Foundation

/// One whole-course restore while it runs (`WholeCourseRestore.restore`): what
/// its halves share, so that the refusals can be asked on the main actor
/// between them while the halves themselves run away from it (#1257).
nonisolated final class WholeCourseRestoreUnderWay {

    // MARK: - Stored properties

    private let courseCode: String
    private let coursesDirectoryURL: URL
    private let zipURL: URL
    private let archiveURL: URL?
    private let undoStep: UndoRestoreBackupStep?

    /// Set once the backup is unpacked and checked, and nil again once the
    /// second half has taken it over.
    private var prepared: RestoreSwap.Prepared?

    /// This restore's own staging folder, for the refusals.
    private(set) var staging: URL

    /// A small backup's pictures: the store's shared lock is taken when
    /// they are searched for and let go in `end`, whether the restore
    /// returns or throws, so no sweep runs through the swap and its commit
    /// (785b-6a).
    private var mediaRestore: SharedMediaRestore?
    private var picturesNotPutBack: [String] = []

    /// Without a step the materials go back here; a step puts them back
    /// itself.
    private var unpackedCourse: URL?
    private var materials: MaterialsComingBack?

    // MARK: - Computed properties

    private var courseURL: URL {
        return coursesDirectoryURL.appendingPathComponent(courseCode)
    }

    // MARK: - Initializer

    init(
        courseCode: String, coursesDirectoryURL: URL, zipURL: URL, archiveURL: URL?, undoStep: UndoRestoreBackupStep?
    ) {
        self.courseCode = courseCode
        self.coursesDirectoryURL = coursesDirectoryURL
        self.zipURL = zipURL
        self.archiveURL = archiveURL
        self.undoStep = undoStep
        self.staging = RestoreSwap.restoringFolder(coursesDirectoryURL)
    }

    // MARK: - Functions

    /// Unpacks and checks. Nothing of the course has moved.
    func prepare(
        from source: RestoreSwap.Source, archiveBegan: Date?, hooks: RestoreSwap.Hooks,
        keepingWhatWasReplaced: ((URL) -> Void)?
    ) throws {
        let ready: RestoreSwap.Prepared = try RestoreSwap.prepare(
            fromZipAt: zipURL,
            courseCode: courseCode,
            backupFileName: zipURL.lastPathComponent,
            from: source,
            coursesDirectoryURL: coursesDirectoryURL,
            context: context(archiveBegan: archiveBegan, keepingWhatWasReplaced: keepingWhatWasReplaced),
            hooks: hooks
        )
        staging = ready.staging
        prepared = ready
    }

    /// Writes the Undo step and makes the swap, once the refusals have let it
    /// go ahead.
    func goAhead() throws -> RestoreSwap.Restored {
        guard let ready = prepared else {
            throw CocoaError(.fileNoSuchFile)
        }
        prepared = nil
        var restored: RestoreSwap.Restored = try RestoreSwap.goAhead(with: ready)
        restored.picturesNotPutBack = picturesNotPutBack
        restored.materialsNews = undoStep?.materialsNews ?? materials?.news
        undoStep?.finish(restored: true, stoppedPartWay: false)
        WholeCourseRestore.noteWhatWasKept(restored, courseCode: courseCode)
        return restored
    }

    /// Puts away what was made for a restore that did not go ahead, writes its
    /// line, and gives back what the caller throws.
    func leftAsItWas(after error: Error) -> Error {
        if let ready = prepared {
            // Refused between the halves.
            RestoreSwap.giveUp(ready)
            prepared = nil
        }
        if let failure = error as? RestoreSwap.Failure {
            var stoppedPartWay: Bool = false
            if case .stoppedPartWay = failure {
                stoppedPartWay = true
            }
            if !stoppedPartWay {
                materials?.takeAway()
            }
            undoStep?.finish(restored: false, stoppedPartWay: stoppedPartWay)
            // Locked again whatever happened: a reference course left as it
            // was is still a reference course.
            CourseRestorer.lockAfterARestore(courseAt: courseURL)
            WholeCourseRestore.noteLeftAsItWas(failure, courseCode: courseCode, backupFileName: zipURL.lastPathComponent)
            return WholeCourseRestore.problem(for: failure, courseCode: courseCode, courseURL: courseURL, archived: archiveURL != nil)
        }
        materials?.takeAway()
        undoStep?.finish(restored: false, stoppedPartWay: false)
        CourseRestorer.lockAfterARestore(courseAt: courseURL)
        if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
            // The step's begin met the list held by another change,
            // before the swap (the int26 sweep, MEDIUM 1): u7-22's
            // sentence and ruling 3's line. Nothing moved.
            let listIsBusy: Bool = RefusedForAnotherChange.listIsBusy(error)
            ActivityTrail.note(
                .courseRestoreLeftAsItWas,
                RefusedForAnotherChange.restoreCourseTrailLine(course: courseCode, listIsBusy: listIsBusy),
                course: courseCode,
                section: 0
            )
            return CourseRestorer.Problem.refusedForAnotherChange(
                RefusedForAnotherChange.restoreCourse(course: courseCode, listIsBusy: listIsBusy)
            )
        }
        WholeCourseRestore.noteLeftAsItWas(error, courseCode: courseCode, backupFileName: zipURL.lastPathComponent)
        return error
    }

    /// Lets the store's pictures go, whatever happened.
    func end() {
        mediaRestore?.end()
    }

    private func context(
        archiveBegan: Date?, keepingWhatWasReplaced: ((URL) -> Void)?
    ) -> RestoreSwap.Context {
        let courseCode: String = self.courseCode
        let coursesDirectoryURL: URL = self.coursesDirectoryURL
        let courseURL: URL = self.courseURL
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let backupFileName: String = zipURL.lastPathComponent
        let undoStep: UndoRestoreBackupStep? = self.undoStep
        var context: RestoreSwap.Context = RestoreSwap.Context(
            computer: SharedMediaStore.thisComputer,
            owner: ProcessLiveness.leaseBody(),
            now: { () -> String in
                return RestoreSettle.momentText(Date())
            },
            stamp: { () -> String in
                return ArchiveStamp.text(for: Date())
            },
            keptInPlace: WholeCourseRestore.keptInPlace,
            archiveURL: archiveURL,
            checkPayload: { (payload: URL) throws in
                if !CourseConfiguration.canBeRead(at: payload.appendingPathComponent("course_config.json")) {
                    throw CourseRestorer.Problem.backupSettingsUnreadable(courseCode)
                }
            },
            putMediaBack: { (unpacked: URL, payload: URL, liveCourse: URL?) throws in
                self.unpackedCourse = payload
                undoStep?.unpacked = unpacked
                undoStep?.payload = payload
                // A whole zip carries no list and passes straight on. A small
                // backup none of whose pictures can be found is not filled:
                // its marker stays, and the guard below refuses it with
                // nothing moved. Otherwise it goes ahead with every picture
                // found, and the rest reach the caller (#1002).
                let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
                self.picturesNotPutBack = try store.putPicturesBack(
                    unpackedAt: unpacked,
                    intoCourseAt: payload,
                    currentCourseFolderURL: liveCourse,
                    backupFileName: backupFileName,
                    holding: { (restore: SharedMediaRestore) in
                        self.mediaRestore = restore
                    }
                )
            },
            refuseUnlessMediaWasPutBack: { (unpacked: URL) throws in
                try SharedMediaStore.refuseUnlessItsMediaWasPutBack(unpackedAt: unpacked, backupFileName: backupFileName)
            },
            beforeTheSwap: { (_: URL) throws in
                // The restore's Undo step (#899 u7-5b): written once the
                // refusals have let it go ahead, before the first move.
                if let undoStep {
                    try undoStep.begin()
                } else if let unpackedCourse = self.unpackedCourse {
                    self.materials = try MaterialsComingBack.plan(besideTheCourseUnpackedAt: unpackedCourse, goingTo: courseURL)
                    try self.materials?.put()
                }
            },
            justBeforeTheSwap: { () in
                CourseRestorer.unlockForARestore(courseAt: courseURL)
                if !WholeCourseRestore.aLockedItemAtTheTopChangesNothing {
                    WholeCourseRestore.clearLocksAtTheTop(of: courseURL)
                }
                // Before the swap rather than after the commit (the plan
                // review, M9): a crash after the commit would otherwise
                // leave the old built site for a scheduled deploy to
                // publish over the restored pages.
                BuildOutputLocation.discardBuiltSites(forWorkingFolder: workingFolderURL, courseCode: courseCode)
            },
            afterCommit: { () in
                WholeCourseRestore.afterTheCommit(courseURL: courseURL)
            },
            keepingWhatWasReplaced: keepingWhatWasReplaced,
            archiveBegan: archiveBegan,
            leftOutOnPurpose: WholeCourseRestore.leftOutOnPurpose(courseURL: courseURL)
        )
        // Every whole-course restore through this door (from Backups, from
        // Archived, the Get Ready sheet's Restore Course) sets aside the
        // Undo steps left in flight in the course once it has replaced its
        // files, in the list's lock held across the swap (#899).
        context.holdingTheListAcrossTheSwap = { (swap: () -> Bool) throws in
            try UndoRestoreSetAside.swapHoldingTheList(
                inside: ["courses/" + courseCode], workingFolderRoot: workingFolderURL,
                course: courseCode,
                keeping: { () -> Int? in
                    return undoStep?.seq
                },
                swap
            )
        }
        context.journalStepAtTheSwap = { () -> String? in
            return undoStep?.stepID
        }
        return context
    }
}

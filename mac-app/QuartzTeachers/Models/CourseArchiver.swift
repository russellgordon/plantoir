import Foundation

/// Removes a course or one of its sections from the working folder —
/// but never destroys the content: the folder is zipped into
/// `courses/_backups/<CODE>/` first, matching the archive the setup
/// wizard writes before it changes a course.
enum CourseArchiver {

    // MARK: - Stored properties

    /// The backup that the one being saved takes the place of (#1068,
    /// `savesOfSeveralPages.theCopyOfTheCourse`): one saved before another
    /// change finished. It is deleted once the new one is saved, and never
    /// when the new one could not be. Set around one save by the menus'
    /// changes, the links checklist and Get Ready; nil for every other.
    @TaskLocal static var copyToReplace: URL?

    // MARK: - Functions

    /// How many of the ASSISTANT's backups of one course are kept.
    ///
    /// A course full of images makes a large zip, and the assistant saves one
    /// per conversation whether or not anybody asked for it, so without a
    /// limit a term of chats fills a disk with copies of copies.
    ///
    /// A teacher's OWN backups are never counted here and never pruned. They
    /// made those on purpose; deciding on their behalf that a backup from
    /// last month has expired is not the app's call to make.
    nonisolated static let mostBackupsKept: Int = 5

    #if DEBUG
    /// The pruning the last opening of a folder started, so a test can await
    /// it. Nothing in the product reads it.
    static var lastPrunedEveryCourse: Task<Int, Never>?
    #endif

    /// Saves a copy of an entire course — and touches nothing: the course
    /// stays exactly where it is. Made on purpose before risky editing so
    /// there is always a way back. Returns the backup that was written.
    ///
    /// The name (`<CODE>_backup_<timestamp>.zip`) is what separates a
    /// backup from an archive in the shared `_backups` folder, and who made
    /// it rides in the same name — see `BackupMaker`.
    ///
    /// The oldest backups of this course are pruned afterwards, so the
    /// folder settles at `mostBackupsKept` instead of growing forever — with
    /// one exception, added with the calendar fix: a backup whose stamp
    /// cannot be true is neither counted nor deleted. See `pruneBackups`.
    ///
    /// **Async, and the zip runs off the main actor** (#351): every zip in
    /// the app goes through `zipping`, which is `@concurrent`. The course's
    /// folder and code are read HERE, on the caller's actor, and only those
    /// cross; pruning comes back to this actor afterwards, because it is a
    /// directory listing and a few deletes, measured in milliseconds.
    @discardableResult
    static func backUpCourse(
        _ course: Course,
        coursesDirectoryURL: URL,
        for occasion: BackupOccasion
    ) async throws -> URL {
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: course.code, displayCode: course.displayCode)
        let backupURL: URL
        do {
            backupURL = try await backingUp(
                courseDirectoryPath: course.directoryURL.path,
                code: course.code,
                coursesDirectoryPath: coursesDirectoryURL.path,
                for: occasion
            )
        } catch {
            CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: course.code)
            throw error
        }
        // From here to the end there is no `await`: one turn. This copy's own
        // record ends before the pruning (#1145), which keeps every backup
        // of a course that is still being copied.
        CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: course.code)
        // The limit on what the folder's backups use (#1063). Its pass runs
        // after this turn, so after the fives; started first, because the
        // backup just made is held until its pass is over. Not awaited: a
        // saved copy never waits for it.
        BackupSpaceKeeper.start(after: backupURL, for: occasion, coursesDirectoryURL: coursesDirectoryURL)
        // Before the fives, so the backup this one replaces is not counted.
        if let copyToReplace {
            removeTheReplaced(copyToReplace, coursesDirectoryURL: coursesDirectoryURL)
        }
        pruneBackups(forCourseCode: course.code, coursesDirectoryURL: coursesDirectoryURL)
        return backupURL
    }

    /// Deletes a backup the one just saved takes the place of (#1068,
    /// `copyToReplace`), unless something still needs it: the question the
    /// five newest ask (`BackupSpaceKeeper.heldPaths`). Its own space pass is
    /// no hold: the pass passes over a file that has gone.
    private static func removeTheReplaced(_ replacedURL: URL, coursesDirectoryURL: URL) {
        let courseCode: String = replacedURL.deletingLastPathComponent().lastPathComponent
        guard !AssistMCPServer.isServing,
              FileManager.default.fileExists(atPath: replacedURL.path),
              let replaced = BackupItem.from(fileURL: replacedURL, courseCode: courseCode),
              let heldPaths = BackupSpaceKeeper.heldPaths(
                  of: [replaced], inCoursesDirectory: coursesDirectoryURL, countingThoseWaitingForTheirPass: false
              ),
              !heldPaths.contains(BackupSpace.comparablePath(replacedURL)) else {
            return
        }
        do {
            try FileManager.default.removeItem(at: replacedURL)
        } catch {
            return
        }
        WorkspaceModel.readTheBackupsAgain(inCoursesDirectory: coursesDirectoryURL)
    }

    /// Deletes the oldest backups of one course until only
    /// `mostBackupsKept` of them are left — counting only those whose stamp
    /// could be true, since the sort that decides which are "oldest" is a
    /// sort on the date in the file's NAME.
    ///
    /// Only backups: archives (`<CODE>_<timestamp>.zip`) and the setup
    /// wizard's automatic zips (`<timestamp>.zip`) share this folder, and
    /// deleting one of those would throw away the only copy of something a
    /// teacher deliberately put away. `BackupItem.from` accepts nothing but
    /// this convention's own names, so asking it is the whole safeguard.
    ///
    /// A backup something still needs is passed over (#1145,
    /// `backups.pruneHolds`), by the question the limit on backup space asks
    /// (`BackupSpaceKeeper.heldPaths`), and goes at a later pruning once it is
    /// free. When that cannot be told, nothing is deleted, and the trail says
    /// so (ruling 209.24N). The process an
    /// outside assistant talks to deletes nothing: it cannot see what the
    /// app's windows hold. The app deletes for it (`pruneEveryCourse`).
    static func pruneBackups(
        forCourseCode courseCode: String,
        coursesDirectoryURL: URL,
        undoJournal: UndoJournal? = nil
    ) {
        guard let contents = filesInTheBackups(ofCourse: courseCode, coursesDirectoryURL: coursesDirectoryURL) else {
            return
        }
        // One sweep after the removals, every time (785b-8): the only way a
        // picture a pruned small backup listed can leave the disk. Not
        // awaited: a saved copy never waits for a sweep.
        defer {
            SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
        }
        deleteThosePastTheFive(
            among: [courseCode: contents], coursesDirectoryURL: coursesDirectoryURL, undoJournal: undoJournal
        )
    }

    /// `pruneBackups` for every course of a working folder, in one turn
    /// (#1145, `backups.pruneHolds.appPrunes`): run when a window opens the
    /// folder and in each space pass, because the process an outside
    /// assistant talks to deletes nothing, and may be the only one that ever
    /// saves a copy of a course. Answers how many went.
    ///
    /// The listing runs off the main actor, and only courses that hold more
    /// than the five come back for the turn that asks and deletes, so an
    /// ordinary folder costs the window nothing.
    @discardableResult
    static func pruneEveryCourse(coursesDirectoryURL: URL) async -> Int {
        if AssistMCPServer.isServing {
            return 0
        }
        let crowded: [String] = await coursesWithMoreThanTheFive(coursesDirectoryURL: coursesDirectoryURL)
        if crowded.isEmpty {
            return 0
        }
        // From here to the end there is no `await`: one turn. Listed again,
        // because a backup may have come or gone since.
        var contents: [String: [URL]] = [:]
        for courseCode in crowded {
            contents[courseCode] = filesInTheBackups(ofCourse: courseCode, coursesDirectoryURL: coursesDirectoryURL)
        }
        let deleted: Int = deleteThosePastTheFive(among: contents, coursesDirectoryURL: coursesDirectoryURL)
        if deleted > 0 {
            WorkspaceModel.readTheBackupsAgain(inCoursesDirectory: coursesDirectoryURL)
        }
        return deleted
    }

    /// Starts `pruneEveryCourse` for a folder a window has just opened, and
    /// returns at once; one sweep follows when something went.
    static func startPruningEveryCourse(coursesDirectoryURL: URL) {
        let pruning: Task<Int, Never> = Task {
            let deleted: Int = await pruneEveryCourse(coursesDirectoryURL: coursesDirectoryURL)
            if deleted > 0 {
                SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
            }
            return deleted
        }
        #if DEBUG
        lastPrunedEveryCourse = pruning
        #endif
    }

    /// The codes of the courses with a backup past the five.
    @concurrent
    private static func coursesWithMoreThanTheFive(coursesDirectoryURL: URL) async -> [String] {
        let backupsURL: URL = coursesDirectoryURL.appendingPathComponent("_backups")
        let courseFolders: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: backupsURL, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        )) ?? []
        var crowded: [String] = []
        for courseFolder in courseFolders {
            let courseCode: String = courseFolder.lastPathComponent
            guard let contents = filesInTheBackups(ofCourse: courseCode, coursesDirectoryURL: coursesDirectoryURL) else {
                continue
            }
            if !pastTheFive(among: contents, ofCourse: courseCode, notCounting: []).isEmpty {
                crowded.append(courseCode)
            }
        }
        return crowded
    }

    /// The working folders `keptBecauseItCouldNotTell` is written for, until
    /// it can be told again: a saved copy prunes twice.
    private static var foldersItCouldNotTellAbout: Set<String> = []

    /// The trail's line (`activityTrail`, "older backups kept"; ruling 209.24N).
    nonisolated static let keptBecauseItCouldNotTell: String =
        "removed no older backups: Plantoir could not tell which are still needed"

    /// What is in one course's folder of backups, or nil when it does not list.
    nonisolated private static func filesInTheBackups(ofCourse courseCode: String, coursesDirectoryURL: URL) -> [URL]? {
        let backupsURL: URL = coursesDirectoryURL
            .appendingPathComponent("_backups")
            .appendingPathComponent(courseCode)
        return try? FileManager.default.contentsOfDirectory(
            at: backupsURL,
            includingPropertiesForKeys: nil,
            options: [.skipsHiddenFiles]
        )
    }

    /// Deletes the backups past the five of each course in `contents` that
    /// nothing holds, and answers how many. Asked and deleted in one turn of
    /// the main actor, so nothing can take hold of one between the two.
    @discardableResult
    private static func deleteThosePastTheFive(
        among contents: [String: [URL]],
        coursesDirectoryURL: URL,
        undoJournal: UndoJournal? = nil
    ) -> Int {
        if AssistMCPServer.isServing {
            return 0
        }
        // A zip a step on the Undo list names (#899 u7-2, `heldBy`) holds
        // that step's folder: never pruned while the step is on the list,
        // and not counted among the five. The list is the working folder's
        // own (#899 M1); a folder with no identifier has never had a step.
        let root: URL = coursesDirectoryURL.deletingLastPathComponent()
        let heldByTheList: Set<String>? = UndoHeldByZip.zipsTheListMayNeed(root: root, journal: undoJournal)
        var leaving: [BackupItem] = []
        for (courseCode, files) in contents {
            leaving.append(contentsOf: pastTheFive(among: files, ofCourse: courseCode, notCounting: heldByTheList ?? []))
        }
        if leaving.isEmpty {
            return 0
        }
        let folder: String = BackupSpace.comparablePath(root)
        guard heldByTheList != nil,
              let heldPaths = BackupSpaceKeeper.heldPaths(of: leaving, inCoursesDirectory: coursesDirectoryURL) else {
            if foldersItCouldNotTellAbout.insert(folder).inserted {
                ActivityTrail.note(.olderBackupsKept, keptBecauseItCouldNotTell)
            }
            return 0
        }
        foldersItCouldNotTellAbout.remove(folder)
        var deleted: Int = 0
        for backup in leaving where !heldPaths.contains(BackupSpace.comparablePath(backup.fileURL)) {
            do {
                try FileManager.default.removeItem(at: backup.fileURL)
                deleted += 1
            } catch {
                // Tried again at the next pruning, as ever.
                continue
            }
        }
        return deleted
    }

    /// The assistant's backups past its five newest, and the menus' past
    /// theirs, among one course's `contents`. `heldByTheList` (paths of zips
    /// the Undo list names) are not counted.
    nonisolated private static func pastTheFive(
        among contents: [URL], ofCourse courseCode: String, notCounting heldByTheList: Set<String>
    ) -> [BackupItem] {
        // ONLY the assistant's own backups are pruned.
        //
        // A teacher's backup is a decision — they pressed Back Up because they
        // were about to do something they were unsure of, or Plantoir saved one
        // on their behalf before an action it took for them (getting a course
        // ready for a new year, renaming the unit word, replacing a reference
        // course, Copy a Page; 785b-4). Deleting that on a schedule
        // they never agreed to is the app overruling them about their own
        // work. The assistant's are different in kind: it makes one per
        // conversation whether or not anybody asked, so it is the assistant's
        // job to clear up after itself.
        //
        // A consequence worth knowing: the five kept are five ASSISTANT
        // backups. A teacher with twenty of their own keeps all twenty, and
        // they do not crowd out the assistant's five.
        // The Section menu's own copies (#457) are pruned the same way and
        // counted APART: five of the menu's are kept beside five of the
        // assistant's, so a busy afternoon of menu changes never pushes the
        // copy an open conversation's Restore button needs off the disk.
        var backups: [BackupItem] = []
        var menuBackups: [BackupItem] = []
        for fileURL in contents {
            guard let backup = BackupItem.from(fileURL: fileURL, courseCode: courseCode) else {
                continue
            }
            if heldByTheList.contains(fileURL.standardizedFileURL.path) {
                continue
            }
            if case .menu = backup.maker {
                if ArchiveStamp.couldHaveBeenStamped(backup.backedUpAt) {
                    menuBackups.append(backup)
                }
                continue
            }
            guard case .assistant = backup.maker else {
                continue
            }
            // A stamp that cannot be true is not allowed to decide what gets
            // DELETED. `ArchiveStamp` still reads such a name — a zip carried
            // from a Mac whose calendar this one does not use, say — so the
            // teacher can see it and restore it; but its date is the one
            // thing about it that is known to be wrong, and this list is
            // sorted by date before the tail of it is thrown away. A copy
            // stamped 2569 would sort as the NEWEST thing in the folder and
            // quietly take a real backup's place among the five that are
            // kept. Left out, it is never counted and never deleted.
            guard ArchiveStamp.couldHaveBeenStamped(backup.backedUpAt) else {
                continue
            }
            backups.append(backup)
        }
        return allButTheNewest(of: backups) + allButTheNewest(of: menuBackups)
    }

    /// All but the `mostBackupsKept` newest of `backups`.
    nonisolated private static func allButTheNewest(of backups: [BackupItem]) -> [BackupItem] {
        if backups.count <= mostBackupsKept {
            return []
        }

        // Newest first. Two backups made in the same second are ordered by
        // name, so the answer is the same every time it is asked.
        var newestFirst: [BackupItem] = backups
        newestFirst.sort { first, second in
            if first.backedUpAt == second.backedUpAt {
                return first.fileURL.lastPathComponent > second.fileURL.lastPathComponent
            }
            return first.backedUpAt > second.backedUpAt
        }

        var pastTheNewest: [BackupItem] = []
        for (position, backup) in newestFirst.enumerated() where position >= mostBackupsKept {
            pastTheNewest.append(backup)
        }
        return pastTheNewest
    }

    /// Writes an archive of an entire course folder without removing it —
    /// for restores, which replace the course's CONTENTS in place so
    /// Obsidian's file watcher (anchored to the folder) keeps up.
    /// Returns the archive that was written.
    @discardableResult
    ///
    /// `moment` is the clock, handed in only by the tests.
    ///
    /// The course's materials are in it, wherever their folder is (ruling 376).
    static func archiveCourse(_ course: Course, coursesDirectoryURL: URL, moment: Date = Date()) async throws -> URL {
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: course.code, displayCode: course.displayCode)
        defer {
            CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: course.code)
        }
        return try await zipping(
            folderPath: course.directoryURL.path,
            archiveName: unusedArchiveName(
                prefix: course.code, moment: moment, courseCode: course.code, coursesDirectoryURL: coursesDirectoryURL
            ),
            courseCode: course.code,
            coursesDirectoryPath: coursesDirectoryURL.path,
            withMaterials: true
        )
    }

    /// The action keys of the two removals' steps (`undoJournal.stepKeys`).
    static let removeCourseAction: String = "removeCourse"

    static let removeSectionAction: String = "removeSection"

    /// A deploy set for later that a removal turns off, planned as one
    /// `external` op of its step (#899 u7-3): its target
    /// (`scheduledDeploy:<label>`), what it holds now, and its section.
    nonisolated struct DeployToTurnOff: Equatable, Sendable {

        // MARK: - Stored properties

        let target: String

        let value: UndoJSON

        let section: Int
    }

    /// Archives and removes an entire course folder.
    /// Returns the archive that was written.
    ///
    /// **One step** (#899 u7-3): the archive is made first, as it always
    /// was; then the folder is
    /// taken out as a `removeTree` held by that archive (`heldBy`), with
    /// each deploy set for later in `deploysToTurnOff` as an `external` op
    /// to nothing and the reference shelf's record of the course
    /// (`ReferenceShelfStore.forgetRemoved`), all or none. Undo puts the
    /// course back from the archive; Redo removes it again. The archive is
    /// listed under Archived exactly while the course is removed (#899 Mac
    /// B, Round 37 number 11): the step moves it there from the held place,
    /// so Undo takes it off the list and Redo lists it again; a removal
    /// refused before its step is made leaves it in Archived.
    ///
    /// `beforeRemoving` runs after the zip and before the step: a removal
    /// refuses there, by throwing, when the course became busy during the
    /// zip. The archive stays. A locked reference course needs nothing
    /// here: the door lifts the locks only once the folder is out of its
    /// place (U4c-4), so a refused step leaves it locked as it was.
    @discardableResult
    static func archiveAndRemoveCourse(
        _ course: Course,
        coursesDirectoryURL: URL,
        deploysToTurnOff: [DeployToTurnOff] = [],
        places: UndoExternalPlaces = UndoAppPlaces(),
        moment: Date = Date(),
        beforeRemoving: () throws -> Void = {}
    ) async throws -> URL {
        let archiveURL: URL = try await archiveCourse(course, coursesDirectoryURL: coursesDirectoryURL, moment: moment)
        try beforeRemoving()
        let courseURL: URL = course.directoryURL
        let step: JournaledStep = JournaledStep(
            course: course, section: nil,
            maker: UndoStepMaker(madeBy: "menu", action: removeCourseAction), holds: "course"
        )
        step.places = places
        // The folder's listing, read and hashed off the main actor, with
        // what the archive leaves out held for the step (Round 14).
        let leftOutZip: URL? = try await holdingWhatTheArchiveLeavesOut(
            of: courseURL, heldBy: archiveURL, rule: .courseFolder, course: course,
            coursesDirectoryURL: coursesDirectoryURL, into: step
        )
        // Listed under Archived exactly while the course is removed (Round
        // 37 number 11): held out of sight until the step's own move.
        let heldArchiveURL: URL
        do {
            heldArchiveURL = try await holdingTheArchiveForItsMove(
                archiveURL, coursesDirectoryURL: coursesDirectoryURL, into: step
            )
        } catch {
            CourseArchiver.letGoOfLeftOut(leftOutZip, after: error)
            throw error
        }
        for deploy in deploysToTurnOff {
            step.setExternal(deploy.target, from: deploy.value, to: nil)
        }
        // Its folder name is free once the step is made, and the next course
        // of that code and year is given it: the group it was in on the
        // reference shelf goes with it, so the stranger is not filed there
        // (#572 plan review H2). The shelf's lock, then the list's.
        let shelfLock: ReferenceShelfStore.HeldLock = ReferenceShelfStore.HeldLock(
            on: coursesDirectoryURL.appendingPathComponent(".internal")
        )
        let shelfWillChange: Bool = ReferenceShelfStore.forgetRemoved(
            course.code, coursesDirectoryURL: coursesDirectoryURL, into: step
        )
        do {
            try await Task.detached(priority: .userInitiated) {
                try step.make()
            }.value
        } catch {
            shelfLock.release()
            CourseArchiver.letGoOfLeftOut(leftOutZip, after: error)
            CourseArchiver.putTheArchiveBack(heldArchiveURL, at: archiveURL, after: error)
            throw error
        }
        shelfLock.release()
        if shelfWillChange {
            ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        }
        // The built website lives OUTSIDE the working folder now, so removing
        // the course folder no longer removes it — see `BuildOutputLocation`.
        // Two reasons it has to go with the course: it is otherwise invisible
        // litter in Application Support that nothing will ever name again, and
        // a course of the same code restored later would find a built site
        // older than its own pages and be told it was up to date. Not a step:
        // a build is made again from the pages (an Undo brings the pages).
        BuildOutputLocation.discardBuild(
            forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(),
            courseCode: course.code
        )
        return archiveURL
    }

    /// One course of a group being removed: its archive, where that is held
    /// until the step lists it, and what the archive leaves out.
    private struct TakenFromAGroup {

        // MARK: - Stored properties

        let course: Course

        let archiveURL: URL

        var heldArchiveURL: URL?

        var leftOutZip: URL?
    }

    /// Archives and removes a made group and every course in it (#1002).
    /// Returns the archives that were written.
    ///
    /// **One step** with no course, made of what `archiveAndRemoveCourse`
    /// plans for each course: every course is archived first, then each
    /// folder is a `removeTree` held by its archive, with its archive's move
    /// into Archived; the deploys set for later; and the shelf's file, as
    /// ONE change (`ReferenceShelfStore.planGroupRemoval`). All or none.
    ///
    /// A failure before the step is made leaves the courses, the group and
    /// Archived as they were: the archives just made go again. The shelf's
    /// lock is taken before the list's and held off the main actor, from the
    /// reading of the shelf's file until the step is made.
    @discardableResult
    static func archiveAndRemoveGroup(
        withID groupID: String,
        courses: [Course],
        coursesDirectoryURL: URL,
        deploysToTurnOff: [DeployToTurnOff] = [],
        places: UndoExternalPlaces = UndoAppPlaces(),
        moment: Date = Date(),
        beforeRemoving: () throws -> Void = {}
    ) async throws -> [URL] {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let step: JournaledStep = JournaledStep(
            workingFolder: workingFolderURL, maker: ReferenceShelfStore.menu(ReferenceShelfStore.removeGroupAction)
        )
        step.places = places
        var taken: [TakenFromAGroup] = []
        do {
            for course in courses {
                let archiveURL: URL = try await archiveCourse(course, coursesDirectoryURL: coursesDirectoryURL, moment: moment)
                taken.append(TakenFromAGroup(course: course, archiveURL: archiveURL))
            }
            try beforeRemoving()
            for index in taken.indices {
                let course: Course = taken[index].course
                taken[index].leftOutZip = try await holdingWhatTheArchiveLeavesOut(
                    of: course.directoryURL, heldBy: taken[index].archiveURL, rule: .courseFolder, course: course,
                    coursesDirectoryURL: coursesDirectoryURL, into: step
                )
                taken[index].heldArchiveURL = try await holdingTheArchiveForItsMove(
                    taken[index].archiveURL, coursesDirectoryURL: coursesDirectoryURL, into: step
                )
            }
            for deploy in deploysToTurnOff {
                step.setExternal(deploy.target, from: deploy.value, to: nil)
            }
            var archiveNames: [String: String] = [:]
            for one in taken {
                archiveNames[one.course.code] = one.archiveURL.lastPathComponent
            }
            let namesByFolder: [String: String] = archiveNames
            try await Task.detached(priority: .userInitiated) {
                let shelfLock: ReferenceShelfStore.HeldLock = ReferenceShelfStore.HeldLock(
                    on: coursesDirectoryURL.appendingPathComponent(".internal")
                )
                defer {
                    shelfLock.release()
                }
                try ReferenceShelfStore.planGroupRemoval(
                    withID: groupID, archiveNames: namesByFolder, coursesDirectoryURL: coursesDirectoryURL, into: step
                )
                try step.make()
            }.value
        } catch {
            for one in taken {
                letGoOfLeftOut(one.leftOutZip, after: error)
                // `letGoOfLeftOut`'s own rule: nothing a step that may be on
                // the list names is deleted.
                letGoOfLeftOut(one.heldArchiveURL, after: error)
                letGoOfLeftOut(one.archiveURL, after: error)
            }
            throw error
        }
        ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        var archiveURLs: [URL] = []
        for one in taken {
            BuildOutputLocation.discardBuild(forWorkingFolder: workingFolderURL, courseCode: one.course.code)
            archiveURLs.append(one.archiveURL)
        }
        return archiveURLs
    }

    /// Archives and removes one section folder, and takes that section
    /// out of the course's saved settings so it stops being listed.
    /// `beforeRemoving` runs after the zip and before anything is deleted, as
    /// for a whole course.
    ///
    /// **One step** (#899 u7-3), as for a whole course: the section's
    /// folder a `removeTree` held by the section's archive, the settings'
    /// `section_numbers` and `num_sections` as `editJSON` ops, and the
    /// section's deploys set for later as `external` ops, all or none.
    @discardableResult
    static func archiveAndRemoveSection(
        _ sectionNumber: Int,
        from course: Course,
        coursesDirectoryURL: URL,
        deploysToTurnOff: [DeployToTurnOff] = [],
        places: UndoExternalPlaces = UndoAppPlaces(),
        beforeRemoving: () throws -> Void = {}
    ) async throws -> URL {
        let sectionURL: URL = course.sectionDirectoryURL(forSection: sectionNumber)
        let archiveURL: URL = try await archivingSection(sectionNumber, of: course, coursesDirectoryURL: coursesDirectoryURL)
        try beforeRemoving()
        let step: JournaledStep = JournaledStep(
            course: course, section: sectionNumber,
            maker: UndoStepMaker(madeBy: "menu", action: removeSectionAction), holds: "course"
        )
        step.places = places
        // A section whose folder is already gone has only its settings to
        // change. What the archive leaves out is held for the step (Round 14).
        var leftOutZip: URL?
        var heldArchiveURL: URL?
        if FileManager.default.fileExists(atPath: sectionURL.path) {
            leftOutZip = try await holdingWhatTheArchiveLeavesOut(
                of: sectionURL, heldBy: archiveURL, rule: .everyItem, course: course,
                coursesDirectoryURL: coursesDirectoryURL, into: step
            )
            // Listed under Archived exactly while the section is removed
            // (Round 37 number 11), as for a whole course.
            do {
                heldArchiveURL = try await holdingTheArchiveForItsMove(
                    archiveURL, coursesDirectoryURL: coursesDirectoryURL, into: step
                )
            } catch {
                CourseArchiver.letGoOfLeftOut(leftOutZip, after: error)
                throw error
            }
        }
        do {
            var remainingSections: [Int] = []
            for existingSection in course.sectionNumbers {
                if existingSection != sectionNumber {
                    remainingSections.append(existingSection)
                }
            }
            remainingSections.sort()
            let leaveTheSectionOut: ([String: Any]) -> [String: Any] = { values in
                var changed: [String: Any] = values
                changed["section_numbers"] = remainingSections
                changed["num_sections"] = remainingSections.count
                return changed
            }
            let plannedSettings: CourseConfiguration.PlannedWrite = try course.configuration.planRecordOnDisk(
                leaveTheSectionOut, at: course.configFileURL, into: step
            )
            for deploy in deploysToTurnOff {
                step.setExternal(deploy.target, from: deploy.value, to: nil)
            }
            try await Task.detached(priority: .userInitiated) {
                try step.make()
            }.value
            course.configuration.finishRecord(plannedSettings, leaveTheSectionOut)
        } catch {
            CourseArchiver.letGoOfLeftOut(leftOutZip, after: error)
            if let heldArchiveURL {
                CourseArchiver.putTheArchiveBack(heldArchiveURL, at: archiveURL, after: error)
            }
            throw error
        }

        // This section's built website goes with it, for the same reason the
        // whole course's does: a section restored later carries the timestamps
        // it had when it was archived, which can be OLDER than the site built
        // from it — so a build left standing would read as up to date and
        // publish pages the teacher had already replaced.
        BuildOutputLocation.discardSectionBuild(
            forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(),
            courseCode: course.code,
            sectionNumber: sectionNumber
        )
        return archiveURL
    }

    /// What a zip of a folder leaves out that Undo puts back (#899 u7-3,
    /// Russell's Round 14, "Back exactly"): `held`, the paths inside the
    /// folder of every item named in `excludedFromArchives` (and of any
    /// add-on folder of Plantoir's that is not exactly as the app carries
    /// it), which Plantoir zips into the held place for the step; and
    /// `addOns`, Plantoir's figure add-ons exactly as a pass makes them,
    /// which Undo puts back from the app's carried copy.
    nonisolated struct LeftOutOfTheArchive: Equatable, Sendable {

        // MARK: - Stored properties

        let held: [String]

        let addOns: [String]
    }

    /// Reads what a zip of the folder at `folderURL` leaves out, by the
    /// archive's own rules (`archiveRules`), past what the folder's listing
    /// leaves out anyway (`rule`: `.DS_Store`, and a course's built site at
    /// its top). Never follows a link.
    nonisolated static func leftOutOfTheArchive(
        inFolderAt folderURL: URL, rule: UndoTreeListing.Rule, carriedAddOns: URL?
    ) -> LeftOutOfTheArchive {
        var held: [String] = []
        var addOns: [String] = []
        var addOnPaths: Set<String> = []
        if !ObsidianFigureAddOns.backupExclusions(forFolderAt: folderURL).isEmpty {
            let pluginsURL: URL = folderURL
                .appendingPathComponent(ObsidianAddOns.settingsFolderName, isDirectory: true)
                .appendingPathComponent("plugins", isDirectory: true)
            for name in ObsidianFigureAddOns.plantoirAddOnFolders(inPluginsAt: pluginsURL) {
                let path: String = ObsidianAddOns.settingsFolderName + "/plugins/" + name
                addOnPaths.insert(path)
                if isExactlyAsCarried(name, at: pluginsURL.appendingPathComponent(name, isDirectory: true), carriedAddOns: carriedAddOns) {
                    addOns.append(name)
                } else {
                    held.append(path)
                }
            }
        }
        var waiting: [String] = [""]
        while !waiting.isEmpty {
            let prefix: String = waiting.removeFirst()
            let here: URL = prefix.isEmpty ? folderURL : UndoPlacePath.url(root: folderURL, relative: prefix)
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: here.path) else {
                continue
            }
            for name in names.sorted() {
                let path: String = prefix.isEmpty ? name : prefix + "/" + name
                if addOnPaths.contains(path) || rule.leavesOut(name, inside: prefix) {
                    continue
                }
                if excludedFromArchives.contains(name) {
                    held.append(path)
                    continue
                }
                var status: stat = stat()
                if lstat(here.appendingPathComponent(name).path, &status) == 0 && (status.st_mode & S_IFMT) == S_IFDIR {
                    waiting.append(path)
                }
            }
        }
        return LeftOutOfTheArchive(held: held, addOns: addOns)
    }

    /// Whether an add-on folder of Plantoir's is exactly what a pass makes
    /// from the app's carried copy (`ObsidianFigureAddOns.carriedFolder`):
    /// a pinned id, the same files, byte for byte, and nothing else.
    nonisolated static func isExactlyAsCarried(_ id: String, at folderURL: URL, carriedAddOns: URL?) -> Bool {
        guard let carriedAddOns else {
            return false
        }
        var pinned: ObsidianFigureAddOn?
        for addOn in ObsidianFigureAddOns.pinned where addOn.id == id {
            pinned = addOn
        }
        guard let addOn = pinned,
              let made = ObsidianFigureAddOns.carriedFolder(of: addOn, in: carriedAddOns),
              let found = ObsidianFigureAddOns.readFolder(at: folderURL) else {
            return false
        }
        return found.folders.isEmpty && found.files == made.files
    }

    /// Zips `paths` (inside the folder at `folderURL`) into a new zip in the
    /// held place (`UndoHeldByZip.heldPlace`), laid out as the archive is
    /// (the folder's own name at the top), links kept as links. Nil when
    /// there is nothing to hold.
    nonisolated static func holdLeftOut(_ paths: [String], ofFolderAt folderURL: URL, workingFolderURL: URL) throws -> URL? {
        if paths.isEmpty {
            return nil
        }
        let heldURL: URL = workingFolderURL.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        try FileManager.default.createDirectory(at: heldURL, withIntermediateDirectories: true)
        let zipURL: URL = heldURL.appendingPathComponent("\(folderURL.lastPathComponent)-left-out-\(UUID().uuidString).zip")
        var names: String = ""
        for path in paths {
            names += folderURL.lastPathComponent + "/" + path + "\n"
        }
        let zipper: Process = Process()
        zipper.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        zipper.arguments = ["-r", "-q", "-X", "-y", zipURL.path, "-@"]
        zipper.currentDirectoryURL = folderURL.deletingLastPathComponent()
        let input: Pipe = Pipe()
        zipper.standardInput = input
        let output: Pipe = Pipe()
        zipper.standardOutput = output
        let errors: Pipe = Pipe()
        zipper.standardError = errors
        try zipper.run()
        input.fileHandleForWriting.write(Data(names.utf8))
        try input.fileHandleForWriting.close()
        let collected: ProgramPipes.Collected = ProgramPipes.readToTheEnd(output: output, errors: errors)
        zipper.waitUntilExit()
        if zipper.terminationStatus != 0 {
            try? FileManager.default.removeItem(at: zipURL)
            // The removal fails as it does when the archive itself cannot
            // be written, in those same words: nothing new is said (Round 14).
            throw couldNotWriteTheArchive(status: zipper.terminationStatus, zipSaid: collected)
        }
        return zipURL
    }

    /// Plans a removal's take-out with what its archive leaves out held
    /// (#899 u7-3, Round 14): reads what is left out, zips what Plantoir
    /// must hold into the held place, and plans the `removeTree` held by
    /// the archive, the held zip and the add-ons. Gives back the held zip,
    /// which the caller lets go of if the step is not made.
    nonisolated static func takeOut(
        _ folderURL: URL, heldBy archiveURL: URL, rule: UndoTreeListing.Rule, workingFolderURL: URL, into step: JournaledStep
    ) throws -> URL? {
        let leftOut: LeftOutOfTheArchive = leftOutOfTheArchive(
            inFolderAt: folderURL, rule: rule, carriedAddOns: UndoHeldByZip.carriedAddOnsURL
        )
        let heldZip: URL? = try holdLeftOut(leftOut.held, ofFolderAt: folderURL, workingFolderURL: workingFolderURL)
        do {
            try step.takeOutTree(
                at: folderURL, heldBy: archiveURL, inZip: folderURL.lastPathComponent, leftOut: heldZip, addOns: leftOut.addOns
            )
        } catch {
            if let heldZip {
                try? FileManager.default.removeItem(at: heldZip)
            }
            throw error
        }
        return heldZip
    }

    /// `takeOut` off the main actor, its held zip recorded as a copy of the
    /// course for exactly as long as it runs, as the archive's zip is, so
    /// Quit waits for it (#351). Ended before the step is made.
    private static func holdingWhatTheArchiveLeavesOut(
        of folderURL: URL,
        heldBy archiveURL: URL,
        rule: UndoTreeListing.Rule,
        course: Course,
        coursesDirectoryURL: URL,
        into step: JournaledStep
    ) async throws -> URL? {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        CourseActivity.beginCopy(folderPath: workingFolderURL.path, courseCode: course.code, displayCode: course.displayCode)
        defer {
            CourseActivity.endCopy(folderPath: workingFolderURL.path, courseCode: course.code)
        }
        return try await Task.detached(priority: .userInitiated) {
            return try CourseArchiver.takeOut(
                folderURL, heldBy: archiveURL, rule: rule, workingFolderURL: workingFolderURL, into: step
            )
        }.value
    }

    /// Renames a removal's archive into the hidden held place
    /// (`UndoHeldByZip.heldPlace`, the same name) and plans the step's move
    /// of it back to `archiveURL`, made with the step (#899 Mac B, Russell's
    /// Round 37 number 11): Undo takes it off Archived into the held place,
    /// Redo lists it again, and the `removeTree`'s `heldBy` names it in
    /// Archived, where the step leaves it (`UndoHeldByZip.zipNow`). A rename
    /// keeps the identity the take-out read. Gives back the held place's
    /// copy; the caller puts it back if the step is not made.
    nonisolated static func holdTheArchiveForItsMove(
        _ archiveURL: URL, workingFolderURL: URL, into step: JournaledStep
    ) throws -> URL {
        let heldURL: URL = workingFolderURL.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        try FileManager.default.createDirectory(at: heldURL, withIntermediateDirectories: true)
        let heldArchiveURL: URL = heldURL.appendingPathComponent(archiveURL.lastPathComponent)
        try FileManager.default.moveItem(at: archiveURL, to: heldArchiveURL)
        if !step.move(heldArchiveURL, to: archiveURL) {
            try? FileManager.default.moveItem(at: heldArchiveURL, to: archiveURL)
            let refusal: UndoRefusal = .cannotTellNow(path: archiveURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: archiveURL.lastPathComponent)
        }
        return heldArchiveURL
    }

    /// `holdTheArchiveForItsMove` off the main actor: the move's plan reads
    /// the whole archive, which can take a moment for a large course.
    private static func holdingTheArchiveForItsMove(
        _ archiveURL: URL, coursesDirectoryURL: URL, into step: JournaledStep
    ) async throws -> URL {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        return try await Task.detached(priority: .userInitiated) {
            return try CourseArchiver.holdTheArchiveForItsMove(
                archiveURL, workingFolderURL: workingFolderURL, into: step
            )
        }.value
    }

    /// Puts a removal's archive back in Archived when its step was not made
    /// (refused, or the list not written), so it stays there as before
    /// Round 37 number 11. A step a test stopped part way, or one left part
    /// way, is the list's recovery's to settle, its move with it: left.
    nonisolated static func putTheArchiveBack(_ heldArchiveURL: URL, at archiveURL: URL, after error: Error) {
        if let stepError = error as? JournaledStepError {
            switch stepError {
            case .stoppedByATest, .leftPartWay, .couldNotFinish:
                return
            default:
                break
            }
        }
        let fileManager: FileManager = FileManager.default
        if fileManager.fileExists(atPath: heldArchiveURL.path) && !fileManager.fileExists(atPath: archiveURL.path) {
            try? fileManager.moveItem(at: heldArchiveURL, to: archiveURL)
        }
    }

    /// Deletes a held zip whose step was not made (refused, or the list not
    /// written). A step a test stopped part way, or one left part way, may
    /// be on the list, and recovery needs its zip: kept.
    nonisolated static func letGoOfLeftOut(_ heldZip: URL?, after error: Error) {
        guard let heldZip else {
            return
        }
        if let stepError = error as? JournaledStepError {
            switch stepError {
            case .stoppedByATest, .leftPartWay, .couldNotFinish:
                return
            default:
                break
            }
        }
        try? FileManager.default.removeItem(at: heldZip)
    }

    /// The section's zip, recorded as a copy for exactly as long as it runs —
    /// ended BEFORE `beforeRemoving` asks whether the course is busy, or the
    /// removal would find its own copy in the way.
    /// Also the copy made of the section that is there before an archived one
    /// takes its place (#1162).
    static func archivingSection(
        _ sectionNumber: Int,
        of course: Course,
        coursesDirectoryURL: URL
    ) async throws -> URL {
        let sectionURL: URL = course.sectionDirectoryURL(forSection: sectionNumber)
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: course.code, displayCode: course.displayCode)
        defer {
            CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: course.code)
        }
        return try await zipping(
            folderPath: sectionURL.path,
            archiveName: unusedArchiveName(
                prefix: "\(course.code)-section\(sectionNumber)", moment: Date(),
                courseCode: course.code, coursesDirectoryURL: coursesDirectoryURL
            ),
            courseCode: course.code,
            coursesDirectoryPath: coursesDirectoryURL.path
        )
    }

    /// Things that are rebuilt rather than written, and so are left out of
    /// an archive. `.merged_output` is the important one: it holds a whole
    /// Quartz checkout with its dependencies, which dwarfs the course a
    /// teacher actually wrote and can always be produced again.
    ///
    /// The same list the setup wizard uses for its own backups. Plantoir's
    /// own Obsidian add-ons are left out too, by marker rather than by name
    /// (`ObsidianFigureAddOns.backupExclusions`, #495) — and by the wizard
    /// (`setup_course.backup_existing_course_dir`).
    nonisolated static let excludedFromArchives: [String] = [
        ".merged_output",
        "node_modules",
        ".git",
        ".quartz-cache",
        ".cache",
        "dist",
        "build",
        "out",
        "__pycache__",
        ".DS_Store",
    ]

    /// What every zip of a course folder leaves out, as `zip -x` arguments
    /// and as the names that put a file out wherever they appear in its
    /// path. The whole zip (`archive`) and the small backup that keeps Media
    /// once (`SharedMediaStore.writeSmallBackup`, #785) both take it from
    /// here, so the two cannot come to hold different courses.
    nonisolated static func archiveRules(forFolderAt folderURL: URL) -> SharedMediaStore.ArchiveRules {
        var exclusions: [String] = []
        var names: Set<String> = []
        for name in excludedFromArchives {
            exclusions.append("*/\(name)/*")
            exclusions.append("*/\(name)")
            names.insert(name)
        }
        // Plantoir's own Obsidian add-ons for diagrams and graphs (#495):
        // 12.9 MB per course that the next pass puts back, on any Mac whose
        // answer is yes. Only the folders carrying Plantoir's marker — the
        // teacher's own add-ons are theirs and are kept — and the list stays,
        // so a restored course has them listed when they come back.
        for pattern in ObsidianFigureAddOns.backupExclusions(forFolderAt: folderURL) {
            exclusions.append(pattern)
        }
        return SharedMediaStore.ArchiveRules(zipExclusions: exclusions, namesLeftOut: names)
    }

    /// The same backup as `backUpCourse`, for a caller that has a FOLDER
    /// rather than a loaded course — without the pruning, which a caller that
    /// wants it does back on its own actor.
    ///
    /// **A whole backup takes real time.** Measured on Russell's ICS4U with
    /// this very command: **9.7 s and 467 MB**, because `Media` is not in
    /// `excludedFromArchives` and 487 MB of pictures are zipped every time.
    /// So only a Back Up the teacher pressed is whole; every other copy keeps
    /// its pictures once (`keepingPicturesOnce`, #785, 785b-5b).
    /// `Course` is `@Observable` and not `Sendable`, so the folder and the
    /// code are what cross rather than the course itself.
    ///
    /// `occasion` says why the copy is made (785b-4) and is the one thing
    /// that chooses whole or small (`keepsPicturesOnce`); its maker's
    /// `nameSuffix` ends the name (`backupName`): empty for a teacher's
    /// backup and for one saved before an action, which are never pruned —
    /// see `pruneBackups`.
    @concurrent
    static func backingUp(
        courseDirectoryPath: String,
        code: String,
        coursesDirectoryPath: String,
        for occasion: BackupOccasion
    ) async throws -> URL {
        // A course that is not there, its working folder moved: making the
        // folder for its backups would make the working folder anew, empty,
        // where it was, and Plantoir would then find one there (#1068).
        _ = try FileManager.default.attributesOfItem(atPath: courseDirectoryPath)
        let backupsPath: String = URL(fileURLWithPath: coursesDirectoryPath)
            .appendingPathComponent("_backups").appendingPathComponent(code).path
        let backupName: String = backupName(
            code: code, stamp: ArchiveStamp.text(for: Date()), for: occasion, inFolder: backupsPath
        )
        if occasion.keepsPicturesOnce {
            return try await keepingPicturesOnce(
                folderPath: courseDirectoryPath,
                zipName: backupName,
                courseCode: code,
                coursesDirectoryPath: coursesDirectoryPath
            )
        }
        return try await zipping(
            folderPath: courseDirectoryPath,
            archiveName: backupName,
            courseCode: code,
            coursesDirectoryPath: coursesDirectoryPath,
            withMaterials: true
        )
    }

    /// **A copy Plantoir saves on its own keeps each Media file once**
    /// (#785, 785b-5b): its pages in the zip, each picture once in the
    /// working folder's store (`SharedMediaStore.writeSmallBackup`), so the
    /// Section menu's copy before every change no longer zips every picture
    /// again. Off the main actor for the same reason as `zipping`; paths and
    /// the code cross, never a `Course`.
    ///
    /// A copy the store refuses throws its `SharedMediaStore.Problem`, whose
    /// words are the contract's, and nothing is published: each action
    /// handles it exactly as it handles a failed copy (ANSWERS 2026-12-06,
    /// reading 1). There is no whole-zip fall-back.
    @concurrent
    private static func keepingPicturesOnce(
        folderPath: String,
        zipName: String,
        courseCode: String,
        coursesDirectoryPath: String
    ) async throws -> URL {
        return try writeKeepingPicturesOnce(
            folderURL: URL(fileURLWithPath: folderPath),
            zipName: zipName,
            courseCode: courseCode,
            coursesDirectoryURL: URL(fileURLWithPath: coursesDirectoryPath)
        )
    }

    /// Synchronous and private: the only caller is `keepingPicturesOnce`,
    /// which is what keeps it off the main actor.
    nonisolated private static func writeKeepingPicturesOnce(
        folderURL: URL,
        zipName: String,
        courseCode: String,
        coursesDirectoryURL: URL
    ) throws -> URL {
        CourseArchiver.lastZipRanOnTheMainThread = Thread.isMainThread
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: folderURL,
            courseCode: courseCode,
            zipName: zipName,
            rules: archiveRules(forFolderAt: folderURL)
        )
        return written.zipURL
    }

    /// The name a copy made now for `occasion` takes in `folderPath`: its
    /// maker's piece, then, for a copy that keeps its pictures once,
    /// `SharedMediaStore.smallBackupEnding`, which is how `BackupItem` and
    /// the store tell it from its whole twin (`zipNames`).
    nonisolated static func backupName(code: String, stamp: String, for occasion: BackupOccasion, inFolder folderPath: String) -> String {
        var suffix: String = occasion.maker.nameSuffix
        if occasion.keepsPicturesOnce {
            suffix += SharedMediaStore.smallBackupEnding
        }
        return unusedBackupName(code: code, stamp: stamp, suffix: suffix, inFolder: folderPath)
    }

    /// The sentence for a failed Back Up Now when it is not the plain
    /// failure. A program's or the system's own words (`zip`'s, which can
    /// name a file under `courses/_backups/`) go to the trail as `backup
    /// could not be saved` (THE MODEL, line 4) and the store's plain
    /// `couldNotSave` is returned; a sentence Plantoir wrote itself is
    /// returned as it is. The teacher who pressed Back Up Now reads the
    /// approved pair through `alertForAFailedBackUpNow` instead whenever
    /// `isAPlainBackUpFailure` holds.
    nonisolated static func sentenceForAFailedBackUp(courseCode: String, error: Error) -> String {
        if let problem = error as? SharedMediaStore.Problem {
            return problem.localizedDescription
        }
        ActivityTrail.note(
            .backupCouldNotBeSaved,
            ActivityTrail.backupCouldNotBeSavedLine(
                course: courseCode, backupFileName: "a backup", detail: error.localizedDescription
            )
        )
        if error is MaterialsNotCopied {
            return error.localizedDescription
        }
        return SharedMediaWording.couldNotSave
    }

    /// Whether a failed Back Up Now is the plain failure, with no more
    /// specific sentence to say: the store's `couldNotSave`, or any error
    /// that is not a `SharedMediaStore.Problem` (`zip`'s, the system's).
    /// A failure that names a picture or a count is not. Back Up Now's copy
    /// is a whole zip that never uses the picture store (it does not keep
    /// pictures once), so no store case reaches this rule today and every
    /// failure of Back Up Now is the plain one; the rule stays correct if
    /// Back Up Now ever keeps pictures once.
    nonisolated static func isAPlainBackUpFailure(_ error: Error) -> Bool {
        if error is MaterialsNotCopied {
            return false
        }
        guard let problem = error as? SharedMediaStore.Problem else {
            return true
        }
        if case .couldNotSave = problem {
            return true
        }
        return false
    }

    /// The title and message of the alert a failed Back Up Now shows: the
    /// approved pair for the plain failure (#785 MP3, Russell's ruling 9
    /// of 2026-12-07), and otherwise "Could not back up {CODE}" over the
    /// failure's own sentence, which names a picture or a count.
    @MainActor
    static func alertForAFailedBackUpNow(
        courseCode: String,
        displayCode: String,
        error: Error
    ) -> (title: String, message: String) {
        // Said first, whatever the failure: it writes the trail line for an
        // error that is not the store's, as before.
        let sentence: String = sentenceForAFailedBackUp(courseCode: courseCode, error: error)
        if isAPlainBackUpFailure(error) {
            return (
                title: SharedMediaWording.backupCouldNotBeSavedTitle,
                message: SharedMediaWording.backupCouldNotBeSaved
            )
        }
        return (title: BackupProblemTitle.backingUp(displayCode), message: sentence)
    }

    /// A backup's name no other backup of the course already has.
    ///
    /// Stamped to the second, so two copies saved within one second — the
    /// Section menu saves one before EVERY change (#457 batch B), 0.1 s each
    /// for a small course — would share a name, and `zip -r` UPDATES an
    /// existing archive in place: "the copy made before any of it" would
    /// become a mix of two states. The second is `<stamp>-2`, then `-3`
    /// (`course-management.json` → `zipNames`), before any maker's ending.
    nonisolated static func unusedBackupName(code: String, stamp: String, suffix: String, inFolder folderPath: String) -> String {
        var name: String = "\(code)_backup_\(stamp)\(suffix).zip"
        var attempt: Int = 2
        while FileManager.default.fileExists(atPath: (folderPath as NSString).appendingPathComponent(name)) {
            name = "\(code)_backup_\(stamp)-\(attempt)\(suffix).zip"
            attempt += 1
        }
        return name
    }

    /// Whether the most recent zip ran on the main thread. Written by
    /// `archive` — the one function that runs `/usr/bin/zip`, so no path to
    /// a zip goes unobserved — and READ by tests only (#351), the same seam
    /// `CoursePageCopier.lastPassRanOnTheMainThread` is: `@concurrent` is an
    /// annotation an edit can lose without anything failing to compile.
    /// Nothing in the product reads it.
    nonisolated static let lastZipRanOnTheMainThreadSeam: LockedValue<Bool?> = LockedValue(nil)

    /// `lastZipRanOnTheMainThreadSeam`'s value, read and written under its lock (#1094).
    nonisolated static var lastZipRanOnTheMainThread: Bool? {
        get {
            return lastZipRanOnTheMainThreadSeam.value
        }
        set {
            lastZipRanOnTheMainThreadSeam.value = newValue
        }
    }

    /// **The one door every zip goes through, and it is off the main actor**
    /// (#351).
    ///
    /// `@concurrent`, and the attribute is load-bearing: this target builds
    /// with `SWIFT_APPROACHABLE_CONCURRENCY`, under which a plain
    /// `nonisolated async` function runs on its CALLER's actor. Until #351
    /// every zip ran on the main thread, and `Process.waitUntilExit` spins a
    /// nested run loop there that re-enters SwiftUI's transaction flush:
    /// approving an assistant change held the window for up to two minutes
    /// (#154's samples: 726 of 732 main-thread samples in
    /// `NSHostingView.beginTransaction`, 93 busy seconds in 122) — on a
    /// fixture course a few kilobytes big, so it was the re-entered run
    /// loop, not the size of the zip. Paths and names cross, never a
    /// `Course`.
    @concurrent
    private static func zipping(
        folderPath: String,
        archiveName: String,
        courseCode: String,
        coursesDirectoryPath: String,
        withMaterials: Bool = false
    ) async throws -> URL {
        return try archive(
            folderURL: URL(fileURLWithPath: folderPath),
            named: archiveName,
            forCourseCode: courseCode,
            coursesDirectoryURL: URL(fileURLWithPath: coursesDirectoryPath),
            withMaterials: withMaterials
        )
    }

    /// Zips a folder into `courses/_backups/<CODE>/<name>.zip`.
    ///
    /// Synchronous and private: the only caller is `zipping`, which is what
    /// keeps it off the main actor.
    nonisolated private static func archive(
        folderURL: URL,
        named archiveName: String,
        forCourseCode courseCode: String,
        coursesDirectoryURL: URL,
        withMaterials: Bool
    ) throws -> URL {
        CourseArchiver.lastZipRanOnTheMainThread = Thread.isMainThread
        // Asked first: with the materials out of reach no zip is made.
        let materialsFolder: URL? = withMaterials ? try MaterialsInAZip.folder(ofCourseAt: folderURL) : nil
        let backupsURL: URL = coursesDirectoryURL
            .appendingPathComponent("_backups")
            .appendingPathComponent(courseCode)
        try FileManager.default.createDirectory(at: backupsURL, withIntermediateDirectories: true)
        let archiveURL: URL = backupsURL.appendingPathComponent(archiveName)

        // Zipped with the system's own tool rather than NSFileCoordinator,
        // because this one can leave things out — and a course's built
        // output is many times the size of the course itself.
        var arguments: [String] = ["-r", "-q", "-X", archiveURL.path, folderURL.lastPathComponent]
        arguments.append("-x")
        arguments.append(contentsOf: archiveRules(forFolderAt: folderURL).zipExclusions)

        let zipper: Process = Process()
        zipper.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        zipper.arguments = arguments
        zipper.currentDirectoryURL = folderURL.deletingLastPathComponent()
        let output: Pipe = Pipe()
        zipper.standardOutput = output
        let errors: Pipe = Pipe()
        zipper.standardError = errors
        try zipper.run()
        let collected: ProgramPipes.Collected = ProgramPipes.readToTheEnd(output: output, errors: errors)
        zipper.waitUntilExit()
        if zipper.terminationStatus != 0 {
            // A zip that left something out is not a copy of the course: it
            // never stays in the list (#1002).
            try? FileManager.default.removeItem(at: archiveURL)
            throw couldNotWriteTheArchive(status: zipper.terminationStatus, zipSaid: collected)
        }
        if let materialsFolder {
            do {
                try MaterialsInAZip.add(materialsFolder, to: archiveURL)
            } catch {
                try? FileManager.default.removeItem(at: archiveURL)
                if FullDisk.isTheReason(for: error) {
                    throw error
                }
                throw MaterialsNotCopied.couldNotBeRead(
                    folder: materialsFolder.path, course: MaterialsInAZip.name(ofCourseAt: folderURL)
                )
            }
        }
        return archiveURL
    }

    /// A zip of a removal that did not finish: the archive's, or the held
    /// zip of what it leaves out (#899 u7-3), said in the one sentence. The
    /// words are its warnings, as they always were; what it printed is asked
    /// only whether the disk was full.
    nonisolated static func couldNotWriteTheArchive(status: Int32, zipSaid collected: ProgramPipes.Collected) -> NSError {
        let reason: String = String(data: collected.errors, encoding: .utf8) ?? "unknown error"
        var about: [String: Any] = [
            NSLocalizedDescriptionKey: "Could not write the archive: \(reason.trimmingCharacters(in: .whitespacesAndNewlines))"
        ]
        if FullDisk.isWhatZipPrinted(collected.output) {
            // Carried as the system's own error, for `FullDisk` (#595).
            about[NSUnderlyingErrorKey] = NSError(domain: NSPOSIXErrorDomain, code: Int(ENOSPC))
        }
        return NSError(domain: "CourseArchiver", code: Int(status), userInfo: about)
    }

    /// "ICS3U_2026-08-09_141530.zip": the name of a new archive, made at
    /// `moment`, that no archive already has (#1114).
    ///
    /// A name is taken when an archive of it is in Archived
    /// (`courses/_backups/<CODE>/`) or in the held place of this working
    /// folder's Undo list (`UndoHeldByZip.heldPlace`), where an undone
    /// removal keeps its archive for Redo. `zip -r` ADDS to an archive that
    /// is already there, so a name in use would change the only copy of a
    /// removed course. A taken name steps on to the next second's, until
    /// one is free: the name keeps the one shape every reader of the stamp
    /// reads (Archived, Restore from Archive, the sort order). Windows waits
    /// for the clock to reach that second instead; the Mac never waits.
    ///
    /// The moment is spelled by `ArchiveStamp`, which is also what reads it
    /// back — a writer with a formatter of its own is how the two came to
    /// disagree in the first place.
    private nonisolated static func unusedArchiveName(
        prefix: String,
        moment: Date,
        courseCode: String,
        coursesDirectoryURL: URL
    ) -> String {
        let archivedURL: URL = coursesDirectoryURL
            .appendingPathComponent("_backups")
            .appendingPathComponent(courseCode)
        let heldURL: URL = coursesDirectoryURL.deletingLastPathComponent()
            .appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        var stampedAt: Date = moment
        var name: String = "\(prefix)_\(ArchiveStamp.text(for: stampedAt)).zip"
        while nameIsInUse(name, archivedURL: archivedURL, heldURL: heldURL) {
            stampedAt = stampedAt.addingTimeInterval(1)
            name = "\(prefix)_\(ArchiveStamp.text(for: stampedAt)).zip"
        }
        return name
    }

    /// Whether an archive named `name` is in Archived or in the held place.
    nonisolated private static func nameIsInUse(_ name: String, archivedURL: URL, heldURL: URL) -> Bool {
        if FileManager.default.fileExists(atPath: archivedURL.appendingPathComponent(name).path) {
            return true
        }
        return FileManager.default.fileExists(atPath: heldURL.appendingPathComponent(name).path)
    }
}

import Foundation

/// Brings an archived course or section back into the working folder.
///
/// The archive holds the folder itself at its root — `section1/…` or
/// `IZN2O/…` — so restoring is an extract into the right parent. Nothing is
/// ever written over: if something already occupies the destination, the
/// restore stops and says so, because the thing in the way may be newer work.
enum CourseRestorer {

    // MARK: - Types

    /// Why a restore could not go ahead, in words a teacher can act on.
    enum Problem: LocalizedError {
        case courseMissing(String)
        case sectionMissingFromBackup(String, Int)
        /// The backup holds no copy of the course (#785 night-1): the backup
        /// alert says `backupCouldNotBeOpenedTitle` and this message.
        case backupHoldsNoCopy(String)
        /// The course settings inside the backup cannot be read (#785
        /// night-1): the same title, its own message.
        case backupSettingsUnreadable(String)
        /// The backup file itself would not unpack (#785 MP2): damaged, or
        /// not finished downloading. The backup alert says Russell's
        /// `RestoreWholeCourseWording.backupCouldNotBeOpenedTitle` and
        /// message for it; anything else that reads this description (the
        /// assistant window) reads the archive's sentence, as before.
        case backupWillNotUnpack
        /// Restore Section N from the alert (#897 C): the course names its
        /// class pages differently now than the backup did.
        case namingChangedSinceTheBackup(String, Int, ClassNoun)
        /// Restore Section N from the alert: a folder the backup lists has
        /// been renamed or removed since.
        case foldersChangedSinceTheBackup(String, Int)
        /// Restore Section N from the alert: the course has no such section now.
        case sectionNotInCourse(String, Int)
        /// The staged swap failed and every file went back where it was.
        case sectionLeftAsItWas(Int, String)
        /// The staged swap failed and putting things back failed as well:
        /// the section may hold a mix of old and new. `keptAt` is where the
        /// set-aside files were moved, as a path inside the working folder,
        /// or nil when nothing a teacher would see is left there;
        /// `archived` says whether the whole course was archived first (the
        /// menu's route) or not (the assistant window's).
        case sectionRestoreStoppedPartWay(Int, keptAt: String?, archived: Bool)
        /// A whole-course restore (#909): a move failed and every file went
        /// back where it was. The reason carries no staging path.
        case courseLeftAsItWas(String, String, newcomersKeptAt: String?)
        /// Restore in Archived: a folder with the course's name is there and
        /// is not a listed course (#1162, ruling 217.3), so nothing changed.
        /// `folder` is what the alert's Show in Finder shows.
        case folderInTheWay(String, folder: URL)
        /// A whole-course restore: a top-level item is locked or read-only,
        /// so nothing changed, and it is named.
        case courseLeftAsItWasLocked(String, String)
        /// A whole-course restore: the course folder itself is locked or
        /// read-only, so nothing changed, and the folder is named.
        case courseFolderLocked(String)
        /// A whole-course restore, before the archive: the course's disk
        /// lacks room for the archive and the unpacked backup.
        case notEnoughSpace(String, Int64)
        /// A whole-course restore: the disk filled while the backup was
        /// being unpacked beside the course.
        case courseRanOutOfSpace(String)
        /// A whole-course restore: a move failed and a move back failed too.
        case courseRestoreStoppedPartWay(String, keptAt: String?, archived: Bool, settingsAreBack: Bool)
        /// A whole-course restore refused immediately before its swap: the
        /// refusal's own sentence.
        case refused(String)
        /// Refused because the Undo list is held by another change to the
        /// course (#899 u7-22, Round 15): the action's first paragraph, said
        /// with `RefusedForAnotherChange.waitAMoment` after it. Nothing moved.
        case refusedForAnotherChange(String)

        /// What Restore from Archived says (#785 night-1, review M1): an
        /// archive is not a backup, so the two unreadable-backup cases keep
        /// the archive's sentence they had before; anything else is said as
        /// everywhere.
        var wordsForRestoreFromArchived: String {
            switch self {
            case .backupHoldsNoCopy(let name):
                return "The archive could not be opened: it does not contain \(name)"
            case .backupSettingsUnreadable:
                return "The archive could not be opened: its course settings could not be read"
            default:
                return localizedDescription
            }
        }

        var errorDescription: String? {
            switch self {
            case .courseMissing(let code):
                return RestoreWholeCourseWording.sectionNeedsItsCourse(course: code)
            case .sectionMissingFromBackup(let code, let number):
                return "That copy of \(code) has no Section \(number) in it, so there is nothing to put back."
            case .backupHoldsNoCopy(let code):
                return RestoreWholeCourseWording.backupHoldsNoCopy(course: code)
            case .backupSettingsUnreadable(let code):
                return RestoreWholeCourseWording.backupSettingsUnreadable(course: code)
            case .backupWillNotUnpack:
                return "The archive could not be opened: \(RestoreSwap.reasonWhenTheUnpackerFails)"
            case .namingChangedSinceTheBackup(let code, let number, let noun):
                return OneSectionRestoreWording.namingChanged(section: number, course: code, noun: noun)
            case .foldersChangedSinceTheBackup(let code, let number):
                return OneSectionRestoreWording.foldersChanged(section: number, course: code)
            case .sectionNotInCourse(let code, let number):
                return OneSectionRestoreWording.sectionNotInCourse(section: number, course: code)
            case .sectionLeftAsItWas(let number, let reason):
                return OneSectionRestoreWording.leftAsItWas(section: number, reason: reason)
            case .sectionRestoreStoppedPartWay(let number, let keptAt, let archived):
                var said: String = OneSectionRestoreWording.stoppedPartWayNothingToOpen(section: number)
                if let keptAt {
                    said = OneSectionRestoreWording.stoppedPartWay(section: number, keptAt: keptAt)
                }
                if archived {
                    return said + " " + OneSectionRestoreWording.stoppedPartWayArchived
                }
                return said
            case .courseLeftAsItWas(let code, let reason, let newcomersKeptAt):
                let said: String = RestoreWholeCourseWording.leftAsItWas(course: code, reason: reason)
                if let newcomersKeptAt {
                    return said + " " + RestoreWholeCourseWording.newcomersKept(course: code, keptAt: newcomersKeptAt)
                }
                return said
            case .folderInTheWay(let code, _):
                return RestoreWholeCourseWording.folderInTheWay(course: code)
            case .courseLeftAsItWasLocked(let code, let name):
                return RestoreWholeCourseWording.leftAsItWasLocked(course: code, name: name)
                    + " " + RestoreWholeCourseWording.unlockIt
            case .courseFolderLocked(let code):
                return RestoreWholeCourseWording.leftAsItWasFolderLocked(course: code)
                    + " " + RestoreWholeCourseWording.unlockIt
            case .notEnoughSpace(let code, let bytes):
                return RestoreWholeCourseWording.notEnoughSpace(course: code, size: WholeCourseRestore.sizeText(bytes))
            case .courseRanOutOfSpace(let code):
                return RestoreWholeCourseWording.ranOutOfSpace(course: code)
            case .courseRestoreStoppedPartWay(let code, let keptAt, let archived, let settingsAreBack):
                var said: String = RestoreWholeCourseWording.stoppedPartWayNothingToOpen(course: code)
                if let keptAt {
                    said = RestoreWholeCourseWording.stoppedPartWay(course: code, keptAt: keptAt)
                }
                if !settingsAreBack {
                    said += " " + RestoreWholeCourseWording.notInTheSidebar(course: code)
                        + " " + RestoreWholeCourseWording.restoreAgainToPutItRight(course: code)
                }
                if archived {
                    said += " " + OneSectionRestoreWording.stoppedPartWayArchived
                }
                return said
            case .refusedForAnotherChange(let firstParagraph):
                return RefusedForAnotherChange.said(firstParagraph)
            case .refused(let sentence):
                return sentence
            }
        }
    }

    // MARK: - Functions

    /// Throws away the built website of a section whose PAGES have just been
    /// replaced.
    ///
    /// A restored section carries the timestamps it had when it was backed up,
    /// and those can be OLDER than the site that was built from it — so the
    /// freshness check reads "already up to date" and publishing ships the
    /// pages the teacher has just undone. The built site is derived and one
    /// build brings it back; the wrong site on a student's screen does not
    /// come back at all.
    ///
    /// **The staleness is older than the move.** It was true when
    /// `.merged_output` still sat inside the course folder, because a section
    /// restore replaces `section<N>` and never touched the built tree beside
    /// it. Moving the output out did not cause it and does not excuse it.
    nonisolated private static func discardBuiltSite(
        forSection sectionNumber: Int,
        courseCode: String,
        coursesDirectoryURL: URL
    ) {
        BuildOutputLocation.discardSectionBuild(
            forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(),
            courseCode: courseCode,
            sectionNumber: sectionNumber
        )
    }

    /// Unlocks a course that is kept for reference, so a restore can write
    /// over it — a locked tree refuses `removeItem` outright.
    ///
    /// Reads the marker off DISK rather than from a loaded `Course`, because
    /// two of the three callers here have a folder and not a course.
    nonisolated private static func unlockIfKeptForReference(courseAt courseURL: URL) {
        if keptForReferenceOnDisk(courseAt: courseURL) == nil {
            return
        }
        ReferenceLock.unlock(courseDirectory: courseURL)
    }

    /// The course's code as its settings record it when they say it is kept
    /// for reference, or nil: read off disk with `CourseConfiguration`'s own
    /// strict rule (a JSON boolean true, never the number 1), off the main
    /// actor, for the assistant window's restore (#899 M6, the review's L3).
    nonisolated static func keptForReferenceOnDisk(courseAt courseURL: URL) -> String? {
        guard let data = try? Data(contentsOf: courseURL.appendingPathComponent("course_config.json")),
              let decoded = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let stored = decoded["kept_for_reference"],
              CFGetTypeID(stored as CFTypeRef) == CFBooleanGetTypeID(),
              (stored as? NSNumber)?.boolValue == true else {
            return nil
        }
        let recorded: String = (decoded["course_code"] as? String) ?? ""
        if recorded.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return courseURL.lastPathComponent
        }
        return ReferenceCourseRule.shownName(
            ofCode: recorded,
            copyNumber: ReferenceCourseRule.copyNumber(readFrom: decoded["reference_copy_number"])
        )
    }

    /// Locks a restored course again when what came back says it is kept for
    /// reference.
    ///
    /// **A zip does not carry the flag, and that is measured**: `zip` and
    /// `unzip` round-trip the MODE and lose `uchg` entirely, so a restored
    /// reference course arrives thawed. The marker travels in the config, so
    /// the marker is what puts the lock back. Asked of the config as it is
    /// NOW, after the restore, which is the only honest question: a backup
    /// made before the course was kept for reference restores a course that
    /// is not one.
    nonisolated private static func lockIfKeptForReference(courseAt courseURL: URL) {
        if keptForReferenceOnDisk(courseAt: courseURL) == nil {
            return
        }
        ReferenceLock.lock(courseDirectory: courseURL)
    }

    /// `unlockIfKeptForReference`, for the whole-course restore's engine
    /// (#909), which unlocks just before its first move.
    nonisolated static func unlockForARestore(courseAt courseURL: URL) {
        unlockIfKeptForReference(courseAt: courseURL)
    }

    /// `lockIfKeptForReference`, for the whole-course restore (#909): after
    /// its commit, and after a restore that left the course as it was.
    nonisolated static func lockAfterARestore(courseAt courseURL: URL) {
        lockIfKeptForReference(courseAt: courseURL)
    }

    /// The action key of Restore from Archived's step (`undoJournal.stepKeys`).
    nonisolated static let restoreArchivedAction: String = "restoreFromArchive"

    /// Tests only: called with the staging folder once Restore from
    /// Archived has unpacked into it and before its step, the moment a
    /// kill would leave it behind. Nil everywhere else.
    nonisolated static let whileStagedSeam: LockedValue<(@Sendable (URL) -> Void)?> = LockedValue(nil)

    /// `whileStagedSeam`'s value, read and written under its lock (#1094).
    nonisolated static var whileStaged: (@Sendable (URL) -> Void)? {
        get {
            return whileStagedSeam.value
        }
        set {
            whileStagedSeam.value = newValue
        }
    }

    /// Restores one archived item. The content is live again, and the list
    /// of archived things does not include it.
    ///
    /// **One step** (#899 u7-4): the archive is unpacked once, beside the
    /// courses, and checked (`unpack`); then the folder is taken in as a
    /// `createTree` held by that archive (`heldBy`), the archive is MOVED
    /// to the hidden held place (`UndoHeldByZip.heldPlace`, never listed in
    /// Archived) rather than deleted, and the shelf's record (a course) or
    /// the settings' section list (a section) goes in the same step, all or
    /// none. Undo takes the folder out and puts the archive back in
    /// Archived, unchanged; Redo restores it again from it; the held
    /// archive is deleted for good only when the step leaves the list
    /// (`UndoPruning.releaseUnneededHolds`). A course can only arrive here
    /// (one already there is refused), so the whole-course swap
    /// (`WholeCourseRestore`), which replaces a course in place, is not
    /// needed: a killed step is settled by the list's recovery alone.
    ///
    /// A course or a section that is already there is not this function's:
    /// `restoreOverTheCourseThere` and `restoreOverTheSectionThere` move it to
    /// Archived first (#1162). A course kept for reference comes back beside
    /// the one that has its name (ruling 213.2). Returns the course's folder.
    /// `tellingOfMaterials` is given what the teacher is told of a course's
    /// materials, when there is anything to tell.
    @discardableResult
    static func restore(
        _ item: ArchivedItem, coursesDirectoryURL: URL, courses: [Course],
        tellingOfMaterials: (MaterialsNews) -> Void = { (_: MaterialsNews) in }
    ) async throws -> String {
        let isKept: Bool = await isKeptForReferenceReadOffTheMainActor(item)
        if !isKept {
            try await restore(
                item, landingAs: item.courseCode, coursesDirectoryURL: coursesDirectoryURL, courses: courses,
                tellingOfMaterials: tellingOfMaterials
            )
            return item.courseCode
        }
        let folderName: String
        switch ReferenceStaging.claimTheNextFreeName(
            item.courseCode, inCoursesDirectory: coursesDirectoryURL, passingOverAFolderThere: true
        ) {
        case .claimed(let claimedName):
            folderName = claimedName
        case .couldNotStart(let reason):
            throw Problem.refused(reason)
        }
        defer {
            ReferenceStaging.remove(at: coursesDirectoryURL.appendingPathComponent(ReferenceStaging.stagingName(for: folderName)))
            ReferenceStaging.giveBack(folderName, inCoursesDirectory: coursesDirectoryURL)
        }
        try await restore(
            item, landingAs: folderName, coursesDirectoryURL: coursesDirectoryURL, courses: courses,
            tellingOfMaterials: tellingOfMaterials
        )
        return folderName
    }

    /// `restore`, a whole course landing in the folder `folderName`.
    private static func restore(
        _ item: ArchivedItem, landingAs folderName: String, coursesDirectoryURL: URL, courses: [Course],
        tellingOfMaterials: (MaterialsNews) -> Void
    ) async throws {
        let fileManager: FileManager = FileManager.default
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(folderName)
        unlockIfKeptForReference(courseAt: courseURL)
        defer { lockIfKeptForReference(courseAt: courseURL) }

        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let heldPlaceURL: URL = workingFolderURL.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        let heldZipURL: URL = heldPlaceURL.appendingPathComponent(item.fileURL.lastPathComponent)
        let maker: UndoStepMaker = UndoStepMaker(madeBy: "menu", action: restoreArchivedAction)

        if let sectionNumber = item.sectionNumber {
            var matchingCourse: Course?
            for course in courses {
                if course.code == item.courseCode {
                    matchingCourse = course
                }
            }
            guard let course = matchingCourse else {
                throw Problem.courseMissing(item.courseCode)
            }
            let sectionURL: URL = course.sectionDirectoryURL(forSection: sectionNumber)
            let staging: URL = try stagingWhereItIsSwept(
                coursesDirectoryURL, courseCode: item.courseCode, archiveName: item.fileURL.lastPathComponent
            )
            defer { RestoreSwap.removeStaging(staging) }
            let payload: URL = try unpack(
                item.fileURL, named: "section\(sectionNumber)", into: staging.appendingPathComponent(RestoreSwap.unpackName)
            )
            whileStaged?(staging)

            let step: JournaledStep = JournaledStep(course: course, section: sectionNumber, maker: maker, holds: "course")
            var numbers: [Int] = course.sectionNumbers
            if !numbers.contains(sectionNumber) {
                numbers.append(sectionNumber)
            }
            numbers.sort()
            let putTheSectionBack: ([String: Any]) -> [String: Any] = { values in
                var changed: [String: Any] = values
                changed["section_numbers"] = numbers
                changed["num_sections"] = numbers.count
                return changed
            }
            // Its pages in the course's form (#1070, ruling 234.1). The archive
            // then no longer holds the section as it lands, so Redo is given a
            // zip that does. The archive's own move stays in the step, and is
            // what lets the archive go when the step leaves the list.
            let pagesWereRewritten: Bool = try PagesThatComeIn(toTheCourseAt: course.directoryURL)
                .rewriteSection(sectionNumber, unpackedAt: payload)
            var zipOfItsOwn: URL? = nil
            let plannedSettings: CourseConfiguration.PlannedWrite
            do {
                if pagesWereRewritten {
                    zipOfItsOwn = try CourseArchiver.holdLeftOut(
                        try fileManager.contentsOfDirectory(atPath: payload.path).sorted(),
                        ofFolderAt: payload, workingFolderURL: workingFolderURL
                    )
                }
                try step.takeInTree(
                    from: payload, at: sectionURL, heldBy: zipOfItsOwn ?? item.fileURL, heldAt: zipOfItsOwn ?? heldZipURL,
                    inZip: payload.lastPathComponent
                )
                plannedSettings = try course.configuration.planRecordOnDisk(
                    putTheSectionBack, at: course.configFileURL, into: step
                )
                try planTheArchivesMove(item.fileURL, to: heldZipURL, into: step)
                try makeTheStepOfAnArchivedSection(step, sectionNumber: sectionNumber, courseCode: item.courseCode)
            } catch {
                CourseArchiver.letGoOfLeftOut(zipOfItsOwn, after: error)
                throw error
            }
            course.configuration.finishRecord(plannedSettings, putTheSectionBack)
            discardBuiltSite(
                forSection: sectionNumber,
                courseCode: item.courseCode,
                coursesDirectoryURL: coursesDirectoryURL
            )
            return
        }

        var isAFolder: ObjCBool = false
        if fileManager.fileExists(atPath: courseURL.path, isDirectory: &isAFolder) {
            if isAFolder.boolValue {
                // A folder of that name which is not a course in the sidebar
                // (a listed one moves to Archived first, #1162): said by name,
                // with what to do (ruling 217.3).
                WholeCourseRestore.noteDidNotGoAhead(
                    .folderInTheWay, courseCode: item.courseCode, backupFileName: item.fileURL.lastPathComponent
                )
                throw Problem.folderInTheWay(item.courseCode, folder: courseURL)
            }
            let thereAlready: CocoaError = CocoaError(.fileWriteFileExists)
            throw Problem.courseLeftAsItWas(
                item.courseCode, thereAlready.localizedDescription, newcomersKeptAt: nil
            )
        }
        let archiveName: String = item.fileURL.lastPathComponent
        // Held against a second restore of the same course in the same
        // instant, as the whole-course swap held it before u7-4
        // (`RestoreSwap.holdTheCourse`), with the same refusal and line.
        let hold: RestoreSwap.CourseHold = RestoreSwap.holdTheCourse(
            folderName, coursesDirectoryURL: coursesDirectoryURL
        )
        if hold == .heldByAnotherRestore {
            WholeCourseRestore.noteDidNotGoAhead(
                .anotherRestore, courseCode: item.courseCode, backupFileName: archiveName, asked: .whenItBegan
            )
            throw Problem.refused(RestoreWholeCourseWording.anotherRestoreUnderWay(course: item.courseCode))
        }
        defer { RestoreSwap.letGo(hold) }
        // Every throw from the unpack on leaves `course restore left as it
        // was` (#909 I4), in the words `WholeCourseRestore.noteLeftAsItWas`
        // wrote them before u7-4, the unpacker's own words included.
        var unpackerSaid: String? = nil
        do {
            let staging: URL = try stagingWhereItIsSwept(
                coursesDirectoryURL, courseCode: item.courseCode, archiveName: archiveName
            )
            defer { RestoreSwap.removeStaging(staging) }
            let unpacked: Unpacked = await unpackOffTheMainActor(
                item.fileURL, named: item.courseCode, into: staging.appendingPathComponent(RestoreSwap.unpackName)
            )
            unpackerSaid = unpacked.unpackerSaid
            let payload: URL = try unpacked.payload.get()
            // The checks the whole-course swap made on the unpacked copy before
            // u7-4 (`RestoreSwap`'s different-course check and
            // `WholeCourseRestore`'s `checkPayload`), made on the one staged
            // copy before anything moves, so Archived keeps its own words.
            try checkAnArchivedCourse(payload, courseCode: item.courseCode)
            whileStaged?(staging)

            let step: JournaledStep = JournaledStep(
                courseCode: folderName, courseDirectory: courseURL, section: nil, maker: maker, holds: "course"
            )
            let hasANewNumber: Bool = try giveItItsNewNumber(payload, coursesDirectoryURL: coursesDirectoryURL)
            let arrived: Arrived
            do {
                arrived = try await takeInOffTheMainActor(
                    payload, as: courseURL, from: item.fileURL, heldAt: heldZipURL, hasANewNumber: hasANewNumber,
                    into: step
                )
            } catch {
                if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                    let listIsBusy: Bool = RefusedForAnotherChange.listIsBusy(error)
                    // Round 15 ruling 3: never "a file could not be moved".
                    ActivityTrail.note(
                        .courseRestoreLeftAsItWas,
                        RefusedForAnotherChange.restoreCourseTrailLine(course: item.courseCode, listIsBusy: listIsBusy),
                        course: item.courseCode,
                        section: 0
                    )
                    throw Problem.refusedForAnotherChange(
                        RefusedForAnotherChange.restoreCourse(course: item.courseCode, listIsBusy: listIsBusy)
                    )
                }
                noteNothingWasChangedIfTheListCouldNotTakeIt(error, course: item.courseCode, section: nil)
                throw error
            }
            // The rename records and the reference lock, as after the swap's
            // commit before u7-4.
            WholeCourseRestore.afterTheCommit(courseURL: courseURL)
            if arrived.changedTheShelf {
                ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
            }
            if let news = arrived.materialsNews {
                tellingOfMaterials(news)
            }
        } catch {
            noteArchivedCourseLeftAsItWas(
                error, unpackerSaid: unpackerSaid, courseCode: item.courseCode, archiveName: archiveName
            )
            throw error
        }
    }

    /// What the arrival of an archived course came to.
    nonisolated private struct Arrived: Sendable {

        // MARK: - Stored properties

        let changedTheShelf: Bool
        let materialsNews: MaterialsNews?
    }

    /// Plans and makes the one step that brings an unpacked course back from
    /// Archived, with its materials. Away from the main actor: every file is
    /// read, and materials that go to another disk are copied there (#1257).
    /// When it throws, nothing of it is left.
    @concurrent
    nonisolated private static func takeInOffTheMainActor(
        _ payload: URL, as courseURL: URL, from archiveURL: URL, heldAt heldZipURL: URL, hasANewNumber: Bool,
        into step: JournaledStep
    ) async throws -> Arrived {
        let coursesDirectoryURL: URL = courseURL.deletingLastPathComponent()
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let folderName: String = courseURL.lastPathComponent
        // A held copy of the course as it lands, when that is not as the
        // archive holds it (a reference course's new number, a new folder for
        // the materials). Deleted again when the step is not made.
        var ownZip: URL? = nil
        var materials: MaterialsComingBack? = nil
        do {
            materials = try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL)
            // An archive that holds more materials than the folder kept stays
            // in Archived, and the step holds the course by it there.
            let folderKept: URL? = materials == nil
                ? MaterialsComingBack.folderKept(besideTheCourseUnpackedAt: payload, goingTo: courseURL) : nil
            let zipAfterwards: URL = folderKept == nil ? heldZipURL : archiveURL
            if hasANewNumber || materials?.isInstead == true {
                ownZip = try holdTheCourseAsItLands(payload, workingFolderURL: workingFolderURL)
            }
            try step.takeInTree(
                from: payload, at: courseURL, heldBy: ownZip ?? archiveURL, heldAt: ownZip ?? zipAfterwards,
                inZip: payload.lastPathComponent
            )
            if folderKept == nil {
                try planTheArchivesMove(archiveURL, to: heldZipURL, into: step)
            }
            if let materials, materials.isInsideTheWorkingFolder {
                try step.takeInTree(
                    from: materials.stagedURL, at: materials.placeURL, heldBy: archiveURL, heldAt: heldZipURL,
                    inZip: MaterialsInAZip.nameInTheZip
                )
            }
            // A removed course comes back by its school year, like every other
            // arrival on the shelf (#572 plan review H2), in the same step. The
            // shelf's lock, then the list's.
            let shelfLock: ReferenceShelfStore.HeldLock = ReferenceShelfStore.HeldLock(
                on: coursesDirectoryURL.appendingPathComponent(".internal")
            )
            defer {
                shelfLock.release()
            }
            let shelfWillChange: Bool = ReferenceShelfStore.planArrival(
                of: folderName, restoredFrom: archiveURL.lastPathComponent, coursesDirectoryURL: coursesDirectoryURL,
                into: step
            )
            // Before the step, as the swap threw them away just before its
            // first move (the #909 plan review, M9): no built site is left
            // of a course an Undo takes out, nor published over it.
            BuildOutputLocation.discardBuiltSites(forWorkingFolder: workingFolderURL, courseCode: folderName)
            try step.make()
            var news: MaterialsNews? = materials?.news
            if let folderKept {
                news = .archiveKept(folderKept)
            }
            return Arrived(changedTheShelf: shelfWillChange, materialsNews: news)
        } catch {
            materials?.takeAway(after: error)
            CourseArchiver.letGoOfLeftOut(ownZip, after: error)
            throw error
        }
    }

    /// Throws unless `payload`, unpacked from Archived, is a copy of the
    /// course with settings that can be read.
    static func checkAnArchivedCourse(_ payload: URL, courseCode: String) throws {
        if RestoreSwap.backupHoldsADifferentCourse(payload, expectedCode: courseCode) {
            throw Problem.backupHoldsNoCopy(courseCode)
        }
        if (try? CourseConfiguration(contentsOf: payload.appendingPathComponent("course_config.json"))) == nil {
            throw Problem.backupSettingsUnreadable(courseCode)
        }
    }

    /// Makes the step of a section put back in its empty place, with what the
    /// alert and the support log say when another change is under way.
    private static func makeTheStepOfAnArchivedSection(
        _ step: JournaledStep, sectionNumber: Int, courseCode: String
    ) throws {
        do {
            try step.make()
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                throw refusedForAnotherChange(
                    sectionNumber, courseCode: courseCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                )
            }
            noteNothingWasChangedIfTheListCouldNotTakeIt(error, course: courseCode, section: sectionNumber)
            throw error
        }
    }

    // MARK: - Putting an archive back over what is there (#1162)

    /// The course that moves to Archived first when `item` comes back
    /// (`restoreWholeCourse.fromArchivedCases`): the one in the sidebar with
    /// its folder, neither kept for reference. Nil when the copy is added.
    /// Reads the zip, and so is never asked while a view is drawn.
    static func courseToMoveToArchived(_ item: ArchivedItem, courses: [Course]) -> Course? {
        guard let course = courseItMayReplace(item, courses: courses), !isKeptForReference(item) else {
            return nil
        }
        return course
    }

    /// The same, as far as it can be told without the zip: the course, not
    /// kept for reference, with the code of an archived whole course.
    static func courseItMayReplace(_ item: ArchivedItem, courses: [Course]) -> Course? {
        if item.sectionNumber != nil {
            return nil
        }
        for course in courses where course.code.caseInsensitiveCompare(item.courseCode) == .orderedSame {
            return course.isKeptForReference ? nil : course
        }
        return nil
    }

    /// The course whose section moves to Archived first when `item`, an
    /// archived section, comes back (`fromArchivedSectionCases`): the section
    /// is still there. Nil when the copy is added.
    static func sectionToMoveToArchived(_ item: ArchivedItem, courses: [Course]) -> (course: Course, section: Int)? {
        guard let sectionNumber = item.sectionNumber else {
            return nil
        }
        for course in courses where course.code == item.courseCode {
            let sectionURL: URL = course.sectionDirectoryURL(forSection: sectionNumber)
            if FileManager.default.fileExists(atPath: sectionURL.path) {
                return (course: course, section: sectionNumber)
            }
        }
        return nil
    }

    @concurrent
    nonisolated private static func isKeptForReferenceReadOffTheMainActor(_ item: ArchivedItem) async -> Bool {
        return isKeptForReference(item)
    }

    /// Whether an archive holds a whole course kept for reference, read from
    /// the settings inside the zip. False when they cannot be read: the
    /// restore then says so itself.
    nonisolated static func isKeptForReference(_ item: ArchivedItem) -> Bool {
        if item.sectionNumber != nil {
            return false
        }
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
        process.arguments = ["-p", item.fileURL.path, item.courseCode + "/course_config.json"]
        let output: Pipe = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return false
        }
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard let values = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let stored = values["kept_for_reference"],
              CFGetTypeID(stored as CFTypeRef) == CFBooleanGetTypeID() else {
            return false
        }
        return (stored as? NSNumber)?.boolValue == true
    }

    /// Puts an archived course back in the place of the one that is there
    /// (ruling 211.14), whose copy the caller has just made in Archived
    /// (`archivedFirst`, begun at `archiveBegan`): the whole-course restore's
    /// one staged swap, as ONE Undo step whose archive goes to the held place.
    @discardableResult
    static func restoreOverTheCourseThere(
        _ item: ArchivedItem,
        coursesDirectoryURL: URL,
        archivedFirst: URL,
        archiveBegan: Date,
        beforeTheSwap: @escaping (URL) throws -> Void = { (_: URL) throws in },
        hooks: RestoreSwap.Hooks = RestoreSwap.Hooks.real
    ) throws -> RestoreSwap.Restored {
        let step: UndoRestoreBackupStep = UndoRestoreBackupStep(
            courseCode: item.courseCode,
            coursesDirectoryURL: coursesDirectoryURL,
            backupURL: item.fileURL,
            archiveURL: archivedFirst,
            fromArchived: true
        )
        return try WholeCourseRestore.restore(
            fromZipAt: item.fileURL,
            courseCode: item.courseCode,
            from: RestoreSwap.Source.archived,
            coursesDirectoryURL: coursesDirectoryURL,
            archiveURL: archivedFirst,
            archiveBegan: archiveBegan,
            beforeTheSwap: beforeTheSwap,
            hooks: hooks,
            undoStep: step
        )
    }

    /// `restoreOverTheCourseThere`, away from the main actor (#1257).
    static func restoreOverTheCourseThereOffTheMainActor(
        _ item: ArchivedItem,
        coursesDirectoryURL: URL,
        archivedFirst: URL,
        archiveBegan: Date,
        beforeTheSwap: @MainActor @Sendable (URL) throws -> Void
    ) async throws -> RestoreSwap.Restored {
        let courseCode: String = item.courseCode
        let zipURL: URL = item.fileURL
        return try await WholeCourseRestore.restoreOffTheMainActor(
            fromZipAt: zipURL,
            courseCode: courseCode,
            from: RestoreSwap.Source.archived,
            coursesDirectoryURL: coursesDirectoryURL,
            archiveURL: archivedFirst,
            archiveBegan: archiveBegan,
            beforeTheSwap: beforeTheSwap,
            makingTheStep: {
                return UndoRestoreBackupStep(
                    courseCode: courseCode, coursesDirectoryURL: coursesDirectoryURL, backupURL: zipURL,
                    archiveURL: archivedFirst, fromArchived: true
                )
            }
        )
    }

    /// Puts an archived section back in the place of the one that is there
    /// (ruling 213.1), whose copy the caller has just made in Archived: the
    /// one-section restore's one staged swap, as ONE Undo step. The course's
    /// settings already list the section, so nothing else changes. Returns the
    /// folders archives leave out that were in the section it replaced, and
    /// where they are kept, for the alert (ruling 217.2) and the activity
    /// record.
    @discardableResult
    static func restoreOverTheSectionThere(
        _ sectionNumber: Int,
        from item: ArchivedItem,
        coursesDirectoryURL: URL,
        hooks: SectionSwapHooks = SectionSwapHooks.real
    ) throws -> LeftOutFoldersKept {
        let fileManager: FileManager = FileManager.default
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(item.courseCode)
        if let displayCode = keptForReferenceOnDisk(courseAt: courseURL) {
            throw ReferenceCourseIsFrozen(displayCode: displayCode)
        }
        let staging: URL = stagingFolderBesideTheCourses(coursesDirectoryURL)
        // Laid out as a course is, which the swap reads the section from.
        let unpacked: URL = staging.appendingPathComponent(RestoreSwap.unpackName)
        let payload: URL = unpacked.appendingPathComponent(item.courseCode)
        try fileManager.createDirectory(at: payload, withIntermediateDirectories: true)
        var keepStaging: Bool = false
        defer {
            if !keepStaging {
                removeStaging(staging)
            }
        }
        let folderName: String = "section\(sectionNumber)"
        let archivedSection: URL = try unpack(item.fileURL, named: folderName, into: staging.appendingPathComponent("section"))
        try fileManager.moveItem(at: archivedSection, to: payload.appendingPathComponent(folderName))
        try hooks.reached(.staged)

        // Its pages in the course's form (#1070), before the step reads them.
        _ = try PagesThatComeIn(toTheCourseAt: courseURL)
            .rewriteSection(sectionNumber, unpackedAt: payload.appendingPathComponent(folderName))

        let noSharedPages: SectionKeysPlan = SectionKeysPlan(pages: [], pagesNotPutBack: 0)
        let undoStep: UndoRestoreSectionStep = UndoRestoreSectionStep(
            fromArchived: item.courseCode,
            sectionNumber: sectionNumber,
            coursesDirectoryURL: coursesDirectoryURL,
            archiveURL: item.fileURL
        )
        do {
            try undoStep.begin(payload: payload, unpacked: unpacked, plan: noSharedPages)
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                throw refusedForAnotherChange(
                    sectionNumber, courseCode: item.courseCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                )
            }
            throw error
        }
        try? hooks.reached(.stepBegun)

        let aside: URL = staging.appendingPathComponent(RestoreSwap.asideName)
        var record: SectionRecord = SectionRecord(
            staging: staging, backupName: item.fileURL.lastPathComponent, route: RestoreSwap.sectionRouteAssistant
        )
        record.from = RestoreSwap.Source.archived
        record.journalStep = undoStep.stepID
        let leftOutKept: LeftOutFoldersKept
        do {
            leftOutKept = try swapSectionInPlace(
                sectionNumber,
                inCourseAt: courseURL,
                from: payload,
                outsideFiles: [],
                asideURL: aside,
                record: record,
                hooks: hooks,
                keepingStep: undoStep.seq,
                keepingWhatWasReplaced: nil,
                thenInsideTheLock: { () in }
            )
        } catch is WayBackDidNotFinish {
            undoStep.finish(restored: false, stoppedPartWay: true)
            let kept: SetAsideFiles = keepTheSetAsideFiles(
                aside, sectionNumber: sectionNumber, courseCode: item.courseCode,
                coursesDirectoryURL: coursesDirectoryURL
            )
            keepStaging = kept.isStillInStaging
            throw Problem.sectionRestoreStoppedPartWay(sectionNumber, keptAt: kept.pathToSay, archived: true)
        } catch {
            undoStep.finish(restored: false, stoppedPartWay: false)
            throw error
        }
        undoStep.finish(restored: true, stoppedPartWay: false)
        if !leftOutKept.everythingMoved {
            keepStaging = true
        }
        discardBuiltSite(
            forSection: sectionNumber, courseCode: item.courseCode, coursesDirectoryURL: coursesDirectoryURL
        )
        return leftOutKept
    }

    /// The number a reference course gets when it comes back from Archived
    /// (`fromArchivedReferenceCases`): its own while no course of its group
    /// is shown under that name, else the next free one, the Finder's way.
    static func copyNumberComingBack(
        code: String, copyNumber: Int?, in place: ReferenceShelf.Place, among shelved: [ReferenceCourseRule.Shelved]
    ) -> Int? {
        let ownName: String = ReferenceCourseRule.shownName(ofCode: code, copyNumber: copyNumber)
        if ReferenceCourseRule.courseInTheWay(placing: ownName, in: place, among: shelved) == nil {
            return copyNumber
        }
        return ReferenceCourseRule.copyNumberForAnArrival(ofCode: code, in: place, among: shelved)
    }

    /// Writes the next free number into the unpacked settings of a reference
    /// course whose name another has: the archive then no longer holds the
    /// course as it lands. False, with nothing written, when it keeps its own
    /// name.
    private static func giveItItsNewNumber(_ payload: URL, coursesDirectoryURL: URL) throws -> Bool {
        let settingsURL: URL = payload.appendingPathComponent("course_config.json")
        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: settingsURL)
        if !configuration.keptForReference {
            return false
        }
        var code: String = configuration.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
        if code.isEmpty {
            code = payload.lastPathComponent
        }
        let course: Course = Course(code: payload.lastPathComponent, directoryURL: payload, configuration: configuration)
        let copyNumber: Int? = copyNumberComingBack(
            code: code, copyNumber: configuration.referenceCopyNumber,
            in: ReferenceShelf.Place.forYear(course.schoolYear(on: CalendarDay.today())),
            among: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL)
        )
        if copyNumber == configuration.referenceCopyNumber {
            return false
        }
        configuration.referenceCopyNumber = copyNumber
        _ = try configuration.write(to: settingsURL)
        return true
    }

    /// A zip, in the held place, of the whole unpacked course as it is now.
    nonisolated static func holdTheCourseAsItLands(_ payload: URL, workingFolderURL: URL) throws -> URL? {
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: payload.path).sorted()
        return try CourseArchiver.holdLeftOut(names, ofFolderAt: payload, workingFolderURL: workingFolderURL)
    }

    /// The trail's line for a whole course from Archived that did not go
    /// ahead: a full disk and the unpacker's own words as the swap's engine
    /// said them, everything else as `WholeCourseRestore.noteLeftAsItWas`.
    static func noteArchivedCourseLeftAsItWas(
        _ error: Error, unpackerSaid: String?, courseCode: String, archiveName: String
    ) {
        if let problem = error as? Problem {
            if case .courseRanOutOfSpace = problem {
                WholeCourseRestore.noteDidNotGoAhead(.ranOutOfSpace, courseCode: courseCode, backupFileName: archiveName)
                return
            }
            if case .refusedForAnotherChange = problem {
                // Its line was written where the case was told, with the
                // ending it needs.
                return
            }
            if case .courseLeftAsItWas = problem {
                // A file that could not be moved, every file back
                // (`Failure.leftAsItWas`): the swap's own line. No busy list
                // arrives here since u7-22 (`refusedForAnotherChange`, above).
                WholeCourseRestore.noteDidNotGoAhead(.aMoveFailed, courseCode: courseCode, backupFileName: archiveName)
                return
            }
            if case .backupWillNotUnpack = problem, let unpackerSaid {
                WholeCourseRestore.noteDidNotGoAhead(
                    .unreadable, courseCode: courseCode, backupFileName: archiveName, detail: unpackerSaid
                )
                return
            }
        }
        WholeCourseRestore.noteLeftAsItWas(error, courseCode: courseCode, backupFileName: archiveName)
    }

    /// A one-section restore refused because the list is held by another
    /// change: the support log's line (Round 18 item 5), then the problem
    /// the alert says (Round 15 ruling 2). Nothing moved.
    nonisolated private static func refusedForAnotherChange(_ sectionNumber: Int, courseCode: String, listIsBusy: Bool) -> Problem {
        ActivityTrail.note(
            .courseRestoreLeftAsItWas,
            RefusedForAnotherChange.restoreSectionTrailLine(section: sectionNumber, course: courseCode, listIsBusy: listIsBusy),
            course: courseCode,
            section: sectionNumber
        )
        return Problem.refusedForAnotherChange(
            RefusedForAnotherChange.restoreSection(section: sectionNumber, course: courseCode, listIsBusy: listIsBusy)
        )
    }

    /// A live step's `make()` refused because the list could not take it
    /// (a full disk, a list that cannot be written; never held, which is
    /// `refusedForAnotherChange`'s): nothing moved, and the trail says so as
    /// the other doors' does (`JournaledWrite.perform`). The teacher reads
    /// the error's own line, as every other action shows it (the u7-6b2 fix
    /// review, MEDIUM 1).
    static func noteNothingWasChangedIfTheListCouldNotTakeIt(_ error: Error, course: String, section: Int?) {
        guard let stepError = error as? JournaledStepError, stepError == .couldNotRecordTheStep else {
            return
        }
        UndoTrailHook.couldNotRecordLine?(
            restoreArchivedAction, course, section, .nothingWasChanged, UndoTrailHook.word(for: error)
        )
    }

    /// Where Restore from Archived unpacks (#899 u7-4; the fix-2 review's
    /// LOW 1): a folder in `courses/.internal/restoring/`, where every
    /// whole-course restore stages and `RestoreSettle` sweeps at the next
    /// reading, with a record at `unpacking` naming this process. A restore
    /// killed before its step leaves a folder the next reading removes; one
    /// still at work is left alone. On the courses' own volume, so the
    /// step's take-in is one rename. Until fix 3 it was a hidden
    /// `courses/.<CODE>.plantoir-restore-<id>` that nothing swept.
    nonisolated static func stagingWhereItIsSwept(
        _ coursesDirectoryURL: URL, courseCode: String, archiveName: String
    ) throws -> URL {
        let staging: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
            .appendingPathComponent(UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(
            at: staging.appendingPathComponent(RestoreSwap.unpackName), withIntermediateDirectories: true
        )
        let record: RestoreSwap.Record = RestoreSwap.Record(
            course: courseCode,
            backup: archiveName,
            from: RestoreSwap.Source.archived,
            archive: nil,
            phase: .unpacking,
            moves: [],
            computer: SharedMediaStore.thisComputer,
            owner: ProcessLiveness.leaseBody(),
            writtenAt: RestoreSettle.momentText(Date())
        )
        do {
            try RestoreSwap.writeRecord(record, in: staging, hooks: RestoreSwap.Hooks.real)
        } catch {
            RestoreSwap.removeStaging(staging)
            throw error
        }
        return staging
    }

    /// Plans the archive's move to the held place into the step (#899
    /// u7-4); the held place is made first, and stays.
    nonisolated static func planTheArchivesMove(_ archiveURL: URL, to heldZipURL: URL, into step: JournaledStep) throws {
        try FileManager.default.createDirectory(
            at: heldZipURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        if !step.move(archiveURL, to: heldZipURL) {
            let refusal: UndoRefusal = .cannotTellNow(path: archiveURL.lastPathComponent)
            throw JournaledStepError.refused(refusal, fileName: archiveURL.lastPathComponent)
        }
    }

    /// Puts a backed-up course back. Unlike an archive restore, the
    /// backup zip STAYS — it only leaves when the teacher deletes it.
    ///
    /// When the course folder still exists, its CONTENTS are replaced
    /// rather than the folder itself: the folder is Obsidian's vault, and
    /// Obsidian's file watcher is anchored to it — swap the folder and
    /// Obsidian shows stale files until the vault is closed and reopened;
    /// swap the contents and it refreshes on its own. The caller has
    /// already archived the current version (`archiveURL`, flushed before
    /// the first move).
    ///
    /// **Staged since #909**: the backup is unpacked beside the course and
    /// checked, the course's own items are set aside (never deleted) and
    /// the backup's moved in, and a failure at any step puts every file
    /// back (`WholeCourseRestore`, `RestoreSwap`). Until then the course was
    /// emptied and then filled, and anything that stopped it in between
    /// left it half empty, usually without its settings, so it vanished
    /// from the sidebar (measured: 35 to 3 of 45 files left at the kill
    /// points, the #909 plan's 1.2). The rename records are cleared AFTER
    /// the restore has happened, so one that fails no longer clears them.
    ///
    /// **When no archive was made of a course folder that is there** (one
    /// with no settings, left by a restore that stopped part way, is not a
    /// course the sidebar lists, so the door archives nothing), what is in
    /// it is KEPT in `courses/_backups/<CODE>/<CODE> as it was before
    /// restoring again <stamp>` rather than removed, so restoring again to
    /// put it right deletes nothing (the implementation review's I1). Since
    /// the fix review's I-a the keep is written in the restore's record
    /// before anything moves and is never skipped: a keep that fails leaves
    /// the copy where it is for the next reading, and a crash after the
    /// restore is finished from the record. Until then it was a closure the
    /// engine ran and ignored the result of, and a settle ran none: 45 of
    /// 45 files were removed in each case. Since round four the ENGINE
    /// decides it (no archive and a folder that is there), under its hold,
    /// in the step that writes the moves: decided here, a moment earlier, a
    /// folder made in between had its page removed (the round-three
    /// review). Returns where it kept files.
    @discardableResult
    static func restoreBackup(
        _ item: BackupItem,
        coursesDirectoryURL: URL,
        archiveURL: URL? = nil,
        archiveBegan: Date? = nil,
        beforeTheSwap: @escaping (URL) throws -> Void = { (_: URL) throws in },
        hooks: RestoreSwap.Hooks = RestoreSwap.Hooks.real
    ) throws -> RestoreSwap.Restored {
        let undoStep: UndoRestoreBackupStep? = stepForABackup(
            ofCourse: item.courseCode, at: item.fileURL, coursesDirectoryURL: coursesDirectoryURL, archiveURL: archiveURL
        )
        // Every Undo step left in flight in the course is set aside by
        // `WholeCourseRestore.restore` once the swap has replaced its files
        // (#899, `UndoRestoreSetAside`), all but the restore's own.
        return try WholeCourseRestore.restore(
            fromZipAt: item.fileURL,
            courseCode: item.courseCode,
            coursesDirectoryURL: coursesDirectoryURL,
            archiveURL: archiveURL,
            archiveBegan: archiveBegan,
            beforeTheSwap: beforeTheSwap,
            hooks: hooks,
            undoStep: undoStep
        )
    }

    /// `restoreBackup`, away from the main actor (#1257).
    static func restoreBackupOffTheMainActor(
        _ item: BackupItem,
        coursesDirectoryURL: URL,
        archiveURL: URL?,
        archiveBegan: Date?,
        beforeTheSwap: @MainActor @Sendable (URL) throws -> Void
    ) async throws -> RestoreSwap.Restored {
        let courseCode: String = item.courseCode
        let backupURL: URL = item.fileURL
        return try await WholeCourseRestore.restoreOffTheMainActor(
            fromZipAt: backupURL,
            courseCode: courseCode,
            from: RestoreSwap.Source.backups,
            coursesDirectoryURL: coursesDirectoryURL,
            archiveURL: archiveURL,
            archiveBegan: archiveBegan,
            beforeTheSwap: beforeTheSwap,
            makingTheStep: {
                return stepForABackup(
                    ofCourse: courseCode, at: backupURL, coursesDirectoryURL: coursesDirectoryURL, archiveURL: archiveURL
                )
            }
        )
    }

    /// The Undo step of a restore from Backups; nil over a course no archive
    /// was made of.
    nonisolated private static func stepForABackup(
        ofCourse courseCode: String, at backupURL: URL, coursesDirectoryURL: URL, archiveURL: URL?
    ) -> UndoRestoreBackupStep? {
        let destination: URL = coursesDirectoryURL.appendingPathComponent(courseCode)
        // A restore IN PLACE over the course the safety archive was made
        // of is ONE Undo step (#899 u7-5b): its contents before (the archive)
        // and after (the backup), in the restore's own record.
        if !FileManager.default.fileExists(atPath: destination.path) {
            // The course is not there, so this is an arrival, ONE Undo step
            // too (#899 u7-5c): the course made from the backup, which stays
            // in Backups, and the shelf's record of the arrival, by its
            // school year (#572 plan review H2), written by the step once it
            // is begun. A restore IN PLACE keeps the course and its group.
            return UndoRestoreBackupStep(
                courseCode: courseCode,
                coursesDirectoryURL: coursesDirectoryURL,
                backupURL: backupURL,
                archiveURL: nil
            )
        } else if let archiveURL {
            return UndoRestoreBackupStep(
                courseCode: courseCode,
                coursesDirectoryURL: coursesDirectoryURL,
                backupURL: backupURL,
                archiveURL: archiveURL
            )
        }
        return nil
    }

    // MARK: - Putting ONE section back

    /// Puts a single section of a backed-up course back, and nothing else.
    ///
    /// A whole-course restore is the wrong shape for the assistant's own
    /// backup. A teacher can easily have been editing Section 2 in Obsidian
    /// while chatting about Section 1, and `restoreBackup` would throw that
    /// away without a word. So exactly two things come back, and between them
    /// they are everything one conversation about one section could have
    /// changed:
    ///
    /// * **The section's own folder.** Its CONTENTS are replaced in place, for
    ///   the reason `restoreBackup` gives above — Obsidian's file watcher is
    ///   anchored to a folder's identity, so the folder itself is never
    ///   swapped. Since #897 C the live contents move aside before the
    ///   backup's move in, and a failure sends them back
    ///   (`swapSectionInPlace`).
    ///
    /// * **This section's per-section keys in every course-level page.**
    ///   Publishing a shared page for one section writes
    ///   `publishForSection<N>` into a file that EVERY section shares, and
    ///   that file lives outside `section<N>/` — so a restore that only put
    ///   the folder back would leave the assistant's publishing decisions
    ///   standing. Every other section's keys, and every page's body, are left
    ///   byte for byte as they are.
    ///
    /// Nothing else in the zip is looked at. The zip itself stays, exactly as
    /// it does for a whole-course restore.
    ///
    /// Returns how many shared pages kept their current setting for this
    /// section because there was nowhere on the page to put the backup's
    /// back — see `restorePerSectionKeys`. Almost always 0. What else the
    /// window says is `restoreSectionSayingWhatWasKept`'s.
    @discardableResult
    nonisolated static func restoreSection(
        _ sectionNumber: Int,
        from item: BackupItem,
        coursesDirectoryURL: URL,
        hooks: SectionSwapHooks = SectionSwapHooks.real
    ) throws -> Int {
        let putBack: SectionPutBack = try restoreSectionSayingWhatWasKept(
            sectionNumber, from: item, coursesDirectoryURL: coursesDirectoryURL, hooks: hooks
        )
        return putBack.pagesNotPutBack
    }

    /// What the assistant window's Restore Section N… did, for what it says
    /// afterwards: how many shared pages kept their setting, and where the
    /// folders backups leave out that were inside the section were kept
    /// (#909), each by its path inside the section.
    nonisolated struct SectionPutBack: Equatable, Sendable {

        // MARK: - Stored properties

        let pagesNotPutBack: Int

        /// A path inside the working folder, or nil when none was kept.
        let leftOutFoldersKeptAt: String?

        let leftOutFoldersKept: [String]
    }

    /// `restoreSection`, saying what it kept as well as how many shared
    /// pages kept their setting.
    nonisolated static func restoreSectionSayingWhatWasKept(
        _ sectionNumber: Int,
        from item: BackupItem,
        coursesDirectoryURL: URL,
        hooks: SectionSwapHooks = SectionSwapHooks.real
    ) throws -> SectionPutBack {
        let fileManager: FileManager = FileManager.default
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(item.courseCode)
        if !fileManager.fileExists(atPath: courseURL.path) {
            throw Problem.courseMissing(item.courseCode)
        }
        // Putting ONE section back changes the course. Restoring the WHOLE
        // course is a different act and stays available: that is the teacher
        // putting a copy of the shelf back, not editing what is on it.
        if let displayCode = keptForReferenceOnDisk(courseAt: courseURL) {
            throw ReferenceCourseIsFrozen(displayCode: displayCode)
        }
        unlockIfKeptForReference(courseAt: courseURL)
        defer { lockIfKeptForReference(courseAt: courseURL) }

        // Beside the courses, on their volume, so the swap below moves by
        // renaming (#897 C).
        let staging: URL = stagingFolderBesideTheCourses(coursesDirectoryURL)
        try fileManager.createDirectory(at: staging, withIntermediateDirectories: true)
        var keepStaging: Bool = false
        defer {
            if !keepStaging {
                removeStaging(staging)
            }
        }

        // Unpack and check BEFORE touching the course, so an unreadable zip
        // can never leave an emptied section folder behind. Into `backup/`
        // beside `as-it-was/`, the layout the record and its settle read
        // (#899 u7-6a), as the menu's route does.
        let unpacked: URL = staging.appendingPathComponent(RestoreSwap.unpackName)
        try fileManager.createDirectory(at: unpacked, withIntermediateDirectories: true)
        let payload: URL = try unpack(item.fileURL, named: item.courseCode, into: unpacked)
        if RestoreSwap.backupHoldsADifferentCourse(payload, expectedCode: item.courseCode) {
            // A backup of a different course (#912 n1a): refused before anything moves.
            throw Problem.backupHoldsNoCopy(item.courseCode)
        }
        let folderName: String = "section\(sectionNumber)"
        let backedUpSectionURL: URL = payload.appendingPathComponent(folderName)
        var backedUpSectionIsFolder: ObjCBool = false
        let backedUpSectionExists: Bool = fileManager.fileExists(
            atPath: backedUpSectionURL.path, isDirectory: &backedUpSectionIsFolder
        )
        if !backedUpSectionExists || !backedUpSectionIsFolder.boolValue {
            throw Problem.sectionMissingFromBackup(item.courseCode, sectionNumber)
        }
        try hooks.reached(.staged)

        // Staged, then swapped, with a way back: the same swap as the
        // menu's restore, over the section folder only, so nothing but the
        // failure behaviour changes (Russell's ruling on #897, 2026-11-13:
        // the safer restore reaches the assistant's own too). Before it, the
        // folder was emptied and then refilled, and a move that failed part
        // way left it half empty. The aside folder is kept when the way back
        // did not finish, because it then holds the only copy of what the
        // section had.
        // ONE Undo step (#899 M6, Round 27 number 1): the section's
        // `replaceContents` between two zips the step holds, then the shared
        // pages, planned on the bytes read now and written inside the lock
        // exactly as planned, as the menu's route does (u7-6b-2).
        //
        // The section's pages in the course's form first (#1070, ruling
        // 234.1), so the step's zip of what comes back holds them so.
        _ = try PagesThatComeIn(toTheCourseAt: courseURL).rewriteSection(sectionNumber, unpackedAt: backedUpSectionURL)
        let plan: SectionKeysPlan = planPerSectionKeys(
            sectionNumber, inCourseAt: courseURL, from: payload, fromTheMenu: false
        )
        let undoStep: UndoRestoreSectionStep = UndoRestoreSectionStep(
            assistantWindowRestoreOf: item.courseCode,
            sectionNumber: sectionNumber,
            coursesDirectoryURL: coursesDirectoryURL,
            backupURL: item.fileURL
        )
        do {
            try undoStep.begin(payload: payload, unpacked: unpacked, plan: plan)
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                throw refusedForAnotherChange(
                    sectionNumber, courseCode: item.courseCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                )
            }
            throw error
        }
        try? hooks.reached(.stepBegun)

        let aside: URL = staging.appendingPathComponent(RestoreSwap.asideName)
        var notPutBack: Int = 0
        var record: SectionRecord = SectionRecord(
            staging: staging, backupName: item.fileURL.lastPathComponent, route: RestoreSwap.sectionRouteAssistant
        )
        record.journalStep = undoStep.stepID
        let leftOutKept: LeftOutFoldersKept
        do {
            leftOutKept = try swapSectionInPlace(
                sectionNumber,
                inCourseAt: courseURL,
                from: payload,
                outsideFiles: [],
                asideURL: aside,
                record: record,
                hooks: hooks,
                keepingStep: undoStep.seq,
                keepingWhatWasReplaced: nil,
                thenInsideTheLock: { () in
                    notPutBack = writePlannedKeys(plan, fromTheMenu: false, afterEachPage: { () in
                        try? hooks.reached(.aSharedPageWritten)
                    }).pagesNotPutBack
                }
            )
        } catch is WayBackDidNotFinish {
            undoStep.finish(restored: false, stoppedPartWay: true)
            // The window makes no archive first, so it may not say one is in
            // Archived.
            let kept: SetAsideFiles = keepTheSetAsideFiles(
                aside, sectionNumber: sectionNumber, courseCode: item.courseCode,
                coursesDirectoryURL: coursesDirectoryURL
            )
            keepStaging = kept.isStillInStaging
            throw Problem.sectionRestoreStoppedPartWay(sectionNumber, keptAt: kept.pathToSay, archived: false)
        } catch {
            undoStep.finish(restored: false, stoppedPartWay: false)
            throw error
        }
        undoStep.finish(restored: true, stoppedPartWay: false)
        if !leftOutKept.everythingMoved {
            keepStaging = true
        }
        discardBuiltSite(
            forSection: sectionNumber,
            courseCode: item.courseCode,
            coursesDirectoryURL: coursesDirectoryURL
        )
        return SectionPutBack(
            pagesNotPutBack: notPutBack,
            leftOutFoldersKeptAt: leftOutKept.keptAt,
            leftOutFoldersKept: leftOutKept.insideTheSection
        )
    }

    /// What a one-section restore does after its commit, run again by the
    /// settle of a record it left `done` (#899 u7-6a).
    nonisolated static func finishASectionAfterItsCommit(
        _ record: RestoreSwap.Record,
        payload: URL,
        coursesDirectoryURL: URL
    ) {
        guard let sectionNumber = record.section else {
            return
        }
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(record.course)
        // The Undo door's swap (#899 u7-6b-1): the step's own `editLine`s
        // move the shared pages' lines, so nothing is written here, and no
        // built site is discarded.
        if record.route == RestoreSwap.sectionRouteUndo {
            return
        }
        if record.route == RestoreSwap.sectionRouteAssistant {
            _ = restorePerSectionKeys(sectionNumber, inCourseAt: courseURL, from: payload, fromTheMenu: false)
            discardBuiltSite(forSection: sectionNumber, courseCode: record.course, coursesDirectoryURL: coursesDirectoryURL)
            return
        }
        _ = restorePerSectionKeys(sectionNumber, inCourseAt: courseURL, from: payload, fromTheMenu: true)
        discardBuiltSiteKeepingItsWebsiteMarker(
            forSection: sectionNumber,
            courseURL: courseURL,
            courseCode: record.course,
            coursesDirectoryURL: coursesDirectoryURL
        )
    }

    // MARK: - Putting ONE section back, from Restore from Backup… (#897 C)

    /// Where a restore puts things while it works: `courses/.internal/
    /// restoring/<id>/`, on the SAME volume as the course, so every move is
    /// a rename and the way back is a rename too (the #897 plan review,
    /// amendment 21). The system temporary folder can be another volume,
    /// where a move becomes a copy and a rollback a second copy.
    nonisolated static func stagingFolderBesideTheCourses(_ coursesDirectoryURL: URL) -> URL {
        return coursesDirectoryURL
            .appendingPathComponent(".internal")
            .appendingPathComponent("restoring")
            .appendingPathComponent(UUID().uuidString)
    }

    /// Removes a restore's staging folder, and `courses/.internal/restoring`
    /// and `courses/.internal` after it when each is left empty, so a
    /// restore that worked leaves the courses folder as it found it.
    nonisolated private static func removeStaging(_ staging: URL) {
        let fileManager: FileManager = FileManager.default
        try? fileManager.removeItem(at: staging)
        // `restoring`, then `.internal`, each only when it is empty. `rmdir`
        // rather than `removeItem`, because `removeItem` deletes a folder
        // whatever it holds: a lease written into `.internal/activity/`
        // between a check and the removal would go with it. `rmdir` refuses
        // a folder that is not empty, so there is no window at all.
        var parent: URL = staging.deletingLastPathComponent()
        for _ in 0..<2 {
            if rmdir(parent.path) != 0 {
                return
            }
            parent = parent.deletingLastPathComponent()
        }
    }

    /// Thrown by `swapSectionInPlace` when a move failed AND a move back
    /// failed too, so the aside folder holds files the section no longer
    /// has.
    nonisolated struct WayBackDidNotFinish: Error {
    }

    /// Moves the files a stopped restore set aside to where a teacher can
    /// open them in Finder: a folder beside the course's backups,
    /// `courses/_backups/<CODE>/Section N before a restore <stamp>`. The backups folder is the one place in a working folder
    /// that already holds copies of the course, it is on the same volume
    /// (so this is a rename), and nothing reads a FOLDER there: the backup
    /// and archive lists read `.zip` names only. When the move fails, the
    /// files stay in `courses/.internal/restoring/`, which Finder hides,
    /// and that path is what is said.
    ///
    /// Writes `section restore stopped part way` on the trail: the course,
    /// the section and that path, never a page.
    nonisolated static func keepTheSetAsideFiles(
        _ aside: URL,
        sectionNumber: Int,
        courseCode: String,
        coursesDirectoryURL: URL
    ) -> SetAsideFiles {
        let fileManager: FileManager = FileManager.default
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().standardizedFileURL.path + "/"
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups").appendingPathComponent(courseCode)
        // No comma: the sentence that names it puts punctuation after it.
        let name: String = "Section \(sectionNumber) before a restore " + ArchiveStamp.text(for: Date())
        var keptURL: URL = aside
        do {
            try fileManager.createDirectory(at: shelf, withIntermediateDirectories: true)
            let destination: URL = shelf.appendingPathComponent(name)
            try fileManager.moveItem(at: aside, to: destination)
            keptURL = destination
        } catch {
            keptURL = aside
        }
        var keptAt: String = keptURL.standardizedFileURL.path
        if keptAt.hasPrefix(workingFolderPath) {
            keptAt = String(keptAt.dropFirst(workingFolderPath.count))
        }
        ActivityTrail.note(
            .sectionRestoreStoppedPartWay,
            ActivityTrail.sectionRestoreStoppedPartWayLine(keptAt: keptAt),
            course: courseCode,
            section: sectionNumber
        )
        return SetAsideFiles(
            path: keptAt,
            holdsSomethingToOpen: holdsAFileFinderShows(keptURL),
            isStillInStaging: keptURL.standardizedFileURL.path == aside.standardizedFileURL.path
        )
    }

    /// Where a stopped restore kept what it set aside, and whether a teacher
    /// would find anything there.
    nonisolated struct SetAsideFiles {

        // MARK: - Stored properties

        /// A path inside the working folder.
        let path: String

        /// Whether the folder holds a file Finder shows (no part of its path
        /// starting with a dot). When it does not, every page went back and
        /// what is left is Plantoir's own hidden records.
        let holdsSomethingToOpen: Bool

        /// Whether the move into the backups folder failed, so the files are
        /// still in `courses/.internal/restoring/`.
        let isStillInStaging: Bool

        // MARK: - Computed properties

        /// The path the teacher is told, or nil when there is nothing there
        /// to open (the fix review, MINOR 2). The trail records the path
        /// either way.
        var pathToSay: String? {
            return holdsSomethingToOpen ? path : nil
        }
    }

    /// Whether a folder holds a file whose path inside it has no part
    /// starting with a dot.
    nonisolated private static func holdsAFileFinderShows(_ folder: URL) -> Bool {
        let rootPath: String = folder.standardizedFileURL.path + "/"
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: [.isDirectoryKey]) else {
            return false
        }
        while let entry = walker.nextObject() as? URL {
            let isFolder: Bool = (try? entry.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) ?? false
            if isFolder {
                continue
            }
            let relative: String = String(entry.standardizedFileURL.path.dropFirst(rootPath.count))
            var isHidden: Bool = false
            for part in relative.split(separator: "/") where part.hasPrefix(".") {
                isHidden = true
            }
            if !isHidden {
                return true
            }
        }
        return false
    }

    /// Points a test can stop a restore at, to prove what is left behind.
    nonisolated enum SwapPoint {
        /// The backup is unpacked and checked, and nothing in the course has
        /// moved yet.
        case staged
        /// Every live file the swap replaces has moved aside, and none of the
        /// backup's has moved in: the moment the old code had an EMPTY
        /// section folder.
        case setAside
        /// Every move is made and the record says `done`; the section's
        /// per-section keys are not yet written (#899 u7-6a). Observed only:
        /// a throw here is ignored.
        case committed
        /// Every file is moved in and the section's per-section keys are
        /// written into the shared pages, still inside the list's lock
        /// (#899, review 2, L4). Observed only: a throw here is ignored.
        case perSectionKeysPutBack
        /// Restore Section N from the menu (#899 u7-6b-2): its Undo step's
        /// begin is on the list, and nothing has moved. Observed only.
        case stepBegun
        /// One shared page of the plan written, inside the list's lock
        /// (#899 u7-6b-2). Observed only.
        case aSharedPageWritten
    }

    /// How a one-section restore moves a file, and what it does at each
    /// `SwapPoint`. `real` everywhere but the tests, which make a move fail
    /// part way, or stop the restore between staging and the swap.
    /// `Sendable`, so a test's hooks can go with a restore run off the main
    /// actor (#1094).
    nonisolated struct SectionSwapHooks: Sendable {

        // MARK: - Stored properties

        let move: @Sendable (URL, URL) throws -> Void
        let reached: @Sendable (SwapPoint) throws -> Void

        // MARK: - Computed properties

        static var real: SectionSwapHooks {
            return SectionSwapHooks(
                move: { (source: URL, destination: URL) throws in
                    try FileManager.default.moveItem(at: source, to: destination)
                },
                reached: { (_: SwapPoint) throws in
                }
            )
        }
    }

    /// One move a swap has made, so it can be made backwards.
    nonisolated private struct SwapStep {

        // MARK: - Stored properties

        let from: URL
        let to: URL
    }

    /// Puts ONE section back from a backup made for it, for Restore from
    /// Backup…'s "Restore Section N" (#897 C). The built-in assistant's
    /// window does not come here: it keeps `restoreSection` above.
    ///
    /// Like `restoreSection`, it is staged, then swapped, with a way back:
    /// nothing in the course moves until the backup is unpacked, checked and
    /// on the same volume; the live files move aside (not deleted), the
    /// backup's move in, and a move that fails sends every moved file back
    /// where it was. What it adds, each a fault that reported success, and
    /// each for this route only (the assistant's window is frozen):
    ///
    /// * **The section's files outside its folder.** Its class dates, its
    ///   published record and three more come back from the backup
    ///   (`OneSectionRestore.filesOutsideTheSection`); a restore that brought
    ///   back last year's pages with this year's class dates was half old,
    ///   half new.
    /// * **A shared page made since the backup** is hidden from this
    ///   section, as it effectively was then (it did not exist). Taking the
    ///   page's per-section keys away instead would PUBLISH a page whose
    ///   plain `publish:` is true and that the teacher had hidden for this
    ///   section (amendment 18).
    /// * **The course's naming** must match the backup's, or a section of
    ///   "Unit 3, Day 2" pages lands in a course that says "Module".
    /// * **The website marker kept in the built output** (the legacy Netlify
    ///   marker) survives the discarded build, so the next deploy goes to
    ///   the site the section already has.
    ///
    /// `keepingWhatWasReplaced` is the seam for Undo (#899): it is handed
    /// the folder holding everything the swap moved aside, before that
    /// folder is deleted, so a journal can take the section as it was
    /// instead of the restore throwing it away.
    ///
    /// `safetyArchive` is the archive the menu made of the course first
    /// (#899 u7-6b-2): given, the restore is ONE Undo step
    /// (`UndoRestoreSectionStep`) whose before side it is, begun after
    /// every refusal and the unpack and before the swap takes the list's
    /// lock. The shared pages are planned before the swap and written
    /// inside the lock exactly as planned, so the step's lines are the
    /// restore's bytes.
    static func restoreSectionFromTheMenu(
        _ sectionNumber: Int,
        from item: BackupItem,
        coursesDirectoryURL: URL,
        safetyArchive: URL? = nil,
        hooks: SectionSwapHooks = SectionSwapHooks.real,
        keepingWhatWasReplaced: ((URL) -> Void)? = nil
    ) throws -> OneSectionRestore.Outcome {
        let fileManager: FileManager = FileManager.default
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(item.courseCode)
        if !fileManager.fileExists(atPath: courseURL.path) {
            throw Problem.courseMissing(item.courseCode)
        }
        let liveConfiguration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        if liveConfiguration.keptForReference {
            throw ReferenceCourseIsFrozen(displayCode: ReferenceCourseRule.shownName(
                ofCode: liveConfiguration.courseCode, copyNumber: liveConfiguration.referenceCopyNumber
            ))
        }
        if !liveConfiguration.sectionNumbers.contains(sectionNumber) {
            throw Problem.sectionNotInCourse(item.courseCode, sectionNumber)
        }

        let staging: URL = stagingFolderBesideTheCourses(coursesDirectoryURL)
        try fileManager.createDirectory(at: staging, withIntermediateDirectories: true)
        var keepStaging: Bool = false
        defer {
            if !keepStaging {
                removeStaging(staging)
            }
        }

        // Unpack and check BEFORE anything in the course moves.
        let unpacked: URL = staging.appendingPathComponent("backup")
        try fileManager.createDirectory(at: unpacked, withIntermediateDirectories: true)
        let payload: URL = try unpack(item.fileURL, named: item.courseCode, into: unpacked)
        if RestoreSwap.backupHoldsADifferentCourse(payload, expectedCode: item.courseCode) {
            // Restore Section N from the menu: the same refusal (#912 n1a).
            throw Problem.backupHoldsNoCopy(item.courseCode)
        }
        let backedUpSectionURL: URL = payload.appendingPathComponent("section\(sectionNumber)")
        var backedUpSectionIsFolder: ObjCBool = false
        let backedUpSectionExists: Bool = fileManager.fileExists(
            atPath: backedUpSectionURL.path, isDirectory: &backedUpSectionIsFolder
        )
        if !backedUpSectionExists || !backedUpSectionIsFolder.boolValue {
            throw Problem.sectionMissingFromBackup(item.courseCode, sectionNumber)
        }
        guard let backedUpConfiguration = try? CourseConfiguration(
            contentsOf: payload.appendingPathComponent("course_config.json")
        ) else {
            // The same words the click uses for the same fact.
            throw Problem.backupSettingsUnreadable(item.courseCode)
        }
        switch OneSectionRestore.Naming(configuration: liveConfiguration)
            .difference(fromBackup: OneSectionRestore.Naming(configuration: backedUpConfiguration)) {
        case .classPages:
            throw Problem.namingChangedSinceTheBackup(item.courseCode, sectionNumber, liveConfiguration.classNoun)
        case .folders:
            throw Problem.foldersChangedSinceTheBackup(item.courseCode, sectionNumber)
        case nil:
            break
        }
        let websiteRecordDiffers: Bool = websiteRecordDiffers(
            sectionNumber, inCourseAt: courseURL, from: payload
        )

        try hooks.reached(.staged)

        // The section's pages in the course's form (#1070, ruling 234.1). The
        // backup then no longer holds what comes back.
        let pagesWereRewritten: Bool = try PagesThatComeIn(toTheCourseAt: courseURL)
            .rewriteSection(sectionNumber, unpackedAt: backedUpSectionURL)

        // The shared pages, planned on the bytes read now: the swap never
        // touches them, and the plan is what the step records and what is
        // written inside the lock (#899 u7-6b-2).
        let plan: SectionKeysPlan = planPerSectionKeys(
            sectionNumber, inCourseAt: courseURL, from: payload, fromTheMenu: true
        )
        var undoStep: UndoRestoreSectionStep? = nil
        if let safetyArchive {
            let step: UndoRestoreSectionStep = UndoRestoreSectionStep(
                courseCode: item.courseCode,
                sectionNumber: sectionNumber,
                coursesDirectoryURL: coursesDirectoryURL,
                backupURL: item.fileURL,
                archiveURL: safetyArchive
            )
            do {
                try step.begin(
                    payload: payload, unpacked: unpacked, plan: plan, backupHoldsWhatComesBack: !pagesWereRewritten
                )
            } catch {
                if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                    throw refusedForAnotherChange(
                        sectionNumber, courseCode: item.courseCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                    )
                }
                // The list could not take the step: the begin's trail line
                // says nothing was changed, and the teacher reads the
                // error's own line (the u7-6b2 fix review, MEDIUM 1).
                throw error
            }
            undoStep = step
        }
        try? hooks.reached(.stepBegun)

        let aside: URL = staging.appendingPathComponent("as-it-was")
        var keys: (pagesNotPutBack: Int, pagesNotSaved: Int, pagesMadeSinceHidden: Int) = (0, 0, 0)
        var record: SectionRecord = SectionRecord(
            staging: staging, backupName: item.fileURL.lastPathComponent, route: RestoreSwap.sectionRouteMenu
        )
        record.journalStep = undoStep?.stepID
        let leftOutKept: LeftOutFoldersKept
        do {
            leftOutKept = try swapSectionInPlace(
                sectionNumber,
                inCourseAt: courseURL,
                from: payload,
                outsideFiles: OneSectionRestore.filesOutsideTheSection,
                asideURL: aside,
                record: record,
                hooks: hooks,
                keepingStep: undoStep?.seq,
                keepingWhatWasReplaced: keepingWhatWasReplaced,
                thenInsideTheLock: { () in
                    keys = writePlannedKeys(plan, fromTheMenu: true, afterEachPage: { () in
                        try? hooks.reached(.aSharedPageWritten)
                    })
                }
            )
        } catch is WayBackDidNotFinish {
            undoStep?.finish(restored: false, stoppedPartWay: true)
            // What the section held is in `aside`, and is kept where a
            // teacher can open it.
            let kept: SetAsideFiles = keepTheSetAsideFiles(
                aside, sectionNumber: sectionNumber, courseCode: item.courseCode,
                coursesDirectoryURL: coursesDirectoryURL
            )
            keepStaging = kept.isStillInStaging
            throw Problem.sectionRestoreStoppedPartWay(sectionNumber, keptAt: kept.pathToSay, archived: true)
        } catch {
            undoStep?.finish(restored: false, stoppedPartWay: false)
            throw error
        }
        undoStep?.finish(restored: true, stoppedPartWay: false)
        if !leftOutKept.everythingMoved {
            keepStaging = true
        }

        discardBuiltSiteKeepingItsWebsiteMarker(
            forSection: sectionNumber,
            courseURL: courseURL,
            courseCode: item.courseCode,
            coursesDirectoryURL: coursesDirectoryURL
        )
        return OneSectionRestore.Outcome(
            pagesNotPutBack: keys.pagesNotPutBack,
            pagesNotSaved: keys.pagesNotSaved,
            pagesMadeSinceHidden: keys.pagesMadeSinceHidden,
            websiteRecordDiffers: websiteRecordDiffers,
            leftOutFoldersKeptAt: leftOutKept.keptAt,
            leftOutFoldersKept: leftOutKept.insideTheSection
        )
    }

    /// Swaps a section's folder contents, and the files of it that live
    /// outside the folder, for the backup's, with a way back.
    ///
    /// Out first, then in: every live child of `section<N>/` and every live
    /// outside file the list does not leave alone moves into `asideURL`;
    /// then the backup's move into place. The folder `section<N>` itself is
    /// never moved, for the reason `restoreBackup` gives (Obsidian's watcher
    /// holds on to its identity). If any move fails, every move already made
    /// is made backwards, last first, and `sectionLeftAsItWas` is thrown; if
    /// one of THOSE fails, `WayBackDidNotFinish` is thrown and the aside
    /// folder must be kept (`keepTheSetAsideFiles`), because it then holds
    /// the only copy of what the section had.
    ///
    /// **A known limit, measured** (the #897 C implementation review): with a
    /// failure injected at forward move k and at way-back move j, for every
    /// k in 2…14 and j < k on a course with four section files and six
    /// outside files, all 91 cases kept every original file, in the course
    /// or the aside folder, and 12 of the 91 left `section<N>/` holding a mix
    /// of live and backup files. That is what the stopped-part-way sentence
    /// says. That limit is for two FAILURES in this process; a KILL at any
    /// move is settled whole since #899 u7-6a: the swap writes #909's record
    /// (`kind` "section", every planned move) before its first move and
    /// `done` after its last, and `RestoreSettle` puts it back or finishes
    /// it at the next reading (`SectionRestoreSettleTests`).
    nonisolated private static func swapSectionInPlace(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL,
        outsideFiles: [OneSectionRestore.OutsideFile],
        asideURL: URL,
        record: SectionRecord,
        hooks: SectionSwapHooks,
        keepingStep: Int? = nil,
        keepingWhatWasReplaced: ((URL) -> Void)?,
        thenInsideTheLock: () -> Void
    ) throws -> LeftOutFoldersKept {
        let fileManager: FileManager = FileManager.default
        let folderName: String = "section\(sectionNumber)"
        let liveSectionURL: URL = courseURL.appendingPathComponent(folderName)
        let backedUpSectionURL: URL = payload.appendingPathComponent(folderName)
        let asideSectionURL: URL = asideURL.appendingPathComponent(folderName)
        let asideOutsideURL: URL = asideURL.appendingPathComponent("outside")
        try fileManager.createDirectory(at: liveSectionURL, withIntermediateDirectories: true)
        try fileManager.createDirectory(at: asideSectionURL, withIntermediateDirectories: true)
        try fileManager.createDirectory(at: asideOutsideURL, withIntermediateDirectories: true)

        // Every Undo step left in flight that names a file this restore
        // replaces (the section's folder and its files outside it) has
        // those files set aside once they are replaced, in the list's lock
        // held across the swap (#899; `UndoRestoreSetAside`). Shared by the
        // menu's and the assistant's one-section restores.
        let courseCode: String = courseURL.lastPathComponent
        var replacedPlaces: [String] = ["courses/" + courseCode + "/" + folderName]
        for file in outsideFiles where file.treatment != .leftAsItIs {
            replacedPlaces.append("courses/" + courseCode + "/" + file.path(forSection: sectionNumber))
        }
        var swapError: Error? = nil
        let workingFolderRoot: URL = courseURL.deletingLastPathComponent().deletingLastPathComponent()
        do {
        try UndoRestoreSetAside.swapHoldingTheList(
            inside: replacedPlaces, workingFolderRoot: workingFolderRoot,
            course: courseCode,
            keeping: { () -> Int? in
                // The menu's own step (#899 u7-6b-2) is never set aside by
                // its own restore; the assistant's window passes none.
                return keepingStep
            }
        ) { () -> Bool in
            do {
                try swapTheSectionsFiles(
                    sectionNumber, inCourseAt: courseURL, from: payload, outsideFiles: outsideFiles,
                    liveSectionURL: liveSectionURL, backedUpSectionURL: backedUpSectionURL,
                    asideSectionURL: asideSectionURL, asideOutsideURL: asideOutsideURL,
                    record: record, hooks: hooks
                )
                try? hooks.reached(.committed)
                // The shared pages' keys for this section, inside the same
                // lock, so no recovery judges them half written (L4).
                thenInsideTheLock()
                try? hooks.reached(.perSectionKeysPutBack)
                return true
            } catch let stoppedPartWay as WayBackDidNotFinish {
                swapError = stoppedPartWay
                return true
            } catch {
                swapError = error
                return false
            }
        }
        } catch is UndoRestoreSetAside.TheListIsBusy {
            // Nothing moved: the section is as it was (review 2, L3), and the
            // teacher is told another change is still being made (#899 u7-22).
            throw refusedForAnotherChange(sectionNumber, courseCode: courseURL.lastPathComponent, listIsBusy: true)
        }
        if let swapError {
            throw swapError
        }
        // What backups leave out, inside the section, is in neither the
        // backup nor the live files it replaced: kept beside the backups
        // under #909's name before the set-aside copy goes, by the rule the
        // whole-course restore follows (Russell's ruling of 2026-11-25 on
        // #909 and #911). The course's top is never touched here.
        let kept: (keptAt: String?, everythingMoved: Bool, moved: [String]) = RestoreSwap.keepInANotInTheArchiveFolderSayingWhich(
            RestoreSwap.leftOutItemsKeptAtAnyDepth(in: asideSectionURL, insideTheCopyAt: asideURL),
            from: asideURL,
            courseCode: courseURL.lastPathComponent,
            coursesDirectoryURL: courseURL.deletingLastPathComponent(),
            stamp: ArchiveStamp.text(for: Date())
        )
        keepingWhatWasReplaced?(asideURL)
        // Each moved path is inside the set-aside copy, so inside the
        // course ("section2/Unit 1/My App/.git"); the teacher is told its
        // path inside the section ("Unit 1/My App/.git").
        let sectionPrefix: String = folderName + "/"
        var insideTheSection: [String] = []
        for path in kept.moved {
            if path.hasPrefix(sectionPrefix) {
                insideTheSection.append(String(path.dropFirst(sectionPrefix.count)))
            } else {
                insideTheSection.append(path)
            }
        }
        return LeftOutFoldersKept(
            keptAt: kept.keptAt, everythingMoved: kept.everythingMoved, insideTheSection: insideTheSection
        )
    }

    /// `swapSectionInPlace`'s moves: the section's files out, the backup's
    /// in, and every move undone when one fails. Throws
    /// `WayBackDidNotFinish` when a move back failed too (files of the
    /// section replaced and not all put back), `Problem.sectionLeftAsItWas`
    /// when every file went back.
    nonisolated private static func swapTheSectionsFiles(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL,
        outsideFiles: [OneSectionRestore.OutsideFile],
        liveSectionURL: URL,
        backedUpSectionURL: URL,
        asideSectionURL: URL,
        asideOutsideURL: URL,
        record recordInto: SectionRecord,
        hooks: SectionSwapHooks
    ) throws {
        let fileManager: FileManager = FileManager.default
        let coursesDirectoryURL: URL = courseURL.deletingLastPathComponent()
        var done: [SwapStep] = []
        var record: RestoreSwap.Record? = nil
        do {
            // Every move is planned first, in the order it is made, so the
            // record lists them all before the first (#899 u7-6a).
            var planned: [SwapStep] = []
            // Out: the section's own files, hidden ones included.
            let liveChildren: [URL] = try fileManager.contentsOfDirectory(
                at: liveSectionURL, includingPropertiesForKeys: nil, options: []
            )
            for child in sortedByName(liveChildren) {
                planned.append(SwapStep(from: child, to: asideSectionURL.appendingPathComponent(child.lastPathComponent)))
            }
            // Out: the section's files outside its folder.
            for file in outsideFiles where file.treatment != .leftAsItIs {
                let relative: String = file.path(forSection: sectionNumber)
                let liveFile: URL = courseURL.appendingPathComponent(relative)
                if !fileManager.fileExists(atPath: liveFile.path) {
                    continue
                }
                planned.append(SwapStep(from: liveFile, to: asideOutsideURL.appendingPathComponent(relative)))
            }
            let movesOut: Int = planned.count
            // In: the backup's section files.
            let backedUpChildren: [URL] = try fileManager.contentsOfDirectory(
                at: backedUpSectionURL, includingPropertiesForKeys: nil, options: []
            )
            for child in sortedByName(backedUpChildren) {
                planned.append(SwapStep(from: child, to: liveSectionURL.appendingPathComponent(child.lastPathComponent)))
            }
            // In: the backup's files outside the folder, where it has them.
            for file in outsideFiles where file.treatment == .fromTheBackup {
                let relative: String = file.path(forSection: sectionNumber)
                let backedUpFile: URL = payload.appendingPathComponent(relative)
                if !fileManager.fileExists(atPath: backedUpFile.path) {
                    continue
                }
                planned.append(SwapStep(from: backedUpFile, to: courseURL.appendingPathComponent(relative)))
            }

            // The record, written and flushed before the first move, exactly
            // as a whole restore's (`RestoreSwap.writeRecord`), so a stop at
            // any move is settled at the next reading (`RestoreSettle`).
            var moves: [RestoreSwap.Move] = []
            var index: Int = 0
            for step in planned {
                moves.append(RestoreSwap.Move(
                    from: RestoreSwap.relative(step.from, to: coursesDirectoryURL),
                    to: RestoreSwap.relative(step.to, to: coursesDirectoryURL),
                    out: index < movesOut
                ))
                index += 1
            }
            var swapping: RestoreSwap.Record = RestoreSwap.Record(
                kind: RestoreSwap.sectionKind,
                course: courseURL.lastPathComponent,
                backup: recordInto.backupName,
                from: recordInto.from,
                phase: RestoreSwap.Phase.swapping,
                moves: moves,
                computer: SharedMediaStore.thisComputer,
                owner: ProcessLiveness.leaseBody(),
                writtenAt: RestoreSettle.momentText(Date())
            )
            swapping.section = sectionNumber
            swapping.route = recordInto.route
            swapping.journalStep = recordInto.journalStep
            try RestoreSwap.writeRecord(
                swapping, to: recordInto.staging.appendingPathComponent(RestoreSwap.recordName), flushes: true
            )
            record = swapping

            index = 0
            for step in planned {
                if index == movesOut {
                    try hooks.reached(.setAside)
                }
                try fileManager.createDirectory(
                    at: step.to.deletingLastPathComponent(), withIntermediateDirectories: true
                )
                try hooks.move(step.from, step.to)
                done.append(step)
                index += 1
            }
            if index == movesOut {
                try hooks.reached(.setAside)
            }
            // The commit: every move made. What follows (the per-section
            // keys, the built site) is owed by this record, and a settle that
            // finds `done` does it again (`finishASectionAfterItsCommit`).
            swapping.phase = RestoreSwap.Phase.done
            swapping.writtenAt = RestoreSettle.momentText(Date())
            try RestoreSwap.writeRecord(
                swapping, to: recordInto.staging.appendingPathComponent(RestoreSwap.recordName), flushes: true
            )
        } catch {
            var everyFileIsBack: Bool = true
            for step in done.reversed() {
                do {
                    try hooks.move(step.to, step.from)
                } catch {
                    everyFileIsBack = false
                }
            }
            if !everyFileIsBack {
                // As a whole restore's: the record says the set-aside copy
                // is kept, so a settle never puts back over it.
                if var stopped = record {
                    stopped.phase = RestoreSwap.Phase.stopped
                    stopped.writtenAt = RestoreSettle.momentText(Date())
                    try? RestoreSwap.writeRecord(
                        stopped, to: recordInto.staging.appendingPathComponent(RestoreSwap.recordName), flushes: true
                    )
                }
                throw WayBackDidNotFinish()
            }
            throw Problem.sectionLeftAsItWas(sectionNumber, error.localizedDescription)
        }
    }

    /// The Undo door's swap of one section (#899 u7-6b-1): the section's
    /// folder contents and its files outside the folder swapped for the
    /// staged course's at `payload`, by the same moves and the same record
    /// as Restore Section N (`swapTheSectionsFiles`), with the route `undo`
    /// and the step's id, and NOTHING after the commit: no per-section keys
    /// (the step's `editLine`s move the shared lines) and no built site
    /// discarded. The caller holds the list's lock (the door's). The folders
    /// backups leave out that were inside the section are kept beside the
    /// backups as a restore keeps them; staging is removed when every one
    /// moved, else kept with its `done` record for the next settle. Throws
    /// `RestoreSwap.Failure.stoppedPartWay` when a way back could not
    /// finish (the set-aside copy kept), anything else with the section as
    /// it was.
    nonisolated static func swapASectionForUndo(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL,
        staging: URL,
        backupName: String,
        journalStep: String,
        hooks: SectionSwapHooks
    ) throws {
        let fileManager: FileManager = FileManager.default
        let folderName: String = "section\(sectionNumber)"
        let liveSectionURL: URL = courseURL.appendingPathComponent(folderName)
        let asideURL: URL = staging.appendingPathComponent(RestoreSwap.asideName)
        let asideSectionURL: URL = asideURL.appendingPathComponent(folderName)
        let asideOutsideURL: URL = asideURL.appendingPathComponent("outside")
        try fileManager.createDirectory(at: liveSectionURL, withIntermediateDirectories: true)
        try fileManager.createDirectory(at: asideSectionURL, withIntermediateDirectories: true)
        try fileManager.createDirectory(at: asideOutsideURL, withIntermediateDirectories: true)
        var record: SectionRecord = SectionRecord(staging: staging, backupName: backupName, route: RestoreSwap.sectionRouteUndo)
        record.journalStep = journalStep
        let coursesDirectoryURL: URL = courseURL.deletingLastPathComponent()
        do {
            try swapTheSectionsFiles(
                sectionNumber, inCourseAt: courseURL, from: payload,
                outsideFiles: OneSectionRestore.filesOutsideTheSection,
                liveSectionURL: liveSectionURL, backedUpSectionURL: payload.appendingPathComponent(folderName),
                asideSectionURL: asideSectionURL, asideOutsideURL: asideOutsideURL,
                record: record, hooks: hooks
            )
        } catch is WayBackDidNotFinish {
            let kept: SetAsideFiles = keepTheSetAsideFiles(
                asideURL, sectionNumber: sectionNumber, courseCode: courseURL.lastPathComponent,
                coursesDirectoryURL: coursesDirectoryURL
            )
            if !kept.isStillInStaging {
                removeStaging(staging)
            }
            throw RestoreSwap.Failure.stoppedPartWay(keptAt: kept.pathToSay ?? "", holdsSomethingToOpen: kept.pathToSay != nil)
        } catch {
            removeStaging(staging)
            throw error
        }
        try? hooks.reached(.committed)
        let kept: (keptAt: String?, everythingMoved: Bool, moved: [String]) = RestoreSwap.keepInANotInTheArchiveFolderSayingWhich(
            RestoreSwap.leftOutItemsKeptAtAnyDepth(in: asideSectionURL, insideTheCopyAt: asideURL),
            from: asideURL,
            courseCode: courseURL.lastPathComponent,
            coursesDirectoryURL: coursesDirectoryURL,
            stamp: ArchiveStamp.text(for: Date())
        )
        if let keptAt = kept.keptAt {
            UndoTrailHook.restoreKeptFilesLine?(courseURL.lastPathComponent, keptAt, false)
        }
        if kept.everythingMoved {
            removeStaging(staging)
        }
    }

    /// Where a one-section restore writes its record, and what it says
    /// (#899 u7-6a): the staging folder that holds `backup/` and
    /// `as-it-was/`, the backup's file name, and the route.
    nonisolated struct SectionRecord {

        // MARK: - Stored properties

        let staging: URL
        let backupName: String
        let route: String

        /// The Undo step whose door made this swap (#899 u7-6b-1), written
        /// as the record's `journalStep`; nil for a restore.
        var journalStep: String? = nil

        /// Which list the zip came from, for what a settle says.
        var from: RestoreSwap.Source = RestoreSwap.Source.backups
    }

    /// URLs in name order, so the plan is the same on every run.
    nonisolated private static func sortedByName(_ urls: [URL]) -> [URL] {
        var names: [String] = []
        var byName: [String: URL] = [:]
        for url in urls {
            names.append(url.lastPathComponent)
            byName[url.lastPathComponent] = url
        }
        var sorted: [URL] = []
        for name in names.sorted() {
            if let url = byName[name] {
                sorted.append(url)
            }
        }
        return sorted
    }

    /// Where a one-section restore kept the folders backups leave out that
    /// it found inside the section (`swapSectionInPlace`), and whether every
    /// one moved. When one did not, the set-aside copy stays in
    /// `courses/.internal/restoring/`, where the next reading of the folder
    /// keeps it in `courses/_backups/` (`restoreWholeCourse.recoveryCases`,
    /// the rule for a folder with no record), never removing it.
    nonisolated struct LeftOutFoldersKept {

        // MARK: - Stored properties

        /// A path inside the working folder, or nil when there were none.
        let keptAt: String?

        let everythingMoved: Bool

        /// Each folder that moved there, as its path inside the section
        /// (".git", "Unit 1/My App/.git"), in the order the walk met them.
        let insideTheSection: [String]
    }

    /// Whether the backup's record of where this section's website is
    /// differs from the live one. The live record is what a restore keeps,
    /// so a difference is said in the finished line.
    private static func websiteRecordDiffers(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL
    ) -> Bool {
        for file in OneSectionRestore.filesOutsideTheSection where file.treatment == .leftAsItIs {
            let relative: String = file.path(forSection: sectionNumber)
            if relative.hasPrefix(".publish_state/") {
                // The deploy stamp says when, not where.
                continue
            }
            // Compared as parsed JSON, so a marker rewritten for the same
            // site (deploy.py writes it with its own indentation) is not a
            // difference. With NO live marker nothing is said: the section
            // then has no address until its next deploy makes one, and "still
            // goes to the address it has now" would be untrue.
            guard let live = parsedMarker(at: courseURL.appendingPathComponent(relative)) else {
                continue
            }
            let backedUp: NSDictionary? = parsedMarker(at: payload.appendingPathComponent(relative))
            if backedUp == nil || !live.isEqual(backedUp) {
                return true
            }
        }
        return false
    }

    /// A website marker as a dictionary, or nil when there is none that
    /// reads.
    private static func parsedMarker(at url: URL) -> NSDictionary? {
        guard let data = try? Data(contentsOf: url),
              let object = try? JSONSerialization.jsonObject(with: data) as? NSDictionary else {
            return nil
        }
        return object
    }

    /// `discardBuiltSite`, keeping the one file in the section's built output
    /// that is not derived from its pages: the legacy Netlify marker
    /// (`DeployCommand.releaseSite` says why it lives there), which
    /// `deploy.py` still reads. Throwing it away with the build would make
    /// the next deploy create a second site for a section that has one.
    nonisolated private static func discardBuiltSiteKeepingItsWebsiteMarker(
        forSection sectionNumber: Int,
        courseURL: URL,
        courseCode: String,
        coursesDirectoryURL: URL
    ) {
        let markerURL: URL = courseURL
            .appendingPathComponent(BuildOutputLocation.linkName)
            .appendingPathComponent("section\(sectionNumber)")
            .appendingPathComponent(".netlify_site.json")
        let marker: Data? = try? Data(contentsOf: markerURL)
        discardBuiltSite(
            forSection: sectionNumber,
            courseCode: courseCode,
            coursesDirectoryURL: coursesDirectoryURL
        )
        if let marker {
            try? FileManager.default.createDirectory(
                at: markerURL.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            try? marker.write(to: markerURL)
        }
    }

    /// Walks the course's SHARED pages — every markdown file outside the
    /// `section<N>` folders — and puts one section's per-section keys back the
    /// way the backup had them.
    ///
    /// Best-effort by design: a page that has since been deleted, renamed or
    /// made unreadable is skipped rather than recreated. Nothing outside
    /// `section<N>/` is ever added or removed here, because nothing outside it
    /// is this section's to restore.
    ///
    /// Returns how many pages had a setting in the backup that could NOT be
    /// put back, because the page as it stands has nowhere a new key can go
    /// (`settingPerSectionKeys`). Those pages are left exactly as they are,
    /// and the count is what lets the teacher be told (#182) — a restore that
    /// quietly left a page published that the backup held back would be the
    /// silence this family of issues exists to close.
    ///
    /// `fromTheMenu` (Restore from Backup…, #897 C) adds two things the
    /// assistant window's restore does not do, and leaves everything else as
    /// it is: a shared page the backup LACKS (made since) is hidden from this
    /// section unless it already is, and a page whose rewrite fails is
    /// counted rather than passed over in silence. A page Quartz never
    /// publishes (`OneSectionRestore.isPublishable`: a dot folder, or
    /// `private/` or `templates/` at the top) is never given a key that way.
    /// Identity is the PATH, so a shared page renamed or moved since the
    /// backup counts as made since and is hidden: the safe direction, and
    /// the finished line says only that the backup has no page at that
    /// place.
    nonisolated private static func restorePerSectionKeys(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL,
        fromTheMenu: Bool
    ) -> (pagesNotPutBack: Int, pagesNotSaved: Int, pagesMadeSinceHidden: Int) {
        let plan: SectionKeysPlan = planPerSectionKeys(
            sectionNumber, inCourseAt: courseURL, from: payload, fromTheMenu: fromTheMenu
        )
        return writePlannedKeys(plan, fromTheMenu: fromTheMenu, afterEachPage: { () in
        })
    }

    /// The shared pages a one-section restore rewrites, planned and not
    /// yet written (#899 u7-6b-2): each page's bytes as read and as they
    /// will be, and the pages whose setting has nowhere to go.
    nonisolated struct SectionKeysPlan {

        // MARK: - Stored properties

        var pages: [PlannedPage] = []

        var pagesNotPutBack: Int = 0
    }

    /// One shared page of a `SectionKeysPlan`.
    nonisolated struct PlannedPage {

        // MARK: - Stored properties

        let url: URL

        let before: Data

        let after: Data

        /// A page made since the backup, hidden from the section.
        let hidesAPageMadeSince: Bool
    }

    /// The walk `restorePerSectionKeys` makes, written nowhere: what each
    /// shared page would become. For the menu (#899 u7-6b-2) the section's
    /// files outside its folder are left out of the walk, since the swap
    /// replaces them whole.
    nonisolated static func planPerSectionKeys(
        _ sectionNumber: Int,
        inCourseAt courseURL: URL,
        from payload: URL,
        fromTheMenu: Bool
    ) -> SectionKeysPlan {
        var plan: SectionKeysPlan = SectionKeysPlan()
        let fileManager: FileManager = FileManager.default
        guard let walker = fileManager.enumerator(at: courseURL, includingPropertiesForKeys: nil) else {
            return plan
        }
        var swappedWhole: [String] = []
        if fromTheMenu {
            for file in OneSectionRestore.filesOutsideTheSection where file.treatment != .leftAsItIs {
                swappedWhole.append(file.path(forSection: sectionNumber))
            }
        }
        var spellings: PlaceSpellings = PlaceSpellings()
        while let entry = walker.nextObject() as? URL {
            let name: String = entry.lastPathComponent
            if namesASectionFolder(name) || CourseArchiver.excludedFromArchives.contains(name) {
                RestoreSwap.skipIfAFolder(walker, entry)
                continue
            }
            if entry.pathExtension != "md" {
                continue
            }
            guard let relativePath = relativePath(of: entry, under: courseURL, remembering: &spellings) else {
                continue
            }
            var isSwappedWhole: Bool = false
            for place in swappedWhole where relativePath == place || relativePath.hasPrefix(place + "/") {
                isSwappedWhole = true
            }
            if isSwappedWhole {
                continue
            }
            let backedUpPageURL: URL = payload.appendingPathComponent(relativePath)
            if fromTheMenu && !fileManager.fileExists(atPath: backedUpPageURL.path) {
                if !OneSectionRestore.isPublishable(relativePath: relativePath) {
                    continue
                }
                guard let liveData = try? Data(contentsOf: entry),
                      let liveText = String(data: liveData, encoding: .utf8) else {
                    continue
                }
                switch hidingAPageMadeSinceTheBackup(sectionNumber, in: liveText) {
                case .alreadyHidden:
                    break
                case .noRoomForAKey:
                    plan.pagesNotPutBack += 1
                case .hidden(let text):
                    plan.pages.append(PlannedPage(url: entry, before: liveData, after: Data(text.utf8), hidesAPageMadeSince: true))
                }
                continue
            }
            guard let backedUpText = try? String(contentsOf: backedUpPageURL, encoding: .utf8),
                  let liveData = try? Data(contentsOf: entry),
                  let liveText = String(data: liveData, encoding: .utf8) else {
                continue
            }
            let rewritten: (text: String, couldNotBePutBack: Bool) = settingPerSectionKeys(
                sectionNumber, in: liveText, asIn: backedUpText
            )
            if rewritten.couldNotBePutBack {
                plan.pagesNotPutBack += 1
            }
            if rewritten.text != liveText {
                plan.pages.append(PlannedPage(url: entry, before: liveData, after: Data(rewritten.text.utf8), hidesAPageMadeSince: false))
            }
        }
        return plan
    }

    /// Writes a plan's pages, each only where it still reads as planned,
    /// and counts what the teacher is told: for the menu, a page that could
    /// not be written (or changed since the plan) is not saved; the
    /// assistant's window writes as it always did, saying nothing of it.
    nonisolated static func writePlannedKeys(
        _ plan: SectionKeysPlan,
        fromTheMenu: Bool,
        afterEachPage: () -> Void
    ) -> (pagesNotPutBack: Int, pagesNotSaved: Int, pagesMadeSinceHidden: Int) {
        var notSaved: Int = 0
        var madeSinceHidden: Int = 0
        for page in plan.pages {
            var written: Bool = false
            if (try? Data(contentsOf: page.url)) == page.before {
                do {
                    try page.after.write(to: page.url, options: [.atomic])
                    written = true
                } catch {
                    written = false
                }
            }
            if written && page.hidesAPageMadeSince {
                madeSinceHidden += 1
            } else if !written && fromTheMenu {
                notSaved += 1
            }
            afterEachPage()
        }
        return (plan.pagesNotPutBack, notSaved, madeSinceHidden)
    }

    /// What hiding a shared page made since the backup comes to.
    enum PageMadeSinceTheBackup: Equatable {
        case alreadyHidden
        case noRoomForAKey
        case hidden(String)
    }

    /// A shared page the backup does not have is hidden from this section,
    /// because when the backup was made this section's students could not
    /// see it. Written with the ordinary per-section setter, so the key is
    /// the one the build reads and a page with no room for a key is left as
    /// it is (and counted).
    ///
    /// Rejected (the #897 plan review, amendment 18): taking this section's
    /// keys OFF the page. A page whose plain line is `publish: true` and
    /// which the teacher hid for this section with `publishForSection2:
    /// false` would then be PUBLISHED to it, while the finished line says
    /// the section is back to how it was.
    nonisolated static func hidingAPageMadeSinceTheBackup(_ sectionNumber: Int, in liveText: String) -> PageMadeSinceTheBackup {
        if AssistPageVisibility.answer(in: liveText, forSection: sectionNumber) == .hidden {
            return .alreadyHidden
        }
        let written: (text: String, outcome: FrontmatterWriteOutcome) = AssistPageVisibility.setting(
            published: false, in: liveText, forSection: sectionNumber, isSectionLocal: false
        )
        switch written.outcome {
        case .noRoomForAKey:
            return .noRoomForAKey
        case .alreadyRight:
            return .alreadyHidden
        case .written:
            return .hidden(written.text)
        }
    }


    /// One page's text with a single section's per-section key lines put back
    /// exactly as the backup had them, and every other byte left alone — and
    /// whether the backup's setting could NOT be put back.
    ///
    /// The backup's LINES are carried across verbatim rather than its values
    /// read and rewritten, because a restore's whole job is to put back what
    /// was there. A page the backup holds in the older `draftSection<N>`
    /// spelling comes back in that spelling — a restore is not an edit of a
    /// page's visibility, so it is not where migration happens
    /// (`AssistPageVisibility.setting` is, the next time something changes
    /// what the page says). Rewriting the key here would mean a restore
    /// putting back something the backup never contained.
    ///
    /// **It moves LINES, not key lines.** A key's value can live on the lines
    /// below it, and both halves of the swap carry those lines with it —
    /// `perSectionLineIndices`, which walks `linesOwnedByKey`. Measured
    /// 2026-09-25 through the real chain: carrying a backup's
    /// `publishForSection1: >-` without the `  false` under it restored a page
    /// the backup HELD BACK as one students could read, and dropping a live
    /// `publishForSection1:` without the `  a: 1` under it left an orphan the
    /// build could not read (it stopped the build until #246). Restored lines
    /// also go after the last line any per-section key OWNS, never after the
    /// last one that merely names one: measured, restoring section 1 onto a
    /// page whose last key was section 2's `publishForSection2: >-` over
    /// `  false` put section 1's line between that key and its value, and
    /// section 2 was PUBLISHED.
    /// [Issue #182](https://github.com/russellgordon/plantoir/issues/182).
    ///
    /// **When the page has nowhere for a new key**, the live text comes back
    /// unchanged and `couldNotBePutBack` is true — see `restoreSection`,
    /// which counts those pages so the teacher is told.
    ///
    /// Which lines count is asked of `SectionAdder.perSectionKeyNumber`, so
    /// this can never disagree with the code that writes them about what
    /// `draftSection2:` means.
    nonisolated static func settingPerSectionKeys(
        _ sectionNumber: Int,
        in liveText: String,
        asIn backupText: String
    ) -> (text: String, couldNotBePutBack: Bool) {
        // The backup's lines, WITH the lines below them that are part of their
        // values.
        var restoredLines: [String] = []
        let backupLines: [String] = backupText.components(separatedBy: "\n")
        for index in perSectionLineIndices(forSection: sectionNumber, in: backupText) {
            restoredLines.append(PageFrontmatter.trimmingCarriageReturn(backupLines[index]))
        }

        guard let liveBlock = PageFrontmatter.block(in: liveText) else {
            if restoredLines.isEmpty {
                return (liveText, false)
            }
            // No frontmatter at all, but the backup had keys: give the page a
            // block of its own, the way `AssistPageVisibility.setting` does.
            return ("---\n" + restoredLines.joined(separator: "\n") + "\n---\n" + liveText, false)
        }

        let lines: [String] = liveText.components(separatedBy: "\n")

        // Everything this section owns on the LIVE page. Dropping the key line
        // alone left an indented orphan under whatever followed it.
        var doomed: Set<Int> = []
        for index in perSectionLineIndices(forSection: sectionNumber, in: liveText) {
            doomed.insert(index)
        }

        // Where the restored lines go when this section has none of its own
        // left on the page: after the last line ANY per-section key OWNS, so
        // each section's lines stay together and in order — and so they can
        // never land between another section's key and its value.
        var lastPerSectionIndex: Int = -1
        for index in perSectionLineIndices(forSection: nil, in: liveText) {
            if index > lastPerSectionIndex {
                lastPerSectionIndex = index
            }
        }

        var rebuilt: [String] = []
        rebuilt.append(lines[liveBlock.openIndex])
        var placed: Bool = false
        for index in (liveBlock.openIndex + 1)..<liveBlock.closeIndex {
            if doomed.contains(index) {
                // This section's own lines: replaced by the backup's, or
                // dropped entirely when the backup had none. A key the
                // assistant added where there was none before must go.
                if !placed {
                    rebuilt.append(contentsOf: restoredLines)
                    placed = true
                }
                continue
            }
            rebuilt.append(lines[index])
            if index == lastPerSectionIndex && !placed {
                rebuilt.append(contentsOf: restoredLines)
                placed = true
            }
        }
        if !placed && !restoredLines.isEmpty {
            // This section has no line of its own left on the live page, so
            // the backup's go in as NEW keys — and only a block with a
            // column-0 level of its own has anywhere to put one. Measured
            // 2026-09-25: live `---` / `  a: 1` / `---` is a page the site
            // shows, and appending `publishForSection1: false` before the
            // closing fence makes a block the build cannot read (it stopped
            // the build until #246).
            //
            // Nothing has been removed at this point (`placed` is only false
            // when this section owned no line), so returning the live text
            // returns the page byte for byte — the safe direction, and SAID:
            // the caller counts it.
            guard PageVisibilityReader.placeForANewTopLevelKey(
                in: lines, openIndex: liveBlock.openIndex, closeIndex: liveBlock.closeIndex
            ) != nil else {
                return (liveText, true)
            }
            rebuilt.append(contentsOf: restoredLines)
        }
        for index in liveBlock.closeIndex..<lines.count {
            rebuilt.append(lines[index])
        }
        return (rebuilt.joined(separator: "\n"), false)
    }

    /// Every line inside a page's frontmatter that belongs to a per-section
    /// key — the key lines AND the lines below them that are part of their
    /// values.
    ///
    /// `forSection` nil means "any section", which is how the insertion point
    /// is found: the restored lines go after the last line any per-section key
    /// OWNS, never after the last one that merely NAMES one, or they land
    /// between another section's key and its value.
    ///
    /// The walk is `PageVisibilityReader.linesOwnedByKey` rather than
    /// `continuationLineIndices`, because a restore REMOVES a key's line —
    /// see that function for the measured difference between the two.
    nonisolated static func perSectionLineIndices(forSection sectionNumber: Int?, in pageText: String) -> [Int] {
        guard let block = PageFrontmatter.block(in: pageText) else {
            return []
        }
        let lines: [String] = pageText.components(separatedBy: "\n")
        var found: [Int] = []
        for index in (block.openIndex + 1)..<block.closeIndex {
            let bare: String = PageFrontmatter.trimmingCarriageReturn(lines[index])
            guard let number = SectionAdder.perSectionKeyNumber(in: bare) else {
                continue
            }
            if let wanted = sectionNumber, number != wanted {
                continue
            }
            found.append(index)
            // Asked of the key's own line as it stands, because nothing here
            // is rewritten: a column-0 sequence is only this key's value while
            // the key's own value is empty.
            let wasEmpty: Bool = SectionAdder.valueIsEmpty(onKeyLine: bare)
            for taken in PageVisibilityReader.linesOwnedByKey(
                belowKeyAt: index, in: lines, closeIndex: block.closeIndex,
                keyValueWasEmpty: wasEmpty
            ) {
                found.append(taken)
            }
        }
        return found
    }

    /// True for `section1`, `section12` — and false for `sections` or
    /// `section-notes`, which are a teacher's own folders.
    nonisolated static func namesASectionFolder(_ name: String) -> Bool {
        let prefix: String = "section"
        guard name.hasPrefix(prefix) else {
            return false
        }
        let rest: Substring = name.dropFirst(prefix.count)
        if rest.isEmpty {
            return false
        }
        for character in rest where !character.isNumber {
            return false
        }
        return true
    }

    /// Where a file sits inside a folder, as a path that can be appended to
    /// another copy of that folder.
    /// A walk's URL can be spelled differently from `root` (`/private/var`
    /// for `/var`, a link's target), so the one rule decides it
    /// (`RestoreSwap.placeInside`, #909). One walk passes the same
    /// `spellings` for every entry, so the folder is resolved once.
    nonisolated private static func relativePath(of url: URL, under root: URL, remembering spellings: inout PlaceSpellings) -> String? {
        return RestoreSwap.placeInside(url, of: root, remembering: &spellings)
    }

    /// What a teacher is told when the unpacker fails, given its own words.
    /// The unpacker's own words can begin with the zip's path under
    /// `courses/_backups/`, so a teacher is told Plantoir's own reason, the
    /// one a whole-course restore gives (785b-6b, 6c).
    /// A full disk says so, as the whole-course restore does (785b-5b0),
    /// rather than blaming a good backup. The unpacker's words go to the
    /// app's log, private, so support can tell a damaged zip from a
    /// permissions or disk fault (785b-6 review 1, L2); no trail event.
    nonisolated static func problemWhenTheUnpackerFails(said: String, courseCode: String) -> Problem {
        let words: String = RestoreSwap.wordsForTheTrail(said)
        AppLog.restore.error("The unpacker failed for \(courseCode, privacy: .public): \(words, privacy: .private)")
        if RestoreSwap.saysTheDiskIsFull(said) {
            return Problem.courseRanOutOfSpace(courseCode)
        }
        return Problem.backupWillNotUnpack
    }

    /// What unpacking an archive off the main actor came to.
    nonisolated struct Unpacked: Sendable {

        // MARK: - Stored properties

        /// The folder it held, or why there is none.
        let payload: Result<URL, any Error>

        /// The unpacker's own words when it failed, for the activity record.
        let unpackerSaid: String?
    }

    /// `unpack`, away from the main actor.
    @concurrent
    nonisolated static func unpackOffTheMainActor(
        _ archiveURL: URL, named expectedName: String, into staging: URL
    ) async -> Unpacked {
        var unpackerSaid: String? = nil
        do {
            let payload: URL = try unpack(
                archiveURL, named: expectedName, into: staging,
                whenTheUnpackerFails: { (said: String) in
                    unpackerSaid = said
                }
            )
            return Unpacked(payload: .success(payload), unpackerSaid: nil)
        } catch {
            return Unpacked(payload: .failure(error), unpackerSaid: unpackerSaid)
        }
    }

    /// Unzips into the given staging folder and returns the payload — the
    /// folder the archive's name promised, or the single folder it holds.
    nonisolated private static func unpack(
        _ archiveURL: URL,
        named expectedName: String,
        into staging: URL,
        whenTheUnpackerFails: (String) -> Void = { (_: String) in }
    ) throws -> URL {
        let fileManager: FileManager = FileManager.default

        RestoreSeam.begins(.unpacking)
        let unzip: Process = Process()
        unzip.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        unzip.arguments = ["-x", "-k", archiveURL.path, staging.path]
        let errors: Pipe = Pipe()
        unzip.standardError = errors
        try unzip.run()
        let data: Data = errors.fileHandleForReading.readDataToEndOfFile()
        unzip.waitUntilExit()
        if unzip.terminationStatus != 0 {
            let said: String = String(data: data, encoding: .utf8) ?? "unknown error"
            whenTheUnpackerFails(RestoreSwap.wordsForTheTrail(said))
            throw problemWhenTheUnpackerFails(said: said, courseCode: expectedName)
        }

        var payload: URL = staging.appendingPathComponent(expectedName)
        if !fileManager.fileExists(atPath: payload.path) {
            // Fall back to whatever single folder the archive held, so an
            // archive made by another version still restores.
            var entries: [URL] = []
            for entry in (try? fileManager.contentsOfDirectory(at: staging, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles])) ?? []
            where entry.lastPathComponent != MaterialsInAZip.nameInTheZip {
                entries.append(entry)
            }
            if entries.count == 1 {
                payload = entries[0]
            } else {
                throw Problem.backupHoldsNoCopy(expectedName)
            }
        }
        return payload
    }
}

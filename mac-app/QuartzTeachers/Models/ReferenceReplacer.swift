import Foundation

/// Replacing a course on the Reference Courses shelf with a new one, after a
/// question and a backup (#572, second piece).
///
/// One of the three answers (Keep Both, Stop, Replace; #1002) to the question
/// asked when a reference course being brought in has a name that is taken, at
/// three doors: the New Course wizard, Keep a Copy for Reference…, and an
/// import of ONE course. Each door makes the new course first, exactly as it
/// would if nothing were in the way, under the hidden staging name for the
/// OLD course's folder (`.plantoir-importing-<OLD>`), claimed and leased the
/// way every reference door claims a folder. Only then is this called, with
/// the new course already marked, neutralised and locked. Nothing of the old
/// course is touched until the new one exists.
///
/// **The worst fault is a teacher's reference course gone with no way back**,
/// so the order is the whole design:
///
/// 1. Refuse anything that is not a reference course in `courses/`, a course
///    that is previewing or being copied, and a course Obsidian has open as
///    a vault (plan review M2: the folder is about to be swapped, and
///    Obsidian's watcher is anchored to it).
/// 2. Back it up as an ordinary teacher-kind backup, which is never pruned
///    and which both apps already list.
/// 3. CHECK the backup (plan review M3): its listing must hold every file of
///    the course on disk, apart from the two things a zip of a course always
///    leaves out (the link to the built website and Finder's `.DS_Store`)
///    and Plantoir's own Obsidian add-ons. A zip nobody checked is not a
///    backup, and a course an older Plantoir or Windows made may hold a
///    folder called `build` or `out` that every zip of a course leaves out.
/// 4. Ask the first checks again, because the backup took time.
/// 5. ONE Undo step, Replace Reference Course (#899 u7-7b): a replacement
///    pair at the old course's place, the old course's `removeTree` held by
///    the backup just checked (with what that backup leaves out, Round 14)
///    and the new course's `createTree` taken in from its staged folder.
///    The door's swap takes the old course out under a staged name, renames
///    the new one in, and only then deletes the old one, renamed to its
///    `-gone` name first. A take-in that fails puts the old course back.
///    Then the old built website is discarded.
///
/// Every failure before step 5 leaves the old course exactly where it was,
/// and so does a refused or failed swap. Nothing on any failure path deletes
/// the old course: the only removal of it is the swap's last move, after the
/// new one is in place, with a checked backup on disk. A quit or a crash part
/// way through the swap is settled by the list's recovery from the staged
/// names (`UndoRecovery`): the old course put back, or the take-out
/// finished. A `-gone` folder whose delete could not finish is finished at
/// the next reading of the folder (`finishDeletingFoldersTakenOut`).
/// `sweepLeftovers` still settles a `.plantoir-replacing-<OLD>` folder an
/// older version of Plantoir left (plan review M1).
///
/// **The replacement takes the replaced course's folder name** (the plan's
/// Q6), so the ordinary Restore from Backup on the backup made here is an
/// in-place restore: it archives the replacement and puts the old course
/// back. A new folder name would land the restored course beside the new one
/// in the same group, which the shelf rule forbids.
@MainActor
enum ReferenceReplacer {

    // MARK: - Types

    /// What a door asks to be replaced, and where the new course came from.
    struct Asked: Equatable {

        // MARK: - Stored properties

        /// The folder of the reference course being replaced: its identity,
        /// and the name the new course is given.
        let folderName: String

        /// Where the new course came from, as the trail says it: "a new
        /// course made from the ready-made pages", "a copy of ICS3U", "a
        /// course imported from ICS3U_backup_….zip".
        let source: String

        /// Where the teacher asked (the step's `madeBy`): `wizard` for the
        /// New Course wizard, `sheet` for Keep a Copy and an import.
        var madeBy: String = "sheet"
    }

    /// The action key of Replace Reference Course's one step (#899 u7-7b;
    /// ruling 5 of 2026-12-11: "Undo Replace Reference Course").
    nonisolated static let replaceAction: String = "replaceReferenceCourse"

    /// Why a replace did not happen, in the sentence the teacher reads.
    enum Problem: LocalizedError, Equatable {
        case notOnTheShelf(course: String)
        case busy(course: String)
        /// A Rename folder of the course under way in a window (#899 U4b):
        /// the sequence case "a folder in it is being renamed", said with
        /// `undo.wording.renameFolderUnderWay` (U4b2-6). Mac only for now:
        /// Windows has no off-thread rename yet (W8) and no replace (#826).
        case folderBeingRenamed(course: String)
        case openInObsidian(course: String)
        /// `diskIsFull` on this and on `couldNotReplace` is why, as data: the
        /// sentence is the same and does not say, and an import has a message
        /// of its own for it (`whenTheDiskFills.withReplace`, ruling 221.11,
        /// #595), asked through `FullDisk`.
        case couldNotBackUp(course: String, diskIsFull: Bool = false)
        /// A backup was made and did not hold the whole course (plan review
        /// M3; implementation review M1). The backup is KEPT and said, by the
        /// name its row has in Backups.
        case backupIsIncomplete(course: String, folder: String)
        case couldNotReplace(course: String, diskIsFull: Bool = false)
        /// The swap was refused because a file is open in another program
        /// (`openFile`): the file's own name, or nil when it cannot be told
        /// which or it is a hidden one.
        case fileIsOpen(course: String, file: String?)
        case couldNotPutBackYet(course: String)
        /// Refused because the Undo list was held by another change (#899
        /// u7-24, Round 23 number 3): nothing was changed. `listIsBusy`
        /// when Plantoir cannot tell which course the other change is to.
        case anotherChangeIsUnderWay(course: String, listIsBusy: Bool)

        // MARK: - Computed properties

        var errorDescription: String? {
            switch self {
            case .notOnTheShelf(let course):
                return ReferenceReplaceWording.notOnTheShelf(course: course)
            case .busy(let course):
                return ReferenceReplaceWording.replaceWhileBusy(course: course)
            case .folderBeingRenamed(let course):
                return CourseActivity.folderRenameIsUnderWay(course: course)
            case .openInObsidian(let course):
                return ReferenceReplaceWording.openInObsidian(course: course)
            case .couldNotBackUp(let course, _):
                return ReferenceReplaceWording.couldNotBackUp(course: course)
            case .backupIsIncomplete(let course, let folder):
                return ReferenceReplaceWording.backupIsIncomplete(course: course, folder: folder)
            case .couldNotReplace(let course, _):
                return ReferenceReplaceWording.couldNotReplace(course: course)
            case .fileIsOpen(let course, let file):
                guard let file else {
                    return ReferenceReplaceWording.aFileIsOpen(course: course)
                }
                return ReferenceReplaceWording.fileIsOpen(course: course, file: file)
            case .couldNotPutBackYet(let course):
                return ReferenceReplaceWording.couldNotPutBackYet(course: course)
            case .anotherChangeIsUnderWay(let course, let listIsBusy):
                return RefusedForAnotherChange.said(
                    RefusedForAnotherChange.replaceReferenceCourse(course: course, listIsBusy: listIsBusy)
                )
            }
        }

        /// The key of its sentence in `referenceCourses.replacing.wording`,
        /// which is how the contract's cases name what is said.
        var wordingKey: String {
            switch self {
            case .notOnTheShelf:
                return "notOnTheShelf"
            case .busy:
                return "replaceWhileBusy"
            case .folderBeingRenamed:
                return "replaceWhileAFolderIsRenamed"
            case .openInObsidian:
                return "openInObsidian"
            case .couldNotBackUp:
                return "couldNotBackUp"
            case .backupIsIncomplete:
                return "backupIsIncomplete"
            case .couldNotReplace:
                return "couldNotReplace"
            case .fileIsOpen(_, let file):
                return file == nil ? "aFileIsOpen" : "fileIsOpen"
            case .couldNotPutBackYet:
                return "couldNotPutBackYet"
            case .anotherChangeIsUnderWay:
                // `undo.wording.refusedForAnotherChange` in shared-rules.json.
                return "replaceReferenceCourse"
            }
        }
    }

    /// What the check of a backup found.
    enum BackupCheck: Equatable, Sendable {
        /// Every file the course holds is in the backup. Carries what the
        /// course held, for the trail.
        case holdsTheCourse(files: Int, pages: Int, bytes: Int64)
        /// This many files of the course are not in it. A COUNT, never a
        /// name: a page's file name is its title, which the trail never
        /// carries.
        case isMissing(count: Int)
        /// The backup's listing, or a folder of the course, could not be
        /// read, so nothing can be said about it.
        case couldNotBeRead
    }

    /// Everything the act asks of the world outside it, in one replaceable
    /// place, so a test can make each step fail on cue and record the order
    /// the steps ran in. The defaults are the real thing.
    struct World {

        // MARK: - Stored properties

        /// Whether the course is busy: previewing, publishing, or held by a
        /// Claude, Codex or GitHub Copilot session elsewhere, and, when `countingCopies`, a
        /// copy of it being saved. The act holds a copy record of its own
        /// for its whole length, so it asks the second time without copies.
        var isBusy: @MainActor (_ workingFolderPath: String, _ folderName: String, _ countingCopies: Bool) -> Bool

        /// Whether Obsidian has the course open as a vault, or a vault inside
        /// it, or cannot tell (`ReferenceReplacer.obsidianHoldsIt`).
        var obsidianHoldsIt: @MainActor (_ coursePath: String) -> Bool

        /// Makes the backup, and returns it. Receives why the copy is made:
        /// Plantoir's own, before replacing the course (785b-4).
        var backUp: @MainActor (_ course: Course, _ coursesDirectoryURL: URL, _ occasion: BackupOccasion) async throws -> URL

        /// Checks the backup against the course on disk.
        var checkTheBackUp: @MainActor (_ backupURL: URL, _ courseURL: URL) async -> BackupCheck

        /// Makes Replace's one Undo step (#899 u7-7b): the replacement
        /// pair's swap, all or none. The real one copies every file of the
        /// new course into the list, so it runs off the main actor, on a
        /// thread of its own (`makeOffTheMainActor`), so its wait for the
        /// list's lock never holds a thread of the shared pool.
        var swap: @MainActor (_ step: JournaledStep) async throws -> Void

        /// The files inside a folder that another program has open, by their
        /// paths inside it (`FilesOpenElsewhere`), asked only when the swap
        /// was refused as in use.
        var openFiles: @MainActor (_ folderURL: URL) async -> [String]

        /// Removes a folder, unlocked first; says whether it is gone.
        var removeTree: @MainActor (_ folderURL: URL) -> Bool

        // MARK: - Initializer

        /// The real thing, asking Obsidian through `obsidianOpening` (the
        /// window's own seam, so a test that drives a window never reaches
        /// the teacher's Obsidian).
        init(obsidianOpening: ObsidianOpening = ObsidianOpening()) {
            isBusy = { workingFolderPath, folderName, countingCopies in
                return ReferenceReplacer.courseIsBusy(
                    workingFolderPath: workingFolderPath, folderName: folderName, countingCopies: countingCopies
                )
            }
            obsidianHoldsIt = { coursePath in
                return ReferenceReplacer.obsidianHoldsIt(
                    coursePath: coursePath,
                    obsidianRunning: obsidianOpening.isRunning(),
                    registryData: obsidianOpening.registryData()
                )
            }
            backUp = { course, coursesDirectoryURL, occasion in
                return try await CourseArchiver.backUpCourse(
                    course, coursesDirectoryURL: coursesDirectoryURL, for: occasion
                )
            }
            checkTheBackUp = { backupURL, courseURL in
                return await ReferenceReplacer.checkTheBackUp(backupURL, against: courseURL)
            }
            swap = { step in
                try await step.makeOffTheMainActor()
            }
            openFiles = { folderURL in
                return await FilesOpenElsewhere.lookingOffTheMainActor(inside: folderURL)
            }
            removeTree = { folderURL in
                return ReferenceStaging.remove(at: folderURL)
            }
        }
    }

    /// What `planTheReplacement` made: the held zip of what the backup
    /// leaves out, if any, and the error that stopped the plan, if any.
    nonisolated struct Planned: Sendable {

        // MARK: - Stored properties

        let heldZip: URL?

        let problem: Error?
    }

    /// What was replaced.
    struct Replaced: Equatable {

        // MARK: - Stored properties

        /// The folder the new course now has: the old one's.
        let folderName: String

        /// The code a teacher reads.
        let displayCode: String

        /// The group it sits in on the shelf.
        let group: String

        /// The backup of the old course, by its file name.
        let backupFileName: String
    }

    /// The question a door asks before anything is made (`question`): the name
    /// is taken, so Keep Both, Stop or Replace.
    struct NameIsTaken: Identifiable, Equatable {

        // MARK: - Stored properties

        /// The folder of the course already there, and the file system's own
        /// number for it: a course another window puts in its place while
        /// the question is up has the same name and another number.
        let folderName: String
        let folderNumber: UInt64?

        /// What the sheet asks: the title, one sentence, the facts as rows,
        /// and the three buttons.
        let question: FactsQuestion

        // MARK: - Computed properties

        var id: String {
            return folderName
        }
    }

    /// The two answers that bring the course in. The third, Stop, makes
    /// nothing, so no act is ever given it.
    enum Answer: Equatable {
        /// It arrives beside the one already there, as "ICS3U 2".
        case keepBoth
        /// It takes the place of the course in that folder, and of that very
        /// folder when its number is known (`NameIsTaken.folderNumber`).
        case replace(folderName: String, folderNumber: UInt64? = nil)
    }

    /// What a sweep did about one leftover aside folder.
    struct SweepOutcome: Equatable {

        // MARK: - Types

        enum Kind: String, Equatable {
            /// The old course was renamed back to its own folder: the replace
            /// stopped before the new course was in place.
            case putBack
            /// The old copy was removed: the new course was in place and a
            /// backup of the folder is on disk.
            case tidiedAway
            /// The old name is free, but renaming it back failed.
            case couldNotPutBack
        }

        // MARK: - Stored properties

        let kind: Kind
        let folderName: String

        /// The backup the old copy was checked against before it was
        /// removed, by its file name, for `tidiedAway`.
        var backupFileName: String? = nil
    }

    // MARK: - Stored properties

    /// What the hidden folder an old course waits in is called, while its
    /// replacement is renamed in.
    ///
    /// Distinctive for the reason `ReferenceStaging.prefix` is: the sweep
    /// acts on what it matches, and a teacher's own dot-folder must never be
    /// mistaken for one of these. A dot-name, so nothing that looks for a
    /// course sees it: discovery, the backups list, the launchers (which
    /// refuse a dotted name) and Windows (`Workspace.cs` skips any `courses/`
    /// entry beginning with `.`).
    nonisolated static let asidePrefix: String = ".plantoir-replacing-"

    /// The finish of the folders taken out that the latest reading started
    /// (`finishDeletingFoldersTakenOut`), off the main actor, so a caller
    /// that must know it is done awaits its value (the review of u7-8 to
    /// u7-10, A-L1).
    static var finishingFoldersTakenOut: Task<Int, Never>? = nil

    // MARK: - Functions

    /// `.plantoir-replacing-<FOLDER>`.
    nonisolated static func asideName(for folderName: String) -> String {
        return ReferenceReplacer.asidePrefix + folderName
    }

    /// Plans Replace's one step into `step`, off the main actor: what the
    /// backup leaves out held in a zip of its own (`CourseArchiver.holdLeftOut`,
    /// Round 14), then the replacement pair (`JournaledStep.replaceTree`),
    /// which reads and hashes both folders. A plan refused deletes the held
    /// zip it made, as `CourseArchiver.takeOut` does, and hands back nil.
    nonisolated static func planTheReplacement(
        of oldURL: URL,
        heldBy backupURL: URL,
        folderName: String,
        withStagedAt stagingURL: URL,
        workingFolderURL: URL,
        into step: JournaledStep
    ) -> Planned {
        let names: [String] = ReferenceReplacer.namesABackupHolds(atPath: backupURL.path) ?? []
        let inZip: String = ReferenceReplacer.topFolder(of: names) ?? folderName
        let leftOut: CourseArchiver.LeftOutOfTheArchive = CourseArchiver.leftOutOfTheArchive(
            inFolderAt: oldURL, rule: .courseFolder, carriedAddOns: UndoHeldByZip.carriedAddOnsURL
        )
        let heldZip: URL?
        do {
            heldZip = try CourseArchiver.holdLeftOut(leftOut.held, ofFolderAt: oldURL, workingFolderURL: workingFolderURL)
        } catch {
            return Planned(heldZip: nil, problem: error)
        }
        do {
            try step.replaceTree(
                at: oldURL, heldBy: backupURL, inZip: inZip, leftOut: heldZip, addOns: leftOut.addOns,
                withStagedAt: stagingURL
            )
        } catch {
            if let heldZip {
                try? FileManager.default.removeItem(at: heldZip)
            }
            return Planned(heldZip: nil, problem: error)
        }
        return Planned(heldZip: heldZip, problem: nil)
    }

    /// Finishes the delete of every folder a swap took out of `courses/`
    /// and could not delete then (`UndoSwap.removeAFolderTakenOut`: renamed
    /// to its `-gone` name, a file in it would not let go). Such a folder is
    /// wholly a leftover once renamed, whether its step closed or not, so
    /// any reading of the folder may finish it; recovery does the same for
    /// a step in flight. What Replace's trail line promises ("is the next
    /// time this working folder is opened"; the review of u7-7b, L2).
    @discardableResult
    nonisolated static func finishDeletingFoldersTakenOut(inCoursesDirectory coursesDirectoryURL: URL) -> Int {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)) ?? []
        var finished: Int = 0
        for name in names {
            if !name.hasPrefix(".") || !name.hasSuffix("-gone") || !name.contains(UndoSwap.stagedMarker) {
                continue
            }
            let goneURL: URL = coursesDirectoryURL.appendingPathComponent(name)
            ReferenceLock.clearLock(at: goneURL)
            if UndoSwap.removeStaged(goneURL) {
                finished += 1
            }
        }
        return finished
    }

    /// Whether a name in `courses/` is one of these.
    static func isAsideName(_ name: String) -> Bool {
        return name.hasPrefix(ReferenceReplacer.asidePrefix) && name.count > ReferenceReplacer.asidePrefix.count
    }

    /// The course in that folder as its settings say it is NOW, when it is a
    /// reference course directly inside `courses/`; nil otherwise. Read from
    /// disk rather than from a window's list, because the act must never
    /// replace a LIVE course, whatever a window last showed.
    static func courseOnTheShelf(folderName: String, coursesDirectoryURL: URL) -> Course? {
        if folderName.isEmpty || folderName.hasPrefix(".") || folderName.hasPrefix("_") || folderName.contains("/") {
            return nil
        }
        let folderURL: URL = coursesDirectoryURL.appendingPathComponent(folderName)
        guard let configuration = try? CourseConfiguration(
            contentsOf: folderURL.appendingPathComponent("course_config.json")
        ) else {
            return nil
        }
        let course: Course = Course(code: folderName, directoryURL: folderURL, configuration: configuration)
        if !course.isKeptForReference {
            return nil
        }
        return course
    }

    /// The group a reference course sits in, as the shelf names it: a group
    /// the teacher made and put it in, the no-year group under the name the
    /// teacher gave it, or its school year (#572, third piece). The
    /// replacement keeps the old course's folder name, and so its group.
    static func groupLabel(
        for course: Course,
        coursesDirectoryURL: URL,
        on day: CalendarDay = CalendarDay.today()
    ) -> String {
        return ReferenceReplacer.group(of: course, coursesDirectoryURL: coursesDirectoryURL, on: day).label
    }

    /// The same, and whether it is the group with no school year, whatever
    /// the teacher called that one.
    static func group(
        of course: Course,
        coursesDirectoryURL: URL,
        on day: CalendarDay = CalendarDay.today()
    ) -> (label: String, hasNoYear: Bool) {
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(
            inCoursesDirectory: coursesDirectoryURL
        ).arrangement
        let place: ReferenceShelf.Place = ReferenceShelf.place(
            ofFolder: course.code, schoolYear: course.schoolYear(on: day), in: arrangement
        )
        return (label: ReferenceShelf.title(of: place, in: arrangement), hasNoYear: place == .noYear)
    }

    /// The name of the group the course in that folder sits in, as the shelf
    /// names it, or nil when it is not on the shelf.
    static func groupLabel(ofFolder folderName: String, coursesDirectoryURL: URL) -> String? {
        guard let course = ReferenceReplacer.courseOnTheShelf(
            folderName: folderName, coursesDirectoryURL: coursesDirectoryURL
        ) else {
            return nil
        }
        return ReferenceReplacer.groupLabel(for: course, coursesDirectoryURL: coursesDirectoryURL)
    }

    /// The file system's own number for a folder, or nil when it is not there.
    static func folderNumber(of folderURL: URL) -> UInt64? {
        let attributes: [FileAttributeKey: Any]? = try? FileManager.default.attributesOfItem(atPath: folderURL.path)
        return (attributes?[.systemFileNumber] as? NSNumber)?.uint64Value
    }

    /// Whether the course the teacher answered Replace about is still the one
    /// in the way (`replacing.twoAtOnce`): not gone, renamed, moved to another
    /// group, or replaced by another window since. When it is not, nothing is
    /// made, and the sentence is `notTheCourseInTheWay`.
    static func isStillInTheWay(
        folderName: String,
        folderNumber: UInt64?,
        inTheWayNow: String?,
        coursesDirectoryURL: URL
    ) -> Bool {
        if inTheWayNow != folderName {
            return false
        }
        guard let folderNumber else {
            return true
        }
        let folderURL: URL = coursesDirectoryURL.appendingPathComponent(folderName)
        return ReferenceReplacer.folderNumber(of: folderURL) == folderNumber
    }

    /// Why a window that was answered Replace cannot go ahead, or nil, asked
    /// BEFORE anything is made so the teacher is still in that window.
    /// `course` is the code being brought in, which is the one the course in
    /// the way is shown under.
    static func refusal(
        toReplace folderName: String,
        course: String,
        folderNumber: UInt64?,
        inTheWayNow: ReferenceCourseRule.TakenName?,
        coursesDirectoryURL: URL,
        world: World
    ) -> String? {
        if !ReferenceReplacer.isStillInTheWay(
            folderName: folderName, folderNumber: folderNumber,
            inTheWayNow: inTheWayNow?.folderName, coursesDirectoryURL: coursesDirectoryURL
        ) {
            return ReferenceReplaceWording.notTheCourseInTheWay(course: course)
        }
        return ReferenceReplacer.refusal(
            toReplace: folderName, coursesDirectoryURL: coursesDirectoryURL, world: world
        )?.localizedDescription
    }

    /// Why that course cannot be replaced right now, or nil: asked when
    /// Replace is chosen, before the new course is made, so a teacher is not
    /// kept waiting for a course that would then be refused. The act asks it
    /// all again.
    static func refusal(
        toReplace folderName: String,
        coursesDirectoryURL: URL,
        world: World = World()
    ) -> Problem? {
        guard let old = ReferenceReplacer.courseOnTheShelf(
            folderName: folderName, coursesDirectoryURL: coursesDirectoryURL
        ) else {
            return .notOnTheShelf(course: folderName)
        }
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        if CourseActivity.courseIsRenamingAFolder(folderPath: workingFolderPath, courseCode: folderName) {
            return .folderBeingRenamed(course: old.displayCode)
        }
        if world.isBusy(workingFolderPath, folderName, true) {
            return .busy(course: old.displayCode)
        }
        if world.obsidianHoldsIt(old.directoryURL.path) {
            return .openInObsidian(course: old.displayCode)
        }
        return nil
    }

    /// The question about a course already on the shelf whose name a course
    /// being brought in would take: what it holds, when it was kept, what its
    /// backup would be called in Backups, and the name Keep Both would give.
    ///
    /// Asked whatever the course there is doing: only Replace is refused while
    /// it is previewing or open in Obsidian (`refusal`), once it is chosen.
    /// The walk that counts the pages runs off the main actor.
    ///
    /// Nil when that course is no longer on the shelf: nothing is in the way,
    /// so there is nothing to ask.
    static func question(
        about taken: ReferenceCourseRule.TakenName,
        coursesDirectoryURL: URL
    ) async -> NameIsTaken? {
        let folderName: String = taken.folderName
        guard let old = ReferenceReplacer.courseOnTheShelf(
            folderName: folderName, coursesDirectoryURL: coursesDirectoryURL
        ) else {
            return nil
        }
        let folderNumber: UInt64? = ReferenceReplacer.folderNumber(of: old.directoryURL)
        let course: String = old.displayCode
        let group: (label: String, hasNoYear: Bool) = ReferenceReplacer.group(
            of: old, coursesDirectoryURL: coursesDirectoryURL
        )
        let counted: (files: Int, pages: Int, bytes: Int64) = await ReferenceReplacer.counting(
            courseDirectoryPath: old.directoryURL.path
        )

        var date: String?
        let created: Date? = try? old.directoryURL.resourceValues(forKeys: [.creationDateKey]).creationDate
        if let created {
            let formatter: DateFormatter = DateFormatter()
            formatter.dateStyle = .long
            formatter.timeStyle = .none
            date = formatter.string(from: created)
        }
        let question: FactsQuestion = FactsQuestion(
            title: group.hasNoYear
                ? ReferenceReplaceWording.titleInNoYear(course: course, group: group.label)
                : ReferenceReplaceWording.title(course: course, group: group.label),
            message: ReferenceReplaceWording.message,
            rows: ReferenceReplaceWording.rows(
                sections: ReferenceReplaceWording.sections(old.sectionNumbers.count),
                pages: ReferenceReplaceWording.pages(counted.pages),
                date: date,
                folder: folderName,
                keepBothAdds: taken.keepBothAdds
            ),
            action: ReferenceReplaceWording.confirmButton,
            cancel: ReferenceReplaceWording.stopButton,
            otherAction: ReferenceReplaceWording.keepBothButton,
            otherActionLeads: true
        )
        return NameIsTaken(folderName: folderName, folderNumber: folderNumber, question: question)
    }

    /// How many files and pages the course holds, and how large it is, by
    /// the same walk the backup check makes, leaving out what it leaves out.
    @concurrent
    nonisolated static func counting(courseDirectoryPath: String) async -> (files: Int, pages: Int, bytes: Int64) {
        let check: BackupCheck = ReferenceReplacer.compare(
            zipNames: nil, courseDirectoryURL: URL(fileURLWithPath: courseDirectoryPath), mayBeMissing: []
        )
        if case .holdsTheCourse(let files, let pages, let bytes) = check {
            return (files: files, pages: pages, bytes: bytes)
        }
        return (files: 0, pages: 0, bytes: 0)
    }

    /// Replaces the reference course `asked.folderName` with the course made
    /// in `stagingURL`, in the order this type's comment gives.
    ///
    /// The staged course is the act's from here on: on every failure it is
    /// removed, and the old course is where it was (or, for
    /// `couldNotPutBackYet`, in the aside folder the next reading puts back).
    /// The caller still owns the claim and gives it back afterwards.
    ///
    /// Writes ONE line for how it ended: `referenceCourseReplaced` or
    /// `referenceCourseCouldNotBeReplaced`.
    static func replace(
        _ asked: Asked,
        withStagedAt stagingURL: URL,
        coursesDirectoryURL: URL,
        world: World = World()
    ) async throws -> Replaced {
        let fileManager: FileManager = FileManager.default
        let folderName: String = asked.folderName
        let workingFolderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        let oldURL: URL = coursesDirectoryURL.appendingPathComponent(folderName)
        let asideURL: URL = coursesDirectoryURL.appendingPathComponent(ReferenceReplacer.asideName(for: folderName))

        // 1. Only a reference course, only one nobody is using.
        guard let old = ReferenceReplacer.courseOnTheShelf(
            folderName: folderName, coursesDirectoryURL: coursesDirectoryURL
        ) else {
            throw ReferenceReplacer.givingUp(
                .notOnTheShelf(course: folderName), asked: asked, group: nil,
                stagingURL: stagingURL, world: world
            )
        }
        let course: String = old.displayCode
        let group: String = ReferenceReplacer.groupLabel(for: old, coursesDirectoryURL: coursesDirectoryURL)
        if CourseActivity.courseIsRenamingAFolder(folderPath: workingFolderPath, courseCode: folderName) {
            throw ReferenceReplacer.givingUp(
                .folderBeingRenamed(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }
        if world.isBusy(workingFolderPath, folderName, true) {
            throw ReferenceReplacer.givingUp(
                .busy(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }
        if world.obsidianHoldsIt(oldURL.path) {
            throw ReferenceReplacer.givingUp(
                .openInObsidian(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }
        // An aside folder of that name already there is an earlier replace
        // the sweep has not settled. Never written over: it may be the only
        // copy of a course outside a backup.
        if fileManager.fileExists(atPath: asideURL.path) {
            throw ReferenceReplacer.givingUp(
                .couldNotReplace(course: course), asked: asked, group: group, stagingURL: stagingURL,
                world: world, detail: "an earlier replace of it has not been settled yet"
            )
        }

        // The course counts as being copied for the whole act, so nothing
        // else in this app (a removal, a restore, another backup, a preview)
        // starts on it until the swap is over.
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: folderName, displayCode: course)
        defer {
            CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: folderName)
        }

        // 2. The backup.
        let backupURL: URL
        do {
            backupURL = try await world.backUp(old, coursesDirectoryURL, .beforeAnAction)
        } catch {
            // The copy is a small backup (785b-5b): its writer has already
            // put why on the trail ("backup could not be saved"), so this
            // line only points there; the error's code is a case number of
            // `SharedMediaStore.Problem`, which says nothing to support.
            throw ReferenceReplacer.givingUp(
                .couldNotBackUp(course: course, diskIsFull: FullDisk.isTheReason(for: error)), asked: asked, group: group, stagingURL: stagingURL,
                world: world, detail: "the backup could not be written (the backup could not be saved line says why)"
            )
        }

        // 3. The backup, checked. One that does not hold the course is
        // KEPT, and said: it is most of the course, and removing it would be
        // a delete on a failure path. The teacher reads where it is.
        let check: BackupCheck = await world.checkTheBackUp(backupURL, oldURL)
        guard case .holdsTheCourse(let files, let pages, _) = check else {
            throw ReferenceReplacer.givingUp(
                .backupIsIncomplete(course: course, folder: folderName), asked: asked, group: group,
                stagingURL: stagingURL, world: world,
                detail: ReferenceReplacer.describe(check, backupFileName: backupURL.lastPathComponent)
            )
        }

        // 4. Asked again: the backup can take a minute, and a preview, an
        // Obsidian window or a hand edit of the settings could have arrived
        // in it.
        if ReferenceReplacer.courseOnTheShelf(folderName: folderName, coursesDirectoryURL: coursesDirectoryURL) == nil {
            throw ReferenceReplacer.givingUp(
                .notOnTheShelf(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }
        if world.isBusy(workingFolderPath, folderName, false) {
            throw ReferenceReplacer.givingUp(
                .busy(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }
        if world.obsidianHoldsIt(oldURL.path) {
            throw ReferenceReplacer.givingUp(
                .openInObsidian(course: course), asked: asked, group: group, stagingURL: stagingURL, world: world
            )
        }

        // 5 to 7, as ONE Undo step (#899 u7-7b): one replacement pair at
        // the old course's place (`undoJournal.opKinds.wholeOps`' second
        // exception), the old course taken out held by the backup just
        // checked, with what that backup leaves out (Round 14), and the new
        // course taken in from its staged folder, locked whole. The swap
        // takes the old course out under a staged name, renames the new one
        // in, and only then deletes the old one, locks lifted there; a
        // failure before the take-in puts the old one back, and recovery
        // settles a stop part way by the staged names. Undo puts the old
        // course back from the backup, which stays in Backups.
        let backupFileName: String = backupURL.lastPathComponent
        let step: JournaledStep = JournaledStep(
            courseCode: folderName, courseDirectory: oldURL, section: nil,
            maker: UndoStepMaker(madeBy: asked.madeBy, action: ReferenceReplacer.replaceAction), holds: "course"
        )
        var heldZip: URL? = nil
        do {
            // The zip of what the backup leaves out, and both folders'
            // listings (a hash of every file), off the main actor as Remove
            // Course reads them; the course counts as being copied for the
            // whole act (above), so Quit waits for it (#351).
            let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
            let planned: ReferenceReplacer.Planned = await Task.detached(priority: .userInitiated) {
                return ReferenceReplacer.planTheReplacement(
                    of: oldURL, heldBy: backupURL, folderName: folderName, withStagedAt: stagingURL,
                    workingFolderURL: workingFolderURL, into: step
                )
            }.value
            heldZip = planned.heldZip
            if let problem = planned.problem {
                throw problem
            }
            try await world.swap(step)
        } catch JournaledStepError.stoppedByATest {
            // A test stood in for a process that died here: a dead process
            // tidies nothing and writes no line, so the staged course and
            // the held zip stay for recovery and the next reading (the
            // review of u7-7b, L3), as `letGoOfLeftOut` keeps the zip.
            throw JournaledStepError.stoppedByATest
        } catch {
            CourseArchiver.letGoOfLeftOut(heldZip, after: error)
            if case JournaledStepError.leftPartWay = error {
                throw ReferenceReplacer.givingUp(
                    .couldNotPutBackYet(course: course), asked: asked, group: group, stagingURL: stagingURL,
                    world: world, detail: error.localizedDescription
                )
            }
            // Refused because the list was held by another change (u7-22):
            // the replace's own sentence, its line saying the list was held,
            // never naming another change.
            // Round 23 number 3 (#899 u7-24): the ruled sentence, told by type,
            // naming the course as the sidebar shows it, as the flow's other
            // refusals do.
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                throw ReferenceReplacer.givingUp(
                    .anotherChangeIsUnderWay(course: course, listIsBusy: RefusedForAnotherChange.listIsBusy(error)),
                    asked: asked, group: group, stagingURL: stagingURL, world: world, detail: "the Undo list was held"
                )
            }
            let detail: String = error.localizedDescription
            let diskIsFull: Bool = ReferenceReplacer.theDiskFilled(error, making: step)
            var problem: Problem = .couldNotReplace(course: course, diskIsFull: diskIsFull)
            if case JournaledStepError.refused(.fileIsInUse, _) = error {
                problem = ReferenceReplacer.whyWhenInUse(course: course, open: await world.openFiles(oldURL))
            }
            throw ReferenceReplacer.givingUp(
                problem, asked: asked, group: group, stagingURL: stagingURL,
                world: world, detail: detail
            )
        }
        // The old course's folder is gone once nothing of this place is
        // left beside it under the swap's staged names.
        var asideIsGone: Bool = true
        let beside: [String] = (try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)) ?? []
        for name in beside where name.hasPrefix("." + folderName + UndoSwap.stagedMarker) {
            asideIsGone = false
        }
        BuildOutputLocation.discardBuiltSites(
            forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(),
            courseCode: folderName
        )

        let replaced: Replaced = Replaced(
            folderName: folderName,
            displayCode: course,
            group: group,
            backupFileName: backupFileName
        )
        ActivityTrail.note(
            .referenceCourseReplaced,
            ReferenceReplacer.trailLine(
                for: replaced,
                source: asked.source,
                sections: old.sectionNumbers.count,
                files: files,
                pages: pages,
                oldCopyIsGone: asideIsGone
            )
        )
        return replaced
    }

    /// What is said when the swap was refused as in use (`openFile`): a file
    /// of the old course another program has open, by its own name; "a file
    /// in it" when only a hidden one is open; and `couldNotReplace` when none is found, since the same refusal is
    /// given for causes that are not an open file.
    static func whyWhenInUse(course: String, open: [String]) -> Problem {
        if open.isEmpty {
            return .couldNotReplace(course: course)
        }
        for path in open.sorted() {
            if !ReferenceReplacer.isHidden(path) {
                return .fileIsOpen(course: course, file: (path as NSString).lastPathComponent)
            }
        }
        return .fileIsOpen(course: course, file: nil)
    }

    /// A name, or a folder on the way to it, that begins with a full stop,
    /// and the "~$" file Word keeps beside an open document.
    static func isHidden(_ path: String) -> Bool {
        for part in path.components(separatedBy: "/") {
            if part.hasPrefix(".") || part.hasPrefix("~$") {
                return true
            }
        }
        return false
    }

    /// What the trail says for an error a teacher reads: the same sentence,
    /// but never an open file's name, which can be its title.
    static func sentenceForTheTrail(_ error: Error) -> String {
        if case Problem.fileIsOpen(let course, _) = error {
            return ReferenceReplaceWording.aFileIsOpen(course: course)
        }
        return error.localizedDescription
    }

    /// The line for a course that was replaced.
    static func trailLine(
        for replaced: Replaced,
        source: String,
        sections: Int,
        files: Int,
        pages: Int,
        oldCopyIsGone: Bool
    ) -> String {
        var line: String = "replaced \(replaced.folderName) on the reference shelf "
            + "(\(replaced.displayCode), \(replaced.group)) with \(source) — the old one held "
            + "\(ReferenceReplaceWording.sections(sections)), \(files) files and "
            + "\(ReferenceReplaceWording.pages(pages)), "
            + "and is in the backup \(replaced.backupFileName)"
        if !oldCopyIsGone {
            line += "; its own folder could not be tidied away yet, and is the next time this working folder is opened"
        }
        return line
    }

    /// The line for a course that was not replaced, and why.
    static func failureTrailLine(
        folderName: String,
        course: String,
        group: String?,
        source: String,
        sentence: String,
        detail: String?
    ) -> String {
        var line: String = "could not replace \(folderName) on the reference shelf"
        if let group {
            line += " (\(course), \(group))"
        }
        line += " with \(source) — \(sentence)"
        if let detail, !detail.isEmpty {
            line += " (\(detail))"
        }
        return line
    }

    /// Whether Obsidian holds the course: the open-state rule #742 settled
    /// (`ObsidianFigureAddOnsOffer.courseIsOpen`, `openStateCases`: open, or
    /// cannot tell), or an open vault INSIDE the course, which the swap
    /// would strand just the same (`FolderActions.openVaultWouldBeStranded`).
    /// A vault that CONTAINS the course is not affected: its own root does
    /// not move, and Obsidian follows a rename inside a vault.
    static func obsidianHoldsIt(coursePath: String, obsidianRunning: Bool, registryData: Data?) -> Bool {
        if ObsidianFigureAddOnsOffer.courseIsOpen(
            coursePath: coursePath, obsidianRunning: obsidianRunning, registryData: registryData
        ) {
            return true
        }
        let openVaults: [String] = ObsidianFigureAddOnsOffer.vaultsOpen(
            obsidianRunning: obsidianRunning, registryData: registryData
        )
        return FolderActions.openVaultWouldBeStranded(byMoving: coursePath, openVaultPaths: openVaults)
    }

    /// Whether the course is busy, as `World.isBusy` asks it.
    static func courseIsBusy(workingFolderPath: String, folderName: String, countingCopies: Bool) -> Bool {
        if countingCopies && CourseActivity.courseIsBusy(folderPath: workingFolderPath, courseCode: folderName) {
            return true
        }
        for lease in PreviewLeases.active {
            if lease.courseCode == folderName && FolderIdentity.isSameFolder(lease.folderPath, workingFolderPath) {
                return true
            }
        }
        if CourseActivity.coursePublishIsRunning(folderPath: workingFolderPath, courseCode: folderName) {
            return true
        }
        // A Copy a Page pass reading from it (implementation review L3).
        let courseURL: URL = URL(fileURLWithPath: workingFolderPath)
            .appendingPathComponent("courses").appendingPathComponent(folderName)
        if PageCopySourceReads.isReading(courseURL) {
            return true
        }
        return CourseActivity.isRevisedElsewhere(folderPath: workingFolderPath, courseCode: folderName)
    }

    // MARK: - Checking a backup

    /// The real check: what may be missing is read here, on the main actor
    /// (Plantoir's own add-on folders, by their marker), and the listing and
    /// the walk run off it.
    static func checkTheBackUp(_ backupURL: URL, against courseURL: URL) async -> BackupCheck {
        var mayBeMissing: [String] = []
        let pluginsURL: URL = courseURL
            .appendingPathComponent(ObsidianAddOns.settingsFolderName)
            .appendingPathComponent("plugins")
        for name in ObsidianFigureAddOns.plantoirAddOnFolders(inPluginsAt: pluginsURL) {
            mayBeMissing.append(ObsidianAddOns.settingsFolderName + "/plugins/" + name)
        }
        return await ReferenceReplacer.checking(
            backupPath: backupURL.path, courseDirectoryPath: courseURL.path, mayBeMissing: mayBeMissing
        )
    }

    /// The names every zip of a course leaves out that the check accepts
    /// missing, wherever they sit: the link to the built website, which is
    /// rebuilt from the pages, and Finder's own `.DS_Store`. Nothing else in
    /// `CourseArchiver.excludedFromArchives` is accepted, because those names
    /// (`build`, `out`, `dist`…) can be a teacher's own folders in a course
    /// an older Plantoir or Windows made.
    nonisolated static let mayAlwaysBeMissing: [String] = [".DS_Store"]

    /// The one name accepted missing only at the TOP of the course: the link
    /// to the built website lives there and nowhere else, and a teacher's
    /// own `section1/.merged_output/` deeper down is a folder of theirs
    /// (implementation review L7).
    nonisolated static let mayBeMissingAtTheTop: [String] = [".merged_output"]

    /// The listing and the walk, off the main actor (`@concurrent`, for the
    /// reason `CourseArchiver.zipping` gives).
    @concurrent
    nonisolated static func checking(
        backupPath: String,
        courseDirectoryPath: String,
        mayBeMissing: [String]
    ) async -> BackupCheck {
        guard let listing = ReferenceReplacer.namesABackupHolds(atPath: backupPath) else {
            return .couldNotBeRead
        }
        return ReferenceReplacer.compare(
            zipNames: listing,
            courseDirectoryURL: URL(fileURLWithPath: courseDirectoryPath),
            mayBeMissing: mayBeMissing
        )
    }

    /// The names a backup holds, as `compare` reads them, or nil when it
    /// could not be read: the zip's own names and, for a small backup, each
    /// picture its list names that the store of the working folder it sits
    /// in holds, checked against its checksum, named as the zip would name
    /// it (its own top folder, then the list's path). A small backup holds
    /// the old course only when the store holds every picture (#785 plan
    /// review, amendment 2; 785b-6d). The one reader of `zipListing`, so
    /// the replace's check and the settle read a backup the same way.
    nonisolated static func namesABackupHolds(atPath zipPath: String) -> [String]? {
        guard var names = ReferenceReplacer.zipListing(atPath: zipPath) else {
            return nil
        }
        if !names.contains(SharedMediaList.nameInsideTheZip) {
            return names
        }
        let zipURL: URL = URL(fileURLWithPath: zipPath)
        guard let list = try? SharedMediaStore.list(insideZipAt: zipURL) else {
            return nil
        }
        guard let topFolder = ReferenceReplacer.topFolder(of: names) else {
            return names
        }
        var notHeld: Set<String> = []
        for path in SharedMediaStore.forBackup(at: zipURL).pathsNotHeld(by: list) {
            notHeld.insert(path)
        }
        for file in list.media {
            if !notHeld.contains(file.path) {
                names.append(topFolder + "/" + file.path)
            }
        }
        return names
    }

    /// The folder a zip's names begin with: what comes before the first `/`
    /// of the first name that has one, or nil when no name has one.
    nonisolated static func topFolder(of names: [String]) -> String? {
        for name in names {
            if let slash = name.firstIndex(of: "/") {
                return String(name[..<slash])
            }
        }
        return nil
    }

    /// Every name in a zip, or nil when it could not be listed.
    ///
    /// **Two tools, because neither is enough alone** (implementation review
    /// H1, measured). `zipinfo -1` reads the central directory, so it refuses
    /// a truncated zip; but macOS's ZipInfo 3.00 prints every byte outside
    /// ASCII as `?` under every locale, so `Thème.md` came back as
    /// `The??me.md` and every course with an accent, a curly apostrophe or an
    /// en dash in a page's name was refused. `tar -tf` (bsdtar) under a UTF-8
    /// locale spells the names as stored, but it streams the local headers
    /// and listed a zip cut to 300 bytes as if it were whole. So: `zipinfo`
    /// must exit 0, the names are `tar`'s, and the two counts must agree.
    nonisolated static func zipListing(atPath zipPath: String) -> [String]? {
        guard let central = ReferenceReplacer.listing(
            "/usr/bin/zipinfo", ["-1", zipPath], environment: nil
        ) else {
            return nil
        }
        guard let names = ReferenceReplacer.listing(
            "/usr/bin/tar", ["-tf", zipPath], environment: ["LC_ALL": "en_US.UTF-8"]
        ) else {
            return nil
        }
        if names.count != central.count {
            return nil
        }
        return names
    }

    /// One tool's listing, a line per name, or nil when it did not exit 0.
    nonisolated static func listing(
        _ executable: String,
        _ arguments: [String],
        environment: [String: String]?
    ) -> [String]? {
        let lister: Process = Process()
        lister.executableURL = URL(fileURLWithPath: executable)
        lister.arguments = arguments
        if let environment {
            lister.environment = environment
        }
        let output: Pipe = Pipe()
        lister.standardOutput = output
        lister.standardError = Pipe()
        do {
            try lister.run()
        } catch {
            return nil
        }
        // Read before waiting: a listing of thousands of names is larger
        // than a pipe holds, and a writer blocked on a full pipe never exits.
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        lister.waitUntilExit()
        if lister.terminationStatus != 0 {
            return nil
        }
        let text: String = String(decoding: data, as: UTF8.self)
        var names: [String] = []
        for line in text.components(separatedBy: "\n") {
            var name: String = line
            if name.hasSuffix("\r") {
                name.removeLast()
            }
            if !name.isEmpty {
                names.append(name)
            }
        }
        return names
    }

    /// Whether `zipNames` holds every file under the course folder, by its
    /// path from the folder `courses/` (the shape a backup's names have:
    /// `ICS3U-2025/section1/index.md`).
    ///
    /// Names are compared in one Unicode form, because a disk and a zip can
    /// spell `Thème` two ways that are the same name.
    ///
    /// `zipNames` nil counts the course without comparing it with anything,
    /// for the warning's numbers.
    ///
    /// `inTheZipAs` is the folder name the zip's entries begin with, when it
    /// is not the course folder's own: the sweep checks an aside folder
    /// against a backup made under the course's real name.
    nonisolated static func compare(
        zipNames: [String]?,
        courseDirectoryURL: URL,
        mayBeMissing: [String],
        inTheZipAs zipFolderName: String? = nil
    ) -> BackupCheck {
        var inTheZip: Set<String> = []
        for name in zipNames ?? [] {
            var bare: String = name
            while bare.hasSuffix("/") {
                bare.removeLast()
            }
            inTheZip.insert(bare.precomposedStringWithCanonicalMapping)
        }

        let fileManager: FileManager = FileManager.default
        let folderName: String = zipFolderName ?? courseDirectoryURL.lastPathComponent
        // Asked of the folder's resolved path, because the walk hands back
        // `/private/var/…` for a folder named `/var/…`, and a count of path
        // components taken from one spelling is wrong for the other.
        let basePath: String = courseDirectoryURL.resolvingSymlinksInPath().path
        var couldNotRead: Bool = false
        let keys: [URLResourceKey] = [.isDirectoryKey, .isSymbolicLinkKey, .fileSizeKey]
        guard let walker = fileManager.enumerator(
            at: courseDirectoryURL,
            includingPropertiesForKeys: keys,
            options: [],
            errorHandler: { _, _ in
                couldNotRead = true
                return true
            }
        ) else {
            return .couldNotBeRead
        }

        var files: Int = 0
        var pages: Int = 0
        var bytes: Int64 = 0
        var missing: Int = 0
        for case let entryURL as URL in walker {
            // The entry's own name is never resolved: a link stays a link.
            let parentPath: String = entryURL.deletingLastPathComponent().resolvingSymlinksInPath().path
            var relative: String = entryURL.lastPathComponent
            if parentPath != basePath {
                guard parentPath.hasPrefix(basePath + "/") else {
                    couldNotRead = true
                    continue
                }
                relative = String(parentPath.dropFirst(basePath.count + 1)) + "/" + relative
            }
            let values: URLResourceValues? = try? entryURL.resourceValues(forKeys: Set(keys))
            let isLink: Bool = values?.isSymbolicLink ?? false
            let isFolder: Bool = (values?.isDirectory ?? false) && !isLink

            if ReferenceReplacer.mayAlwaysBeMissing.contains(entryURL.lastPathComponent)
                || ReferenceReplacer.mayBeMissingAtTheTop.contains(relative)
                || ReferenceReplacer.isUnder(relative, anyOf: mayBeMissing) {
                if isFolder {
                    walker.skipDescendants()
                }
                continue
            }
            if isFolder {
                continue
            }
            files += 1
            if entryURL.pathExtension.lowercased() == "md" {
                pages += 1
            }
            bytes += Int64(values?.fileSize ?? 0)
            if zipNames == nil {
                continue
            }
            let zipName: String = (folderName + "/" + relative).precomposedStringWithCanonicalMapping
            if !inTheZip.contains(zipName) {
                missing += 1
            }
        }
        if couldNotRead {
            return .couldNotBeRead
        }
        if missing > 0 {
            return .isMissing(count: missing)
        }
        return .holdsTheCourse(files: files, pages: pages, bytes: bytes)
    }

    // MARK: - Settling a replace that did not finish

    /// Settles the aside folders a replace left behind because the app
    /// quit, crashed or lost power part way (plan review M1), and says what
    /// it did about each. Called when a working folder is read, BEFORE the
    /// courses are listed, so a course put back is in the list that reading
    /// makes.
    ///
    /// * Somebody is still replacing it (this app's claim on the folder, or
    ///   a live lease from another copy of Plantoir): left alone.
    /// * The old folder name is FREE: the replace stopped before the new
    ///   course was in, so the old course is renamed back. Never removed.
    /// * The old name holds a course AND a backup in `_backups/<OLD>/` is
    ///   OPENED and found to hold every file of the old copy (the same check
    ///   the replace made; implementation review L1): the aside folder is
    ///   removed, unlocked first. A file merely NAMED like a backup is not
    ///   trusted.
    /// * Otherwise (no backup, or none that holds it): left alone, hidden,
    ///   rather than removed with no copy anywhere.
    ///
    /// The check runs `zipinfo` and `tar` here, on the main actor, for each
    /// leftover only. A folder holds one only after a crash part way through
    /// a replace, so an ordinary reading of a folder runs neither.
    @discardableResult
    static func sweepLeftovers(inCoursesDirectory coursesDirectoryURL: URL) -> [SweepOutcome] {
        let fileManager: FileManager = FileManager.default
        // Off the main actor, as the swap's own delete runs: a folder whose
        // files will not let go, or a large one a detached delete is part
        // way through, never stalls the window (the review of u7-8 to
        // u7-10, A-L1). Nothing below reads a `-gone` name.
        ReferenceReplacer.finishingFoldersTakenOut = Task.detached {
            return ReferenceReplacer.finishDeletingFoldersTakenOut(inCoursesDirectory: coursesDirectoryURL)
        }
        guard let children = try? fileManager.contentsOfDirectory(
            at: coursesDirectoryURL, includingPropertiesForKeys: nil, options: []
        ) else {
            return []
        }

        var outcomes: [SweepOutcome] = []
        for child in children {
            let name: String = child.lastPathComponent
            guard ReferenceReplacer.isAsideName(name) else {
                continue
            }
            let folderName: String = String(name.dropFirst(ReferenceReplacer.asidePrefix.count))
            let key: String = ReferenceStaging.claimKey(for: folderName, inCoursesDirectory: coursesDirectoryURL)
            if ReferenceStaging.claimedStagingKeys.contains(key) {
                continue
            }
            if ReferenceStaging.someoneIsWorkingOn(
                ReferenceStaging.stagingName(for: folderName), inCoursesDirectory: coursesDirectoryURL
            ) {
                continue
            }

            let courseURL: URL = coursesDirectoryURL.appendingPathComponent(folderName)
            if !fileManager.fileExists(atPath: courseURL.path) {
                do {
                    try fileManager.moveItem(at: child, to: courseURL)
                    outcomes.append(SweepOutcome(kind: .putBack, folderName: folderName))
                } catch {
                    outcomes.append(SweepOutcome(kind: .couldNotPutBack, folderName: folderName))
                }
                continue
            }
            guard let backupFileName = ReferenceReplacer.backupThatHolds(
                child, folderName: folderName, coursesDirectoryURL: coursesDirectoryURL
            ) else {
                continue
            }
            if ReferenceStaging.remove(at: child) {
                outcomes.append(SweepOutcome(kind: .tidiedAway, folderName: folderName, backupFileName: backupFileName))
            }
        }
        return outcomes
    }

    /// The trail line for one leftover settled.
    static func trailLine(for outcome: SweepOutcome) -> String {
        switch outcome.kind {
        case .putBack:
            return "put \(outcome.folderName) back on the reference shelf — a replace of it did not finish"
        case .tidiedAway:
            return "tidied away the old copy of \(outcome.folderName) left by a replace — "
                 + "the backup \(outcome.backupFileName ?? "?") was opened and holds it"
        case .couldNotPutBack:
            return "could not put \(outcome.folderName) back on the reference shelf after a replace that "
                 + "did not finish — it is tried again the next time this working folder is opened"
        }
    }

    // MARK: - Private helpers

    /// Whether the swap stopped because the disk filled: at the act itself,
    /// or at the list, which answers only that it could not record the step
    /// and tells the step why.
    private static func theDiskFilled(_ error: Error, making step: JournaledStep) -> Bool {
        if case JournaledStepError.couldNotRecordTheStep = error {
            return step.theListHadNoRoom
        }
        return FullDisk.isTheReason(for: error)
    }

    /// Removes the staged course, writes the failure line, and hands back
    /// the problem to throw.
    private static func givingUp(
        _ problem: Problem,
        asked: Asked,
        group: String?,
        stagingURL: URL,
        world: World,
        detail: String? = nil
    ) -> Problem {
        _ = world.removeTree(stagingURL)
        var course: String = asked.folderName
        switch problem {
        case .notOnTheShelf(let named), .busy(let named), .folderBeingRenamed(let named), .openInObsidian(let named),
             .couldNotBackUp(let named, _), .couldNotReplace(let named, _), .couldNotPutBackYet(let named):
            course = named
        case .anotherChangeIsUnderWay(let named, _):
            course = named
        case .backupIsIncomplete(let named, _), .fileIsOpen(let named, _):
            course = named
        }
        ActivityTrail.note(
            .referenceCourseCouldNotBeReplaced,
            ReferenceReplacer.failureTrailLine(
                folderName: asked.folderName,
                course: course,
                group: group,
                source: asked.source,
                sentence: ReferenceReplacer.sentenceForTheTrail(problem),
                detail: detail
            )
        )
        return problem
    }

    /// What a check that failed found, for the trail.
    private static func describe(_ check: BackupCheck, backupFileName: String) -> String {
        switch check {
        case .holdsTheCourse:
            return ""
        case .isMissing(let count):
            let files: String = count == 1 ? "1 file" : "\(count) files"
            return "the backup \(backupFileName) is kept, and does not hold \(files) of the course"
        case .couldNotBeRead:
            return "the backup \(backupFileName) could not be checked"
        }
    }

    /// Whether `relative` is one of `paths` or inside one.
    nonisolated private static func isUnder(_ relative: String, anyOf paths: [String]) -> Bool {
        for path in paths {
            if relative == path || relative.hasPrefix(path + "/") {
                return true
            }
        }
        return false
    }

    /// The newest backup in `courses/_backups/<FOLDER>/` that holds every
    /// file of `asideURL`, by its file name, or nil when none does.
    private static func backupThatHolds(_ asideURL: URL, folderName: String, coursesDirectoryURL: URL) -> String? {
        let folderURL: URL = coursesDirectoryURL
            .appendingPathComponent("_backups").appendingPathComponent(folderName)
        guard let contents = try? FileManager.default.contentsOfDirectory(
            at: folderURL, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        ) else {
            return nil
        }
        var backups: [BackupItem] = []
        for fileURL in contents {
            if let backup = BackupItem.from(fileURL: fileURL, courseCode: folderName) {
                backups.append(backup)
            }
        }
        backups.sort { first, second in
            return first.backedUpAt > second.backedUpAt
        }
        var mayBeMissing: [String] = []
        let pluginsURL: URL = asideURL
            .appendingPathComponent(ObsidianAddOns.settingsFolderName)
            .appendingPathComponent("plugins")
        for name in ObsidianFigureAddOns.plantoirAddOnFolders(inPluginsAt: pluginsURL) {
            mayBeMissing.append(ObsidianAddOns.settingsFolderName + "/plugins/" + name)
        }
        for backup in backups {
            guard let names = ReferenceReplacer.namesABackupHolds(atPath: backup.fileURL.path) else {
                continue
            }
            let check: BackupCheck = ReferenceReplacer.compare(
                zipNames: names, courseDirectoryURL: asideURL, mayBeMissing: mayBeMissing, inTheZipAs: folderName
            )
            if case .holdsTheCourse = check {
                return backup.fileURL.lastPathComponent
            }
        }
        return nil
    }
}

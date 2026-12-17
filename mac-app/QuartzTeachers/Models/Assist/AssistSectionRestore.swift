import Foundation

/// Putting ONE section back to how it was when a conversation started.
///
/// The assistant saves a copy of the whole course before the first change of a
/// conversation — see `AssistToolRunner.conversationBackupURL`. That copy is
/// whole because a zip of a folder is whole; it is not a licence to put the
/// whole thing back. A teacher can be marking Section 2 in Obsidian while they
/// chat about Section 1, and a whole-course restore would silently undo an
/// evening's marking to fix a publishing mistake. So this puts back only what a
/// conversation about ONE section could have changed. It acts at once, with
/// no question first, as ONE Undo step: Edit ▸ Undo takes it back (#899 M6,
/// Round 27 number 1).
enum AssistSectionRestore {

    // MARK: - Types

    /// Why a restore could not go ahead, in words a teacher can act on.
    enum Problem: LocalizedError {
        case nothingToRestore
        case noWorkingFolder
        case unreadableBackup(String)
        /// A Rename folder of the course is under way in some window (#909,
        /// the review after the merge of `dev`, HIGH 1): the rename's own
        /// sentence, `undo.wording.renameFolderUnderWay`.
        case folderRenameUnderWay(String)
        /// A Rename Unit Word of the course is under way in some window
        /// (#899 u7-19c): Round 15's sentence for a section restore.
        case unitWordRenameUnderWay(course: String, section: Int)

        var errorDescription: String? {
            switch self {
            case .nothingToRestore:
                return "This conversation hasn't changed anything yet, so there is nothing to put back."
            case .noWorkingFolder:
                return "Plantoir cannot find the working folder these courses live in."
            case .unreadableBackup(let fileName):
                let name: String = BackupItem.nameAsShown(fileName)
                return "The copy saved for this conversation (\(name)) could not be read."
            case .folderRenameUnderWay(let course):
                return CourseActivity.folderRenameIsUnderWay(course: course)
            case .unitWordRenameUnderWay(let course, let section):
                return RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(
                    section: section, course: course, listIsBusy: false
                ))
            }
        }
    }

    // MARK: - Functions

    /// What the banner's button says: "Restore Section 2", no ellipsis,
    /// because it acts at once with no question first; Edit ▸ Undo takes it
    /// back (#899 M6, Round 27 number 1).
    static func buttonTitle(sectionNumber: Int) -> String {
        return "Restore Section \(sectionNumber)"
    }

    /// The banner's own line, which is also what makes the button make sense:
    /// a Restore offered before anything has changed would be a puzzle.
    static func bannerTitle(sectionNumber: Int) -> String {
        return "This conversation has changed Section \(sectionNumber)."
    }

    static func bannerDetail() -> String {
        return "A copy from before it started is saved."
    }

    /// What the transcript records afterwards, so the conversation holds the
    /// whole story of what happened during it, ending with how to take it
    /// back (`editUndoTakesItBack`).
    ///
    /// `settingsNotPutBack` is how many shared pages kept their current
    /// setting because there was nowhere on them to put the backup's back
    /// (`CourseRestorer.restoreSection`, #182). Almost always 0, and then the
    /// message is exactly what it always was; otherwise it says so, because
    /// "put back to how it was" would not be true of those pages.
    static func doneMessage(courseCode: String, sectionNumber: Int, settingsNotPutBack: Int = 0) -> String {
        let done: String = "Put \(courseCode) Section \(sectionNumber) back to how it was when this conversation "
             + "started. Nothing in your other sections was touched. Ask me to rebuild the preview to "
             + "see it."
        if settingsNotPutBack <= 0 {
            return done + " " + editUndoTakesItBack
        }
        return done + " " + AssistWording.sharedPagesWhoseSettingsCouldNotBePutBack(
            count: settingsNotPutBack, section: String(sectionNumber)
        ) + " " + editUndoTakesItBack
    }

    /// The last sentence of the line once the section is back (#899 M6,
    /// Round 27 number 1): the restore is one step on the folder's Undo list.
    static let editUndoTakesItBack: String = "To take this back, choose Edit > Undo."


    /// What the window says once the section is back, line by line:
    /// `doneMessage` first, unchanged (#897 froze it), then, when the
    /// restore kept folders backups leave out from inside the section,
    /// Russell's sentence for them as a line of its own (#909, ruling 1 of
    /// 2026-11-26: "the window route gets a sentence of its own").
    static func doneLines(courseCode: String, sectionNumber: Int, putBack: CourseRestorer.SectionPutBack) -> [String] {
        var lines: [String] = [
            doneMessage(courseCode: courseCode, sectionNumber: sectionNumber, settingsNotPutBack: putBack.pagesNotPutBack)
        ]
        if let keptAt = putBack.leftOutFoldersKeptAt,
           let kept = OneSectionRestoreWording.leftOutKept(inside: putBack.leftOutFoldersKept, keptAt: keptAt) {
            lines.append(kept)
        }
        return lines
    }

    /// What the breadcrumb trail records afterwards — a different audience
    /// from `doneMessage`, and a different job.
    ///
    /// `doneMessage` is read inside the conversation, by a teacher who has
    /// just pressed the button and knows what they did. This is read months
    /// later, by somebody looking at a section whose pages are older than the
    /// changes listed above them, and it is the only line that explains why.
    ///
    /// It is a function rather than a string typed at the call site so that a
    /// test can pin it by NAME. A quoted copy in a test is the one that keeps
    /// passing after the words change.
    ///
    /// The file name and nothing else: which copy it came from is what makes
    /// the line worth having, and it says nothing about what is written on any
    /// page — `contracts/shared-rules.json` → `activityTrail.mustRecord`,
    /// "never a page".
    static func trailLine(backupFileName: String) -> String {
        return "put the section back to how it was when this conversation started, from "
             + backupFileName
    }

    /// What `trailLine` says when the backup's name is somehow not to hand.
    /// A restore that got as far as succeeding had a backup — `restore` refuses
    /// without one — so this is defence rather than a case that happens. A line
    /// naming no file is still worth more than no line at all.
    static let unnamedBackup: String = "a copy made when it started"

    /// Writes the restore onto the breadcrumb trail.
    ///
    /// Its own function so that the whole line a teacher's problem report will
    /// carry — the course and section prefix included — can be pinned by a
    /// test. Calling `ActivityTrail.note`'s two-argument overload by mistake
    /// would silently drop the `ICS3U/1 · ` prefix that
    /// `contracts/shared-rules.json` → `activityTrail.mustRecord` requires
    /// ("which course and section, AND the file name"), and nothing about the
    /// call site would look wrong.
    static func noteRestored(courseCode: String, sectionNumber: Int, backupURL: URL?) {
        ActivityTrail.note(
            .sectionRestored,
            trailLine(backupFileName: backupURL?.lastPathComponent ?? unnamedBackup),
            course: courseCode,
            section: sectionNumber
        )
    }

    /// What the trail records when some shared pages could not have their
    /// setting put back — a COUNT, never which pages (`contracts/
    /// shared-rules.json` → `activityTrail.mustRecord`, `page settings left
    /// as they were`). Nothing is written when the count is 0.
    static func notePagesNotPutBack(_ count: Int, courseCode: String, sectionNumber: Int) {
        if count <= 0 {
            return
        }
        ActivityTrail.note(
            .pageSettingsLeftAsTheyWere,
            ActivityTrail.pageSettingsLeftAsTheyWereLine(act: "putting the section back", pages: count),
            course: courseCode,
            section: sectionNumber
        )
    }

    /// Whether Restore Section N… waits for a Rename folder of the course
    /// under way in any window (#909): the window's button is disabled while
    /// it is true, and `restore` refuses then too.
    @MainActor
    static func waitsForARename(courseCode: String, coursesDirectoryURL: URL?) -> Bool {
        guard let coursesDirectoryURL else {
            return false
        }
        let folderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        if CourseActivity.courseIsRenamingAFolder(folderPath: folderPath, courseCode: courseCode) {
            return true
        }
        // And for a Rename Unit Word of the course (#899 u7-19c, Round 19
        // number 1): Put Back would move pages the rename's swaps name.
        return CourseActivity.courseIsRenamingItsUnitWord(folderPath: folderPath, courseCode: courseCode)
    }

    /// The reason line beside Put Back while it is greyed for a long change
    /// of the course in any window, or nil (#899 u7-19d, Round 19 number 1):
    /// "Available once the Unit word has been renamed" for a rename of the
    /// Unit word, and the menus' own line for a Rename folder or a restore.
    @MainActor
    static func whyPutBackWaits(courseCode: String, coursesDirectoryURL: URL?) -> String? {
        guard let coursesDirectoryURL else {
            return nil
        }
        return CourseActivity.longChangeHoldReason(
            folderPath: coursesDirectoryURL.deletingLastPathComponent().path, courseCode: courseCode
        )
    }

    /// Whether Restore Section N… waits for a restore of the whole course
    /// from a backup, in any window (#899 u7-23): the window's button is
    /// greyed meanwhile, as for a rename.
    @MainActor
    static func waitsForAWholeCourseRestore(courseCode: String, coursesDirectoryURL: URL?) -> Bool {
        guard let coursesDirectoryURL else {
            return false
        }
        return CourseActivity.courseIsBeingRestored(
            folderPath: coursesDirectoryURL.deletingLastPathComponent().path, courseCode: courseCode
        )
    }

    /// Do it — or refuse, when there is nothing saved to go back to, or while a
    /// Rename folder of the course is under way (`waitsForARename`).
    ///
    /// A conversation that has only READ has no backup, which is exactly the
    /// case where a restore would be a surprise rather than a rescue.
    ///
    /// Returns how many shared pages kept their current setting because
    /// there was nowhere on them to put the backup's back — see
    /// `doneMessage`.
    @MainActor
    @discardableResult
    static func restore(
        backupURL: URL?,
        courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL?
    ) throws -> Int {
        let putBack: CourseRestorer.SectionPutBack = try restoreSayingWhatWasKept(
            backupURL: backupURL, courseCode: courseCode,
            sectionNumber: sectionNumber, coursesDirectoryURL: coursesDirectoryURL
        )
        return putBack.pagesNotPutBack
    }

    /// `restore`, saying what it kept as well (#909), for `doneLines`.
    @MainActor
    static func restoreSayingWhatWasKept(
        backupURL: URL?,
        courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL?
    ) throws -> CourseRestorer.SectionPutBack {
        let ready: ReadyToRestore = try checkBeforeRestoring(
            backupURL: backupURL, courseCode: courseCode,
            sectionNumber: sectionNumber, coursesDirectoryURL: coursesDirectoryURL
        )
        return try CourseRestorer.restoreSectionSayingWhatWasKept(
            sectionNumber, from: ready.item, coursesDirectoryURL: ready.coursesDirectoryURL
        )
    }

    /// What a restore that every refusal let go ahead works from.
    struct ReadyToRestore: Sendable {

        // MARK: - Stored properties

        let item: BackupItem

        let coursesDirectoryURL: URL
    }

    /// The restore itself, off the main actor, so the window does not
    /// freeze while the section's zips are made and swapped (#899 M6, the
    /// review's L3); the window's button is greyed meanwhile
    /// (`AssistSession.isRestoring`).
    @concurrent
    nonisolated static func restoreOffTheMainActor(
        _ ready: ReadyToRestore,
        sectionNumber: Int,
        hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks.real
    ) async throws -> CourseRestorer.SectionPutBack {
        return try CourseRestorer.restoreSectionSayingWhatWasKept(
            sectionNumber, from: ready.item, coursesDirectoryURL: ready.coursesDirectoryURL, hooks: hooks
        )
    }

    /// Every refusal before the restore, on the main actor, where the
    /// courses' activity is read.
    @MainActor
    static func checkBeforeRestoring(
        backupURL: URL?,
        courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL?
    ) throws -> ReadyToRestore {
        guard let backupURL else {
            throw Problem.nothingToRestore
        }
        guard let coursesDirectoryURL else {
            throw Problem.noWorkingFolder
        }
        let folderPath: String = coursesDirectoryURL.deletingLastPathComponent().path
        if CourseActivity.courseIsRenamingItsUnitWord(folderPath: folderPath, courseCode: courseCode) {
            throw Problem.unitWordRenameUnderWay(course: courseCode, section: sectionNumber)
        }
        if waitsForARename(courseCode: courseCode, coursesDirectoryURL: coursesDirectoryURL) {
            throw Problem.folderRenameUnderWay(courseCode)
        }
        guard let item = BackupItem.from(fileURL: backupURL, courseCode: courseCode) else {
            throw Problem.unreadableBackup(backupURL.lastPathComponent)
        }
        // A copy that is no longer there — deleted in Finder, since the app
        // refuses to delete it while this window is open (#242) — is refused
        // with the same plain sentence BEFORE anything is touched, rather
        // than with the unzip tool's own error part way through.
        if !FileManager.default.fileExists(atPath: backupURL.path) {
            throw Problem.unreadableBackup(backupURL.lastPathComponent)
        }
        return ReadyToRestore(item: item, coursesDirectoryURL: coursesDirectoryURL)
    }
}

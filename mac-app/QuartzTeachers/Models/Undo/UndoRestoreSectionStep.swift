import Foundation

/// Restore Section N from Restore from Backup… as ONE Undo step (#899
/// u7-6b-2): one `replaceContents` at `courses/<CODE>/section<N>` (the
/// section's folder and its files outside the folder, `outside`) whose
/// `before` is the safety archive the menu made first, with what that
/// archive leaves out inside the section held (`leftOut`), and whose
/// `after` is the backup, or, when a page took the course's form of
/// Curriculum connection as it came back (#1070, ruling 234.1), a held zip of
/// what came back; then each shared page the restore rewrites for
/// the section (its per-section lines put back, or a page made since
/// hidden from it), as `editLine`s or one `writeFile`, planned before the
/// swap and written by the restore in the list's lock exactly as planned.
///
/// The restore stays `CourseRestorer.restoreSectionFromTheMenu` and its
/// one swap: this type writes the step's begin once every refusal has let
/// the restore go ahead and the backup is unpacked, before the list's lock
/// is taken for the swap (`begin`); the swap's record carries the step
/// (`stepID`), the swap keeps the step off its set-aside (`seq`), and
/// `finish` closes it by what the restore did. A kill in between is settled
/// by `RestoreSettle` and then judged by the list's recovery, as a whole
/// restore's is (u7-5b).
///
/// The assistant window's Restore Section N is ONE step too (#899 M6, Round
/// 27 number 1), by the same type, under its own key ("Undo Restore
/// Section"): it makes no safety archive and swaps only the section's
/// folder, so both sides are zips Plantoir makes for the step in the hidden
/// held place (`UndoHeldByZip.heldPlace`), each holding the section's folder
/// and the files outside it as that side has them: before, the live course;
/// after, the backup's section with the files outside it as they are now,
/// which the window's restore leaves alone. The list's prune deletes them
/// once the step leaves the list, as a removal's leftOut zip.
nonisolated final class UndoRestoreSectionStep {

    // MARK: - Stored properties

    /// The menu item's key, the whole restore's. The step carries its
    /// section; the Edit menu names it for the whole restore, "Undo Restore
    /// from Backup" (Round 20, 2026-12-16; `UndoMenuTitles.name(of:classNoun:)`).
    static let actionKey: String = UndoRestoreBackupStep.actionKey

    /// The assistant window's Restore Section N (#899 M6): "Undo Restore
    /// Section" (Round 27 number 1).
    static let assistantWindowActionKey: String = "restoreSectionInTheAssistant"

    let courseCode: String

    let sectionNumber: Int

    let coursesDirectoryURL: URL

    let workingFolderURL: URL

    let backupURL: URL

    /// The safety archive the menu made first; nil for the assistant
    /// window's restore, whose sides are held zips the step makes.
    let archiveURL: URL?

    /// The key the step is made under: the menu's, or the assistant
    /// window's.
    let stepActionKey: String

    /// The archived section put back over the one that is there (#1162): its
    /// archive goes to the held place with the step, as every restore from
    /// Archived takes it. Nil for the other two routes.
    private(set) var archiveMove: UndoArchiveMove?

    /// The zips this step made in the held place of what its sides hold (the
    /// assistant window's two; the menu's one, when a page was rewritten as it
    /// came back), deleted again when the step is not made.
    private var heldSides: [URL] = []

    /// The step's number once its begin is written; nil until then.
    private(set) var seq: Int?

    /// `<computer id>-<seq>`, the name the restore's record carries.
    private(set) var stepID: String?

    /// The list the step was begun on: its working folder's own (#899 M1).
    private var journal: UndoJournal?

    /// The zip of what the safety archive leaves out inside the section.
    private(set) var leftOutZip: URL?

    // MARK: - Computed properties

    var courseURL: URL {
        return coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
    }

    var sectionPlace: String {
        return "courses/" + courseCode + "/section\(sectionNumber)"
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL,
        backupURL: URL,
        archiveURL: URL
    ) {
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = backupURL
        self.archiveURL = archiveURL
        self.stepActionKey = UndoRestoreSectionStep.actionKey
    }

    /// The assistant window's Restore Section N (#899 M6): no safety
    /// archive; both sides are held zips made at `begin`.
    init(
        assistantWindowRestoreOf courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL,
        backupURL: URL
    ) {
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = backupURL
        self.archiveURL = nil
        self.stepActionKey = UndoRestoreSectionStep.assistantWindowActionKey
    }

    /// An archived section put back over the one that is there (#1162,
    /// ruling 213.1): made as the assistant window's is, both sides held
    /// zips, under Restore from Archive's own key, with the archive's move.
    init(
        fromArchived courseCode: String,
        sectionNumber: Int,
        coursesDirectoryURL: URL,
        archiveURL: URL
    ) {
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = archiveURL
        self.archiveURL = nil
        self.stepActionKey = CourseRestorer.restoreArchivedAction
        self.archiveMove = UndoArchiveMove(
            archiveURL: archiveURL, workingFolderURL: coursesDirectoryURL.deletingLastPathComponent()
        )
    }

    // MARK: - Functions

    /// Writes the step's begin, before anything in the course moves: the
    /// section's op from the live course and the staged backup at
    /// `payload`, then the shared pages as `plan` will write them. Throws,
    /// with nothing moved, when the step cannot be made.
    ///
    /// `backupHoldsWhatComesBack` is false when a page at `payload` was
    /// rewritten (#1070). The menu's step then names a zip of its own, since
    /// Redo refuses a zip that does not list as the step recorded. The other
    /// two routes always make one.
    func begin(
        payload: URL, unpacked: URL, plan: CourseRestorer.SectionKeysPlan, backupHoldsWhatComesBack: Bool = true
    ) throws {
        let root: URL = workingFolderURL
        // Whether the step has gone to the list: from there on, any refusal
        // is the list's (the u7-6b2 fix review, LOW 1).
        var askedTheList: Bool = false
        do {
            var (ops, blobs) = try planTheSection(
                root: root, payload: payload, unpacked: unpacked, backupHoldsWhatComesBack: backupHoldsWhatComesBack
            )
            for page in plan.pages {
                guard let path = UndoPlacePath.relative(of: page.url.path, under: root) else {
                    throw JournaledStepError.couldNotRecordTheStep
                }
                let change: UndoFileChange = UndoFileChange(relativePath: path, before: page.before, after: page.after)
                for op in JournaledWrite.ops(for: change) {
                    if op.knownKind == .writeFile {
                        blobs.append(page.before)
                        blobs.append(page.after)
                    }
                    ops.append(op)
                }
            }
            if let archiveMove {
                ops.append(try archiveMove.plan())
            }
            let draft: UndoOpsDraft = UndoOpsDraft(
                action: UndoAction(key: stepActionKey, arguments: [:]),
                madeBy: "menu",
                workingFolderURL: root,
                workingFolderPath: FolderIdentity.canonicalPath(root.path),
                course: courseCode,
                section: sectionNumber,
                actionClass: "A",
                holds: "section",
                ops: ops,
                blobs: blobs
            )
            askedTheList = true
            let journal: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: root)
            self.journal = journal
            let begun: Int = try JournaledWrite.beginOps(draft, in: journal)
            seq = begun
            stepID = "\(try journal.computerID())-\(begun)"
            try archiveMove?.make()
        } catch {
            if seq != nil {
                // Begun, and the archive could not be moved: nothing in the
                // course has, so the step is closed here.
                finish(restored: false, stoppedPartWay: false)
                throw error
            }
            letGoOfLeftOut()
            if !askedTheList {
                // The section's own planning keeps its own words.
                throw error
            }
            let refusal: Error = UndoRestoreSectionStep.refusal(for: error)
            if let stepError = refusal as? JournaledStepError, stepError == .couldNotRecordTheStep {
                // As the other doors' trail says it (JournaledWrite.perform).
                UndoTrailHook.couldNotRecordLine?(
                    stepActionKey, courseCode, sectionNumber, .nothingWasChanged,
                    UndoTrailHook.word(for: error)
                )
            }
            throw refusal
        }
    }

    /// The list's raw answer as the other ops doors give it (#899 u7-22):
    /// its lock held by another change is `theListIsBusy` (the sentence
    /// names no course); a step of this course left part way is
    /// `anotherChangeIsUnderWay` (the sentence names the course); anything
    /// else the begin throws is `couldNotRecordTheStep`, as the ops door
    /// says it (the u7-6b2 fix review, LOW 1). Called only for the begin:
    /// the section's own planning keeps its own words.
    static func refusal(for error: Error) -> Error {
        if UndoTrailHook.listWasHeldByAnotherChange(error) {
            return JournaledStepError.theListIsBusy
        }
        if let journalError = error as? UndoJournalError, case .notTheNewestStep = journalError {
            return JournaledStepError.anotherChangeIsUnderWay
        }
        return JournaledStepError.couldNotRecordTheStep
    }

    /// The section's `replaceContents`, its two listings, and the leftOut
    /// zip of what the safety archive leaves out inside the section.
    private func planTheSection(
        root: URL, payload: URL, unpacked: URL, backupHoldsWhatComesBack: Bool
    ) throws -> (ops: [UndoOp], blobs: [Data]) {
        let outside: [String] = UndoReplaceContents.outsidePaths(courseCode: courseCode, section: sectionNumber)
        guard let archiveURL else {
            return try planTheAssistantWindowsSection(root: root, payload: payload, unpacked: unpacked, outside: outside)
        }
        var zipOfWhatComesBack: URL = backupURL
        if !backupHoldsWhatComesBack {
            zipOfWhatComesBack = try holdWhatComesBack(at: payload, outside: outside, root: root)
        }
        guard let listingBefore = UndoReplaceContents.sectionListing(courseURL: courseURL, section: sectionNumber, outside: outside),
              let listingAfter = UndoReplaceContents.sectionListing(courseURL: payload, section: sectionNumber, outside: outside),
              let archiveRelative = UndoPlacePath.relative(of: archiveURL.path, under: root),
              let afterRelative = UndoPlacePath.relative(of: zipOfWhatComesBack.path, under: root),
              case .file(let archiveIdentity) = UndoFileIdentity.read(atPath: archiveURL.path),
              case .file(let afterIdentity) = UndoFileIdentity.read(atPath: zipOfWhatComesBack.path) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        // Only what lies inside this section: the swap moves nothing else.
        let sectionPrefix: String = "section\(sectionNumber)/"
        var held: [String] = []
        for path in UndoReplaceContents.leftOutToHold(inCourseAt: courseURL).held where path.hasPrefix(sectionPrefix) {
            held.append(path)
        }
        leftOutZip = try CourseArchiver.holdLeftOut(held, ofFolderAt: courseURL, workingFolderURL: root)
        var heldLeftOut: UndoHeldLeftOut? = nil
        if let leftOutZip {
            guard let leftOutRelative = UndoPlacePath.relative(of: leftOutZip.path, under: root),
                  case .file(let leftOutIdentity) = UndoFileIdentity.read(atPath: leftOutZip.path) else {
                throw JournaledStepError.couldNotRecordTheStep
            }
            heldLeftOut = UndoHeldLeftOut(zip: leftOutRelative, identity: leftOutIdentity)
        }
        var inZip: String = ""
        if !backupHoldsWhatComesBack || payload.standardizedFileURL.path != unpacked.standardizedFileURL.path {
            inZip = payload.lastPathComponent
        }
        let before: UndoContentsSide = UndoContentsSide(
            zip: archiveRelative, identity: archiveIdentity, inZip: courseURL.lastPathComponent, listingSha: listingBefore.sha
        )
        let after: UndoContentsSide = UndoContentsSide(
            zip: afterRelative, identity: afterIdentity, inZip: inZip, listingSha: listingAfter.sha
        )
        let op: UndoOp = UndoOp.replaceContents(
            path: sectionPlace, before: before, after: after, leftOut: heldLeftOut, addOns: nil, outside: outside
        )
        return (ops: [op], blobs: [listingBefore.data, listingAfter.data])
    }

    /// The menu's zip of what comes back when the backup no longer holds it:
    /// the section, and each file outside its folder the BACKUP has, which the
    /// menu's restore brings back too.
    private func holdWhatComesBack(at payload: URL, outside: [String], root: URL) throws -> URL {
        var names: [String] = ["section\(sectionNumber)"]
        for path in insideTheCourse(outside) {
            if FileManager.default.fileExists(atPath: payload.appendingPathComponent(path).path) {
                names.append(path)
            }
        }
        guard let zip = try CourseArchiver.holdLeftOut(names, ofFolderAt: payload, workingFolderURL: root) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        heldSides.append(zip)
        return zip
    }

    /// The files outside the section's folder, each by its path inside the
    /// course.
    private func insideTheCourse(_ outside: [String]) -> [String] {
        let coursePrefix: String = "courses/" + courseCode + "/"
        var paths: [String] = []
        for path in outside where path.hasPrefix(coursePrefix) {
            paths.append(String(path.dropFirst(coursePrefix.count)))
        }
        return paths
    }

    /// The assistant window's section op (#899 M6): before, a held zip of
    /// the live section and its files outside the folder; after, a held zip
    /// of the backup's section with those files as they are now, built in
    /// the restore's staging folder beside `unpacked`. No leftOut: each zip
    /// holds every item.
    private func planTheAssistantWindowsSection(
        root: URL, payload: URL, unpacked: URL, outside: [String]
    ) throws -> (ops: [UndoOp], blobs: [Data]) {
        let fileManager: FileManager = FileManager.default
        let folderName: String = "section\(sectionNumber)"
        let outsideInTheCourse: [String] = insideTheCourse(outside)

        // The after side, laid out as the course: the backup's section, and
        // each file outside it as the live course has it.
        let afterCourse: URL = unpacked.deletingLastPathComponent()
            .appendingPathComponent("undo-after", isDirectory: true)
            .appendingPathComponent(courseCode, isDirectory: true)
        try fileManager.createDirectory(at: afterCourse, withIntermediateDirectories: true)
        let backedUpSection: URL = payload.appendingPathComponent(folderName)
        if fileManager.fileExists(atPath: backedUpSection.path) {
            try fileManager.copyItem(at: backedUpSection, to: afterCourse.appendingPathComponent(folderName))
        }
        var namesBefore: [String] = []
        var namesAfter: [String] = []
        if fileManager.fileExists(atPath: courseURL.appendingPathComponent(folderName).path) {
            namesBefore.append(folderName)
        }
        if fileManager.fileExists(atPath: afterCourse.appendingPathComponent(folderName).path) {
            namesAfter.append(folderName)
        }
        for path in outsideInTheCourse {
            let live: URL = courseURL.appendingPathComponent(path)
            if !fileManager.fileExists(atPath: live.path) {
                continue
            }
            namesBefore.append(path)
            namesAfter.append(path)
            let copy: URL = afterCourse.appendingPathComponent(path)
            try fileManager.createDirectory(at: copy.deletingLastPathComponent(), withIntermediateDirectories: true)
            try fileManager.copyItem(at: live, to: copy)
        }

        guard let listingBefore = UndoReplaceContents.sectionListing(courseURL: courseURL, section: sectionNumber, outside: outside),
              let listingAfter = UndoReplaceContents.sectionListing(courseURL: afterCourse, section: sectionNumber, outside: outside) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        guard let beforeZip = try CourseArchiver.holdLeftOut(namesBefore, ofFolderAt: courseURL, workingFolderURL: root) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        heldSides.append(beforeZip)
        guard let afterZip = try CourseArchiver.holdLeftOut(namesAfter, ofFolderAt: afterCourse, workingFolderURL: root) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        heldSides.append(afterZip)
        guard let beforeRelative = UndoPlacePath.relative(of: beforeZip.path, under: root),
              let afterRelative = UndoPlacePath.relative(of: afterZip.path, under: root),
              case .file(let beforeIdentity) = UndoFileIdentity.read(atPath: beforeZip.path),
              case .file(let afterIdentity) = UndoFileIdentity.read(atPath: afterZip.path) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        let before: UndoContentsSide = UndoContentsSide(
            zip: beforeRelative, identity: beforeIdentity, inZip: courseCode, listingSha: listingBefore.sha
        )
        let after: UndoContentsSide = UndoContentsSide(
            zip: afterRelative, identity: afterIdentity, inZip: courseCode, listingSha: listingAfter.sha
        )
        let op: UndoOp = UndoOp.replaceContents(
            path: sectionPlace, before: before, after: after, leftOut: nil, addOns: nil, outside: outside
        )
        return (ops: [op], blobs: [listingBefore.data, listingAfter.data])
    }

    /// Closes the step by what the restore did: `applied` once every move
    /// was made; `failed` when it left the section as it was; `interrupted`,
    /// set aside by the restore, when it stopped part way. While Undo is
    /// not live, no list will ever release the leftOut zip, so it is
    /// deleted at once.
    func finish(restored: Bool, stoppedPartWay: Bool) {
        guard let seq, let journal else {
            letGoOfLeftOut()
            return
        }
        if restored {
            JournaledWrite.finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal)
            return
        }
        archiveMove?.putBack()
        if stoppedPartWay {
            let wait: Double = UndoSwitch.finishWaitSeconds
            let line: UndoEventLine = UndoEventLine(
                seq: seq, event: .interrupted, phase: .begin, reason: UndoRestoreSetAside.reason, paths: [sectionPlace]
            )
            do {
                try journal.withLock(waitingAtMost: wait) { writer in
                    try writer.append(line)
                    try writer.sync()
                }
            } catch {
                UndoTrailHook.couldNotFinish(seq: seq, event: .interrupted, problem: error)
            }
            return
        }
        JournaledWrite.finish(seq: seq, with: .failed, phase: .begin, reason: "actionStopped", in: journal)
        letGoOfLeftOut()
    }

    /// Deletes the leftOut zip while no step names it.
    private func letGoOfLeftOut() {
        if let leftOutZip {
            try? FileManager.default.removeItem(at: leftOutZip)
        }
        leftOutZip = nil
        for zip in heldSides {
            try? FileManager.default.removeItem(at: zip)
        }
        heldSides = []
    }
}

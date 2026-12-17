import Foundation

/// Restore Section N from Restore from Backup… as ONE Undo step (#899
/// u7-6b-2): one `replaceContents` at `courses/<CODE>/section<N>` (the
/// section's folder and its files outside the folder, `outside`) whose
/// `before` is the safety archive the menu made first, with what that
/// archive leaves out inside the section held (`leftOut`), and whose
/// `after` is the backup; then each shared page the restore rewrites for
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
/// restore's is (u7-5b). The assistant window's Restore Section N… makes no
/// safety archive, so it makes no step.
nonisolated final class UndoRestoreSectionStep {

    // MARK: - Stored properties

    /// The menu item's key, the whole restore's. The step carries its
    /// section; the Edit menu names it for the whole restore, "Undo Restore
    /// from Backup" (Round 20, 2026-12-16; `UndoMenuTitles.name(of:classNoun:)`).
    static let actionKey: String = UndoRestoreBackupStep.actionKey

    let courseCode: String

    let sectionNumber: Int

    let coursesDirectoryURL: URL

    let workingFolderURL: URL

    let backupURL: URL

    let archiveURL: URL

    let mode: UndoMode

    /// The step's number once its begin is written; nil until then, and
    /// nil for good when the list could not take it in shadow.
    private(set) var seq: Int?

    /// `<computer id>-<seq>`, the name the restore's record carries.
    private(set) var stepID: String?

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
        archiveURL: URL,
        mode: UndoMode
    ) {
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = backupURL
        self.archiveURL = archiveURL
        self.mode = mode
    }

    // MARK: - Functions

    /// Writes the step's begin, before anything in the course moves: the
    /// section's op from the live course and the staged backup at
    /// `payload`, then the shared pages as `plan` will write them. Throws,
    /// with nothing moved, when the step cannot be made live; in shadow a
    /// list that cannot take it leaves one trail line and the restore goes
    /// ahead unrecorded, as every action does.
    func begin(payload: URL, unpacked: URL, plan: CourseRestorer.SectionKeysPlan) throws {
        let root: URL = workingFolderURL
        // Whether the step has gone to the list: from there on, any refusal
        // is the list's (the u7-6b2 fix review, LOW 1).
        var askedTheList: Bool = false
        do {
            var (ops, blobs) = try planTheSection(root: root, payload: payload, unpacked: unpacked)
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
            let draft: UndoOpsDraft = UndoOpsDraft(
                action: UndoAction(key: UndoRestoreSectionStep.actionKey, arguments: [:]),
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
            let journal: UndoJournal = UndoJournalLocation.standardJournal()
            askedTheList = true
            let begun: Int = try JournaledWrite.beginOps(draft, in: journal, mode: mode)
            seq = begun
            stepID = "\(try journal.computerID())-\(begun)"
        } catch {
            letGoOfLeftOut()
            if mode == .live {
                if !askedTheList {
                    // The section's own planning keeps its own words.
                    throw error
                }
                let refusal: Error = UndoRestoreSectionStep.refusal(for: error)
                if let stepError = refusal as? JournaledStepError, stepError == .couldNotRecordTheStep {
                    // As the other doors' trail says it (JournaledWrite.perform).
                    UndoTrailHook.couldNotRecordLine?(
                        UndoRestoreSectionStep.actionKey, courseCode, sectionNumber, .nothingWasChanged,
                        UndoTrailHook.word(for: error)
                    )
                }
                throw refusal
            }
            UndoTrailHook.couldNotRecordLine?(
                UndoRestoreSectionStep.actionKey, courseCode, sectionNumber, .wentAhead, UndoTrailHook.word(for: error)
            )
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
    private func planTheSection(root: URL, payload: URL, unpacked: URL) throws -> (ops: [UndoOp], blobs: [Data]) {
        let outside: [String] = UndoReplaceContents.outsidePaths(courseCode: courseCode, section: sectionNumber)
        guard let listingBefore = UndoReplaceContents.sectionListing(courseURL: courseURL, section: sectionNumber, outside: outside),
              let listingAfter = UndoReplaceContents.sectionListing(courseURL: payload, section: sectionNumber, outside: outside),
              let archiveRelative = UndoPlacePath.relative(of: archiveURL.path, under: root),
              let backupRelative = UndoPlacePath.relative(of: backupURL.path, under: root),
              case .file(let archiveIdentity) = UndoFileIdentity.read(atPath: archiveURL.path),
              case .file(let backupIdentity) = UndoFileIdentity.read(atPath: backupURL.path) else {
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
        if payload.standardizedFileURL.path != unpacked.standardizedFileURL.path {
            inZip = payload.lastPathComponent
        }
        let before: UndoContentsSide = UndoContentsSide(
            zip: archiveRelative, identity: archiveIdentity, inZip: courseURL.lastPathComponent, listingSha: listingBefore.sha
        )
        let after: UndoContentsSide = UndoContentsSide(
            zip: backupRelative, identity: backupIdentity, inZip: inZip, listingSha: listingAfter.sha
        )
        let op: UndoOp = UndoOp.replaceContents(
            path: sectionPlace, before: before, after: after, leftOut: heldLeftOut, addOns: nil, outside: outside
        )
        return (ops: [op], blobs: [listingBefore.data, listingAfter.data])
    }

    /// Closes the step by what the restore did: `applied` once every move
    /// was made; `failed` when it left the section as it was; `interrupted`,
    /// set aside by the restore, when it stopped part way. While Undo is
    /// not live, no list will ever release the leftOut zip, so it is
    /// deleted at once.
    func finish(restored: Bool, stoppedPartWay: Bool) {
        guard let seq else {
            letGoOfLeftOut()
            return
        }
        let journal: UndoJournal = UndoJournalLocation.standardJournal()
        if restored {
            JournaledWrite.finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal, mode: mode)
            if mode != .live {
                letGoOfLeftOut()
            }
            return
        }
        if stoppedPartWay {
            let wait: Double = mode == .live ? UndoSwitch.finishWaitSeconds : UndoSwitch.shadowLockWaitSeconds
            let line: UndoEventLine = UndoEventLine(
                seq: seq, event: .interrupted, phase: .begin, reason: UndoRestoreSetAside.reason, paths: [sectionPlace]
            )
            do {
                try journal.withLock(waitingAtMost: wait, inShadow: mode == .shadow) { writer in
                    try writer.append(line)
                    try writer.sync()
                }
            } catch {
                UndoTrailHook.couldNotFinish(seq: seq, event: .interrupted, problem: error)
            }
            if mode != .live {
                letGoOfLeftOut()
            }
            return
        }
        JournaledWrite.finish(seq: seq, with: .failed, phase: .begin, reason: "actionStopped", in: journal, mode: mode)
        letGoOfLeftOut()
    }

    /// Deletes the leftOut zip while no step names it.
    private func letGoOfLeftOut() {
        if let leftOutZip {
            try? FileManager.default.removeItem(at: leftOutZip)
        }
        leftOutZip = nil
    }
}

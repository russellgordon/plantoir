import Foundation

/// Restore from Backup of a whole course, in place, as ONE Undo step (#899
/// u7-5b): one `replaceContents` at `courses/<CODE>` whose `before` is the
/// safety archive the restore made first (with what that archive leaves
/// out held, u7-3's `leftOut` and `addOns`) and whose `after` is the
/// backup, plus the store's hold for a small backup's pictures. The
/// restore itself stays `WholeCourseRestore.restore` and its one staged
/// swap (`RestoreSwap.restore`): this type only writes the step's begin
/// once the backup is unpacked and checked and before the first move
/// (`begin`, from the swap's `beforeTheSwap`), hands the step to the
/// restore's record before it goes `swapping` (`stepID`), and closes the
/// step by what the restore did (`finish`). A kill in between is settled
/// by `RestoreSettle` and then judged by the list's recovery, by the
/// course's listing (u7-5a).
nonisolated final class UndoRestoreBackupStep {

    // MARK: - Stored properties

    /// The step's action key (the menu item's: "Undo Restore from Backup").
    static let actionKey: String = "restoreFromBackup"

    let courseCode: String

    let coursesDirectoryURL: URL

    let workingFolderURL: URL

    let backupURL: URL

    let archiveURL: URL

    let mode: UndoMode

    /// Where the backup was unpacked and the course's place inside it, as
    /// the swap's checks saw them.
    var unpacked: URL?

    var payload: URL?

    /// The step's number once its begin is written; nil until then, and
    /// nil for good when the list could not take it in shadow.
    private(set) var seq: Int?

    /// `<computer id>-<seq>`, the name the restore's record carries.
    private(set) var stepID: String?

    /// The zip of what the safety archive leaves out, in the held place.
    private(set) var leftOutZip: URL?

    // MARK: - Computed properties

    var courseURL: URL {
        return coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        coursesDirectoryURL: URL,
        backupURL: URL,
        archiveURL: URL,
        mode: UndoMode
    ) {
        self.courseCode = courseCode
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = backupURL
        self.archiveURL = archiveURL
        self.mode = mode
    }

    // MARK: - Functions

    /// Writes the step's begin: called once the backup is unpacked,
    /// checked and its pictures are in (the swap's `beforeTheSwap`, after
    /// the refusals), before the record goes `swapping` and before the
    /// first move. Throws, with nothing moved, when the step cannot be
    /// made live; in shadow a list that cannot take it leaves one trail
    /// line and the restore goes ahead unrecorded, as every action does.
    func begin() throws {
        let root: URL = workingFolderURL
        guard let payload, let unpacked else {
            throw RestoreSwap.Failure.unreadable(UndoReplaceContents.contentsDifferReason)
        }
        do {
            let op: UndoOp
            let blobs: [Data]
            (op, blobs) = try planTheOp(root: root, payload: payload, unpacked: unpacked)
            var draft: UndoOpsDraft = UndoOpsDraft(
                action: UndoAction(key: UndoRestoreBackupStep.actionKey, arguments: [:]),
                madeBy: "menu",
                workingFolderURL: root,
                workingFolderPath: FolderIdentity.canonicalPath(root.path),
                course: courseCode,
                section: nil,
                actionClass: "A",
                holds: "course",
                ops: [op],
                blobs: blobs
            )
            draft.picturesToHold = picturesOfASmallBackup()
            let journal: UndoJournal = UndoJournalLocation.standardJournal()
            let begun: Int = try JournaledWrite.beginOps(draft, in: journal, mode: mode)
            seq = begun
            stepID = "\(try journal.computerID())-\(begun)"
        } catch {
            letGoOfLeftOut()
            if mode == .live {
                throw error
            }
            UndoTrailHook.couldNotRecordLine?(
                UndoRestoreBackupStep.actionKey, courseCode, nil, .wentAhead, UndoTrailHook.word(for: error)
            )
        }
    }

    /// The `replaceContents` and its two listings, the leftOut zip made.
    private func planTheOp(root: URL, payload: URL, unpacked: URL) throws -> (op: UndoOp, blobs: [Data]) {
        guard let listingBefore = UndoReplaceContents.listing(ofCourseAt: courseURL),
              let listingAfter = UndoReplaceContents.listing(ofCourseAt: payload),
              let archiveRelative = UndoPlacePath.relative(of: archiveURL.path, under: root),
              let backupRelative = UndoPlacePath.relative(of: backupURL.path, under: root),
              case .file(let archiveIdentity) = UndoFileIdentity.read(atPath: archiveURL.path),
              case .file(let backupIdentity) = UndoFileIdentity.read(atPath: backupURL.path) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        let leftOut: CourseArchiver.LeftOutOfTheArchive = UndoReplaceContents.leftOutToHold(inCourseAt: courseURL)
        leftOutZip = try CourseArchiver.holdLeftOut(leftOut.held, ofFolderAt: courseURL, workingFolderURL: root)
        var heldLeftOut: UndoHeldLeftOut? = nil
        if let leftOutZip {
            guard let leftOutRelative = UndoPlacePath.relative(of: leftOutZip.path, under: root),
                  case .file(let leftOutIdentity) = UndoFileIdentity.read(atPath: leftOutZip.path) else {
                throw JournaledStepError.couldNotRecordTheStep
            }
            heldLeftOut = UndoHeldLeftOut(zip: leftOutRelative, identity: leftOutIdentity)
        }
        // The backup's place inside its zip: the folder the unpack found.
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
        var addOns: [String]? = nil
        if !leftOut.addOns.isEmpty {
            addOns = leftOut.addOns
        }
        let op: UndoOp = UndoOp.replaceContents(
            path: "courses/" + courseCode, before: before, after: after, leftOut: heldLeftOut, addOns: addOns
        )
        return (op: op, blobs: [listingBefore.data, listingAfter.data])
    }

    /// A small backup's pictures, by checksum (none for a whole zip), held
    /// by the step as Delete Backup holds them (#899 U5d).
    private func picturesOfASmallBackup() -> Set<String> {
        var pictures: Set<String> = []
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
        if let list = try? store.list(ofBackupNamed: backupURL.lastPathComponent, zipURL: backupURL) {
            for checksum in list.checksums {
                pictures.insert(checksum)
            }
        }
        return pictures
    }

    /// Closes the step by what the restore did: `applied` once every move
    /// was made; `failed` when it left the course as it was (nothing
    /// moved); `interrupted`, set aside by the restore, when it stopped
    /// part way, as every other step in flight in the course is
    /// (`UndoRestoreSetAside`). While Undo is not live, no list will ever
    /// release the leftOut zip, so it is deleted at once.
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
                seq: seq, event: .interrupted, phase: .begin, reason: UndoRestoreSetAside.reason, paths: ["courses/" + courseCode]
            )
            do {
                try journal.withLock(waitingAtMost: wait, inShadow: mode == .shadow) { writer in
                    try writer.append(line)
                    try writer.sync()
                }
            } catch {
                UndoTrailHook.couldNotFinish(seq: seq, event: .interrupted, problem: error)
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

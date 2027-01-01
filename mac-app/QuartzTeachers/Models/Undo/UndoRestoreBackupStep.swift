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
///
/// An ARRIVAL (#899 u7-5c: the course is not in the sidebar, so no safety
/// archive was made) is the same one step in another shape: one
/// `createTree` at `courses/<CODE>` held by the backup LEFT WHERE IT IS in
/// Backups (`heldBy` names it in place and the step holds no move of it,
/// so the zip is judged by identity and never taken to the held place),
/// the shelf's record of the arrival (`editJSON`), and the store's hold for a small backup's pictures. The
/// swap still makes the one move; the shelf is written right after the
/// begin, before the `swapping` record, and put back if the restore does
/// not go ahead.
nonisolated final class UndoRestoreBackupStep {

    // MARK: - Stored properties

    /// The step's action key (the menu item's: "Undo Restore from Backup").
    static let actionKey: String = "restoreFromBackup"

    let courseCode: String

    let coursesDirectoryURL: URL

    let workingFolderURL: URL

    let backupURL: URL

    /// The safety archive; nil for an arrival, which has none.
    let archiveURL: URL?

    /// Where the backup was unpacked and the course's place inside it, as
    /// the swap's checks saw them.
    var unpacked: URL?

    var payload: URL?

    /// The step's number once its begin is written; nil until then.
    private(set) var seq: Int?

    /// A whole course put back from Archived over the one that is there
    /// (#1162, ruling 211.14): the archive it comes from goes to the held
    /// place with the step. Nil for a restore from Backups, and for one whose
    /// archive stays in Archived because it holds more materials than the
    /// folder that was kept.
    private(set) var archiveMove: UndoArchiveMove?

    private let fromArchived: Bool

    /// `<computer id>-<seq>`, the name the restore's record carries.
    private(set) var stepID: String?

    /// The list the step was begun on: its working folder's own (#899 M1).
    private var journal: UndoJournal?

    /// The zip of what the safety archive leaves out, in the held place.
    private(set) var leftOutZip: URL?

    /// An arrival's shelf change, once written: the file and its bytes
    /// before and after, so a restore that does not go ahead puts it back.
    private var shelfWritten: (fileURL: URL, before: Data, after: Data)?

    /// The shelf's lock, held from the arrival's decision to its write.
    private var shelfLock: ReferenceShelfStore.HeldLock?

    /// The course's materials in the backup, when their folder is gone.
    private var materials: MaterialsComingBack?

    /// What the teacher is told of them, if anything.
    private(set) var materialsNews: MaterialsNews?

    /// A zip, in the held place, of the course as it lands, when that is not
    /// as the backup holds it: its materials have a new folder.
    private var ownZip: URL?

    /// The arrival's shelf change, planned and not yet written.
    private var shelfPlanned: (fileURL: URL, before: Data, after: Data)?

    // MARK: - Computed properties

    var courseURL: URL {
        return coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
    }

    /// No safety archive: the course is not there (u7-5c).
    var isAnArrival: Bool {
        return archiveURL == nil
    }

    /// Restore from Archive's own key for a course from Archived.
    var stepActionKey: String {
        return fromArchived ? CourseRestorer.restoreArchivedAction : UndoRestoreBackupStep.actionKey
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        coursesDirectoryURL: URL,
        backupURL: URL,
        archiveURL: URL?,
        fromArchived: Bool = false
    ) {
        self.fromArchived = fromArchived
        if fromArchived {
            self.archiveMove = UndoArchiveMove(
                archiveURL: backupURL, workingFolderURL: coursesDirectoryURL.deletingLastPathComponent()
            )
        } else {
            self.archiveMove = nil
        }
        self.courseCode = courseCode
        self.coursesDirectoryURL = coursesDirectoryURL
        self.workingFolderURL = coursesDirectoryURL.deletingLastPathComponent()
        self.backupURL = backupURL
        self.archiveURL = archiveURL
    }

    // MARK: - Functions

    /// Writes the step's begin: called once the backup is unpacked,
    /// checked and its pictures are in (the swap's `beforeTheSwap`, after
    /// the refusals), before the record goes `swapping` and before the
    /// first move. Throws, with nothing moved, when the step cannot be
    /// made.
    func begin() throws {
        let root: URL = workingFolderURL
        guard let payload, let unpacked else {
            throw RestoreSwap.Failure.unreadable(UndoReplaceContents.contentsDifferReason)
        }
        defer {
            letGoOfTheShelf()
        }
        // Set once the list is asked: before it, the step's own planning
        // keeps its own words.
        var askedTheList: Bool = false
        do {
            materials = try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL)
            materialsNews = materials?.news
            if fromArchived, materials == nil,
               let kept = MaterialsComingBack.folderKept(besideTheCourseUnpackedAt: payload, goingTo: courseURL) {
                archiveMove = nil
                materialsNews = .archiveKept(kept)
            }
            if let materials, materials.isInstead {
                ownZip = try CourseRestorer.holdTheCourseAsItLands(payload, workingFolderURL: root)
            }
            var ops: [UndoOp] = []
            var blobs: [Data] = []
            if isAnArrival {
                (ops, blobs) = try planTheArrival(root: root, payload: payload, unpacked: unpacked)
            } else {
                let op: UndoOp
                (op, blobs) = try planTheOp(root: root, payload: payload, unpacked: unpacked)
                ops.append(op)
            }
            if let archiveMove {
                ops.append(try archiveMove.plan())
            }
            if let materials {
                guard let backupRelative = UndoPlacePath.relative(of: backupURL.path, under: root),
                      case .file(let identity) = UndoFileIdentity.read(atPath: backupURL.path) else {
                    throw JournaledStepError.couldNotRecordTheStep
                }
                let zip: String = archiveMove?.heldPath ?? backupRelative
                if let planned = try materials.op(workingFolder: root, heldBy: zip, identity: identity) {
                    ops.append(planned.op)
                    blobs.append(planned.blob)
                }
            }
            var draft: UndoOpsDraft = UndoOpsDraft(
                action: UndoAction(key: stepActionKey, arguments: [:]),
                madeBy: "menu",
                workingFolderURL: root,
                workingFolderPath: FolderIdentity.canonicalPath(root.path),
                course: courseCode,
                section: nil,
                actionClass: "A",
                holds: "course",
                ops: ops,
                blobs: blobs
            )
            draft.picturesToHold = picturesOfASmallBackup()
            askedTheList = true
            let journal: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: root)
            self.journal = journal
            let begun: Int = try JournaledWrite.beginOps(draft, in: journal)
            seq = begun
            stepID = "\(try journal.computerID())-\(begun)"
            try writeTheShelf()
            try archiveMove?.make()
            try materials?.put()
        } catch {
            materials?.takeAway()
            letGoOfLeftOut()
            if seq != nil {
                // Begun, and the shelf could not be written: the restore
                // does not go ahead and `finish` closes the step.
                throw error
            }
            if !askedTheList {
                throw error
            }
            // The list's raw answer as the section's step maps it (the
            // int26 sweep, MEDIUM 1): its lock held is `theListIsBusy`,
            // a step of this course left part way
            // `anotherChangeIsUnderWay`, anything else
            // `couldNotRecordTheStep`, never Cocoa's "error 5".
            let refusal: Error = UndoRestoreSectionStep.refusal(for: error)
            if let stepError = refusal as? JournaledStepError, stepError == .couldNotRecordTheStep {
                // As the other doors' trail says it (JournaledWrite.perform).
                UndoTrailHook.couldNotRecordLine?(
                    stepActionKey, courseCode, nil, .nothingWasChanged, UndoTrailHook.word(for: error)
                )
            }
            throw refusal
        }
    }

    /// An arrival's ops (u7-5c): the `createTree` held by the backup where
    /// it is, and the shelf's record, decided inside the shelf's lock,
    /// which is held until the shelf is written.
    private func planTheArrival(root: URL, payload: URL, unpacked: URL) throws -> (ops: [UndoOp], blobs: [Data]) {
        let path: String = "courses/" + courseCode
        guard case .tree(let listing, _) = UndoTreeReading.read(at: payload, rule: UndoTreeListing.Rule.forPlace(path)),
              let zipRelative = UndoPlacePath.relative(of: (ownZip ?? backupURL).path, under: root),
              case .file(let zipIdentity) = UndoFileIdentity.read(atPath: (ownZip ?? backupURL).path) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        var op: UndoOp = UndoOp.tree(.createTree, path: path, listing: listing)
        op.blobs = [listing.sha]
        op.heldBy = UndoHeldBy(zip: zipRelative, identity: zipIdentity, inZip: inZip(payload: payload, unpacked: unpacked))
        var ops: [UndoOp] = [op]
        for shelfOp in try planTheShelf(root: root) {
            ops.append(shelfOp)
        }
        return (ops: ops, blobs: [listing.data])
    }

    /// The shelf's record of the arrival, as every arrival with no group
    /// is filed (by its school year), one `editJSON` per member that changes.
    /// No shelf file, or nothing to change: none. A shelf that cannot be
    /// read: none, and the shelf's line saying it was not changed.
    private func planTheShelf(root: URL) throws -> [UndoOp] {
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        if !FileManager.default.fileExists(atPath: fileURL.path) {
            return []
        }
        shelfLock = ReferenceShelfStore.HeldLock(on: fileURL.deletingLastPathComponent())
        let decision: ReferenceShelfStore.Decision = ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL) { arrangement in
            ReferenceShelfStore.placeArrival(of: courseCode, inMadeGroup: nil, in: &arrangement)
            return nil
        }
        switch decision {
        case .refused(let sentence):
            ReferenceShelfStore.noteArrivalNotRecorded(of: courseCode, sentence: sentence)
            return []
        case .unchanged:
            return []
        case .write(let newData, let oldData, _):
            guard let oldData,
                  let shelfPath = UndoPlacePath.relative(of: fileURL.path, under: root),
                  let members = ReferenceShelfStore.memberChanges(from: oldData, to: newData),
                  !members.changes.isEmpty else {
                throw JournaledStepError.couldNotRecordTheStep
            }
            var ops: [UndoOp] = []
            for member in members.changes {
                ops.append(UndoOp.editJSON(path: shelfPath, keyPath: member.keyPath, before: member.before, after: member.after))
            }
            shelfPlanned = (fileURL: fileURL, before: oldData, after: members.bytes)
            return ops
        }
    }

    /// Writes the arrival's shelf change once the step is begun, still in
    /// the shelf's lock, before the `swapping` record.
    private func writeTheShelf() throws {
        guard let planned = shelfPlanned else {
            return
        }
        try planned.after.write(to: planned.fileURL, options: [.atomic])
        shelfWritten = planned
        shelfPlanned = nil
    }

    /// Puts the shelf back as it was when the arrival did not go ahead,
    /// if it still holds what the arrival wrote.
    private func putTheShelfBack() {
        guard let written = shelfWritten else {
            return
        }
        let lock: ReferenceShelfStore.HeldLock = ReferenceShelfStore.HeldLock(on: written.fileURL.deletingLastPathComponent())
        defer {
            lock.release()
        }
        if (try? Data(contentsOf: written.fileURL)) == written.after {
            try? written.before.write(to: written.fileURL, options: [.atomic])
        }
        shelfWritten = nil
    }

    private func letGoOfTheShelf() {
        shelfLock?.release()
        shelfLock = nil
        shelfPlanned = nil
    }

    /// The backup's place inside its zip: the folder the unpack found.
    private func inZip(payload: URL, unpacked: URL) -> String {
        if ownZip != nil {
            return payload.lastPathComponent
        }
        if payload.standardizedFileURL.path != unpacked.standardizedFileURL.path {
            return payload.lastPathComponent
        }
        return ""
    }

    /// The `replaceContents` and its two listings, the leftOut zip made.
    private func planTheOp(root: URL, payload: URL, unpacked: URL) throws -> (op: UndoOp, blobs: [Data]) {
        guard let archiveURL,
              let listingBefore = UndoReplaceContents.listing(ofCourseAt: courseURL),
              let listingAfter = UndoReplaceContents.listing(ofCourseAt: payload),
              let archiveRelative = UndoPlacePath.relative(of: archiveURL.path, under: root),
              let zipRelative = UndoPlacePath.relative(of: (ownZip ?? backupURL).path, under: root),
              case .file(let archiveIdentity) = UndoFileIdentity.read(atPath: archiveURL.path),
              case .file(let zipIdentity) = UndoFileIdentity.read(atPath: (ownZip ?? backupURL).path) else {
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
        let inZip: String = inZip(payload: payload, unpacked: unpacked)
        let before: UndoContentsSide = UndoContentsSide(
            zip: archiveRelative, identity: archiveIdentity, inZip: courseURL.lastPathComponent, listingSha: listingBefore.sha
        )
        let after: UndoContentsSide = UndoContentsSide(
            zip: ownZip == nil ? archiveMove?.heldPath ?? zipRelative : zipRelative, identity: zipIdentity, inZip: inZip, listingSha: listingAfter.sha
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

    /// Whether a step is an arrival from Backups (u7-5c): this action's
    /// `createTree` held by a zip at a course's own folder.
    static func isAnArrival(_ step: UndoStep) -> Bool {
        if step.action?.key != actionKey {
            return false
        }
        for op in step.ops where op.knownKind == .createTree && op.heldBy != nil {
            if let path = op.path, path.hasPrefix("courses/"), !path.dropFirst("courses/".count).contains("/") {
                return true
            }
        }
        return false
    }

    /// Closes the step by what the restore did: `applied` once every move
    /// was made; `failed` when it left the course as it was (nothing
    /// moved); `interrupted`, set aside by the restore, when it stopped
    /// part way, as every other step in flight in the course is
    /// (`UndoRestoreSetAside`). While Undo is not live, no list will ever
    /// release the leftOut zip, so it is deleted at once.
    func finish(restored: Bool, stoppedPartWay: Bool) {
        guard let seq, let journal else {
            letGoOfLeftOut()
            return
        }
        if restored {
            JournaledWrite.finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal)
            if shelfWritten != nil {
                ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
                shelfWritten = nil
            }
            return
        }
        archiveMove?.putBack()
        if stoppedPartWay {
            let wait: Double = UndoSwitch.finishWaitSeconds
            let line: UndoEventLine = UndoEventLine(
                seq: seq, event: .interrupted, phase: .begin, reason: UndoRestoreSetAside.reason, paths: ["courses/" + courseCode]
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
        putTheShelfBack()
        materials?.takeAway()
        JournaledWrite.finish(seq: seq, with: .failed, phase: .begin, reason: "actionStopped", in: journal)
        letGoOfLeftOut()
    }

    /// Deletes the zips the step made while no step names them.
    private func letGoOfLeftOut() {
        if let ownZip {
            try? FileManager.default.removeItem(at: ownZip)
        }
        ownZip = nil
        if let leftOutZip {
            try? FileManager.default.removeItem(at: leftOutZip)
        }
        leftOutZip = nil
    }
}

import Foundation

/// The steps made with no working folder open join the first folder opened
/// (#899 M5, ruling Round 27 number 4: "When no working folder is opened the
/// undo stack must be maintained and usable. It can then be appended to the
/// next working folder opened.").
///
/// Every applied step of the no-folder list (`undo/no-folder/`) is moved, in
/// order, newest last, onto the folder's list: a `begin` (the step with the
/// folder's `workingFolder` and the folder list's next number, and a
/// `movedFrom` naming where it came from) and an `applied`, as a new change
/// is written, so the folder's own Redo is dropped. Then one `cleared` line
/// (reason `handedOver`) on the no-folder list. Both lists' locks are held,
/// the no-folder list's first, always, so two windows opening at once give
/// the steps to one folder only. A hand-over stopped between the two is
/// settled by the next: a step whose `movedFrom` is already on the folder's
/// list is passed over. An undone (Redo-only) no-folder step is not moved:
/// the clearing drops it, as a new change drops Redo.
nonisolated enum UndoNoFolderHandOver {

    // MARK: - Functions

    /// Moves the no-folder list's applied steps onto the list of the working
    /// folder at `root`, and answers how many were moved. Touches nothing,
    /// and makes no folder identifier, when the no-folder list holds no step.
    @discardableResult
    static func handOver(toWorkingFolderAt root: URL, from noFolder: UndoJournal = UndoJournalLocation.noFolderJournal()) throws -> Int {
        if !FileManager.default.fileExists(atPath: noFolder.folderURL.path) {
            return 0
        }
        if try noFolder.read().stepsOnTheList.isEmpty {
            return 0
        }
        let computerID: String = try noFolder.computerID()
        var moved: Int = 0
        try noFolder.withLock { (noFolderWriter: UndoJournalWriter) in
            var applied: [UndoStepRecord] = []
            var anyOnTheList: Bool = false
            for record in noFolderWriter.fold.stepsOnTheList {
                anyOnTheList = true
                if record.phase == .done && record.isReadable {
                    applied.append(record)
                }
            }
            if !anyOnTheList {
                return
            }
            if !applied.isEmpty {
                moved = try UndoNoFolderHandOver.append(
                    applied, from: noFolder, markedWith: computerID, toWorkingFolderAt: root
                )
            }
            if moved > 0 {
                var actionKeys: [String] = []
                for record in applied {
                    actionKeys.append(record.step.action?.key ?? "no action")
                }
                ActivityTrail.note(.undoMovedChangesMadeWithNoFolderOpen, handedOverLine(actionKeys: actionKeys))
            }
            if UndoKillPoints.stopsHere(.afterTheHandOverAppended) {
                throw UndoNoFolderHandOverError.stoppedByATest
            }
            let clearing: UndoEventLine = UndoEventLine(
                seq: noFolderWriter.fold.highestSeq, event: .cleared, reason: UndoClearing.handedOver.rawValue
            )
            try noFolderWriter.append(clearing)
        }
        return moved
    }

    /// The trail line of a hand-over that moved steps (#899 M6, Round 30):
    /// how many, and their action keys in order, so M5's two set-aside
    /// cases (an undone no-folder step dropped, the folder's own Redo cut)
    /// can be read from a report. Never page text.
    static func handedOverLine(actionKeys: [String]) -> String {
        var keys: String = ""
        for key in actionKeys {
            if !keys.isEmpty {
                keys += ", "
            }
            keys += key
        }
        let noun: String = actionKeys.count == 1 ? "change" : "changes"
        return "the undo list moved \(actionKeys.count) \(noun) made with no working folder open onto the list of the "
            + "folder just opened (\(keys))"
    }

    /// Appends each step of `applied` to the folder's list under its lock,
    /// passing over any already moved there, and makes the lines durable
    /// before the lock is let go.
    private static func append(
        _ applied: [UndoStepRecord], from noFolder: UndoJournal, markedWith computerID: String, toWorkingFolderAt root: URL
    ) throws -> Int {
        let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
        let folderList: UndoJournal = UndoJournalLocation.journal(forWorkingFolderID: folderID)
        let pathAtTheTime: String = FolderIdentity.canonicalPath(root.path)
        var moved: Int = 0
        try folderList.withLock { (folderWriter: UndoJournalWriter) in
            var alreadyMoved: Set<String> = []
            for (_, record) in folderWriter.fold.records {
                if let mark = record.movedFrom {
                    alreadyMoved.insert(mark)
                }
            }
            for record in applied {
                let mark: String = computerID + "/" + String(record.step.seq)
                if alreadyMoved.contains(mark) {
                    continue
                }
                for op in record.step.ops {
                    for sha in op.blobs ?? [] {
                        if let content = noFolder.readBlob(sha: sha) {
                            try folderWriter.writeBlob(content)
                        }
                    }
                }
                let seq: Int = folderWriter.fold.highestSeq + 1
                var step: UndoStep = record.step
                step.seq = seq
                step.workingFolder = UndoWorkingFolder(id: folderID, pathAtTheTime: pathAtTheTime)
                try folderWriter.append(UndoEventLine(seq: seq, event: .begin, step: step, process: folderList.process, movedFrom: mark))
                JournaledWrite.dropTheRedoBranch(below: seq, folderWriter)
                try folderWriter.append(UndoEventLine(seq: seq, event: .applied))
                moved += 1
            }
            try folderWriter.sync()
        }
        return moved
    }
}

/// Why a hand-over stopped.
nonisolated enum UndoNoFolderHandOverError: Error, Equatable {
    /// A test stopped it at a kill point, as a process that died there.
    case stoppedByATest
}

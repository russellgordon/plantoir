import Foundation

/// The folder leg of a deploy step (#1071 D4b): a `folderDeploy` op judged
/// and moved. Each file the op names has two places, the destination and
/// the step's held place (`keptIn`), and two sides:
///
/// - as the deploy left it (after): the destination holds the deploy's
///   file (`written`, or nothing when the deploy removed it) and the held
///   place holds the file it replaced (`keptFiles`, or nothing when it
///   added it);
/// - as before the deploy (before): the destination holds the replaced
///   file (or nothing) and the held place holds the deploy's file (or
///   nothing), kept there so Redo has it.
///
/// Undo exchanges each file from after to before, then removes the folders
/// the deploy added, deepest first, when they are empty; Redo exchanges
/// back. Each file is judged and moved on its own, so a move cut off part
/// way leaves every file on one side or the other, and the move either way
/// finishes or reverses it. A file on neither side is a change since. A
/// destination that is not there at all (its disk not connected) cannot be
/// told, never a change since.
nonisolated enum UndoFolderDeploy {

    /// What one place holds: nothing, a file with this SHA-256, or
    /// something that is not that (a folder, a link, an unreadable file).
    enum Holding: Equatable {
        case nothing
        case file(String)
        case somethingElse
    }

    enum Verdict: Equatable {
        /// Every file is on the side it leaves: the move can go in.
        case canMove
        /// Every file is already on the side wanted.
        case alreadyThere
        /// This file (a path inside the destination) is on neither side.
        case changedSince(path: String)
        /// The destination could not be read (not connected).
        case cannotTell
    }

    /// Where an exchange can be stopped by a test, as a process killed
    /// there would stop: no reversal, no tidying.
    enum ExchangeStop: Equatable {
        /// Both copies are whole under their temporary names; nothing
        /// renamed yet.
        case afterTheCopies
        /// The destination holds its new file; the held place not yet.
        case afterTheFirstRename
        /// The settle of a leftover is about to rename the held place's
        /// copy in; a stop here stands for that rename refused.
        case atTheSettleRename
    }

    /// What a cut-off exchange left for one file, and what settles it.
    enum Leftover: Equatable {
        /// No temporary copy beside either place.
        case none
        /// The places are a side already: each temporary copy is a spare.
        case removeTheCopies
        /// The destination holds its new file; the copy beside the held
        /// place is renamed into it.
        case renameTheCopyIntoTheHeldPlace
        /// The destination holds its new file and the held place a second
        /// copy of it, where the side wants nothing: that copy goes.
        case removeTheHeldDuplicate
        /// Not something an exchange leaves: judged as it stands.
        case notAnExchange
    }

    // MARK: - Stored properties

    /// Answers true to stop the exchange of this destination file at that
    /// point. Set only by tests.
    static let stopsAtSeam: UndoSeam<(@Sendable (ExchangeStop, URL) -> Bool)?> = UndoSeam(nil)

    /// The start of a temporary copy's name, beside the place it goes to.
    static let copyPrefix: String = ".plantoir-exchange-"

    // MARK: - Computed properties

    /// `stopsAtSeam`'s value, read and written under its lock.
    static var stopsAt: (@Sendable (ExchangeStop, URL) -> Bool)? {
        get {
            return stopsAtSeam.value
        }
        set {
            stopsAtSeam.value = newValue
        }
    }

    // MARK: - Functions

    /// Every file path the op names, kept and written together, sorted.
    static func filePaths(of op: UndoOp) -> [String] {
        var paths: Set<String> = []
        for (path, _) in op.keptFiles ?? [:] {
            paths.insert(path)
        }
        for (path, _) in op.written ?? [:] {
            paths.insert(path)
        }
        return paths.sorted()
    }

    /// What the destination and the held place hold for `path` on one side.
    static func side(of op: UndoOp, path: String, afterTheDeploy: Bool) -> (destination: Holding, kept: Holding) {
        var deployed: Holding = .nothing
        if let sha = op.written?[path] {
            deployed = .file(sha)
        }
        var replaced: Holding = .nothing
        if let sha = op.keptFiles?[path] {
            replaced = .file(sha)
        }
        if afterTheDeploy {
            return (destination: deployed, kept: replaced)
        }
        return (destination: replaced, kept: deployed)
    }

    /// What `url` holds now.
    static func holding(at url: URL) -> Holding {
        var isFolder: ObjCBool = false
        let values: URLResourceValues? = try? url.resourceValues(forKeys: [.isSymbolicLinkKey])
        if values?.isSymbolicLink == true {
            return .somethingElse
        }
        if !FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
            return .nothing
        }
        if isFolder.boolValue {
            return .somethingElse
        }
        guard let sha = UndoHash.sha256(ofFileAt: url) else {
            return .somethingElse
        }
        return .file(sha)
    }

    /// The held place's folder, inside the working folder.
    static func keptPlace(of op: UndoOp, root: URL) -> URL? {
        guard let keptIn = op.keptIn, UndoHeldByZip.isInTheHeldPlace(keptIn) else {
            return nil
        }
        return URL(fileURLWithPath: UndoPlacePath.join(root: root.path, relative: keptIn), isDirectory: true)
    }

    /// Whether the destination folder itself is there.
    static func destinationIsThere(_ op: UndoOp) -> Bool {
        guard let destination = op.destination else {
            return false
        }
        var isFolder: ObjCBool = false
        return FileManager.default.fileExists(atPath: destination, isDirectory: &isFolder) && isFolder.boolValue
    }

    /// The op's state: `.after` as the deploy left it, `.before` as before
    /// it, `.cannotTell` when the destination is not there, else `.neither`.
    static func state(of op: UndoOp, root: URL) -> UndoOpState {
        switch verdict(op, direction: .backward, root: root) {
        case .canMove:
            return .after
        case .alreadyThere:
            return .before
        case .cannotTell:
            return .cannotTell
        case .changedSince:
            return .neither
        }
    }

    /// The op judged for a move this way.
    static func verdict(_ op: UndoOp, direction: UndoDirection, root: URL) -> Verdict {
        guard UndoDeployStep.folderShapeIsKnown(op), let destination = op.destination,
              let kept = keptPlace(of: op, root: root) else {
            return .cannotTell
        }
        if !destinationIsThere(op) {
            return .cannotTell
        }
        let leavingAfter: Bool = direction == .backward
        var everyOneThere: Bool = true
        var anyToMove: Bool = false
        for path in filePaths(of: op) {
            let destinationURL: URL = URL(fileURLWithPath: destination).appendingPathComponent(path)
            let keptURL: URL = kept.appendingPathComponent(path)
            // Judged as a cut-off exchange's leftovers will be once settled
            // (review of D4b, MEDIUM 1); nothing is written by a reading.
            let settled = settledHoldings(of: op, path: path, destination: destinationURL, kept: keptURL)
            let atDestination: Holding = settled.destination
            let atKept: Holding = settled.kept
            let leaving = side(of: op, path: path, afterTheDeploy: leavingAfter)
            let wanted = side(of: op, path: path, afterTheDeploy: !leavingAfter)
            if atDestination == wanted.destination && atKept == wanted.kept {
                continue
            }
            everyOneThere = false
            if atDestination == leaving.destination && atKept == leaving.kept {
                anyToMove = true
                continue
            }
            return .changedSince(path: path)
        }
        if everyOneThere || !anyToMove {
            return .alreadyThere
        }
        return .canMove
    }

    /// The temporary copy's place beside `url`, on `url`'s own disk.
    static func copyPlace(beside url: URL) -> URL {
        return url.deletingLastPathComponent().appendingPathComponent(copyPrefix + url.lastPathComponent)
    }

    /// What a cut-off exchange left for `path`, read without writing. An
    /// exchange (below) copies each file beside the place it goes to, then
    /// renames the destination's copy in, then the held place's; so the
    /// only states it leaves are a side with spare copies, or the
    /// destination done with the held place's copy (or a duplicate) still
    /// to go in.
    static func leftover(of op: UndoOp, path: String, destination: URL, kept: URL) -> Leftover {
        let destinationCopy: URL = copyPlace(beside: destination)
        let keptCopy: URL = copyPlace(beside: kept)
        let manager: FileManager = FileManager.default
        let anyCopy: Bool = manager.fileExists(atPath: destinationCopy.path) || manager.fileExists(atPath: keptCopy.path)
        let atDestination: Holding = holding(at: destination)
        let atKept: Holding = holding(at: kept)
        let after = side(of: op, path: path, afterTheDeploy: true)
        let before = side(of: op, path: path, afterTheDeploy: false)
        let isASide: Bool = (atDestination == after.destination && atKept == after.kept)
            || (atDestination == before.destination && atKept == before.kept)
        if isASide {
            return anyCopy ? .removeTheCopies : .none
        }
        let keptCopyHolds: Holding = holding(at: keptCopy)
        if case .file = keptCopyHolds {
            if (atDestination == after.destination && keptCopyHolds == after.kept)
                || (atDestination == before.destination && keptCopyHolds == before.kept) {
                return .renameTheCopyIntoTheHeldPlace
            }
        }
        if atKept == atDestination, atDestination != .nothing,
           (atDestination == after.destination && after.kept == .nothing)
            || (atDestination == before.destination && before.kept == .nothing) {
            return .removeTheHeldDuplicate
        }
        return .notAnExchange
    }

    /// What the two places will hold once `leftover` is settled.
    static func settledHoldings(of op: UndoOp, path: String, destination: URL, kept: URL) -> (destination: Holding, kept: Holding) {
        let atDestination: Holding = holding(at: destination)
        switch leftover(of: op, path: path, destination: destination, kept: kept) {
        case .renameTheCopyIntoTheHeldPlace:
            return (destination: atDestination, kept: holding(at: copyPlace(beside: kept)))
        case .removeTheHeldDuplicate:
            return (destination: atDestination, kept: .nothing)
        case .none, .removeTheCopies, .notAnExchange:
            return (destination: atDestination, kept: holding(at: kept))
        }
    }

    /// What settling one file's leftover came to.
    enum SettleAnswer: Equatable {
        /// Nothing was left to settle.
        case nothing
        /// The leftover was settled.
        case repaired
        /// The held place's copy could not be renamed in: it may be the
        /// only copy of the teacher's replaced file, so nothing may go on
        /// (review of D4b's fix, FL1).
        case couldNotRepair
    }

    /// How one file's exchange went (#1111 part a2).
    enum ExchangeResult: Equatable, Sendable {
        /// Both sides went in.
        case exchanged
        /// Refused, the file left whole on the side it started from.
        case refused
        /// Refused, and putting the destination back was refused too: the
        /// file is part moved, each of its contents whole where `leftover`
        /// finds it.
        case leftPartWay
    }

    /// How a move of a deploy's folder went (#1111 part a2).
    enum MoveResult: Equatable, Sendable {
        case moved
        /// Refused at `path`; every file on the side it started from.
        case refused(path: String)
        /// Refused at `path`, and a put-back or an exchange-back refused
        /// too: the folder is part moved.
        case leftPartWay(path: String)
    }

    /// Settles what a cut-off exchange left for `path` (in the list's lock,
    /// before a move).
    @discardableResult
    static func settleTheLeftover(of op: UndoOp, path: String, destination: URL, kept: URL) -> SettleAnswer {
        let manager: FileManager = FileManager.default
        let destinationCopy: URL = copyPlace(beside: destination)
        let keptCopy: URL = copyPlace(beside: kept)
        switch leftover(of: op, path: path, destination: destination, kept: kept) {
        case .none, .notAnExchange:
            return .nothing
        case .removeTheCopies:
            try? manager.removeItem(at: destinationCopy)
            try? manager.removeItem(at: keptCopy)
        case .renameTheCopyIntoTheHeldPlace:
            if stopsAt?(.atTheSettleRename, destination) == true || !renameInPlace(keptCopy, onto: kept) {
                return .couldNotRepair
            }
            try? manager.removeItem(at: destinationCopy)
        case .removeTheHeldDuplicate:
            try? manager.removeItem(at: kept)
            try? manager.removeItem(at: destinationCopy)
            try? manager.removeItem(at: keptCopy)
        }
        return .repaired
    }

    /// Moves every file of the op this way, then (going back) removes the
    /// folders the deploy added when empty. A cut-off exchange's leftovers
    /// are settled first, with one trail line naming the leg. A file
    /// already on the side wanted is left. On a failure every file moved is
    /// moved back and the path that failed is returned; nil when every file
    /// went in.
    static func move(_ op: UndoOp, direction: UndoDirection, root: URL, mover: UndoFolderMover = UndoFolderMover.standard) -> String? {
        switch moveSaying(op, direction: direction, root: root, mover: mover) {
        case .moved:
            return nil
        case .refused(let path), .leftPartWay(let path):
            return path
        }
    }

    /// `move`, saying whether a refusal left every file on the side it
    /// started from, or left the folder part moved (#1111 part a2): a
    /// put-back or an exchange-back refused too. Then the step must stay in
    /// flight, so no clean-up of the list deletes a held place that still
    /// holds the only copy of a file.
    static func moveSaying(_ op: UndoOp, direction: UndoDirection, root: URL, mover: UndoFolderMover = UndoFolderMover.standard) -> MoveResult {
        guard let destination = op.destination, let kept = keptPlace(of: op, root: root) else {
            return .refused(path: op.destination ?? "")
        }
        let destinationURL: URL = URL(fileURLWithPath: destination, isDirectory: true)
        let leavingAfter: Bool = direction == .backward
        if let refusedPath = settleEveryLeftover(of: op, destinationURL: destinationURL, kept: kept) {
            return .refused(path: refusedPath)
        }
        var moved: [String] = []
        for path in filePaths(of: op) {
            let atDestination: URL = destinationURL.appendingPathComponent(path)
            let atKept: URL = kept.appendingPathComponent(path)
            let wanted = side(of: op, path: path, afterTheDeploy: !leavingAfter)
            if holding(at: atDestination) == wanted.destination && holding(at: atKept) == wanted.kept {
                continue
            }
            let exchanged: ExchangeResult = exchange(atDestination, atKept, mover: mover)
            if exchanged != .exchanged {
                // Every earlier file is exchanged back; one that will not go
                // back leaves the folder part moved (review of #1111 part a,
                // L4: its result was thrown away).
                var everyFileBack: Bool = exchanged == .refused
                var index: Int = moved.count - 1
                while index >= 0 {
                    let back: ExchangeResult = exchange(
                        destinationURL.appendingPathComponent(moved[index]), kept.appendingPathComponent(moved[index]), mover: mover
                    )
                    if back != .exchanged {
                        everyFileBack = false
                    }
                    index -= 1
                }
                if everyFileBack {
                    return .refused(path: path)
                }
                return .leftPartWay(path: path)
            }
            moved.append(path)
        }
        if direction == .backward {
            removeEmptyAddedFolders(of: op, in: destinationURL)
        } else {
            removeEmptyFoldersOfRemovedFiles(of: op, in: destinationURL)
        }
        return .moved
    }

    /// What the put-back of a step this process gave up on came to (#1111
    /// part a3).
    enum PutBackAnswer: Equatable, Sendable {
        /// Every file that can be verified is back where the move started;
        /// a file changed by hand since is left exactly where it is, and the
        /// settle that follows decides (`undo.rule.recovery`).
        case everyFileThatCanBeVerifiedIsBack
        /// A file would not go back: the deploy's folder named, the step
        /// left in flight.
        case notPutBack(folder: String)
        /// A file changed by hand whose teacher's old page is now only in
        /// the held place (a Redo that had moved it): the step is left in
        /// flight, so the held place is kept (Windows' fix D exception).
        case oldPageOnlyHeld(folder: String)
    }

    /// What the judged put-back of one op came to.
    struct JudgedPutBack: Equatable, Sendable {

        // MARK: - Stored properties

        /// `.moved` when every file that can be verified went back.
        var result: MoveResult
        /// The paths (inside the deploy's folder) on neither side: changed
        /// by hand since, never touched.
        var changedByHand: [String]
        /// How many files were exchanged back.
        var filesPutBack: Int = 0
    }

    /// Puts the op back this way FILE BY FILE (#1111 part a3, Windows'
    /// `PutBackEachFileJudged`): each file is judged by its content hash
    /// after its leftovers are settled; a file already on the side wanted is
    /// left; a file on the side the move was heading to is exchanged back;
    /// a file on neither side is the teacher's newer work and is never
    /// moved, overwritten or taken into the held place. A refusal stops at
    /// once and moves nothing back the other way, so a cause still there
    /// rewrites no file of the deploy's folder (review of part a2, L2).
    /// Shared so the recovery at the next start can call it (#1111 point 2).
    static func putBackEachFileJudged(_ op: UndoOp, direction: UndoDirection, root: URL, mover: UndoFolderMover) -> JudgedPutBack {
        guard let destination = op.destination, let kept = keptPlace(of: op, root: root) else {
            return JudgedPutBack(result: .refused(path: op.destination ?? ""), changedByHand: [])
        }
        let destinationURL: URL = URL(fileURLWithPath: destination, isDirectory: true)
        if let refusedPath = settleEveryLeftover(of: op, destinationURL: destinationURL, kept: kept) {
            return JudgedPutBack(result: .refused(path: refusedPath), changedByHand: [])
        }
        let leavingAfter: Bool = direction == .backward
        var changedByHand: [String] = []
        var putBack: Int = 0
        for path in filePaths(of: op) {
            let atDestination: URL = destinationURL.appendingPathComponent(path)
            let atKept: URL = kept.appendingPathComponent(path)
            let holdsAtDestination: Holding = holding(at: atDestination)
            let holdsAtKept: Holding = holding(at: atKept)
            let wanted = side(of: op, path: path, afterTheDeploy: !leavingAfter)
            let leaving = side(of: op, path: path, afterTheDeploy: leavingAfter)
            if holdsAtDestination == wanted.destination && holdsAtKept == wanted.kept {
                continue
            }
            if holdsAtDestination != leaving.destination || holdsAtKept != leaving.kept {
                changedByHand.append(path)
                continue
            }
            if exchange(atDestination, atKept, mover: mover) != .exchanged {
                if putBack == 0 {
                    return JudgedPutBack(result: .refused(path: path), changedByHand: changedByHand)
                }
                return JudgedPutBack(result: .leftPartWay(path: path), changedByHand: changedByHand)
            }
            putBack += 1
        }
        if direction == .backward {
            removeEmptyAddedFolders(of: op, in: destinationURL)
        } else {
            removeEmptyFoldersOfRemovedFiles(of: op, in: destinationURL)
        }
        return JudgedPutBack(result: .moved, changedByHand: changedByHand, filesPutBack: putBack)
    }

    /// The first file changed by hand whose teacher's old page (the op's
    /// kept bytes for it) is now only in the held place, though the move
    /// started with it in the deploy's folder (a Redo cut part way):
    /// releasing the held place would delete it. Nil when there is none.
    static func fileWhoseOldPageIsOnlyHeld(_ op: UndoOp, startedFromBefore: Bool, root: URL, changedByHand: [String]) -> String? {
        guard startedFromBefore, let kept = keptPlace(of: op, root: root), let keptFiles = op.keptFiles else {
            return nil
        }
        for path in changedByHand {
            guard let sha = keptFiles[path] else {
                continue
            }
            if holding(at: kept.appendingPathComponent(path)) == .file(sha) {
                return path
            }
        }
        return nil
    }

    /// Settles every file's cut-off exchange, with one trail line; the path
    /// whose leftover could not be settled, or nil.
    static func settleEveryLeftover(of op: UndoOp, destinationURL: URL, kept: URL) -> String? {
        var repaired: Int = 0
        for path in filePaths(of: op) {
            let answer: SettleAnswer = settleTheLeftover(
                of: op, path: path, destination: destinationURL.appendingPathComponent(path),
                kept: kept.appendingPathComponent(path)
            )
            if answer == .repaired {
                repaired += 1
            }
            if answer == .couldNotRepair {
                if repaired > 0 {
                    noteTheLeftoversRepaired(repaired)
                }
                noteALeftoverNotRepaired()
                return path
            }
        }
        if repaired > 0 {
            noteTheLeftoversRepaired(repaired)
        }
        return nil
    }

    /// Before a step this process gave up on part way is settled (#1111
    /// parts a2 and a3): every folder it was moving goes back to the side
    /// the move started from, each file judged on its own
    /// (`putBackEachFileJudged`), so no spare copy stays in the deploy's
    /// folder and no page changed by hand since is moved. `state` alone
    /// reads a part-moved folder as moved, so a settle that trusted it would
    /// close a given-up Redo as redone.
    static func putBackTheMovesGivenUp(of record: UndoStepRecord, root: URL, mover: UndoFolderMover) -> PutBackAnswer {
        var filesPutBack: Int = 0
        return putBackEveryFolder(of: record, root: root, mover: mover, filesPutBack: &filesPutBack)
    }

    /// What the next start did with a move a closed process left cut off.
    struct CutOffAnswer: Equatable, Sendable {

        // MARK: - Stored properties

        var answer: PutBackAnswer
        /// How many files that had taken effect were put back; the settle
        /// that follows records the step rolled back when there were any.
        var filesPutBack: Int
    }

    /// An Undo or Redo of a deploy's folder whose process was closed part
    /// way (#1111 part b, `undo.rule.recovery`), judged FILE BY FILE by
    /// content hash, never by the folder's one state: when every file of
    /// every folder op reached the side the move was heading to, only the
    /// leftover copies are settled and the settle records it made; else
    /// every folder goes back where the move started
    /// (`putBackEachFileJudged`: leftovers first, a file changed by hand
    /// never moved), and the settle records it not made, rolled back, or
    /// interrupted. A folder op whose deploy folder cannot be judged now
    /// (not there) is left to the settle, which leaves the step in flight.
    static func settleACutOffMove(of record: UndoStepRecord, root: URL, mover: UndoFolderMover) -> CutOffAnswer {
        let heading: UndoDirection
        switch record.phase {
        case .undoing:
            heading = .backward
        case .redoing:
            heading = .forward
        default:
            return CutOffAnswer(answer: .everyFileThatCanBeVerifiedIsBack, filesPutBack: 0)
        }
        var everyFileReached: Bool = true
        for op in record.step.ops where op.knownKind == .folderDeploy {
            let reached: Verdict = verdict(op, direction: heading, root: root)
            if reached == .cannotTell {
                return CutOffAnswer(answer: .everyFileThatCanBeVerifiedIsBack, filesPutBack: 0)
            }
            if reached != .alreadyThere {
                everyFileReached = false
            }
        }
        if everyFileReached {
            for op in record.step.ops where op.knownKind == .folderDeploy {
                guard let destination = op.destination, let kept = keptPlace(of: op, root: root) else {
                    continue
                }
                let destinationURL: URL = URL(fileURLWithPath: destination, isDirectory: true)
                if settleEveryLeftover(of: op, destinationURL: destinationURL, kept: kept) != nil {
                    return CutOffAnswer(answer: .notPutBack(folder: destination), filesPutBack: 0)
                }
            }
            return CutOffAnswer(answer: .everyFileThatCanBeVerifiedIsBack, filesPutBack: 0)
        }
        var filesPutBack: Int = 0
        let answer: PutBackAnswer = putBackEveryFolder(of: record, root: root, mover: mover, filesPutBack: &filesPutBack)
        return CutOffAnswer(answer: answer, filesPutBack: filesPutBack)
    }

    /// Every folder the step was moving back to the side the move started
    /// from, each file judged on its own; counts the files put back.
    static func putBackEveryFolder(of record: UndoStepRecord, root: URL, mover: UndoFolderMover, filesPutBack: inout Int) -> PutBackAnswer {
        let back: UndoDirection
        switch record.phase {
        case .undoing:
            back = .forward
        case .redoing:
            back = .backward
        default:
            return .everyFileThatCanBeVerifiedIsBack
        }
        let startedFromBefore: Bool = record.phase == .redoing
        for op in record.step.ops where op.knownKind == .folderDeploy {
            var folder: String = ""
            if let destination = op.destination {
                folder = destination
            }
            let judged: JudgedPutBack = putBackEachFileJudged(op, direction: back, root: root, mover: mover)
            filesPutBack += judged.filesPutBack
            switch judged.result {
            case .moved:
                break
            case .refused(let path), .leftPartWay(let path):
                return .notPutBack(folder: folder.isEmpty ? path : folder)
            }
            if fileWhoseOldPageIsOnlyHeld(op, startedFromBefore: startedFromBefore, root: root, changedByHand: judged.changedByHand) != nil {
                return .oldPageOnlyHeld(folder: folder)
            }
        }
        return .everyFileThatCanBeVerifiedIsBack
    }

    /// Whether a step moves a deploy's folder.
    static func movesAFolder(_ step: UndoStep) -> Bool {
        for op in step.ops where op.knownKind == .folderDeploy {
            return true
        }
        return false
    }

    /// Exchanges what `first` (in the destination) and `second` (in the
    /// held place) hold; either may hold nothing. All or nothing at a kill
    /// on any disk (review of D4b, MEDIUM 1): each file is first COPIED to
    /// a temporary name beside the place it goes to, on that place's own
    /// disk; only when both copies are whole is each renamed into place
    /// (one atomic rename, which replaces what was there), the destination
    /// first. Nothing is removed before its whole copy stands in its new
    /// place, so a kill leaves a side with spare copies, or the destination
    /// done and the held place's copy still to go in: `leftover` settles
    /// both.
    static func exchange(_ first: URL, _ second: URL, mover: UndoFolderMover = UndoFolderMover.standard) -> ExchangeResult {
        let manager: FileManager = FileManager.default
        let firstHolds: Bool = manager.fileExists(atPath: first.path)
        let secondHolds: Bool = manager.fileExists(atPath: second.path)
        let firstCopy: URL = copyPlace(beside: first)
        let secondCopy: URL = copyPlace(beside: second)
        do {
            try? manager.removeItem(at: firstCopy)
            try? manager.removeItem(at: secondCopy)
            if firstHolds {
                try manager.createDirectory(at: second.deletingLastPathComponent(), withIntermediateDirectories: true)
                try manager.copyItem(at: first, to: secondCopy)
            }
            if secondHolds {
                try manager.createDirectory(at: first.deletingLastPathComponent(), withIntermediateDirectories: true)
                try manager.copyItem(at: second, to: firstCopy)
            }
        } catch {
            try? manager.removeItem(at: firstCopy)
            try? manager.removeItem(at: secondCopy)
            return .refused
        }
        if stopsAt?(.afterTheCopies, first) == true {
            return .refused
        }
        if secondHolds {
            if !mover.rename(firstCopy, first) {
                try? manager.removeItem(at: firstCopy)
                try? manager.removeItem(at: secondCopy)
                return .refused
            }
        } else {
            if !mover.remove(first) {
                try? manager.removeItem(at: secondCopy)
                return .refused
            }
        }
        if stopsAt?(.afterTheFirstRename, first) == true {
            return .refused
        }
        // The destination is done; from here a failure leaves a leftover
        // `leftover` settles, never a lost file.
        if firstHolds {
            if mover.rename(secondCopy, second) {
                return .exchanged
            }
        } else if mover.remove(second) {
            return .exchanged
        }
        // The held place would not take its side (#1111): the destination
        // gets its own file back, so this file is left on the side it
        // started from and the move reports failure as before. A put-back
        // refused too leaves the file part moved (#1111 part a2).
        if putTheDestinationBack(first, from: secondCopy, destinationHeldAFile: firstHolds, mover: mover) {
            return .refused
        }
        return .leftPartWay
    }

    /// After an exchange's first rename went in and the held place's was
    /// refused: puts back what the destination held before. When it held a
    /// file, its only copy is `secondCopy` (beside the held place): copied
    /// whole beside the destination, renamed in, and only then removed.
    /// When it held nothing, what it holds now is a copy of the held file,
    /// which is still there, and is removed. A put-back refused removes
    /// nothing of the teacher's: when the copy beside the destination could
    /// not be made, the only copy of the destination's old file is
    /// `secondCopy`, in the held place; when the rename was refused, it is
    /// there and beside the destination too. Either way `leftover` reads the
    /// state as a cut after the first rename, and the move answers left part
    /// way (#1111 part a2), so the step stays in flight and no clean-up of
    /// the list deletes the held place; settling it moves the file back.
    static func putTheDestinationBack(_ first: URL, from secondCopy: URL, destinationHeldAFile: Bool, mover: UndoFolderMover) -> Bool {
        let manager: FileManager = FileManager.default
        if !destinationHeldAFile {
            return mover.remove(first)
        }
        let firstCopy: URL = copyPlace(beside: first)
        try? manager.removeItem(at: firstCopy)
        do {
            try manager.copyItem(at: secondCopy, to: firstCopy)
        } catch {
            // A copy that may be half written is never renamed in; the
            // only copy stays beside the held place.
            try? manager.removeItem(at: firstCopy)
            return false
        }
        if !mover.putBack(firstCopy, first) {
            return false
        }
        try? manager.removeItem(at: secondCopy)
        return true
    }

    /// One atomic rename of `copy` onto `place`, replacing what is there;
    /// both are in the same folder, so on the same disk.
    static func renameInPlace(_ copy: URL, onto place: URL) -> Bool {
        let result: Int32 = copy.withUnsafeFileSystemRepresentation { (from: UnsafePointer<CChar>?) -> Int32 in
            return place.withUnsafeFileSystemRepresentation { (to: UnsafePointer<CChar>?) -> Int32 in
                guard let from, let to else {
                    return -1
                }
                return rename(from, to)
            }
        }
        return result == 0
    }

    /// One trail line when a cut-off exchange's leftovers were settled
    /// (Round 30): the leg, never a path.
    static func noteTheLeftoversRepaired(_ files: Int) {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: JournaledStep.recordingAChange,
            step: "finishing a folder deploy's move that was cut off (\(files) file\(files == 1 ? "" : "s"))",
            about: UndoDeployOffer.deployActionKey, errorKind: nil,
            next: "The folder was set right; nothing was lost."
        )
        ActivityTrail.note(.actionMetAnError, line)
    }

    /// One trail line naming the file inside the deploy's folder that could
    /// not be written; the refusal itself names the folder (#899 Mac A
    /// review, H2).
    static func noteTheFileThatCouldNotBeWritten(_ path: String) {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: JournaledStep.recordingAChange,
            step: "could not write \(path) in a folder deploy's folder",
            about: UndoDeployOffer.deployActionKey, errorKind: nil,
            next: "Every file moved was moved back."
        )
        ActivityTrail.note(.actionMetAnError, line)
    }

    /// One trail line when a cut-off exchange's leftover could not be
    /// settled, so the move stopped (review of D4b's fix, FL1; Round 30).
    /// Names the leg, never the path.
    static func noteALeftoverNotRepaired() {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: JournaledStep.recordingAChange,
            step: "could not finish a folder deploy's move that was cut off",
            about: UndoDeployOffer.deployActionKey, errorKind: nil,
            next: "Nothing was moved; the files kept aside are still there."
        )
        ActivityTrail.note(.actionMetAnError, line)
    }

    /// Removes `folder` when it is empty but for a lone `.DS_Store` (a
    /// folder the teacher opened in Finder; review of D4b, LOW 1). `rmdir`
    /// never removes one holding anything else.
    static func removeIfEmpty(_ folder: URL) {
        var isFolder: ObjCBool = false
        guard FileManager.default.fileExists(atPath: folder.path, isDirectory: &isFolder), isFolder.boolValue else {
            return
        }
        let entries: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        if entries == [".DS_Store"] {
            try? FileManager.default.removeItem(at: folder.appendingPathComponent(".DS_Store"))
        }
        _ = folder.withUnsafeFileSystemRepresentation { (name: UnsafePointer<CChar>?) -> Int32 in
            guard let name else {
                return -1
            }
            return rmdir(name)
        }
    }

    /// Each folder the deploy added (the op's `added` entries that are
    /// folders), removed when it is empty, deepest first.
    static func removeEmptyAddedFolders(of op: UndoOp, in destination: URL) {
        let added: [String] = op.added ?? []
        var folders: [String] = []
        for path in added where op.written?[path] == nil {
            folders.append(path)
        }
        removeDeepestFirst(folders, in: destination)
    }

    /// Redo (review of D4b, LOW 2): the folders that held only files the
    /// deploy removed (rsync `--delete`) are removed again when empty,
    /// deepest first, never the destination itself.
    static func removeEmptyFoldersOfRemovedFiles(of op: UndoOp, in destination: URL) {
        var folders: Set<String> = []
        for (path, _) in op.keptFiles ?? [:] where op.written?[path] == nil {
            var parent: String = (path as NSString).deletingLastPathComponent
            while !parent.isEmpty && parent != "/" && parent != "." {
                folders.insert(parent)
                parent = (parent as NSString).deletingLastPathComponent
            }
        }
        removeDeepestFirst(Array(folders), in: destination)
    }

    /// Removes each folder when empty, the deepest first.
    static func removeDeepestFirst(_ folders: [String], in destination: URL) {
        var ordered: [String] = folders
        ordered.sort { (first: String, second: String) -> Bool in
            return first.count > second.count
        }
        for path in ordered {
            removeIfEmpty(destination.appendingPathComponent(path))
        }
    }
}

/// What renames and removes a folder deploy's files during an exchange
/// (#1111). Given to each list (`UndoJournal.folderMover`), the real one by
/// default, so a test can refuse one rename, removal or put-back of its own
/// list without changing anything shared.
nonisolated struct UndoFolderMover: Sendable, Equatable {

    // MARK: - Stored properties

    /// Which mover this is: two movers are the same when their names are
    /// (closures cannot be compared).
    let name: String

    /// One atomic rename of a whole copy onto its place, replacing what is
    /// there; true when it went in.
    let rename: @Sendable (URL, URL) -> Bool

    /// Removes a file; true when it is gone.
    let remove: @Sendable (URL) -> Bool

    /// The put-back's rename of the destination's own file back in.
    let putBack: @Sendable (URL, URL) -> Bool

    /// The real mover.
    static let standard: UndoFolderMover = UndoFolderMover(
        name: "standard",
        rename: { (copy: URL, place: URL) -> Bool in
            return UndoFolderDeploy.renameInPlace(copy, onto: place)
        },
        remove: { (place: URL) -> Bool in
            do {
                try FileManager.default.removeItem(at: place)
                return true
            } catch {
                return false
            }
        },
        putBack: { (copy: URL, place: URL) -> Bool in
            return UndoFolderDeploy.renameInPlace(copy, onto: place)
        }
    )

    // MARK: - Functions

    static func == (left: UndoFolderMover, right: UndoFolderMover) -> Bool {
        return left.name == right.name
    }
}

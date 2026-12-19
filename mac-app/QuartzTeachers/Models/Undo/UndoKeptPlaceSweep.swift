import Foundation
import Synchronization

/// #1071, Round 39 number 5 of 2026-12-12-RULINGS-pm (2026-12-18): the
/// folders a deploy's folder leg kept what it replaced in that belong to no
/// step are removed, silently, at the next start
/// (`shared-rules.json` → `undo.deployStep.folderLeg`, rows
/// `undo.keptPlaceSweepCases`).
///
/// A deploy stopped by Quit Anyway never writes its step and never runs its
/// own `removeKeptPlaces`, so its `deploy-<pid>-<uuid>` folder would stay in
/// the held place for good. At the first prune of each working folder in a
/// process (after its recovery, in the same hold: `UndoPruning.prune`),
/// every folder directly in the held place whose name starts `deploy-`,
/// that no step the journal still knows names in an op's `keptIn`, and
/// whose `<pid>` is not a process running on this computer, is removed.
/// Nothing else is ever removed: not a zip, not a `.plantoir-` file, not a
/// file or a symbolic link named `deploy-`, not anything in a subfolder,
/// and never anything outside the held place.
///
/// The sweep never waits for anything and never fails its prune.
nonisolated enum UndoKeptPlaceSweep {

    // MARK: - Nested types

    /// How the part of a kept folder's name after `deploy-` reads.
    enum NameReading: Equatable {
        /// The whole of it is a UUID: no `<pid>` (a dev build's leftover).
        case noProcess
        /// `<pid>-<UUID>` with `<pid>` decimal digits that fit a process id.
        case process(Int32)
        /// Anything else: `<x>-<UUID>` with `<x>` not decimal digits, or a
        /// name of neither shape. Kept.
        case notPlantoirs
    }

    // MARK: - Stored properties

    /// The lists already swept in this process, by their folder's path:
    /// one list per working folder (`UndoAppSeams.folderURL`), so this is
    /// "each working folder once".
    static let sweptLists: Mutex<Set<String>> = Mutex([])

    // MARK: - Functions

    /// Called by `UndoPruning.prune` inside the list's hold, after recovery.
    /// Sweeps the held place of the working folder this list belongs to the
    /// first time it is called for this list in this process; later calls do
    /// nothing. A list whose working folder cannot be reached now is not
    /// marked, so the first prune that reaches it sweeps it.
    static func sweepOnce(
        _ writer: UndoJournalWriter,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        processIsRunning: (Int32) -> Bool = UndoKeptPlaceSweep.processIsRunning
    ) {
        let listKey: String = writer.journal.folderURL.standardizedFileURL.path
        let alreadySwept: Bool = sweptLists.withLock { swept in
            return swept.contains(listKey)
        }
        if alreadySwept {
            return
        }
        // A line this version cannot read may name a kept folder: while the
        // list holds one, nothing is swept, as a line that cannot be read
        // protects what it names (batch 6's review, L1). Not marked, so a
        // later start sweeps once the line is gone.
        if writer.fold.unreadableLines > 0 || !writer.fold.barriers.isEmpty {
            return
        }
        guard let folder = workingFolder(of: writer.fold), let root = resolveRoot(folder) else {
            return
        }
        sweptLists.withLock { swept in
            swept.insert(listKey)
        }
        sweep(heldPlaceOf: root, keeping: keptFolderNames(in: writer.fold), processIsRunning: processIsRunning)
    }

    /// The working folder of the newest step the list knows that names one.
    static func workingFolder(of fold: UndoFold) -> UndoWorkingFolder? {
        var found: UndoWorkingFolder? = nil
        for seq in fold.orderedSeqs {
            if let record = fold.records[seq], let folder = record.step.workingFolder {
                found = folder
            }
        }
        return found
    }

    /// Every kept folder's name (lower case) that a step the list still
    /// knows names: on the list, in flight, closed but not yet pruned away,
    /// whatever its phase. Any op's `keptIn` counts, so an op of a kind this
    /// version cannot act on still keeps its folder.
    static func keptFolderNames(in fold: UndoFold) -> Set<String> {
        var names: Set<String> = []
        for seq in fold.orderedSeqs {
            guard let record = fold.records[seq] else {
                continue
            }
            for op in record.step.ops {
                guard let keptIn = op.keptIn, UndoHeldByZip.isInTheHeldPlace(keptIn) else {
                    continue
                }
                let name: String = String(keptIn.dropFirst(UndoHeldByZip.heldPlace.count + 1))
                names.insert(name.lowercased())
            }
        }
        return names
    }

    /// Removes each folder directly in `root`'s held place that the rule
    /// lets go, and nothing else.
    static func sweep(heldPlaceOf root: URL, keeping namedByAStep: Set<String>, processIsRunning: (Int32) -> Bool) {
        let heldPlace: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        guard isARealFolder(heldPlace.path),
              let names = try? FileManager.default.contentsOfDirectory(atPath: heldPlace.path) else {
            return
        }
        for name in names {
            if !shouldRemove(name: name, namedByAStep: namedByAStep, processIsRunning: processIsRunning) {
                continue
            }
            // Directly in the held place, and nowhere else.
            let relative: String = UndoHeldByZip.heldPlace + "/" + name
            if !UndoHeldByZip.isInTheHeldPlace(relative) || name == "." || name == ".." {
                continue
            }
            let entry: URL = heldPlace.appendingPathComponent(name, isDirectory: true)
            if entry.deletingLastPathComponent().standardizedFileURL.path != heldPlace.standardizedFileURL.path {
                continue
            }
            // A folder itself, never a file or a symbolic link (whose target
            // is never touched).
            if !isARealFolder(entry.path) {
                continue
            }
            do {
                try FileManager.default.removeItem(at: entry)
            } catch {
                // As `removeKeptPlaces` writes it: never swallowed, no path.
                let line: String = ActivityTrail.actionMetAnErrorLine(
                    action: JournaledStep.recordingAChange, step: "removing a deploy's kept folder",
                    about: UndoDeployOffer.deployActionKey, errorKind: ActivityTrail.errorKind(error),
                    next: "The folder is left as it was."
                )
                ActivityTrail.note(.actionMetAnError, line)
            }
        }
    }

    /// The rule on one name directly in the held place (the entry's kind is
    /// checked apart): it starts `deploy-`, no step names it, and its
    /// process is known not to be running.
    static func shouldRemove(name: String, namedByAStep: Set<String>, processIsRunning: (Int32) -> Bool) -> Bool {
        if !name.hasPrefix(UndoDeployRecord.keptFolderPrefix) {
            return false
        }
        if namedByAStep.contains(name.lowercased()) {
            return false
        }
        switch reading(of: name) {
        case .noProcess:
            return true
        case .notPlantoirs:
            return false
        case .process(let pid):
            // A <pid> of 0 is kept before any liveness check is asked.
            if pid <= 0 {
                return false
            }
            return !processIsRunning(pid)
        }
    }

    /// How a `deploy-` name reads (`undo.deployStep.folderLeg`): the whole
    /// part after `deploy-` a UUID has no `<pid>`; `<x>-<UUID>` has `<x>` as
    /// its `<pid>`; any other shape is not Plantoir's.
    static func reading(of name: String) -> NameReading {
        let rest: String = String(name.dropFirst(UndoDeployRecord.keptFolderPrefix.count))
        if isAUUID(rest) {
            return .noProcess
        }
        let uuidLength: Int = 36
        if rest.count < uuidLength + 2 {
            return .notPlantoirs
        }
        let uuidPart: String = String(rest.suffix(uuidLength))
        let beforeUUID: String = String(rest.dropLast(uuidLength))
        if !isAUUID(uuidPart) || !beforeUUID.hasSuffix("-") {
            return .notPlantoirs
        }
        let pidText: String = String(beforeUUID.dropLast())
        if pidText.isEmpty {
            return .notPlantoirs
        }
        for character in pidText.unicodeScalars {
            if character.value < 48 || character.value > 57 {
                return .notPlantoirs
            }
        }
        guard let pid = Int32(pidText) else {
            return .notPlantoirs
        }
        return .process(pid)
    }

    /// 8-4-4-4-12 hexadecimal digits, either case.
    static func isAUUID(_ text: String) -> Bool {
        let groups: [Substring] = text.split(separator: "-", omittingEmptySubsequences: false)
        let lengths: [Int] = [8, 4, 4, 4, 12]
        if groups.count != lengths.count {
            return false
        }
        var index: Int = 0
        for group in groups {
            if group.count != lengths[index] {
                return false
            }
            for character in group.unicodeScalars {
                let isDigit: Bool = character.value >= 48 && character.value <= 57
                let isLowerHex: Bool = character.value >= 97 && character.value <= 102
                let isUpperHex: Bool = character.value >= 65 && character.value <= 70
                if !isDigit && !isLowerHex && !isUpperHex {
                    return false
                }
            }
            index += 1
        }
        return true
    }

    /// Whether any process with that id runs on this computer, whatever its
    /// name and whenever it started; true when Plantoir cannot tell.
    static func processIsRunning(_ pid: Int32) -> Bool {
        return ProcessLiveness.ownerIsAlive(pid: pid, recordedName: nil, recordedStart: nil)
    }

    /// A folder itself at `path`, not a symbolic link to one.
    static func isARealFolder(_ path: String) -> Bool {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: path),
              let type = attributes[.type] as? FileAttributeType else {
            return false
        }
        return type == .typeDirectory
    }
}

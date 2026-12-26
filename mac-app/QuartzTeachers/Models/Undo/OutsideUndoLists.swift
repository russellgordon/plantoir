import Foundation
import Synchronization

/// The lists of changes made OUTSIDE Undo that a crash must not split
/// (#1070, piece K; `file-formats.json` → `undoJournal.directory`).
///
/// A change of a whole course's form is never on Edit > Undo (ruling 231),
/// and still has to be whole or absent when Plantoir dies midway. So it is
/// made through the one door every step uses, on a list of its own, kept
/// where recovery looks: `undo/outside-undo/<folder id>/<change id>/`, a
/// whole list of the one format holding ONE change. It is beside
/// `undo/folders/`, not inside it, so the menu, the hand-over and the
/// removal of long-unused lists never see it.
///
/// Nothing of it is shared, so it goes whole, `.lock` with it, as soon as
/// the change has ended, or once whoever settles it has settled it.
nonisolated enum OutsideUndoLists {

    // MARK: - Stored properties

    /// A test's stand-in for the process making a change: one that is gone,
    /// so the change left behind is a dead process's. Nil in the app.
    static let processSeam: UndoSeam<UndoProcess?> = UndoSeam(nil)

    /// The changes this process is making at this moment, by their folder's
    /// path: never settled or removed by a recovery of the same process.
    private static let beingMadeHere: Mutex<Set<String>> = Mutex([])

    /// How long a folder in which no change ever began is left: a live
    /// change may have made it a moment ago, and it names no process.
    static let secondsAFolderWithNoChangeIsLeft: Double = 86_400

    // MARK: - Computed properties

    /// `undo/outside-undo`: one folder in it for each working folder.
    static var directoryURL: URL {
        return UndoJournalLocation.folderURL.appendingPathComponent("outside-undo", isDirectory: true)
    }

    // MARK: - Functions: the places

    /// `undo/outside-undo/<folder id>`: one folder in it for each change.
    static func folderURL(forWorkingFolderID id: String) -> URL {
        return directoryURL.appendingPathComponent(id.lowercased(), isDirectory: true)
    }

    /// The list of a change about to be made in the working folder at
    /// `root`, its folder and `.lock` made here and never again. Ended by
    /// `theChangeHasEnded`, on every way out.
    static func newList(forWorkingFolderAt root: URL) throws -> UndoJournal {
        UndoTrail.install()
        let id: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
        let folder: URL = folderURL(forWorkingFolderID: id)
            .appendingPathComponent(UUID().uuidString.lowercased(), isDirectory: true)
        let list: UndoJournal = UndoJournal(
            folderURL: folder, process: processSeam.value ?? UndoProcess.current(), isMadeOnce: true
        )
        let key: String = self.key(of: list)
        beingMadeHere.withLock { (keys: inout Set<String>) -> Void in
            keys.insert(key)
        }
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data().write(to: list.lockFileURL)
        } catch {
            theChangeHasEnded(on: list, leavingItsList: false)
            throw error
        }
        return list
    }

    /// Every change left in the working folder whose identifier is `id`, or
    /// being made there now, by the names of their folders.
    static func lists(forWorkingFolderID id: String) -> [UndoJournal] {
        UndoTrail.install()
        var found: [UndoJournal] = []
        for name in foldersNamed(in: folderURL(forWorkingFolderID: id)) {
            let folder: URL = folderURL(forWorkingFolderID: id).appendingPathComponent(name, isDirectory: true)
            found.append(UndoJournal(folderURL: folder, isMadeOnce: true))
        }
        return found
    }

    /// Every change left on this computer: what a launch settles.
    static func everyList() -> [UndoJournal] {
        var found: [UndoJournal] = []
        for id in foldersNamed(in: directoryURL) {
            for list in lists(forWorkingFolderID: id) {
                found.append(list)
            }
        }
        return found
    }

    /// The folders in `directory`, sorted, hidden ones left out.
    private static func foldersNamed(in directory: URL) -> [String] {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: directory.path)) ?? []
        var folders: [String] = []
        for name in names where !name.hasPrefix(".") {
            var isDirectory: ObjCBool = false
            let path: String = directory.appendingPathComponent(name, isDirectory: true).path
            if FileManager.default.fileExists(atPath: path, isDirectory: &isDirectory), isDirectory.boolValue {
                folders.append(name)
            }
        }
        folders.sort()
        return folders
    }

    private static func key(of list: UndoJournal) -> String {
        return list.folderURL.standardizedFileURL.path
    }

    /// Whether this process is making the change on `list` now.
    static func isBeingMadeHere(_ list: UndoJournal) -> Bool {
        let wanted: String = key(of: list)
        return beingMadeHere.withLock { (keys: inout Set<String>) -> Bool in
            return keys.contains(wanted)
        }
    }

    // MARK: - Functions: when a change ends

    /// The change on `list` has ended: its folder goes, unless something of
    /// it is left part way (`leavingItsList`), which a recovery settles.
    static func theChangeHasEnded(on list: UndoJournal, leavingItsList: Bool) {
        if !leavingItsList {
            takeAway(list)
        }
        let ended: String = key(of: list)
        beingMadeHere.withLock { (keys: inout Set<String>) -> Void in
            keys.remove(ended)
        }
    }

    /// Takes the folder away whole. What the change's pages held goes
    /// first, the events after it and `.lock` last, so one cut short is
    /// still read for what it is: a change that has ended.
    ///
    /// A folder that cannot be removed now goes at the next launch.
    @discardableResult
    static func takeAway(_ list: UndoJournal) -> Bool {
        do {
            var parts: [URL] = []
            for name in try UndoJournal.namesListed(in: list.folderURL)
            where name != ".lock" && UndoJournal.segmentNumber(inName: name) == nil {
                parts.append(list.folderURL.appendingPathComponent(name))
            }
            for number in try list.segmentNumbers() {
                parts.append(list.segmentURL(number: number))
            }
            parts.append(list.lockFileURL)
            parts.append(list.folderURL)
            var gone: Int = 0
            for part in parts {
                if UndoKillPoints.stopsHere(.whileAnOutsideUndoListGoes(gone)) {
                    return false
                }
                if FileManager.default.fileExists(atPath: part.path) {
                    try FileManager.default.removeItem(at: part)
                }
                gone += 1
            }
        } catch {
            if !FileManager.default.fileExists(atPath: list.folderURL.path) {
                UndoFoldCache.forgetAListGone(list.folderURL)
                return true
            }
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: UndoErrorsSaid.launchRecovery, step: "removing an unused list", about: nil,
                errorKind: ActivityTrail.errorKind(error), next: "The list is left as it was."
            )
            UndoErrorsSaid.noteOnce(key: key(of: list) + "#removing an unused list", line: line)
            return false
        }
        UndoFoldCache.forgetAListGone(list.folderURL)
        return true
    }

    // MARK: - Functions: settling what was left

    /// Settles the change on `list` when the process that made it is gone,
    /// or when this process left it part way and is no longer making it;
    /// then takes its folder away. A live process's change is left to it.
    /// The course is held while it runs, as an Undo holds it. Answers how
    /// many changes were settled: one or none.
    @MainActor
    @discardableResult
    static func settle(
        _ list: UndoJournal, resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?,
        whatIsLeft: LockedValue<[Int: UndoRefusal]?>? = nil
    ) async -> Int {
        if isBeingMadeHere(list) {
            return 0
        }
        await noteWhatThisProcessLeft(on: list)
        let settled: Int = await UndoRecoveryLeases.recoverHolding(
            list, resolveRoot: resolveRoot, settlingStepsLeftHere: true, whatIsLeft: whatIsLeft
        )
        await removeIfItHasEnded(list)
        return settled
    }

    /// Settles every change left in the working folder at `root`, whose
    /// identifier is `id`. Answers how many were settled.
    @MainActor
    @discardableResult
    static func settleEveryChange(inWorkingFolderAt root: URL, id: String) async -> Int {
        var settled: Int = 0
        for list in lists(forWorkingFolderID: id) {
            settled += await settle(list, resolveRoot: place(root, ofFolderWithID: id))
        }
        return settled
    }

    private static func place(_ root: URL, ofFolderWithID id: String) -> @Sendable (UndoWorkingFolder) -> URL? {
        return { (folder: UndoWorkingFolder) -> URL? in
            if folder.id.lowercased() == id.lowercased() {
                return root
            }
            return nil
        }
    }

    /// Settles every change of `courseCode` left in the working folder at
    /// `root`, before its next one begins, and throws when one is still in
    /// flight: `ChangeOutsideUndoProblem.couldNotBePutBack` for one nobody
    /// is making any more, with what stopped it; `anotherChangeIsUnderWay`
    /// for a live process's, and for a list that is held or cannot be read.
    @MainActor
    static func settleWhatIsLeft(ofCourse courseCode: String, courseDirectory: URL, inWorkingFolderAt root: URL, id: String) async throws {
        for list in lists(forWorkingFolderID: id) {
            if await !holdsAChangeInFlight(list, ofCourse: courseCode) {
                continue
            }
            let whatIsLeft: LockedValue<[Int: UndoRefusal]?> = LockedValue(nil)
            await settle(list, resolveRoot: place(root, ofFolderWithID: id), whatIsLeft: whatIsLeft)
            if await !holdsAChangeInFlight(list, ofCourse: courseCode) {
                continue
            }
            guard let refusals = whatIsLeft.value, await nobodyIsMakingIt(list) else {
                throw JournaledStepError.anotherChangeIsUnderWay
            }
            var stoppedBy: URL = courseDirectory
            for seq in refusals.keys.sorted() {
                if let refusal = refusals[seq] {
                    let path: String = JournaledStep.path(in: refusal)
                    if !path.isEmpty {
                        stoppedBy = root.appendingPathComponent(path)
                        break
                    }
                }
            }
            throw ChangeOutsideUndoProblem.couldNotBePutBack(stoppedBy: stoppedBy)
        }
    }

    /// Whether the change in flight on `list` can be read and was left by a
    /// process that is gone, or by this one.
    @concurrent
    private static func nobodyIsMakingIt(_ list: UndoJournal) async -> Bool {
        guard let fold = try? list.read(), fold.barriers.isEmpty else {
            return false
        }
        for record in fold.inFlight {
            guard record.isReadable, let process = record.process else {
                return false
            }
            if process != list.process && list.processIsAlive(process) {
                return false
            }
        }
        return true
    }

    /// Whether a change of `courseCode` is in flight on `list`. A list that
    /// cannot be read may hold one, so it counts.
    @concurrent
    private static func holdsAChangeInFlight(_ list: UndoJournal, ofCourse courseCode: String) async -> Bool {
        guard let fold = try? list.read() else {
            return true
        }
        if !fold.barriers.isEmpty {
            return true
        }
        for record in fold.inFlight {
            guard let course = record.step.course else {
                return true
            }
            if course.uppercased() == courseCode.uppercased() {
                return true
            }
        }
        return false
    }

    /// Nothing of this process is making the change any more, so recovery
    /// may settle it though the process it names is alive.
    @concurrent
    private static func noteWhatThisProcessLeft(on list: UndoJournal) async {
        guard let fold = try? list.read() else {
            return
        }
        for record in fold.inFlight where record.process == list.process {
            UndoStepsLeftHere.note(record.step.seq, in: list)
        }
    }

    /// Inside the list's lock, read afresh: the folder goes when its change
    /// is not in flight and the process that made it is gone, or is this one
    /// and no longer making it. One with no change in it goes after a day.
    /// Two can come at once: the one that waited finds the list gone and
    /// does nothing.
    @concurrent
    static func removeIfItHasEnded(_ list: UndoJournal) async {
        do {
            try list.withLock { (writer: UndoJournalWriter) -> Void in
                if hasEnded(writer.fold, on: list) {
                    takeAway(list)
                }
            }
        } catch UndoJournalError.theListIsGone {
            // Gone already, or a removal cut short once `.lock` had gone.
            let names: [String] = (try? UndoJournal.namesListed(in: list.folderURL)) ?? []
            if FileManager.default.fileExists(atPath: list.folderURL.path) && names.isEmpty && isADayOld(list) {
                takeAway(list)
            }
        } catch {
            // Held by another process, or not readable now: left for the
            // next launch.
        }
    }

    private static func hasEnded(_ fold: UndoFold, on list: UndoJournal) -> Bool {
        if !fold.inFlight.isEmpty || !fold.barriers.isEmpty {
            return false
        }
        var foundAChange: Bool = false
        for seq in fold.orderedSeqs {
            foundAChange = true
            guard let process = fold.records[seq]?.process else {
                continue
            }
            if process != list.process && list.processIsAlive(process) {
                return false
            }
        }
        return foundAChange || isADayOld(list)
    }

    /// Whether nothing in the folder, nor the folder, was written in the
    /// last day. Never while the clock is behind it.
    private static func isADayOld(_ list: UndoJournal) -> Bool {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: list.folderURL.path),
              let folderWritten = attributes[.modificationDate] as? Date else {
            return false
        }
        var newest: Date = folderWritten
        if let fileWritten = UndoListsLongUnused.newestModification(under: list.folderURL), fileWritten > newest {
            newest = fileWritten
        }
        return list.now().timeIntervalSince(newest) > secondsAFolderWithNoChangeIsLeft
    }
}

import Foundation
import Synchronization

/// A step of several pages this process left part way (#1068, page four,
/// drawings 25b and 26b): a page could not be saved, and a page already
/// changed could not be put back. It is still in flight on its list, so what
/// every page held is kept there: Put Everything Back and Finish both work
/// from that. `shared-rules.json` → `undo.savesOfSeveralPages.whenPuttingBackFails`.
nonisolated struct UndoLeftPartWay: Equatable, Sendable {

    // MARK: - Types

    /// The step's files, each inside the working folder, by where they stand:
    /// a page with a new name once, by that name.
    struct Standing: Equatable, Sendable {

        // MARK: - Stored properties

        var done: [String] = []
        var stillToDo: [String] = []
    }

    // MARK: - Stored properties

    let seq: Int
    let root: URL
    let course: String
    let section: Int?

    /// An outside assistant's change: its list is gone by the time anyone
    /// reads this, so nothing can be put back or finished later.
    let isOnAListOfItsOwn: Bool

    /// Where the files stood when the step stopped.
    let standingAtTheStop: Standing

    /// Whether nothing but what a page held before is kept beside a page: no
    /// other program changed one, so putting everything back loses nothing
    /// and needs no telling.
    let mayBePutBackSilently: Bool

    private let journal: UndoJournal
    private let changes: [UndoFileChange]

    /// The hidden names of what could not be put back.
    let keptOriginals: [String]

    /// Those of them the error names: without the ones Plantoir's own tries
    /// have tidied away since, which the list holds (`namingOnlyWhatIsThere`).
    private(set) var keptOriginalsNamed: [String]

    /// The last one left in each section, for whoever says it to the teacher:
    /// the error a step throws carries no list to put it back from.
    private static let left: Mutex<[String: UndoLeftPartWay]> = Mutex([:])

    // MARK: - Computed properties

    /// The same step of the same list.
    var key: String {
        return UndoStepsLeftHere.key(seq, in: journal)
    }

    private var place: String {
        return UndoLeftPartWay.place(course: course, section: section, root: root)
    }

    // MARK: - Initializer

    /// Nil when the list no longer has such a step.
    init?(
        in journal: UndoJournal, root: URL, course: String, section: Int?,
        changes: [UndoFileChange], keptOriginals: [String], isOnAListOfItsOwn: Bool
    ) {
        guard let fold = try? journal.read() else {
            return nil
        }
        var newest: Int? = nil
        for record in fold.inFlight where UndoStepsLeftHere.holds(record.step.seq, in: journal) {
            if record.step.course == course && record.step.section == section {
                newest = max(newest ?? 0, record.step.seq)
            }
        }
        guard let newest else {
            return nil
        }
        var changed: [UndoFileChange] = []
        for change in changes where change.before != change.after {
            changed.append(change)
        }
        self.seq = newest
        self.journal = journal
        self.root = root
        self.course = course
        self.section = section
        self.changes = changed
        self.keptOriginals = keptOriginals
        self.keptOriginalsNamed = keptOriginals
        self.isOnAListOfItsOwn = isOnAListOfItsOwn
        self.standingAtTheStop = UndoLeftPartWay.standing(of: changed, keptOriginals: keptOriginals, root: root)
        self.mayBePutBackSilently = UndoLeftPartWay.holdsNothingElse(keptOriginals, beside: changed, root: root)
    }

    // MARK: - Functions

    static func == (first: UndoLeftPartWay, second: UndoLeftPartWay) -> Bool {
        return first.key == second.key
    }

    /// Where the files stand now.
    func standingNow() -> Standing {
        return UndoLeftPartWay.standing(of: changes, keptOriginals: keptOriginals, root: root)
    }

    /// Puts everything back, or finishes the step, and closes it on its list.
    /// True when the step is settled, by this or by anything else since;
    /// false when it stands as it did and can be tried again. Waits for the
    /// list's lock, so never on the main actor.
    func settle(_ wish: UndoSettleWish) -> Bool {
        do {
            return try journal.withLock(waitingAtMost: UndoSwitch.finishWaitSeconds) { writer -> Bool in
                UndoLaterChange.setAsideWhatLaterStepsWrote(writer, resolveRoot: UndoReach.root)
                guard let record = UndoStoppedStep.inFlightRecord(seq, writer) else {
                    UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                    return true
                }
                if UndoLaterChange.isUnderWay(over: record, writer) {
                    return false
                }
                var folder: URL? = UndoCheck.root(of: record.step, resolveRoot: UndoReach.root)
                if isOnAListOfItsOwn {
                    folder = root
                }
                guard let folder else {
                    return false
                }
                var swapRefused: Bool = false
                var leftFor: UndoRefusal? = nil
                let result: UndoRecoveryResult? = UndoRecovery.settle(
                    record, root: folder, writer: writer, wanting: wish, swapRefused: &swapRefused, leftFor: &leftFor
                )
                guard result != nil else {
                    return false
                }
                UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                nameWhatAnotherProgramWrote(record.step, folder: folder)
                return true
            }
        } catch {
            return false
        }
    }

    /// `settle`, off the main actor, then the front page made true again as
    /// after every recovery.
    @concurrent
    func settleOffTheMainActor(_ wish: UndoSettleWish) async -> Bool {
        guard settle(wish) else {
            return false
        }
        await UndoMaintainers.rederive(stepNumbered: seq, in: journal, resolveRoot: UndoReach.root)
        return true
    }

    /// Another program's version of a page, still hidden beside it once the
    /// step is settled, gets a name the teacher can see.
    private func nameWhatAnotherProgramWrote(_ step: UndoStep, folder: URL) {
        for change in changes {
            let page: URL = UndoPlacePath.url(root: folder, relative: change.relativePath)
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: page) {
                _ = UndoSwap.renameToAVisibleName(
                    kept, place: page, isAPage: change.relativePath.hasSuffix(".md"), tellingFirst: { (candidate: URL) in
                        UndoTrailHook.keptAPageLine?(
                            course, section, change.relativePath, UndoRecovery.insideTheFolder(candidate, root: folder)
                        )
                    }
                )
            }
        }
    }

    /// The same change, naming no hidden file that is gone from beside its
    /// page. One whose folder cannot be seen just now is still named.
    func namingOnlyWhatIsThere() -> UndoLeftPartWay {
        var stillThere: [String] = []
        for name in keptOriginals {
            var isGone: Bool = false
            for change in changes where !UndoLeftPartWay.hiddenNames([name], of: change).isEmpty {
                let page: String = UndoPlacePath.join(root: root.path, relative: change.relativePath)
                let kept: URL = UndoPlacePath.url(beside: page, named: name)
                isGone = UndoItem.read(at: kept) == .absent
                    && UndoItem.read(at: kept.deletingLastPathComponent()) == .notAFile
            }
            if !isGone {
                stillThere.append(name)
            }
        }
        var named: UndoLeftPartWay = self
        named.keptOriginalsNamed = stillThere
        return named
    }

    // MARK: - Functions: the last one left

    func remember() {
        UndoLeftPartWay.left.withLock { (held: inout [String: UndoLeftPartWay]) in
            held[place] = self
        }
    }

    func forget() {
        UndoLeftPartWay.left.withLock { (held: inout [String: UndoLeftPartWay]) in
            if held[place] == self {
                held[place] = nil
            }
        }
    }

    /// The last change left part way in this section, until it is forgotten.
    static func newest(course: String, section: Int?, inWorkingFolderAt root: URL) -> UndoLeftPartWay? {
        let wanted: String = place(course: course, section: section, root: root)
        return left.withLock { (held: inout [String: UndoLeftPartWay]) -> UndoLeftPartWay? in
            return held[wanted]
        }
    }

    private static func place(course: String, section: Int?, root: URL) -> String {
        return "\(FolderIdentity.canonicalPath(root.path))#\(course)#\(section ?? 0)"
    }

    // MARK: - Functions: reading the pages

    /// A file that holds what the step wrote is done, judged as recovery
    /// judges it (`UndoCheck.state`): text edited elsewhere on the page since
    /// does not count. One that cannot be read just now, its drive gone, is
    /// done when it is one of those that could not be put back. A page with a
    /// new name is done when its old name is no longer there as well
    /// (`rows.note`, `countCases`).
    static func standing(of changes: [UndoFileChange], keptOriginals: [String], root: URL) -> Standing {
        var written: Set<String> = []
        for change in changes where change.after != nil {
            written.insert(change.relativePath)
        }
        // The new names of the pages still standing under their old ones too.
        var underBothNames: Set<String> = []
        for change in changes {
            if let newPlace = change.newPlace, !isDone(change, keptOriginals: keptOriginals, root: root) {
                underBothNames.insert(newPlace)
            }
        }
        var standing: Standing = Standing()
        for change in changes {
            if let newPlace = change.newPlace, written.contains(newPlace) {
                continue
            }
            if isDone(change, keptOriginals: keptOriginals, root: root), !underBothNames.contains(change.relativePath) {
                standing.done.append(change.relativePath)
            } else {
                standing.stillToDo.append(change.relativePath)
            }
        }
        return standing
    }

    private static func isDone(_ change: UndoFileChange, keptOriginals: [String], root: URL) -> Bool {
        let file: URL = UndoPlacePath.url(root: root, relative: change.relativePath)
        let now: UndoItem = UndoItem.read(at: file)
        if now == .absent && change.after == nil && UndoItem.read(at: file.deletingLastPathComponent()) == .notAFile {
            // Its folder is there and it is not: taken away, as the step was to.
            return true
        }
        if now.data == nil {
            return !hiddenNames(keptOriginals, of: change).isEmpty
        }
        for op in JournaledWrite.ops(for: change) where UndoCheck.state(of: op, in: now) != .after {
            return false
        }
        return true
    }

    /// Whether every page's hidden neighbour is Plantoir's own: what the page
    /// held before, or what the step wrote (`mayPutBackSilently`).
    static func holdsNothingElse(_ keptOriginals: [String], beside changes: [UndoFileChange], root: URL) -> Bool {
        for change in changes {
            let page: String = UndoPlacePath.join(root: root.path, relative: change.relativePath)
            for name in hiddenNames(keptOriginals, of: change) {
                let kept: Data? = UndoItem.read(at: UndoPlacePath.url(beside: page, named: name)).data
                if let kept, kept != change.before && kept != change.after {
                    return false
                }
            }
        }
        return true
    }

    private static func hiddenNames(_ keptOriginals: [String], of change: UndoFileChange) -> [String] {
        var names: [String] = []
        for name in keptOriginals where UndoSwap.placeOfStagedName(name) == UndoPlacePath.lastPart(of: change.relativePath) {
            names.append(name)
        }
        return names
    }
}

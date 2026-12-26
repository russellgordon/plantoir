import Foundation
import Synchronization

/// Another program's version of a file, given a name the teacher can see once
/// the step beside it was settled.
nonisolated struct UndoKeptVersion: Equatable, Sendable {

    // MARK: - Stored properties

    /// The page as Obsidian shows it, or nil for a file that is no page.
    let page: String?

    /// The file it is a version of, inside the working folder.
    let relativePath: String
    let fileURL: URL
    let kept: URL
}

/// Another program's version of a page, never left in a hidden file once the
/// step beside it is closed (#1068, ruling 223.9): whatever closes the step,
/// a button, a recovery or a later change, gives it its visible name here.
/// Those of a step this process left part way are held until a button tells
/// the teacher of them, once; Plantoir's own try leaves them for it.
nonisolated enum UndoVersionsKept {

    // MARK: - Stored properties

    /// By step (`UndoStepsLeftHere.key`): named, and not yet told.
    private static let untold: Mutex<[String: [UndoKeptVersion]]> = Mutex([:])

    // MARK: - Functions

    /// Inside the list's lock, once the step is closed and tidied: names each
    /// version beside a page of `step`. Not one: a copy of its page, content
    /// the list holds or recorded, and what Plantoir itself read or wrote
    /// there. The pages of `inTheWay` were changed by hand since, so what is
    /// kept beside them is the teacher's own (`keepPagesWhosePlaceIsTaken`).
    static func nameEach(of step: UndoStep, inTheWay: [String] = [], root: URL, journal: UndoJournal) {
        let hidden: [String] = UndoRecovery.keptOriginalsLeft(of: step, root: root)
        if hidden.isEmpty {
            return
        }
        let key: String = UndoStepsLeftHere.key(step.seq, in: journal)
        let recorded: [String] = UndoRecovery.keptOriginalsOfWhatWasRecorded(hidden, of: step, root: root)
        let listHolds: (URL, URL) -> Bool = UndoRecovery.listHolds(step, root: root, from: journal)
        var versions: [UndoKeptVersion] = []
        for path in pages(of: step) where !inTheWay.contains(path) {
            let page: URL = UndoPlacePath.url(root: root, relative: path)
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: page) {
                guard case .file(let data) = UndoItem.read(at: kept) else {
                    continue
                }
                if recorded.contains(UndoPlacePath.lastPart(of: kept.path))
                    || UndoSwap.isACopyOfItsPlace(kept, place: page) || listHolds(kept, page)
                    || UndoLeftPartWay.isPlantoirsOwn(data, ofPageAt: path, step: key) {
                    continue
                }
                if let version = name(kept, beside: page, relativePath: path, of: step, root: root) {
                    versions.append(version)
                }
            }
        }
        if UndoStepsLeftHere.holds(step.seq, in: journal) {
            hold(versions, step: key)
        }
    }

    /// Gives one hidden file the first visible name beside its page that
    /// nothing holds. Nil when it could not be renamed.
    static func name(_ kept: URL, beside page: URL, relativePath: String, of step: UndoStep, root: URL) -> UndoKeptVersion? {
        var visibleURL: URL? = nil
        let isNamed: Bool = UndoSwap.renameToAVisibleName(
            kept, place: page, isAPage: relativePath.hasSuffix(".md"), tellingFirst: { (candidate: URL) in
                visibleURL = candidate
                UndoTrailHook.keptAPageLine?(
                    step.course ?? "", step.section, relativePath, UndoRecovery.insideTheFolder(candidate, root: root)
                )
            }
        )
        guard isNamed, let visibleURL else {
            return nil
        }
        return UndoKeptVersion(
            page: SaveThatStopped.pageName(atPath: relativePath),
            relativePath: relativePath, fileURL: page, kept: visibleURL
        )
    }

    /// Keeps them for the next button.
    static func hold(_ versions: [UndoKeptVersion], step key: String) {
        if versions.isEmpty {
            return
        }
        untold.withLock { (held: inout [String: [UndoKeptVersion]]) -> Void in
            held[key] = (held[key] ?? []) + versions
        }
    }

    static func holdsAny(ofStep key: String) -> Bool {
        return untold.withLock { (held: inout [String: [UndoKeptVersion]]) -> Bool in
            return held[key] != nil
        }
    }

    /// Those held, for a button to tell: they are held no more.
    static func take(ofStep key: String) -> [UndoKeptVersion] {
        return untold.withLock { (held: inout [String: [UndoKeptVersion]]) -> [UndoKeptVersion] in
            return held.removeValue(forKey: key) ?? []
        }
    }

    /// The pages the step itself changes: not one it keeps true by a rule,
    /// and no file that is not a page.
    private static func pages(of step: UndoStep) -> [String] {
        var paths: [String] = []
        for op in step.ops where op.knownKind != .recompute {
            for path in op.pathsNamed where path.hasSuffix(".md") && !paths.contains(path) {
                paths.append(path)
            }
        }
        return paths
    }
}

/// How a step that changed one page alone went in while another program saved
/// that page (`whenAnotherProgramChangedAPage.onePageAlone`): the page holds
/// what the step wrote, and the step is on the Undo list.
nonisolated struct UndoRaceOnOnePage: Equatable, Sendable {

    // MARK: - Stored properties

    let page: String
    let pageURL: URL

    /// Empty when both programs saved the same thing.
    let versionsKept: [URL]
}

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

    var stepOnItsList: UndoStepOnItsList {
        return UndoStepOnItsList(seq: seq, list: journal)
    }

    /// The pages the step changes, as Obsidian shows them: a page with a new
    /// name once, by that name. The section's front page is not one, and nor
    /// is a file that is no page.
    var pagesChanged: [String] {
        var written: Set<String> = []
        for change in changes where change.after != nil {
            written.insert(change.relativePath)
        }
        var pages: [String] = []
        for change in changes {
            if let newPlace = change.newPlace, written.contains(newPlace) {
                continue
            }
            if SaveThatStopped.isTheFrontPage(atPath: change.relativePath) {
                continue
            }
            if let page = SaveThatStopped.pageName(atPath: change.relativePath) {
                pages.append(page)
            }
        }
        return pages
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
    /// Answers another program's versions of its files, each now under a name
    /// to see, when the step is settled, by this or by anything else since;
    /// nil when it stands as it did and can be tried again. `silently` leaves
    /// it so while such a version is there, since nobody would be told of it
    /// (`mayPutBackSilently`), and answers nil when the step is closed with
    /// one still to be told: the banner's button tells it. Waits for the
    /// list's lock, so never on the main actor.
    func settle(_ wish: UndoSettleWish, silently: Bool = false) -> [UndoKeptVersion]? {
        do {
            return try journal.withLock(waitingAtMost: UndoSwitch.finishWaitSeconds) { writer -> [UndoKeptVersion]? in
                UndoLaterChange.setAsideWhatLaterStepsWrote(writer, resolveRoot: UndoReach.root)
                if silently && UndoVersionsKept.holdsAny(ofStep: key) {
                    return nil
                }
                guard let record = UndoStoppedStep.inFlightRecord(seq, writer) else {
                    UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                    return UndoVersionsKept.take(ofStep: key)
                }
                if UndoLaterChange.isUnderWay(over: record, writer) {
                    return nil
                }
                if silently && !UndoLeftPartWay.holdsNothingElse(keptOriginals, beside: changes, root: root) {
                    return nil
                }
                var folder: URL? = UndoCheck.root(of: record.step, resolveRoot: UndoReach.root)
                if isOnAListOfItsOwn {
                    folder = root
                }
                guard let folder else {
                    return nil
                }
                var swapRefused: Bool = false
                var leftFor: UndoRefusal? = nil
                let result: UndoRecoveryResult? = UndoRecovery.settle(
                    record, root: folder, writer: writer, wanting: wish, swapRefused: &swapRefused, leftFor: &leftFor
                )
                guard result != nil else {
                    return nil
                }
                UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                let versions: [UndoKeptVersion] = UndoVersionsKept.take(ofStep: key)
                    + nameWhatIsStillHidden(record.step, folder: folder)
                if silently && !versions.isEmpty {
                    // It wrote again during this very try.
                    UndoVersionsKept.hold(versions, step: key)
                    return nil
                }
                return versions
            }
        } catch UndoJournalError.theListIsGone {
            // A change outside Undo has a list of its own, which goes once
            // the change is settled: the course's next change did that.
            if silently && UndoVersionsKept.holdsAny(ofStep: key) {
                return nil
            }
            return UndoVersionsKept.take(ofStep: key)
        } catch {
            return nil
        }
    }

    /// `settle`, off the main actor, then the front page made true again as
    /// after every recovery.
    @concurrent
    func settleOffTheMainActor(_ wish: UndoSettleWish, silently: Bool = false) async -> [UndoKeptVersion]? {
        let wasHeldAlready: Bool = UndoVersionsKept.holdsAny(ofStep: key)
        let kept: [UndoKeptVersion]? = settle(wish, silently: silently)
        // Closed silently, with a version still to be told, is closed too.
        let isClosedAndUntold: Bool = !wasHeldAlready && UndoVersionsKept.holdsAny(ofStep: key)
        guard kept != nil || isClosedAndUntold else {
            return nil
        }
        await UndoMaintainers.rederive(stepNumbered: seq, in: journal, resolveRoot: UndoReach.root)
        return kept
    }

    /// Finishes a step that changed one page alone when another program saved
    /// that page as the step went in. Nil, with nothing changed, when it is
    /// not such a step, when nothing but what the page held before is kept
    /// beside it (its drive went, and no other program wrote), and when the
    /// step cannot be finished just now.
    func settleARaceOnItsOnePage() -> UndoRaceOnOnePage? {
        guard pagesChanged.count == 1 else {
            return nil
        }
        for change in changes where SaveThatStopped.pageName(atPath: change.relativePath) == pagesChanged.first {
            guard anotherProgramWrote(into: change), let kept = settle(.everythingMade) else {
                return nil
            }
            let page: URL = UndoPlacePath.url(root: root, relative: change.relativePath)
            var versionsKept: [URL] = []
            for version in kept where version.relativePath == change.relativePath {
                versionsKept.append(version.kept)
            }
            return UndoRaceOnOnePage(page: pagesChanged[0], pageURL: page, versionsKept: versionsKept)
        }
        return nil
    }

    /// Read from what is kept beside the page (`onePageCases`): anything but
    /// what Plantoir read there is another program's.
    private func anotherProgramWrote(into change: UndoFileChange) -> Bool {
        return UndoLeftPartWay.anotherProgramWrote(keptOriginals, beside: change, root: root)
    }

    static func anotherProgramWrote(_ keptOriginals: [String], beside change: UndoFileChange, root: URL) -> Bool {
        let page: String = UndoPlacePath.join(root: root.path, relative: change.relativePath)
        for name in hiddenNames(keptOriginals, of: change) {
            let kept: Data? = UndoItem.read(at: UndoPlacePath.url(beside: page, named: name)).data
            if let kept, kept != change.before {
                return true
            }
        }
        return false
    }

    /// What is still hidden beside the step's files once a button has settled
    /// it (`UndoVersionsKept.nameEach` has named the pages' versions): a file
    /// that is no page, say. It gets a name the teacher can see too.
    private func nameWhatIsStillHidden(_ step: UndoStep, folder: URL) -> [UndoKeptVersion] {
        var versions: [UndoKeptVersion] = []
        for change in changes {
            let page: URL = UndoPlacePath.url(root: folder, relative: change.relativePath)
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: page) {
                if let version = UndoVersionsKept.name(
                    kept, beside: page, relativePath: change.relativePath, of: step, root: folder
                ) {
                    versions.append(version)
                }
            }
        }
        return versions
    }

    /// The same change, naming no hidden file that is gone from beside its
    /// page. One whose folder cannot be seen just now is still named.
    func namingOnlyWhatIsThere() -> UndoLeftPartWay {
        var named: UndoLeftPartWay = self
        named.keptOriginalsNamed = UndoLeftPartWay.stillThere(keptOriginals, beside: changes, root: root)
        return named
    }

    /// Two pages in two folders can have one file name, so a hidden file is
    /// gone only when it is beside neither.
    static func stillThere(_ keptOriginals: [String], beside changes: [UndoFileChange], root: URL) -> [String] {
        var stillThere: [String] = []
        for name in keptOriginals {
            var placesLookedAt: Int = 0
            var placesItIsGoneFrom: Int = 0
            for change in changes where !UndoLeftPartWay.hiddenNames([name], of: change).isEmpty {
                let page: String = UndoPlacePath.join(root: root.path, relative: change.relativePath)
                let kept: URL = UndoPlacePath.url(beside: page, named: name)
                placesLookedAt += 1
                if UndoItem.read(at: kept) == .absent
                    && UndoItem.read(at: kept.deletingLastPathComponent()) == .notAFile {
                    placesItIsGoneFrom += 1
                }
            }
            if placesLookedAt == 0 || placesItIsGoneFrom < placesLookedAt {
                stillThere.append(name)
            }
        }
        return stillThere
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

    /// Whether `data` is what the page held before the step numbered so, or
    /// what the step wrote there: Plantoir's own copy, never another
    /// program's version. False for a step of another process, whose content
    /// this one never read.
    static func isPlantoirsOwn(_ data: Data, ofPageAt path: String, step key: String) -> Bool {
        return left.withLock { (held: inout [String: UndoLeftPartWay]) -> Bool in
            for (_, change) in held where change.key == key {
                for file in change.changes where file.relativePath == path {
                    if data == file.before || data == file.after {
                        return true
                    }
                }
            }
            return false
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

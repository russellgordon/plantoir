import Foundation
import Synchronization

/// Where the app keeps its lists, and how a list reaches the trail.
///
/// The one file of `Models/Undo/` that knows about the rest of the app
/// (`RealHome`, `ActivityTrail`), so every other file there compiles on its
/// own: the U1 harness builds them without the app.
///
/// One list per working folder (#899 M1, ruling Round 24): each a whole list
/// of the one format, with its own lock, `computer-id`, segments and
/// content, at `undo/folders/<folder id>/`, keyed by the folder's own
/// identifier (`FolderIdentityFile`), so a change in one working folder
/// never cuts, bars, clears, prunes or waits for another's. A step made with
/// no working folder (an app Settings change) is on `undo/no-folder/`. The
/// lists are never kept in a working folder, which may be synced between
/// computers.
nonisolated enum UndoJournalLocation {

    // MARK: - Stored properties

    /// What `folderOverride` holds. A test sets the override on the main
    /// actor while the app's own Undo menu reads it off the main actor
    /// (`UndoMenuReading.judgedAnswers`): unguarded, a read overlapping a
    /// write took a URL already freed (the 2026-12-17 gate's two crashes, in
    /// `noFolderURL` and in `UndoFoldCache.read`), so it is kept in a
    /// `Mutex`.
    private static let storedFolderOverride: Mutex<URL?> = Mutex(nil)

    // MARK: - Computed properties

    /// A test that acts in ONE working folder points its list somewhere of
    /// its own (an unwritable place, to prove a failing list never touches
    /// the action): every list is then that one folder. Nil in the app, and
    /// in a test of two working folders. Safe to read from any thread.
    static var folderOverride: URL? {
        get {
            return storedFolderOverride.withLock { (override: inout URL?) -> URL? in
                return override
            }
        }
        set {
            storedFolderOverride.withLock { (override: inout URL?) -> Void in
                override = newValue
            }
        }
    }

    /// `Library/Application Support/Plantoir/undo` under the home
    /// `RealHome.forFiles` answers: the real one in the app, the `--state-dir`
    /// folder in a UI-tested app, the throwaway home under the unit suite.
    /// The lists are inside it, never in it.
    static var folderURL: URL {
        return RealHome.forFiles
            .appendingPathComponent("Library", isDirectory: true)
            .appendingPathComponent("Application Support", isDirectory: true)
            .appendingPathComponent("Plantoir", isDirectory: true)
            .appendingPathComponent("undo", isDirectory: true)
    }

    /// `undo/folders`: one list in it for each working folder.
    static var foldersURL: URL {
        return folderURL.appendingPathComponent("folders", isDirectory: true)
    }

    /// `undo/no-folder`: the list of steps made with no working folder.
    static var noFolderURL: URL {
        if let folderOverride {
            return folderOverride
        }
        return folderURL.appendingPathComponent("no-folder", isDirectory: true)
    }

    // MARK: - Functions

    /// The list of the working folder whose identifier is `id`. The
    /// identifier is a UUID, so its lower-case text is a plain folder name
    /// whatever the working folder itself is called.
    static func folderURL(forWorkingFolderID id: String) -> URL {
        if let folderOverride {
            return folderOverride
        }
        return foldersURL.appendingPathComponent(id.lowercased(), isDirectory: true)
    }

    /// The list of the working folder at `root`, its identifier made now if
    /// it has none (`courses/.internal/folder-id`, as a step's begin makes
    /// it). Throws when the identifier can be neither read nor made: no step
    /// can be recorded there then.
    static func standardJournal(forWorkingFolderAt root: URL) throws -> UndoJournal {
        let id: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
        return journal(forWorkingFolderID: id)
    }

    /// The list of the working folder at `root`, or nil when the folder has
    /// no identifier yet, so no step was ever recorded in it. Never makes
    /// one: for a reading.
    static func existingJournal(forWorkingFolderAt root: URL) -> UndoJournal? {
        guard let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) else {
            return nil
        }
        return journal(forWorkingFolderID: id)
    }

    /// The list of the working folder whose identifier is `id`, with its
    /// trail lines connected.
    static func journal(forWorkingFolderID id: String) -> UndoJournal {
        UndoTrail.install()
        return UndoJournal(folderURL: folderURL(forWorkingFolderID: id))
    }

    /// The list of a step that names `folder`, or the no-folder list for a
    /// step that names none.
    static func journal(for folder: UndoWorkingFolder?) -> UndoJournal {
        guard let folder else {
            return noFolderJournal()
        }
        return journal(forWorkingFolderID: folder.id)
    }

    /// The list of steps made with no working folder, with its trail lines
    /// connected.
    static func noFolderJournal() -> UndoJournal {
        UndoTrail.install()
        return UndoJournal(folderURL: noFolderURL)
    }

    /// Every list on disk now: each working folder's, sorted by identifier,
    /// then the no-folder list, each only when its directory exists. Under
    /// `folderOverride`, that one list.
    static func everyList() -> [UndoJournal] {
        UndoTrail.install()
        var lists: [UndoJournal] = []
        if let folderOverride {
            lists.append(UndoJournal(folderURL: folderOverride))
            return lists
        }
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: foldersURL.path)) ?? []
        var sortedNames: [String] = []
        for name in names {
            if !name.hasPrefix(".") {
                sortedNames.append(name)
            }
        }
        sortedNames.sort()
        for name in sortedNames {
            var isDirectory: ObjCBool = false
            let url: URL = foldersURL.appendingPathComponent(name, isDirectory: true)
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isDirectory), isDirectory.boolValue {
                lists.append(UndoJournal(folderURL: url))
            }
        }
        var noFolderIsDirectory: ObjCBool = false
        if FileManager.default.fileExists(atPath: noFolderURL.path, isDirectory: &noFolderIsDirectory), noFolderIsDirectory.boolValue {
            lists.append(UndoJournal(folderURL: noFolderURL))
        }
        return lists
    }
}

/// The trail lines U1 writes (`activityTrail.mustRecord`). Counts and
/// codes only: the journal holds page text, the trail never does.
nonisolated enum UndoTrail {

    // MARK: - Stored properties

    /// Set once, the first time the app's list is made (the core review's M7:
    /// it used to be set again on every publish).
    private static let installed: Mutex<Bool> = Mutex(false)

    // MARK: - Functions

    static func install() {
        installed.withLock { (isInstalled: inout Bool) -> Void in
            if isInstalled {
                return
            }
            isInstalled = true
            UndoTrailHook.interruptedLine = { course, section, phase, putBack, inTheWay in
                ActivityTrail.note(
                    .undoRolledBack,
                    UndoTrail.interruptedLine(course: course, section: section, phase: phase, putBack: putBack, inTheWay: inTheWay)
                )
            }
            UndoTrailHook.couldNotRecordLine = { action, course, section, change, why in
                ActivityTrail.note(
                    .undoCouldNotRecordAStep,
                    UndoTrail.couldNotRecordLine(action: action, course: course, section: section, change: change, why: why)
                )
            }
            UndoTrailHook.foundAFolderSetAsideLine = { course, section, place, hiddenName, keptAs, changes in
                ActivityTrail.note(
                    .undoFoundAFolderSetAside,
                    UndoTrail.foundAFolderSetAsideLine(course: course, section: section, place: place, hiddenName: hiddenName, keptAs: keptAs, changes: changes)
                )
            }
            UndoTrailHook.keptAPageLine = { course, section, place, keptAs in
                ActivityTrail.note(
                    .undoKeptAPageUnderAVisibleName,
                    UndoTrail.keptAPageLine(course: course, section: section, place: place, keptAs: keptAs)
                )
            }
            UndoTrailHook.restoreKeptFilesLine = { course, keptAt, noArchive in
                var why: ActivityTrail.KeptBecause = ActivityTrail.KeptBecause.notInTheArchive
                if noArchive {
                    why = ActivityTrail.KeptBecause.noArchive
                }
                ActivityTrail.note(
                    .courseRestoreKeptFiles, ActivityTrail.courseRestoreKeptFilesLine(keptAt: keptAt, why: why),
                    course: course, section: 0
                )
            }
            UndoTrailHook.restoreStoppedPartWayLine = { course, keptAt, atTheNextReading in
                ActivityTrail.note(
                    .courseRestoreStoppedPartWay,
                    ActivityTrail.courseRestoreStoppedPartWayLine(keptAt: keptAt, atTheNextReading: atTheNextReading),
                    course: course, section: 0
                )
            }
            UndoTrailHook.setAsideByARestoreLine = { course, section, phase, files, stillJudged, closed, reason in
                ActivityTrail.note(
                    .undoSetAsideByARestore,
                    UndoTrail.setAsideByARestoreLine(
                        course: course, section: section, phase: phase, files: files, stillJudged: stillJudged, closed: closed,
                        isALaterChange: reason == UndoLaterChange.reason
                    )
                )
            }
            UndoTrailHook.rolledBackLine = { course, section, phase, files in
                ActivityTrail.note(
                    .undoRolledBack,
                    UndoTrail.rolledBackLine(course: course, section: section, phase: phase, files: files)
                )
            }
            UndoTrailHook.couldNotPutBackLine = { course, section, phase, leftPartWay, keptOriginals in
                ActivityTrail.note(
                    .undoCouldNotPutBack,
                    UndoTrail.couldNotPutBackLine(course: course, section: section, phase: phase, leftPartWay: leftPartWay, keptOriginals: keptOriginals)
                )
            }
            UndoTrailHook.keptAnOriginalLine = { course, section, phase, keptOriginals, noLongerInTheList in
                ActivityTrail.note(
                    .undoKeptAnOriginal,
                    UndoTrail.keptAnOriginalLine(
                        course: course, section: section, phase: phase,
                        keptOriginals: keptOriginals, noLongerInTheList: noLongerInTheList
                    )
                )
            }
            UndoTrailHook.keptWhatItReplacedLine = { course, section, isUndo, keptOriginals, keptOfWhatItHoldsNow, putBackFromAKeptOriginal, pagesOfTheStep in
                ActivityTrail.note(
                    .undoKeptWhatItReplaced,
                    UndoTrail.keptWhatItReplacedLine(
                        course: course, section: section, isUndo: isUndo,
                        keptOriginals: keptOriginals, keptOfWhatItHoldsNow: keptOfWhatItHoldsNow,
                        putBackFromAKeptOriginal: putBackFromAKeptOriginal, pagesOfTheStep: pagesOfTheStep
                    )
                )
            }
            UndoTrailHook.leftNewestLine = { course, section, isUndo, refusal in
                ActivityTrail.note(
                    .undoRefusedForAChangeLeftPartWay,
                    UndoTrail.leftNewestLine(course: course, section: section, isUndo: isUndo, refusal: refusal)
                )
            }
        }
    }

    /// `ICS3U/1 · the undo list could not put back 2 files left part way by
    /// a change that stopped, because what it needs to put them back is no
    /// longer in the list, and cleared the list. What “A.md” held before is
    /// kept beside it as the hidden file “.A.md.plantoir-undo-4-apply-orig”.`
    /// One sentence per kept original; none when nothing is kept.
    static func couldNotPutBackLine(course: String, section: Int?, phase: UndoPhase, leftPartWay: Int, keptOriginals: [String]) -> String {
        var line: String = UndoTrail.prefix(course: course, section: section)
        let counted: String = leftPartWay == 1 ? "1 file" : "\(leftPartWay) files"
        line += "the undo list could not put back \(counted) left part way by \(UndoTrail.what(phase)) that stopped, "
        line += "because what it needs to put \(leftPartWay == 1 ? "it" : "them") back is no longer in the list, and cleared the list."
        for kept in keptOriginals {
            line += " What \(JournaledStepError.placeName(ofKept: kept)) held before is kept beside it as the hidden file “\(kept)”."
        }
        return line
    }

    /// `ICS3U/1 · the undo list settled a change that stopped. What “A.md”
    /// held before is kept beside it as the hidden file
    /// “.A.md.plantoir-undo-4-apply-orig”, because it differs from what the
    /// list recorded.` For a kept original in `noLongerInTheList` (its bytes
    /// exactly what the list recorded) the reason is `because the list no
    /// longer holds a copy of it.` (the first review of U3c, LOW 2).
    static func keptAnOriginalLine(
        course: String, section: Int?, phase: UndoPhase, keptOriginals: [String], noLongerInTheList: [String] = []
    ) -> String {
        var line: String = UndoTrail.prefix(course: course, section: section)
        line += "the undo list settled \(UndoTrail.what(phase)) that stopped."
        for kept in keptOriginals {
            let because: String = noLongerInTheList.contains(kept)
                ? "because the list no longer holds a copy of it"
                : "because it differs from what the list recorded"
            line += " What \(JournaledStepError.placeName(ofKept: kept)) held before is kept beside it as the hidden file “\(kept)”, \(because)."
        }
        return line
    }

    /// `ICS3U/1 · Undo put back “A.md” from what was kept beside it, but the
    /// list could not keep a copy of all it needs for this change, so what
    /// it could not keep stays beside the page, and the next Undo or Redo of
    /// this change uses it. What “A.md” held a moment before is kept beside
    /// it as the hidden file “.A.md.plantoir-undo-4-undo-orig”.` A kept
    /// original it put back whose bytes the list would not take is said as
    /// `What “A.md” holds now is kept beside it as the hidden file “…”.`
    /// Nothing is said to be withheld or cleared: the step stays on the
    /// list with both directions offered (Russell's ruling of 2026-11-20,
    /// night; the second review of U3c, MEDIUM and LOW 1).
    static func keptWhatItReplacedLine(
        course: String, section: Int?, isUndo: Bool, keptOriginals: [String], keptOfWhatItHoldsNow: [String] = [],
        putBackFromAKeptOriginal: [String]? = nil, pagesOfTheStep: [String] = []
    ) -> String {
        // Each kept file is given by its path in the working folder, so two
        // pages with the same name in two sections are two pages (the
        // part-two review of U4b, LOW 4). A bare hidden name stands for a
        // page at the top of the working folder. `pagesOfTheStep` is every
        // page the step changes, by path: a named page whose file name
        // another of them shares is named by its path, even when that other
        // page is not named here (U4b2-4 review 1, LOW 1).
        var everyKept: [String] = []
        for kept in keptOriginals {
            everyKept.append(kept)
        }
        for kept in keptOfWhatItHoldsNow {
            everyKept.append(kept)
        }
        var pages: [String] = []
        for kept in everyKept {
            let page: String = UndoTrail.pageOfKept(kept)
            if !pages.contains(page) {
                pages.append(page)
            }
        }
        var pagesThatCouldBeMistaken: [String] = []
        for page in pages {
            pagesThatCouldBeMistaken.append(page)
        }
        for page in pagesOfTheStep {
            if !pagesThatCouldBeMistaken.contains(page) {
                pagesThatCouldBeMistaken.append(page)
            }
        }
        let which: String = isUndo ? "Undo" : "Redo"
        // Said "from what was kept beside it" of a page only when it was:
        // an Undo or a Redo whose content came from the list, and whose
        // outgoing bytes the list would not take
        // (`storeWhatTheOtherDirectionNeeds`, U4a), put the page back from
        // the list (the U4a sweep, LOW 1), decided page by page (U4b part
        // one's review, LOW 1), each page by its place in the working
        // folder, never by its name alone (the part-two review, LOW 4).
        // Nil: every page named was.
        var fromTheList: [String] = []
        var fromKept: [String] = []
        for page in pages {
            let named: String = UndoTrail.nameOnTheLine(page, among: pagesThatCouldBeMistaken, course: course)
            if putBackFromAKeptOriginal == nil || putBackFromAKeptOriginal?.contains(page) == true {
                fromKept.append(named)
            } else {
                fromTheList.append(named)
            }
        }
        var line: String = UndoTrail.prefix(course: course, section: section)
        if pages.isEmpty {
            line += "\(which) put back a page"
        } else if fromKept.isEmpty {
            line += "\(which) put back \(fromTheList.joined(separator: ", "))"
        } else if fromTheList.isEmpty {
            line += "\(which) put back \(fromKept.joined(separator: ", ")) from what was kept beside it"
        } else {
            line += "\(which) put back \(fromTheList.joined(separator: ", ")), and put back "
            line += "\(fromKept.joined(separator: ", ")) from what was kept beside it"
        }
        line += ", but the list could not keep a copy of all it needs for this change, "
        line += "so what it could not keep stays beside the page, and the next Undo or Redo of this change uses it."
        for kept in keptOriginals {
            let named: String = UndoTrail.nameOnTheLine(UndoTrail.pageOfKept(kept), among: pagesThatCouldBeMistaken, course: course)
            let hidden: String = (kept as NSString).lastPathComponent
            line += " What \(named) held a moment before is kept beside it as the hidden file “\(hidden)”."
        }
        for kept in keptOfWhatItHoldsNow {
            let named: String = UndoTrail.nameOnTheLine(UndoTrail.pageOfKept(kept), among: pagesThatCouldBeMistaken, course: course)
            let hidden: String = (kept as NSString).lastPathComponent
            line += " What \(named) holds now is kept beside it as the hidden file “\(hidden)”."
        }
        return line
    }

    /// The page a kept file stands beside, by its place in the working
    /// folder: the kept file's folder plus the page's name.
    /// `courses/ICS3U/Section 1/.index.md.plantoir-undo-4-undo-orig` gives
    /// `courses/ICS3U/Section 1/index.md`; a bare hidden name gives the
    /// page's name alone.
    static func pageOfKept(_ kept: String) -> String {
        let hidden: String = (kept as NSString).lastPathComponent
        let folder: String = (kept as NSString).deletingLastPathComponent
        let pageName: String = UndoSwap.placeOfStagedName(hidden) ?? hidden
        if folder.isEmpty {
            return pageName
        }
        return folder + "/" + pageName
    }

    /// A page as the line names it, quoted: by its file name (“index.md”),
    /// or, when another page in `pages` has the same file name, by its path
    /// inside the course (“Section 1/index.md”), so the two are told apart.
    /// A page not under `courses/<course>/` (at the top of the working
    /// folder, in another course, or with no course given) is then named by
    /// its whole path in the working folder (U4b2-4 review 1, LOW 3). Names
    /// that differ only in capitals are different names.
    static func nameOnTheLine(_ page: String, among pages: [String], course: String) -> String {
        let pageName: String = (page as NSString).lastPathComponent
        var sharesItsName: Bool = false
        for other in pages {
            if other != page && (other as NSString).lastPathComponent == pageName {
                sharesItsName = true
            }
        }
        if !sharesItsName {
            return "“" + pageName + "”"
        }
        let coursePrefix: String = "courses/" + course + "/"
        if !course.isEmpty && page.hasPrefix(coursePrefix) {
            return "“" + String(page.dropFirst(coursePrefix.count)) + "”"
        }
        return "“" + page + "”"
    }

    /// `ICS3U/1 · Undo was refused: a change that stopped part way could not
    /// be put back yet, because courses/ICS3U/Section 1/Classes/A.md is in
    /// use by another program. The list is kept, and the next Undo tries
    /// again.`
    static func leftNewestLine(course: String, section: Int?, isUndo: Bool, refusal: UndoRefusal) -> String {
        let which: String = isUndo ? "Undo" : "Redo"
        var why: String
        switch refusal {
        case .fileIsInUse(let path):
            why = "\(path) is in use by another program"
        case .cannotTellNow(let path):
            why = "\(path) could not be read just now"
        case .couldNotWrite(let path, _, _):
            why = "nothing could be written beside \(path) (the disk may be full)"
        case .changedSince(let path, _):
            why = "\(path) changed while it was being put back"
        case .contentMissing(let path):
            why = "what it needs for \(path) is no longer in the list"
        case .notReadable:
            why = "it holds something this version cannot read"
        case .websiteBeforeUnknown(let target):
            why = "what \(target) showed before the deploy was never read"
        }
        return UndoTrail.prefix(course: course, section: section)
            + "\(which) was refused: a change that stopped part way could not be put back yet, because \(why). "
            + "The list is kept, and the next \(which) tries again."
    }

    /// `ICS3U/1 · `, `ICS3U · `, or nothing when there is no course.
    static func prefix(course: String, section: Int?) -> String {
        if course.isEmpty {
            return ""
        }
        var line: String = course
        if let section {
            line += "/\(section)"
        }
        return line + " · "
    }

    /// "a change", "an undo" or "a redo": the work that stopped.
    static func what(_ phase: UndoPhase) -> String {
        switch phase {
        case .begin:
            return "a change"
        case .undoing:
            return "an undo"
        case .redoing:
            return "a redo"
        }
    }

    /// `ICS3U/1 · the undo list could not record publishPages: the list was
    /// busy. The change went ahead (the list is not in use yet).`, or, by
    /// what became of the change (written only once that is known, the U3
    /// sweep, finding 2), "Nothing was changed.", "The change stopped part
    /// way; what a file held before is kept beside it." or "The change was
    /// made; its record is finished at the next chance."
    static func couldNotRecordLine(action: String, course: String, section: Int?, change: UndoUnrecordedChange, why: String) -> String {
        var line: String = ""
        if !course.isEmpty {
            line = course
            if let section {
                line += "/\(section)"
            }
            line += " · "
        }
        line += "the undo list could not record \(action): \(why). "
        switch change {
        case .nothingWasChanged:
            line += "Nothing was changed."
        case .stoppedPartWay:
            line += "The change stopped part way; what a file held before is kept beside it."
        case .madeButNotClosed:
            line += "The change was made; its record is finished at the next chance."
        }
        return line
    }

    /// `ICS3U/1 · the undo list put back 2 files left part way by a change
    /// that stopped, found 1 changed by hand since, and cleared the list`.
    static func interruptedLine(course: String, section: Int?, phase: UndoPhase, putBack: Int, inTheWay: Int) -> String {
        let counted: String = inTheWay == 1 ? "1 file" : "\(inTheWay) files"
        return rolledBackLine(course: course, section: section, phase: phase, files: putBack)
            + ", found \(counted) changed by hand since, and cleared the list"
    }

    /// `ICS3U/1 · the undo list puts the folder courses/ICS3U/made back in
    /// its place; it changed while a change that stopped had set it aside
    /// (1 file added)`, or `… keeps the folder courses/ICS3U/made, set
    /// aside by a change that stopped, as courses/ICS3U/made (kept by Undo),
    /// because something else now holds courses/ICS3U/made`. Written just
    /// before the rename, so it says what is being done.
    static func foundAFolderSetAsideLine(course: String, section: Int?, place: String, hiddenName: String, keptAs: String?, changes: String) -> String {
        var line: String = course
        if let section {
            line += "/\(section)"
        }
        if let keptAs {
            return line + " · the undo list keeps the folder \(place), set aside by a change that stopped, as \(keptAs), because something else now holds \(place)"
        }
        return line + " · the undo list puts the folder \(place) back in its place; it changed while a change that stopped had set it aside (\(changes))"
    }

    /// `ICS3U/1 · the undo list keeps the page courses/ICS3U/section1/Unit
    /// 1, Day 3.md, from a change that stopped, as
    /// courses/ICS3U/section1/Unit 1, Day 3 (kept by Undo).md, because
    /// something else now holds courses/ICS3U/section1/Unit 1, Day 3.md`.
    /// Written just before the rename. Never page text.
    static func keptAPageLine(course: String, section: Int?, place: String, keptAs: String) -> String {
        var line: String = course
        if let section {
            line += "/\(section)"
        }
        return line + " · the undo list keeps the page \(place), from a change that stopped, as \(keptAs), because something else now holds \(place)"
    }

    /// `ICS3U/1 · the undo list set aside a change that stopped part way
    /// (3 files), because a restore replaced its files; it is not judged
    /// again`; `… set aside 2 files of a change that stopped part way,
    /// because a restore replaced them; 1 other file of it will be settled
    /// as before`; or, when the list could not be reached, `ICS3U · the
    /// undo list could not be reached when a restore replaced files of the
    /// course, so any change left part way in it is still open`.
    /// A later change of the same pages (#1068) is said in a restore's place.
    static func setAsideByARestoreLine(
        course: String, section: Int?, phase: UndoPhase, files: Int, stillJudged: Int, closed: Bool, isALaterChange: Bool = false
    ) -> String {
        var line: String = course
        if let section {
            line += "/\(section)"
        }
        if !closed {
            return line + " · the undo list could not be reached when a restore replaced files of the course, so any change left part way in it is still open"
        }
        let counted: String = files == 1 ? "1 file" : "\(files) files"
        if stillJudged > 0 {
            let rest: String = stillJudged == 1 ? "1 other file" : "\(stillJudged) other files"
            let why: String = isALaterChange ? "a later change wrote them" : "a restore replaced them"
            return line + " · the undo list set aside \(counted) of \(what(phase)) that stopped part way, because \(why); \(rest) of it will be settled as before"
        }
        if isALaterChange {
            return line + " · the undo list set aside \(what(phase)) that stopped part way (\(counted)), because a later change took its place; it is not judged again"
        }
        return line + " · the undo list set aside \(what(phase)) that stopped part way (\(counted)), because a restore replaced its files; it is not judged again"
    }

    /// `ICS3U/1 · the undo list put back 2 files left part way by a change
    /// that stopped`.
    static func rolledBackLine(course: String, section: Int?, phase: UndoPhase, files: Int) -> String {
        var line: String = course
        if let section {
            line += "/\(section)"
        }
        let counted: String = files == 1 ? "1 file" : "\(files) files"
        let what: String
        switch phase {
        case .begin:
            what = "a change"
        case .undoing:
            what = "an undo"
        case .redoing:
            what = "a redo"
        }
        return line + " · the undo list put back \(counted) left part way by \(what) that stopped"
    }
}

/// When a working folder is opened in a window, the steps made with no
/// folder open join it (#899 M5): off the main actor, so the window never
/// waits on the lists' locks; a hand-over that fails leaves its line on the
/// trail (Round 30) and the steps stay for the next folder opened.
extension UndoNoFolderHandOver {

    // MARK: - Stored properties

    /// What opening a folder in a window does. A test makes the hand-over
    /// where it is asked for, to read its result at once.
    @MainActor static var whenAFolderOpens: @MainActor (URL) -> Void = UndoNoFolderHandOver.offTheMainActorUnlessTesting

    // MARK: - Computed properties

    /// The app's own: the hand-over on a task of its own; nothing under the
    /// unit suite, whose windows are built on pretend folders.
    @MainActor static var offTheMainActorUnlessTesting: @MainActor (URL) -> Void {
        return { (root: URL) in
            if WorkspaceModel.isRunningTests {
                return
            }
            Task {
                await UndoNoFolderHandOver.handOverOffTheMainActor(toWorkingFolderAt: root)
            }
        }
    }

    // MARK: - Functions

    @concurrent
    static func handOverOffTheMainActor(toWorkingFolderAt root: URL) async {
        do {
            try UndoNoFolderHandOver.handOver(toWorkingFolderAt: root)
        } catch {
            ActivityTrail.note(
                .undoCouldNotRecordAStep,
                "the undo list could not move the changes made with no working folder open onto the list of the folder "
                    + "just opened: \(error). They stay on the list of changes made with no folder open, and the next folder opened takes them."
            )
        }
    }
}

/// Which Trash the app's own trash calls go to (#899 U5b): the system's
/// Trash in the app as a teacher runs it; a `.Trash` folder in the
/// redirected home under the unit suite or `--state-dir` (UI tests), so no
/// test ever puts anything into, or takes anything out of, the real Trash.
nonisolated enum UndoTrashLocation {

    // MARK: - Stored properties

    /// A test hands in a Trash of its own (one that fails as a drive with
    /// no Trash does, say). Nil in the app.
    static let overrideSeam: UndoSeam<UndoTrashing?> = UndoSeam(nil)

    // MARK: - Computed properties

    /// `overrideSeam`'s value, read and written under its lock.
    static var override: UndoTrashing? {
        get {
            return overrideSeam.value
        }
        set {
            overrideSeam.value = newValue
        }
    }

    static var forThisProcess: UndoTrashing {
        if let override {
            return override
        }
        if RealHome.isRedirected {
            return UndoFolderTrash(folder: RealHome.forFiles.appendingPathComponent(".Trash", isDirectory: true))
        }
        return UndoSystemTrash()
    }
}

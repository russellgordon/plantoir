import XCTest
@testable import QuartzTeachers

/// u7-7a of #899 (ORDER section 13, 2026-12-13): a `removeTree` immediately
/// followed in a step's ops by a `createTree` at the SAME path is one
/// REPLACEMENT PAIR (file-formats.json -> undoJournal.opKinds.wholeOps, the
/// second exception), judged and moved as one, as a `move` is judged by its
/// two places. Undo takes the new folder out and makes the old one again
/// (from its zip, with what the zip leaves out); Redo the mirror. A stop at
/// any point leaves, once recovery has run, one whole folder at the place,
/// old or new, never neither and never a mix. Any other two ops at one path
/// stay unreadable.
///
/// Steps are made by hand (no door records a pair yet: u7-7b does), through
/// `JournaledWrite.perform`, which makes the change itself by the same swap
/// that later undoes it. `contracts/shared-rules.json` ->
/// `undo.replacementPairCases`, replayed row by row.
@MainActor
final class UndoReplacementPairTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/TST1O"

    static let zipRelative: String = "courses/_backups/TST1O/TST1O_backup_2026-12-15_replace.zip"

    /// In the held place, as a left-out zip always is (u7-3).
    static let leftOutRelative: String = UndoHeldByZip.heldPlace + "/TST1O_backup_2026-12-15_replace-leftout.zip"

    /// The old course: what the zip holds, plus one page the zip leaves out.
    static let oldPages: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\", \"version\": \"old\"}\n",
        "section1/index.md": "# Old section 1\n",
    ]

    static let leftOutPath: String = "section1/Notes left out.md"

    static let leftOutText: String = "Kept outside the backup.\n"

    /// The new course, as the replacement brings it in.
    static let newPages: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\", \"version\": \"new\"}\n",
        "section1/index.md": "# New section 1\n",
        "Concepts/Loops.md": "Loops repeat.\n",
    ]

    static let lockedNewPaths: [String] = ["section1/index.md", "Concepts/Loops.md"]

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("TST1O", isDirectory: true)
    }

    var staging: URL {
        return coursesFolder.appendingPathComponent(".TST1O.replace-staging", isDirectory: true)
    }

    var zipURL: URL {
        return root.appendingPathComponent(UndoReplacementPairTests.zipRelative)
    }

    var leftOutURL: URL {
        return root.appendingPathComponent(UndoReplacementPairTests.leftOutRelative)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-replacement-pair-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-replacement-pair-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        ReferenceLock.clearLock(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Functions: helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func resolve() -> (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    func write(_ pages: [String: String], in folder: URL) throws {
        for (path, text) in pages {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
    }

    /// A folder zipped by ditto with its parent, as Plantoir zips a course.
    func zip(_ folder: URL, to zipURL: URL) throws {
        try FileManager.default.createDirectory(at: zipURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        let zipper: Process = Process()
        zipper.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        zipper.arguments = ["-c", "-k", "--keepParent", folder.path, zipURL.path]
        try zipper.run()
        zipper.waitUntilExit()
        XCTAssertEqual(zipper.terminationStatus, 0)
    }

    func identity(of url: URL) throws -> UndoFileIdentity {
        guard case .file(let identity) = UndoFileIdentity.read(atPath: url.path) else {
            throw NSError(domain: "UndoReplacementPairTests", code: 1)
        }
        return identity
    }

    func listing(of folder: URL) throws -> UndoTreeListing {
        let reading: UndoTreeReading = UndoTreeReading.read(
            at: folder, rule: UndoTreeListing.Rule.forPlace(UndoReplacementPairTests.placePath)
        )
        guard case .tree(let listing, _) = reading else {
            throw NSError(domain: "UndoReplacementPairTests", code: 2)
        }
        return listing
    }

    /// Every file under a folder and its text, by its path inside.
    func pagesInside(_ folder: URL) -> [String: String] {
        var found: [String: String] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let item = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(item)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue,
               let data = FileManager.default.contents(atPath: url.path) {
                found[item] = String(decoding: data, as: UTF8.self)
            }
        }
        return found
    }

    func oldCourseWhole() -> [String: String] {
        var pages: [String: String] = UndoReplacementPairTests.oldPages
        pages[UndoReplacementPairTests.leftOutPath] = UndoReplacementPairTests.leftOutText
        return pages
    }

    /// What the courses folder holds by name, leaving out Backups and
    /// Plantoir's own `.internal` folder.
    func coursesFolderNames() -> [String] {
        var names: [String] = []
        let found: [String] = (try? FileManager.default.contentsOfDirectory(atPath: coursesFolder.path)) ?? []
        for name in found where name != "_backups" && name != ".internal" {
            names.append(name)
        }
        names.sort()
        return names
    }

    /// The one whole folder at the place, or a line saying what is wrong.
    func whatThePlaceHolds() -> String {
        let pages: [String: String] = pagesInside(place)
        if !FileManager.default.fileExists(atPath: place.path) {
            return "nothing"
        }
        if pages == oldCourseWhole() {
            return "old"
        }
        if pages == UndoReplacementPairTests.newPages {
            return "new"
        }
        return "a mix: \(pages.keys.sorted())"
    }

    /// The pair as `op`s: the old course taken out, held by its zip with
    /// the page the zip leaves out held by a second zip, and the new course
    /// made at the same place, every file's blob held by the list.
    func pairOps(oldListing: UndoTreeListing, newListing: UndoTreeListing) throws -> [UndoOp] {
        var removal: UndoOp = UndoOp.tree(.removeTree, path: UndoReplacementPairTests.placePath, listing: oldListing)
        removal.blobs = [oldListing.sha]
        removal.heldBy = UndoHeldBy(
            zip: UndoReplacementPairTests.zipRelative, identity: try identity(of: zipURL), inZip: "TST1O",
            leftOut: UndoHeldLeftOut(zip: UndoReplacementPairTests.leftOutRelative, identity: try identity(of: leftOutURL))
        )
        let creation: UndoOp = UndoOp.tree(.createTree, path: UndoReplacementPairTests.placePath, listing: newListing)
        return [removal, creation]
    }

    /// The old course at the place, its zip and its left-out zip in
    /// Backups, the new course staged beside it; then the pair made as one
    /// step, which takes the old out and the new in. The new course's pages
    /// are locked when `locked`, as a reference course's are. `newPages`
    /// is what the new course holds (the plain new course by default).
    func makeThePair(locked: Bool = false, newPages: [String: String] = UndoReplacementPairTests.newPages) throws {
        try write(UndoReplacementPairTests.oldPages, in: place)
        try zip(place, to: zipURL)
        let leftOutStaging: URL = root.appendingPathComponent("leftout-staging/TST1O", isDirectory: true)
        try write([UndoReplacementPairTests.leftOutPath: UndoReplacementPairTests.leftOutText], in: leftOutStaging)
        try zip(leftOutStaging, to: leftOutURL)
        try FileManager.default.removeItem(at: leftOutStaging.deletingLastPathComponent())
        try write([UndoReplacementPairTests.leftOutPath: UndoReplacementPairTests.leftOutText], in: place)
        let oldListing: UndoTreeListing = try listing(of: place)

        let newFolder: URL = staging.appendingPathComponent("TST1O", isDirectory: true)
        try write(newPages, in: newFolder)
        let newListing: UndoTreeListing = try listing(of: newFolder)
        var blobs: [Data] = [oldListing.data, newListing.data]
        for (_, text) in newPages {
            blobs.append(Data(text.utf8))
        }
        var draft: UndoOpsDraft = UndoContractKinds.draft(
            ops: try pairOps(oldListing: oldListing, newListing: newListing), blobs: blobs, root: root,
            action: "replaceReferenceCourse"
        )
        draft.takenIn[UndoReplacementPairTests.placePath] = newFolder
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(ops: draft, in: journal(), mode: .live)
        try? FileManager.default.removeItem(at: staging)
        guard case .applied = outcome else {
            XCTFail("the pair was not made: \(outcome)")
            return
        }
        XCTAssertEqual(pagesInside(place), newPages, "the pair took the old course out and the new one in")
        if locked {
            for path in UndoReplacementPairTests.lockedNewPaths {
                let url: URL = place.appendingPathComponent(path)
                try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: url.path)
                XCTAssertTrue(ReferenceLock.isLocked(url), "\(path) did not lock")
            }
        }
    }

    func word(_ outcome: UndoOutcome) -> String {
        switch outcome {
        case .undone:
            return "undone"
        case .redone:
            return "redone"
        case .notAvailable:
            return "greyed"
        case .stoppedByATest:
            return "stoppedByATest"
        case .refused:
            return "refused"
        default:
            return "\(outcome)"
        }
    }

    /// The list as a process that dies at a kill point writes it: its
    /// steps in flight are a dead process's, which recovery settles.
    func dyingJournal() -> UndoJournal {
        return UndoJournal(
            folderURL: listFolder,
            process: UndoContractReplay.goneProcess,
            processIsAlive: { process in process.pid != UndoContractReplay.goneProcess.pid }
        )
    }

    func recover() throws {
        let workingRoot: URL = root
        try dyingJournal().withLock { writer in
            _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in workingRoot })
        }
    }

    /// Whether a staged name is left anywhere in the working folder, the
    /// held place itself left out (its name carries the marker, and the
    /// left-out zip is kept there).
    func stagedNameIsLeft() -> Bool {
        guard let walker = FileManager.default.enumerator(atPath: root.path) else {
            return false
        }
        while let item = walker.nextObject() as? String {
            if item == UndoHeldByZip.heldPlace || item.hasPrefix(UndoHeldByZip.heldPlace + "/") {
                continue
            }
            if (item as NSString).lastPathComponent.contains(UndoSwap.stagedMarker) {
                return true
            }
        }
        return false
    }

    /// An empty listing's tree op of this kind at this path.
    static func emptyTree(_ kind: UndoOpKind, at path: String) -> UndoOp {
        return UndoOp.tree(kind, path: path, listing: UndoTreeListing(folders: [], files: []))
    }

    // MARK: - Functions: 1, which shapes read

    /// 1. A removeTree then a createTree at one path reads; the reverse
    /// order, a pair not adjacent, two createTrees, or a third op inside the
    /// place does not. MUST FAIL with a pair not adjacent read as one.
    func testAPairReadsAndNoOtherTwoOpsAtOnePlaceDo() {
        let path: String = UndoReplacementPairTests.placePath
        let removal: UndoOp = UndoReplacementPairTests.emptyTree(.removeTree, at: path)
        let creation: UndoOp = UndoReplacementPairTests.emptyTree(.createTree, at: path)
        let elsewhere: UndoOp = UndoOp.writeFile(path: "courses/OTHER/a.md", beforeSha: nil, afterSha: UndoHash.sha256(of: Data("a\n".utf8)))
        let inside: UndoOp = UndoOp.writeFile(path: path + "/a.md", beforeSha: nil, afterSha: UndoHash.sha256(of: Data("a\n".utf8)))

        XCTAssertTrue(UndoStep.wholeOpsStandAlone([removal, creation]), "a pair")
        XCTAssertTrue(UndoStep.wholeOpsStandAlone([elsewhere, removal, creation]), "a pair after another op")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([creation, removal]), "made, then taken out")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([removal, elsewhere, creation]), "a pair not adjacent")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([creation, creation]), "two createTrees")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([removal, removal]), "two removeTrees")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([removal, creation, inside]), "a third op inside the place")
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([removal, creation, creation]), "a second createTree after the pair")
        XCTAssertFalse(
            UndoStep.wholeOpsStandAlone([removal, UndoReplacementPairTests.emptyTree(.createTree, at: path + "/inner")]),
            "a removeTree then a createTree inside it"
        )
        XCTAssertTrue(
            UndoStep.wholeOpsStandAlone([removal, UndoReplacementPairTests.emptyTree(.createTree, at: "courses/OTHER")]),
            "two trees at two places, as before"
        )
    }

    // MARK: - Functions: 2 and 3, Undo and Redo

    /// 2. Undo: the new folder goes, the old one is made again from its zip
    /// with the page the zip leaves out, and nothing is left beside the
    /// place. MUST FAIL with the pair judged one side at a time.
    func testUndoPutsTheOldFolderBackFromItsZip() throws {
        try makeThePair()

        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")

        XCTAssertEqual(whatThePlaceHolds(), "old")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"], "nothing beside the place")
        XCTAssertFalse(stagedNameIsLeft(), "a staged name was left")
    }

    /// 2b. A locked new folder is taken out whole by the Undo; and when the
    /// Undo is set back (the old one cannot go in), the locked folder is at
    /// its place, its files locked as they were. MUST FAIL if the take-out
    /// is not set back, or a flag is lifted outside the `-gone` folder.
    func testALockedFolderIsTakenOutWholeOrLeftLockedAsItWas() throws {
        try makeThePair(locked: true)
        UndoKillPoints.fileInUseAtSwap = { index in index == 1 }

        let refused: String = word(journal().undoNewest(resolveRoot: resolve()))

        XCTAssertNotEqual(refused, "undone")
        XCTAssertEqual(whatThePlaceHolds(), "new")
        for path in UndoReplacementPairTests.lockedNewPaths {
            XCTAssertTrue(ReferenceLock.isLocked(place.appendingPathComponent(path)), "\(path) lost its flag")
        }
        XCTAssertEqual(coursesFolderNames(), ["TST1O"], "nothing beside the place")

        UndoKillPoints.fileInUseAtSwap = nil
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(whatThePlaceHolds(), "old")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"], "the locked folder went whole")
        XCTAssertFalse(stagedNameIsLeft(), "a folder of locked files was left")
    }

    /// 3. Redo after Undo takes the old folder out again and makes the new
    /// one from the list, byte for byte; Undo again works.
    func testRedoPutsTheNewFolderBackAndUndoWorksAgain() throws {
        try makeThePair()
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")

        XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone")
        XCTAssertEqual(whatThePlaceHolds(), "new")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"])

        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(whatThePlaceHolds(), "old")
        XCTAssertFalse(stagedNameIsLeft())
    }

    // MARK: - Functions: 4, changed since and zips

    /// 4a. The new folder changed since: Undo is not made, and both folders
    /// are as they were.
    func testTheNewFolderChangedSinceIsNotUndone() throws {
        try makeThePair()
        try write(["section1/Added since.md": "Added.\n"], in: place)

        XCTAssertNotEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")

        var expected: [String: String] = UndoReplacementPairTests.newPages
        expected["section1/Added since.md"] = "Added.\n"
        XCTAssertEqual(pagesInside(place), expected)
        XCTAssertEqual(coursesFolderNames(), ["TST1O"])
    }

    /// 4b. The old folder's zip gone: Undo greyed, nothing changed.
    func testTheZipGoneGreysTheUndo() throws {
        try makeThePair()
        try FileManager.default.removeItem(at: zipURL)

        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed")
        XCTAssertEqual(whatThePlaceHolds(), "new")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"])
    }

    /// 4c. The old folder's zip replaced by a copy after the Undo: Redo
    /// greyed (the old folder could never be made again), nothing changed.
    func testTheZipChangedGreysTheRedo() throws {
        try makeThePair()
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        let copy: URL = root.appendingPathComponent("copy.zip")
        try FileManager.default.copyItem(at: zipURL, to: copy)
        try FileManager.default.removeItem(at: zipURL)
        try FileManager.default.moveItem(at: copy, to: zipURL)

        XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "greyed")
        XCTAssertEqual(whatThePlaceHolds(), "old")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"])
    }

    /// 4d. The old folder changed since the Undo: Redo is not made, and the
    /// old folder is as it is.
    func testTheOldFolderChangedSinceIsNotRedone() throws {
        try makeThePair()
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        try write(["section1/index.md": "# Old section 1, edited\n"], in: place)

        XCTAssertNotEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone")
        XCTAssertEqual(pagesInside(place)["section1/index.md"], "# Old section 1, edited\n")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"])
    }

    // MARK: - Functions: 5, a stop at each rename and each unzip

    /// 5. Undo, then Redo, stopped at each point (before the take-out,
    /// between the take-out and the take-in, after the unzip, after the
    /// last rename, while the folder taken out is deleted), then
    /// recovery: one whole folder at the place, old or new, and nothing
    /// beside it. MUST FAIL with the new folder renamed away before the old
    /// one is checked, or a folder taken out left behind after the take-in.
    func testAStopAtEachPointThenRecoveryLeavesOneWholeFolder() async throws {
        let points: [(name: String, point: UndoKillPoint)] = [
            (name: "before the take-out", point: .beforeSwap(0)),
            (name: "between the take-out and the take-in", point: .beforeSwap(1)),
            (name: "after the unzip", point: .afterTheUnzip),
            (name: "after the last rename", point: .afterTheLastSwap),
            (name: "while the folder taken out is deleted", point: .whileDeletingAFolder),
        ]
        for direction in ["undo", "redo"] {
            for stop in points {
                try await tearDown()
                try await setUp()
                try makeThePair()
                if direction == "redo" {
                    XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
                }
                let wanted: UndoKillPoint = stop.point
                UndoKillPoints.hook = { point in point == wanted }
                let outcome: UndoOutcome = direction == "undo"
                    ? dyingJournal().undoNewest(resolveRoot: resolve())
                    : dyingJournal().redoNewest(resolveRoot: resolve())
                UndoKillPoints.hook = nil
                XCTAssertEqual(word(outcome), "stoppedByATest", "\(direction), \(stop.name)")

                try recover()

                let holds: String = whatThePlaceHolds()
                XCTAssertTrue(holds == "old" || holds == "new", "\(direction), \(stop.name): the place holds \(holds)")
                XCTAssertEqual(coursesFolderNames(), ["TST1O"], "\(direction), \(stop.name): something left beside the place")
                XCTAssertFalse(stagedNameIsLeft(), "\(direction), \(stop.name): a staged name was left")
            }
        }

        // The same stop after the last rename, of an Undo of a new course
        // Obsidian opened after it was made (its layout file rewritten):
        // the folder set aside is still the one taken out, as made, so
        // recovery finishes the take-out by the swap's own rule and keeps
        // nothing beside the place (the review of u7-7a, LOW 1).
        try await tearDown()
        try await setUp()
        var openedPages: [String: String] = UndoReplacementPairTests.newPages
        openedPages[UndoObsidianFirstOpen.layoutFile] = "{}\n"
        try makeThePair(newPages: openedPages)
        try write([UndoObsidianFirstOpen.layoutFile: "{\n  \"main\": {\n    \"id\": \"obsidian\"\n  }\n}"], in: place)
        UndoKillPoints.hook = { point in point == .afterTheLastSwap }
        let outcome: UndoOutcome = dyingJournal().undoNewest(resolveRoot: resolve())
        UndoKillPoints.hook = nil
        XCTAssertEqual(word(outcome), "stoppedByATest", "undo of an opened course, after the last rename")

        try recover()

        XCTAssertEqual(whatThePlaceHolds(), "old", "undo of an opened course, after the last rename")
        XCTAssertEqual(coursesFolderNames(), ["TST1O"], "undo of an opened course, after the last rename: the folder taken out was kept beside the place")
        XCTAssertFalse(stagedNameIsLeft(), "undo of an opened course, after the last rename: a staged name was left")
    }

    // MARK: - Functions: 6, the contract's rows

    /// 6. Every `undo.replacementPairCases` row: the shape reads or does
    /// not, and the pair is judged by what its place holds.
    func testEveryReplacementPairCaseReplays() throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let rows: [[String: Any]] = try XCTUnwrap(undo["replacementPairCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(rows.count, 10)
        let path: String = UndoReplacementPairTests.placePath
        let oldFolder: UndoTreeListing = UndoTreeListing(
            folders: ["section1"],
            files: [UndoTreeListing.File(path: "section1/index.md", sha: UndoHash.sha256(of: Data("old\n".utf8)))]
        )
        let newFolder: UndoTreeListing = UndoTreeListing(
            folders: ["section1"],
            files: [UndoTreeListing.File(path: "section1/index.md", sha: UndoHash.sha256(of: Data("new\n".utf8)))]
        )
        for row in rows {
            let name: String = row["name"] as? String ?? "?"
            if let shape = row["ops"] as? [String] {
                var ops: [UndoOp] = []
                for given in shape {
                    let parts: [Substring] = given.split(separator: " ")
                    let kind: UndoOpKind = parts[0] == "removeTree" ? .removeTree : (parts[0] == "createTree" ? .createTree : .writeFile)
                    let at: String = parts.count > 1 ? String(parts[1]) : path
                    if kind == .writeFile {
                        ops.append(UndoOp.writeFile(path: at, beforeSha: nil, afterSha: UndoHash.sha256(of: Data("a\n".utf8))))
                    } else {
                        ops.append(UndoReplacementPairTests.emptyTree(kind, at: at))
                    }
                }
                let readable: Bool = UndoStep.wholeOpsStandAlone(ops)
                XCTAssertEqual(readable, row["readable"] as? Bool, "replacementPairCases '\(name)'")
                continue
            }
            let holds: String = try XCTUnwrap(row["placeHolds"] as? String, name)
            let scratch: URL = root.appendingPathComponent("row-\(UUID().uuidString)", isDirectory: true)
            let at: URL = scratch.appendingPathComponent(path, isDirectory: true)
            switch holds {
            case "theOldFolder":
                try write(["section1/index.md": "old\n"], in: at)
            case "theNewFolder":
                try write(["section1/index.md": "new\n"], in: at)
            case "theNewFolderChanged":
                try write(["section1/index.md": "new\n", "section1/added.md": "added\n"], in: at)
            case "anEmptyFolder":
                try FileManager.default.createDirectory(at: at, withIntermediateDirectories: true)
            case "nothing":
                try FileManager.default.createDirectory(at: at.deletingLastPathComponent(), withIntermediateDirectories: true)
            default:
                XCTFail("replacementPairCases '\(name)': no such place \(holds)")
            }
            let removal: UndoOp = UndoOp.tree(.removeTree, path: path, listing: oldFolder)
            let creation: UndoOp = UndoOp.tree(.createTree, path: path, listing: newFolder)
            let state: UndoOpState = UndoCheck.replacementPairState(
                removal: removal, creation: creation, root: scratch, places: UndoMemoryPlaces()
            )
            XCTAssertEqual(UndoCheck.verdict(for: state, direction: .backward).rawValue, row["undo"] as? String, "replacementPairCases '\(name)': undo")
            XCTAssertEqual(UndoCheck.verdict(for: state, direction: .forward).rawValue, row["redo"] as? String, "replacementPairCases '\(name)': redo")
        }
    }
}

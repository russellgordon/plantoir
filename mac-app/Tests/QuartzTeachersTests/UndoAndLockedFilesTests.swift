import XCTest
@testable import QuartzTeachers

/// Rulings 220.4 and 220.5 (2026-12-24, #1160): a locked file never stops
/// an Undo or a Redo unless it is the teacher's own, and then the message
/// names it and says how to unlock it. Real locked files, only inside a
/// folder each test makes.
final class UndoAndLockedFilesTests: XCTestCase {

    // MARK: - Stored properties

    static let page: String = "courses/TST1O/section1/Unit 1, Day 3.md"
    static let picture: String = "courses/TST1O/Media/Course outline.pdf"
    static let slashInItsName: String = "courses/TST1O/Media/Quiz 9:10.pdf"
    static let settings: String = "courses/TST1O/course_config.json"
    static let hidden: String = "courses/TST1O/.obsidian/app.json"
    static let style: String = "courses/TST1O/.publish_state/site.css"
    static let script: String = "courses/TST1O/Media/sketch.js"

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    // MARK: - Functions

    override func setUpWithError() throws {
        scratchURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("locked-files-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: scratchURL, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        // Every lock a test set is inside its own folder.
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(at: scratchURL, includingPropertiesForKeys: nil)
        while let item = walker?.nextObject() as? URL {
            if ReferenceLock.isLocked(item) {
                try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: item.path)
            }
        }
        try FileManager.default.removeItem(at: scratchURL)
    }

    private func lock(_ path: String, in root: URL) throws {
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: root.appendingPathComponent(path).path)
    }

    private func isLocked(_ path: String, in root: URL) -> Bool {
        return ReferenceLock.isLocked(root.appendingPathComponent(path))
    }

    private func text(_ path: String, in root: URL) -> String? {
        return try? String(contentsOf: root.appendingPathComponent(path), encoding: .utf8)
    }

    /// One step that changes each of `paths` from "before" to "after".
    private func step(changing paths: [String], named name: String) throws -> (root: URL, journal: UndoJournal) {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: scratchURL, named: name)
        var changes: [UndoFileChange] = []
        for path in paths {
            try UndoContractReplay.write("before\n", to: path, in: place.root)
            changes.append(UndoFileChange(relativePath: path, before: Data("before\n".utf8), after: Data("after\n".utf8)))
        }
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let made: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: changes, root: place.root, action: "rollOver"), in: journal
        )
        guard case .applied = made else {
            XCTFail("the step was not made: \(made)")
            return (place.root, journal)
        }
        return (place.root, journal)
    }

    private func words(_ key: String, page: String = "") throws -> String {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let sentence: String = try XCTUnwrap(wording[key] as? String, key)
        return sentence.replacingOccurrences(of: "{action}", with: "Roll Over").replacingOccurrences(of: "{page}", with: page)
    }

    private func said(_ outcome: UndoOutcome, _ direction: UndoDirection, root: URL) -> String? {
        let judged: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer(
            isEnabled: true, title: direction == .backward ? "Undo Roll Over" : "Redo Roll Over", course: "TST1O", hasWorkingFolder: true,
            workingFolderID: "id", workingFolderPath: root.path, seq: 1, courseAfterTheMove: "TST1O"
        )
        return EditUndoWording.whatToSay(outcome, direction, judged: judged, workingFolder: root)?.sentence
    }

    /// `lockedFiles.whoseFileCases`: whose a file is. MUST FAIL with a
    /// teacher's script counted as Plantoir's.
    func testWhoseAFileIsFollowsTheContractsList() throws {
        let block: [String: Any] = try XCTUnwrap(try UndoContractReplay.undoBlock()["lockedFiles"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["whoseFileCases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 10)
        for testCase in cases {
            let path: String = try XCTUnwrap(testCase["path"] as? String)
            let whose: String = try XCTUnwrap(testCase["whose"] as? String)
            XCTAssertEqual(UndoLockedFile.isTheTeachersOwn(path) ? "teacher" : "plantoir", whose, path)
        }
        let list: [String: Any] = try XCTUnwrap(block["plantoirsOwnFiles"] as? [String: Any])
        XCTAssertEqual(UndoLockedFile.plantoirsOwnFileNames, try XCTUnwrap(list["names"] as? [String]))
    }

    /// Plantoir's own file, locked, is unlocked: the Undo and the Redo go
    /// ahead. MUST FAIL with the lock left to stop them.
    func testPlantoirsOwnLockedFileNeverStopsAnUndoOrARedo() throws {
        for path in [UndoAndLockedFilesTests.settings, UndoAndLockedFilesTests.hidden, UndoAndLockedFilesTests.style] {
            let made: (root: URL, journal: UndoJournal) = try step(changing: [path], named: UUID().uuidString)
            try lock(path, in: made.root)
            let undone: UndoOutcome = made.journal.undoNewest(resolveRoot: { _ in made.root })
            guard case .undone = undone else {
                XCTFail("\(path): \(undone)")
                continue
            }
            XCTAssertEqual(text(path, in: made.root), "before\n")
            try lock(path, in: made.root)
            let redone: UndoOutcome = made.journal.redoNewest(resolveRoot: { _ in made.root })
            guard case .redone = redone else {
                XCTFail("\(path): \(redone)")
                continue
            }
            XCTAssertEqual(text(path, in: made.root), "after\n")
            XCTAssertEqual(UndoContractKinds.stagedLeftovers(in: made.root), [])
        }
    }

    /// A file of Plantoir's own that the step added, locked since, is
    /// removed by the Undo; one the step moved goes back. MUST FAIL with
    /// only a replaced file unlocked.
    func testPlantoirsOwnLockedFileIsRemovedOrMovedBack() throws {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: scratchURL, named: "removed")
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let added: UndoFileChange = UndoFileChange(relativePath: UndoAndLockedFilesTests.hidden, before: nil, after: Data("{}\n".utf8))
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: [added], root: place.root, action: "rollOver"), in: journal)
        try lock(UndoAndLockedFilesTests.hidden, in: place.root)
        guard case .undone = journal.undoNewest(resolveRoot: { _ in place.root }) else {
            return XCTFail("the locked file stopped the Undo that removes it")
        }
        XCTAssertNil(text(UndoAndLockedFilesTests.hidden, in: place.root))

        let from: String = "courses/TST1O/.records/site.json"
        let to: String = "courses/TST1O/.records/earlier.json"
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        XCTAssertEqual(try UndoContractKinds.moveAPage(from: from, to: to, root: place.root, journal: journal, places: places), "applied")
        try lock(to, in: place.root)
        guard case .undone = journal.undoNewest(resolveRoot: { _ in place.root }, places: places) else {
            return XCTFail("the locked file stopped the Undo that moves it")
        }
        XCTAssertEqual(text(from, in: place.root), "page\n")
    }

    /// The teacher's own page or PDF, locked, is never unlocked: it stops
    /// the Undo and the Redo, and the message names it with the steps. MUST
    /// FAIL with a PDF unlocked, or with "Wait a moment" said.
    func testTheTeachersOwnLockedFileIsNamedAndNeverUnlocked() throws {
        let teachersFiles: [(path: String, name: String)] = [
            (path: UndoAndLockedFilesTests.page, name: "Unit 1, Day 3"),
            (path: UndoAndLockedFilesTests.picture, name: "Course outline.pdf"),
            // A slash typed in the Finder is stored as a colon.
            (path: UndoAndLockedFilesTests.slashInItsName, name: EditUndoWording.pageName(UndoAndLockedFilesTests.slashInItsName)),
        ]
        for (path, name) in teachersFiles {
            let made: (root: URL, journal: UndoJournal) = try step(changing: [path], named: UUID().uuidString)
            try lock(path, in: made.root)
            let refusedUndo: UndoOutcome = made.journal.undoNewest(resolveRoot: { _ in made.root })
            XCTAssertEqual(said(refusedUndo, .backward, root: made.root), try words("editUndoPageLocked", page: name))
            XCTAssertTrue(isLocked(path, in: made.root), "\(path) was unlocked")
            XCTAssertEqual(text(path, in: made.root), "after\n")
            try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: made.root.appendingPathComponent(path).path)
            guard case .undone = made.journal.undoNewest(resolveRoot: { _ in made.root }) else {
                XCTFail("the Undo did not go ahead once the file was unlocked")
                continue
            }
            try lock(path, in: made.root)
            let refusedRedo: UndoOutcome = made.journal.redoNewest(resolveRoot: { _ in made.root })
            XCTAssertEqual(said(refusedRedo, .forward, root: made.root), try words("editRedoPageLocked", page: name))
            XCTAssertTrue(isLocked(path, in: made.root), "\(path) was unlocked")
            try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: made.root.appendingPathComponent(path).path)
            guard case .redone = made.journal.redoNewest(resolveRoot: { _ in made.root }) else {
                XCTFail("the Redo did not go ahead once the file was unlocked")
                continue
            }
            XCTAssertEqual(text(path, in: made.root), "after\n")
        }
    }

    /// A script the teacher can see, brought in by a step and locked since,
    /// is theirs: the Undo that would take it away stops and names it (the
    /// review of 220-D, MEDIUM 1). MUST FAIL with it unlocked and removed.
    func testATeachersOwnScriptIsNeverUnlockedAndRemoved() throws {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: scratchURL, named: "script")
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let script: String = UndoAndLockedFilesTests.script
        let added: UndoFileChange = UndoFileChange(relativePath: script, before: nil, after: Data("draw();\n".utf8))
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: [added], root: place.root, action: "rollOver"), in: journal)
        try lock(script, in: place.root)
        let outcome: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        XCTAssertEqual(said(outcome, .backward, root: place.root), try words("editUndoPageLocked", page: "sketch.js"))
        XCTAssertTrue(isLocked(script, in: place.root), "the teacher's script was unlocked")
        XCTAssertEqual(text(script, in: place.root), "draw();\n")
    }

    /// A file that could not be locked again leaves one line on the
    /// activity trail (LOW 3). MUST FAIL with nothing written.
    func testAFileThatCouldNotBeLockedAgainIsRecorded() throws {
        let storeBefore: ProblemReportStore = ActivityTrail.store
        defer { ActivityTrail.store = storeBefore }
        ActivityTrail.store = ProblemReportStore(folderURL: scratchURL.appendingPathComponent("trail", isDirectory: true))
        try UndoContractReplay.write("{}\n", to: UndoAndLockedFilesTests.hidden, in: scratchURL)
        let file: URL = scratchURL.appendingPathComponent(UndoAndLockedFilesTests.hidden)
        UndoLockedFile.lockAgain(file, path: UndoAndLockedFilesTests.hidden)
        XCTAssertFalse(ActivityTrail.store.activityText(includingPrompts: false).contains("met an error"))
        UndoLockedFile.lockAgain(scratchURL.appendingPathComponent("gone.json"), path: UndoAndLockedFilesTests.settings)
        XCTAssertTrue(ActivityTrail.store.activityText(includingPrompts: false).contains(
            "Undo met an error locking a file again (\(UndoAndLockedFilesTests.settings)). The file is left unlocked."
        ))
    }

    /// An Undo that unlocks Plantoir's own file and is then stopped by the
    /// teacher's locked page is put back, that file locked again. MUST FAIL
    /// with the lock not put back.
    func testPlantoirsOwnFileIsLockedAgainWhenTheUndoIsPutBack() throws {
        let settings: String = UndoAndLockedFilesTests.settings
        let page: String = UndoAndLockedFilesTests.page
        let root: URL = scratchURL.appendingPathComponent("wf", isDirectory: true)
        var targets: [UndoSwapTarget] = []
        for path in [settings, page] {
            try UndoContractReplay.write("after\n", to: path, in: root)
            targets.append(UndoSwapTarget(
                url: root.appendingPathComponent(path), relativePath: path,
                expected: Data("after\n".utf8), replacement: Data("before\n".utf8)
            ))
            try lock(path, in: root)
        }
        XCTAssertEqual(
            UndoSwap.swap(targets, label: "4-undo", root: root, unlocksPlantoirsOwn: true),
            .refused(.couldNotWrite(path: page, problem: .locked))
        )
        for path in [settings, page] {
            XCTAssertEqual(text(path, in: root), "after\n")
            XCTAssertTrue(isLocked(path, in: root), "\(path) was left unlocked")
        }
        XCTAssertEqual(UndoContractKinds.stagedLeftovers(in: root), [])
    }

    /// Nothing but an Undo or a Redo unlocks a file, and nothing in a
    /// course kept for reference is ever unlocked. MUST FAIL with every
    /// swap unlocking, or with the course not asked about.
    func testMakingAChangeOrACourseKeptForReferenceUnlocksNothing() throws {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: scratchURL, named: "making")
        let settings: String = UndoAndLockedFilesTests.settings
        try UndoContractReplay.write("before\n", to: settings, in: place.root)
        try lock(settings, in: place.root)
        let change: UndoFileChange = UndoFileChange(relativePath: settings, before: Data("before\n".utf8), after: Data("after\n".utf8))
        let made: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: [change], root: place.root, action: "rollOver"), in: UndoJournal(folderURL: place.journalFolder)
        )
        XCTAssertEqual(made, .refused(.couldNotWrite(path: settings, problem: .locked)))
        XCTAssertTrue(isLocked(settings, in: place.root))

        let style: String = UndoAndLockedFilesTests.style
        let kept: (root: URL, journal: UndoJournal) = try step(changing: [style], named: "reference")
        try UndoContractReplay.write("{\"course_code\": \"TST1O\", \"kept_for_reference\": true}\n", to: settings, in: kept.root)
        try lock(style, in: kept.root)
        let outcome: UndoOutcome = kept.journal.undoNewest(resolveRoot: { _ in kept.root })
        XCTAssertEqual(said(outcome, .backward, root: kept.root), try words("editUndoCouldNotTellWhy"))
        XCTAssertTrue(isLocked(style, in: kept.root))
        XCTAssertEqual(text(style, in: kept.root), "after\n")
    }

    /// A locked page inside a folder the step moves first is named where it
    /// is once the move is put back, so the message finds it locked. MUST
    /// FAIL with the page named where the move had taken it.
    func testALockedPageInAFolderMovedFirstIsNamedWhereItIsNow() throws {
        let root: URL = scratchURL.appendingPathComponent("wf", isDirectory: true)
        let old: String = "courses/TST1O/Examples"
        let new: String = "courses/TST1O/Samples"
        try UndoContractReplay.write("before\n", to: old + "/Sample 1.md", in: root)
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: root.appendingPathComponent(old)).listingSha)
        try lock(old + "/Sample 1.md", in: root)
        let move: UndoOp = UndoOp.moveFolder(from: old, to: new, listingSha: listingSha)
        let targets: [UndoSwapTarget] = [
            UndoSwapTarget(
                url: root.appendingPathComponent(new), relativePath: new,
                change: .moveHere(from: root.appendingPathComponent(old), fromPath: old, op: move)
            ),
            UndoSwapTarget(
                url: root.appendingPathComponent(new + "/Sample 1.md"), relativePath: new + "/Sample 1.md",
                expected: Data("before\n".utf8), replacement: Data("after\n".utf8), stagesAtItsTurn: true
            ),
        ]
        let result: UndoSwapResult = UndoSwap.swap(targets, label: "4-redo", root: root, unlocksPlantoirsOwn: true)
        guard case .refused(let refusal) = result else {
            return XCTFail("not refused: \(result)")
        }
        XCTAssertEqual(refusal, .couldNotWrite(path: old + "/Sample 1.md", problem: .locked))
        XCTAssertEqual(
            said(.refused(refusal, clearedTheList: false), .forward, root: root), try words("editRedoPageLocked", page: "Sample 1")
        )
    }

    /// A page neither locked nor read-only keeps "Wait a moment", and the
    /// course's settings that could not be unlocked say the plain fallback.
    /// MUST FAIL with a page in use called locked.
    func testAPageMerelyInUseIsNeverCalledLocked() throws {
        let root: URL = scratchURL.appendingPathComponent("wf", isDirectory: true)
        let page: String = UndoAndLockedFilesTests.page
        try UndoContractReplay.write("after\n", to: page, in: root)
        let refusals: [UndoRefusal] = [.fileIsInUse(path: page), .cannotTellNow(path: page), .couldNotWrite(path: page, problem: .locked)]
        for refusal in refusals {
            let outcome: UndoOutcome = .refused(refusal, clearedTheList: false)
            XCTAssertEqual(said(outcome, .backward, root: root), try words("editUndoCouldNotBeChanged", page: "Unit 1, Day 3"))
        }
        let settings: UndoOutcome = .refused(.couldNotWrite(path: UndoAndLockedFilesTests.settings, problem: .locked), clearedTheList: false)
        XCTAssertEqual(said(settings, .backward, root: root), try words("editUndoCouldNotTellWhy"))
    }
}

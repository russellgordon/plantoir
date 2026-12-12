import XCTest
@testable import QuartzTeachers

/// U4d-0b of #899: Undo, Redo, put-backs and recovery make and put back
/// every name with exactly the recorded bytes (`shared-rules.json` →
/// `undo.namesAreBytes`).
///
/// Every test runs twice, once with `é` precomposed (`c3 a9`) and once
/// decomposed (`65 cc 81`), and reads names back by `readdir`, comparing
/// bytes, never Strings (a Swift String compares the two spellings as
/// equal). The helpers are U4d-0a's (`UndoNameBytesForwardTests`).
@MainActor
final class UndoNameBytesBackwardTests: XCTestCase {

    // MARK: - Stored properties

    let bytes: UndoNameBytesForwardTests = UndoNameBytesForwardTests()

    // MARK: - Computed properties

    var coursePath: String {
        return bytes.coursePath
    }

    // MARK: - Setting up

    override func setUp() async throws {
        try await bytes.setUp()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        try await bytes.tearDown()
    }

    // MARK: - Helpers

    typealias Spelling = UndoNameBytesForwardTests.Spelling

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let root: URL = bytes.root
        let outcome: UndoOutcome = bytes.journal().undoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let root: URL = bytes.root
        let outcome: UndoOutcome = bytes.journal().redoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    /// Whether the folder lists `name`'s bytes.
    func lists(_ name: String, inFolderAt path: String) -> Bool {
        return bytes.names(inFolderAt: path).contains(Array(name.utf8))
    }

    /// Recovery by another process, which finds this one gone.
    func recoverAsAnotherProcess() throws {
        let root: URL = bytes.root
        let survivor: UndoJournal = UndoJournal(folderURL: bytes.listFolder, processIsAlive: { _ in false })
        try survivor.withLock { writer in
            UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in root })
        }
    }

    // MARK: - 1 and 2: a file put back, a new file made again

    /// 1. A page removed, then Undo: put back with the bytes it had.
    /// MUST FAIL with Undo's targets rebuilt from a URL.
    func testARemovedPageIsPutBackAsItWasNamed() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let name: String = "caf" + spelling.e + ".md"
            try bytes.makeFileRaw(atPath: coursePath + "/" + name, Data("# Caf\u{E9}\n".utf8))
            let step: JournaledStep = bytes.newStep()
            step.remove(bytes.place(coursePath + "/" + name))
            try step.make()
            XCTAssertFalse(lists(name, inFolderAt: coursePath))

            undo()
            bytes.assertLists(name, inFolderAt: coursePath)
        }
    }

    /// 2. A new file, Undo, then Redo: Redo lands it with the recorded bytes.
    func testANewFileIsMadeAgainAsRecorded() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let folder: String = "Unit" + spelling.e
            let name: String = "caf" + spelling.e + ".md"
            let step: JournaledStep = bytes.newStep()
            step.writeNew(Data("# Caf\u{E9}\n".utf8), to: bytes.place(coursePath + "/" + folder + "/" + name))
            try step.make()

            undo()
            XCTAssertFalse(lists(name, inFolderAt: coursePath + "/" + folder))
            redo()
            bytes.assertLists(folder, inFolderAt: coursePath)
            bytes.assertLists(name, inFolderAt: coursePath + "/" + folder)
        }
    }

    // MARK: - 3 and 4: a folder made again

    /// 3. A made folder, Undo, Redo: every name made as recorded, and the
    /// next Undo finds it as made (its listing matches), never changed
    /// since. MUST FAIL with Redo's folders made by `createDirectory`.
    func testAMadeFolderIsMadeAgainAsRecorded() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let folder: String = "Unit" + spelling.e
            let pictures: String = "M" + spelling.e + "dias"
            let picture: String = spelling.e + "t" + spelling.e + ".png"
            let step: JournaledStep = bytes.newStep()
            step.makeTree(
                at: bytes.place(coursePath + "/" + folder), folders: [pictures],
                files: [pictures + "/" + picture: Data([0x89, 0x50, 0x4e, 0x47])]
            )
            try step.make()

            undo()
            XCTAssertFalse(lists(folder, inFolderAt: coursePath))
            redo()
            bytes.assertLists(folder, inFolderAt: coursePath)
            bytes.assertLists(pictures, inFolderAt: coursePath + "/" + folder)
            bytes.assertLists(picture, inFolderAt: coursePath + "/" + folder + "/" + pictures)
            undo()
            XCTAssertFalse(lists(folder, inFolderAt: coursePath))
        }
    }

    /// 4. A course taken in holding `Media/été.png`, Undo, Redo: the
    /// Redo's tree holds the picture with the recorded bytes.
    func testATakenInCourseIsMadeAgainAsRecorded() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let picture: String = spelling.e + "t" + spelling.e + ".png"
            let coursesPath: String = bytes.rootPath + "/courses"
            let stagedPath: String = coursesPath + "/.FSF1D.setup-staging"
            try bytes.makeFolderRaw(atPath: stagedPath)
            try bytes.makeFolderRaw(atPath: stagedPath + "/Media")
            try bytes.makeFileRaw(atPath: stagedPath + "/Media/" + picture, Data([1, 2, 3]))
            try bytes.makeFileRaw(atPath: stagedPath + "/course_config.json", Data("{\"course_code\": \"FSF1D\"}\n".utf8))
            let step: JournaledStep = bytes.newStep(course: "FSF1D")
            try step.takeInTree(from: bytes.place(stagedPath), at: bytes.place(coursesPath + "/FSF1D"))
            try step.make()

            undo()
            XCTAssertFalse(lists("FSF1D", inFolderAt: coursesPath))
            redo()
            bytes.assertLists(picture, inFolderAt: coursesPath + "/FSF1D/Media")
        }
    }

    // MARK: - 5: a folder moved back and again

    /// 5. `Lecons` moved to `Leçons`, Undo, Redo: each lands as recorded.
    func testAMovedFolderGoesBackAndAgainAsRecorded() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let oldName: String = "Le" + spelling.c + "ons-" + spelling.e
            let newName: String = "Le" + spelling.c + "ons"
            try bytes.makeFolderRaw(atPath: coursePath + "/" + oldName)
            try bytes.makeFileRaw(atPath: coursePath + "/" + oldName + "/one.md", Data("one\n".utf8))
            let step: JournaledStep = bytes.newStep()
            XCTAssertTrue(step.moveFolder(bytes.place(coursePath + "/" + oldName), to: bytes.place(coursePath + "/" + newName)))
            try step.make()

            undo()
            bytes.assertLists(oldName, inFolderAt: coursePath)
            XCTAssertFalse(lists(newName, inFolderAt: coursePath))
            redo()
            bytes.assertLists(newName, inFolderAt: coursePath)
            XCTAssertFalse(lists(oldName, inFolderAt: coursePath))
        }
    }

    // MARK: - 6: recovery after a kill

    /// 6. A step killed after its removal of `café.md` went in, then
    /// recovered by another process: the page is back with its bytes; and
    /// when a file was written at its place meanwhile, the page is kept
    /// under a visible name whose part from the page has the page's bytes.
    /// MUST FAIL with recovery's put-back rebuilt from a URL.
    func testRecoveryPutsAPageBackAsItWasNamed() throws {
        for spelling in Spelling.allCases {
            for placeTaken in [false, true] {
                try bytes.freshStart()
                let name: String = "caf" + spelling.e + ".md"
                try bytes.makeFileRaw(atPath: coursePath + "/" + name, Data("# Caf\u{E9}\n".utf8))
                let step: JournaledStep = bytes.newStep()
                step.remove(bytes.place(coursePath + "/" + name))
                step.writeNew(Data("other\n".utf8), to: bytes.place(coursePath + "/other.md"))
                UndoKillPoints.hook = { point in
                    return point == .beforeSwap(1)
                }
                try? step.make()
                UndoKillPoints.hook = nil
                XCTAssertFalse(lists(name, inFolderAt: coursePath), "the removal went in before the kill")
                if placeTaken {
                    try bytes.makeFileRaw(atPath: coursePath + "/" + name, Data("someone else's\n".utf8))
                }

                try recoverAsAnotherProcess()
                bytes.assertLists(name, inFolderAt: coursePath)
                if placeTaken {
                    bytes.assertLists("caf" + spelling.e + " (kept by Undo).md", inFolderAt: coursePath)
                }
            }
        }
    }

    // MARK: - 6b and 6c: put-backs (the review of U4d-0, LOW 2)

    /// 6b. A step removes `café.md`, then its next swap fails as a file in
    /// use: the swap is reversed and the kept page put back with its bytes
    /// (`putBackAKeptOriginal`). MUST FAIL with the put-back made onto a
    /// URL built from the place's String.
    func testAReversedRemovalPutsThePageBackAsItWasNamed() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let name: String = "caf" + spelling.e + ".md"
            try bytes.makeFileRaw(atPath: coursePath + "/" + name, Data("# Caf\u{E9}\n".utf8))
            let step: JournaledStep = bytes.newStep()
            step.remove(bytes.place(coursePath + "/" + name))
            step.writeNew(Data("other\n".utf8), to: bytes.place(coursePath + "/other.md"))
            UndoKillPoints.fileInUseAtSwap = { index in
                return index == 1
            }
            XCTAssertThrowsError(try step.make())
            UndoKillPoints.fileInUseAtSwap = nil
            bytes.assertLists(name, inFolderAt: coursePath)
            XCTAssertFalse(lists("other.md", inFolderAt: coursePath))
        }
    }

    /// 6c. A teacher's folder `Leçons` a dead process renamed aside is put
    /// back by the tidy with its bytes. MUST FAIL with the tidy's put-back
    /// made onto a URL built from the place's String.
    func testTheTidyPutsAFolderSetAsideBackAsItWasNamed() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            let folder: String = "Le" + spelling.c + "ons"
            let aside: String = "." + folder + UndoSwap.stagedMarker + "nameBytes-orig"
            try bytes.makeFolderRaw(atPath: coursePath + "/" + aside)
            try bytes.makeFileRaw(atPath: coursePath + "/" + aside + "/one.md", Data("one\n".utf8))
            UndoSwap.tidyLeftovers(
                label: "nameBytes", beside: [bytes.place(coursePath + "/" + folder)], root: bytes.root
            )
            bytes.assertLists(folder, inFolderAt: coursePath)
            XCTAssertFalse(lists(aside, inFolderAt: coursePath))
        }
    }

    // MARK: - 7: the shadow note

    /// 7. A step with no record killed mid-step: its note names the place
    /// with its bytes, the staged file beside it carries them, and the tidy
    /// after this process is gone finishes onto the page as named. MUST
    /// FAIL with the note recording `standardizedFileURL.path`.
    func testTheShadowNoteNamesThePlaceAsGiven() throws {
        for spelling in Spelling.allCases {
            try bytes.freshStart()
            JournaledStep.modeOverride = .shadow
            let name: String = "caf" + spelling.e + ".md"
            let pagePath: String = coursePath + "/" + name
            try bytes.makeFileRaw(atPath: pagePath, Data("old\n".utf8))
            let step: JournaledStep = bytes.newStep()
            step.write(Data("new\n".utf8), to: bytes.place(pagePath))
            UndoKillPoints.hook = { point in
                return point == .beforeSwap(0)
            }
            try? step.makeWithoutARecord()
            UndoKillPoints.hook = nil

            let noteFolder: String = bytes.listFolder.path + "/" + UndoShadowStaging.folderName
            let noteNames: [String] = try FileManager.default.contentsOfDirectory(atPath: noteFolder)
            XCTAssertEqual(noteNames.count, 1)
            let noteData: Data = try Data(contentsOf: URL(fileURLWithPath: noteFolder + "/" + (noteNames.first ?? "")))
            let note: UndoShadowStaging.Note = try JSONDecoder().decode(UndoShadowStaging.Note.self, from: noteData)
            bytes.assertBytes(note.targets.first, equal: pagePath)
            var stagedBesideIt: Bool = false
            let stagedStart: [UInt8] = Array(("." + name + UndoSwap.stagedMarker).utf8)
            for entry in bytes.names(inFolderAt: coursePath) {
                if entry.starts(with: stagedStart) {
                    stagedBesideIt = true
                }
            }
            XCTAssertTrue(stagedBesideIt, "the staged file beside the page carries its bytes")

            let gone: UndoJournal = UndoJournal(folderURL: bytes.listFolder, processIsAlive: { _ in false })
            XCTAssertEqual(UndoShadowStaging.tidyLeftovers(of: gone), 1)
            XCTAssertEqual(bytes.names(inFolderAt: coursePath).count, 3, "only `.`, `..` and the page")
            bytes.assertLists(name, inFolderAt: coursePath)
        }
    }
}

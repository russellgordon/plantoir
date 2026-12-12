import XCTest
@testable import QuartzTeachers

/// U4d-0a of #899: Undo's forward write path, and every path it records,
/// keep a name's bytes (`shared-rules.json` → `undo.namesAreBytes`).
///
/// Every test runs twice, once with `é` precomposed (`c3 a9`) and once
/// decomposed (`65 cc 81`), and reads names back from the disk by
/// `readdir`, comparing bytes, never Strings: a Swift String compares the
/// two spellings as equal, so only bytes show a re-spelling. A name given
/// to the door must land, and be recorded, exactly as given.
@MainActor
final class UndoNameBytesForwardTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var rootPath: String {
        return root.path
    }

    var coursePath: String {
        return rootPath + "/courses/ICS3U"
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        JournaledStep.modeOverride = .live
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    enum Spelling: CaseIterable {
        case precomposed
        case decomposed

        // MARK: - Computed properties

        var other: Spelling {
            return self == .precomposed ? .decomposed : .precomposed
        }

        /// é in this spelling.
        var e: String {
            return self == .precomposed ? "\u{E9}" : "e\u{301}"
        }

        /// ç in this spelling.
        var c: String {
            return self == .precomposed ? "\u{E7}" : "c\u{327}"
        }
    }

    /// A fresh working folder and list for one spelling's run, holding an
    /// empty course `ICS3U`.
    func freshStart() throws {
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-name-bytes-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-name-bytes-\(unique)", isDirectory: true)
        madeFolders.append(listFolder)
        madeFolders.append(root)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses/ICS3U", isDirectory: true), withIntermediateDirectories: true
        )
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func newStep(course: String = "ICS3U") -> JournaledStep {
        return JournaledStep(
            courseCode: course, courseDirectory: root.appendingPathComponent("courses/" + course, isDirectory: true),
            section: nil, maker: UndoStepMaker.sheet("nameBytes"), holds: "course"
        )
    }

    /// The newest step's ops, as decoded from the list (JSON decoding keeps
    /// a String's bytes, measured).
    func newestOps() throws -> [UndoOp] {
        let fold: UndoFold = try journal().read()
        var newest: UndoStepRecord? = nil
        for (_, record) in fold.records {
            if newest == nil || record.step.seq > (newest?.step.seq ?? 0) {
                newest = record
            }
        }
        return try XCTUnwrap(newest).step.ops
    }

    /// Every name in a folder, as the bytes the disk stores.
    func names(inFolderAt path: String) -> [[UInt8]] {
        var result: [[UInt8]] = []
        guard let folder = opendir(path) else {
            return result
        }
        defer {
            closedir(folder)
        }
        while let entry = readdir(folder) {
            let length: Int = Int(entry.pointee.d_namlen)
            var nameBytes: [UInt8] = []
            withUnsafePointer(to: entry.pointee.d_name) { pointer in
                pointer.withMemoryRebound(to: UInt8.self, capacity: length) { bytes in
                    for index in 0..<length {
                        nameBytes.append(bytes[index])
                    }
                }
            }
            result.append(nameBytes)
        }
        return result
    }

    func hex(_ bytes: [UInt8]) -> String {
        var parts: [String] = []
        for byte in bytes {
            parts.append(String(format: "%02x", byte))
        }
        return parts.joined(separator: " ")
    }

    /// The folder at `folderPath` lists `name` with exactly its bytes.
    func assertLists(
        _ name: String, inFolderAt folderPath: String, file: StaticString = #filePath, line: UInt = #line
    ) {
        let wanted: [UInt8] = Array(name.utf8)
        let listed: [[UInt8]] = names(inFolderAt: folderPath)
        var listedHex: [String] = []
        for entry in listed {
            listedHex.append(hex(entry))
        }
        XCTAssertTrue(
            listed.contains(wanted),
            "wanted \(hex(wanted)) in \(folderPath); listed: \(listedHex.joined(separator: " | "))",
            file: file, line: line
        )
    }

    func assertBytes(
        _ given: String?, equal wanted: String, file: StaticString = #filePath, line: UInt = #line
    ) {
        let givenBytes: [UInt8] = Array((given ?? "").utf8)
        let wantedBytes: [UInt8] = Array(wanted.utf8)
        XCTAssertEqual(hex(givenBytes), hex(wantedBytes), file: file, line: line)
    }

    /// A file made by a raw exclusive create on the String's bytes.
    func makeFileRaw(atPath path: String, _ data: Data) throws {
        let descriptor: Int32 = path.withCString { characters in
            return open(characters, O_WRONLY | O_CREAT | O_EXCL, 0o644)
        }
        guard descriptor >= 0 else {
            throw NSError(domain: NSPOSIXErrorDomain, code: Int(errno))
        }
        defer {
            close(descriptor)
        }
        data.withUnsafeBytes { buffer in
            if let base = buffer.baseAddress {
                _ = write(descriptor, base, data.count)
            }
        }
    }

    func makeFolderRaw(atPath path: String) throws {
        let result: Int32 = path.withCString { characters in
            return mkdir(characters, 0o755)
        }
        guard result == 0 else {
            throw NSError(domain: NSPOSIXErrorDomain, code: Int(errno))
        }
    }

    func place(_ path: String) -> URL {
        return UndoPlacePath.url(forPath: path)
    }

    // MARK: - 1 and 2: a new file

    /// 1. `writeNew` of `Unité/café.md`, the folder missing: the folder and
    /// the file land with the given bytes, and the step's op path has them.
    /// MUST FAIL before U4d-0a for the precomposed run.
    func testANewFileAndItsNewFolderLandAsGiven() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let folder: String = "Unit" + spelling.e
            let name: String = "caf" + spelling.e + ".md"
            let step: JournaledStep = newStep()
            step.writeNew(Data("# Caf\u{E9}\n".utf8), to: place(coursePath + "/" + folder + "/" + name))
            try step.make()

            assertLists(folder, inFolderAt: coursePath)
            assertLists(name, inFolderAt: coursePath + "/" + folder)
            let ops: [UndoOp] = try newestOps()
            XCTAssertEqual(ops.count, 1)
            assertBytes(ops.first?.path, equal: "courses/ICS3U/" + folder + "/" + name)
        }
    }

    /// 2. `write` of a page absent when planned: the same.
    func testAPageAbsentWhenPlannedLandsAsGiven() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let name: String = "caf" + spelling.e + ".md"
            let step: JournaledStep = newStep()
            step.write(Data("# Caf\u{E9}\n".utf8), to: place(coursePath + "/" + name))
            try step.make()

            assertLists(name, inFolderAt: coursePath)
            assertBytes(try newestOps().first?.path, equal: "courses/ICS3U/" + name)
        }
    }

    // MARK: - 3: written over

    /// 3. `write` over a page already there under the other spelling: the
    /// page keeps the name it had (a rename over an entry keeps its name).
    func testAPageWrittenOverKeepsTheNameItHad() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let existingName: String = "caf" + spelling.other.e + ".md"
            let givenName: String = "caf" + spelling.e + ".md"
            try makeFileRaw(atPath: coursePath + "/" + existingName, Data("old\n".utf8))
            let step: JournaledStep = newStep()
            step.write(Data("new\n".utf8), to: place(coursePath + "/" + givenName))
            try step.make()

            assertLists(existingName, inFolderAt: coursePath)
            XCTAssertEqual(names(inFolderAt: coursePath).count, 3, "only `.`, `..` and the page")
            let page: Data = try Data(contentsOf: URL(fileURLWithPath: coursePath + "/" + existingName))
            XCTAssertEqual(page, Data("new\n".utf8))
        }
    }

    // MARK: - 4: a folder made

    /// 4. `makeTree` of `Unité` holding `café.md` and `Médias/été.png`:
    /// every name lands as given, and the listing read back from the disk
    /// is the one recorded. MUST FAIL before U4d-0a for the precomposed run.
    func testAMadeFolderLandsAsGivenAndListsAsRecorded() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            try makeTheFolderAndCheck(spelling: spelling, shadow: false)
        }
    }

    func makeTheFolderAndCheck(spelling: Spelling, shadow: Bool) throws {
        let folder: String = "Unit" + spelling.e
        let page: String = "caf" + spelling.e + ".md"
        let picture: String = spelling.e + "t" + spelling.e + ".png"
        let pictures: String = "M" + spelling.e + "dias"
        let step: JournaledStep = newStep()
        step.makeTree(
            at: place(coursePath + "/" + folder), folders: [pictures],
            files: [page: Data("# Page\n".utf8), pictures + "/" + picture: Data([0x89, 0x50, 0x4e, 0x47])]
        )
        if shadow {
            try step.makeWithoutARecord()
        } else {
            try step.make()
        }

        assertLists(folder, inFolderAt: coursePath)
        assertLists(page, inFolderAt: coursePath + "/" + folder)
        assertLists(pictures, inFolderAt: coursePath + "/" + folder)
        assertLists(picture, inFolderAt: coursePath + "/" + folder + "/" + pictures)
        if shadow {
            return
        }
        let ops: [UndoOp] = try newestOps()
        let op: UndoOp = try XCTUnwrap(ops.first)
        assertBytes(op.path, equal: "courses/ICS3U/" + folder)
        let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forPlace(op.path ?? "")
        let readBack: String? = UndoTreeReading.read(at: place(coursePath + "/" + folder), rule: rule).listingSha
        XCTAssertNotNil(readBack)
        XCTAssertEqual(readBack, op.listingSha, "the listing read back is not the one recorded")
    }

    // MARK: - 5: a folder moved

    /// 5. `moveFolder` to a new name `Leçons`: it lands as given, and the
    /// op's `to` has the bytes. MUST FAIL before U4d-0a for the precomposed
    /// run.
    func testAFolderMovedToANewNameLandsAsGiven() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let newName: String = "Le" + spelling.c + "ons"
            try makeFolderRaw(atPath: coursePath + "/Lecons")
            try makeFileRaw(atPath: coursePath + "/Lecons/one.md", Data("one\n".utf8))
            let step: JournaledStep = newStep()
            XCTAssertTrue(step.moveFolder(place(coursePath + "/Lecons"), to: place(coursePath + "/" + newName)))
            try step.make()

            assertLists(newName, inFolderAt: coursePath)
            XCTAssertFalse(names(inFolderAt: coursePath).contains(Array("Lecons".utf8)))
            let ops: [UndoOp] = try newestOps()
            assertBytes(ops.first?.to, equal: "courses/ICS3U/" + newName)
        }
    }

    /// 5b. One step moves `Lecons` to `Leçons` and writes a new `café.md`
    /// inside it (review of U4d-0, MEDIUM 1): the new file lands, and its
    /// op path is recorded, with the bytes given, the part inside the moved
    /// folder included. MUST FAIL with `namedPath` taking that part from
    /// `key(of:)` (`standardizedFileURL`, which re-spells it).
    func testANewFileInsideAFolderMovedInTheSameStepLandsAsGiven() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let newName: String = "Le" + spelling.c + "ons"
            let page: String = "caf" + spelling.e + ".md"
            try makeFolderRaw(atPath: coursePath + "/Lecons")
            try makeFileRaw(atPath: coursePath + "/Lecons/one.md", Data("one\n".utf8))
            let step: JournaledStep = newStep()
            XCTAssertTrue(step.moveFolder(place(coursePath + "/Lecons"), to: place(coursePath + "/" + newName)))
            step.writeNew(Data("# Caf\u{E9}\n".utf8), to: place(coursePath + "/" + newName + "/" + page))
            try step.make()

            assertLists(newName, inFolderAt: coursePath)
            assertLists(page, inFolderAt: coursePath + "/" + newName)
            var written: String? = nil
            for op in try newestOps() where op.knownKind == .writeFile {
                written = op.path
            }
            assertBytes(written, equal: "courses/ICS3U/" + newName + "/" + page)
        }
    }

    // MARK: - 6: a folder taken in

    /// 6. `takeInTree` of a staged folder holding `Media/été.png` made by a
    /// raw create: its members keep their bytes and the listing is the one
    /// recorded.
    func testAFolderTakenInKeepsItsMembersBytes() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let picture: String = spelling.e + "t" + spelling.e + ".png"
            let coursesPath: String = rootPath + "/courses"
            let stagedPath: String = coursesPath + "/.FSF1D.setup-staging"
            try makeFolderRaw(atPath: stagedPath)
            try makeFolderRaw(atPath: stagedPath + "/Media")
            try makeFileRaw(atPath: stagedPath + "/Media/" + picture, Data([1, 2, 3]))
            try makeFileRaw(atPath: stagedPath + "/course_config.json", Data("{\"course_code\": \"FSF1D\"}\n".utf8))
            let step: JournaledStep = newStep(course: "FSF1D")
            try step.takeInTree(from: place(stagedPath), at: place(coursesPath + "/FSF1D"))
            try step.make()

            assertLists(picture, inFolderAt: coursesPath + "/FSF1D/Media")
            let op: UndoOp = try XCTUnwrap(try newestOps().first)
            let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forPlace(op.path ?? "")
            let readBack: String? = UndoTreeReading.read(at: place(coursesPath + "/FSF1D"), rule: rule).listingSha
            XCTAssertNotNil(readBack)
            XCTAssertEqual(readBack, op.listingSha)
        }
    }

    // MARK: - 7: in shadow, with no record

    /// 7. A step made with no record (`makeWithoutARecord`): tests 1 and 4
    /// again. MUST FAIL before U4d-0a for the precomposed run.
    func testAStepWithNoRecordLandsNamesAsGiven() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            let folder: String = "Unit" + spelling.e
            let name: String = "caf" + spelling.e + ".md"
            let step: JournaledStep = newStep()
            step.writeNew(Data("# Caf\u{E9}\n".utf8), to: place(coursePath + "/" + folder + "/" + name))
            try step.makeWithoutARecord()
            assertLists(folder, inFolderAt: coursePath)
            assertLists(name, inFolderAt: coursePath + "/" + folder)

            try freshStart()
            try makeTheFolderAndCheck(spelling: spelling, shadow: true)
        }
    }

    // MARK: - 8: a path inside the working folder

    /// 8. A place under `/var/...` reached as `/private/var/...`, its last
    /// part accented and not on disk: named inside the working folder with
    /// exactly the given bytes. MUST FAIL before U4d-0a for the precomposed
    /// run.
    func testAPathInsideTheWorkingFolderKeepsTheGivenBytes() throws {
        for spelling in Spelling.allCases {
            try freshStart()
            guard rootPath.hasPrefix("/var/") else {
                throw XCTSkip("the temporary folder is not under /var here")
            }
            let name: String = "caf" + spelling.e + ".md"
            let relative: String? = UndoPlacePath.relative(of: "/private" + coursePath + "/" + name, under: root)
            assertBytes(relative, equal: "courses/ICS3U/" + name)
        }
    }
}

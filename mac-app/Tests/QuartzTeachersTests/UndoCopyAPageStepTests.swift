import XCTest
@testable import QuartzTeachers

/// U4d-1 of #899: Copy a Page (`CoursePageCopier.copying`, the call
/// `CopyPageSheet` makes) lands everything it creates as ONE step.
///
/// Each page is a new file (`writeNew`) at the exact byte name today's copy
/// uses, each picture a new file in the destination's Media folder, or one
/// made folder (`createTree`) when Media is missing. A page is judged hidden
/// and read the same way by the builder on the exact bytes the step writes,
/// before the step is planned; one that fails is never on disk. Nothing is
/// written over, and a copy that creates nothing makes no step.
///
/// The courses sit in `courses/` of a working folder of their own, with the
/// list in a folder of its own and the door live, so every step is
/// recorded and can be read back, undone and redone.
@MainActor
final class UndoCopyAPageStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// `CoursePageCopyTests`' course builder, pointed at `root`.
    let copyTests: CoursePageCopyTests = CoursePageCopyTests()

    // MARK: - Computed properties

    var destinationPath: String {
        return root.path + "/courses/ICS4U"
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        try freshStart()
    }

    override func tearDown() async throws {
        CoursePageCopier.beforeTheStepIsMade = nil
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            ReferenceLock.unlock(courseDirectory: folder)
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// A fresh working folder and list.
    func freshStart() throws {
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-copy-page-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-copy-page-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses", isDirectory: true), withIntermediateDirectories: true
        )
        copyTests.scratch = root
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    /// A source course `ICS4U-2025` whose `Recursion` shows `Loops` inside it
    /// and embeds one picture, and an empty two-section `ICS4U` with a
    /// `Concepts` folder (and a Media folder unless `withoutMedia`).
    func buildTwoPagesAndAPicture(
        pageName: String = "Recursion.md",
        loopsText: String = "Loops repeat work.\n",
        pictureName: String = "one.png",
        destinationPages: [(String, String)] = [],
        withoutMedia: Bool = false
    ) throws -> CoursePageCopyRequest {
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let pageTitle: String = String(pageName.dropLast(3))
        let source: CopyCourseFacts = try copyTests.makeCourse(
            at: courses.appendingPathComponent("ICS4U-2025"),
            code: "ICS4U-2025",
            sections: [1],
            sharedFolders: ["Concepts"],
            pages: [
                ("Concepts/" + pageName, "# " + pageTitle + "\n![[Loops]]\n![[" + pictureName + "]]\n"),
                ("Concepts/Loops.md", loopsText),
            ],
            media: [(pictureName, "PICTURE")]
        )
        let destination: CopyCourseFacts = try copyTests.makeCourse(
            at: courses.appendingPathComponent("ICS4U"),
            code: "ICS4U",
            sections: [1, 2],
            sharedFolders: ["Concepts"],
            pages: destinationPages,
            media: []
        )
        if withoutMedia {
            try FileManager.default.removeItem(at: destination.mediaFolderURL)
        }
        var request: CoursePageCopyRequest = CoursePageCopyRequest(
            source: source,
            page: CopyablePage(folderName: "Concepts", fileName: ExactName(bytes: Array(pageName.utf8))),
            destination: destination,
            destinationFolderName: "Concepts"
        )
        request.alsoCopiesLinkedPages = true
        return request
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The one step on the list, failing when there is not exactly one.
    func theOneStep(file: StaticString = #filePath, line: UInt = #line) throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "steps on the list", file: file, line: line)
        return try XCTUnwrap(records.last, file: file, line: line)
    }

    /// The paths of the ops of one kind, in op order.
    func paths(of kind: UndoOpKind, in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == kind {
            result.append(op.path ?? "")
        }
        return result
    }

    /// Every name in a folder, as the bytes the disk stores.
    func names(inFolderAt path: String) -> [[UInt8]] {
        return ReferenceTreeCopier.names(inFolderAt: UndoPlacePath.url(forPath: path))
    }

    func hex(_ bytes: [UInt8]) -> String {
        var parts: [String] = []
        for byte in bytes {
            parts.append(String(format: "%02x", byte))
        }
        return parts.joined(separator: " ")
    }

    func hexList(_ names: [[UInt8]]) -> [String] {
        var result: [String] = []
        for name in names {
            result.append(hex(name))
        }
        return result
    }

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    /// Every file under the destination course, by path, with its bytes.
    func destinationFiles() -> [String: Data] {
        var result: [String: Data] = [:]
        let destination: URL = root.appendingPathComponent("courses/ICS4U")
        guard let walker = FileManager.default.enumerator(atPath: destination.path) else {
            return result
        }
        while let relative = walker.nextObject() as? String {
            let url: URL = destination.appendingPathComponent(relative)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue {
                result[relative] = (try? Data(contentsOf: url)) ?? Data()
            }
        }
        return result
    }

    // MARK: - 1 and 2: one step

    /// 1. Two pages and one picture: ONE step, a new-file op per page and
    /// per picture, made by the sheet as `copyAPage`, holding the course;
    /// the bytes on disk are the bytes the step records. MUST FAIL with the
    /// pages written by `ReferenceTreeCopier.create` (no step).
    func testTwoPagesAndAPictureAreOneStep() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture()
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertEqual(outcome.pagesCreated.sorted(), ["Loops", "Recursion"])
        XCTAssertEqual(outcome.mediaCreated, 1)
        XCTAssertEqual(outcome.skipped.count, 0, "\(outcome.skipped)")

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "copyAPage")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.course, "ICS4U")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(
            paths(of: .writeFile, in: record).sorted(),
            ["courses/ICS4U/Concepts/Loops.md", "courses/ICS4U/Concepts/Recursion.md", "courses/ICS4U/Media/one.png"]
        )
        var otherKinds: [String] = []
        for op in record.step.ops where op.knownKind != .writeFile {
            otherKinds.append(op.kind)
        }
        XCTAssertEqual(otherKinds, [], "only new files")
        for op in record.step.ops {
            XCTAssertNil(op.beforeSha, "\(op.path ?? "?") was there before")
            let onDisk: Data = try Data(contentsOf: root.appendingPathComponent(op.path ?? ""))
            XCTAssertEqual(UndoHash.sha256(of: onDisk), op.afterSha, "\(op.path ?? "?"): the bytes on disk are not the step's")
        }
    }

    /// 2. The destination has no Media folder: one `createTree` of `Media`
    /// holding the picture, and the pages' new-file ops. MUST FAIL with the
    /// folder made by `createDirectory` before the step.
    func testAMissingMediaFolderIsMadeInTheStep() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture(withoutMedia: true)
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertEqual(outcome.pagesCreated.sorted(), ["Loops", "Recursion"])
        XCTAssertEqual(outcome.mediaCreated, 1)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS4U/Media"])
        XCTAssertEqual(
            paths(of: .writeFile, in: record).sorted(),
            ["courses/ICS4U/Concepts/Loops.md", "courses/ICS4U/Concepts/Recursion.md"]
        )
        XCTAssertEqual(names(inFolderAt: destinationPath + "/Media"), [Array("one.png".utf8)])
    }

    // MARK: - 3 and 4: what is not in the step

    /// 3. A page the builder would read differently (a lone carriage
    /// return) is skipped with today's reason, is not in the step, and is
    /// never on disk. MUST FAIL with the builder check skipped.
    func testAPageTheBuilderWouldReadDifferentlyIsNeverWritten() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture(
            loopsText: "---\ntitle: Loops\r---\rpublish: true\n---\nbody\n"
        )
        let loopsPath: String = destinationPath + "/Concepts/Loops.md"
        let stepSeen: SeenAtTheSeam = SeenAtTheSeam()
        CoursePageCopier.beforeTheStepIsMade = {
            stepSeen.loopsWasThere = FileManager.default.fileExists(atPath: loopsPath)
        }
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertEqual(outcome.pagesCreated, ["Recursion"])
        var loopsReason: CopySkip.Reason? = nil
        for skip in outcome.skipped where skip.name == "Loops" {
            loopsReason = skip.reason
        }
        XCTAssertEqual(loopsReason, .thePageIsWrittenInAWayPlantoirCannotBeSureOf)
        XCTAssertFalse(stepSeen.loopsWasThere, "the page was on disk before the step")
        XCTAssertFalse(FileManager.default.fileExists(atPath: loopsPath), "the page is on disk")
        XCTAssertEqual(outcome.couldNotBeRemoved, [])

        let record: UndoStepRecord = try theOneStep()
        XCTAssertFalse(
            paths(of: .writeFile, in: record).contains("courses/ICS4U/Concepts/Loops.md"), "the step holds the page"
        )
    }

    /// 4. Every page already there: nothing created, no step.
    func testACopyThatCreatesNothingMakesNoStep() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture(
            destinationPages: [("Concepts/Recursion.md", "THEIRS\n"), ("Concepts/Loops.md", "THEIRS TOO\n")]
        )
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertTrue(outcome.createdNothing)
        XCTAssertEqual(try steps().count, 0, "a step for a copy that created nothing")
        XCTAssertEqual(names(inFolderAt: destinationPath + "/Media"), [])
    }

    // MARK: - 5: a file there by the time the step is made

    /// 5. A file put at a planned page's place after the plan and before the
    /// step: nothing created, no step applied, every planned page and
    /// picture reported with today's reasons, and the file put there kept.
    /// MUST FAIL with `writeNew` replaced by `write` (the page written over).
    func testAFileThereByTheTimeOfTheStepStopsTheWholeCopy() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture()
        let theirs: URL = root.appendingPathComponent("courses/ICS4U/Concepts/Recursion.md")
        CoursePageCopier.beforeTheStepIsMade = {
            try? Data("THEIRS\n".utf8).write(to: theirs)
        }
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertTrue(outcome.createdNothing)
        XCTAssertEqual(outcome.mediaCreated, 0)
        var reasons: [String: CopySkip.Reason] = [:]
        for skip in outcome.skipped {
            reasons[skip.name] = skip.reason
        }
        XCTAssertEqual(reasons["Recursion"], .aPageOfThatNameIsAlreadyHere)
        XCTAssertEqual(reasons["Loops"], .thePageCouldNotBeWritten)
        XCTAssertEqual(reasons["one.png"], .aPictureCouldNotBeCopied)
        XCTAssertEqual(try String(contentsOf: theirs, encoding: .utf8), "THEIRS\n", "the file put there was written over")
        XCTAssertFalse(FileManager.default.fileExists(atPath: destinationPath + "/Concepts/Loops.md"))
        XCTAssertEqual(names(inFolderAt: destinationPath + "/Media"), [])
        for record in try steps() {
            XCTAssertNotEqual(record.phase, .done, "a step was applied")
        }
    }

    // MARK: - 6: names are bytes

    /// 6. A page and a picture with an accented name, in both spellings:
    /// each lands at the byte name today's copy uses (the name as given),
    /// and Undo then Redo makes them again with the same bytes, read by
    /// `readdir`. The twin of `CoursePageCopyTests.testAPicturesNameIsCarriedAsBytes`
    /// through the Undo door.
    func testAccentedNamesLandAndComeBackAsBytes() async throws {
        for spelling in ["\u{E9}", "e\u{301}"] {
            try freshStart()
            let pageName: String = "R" + spelling + "cursion.md"
            let pictureName: String = "Bone App" + spelling + "tit.jpg"
            let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture(
                pageName: pageName, pictureName: pictureName
            )
            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
            XCTAssertEqual(outcome.pagesCreated.count, 2, "\(outcome.skipped)")
            XCTAssertEqual(outcome.mediaCreated, 1)

            for pass in ["copied", "redone"] {
                let pages: [[UInt8]] = names(inFolderAt: destinationPath + "/Concepts")
                XCTAssertTrue(
                    pages.contains(Array(pageName.utf8)),
                    "\(pass): wanted \(hex(Array(pageName.utf8))); the folder holds \(hexList(pages))"
                )
                let pictures: [[UInt8]] = names(inFolderAt: destinationPath + "/Media")
                XCTAssertEqual(
                    pictures, [Array(pictureName.utf8)],
                    "\(pass): wanted \(hex(Array(pictureName.utf8))); the folder holds \(hexList(pictures))"
                )
                if pass == "copied" {
                    undo()
                    XCTAssertEqual(names(inFolderAt: destinationPath + "/Media"), [])
                    redo()
                }
            }
        }
    }

    // MARK: - 7 and 8: locks, Undo and Redo

    /// 7. Copied from a locked reference course: the copies carry no
    /// user-immutable flag.
    func testACopyFromALockedCourseIsNotLocked() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture()
        _ = ReferenceLock.lock(courseDirectory: request.source.directoryURL)
        XCTAssertTrue(
            ReferenceLock.isLocked(request.source.mediaFolderURL.appendingPathComponent("one.png")),
            "the source is not locked, so this would pass vacuously"
        )
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertEqual(outcome.pagesCreated.sorted(), ["Loops", "Recursion"])
        let destination: URL = request.destination.directoryURL
        XCTAssertFalse(ReferenceLock.isLocked(destination.appendingPathComponent("Concepts/Recursion.md")))
        XCTAssertFalse(ReferenceLock.isLocked(destination.appendingPathComponent("Concepts/Loops.md")))
        XCTAssertFalse(ReferenceLock.isLocked(destination.appendingPathComponent("Media/one.png")))
    }

    /// 8. Undo removes exactly the copies and leaves the course as before;
    /// Redo puts them back byte for byte.
    func testUndoTakesTheCopiesAwayAndRedoPutsThemBack() async throws {
        let request: CoursePageCopyRequest = try buildTwoPagesAndAPicture()
        let before: [String: Data] = destinationFiles()
        _ = await CoursePageCopier.copying(request)
        let copied: [String: Data] = destinationFiles()
        XCTAssertEqual(copied.count, before.count + 3)

        undo()
        XCTAssertEqual(destinationFiles(), before, "Undo did not leave the course as it was")
        redo()
        XCTAssertEqual(destinationFiles(), copied, "Redo did not put the copies back byte for byte")
    }
}

/// What a test saw at `CoursePageCopier.beforeTheStepIsMade`.
final class SeenAtTheSeam: Sendable {

    // MARK: - Stored properties

    private let storedLoopsWasThere: UndoSeam<Bool> = UndoSeam(false)

    // MARK: - Computed properties

    var loopsWasThere: Bool {
        get {
            return storedLoopsWasThere.value
        }
        set {
            storedLoopsWasThere.value = newValue
        }
    }
}

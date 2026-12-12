import XCTest
@testable import QuartzTeachers

/// U4c-8 of #899: one pure check answers, for the step Undo would take
/// next, whether taking out a folder it made would remove content made
/// since (row 8a's `isAsMade` false). Russell's ruling of 2026-12-11:
/// "Refusals should be a last resort. In this case we know the undo would
/// remove content. So it should be greyed out: unable to even be invoked."
/// U7's Edit menu reads it; nothing here is offered. Its answer is exactly
/// the plan's for Undo (test 7).
///
/// Every step is made LIVE (`JournaledStep.modeOverride`), in folders under
/// the temporary directory only.
@MainActor
final class UndoMadeFolderCheckTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// A folder made unreadable by a test, given its permissions back in
    /// `tearDown`.
    var lockedFolder: URL? = nil

    static let placePath: String = "courses/ICS3U"

    static let addedFolderPath: String = "courses/ICS3U/Unit 2"

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var staged: URL {
        return coursesFolder.appendingPathComponent(".ICS3U.setup-staging", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-made-folder-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-made-folder-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        if let lockedFolder {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: lockedFolder.path)
        }
        lockedFolder = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func write(_ files: [String: Data], in folder: URL) throws {
        for (path, data) in files {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
    }

    func writeText(_ text: String, at path: String) throws {
        try write([path: Data(text.utf8)], in: place)
    }

    /// The course taken in from its staged folder as one step, with the six
    /// default `.obsidian` files (row 8a's fixture).
    func takeInTheCourse() throws {
        try write(UndoObsidianFirstOpenTests.courseFiles, in: staged)
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
        try step.takeInTree(from: staged, at: place)
        try step.make()
    }

    /// What a bare first open in Obsidian wrote, as measured (row 8a's test 1).
    func openInObsidianOnce() throws {
        try writeText("{\n  \"main\": {\n    \"id\": \"obsidian\",\n    \"showSearch\": false,\n    \"searchQuery\": \"\"\n  }\n}", at: UndoObsidianFirstOpenTests.layoutPath)
        try writeText(
            "{\n  \"file-explorer\": true,\n  \"properties\": false,\n  \"sync\": true,\n  \"footnotes\": false,\n  \"bases\": true\n}",
            at: UndoObsidianFirstOpenTests.corePluginsPath
        )
        try writeText("{\n  \"cssTheme\": \"Minimal\",\n  \"showRibbon\": true\n}", at: UndoObsidianFirstOpenTests.appearancePath)
    }

    /// The check's answers for the step Undo would take next.
    func answers() -> [UndoMadeFolderCheck.OpAnswer] {
        let workingRoot: URL = root
        return UndoMadeFolderCheck.answers(in: journal(), resolveRoot: { _ in workingRoot })
    }

    /// The check's one answer, for the folder at `path`.
    func answer(at path: String = UndoMadeFolderCheckTests.placePath,
                _ file: StaticString = #filePath, line: UInt = #line) -> UndoMadeFolderCheck.Answer? {
        let found: [UndoMadeFolderCheck.OpAnswer] = answers()
        XCTAssertEqual(found.count, 1, "one createTree", file: file, line: line)
        guard let first = found.first else {
            return nil
        }
        XCTAssertEqual(first.path, path, file: file, line: line)
        return first.answer
    }

    /// The plan for Undo of the step Undo would take next, as `move` makes it.
    func planForUndo() throws -> UndoPlan {
        let offer: UndoOffer = try journal().offer()
        guard case .step(let record) = offer.undo else {
            XCTFail("no step to undo: \(offer.undo)")
            return .refused(.notReadable)
        }
        return UndoCheck.plan(
            record.step.ops, direction: .backward, root: root, journal: journal(),
            leavesApart: true, ownSeq: record.step.seq
        )
    }

    /// Test 7's agreement: `.nothingMadeSince` exactly when the plan for Undo
    /// is ready and takes the folder out; `.contentMadeSince` exactly when
    /// it would not take the folder out (refused as changed since, or, for a
    /// folder already gone, nothing there to take); `.cannotTellNow` exactly
    /// when it refuses as cannot tell now.
    func assertTheCheckAgreesWithThePlan(
        at path: String = UndoMadeFolderCheckTests.placePath,
        _ file: StaticString = #filePath, line: UInt = #line
    ) throws {
        guard let checked = answer(at: path, file, line: line) else {
            return
        }
        let plan: UndoPlan = try planForUndo()
        var takesItOut: Bool = false
        if case .ready(let targets, _, _) = plan {
            for target in targets where target.relativePath == path {
                takesItOut = true
            }
        }
        var refusedAsChangedSince: Bool = false
        var refusedAsCannotTell: Bool = false
        if case .refused(.changedSince) = plan {
            refusedAsChangedSince = true
        }
        if case .refused(.cannotTellNow) = plan {
            refusedAsCannotTell = true
        }
        switch checked {
        case .nothingMadeSince:
            XCTAssertTrue(takesItOut, "the check says nothing made since; the plan: \(plan)", file: file, line: line)
        case .contentMadeSince:
            XCTAssertFalse(takesItOut, "the check says content made since; the plan takes it out", file: file, line: line)
            XCTAssertFalse(refusedAsCannotTell, "the check says content made since; the plan cannot tell", file: file, line: line)
            if FileManager.default.fileExists(atPath: root.appendingPathComponent(path).path) {
                XCTAssertTrue(refusedAsChangedSince, "a folder there and changed: the plan: \(plan)", file: file, line: line)
            }
        case .cannotTellNow:
            XCTAssertTrue(refusedAsCannotTell, "the check cannot tell; the plan: \(plan)", file: file, line: line)
        }
    }

    // MARK: - A course just made

    /// 1. A course just landed: nothing made since.
    func testACourseJustLandedHasNothingMadeSince() throws {
        try takeInTheCourse()

        XCTAssertEqual(answer(), .nothingMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    /// 2. A page added inside, or a page changed: content made since.
    func testAPageAddedIsContentMadeSince() throws {
        try takeInTheCourse()
        try writeText("# A lesson written since\n", at: "section1/lesson.md")

        XCTAssertEqual(answer(), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    func testAPageChangedIsContentMadeSince() throws {
        try takeInTheCourse()
        try writeText("Loops repeat, and here is why.\n", at: "Concepts/Loops.md")

        XCTAssertEqual(answer(), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    /// 3. The built site made inside the course: nothing made since (row 5).
    func testABuiltSiteInsideIsNothingMadeSince() throws {
        try takeInTheCourse()
        try writeText("<html></html>\n", at: ".merged_output/index.html")

        XCTAssertEqual(answer(), .nothingMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    // MARK: - Russell's answers (a) and (b)

    /// 4. Answer (a): Obsidian's measured first open is nothing made since;
    /// a theme chosen is content made since.
    func testObsidiansFirstOpenIsNothingMadeSince() throws {
        try takeInTheCourse()
        try openInObsidianOnce()

        XCTAssertEqual(answer(), .nothingMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    func testAThemeChosenIsContentMadeSince() throws {
        try takeInTheCourse()
        try openInObsidianOnce()
        try writeText("{\n  \"cssTheme\": \"Things\",\n  \"showRibbon\": true\n}", at: UndoObsidianFirstOpenTests.appearancePath)

        XCTAssertEqual(answer(), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    /// 5. Answer (b): a page removed with nothing added, and the folder
    /// gone, are content made since.
    func testAPageRemovedIsContentMadeSince() throws {
        try takeInTheCourse()
        try FileManager.default.removeItem(at: place.appendingPathComponent("Concepts/Loops.md"))

        XCTAssertEqual(answer(), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    func testTheFolderGoneIsContentMadeSince() throws {
        try takeInTheCourse()
        try FileManager.default.removeItem(at: place)

        XCTAssertEqual(answer(), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan()
    }

    // MARK: - Cannot tell now

    /// 6. A folder inside that cannot be read: cannot tell now.
    func testAnUnreadableFolderInsideIsCannotTellNow() throws {
        try takeInTheCourse()
        let concepts: URL = place.appendingPathComponent("Concepts", isDirectory: true)
        lockedFolder = concepts
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: concepts.path)

        XCTAssertEqual(answer(), .cannotTellNow)
        try assertTheCheckAgreesWithThePlan()
    }

    /// A working folder that cannot be reached: cannot tell now (ruling 10
    /// already greys the item).
    func testAWorkingFolderThatCannotBeReachedIsCannotTellNow() throws {
        try takeInTheCourse()

        let found: [UndoMadeFolderCheck.OpAnswer] = UndoMadeFolderCheck.answers(in: journal(), resolveRoot: { _ in nil })
        XCTAssertEqual(found, [UndoMadeFolderCheck.OpAnswer(path: UndoMadeFolderCheckTests.placePath, answer: .cannotTellNow)])
    }

    // MARK: - Other steps

    /// 8. An Add folder step (U4a's `createTree` inside a course): the same
    /// op, the same rule.
    func testAnAddedFolderIsJudgedTheSameWay() throws {
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        try write(["course_config.json": Data("{}\n".utf8)], in: place)
        let folder: URL = root.appendingPathComponent(UndoMadeFolderCheckTests.addedFolderPath, isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("addFolder")
        )
        step.makeTree(at: folder, folders: [], files: ["index.md": Data("# Unit 2\n".utf8)])
        try step.make()

        XCTAssertEqual(answer(at: UndoMadeFolderCheckTests.addedFolderPath), .nothingMadeSince)
        try assertTheCheckAgreesWithThePlan(at: UndoMadeFolderCheckTests.addedFolderPath)

        try write(["lesson.md": Data("# Written since\n".utf8)], in: folder)
        XCTAssertEqual(answer(at: UndoMadeFolderCheckTests.addedFolderPath), .contentMadeSince)
        try assertTheCheckAgreesWithThePlan(at: UndoMadeFolderCheckTests.addedFolderPath)
    }

    /// 9. A step with no `createTree` (a Course Settings save): no answers.
    func testAStepWithNoMadeFolderHasNoAnswers() throws {
        try takeInTheCourse()
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("courseSettings")
        )
        step.write("{\"course_code\": \"ICS3U\", \"title\": \"Computer Science\"}\n", to: place.appendingPathComponent("course_config.json"))
        try step.make()

        XCTAssertEqual(answers(), [])
    }

    // MARK: - It writes nothing

    /// 10. The list's bytes and the folder's listing are the same before and
    /// after a call.
    func testTheCheckWritesNothing() throws {
        try takeInTheCourse()
        try writeText("# A lesson written since\n", at: "section1/lesson.md")
        let listBefore: UndoTreeReading = UndoTreeReading.read(at: listFolder, rule: .everyItem)
        let courseBefore: UndoTreeReading = UndoTreeReading.read(at: place, rule: .courseFolder)

        _ = answers()
        _ = answers()

        XCTAssertNotNil(listBefore.listingSha)
        XCTAssertEqual(UndoTreeReading.read(at: listFolder, rule: .everyItem), listBefore)
        XCTAssertEqual(UndoTreeReading.read(at: place, rule: .courseFolder), courseBefore)
    }

    // MARK: - The decision alone

    /// The pure decision: a reading that cannot be read is cannot tell now;
    /// none there, or a file there, is content made since.
    func testTheDecisionForEachKindOfReading() throws {
        let made: UndoTreeListing = UndoTreeListing(folders: [], files: [], links: [])
        let folder: URL = root.appendingPathComponent(UndoMadeFolderCheckTests.placePath)
        let rule: UndoTreeListing.Rule = .courseFolder

        XCTAssertEqual(UndoMadeFolderCheck.decide(made: made, madeContents: [:], now: .cannotRead, folderURL: folder, rule: rule), .cannotTellNow)
        XCTAssertEqual(UndoMadeFolderCheck.decide(made: made, madeContents: [:], now: .absent, folderURL: folder, rule: rule), .contentMadeSince)
        XCTAssertEqual(UndoMadeFolderCheck.decide(made: made, madeContents: [:], now: .notATree, folderURL: folder, rule: rule), .contentMadeSince)
        XCTAssertEqual(UndoMadeFolderCheck.decide(made: made, madeContents: [:], now: .tree(made, contents: [:]), folderURL: folder, rule: rule), .nothingMadeSince)
    }
}

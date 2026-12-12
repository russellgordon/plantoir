import XCTest
@testable import QuartzTeachers

/// U4d-5b3 of #899 (Russell, Q-P: "The links checklist is left out of a
/// course's tree like the built site"): a reading of a course's own folder
/// never lists the links checklist a build writes,
/// `.publish_state/section<N>.links-checklist.json`, nor the hidden
/// temporary it is written through, and lists `.publish_state` at the
/// course's top only when something inside it is listed. Everything else in
/// `.publish_state`, any `.publish_state` deeper down, and any tree that is
/// not a course's own folder is listed as before.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7 will.
@MainActor
final class UndoLinksChecklistListingTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/ICS3U"

    /// The course setup.sh would build, three files in two folders.
    static let courseFiles: [String: Data] = [
        "course_config.json": Data("{\"course_code\": \"ICS3U\"}\n".utf8),
        "section1/index.md": Data("# Section 1\n".utf8),
        "Concepts/Loops.md": Data("Loops repeat.\n".utf8),
    ]

    /// The links checklist as a build writes it, and the temporary a build
    /// killed between writing and renaming leaves beside it.
    static let checklist: [String: Data] = [
        ".publish_state/section1.links-checklist.json": Data("{\"version\": 1, \"pages\": [\"Concepts/Loops\"]}\n".utf8),
        ".publish_state/.section1.links-checklist.json.4242.tmp": Data("{\"version\": 1}\n".utf8),
    ]

    static let answeredPath: String = ".publish_state/section1.links-checklist-answered.json"

    /// The four `undo.listingCases` this piece adds.
    static let contractCaseNames: [String] = [
        "a course's own folder: the links checklist a build writes in .publish_state at its top is never listed",
        "a course's own folder: the answered links checklist beside it is listed, with its folder",
        "a links checklist in a .publish_state deeper down in a course's own folder is listed",
        "a tree that is not a course's own folder lists a links checklist in its .publish_state",
    ]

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
            .appendingPathComponent("undo-links-checklist-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-links-checklist-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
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

    /// The course taken in from its staged folder as one New Course step.
    func takeInTheCourse() throws {
        try write(UndoLinksChecklistListingTests.courseFiles, in: staged)
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
        try step.takeInTree(from: staged, at: place)
        try step.make()
    }

    /// The made-folder check's answer for the course's own folder.
    func answer() -> UndoMadeFolderCheck.Answer? {
        let workingRoot: URL = root
        let found: [UndoMadeFolderCheck.OpAnswer] = UndoMadeFolderCheck.answers(in: journal(), resolveRoot: { _ in workingRoot })
        for opAnswer in found where opAnswer.path == UndoLinksChecklistListingTests.placePath {
            return opAnswer.answer
        }
        return nil
    }

    /// The listing the only step's only `createTree` recorded.
    func recordedListing() throws -> UndoTreeListing {
        var stepRecords: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            stepRecords.append(record)
        }
        XCTAssertEqual(stepRecords.count, 1)
        let ops: [UndoOp] = try XCTUnwrap(stepRecords.first).step.ops
        let listingSha: String = try XCTUnwrap(ops.first?.listingSha)
        let listingData: Data = try XCTUnwrap(journal().readBlob(sha: listingSha))
        return try XCTUnwrap(UndoTreeListing.parse(listingData))
    }

    // MARK: - The contract's cases

    /// 1. The four `undo.listingCases` this piece adds are in the contract
    /// and list, through the Mac's replay, exactly as written there.
    func testTheFourContractCasesListAsTheMacReadsThem() throws {
        let cases: [[String: Any]] = try UndoContractReplay.undoBlock()["listingCases"] as? [[String: Any]] ?? []
        var names: [String] = []
        for testCase in cases {
            if let name = testCase["name"] as? String {
                names.append(name)
            }
        }
        for wanted in UndoLinksChecklistListingTests.contractCaseNames {
            XCTAssertTrue(names.contains(wanted), "no listing case named '\(wanted)'")
        }
        let run: (cases: Int, failures: [String]) = try UndoContractReplay.runListingCases()
        for failure in run.failures {
            for wanted in UndoLinksChecklistListingTests.contractCaseNames where failure.contains("'\(wanted)'") {
                XCTFail(failure)
            }
        }
    }

    // MARK: - The made-folder check

    /// 2. A new course, then a checklist written as a build writes it, with
    /// the temporary a killed build leaves: nothing made since.
    func testAChecklistWrittenByABuildIsNothingMadeSince() throws {
        try takeInTheCourse()
        try write(UndoLinksChecklistListingTests.checklist, in: place)

        XCTAssertEqual(answer(), .nothingMadeSince)
    }

    /// 3. The answered checklist instead (the teacher's answer, its own
    /// step): the course's listing differs from the made one, with the
    /// folder and that file in it.
    func testTheAnsweredChecklistIsListedWithItsFolder() throws {
        try takeInTheCourse()
        let answered: [String: Data] = [
            UndoLinksChecklistListingTests.answeredPath: Data("{\"version\": 1, \"answered\": []}\n".utf8),
        ]
        try write(answered, in: place)

        guard case .tree(let listing, _) = UndoTreeReading.read(at: place, rule: .courseFolder) else {
            return XCTFail("the course could not be listed")
        }
        XCTAssertNotEqual(listing.sha, try recordedListing().sha)
        XCTAssertTrue(listing.text.contains("folder .publish_state\n"), listing.text)
        XCTAssertTrue(listing.text.contains(" " + UndoLinksChecklistListingTests.answeredPath + "\n"), listing.text)
        XCTAssertEqual(answer(), .contentMadeSince)
    }

    // MARK: - Undo and Redo

    /// 4. Undo of the New Course step with a checklist inside takes the
    /// whole course out, checklist included; Redo makes the course again
    /// without it.
    func testUndoTakesTheChecklistOutAndRedoDoesNotPutItBack() throws {
        try takeInTheCourse()
        try write(UndoLinksChecklistListingTests.checklist, in: place)
        let workingRoot: URL = root

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the course")
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Undo left a folder aside")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        for (path, data) in UndoLinksChecklistListingTests.courseFiles {
            XCTAssertEqual(try Data(contentsOf: place.appendingPathComponent(path)), data, "\(path) was not made again")
        }
        let publishState: URL = place.appendingPathComponent(UndoTreeListing.publishStateName)
        XCTAssertFalse(FileManager.default.fileExists(atPath: publishState.path), "Redo put the checklist's folder back")
    }

    // MARK: - The name the build writes

    /// 5. The pattern's parts are the name `build_site.py`'s
    /// `_links_checklist_path` writes, read as text.
    func testThePatternIsTheNameTheBuildWrites() throws {
        let script: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("scripts/build_site.py")
        let text: String = try String(contentsOf: script, encoding: .utf8)
        let line: String = "return course_dir / \"" + UndoTreeListing.publishStateName + "\" / f\""
            + UndoTreeListing.linksChecklistNameStart + "{section_number}"
            + UndoTreeListing.linksChecklistNameEnd + "\""
        XCTAssertTrue(text.contains("def _links_checklist_path("), "build_site.py has no _links_checklist_path")
        XCTAssertTrue(text.contains(line), "build_site.py no longer writes \(line)")
        let temporary: String = "temporary = path.parent / f\".{path.name}.{os.getpid()}.tmp\""
        XCTAssertTrue(text.contains(temporary), "build_site.py no longer writes its temporary as \(temporary)")
    }
}

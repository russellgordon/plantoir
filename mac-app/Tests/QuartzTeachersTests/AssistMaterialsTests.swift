import XCTest
@testable import QuartzTeachers

/// `typeset_pdf` and `picture_of_pdf_page` (#1254): what the launcher is asked
/// for and what the assistant is told. The words are
/// `contracts/assist-cases.json` → `outsideAssistantTools.materials`; what the
/// launcher and the program it runs do is `scripts/test_typeset.py`'s.
@MainActor
final class AssistMaterialsTests: XCTestCase {

    // MARK: - Types

    /// Stands in for the launcher, so no website builder is started.
    final class RecordingMaterialsWork: AssistMaterialsWork {

        // MARK: - Stored properties

        var asked: [[String]] = []
        var places: [URL] = []
        var answer: AssistMaterials.Answer = AssistMaterials.Answer(succeeded: true, message: "Made it.")

        // MARK: - Functions

        func run(arguments: [String], in workspaceURL: URL) async -> AssistMaterials.Answer {
            asked.append(arguments)
            places.append(workspaceURL)
            return answer
        }
    }

    // MARK: - What the launcher is asked

    func testEachToolAsksTheWorkingFoldersLauncher() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try makeRunner(work)
        let pdf: String = try await ask(
            made.runner, "typeset_pdf", ["folder": "/Users/t/My Materials", "file": "Set 1.tex"]
        )
        let picture: String = try await ask(
            made.runner, "picture_of_pdf_page", ["folder": "~/Materials", "file": "Set 1.pdf", "page": 2]
        )
        XCTAssertEqual(work.asked, [
            ["--typeset-pdf", "/Users/t/My Materials", "Set 1.tex"],
            ["--picture-of-page", NSHomeDirectory() + "/Materials", "Set 1.pdf", "2"],
        ])
        XCTAssertEqual(work.places.count, 2)
        for place in work.places {
            XCTAssertEqual(place.standardizedFileURL.path, made.folder.standardizedFileURL.path)
        }
        XCTAssertEqual(pdf, "Made it.")
        XCTAssertEqual(picture, "Made it.")
    }

    func testAFailureIsSaidAsTheLauncherSaidIt() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        work.answer = AssistMaterials.Answer(succeeded: false, message: "Tectonic stopped.")
        let made = try makeRunner(work)
        let said: String = try await ask(made.runner, "typeset_pdf", ["folder": "/Users/t/Materials", "file": "Set 1.tex"])
        XCTAssertEqual(said, "Tectonic stopped.")
    }

    /// It names no course, and a gate that then goes by the last change made
    /// would refuse it for a course it never touches.
    func testAChangeBeingMadeInACourseDoesNotHoldItBack() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try AssistFixture.makeRunner(surface: .mcp)
        defer {
            SectionMenuActivity.reset()
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        let runner: AssistToolRunner = AssistToolRunner(
            workspace: workspace, siteWork: made.siteWork, materialsWork: work, surface: .mcp
        )
        _ = try await ask(runner, "publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1, Day 1"])
        XCTAssertEqual(runner.changeCount, 1, "a change to go by")
        SectionMenuActivity.begin(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        let said: String = try await ask(runner, "typeset_pdf", ["folder": "/Users/t/Materials", "file": "Set 1.tex"])
        XCTAssertEqual(said, "Made it.")
    }

    // MARK: - Which folder

    /// #1257 records the folder for materials as a name when it is in the
    /// working folder.
    func testAFolderGivenAsANameIsTheOneInTheWorkingFolder() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try makeRunner(work)
        _ = try await ask(made.runner, "typeset_pdf", ["folder": "ICS3U Materials", "file": "Set 1.tex"])
        _ = try await ask(
            made.runner, "picture_of_pdf_page", ["folder": "ICS3U Materials/Unit 1", "file": "Set 1.pdf", "page": 1]
        )
        XCTAssertEqual(work.asked.count, 2)
        let inside: String = made.folder.standardizedFileURL.path + "/ICS3U Materials"
        XCTAssertEqual(work.asked.first, ["--typeset-pdf", inside, "Set 1.tex"])
        XCTAssertEqual(work.asked.last, ["--picture-of-page", inside + "/Unit 1", "Set 1.pdf", "1"])
    }

    /// It names no course, so no gate on a course holds it back; the place it
    /// would write in is what it is refused for.
    func testAPDFIsNeverMadeInsideACourse() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try makeRunner(work)
        let courses: String = made.folder.path + "/courses"
        let words: String = try AssistMaterialsTests.sentence("insideACourse")
        let places: [(folder: String, file: String)] = [
            (courses + "/ICS3U/Media", "Set 1.tex"),
            (courses, "Set 1.tex"),
            (made.folder.path, "courses/ICS3U/Set 1.tex"),
            ("courses/ICS3U", "Set 1.tex"),
            ("Courses/ics3u", "Set 1.tex"),
            (".", "courses/ICS3U/Set 1.tex"),
            ("ICS3U Materials", "../courses/ICS3U/Set 1.tex"),
            (made.folder.path + "/ICS3U Materials/../courses/ICS3U", "Set 1.tex"),
        ]
        for place in places {
            let said: String = try await ask(
                made.runner, "typeset_pdf", ["folder": place.folder, "file": place.file]
            )
            XCTAssertEqual(said, words.replacingOccurrences(of: "{folder}", with: place.folder), place.file)
        }
        XCTAssertEqual(work.asked, [], "the launcher was asked")

        // A picture changes nothing in the folder, so a handout that is in a
        // course can still be looked at.
        _ = try await ask(
            made.runner, "picture_of_pdf_page", ["folder": courses + "/ICS3U/Media", "file": "Set 1.pdf", "page": 1]
        )
        XCTAssertEqual(work.asked.count, 1)
    }

    /// Another working folder's course is a course too.
    func testAPDFIsNeverMadeInsideACourseOfAnotherWorkingFolder() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try makeRunner(work)
        let other = try AssistFixture.makeRunner(surface: .mcp)
        let folder: String = other.course.directoryURL.path + "/Media"
        let said: String = try await ask(made.runner, "typeset_pdf", ["folder": folder, "file": "Set 1.tex"])
        XCTAssertEqual(
            said, try AssistMaterialsTests.sentence("insideACourse").replacingOccurrences(of: "{folder}", with: folder)
        )
        XCTAssertEqual(work.asked, [])
    }

    /// A .tex file may run programs, and they can read all of the folder.
    func testTheWholeHomeFolderIsNotHandedOver() async throws {
        let work: RecordingMaterialsWork = RecordingMaterialsWork()
        let made = try makeRunner(work)
        let words: String = try AssistMaterialsTests.sentence("folderHoldsTooMuch")
        for folder in ["~", "/", "/Users"] {
            let said: String = try await ask(made.runner, "typeset_pdf", ["folder": folder, "file": "Set 1.tex"])
            XCTAssertEqual(said, words.replacingOccurrences(of: "{folder}", with: folder))
        }
        XCTAssertEqual(work.asked, [])
    }

    // MARK: - What the assistant is told

    /// Only the launcher's lines for the assistant, in order, and none of the
    /// lines about the website builder.
    func testTheAnswerIsTheLinesForTheAssistant() throws {
        let rule: [String: Any] = try AssistMaterialsTests.rule()
        let lead: String = try XCTUnwrap(rule["saidAfter"] as? String)
        let output: String = "✅ Website builder is ready.\n\(lead)Made “A.pdf”.\n\(lead)- A warning\n"
        XCTAssertEqual(
            AssistMaterials.answer(succeeded: true, output: output),
            AssistMaterials.Answer(succeeded: true, message: "Made “A.pdf”.\n- A warning")
        )
        XCTAssertFalse(AssistMaterials.answer(succeeded: false, output: output).succeeded)
    }

    /// A launcher that could not start the website builder never got to the
    /// file, and success with nothing said is not believed.
    func testABuilderThatDidNotStartIsSaid() throws {
        let says: [String: String] = try XCTUnwrap(try AssistMaterialsTests.rule()["says"] as? [String: String])
        let words: String = try XCTUnwrap(says["builderNotReady"])
        for succeeded in [false, true] {
            XCTAssertEqual(
                AssistMaterials.answer(succeeded: succeeded, output: "❌ Could not build the website builder.\n"),
                AssistMaterials.Answer(succeeded: false, message: words)
            )
        }
    }

    // MARK: - Helpers

    /// A runner over the fixture's working folder, with `work` for its launcher.
    private func makeRunner(_ work: RecordingMaterialsWork) throws -> (runner: AssistToolRunner, folder: URL) {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        return (AssistToolRunner(workspace: workspace, materialsWork: work, surface: .mcp), made.root)
    }

    private func ask(_ runner: AssistToolRunner, _ tool: String, _ arguments: [String: Any]) async throws -> String {
        let encoded: Data = try JSONSerialization.data(withJSONObject: arguments)
        let call: AssistToolCall = AssistToolCall(
            id: UUID().uuidString, type: "function",
            function: AssistToolCall.Function(name: tool, arguments: String(decoding: encoded, as: UTF8.self))
        )
        return await runner.run(call: call).detail
    }

    private static func sentence(_ name: String) throws -> String {
        let says: [String: String] = try XCTUnwrap(try AssistMaterialsTests.rule()["says"] as? [String: String])
        return try XCTUnwrap(says[name])
    }

    private static func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-cases.json")
        let cases: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        let tools: [String: Any] = try XCTUnwrap(cases["outsideAssistantTools"] as? [String: Any])
        return try XCTUnwrap(tools["materials"] as? [String: Any])
    }
}

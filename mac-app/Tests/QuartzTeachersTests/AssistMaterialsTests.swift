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

    private static func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-cases.json")
        let cases: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        let tools: [String: Any] = try XCTUnwrap(cases["outsideAssistantTools"] as? [String: Any])
        return try XCTUnwrap(tools["materials"] as? [String: Any])
    }
}

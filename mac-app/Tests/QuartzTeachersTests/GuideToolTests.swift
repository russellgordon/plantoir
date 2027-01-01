import XCTest
@testable import QuartzTeachers

/// `read_guide` (#1243): an outside assistant is handed a guide's whole text.
/// `contracts/assist-cases.json` → `outsideAssistantTools.guides`, which
/// Windows' `GuideToolTests` reads too. The tool reads this app's own bundle,
/// and the tests compare it with the repository's files.
@MainActor
final class GuideToolTests: XCTestCase {

    // MARK: - The list

    /// The names the description gives are the guides shipped, and no other.
    func testTheDescriptionNamesEveryGuideShipped() throws {
        let tool: AssistToolDefinition = try GuideToolTests.tool()
        var named: [String] = []
        for line in tool.description.components(separatedBy: "\n") where line.hasPrefix("- ") {
            named.append(String(line.dropFirst(2)))
        }
        XCTAssertEqual(named, try GuideToolTests.guidesInTheRepository())
    }

    /// Every guide a message tells an assistant to read is one of them.
    func testEveryGuideTheMessagesNameIsServed() async throws {
        let named: [String] = try XCTUnwrap(try GuideToolTests.rule()["namedInTheMessages"] as? [String])
        XCTAssertFalse(named.isEmpty)
        for (_, skill) in FixWithAssistant.skillForKind {
            XCTAssertTrue(named.contains(skill), skill)
        }
        XCTAssertTrue(named.contains(FixWithAssistant.otherwiseSkill))
        let made = try AssistFixture.makeRunner(surface: .mcp)
        for guide in named {
            let said: String = try await answer(made.runner, guide)
            XCTAssertTrue(said.hasPrefix("---\nname: \(guide)\n"), "\(guide): \(said.prefix(200))")
        }
    }

    // MARK: - The answer

    /// Each guide's SKILL.md, whole, and nothing around it.
    func testEveryGuideIsHandedOverWhole() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        for guide in try GuideToolTests.guidesInTheRepository() {
            let shipped: String = try String(contentsOf: GuideToolTests.file(of: guide), encoding: .utf8)
            let said: String = try await answer(made.runner, guide)
            XCTAssertTrue(said == shipped, "\(guide) is not handed over as it is shipped")
        }
    }

    /// A name that is no guide's is answered with the right ones, one a line.
    func testAnotherNameIsAnsweredWithTheRightOnes() async throws {
        let words: [String: Any] = try XCTUnwrap(try GuideToolTests.rule()["noSuchGuide"] as? [String: Any])
        let asked: String = "page-authoring"
        var expected: [String] = [
            try XCTUnwrap(words["lead"] as? String).replacingOccurrences(of: "{guide}", with: asked)
        ]
        let line: String = try XCTUnwrap(words["line"] as? String)
        for guide in try GuideToolTests.guidesInTheRepository() {
            expected.append(line.replacingOccurrences(of: "{guide}", with: guide))
        }
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let said: String = try await answer(made.runner, asked)
        XCTAssertEqual(said, expected.joined(separator: "\n"))
    }

    /// With no copy of its own to read, it says where the same guide is.
    func testAGuideThatCannotBeReadSaysWhereItIs() throws {
        let expected: String = try XCTUnwrap(try GuideToolTests.rule()["couldNotRead"] as? String)
            .replacingOccurrences(of: "{guide}", with: "plantoir-quizzes")
        let nowhere: URL = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        for guidance in [nil, nowhere] {
            XCTAssertEqual(
                AssistGuides.answer(forGuide: "plantoir-quizzes", in: guidance), .notHandedOver(expected)
            )
        }
    }

    // MARK: - What it may do

    /// Read-only, never shown to the built-in assistant, and nothing in the
    /// working folder is different afterwards.
    func testItOnlyReads() async throws {
        XCTAssertTrue(try GuideToolTests.tool().readOnly)
        for tool in AssistToolRunner.tools {
            XCTAssertNotEqual(tool.name, "read_guide")
        }
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let before: [String: Data] = GuideToolTests.contents(of: made.root)
        XCTAssertFalse(before.isEmpty)
        _ = try await answer(made.runner, "plantoir-printing")
        XCTAssertEqual(GuideToolTests.contents(of: made.root), before)
        XCTAssertEqual(made.runner.changeCount, 0)
    }

    /// Claude Code is told to show the longest guide, and not to keep it in a
    /// file; no other tool says anything about its length.
    func testTheLongestGuideIsUnderTheLengthTheToolDeclares() throws {
        let limit: [String: Any] = try XCTUnwrap(try GuideToolTests.rule()["largestAnswer"] as? [String: Any])
        let key: String = try XCTUnwrap(limit["key"] as? String)
        let characters: Int = try XCTUnwrap(limit["characters"] as? Int)
        for tool in AssistToolRunner.mcpTools {
            let listed: [String: Any] = AssistMCPServer.listed(tool)
            let declared: [String: Int]? = listed["_meta"] as? [String: Int]
            XCTAssertEqual(declared, tool.name == "read_guide" ? [key: characters] : nil, tool.name)
        }
        for guide in try GuideToolTests.guidesInTheRepository() {
            let shipped: String = try String(contentsOf: GuideToolTests.file(of: guide), encoding: .utf8)
            XCTAssertLessThan(shipped.utf16.count, characters, guide)
        }
    }

    // MARK: - Functions

    private func answer(_ runner: AssistToolRunner, _ guide: String) async throws -> String {
        let encoded: Data = try JSONSerialization.data(withJSONObject: ["guide": guide])
        let call: AssistToolCall = AssistToolCall(
            id: UUID().uuidString, type: "function",
            function: AssistToolCall.Function(name: "read_guide", arguments: String(decoding: encoded, as: UTF8.self))
        )
        return await runner.run(call: call).detail
    }

    private static func tool() throws -> AssistToolDefinition {
        for tool in AssistToolRunner.mcpTools where tool.name == "read_guide" {
            return tool
        }
        return try XCTUnwrap(nil, "read_guide is not served")
    }

    private static func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-cases.json")
        let cases: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        let tools: [String: Any] = try XCTUnwrap(cases["outsideAssistantTools"] as? [String: Any])
        return try XCTUnwrap(tools["guides"] as? [String: Any])
    }

    private static func source() throws -> URL {
        let place: String = try XCTUnwrap(try rule()["source"] as? String)
        return AssistContractTests.contractsFolder().deletingLastPathComponent().appendingPathComponent(place)
    }

    private static func file(of guide: String) throws -> URL {
        return try source().appendingPathComponent(guide).appendingPathComponent("SKILL.md")
    }

    /// Every folder there is, in the order of their names.
    private static func guidesInTheRepository() throws -> [String] {
        var guides: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: source().path) where !name.hasPrefix(".") {
            guides.append(name)
        }
        XCTAssertFalse(guides.isEmpty)
        return guides.sorted()
    }

    private static func contents(of folder: URL) -> [String: Data] {
        var found: [String: Data] = [:]
        let walk: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(atPath: folder.path)
        while let path = walk?.nextObject() as? String {
            if let data = try? Data(contentsOf: folder.appendingPathComponent(path)) {
                found[path] = data
            }
        }
        return found
    }
}

import XCTest
@testable import QuartzTeachers

/// Plantoir tells an outside assistant (Claude, Codex or Copilot, through
/// `--mcp-stdio`) to back up the course before the first change of a
/// conversation, with Plantoir's own back-up tool (#899 M9, Round 27
/// number 5): its changes are not on Edit ▸ Undo, so a backup is its way
/// back beside its own `undo_last_change`.
@MainActor
final class OutsideAssistantBacksUpFirstTests: XCTestCase {

    // MARK: - Helpers

    func occurrences(of part: String, in text: String) -> Int {
        var count: Int = 0
        var rest: Substring = Substring(text)
        while let found = rest.range(of: part) {
            count += 1
            rest = rest[found.upperBound...]
        }
        return count
    }

    // MARK: - Tests

    /// Row 1. The instructions hold the sentence exactly once, in a folder
    /// with nothing else to say and in one with a reference course. MUST
    /// FAIL with the sentence removed.
    func testTheInstructionsSayItOnce() throws {
        let quiet: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let told: String = try XCTUnwrap(AssistMCPServer.instructions(
            for: AssistToolRunner(workspace: quiet, surface: .mcp)
        ))
        XCTAssertEqual(occurrences(of: AssistWording.backUpBeforeTheFirstChange, in: told), 1, told)

        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        let inAFolder: String = try XCTUnwrap(AssistMCPServer.instructions(for: made.runner))
        XCTAssertEqual(occurrences(of: AssistWording.backUpBeforeTheFirstChange, in: inAFolder), 1, inAFolder)
    }

    /// #1243: the instructions open with the contract's paragraph on editing
    /// pages and backing up (`app-rules.json` → `outsideAgents` →
    /// `toolInstructionsOnEditingPages`), once, and the Windows app opens
    /// its own with the same one. MUST FAIL with any word of it changed, or
    /// with something put before it.
    func testTheInstructionsOpenWithTheContractsWordsOnEditingPages() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let wanted: String = try XCTUnwrap(section["toolInstructionsOnEditingPages"] as? String)
        XCTAssertTrue(wanted.contains("edit the page's file yourself"))

        let quiet: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let told: String? = AssistMCPServer.instructions(for: AssistToolRunner(workspace: quiet, surface: .mcp))
        XCTAssertEqual(told, wanted)

        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        let inAFolder: String = try XCTUnwrap(AssistMCPServer.instructions(for: made.runner))
        XCTAssertTrue(inAFolder.hasPrefix(wanted), inAFolder)
        XCTAssertEqual(occurrences(of: wanted, in: inAFolder), 1, inAFolder)
    }

    /// Row 2. The sentence names a tool the outside surface really lists,
    /// and that tool is a write that takes a course. MUST FAIL with a wrong
    /// name.
    func testItNamesTheRealBackUpTool() throws {
        var listed: AssistToolDefinition? = nil
        for tool in AssistToolRunner.mcpTools where tool.name == AssistWording.backUpToolName {
            listed = tool
        }
        let tool: AssistToolDefinition = try XCTUnwrap(listed, "the outside surface lists no \(AssistWording.backUpToolName)")
        XCTAssertTrue(tool.required.contains("course"))
        XCTAssertTrue(AssistWording.backUpBeforeTheFirstChange.contains(AssistWording.backUpToolName))
    }
}

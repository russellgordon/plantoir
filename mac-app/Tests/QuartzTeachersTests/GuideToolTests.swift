import XCTest
@testable import QuartzTeachers

/// `read_guide` (#1243): an outside assistant is handed a guide's text,
/// a long one in parts.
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
            XCTAssertTrue(said.contains("---\nname: \(guide)\n"), "\(guide): \(said.prefix(200))")
        }
    }

    // MARK: - The answer

    /// Each guide's parts, without their added lines, are its SKILL.md byte for
    /// byte; a guide in one part has nothing added.
    func testEveryGuideIsHandedOverWhole() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        for guide in try GuideToolTests.guidesInTheRepository() {
            let shipped: String = try String(contentsOf: GuideToolTests.file(of: guide), encoding: .utf8)
            let count: Int = AssistGuides.parts(of: shipped, atMost: try GuideToolTests.partCharacters()).count
            var joined: String = ""
            for part in 1...count {
                let said: String = try await answer(made.runner, guide, part: part)
                joined += try GuideToolTests.withoutTheAddedLines(said, guide: guide, part: part, of: count)
            }
            XCTAssertTrue(Data(joined.utf8) == Data(shipped.utf8), "\(guide) is not handed over as it is shipped")
        }
    }

    /// The guide the opening message asks for comes in parts: asked for with no
    /// part, the first, with what to ask for next; and the last one says so.
    func testAPartSaysWhichItIsAndHowToAskForTheNext() async throws {
        let guide: String = "plantoir-page-authoring"
        let shipped: String = try String(contentsOf: GuideToolTests.file(of: guide), encoding: .utf8)
        let count: Int = AssistGuides.parts(of: shipped, atMost: try GuideToolTests.partCharacters()).count
        XCTAssertGreaterThan(count, 1)
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let first: String = try await answer(made.runner, guide)
        XCTAssertTrue(first.hasPrefix(try GuideToolTests.line("opening", guide: guide, part: 1, of: count) + "\n\n"))
        XCTAssertTrue(first.hasSuffix("\n" + (try GuideToolTests.line("moreToRead", guide: guide, part: 1, of: count))))
        let last: String = try await answer(made.runner, guide, part: count)
        XCTAssertTrue(last.hasPrefix(try GuideToolTests.line("opening", guide: guide, part: count, of: count) + "\n\n"))
        XCTAssertTrue(last.hasSuffix("\n" + (try GuideToolTests.line("last", guide: guide, part: count, of: count))))
    }

    /// The made-up guide: cut at its `## ` lines, never inside a code block.
    func testAGuideIsCutOnlyWhereASectionStarts() throws {
        let example: [String: Any] = try XCTUnwrap(try GuideToolTests.rule()["cutExample"] as? [String: Any])
        let parts: [String] = try XCTUnwrap(example["parts"] as? [String])
        let limit: Int = try XCTUnwrap(example["partCharacters"] as? Int)
        XCTAssertEqual(AssistGuides.parts(of: parts.joined(), atMost: limit), parts)
    }

    /// A part there is none of is answered with the parts there are.
    func testAPartThatDoesNotExistIsAnsweredWithTheRightRange() async throws {
        let words: [String: String] = try XCTUnwrap(try GuideToolTests.rule()["noSuchPart"] as? [String: String])
        let long: String = "plantoir-handouts"
        let shipped: String = try String(contentsOf: GuideToolTests.file(of: long), encoding: .utf8)
        let count: Int = AssistGuides.parts(of: shipped, atMost: try GuideToolTests.partCharacters()).count
        let several: String = try XCTUnwrap(words["several"])
            .replacingOccurrences(of: "{guide}", with: long).replacingOccurrences(of: "{parts}", with: "\(count)")
        let one: String = try XCTUnwrap(words["one"]).replacingOccurrences(of: "{guide}", with: "plantoir-printing")
        let made = try AssistFixture.makeRunner(surface: .mcp)
        for part in [0, count + 1] {
            let said: String = try await answer(made.runner, long, part: part)
            XCTAssertEqual(said, several)
        }
        let said: String = try await answer(made.runner, "plantoir-printing", part: 2)
        XCTAssertEqual(said, one)
    }

    /// What is sent for `part` is read the same way on both computers, and a
    /// word is answered with the parts there are.
    func testAPartThatIsNoWholeNumberIsNoPart() async throws {
        let rule: [String: Any] = try XCTUnwrap(try GuideToolTests.rule()["partAsked"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for each in cases {
            XCTAssertEqual(AssistGuides.partAsked(each["asked"]), each["reads"] as? Int, "\(each)")
        }
        XCTAssertEqual(AssistGuides.partAsked(nil), 1)
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let word: String = try await answer(made.runner, "plantoir-handouts", part: "two")
        let none: String = try await answer(made.runner, "plantoir-handouts", part: 0)
        XCTAssertEqual(word, none)
    }

    /// No shipped guide has a section too long for one part, which nothing
    /// here would cut.
    func testNoPartOfAShippedGuideIsTooLong() throws {
        let limit: Int = try GuideToolTests.partCharacters()
        XCTAssertEqual(AssistGuides.partCharacters, limit)
        for guide in try GuideToolTests.guidesInTheRepository() {
            let shipped: String = try String(contentsOf: GuideToolTests.file(of: guide), encoding: .utf8)
            for part in AssistGuides.parts(of: shipped, atMost: AssistGuides.partCharacters) {
                XCTAssertLessThanOrEqual(part.utf16.count, limit, "\(guide): \(part.prefix(60))")
            }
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

    // MARK: - Functions

    private func answer(_ runner: AssistToolRunner, _ guide: String, part: Any? = nil) async throws -> String {
        var arguments: [String: Any] = ["guide": guide]
        if let part {
            arguments["part"] = part
        }
        let encoded: Data = try JSONSerialization.data(withJSONObject: arguments)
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

    private static func partCharacters() throws -> Int {
        return try XCTUnwrap(try rule()["partCharacters"] as? Int)
    }

    /// One of the lines added to a part, in the contract's words.
    private static func line(_ key: String, guide: String, part: Int, of count: Int) throws -> String {
        let words: [String: String] = try XCTUnwrap(try rule()["part"] as? [String: String])
        return try XCTUnwrap(words[key])
            .replacingOccurrences(of: "{guide}", with: guide)
            .replacingOccurrences(of: "{parts}", with: "\(count)")
            .replacingOccurrences(of: "{part}", with: "\(part)")
            .replacingOccurrences(of: "{next}", with: "\(part + 1)")
    }

    private static func withoutTheAddedLines(
        _ said: String, guide: String, part: Int, of count: Int
    ) throws -> String {
        if count == 1 {
            return said
        }
        let opening: String = try line("opening", guide: guide, part: part, of: count) + "\n\n"
        let closing: String = "\n" + (try line(part == count ? "last" : "moreToRead", guide: guide, part: part, of: count))
        XCTAssertTrue(said.hasPrefix(opening) && said.hasSuffix(closing), "\(guide), part \(part)")
        return String(said.dropFirst(opening.count).dropLast(closing.count))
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

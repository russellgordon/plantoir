import XCTest
@testable import QuartzTeachers

/// No test starts an assistant this Mac really has (#1242): a scan of the
/// tests' own source, the counterpart of Windows' `AssistantSearchScanTests`.
///
/// A real Claude Code, Codex or GitHub Copilot starts only through
/// `ClaudeCodeLauncher.launchTerminal`: from a door's `open`, or as the window
/// an `AssistantSetUpCentre` opens when it is given none of its own. So no
/// test names either function, and every centre a test makes says what it does
/// for a window and where its set-ups come from.
///
/// The app's own centre, `AssistantSetUpCentre.shared`, has the real ones, so no
/// test names it. A window test drives the whole app, so none names an
/// assistant's menu item. The scan reads names: a door reached another way is a
/// reviewer's to see.
@MainActor
final class AssistantNeverStartedScanTests: XCTestCase {

    // MARK: - Stored properties

    /// What opens a real assistant's window, the set-ups that fetch and run, and
    /// the app's own centre, which has both.
    static let neverInATest: String =
        #"\b(?:(?:ClaudeCode|Codex|Copilot)Launcher\s*\.\s*open|launchTerminal|SetUpDependencies\s*(?:=\s*)?\.\s*live|AssistantSetUpCentre\s*(?:=\s*)?\.\s*shared)\b"#

    /// A centre being made, up to its opening bracket.
    static let aCentreMade: String = #"\bAssistantSetUpCentre\s*(?:(?:=\s*)?\.\s*init\s*)?\("#

    // MARK: - Tests

    func testNoTestCanStartARealAssistant() throws {
        let tests: URL = UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("Tests")
        let files: [URL] = UserFacingLabelWordsTests.swiftFiles(under: tests)
        XCTAssertGreaterThan(files.count, 500, "The scan read \(files.count) files, so it checked almost nothing")
        var problems: [String] = []
        var centresSeen: Int = 0
        for file in files {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            let code: String = AssistantNeverStartedScanTests.codeOnly(source)
            centresSeen += try AssistantNeverStartedScanTests.matches(of: AssistantNeverStartedScanTests.aCentreMade, in: code).count
            for reach in try AssistantNeverStartedScanTests.reaches(in: source) {
                problems.append(file.lastPathComponent + ": " + reach)
            }
        }
        XCTAssertGreaterThan(centresSeen, 4, "The scan saw \(centresSeen) set-up centres, so it no longer knows one")
        XCTAssertEqual(problems, [], "These could start an assistant this Mac really has (#1242)")
    }

    /// A window test drives the app, where an assistant's menu item opens the
    /// real one.
    func testNoWindowTestNamesAnAssistantsMenuItem() throws {
        let windowTests: URL = UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("Tests/QuartzTeachersUITests")
        let files: [URL] = UserFacingLabelWordsTests.swiftFiles(under: windowTests)
        XCTAssertGreaterThan(files.count, 20, "The scan read \(files.count) window test files, so it checked almost nothing")
        var problems: [String] = []
        for file in files {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            for title in AssistantNeverStartedScanTests.menuItemsNamed(in: source) {
                problems.append(file.lastPathComponent + ": " + title)
            }
        }
        XCTAssertEqual(problems, [], "Choosing one of these would open an assistant this Mac really has (#1242)")
    }

    /// The scan itself: each way to a real assistant is seen, and nothing else is.
    func testTheScanSeesEachWayToARealAssistantAndNothingElse() throws {
        let seen: [String] = [
            "_ = ClaudeCodeLauncher.open(courseCode: a)",
            "let opened: Bool = CodexLauncher\n    .open(courseCode: a)",
            "let door: (String) -> Bool = CopilotLauncher.open",
            "_ = ClaudeCodeLauncher.launchTerminal(scriptPath: path)",
            "let real: SetUpDependencies = SetUpDependencies.live",
            "let real: SetUpDependencies = .live",
            "AssistantSetUpCentre.shared.signIn(agent)",
            "let centre: AssistantSetUpCentre = .shared",
            "let centre = AssistantSetUpCentre()",
            "let centre: AssistantSetUpCentre = .init(home: home)",
            "AssistantSetUpCentre(home: home, dependencies: made(shell: a))",
            "AssistantSetUpCentre(home: home, openWindow: { (path: String) -> Bool in return kept(path) })",
            "AssistantSetUpCentre(dependencies: .live, openWindow: pretend)",
        ]
        for source in seen {
            XCTAssertEqual(try AssistantNeverStartedScanTests.reaches(in: source).count, 1, source)
        }
        let allowed: [String] = [
            "XCTAssertEqual(ClaudeCodeLauncher.openingWithNameTemplate, withName)",
            "AssistantSetUpCentre(home: home, dependencies: made(shell: a), openWindow: { (path: String) -> Bool in return kept(path) })",
            "AssistantSetUpCentre.finishedLine(agent: agent, outcome: outcome, seconds: 4)",
            "// ClaudeCodeLauncher.open(courseCode: a)",
            "XCTAssertTrue(source.contains(\"CodexLauncher.open(\"))",
        ]
        for source in allowed {
            XCTAssertEqual(try AssistantNeverStartedScanTests.reaches(in: source), [], source)
        }
    }

    // MARK: - Helpers

    /// What in this source could start a real assistant.
    static func reaches(in source: String) throws -> [String] {
        let code: String = codeOnly(source)
        var found: [String] = []
        for match in try matches(of: neverInATest, in: code) {
            found.append(String(code[match]))
        }
        for match in try matches(of: aCentreMade, in: code) {
            let arguments: String = argumentsText(in: code, from: match.upperBound)
            let givesItsWindow: Bool = arguments.contains("openWindow:")
            let givesItsSetUps: Bool = arguments.contains("dependencies:") && !arguments.contains("dependencies: .live")
            if !givesItsWindow || !givesItsSetUps {
                found.append("an AssistantSetUpCentre without an openWindow and dependencies of the test's own")
            }
        }
        return found
    }

    /// The assistants' menu items this source names, its strings kept.
    static func menuItemsNamed(in source: String) -> [String] {
        let withoutComments: String = TextFieldStyleScanTests.codeWithoutComments(source)
        let titles: [String] = [
            ClaudeCodeLauncher.menuItemTitle, CodexLauncher.menuItemTitle, CopilotLauncher.menuItemTitle,
        ]
        var named: [String] = []
        for title in titles {
            if withoutComments.contains(title) {
                named.append(title)
            }
        }
        return named
    }

    /// The source with its comments and the insides of its strings blanked.
    static func codeOnly(_ source: String) -> String {
        let withoutComments: String = TextFieldStyleScanTests.codeWithoutComments(source)
        return String(TextFieldStyleScanTests.maskingStrings(Array(withoutComments)))
    }

    /// Everything from just inside an opening bracket to the one that closes it.
    static func argumentsText(in code: String, from start: String.Index) -> String {
        var depth: Int = 1
        var index: String.Index = start
        while index < code.endIndex {
            let character: Character = code[index]
            if character == "(" {
                depth += 1
            } else if character == ")" {
                depth -= 1
                if depth == 0 {
                    break
                }
            }
            index = code.index(after: index)
        }
        return String(code[start..<index])
    }

    static func matches(of pattern: String, in code: String) throws -> [Range<String.Index>] {
        let expression: NSRegularExpression = try NSRegularExpression(pattern: pattern)
        let whole: NSRange = NSRange(code.startIndex..<code.endIndex, in: code)
        var ranges: [Range<String.Index>] = []
        for match in expression.matches(in: code, options: [], range: whole) {
            if let range = Range(match.range, in: code) {
                ranges.append(range)
            }
        }
        return ranges
    }
}

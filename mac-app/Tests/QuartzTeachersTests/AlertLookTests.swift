import AppKit
import XCTest
@testable import QuartzTeachers

/// A system alert shows the caution triangle exactly when the contract's
/// table says something of the teacher's could be lost (ruling 219):
/// `contracts/shared-rules.json` → `problemMessages`, walked against
/// `ProblemMessage`, and against every alert found in the app's source.
@MainActor
final class AlertLookTests: XCTestCase {

    // MARK: - Types

    /// One row of the table.
    struct Row {

        // MARK: - Stored properties

        let id: String
        let says: String
        let couldBeLost: String?
        let isCritical: Bool
        let awaits: String?
    }

    /// One alert in the source, and the messages named for it.
    struct Place {

        // MARK: - Stored properties

        /// "File.swift:12".
        let location: String

        /// Empty when the alert names no message.
        let ids: [String]

        /// Whether another alert is on the same chain of modifiers, or
        /// inside the view this one is on. False for an `NSAlert`.
        let hasNeighbours: Bool
    }

    // MARK: - Functions

    static func rows() throws -> [Row] {
        let table: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["problemMessages"])
        let messages: [[String: Any]] = try XCTUnwrap(table["messages"] as? [[String: Any]])
        var rows: [Row] = []
        for message in messages {
            rows.append(Row(
                id: try XCTUnwrap(message["id"] as? String),
                says: try XCTUnwrap(message["says"] as? String),
                couldBeLost: message["couldBeLost"] as? String,
                isCritical: try XCTUnwrap(message["critical"] as? Bool),
                awaits: message["awaits"] as? String
            ))
        }
        return rows
    }

    static func appFolder() -> URL {
        return TextFieldStyleScanTests.viewsURL().deletingLastPathComponent()
    }

    /// The spaces a line starts with.
    static func indent(of line: String) -> Int {
        var count: Int = 0
        for character in line {
            if character != " " {
                return count
            }
            count += 1
        }
        return count
    }

    static func isBlank(_ line: String) -> Bool {
        return line.trimmingCharacters(in: .whitespaces).isEmpty
    }

    static func isASwiftUIAlert(_ line: String) -> Bool {
        return line.contains(".alert(") || line.contains(".confirmationDialog(")
    }

    /// The message names between the brackets of `call`, which starts on
    /// line `start`: ".a, .b" gives a and b.
    static func ids(in lines: [String], from start: Int, call: String) -> [String] {
        guard let opening = lines[start].range(of: call) else {
            return []
        }
        var argument: String = String(lines[start][opening.upperBound...])
        var next: Int = start + 1
        while !argument.contains(")") && next < lines.count {
            argument += lines[next]
            next += 1
        }
        let inside: String = argument.components(separatedBy: ")")[0]
        var found: [String] = []
        for part in inside.components(separatedBy: ",") {
            let name: String = part.trimmingCharacters(in: .whitespaces)
            if name.hasPrefix(".") {
                found.append(String(name.dropFirst()))
            }
        }
        return found
    }

    /// The first line after `start` that carries on the chain of modifiers
    /// at the depth of line `start`, or nil when the chain ends.
    static func nextModifier(in lines: [String], after start: Int) -> Int? {
        let depth: Int = indent(of: lines[start])
        var index: Int = start + 1
        while index < lines.count {
            let line: String = lines[index]
            if !isBlank(line) && indent(of: line) <= depth {
                let text: String = line.trimmingCharacters(in: .whitespaces)
                if indent(of: line) == depth && text.hasPrefix(".") {
                    return index
                }
                if indent(of: line) < depth || !(text.hasPrefix("}") || text.hasPrefix(")")) {
                    return nil
                }
            }
            index += 1
        }
        return nil
    }

    /// Whether another alert stands within the view line `start`'s alert is
    /// on, or further along its chain: the lines around it that are at least
    /// as deep.
    static func hasNeighbours(in lines: [String], at start: Int) -> Bool {
        let depth: Int = indent(of: lines[start])
        for step in [-1, 1] {
            var index: Int = start + step
            while index >= 0 && index < lines.count && (isBlank(lines[index]) || indent(of: lines[index]) >= depth) {
                if isASwiftUIAlert(lines[index]) {
                    return true
                }
                index += step
            }
        }
        return false
    }

    /// Every alert made in `source`.
    static func places(in source: String, file: String) -> [Place] {
        let lines: [String] = TextFieldStyleScanTests.codeWithoutComments(source).components(separatedBy: "\n")
        var found: [Place] = []
        for index in 0..<lines.count {
            let location: String = file + ":" + String(index + 1)
            if lines[index].contains("NSAlert(") {
                var named: [String] = []
                if index + 1 < lines.count {
                    named = ids(in: lines, from: index + 1, call: ".wearLook(of: ")
                }
                found.append(Place(location: location, ids: named, hasNeighbours: false))
            } else if isASwiftUIAlert(lines[index]) {
                var named: [String] = []
                if let modifier = nextModifier(in: lines, after: index) {
                    named = ids(in: lines, from: modifier, call: ".alertLook(")
                }
                found.append(Place(
                    location: location, ids: named, hasNeighbours: hasNeighbours(in: lines, at: index)
                ))
            }
        }
        return found
    }

    static func placesInTheApp() throws -> [Place] {
        var found: [Place] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: appFolder()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            for place in places(in: source, file: file.lastPathComponent) {
                found.append(place)
            }
        }
        return found
    }

    // MARK: - Tests: the table

    func testEveryRowIsAMessageOfTheAppAndTheOtherWayRound() throws {
        var inTheTable: [String] = []
        for row in try AlertLookTests.rows() {
            inTheTable.append(row.id)
        }
        var inTheApp: [String] = []
        for message in ProblemMessage.allCases {
            inTheApp.append(message.rawValue)
        }
        XCTAssertEqual(inTheTable.sorted(), inTheApp.sorted())
        XCTAssertEqual(Set(inTheTable).count, inTheTable.count, "a row is there twice")
    }

    func testTheAppShowsTheTriangleWhereTheTableDoes() throws {
        for row in try AlertLookTests.rows() {
            let message: ProblemMessage = try XCTUnwrap(ProblemMessage(rawValue: row.id), row.id)
            XCTAssertEqual(message.isCritical, row.isCritical, row.id)
            let alert: NSAlert = NSAlert()
            alert.wearLook(of: message)
            XCTAssertEqual(alert.alertStyle == .critical, row.isCritical, row.id)
        }
    }

    /// Critical is "something could be lost", except in a row that says
    /// whose answer it waits for, which is not critical until he gives it.
    func testARowIsCriticalExactlyWhenSomethingCouldBeLost() throws {
        for row in try AlertLookTests.rows() {
            if row.awaits != nil {
                XCTAssertFalse(row.isCritical, row.id + " waits for an answer")
                XCTAssertNotNil(row.couldBeLost, row.id + " waits for nothing")
            } else {
                XCTAssertEqual(row.isCritical, row.couldBeLost != nil, row.id)
            }
        }
    }

    /// A row that says its words by their key names a key that is there.
    func testTheKeysARowNamesAreInTheContracts() throws {
        var keysRead: Int = 0
        for row in try AlertLookTests.rows() {
            guard let space = row.says.range(of: ".json ") else {
                continue
            }
            let file: String = row.says[row.says.startIndex..<space.upperBound].trimmingCharacters(in: .whitespaces)
            var path: [String] = String(row.says[space.upperBound...]).components(separatedBy: ".")
            let last: String = path.removeLast()
            let holder: [String: Any] = try WorkLeaseLivenessTests.contract(file, path)
            XCTAssertNotNil(holder[last], row.id + ": " + row.says)
            keysRead += 1
        }
        XCTAssertGreaterThan(keysRead, 30)
    }

    // MARK: - Tests: the alerts themselves

    func testTheRealQuestionsHaveTheirRowsLook() {
        let website: NSAlert = EditUndoCommandsModel.newWebsiteQuestion(title: "Delete the new website too?", message: "")
        XCTAssertEqual(website.alertStyle, .critical)
        XCTAssertEqual(website.buttons.count, 2)
        if website.buttons.count == 2 {
            XCTAssertEqual(website.buttons[0].title, UndoNewWebsiteAfterRollOver.deleteButton)
            XCTAssertEqual(website.buttons[0].keyEquivalent, "", "Delete Website is not the default")
            XCTAssertEqual(website.buttons[1].title, UndoNewWebsiteAfterRollOver.keepButton)
            XCTAssertEqual(website.buttons[1].keyEquivalent, "\u{1b}")
        }
        XCTAssertNotEqual(AppDelegate.quitAlert(about: "deploying EXC2O Section 1").alertStyle, .critical)
    }

    // MARK: - Tests: the source

    func testEveryAlertInTheAppNamesItsMessage() throws {
        var named: [String] = []
        let places: [Place] = try AlertLookTests.placesInTheApp()
        XCTAssertGreaterThan(places.count, 50, "the scan found only \(places.count) alerts; its folder has moved")
        for place in places {
            XCTAssertFalse(place.ids.isEmpty, place.location + ": an alert that names no message of problemMessages")
            named.append(contentsOf: place.ids)
        }
        var messages: [String] = []
        for message in ProblemMessage.allCases {
            messages.append(message.rawValue)
        }
        XCTAssertEqual(named.sorted(), messages.sorted(), "each message is said by one alert")
    }

    /// Messages that share an alert share its look, and a SwiftUI alert with
    /// the triangle has no neighbour that would take it too.
    func testTheTriangleReachesNoOtherAlert() throws {
        for place in try AlertLookTests.placesInTheApp() {
            var looks: Set<Bool> = []
            for id in place.ids {
                looks.insert(try XCTUnwrap(ProblemMessage(rawValue: id), id).isCritical)
            }
            XCTAssertLessThanOrEqual(looks.count, 1, place.location + ": one alert, two looks")
            if looks.contains(true) {
                XCTAssertFalse(place.hasNeighbours, place.location + ": the triangle would reach the alerts beside it")
            }
        }
    }

    /// The style, the severity and the icon are set in one file.
    func testOneFileGivesAnAlertItsLook() throws {
        var found: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: AlertLookTests.appFolder()) {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            for spelling in ["alertStyle =", "dialogSeverity(", "dialogIcon("] {
                if code.contains(spelling) && file.lastPathComponent != "AlertLook.swift" {
                    found.append(file.lastPathComponent + ": " + spelling)
                }
            }
        }
        XCTAssertEqual(found, [])
    }

    /// The scan itself: an alert with no name, one with two, a comment, and
    /// alerts on one chain and alone.
    func testTheScanFindsAnAlertWithNoName() {
        let source: String = """
        func body(content: Content) -> some View {
            content
                .alert("One", isPresented: $one) {
                    Button("OK") {
                    }
                } message: {
                    Text("")
                }
                // Said between them.
                .alertLook(.a, .b)
                .alert("Two", isPresented: $two) {
                }
                .onAppear {
                }
        }
        var host: some View {
            Color.clear.alert(
                "Three"
            ) {
            }
            .alertLook(
                .c,
                .d
            )
        }
        func ask() {
            // NSAlert()
            let alert: NSAlert = NSAlert()
            alert.wearLook(of: .e)
            let bare: NSAlert = NSAlert()
            bare.messageText = ""
        }
        """
        var ids: [[String]] = []
        var neighbours: [Bool] = []
        for place in AlertLookTests.places(in: source, file: "Example.swift") {
            ids.append(place.ids)
            neighbours.append(place.hasNeighbours)
        }
        XCTAssertEqual(ids, [["a", "b"], [], ["c", "d"], ["e"], []])
        XCTAssertEqual(neighbours, [true, true, false, false, false])
    }
}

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
        let ruled: String?
    }

    /// One alert in the source, and the messages named for it.
    struct Place {

        // MARK: - Stored properties

        /// "File.swift:12".
        let location: String

        /// Empty when the alert names no message.
        let ids: [String]

        let isSwiftUI: Bool

        /// Whether a severity here would reach another alert: one on the
        /// same chain of modifiers or inside the view this one is on, or any
        /// in a modifier's `content`, which this file cannot show. False for
        /// an `NSAlert`.
        let reachesOthers: Bool
    }

    // MARK: - Functions

    static func rows() throws -> [Row] {
        let table: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["problemMessages"])
        // Rows only Windows still has, and the Mac's in their place (#1068).
        let marked: [String: Any] = try XCTUnwrap(table["windowsUntilItsHalf"] as? [String: Any])
        let onlyOnWindows: [String] = try XCTUnwrap(marked["ids"] as? [String])
        var messages: [[String: Any]] = try XCTUnwrap(marked["inTheirPlace"] as? [[String: Any]])
        for message in try XCTUnwrap(table["messages"] as? [[String: Any]]) {
            if !onlyOnWindows.contains(try XCTUnwrap(message["id"] as? String)) {
                messages.append(message)
            }
        }
        var rows: [Row] = []
        for message in messages {
            rows.append(Row(
                id: try XCTUnwrap(message["id"] as? String),
                says: try XCTUnwrap(message["says"] as? String),
                couldBeLost: message["couldBeLost"] as? String,
                isCritical: try XCTUnwrap(message["critical"] as? Bool),
                ruled: message["ruled"] as? String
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
        let code: String = line.replacingOccurrences(of: " ", with: "")
        return code.contains(".alert(") || code.contains(".confirmationDialog(")
    }

    /// Whether the line makes an `NSAlert`, however it is spelled, or
    /// declares a class of its own from one.
    static func makesAnNSAlert(_ line: String) -> Bool {
        let code: String = line.replacingOccurrences(of: " ", with: "")
        for spelling in ["NSAlert(", "NSAlert.init(", ":NSAlert=.init(", ":NSAlert?=.init("] {
            if code.contains(spelling) {
                return true
            }
        }
        return line.contains("class ") && (code.contains(":NSAlert{") || code.contains(":NSAlert,"))
    }

    /// The message names between the brackets of `call`, which starts on
    /// line `start`: ".a, .b" gives a and b, and so does "first ? .a : .b".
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
        for part in inside.replacingOccurrences(of: ",", with: " ").components(separatedBy: " ") {
            let name: String = part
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

    /// Whether line `start`'s alert is put on a modifier's `content`: there
    /// a severity reaches every alert inside whatever the modifier is on.
    static func standsOnContent(in lines: [String], at start: Int) -> Bool {
        let depth: Int = indent(of: lines[start])
        var index: Int = start
        while index >= 0 {
            let text: String = lines[index].trimmingCharacters(in: .whitespaces)
            if !text.isEmpty && indent(of: lines[index]) <= depth {
                if text == "content" || text.hasPrefix("content.") || text.hasPrefix("return content") {
                    return true
                }
                if indent(of: lines[index]) < depth {
                    return false
                }
            }
            index -= 1
        }
        return false
    }

    /// Every alert made in `source`.
    static func places(in source: String, file: String) -> [Place] {
        let lines: [String] = TextFieldStyleScanTests.codeWithoutComments(source).components(separatedBy: "\n")
        var found: [Place] = []
        for index in 0..<lines.count {
            let location: String = file + ":" + String(index + 1)
            if makesAnNSAlert(lines[index]) {
                var named: [String] = []
                if index + 1 < lines.count {
                    named = ids(in: lines, from: index + 1, call: ".wearLook(of: ")
                }
                found.append(Place(location: location, ids: named, isSwiftUI: false, reachesOthers: false))
            } else if isASwiftUIAlert(lines[index]) {
                var named: [String] = []
                if let modifier = nextModifier(in: lines, after: index) {
                    named = ids(in: lines, from: modifier, call: ".alertLook(")
                }
                found.append(Place(
                    location: location, ids: named, isSwiftUI: true,
                    reachesOthers: hasNeighbours(in: lines, at: index) || standsOnContent(in: lines, at: index)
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

    /// Critical is "something could be lost", except in a row that names the
    /// owner's ruling that it shows no triangle.
    func testARowIsCriticalExactlyWhenSomethingCouldBeLost() throws {
        for row in try AlertLookTests.rows() {
            if let ruled = row.ruled {
                XCTAssertFalse(row.isCritical, row.id + " is ruled to show no triangle")
                XCTAssertNotNil(row.couldBeLost, row.id + " needs no ruling")
                XCTAssertNotNil(
                    ruled.wholeMatch(of: /[0-9]+\.[0-9]+/), row.id + ": \"" + ruled + "\" is not a ruling's number"
                )
            } else {
                XCTAssertEqual(row.isCritical, row.couldBeLost != nil, row.id)
            }
        }
    }

    /// The one message with the triangle (rulings 219, 221.4 and 221.5).
    func testOnlyTheNewWebsiteQuestionHasTheTriangle() {
        var critical: [ProblemMessage] = []
        for message in ProblemMessage.allCases {
            if message.isCritical {
                critical.append(message)
            }
        }
        XCTAssertEqual(critical, [.deleteTheNewWebsiteToo])
    }

    /// Plantoir's icon is set on every alert, with the triangle or without
    /// (ruling 221.1): both paths of `alertLook`, and `wearLook`.
    /// `AlertIconShownTests` reads it from the alerts themselves.
    func testBothKindsOfAlertAreGivenTheIcon() throws {
        let file: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Helpers/AlertLook.swift")
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
        let start: Range<String.Index> = try XCTUnwrap(code.range(of: "func alertLook("))
        let end: Range<String.Index> = try XCTUnwrap(code.range(of: "\n    }\n", range: start.upperBound..<code.endIndex))
        let paths: [String] = String(code[start.upperBound..<end.lowerBound]).components(separatedBy: "} else {")
        XCTAssertEqual(paths.count, 2, "alertLook has a critical path and a plain one")
        for path in paths {
            XCTAssertTrue(path.contains("dialogIcon(AlertLook.icon)"), path)
        }
        let plantoirsIcon: Data = try XCTUnwrap(NSApp.applicationIconImage.tiffRepresentation)
        var without: [String] = []
        for message in ProblemMessage.allCases {
            let alert: NSAlert = NSAlert()
            alert.icon = NSImage(size: NSSize(width: 1, height: 1))
            alert.wearLook(of: message)
            if alert.icon?.tiffRepresentation != plantoirsIcon {
                without.append(message.rawValue)
            }
        }
        XCTAssertEqual(without, [])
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
        XCTAssertEqual(
            AppDelegate.quitAlert(about: "deploying EXC2O Section 1").alertStyle, .warning
        )
    }

    /// The quit question takes its password row only while a password is
    /// being changed, as the table's two rows say.
    func testTheQuitQuestionKnowsAPasswordChange() {
        CourseActivity.reset()
        defer { CourseActivity.reset() }
        CourseActivity.beginPublish(folderPath: "/pretend", courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertFalse(QuitConfirmation.aPasswordIsChanging())
        CourseActivity.beginPublish(folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: 0)
        CourseActivity.beginPlanWork(folderPath: "/pretend", courseCode: "ADA1O", work: .changingPassword)
        XCTAssertTrue(QuitConfirmation.aPasswordIsChanging())
    }

    /// The two titles Windows shares are the table's words (ruling 220.16).
    func testTheTwoSharedTitlesAreTheTables() throws {
        var says: [String: String] = [:]
        for row in try AlertLookTests.rows() {
            says[row.id] = row.says
        }
        XCTAssertEqual(CourseRenamer.couldNotRenameTitle, says["couldNotRename"])
        XCTAssertEqual(ProblemReportPresenter.nothingToReportYetTitle, says["nothingToReportYet"])
        XCTAssertEqual(ProblemReportPresenter.couldNotBeSavedTitle, says["reportCouldNotBeSaved"])
        let sidebar: String = try String(
            contentsOf: AlertLookTests.appFolder().appendingPathComponent("Views/SidebarView.swift"), encoding: .utf8
        )
        XCTAssertTrue(sidebar.contains(".alert(CourseRenamer.couldNotRenameTitle, "))
        let report: String = try String(
            contentsOf: AlertLookTests.appFolder().appendingPathComponent("App/ProblemReportCommands.swift"), encoding: .utf8
        )
        XCTAssertTrue(report.contains("alert.messageText = nothingToReportYetTitle"))
        XCTAssertTrue(report.contains("alert.messageText = couldNotBeSavedTitle"))
    }

    /// The two titles after a course is renamed are the contract's.
    func testTheTitlesAfterARenameAreTheContracts() throws {
        let words: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["problemMessages", "afterRenamingACourse"])
        XCTAssertEqual(CourseRenamer.scheduledDeploysTurnedOffTitle, words["turnedOff"] as? String)
        XCTAssertEqual(CourseRenamer.scheduledDeployMayStillRunTitle, words["mayStillRun"] as? String)
    }

    // MARK: - Tests: a title that is a sentence ends as one (ruling 211.F4)

    /// Whether `title` is a whole sentence with nothing at its end. A
    /// sentence is told by its verb, in small letters: "Could not rename
    /// course" and "Cannot Deploy Yet" have none, and are no sentences.
    static func lacksItsFullStop(_ title: String) -> Bool {
        let verbs: Set<String> = [
            "is", "are", "was", "were", "wasn’t", "did", "didn’t", "could", "couldn’t",
            "cannot", "can’t", "has", "have", "may", "will",
        ]
        let text: String = title.replacingOccurrences(of: "'", with: "’").trimmingCharacters(in: .whitespaces)
        var hasAVerb: Bool = false
        for word in text.components(separatedBy: " ") {
            if verbs.contains(word) {
                hasAVerb = true
            }
        }
        guard hasAVerb, let last = text.last else {
            return false
        }
        return !".?…".contains(last)
    }

    /// Every title written in `source`, with its line: the words a name with
    /// "title" in it is given, the words an alert is given in place, and a
    /// `title:` handed on. Words joined with + are one title.
    static func titles(in source: String) -> [(line: Int, words: String)] {
        let lines: [String] = TextFieldStyleScanTests.codeWithoutComments(source).components(separatedBy: "\n")
        let start: Regex<Substring> =
            /\b(?:let|var|func) +\w*[tT]itle\w*|\w*[tT]itle = |messageText = |\.alert\( *"|\btitle: "/
        var found: [(line: Int, words: String)] = []
        for index in 0..<lines.count {
            guard let match = lines[index].firstMatch(of: start) else {
                continue
            }
            var text: String = String(lines[index][match.range.lowerBound...])
            var next: Int = index + 1
            while next < lines.count && !text.contains("\"") && next < index + 4 {
                text += lines[next]
                next += 1
            }
            while next < lines.count && continues(text, with: lines[next]) {
                text += lines[next]
                next += 1
            }
            let joined: String = text.replacing(/" *\+ *"/, with: "")
            for literal in joined.matches(of: /"((?:[^"\\]|\\.)*)"/) {
                found.append((line: index + 1, words: String(literal.output.1)))
            }
        }
        return found
    }

    /// Whether `line` goes on with the words of `text`: joined with +, or the
    /// two answers of a "? :".
    static func continues(_ text: String, with line: String) -> Bool {
        let start: String = line.trimmingCharacters(in: .whitespaces)
        if text.trimmingCharacters(in: .whitespaces).hasSuffix("+") {
            return true
        }
        return start.hasPrefix("+") || start.hasPrefix("? ") || start.hasPrefix(": ")
    }

    /// No alert's title in the app is a sentence without its full stop. The
    /// titles left out are no alert's: notices in a window, and a setting.
    func testNoTitleInTheSourceIsASentenceWithoutItsFullStop() throws {
        let notAnAlerts: Set<String> = [
            "This folder is not ready", "The assistant could not start", "How late a scheduled deploy may still run",
        ]
        var titlesRead: Int = 0
        var found: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: AlertLookTests.appFolder()) {
            for title in AlertLookTests.titles(in: try String(contentsOf: file, encoding: .utf8)) {
                titlesRead += 1
                if AlertLookTests.lacksItsFullStop(title.words) && !notAnAlerts.contains(title.words) {
                    found.append(file.lastPathComponent + ":" + String(title.line) + ": " + title.words)
                }
            }
        }
        XCTAssertGreaterThan(titlesRead, 200, "the scan read only \(titlesRead) titles")
        XCTAssertEqual(found, [])
    }

    /// The same of every title the contract's table holds or names by key.
    func testNoTitleInTheContractIsASentenceWithoutItsFullStop() throws {
        var titles: [String: String] = [:]
        for row in try AlertLookTests.rows() {
            if let space = row.says.range(of: ".json ") {
                let file: String = row.says[row.says.startIndex..<space.upperBound].trimmingCharacters(in: .whitespaces)
                var path: [String] = String(row.says[space.upperBound...]).components(separatedBy: ".")
                let last: String = path.removeLast()
                titles[row.id] = try WorkLeaseLivenessTests.contract(file, path)[last] as? String
            } else if ["couldNotRename", "nothingToReportYet", "reportCouldNotBeSaved"].contains(row.id) {
                titles[row.id] = row.says
            }
        }
        for group in ["afterRenamingACourse", "titlesOnWindowsAlone"] {
            for (key, value) in try WorkLeaseLivenessTests.sharedRules(["problemMessages", group]) where key != "note" {
                titles[key] = value as? String
            }
        }
        XCTAssertGreaterThan(titles.count, 40)
        for (key, title) in titles {
            XCTAssertFalse(AlertLookTests.lacksItsFullStop(title), key + ": " + title)
        }
    }

    /// The scan itself: a title in each of its places, and the ones that are
    /// no sentence.
    func testTheTitleScanFindsASentenceWithoutItsFullStop() {
        let source: String = """
        alert.messageText = "The report could not be saved"
        static let doneTitle: String = "Your report " + "is saved"
        let title: String = isOne
            ? "It was turned off"
            : "It may still run."
        .alert("Could not restore", isPresented: $isUp) {
        static func openTitle() -> String {
            return "ICS3U is open"
        }
        """
        var found: [String] = []
        for title in AlertLookTests.titles(in: source) {
            if AlertLookTests.lacksItsFullStop(title.words) {
                found.append(title.words)
            }
        }
        XCTAssertEqual(found, [
            "The report could not be saved", "Your report is saved", "It was turned off", "ICS3U is open",
        ])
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

    /// Messages that share a SwiftUI alert share its look, and one with the
    /// triangle stands on a view of its own, where no other would take it.
    func testTheTriangleReachesNoOtherAlert() throws {
        for place in try AlertLookTests.placesInTheApp() where place.isSwiftUI {
            var looks: Set<Bool> = []
            for id in place.ids {
                looks.insert(try XCTUnwrap(ProblemMessage(rawValue: id), id).isCritical)
            }
            XCTAssertLessThanOrEqual(looks.count, 1, place.location + ": one alert, two looks")
            if looks.contains(true) {
                XCTAssertFalse(place.reachesOthers, place.location + ": the triangle would reach the alerts beside it")
            }
        }
    }

    /// The style, the severity and the icon are set in one file.
    func testOneFileGivesAnAlertItsLook() throws {
        var found: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: AlertLookTests.appFolder()) {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            for spelling in ["alertStyle =", "dialogSeverity(", "dialogIcon(", "alert.icon ="] {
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
            let short: NSAlert = .init()
            let long = NSAlert.init()
            let spaced = NSAlert ()
            let chosen: NSAlert = NSAlert()
            chosen.wearLook(of: first ? .f : .g)
        }
        func make() -> NSAlert {
        }
        final class Own: NSAlert {
        }
        func modify(content: Content) -> some View {
            content.alert ("Four", isPresented: $four) {
            }
            .alertLook(.h)
        }
        """
        var ids: [[String]] = []
        var reaching: [Bool] = []
        for place in AlertLookTests.places(in: source, file: "Example.swift") {
            ids.append(place.ids)
            reaching.append(place.reachesOthers)
        }
        XCTAssertEqual(ids, [["a", "b"], [], ["c", "d"], ["e"], [], [], [], [], ["f", "g"], [], ["h"]])
        XCTAssertEqual(reaching, [true, true, false, false, false, false, false, false, false, false, true])
    }
}

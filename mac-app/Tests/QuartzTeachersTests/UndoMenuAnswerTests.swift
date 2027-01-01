import AppKit
import Synchronization
import Observation
import XCTest
@testable import QuartzTeachers

/// Whether each computation of the menu's answer ran on the main thread.
nonisolated final class UndoMenuThreadsSeen: Sendable {

    // MARK: - Stored properties

    let onTheMainThread: Mutex<[Bool]> = Mutex([])

    // MARK: - Computed properties

    var all: [Bool] {
        return onTheMainThread.withLock { list in
            return list
        }
    }

    // MARK: - Functions

    func record(_ answer: Bool) {
        onTheMainThread.withLock { list in
            list.append(answer)
        }
    }
}

/// #899 u7-13: what Edit ▸ Undo and Edit ▸ Redo show for the front window,
/// computed off the main actor (`shared-rules.json` → `undo.menuAnswerCases`
/// and `undo.menuTitleCases`).
@MainActor
final class UndoMenuAnswerTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    // MARK: - Set up

    override func setUp() async throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("UndoMenuAnswerTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        UndoMenuReading.computedHook = nil
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions

    /// One step of TST1O section 1 (an edit of `courses/TST1O/notes.md`), or
    /// a preference change with no course, made live under `action`.
    func makeStep(
        action: String, course: String?, holds: String?, named name: String, places: UndoMemoryPlaces
    ) throws -> (journal: UndoJournal, root: URL) {
        let made = try UndoContractReplay.scratch(under: scratch, named: name)
        let root: URL = made.root
        let journal: UndoJournal = UndoJournal(folderURL: made.journalFolder)
        if course == nil {
            let op: UndoOp = UndoOp.external(target: "preference:aPreference", before: .string("before"), after: .string("after"))
            let draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: [], root: nil, action: action)
            XCTAssertTrue(places.write("preference:aPreference", .string("before")))
            XCTAssertEqual(JournaledWrite.perform(ops: draft, in: journal, places: places), .applied(seq: 1))
            return (journal, root)
        }
        try UndoContractReplay.write("Line one: old.\n", to: "courses/TST1O/notes.md", in: root)
        let op: UndoOp = UndoOp.replaceText(path: "courses/TST1O/notes.md", before: "old", after: "new", contextBefore: "Line one: ", contextAfter: ".\n")
        let draft: UndoOpsDraft = UndoOpsDraft(
            action: UndoAction(key: action, arguments: [:]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: root.path,
            course: course,
            section: 1,
            actionClass: "A",
            holds: holds,
            ops: [op],
            blobs: []
        )
        XCTAssertEqual(JournaledWrite.perform(ops: draft, in: journal), .applied(seq: 1))
        return (journal, root)
    }

    /// Step 1's lines written again as step 2, its `holds` one a later
    /// version knows and this one does not: a step this version cannot read,
    /// at the head (the door never writes one).
    func appendAStepThisVersionCannotRead(to journal: UndoJournal) throws {
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: journal.folderURL.path)
        var segment: URL? = nil
        for name in names where name.hasPrefix(UndoJournal.segmentPrefix) && name.hasSuffix(UndoJournal.segmentSuffix) {
            segment = journal.folderURL.appendingPathComponent(name)
        }
        let segmentURL: URL = try XCTUnwrap(segment)
        let text: String = try String(contentsOf: segmentURL, encoding: .utf8)
        var added: String = ""
        for line in text.split(separator: "\n") {
            guard var object = try JSONSerialization.jsonObject(with: Data(line.utf8)) as? [String: Any],
                  object["seq"] as? Int == 1 else {
                continue
            }
            object["seq"] = 2
            if var step = object["step"] as? [String: Any] {
                step["seq"] = 2
                step["holds"] = "aLaterVersionsHolds"
                object["step"] = step
            }
            let encoded: Data = try JSONSerialization.data(withJSONObject: object, options: [.sortedKeys])
            added += String(decoding: encoded, as: UTF8.self) + "\n"
        }
        XCTAssertFalse(added.isEmpty)
        let handle: FileHandle = try FileHandle(forWritingTo: segmentURL)
        try handle.seekToEnd()
        try handle.write(contentsOf: Data(added.utf8))
        try handle.close()
    }

    /// Every `undo.menuAnswerCases` row, made on real folders and judged by
    /// the app's own computation, off the main actor.
    func testEveryMenuAnswerCase() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["menuAnswerCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 14)
        var index: Int = 0
        for row in cases {
            index += 1
            let name: String = try XCTUnwrap(row["name"] as? String)
            let situation: String = try XCTUnwrap(row["situation"] as? String)
            let direction: UndoDirection = (row["direction"] as? String) == "redo" ? .forward : .backward
            let action: String = (row["action"] as? String) ?? "addSection"
            let frontKind: String = (row["front"] as? String) ?? "sameCourse"
            let expectedEnabled: Bool = try XCTUnwrap(row["enabled"] as? Bool)
            let expectedTitle: String = try XCTUnwrap(row["title"] as? String)
            let places: UndoMemoryPlaces = UndoMemoryPlaces()

            if situation == "nothing" {
                let made = try UndoContractReplay.scratch(under: scratch, named: "case-\(index)")
                let journal: UndoJournal = UndoJournal(folderURL: made.journalFolder)
                let answers: UndoMenuAnswers = await UndoMenuReading.answers(
                    journal: journal, inThisCopy: UndoHoldsInThisCopy.nothing, front: UndoMenuFront.noWindow, places: places
                )
                let answer: UndoMenuAnswer = direction == .backward ? answers.undo : answers.redo
                XCTAssertEqual(answer, UndoMenuAnswer(isEnabled: expectedEnabled, title: expectedTitle), name)
                continue
            }

            let course: String? = situation == "setting" ? nil : "TST1O"
            let holds: String? = course == nil ? nil : "section"
            let made = try makeStep(action: action, course: course, holds: holds, named: "case-\(index)", places: places)
            if situation == "notReadable" {
                try appendAStepThisVersionCannotRead(to: made.journal)
            }
            let root: URL = made.root
            let journal: UndoJournal = made.journal
            var reach: @Sendable (UndoWorkingFolder) -> URL? = { _ in root }
            if situation == "unreachable" {
                reach = { _ in nil }
            }
            var holdsNow: UndoHoldsInThisCopy = UndoHoldsInThisCopy.nothing
            if situation == "heldElsewhere" {
                holdsNow.add(root.path, "TST1O", 1)
            }
            if situation.hasPrefix("redo") {
                XCTAssertEqual(journal.undoNewest(resolveRoot: reach, places: places), .undone(seq: 1), name)
            }
            if situation == "pageChangedSince" || situation == "redoChangedSince" || situation == "redoDropped" {
                try UndoContractReplay.write("Line one: changed by hand.\n", to: "courses/TST1O/notes.md", in: root)
            }
            if situation == "redoDropped" {
                _ = journal.redoNewest(resolveRoot: reach, places: places)
            }

            var front: UndoMenuFront = UndoMenuFront.noWindow
            if course != nil && frontKind != "noWindow" {
                // The rule the app runs (the review of u7-10c, LOW 3): the
                // front window's folder spelled by `canonicalFolderPath`, as
                // `WorkspaceModel` spells it, here from a spelling of the
                // folder that is not the disk's own.
                let spelledOtherwise: URL = root.appendingPathComponent("courses", isDirectory: true).appendingPathComponent("..", isDirectory: true)
                let frontPath: String? = UndoMenuFront.canonicalFolderPath(of: spelledOtherwise)
                let otherFolder: URL = scratch.appendingPathComponent("another-working-folder-\(index)", isDirectory: true)
                try FileManager.default.createDirectory(at: otherFolder, withIntermediateDirectories: true)
                switch frontKind {
                case "otherCourse":
                    front = UndoMenuFront(workingFolderPath: frontPath, courseCode: "ICS3U")
                case "otherWindow":
                    front = UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: otherFolder), courseCode: "TST1O")
                default:
                    front = UndoMenuFront(workingFolderPath: frontPath, courseCode: "tst1o")
                }
            }
            let answers: UndoMenuAnswers = await UndoMenuReading.answers(
                journal: journal, inThisCopy: holdsNow, front: front, resolveRoot: reach, places: places
            )
            let answer: UndoMenuAnswer = direction == .backward ? answers.undo : answers.redo
            XCTAssertEqual(answer, UndoMenuAnswer(isEnabled: expectedEnabled, title: expectedTitle), name)
        }
    }

    /// Every `undo.menuTitleCases` row, replayed by action key.
    func testEveryMenuTitleCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["menuTitleCases"] as? [[String: Any]])
        for row in cases {
            let key: String = try XCTUnwrap(row["action"] as? String)
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-16T08:00:00.000Z", action: UndoAction(key: key, arguments: [:]),
                madeBy: "menu", workingFolder: nil, course: nil, section: row["section"] as? Int,
                actionClass: "A", holds: nil, ops: []
            )
            let noun: ClassNoun = ClassNoun.reading(row["classNoun"] as? String)
            XCTAssertEqual(UndoMenuTitles.title(.backward, of: step, front: UndoMenuFront.noWindow, classNoun: noun), row["undo"] as? String, key)
            XCTAssertEqual(UndoMenuTitles.title(.forward, of: step, front: UndoMenuFront.noWindow, classNoun: noun), row["redo"] as? String, key)
        }
    }

    /// Every step is named but a Settings change (Round 20, 2026-12-16):
    /// no other entry of the table is left on plain "Undo". MUST FAIL with
    /// any other entry's name nil.
    func testOnlyASettingsChangeIsPlain() {
        for entry in UndoMenuTitles.entries {
            if entry.actionKey == "changeSetting" {
                XCTAssertNil(entry.name)
            } else {
                XCTAssertNotNil(entry.name, entry.actionKey)
            }
        }
    }

    /// The title follows the course's own class word, read from its
    /// `course_config.json` when the step is judged (Round 20, 2026-12-16,
    /// number 3): "Undo Add Meeting" in a club. MUST FAIL with "Undo Add
    /// Class" for a course whose word is meeting.
    func testTheTitleFollowsTheCoursesClassWord() throws {
        let root: URL = scratch.appendingPathComponent("noun-" + UUID().uuidString, isDirectory: true)
        try UndoContractReplay.write("{\n  \"course_code\" : \"CLB1O\",\n  \"class_noun\" : \"meeting\"\n}\n", to: "courses/CLB1O/course_config.json", in: root)
        let folder: UndoWorkingFolder = UndoWorkingFolder(id: "f", pathAtTheTime: root.path)
        let step: UndoStep = UndoStep(
            seq: 1, madeAt: "2026-12-16T08:00:00.000Z", action: UndoAction(key: "addNextClass", arguments: [:]),
            madeBy: "menu", workingFolder: folder, course: "CLB1O", section: 1,
            actionClass: "A", holds: nil, ops: []
        )
        let judged: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.backward, of: step, isEnabled: true, resolveRoot: { (_: UndoWorkingFolder) -> URL? in root })
        XCTAssertEqual(judged.title, "Undo Add Meeting")
        let unreachable: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.backward, of: step, isEnabled: true, resolveRoot: { (_: UndoWorkingFolder) -> URL? in nil })
        XCTAssertEqual(unreachable.title, "Undo Add Class", "a course that cannot be read is a class")
        // A name with Classes in it, read through the same settings: the
        // plural follows the word too (the review of u7-14d, LOW 2).
        let reDate: UndoStep = UndoStep(
            seq: 2, madeAt: "2026-12-16T08:00:00.000Z", action: UndoAction(key: "reDateClasses", arguments: [:]),
            madeBy: "menu", workingFolder: folder, course: "CLB1O", section: 1,
            actionClass: "A", holds: nil, ops: []
        )
        let reDated: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.forward, of: reDate, isEnabled: true, resolveRoot: { (_: UndoWorkingFolder) -> URL? in root })
        XCTAssertEqual(reDated.title, "Redo Re-date Meetings")
    }

    /// The guard for later pieces: every action key a step is made under has
    /// a row of `undo.menuTitleCases` and an entry of the app's table, and
    /// the two hold the same keys.
    func testEveryActionKeyHasATitle() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["menuTitleCases"] as? [[String: Any]])
        var contractKeys: Set<String> = []
        for row in cases {
            contractKeys.insert(try XCTUnwrap(row["action"] as? String))
        }
        var appKeys: Set<String> = []
        for entry in UndoMenuTitles.entries {
            appKeys.insert(entry.actionKey)
        }
        XCTAssertEqual(appKeys, contractKeys)

        // Every key a step is recorded under in the contract, and every key
        // the app's source makes a step under (the review of u7-13, LOW 2):
        // never a list kept by hand, so a new key with no row fails here.
        let steps: [String: Any] = try UndoContractReplay.contract("undo-action-steps.json")
        let recorded: [[String: Any]] = try XCTUnwrap(steps["steps"] as? [[String: Any]])
        var keysInUse: [String] = []
        for step in recorded {
            keysInUse.append(try XCTUnwrap(step["action"] as? String))
        }
        let keysInTheSource: [String] = try UndoMenuAnswerTests.actionKeysMadeInTheSource()
        XCTAssertGreaterThan(keysInTheSource.count, 40, "the scan finds the keys the source makes steps under")
        // The one change kept off the Undo list (#1070, ruling 93: the other
        // button takes it back). `ChangeOutsideUndo` makes it on a list of its
        // own that no menu shows, so it has no title, and must not have one.
        let outsideUndo: String = CurriculumConnectionChange.actionKey
        XCTAssertTrue(keysInTheSource.contains(outsideUndo))
        XCTAssertNil(UndoMenuTitles.entry(forActionKey: outsideUndo), "a change outside Undo has a menu title")
        // Only an outside assistant has this tool, and its changes never reach Edit > Undo (Round 27 number 3).
        let outsideAssistantsOnly: String = "syncPageDates"
        XCTAssertTrue(keysInTheSource.contains(outsideAssistantsOnly))
        XCTAssertNil(UndoMenuTitles.entry(forActionKey: outsideAssistantsOnly), "a change no menu shows has a menu title")
        var outsideToolNames: [String] = []
        for tool in AssistToolRunner.mcpOnlyTools {
            outsideToolNames.append(tool.name)
        }
        XCTAssertTrue(outsideToolNames.contains("sync_page_dates"), "offered in Plantoir too, so its step needs a title")
        for key in keysInTheSource {
            if key == outsideUndo || key == outsideAssistantsOnly {
                continue
            }
            keysInUse.append(key)
        }
        for key in keysInUse {
            XCTAssertNotNil(UndoMenuTitles.entry(forActionKey: key), "no title for the action key \(key)")
            XCTAssertTrue(contractKeys.contains(key), "no menuTitleCases row for the action key \(key)")
        }
    }

    /// Every action key the app's source makes an Undo step under: the
    /// literal passed to `UndoStepMaker.sheet`, `undoMaker`, `UndoAction(key:)`
    /// or an entry's `actionKey:`, and each static `...Action` or
    /// `...ActionKey` constant. The title table's own file is left out.
    static func actionKeysMadeInTheSource() throws -> [String] {
        let patterns: [String] = [
            "UndoStepMaker\\.sheet\\(\"([A-Za-z]+)\"",
            "undoMaker\\(\"([A-Za-z]+)\"",
            "UndoAction\\(key: \"([A-Za-z]+)\"",
            "actionKey: \"([A-Za-z]+)\"",
            "[A-Za-z]*(?:Action|ActionKey|actionKey): String = \"([A-Za-z]+)\""
        ]
        var expressions: [NSRegularExpression] = []
        for pattern in patterns {
            expressions.append(try NSRegularExpression(pattern: pattern))
        }
        var keys: [String] = []
        for file in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            if file.lastPathComponent == "UndoMenuAnswer.swift" {
                continue
            }
            let text: String = try String(contentsOf: file, encoding: .utf8)
            let whole: NSRange = NSRange(text.startIndex..<text.endIndex, in: text)
            for expression in expressions {
                for match in expression.matches(in: text, range: whole) {
                    guard let range = Range(match.range(at: 1), in: text) else {
                        continue
                    }
                    let key: String = String(text[range])
                    if !keys.contains(key) {
                        keys.append(key)
                    }
                }
            }
        }
        return keys
    }

    /// The answer is computed on a thread of its own, never the main one.
    func testTheAnswerIsComputedOffTheMainActor() async throws {
        let seen: UndoMenuThreadsSeen = UndoMenuThreadsSeen()
        UndoMenuReading.computedHook = { onTheMainThread in
            seen.record(onTheMainThread)
        }
        let made = try UndoContractReplay.scratch(under: scratch, named: "threads")
        let journal: UndoJournal = UndoJournal(folderURL: made.journalFolder)
        _ = await UndoMenuReading.answers(journal: journal, inThisCopy: UndoHoldsInThisCopy.nothing, front: UndoMenuFront.noWindow)
        _ = await UndoMenuReading.judgedAnswers(journal: journal, inThisCopy: UndoHoldsInThisCopy.nothing)
        XCTAssertEqual(seen.all, [false, false])
    }

    /// Becoming the active app is a refresh point: a page edited outside
    /// Plantoir since greys the item, its title still naming the step.
    func testBecomingActiveRefreshes() async throws {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "active", places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))

        try UndoContractReplay.write("Line one: changed in Obsidian.\n", to: "courses/TST1O/notes.md", in: root)
        let answered: XCTestExpectation = expectation(description: "answered again")
        state.answered = {
            answered.fulfill()
        }
        state.startListening()
        defer {
            state.stopListening()
        }
        NotificationCenter.default.post(name: NSApplication.didBecomeActiveNotification, object: nil)
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo Add Section"))
    }

    /// A change to the list in this copy (an Undo here) is a refresh point.
    func testAnUndoRefreshes() async throws {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "undo", places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        let answered: XCTestExpectation = expectation(description: "answered after the Undo")
        answered.assertForOverFulfill = false
        state.answered = {
            if state.answers.redo.isEnabled {
                answered.fulfill()
            }
        }
        state.startListening()
        defer {
            state.stopListening()
        }
        let reach: @Sendable (UndoWorkingFolder) -> URL? = { _ in root }
        XCTAssertEqual(made.journal.undoNewest(resolveRoot: reach, places: places), .undone(seq: 1))
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(state.answers.redo, UndoMenuAnswer(isEnabled: true, title: "Redo Add Section"))
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
    }
}

/// The front window as a test moves it: the folder and course the menu
/// reads at the moment it reads them.
@MainActor
final class UndoMenuFrontSeen {

    // MARK: - Stored properties

    var folder: URL?

    var course: String?

    // MARK: - Initializer

    init(folder: URL?, course: String?) {
        self.folder = folder
        self.course = course
    }
}

/// The review of u7-13, MEDIUM 1: the course in brackets is decided on the
/// main actor when the menu reads it, from the front window as it is then,
/// so choosing another course or opening another working folder in the
/// window is right at once, with no refresh.
extension UndoMenuAnswerTests {

    // MARK: - Functions: helpers

    /// An Add Section step of TST1O, answered once with TST1O in front.
    func aStateAnsweredWithTheStepsCourseInFront(named name: String) async throws -> (state: UndoMenuState, front: UndoMenuFrontSeen, root: URL) {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: name, places: places)
        let root: URL = made.root
        let front: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: root, course: "TST1O")
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: front.folder), courseCode: front.course) },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
        return (state, front, root)
    }

    // MARK: - Functions: tests

    /// Another course chosen in the sidebar of the same window: the step's
    /// course is named at once. MUST FAIL with the suffix decided when the
    /// answer was computed.
    func testChoosingAnotherCourseNamesTheStepsCourseAtOnce() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "another-course")
        made.front.course = "MPM2D"
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section (TST1O)"))
        made.front.course = "TST1O"
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
    }

    /// Another working folder opened in the same window, with a course of
    /// the same code selected: the menu reads that folder's list (#899 M2,
    /// Round 24), so nothing of the first folder's step is shown, at once.
    func testOpeningAnotherWorkingFolderShowsNothingOfTheFirstFoldersStep() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "another-folder")
        made.front.folder = scratch.appendingPathComponent("another-working-folder", isDirectory: true)
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        made.front.folder = made.root
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
    }
}

/// The review of u7-13, LOW 4 and LOW 5: the last window closed leaves
/// nothing stale, and another window coming to the front is a refresh point.
extension UndoMenuAnswerTests {

    // MARK: - Functions: tests

    /// The last Plantoir window closed: no folder window is in front, so the
    /// menu reads the no-folder list (#899 M2) and shows nothing of the
    /// closed folder's step, at once, with no refresh. MUST FAIL with the
    /// closed window kept as the front window until the next refresh.
    func testClosingTheLastWindowShowsNothingOfItsFoldersStepAtOnce() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "last-window")
        made.front.folder = nil
        made.front.course = nil
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
    }

    /// Another window coming to the front is a refresh point: a page edited
    /// outside Plantoir since greys the item, its title still naming the
    /// step. MUST FAIL with the window-change refresh point taken out.
    func testAnotherWindowComingToTheFrontRefreshes() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "window-front")
        try UndoContractReplay.write("Line one: changed in Obsidian.\n", to: "courses/TST1O/notes.md", in: made.root)
        let answered: XCTestExpectation = expectation(description: "answered again")
        made.state.answered = {
            answered.fulfill()
        }
        made.state.startListening()
        defer {
            made.state.stopListening()
        }
        NotificationCenter.default.post(name: NSWindow.didBecomeMainNotification, object: nil)
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo Add Section"))
    }
    /// The last window closing is a refresh point, and a menu that reads
    /// `answers` is told to draw again even though the judged answer is the
    /// same (the review of u7-10c, LOW 4): the redraw, not only the value.
    /// MUST FAIL with the window-closing refresh point taken out.
    func testClosingAWindowRedrawsTheMenu() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "window-close")
        let redrawn: XCTestExpectation = expectation(description: "the menu is told to draw again")
        withObservationTracking {
            _ = made.state.answers
        } onChange: {
            redrawn.fulfill()
        }
        made.state.startListening()
        defer {
            made.state.stopListening()
        }
        made.front.folder = nil
        made.front.course = nil
        NotificationCenter.default.post(name: NSWindow.willCloseNotification, object: nil)
        await fulfillment(of: [redrawn], timeout: 30)
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section (TST1O)"))
    }
}

/// A folder's list whose first looks fail, as a file another program holds
/// for a moment makes them fail (#1240), and how many looks were made.
nonisolated final class UndoListThatFailsForAMoment: Sendable {

    // MARK: - Stored properties

    /// How many looks were made, and how many of the next ones fail.
    let looksAndFailuresLeft: Mutex<(looks: Int, failuresLeft: Int)>

    /// The list as it is.
    let list: UndoJournal

    /// What a failed look finds: nil when the folder's identifier could not
    /// be read, or a list that cannot be read.
    let whileFailing: UndoJournal?

    // MARK: - Computed properties

    var looks: Int {
        return looksAndFailuresLeft.withLock { counts in
            return counts.looks
        }
    }

    // MARK: - Initializer

    init(list: UndoJournal, whileFailing: UndoJournal? = nil, failures: Int) {
        self.list = list
        self.whileFailing = whileFailing
        self.looksAndFailuresLeft = Mutex((looks: 0, failuresLeft: failures))
    }

    // MARK: - Functions

    /// One look at the folder's list.
    func open() -> UndoJournal? {
        let fails: Bool = looksAndFailuresLeft.withLock { counts in
            counts.looks += 1
            if counts.failuresLeft > 0 {
                counts.failuresLeft -= 1
                return true
            }
            return false
        }
        if fails {
            return whileFailing
        }
        return list
    }
}

/// #1240: Edit ▸ Undo and Redo are greyed or live by the list as it is when
/// the menu is shown, never by an earlier look, and a look that fails is not
/// "nothing to undo".
extension UndoMenuAnswerTests {

    // MARK: - Functions: helpers

    /// The menu over `list`, the step's folder and course in front.
    func aState(
        reading list: UndoListThatFailsForAMoment, root: URL,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) -> UndoMenuState {
        return UndoMenuState(
            listOfFolder: { (_: String?) -> UndoJournal? in
                return list.open()
            },
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: resolveRoot
        )
    }

    // MARK: - Functions: tests

    /// The Edit menu opening is a refresh point: greyed at the last look and
    /// able to move since, with no other event, Undo is lit once the menu
    /// opens. MUST FAIL with the point taken out of `refreshPoints`.
    func testTheEditMenuOpeningJudgesAgain() async throws {
        let made = try await aStateAnsweredWithTheStepsCourseInFront(named: "menu-opens")
        let page: URL = made.root.appendingPathComponent("courses/TST1O/notes.md")
        let asTheStepLeftIt: String = try String(contentsOf: page, encoding: .utf8)
        try UndoContractReplay.write("Line one: changed by hand.\n", to: "courses/TST1O/notes.md", in: made.root)
        await made.state.refresh()
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo Add Section"))
        try UndoContractReplay.write(asTheStepLeftIt, to: "courses/TST1O/notes.md", in: made.root)

        let answered: XCTestExpectation = expectation(description: "answered as the menu opened")
        answered.assertForOverFulfill = false
        made.state.answered = {
            answered.fulfill()
        }
        made.state.startListening()
        defer {
            made.state.stopListening()
        }
        NotificationCenter.default.post(name: NSMenu.didBeginTrackingNotification, object: nil)
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(made.state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
    }

    /// The contract names the same point, for both platforms.
    func testTheContractNamesTheEditMenuOpening() throws {
        let how: String = try XCTUnwrap(UndoContractReplay.undoBlock()["menuAnswerCasesHow"] as? String)
        XCTAssertTrue(how.contains("; when the Edit menu opens)"), how)
        XCTAssertTrue(UndoMenuState.refreshPoints.contains(NSMenu.didBeginTrackingNotification))
    }

    /// The folder's identifier could not be read at the first look: the list
    /// is looked at once more, at once. MUST FAIL with no list taken as a
    /// folder with nothing to undo.
    func testAListNotFoundAtOneLookIsLookedForOnceMore() async throws {
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "no-list-once", places: UndoMemoryPlaces())
        let root: URL = made.root
        let list: UndoListThatFailsForAMoment = UndoListThatFailsForAMoment(list: made.journal, failures: 1)
        let state: UndoMenuState = aState(reading: list, root: root, resolveRoot: { _ in root })
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
        XCTAssertEqual(list.looks, 2)
    }

    /// The list itself could not be read at the first look. MUST FAIL with
    /// a list that cannot be read taken as an answer.
    func testAListThatCannotBeReadOnceIsReadOnceMore() async throws {
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "unreadable-once", places: UndoMemoryPlaces())
        let root: URL = made.root
        let locked: URL = scratch.appendingPathComponent("a-list-that-cannot-be-read", isDirectory: true)
        try FileManager.default.createDirectory(at: locked, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: locked.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: locked.path)
        }
        let unreadable: UndoJournal = UndoJournal(folderURL: locked)
        XCTAssertThrowsError(try unreadable.read())
        let list: UndoListThatFailsForAMoment = UndoListThatFailsForAMoment(list: made.journal, whileFailing: unreadable, failures: 1)
        let state: UndoMenuState = aState(reading: list, root: root, resolveRoot: { _ in root })
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
        XCTAssertEqual(list.looks, 2)
    }

    /// The step's working folder was not found at the first look. MUST FAIL
    /// with a folder not reached taken as an answer.
    func testAStepsFolderNotReachedAtOneLookIsLookedForOnceMore() async throws {
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "unreached-once", places: UndoMemoryPlaces())
        let root: URL = made.root
        let list: UndoListThatFailsForAMoment = UndoListThatFailsForAMoment(list: made.journal, failures: 0)
        let state: UndoMenuState = aState(reading: list, root: root, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            if list.looks == 1 {
                return nil
            }
            return root
        })
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
        XCTAssertEqual(list.looks, 2)
    }

    /// A list that goes on failing is looked at twice and no more, greyed,
    /// and the next refresh point finds it.
    func testAListThatGoesOnFailingIsLookedAtTwiceAndNoMore() async throws {
        let made = try makeStep(action: "addSection", course: "TST1O", holds: "section", named: "goes-on-failing", places: UndoMemoryPlaces())
        let root: URL = made.root
        let list: UndoListThatFailsForAMoment = UndoListThatFailsForAMoment(list: made.journal, failures: 2)
        let state: UndoMenuState = aState(reading: list, root: root, resolveRoot: { _ in root })
        await state.refresh()
        XCTAssertEqual(list.looks, 2)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        await state.refresh()
        XCTAssertEqual(list.looks, 3)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Add Section"))
    }

    /// Nothing to undo is an answer: the list is looked at once. MUST FAIL
    /// with every greyed answer looked at twice.
    func testAListWithNothingToUndoIsLookedAtOnce() async throws {
        let made = try UndoContractReplay.scratch(under: scratch, named: "nothing-once")
        let root: URL = made.root
        let list: UndoListThatFailsForAMoment = UndoListThatFailsForAMoment(
            list: UndoJournal(folderURL: made.journalFolder), failures: 0
        )
        let state: UndoMenuState = aState(reading: list, root: root, resolveRoot: { _ in root })
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        XCTAssertEqual(list.looks, 1)
    }

    /// A course's contents or a zip that could not be read just now is told
    /// from one that is not as the step left it. MUST FAIL with the two
    /// answered alike.
    func testContentsThatCannotBeReadAreNotContentsThatChanged() {
        XCTAssertEqual(replaceAnswer(listing: .after, beforeZip: .available), .available)
        XCTAssertEqual(replaceAnswer(listing: .neither, beforeZip: .available), .notAvailable)
        XCTAssertEqual(replaceAnswer(listing: .after, beforeZip: .zipGone), .notAvailable)
        XCTAssertEqual(replaceAnswer(listing: .cannotTell, beforeZip: .available), .cannotTellNow)
        XCTAssertEqual(replaceAnswer(listing: .after, beforeZip: .cannotTellNow), .cannotTellNow)
    }

    /// The answer for an Undo with the other zip in place.
    func replaceAnswer(listing: UndoOpState, beforeZip: UndoHeldByAnswer) -> UndoReplaceContentsAnswer {
        return UndoReplaceContents.answer(
            direction: .backward, listing: listing, beforeZip: beforeZip, afterZip: .available,
            leftOutZip: nil, unsettled: false
        )
    }
}

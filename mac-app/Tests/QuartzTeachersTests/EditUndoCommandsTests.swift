import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// What the model's seams saw (#899 u7-14).
@MainActor
final class EditUndoSeen {

    // MARK: - Stored properties

    var moves: [UndoDirection] = []

    /// What happened, in order, around an Obsidian question (#899 u7-14c).
    var obsidianEvents: [String] = []

    /// The step each move was told it may act on (#899 u7-14c).
    var namedSteps: [UndoJudgedStep] = []

    var typing: [UndoDirection] = []

    var coursesShown: [String] = []

    var said: [String] = []

    var focus: EditUndoFocus = EditUndoFocus.nothing

    var outcome: UndoOutcome = UndoOutcome.undone(seq: 1)
}

/// A move the test answers, counted, off the main actor.
nonisolated final class EditUndoMoveAnswer: Sendable {

    // MARK: - Stored properties

    let answer: @Sendable (UndoDirection) async -> UndoOutcome

    // MARK: - Initializer

    init(answer: @escaping @Sendable (UndoDirection) async -> UndoOutcome) {
        self.answer = answer
    }
}

/// #899 u7-14: Edit ▸ Undo and Edit ▸ Redo for the one list, through the
/// model's seams: titles and greying follow u7-13's answer, choosing runs
/// the move once and shows the step's course, each outcome says its
/// existing sentence once, a sheet greys the list's items, a text field
/// keeps its own undo, and with the switch off nothing is drawn.
@MainActor
final class EditUndoCommandsTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    var maker: UndoMenuAnswerTests!

    // MARK: - Set up

    override func setUp() async throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("EditUndoCommandsTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        maker = UndoMenuAnswerTests()
        maker.scratch = scratch
        EditUndoMode.isLiveForATest = nil
    }

    override func tearDown() async throws {
        EditUndoMode.isLiveForATest = nil
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions: helpers

    /// A model over an Add Section step of TST1O, answered once with TST1O
    /// in front, its seams recorded in `seen`.
    func aModel(named name: String, seen: EditUndoSeen) async throws -> EditUndoCommandsModel {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: name, places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { seen.focus },
            move: { (direction: UndoDirection, named: UndoJudgedStep) async -> UndoOutcome in
                return await MainActor.run {
                    seen.moves.append(direction)
                    seen.namedSteps.append(named)
                    seen.obsidianEvents.append("move")
                    return seen.outcome
                }
            },
            typing: { (direction: UndoDirection) in
                seen.typing.append(direction)
            },
            showCourse: { (course: String, _: String?) in
                seen.coursesShown.append(course)
            },
            say: { (sentence: String) in
                seen.said.append(sentence)
            }
        )
        return model
    }

    // MARK: - Functions: tests

    /// The items' titles and greying are u7-13's answer.
    func testTheItemsAreTheListsAnswer() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "titles", seen: seen)
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo Add Section", isEnabled: true, route: .theList))
        XCTAssertEqual(model.item(.forward), EditUndoItem(title: "Redo", isEnabled: false, route: .greyed))
    }

    /// Choosing Undo runs the move once and shows the step's course once.
    /// MUST FAIL with the course not shown after the move.
    func testChoosingUndoMovesOnceAndShowsTheStepsCourse() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "choose", seen: seen)
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertEqual(seen.coursesShown, ["TST1O"])
        XCTAssertEqual(seen.said, [])
    }

    /// The step the menu named goes to the move as the one it may act on
    /// (#899 u7-14c, MEDIUM 4). MUST FAIL with the move told nothing.
    func testTheMoveIsToldTheStepTheItemNamed() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "named", seen: seen)
        await model.choose(.backward)
        XCTAssertEqual(seen.namedSteps, [UndoJudgedStep.numbered(1)])
    }

    /// A move that answers a step other than the one the item named shows
    /// no course: the course shown is the moved step's (#899 u7-14c,
    /// MEDIUM 4). MUST FAIL with the named step's course shown.
    func testAMoveOfAnotherStepShowsNoCourse() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        seen.outcome = UndoOutcome.undone(seq: 2)
        let model: EditUndoCommandsModel = try await aModel(named: "another", seen: seen)
        await model.choose(.backward)
        XCTAssertEqual(seen.coursesShown, [])
    }

    /// The model over `aModel`'s step whose Obsidian check asks to close
    /// Obsidian first, answered `yes` (#899 u7-14c, HIGH 2).
    func anObsidianModel(named name: String, seen: EditUndoSeen, yes: Bool) async throws -> EditUndoCommandsModel {
        let plain: EditUndoCommandsModel = try await aModel(named: name, seen: seen)
        let request: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: UndoObsidianHold.Question.undoNewCourse, from: "/scratch/courses/TST1O",
            after: UndoObsidianHold.FolderAfter.takenOut, openVaultPaths: ["/scratch/courses/TST1O"]
        )
        return EditUndoCommandsModel(
            menuState: plain.menuState,
            focus: plain.focus,
            move: plain.move,
            typing: plain.typing,
            showCourse: plain.showCourse,
            say: plain.say,
            obsidianCheck: { (_: UndoDirection) async -> UndoObsidianHold.Answer in
                seen.obsidianEvents.append("check")
                return UndoObsidianHold.Answer.closeObsidianFirst(request)
            },
            askToCloseObsidian: { (_: UndoObsidianHold.Request, direction: UndoDirection) async -> Bool in
                seen.obsidianEvents.append(direction == .backward ? "ask undo" : "ask redo")
                return yes
            },
            closingObsidian: { (_: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome in
                seen.obsidianEvents.append("quit")
                let outcome: UndoOutcome = await act()
                seen.obsidianEvents.append("reopen")
                return outcome
            }
        )
    }

    /// Obsidian holding the course: the question comes before the move, and
    /// Cancel moves nothing (#899 u7-14c, HIGH 2). MUST FAIL with the move
    /// run unasked.
    func testObsidianIsAskedFirstAndCancelMovesNothing() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-cancel", seen: seen, yes: false)
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo"])
        XCTAssertEqual(seen.moves, [])
        XCTAssertEqual(seen.coursesShown, [])
    }

    /// The button that closes Obsidian: Obsidian is quit, the step moves,
    /// and the vaults open again, in that order (#899 u7-14c, HIGH 2).
    /// MUST FAIL with the move run outside the closing.
    func testObsidianClosedAroundTheMoveOnYes() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-yes", seen: seen, yes: true)
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo", "quit", "move", "reopen"])
        XCTAssertEqual(seen.coursesShown, ["TST1O"])
    }

    /// A deploy set for later that starts only at the next login is said
    /// once, in the contract's words, however many there are.
    func testStartsAtTheNextLoginIsSaidOnce() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        seen.outcome = UndoOutcome.undone(seq: 1, startsAtTheNextLogin: ["netlify:one", "netlify:two"])
        let model: EditUndoCommandsModel = try await aModel(named: "login", seen: seen)
        await model.choose(.backward)
        XCTAssertEqual(seen.said, [AssistWording.undoScheduleStartsAtTheNextLogin])
        XCTAssertEqual(seen.coursesShown, ["TST1O"])
    }

    /// A refused Undo, "not available" and "another change is under way"
    /// show no course, and say nothing the contract has no words for yet
    /// (parked); never twice. MUST FAIL with a refusal said twice.
    func testOutcomesWithNoWordsYetSayNothingAndShowNoCourse() async throws {
        let outcomes: [UndoOutcome] = [
            UndoOutcome.refused(UndoRefusal.changedSince(firstPath: "courses/TST1O/notes.md", others: 0), clearedTheList: true),
            UndoOutcome.notAvailable,
            UndoOutcome.anotherChangeIsUnderWay,
            UndoOutcome.listUnavailable
        ]
        for outcome in outcomes {
            let seen: EditUndoSeen = EditUndoSeen()
            seen.outcome = outcome
            let model: EditUndoCommandsModel = try await aModel(named: "refused-" + UUID().uuidString, seen: seen)
            await model.choose(.backward)
            XCTAssertEqual(seen.moves, [.backward], String(describing: outcome))
            XCTAssertEqual(seen.coursesShown, [], String(describing: outcome))
            XCTAssertEqual(seen.said, [], String(describing: outcome))
        }
    }

    /// A sheet or an alert open: the list's items are greyed and plain, and
    /// choosing one moves nothing (2026-11-19 ruling 1). MUST FAIL with the
    /// item enabled while a sheet is open.
    func testASheetOpenGreysTheListsItems() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "sheet", seen: seen)
        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: true, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo", isEnabled: false, route: .greyed))
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [])
    }

    /// A sheet open on a window that is not the key window is seen, so the
    /// list's items are greyed (#899 u7-14c, MEDIUM 3). MUST FAIL with only
    /// the key window looked at.
    func testASheetOnAnotherWindowIsSeen() async throws {
        let window: NSWindow = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 240, height: 160), styleMask: [.titled], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        let sheet: NSWindow = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 120, height: 80), styleMask: [.titled], backing: .buffered, defer: false)
        sheet.isReleasedWhenClosed = false
        window.beginSheet(sheet, completionHandler: nil)
        XCTAssertNotNil(window.attachedSheet)
        let seen: Bool = EditUndoFocus.sheetOrAlertIsOpen(keyWindow: nil, modalWindow: nil, everyWindow: [window])
        window.endSheet(sheet)
        window.close()
        XCTAssertTrue(seen)
        let noSheet: Bool = EditUndoFocus.sheetOrAlertIsOpen(keyWindow: nil, modalWindow: nil, everyWindow: [window])
        XCTAssertFalse(noSheet)
    }

    /// A text field with focus keeps its own undo, in a sheet or the main
    /// window: the item is the field's, and choosing it undoes typing, never
    /// the step. MUST FAIL with ⌘Z in a text field undoing the step.
    func testATextFieldKeepsItsOwnUndo() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "typing", seen: seen)
        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: true, textFieldHasFocus: true, typingUndoTitle: "Undo Typing", typingRedoTitle: nil)
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo Typing", isEnabled: true, route: .typing))
        XCTAssertEqual(model.item(.forward), EditUndoItem(title: "Redo", isEnabled: false, route: .greyed))
        await model.choose(.backward)
        XCTAssertEqual(seen.typing, [.backward])
        XCTAssertEqual(seen.moves, [])

        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: true, typingUndoTitle: nil, typingRedoTitle: nil)
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo", isEnabled: false, route: .greyed))
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [], "a field with nothing to undo never reaches the step")
    }

    /// ⌘Z and ⇧⌘Z, the standard keys. MUST FAIL with Redo bound to ⌘Y.
    func testTheKeysAreTheStandardOnes() {
        XCTAssertEqual(EditUndoCommandsModel.shortcut(.backward), KeyboardShortcut("z", modifiers: [.command]))
        XCTAssertEqual(EditUndoCommandsModel.shortcut(.forward), KeyboardShortcut("z", modifiers: [.command, .shift]))
    }

    /// With the switch off, the app makes no model, so the Edit menu draws
    /// no item of its own and is the system's, exactly as today. MUST FAIL
    /// with the items present in shadow.
    func testWithTheSwitchOffTheEditMenuIsAsToday() {
        XCTAssertFalse(UndoSwitch.undoJournalIsLive)
        XCTAssertFalse(EditUndoMode.isLive)
        XCTAssertNil(EditUndoCommandsModel.forTheApp())
        EditUndoMode.isLiveForATest = true
        XCTAssertNotNil(EditUndoCommandsModel.forTheApp())
    }
}

import CryptoKit
import XCTest
@testable import QuartzTeachers

/// #899 u7-16 (ruling 15 as replaced, 2026-11-13; the one "redo that"
/// phrasing, 2026-11-14): in the built-in assistant's window "undo that" is
/// Edit ▸ Undo and "redo that" is Edit ▸ Redo, on the window's working
/// folder's list (Round 24): the newest step, whoever made it, with the
/// menu's greying and the menu's outcomes. "Redo that", and "put it back"
/// said straight after an Undo, are matched by the window before the model
/// sees the message. Nothing the model is shown changes.
@MainActor
final class AssistUndoIsEditUndoTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    var maker: UndoMenuAnswerTests!

    // MARK: - Set up

    override func setUp() async throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("AssistUndoIsEditUndoTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        maker = UndoMenuAnswerTests()
        maker.scratch = scratch
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions: helpers

    /// A menu over one Add Section step of TST1O that the MENU made
    /// (`madeBy: "menu"`), its seams recorded in `seen`; `reachable` false
    /// makes the step's folder unreachable, so the items are greyed
    /// (ruling 10). The step is on that folder's list only: any other folder
    /// has no list, so reading the wrong folder finds nothing to undo.
    /// Answers the model and the folder's path as the window names it.
    func aMenu(named name: String, seen: EditUndoSeen, reachable: Bool = true) async throws -> (model: EditUndoCommandsModel, folderPath: String) {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: name, places: places)
        let root: URL = made.root
        let folderPath: String = UndoMenuFront.canonicalFolderPath(of: root) ?? root.path
        let journal: UndoJournal = made.journal
        let state: UndoMenuState = UndoMenuState(
            listOfFolder: { (askedFolderPath: String?) -> UndoJournal? in
                if askedFolderPath == folderPath {
                    return journal
                }
                return nil
            },
            frontWindow: { UndoMenuFront(workingFolderPath: seen.frontPath ?? folderPath, courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { (_: UndoWorkingFolder) -> URL? in
                if reachable {
                    return root
                }
                return nil
            }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { seen.focus },
            move: { (direction: UndoDirection, named: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return await MainActor.run {
                    seen.moves.append(direction)
                    seen.namedSteps.append(named)
                    return seen.outcome
                }
            },
            typing: { (direction: UndoDirection) in
                seen.typing.append(direction)
            },
            showCourse: { (course: String?, folderPath: String?, _: WorkspaceModel?) in
                seen.coursesShown.append(course ?? "(none)")
                seen.foldersShown.append(folderPath ?? "(none)")
            },
            say: { (sentence: String) in
                seen.said.append(sentence)
            },
            sayTitled: { (title: String, message: String) in
                seen.saidTitled.append(title + " | " + message)
            }
        )
        return (model, folderPath)
    }

    /// A runner of the built-in assistant whose window's Edit ▸ Undo and
    /// Redo are `model`'s, on `folderPath`.
    func aRunner(over model: EditUndoCommandsModel, folderPath: String) throws -> AssistToolRunner {
        let made = try AssistFixture.makeRunner()
        made.runner.editUndoFromThisWindow = { (direction: UndoDirection) async -> EditUndoForTheWindow in
            return await model.chooseFromTheAssistantWindow(direction, folderPath: folderPath, courseCode: "TST1O")
        }
        return made.runner
    }

    /// A window's agent over a runner whose Edit ▸ Undo and Redo answer
    /// `answer` and are recorded in `directions`. Its model is unreachable:
    /// a message that reaches it is appended to `messages` first.
    func anAgent(directions: DirectionsSeen, answer: EditUndoForTheWindow = EditUndoForTheWindow.moved(title: "Undo Add Section")) throws -> AssistAgent {
        let made = try AssistFixture.makeRunner()
        made.runner.editUndoFromThisWindow = { (direction: UndoDirection) async -> EditUndoForTheWindow in
            directions.seen.append(direction)
            if case .moved = answer {
                if direction == .forward {
                    return EditUndoForTheWindow.moved(title: "Redo Add Section")
                }
            }
            return answer
        }
        return AssistAgent(
            courseCode: "ICS3U",
            sectionNumber: 1,
            client: AssistModelClient(baseURL: URL(string: "http://127.0.0.1:1")!),
            tools: made.runner,
            planMode: AssistPlanMode(tier: .small, settings: AppSettings(store: TestDefaults.makeStore()))
        )
    }

    /// How many messages ask the model as the teacher.
    func userMessages(in agent: AssistAgent) -> Int {
        var count: Int = 0
        for message in agent.messages where message.role == "user" {
            count += 1
        }
        return count
    }

    // MARK: - Functions: the tool is Edit ▸ Undo

    /// The tool undoes the step the MENU made when it is the newest: no
    /// change of this conversation's, and still moved, and the window's
    /// line is the menu's item. MUST FAIL with the tool reading only this
    /// conversation's changes.
    func testTheToolUndoesAStepTheMenuMade() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let menu = try await aMenu(named: "menu-step", seen: seen)
        let runner: AssistToolRunner = try aRunner(over: menu.model, folderPath: menu.folderPath)
        let outcome: AssistToolOutcome = await runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertEqual(seen.namedSteps, [UndoJudgedStep.numbered(1)])
        XCTAssertEqual(outcome.summary, "Done: Undo Add Section. To put it back, say “redo that” or choose Edit > Redo.")
        XCTAssertEqual(seen.coursesShown, ["TST1O"], "the course is shown as after the menu's Undo")
    }

    /// The window's own text field has focus while the teacher types "undo
    /// that": the list's step still moves, never the typing. MUST FAIL with
    /// the menu's focus rule read for the window.
    func testTheWindowsTextFieldDoesNotTakeTheUndo() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: true, typingUndoTitle: "Undo Typing", typingRedoTitle: nil)
        let menu = try await aMenu(named: "focus", seen: seen)
        let answer: EditUndoForTheWindow = await menu.model.chooseFromTheAssistantWindow(.backward, folderPath: menu.folderPath, courseCode: "TST1O")
        XCTAssertEqual(answer, EditUndoForTheWindow.moved(title: "Undo Add Section"))
        XCTAssertEqual(seen.typing, [])
        XCTAssertEqual(seen.moves, [.backward])
    }

    /// A sheet or alert is open in a folder window: "undo that" is greyed,
    /// as Edit > Undo is (the ruling of 2026-11-19, number 1; sweep 33,
    /// LOW 2). MUST FAIL with the sheet left unread on this path.
    func testASheetOpenGreysTheWindowsUndo() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: true, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        let menu = try await aMenu(named: "sheet-open", seen: seen)
        let answer: EditUndoForTheWindow = await menu.model.chooseFromTheAssistantWindow(.backward, folderPath: menu.folderPath, courseCode: "TST1O")
        XCTAssertEqual(answer, EditUndoForTheWindow.greyed)
        XCTAssertEqual(seen.moves, [])
        let outcome: AssistToolOutcome = AssistToolRunner.outcome(ofTheWindows: answer, direction: .forward)
        XCTAssertEqual(outcome.summary, "There is nothing to redo in this working folder right now.")
    }

    /// The window's folder's list, not the front window's: another folder in
    /// front still undoes the window's folder's step. MUST FAIL with the
    /// front window's folder read.
    func testTheWindowsFolderIsTheOneUndone() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let menu = try await aMenu(named: "window-folder", seen: seen)
        seen.frontPath = "/Volumes/Elsewhere/Another Folder"
        let answer: EditUndoForTheWindow = await menu.model.chooseFromTheAssistantWindow(.backward, folderPath: menu.folderPath, courseCode: "TST1O")
        XCTAssertEqual(answer, EditUndoForTheWindow.moved(title: "Undo Add Section"))
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertEqual(seen.foldersShown, [menu.folderPath])
    }

    /// An unreachable folder greys the menu's Undo, and the tool does what
    /// the greyed item does: nothing moves, nothing is said by the menu.
    /// MUST FAIL with the move run though greyed.
    func testAGreyedUndoMovesNothingAsTheMenusDoes() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let menu = try await aMenu(named: "greyed", seen: seen, reachable: false)
        XCTAssertFalse(menu.model.item(.backward).isEnabled, "the menu's Undo is greyed")
        let runner: AssistToolRunner = try aRunner(over: menu.model, folderPath: menu.folderPath)
        let outcome: AssistToolOutcome = await runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(seen.moves, [])
        XCTAssertEqual(seen.saidTitled, [])
        XCTAssertEqual(outcome.summary, "There is nothing to undo in this working folder right now. Anything older is in Plantoir's Backups list.")
    }

    /// A refusal says in the window the very words the menu says in its
    /// alert, and no alert is shown as well. MUST FAIL with the alert shown
    /// as well, or other words.
    func testARefusalSaysTheMenusWordsInTheWindow() async throws {
        let refusal: UndoOutcome = UndoOutcome.anotherChangeIsUnderWay
        let menuSeen: EditUndoSeen = EditUndoSeen()
        menuSeen.outcome = refusal
        let fromTheMenu = try await aMenu(named: "refused-menu", seen: menuSeen)
        await fromTheMenu.model.choose(.backward)
        XCTAssertEqual(menuSeen.saidTitled.count, 1)
        let windowSeen: EditUndoSeen = EditUndoSeen()
        windowSeen.outcome = refusal
        let fromTheWindow = try await aMenu(named: "refused-window", seen: windowSeen)
        let runner: AssistToolRunner = try aRunner(over: fromTheWindow.model, folderPath: fromTheWindow.folderPath)
        let outcome: AssistToolOutcome = await runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(windowSeen.saidTitled, [], "no alert over the window's own line")
        XCTAssertEqual(outcome.summary, menuSeen.saidTitled[0].replacingOccurrences(of: " | ", with: " "))
    }

    /// Edit ▸ Redo greyed (nothing undone yet) moves nothing from the
    /// window either, and the window says there is nothing to redo. MUST FAIL
    /// with the redo run though greyed, or with "redo that" ending in silence
    /// (must-fail row 9 of 899-mac-a-mustfail.json).
    func testAGreyedRedoMovesNothing() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let menu = try await aMenu(named: "redo-greyed", seen: seen)
        XCTAssertFalse(menu.model.item(.forward).isEnabled)
        let answer: EditUndoForTheWindow = await menu.model.chooseFromTheAssistantWindow(.forward, folderPath: menu.folderPath, courseCode: "TST1O")
        XCTAssertEqual(answer, EditUndoForTheWindow.greyed)
        XCTAssertEqual(seen.moves, [])
        let reply: AssistToolOutcome = AssistToolRunner.outcome(ofTheWindows: answer, direction: .forward)
        XCTAssertEqual(reply.summary, AssistWording.nothingToRedoInThisWorkingFolder)
    }

    // MARK: - Functions: "redo that" and "put it back"

    /// "Redo that" is Edit ▸ Redo, and the model is never asked. MUST FAIL
    /// with the message sent to the model.
    func testRedoThatRedoesWithoutTheModel() async throws {
        let directions: DirectionsSeen = DirectionsSeen()
        let agent: AssistAgent = try anAgent(directions: directions)
        await agent.say("Redo that.")
        XCTAssertEqual(directions.seen, [.forward])
        XCTAssertEqual(userMessages(in: agent), 0, "the model was asked")
        XCTAssertEqual(agent.entries.last?.text, "Done: Redo Add Section. To take it back again, say “undo that” or choose Edit > Undo.")
    }

    /// "Put it back" straight after an Undo is Edit ▸ Redo. MUST FAIL with
    /// "put it back" always sent to the model.
    func testPutItBackStraightAfterAnUndoRedoes() async throws {
        let directions: DirectionsSeen = DirectionsSeen()
        let agent: AssistAgent = try anAgent(directions: directions)
        await agent.say("Undo that")
        await agent.say("Put it back")
        XCTAssertEqual(directions.seen, [.backward, .forward])
        XCTAssertEqual(userMessages(in: agent), 0, "the model was asked")
    }

    /// "Put it back" after an Undo that moved nothing (greyed, or a
    /// refusal) goes to the model (the review of u7-16, LOW 1). MUST FAIL
    /// with every Undo turn counting, moved or not.
    func testPutItBackAfterAnUndoThatMovedNothingGoesToTheModel() async throws {
        let greyed: DirectionsSeen = DirectionsSeen()
        let agent: AssistAgent = try anAgent(directions: greyed, answer: EditUndoForTheWindow.greyed)
        await agent.say("Undo that")
        await agent.say("Put it back")
        XCTAssertEqual(greyed.seen, [.backward])
        XCTAssertEqual(userMessages(in: agent), 1)

        let refused: DirectionsSeen = DirectionsSeen()
        let words: EditUndoMessage = EditUndoMessage(title: "", message: "Not now.")
        let refusing: AssistAgent = try anAgent(directions: refused, answer: EditUndoForTheWindow.refused(words))
        await refusing.say("Undo that")
        await refusing.say("Put it back")
        XCTAssertEqual(refused.seen, [.backward])
        XCTAssertEqual(userMessages(in: refusing), 1)
    }

    /// "Put it back" at any other time goes to the model: as the first
    /// turn, after a Redo, and inside a longer sentence after an Undo. MUST
    /// FAIL with "put it back" redoing whenever it is said.
    func testPutItBackAtAnyOtherTimeGoesToTheModel() async throws {
        let directions: DirectionsSeen = DirectionsSeen()
        let agent: AssistAgent = try anAgent(directions: directions)
        await agent.say("Put it back")
        XCTAssertEqual(directions.seen, [])
        XCTAssertEqual(userMessages(in: agent), 1)

        await agent.say("Undo that")
        await agent.say("Redo that")
        await agent.say("Put it back")
        XCTAssertEqual(directions.seen, [.backward, .forward])
        XCTAssertEqual(userMessages(in: agent), 2)

        await agent.say("Undo that")
        await agent.say("Please put it back in Unit 2")
        XCTAssertEqual(directions.seen, [.backward, .forward, .backward])
        XCTAssertEqual(userMessages(in: agent), 3)
    }

    /// The matcher on its own, against the contract's one key.
    func testThePhrasingsAreTheContracts() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
        let url: URL = repository.appendingPathComponent("contracts").appendingPathComponent("assist-cases.json")
        let data: Data = try Data(contentsOf: url)
        let root: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let block: [String: Any] = try XCTUnwrap(root["redoThat"] as? [String: Any])
        XCTAssertEqual(block["phrasings"] as? [String], AssistCardCommand.redoThatPhrasings)
        XCTAssertEqual(block["straightAfterAnUndo"] as? [String], AssistCardCommand.redoStraightAfterAnUndoPhrasings)
        XCTAssertTrue(AssistCardCommand.isARedo("  Redo that!  ", straightAfterAnUndo: false))
        XCTAssertTrue(AssistCardCommand.isARedo("put it back.", straightAfterAnUndo: true))
        XCTAssertFalse(AssistCardCommand.isARedo("put it back", straightAfterAnUndo: false))
        XCTAssertFalse(AssistCardCommand.isARedo("redo that page", straightAfterAnUndo: true))
    }

    /// The redo is matched in code, and the trail says so.
    func testTheTrailSaysTheRedoWasMatchedInCode() async throws {
        let folderURL: URL = scratch.appendingPathComponent("trail", isDirectory: true)
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folderURL)
        defer {
            ActivityTrail.store = previousStore
        }
        let directions: DirectionsSeen = DirectionsSeen()
        let agent: AssistAgent = try anAgent(directions: directions)
        await agent.say("redo that")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(trail.contains("matched in code, not sent to the model — Edit ▸ Redo"), trail)
    }

    // MARK: - Functions: what the model is shown

    /// The tools, their descriptions and schemas, and the prompt are
    /// byte-for-byte what they were before this piece (the hash of `dev` at
    /// 4da5088cc). MUST FAIL with any model-facing byte changed.
    func testTheModelFacingBytesAreUnchanged() throws {
        let made = try AssistFixture.makeRunner()
        var bytes: String = AssistAgent.systemPrompt(course: "ICS3U", section: 1)
        for definition in made.runner.definitions {
            bytes += "\n" + definition.name + "\n" + definition.description
            var keys: [String] = []
            for key in definition.parameters.keys {
                keys.append(key)
            }
            keys.sort()
            for key in keys {
                bytes += "\n" + key + "=" + String(describing: definition.parameters[key])
            }
            bytes += "\n" + definition.required.joined(separator: ",")
        }
        let digest: SHA256.Digest = SHA256.hash(data: Data(bytes.utf8))
        var hex: String = ""
        for byte in digest {
            hex += String(format: "%02x", byte)
        }
        XCTAssertEqual(hex, "a3abd60e8b2ee068f85b5fb934d4b78e3366a87591c3b6d9cd76fb4ad1c2dea6")
    }
}

/// The directions a fake Edit ▸ Undo was asked for.
@MainActor
final class DirectionsSeen {

    // MARK: - Stored properties

    var seen: [UndoDirection] = []
}

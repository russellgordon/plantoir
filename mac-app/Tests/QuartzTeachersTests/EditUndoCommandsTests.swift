import AppKit
import SwiftUI
import WebKit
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

    var foldersShown: [String] = []

    var said: [String] = []

    /// Alerts said with their own title, as "title | message" (#899 u7-25).
    var saidTitled: [String] = []

    /// Whether Obsidian is still running after the quit (#899 u7-25).
    var obsidianStaysOpen: Bool = false

    /// The front window's folder, changed by a test while a move runs
    /// (#899 u7-25).
    var frontPath: String? = nil

    var focus: EditUndoFocus = EditUndoFocus.nothing

    var outcome: UndoOutcome = UndoOutcome.undone(seq: 1)

    /// The Obsidian check's answers, one per check in order; the last
    /// stays once the others are used (#899 u7-19d).
    var obsidianAnswers: [UndoObsidianHold.Answer] = []

    /// The model, for a seam that presses the item again (#899 u7-19d).
    weak var model: EditUndoCommandsModel?

    /// Whether the question presses Undo again while it is up, once.
    var pressAgainWhileAsking: Bool = false

    // MARK: - Functions

    /// The check's next answer, recorded.
    func nextObsidianAnswer() -> UndoObsidianHold.Answer {
        obsidianEvents.append("check")
        if obsidianAnswers.count > 1 {
            return obsidianAnswers.removeFirst()
        }
        return obsidianAnswers.first ?? UndoObsidianHold.Answer.noQuestion
    }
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
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions: helpers

    /// A model over an Add Section step of TST1O, answered once with TST1O
    /// in front, its seams recorded in `seen`.
    func aModel(named name: String, seen: EditUndoSeen, course: String = "TST1O") async throws -> EditUndoCommandsModel {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: course, holds: "section", named: name, places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: course) },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { seen.focus },
            move: { (direction: UndoDirection, named: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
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

    /// The result is shown in the folder the menu was judged from, the
    /// front window's, for every moved step (#899 M4, Round 26). MUST FAIL
    /// with no folder handed on.
    func testTheResultIsShownInTheFrontFolder() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "front", seen: seen)
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertNotNil(model.menuState.judgedFolderPath)
        XCTAssertEqual(seen.foldersShown, [model.menuState.judgedFolderPath ?? "(no folder judged)"])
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
    func anObsidianModel(
        named name: String, seen: EditUndoSeen, yes: Bool, answers: [UndoObsidianHold.Answer]? = nil
    ) async throws -> EditUndoCommandsModel {
        let plain: EditUndoCommandsModel = try await aModel(named: name, seen: seen)
        let request: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: UndoObsidianHold.Question.undoNewCourse, from: "/scratch/courses/TST1O",
            after: UndoObsidianHold.FolderAfter.takenOut, openVaultPaths: ["/scratch/courses/TST1O"]
        )
        seen.obsidianAnswers = answers ?? [UndoObsidianHold.Answer.closeObsidianFirst(request)]
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: plain.menuState,
            focus: plain.focus,
            move: plain.move,
            typing: plain.typing,
            showCourse: plain.showCourse,
            say: plain.say,
            obsidianCheck: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoObsidianHold.Answer in
                return seen.nextObsidianAnswer()
            },
            askToCloseObsidian: { (_: UndoObsidianHold.Request, direction: UndoDirection) async -> Bool in
                seen.obsidianEvents.append(direction == .backward ? "ask undo" : "ask redo")
                if seen.pressAgainWhileAsking {
                    seen.pressAgainWhileAsking = false
                    await seen.model?.choose(.backward)
                }
                return yes
            },
            closingObsidian: { (_: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome? in
                seen.obsidianEvents.append("quit")
                if seen.obsidianStaysOpen {
                    return nil
                }
                let outcome: UndoOutcome = await act()
                seen.obsidianEvents.append("reopen")
                return outcome
            },
            sayTitled: { (title: String, message: String) in
                seen.saidTitled.append(title + " | " + message)
            }
        )
        seen.model = model
        return model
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

    /// Cancel at the Obsidian question, asked from the assistant's window's
    /// "undo that": nothing moves, the menu says nothing, and the window is
    /// told Cancel was chosen, in Round 37 number 3's words. MUST FAIL with
    /// Cancel answered as a move that moved nothing.
    func testCancelAtTheObsidianQuestionIsSaidInTheWindowOnly() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-cancel-window", seen: seen, yes: false)
        let journal: UndoJournal = try XCTUnwrap(model.menuState.judgedJournal)
        let answer: EditUndoForTheWindow = await model.moveTheJudgedStep(
            .backward, judged: model.menuState.judged.undo, journal: journal,
            judgedFolderPath: model.menuState.judgedFolderPath, title: "Undo Rename Course", chosenIn: nil
        )
        XCTAssertEqual(answer, EditUndoForTheWindow.cancelled(title: "Undo Rename Course"))
        XCTAssertEqual(seen.moves, [])
        XCTAssertEqual(seen.saidTitled, [])
        XCTAssertEqual(seen.said, [])
        let undoReply: AssistToolOutcome = AssistToolRunner.outcome(ofTheWindows: answer, direction: .backward)
        XCTAssertEqual(undoReply.summary, "Plantoir did not undo Rename Course, because you chose Cancel.")
        let redoReply: AssistToolOutcome = AssistToolRunner.outcome(
            ofTheWindows: EditUndoForTheWindow.cancelled(title: "Redo Rename Course"), direction: .forward
        )
        XCTAssertEqual(redoReply.summary, "Plantoir did not redo Rename Course, because you chose Cancel.")
    }

    /// Edit > Undo itself stays silent after Cancel (Round 37 number 3).
    /// MUST FAIL with the menu saying the window's sentence.
    func testCancelAtTheObsidianQuestionFromTheMenuSaysNothing() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-cancel-menu", seen: seen, yes: false)
        await model.choose(.backward)
        XCTAssertEqual(seen.saidTitled, [])
        XCTAssertEqual(seen.said, [])
    }

    /// The button that closes Obsidian: Obsidian is quit, the step moves,
    /// and the vaults open again, in that order (#899 u7-14c, HIGH 2).
    /// MUST FAIL with the move run outside the closing.
    func testObsidianClosedAroundTheMoveOnYes() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-yes", seen: seen, yes: true)
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo", "check", "quit", "move", "reopen"])
        XCTAssertEqual(seen.coursesShown, ["TST1O"])
    }

    /// The check finds a step other than the one the item named newest now
    /// (another program's change landed): nothing is asked, Obsidian is not
    /// quit, nothing moves (#899 u7-19d, the review of u7-14c, MEDIUM 1).
    /// MUST FAIL with the choice going on past that answer.
    func testAnotherStepNewestAsksNothingAndMovesNothing() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await anObsidianModel(
            named: "obsidian-another", seen: seen, yes: true,
            answers: [UndoObsidianHold.Answer.notTheNamedStep]
        )
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check"])
        XCTAssertEqual(seen.moves, [])
        XCTAssertEqual(seen.coursesShown, [])
    }

    /// Yes to the question, but another step became newest while it was
    /// open: judged once more, Obsidian is not quit and nothing moves
    /// (#899 u7-19d). MUST FAIL with no judging after yes.
    func testAfterYesAnotherStepNewestDoesNotQuitObsidian() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let request: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: UndoObsidianHold.Question.undoNewCourse, from: "/scratch/courses/TST1O",
            after: UndoObsidianHold.FolderAfter.takenOut, openVaultPaths: ["/scratch/courses/TST1O"]
        )
        let model: EditUndoCommandsModel = try await anObsidianModel(
            named: "obsidian-after-yes", seen: seen, yes: true,
            answers: [UndoObsidianHold.Answer.closeObsidianFirst(request), UndoObsidianHold.Answer.notTheNamedStep]
        )
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo", "check"])
        XCTAssertEqual(seen.moves, [])
    }

    /// The hold's real check is about the step the item named: a list whose
    /// newest step is another answers `notTheNamedStep`, and the named step
    /// itself is judged as before (#899 u7-19d). MUST FAIL with the named
    /// step not compared.
    func testTheHoldJudgesOnlyTheNamedStep() async throws {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: "hold-named", places: places)
        let another: UndoObsidianHold.Answer = await EditUndoCommandsModel.obsidianAnswer(
            .backward, in: made.journal, openVaultPaths: ["/elsewhere"], named: UndoJudgedStep.numbered(2)
        )
        XCTAssertEqual(another, UndoObsidianHold.Answer.notTheNamedStep)
        let itself: UndoObsidianHold.Answer = await EditUndoCommandsModel.obsidianAnswer(
            .backward, in: made.journal, openVaultPaths: ["/elsewhere"], named: UndoJudgedStep.numbered(1)
        )
        XCTAssertEqual(itself, UndoObsidianHold.Answer.noQuestion)
    }

    /// A second Undo pressed while the first's question is up does nothing:
    /// one question, one check (#899 u7-19d, the review of u7-14c, LOW 2).
    /// MUST FAIL with no guard on a choice under way.
    func testASecondPressWhileTheFirstRunsDoesNothing() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        seen.pressAgainWhileAsking = true
        let model: EditUndoCommandsModel = try await anObsidianModel(named: "obsidian-twice", seen: seen, yes: false)
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo"])
        XCTAssertEqual(seen.moves, [])
        XCTAssertFalse(model.choosing, "the guard was left set")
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

    /// "Not available" and the refusals with no ruled words show no course
    /// and say nothing (ruling 10; the rest parked, #899 u7-25). MUST FAIL
    /// with a refusal said twice.
    func testOutcomesWithNoWordsYetSayNothingAndShowNoCourse() async throws {
        let outcomes: [UndoOutcome] = [
            UndoOutcome.refused(UndoRefusal.fileIsInUse(path: "courses/TST1O/notes.md"), clearedTheList: false),
            UndoOutcome.refused(UndoRefusal.couldNotWrite(path: "courses/TST1O/notes.md"), clearedTheList: false),
            UndoOutcome.notAvailable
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

    // MARK: - Functions: what Edit > Undo says when it does not go ahead (#899 u7-25)

    /// Runs one Undo of `aModel` answering `outcome`, and answers what was
    /// said and the trail's text.
    func sayingAndTrail(for outcome: UndoOutcome, course: String = "TST1O") async throws -> (said: [String], trail: String) {
        let trailFolder: URL = scratch.appendingPathComponent("trail-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        defer {
            ActivityTrail.store = previousStore
        }
        let seen: EditUndoSeen = EditUndoSeen()
        seen.outcome = outcome
        let model: EditUndoCommandsModel = try await aModel(named: "said-" + UUID().uuidString, seen: seen, course: course)
        await model.choose(.backward)
        XCTAssertEqual(seen.coursesShown, [], String(describing: outcome))
        XCTAssertEqual(seen.said, [], String(describing: outcome))
        return (seen.saidTitled, ActivityTrail.store.activityText(includingPrompts: false))
    }

    /// The trail's lines of one event.
    func lines(_ trail: String, containing text: String) -> [String] {
        var result: [String] = []
        for line in trail.components(separatedBy: "\n") where line.contains(text) {
            result.append(line)
        }
        return result
    }

    /// #1083 Piece 1: a move that left files where they were (a rollover's
    /// marker, a deploy whose moment has gone by) says how many on its
    /// 'undid or redid a change' line; a move that left none says nothing
    /// of it. MUST FAIL with the count left off.
    func testAMoveThatLeftFilesApartSaysHowManyOnItsLine() async throws {
        let cases: [(leftApart: [String], ending: String)] = [
            (leftApart: ["courses/TST1O/a.md", "courses/TST1O/b.md"], ending: "from the Edit menu; 2 files left as they were"),
            (leftApart: ["courses/TST1O/a.md"], ending: "from the Edit menu; 1 file left as it was"),
            (leftApart: [], ending: "from the Edit menu")
        ]
        for item in cases {
            let trailFolder: URL = scratch.appendingPathComponent("trail-" + UUID().uuidString, isDirectory: true)
            try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
            let previousStore: ProblemReportStore = ActivityTrail.store
            ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
            defer {
                ActivityTrail.store = previousStore
            }
            let seen: EditUndoSeen = EditUndoSeen()
            seen.outcome = UndoOutcome.undone(seq: 1, leftApart: item.leftApart)
            let model: EditUndoCommandsModel = try await aModel(named: "apart-" + UUID().uuidString, seen: seen)
            await model.choose(.backward)
            let moved: [String] = lines(ActivityTrail.store.activityText(includingPrompts: false), containing: "from the Edit menu")
            XCTAssertEqual(moved.count, 1, moved.description)
            XCTAssertTrue(moved.first?.hasSuffix(item.ending) == true, moved.description)
        }
    }

    /// (1) Round 21 number 1: refused for a page changed since, the list
    /// cleared: the sentence, then the second paragraph, once; one trail
    /// line with the reason. MUST FAIL with nothing said.
    func testChangedSinceSaysRoundTwentyOneNumberOne() async throws {
        let result = try await sayingAndTrail(for: UndoOutcome.refused(
            UndoRefusal.changedSince(firstPath: "courses/TST1O/Section 1/Classes/Lesson 3.md", others: 0), clearedTheList: true
        ))
        XCTAssertEqual(result.said, [
            "Plantoir did not undo Add Section, because “Lesson 3” has been changed since then. | Nothing was changed."
            + "\n\nEarlier changes can no longer be undone. To get an earlier version back, restore the course from a backup."
        ])
        let refused: [String] = lines(result.trail, containing: "was refused")
        XCTAssertEqual(refused.count, 1, result.trail)
        XCTAssertTrue(refused.first?.contains("TST1O") ?? false, result.trail)
        XCTAssertTrue(refused.first?.hasSuffix(
            "Undo Add Section from the Edit menu was refused: courses/TST1O/Section 1/Classes/Lesson 3.md changed since; the list was cleared."
        ) ?? false, result.trail)
    }

    /// (1) A Redo refused for a change since keeps the list: no second
    /// paragraph (ruling 20), "redo" in the sentence. MUST FAIL with the
    /// second paragraph said.
    func testARedoRefusedForAChangeSinceSaysNoSecondParagraph() {
        let judged: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer(
            isEnabled: true, title: "Redo Publish Pages", course: "ICS3U", hasWorkingFolder: true,
            workingFolderID: "id", workingFolderPath: "/scratch", seq: 4, courseAfterTheMove: "ICS3U"
        )
        let outcome: UndoOutcome = UndoOutcome.refused(
            UndoRefusal.changedSince(firstPath: "courses/ICS3U/Lesson 3.md", others: 2), clearedTheList: false
        )
        XCTAssertEqual(
            EditUndoWording.whatToSay(outcome, .forward, judged: judged)?.sentence,
            "Plantoir did not redo Publish Pages, because “Lesson 3” has been changed since then. Nothing was changed."
        )
        XCTAssertEqual(
            EditUndoWording.refusedLine(title: judged.title, reason: EditUndoWording.reason(of: outcome) ?? "", clearedTheList: false),
            "Redo Publish Pages from the Edit menu was refused: courses/ICS3U/Lesson 3.md changed since and 2 more. The list is kept."
        )
    }

    /// (2) Round 21 number 2: another change under way names the course.
    /// MUST FAIL with nothing said.
    func testAnotherChangeUnderWaySaysRoundTwentyOneNumberTwo() async throws {
        let result = try await sayingAndTrail(for: UndoOutcome.anotherChangeIsUnderWay)
        XCTAssertEqual(result.said, [
            "Plantoir did not undo Add Section, because it is still working on TST1O. | Wait until it has finished, then choose Edit > Undo again."
        ])
        let refused: [String] = lines(result.trail, containing: "was refused")
        XCTAssertEqual(refused.count, 1, result.trail)
        XCTAssertTrue(refused.first?.hasSuffix("was refused: another change was under way. The list is kept.") ?? false, result.trail)
    }

    /// (3) Round 21 number 3: the list could not be read. MUST FAIL with
    /// nothing said.
    func testTheListUnreadableSaysRoundTwentyOneNumberThree() async throws {
        let result = try await sayingAndTrail(for: UndoOutcome.listUnavailable)
        XCTAssertEqual(result.said, [
            "Plantoir could not undo Add Section, because it could not read its record of your recent changes. | Nothing was changed. "
            + "Check that your Mac has free disk space, then try again. If it happens again, quit and reopen Plantoir."
        ])
        XCTAssertEqual(lines(result.trail, containing: "was refused: the undo list could not be read").count, 1, result.trail)
    }

    /// A page or a course named with a full stop inside ("Unit 1.
    /// Introduction", "Gr. 11 Physics"): the title is the whole first
    /// sentence, the name never cut (the review of u7-25, MEDIUM 1). MUST
    /// FAIL with the title cut at the first ". ".
    func testAPageNameWithAFullStopInsideIsNeverCut() async throws {
        let page = try await sayingAndTrail(for: UndoOutcome.refused(
            UndoRefusal.changedSince(firstPath: "courses/TST1O/Unit 1. Introduction.md", others: 0), clearedTheList: false
        ))
        XCTAssertEqual(page.said, [
            "Plantoir did not undo Add Section, because “Unit 1. Introduction” has been changed since then. | Nothing was changed."
        ])
    }

    /// A course named with a full stop inside: the same. MUST FAIL with the
    /// title cut at the first ". ".
    func testACourseNameWithAFullStopInsideIsNeverCut() async throws {
        let course = try await sayingAndTrail(for: UndoOutcome.anotherChangeIsUnderWay, course: "Gr. 11 Physics")
        XCTAssertEqual(course.said, [
            "Plantoir did not undo Add Section, because it is still working on Gr. 11 Physics. | Wait until it has finished, then choose Edit > Undo again."
        ])
    }

    /// (4) A refusal with no ruled words still leaves its one line; not
    /// available and nothing to undo leave none. MUST FAIL with no line
    /// for the refusal.
    func testEveryRefusalLeavesOneLineAndGreyedOutcomesNone() async throws {
        let inUse = try await sayingAndTrail(for: UndoOutcome.refused(UndoRefusal.fileIsInUse(path: "courses/TST1O/A.md"), clearedTheList: false))
        XCTAssertEqual(lines(inUse.trail, containing: "was refused: courses/TST1O/A.md is in use by another program. The list is kept.").count, 1, inUse.trail)
        let notAvailable = try await sayingAndTrail(for: UndoOutcome.notAvailable)
        XCTAssertEqual(lines(notAvailable.trail, containing: "was refused").count, 0, notAvailable.trail)
        let nothing = try await sayingAndTrail(for: UndoOutcome.nothingToUndo)
        XCTAssertEqual(lines(nothing.trail, containing: "was refused").count, 0, nothing.trail)
    }

    /// (5) Round 28 number 4: after "Close Obsidian and Undo", Obsidian
    /// still running: nothing moves, the ruled title and sentence are said
    /// once, one trail line. MUST FAIL with the move run after the quit.
    func testObsidianStillOpenMovesNothingAndSaysTheRuledWords() async throws {
        let trailFolder: URL = scratch.appendingPathComponent("trail-obsidian", isDirectory: true)
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        defer {
            ActivityTrail.store = previousStore
        }
        let seen: EditUndoSeen = EditUndoSeen()
        seen.obsidianStaysOpen = true
        let request: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: UndoObsidianHold.Question.undoRenameCourse, from: "/scratch/courses/TST1O",
            after: UndoObsidianHold.FolderAfter.movedTo("/scratch/courses/OLD1O"), openVaultPaths: ["/scratch/courses/TST1O"]
        )
        let model: EditUndoCommandsModel = try await anObsidianModel(
            named: "obsidian-stays", seen: seen, yes: true, answers: [UndoObsidianHold.Answer.closeObsidianFirst(request)]
        )
        await model.choose(.backward)
        XCTAssertEqual(seen.obsidianEvents, ["check", "ask undo", "check", "quit"])
        XCTAssertEqual(seen.moves, [])
        XCTAssertEqual(seen.coursesShown, [])
        XCTAssertEqual(seen.saidTitled, [
            "Obsidian didn’t close. | Plantoir did not undo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again."
        ])
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertEqual(lines(trail, containing: "was refused: Obsidian was still open. The list is kept.").count, 1, trail)
    }

    /// (5) The steps that take a folder away use the same pattern with the
    /// action's own name (parked: no ruled words), and Redo says "redo".
    func testObsidianDidNotCloseNamesTheAction() {
        XCTAssertEqual(
            EditUndoWording.obsidianDidNotClose(.backward, action: EditUndoWording.actionName(of: .undoNewCourse)),
            "Plantoir did not undo New Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            EditUndoWording.obsidianDidNotClose(.forward, action: EditUndoWording.actionName(of: .redoRenameCourse)),
            "Plantoir did not redo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Redo again."
        )
    }

    /// (6) The sweep of tree 32, finding 3: the folder refreshed is the one
    /// judged before the move, though another folder's window came forward
    /// while it ran. MUST FAIL with the folder read after the move.
    func testTheFolderRefreshedIsTheOneJudgedBeforeTheMove() async throws {
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: "judged-folder", places: places)
        let root: URL = made.root
        let judgedPath: String? = UndoMenuFront.canonicalFolderPath(of: root)
        let seen: EditUndoSeen = EditUndoSeen()
        seen.frontPath = judgedPath
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: seen.frontPath, courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                // Another folder's window comes forward while the move runs.
                await MainActor.run {
                    seen.frontPath = "/elsewhere/B"
                }
                await state.refresh()
                return UndoOutcome.undone(seq: 1)
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, folderPath: String?, _: WorkspaceModel?) in
                seen.foldersShown.append(folderPath ?? "(none)")
            },
            say: { (_: String) in }
        )
        await model.choose(.backward)
        XCTAssertEqual(seen.foldersShown, [judgedPath ?? "(none)"])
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

    /// A window holding a web view and a text field, the web view given
    /// focus: as the website preview and the code runner are.
    func aWindowWithAWebView() -> (window: NSWindow, webView: WKWebView, field: NSTextField) {
        let window: NSWindow = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 320, height: 240), styleMask: [.titled], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        let field: NSTextField = NSTextField(frame: NSRect(x: 0, y: 200, width: 200, height: 24))
        let webView: WKWebView = WKWebView(frame: NSRect(x: 0, y: 0, width: 320, height: 190))
        window.contentView?.addSubview(field)
        window.contentView?.addSubview(webView)
        return (window, webView, field)
    }

    /// Typing inside a web view (the preview's search box, the code
    /// runner's text area and input box) keeps the web view's own undo, as a
    /// text field does (#899 u7-14d, HIGH 1): the items are the web view's
    /// "Undo Typing" and "Redo Typing", sent down the responder chain, never
    /// the list's step. Measured in a real window first: the first responder
    /// is the `WKWebView` itself and its undo manager is the window's. MUST
    /// FAIL with only an `NSTextView` counted as typing.
    func testAWebViewKeepsItsOwnUndo() throws {
        let made = aWindowWithAWebView()
        defer {
            made.window.close()
        }
        XCTAssertTrue(made.window.makeFirstResponder(made.webView))
        let manager: UndoManager = try XCTUnwrap(made.webView.undoManager)
        manager.groupsByEvent = false
        manager.beginUndoGrouping()
        // The typing's undo registers its own redo, as the web view's does.
        manager.registerUndo(withTarget: made.webView) { (webView: WKWebView) in
            manager.registerUndo(withTarget: webView) { (_: WKWebView) in }
            manager.setActionName("Typing")
        }
        manager.setActionName("Typing")
        manager.endUndoGrouping()
        let focus: EditUndoFocus = EditUndoFocus.reading(firstResponder: made.window.firstResponder, sheetOrAlertIsOpen: false)
        XCTAssertEqual(focus, EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: true, typingUndoTitle: "Undo Typing", typingRedoTitle: nil))
        manager.undo()
        let afterUndo: EditUndoFocus = EditUndoFocus.reading(firstResponder: made.window.firstResponder, sheetOrAlertIsOpen: false)
        XCTAssertEqual(afterUndo, EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: true, typingUndoTitle: nil, typingRedoTitle: "Redo Typing"))
    }

    /// A web view that can only redo its typing keeps both items (the sweep
    /// of int31, item 1): Redo is the web view's, Undo is greyed and plain,
    /// so a second Command-Z after undoing the typing in the code box does
    /// nothing, never a course step. MUST FAIL with Undo reaching the list
    /// while the web view can redo.
    func testAWebViewThatCanOnlyRedoKeepsBothItems() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "webredo", seen: seen)
        seen.focus = EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: true, typingUndoTitle: nil, typingRedoTitle: "Redo Typing")
        XCTAssertEqual(model.item(.forward), EditUndoItem(title: "Redo Typing", isEnabled: true, route: .typing))
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo", isEnabled: false, route: .greyed))
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [])
        await model.choose(.forward)
        XCTAssertEqual(seen.typing, [.forward])
        XCTAssertEqual(seen.moves, [])

        // Read from a real web view: only a redo left still counts as typing.
        let made = aWindowWithAWebView()
        defer {
            made.window.close()
        }
        XCTAssertTrue(made.window.makeFirstResponder(made.webView))
        let manager: UndoManager = try XCTUnwrap(made.webView.undoManager)
        manager.groupsByEvent = false
        manager.beginUndoGrouping()
        manager.registerUndo(withTarget: made.webView) { (webView: WKWebView) in
            manager.registerUndo(withTarget: webView) { (_: WKWebView) in }
            manager.setActionName("Typing")
        }
        manager.setActionName("Typing")
        manager.endUndoGrouping()
        manager.undo()
        seen.focus = EditUndoFocus.reading(firstResponder: made.window.firstResponder, sheetOrAlertIsOpen: false)
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo", isEnabled: false, route: .greyed))
    }

    /// A web view with focus and no typing history (the preview or a plan
    /// clicked to read): both items are the list's, named, and Command-Z
    /// takes the named step (the review of u7-14d, MEDIUM 1). A view inside
    /// a web view counts as the web view. MUST FAIL with Edit > Undo greyed
    /// after a click in the preview.
    func testAWebViewWithNoTypingLeavesTheItemsToTheList() async throws {
        let made = aWindowWithAWebView()
        defer {
            made.window.close()
        }
        XCTAssertTrue(made.window.makeFirstResponder(made.webView))
        made.webView.undoManager?.removeAllActions()
        let focus: EditUndoFocus = EditUndoFocus.reading(firstResponder: made.window.firstResponder, sheetOrAlertIsOpen: false)
        XCTAssertEqual(focus, EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil))
        let inside: NSView = NSView(frame: NSRect(x: 0, y: 0, width: 10, height: 10))
        made.webView.addSubview(inside)
        XCTAssertTrue(EditUndoFocus.isInsideAWebView(inside))
        XCTAssertFalse(EditUndoFocus.isInsideAWebView(made.field))
        XCTAssertFalse(EditUndoFocus.isInsideAWebView(made.window))

        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "web", seen: seen)
        seen.focus = focus
        XCTAssertEqual(model.item(.backward), EditUndoItem(title: "Undo Add Section", isEnabled: true, route: .theList))
        await model.choose(.backward)
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertEqual(seen.typing, [])
    }

    /// The items are drawn again when typing in a web view changes what it
    /// can undo, and when focus moves without any typing at all (the review
    /// of u7-14, LOW 8; a field nobody typed in, then a click elsewhere):
    /// any undo group closing, any undo or redo, and a window's first
    /// responder changing are focus points. MUST FAIL with the items redrawn
    /// on text editing notifications alone.
    func testFocusMovingAndWebTypingRedrawTheItems() async throws {
        let points: [Notification.Name] = EditUndoCommandsModel.focusPoints
        XCTAssertTrue(points.contains(NSNotification.Name.NSUndoManagerDidCloseUndoGroup))
        XCTAssertTrue(points.contains(NSNotification.Name.NSUndoManagerDidUndoChange))
        XCTAssertTrue(points.contains(NSNotification.Name.NSUndoManagerDidRedoChange))

        let seen: EditUndoSeen = EditUndoSeen()
        let model: EditUndoCommandsModel = try await aModel(named: "focus", seen: seen)
        let made = aWindowWithAWebView()
        defer {
            made.window.close()
        }
        model.watchFirstResponder(of: made.window)
        let before: Int = model.focusChanges
        XCTAssertTrue(made.window.makeFirstResponder(made.webView))
        XCTAssertTrue(made.window.makeFirstResponder(nil))
        XCTAssertGreaterThanOrEqual(model.focusChanges, before + 2, "each change of the first responder redraws the items")
    }

    /// A step of `course` under `action`, with `ops`.
    func aStep(action: String, course: String, ops: [UndoOp]) -> UndoStep {
        return UndoStep(
            seq: 1, madeAt: "2026-12-16T08:00:00.000Z", action: UndoAction(key: action, arguments: [:]),
            madeBy: "menu", workingFolder: nil, course: course, section: nil,
            actionClass: "A", holds: "course", ops: ops
        )
    }

    /// The course shown after a move is the course as it is now called
    /// (the review of u7-14, LOW 6): after Undo Rename Course, its old code;
    /// after Redo, the new one; after Undo New Course, none, the course is
    /// gone. Any other step shows its own course. MUST FAIL with the step's
    /// recorded course shown in every case.
    func testTheCourseShownIsTheCourseAsItIsNowCalled() {
        let rename: UndoStep = aStep(action: "renameCourse", course: "TST2O", ops: [
            UndoOp.moveFolder(from: "courses/TST1O", to: "courses/TST2O", listingSha: "0")
        ])
        let made: UndoStep = aStep(action: "newCourse", course: "TST1O", ops: [
            UndoOp(kind: UndoOpKind.createTree.rawValue, path: "courses/TST1O")
        ])
        let removed: UndoStep = aStep(action: "removeCourse", course: "TST1O", ops: [
            UndoOp(kind: UndoOpKind.removeTree.rawValue, path: "courses/TST1O")
        ])
        let section: UndoStep = aStep(action: "addSection", course: "TST1O", ops: [
            UndoOp.replaceText(path: "courses/TST1O/notes.md", before: "old", after: "new", contextBefore: "", contextAfter: "")
        ])
        let noFolder = { (_: UndoWorkingFolder) -> URL? in nil }
        XCTAssertEqual(UndoMenuJudgedAnswer.titled(.backward, of: rename, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove, "TST1O")
        XCTAssertEqual(UndoMenuJudgedAnswer.titled(.forward, of: rename, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove, "TST2O")
        XCTAssertNil(UndoMenuJudgedAnswer.titled(.backward, of: made, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove)
        XCTAssertEqual(UndoMenuJudgedAnswer.titled(.forward, of: made, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove, "TST1O")
        XCTAssertEqual(UndoMenuJudgedAnswer.titled(.backward, of: removed, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove, "TST1O")
        XCTAssertNil(UndoMenuJudgedAnswer.titled(.forward, of: removed, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove)
        XCTAssertEqual(UndoMenuJudgedAnswer.titled(.backward, of: section, isEnabled: true, resolveRoot: noFolder).courseAfterTheMove, "TST1O")
    }

    /// ⌘Z and ⇧⌘Z, the standard keys. MUST FAIL with Redo bound to ⌘Y.
    func testTheKeysAreTheStandardOnes() {
        XCTAssertEqual(EditUndoCommandsModel.shortcut(.backward), KeyboardShortcut("z", modifiers: [.command]))
        XCTAssertEqual(EditUndoCommandsModel.shortcut(.forward), KeyboardShortcut("z", modifiers: [.command, .shift]))
    }
}

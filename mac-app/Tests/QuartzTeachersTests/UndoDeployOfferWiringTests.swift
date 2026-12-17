import AppKit
import XCTest
@testable import QuartzTeachers

/// #899 u7-15: after a live Edit ▸ Undo, `WorkspaceModel.afterUndoMove` is
/// called once with the outcome; when exactly one section's website is left
/// out of step, U6a's one alert is shown in the window Undo was chosen in,
/// and Deploy there selects that section (as a click on its row does) and
/// starts its deploy as its Deploy button does. A Redo, and an Undo that
/// leaves two or more sections out of step, show nothing: trail line only
/// (Round 10, M1 and M2). The section's Deploy greyed: no alert, trail line
/// only. No test deploys anywhere: the press is a seam that records it.
@MainActor
final class UndoDeployOfferWiringTests: XCTestCase {

    // MARK: - Stored properties

    var roots: [URL] = []

    // MARK: - Setting up

    override func tearDown() async throws {
        CourseActivity.reset()
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - Helpers

    final class Pressed {
        var sections: [Int] = []
        var lines: [String] = []
    }

    /// What the menu's seams saw, in order.
    @MainActor
    final class Recorded {
        var events: [String] = []
        var handedOn: [UndoOutcome] = []
    }

    static let dayOne: String = "courses/ICS3U/section1/Day 1.md"

    static let sharedDayOne: String = "courses/ICS3U/shared/Day 1.md"

    /// A working folder `reloadCourses` reads: ICS3U with `sections`, the
    /// page at `pagePath` as the Undo left it (hidden), and each section's
    /// published-pages record showing `place` on its Netlify website.
    func workingFolder(sections: [Int], pagePath: String, place: String) throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("deploy-offer-wiring-\(UUID().uuidString)", isDirectory: true)
        roots.append(root)
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        let values: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Computer Science", "section_numbers": sections, "deploy_target": "netlify",
        ]
        let settings: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        try settings.write(to: course.appendingPathComponent("course_config.json"))
        let page: URL = root.appendingPathComponent(pagePath)
        try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(UndoDeployOfferTests.hiddenText.utf8).write(to: page)
        for section in sections {
            let record: URL = course
                .appendingPathComponent(".publish_state/section\(section).published-pages", isDirectory: true)
            try FileManager.default.createDirectory(at: record, withIntermediateDirectories: true)
            let fragment: Data = try JSONSerialization.data(withJSONObject: ["places": [place]])
            try fragment.write(to: record.appendingPathComponent("20261201T120000Z-netlify.json"))
        }
        return root
    }

    /// A window's model on `root`, its courses read, its press and trail
    /// recorded in `pressed`.
    func aWindowModel(on root: URL, _ pressed: Pressed) -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        model.pressTheSectionsDeployForTheOffer = { (_: String, section: Int) in
            pressed.sections.append(section)
        }
        model.noteTheDeployOffer = { (_: String, _: Int, line: String) in
            pressed.lines.append(line)
        }
        return model
    }

    /// What was read before the move: the step, and its page visible.
    func before(pagePath: String) -> UndoDeployOffer.Before {
        return UndoDeployOffer.Before(
            step: UndoDeployOfferTests.step(path: pagePath),
            pageTexts: [pagePath: UndoDeployOfferTests.visibleText]
        )
    }

    func folderPath(_ root: URL) -> String? {
        return UndoMenuFront.canonicalFolderPath(of: root)
    }

    // MARK: - (1) One section out of step

    /// (1) An Undo that leaves section 1's website showing what was undone:
    /// one alert in Russell's words; Deploy selects section 1 in the window
    /// Undo was chosen in and starts one deploy of section 1. MUST FAIL
    /// with Deploy starting nothing, or the section not selected.
    func testAnUndoLeavingSectionOneOutOfStepOffersOnceAndDeployStartsItThere() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        chosen.selection = SidebarSelection.course("ICS3U")
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.undone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.dayOne),
            folderPath: folderPath(root), chosenIn: chosen, in: [chosen]
        )
        let offer: UndoDeployOffer.Offer = try XCTUnwrap(chosen.deployOfferAfterAnUndo)
        XCTAssertEqual(offer.title, "Section 1\u{2019}s website still shows what you undid.")
        XCTAssertEqual(offer.message, "Deploy section 1 now to bring its website up to date?")
        chosen.answerTheDeployOffer(offer, deploy: true)
        XCTAssertEqual(chosen.selection, SidebarSelection.section("ICS3U", 1))
        XCTAssertEqual(pressed.sections, [1])
        XCTAssertEqual(pressed.lines, ["offered to deploy Section 1 of ICS3U after an undo; the teacher chose Deploy"])
    }

    /// (1) With no seam, Deploy hands the section's own window the Section
    /// menu's Deploy for that section, the row selected first (the button's
    /// own call, `performSiteMenuItem(.deploy)`). MUST FAIL with nothing
    /// asked of the section's window.
    func testDeployAsksTheSectionsOwnDeployOfTheSelectedRow() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        chosen.pressTheSectionsDeployForTheOffer = nil
        chosen.showTheDeployOffer(.offer(section: 1), direction: .undo, courseCode: "ICS3U")
        let offer: UndoDeployOffer.Offer = try XCTUnwrap(chosen.deployOfferAfterAnUndo)
        chosen.answerTheDeployOffer(offer, deploy: true)
        XCTAssertEqual(chosen.selection, SidebarSelection.section("ICS3U", 1))
        XCTAssertEqual(chosen.sectionVerbRequest?.item, SubjectMenuRules.Item.deploy)
        XCTAssertEqual(chosen.sectionVerbRequest?.courseCode, "ICS3U")
        XCTAssertEqual(chosen.sectionVerbRequest?.sectionNumber, 1)
    }

    // MARK: - (2) Cancel

    /// (2) Cancel starts nothing and leaves the course selected.
    func testCancelStartsNothing() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        chosen.selection = SidebarSelection.course("ICS3U")
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.undone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.dayOne),
            folderPath: folderPath(root), chosenIn: chosen, in: [chosen]
        )
        let offer: UndoDeployOffer.Offer = try XCTUnwrap(chosen.deployOfferAfterAnUndo)
        chosen.answerTheDeployOffer(offer, deploy: false)
        XCTAssertEqual(pressed.sections, [])
        XCTAssertNil(chosen.sectionVerbRequest)
        XCTAssertEqual(chosen.selection, SidebarSelection.course("ICS3U"))
    }

    // MARK: - (3) Two sections

    /// (3) An Undo that leaves two sections out of step: no alert, one
    /// trail line (Round 10, M1). MUST FAIL with an alert shown.
    func testTwoSectionsOutOfStepShowNoAlertAndOneTrailLine() throws {
        let root: URL = try workingFolder(sections: [1, 2], pagePath: UndoDeployOfferWiringTests.sharedDayOne, place: "shared/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.undone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.sharedDayOne),
            folderPath: folderPath(root), chosenIn: chosen, in: [chosen]
        )
        XCTAssertNil(chosen.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines, ["Sections 1 and 2 of ICS3U no longer match their websites after an undo; nothing was offered"])
    }

    // MARK: - (4) Redo

    /// (4) A Redo that leaves a section out of step: no alert, one trail
    /// line (Round 10, M2). MUST FAIL with an alert shown after a Redo.
    func testARedoShowsNoAlertAndOneTrailLine() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.redone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.dayOne),
            folderPath: folderPath(root), chosenIn: chosen, in: [chosen]
        )
        XCTAssertNil(chosen.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines, ["Section 1 of ICS3U no longer matches its website after a redo; nothing was offered"])
    }

    // MARK: - (5) The window Undo was chosen in

    /// (5) Two windows on the folder, Undo chosen in B: the alert is B's
    /// alone, and Deploy selects the section and starts it in B; A is left
    /// as it was. MUST FAIL with the deploy started in a window that does
    /// not show the section.
    func testTheOfferAndItsDeployAreTheWindowUndoWasChosenIn() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressedInA: Pressed = Pressed()
        let pressedInB: Pressed = Pressed()
        let a: WorkspaceModel = aWindowModel(on: root, pressedInA)
        let b: WorkspaceModel = aWindowModel(on: root, pressedInB)
        a.selection = SidebarSelection.course("ICS3U")
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.undone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.dayOne),
            folderPath: folderPath(root), chosenIn: b, in: [a, b]
        )
        XCTAssertNil(a.deployOfferAfterAnUndo)
        let offer: UndoDeployOffer.Offer = try XCTUnwrap(b.deployOfferAfterAnUndo)
        b.answerTheDeployOffer(offer, deploy: true)
        XCTAssertEqual(b.selection, SidebarSelection.section("ICS3U", 1))
        XCTAssertEqual(pressedInB.sections, [1])
        XCTAssertEqual(a.selection, SidebarSelection.course("ICS3U"))
        XCTAssertEqual(pressedInA.sections, [])
    }

    // MARK: - (6) Deploy greyed

    /// (6) Section 1's Deploy greyed at the moment of the decision (its
    /// deploy already running): no alert, one trail line (grey out before
    /// refusing). MUST FAIL with the alert shown over a greyed Deploy.
    func testTheSectionsDeployGreyedShowsNoAlertAndOneTrailLine() throws {
        let root: URL = try workingFolder(sections: [1], pagePath: UndoDeployOfferWiringTests.dayOne, place: "section1/Day 1")
        let pressed: Pressed = Pressed()
        let chosen: WorkspaceModel = aWindowModel(on: root, pressed)
        CourseActivity.beginPublish(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1)
        WorkspaceModel.offerToDeployAfterTheMove(
            UndoOutcome.undone(seq: 1), before: before(pagePath: UndoDeployOfferWiringTests.dayOne),
            folderPath: folderPath(root), chosenIn: chosen, in: [chosen]
        )
        XCTAssertNil(chosen.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines, ["Section 1 of ICS3U no longer matches its website after an undo; its Deploy is greyed, so nothing was offered"])
    }

    // MARK: - Edit ▸ Undo calls it

    /// Choosing Undo reads the step's pages before the move and hands the
    /// outcome on once after the course is shown. MUST FAIL with
    /// `afterUndoMove` never reached from Edit ▸ Undo.
    func testEditUndoHandsTheOutcomeOnOnceAfterTheMove() async throws {
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("deploy-offer-wiring-menu-\(UUID().uuidString)", isDirectory: true)
        roots.append(scratch)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        let maker: UndoMenuAnswerTests = UndoMenuAnswerTests()
        maker.scratch = scratch
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: "wiring", places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let recorded: Recorded = Recorded()
        let read: UndoDeployOffer.Before = before(pagePath: UndoDeployOfferWiringTests.dayOne)
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                await MainActor.run {
                    recorded.events.append("move")
                }
                return UndoOutcome.undone(seq: 1)
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in
                recorded.events.append("show")
            },
            say: { (_: String) in },
            readBeforeTheMove: { (named: UndoJudgedStep, _: UndoJournal, _: String?) async -> UndoDeployOffer.Before? in
                recorded.events.append("read \(named)")
                return read
            },
            offerToDeploy: { (outcome: UndoOutcome, before: UndoDeployOffer.Before?, _: String?, _: WorkspaceModel?) in
                recorded.events.append("offer")
                recorded.handedOn.append(outcome)
                XCTAssertEqual(before, read)
            }
        )
        await model.choose(.backward)
        XCTAssertEqual(recorded.events, ["read \(UndoJudgedStep.numbered(1))", "move", "show", "offer"])
        XCTAssertEqual(recorded.handedOn, [UndoOutcome.undone(seq: 1)])
    }

    /// Holds the window the menu would read as the front one, so a test
    /// can bring another forward during the move.
    @MainActor
    final class FrontWindow {
        var model: WorkspaceModel? = nil
        var shownIn: [WorkspaceModel?] = []
        var offeredIn: [WorkspaceModel?] = []
    }

    /// The course is shown in, and the offer goes to, the window Undo was
    /// chosen in, read at the choice: a window brought forward during the
    /// move is not it (the review of u7-15, LOW 1). MUST FAIL with the
    /// window read after the move.
    func testTheWindowIsTheOneUndoWasChosenIn() async throws {
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("deploy-offer-wiring-chosen-\(UUID().uuidString)", isDirectory: true)
        roots.append(scratch)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        let maker: UndoMenuAnswerTests = UndoMenuAnswerTests()
        maker.scratch = scratch
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        let made = try maker.makeStep(action: "addSection", course: "TST1O", holds: "section", named: "chosen", places: places)
        let root: URL = made.root
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let chosenWindow: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let broughtForward: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let front: FrontWindow = FrontWindow()
        front.model = chosenWindow
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                await MainActor.run {
                    front.model = broughtForward
                }
                return UndoOutcome.undone(seq: 1)
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, chosenIn: WorkspaceModel?) in
                front.shownIn.append(chosenIn)
            },
            say: { (_: String) in },
            readBeforeTheMove: { (_: UndoJudgedStep, _: UndoJournal, _: String?) async -> UndoDeployOffer.Before? in
                return nil
            },
            offerToDeploy: { (_: UndoOutcome, _: UndoDeployOffer.Before?, _: String?, chosenIn: WorkspaceModel?) in
                front.offeredIn.append(chosenIn)
            },
            windowChosenIn: { () -> WorkspaceModel? in
                return front.model
            }
        )
        await model.choose(.backward)
        XCTAssertEqual(front.shownIn.count, 1)
        XCTAssertEqual(front.offeredIn.count, 1)
        XCTAssertTrue(front.shownIn.first! === chosenWindow, "the course was shown in the window brought forward")
        XCTAssertTrue(front.offeredIn.first! === chosenWindow, "the offer went to the window brought forward")
    }
}

import XCTest
@testable import QuartzTeachers

/// #899 U6a: after a live Undo that leaves ONE section's website showing
/// what was undone, Plantoir offers, once, to deploy that section, in
/// Russell's words of 2026-12-12 (round 6, Q3). `noOffer` and `cannotTell`
/// offer nothing; a shadow step never offers; a deploy's own step never
/// offers. No test deploys anywhere: the section's Deploy is a seam that
/// records the press.
@MainActor
final class UndoDeployOfferTests: XCTestCase {

    // MARK: - Fixture

    static let visibleText: String = "---\ntitle: Day 1\n---\nWelcome.\n"
    static let hiddenText: String = "---\ntitle: Day 1\npublish: false\n---\nWelcome.\n"

    static func text(visible: Bool) -> String {
        return visible ? visibleText : hiddenText
    }

    static func step(actionKey: String = "publishPage", opKind: String = "editLine", path: String) -> UndoStep {
        var op: UndoOp = UndoOp(kind: opKind, path: path)
        if opKind == "editLine" {
            op.key = "publish"
        }
        return UndoStep(
            seq: 1,
            madeAt: "2026-12-12T12:00:00Z",
            action: UndoAction(key: actionKey, arguments: [:]),
            madeBy: "menu",
            workingFolder: nil,
            course: "ICS3U",
            section: 1,
            actionClass: "A",
            holds: "section",
            ops: [op]
        )
    }

    static let dayOne: String = "courses/ICS3U/section1/Day 1.md"

    static func record(showing places: [String]) -> [UndoWebsite.Fragment] {
        return [UndoWebsite.Fragment(name: "20261201T120000Z-netlify.json", places: places)]
    }

    static func section(_ number: Int, _ record: [UndoWebsite.Fragment]?) -> UndoDeployOffer.SectionRecord {
        return UndoDeployOffer.SectionRecord(section: number, record: record, destinations: ["netlify"], siteMarkers: [])
    }

    static func publishUndone() -> [UndoDeployOffer.PageText] {
        return [UndoDeployOffer.PageText(path: dayOne, textBeforeTheMove: visibleText, textAfterTheMove: hiddenText)]
    }

    final class Pressed {
        var sections: [Int] = []
        var lines: [String] = []
    }

    func model(_ pressed: Pressed) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel()
        workspace.pressTheSectionsDeployForTheOffer = { courseCode, section in
            pressed.sections.append(section)
        }
        workspace.noteTheDeployOffer = { course, section, line in
            pressed.lines.append(line)
        }
        return workspace
    }

    // MARK: - (1) The offer and its words

    func testAnUndoThatHidesAPageAWebsiteShowsOffersThatSectionInRussellsWords() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["section1/Day 1"]))],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .offer(section: 1))
        let pressed: Pressed = Pressed()
        let workspace: WorkspaceModel = model(pressed)
        workspace.showTheDeployOffer(decision, direction: .undo, courseCode: "ICS3U")
        let offer: UndoDeployOffer.Offer? = workspace.deployOfferAfterAnUndo
        XCTAssertEqual(offer?.title, "Section 1\u{2019}s website still shows what you undid.")
        XCTAssertEqual(offer?.message, "Deploy section 1 now to bring its website up to date?")
        XCTAssertEqual(UndoDeployOffer.deployButton, "Deploy")
        XCTAssertEqual(UndoDeployOffer.cancelButton, "Cancel")
    }

    // MARK: - (2) to (6) No offer

    func testNoOfferWhenTheWebsiteAlreadyShowsWhatTheUndoLeaves() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: []))],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .nothing)
    }

    func testNoOfferForAChangeToWhatAPageSays() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(opKind: "replaceText", path: UndoDeployOfferTests.dayOne),
            pages: [UndoDeployOffer.PageText(
                path: UndoDeployOfferTests.dayOne,
                textBeforeTheMove: UndoDeployOfferTests.visibleText,
                textAfterTheMove: UndoDeployOfferTests.visibleText + "More.\n"
            )],
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["section1/Day 1"]))],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .nothing)
    }

    func testNoOfferWhenTheRecordCannotBeRead() {
        let unlisted: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, nil)],
            journalIsLive: true
        )
        XCTAssertEqual(unlisted, .nothing)
        let unreadable: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, [UndoWebsite.Fragment(name: "20261201T120000Z-netlify.json", places: nil)])],
            journalIsLive: true
        )
        XCTAssertEqual(unreadable, .nothing)
    }

    func testNoOfferWhileTheListIsInShadow() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["section1/Day 1"]))],
            journalIsLive: false
        )
        XCTAssertEqual(decision, .nothing)
    }

    func testNoOfferForADeploysOwnStep() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(actionKey: "deploySection", path: UndoDeployOfferTests.dayOne),
            pages: UndoDeployOfferTests.publishUndone(),
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["section1/Day 1"]))],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .nothing)
    }

    // MARK: - (7) Deploy and Cancel

    func testDeployPressesTheSectionsDeployOnceAndCancelPressesNothing() throws {
        let pressed: Pressed = Pressed()
        let workspace: WorkspaceModel = model(pressed)
        workspace.showTheDeployOffer(.offer(section: 1), direction: .undo, courseCode: "ICS3U")
        let shown: UndoDeployOffer.Offer = try XCTUnwrap(workspace.deployOfferAfterAnUndo)
        workspace.answerTheDeployOffer(shown, deploy: true)
        XCTAssertEqual(pressed.sections, [1])
        XCTAssertNil(workspace.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines.last, "offered to deploy Section 1 of ICS3U after an undo; the teacher chose Deploy")

        let declined: Pressed = Pressed()
        let other: WorkspaceModel = model(declined)
        other.showTheDeployOffer(.offer(section: 1), direction: .undo, courseCode: "ICS3U")
        let shownToo: UndoDeployOffer.Offer = try XCTUnwrap(other.deployOfferAfterAnUndo)
        other.answerTheDeployOffer(shownToo, deploy: false)
        XCTAssertEqual(declined.sections, [])
        XCTAssertNil(other.deployOfferAfterAnUndo)
        XCTAssertEqual(declined.lines.last, "offered to deploy Section 1 of ICS3U after an undo; the teacher chose Cancel")
    }

    /// Deploy acts on the offer the alert was shown with, even when the
    /// alert's closing cleared the model first (the review's LOW, 2026-12-13).
    func testDeployActsOnTheOfferShownEvenWhenTheAlertWasClearedFirst() throws {
        let pressed: Pressed = Pressed()
        let workspace: WorkspaceModel = model(pressed)
        workspace.showTheDeployOffer(.offer(section: 1), direction: .undo, courseCode: "ICS3U")
        let shown: UndoDeployOffer.Offer = try XCTUnwrap(workspace.deployOfferAfterAnUndo)
        workspace.deployOfferAfterAnUndo = nil
        workspace.answerTheDeployOffer(shown, deploy: true)
        XCTAssertEqual(pressed.sections, [1])
        XCTAssertEqual(pressed.lines, ["offered to deploy Section 1 of ICS3U after an undo; the teacher chose Deploy"])
    }

    // MARK: - (8) Redo

    func testARedoIsJudgedByTheSameRuleAndItsWordsAreNotRuledSoNoAlertIsShown() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: [UndoDeployOffer.PageText(
                path: UndoDeployOfferTests.dayOne,
                textBeforeTheMove: UndoDeployOfferTests.hiddenText,
                textAfterTheMove: UndoDeployOfferTests.visibleText
            )],
            sections: [UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: []))],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .offer(section: 1))
        let pressed: Pressed = Pressed()
        let workspace: WorkspaceModel = model(pressed)
        workspace.showTheDeployOffer(decision, direction: .redo, courseCode: "ICS3U")
        XCTAssertNil(workspace.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines, ["Section 1 of ICS3U no longer matches its website after a redo; nothing was offered"])
    }

    // MARK: - (9) Two sections

    func testTwoSectionsOutOfStepShowNoAlertOnlyATrailLine() {
        let shared: String = "courses/ICS3U/shared/Day 1.md"
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: shared),
            pages: [UndoDeployOffer.PageText(
                path: shared,
                textBeforeTheMove: UndoDeployOfferTests.visibleText,
                textAfterTheMove: UndoDeployOfferTests.hiddenText
            )],
            sections: [
                UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["shared/Day 1"])),
                UndoDeployOfferTests.section(2, UndoDeployOfferTests.record(showing: ["shared/Day 1"])),
            ],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .severalSections([1, 2]))
        let pressed: Pressed = Pressed()
        let workspace: WorkspaceModel = model(pressed)
        workspace.showTheDeployOffer(decision, direction: .undo, courseCode: "ICS3U")
        XCTAssertNil(workspace.deployOfferAfterAnUndo)
        XCTAssertEqual(pressed.lines, ["Sections 1 and 2 of ICS3U no longer match their websites after an undo; nothing was offered"])
    }

    // MARK: - (9b) A page inside one section's folder is asked of that section only

    /// The review's probe (2026-12-13): the teacher hides "Day 1" in section
    /// 1 after the last deploy, then presses Undo. Section 1's website still
    /// shows the page; section 2's website never shows a section-1 page, so
    /// nothing is offered for either.
    func testAnUndoOfALaterUnpublishInSectionOneOffersNothingWhenSectionTwoIsDeployedToo() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: [UndoDeployOffer.PageText(
                path: UndoDeployOfferTests.dayOne,
                textBeforeTheMove: UndoDeployOfferTests.hiddenText,
                textAfterTheMove: UndoDeployOfferTests.visibleText
            )],
            sections: [
                UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: ["section1/Day 1"])),
                UndoDeployOfferTests.section(2, UndoDeployOfferTests.record(showing: ["section2/Day 1"])),
            ],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .nothing)
    }

    /// An Undo that hides a section-1 page section 1's website shows offers
    /// section 1 alone, whatever section 2's website shows.
    func testASectionOnePageIsAskedOfSectionOneOnly() {
        let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
            step: UndoDeployOfferTests.step(path: UndoDeployOfferTests.dayOne),
            pages: [UndoDeployOffer.PageText(
                path: UndoDeployOfferTests.dayOne,
                textBeforeTheMove: UndoDeployOfferTests.hiddenText,
                textAfterTheMove: UndoDeployOfferTests.visibleText
            )],
            sections: [
                UndoDeployOfferTests.section(1, UndoDeployOfferTests.record(showing: [])),
                UndoDeployOfferTests.section(2, UndoDeployOfferTests.record(showing: ["section2/Day 1"])),
            ],
            journalIsLive: true
        )
        XCTAssertEqual(decision, .offer(section: 1))
    }

    // MARK: - (10) The contract

    /// Every `shared-rules.json` → `undo.deployOfferCases` row, replayed.
    func testEveryDeployOfferCaseReplays() throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let cases: [[String: Any]] = try XCTUnwrap(undo["deployOfferCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9)
        for testCase in cases {
            let name: String = testCase["name"] as? String ?? "?"
            var pages: [UndoDeployOffer.PageText] = []
            var firstPath: String = ""
            for page in testCase["pages"] as? [[String: Any]] ?? [] {
                let path: String = page["path"] as? String ?? ""
                if firstPath.isEmpty {
                    firstPath = path
                }
                let before: String = UndoDeployOfferTests.text(visible: page["visibleBefore"] as? Bool == true)
                var after: String = UndoDeployOfferTests.text(visible: page["visibleAfter"] as? Bool == true)
                if testCase["changesMoreThanVisibility"] as? Bool == true {
                    after += "More.\n"
                }
                pages.append(UndoDeployOffer.PageText(path: path, textBeforeTheMove: before, textAfterTheMove: after))
            }
            var sections: [UndoDeployOffer.SectionRecord] = []
            for section in testCase["sections"] as? [[String: Any]] ?? [] {
                var fragments: [UndoWebsite.Fragment]? = []
                for fragment in section["record"] as? [[String: Any]] ?? [] {
                    fragments?.append(UndoWebsite.Fragment(name: fragment["name"] as? String ?? "", places: fragment["places"] as? [String]))
                }
                if section["recordListed"] as? Bool == false {
                    fragments = nil
                }
                sections.append(UndoDeployOffer.SectionRecord(
                    section: section["section"] as? Int ?? 0,
                    record: fragments,
                    destinations: section["destinations"] as? [String] ?? [],
                    siteMarkers: []
                ))
            }
            let opKind: String = testCase["changesMoreThanVisibility"] as? Bool == true ? "replaceText" : "editLine"
            let step: UndoStep = UndoDeployOfferTests.step(
                actionKey: testCase["actionKey"] as? String ?? "publishPage", opKind: opKind, path: firstPath
            )
            let decision: UndoDeployOffer.Decision = UndoDeployOffer.decide(
                step: step, pages: pages, sections: sections, journalIsLive: testCase["live"] as? Bool == true
            )
            let offers: [Int] = testCase["offers"] as? [Int] ?? []
            XCTAssertEqual(decision.sections, offers, name)
            let direction: UndoDeployOffer.Direction = testCase["direction"] as? String == "redo" ? .redo : .undo
            let pressed: Pressed = Pressed()
            let workspace: WorkspaceModel = model(pressed)
            workspace.showTheDeployOffer(decision, direction: direction, courseCode: "ICS3U")
            let alertExpected: Bool = testCase["alert"] as? Bool ?? (offers.count == 1)
            XCTAssertEqual(workspace.deployOfferAfterAnUndo != nil, alertExpected, name)
            if let chooses = testCase["chooses"] as? String, let shown = workspace.deployOfferAfterAnUndo {
                workspace.answerTheDeployOffer(shown, deploy: chooses == "deploy")
                XCTAssertEqual(pressed.sections, testCase["deploys"] as? [Int] ?? [], name)
            }
        }
    }

    /// The words are the contract's, letter for letter. MUST FAIL with one
    /// byte of the Swift copy changed.
    func testTheOffersWordsAreTheContracts() throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let words: [String: Any] = try XCTUnwrap(undo["deployOffer"] as? [String: Any])
        XCTAssertEqual(UndoDeployOffer.title(section: 3), (words["title"] as? String)?.replacingOccurrences(of: "{number}", with: "3"))
        XCTAssertEqual(UndoDeployOffer.message(section: 3), (words["message"] as? String)?.replacingOccurrences(of: "{number}", with: "3"))
        XCTAssertEqual(UndoDeployOffer.deployButton, words["deployButton"] as? String)
        XCTAssertEqual(UndoDeployOffer.cancelButton, words["cancelButton"] as? String)
    }
}

import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Which mark each kind of problem wears (rulings 276 and 278):
/// `contracts/shared-rules.json` → `problemMarks`. The line that says a task
/// ended badly is `OneRedMarkTests`' to draw.
@MainActor
final class ProblemMarksTests: XCTestCase {

    // MARK: - The contract

    private func rules() throws -> [String: Any] {
        return try SharedRulesContractTests.section("problemMarks")
    }

    /// The contract's rows for each kind of problem, by its name.
    private func kinds() throws -> [String: [String: Any]] {
        var found: [String: [String: Any]] = [:]
        for row in try XCTUnwrap(rules()["kinds"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(row["kind"] as? String)
            XCTAssertNil(found[name], "\(name) is there twice")
            found[name] = row
        }
        return found
    }

    /// The mark the contract gives a kind that is a warning or worse.
    private func mark(of kind: String) throws -> StatusColour {
        let row: [String: Any] = try XCTUnwrap(try kinds()[kind], kind)
        return try statusColour(named: try XCTUnwrap(row["mark"] as? String))
    }

    private func statusColour(named name: String) throws -> StatusColour {
        switch name {
        case "warning":
            return .warning
        case "moreSerious":
            return .blocking
        default:
            return try XCTUnwrap(nil as StatusColour?, "\(name) is neither a warning nor worse")
        }
    }

    // MARK: - Tests: the marks

    /// Three meanings, three shapes, and no shape shared: the shape says
    /// which it is, never the colour alone (276.3).
    func testEachMarkIsAShapeOfItsOwn() throws {
        let marks: [String: Any] = try XCTUnwrap(rules()["marks"] as? [String: Any])
        XCTAssertEqual(Set(marks.keys), ["warning", "moreSerious", "goodToKnow"])
        var symbols: [String: [String]] = [:]
        var everySymbol: [String] = []
        for (name, value) in marks {
            let mark: [String: Any] = try XCTUnwrap(value as? [String: Any])
            let names: [String] = try XCTUnwrap(mark["macSymbols"] as? [String])
            symbols[name] = names
            everySymbol.append(contentsOf: names)
        }
        XCTAssertEqual(symbols["warning"], [StatusColour.warning.symbolName, StatusColour.warning.filledSymbolName])
        XCTAssertEqual(symbols["moreSerious"], [StatusColour.blocking.symbolName])
        XCTAssertEqual(symbols["goodToKnow"], ["info.circle"])
        XCTAssertEqual(Set(everySymbol).count, everySymbol.count, "two marks share a shape")
        for name in everySymbol {
            XCTAssertNotNil(NSImage(systemSymbolName: name, accessibilityDescription: nil), name)
        }
    }

    func testEveryKindWearsOneOfThem() throws {
        let marks: [String: Any] = try XCTUnwrap(rules()["marks"] as? [String: Any])
        let rows: [String: [String: Any]] = try kinds()
        XCTAssertGreaterThanOrEqual(rows.count, 19)
        for (name, row) in rows {
            XCTAssertNotNil(marks[try XCTUnwrap(row["mark"] as? String)], name)
        }
    }

    // MARK: - Tests: a deploy set for later (278.2)

    /// The section's notice and the mark in the list, for every way a deploy
    /// set for later can end but well.
    func testAScheduledDeployWearsRedWhenItFailedAndTheTriangleWhenItWasNotStarted() throws {
        var tried: Set<String> = []
        for (name, row) in try kinds() {
            guard let outcomes = row["outcomes"] as? [String] else {
                continue
            }
            let expected: StatusColour = try statusColour(named: try XCTUnwrap(row["mark"] as? String))
            for outcome in outcomes {
                var kind: ScheduledPublishOutcome.Kind?
                for candidate in ScheduledPublishOutcome.Kind.allCases {
                    if SharedRulesContractTests.contractKey(for: candidate) == outcome {
                        kind = candidate
                    }
                }
                let stopped: ScheduledPublishOutcome.Stopped = ScheduledPublishOutcome.Stopped(
                    kind: try XCTUnwrap(kind, outcome), destination: "Netlify", when: Date()
                )
                let notice: ScheduledPublishNoticeView = ScheduledPublishNoticeView(
                    outcome: stopped, course: "ICS3U", sectionNumber: 1, dismiss: {}
                )
                XCTAssertEqual(notice.mark, expected, "\(name): the section, \(outcome)")

                var facts: SectionRowMark.Facts = SectionRowMark.Facts()
                facts.deployStoppedAt = stopped.when
                facts.stoppedDeployFailed = stopped.kind.isAFailure
                XCTAssertEqual(
                    SectionRowMark.mark(for: facts), .deployStopped(failed: expected == .blocking),
                    "\(name): the list, \(outcome)"
                )
                XCTAssertTrue(tried.insert(outcome).inserted, "\(outcome) is there twice")
            }
        }
        var needAttention: Set<String> = []
        for kind in ScheduledPublishOutcome.Kind.allCases {
            if kind.needsAttention {
                needAttention.insert(SharedRulesContractTests.contractKey(for: kind))
            }
        }
        XCTAssertEqual(tried, needAttention, "every kind but a success is on one side or the other")
        let wentWell: ScheduledPublishNoticeView = ScheduledPublishNoticeView(
            outcome: ScheduledPublishOutcome.Stopped(kind: .succeeded, destination: "Netlify", when: Date()),
            course: "ICS3U", sectionNumber: 1, dismiss: {}
        )
        XCTAssertEqual(wentWell.mark, .finished)
        XCTAssertEqual(wentWell.mark.filledSymbolName, "checkmark.circle.fill")
    }

    /// The row and the notice draw the mark they are given.
    func testTheRowAndTheNoticeDrawTheirMark() throws {
        let sidebar: String = try AccessibilityNamesTests.source("Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("SectionRowProblemBadge(mark: failed ? .blocking : .warning)"))
        XCTAssertTrue(sidebar.contains("Image(systemName: mark.filledSymbolName)\n            .foregroundStyle(mark.style)"))
        XCTAssertTrue(sidebar.contains("stoppedDeploy: stoppedPublish,"))
        let facts: String = try AccessibilityNamesTests.source("Models/SectionRowFacts.swift")
        XCTAssertTrue(facts.contains("facts.stoppedDeployFailed = stoppedDeploy?.kind.isAFailure ?? false"))
        let notice: String = try AccessibilityNamesTests.source("Views/Section/ScheduledPublishNoticeView.swift")
        XCTAssertTrue(notice.contains("Image(systemName: mark.filledSymbolName)"))
        XCTAssertTrue(notice.contains("return mark.color"))
    }

    // MARK: - Tests: the account, the folder and the assistant (278.1)

    /// Settings, the token's status line: red for each way the service can
    /// refuse a saved token, the triangle for one that ends soon or is past
    /// its end date, and nothing for one that works.
    func testTheTokensStatusLineWearsTheContractsMark() throws {
        let refused: StatusColour = try mark(of: "savedTokenDoesNotWork")
        for problem in ["tokenRefused", "tokenExpired", "tokenDisabled", "tokenCannotUseAccount"] {
            let shown: DeployTokenRows = rows(answer: "refused", endsOn: nil, problem: problem)
            XCTAssertEqual(shown.statusMark, refused, problem)
            XCTAssertFalse(shown.isConnected, problem)
        }
        let ends: StatusColour = try mark(of: "savedTokenEnds")
        let written: ISO8601DateFormatter = ISO8601DateFormatter()
        for days in [-3.0, 10.0] {
            let endsOn: String = written.string(from: Date(timeIntervalSinceNow: days * 86_400))
            let shown: DeployTokenRows = rows(answer: "accepted", endsOn: endsOn, problem: nil)
            XCTAssertEqual(shown.statusMark, ends, endsOn)
            XCTAssertFalse(shown.isConnected, endsOn)
        }
        let works: DeployTokenRows = rows(answer: "accepted", endsOn: nil, problem: nil)
        XCTAssertNil(works.statusMark)
        XCTAssertTrue(works.isConnected)
        XCTAssertNil(rows(answer: "unheard", endsOn: nil, problem: nil).statusMark)
        let source: String = try AccessibilityNamesTests.source("Views/Settings/DeployTokenRows.swift")
        XCTAssertTrue(source.contains("StatusColour.sentence(panel.statusLine(), wornAs: statusMark)"))
        XCTAssertTrue(source.contains(".foregroundStyle(statusStyle)"))
    }

    private func rows(answer: String, endsOn: String?, problem: String?) -> DeployTokenRows {
        let panel: DeployTokenPanel = DeployTokenPanel(destination: .cloudflare)
        panel.states = DeployTokenStates()
        panel.settings = AppSettings(store: TestDefaults.makeStore())
        panel.status = .answered(DeployTokenAnswer(
            saved: true, answer: answer, endsOn: endsOn, problem: problem, unreachable: []
        ))
        return DeployTokenRows(panel: panel)
    }

    /// One view draws both notices about an account, and each asks for its
    /// own mark.
    func testTheAccountsNoticeIsRedAndTheCustomDomainsKeepsItsTriangle() throws {
        XCTAssertEqual(try mark(of: "deployNeedsTheAccount"), .blocking)
        XCTAssertEqual(try mark(of: "customDomainNotValid"), .warning)
        let source: String = try AccessibilityNamesTests.source("Views/Section/SectionDetailDeployAccount.swift")
        XCTAssertTrue(source.contains("mark: .blocking,\n                title: need.title"))
        XCTAssertTrue(source.contains("mark: .warning,\n                title: DeployAccountWording.customAddressTitle("))
        try assertTheMark("Image(systemName: mark.symbolName)", wears: "mark.style", in: source)
    }

    func testAFolderThatCouldNotBeGotReadyIsRed() throws {
        XCTAssertEqual(try mark(of: "folderNotReady"), .blocking)
        let source: String = try AccessibilityNamesTests.source("Views/ToolchainReadinessNoticeView.swift")
        try assertTheMark(
            "Image(systemName: StatusColour.blocking.filledSymbolName)", wears: "StatusColour.blocking.style", in: source
        )
        XCTAssertFalse(source.contains("StatusColour.warning"))
    }

    func testTheAssistantsFailuresAreRed() throws {
        XCTAssertEqual(try mark(of: "assistantFailed"), .blocking)
        let source: String = try AccessibilityNamesTests.source("Views/Assist/AssistWindowView.swift")
        XCTAssertTrue(source.contains("note.isProblem ? StatusColour.blocking.symbolName : \"clock.arrow.circlepath\""))
        XCTAssertTrue(source.contains("note.isProblem ? AnyShapeStyle(StatusColour.blocking.style)"))
        XCTAssertTrue(source.contains(
            "Label(entry.text, systemImage: StatusColour.blocking.symbolName)\n                    .foregroundStyle(StatusColour.blocking.style)"
        ))
        XCTAssertFalse(source.contains("StatusColour.warning"))
        XCTAssertFalse(source.contains("exclamationmark.triangle"))
    }

    // MARK: - Tests: the folder that went away, and a change left part way (278.3, 278.5)

    func testADeployedFolderThatWentAwayIsOnlyGoodToKnow() throws {
        let row: [String: Any] = try XCTUnwrap(try kinds()["deployedFolderGone"])
        XCTAssertEqual(row["mark"] as? String, "goodToKnow")
        let source: String = try AccessibilityNamesTests.source("Views/Section/DeployedFolderNoticeView.swift")
        try assertTheMark("Image(systemName: isShowing ? \"safari\" : \"info.circle\")", wears: ".secondary", in: source)
        XCTAssertFalse(source.contains("exclamationmark"))
    }

    func testAChangeLeftPartWayWearsTheTriangle() throws {
        XCTAssertEqual(try mark(of: "changeLeftPartWay"), .warning)
        let source: String = try AccessibilityNamesTests.source("Views/Section/ChangeLeftPartWayNoticeView.swift")
        try assertTheMark(
            "Image(systemName: StatusColour.warning.symbolName)", wears: "StatusColour.warning.style", in: source
        )
    }

    // MARK: - Tests: a whole part of Plantoir that cannot be shown (288.5)

    /// Unit Plans and The Map wear the red circle, from the one view that
    /// draws both. Help's message is a PC's: a Mac has no Help window of its
    /// own (`plantoirHelp`).
    func testAPartThatCannotBeShownWearsTheRedCircle() throws {
        XCTAssertEqual(try mark(of: "unitPlansCannotBeShown"), .blocking)
        XCTAssertEqual(try mark(of: "mapCannotBeShown"), .blocking)
        let help: [String: Any] = try XCTUnwrap(try kinds()["helpCannotBeShown"])
        XCTAssertEqual(help["appliesOn"] as? [String], ["windows"])
        let shared: String = try AccessibilityNamesTests.source("Views/Helpers/CannotBeShownView.swift")
        try assertTheMark(
            "Image(systemName: StatusColour.blocking.filledSymbolName)", wears: "StatusColour.blocking.style", in: shared
        )
        XCTAssertFalse(shared.contains("exclamationmark"))
    }

    /// Both tabs ask for that view, and a tab where nothing is wrong keeps
    /// its own picture.
    func testBothTabsAskForTheOneViewAndAnEmptyTabKeepsItsPicture() throws {
        let planning: String = try AccessibilityNamesTests.source("Views/Planning/PlanningTabView.swift")
        XCTAssertTrue(planning.contains("CannotBeShownView(\n                    title: PlanningWording.cannotShowTitle,"))
        XCTAssertTrue(planning.contains("Label(PlanningWording.emptyTitle, systemImage: \"calendar\")"))
        XCTAssertFalse(planning.contains("exclamationmark"))
        let coverage: String = try AccessibilityNamesTests.source("Views/Section/CoverageTabView.swift")
        XCTAssertTrue(coverage.contains("CannotBeShownView(\n                    title: CoverageTabWording.cannotShowTitle,"))
        XCTAssertTrue(coverage.contains("Label(CoverageTabWording.emptyTitle, systemImage: \"map\")"))
    }

    // MARK: - Functions

    /// A mark beside words is drawn once, in its colour, and hidden from
    /// VoiceOver, which hears the words.
    private func assertTheMark(
        _ image: String, wears style: String, in source: String, file: StaticString = #filePath, line: UInt = #line
    ) throws {
        XCTAssertEqual(AccessibilityNamesTests.count(of: image, in: source), 1, image, file: file, line: line)
        XCTAssertEqual(AccessibilityNamesTests.count(
            of: image, followedWithin: 90, by: ".foregroundStyle(\(style))", in: source
        ), 1, "\(image) wears another colour", file: file, line: line)
        XCTAssertEqual(AccessibilityNamesTests.count(
            of: image, followedWithin: 220, by: ".accessibilityHidden(true)", in: source
        ), 1, "VoiceOver reads \(image)", file: file, line: line)
    }
}

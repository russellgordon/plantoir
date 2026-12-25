import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A change that could not be saved, with nothing changed, is said by the
/// system's own alert over its sheet, which stays as it was (rulings 219.1
/// and 221.1): the real sheets, off the displays, with real keys pressed on
/// the real alert. `SaveThatStoppedTests` and `RollOverLastStepTests` check
/// when a change stops and why; this checks what the teacher then sees.
///
/// MUST FAIL with the alert's going read as Cancel, with a second stop that
/// says nothing, and with the sheet emptied behind the alert.
@MainActor
final class StoppedChangeAlertTests: XCTestCase {

    // MARK: - Types

    /// How often each of a sheet's two ways on was taken.
    final class Presses {

        // MARK: - Stored properties

        var leaves: Int = 0
        var tries: Int = 0

        /// Closes the sheet, as the window's Cancel does.
        var closeTheSheet: () -> Void = {
        }
    }

    /// A section being deployed, its Unit 1, Day 2 hidden first and its front
    /// page, locked, still showing it.
    struct LeftAtDeploy {

        // MARK: - Stored properties

        let workspace: WorkspaceModel
        let run: SectionDeployRun
        let behind: FrontPageStillShows
        let frontPage: URL
        let hiddenPage: URL

        /// What the hidden page held before it was hidden.
        let hiddenPageBefore: Data
    }

    // MARK: - Stored properties

    private var roots: [URL] = []
    private var hosts: [SheetHost] = []
    private var lockedPages: [URL] = []

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "stopped-change-trail")
    }

    override func tearDown() async throws {
        for host in hosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        for page in lockedPages {
            try? RollOverLastStepTests.putRight(page)
        }
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
    }

    // MARK: - Helpers

    private func made(surface: AssistToolRunner.Surface = .menu) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        return made
    }

    private func host(_ content: some View) -> SheetHost {
        let host: SheetHost = SheetHost(content)
        hosts.append(host)
        return host
    }

    private func lock(_ page: URL) throws {
        lockedPages.append(page)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
    }

    private func aFrontPageLeftAtDeploy() async throws -> LeftAtDeploy {
        let made: AssistFixture.Made = try made()
        for number in 1...2 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: "true", date: "2026-09-1\(number)", body: "Body.", in: made.course
            )
        }
        let page: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-12T07:00:00.000-0400\n---\n\n![[Unit 1, Day 2]]\n"
            .write(to: page, atomically: true, encoding: .utf8)
        try lock(page)
        let hiddenPage: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        let hiddenPageBefore: Data = try Data(contentsOf: hiddenPage)
        let hidden: AssistToolOutcome = await AssistFixture.run(
            "unpublish_pages", with: ["pages": ["Unit 1, Day 2"]], on: made.runner
        )
        let behind: FrontPageStillShows = try XCTUnwrap(hidden.frontPageStillShows, hidden.summary)

        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = made.root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        let run: SectionDeployRun = SectionRuns.shared.deploy(folder: made.root, courseCode: "ICS3U", sectionNumber: 1)
        run.isPreparing = true
        run.keepTheFrontPage(leftBehind: behind, aDeployFollows: true)
        return LeftAtDeploy(
            workspace: workspace, run: run, behind: behind, frontPage: page,
            hiddenPage: hiddenPage, hiddenPageBefore: hiddenPageBefore
        )
    }

    /// A front page left at Deploy that cannot be read as the deploy ends,
    /// over the page of its section: nothing is said, and it is kept.
    private func aDeployEndsWithAFrontPageThatCannotBeRead(_ left: LeftAtDeploy) async throws -> SheetHost {
        try RollOverLastStepTests.putRight(left.frontPage)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: left.frontPage.path)
        let shown: SheetHost = host(CourseFolderNotOpenedTests.Page(workspace: left.workspace, previewRunner: ScriptRunner()))
        left.workspace.window = shown.window
        await shown.settle()
        left.run.isPreparing = false
        left.run.noteTheDeployIsOver()
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "said of a front page that could not be read")
        XCTAssertEqual(left.run.frontPageToShow, left.behind, "dropped, though the front page could not be read")
        return shown
    }

    /// Turns the run loop, and lets the main actor's own work run, until
    /// `condition` holds. The bound is a failure's, never a settling time.
    private func until(_ host: SheetHost, _ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !condition() && Date() < end {
            await host.settle(turns: 1)
        }
        return condition()
    }

    /// The alert over the host's sheet, once it is up and its buttons have
    /// their keys.
    private func alert(over host: SheetHost, _ what: String) async throws -> NSWindow {
        let isUp: Bool = await until(host) {
            guard let alert = host.sheet?.attachedSheet else {
                return false
            }
            for button in StoppedChangeAlertTests.buttons(in: alert) {
                if button.keyEquivalent == "\r" {
                    return true
                }
            }
            return false
        }
        XCTAssertTrue(isUp, what + ": no alert over the sheet")
        return try XCTUnwrap(host.sheet?.attachedSheet, what + ": no alert over the sheet")
    }

    static func views(in window: NSWindow) -> [NSView] {
        var found: [NSView] = []
        var waiting: [NSView] = []
        if let content = window.contentView {
            waiting.append(content)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if !view.isHidden {
                found.append(view)
                waiting.append(contentsOf: view.subviews)
            }
        }
        return found
    }

    static func buttons(in window: NSWindow) -> [NSButton] {
        var found: [NSButton] = []
        for view in views(in: window) {
            if let button = view as? NSButton, !button.title.isEmpty {
                found.append(button)
            }
        }
        return found
    }

    /// Each button's title and its key.
    static func keys(in window: NSWindow) -> [String: String] {
        var keys: [String: String] = [:]
        for button in buttons(in: window) {
            keys[button.title] = button.keyEquivalent
        }
        return keys
    }

    /// The same for the alert over a host's sheet; none while it is not up.
    static func keysOverTheSheet(of host: SheetHost) -> [String: String] {
        guard let alert = host.sheet?.attachedSheet else {
            return [:]
        }
        return keys(in: alert)
    }

    /// Everything the alert says, but for its buttons.
    static func words(in window: NSWindow) -> [String] {
        var words: [String] = []
        for view in views(in: window) {
            if let field = view as? NSTextField, !field.stringValue.isEmpty {
                words.append(field.stringValue)
            }
        }
        return words
    }

    private func press(_ characters: String, code: UInt16, in window: NSWindow) throws {
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
            windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters,
            isARepeat: false, keyCode: code
        ))
        if !window.performKeyEquivalent(with: event) {
            window.sendEvent(event)
        }
    }

    private func pressReturn(in window: NSWindow) throws {
        try press("\r", code: 36, in: window)
    }

    private func pressEscape(in window: NSWindow) throws {
        try press("\u{1b}", code: 53, in: window)
    }

    static func stopped(outcome stopped: SaveThatStopped) -> AssistToolOutcome {
        return AssistToolOutcome(
            summary: stopped.asSentences, detail: stopped.asSentences, shouldContinue: false, saveStopped: stopped
        )
    }

    static let aPage: SaveThatStopped = SaveThatStopped(
        title: "Unit 3 was not published.",
        row: FactsQuestionRow(label: "Could not be saved", value: "Unit 3, Day 2")
    )

    /// Publish Pages…, at a plan of two pages.
    private func publishPagesAtItsPlan() throws -> SectionVerbSheetModel {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: try made().course, sectionNumber: 1,
            title: AssistWording.menuPublishPagesTitle(course: "ICS3U", section: "1"), item: .publishPages
        )
        var rows: [AssistPlanTable.Row] = []
        for day in 1...2 {
            rows.append(AssistPlanTable.Row(
                position: day, title: "Unit 3, Day \(day)", folder: "All Classes",
                change: .willBecomeVisible, whatChanges: "will be visible"
            ))
        }
        model.show(planned: AssistToolOutcome.planned(
            "", plan: "the plan", table: AssistPlanTable(summary: "Two pages.", rows: rows, notes: [])
        ))
        return model
    }

    // MARK: - Tests: the words

    /// The four forms, each paragraph from the model: the row as a line, how
    /// to put it right, a full disk, and another change, which never says
    /// that nothing was changed.
    func testTheFourFormsOfWords() throws {
        let locked: SaveThatStopped = SaveThatStopped(
            title: "t", row: FactsQuestionRow(label: "Could not be saved", value: "Unit 3, Day 2"), problem: .locked
        )
        let full: SaveThatStopped = SaveThatStopped(title: "t", row: nil, diskIsFull: true)
        let waiting: SaveThatStopped = SaveThatStopped(
            title: "Unit 3 could not be published because another change to ICS3U is still being made.",
            row: nil, isForAnotherChange: true
        )
        let nothing: String = "Nothing was changed."
        XCTAssertEqual(StoppedChange(StoppedChangeAlertTests.aPage).title, "Unit 3 was not published.")
        XCTAssertEqual(
            StoppedChange(StoppedChangeAlertTests.aPage).paragraphs, [nothing, "Could not be saved: Unit 3, Day 2"]
        )
        XCTAssertEqual(StoppedChange(locked).paragraphs, [nothing, AssistWording.rollOverPageLocked("Unit 3, Day 2")])
        XCTAssertEqual(StoppedChange(full).paragraphs, [nothing, SaveThatStopped.Wording.diskIsFull])
        XCTAssertEqual(StoppedChange(waiting).title, waiting.title)
        XCTAssertEqual(StoppedChange(waiting).paragraphs, [RefusedForAnotherChange.waitAMoment])
        for form in [locked, full, waiting, StoppedChangeAlertTests.aPage] {
            for paragraph in StoppedChange(form).paragraphs {
                XCTAssertFalse(paragraph.contains("ask again"), paragraph)
            }
        }
    }

    /// No sheet draws a stopped change by hand, or says an assistant's
    /// sentences, which end "ask again"; and the window gives Try Again its
    /// work.
    func testOneAlertSaysItAndNoSheetDrawsIt() throws {
        let sheets: [String] = [
            "Views/Section/SectionVerbSheet.swift", "Views/Section/LinksChecklistSheet.swift",
            "Views/Section/StartOfYearSheet.swift",
        ]
        for file in UserFacingLabelWordsTests.swiftFiles(under: TextFieldStyleScanTests.viewsURL()) {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            XCTAssertFalse(code.contains(".asSentences"), file.lastPathComponent)
            XCTAssertFalse(code.contains(".howToPutItRight"), file.lastPathComponent)
            if file.lastPathComponent != "StoppedChangeAlert.swift" {
                XCTAssertFalse(code.contains("rollOverStoppedTitle"), file.lastPathComponent)
            }
        }
        for sheet in sheets {
            let file: URL = AlertLookTests.appFolder().appendingPathComponent(sheet)
            let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
            XCTAssertEqual(code.components(separatedBy: ".stoppedChangeAlert(").count, 2, sheet)
        }
        let window: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Section/SectionDetailView.swift")
        XCTAssertTrue(try String(contentsOf: window, encoding: .utf8).contains("tryAgain: { tryAgain(model) }"))
    }

    // MARK: - Tests: the alert over each sheet

    /// Publish Pages…: the alert over the plan; Return tries again and is not
    /// Cancel; the same stop again is said again; Escape closes both.
    func testThePlanStaysBehindTheAlertAndASecondStopIsSaidAgain() async throws {
        let model: SectionVerbSheetModel = try publishPagesAtItsPlan()
        let presses: Presses = Presses()
        let shown: SheetHost = host(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                presses.leaves += 1
                presses.closeTheSheet()
            },
            tryAgain: {
                presses.tries += 1
                // Stopped again at once, by the same page.
                model.show(finished: StoppedChangeAlertTests.stopped(outcome: StoppedChangeAlertTests.aPage))
            }
        ))
        presses.closeTheSheet = { shown.presentation.isShown = false }
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2)
        model.stage = .working
        model.show(finished: StoppedChangeAlertTests.stopped(outcome: StoppedChangeAlertTests.aPage))

        let first: NSWindow = try await alert(over: shown, "the first stop")
        XCTAssertEqual(model.stage, .planned)
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2, "the plan is not behind the alert")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("Unit 3 was not published."), words)
        XCTAssertTrue(words.contains("Nothing was changed.\n\nCould not be saved: Unit 3, Day 2"), words)
        XCTAssertNotNil(AlertIconShownTests.icon(in: first), "no icon")

        try pressReturn(in: first)
        let triedAgain: Bool = await until(shown) { return presses.tries == 1 }
        XCTAssertTrue(triedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "the second stop")
        XCTAssertEqual(presses.leaves, 0, "Try Again was read as Cancel")
        XCTAssertEqual(shown.tables().first?.numberOfRows, 2, "the plan is not behind the second alert")

        try pressEscape(in: second)
        let left: Bool = await until(shown) { return presses.leaves == 1 && shown.sheet == nil }
        XCTAssertTrue(left, "Escape did not leave")
        XCTAssertEqual(presses.tries, 1)
        XCTAssertEqual(presses.leaves, 1)
    }

    /// The pages were published and the front page is locked (#1175): the
    /// alert is over the publish's own answer; Return tries the front page
    /// again; Escape is Done, which leaves the answer to be read.
    func testAFrontPageLeftBehindIsSaidOverTheAnswer() async throws {
        let model: SectionVerbSheetModel = try publishPagesAtItsPlan()
        let behind: FrontPageStillShows = FrontPageStillShows(
            change: .severalPublished, stillShows: "Unit 3, Day 1", problem: .locked,
            courseCode: "ICS3U", sectionNumber: 1
        )
        let presses: Presses = Presses()
        let shown: SheetHost = host(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                presses.leaves += 1
            },
            tryAgain: {
                presses.tries += 1
                Task { @MainActor in
                    await model.tryTheFrontPageAgain(behind) {
                        return .behind(behind)
                    }
                }
            }
        ))
        model.stage = .working
        model.show(finished: AssistToolOutcome(
            summary: "Published 3 pages.", detail: "", shouldContinue: false, frontPageStillShows: behind
        ))
        let first: NSWindow = try await alert(over: shown, "the front page")
        XCTAssertEqual(model.stage, .finished)
        XCTAssertEqual(model.body, "Published 3 pages.")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Done": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("The section’s front page still shows “Unit 3, Day 1”."), words)
        XCTAssertTrue(words.contains(behind.paragraphsUnderTheTitle.joined(separator: "\n\n")), words)
        XCTAssertFalse(words.contains("Nothing was changed."), words)
        XCTAssertNotNil(AlertIconShownTests.icon(in: first), "no icon")

        try pressReturn(in: first)
        let triedAgain: Bool = await until(shown) { return presses.tries == 1 && model.stoppedChange != nil }
        XCTAssertTrue(triedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "the front page again")
        try pressEscape(in: second)
        let gone: Bool = await until(shown) { return model.stoppedChange == nil && shown.sheet?.attachedSheet == nil }
        XCTAssertTrue(gone, "Done did not put the alert away")
        XCTAssertNotNil(shown.sheet, "Done closed the answer")
        XCTAssertEqual(presses.leaves, 0)
        XCTAssertEqual(model.stage, .finished)
        XCTAssertEqual(model.body, "Published 3 pages.")
    }

    /// Get Ready is done and the front page is locked (ruling 223.4): the
    /// alert is over its answer; Return tries the front page again; Escape is
    /// Done, which leaves the answer to be read.
    func testGetReadysAnswerStaysUnderTheFrontPagesAlert() async throws {
        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try made(surface: .mcp)
        _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
        let last: String = try XCTUnwrap((year["expectDraft"] as? [String])?.first)
        let page: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-20T07:00:00.000-0400\n---\n![[\(last)]]\n"
            .write(to: page, atomically: true, encoding: .utf8)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        let shown: SheetHost = host(StartOfYearSheet(model: model))
        try lock(page)
        await model.goAhead()
        let first: NSWindow = try await alert(over: shown, "Get Ready's front page")
        let firstStop: StoppedChange = try XCTUnwrap(model.stoppedChange)
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Done": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("The section’s front page still shows “\(last)”."), words)
        XCTAssertTrue(words.contains(firstStop.paragraphs.joined(separator: "\n\n")), words)

        try pressReturn(in: first)
        let stoppedAgain: Bool = await until(shown) { return model.stoppedChange != nil && model.stoppedChange != firstStop }
        XCTAssertTrue(stoppedAgain, "Return did not try again")
        try pressEscape(in: try await alert(over: shown, "the front page again"))
        let gone: Bool = await until(shown) { return model.stoppedChange == nil && shown.sheet?.attachedSheet == nil }
        XCTAssertTrue(gone, "Done did not put the alert away")
        XCTAssertNotNil(shown.sheet, "Done closed the answer")
        guard case .done = model.stage else {
            return XCTFail("the answer is gone: \(model.stage)")
        }
    }

    /// Classes unticked at Deploy were hidden and the front page is locked
    /// (#1175): said over the section once its deploy is over, never while it
    /// runs; Try Again with the page still locked says it again; Done puts it
    /// away for good.
    func testTheFrontPageLeftBehindAtDeployIsSaidOnceTheDeployIsOver() async throws {
        let left: LeftAtDeploy = try await aFrontPageLeftAtDeploy()
        let workspace: WorkspaceModel = left.workspace
        let run: SectionDeployRun = left.run
        let shown: SheetHost = host(CourseFolderNotOpenedTests.Page(workspace: workspace, previewRunner: ScriptRunner()))
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "said while the section is being deployed")

        run.isPreparing = false
        run.noteTheDeployIsOver()
        let first: NSWindow = try await alert(over: shown, "after the deploy")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Done": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("The section’s front page still shows “Unit 1, Day 2”."), words)
        XCTAssertTrue(words.contains("The page was hidden, but the front page is locked."), words)
        XCTAssertNil(run.frontPageToShow, "it would be said twice")

        try pressReturn(in: first)
        let saidAgain: Bool = await until(shown) {
            guard let now = shown.sheet?.attachedSheet else {
                return false
            }
            return now !== first
        }
        XCTAssertTrue(saidAgain, "still locked, and Try Again said nothing")
        let second: NSWindow = try await alert(over: shown, "after Try Again")
        try pressEscape(in: second)
        let gone: Bool = await until(shown) { return shown.sheet?.attachedSheet == nil }
        XCTAssertTrue(gone, "Done did not put the alert away")
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "said again after Done")
    }

    /// The two questions the window asks before it puts anything else up know
    /// of both: a front page left behind at Deploy (#1175), and the versions
    /// of several pages another program saved (#1068). MUST FAIL with either
    /// taken out of either.
    func testNothingGoesOverTheFrontPagesAlertOrTheVersionsKept() throws {
        let verbs: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift"
        ))
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        ))
        let isUp: String = try DeployAsksAboutLaterClassesTests.body(of: "    var somethingIsUpOnThisWindow: Bool", in: verbs)
        let waits: String = try DeployAsksAboutLaterClassesTests.body(of: "    func showAnythingWaiting(", in: view)
        for (name, question) in [("somethingIsUpOnThisWindow", isUp), ("showAnythingWaiting", waits)] {
            for shown in ["frontPageLeftAtDeploy != nil", "versionsKept != nil", "anotherProgramsChange != nil"] {
                XCTAssertTrue(question.contains("|| " + shown), name + " does not ask: " + shown)
            }
        }
    }

    /// The hide was undone before the message could be said: the front page
    /// shows the right class again, so nothing is said, then or later.
    func testAFrontPageLeftAtDeployIsNotSaidOnceTheHideIsUndone() async throws {
        let left: LeftAtDeploy = try await aFrontPageLeftAtDeploy()
        let shown: SheetHost = host(CourseFolderNotOpenedTests.Page(workspace: left.workspace, previewRunner: ScriptRunner()))
        await shown.settle()
        try left.hiddenPageBefore.write(to: left.hiddenPage)
        left.run.isPreparing = false
        left.run.noteTheDeployIsOver()
        let looked: Bool = await until(shown) { return left.run.frontPageLeftBehind == nil }
        XCTAssertTrue(looked, "still kept, though it is no longer true")
        await shown.settle()
        XCTAssertNil(shown.sheet?.attachedSheet, "said, though the hide was undone")
    }

    /// The front page could not be read as the deploy ended: the message is
    /// kept, and said when the window next comes to the front.
    func testAFrontPageThatCannotBeReadIsSaidWhenTheWindowComesToTheFront() async throws {
        let left: LeftAtDeploy = try await aFrontPageLeftAtDeploy()
        let shown: SheetHost = try await aDeployEndsWithAFrontPageThatCannotBeRead(left)
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: left.frontPage.path)
        NotificationCenter.default.post(name: NSWindow.didBecomeKeyNotification, object: shown.window)
        _ = try await alert(over: shown, "the window in front again")
        XCTAssertNil(left.run.frontPageToShow, "it would be said twice")
    }

    /// The same, said when the section is next shown.
    func testAFrontPageThatCannotBeReadIsSaidWhenTheSectionIsShownAgain() async throws {
        let left: LeftAtDeploy = try await aFrontPageLeftAtDeploy()
        let first: SheetHost = try await aDeployEndsWithAFrontPageThatCannotBeRead(left)
        first.close()
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: left.frontPage.path)
        let again: SheetHost = host(CourseFolderNotOpenedTests.Page(workspace: left.workspace, previewRunner: ScriptRunner()))
        _ = try await alert(over: again, "the section shown again")
        XCTAssertNil(left.run.frontPageToShow, "it would be said twice")
    }

    /// Another change still being made: its own sentence is the title, and
    /// nothing says that nothing was changed.
    func testAnotherChangeIsSaidByTheAlertToo() async throws {
        let model: SectionVerbSheetModel = try publishPagesAtItsPlan()
        let shown: SheetHost = host(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}))
        model.show(finished: StoppedChangeAlertTests.stopped(outcome: SaveThatStopped(
            title: "Unit 3 could not be published because another change to ICS3U is still being made.",
            row: nil, isForAnotherChange: true
        )))
        let words: String = StoppedChangeAlertTests.words(in: try await alert(over: shown, "another change")).joined(separator: "|")
        XCTAssertTrue(words.contains("because another change to ICS3U is still being made."), words)
        XCTAssertTrue(words.contains(RefusedForAnotherChange.waitAMoment), words)
        XCTAssertFalse(words.contains("Nothing was changed."), words)
    }

    /// A class added at once was shown no plan: its choice is behind the
    /// alert.
    func testAChangeWithNoPlanGoesBackToItsChoice() throws {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .addClass, course: try made().course, sectionNumber: 1, title: "Add Class", item: .addClass
        )
        model.stage = .working
        model.show(finished: StoppedChangeAlertTests.stopped(outcome: StoppedChangeAlertTests.aPage))
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertNotNil(model.stoppedChange)
        model.show(finished: AssistToolOutcome.refused("Another sentence."))
        XCTAssertEqual(model.stage, .finished)
        XCTAssertNil(model.stoppedChange)
    }

    /// Roll Over: Done and Try Again, over its last step.
    func testRollOverSaysItOverItsLastStep() async throws {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: try made().course, sectionNumber: 1,
            title: AssistWording.menuRollOverTitle(course: "ICS3U", section: "1"), item: .rollOverToANewYear
        )
        let table: ReDateTable = ReDateTable(
            sentences: ["1 class changes date."],
            rows: [ReDateTable.Row(position: 0, title: "Unit 1, Day 1", dateNow: "2025-09-08", newDate: "2026-09-08", why: "")],
            note: ""
        )
        model.show(planned: AssistToolOutcome.planned("", plan: "", reDateTable: table, otherChanges: []))
        let shown: SheetHost = host(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}))
        let stop: RollOverLastStep.Stop = RollOverLastStep.Stop(record: .publishedPages)
        model.show(finished: AssistToolOutcome(summary: "s", detail: "", shouldContinue: false, rollOverStoppedAt: stop))
        let alert: NSWindow = try await alert(over: shown, "Roll Over")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["Done": "\u{1b}", "Try Again": "\r"])
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("ICS3U Section 1 was not rolled over. Nothing was changed."), words)
        XCTAssertTrue(words.contains(stop.paragraphs(noun: .class).joined(separator: "\n\n")), words)
        XCTAssertEqual(shown.tables().first?.numberOfRows, 1, "the last step is not behind the alert")
    }

    /// The links checklist with a page really locked: Return tries again and
    /// is stopped again, the ticks behind it all the while; Escape closes the
    /// alert and the checklist.
    func testTheLinksChecklistKeepsItsTicksBehindTheAlert() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let made: AssistFixture.Made = try made()
        _ = try LinksChecklistTests.layOut(testCase, made: made)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        model.ticked = ["Concepts/Glossary"]
        try lock(made.course.directoryURL.appendingPathComponent("Concepts/Glossary.md"))
        let shown: SheetHost = host(LinksChecklistSheet(model: model))
        let heightBefore: CGFloat = try XCTUnwrap(shown.sheet).frame.height
        await model.publish()
        let first: NSWindow = try await alert(over: shown, "the links checklist")
        let firstStop: StoppedChange = try XCTUnwrap(model.stoppedChange)
        XCTAssertTrue(StoppedChangeAlertTests.words(in: first).joined().contains("“Glossary” is locked."))
        XCTAssertEqual(try XCTUnwrap(shown.sheet).frame.height, heightBefore, accuracy: 1, "the list is not behind the alert")
        XCTAssertEqual(model.ticked, ["Concepts/Glossary"])

        try pressReturn(in: first)
        let stoppedAgain: Bool = await until(shown) { return model.stoppedChange != nil && model.stoppedChange != firstStop }
        XCTAssertTrue(stoppedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "the links checklist's second stop")
        XCTAssertNotNil(shown.sheet, "Try Again closed the checklist")
        try pressEscape(in: second)
        let closed: Bool = await until(shown) { return shown.sheet == nil }
        XCTAssertTrue(closed, "Escape left the checklist open")
    }

    /// Get Ready for the Start of the Year, the same; its other alert still
    /// shows once this one has gone.
    func testGetReadyKeepsItsPlanBehindTheAlert() async throws {
        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try made(surface: .mcp)
        let laidOut: [String: URL] = try StartOfYearTests.layOut(
            try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course
        )
        let planned: String = try XCTUnwrap((year["expectDraft"] as? [String])?.first)
        let page: URL = try XCTUnwrap(laidOut[planned])
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        let shown: SheetHost = host(StartOfYearSheet(model: model))
        let rows: Int = try XCTUnwrap(shown.tables().first).numberOfRows
        try lock(page)
        await model.goAhead()
        let first: NSWindow = try await alert(over: shown, "Get Ready")
        let firstStop: StoppedChange = try XCTUnwrap(model.stoppedChange)
        XCTAssertEqual(shown.tables().first?.numberOfRows, rows, "the plan is not behind the alert")

        try pressReturn(in: first)
        let stoppedAgain: Bool = await until(shown) { return model.stoppedChange != nil && model.stoppedChange != firstStop }
        XCTAssertTrue(stoppedAgain, "Return did not try again")
        _ = try await alert(over: shown, "Get Ready's second stop")
        try RollOverLastStepTests.putRight(page)
        try pressReturn(in: try await alert(over: shown, "Get Ready's second stop"))
        let isReady: Bool = await until(shown) {
            if case .done = model.stage {
                return shown.sheet?.attachedSheet == nil
            }
            return false
        }
        XCTAssertTrue(isReady, "Try Again did not make it ready: \(model.stage)")
    }

    // MARK: - Tests: the backup that could not be saved (rulings 222.2, 223.1)

    static let notBackedUp: BackupStopped = BackupStopped(
        course: "ICS3U", notDone: .nothingChanged, error: CocoaError(.fileWriteOutOfSpace)
    )

    private func checkItSaysTheBackupStopped(
        _ alert: NSWindow, title: String = "ICS3U could not be backed up, so nothing was changed."
    ) {
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: [String] = StoppedChangeAlertTests.words(in: alert)
        XCTAssertTrue(words.contains(title), "\(words)")
        XCTAssertTrue(
            words.contains("Make sure your working folder is available and has free space, then try again."), "\(words)"
        )
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert), "no icon")
    }

    /// Roll Over: over its last step; Return tries again, Escape leaves.
    func testRollOverSaysTheBackupStoppedItOverItsLastStep() async throws {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: try made().course, sectionNumber: 1,
            title: AssistWording.menuRollOverTitle(course: "ICS3U", section: "1"), item: .rollOverToANewYear
        )
        let table: ReDateTable = ReDateTable(
            sentences: ["1 class changes date."],
            rows: [ReDateTable.Row(position: 0, title: "Unit 1, Day 1", dateNow: "2025-09-08", newDate: "2026-09-08", why: "")],
            note: ""
        )
        model.show(planned: AssistToolOutcome.planned("", plan: "", reDateTable: table, otherChanges: []))
        let stopped: AssistToolOutcome = AssistToolOutcome(
            summary: "s", detail: "", shouldContinue: false, backupStopped: StoppedChangeAlertTests.notBackedUp
        )
        let presses: Presses = Presses()
        let shown: SheetHost = host(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                presses.leaves += 1
                presses.closeTheSheet()
            },
            tryAgain: {
                presses.tries += 1
                model.show(finished: stopped)
            }
        ))
        presses.closeTheSheet = { shown.presentation.isShown = false }
        model.stage = .working
        model.show(finished: stopped)
        let first: NSWindow = try await alert(over: shown, "Roll Over")
        checkItSaysTheBackupStopped(first)
        XCTAssertEqual(model.stage, .planned)
        XCTAssertEqual(shown.tables().first?.numberOfRows, 1, "the last step is not behind the alert")
        try pressReturn(in: first)
        let triedAgain: Bool = await until(shown) { return presses.tries == 1 }
        XCTAssertTrue(triedAgain, "Return did not try again")
        try pressEscape(in: try await alert(over: shown, "Roll Over's second stop"))
        let left: Bool = await until(shown) { return presses.leaves == 1 && shown.sheet == nil }
        XCTAssertTrue(left, "Escape did not leave")
    }

    /// Add Class with no plan (ruling 223.2): the choice is behind the alert,
    /// Return tries again and Escape leaves.
    func testAddClassKeepsItsChoiceWhenTheBackupStopsIt() async throws {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .addClass, course: try made().course, sectionNumber: 1, title: "Add Class", item: .addClass
        )
        model.way = .inANewUnit
        let notMade: BackupStopped = BackupStopped(course: "ICS3U", notDone: .noPagesCreated, error: nil)
        let stopped: AssistToolOutcome = AssistToolOutcome(
            summary: "s", detail: "", shouldContinue: false, backupStopped: notMade
        )
        let presses: Presses = Presses()
        let shown: SheetHost = host(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                presses.leaves += 1
                presses.closeTheSheet()
            },
            tryAgain: {
                presses.tries += 1
                model.show(finished: stopped)
            }
        ))
        presses.closeTheSheet = { shown.presentation.isShown = false }
        model.stage = .working
        model.show(finished: stopped)
        let first: NSWindow = try await alert(over: shown, "Add Class")
        checkItSaysTheBackupStopped(first, title: "ICS3U could not be backed up, so no pages were created.")
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertEqual(model.way, .inANewUnit, "the choice is not behind the alert")
        try pressReturn(in: first)
        let triedAgain: Bool = await until(shown) { return presses.tries == 1 }
        XCTAssertTrue(triedAgain, "Return did not try again")
        try pressEscape(in: try await alert(over: shown, "Add Class's second stop"))
        let left: Bool = await until(shown) { return presses.leaves == 1 && shown.sheet == nil }
        XCTAssertTrue(left, "Escape did not leave")
    }

    /// Another change still being made stops Add Class (ruling 223.10): its
    /// sentence, the wait and nothing else; the choice is behind the alert
    /// after Try Again too, and Escape leaves.
    func testAddClassKeepsItsChoiceWhenAnotherChangeStopsIt() async throws {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .addClass, course: try made().course, sectionNumber: 1, title: "Add Class", item: .addClass
        )
        model.way = .inANewUnit
        let sentence: String = "The class could not be added because another change to ICS3U is still being made."
        let stopped: SaveThatStopped = try XCTUnwrap(SaveThatStopped.from(
            JournaledStepError.anotherChangeIsUnderWay, change: .added(count: 1), course: "ICS3U",
            workingFolder: URL(fileURLWithPath: "/")
        ))
        let presses: Presses = Presses()
        let shown: SheetHost = host(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                presses.leaves += 1
                presses.closeTheSheet()
            },
            tryAgain: {
                presses.tries += 1
                model.show(finished: StoppedChangeAlertTests.stopped(outcome: stopped))
            }
        ))
        presses.closeTheSheet = { shown.presentation.isShown = false }
        model.stage = .working
        model.show(finished: StoppedChangeAlertTests.stopped(outcome: stopped))
        let first: NSWindow = try await alert(over: shown, "Add Class")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: first), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: [String] = StoppedChangeAlertTests.words(in: first)
        XCTAssertTrue(words.contains(sentence), "\(words)")
        XCTAssertTrue(words.contains(RefusedForAnotherChange.waitAMoment), "\(words)")
        XCTAssertFalse(words.joined().contains("Nothing was changed."), "\(words)")
        XCTAssertFalse(words.joined().contains("was not added"), "\(words)")
        XCTAssertEqual(model.stage, .choosing)
        try pressReturn(in: first)
        let triedAgain: Bool = await until(shown) { return presses.tries == 1 }
        XCTAssertTrue(triedAgain, "Return did not try again")
        let second: NSWindow = try await alert(over: shown, "Add Class's second stop")
        XCTAssertEqual(model.way, .inANewUnit, "the choice is not behind the alert")
        try pressEscape(in: second)
        let left: Bool = await until(shown) { return presses.leaves == 1 && shown.sheet == nil }
        XCTAssertTrue(left, "Escape did not leave")
    }

    /// Links to Hidden Pages: the ticks are behind the alert, and Return
    /// publishes them once a copy can be saved.
    func testTheLinksChecklistKeepsItsTicksWhenTheBackupStopsIt() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let made: AssistFixture.Made = try made()
        _ = try LinksChecklistTests.layOut(testCase, made: made)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        model.ticked = ["Concepts/Glossary"]
        let copyMaker: @MainActor (Course, URL, BackupOccasion) async throws -> URL = LinksChecklistPublisher.copyMaker
        defer { LinksChecklistPublisher.copyMaker = copyMaker }
        LinksChecklistPublisher.copyMaker = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteOutOfSpace)
        }
        let shown: SheetHost = host(LinksChecklistSheet(model: model))
        let heightBefore: CGFloat = try XCTUnwrap(shown.sheet).frame.height
        await model.publish()
        let first: NSWindow = try await alert(over: shown, "the links checklist")
        checkItSaysTheBackupStopped(first)
        XCTAssertEqual(try XCTUnwrap(shown.sheet).frame.height, heightBefore, accuracy: 1, "the list is not behind the alert")
        XCTAssertEqual(model.ticked, ["Concepts/Glossary"])
        LinksChecklistPublisher.copyMaker = copyMaker
        try pressReturn(in: first)
        let isDone: Bool = await until(shown) {
            if case .done(let outcome) = model.stage {
                return outcome.publishedPlaces == ["Concepts/Glossary"]
            }
            return false
        }
        XCTAssertTrue(isDone, "Try Again did not publish the ticks: \(model.stage)")
    }

    /// Get Ready: the plan is behind the alert, and Return makes it ready
    /// once a backup can be saved.
    func testGetReadyKeepsItsPlanWhenTheBackupStopsIt() async throws {
        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try made(surface: .mcp)
        _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
        var copiesAskedFor: Int = 0
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            backUp: { course, folder, occasion in
                copiesAskedFor += 1
                if copiesAskedFor == 1 {
                    throw CocoaError(.fileWriteOutOfSpace)
                }
                return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
            },
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        let shown: SheetHost = host(StartOfYearSheet(model: model))
        let rows: Int = try XCTUnwrap(shown.tables().first).numberOfRows
        await model.goAhead()
        let first: NSWindow = try await alert(over: shown, "Get Ready")
        checkItSaysTheBackupStopped(first)
        XCTAssertEqual(shown.tables().first?.numberOfRows, rows, "the plan is not behind the alert")
        try pressReturn(in: first)
        let isReady: Bool = await until(shown) {
            if case .done = model.stage {
                return true
            }
            return false
        }
        XCTAssertTrue(isReady, "Try Again did not make it ready: \(model.stage)")
        XCTAssertEqual(copiesAskedFor, 2)
    }

    // MARK: - Tests: Rename of the unit word (rulings 224.3, 225.2 and 225.3)

    /// The box a new word is typed in.
    private func unitWordBox(in sheet: NSWindow) throws -> NSTextField {
        for view in StoppedChangeAlertTests.views(in: sheet) {
            if let field = view as? NSTextField, field.isEditable {
                return field
            }
        }
        return try XCTUnwrap(nil as NSTextField?, "no box in the Rename sheet")
    }

    /// Presses Return in the Rename sheet until its backup is asked for: the
    /// button waits for the look over the course's pages.
    private func pressRename(in shown: SheetHost, until isAskedFor: () -> Bool) async -> Bool {
        return await until(shown) {
            if isAskedFor() {
                return true
            }
            if let sheet = shown.sheet, sheet.attachedSheet == nil {
                try? pressReturn(in: sheet)
            }
            return isAskedFor()
        }
    }

    /// Rename of the unit word, stopped at its backup: a message of its own
    /// over the sheet. Escape goes back to the sheet with the word still in
    /// its box; Rename again makes the backup afresh, and a full disk says so;
    /// Try Again makes it afresh once more and renames.
    ///
    /// MUST FAIL with the sheet closed by Cancel, and with the red line back.
    func testCancelGoesBackToTheRenameSheetWithItsWord() async throws {
        let made: AssistFixture.Made = try made()
        var copiesAskedFor: Int = 0
        var renamedSentences: [String] = []
        let page: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        try Data("---\ntitle: Unit 1, Day 1\n---\n\nOne.\n".utf8).write(to: page)
        let shown: SheetHost = host(UnitWordRenameSheet(
            course: made.course,
            onRenamed: { (sentence: String) in
                renamedSentences.append(sentence)
            },
            backUp: { course, folder, occasion in
                copiesAskedFor += 1
                if copiesAskedFor == 1 {
                    throw NSError(
                        domain: NSPOSIXErrorDomain, code: Int(EIO), userInfo: [NSLocalizedDescriptionKey: "RAW-SYSTEM-WORDS"]
                    )
                }
                if copiesAskedFor == 2 {
                    throw CocoaError(.fileWriteOutOfSpace)
                }
                return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
            }
        ))
        let sheet: NSWindow = try XCTUnwrap(shown.sheet)
        let box: NSTextField = try unitWordBox(in: sheet)
        let hasItsWord: Bool = await until(shown) { return box.stringValue == "Unit" }
        XCTAssertTrue(hasItsWord, "the box does not start at the present word")
        XCTAssertTrue(sheet.makeFirstResponder(box))
        let editor: NSTextView = try XCTUnwrap(box.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("Module", replacementRange: editor.selectedRange())

        let isAskedFor: Bool = await pressRename(in: shown) { return copiesAskedFor == 1 }
        XCTAssertTrue(isAskedFor, "Return did not rename")
        let first: NSWindow = try await alert(over: shown, "the backup")
        checkItSaysTheBackupStopped(first, title: "ICS3U could not be backed up, so nothing was renamed.")
        for words in StoppedChangeAlertTests.words(in: first) + StoppedChangeAlertTests.words(in: sheet) {
            XCTAssertFalse(words.contains("RAW-SYSTEM-WORDS"), words)
        }

        try pressEscape(in: first)
        let hasGone: Bool = await until(shown) { return shown.sheet?.attachedSheet == nil }
        XCTAssertTrue(hasGone, "Escape did not close the alert")
        await shown.settle()
        XCTAssertTrue(shown.presentation.isShown, "Cancel closed the Rename sheet as well")
        XCTAssertIdentical(shown.sheet, sheet, "Cancel closed the Rename sheet as well")
        XCTAssertEqual(try unitWordBox(in: sheet).stringValue, "Module", "the word typed is gone")
        XCTAssertEqual(copiesAskedFor, 1, "Cancel was read as Try Again")
        XCTAssertTrue(FileManager.default.fileExists(atPath: page.path))

        let isAskedForAgain: Bool = await pressRename(in: shown) { return copiesAskedFor == 2 }
        XCTAssertTrue(isAskedForAgain, "Rename did not make the backup afresh")
        let second: NSWindow = try await alert(over: shown, "the full disk")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: second), ["Cancel": "\u{1b}", "Try Again": "\r"])
        let words: [String] = StoppedChangeAlertTests.words(in: second)
        XCTAssertTrue(words.contains(UnitWordRenameWording.diskIsFullTitle), "\(words)")
        XCTAssertTrue(words.contains(UnitWordRenameWording.diskIsFullWhatToDo), "\(words)")

        try pressReturn(in: second)
        let isRenamed: Bool = await until(shown) { return renamedSentences.count == 1 && shown.sheet == nil }
        XCTAssertTrue(isRenamed, "Try Again did not rename")
        XCTAssertEqual(copiesAskedFor, 3)
        XCTAssertEqual(made.course.configuration.unitWord, "Module")
        XCTAssertFalse(FileManager.default.fileExists(atPath: page.path))
    }
}

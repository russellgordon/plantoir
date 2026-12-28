import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A change of a course's Curriculum connections left part way (#1070; page
/// twenty-five's note, and ruling 240.1): the message with its three buttons,
/// and after Not Now the line at the top of the course's page, on either tab,
/// until the change is finished or put back.
/// `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseChange.leftPartWay`.
@MainActor
final class CourseChangeLeftPartWayTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
    private var hosts: [TableHost] = []
    private let workspace: WorkspaceModel = WorkspaceModel()

    private static let listedPage: String = "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n"
    private static let foldedPage: String = "Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n"

    /// Tries that do not make a test wait three seconds.
    private let brief: JournaledStep.Patience = JournaledStep.Patience(
        tryFor: .milliseconds(60), between: .milliseconds(10)
    )

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "course-change-left-part-way-trail")
        CourseActivity.reset()
        ChangesLeftPartWay.shared.forgetAll()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("course-change-left-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        WorkspaceModel.registerWindowModel(workspace)
    }

    override func tearDown() async throws {
        StartOfYearLeftPartWayTests.Door.open()
        WorkspaceModel.unregisterWindowModel(workspace)
        ChangesLeftPartWay.shared.forgetAll()
        for host in hosts {
            if let alert = host.window.attachedSheet {
                host.window.endSheet(alert)
            }
            host.close()
        }
        hosts = []
        CourseActivity.reset()
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
            try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
            try? FileManager.default.removeItem(at: UndoJournalLocation.folderURL(forWorkingFolderID: id))
        }
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    private func leftPartWayRules() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.sharedRules(
            ["curriculumRules", "connectionForms", "courseChange", "leftPartWay"]
        )
    }

    /// Two pages with a connection, listed in full, in a course the window
    /// has open.
    private func openCourse() throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            let page: URL = course.directoryURL.appendingPathComponent(place)
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(CourseChangeLeftPartWayTests.listedPage.utf8).write(to: page)
        }
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
        workspace.workspaceURL = root
        workspace.courses = [course]
        return course
    }

    private func pages(of course: Course) throws -> Set<String> {
        var held: Set<String> = []
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            held.insert(try String(contentsOf: course.directoryURL.appendingPathComponent(place), encoding: .utf8))
        }
        return held
    }

    /// Folded into a box pressed, with one page that can be neither saved
    /// nor, once the drive is gone, put back.
    private func stopPartWay(_ choice: CurriculumConnectionChoice) async throws -> ChangeLeftPartWay {
        shutTheDoor()
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        return try XCTUnwrap(choice.stopped?.leftPartWay, choice.stopped?.title ?? "nothing is said")
    }

    private func shutTheDoor() {
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true,
        ]).shut()
    }

    private func choice(for course: Course) -> CurriculumConnectionChoice {
        return CurriculumConnectionChoice(course: course, whenSettingsAreWritten: {
        })
    }

    private func host(_ view: some View, size: NSSize) -> TableHost {
        let host: TableHost = TableHost(view, size: size)
        hosts.append(host)
        return host
    }

    /// Lets the main actor's own work run until `condition` holds. The bound
    /// is a failure's, never a settling time.
    private func until(_ host: TableHost? = nil, _ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !condition() && Date() < end {
            if let host {
                host.pump(0.02)
            } else {
                try? await Task.sleep(for: .milliseconds(5))
            }
            await Task.yield()
        }
        return condition()
    }

    private func press(_ title: String, in alert: NSWindow) {
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == title {
            button.performClick(nil)
        }
    }

    // MARK: - Tests: the words

    func testTheTitlesAreTheContracts() throws {
        let titles: [String: String] = try XCTUnwrap(try leftPartWayRules()["titles"] as? [String: String])
        XCTAssertEqual(titles.count, CurriculumConnectionForm.allCases.count)
        for form in CurriculumConnectionForm.allCases {
            XCTAssertEqual(ChangeLeftPartWay.title(of: .curriculumConnections(form), noun: .class), titles[form.rawValue])
        }
    }

    // MARK: - Tests: the message, over the settings

    /// The message and its three buttons on the course's own page; Not Now
    /// leaves the change on the line, and Finish on the line makes the rest.
    func testNotNowLeavesTheLineUntilTheChangeIsFinished() async throws {
        let course: Course = try openCourse()
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        let shown: TableHost = host(
            CourseDetailContent(course: course, session: session, showsPlanning: true) {
                Color.white
            },
            size: NSSize(width: 620, height: 520)
        )
        let left: ChangeLeftPartWay = try await stopPartWay(choice)
        XCTAssertNil(left.left.section)
        XCTAssertNil(choice.leftPartWay, "the line stands while the message is up")
        let isSaid: Bool = await until(shown) {
            guard let alert = shown.window.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert)["Finish"] == "\r"
        }
        XCTAssertTrue(isSaid, "nothing is said, or Finish is not the default")
        let alert: NSWindow = try XCTUnwrap(shown.window.attachedSheet)
        XCTAssertEqual(
            StoppedChangeAlertTests.keys(in: alert), ["Not Now": "\u{1b}", "Put Everything Back": "", "Finish": "\r"]
        )
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("Only some of the curriculum connections were folded into a box."), words)
        XCTAssertTrue(words.contains("Done: 1 page\n\nStill to do: 1 page\n\nLikely cause: "), words)

        press("Not Now", in: alert)
        let stands: Bool = await until(shown) { choice.leftPartWay != nil }
        XCTAssertTrue(stands, "no line after Not Now")
        XCTAssertNil(choice.stopped)
        XCTAssertNil(
            ChangesLeftPartWay.shared.change(folderPath: root.path, courseCode: course.code, sectionNumber: 1),
            "the line is on a section's page too"
        )
        XCTAssertFalse(choice.isGreyed, "the choices are greyed for the line")

        StartOfYearLeftPartWayTests.Door.open()
        await choice.settleFromTheLine(try XCTUnwrap(choice.leftPartWay), .everythingMade)
        XCTAssertNil(choice.leftPartWay, "the line stays after Finish")
        XCTAssertNil(choice.stopped)
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.foldedPage])
        XCTAssertEqual(choice.chosen, .folded, "the button shown as chosen is not the form the course has")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
    }

    /// Put Everything Back in the message itself: every page is as it was.
    func testPutEverythingBackInTheMessageWorks() async throws {
        let course: Course = try openCourse()
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        let shown: TableHost = host(
            CourseDetailContent(course: course, session: session, showsPlanning: true) {
                Color.white
            },
            size: NSSize(width: 620, height: 520)
        )
        _ = try await stopPartWay(choice)
        let isSaid: Bool = await until(shown) {
            guard let alert = shown.window.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert)["Finish"] == "\r"
        }
        XCTAssertTrue(isSaid)
        StartOfYearLeftPartWayTests.Door.open()
        press("Put Everything Back", in: try XCTUnwrap(shown.window.attachedSheet))
        let isDone: Bool = await until(shown) { choice.stopped == nil }
        XCTAssertTrue(isDone, "the button does nothing")
        XCTAssertNil(choice.leftPartWay)
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.listedPage])
        XCTAssertEqual(choice.chosen, .listed)
    }

    // MARK: - Tests: the line

    /// At the top of the course's page, above the tabs, with Settings shown
    /// and with Planning; gone once everything is put back.
    func testTheLineIsAtTheTopOfTheCoursesPageOnEitherTab() async throws {
        OutsideAssistantPresence.shared.refresh()
        let course: Course = try openCourse()
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        let left: ChangeLeftPartWay = try await stopPartWay(choice)
        ChangesLeftPartWay.shared.notNow(left)
        choice.leave()
        for tab in [CourseDetailTab.settings, CourseDetailTab.planning] {
            let size: NSSize = NSSize(width: 760, height: 520)
            let shown: TableHost = host(
                CourseDetailView(course: course, selectedTab: tab, settingsSession: session).environment(workspace),
                size: size
            )
            shown.window.title = "course-line-\(UUID().uuidString)"
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(shown.window)
            let isDrawn: Bool = await until(shown) {
                let drawn: AccessibilityTree = AccessibilityTree(ofWindowTitled: shown.window.accessibilityTitle() ?? "")
                let hasItsTabs: Bool = !drawn.elements(identifiedAs: "courseTabs").isEmpty
                return drawn.element(identifiedAs: "changeLeftPartWayNotice") != nil
                    && (hasItsTabs || !OutsideAssistantPresence.shared.claudeIsInstalled)
            }
            XCTAssertTrue(isDrawn, "no line on \(tab)")
            // The page has a subtitle too, and the two together are what the
            // window is called in the tree.
            let windowTitle: String = try XCTUnwrap(shown.window.accessibilityTitle())
            let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: windowTitle)
            XCTAssertTrue(tree.foundTheWindow, "the window is not in the tree on \(tab)")
            let line: AccessibilityTree.Element = try XCTUnwrap(
                tree.element(identifiedAs: "changeLeftPartWayNotice"), "no line on \(tab)"
            )
            let back: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "changeLeftPartWayPutBack"))
            let finish: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "changeLeftPartWayFinish"))
            XCTAssertLessThan(line.frame.maxX, back.frame.minX)
            XCTAssertLessThan(back.frame.maxX, finish.frame.minX, "Finish is not last, as on a section on a Mac")
            let tabsShown: [AccessibilityTree.Element] = tree.elements(identifiedAs: "courseTabs")
            if OutsideAssistantPresence.shared.claudeIsInstalled {
                XCTAssertEqual(tabsShown.count, 1, tree.described())
            }
            for tabs in tabsShown {
                XCTAssertLessThanOrEqual(finish.frame.maxY, tabs.frame.minY, "the line is not above the tabs")
            }
            // The first thing on the page: the window's title bar and
            // toolbar, then it, no further down than its own padding.
            let pageTop: CGFloat = (NSScreen.screens.first?.frame.maxY ?? 0)
                - shown.window.convertToScreen(shown.window.contentLayoutRect).maxY
            XCTAssertEqual(line.frame.minY - pageTop, 14, accuracy: 10, "the line is not at the top")
            XCTAssertEqual([back.enabled, finish.enabled], ["1", "1"])
        }
        StartOfYearLeftPartWayTests.Door.open()
        let presses: [AXError] = AccessibilityTree.press(
            identifiedAs: "changeLeftPartWayPutBack", inWindowTitled: try XCTUnwrap(hosts.last?.window.accessibilityTitle())
        )
        XCTAssertEqual(presses, [.success])
        let isGone: Bool = await until(hosts.last) { choice.leftPartWay == nil }
        XCTAssertTrue(isGone, "Put Everything Back on the line does nothing")
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.listedPage])
    }

    /// The folder's drive not connected: neither button could work, so both
    /// are grey (ruling 225.5), as on a section.
    func testTheLinesButtonsAreGreyWhileTheFolderIsAway() async throws {
        let choice: CurriculumConnectionChoice = choice(for: try openCourse())
        ChangesLeftPartWay.shared.notNow(try await stopPartWay(choice))
        choice.leave()
        for isAway in [true, false] {
            let shown: TableHost = host(
                CourseChangeLeftPartWayNotice(choice: choice, folderIsAway: isAway), size: NSSize(width: 760, height: 80)
            )
            shown.window.title = "course-line-\(UUID().uuidString)"
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(shown.window)
            let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: shown.window.title)
            for button in ["changeLeftPartWayPutBack", "changeLeftPartWayFinish"] {
                XCTAssertEqual(tree.element(identifiedAs: button)?.enabled, isAway ? "0" : "1", "\(button), away: \(isAway)")
            }
        }
    }

    /// Versions of two pages kept by a button that worked are a table, of one
    /// page an alert (ruling 224.G1).
    func testVersionsOfTwoPagesAreATable() async throws {
        let choice: CurriculumConnectionChoice = choice(for: try openCourse())
        var settled: ChangeLeftPartWay = try await stopPartWay(choice)
        for pagesChanged in [1, 2] {
            var versions: [URL] = []
            for number in 1...pagesChanged {
                versions.append(root.appendingPathComponent("Loops \(number).md"))
            }
            settled.anotherProgramsVersion = AnotherProgramChangedAPage(
                moment: .afterAButton, page: "Loops", pageURL: root.appendingPathComponent("Loops.md"),
                versionsKept: versions, pagesChanged: pagesChanged
            )
            choice.say(settled)
            XCTAssertEqual(choice.stopped != nil, pagesChanged == 1)
            XCTAssertEqual(choice.versionsKept?.tableRows.count, pagesChanged == 1 ? nil : 2)
        }
    }

    /// Plantoir's own try behind the line: the pages go back and the line
    /// goes, with nothing pressed.
    func testPlantoirGoesOnTryingBehindTheLine() async throws {
        let course: Course = try openCourse()
        let choice: CurriculumConnectionChoice = choice(for: course)
        ChangesLeftPartWay.shared.keepsTryingEvery = .milliseconds(30)
        let left: ChangeLeftPartWay = try await stopPartWay(choice)
        ChangesLeftPartWay.shared.notNow(left)
        choice.leave()
        XCTAssertNotNil(choice.leftPartWay)
        StartOfYearLeftPartWayTests.Door.open()
        let isGone: Bool = await until { choice.leftPartWay == nil }
        XCTAssertTrue(isGone, "Plantoir stopped trying")
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.listedPage])
    }

    /// The other button pressed again while the line stands: the message
    /// comes back while the pages cannot be put back, and once they can the
    /// change is made and the line goes.
    func testPressedAgainWhileTheLineStands() async throws {
        let course: Course = try openCourse()
        let choice: CurriculumConnectionChoice = choice(for: course)
        let left: ChangeLeftPartWay = try await stopPartWay(choice)
        ChangesLeftPartWay.shared.notNow(left)
        choice.leave()

        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        XCTAssertEqual(choice.stopped?.leftPartWay, left.asItStandsNow(), "the press is silent, or says another change")
        XCTAssertNotNil(choice.leftPartWay)
        choice.leave()

        StartOfYearLeftPartWayTests.Door.open()
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        XCTAssertNil(choice.stopped, choice.stopped?.title ?? "")
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.foldedPage])
        XCTAssertEqual(choice.chosen, .folded)
        XCTAssertNil(choice.leftPartWay, "the line stands though the change was made")
    }

    /// Pressed again, the pages put back on the way, and then an ordinary
    /// stop: nothing is changed, so the line goes too.
    func testAnOrdinaryStopAfterTheChangeWasPutBackTakesTheLineAway() async throws {
        let course: Course = try openCourse()
        let choice: CurriculumConnectionChoice = choice(for: course)
        ChangesLeftPartWay.shared.notNow(try await stopPartWay(choice))
        choice.leave()
        XCTAssertNotNil(choice.leftPartWay)
        StartOfYearLeftPartWayTests.Door.open()

        let unread: URL = course.directoryURL.appendingPathComponent("Tasks/Unread.md")
        try Data(CourseChangeLeftPartWayTests.listedPage.utf8).write(to: unread)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: unread.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: unread.path)
        }
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        XCTAssertNotNil(choice.stopped, "the ordinary stop is not said")
        XCTAssertNil(choice.stopped?.leftPartWay)
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.listedPage])
        XCTAssertNil(choice.leftPartWay, "the line stands though every page was put back")
    }

    /// The second press puts the first change back and stops part way itself:
    /// only the second is left, and Finish finishes it.
    func testASecondChangeLeftPartWayIsTheOneFinished() async throws {
        let course: Course = try openCourse()
        let choice: CurriculumConnectionChoice = choice(for: course)
        let before: ChangeLeftPartWay = try await stopPartWay(choice)
        ChangesLeftPartWay.shared.notNow(before)
        choice.leave()
        StartOfYearLeftPartWayTests.Door.open()

        let left: ChangeLeftPartWay = try await stopPartWay(choice)
        XCTAssertNotEqual(left.id, before.id)
        XCTAssertNil(choice.leftPartWay, "the first change's line is still there")
        StartOfYearLeftPartWayTests.Door.open()
        await choice.settle(left, .everythingMade)
        XCTAssertNil(choice.stopped)
        XCTAssertEqual(try pages(of: course), [CourseChangeLeftPartWayTests.foldedPage])
        XCTAssertNil(choice.leftPartWay)
    }
}

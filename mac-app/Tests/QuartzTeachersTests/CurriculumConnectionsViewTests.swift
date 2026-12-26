import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Course Settings' Curriculum connections as a teacher meets it (#1070,
/// rulings 92 to 94, 234.2 and 238.5): the words, what the two pictures show,
/// the two radio buttons, the line while they are greyed, and the alert when
/// a change stops. The words and rules are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseSettings`; what greys the buttons
/// and what the message says are `CurriculumConnectionChangeTests`'.
@MainActor
final class CurriculumConnectionsViewTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
    private var hosts: [TableHost] = []
    private var pageToOpen: URL?

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "curriculum-connections-view-trail")
        CourseActivity.reset()
        PreviewLeases.reset()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("curriculum-connections-view-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        for host in hosts {
            if let alert = host.window.attachedSheet {
                host.window.endSheet(alert)
            }
            host.close()
        }
        hosts = []
        CourseActivity.reset()
        PreviewLeases.reset()
        letThePageBeRead()
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
            try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
            try? FileManager.default.removeItem(at: UndoJournalLocation.folderURL(forWorkingFolderID: id))
        }
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    private func courseSettings() throws -> [String: Any] {
        let forms: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "connectionForms"])
        return try XCTUnwrap(forms["courseSettings"] as? [String: Any])
    }

    /// A course listed in full, with these curriculum pages, by their place.
    private func course(curriculum: [String: String] = [:]) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        var pages: [String: String] = ["Concepts/Loops.md": "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n"]
        for (place, text) in curriculum {
            pages[place] = text
        }
        for (place, text) in pages {
            let page: URL = course.directoryURL.appendingPathComponent(place)
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: page)
        }
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
        return course
    }

    private func host(_ view: some View, size: NSSize = NSSize(width: 620, height: 520)) -> TableHost {
        let host: TableHost = TableHost(view, size: size)
        hosts.append(host)
        return host
    }

    private func letThePageBeRead() {
        if let pageToOpen {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: pageToOpen.path)
        }
        pageToOpen = nil
    }

    /// The two radio buttons, as they stand in the window.
    private func radioButtons(in host: TableHost) -> [NSButton] {
        var found: [NSButton] = []
        for button in StoppedChangeAlertTests.buttons(in: host.window) {
            if button.title == CourseSettingsWording.connectionsListed
                || button.title == CourseSettingsWording.connectionsFolded {
                found.append(button)
            }
        }
        return found
    }

    private func chosenTitle(in host: TableHost) -> String? {
        var chosen: [String] = []
        for button in radioButtons(in: host) where button.state == .on {
            chosen.append(button.title)
        }
        return chosen.count == 1 ? chosen[0] : nil
    }

    /// Lets the main actor's own work run until `condition` holds. The bound
    /// is a failure's, never a settling time.
    private func until(_ host: TableHost, _ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !condition() && Date() < end {
            host.pump(0.02)
            await Task.yield()
        }
        return condition()
    }

    // MARK: - Tests: the words

    func testTheWordsAreTheContracts() throws {
        let settings: [String: Any] = try courseSettings()
        XCTAssertEqual(CourseSettingsWording.connectionsLabel, settings["label"] as? String)
        XCTAssertEqual(CourseSettingsWording.connectionsInformation, settings["information"] as? String)
        let buttons: [String: String] = try XCTUnwrap(settings["buttons"] as? [String: String])
        XCTAssertEqual(buttons.count, CurriculumConnectionForm.allCases.count)
        for form in CurriculumConnectionForm.allCases {
            XCTAssertEqual(CourseSettingsWording.connectionsButton(form), buttons[form.rawValue])
        }
        let why: [String: Any] = try XCTUnwrap(settings["whyGreyed"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(why["wording"] as? [String: Any])
        let both: [String: String] = try XCTUnwrap(wording["previewAndDeploy"] as? [String: String])
        XCTAssertEqual(CourseActivity.availableOnceTheCopyIsSaved, wording["copy"] as? String)
        XCTAssertEqual(CourseActivity.availableOncePreviewCompleted, wording["preview"] as? String)
        XCTAssertEqual(CourseActivity.availableOnceDeployCompleted, wording["deploy"] as? String)
        XCTAssertEqual(CourseActivity.availableOncePreviewAndDeployCompleted, both["mac"])
        XCTAssertEqual(CourseActivity.availableOnceAnotherProgramHasFinished, wording["anotherProgram"] as? String)

        let forbidden: [String] = try UserFacingLabelWordsTests.forbiddenWords()
        XCTAssertEqual(
            UserFacingLabelWordsTests.forbiddenWords(in: CourseSettingsWording.connectionsInformation, from: forbidden), []
        )
    }

    // MARK: - Tests: what the pictures show

    func testACourseWithNoExpectationsShowsTheFixedSet() async throws {
        let fixedSet: [[String: String]] = try XCTUnwrap(try courseSettings()["fixedSet"] as? [[String: String]])
        var shown: [[String: String]] = []
        for expectation in await CurriculumConnectionExample.shown(for: try course()) {
            shown.append(["code": expectation.code, "text": expectation.text])
        }
        XCTAssertEqual(shown, fixedSet)
    }

    /// Two are both shown, in their own words, with no fixed one beside them.
    func testACourseWithTwoExpectationsShowsBoth() async throws {
        let shown: [CurriculumConnectionExample.Expectation] = await CurriculumConnectionExample.shown(for: try course(
            curriculum: [
                "Curriculum/B1.1.md": "---\ntitle: B1.1\n---\nuse a loop ^text\n",
                "Curriculum/A2.1.md": "write a plan\n",
                "Curriculum/A2. Plans.md": "An overall expectation.\n",
            ]
        ))
        XCTAssertEqual(shown, [
            CurriculumConnectionExample.Expectation(code: "A2.1", text: "write a plan"),
            CurriculumConnectionExample.Expectation(code: "B1.1", text: "use a loop"),
        ])
    }

    /// The map's first three of five: by number, not by name, and of two
    /// pages with one code the one in the fewest folders.
    func testACourseWithFiveExpectationsShowsTheFirstThree() async throws {
        let shown: [CurriculumConnectionExample.Expectation] = await CurriculumConnectionExample.shown(for: try course(
            curriculum: [
                "Curriculum/A10.1.md": "ten", "Curriculum/A2.10.md": "two, ten", "Curriculum/A2.9.md": "two, nine",
                "Curriculum/B1.1.md": "b", "Curriculum/A1.1.md": "one", "Curriculum/(old)/A1.1.md": "an old one",
            ]
        ))
        XCTAssertEqual(shown, [
            CurriculumConnectionExample.Expectation(code: "A1.1", text: "one"),
            CurriculumConnectionExample.Expectation(code: "A2.9", text: "two, nine"),
            CurriculumConnectionExample.Expectation(code: "A2.10", text: "two, ten"),
        ])
    }

    /// Every `curriculumRules.coverageMapOrder` case.
    func testTheOrderIsTheCoverageMaps() throws {
        let order: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "coverageMapOrder"])
        let cases: [[String: Any]] = try XCTUnwrap(order["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let codes: [String] = try XCTUnwrap(testCase["codes"] as? [String])
            XCTAssertEqual(CurriculumConnectionExample.inMapOrder(codes), testCase["sorted"] as? [String])
        }
    }

    // MARK: - Tests: the view

    /// The two buttons are one group, each control is named once, and the
    /// pictures, which only repeat them, are not read out.
    func testWhatVoiceOverIsHanded() throws {
        let course: Course = try course()
        _ = try PreviewLeases.lease(folderPath: course.workingFolderPath, courseCode: course.code, sectionNumber: 1)
        let choice: CurriculumConnectionChoice = CourseSettingsSession().connectionChoice(for: course)
        let shown: TableHost = host(CurriculumConnectionsView(choice: choice, timesComeBackTo: 0))
        let title: String = "curriculum-connections-\(UUID().uuidString)"
        shown.window.title = title
        shown.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(shown.window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(tree.foundTheWindow)
        XCTAssertEqual(tree.controlsNotNamedOnce(), [])
        XCTAssertEqual(tree.elements(withRole: "AXRadioGroup").count, 1, tree.described())
        XCTAssertEqual(tree.elements(withRole: "AXRadioButton").count, 2, tree.described())
        XCTAssertNotNil(tree.element(identifiedAs: "curriculumConnectionsInformation"))
        let group: AccessibilityTree.Element = try XCTUnwrap(tree.elements(withRole: "AXRadioGroup").first)
        let line: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "curriculumConnectionsWait"))
        let gap: CGFloat = line.frame.minY - group.frame.maxY
        XCTAssertTrue(gap >= 0 && gap < 20, "the line is not directly under the buttons: \(gap)")
        XCTAssertFalse(tree.described().contains("explain how a key idea"), "the pictures are read out")
    }

    /// The line is on screen while the buttons are greyed. Measured by the
    /// room the view asks for, so it never skips where
    /// `testWhatVoiceOverIsHanded` has to.
    func testTheLineIsShownWhileTheButtonsAreGreyed() throws {
        let course: Course = try course()
        let choice: CurriculumConnectionChoice = CourseSettingsSession().connectionChoice(for: course)
        let room: CGSize = CGSize(width: 620, height: 2000)
        XCTAssertNil(choice.whyGreyed)
        let without: CGFloat = NSHostingController(
            rootView: CurriculumConnectionsView(choice: choice, timesComeBackTo: 0)
        ).sizeThatFits(in: room).height
        _ = try PreviewLeases.lease(folderPath: course.workingFolderPath, courseCode: course.code, sectionNumber: 1)
        XCTAssertNotNil(choice.whyGreyed)
        let with: CGFloat = NSHostingController(
            rootView: CurriculumConnectionsView(choice: choice, timesComeBackTo: 0)
        ).sizeThatFits(in: room).height
        XCTAssertLessThan(without, 1000, "the view took all the room it was offered")
        XCTAssertGreaterThan(with, without + 10, "the line that says why is not shown")
    }

    /// Each button stands over its own picture: the same width, side by side.
    /// Greyed while a preview is open, and not once it is stopped.
    func testTheButtonsStandSideBySideAndAreGreyedWhileAPreviewIsOpen() async throws {
        let course: Course = try course()
        let choice: CurriculumConnectionChoice = CourseSettingsSession().connectionChoice(for: course)
        let shown: TableHost = host(CurriculumConnectionsView(choice: choice, timesComeBackTo: 0))
        let buttons: [NSButton] = radioButtons(in: shown)
        XCTAssertEqual(buttons.count, 2)
        XCTAssertEqual(buttons.first?.title, CourseSettingsWording.connectionsListed)
        XCTAssertEqual(buttons.first?.frame.width ?? 0, buttons.last?.frame.width ?? 1, accuracy: 1)
        XCTAssertGreaterThan(buttons.first?.frame.width ?? 0, 250)
        XCTAssertEqual(chosenTitle(in: shown), CourseSettingsWording.connectionsListed)
        XCTAssertEqual(buttons.first?.isEnabled, true)

        let preview: PreviewLeases.Lease = try PreviewLeases.lease(
            folderPath: course.workingFolderPath, courseCode: course.code, sectionNumber: 1
        )
        let isGreyed: Bool = await until(shown) { buttons.first?.isEnabled == false && buttons.last?.isEnabled == false }
        XCTAssertTrue(isGreyed, "not greyed while a preview is open")
        PreviewLeases.release(preview)
        let isBack: Bool = await until(shown) { buttons.first?.isEnabled == true && buttons.last?.isEnabled == true }
        XCTAssertTrue(isBack, "still greyed after the preview")
    }

    /// The whole of it on the course's own page: a press that a page stops
    /// goes back and is said in the alert over the settings; Return tries
    /// again and the course is changed; the other button changes it back.
    func testAPressThatStopsIsSaidAndTriedAgain() async throws {
        let course: Course = try course()
        let page: URL = course.directoryURL.appendingPathComponent("Concepts/Loops.md")
        let before: Data = try Data(contentsOf: page)
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        let shown: TableHost = host(
            CourseDetailContent(course: course, session: session, showsPlanning: false) {
                Color.white
            },
            size: NSSize(width: 760, height: 5000)
        )
        let isDrawn: Bool = await until(shown) { radioButtons(in: shown).count == 2 }
        XCTAssertTrue(isDrawn, "Course Settings does not show the two buttons")

        pageToOpen = page
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: page.path)
        try XCTUnwrap(radioButtons(in: shown).last).performClick(nil)
        let isSaid: Bool = await until(shown) {
            guard let alert = shown.window.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert)[SaveThatStopped.Wording.tryAgainButton] == "\r"
        }
        XCTAssertTrue(isSaid, "the stop was not said")
        let alert: NSWindow = try XCTUnwrap(shown.window.attachedSheet)
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "\n")
        XCTAssertTrue(words.contains(SaveThatStopped.Wording.connectionsNotFolded), words)
        XCTAssertTrue(words.contains(SaveThatStopped.Wording.nothingChanged), words)
        XCTAssertTrue(words.contains(SaveThatStopped.Wording.pageCouldNotBeRead("Loops")), words)
        XCTAssertEqual(
            Set(StoppedChangeAlertTests.keys(in: alert).keys),
            [SaveThatStopped.Wording.cancelButton, SaveThatStopped.Wording.tryAgainButton]
        )
        XCTAssertEqual(chosenTitle(in: shown), CourseSettingsWording.connectionsListed, "the button did not go back")

        letThePageBeRead()
        XCTAssertEqual(try Data(contentsOf: page), before)
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == SaveThatStopped.Wording.tryAgainButton {
            button.performClick(nil)
        }
        let isFolded: Bool = await until(shown) {
            return course.configuration.curriculumConnections == .folded && !choice.isGreyed
        }
        XCTAssertTrue(isFolded, "Try Again did not change the course")
        let showsFolded: Bool = await until(shown) { chosenTitle(in: shown) == CourseSettingsWording.connectionsFolded }
        XCTAssertTrue(showsFolded)
        XCTAssertNotEqual(try Data(contentsOf: page), before)

        // The course is ready before the buttons are drawn again, and a press
        // on a button still drawn greyed does nothing.
        let canBePressed: Bool = await until(shown) { radioButtons(in: shown).first?.isEnabled == true }
        XCTAssertTrue(canBePressed, "the buttons stayed greyed after the change")
        try XCTUnwrap(radioButtons(in: shown).first).performClick(nil)
        let isListed: Bool = await until(shown) {
            return course.configuration.curriculumConnections == .listed && !choice.isGreyed
        }
        XCTAssertTrue(isListed)
        XCTAssertEqual(try Data(contentsOf: page), before, "changing back did not give the page there was")
        // The settings' own autosave has nothing left to write of it.
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
    }

    /// A change can stop after Planning is chosen, when the settings are gone
    /// from the page: it is said there too.
    func testAStopIsSaidWhilePlanningIsShown() async throws {
        let course: Course = try course()
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        let shown: TableHost = host(
            CourseDetailContent(course: course, session: session, showsPlanning: true) {
                Color.white
            }
        )
        XCTAssertEqual(radioButtons(in: shown).count, 0, "the settings are on the page")
        pageToOpen = course.directoryURL.appendingPathComponent("Concepts/Loops.md")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: try XCTUnwrap(pageToOpen).path)
        let brief: JournaledStep.Patience = JournaledStep.Patience(tryFor: .milliseconds(60), between: .milliseconds(10))
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        XCTAssertNotNil(choice.stopped)
        let isSaid: Bool = await until(shown) { shown.window.attachedSheet != nil }
        XCTAssertTrue(isSaid, "the stop was not said over Planning")
        let words: String = StoppedChangeAlertTests.words(in: try XCTUnwrap(shown.window.attachedSheet)).joined(separator: "\n")
        XCTAssertTrue(words.contains(SaveThatStopped.Wording.connectionsNotFolded), words)
        XCTAssertTrue(words.contains(SaveThatStopped.Wording.pageCouldNotBeRead("Loops")), words)
    }

    /// A course read again while a change is being made, or before its stop is
    /// answered, does not lose what is to be said; after that the page has a
    /// choice of the new one.
    func testAStopIsNotLostWhenTheCourseIsReadAgain() async throws {
        let course: Course = try course()
        let again: Course = Course(
            code: course.code, directoryURL: course.directoryURL,
            configuration: try CourseConfiguration(contentsOf: course.configFileURL)
        )
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: CurriculumConnectionChoice = session.connectionChoice(for: course)
        pageToOpen = course.directoryURL.appendingPathComponent("Concepts/Loops.md")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: try XCTUnwrap(pageToOpen).path)
        let brief: JournaledStep.Patience = JournaledStep.Patience(tryFor: .milliseconds(60), between: .milliseconds(10))
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(.folded)
        }
        XCTAssertNotNil(choice.stopped)
        XCTAssertTrue(session.connectionChoice(for: again) === choice)
        choice.leave()
        XCTAssertTrue(session.connectionChoice(for: again).course === again)
    }
}

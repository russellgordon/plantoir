import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The hidden pages' line (#991) in the REAL section page: `SectionDetailView`
/// in an `NSWindow` that is never put on screen. What Undo and Redo of Dismiss
/// bring back, what VoiceOver hears, and that a build's findings open nothing.
@MainActor
final class HiddenPagesLineInThePageTests: XCTestCase {

    // MARK: - Types

    /// The page as the main window gives it: made again for another section,
    /// and its course the one the working folder's last reading made.
    struct Page: View {

        // MARK: - Stored properties

        let workspace: WorkspaceModel

        // MARK: - Body

        var body: some View {
            if let course = workspace.selectedCourse {
                SectionDetailView(course: course, sectionNumber: 1)
                    .environment(workspace)
            }
        }
    }

    // MARK: - Stored properties

    /// What VoiceOver was told about the hidden pages.
    private var heard: [String] = []

    /// Where each Undo and Redo sent the window.
    private var shown: [String] = []

    private let threePages: String = "Pages students can see link to 3 hidden pages."

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "hidden-pages-line-trail")
        let list: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("hidden-pages-line-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = list
        TemporaryFolders.removeWhenThisTestEnds(list)
        CourseActivity.reset()
        SectionProblems.shared.reset()
        SectionProblems.shared.announce = { (sentence: String) in
            if sentence.contains("hidden page") {
                self.heard.append(sentence)
            }
        }
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        SectionProblems.shared.reset()
        CourseActivity.reset()
    }

    /// Lets the page read and draw until `condition` holds.
    private func settles(_ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while Date() < end {
            if condition() {
                return true
            }
            await Task.yield()
            try? await Task.sleep(for: .milliseconds(10))
        }
        return condition()
    }

    private func aPage(of workspace: WorkspaceModel) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 900, height: 700),
            styleMask: [.titled, .resizable], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSHostingView<Page> = NSHostingView(rootView: Page(workspace: workspace))
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        return window
    }

    private func close(_ window: NSWindow) {
        window.contentView = nil
        window.close()
    }

    /// A working folder whose ICS3U Section 1 has an offer of three pages.
    private func aFolderWithAnOffer() throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        try writeAnOffer(of: 3, in: made)
        return made
    }

    /// What a build leaves when it finds links to `count` hidden pages.
    private func writeAnOffer(of count: Int, in made: AssistFixture.Made) throws {
        var pages: [[String: Any]] = []
        for number in 1...count {
            let name: String = "Page \(number)"
            // A real hidden page, so a list that opened would hold it and say
            // so on the trail.
            let page: URL = made.course.directoryURL.appendingPathComponent("Concepts/\(name).md")
            if !FileManager.default.fileExists(atPath: page.path) {
                try "---\ntitle: \(name)\npublishForSection1: false\n---\n\nText.\n".write(
                    to: page, atomically: true, encoding: .utf8
                )
            }
            pages.append([
                "place": "Concepts/\(name)", "title": name, "group": "notReachedByAClass", "ticked": true,
                "why": "noClassToDateFrom", "linkedFrom": ["Concepts/Loops"],
            ])
        }
        let offer: [String: Any] = ["version": 1, "course": "ICS3U", "section": 1, "buildId": "b1", "pages": pages]
        let url: URL = LinksChecklistOffer.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: offer).write(to: url, options: .atomic)
    }

    /// A build that finds links to `found` hidden pages, and the page's
    /// reading of it.
    private func aBuildFinds(_ found: Int, in made: AssistFixture.Made) async throws {
        try writeAnOffer(of: found, in: made)
        SectionProblems.shared.noteAMarkerArrived()
        let read: Bool = await settles { count(made.root) == found }
        XCTAssertTrue(read, "the page did not read the build's offer")
    }

    private func aWorkspace(on root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        return workspace
    }

    private func count(_ root: URL) -> Int {
        return SectionProblems.shared.hiddenPagesCount(folder: root, courseCode: "ICS3U", sectionNumber: 1)
    }

    private func hasProblems(_ root: URL) -> Bool {
        return SectionProblems.shared.hasProblems(folder: root, courseCode: "ICS3U", sectionNumber: 1)
    }

    /// The Edit menu over the working folder's own list, its result shown in
    /// `workspaces` as the app shows it, the first the one Undo is chosen in.
    private func theEditMenu(over root: URL, showing workspaces: [WorkspaceModel]) async throws -> EditUndoCommandsModel {
        let journal: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root))
        let state: UndoMenuState = UndoMenuState(
            journal: journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in root }
        )
        await state.refresh()
        let folderPath: String? = UndoMenuFront.canonicalFolderPath(of: root)
        return EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(direction, in: journal, named: named, resolveRoot: { _ in root })
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (course: String?, _: String?, _: WorkspaceModel?) in
                self.shown.append("course settings")
                WorkspaceModel.showTheResult(
                    ofStepInFolderAt: folderPath, course: course, chosenIn: workspaces.first, in: workspaces
                )
            },
            say: { (sentence: String) in
                XCTFail(sentence)
            },
            showSection: { (course: String, section: Int, _: String?, _: WorkspaceModel?) in
                self.shown.append("\(course) Section \(section)")
                WorkspaceModel.showTheResult(
                    ofStepInFolderAt: folderPath, course: course, section: section,
                    chosenIn: workspaces.first, in: workspaces
                )
            }
        )
    }

    // MARK: - Tests

    /// Undo of Dismiss leaves the window on the section's page and the line
    /// comes back at once; Redo takes it away at once; Edit names Dismiss
    /// (ruling 152). MUST FAIL with the page not reading again after an Undo,
    /// with the step's course shown instead, or with Publish's key.
    func testUndoAndRedoOfDismissStayOnTheSectionAndMoveTheLine() async throws {
        let made: AssistFixture.Made = try aFolderWithAnOffer()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let window: NSWindow = aPage(of: workspace)
        defer { close(window) }
        let lineShows: Bool = await settles { count(made.root) == 3 }
        XCTAssertTrue(lineShows, "the page shows its line")

        let offer: LinksChecklistOffer = try XCTUnwrap(
            LinksChecklistOffer.read(courseDirectory: made.course.directoryURL, section: 1)?.offer
        )
        LinksChecklistPublisher.dismiss(offer: offer, answered: nil, course: made.course, sectionNumber: 1)
        SectionProblems.shared.reloadTheHiddenPages(folder: made.root, course: made.course, sectionNumber: 1)
        XCTAssertEqual(count(made.root), 0)

        let menu: EditUndoCommandsModel = try await theEditMenu(over: made.root, showing: [workspace])
        XCTAssertEqual(menu.item(.backward).title, "Undo Dismiss")
        await menu.choose(.backward)
        XCTAssertEqual(shown, ["ICS3U Section 1"])
        XCTAssertEqual(workspace.selection, SidebarSelection.section("ICS3U", 1))
        let cameBack: Bool = await settles { count(made.root) == 3 }
        XCTAssertTrue(cameBack, "the line comes back with nothing to click")

        await menu.menuState.refresh()
        XCTAssertEqual(menu.item(.forward).title, "Redo Dismiss")
        await menu.choose(.forward)
        XCTAssertEqual(shown, ["ICS3U Section 1", "ICS3U Section 1"])
        let went: Bool = await settles { count(made.root) == 0 }
        XCTAssertTrue(went, "and goes again with Redo")
    }

    /// A page hidden through Plantoir takes the problem of the link on it off
    /// the open section at once, with no build; Edit > Undo brings it back,
    /// and Redo takes it off again (#1222). MUST FAIL with Hide Pages, or an
    /// Undo, telling nobody that the pages changed.
    func testHidingAPageTakesTheProblemOfItsLinkOffTheOpenSection() async throws {
        // As the app does at launch: a hide's step names the front page.
        UndoMaintainers.registerTheAppsFrontPage()
        defer {
            UndoMaintainers.forget("sectionFrontPage")
        }
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "See [[Answers]].", in: made.course)
        try "---\ntitle: Answers\npublishForSection1: false\n---\n\nText.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Answers.md"), atomically: true, encoding: .utf8
        )
        let page: String = "section1/All Classes/Unit 1, Day 2"
        let row: [String: Any] = [
            "id": "linksIntoHiddenPages|\(page)|Concepts/Answers", "kind": "linksIntoHiddenPages", "page": page,
        ]
        let found: [String: Any] = [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "b1", "alertKey": "b1", "rows": [row],
        ]
        let url: URL = SectionProblemsRecord.url(courseFolder: made.course.directoryURL, sectionNumber: 1)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: found).write(to: url, options: .atomic)

        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let window: NSWindow = aPage(of: workspace)
        defer { close(window) }
        let isListed: Bool = await settles { hasProblems(made.root) }
        XCTAssertTrue(isListed, "the page shows the build's problem")

        _ = await AssistFixture.run("unpublish_pages", with: ["pages": "Unit 1, Day 2"], on: made.runner)
        let went: Bool = await settles { !hasProblems(made.root) }
        XCTAssertTrue(went, "the row goes with nothing to click and no build")

        // A preview the change brought up to date holds the section while it
        // builds, so Undo waits for that build's end, as the menu does.
        let isBuilt: Bool = await settles { CourseActivity.activePreviewBuilds.isEmpty }
        XCTAssertTrue(isBuilt, "a preview is still being built: \(CourseActivity.activePreviewBuilds)")
        let menu: EditUndoCommandsModel = try await theEditMenu(over: made.root, showing: [workspace])
        XCTAssertEqual(menu.item(.backward).route, .theList, "\(menu.item(.backward))")
        await menu.choose(.backward)
        XCTAssertEqual(shown, ["course settings"], "the Undo did not move the step")
        let cameBack: Bool = await settles { hasProblems(made.root) }
        let pageNow: String = try String(
            contentsOf: made.course.directoryURL.appendingPathComponent(page + ".md"), encoding: .utf8
        )
        XCTAssertTrue(cameBack, "the page is shown again, and so is its link: \(pageNow)")
        await menu.menuState.refresh()
        await menu.choose(.forward)
        let wentAgain: Bool = await settles { !hasProblems(made.root) }
        XCTAssertTrue(wentAgain, "and goes again with Redo")
    }

    /// VoiceOver hears the line once: not when the section is opened again,
    /// nor when a second window shows it. MUST FAIL with the count kept by
    /// the page, which starts from no line each time.
    func testVoiceOverHearsTheHiddenPagesLineOnceHoweverOftenTheSectionIsOpened() async throws {
        let made: AssistFixture.Made = try aFolderWithAnOffer()
        let first: NSWindow = aPage(of: aWorkspace(on: made.root))
        let heardOnce: Bool = await settles { heard == [threePages] }
        XCTAssertTrue(heardOnce, "\(heard)")
        // Each opening is followed by a build that finds one page more, so
        // the test waits for something the page does and not for a time.
        let second: NSWindow = aPage(of: aWorkspace(on: made.root))
        try await aBuildFinds(4, in: made)
        close(second)
        close(first)
        let again: NSWindow = aPage(of: aWorkspace(on: made.root))
        defer { close(again) }
        try await aBuildFinds(5, in: made)
        XCTAssertEqual(heard, [
            threePages, "Pages students can see link to 4 hidden pages.", "Pages students can see link to 5 hidden pages.",
        ])
    }

    /// The invariant: opening the section, and a build's marker, show the
    /// line and never open the list. MUST FAIL with Review…'s function called
    /// by what reads the findings.
    func testOpeningTheSectionAndABuildOpenNoList() async throws {
        let made: AssistFixture.Made = try aFolderWithAnOffer()
        let window: NSWindow = aPage(of: aWorkspace(on: made.root))
        defer { close(window) }
        let lineShows: Bool = await settles { count(made.root) == 3 }
        XCTAssertTrue(lineShows)
        try await aBuildFinds(4, in: made)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertFalse(trail.contains("from the band"), "the list opened with no press: \(trail)")
        XCTAssertNil(window.attachedSheet)
    }

    /// Review… waits in every case its menu item waits, and the row's menu
    /// asks the same answer. MUST FAIL with only a deploy
    /// this page started asked about.
    func testReviewWaitsWheneverItsMenuItemDoes() throws {
        let made: AssistFixture.Made = try aFolderWithAnOffer()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let path: String = made.root.path

        func check(_ name: String, waits: Bool) {
            XCTAssertEqual(workspace.startOfYearGroupWaits("ICS3U"), waits, name)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            situation.row = .section
            situation.hasLinksOffer = true
            situation.deploying = CourseActivity.coursePublishIsRunning(folderPath: path, courseCode: "ICS3U")
            workspace.putTheHolds(of: "ICS3U", into: &situation)
            XCTAssertEqual(SubjectMenuRules.enabledItems(situation).contains(.publishPagesLinksLeadTo), !waits, name)
        }

        check("nothing under way", waits: false)
        CourseActivity.beginPublish(folderPath: path, courseCode: "ICS3U", sectionNumber: 2)
        check("another section's deploy, or the assistant's", waits: true)
        CourseActivity.endPublish(folderPath: path, courseCode: "ICS3U", sectionNumber: 2)
        let rename = try XCTUnwrap(CourseActivity.beginFolderRename(folderPath: path, courseCode: "ICS3U"))
        check("a folder's rename", waits: true)
        CourseActivity.endFolderRename(rename)
        let word = try XCTUnwrap(CourseActivity.beginUnitWordRename(folderPath: path, courseCode: "ICS3U"))
        check("a rename of the word for a unit", waits: true)
        CourseActivity.endUnitWordRename(word)
        CourseActivity.beginRestore(folderPath: path, courseCode: "ICS3U")
        check("a restore of the course", waits: true)
        CourseActivity.endRestore(folderPath: path, courseCode: "ICS3U")
        let undo: UndoStepLease = UndoStepLease(
            folderPath: FolderIdentity.canonicalPath(path), courseCode: "ICS3U", section: 1
        )
        CourseActivity.beginUndoMove(undo)
        check("an Undo moving part of it", waits: true)
        CourseActivity.endUndoMove(undo)
        check("nothing again", waits: false)

        // Read from the source, since no control can be clicked in a window
        // that is never on screen: the band and the sidebar ask that rule.
        let tests: SectionProblemsTests = SectionProblemsTests()
        let findings: String = try tests.readSource("QuartzTeachers/Views/Section/SectionDetailFindings.swift")
        XCTAssertTrue(findings.contains("canReview: !workspace.startOfYearGroupWaits(course.code),"))
        let sidebar: String = try tests.readSource("QuartzTeachers/Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("workspace.putTheHolds(of: course.code, into: &situation)"))
        XCTAssertTrue(sidebar.contains("situation.deploying = isBeingDeployed(course)"))
        XCTAssertTrue(sidebar.contains("if !workspace.startOfYearGroupWaits(course.code) {"), "the row's own menu")
    }
}

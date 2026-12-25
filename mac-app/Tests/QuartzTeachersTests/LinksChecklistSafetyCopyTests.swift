import XCTest
@testable import QuartzTeachers

/// #912 pm-8: Publish on the links checklist saves a safety copy of the
/// course first, as the Section menu's changes do, and changes no page until
/// that copy is saved. A copy that cannot be saved leaves everything as it
/// was and says "Nothing was changed: " with the copy's own sentence.
@MainActor
final class LinksChecklistSafetyCopyTests: XCTestCase {

    // MARK: - Types

    /// A failure that is not the store's, with words a teacher must never read.
    struct SystemFailure: LocalizedError {

        // MARK: - Computed properties

        var errorDescription: String? {
            return "RAW-SYSTEM-WORDS errno 28"
        }
    }

    /// One laid-out press: the fixture, the pages and the offer.
    struct Press {

        // MARK: - Stored properties

        let made: AssistFixture.Made
        let urls: [String: URL]
        let offer: LinksChecklistOffer
        let ticked: Set<String>
        let undoList: URL
        let trailFolder: URL
    }

    // MARK: - Stored properties

    var previousCopyMaker: (@MainActor (Course, URL, BackupOccasion) async throws -> URL)?
    var previousList: URL?
    var previousStore: ProblemReportStore?

    // MARK: - Functions

    override func setUp() async throws {
        previousCopyMaker = LinksChecklistPublisher.copyMaker
        previousList = UndoJournalLocation.folderOverride
        previousStore = ActivityTrail.store
    }

    override func tearDown() async throws {
        if let previousCopyMaker {
            LinksChecklistPublisher.copyMaker = previousCopyMaker
        }
        UndoJournalLocation.folderOverride = previousList
        if let previousStore {
            ActivityTrail.store = previousStore
        }
    }

    /// Lays out contract case iv-a, with the Undo list and the trail in
    /// folders of their own.
    func lay() throws -> Press {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-a.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let undoList: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("pm8-undo-\(UUID().uuidString)", isDirectory: true)
        let trailFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("pm8-trail-\(UUID().uuidString)", isDirectory: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: made.root)
            try? FileManager.default.removeItem(at: undoList)
            try? FileManager.default.removeItem(at: trailFolder)
        }
        UndoJournalLocation.folderOverride = undoList
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        let urls: [String: URL] = try LinksChecklistTests.layOut(testCase, made: made)
        let offer: LinksChecklistOffer = try LinksChecklistTests.offer(
            from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])
        )
        var ticked: Set<String> = []
        for place in testCase["tick"] as? [String] ?? [] {
            ticked.insert(place)
        }
        return Press(made: made, urls: urls, offer: offer, ticked: ticked, undoList: undoList, trailFolder: trailFolder)
    }

    /// Every page of the course, byte for byte, by its path inside the
    /// course (hidden folders, such as the answered record's, left out).
    func sectionBytes(_ press: Press) -> [String: Data] {
        var bytes: [String: Data] = [:]
        let root: URL = press.made.course.directoryURL.resolvingSymlinksInPath()
        guard let walker = FileManager.default.enumerator(at: root, includingPropertiesForKeys: nil) else {
            return bytes
        }
        for case let url as URL in walker {
            let path: String = url.resolvingSymlinksInPath().path
            if !path.hasPrefix(root.path) || !path.hasSuffix(".md") {
                continue
            }
            let relative: String = String(path.dropFirst(root.path.count))
            if relative.contains("/.") {
                continue
            }
            if let data = try? Data(contentsOf: url) {
                bytes[relative] = data
            }
        }
        XCTAssertTrue(bytes.count > 2, "the course's pages were not found: \(bytes.keys.sorted())")
        return bytes
    }

    func stepsOnTheList(_ press: Press) throws -> Int {
        if !FileManager.default.fileExists(atPath: press.undoList.path) {
            return 0
        }
        return try UndoJournal(folderURL: press.undoList).read().records.count
    }

    func press(_ press: Press) async -> LinksChecklistPublisher.Result {
        return await LinksChecklistPublisher.publish(
            offer: press.offer, ticked: press.ticked, course: press.made.course, sectionNumber: 1,
            workspaceURL: press.made.root, shownComingWith: []
        )
    }

    /// Checks that a refused press wrote nothing: no page, no answered
    /// record, no Undo step.
    func checkNothingWasWritten(_ press: Press, before: [String: Data]) throws {
        XCTAssertEqual(sectionBytes(press), before, "a page changed although the copy was not saved")
        XCTAssertNil(
            LinksChecklistAnswered.read(courseDirectory: press.made.course.directoryURL, section: 1),
            "the answer was recorded although the copy was not saved"
        )
        XCTAssertEqual(try stepsOnTheList(press), 0, "an Undo step was written although the copy was not saved")
    }

    // MARK: - Tests

    /// 1. The store refuses the copy for a reason it names: its own sentence.
    func testACopyTheStoreRefusesChangesNothingAndSaysTheStoresSentence() async throws {
        let laid: Press = try lay()
        let before: [String: Data] = sectionBytes(laid)
        let problem: SharedMediaStore.Problem = .mediaUnreadable("Media/graph.png")
        LinksChecklistPublisher.copyMaker = { _, _, _ in
            throw problem
        }
        let result: LinksChecklistPublisher.Result = await press(laid)
        let storeSentence: String = try XCTUnwrap(problem.errorDescription)
        guard case .backupStopped(let stopped) = result else {
            return XCTFail("not stopped by the copy: \(result)")
        }
        XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was changed.")
        XCTAssertEqual(stopped.sentence, storeSentence)
        try checkNothingWasWritten(laid, before: before)
    }

    /// 2. Any other failure: the store's plain could-not-save sentence,
    /// never the system's words.
    func testACopyThatFailsOtherwiseSaysCouldNotSaveAndNeverTheSystemsWords() async throws {
        let laid: Press = try lay()
        let before: [String: Data] = sectionBytes(laid)
        LinksChecklistPublisher.copyMaker = { _, _, _ in
            throw SystemFailure()
        }
        let result: LinksChecklistPublisher.Result = await press(laid)
        guard case .backupStopped(let stopped) = result else {
            return XCTFail("not stopped by the copy: \(result)")
        }
        XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was changed.")
        XCTAssertEqual(stopped.sentence, "Make sure your working folder is available and has free space, then try again.")
        XCTAssertFalse(stopped.asSentences.contains("RAW-SYSTEM-WORDS"), stopped.asSentences)
        try checkNothingWasWritten(laid, before: before)
    }

    /// 2b. Try Again saves the copy afresh, with the ticks as they were, and
    /// publishes only once one is saved. MUST FAIL with the ticks lost, and
    /// with Try Again going on when no copy was made.
    func testTryAgainAfterACopyThatFailedSavesOneAndPublishesTheTicks() async throws {
        let laid: Press = try lay()
        let before: [String: Data] = sectionBytes(laid)
        var copiesAskedFor: Int = 0
        LinksChecklistPublisher.copyMaker = { course, coursesDirectoryURL, occasion in
            copiesAskedFor += 1
            if copiesAskedFor < 3 {
                throw SystemFailure()
            }
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
        }
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: laid.made.course, sectionNumber: 1, workspaceURL: laid.made.root,
            offer: laid.offer, answered: nil, occasion: .fromTheBand
        )
        for row in model.rows {
            model.binding(for: row).wrappedValue = laid.ticked.contains(row.place)
        }
        let ticked: Set<String> = model.ticked
        for press in 1...2 {
            await model.publish()
            guard case .backupStopped = model.stage else {
                return XCTFail("press \(press) was not stopped by the copy: \(model.stage)")
            }
            XCTAssertNotNil(model.stoppedChange)
            XCTAssertEqual(model.ticked, ticked, "the ticks were lost")
            XCTAssertEqual(copiesAskedFor, press)
            try checkNothingWasWritten(laid, before: before)
        }
        await model.publish()
        guard case .done = model.stage else {
            return XCTFail("Try Again did not publish: \(model.stage)")
        }
        XCTAssertNil(model.stoppedChange)
        XCTAssertEqual(copiesAskedFor, 3)
        XCTAssertNotEqual(sectionBytes(laid), before)
    }

    /// 3. A good press saves the Section menu's copy before any page changes,
    /// and the trail says so in the Section menu's words.
    func testAGoodPublishSavesTheSectionMenusCopyBeforeAnyPage() async throws {
        let laid: Press = try lay()
        let result: LinksChecklistPublisher.Result = await press(laid)
        guard case .published = result else {
            return XCTFail("Publish did not publish: \(result)")
        }
        let backupsFolder: URL = laid.made.root
            .appendingPathComponent("courses/_backups")
            .appendingPathComponent(laid.made.course.code)
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: backupsFolder.path)) ?? []
        var menuBackups: [URL] = []
        for name in names {
            let url: URL = backupsFolder.appendingPathComponent(name)
            let item: BackupItem? = BackupItem.from(fileURL: url, courseCode: laid.made.course.code)
            if item?.maker == .menu(sectionNumber: 1, inMenu: .section) {
                menuBackups.append(url)
            }
        }
        XCTAssertEqual(menuBackups.count, 1, "the Section menu's copy: \(names)")
        guard let backup = menuBackups.first else {
            return
        }
        let backupTime: Date = try XCTUnwrap(
            try FileManager.default.attributesOfItem(atPath: backup.path)[.modificationDate] as? Date
        )
        var earliestPage: Date?
        for title in ["Worksheet", "Published Once"] {
            guard let url = laid.urls[title] else {
                continue
            }
            let changed: Date? = try FileManager.default.attributesOfItem(atPath: url.path)[.modificationDate] as? Date
            if let changed, earliestPage == nil || changed < earliestPage! {
                earliestPage = changed
            }
        }
        let firstPage: Date = try XCTUnwrap(earliestPage)
        XCTAssertLessThanOrEqual(backupTime, firstPage, "the copy was saved after a page changed")
        let menu: String = SubjectMenuLayout.title(of: .section, noun: laid.made.course.configuration.classNoun)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains("the \(menu) menu backed up the course as \(backup.lastPathComponent)"), trail
        )
    }

    /// 4. While the copy is saved, the sheet is in its saving stage and
    /// Publish and Not Now are greyed; afterwards it is done.
    func testTheSheetGreysPublishAndNotNowWhileTheCopyIsSaved() async throws {
        let laid: Press = try lay()
        var release: CheckedContinuation<Void, Never>?
        var copyStarted: CheckedContinuation<Void, Never>?
        LinksChecklistPublisher.copyMaker = { course, coursesDirectoryURL, occasion in
            if let started = copyStarted {
                copyStarted = nil
                started.resume()
            }
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                release = continuation
            }
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
        }
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: laid.made.course, sectionNumber: 1, workspaceURL: laid.made.root,
            offer: laid.offer, answered: nil, occasion: .fromTheBand
        )
        for row in model.rows {
            model.binding(for: row).wrappedValue = laid.ticked.contains(row.place)
        }
        XCTAssertFalse(model.isSavingACopy)
        var pressing: Task<Void, Never>?
        await withCheckedContinuation { (started: CheckedContinuation<Void, Never>) in
            copyStarted = started
            pressing = Task { @MainActor in
                await model.publish()
                // A press that never saved a copy ends the wait too, so the
                // test fails rather than hangs.
                if let started = copyStarted {
                    copyStarted = nil
                    started.resume()
                }
            }
        }
        XCTAssertEqual(model.stage, .savingACopy)
        XCTAssertTrue(model.isSavingACopy, "Publish and Not Now must be greyed while the copy is saved")
        let held: CheckedContinuation<Void, Never> = try XCTUnwrap(release)
        held.resume()
        await pressing?.value
        guard case .done = model.stage else {
            return XCTFail("Publish did not publish: \(model.stage)")
        }
        XCTAssertFalse(model.isSavingACopy)
    }

    /// 6. A second press of Publish while the copy is saved does nothing:
    /// no second copy, and the sheet stays in its saving stage (the pm-8
    /// review, LOW 2: closed by the stage, not by timing).
    func testASecondPressWhileTheCopyIsSavedDoesNothing() async throws {
        let laid: Press = try lay()
        var release: CheckedContinuation<Void, Never>?
        var copyStarted: CheckedContinuation<Void, Never>?
        var copiesAskedFor: Int = 0
        LinksChecklistPublisher.copyMaker = { course, coursesDirectoryURL, occasion in
            copiesAskedFor += 1
            if copiesAskedFor > 1 {
                // A second copy is never held, so the test fails rather than hangs.
                throw SystemFailure()
            }
            if let started = copyStarted {
                copyStarted = nil
                started.resume()
            }
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                release = continuation
            }
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
        }
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: laid.made.course, sectionNumber: 1, workspaceURL: laid.made.root,
            offer: laid.offer, answered: nil, occasion: .fromTheBand
        )
        for row in model.rows {
            model.binding(for: row).wrappedValue = laid.ticked.contains(row.place)
        }
        var pressing: Task<Void, Never>?
        await withCheckedContinuation { (started: CheckedContinuation<Void, Never>) in
            copyStarted = started
            pressing = Task { @MainActor in
                await model.publish()
                if let started = copyStarted {
                    copyStarted = nil
                    started.resume()
                }
            }
        }
        XCTAssertEqual(model.stage, .savingACopy)
        await model.publish()
        XCTAssertEqual(copiesAskedFor, 1, "a second press asked for a second copy")
        XCTAssertEqual(model.stage, .savingACopy, "a second press changed the sheet")
        let held: CheckedContinuation<Void, Never> = try XCTUnwrap(release)
        held.resume()
        await pressing?.value
        guard case .done = model.stage else {
            return XCTFail("Publish did not publish: \(model.stage)")
        }
        XCTAssertEqual(copiesAskedFor, 1)
    }

    /// 7. After the copy, while another change holds the Undo list, the
    /// pages' step waits off the main actor (#899 mac-c): the window
    /// answers, the sheet is still greyed (`.writing`), and once the list
    /// is let go the pages are published in one step. MUST FAIL with the
    /// step made on the main actor (`step.make()`): the probe cannot run
    /// until the wait is over.
    func testPublishWaitsForTheListInSightOnceTheCopyIsSaved() async throws {
        let laid: Press = try lay()
        try FileManager.default.createDirectory(at: laid.undoList, withIntermediateDirectories: true)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: laid.made.course, sectionNumber: 1, workspaceURL: laid.made.root,
            offer: laid.offer, answered: nil, occasion: .fromTheBand
        )
        for row in model.rows {
            model.binding(for: row).wrappedValue = laid.ticked.contains(row.place)
        }
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournal(folderURL: laid.undoList).lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = expectation(description: "the step is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        defer {
            UndoLock.aWaitBegins = nil
        }
        let pressing: Task<Void, Never> = Task { @MainActor in
            await model.publish()
        }
        await fulfillment(of: [waiting], timeout: 10)
        let seen: SheetWaitsInSightTests.SheetSeen = SheetWaitsInSightTests.SheetSeen()
        let probe: XCTestExpectation = expectation(description: "the window answers while the step waits")
        Task { @MainActor in
            seen.lines.append("stage \(model.stage), greyed \(model.isWaitingForThePress)")
            probe.fulfill()
        }
        await fulfillment(of: [probe], timeout: 10)
        holder.release()
        await pressing.value
        XCTAssertEqual(seen.lines, ["stage writing, greyed true"])
        guard case .done = model.stage else {
            return XCTFail("Publish did not publish: \(model.stage)")
        }
        XCTAssertFalse(model.isWaitingForThePress)
        XCTAssertEqual(try stepsOnTheList(laid), 1, "the pages are published in one step")
    }

    /// 8. A quit while Publish waits for the list waits for it, as a Save
    /// in hand is waited for (#899 mac-c, the review's LOW 4): the quit
    /// decides to wait, and its wait ends only once the pages are
    /// published. MUST FAIL with Publish run outside `ButtonWaitsForTheList`.
    func testAQuitWaitsForAPublishThatIsWaiting() async throws {
        let laid: Press = try lay()
        try FileManager.default.createDirectory(at: laid.undoList, withIntermediateDirectories: true)
        addTeardownBlock { @MainActor in
            FolderRenameRun.quitIsGoingAhead = false
        }
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: laid.made.course, sectionNumber: 1, workspaceURL: laid.made.root,
            offer: laid.offer, answered: nil, occasion: .fromTheBand
        )
        for row in model.rows {
            model.binding(for: row).wrappedValue = laid.ticked.contains(row.place)
        }
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournal(folderURL: laid.undoList).lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = expectation(description: "the step is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        defer {
            UndoLock.aWaitBegins = nil
        }
        let pressing: Task<Void, Never> = Task { @MainActor in
            await model.publish()
        }
        await fulfillment(of: [waiting], timeout: 10)

        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the Publish")
        let quit: Task<Bool, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            if case .done = model.stage {
                return true
            }
            return false
        }
        // The quit's wait reached before the lock is let go: a bound on
        // turns, not a time. Without the wait, the quit reads the stage now.
        var turns: Int = 0
        while turns < 200 {
            await Task.yield()
            turns += 1
        }
        holder.release()
        let publishedAtTheQuit: Bool = await quit.value
        await pressing.value
        XCTAssertTrue(publishedAtTheQuit, "the quit went on before the pages were published")
        XCTAssertFalse(ButtonWaitsForTheList.anyPressIsWaiting)
        XCTAssertEqual(try stepsOnTheList(laid), 1, "the pages are published in one step")
    }

    /// 5. The drawing: Not Now and Publish greyed while the copy is saved,
    /// and the wheel beside them speaks `LinksChecklistWording.wheel` (read
    /// as source, as `AccessibilityNamesTests` reads a view).
    func testTheSheetDrawsTheWheelAndGreysBothButtons() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Section/LinksChecklistSheet.swift")
        let view: String = try String(contentsOf: url, encoding: .utf8)
        let notNow: String = ".keyboardShortcut(.cancelAction)\n                .disabled(model.isWaitingForThePress)"
        XCTAssertTrue(view.contains(notNow), "Not Now is not greyed while the copy is saved")
        XCTAssertTrue(view.contains(".defaultButton(isEnabled: !model.shownTicked.isEmpty && !model.isWaitingForThePress)"),
                      "Publish is not greyed while the copy is saved")
        XCTAssertTrue(view.contains(".accessibilityLabel(Text(LinksChecklistWording.wheel))"),
                      "the wheel does not speak its name")
    }
}

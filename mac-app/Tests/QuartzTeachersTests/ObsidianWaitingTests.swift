import AppKit
import XCTest
@testable import QuartzTeachers

/// What follows "Close Obsidian and Open" (#1008, Russell's rulings 127 and
/// 132): the wait for Obsidian to close, the sheet, the alert and what opens
/// again, against `contracts/shared-rules.json` →
/// `obsidianNeverClosedUnasked` (`waiting`, `couldNotOpen`, `afterClosing`).
///
/// No test here reaches the teacher's Obsidian or its list.
@MainActor
final class ObsidianWaitingTests: XCTestCase {

    // MARK: - Types

    /// Obsidian as one case needs it: when it closes, how often its list
    /// refuses the course, and what was asked of it.
    @MainActor
    final class StandIn {

        // MARK: - Stored properties

        var running: Bool = true
        var failedWritesLeft: Int = 0
        var registered: Bool = false
        var opened: Bool = false
        var reopened: [[String]] = []
        var shown: [String] = []

        /// How long after Cancel Obsidian closes, in the case's own time.
        var closesAfterCancelSeconds: Double = 0

        /// The five seconds before each waiting sheet, in the order they
        /// began, when a test ends them itself.
        var timers: [CheckedContinuation<Void, Never>] = []

        /// Released when Obsidian closes.
        private var waiting: [CheckedContinuation<Void, Never>] = []

        // MARK: - Functions

        func untilClosed() async {
            if !running {
                return
            }
            await withCheckedContinuation { continuation in
                waiting.append(continuation)
            }
        }

        func close() {
            running = false
            let released: [CheckedContinuation<Void, Never>] = waiting
            waiting = []
            for continuation in released {
                continuation.resume()
            }
        }
    }

    struct TheListIsBusy: Error {}

    // MARK: - Setting up

    override func setUp() async throws {
        ObsidianFigureAddOnsThisRun.forget()
        ObsidianWait.forgetTheCancelledOne()
    }

    override func tearDown() async throws {
        ObsidianFigureAddOnsThisRun.forget()
        ObsidianWait.forgetTheCancelledOne()
    }

    // MARK: - The words

    func testTheWordsAndTheNumbersAreTheContracts() throws {
        let rules: [String: Any] = try ObsidianNeverClosedUnaskedTests.rules()
        let waiting: [String: Any] = try XCTUnwrap(rules["waiting"] as? [String: Any])
        XCTAssertEqual(waiting["title"] as? String, ObsidianWaitingWording.waitingTitle)
        XCTAssertEqual(waiting["message"] as? String, ObsidianWaitingWording.waitingMessage)
        XCTAssertEqual(waiting["cancel"] as? String, ObsidianWaitingWording.cancel)
        XCTAssertEqual(waiting["shownAfterSeconds"] as? Double, ObsidianWaitingWording.secondsBeforeTheSheet)

        let alert: [String: Any] = try XCTUnwrap(rules["couldNotOpen"] as? [String: Any])
        XCTAssertEqual(alert["title"] as? String, ObsidianWaitingWording.couldNotOpenTitle)
        XCTAssertEqual(alert["message"] as? String, ObsidianWaitingWording.couldNotOpenMessage)
        XCTAssertEqual(alert["likelyCauseLabel"] as? String, ObsidianWaitingWording.likelyCauseLabel)
        XCTAssertEqual(alert["likelyCauseValue"] as? String, ObsidianWaitingWording.likelyCauseValue)
        XCTAssertEqual(alert["cancel"] as? String, ObsidianWaitingWording.cancel)
        XCTAssertEqual(alert["tryAgain"] as? String, ObsidianWaitingWording.tryAgain)
        XCTAssertEqual(alert.count, 8, "every key is read: six words, the note and factsRule")
        XCTAssertEqual(
            ObsidianWaitingWording.couldNotOpenText(course: "ICS3U"),
            "ICS3U could not be added to Obsidian’s list.\n\nLikely cause: Another program, such as antivirus software, was using the list; or the disk is full"
        )

        let after: [String: Any] = try XCTUnwrap(rules["afterClosing"] as? [String: Any])
        XCTAssertEqual(after["tries"] as? Int, ObsidianWaitingWording.tries)
        XCTAssertEqual(after["secondsBetweenTries"] as? Double, ObsidianWaitingWording.secondsBetweenTries)
        XCTAssertEqual(after["reopensWithinSecondsOfCancel"] as? Double, ObsidianWaitingWording.secondsReopenedAfterCancel)
    }

    // MARK: - The route

    /// Every case of `afterClosing.cases`, through the route itself.
    func testEveryCaseAfterClosing() async throws {
        let after: [String: Any] = try XCTUnwrap(try ObsidianNeverClosedUnaskedTests.rules()["afterClosing"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(after["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 14)
        for testCase in cases {
            try await play(testCase)
        }
    }

    /// Another close agreed to after a Cancel, in any window, reads what is
    /// open for itself, so the cancelled wait opens nothing again.
    func testAnotherCloseTakesTheCancelledWaitsPlace() async throws {
        let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        let standIn: StandIn = StandIn()
        stand(in: standIn, for: made, sheetComesUp: true)

        let first: Task<Void, Never> = try agreeToClose(made)
        try await reach("the sheet") { made.workspace.obsidianWaitingRequest != nil }
        made.workspace.cancelWaitingForObsidian()

        let other: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        stand(in: standIn, for: other, sheetComesUp: true)
        let second: Task<Void, Never> = try agreeToClose(other)
        try await reach("the second sheet") { other.workspace.obsidianWaitingRequest != nil }
        standIn.close()
        await first.value
        await second.value
        XCTAssertEqual(standIn.reopened, [["/w/ICS3U"]], "opened again once, by the second")
        XCTAssertTrue(standIn.opened)
    }

    /// Try Again with Obsidian open again closes nothing unasked: the
    /// question comes back.
    func testTryAgainNeverClosesAnObsidianOpenedMeanwhile() async throws {
        let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        let standIn: StandIn = StandIn()
        standIn.failedWritesLeft = ObsidianWaitingWording.tries
        stand(in: standIn, for: made, sheetComesUp: false)
        let closing: Task<Void, Never> = try agreeToClose(made)
        await closing.value
        let failed: ObsidianNotAddedRequest = try XCTUnwrap(made.workspace.obsidianNotAddedRequest)
        standIn.running = true
        await made.workspace.answerObsidianNotAdded(failed, tryAgain: true)
        XCTAssertNotNil(made.workspace.obsidianClosingRequest, "not asked")
        XCTAssertFalse(standIn.registered, "written under a running Obsidian")
        XCTAssertTrue(standIn.running)
    }

    /// Two presses inside five seconds, and Cancel on the sheet that comes:
    /// it is the second's, it does not come back, and nothing is up once
    /// Obsidian has closed. Until the review of this branch the first
    /// press's sheet came up too, and again after Cancel.
    func testTwoPressesAndACancelLeaveNoSheetBehind() async throws {
        let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        let standIn: StandIn = StandIn()
        stand(in: standIn, for: made, sheetComesUp: true)
        made.workspace.obsidianOpening.beforeTheWaitingSheet = {
            await withCheckedContinuation { continuation in
                standIn.timers.append(continuation)
            }
        }
        let first: Task<Void, Never> = try agreeToClose(made)
        try await reach("the first wait") { standIn.timers.count == 1 }
        let section: URL = made.course.sectionDirectoryURL(forSection: 1)
        let second: Task<Void, Never> = Task { @MainActor in
            await made.workspace.answerObsidianClosing(
                ObsidianClosingRequest(course: made.course, folder: section), closeObsidian: true
            )
        }
        try await reach("the second wait") { standIn.timers.count == 2 }

        standIn.timers[0].resume()
        await settle()
        XCTAssertNil(made.workspace.obsidianWaitingRequest, "the first press's sheet came up")
        standIn.timers[1].resume()
        try await reach("the sheet") { made.workspace.obsidianWaitingRequest != nil }
        XCTAssertEqual(made.workspace.obsidianWaitingRequest?.folder, section, "the sheet of another press")
        made.workspace.cancelWaitingForObsidian()
        await settle()
        XCTAssertNil(made.workspace.obsidianWaitingRequest, "the sheet came back after Cancel")
        standIn.close()
        await first.value
        await second.value
        XCTAssertNil(made.workspace.obsidianWaitingRequest, "the sheet stayed up after Obsidian closed")
        XCTAssertFalse(standIn.opened)
        XCTAssertEqual(standIn.reopened, [["/w/ICS3U"]], "opened again once, by the wait that was cancelled")
    }

    /// A cancelled wait's five seconds bring no sheet up.
    func testACancelledWaitBringsNoSheet() async throws {
        let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        let standIn: StandIn = StandIn()
        stand(in: standIn, for: made, sheetComesUp: true)
        made.workspace.obsidianOpening.beforeTheWaitingSheet = {
            await withCheckedContinuation { continuation in
                standIn.timers.append(continuation)
            }
        }
        let first: Task<Void, Never> = try agreeToClose(made)
        try await reach("the first wait") { standIn.timers.count == 1 }
        made.workspace.obsidianWait?.cancel(limit: { try? await Task.sleep(for: .seconds(600)) })
        standIn.timers[0].resume()
        await settle()
        XCTAssertNil(made.workspace.obsidianWaitingRequest, "a cancelled wait's sheet came up")
        standIn.close()
        await first.value
        XCTAssertNil(made.workspace.obsidianWaitingRequest)
    }

    /// The assistant waits for the tries too, and says nothing was opened
    /// when they all fail; the window shows the alert.
    func testTheAssistantsPressWaitsForTheTries() async throws {
        for failedWrites in [ObsidianWaitingWording.tries - 1, ObsidianWaitingWording.tries] {
            let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
            let standIn: StandIn = StandIn()
            standIn.running = false
            standIn.failedWritesLeft = failedWrites
            stand(in: standIn, for: made, sheetComesUp: false)
            let press: OpenInObsidianPress = await made.workspace.openInObsidianAndWait(course: made.course, sectionNumber: 1) { _ in }
            if failedWrites < ObsidianWaitingWording.tries {
                XCTAssertTrue(standIn.opened)
                XCTAssertNotEqual(press, .didNotOpen)
                XCTAssertNil(made.workspace.obsidianNotAddedRequest)
            } else {
                XCTAssertFalse(standIn.opened)
                XCTAssertEqual(press, .didNotOpen)
                XCTAssertNotNil(made.workspace.obsidianNotAddedRequest)
            }
        }
    }

    // MARK: - The wait

    /// Listening starts before the first look: a quit that comes during the
    /// look itself still ends the wait.
    func testAQuitDuringTheFirstLookEndsTheWait() async {
        let center: NotificationCenter = NotificationCenter()
        let me: NSRunningApplication = NSRunningApplication.current
        var ended: Bool = false
        let wait: Task<Void, Never> = Task { @MainActor in
            await FolderActions.waitUntilClosed(notices: center, running: {
                center.post(
                    name: NSWorkspace.didTerminateApplicationNotification, object: nil,
                    userInfo: [NSWorkspace.applicationUserInfoKey: me]
                )
                return [me.processIdentifier]
            })
            ended = !Task.isCancelled
        }
        await settle()
        // Lets a wait that missed the notice go, so the test always ends.
        wait.cancel()
        await wait.value
        XCTAssertTrue(ended, "the quit was missed")
    }

    /// The wait ends on the notice that the app has quit, and on nothing
    /// before it: another app's quitting does not end it.
    func testTheWaitEndsWhenTheNoticeComes() async throws {
        let center: NotificationCenter = NotificationCenter()
        var ended: Bool = false
        let me: NSRunningApplication = NSRunningApplication.current
        // Another app of the Mac's, for the notice that must not end it.
        let finder: NSRunningApplication = try XCTUnwrap(
            NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.finder").first
        )
        let wait: Task<Void, Never> = Task { @MainActor in
            // The Mac's own list never catches up here: the notice counts.
            await FolderActions.waitUntilClosed(notices: center, running: { return [me.processIdentifier] })
            ended = true
        }
        await Task.yield()
        center.post(name: NSWorkspace.didTerminateApplicationNotification, object: nil, userInfo: [NSWorkspace.applicationUserInfoKey: finder])
        for _ in 1...20 {
            await Task.yield()
        }
        XCTAssertFalse(ended, "another app's quitting ended the wait")
        center.post(name: NSWorkspace.didTerminateApplicationNotification, object: nil, userInfo: [NSWorkspace.applicationUserInfoKey: me])
        await wait.value
        XCTAssertTrue(ended)
    }

    /// A dropped wait stops listening: cancelling it ends it, with no quit.
    func testCancellingTheWaitEndsIt() async {
        var ended: Bool = false
        let wait: Task<Void, Never> = Task { @MainActor in
            await FolderActions.waitUntilClosed(notices: NotificationCenter(), running: { return [1] })
            ended = true
        }
        await settle()
        XCTAssertFalse(ended, "ended with Obsidian running")
        wait.cancel()
        await settle()
        XCTAssertTrue(ended, "still waiting after it was cancelled")
    }

    /// Nothing running: no wait at all.
    func testNothingRunningIsNoWait() async {
        await FolderActions.waitUntilClosed(notices: NotificationCenter(), running: { return [] })
    }

    // MARK: - The list

    /// Obsidian not running, and its list cannot take the course: nothing is
    /// handed over, since a link would only show Obsidian's own error.
    func testNoLinkIsHandedOverWhenTheCourseCouldNotBeAdded() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        let vault: URL = folder.appendingPathComponent("MPM2D")
        try FileManager.default.createDirectory(at: vault, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        try Data("{\"vaults\":".utf8).write(to: list)
        var handedOver: Int = 0
        let handOver: (URL) -> ObsidianHandOver = { _ in
            handedOver += 1
            return .handedOver
        }
        XCTAssertEqual(
            FolderActions.open(target: vault, vaultURL: vault, registryFileURL: list, running: false, handOver: handOver), .notAdded
        )
        XCTAssertEqual(handedOver, 0)
        try FileManager.default.removeItem(at: list)
        XCTAssertEqual(
            FolderActions.open(target: vault, vaultURL: vault, registryFileURL: list, running: false, handOver: handOver), .handedOver
        )
        XCTAssertEqual(handedOver, 1)
    }

    /// A list whose vaults are in a shape Plantoir does not know is not one
    /// it can add to: writing it would lose them all.
    func testAListOfAnotherShapeIsNeverReplaced() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        for text in ["{\"vaults\":[{\"path\":\"/w/A\"}],\"x\":1}", "", "[]"] {
            let before: Data = Data(text.utf8)
            try before.write(to: list)
            XCTAssertThrowsError(try FolderActions.registerVault(at: URL(fileURLWithPath: "/w/MPM2D"), registryFileURL: list), text)
            XCTAssertEqual(try Data(contentsOf: list), before)
            XCTAssertNil(FolderActions.registryData(afterRegisteringVaultAt: "/w/MPM2D", in: before, identifier: "a", timestamp: 1), text)
        }
    }

    /// The rename's write is whole or not at all too: the new list takes the
    /// old one's place, and the old one is never written over.
    func testTheRenameNeverWritesOverTheOldList() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        let before: Data = try XCTUnwrap(try? ObsidianFigureAddOnsTests.registry(vaults: ["/w/ICS3U"], open: true))
        try before.write(to: list)
        let old: FileHandle = try FileHandle(forReadingFrom: list)
        defer {
            try? old.close()
        }
        FolderActions.repointVaults(under: "/w/ICS3U", to: "/w/ICS4U", registryFileURL: list)
        XCTAssertEqual(try old.readToEnd(), before, "the old list was written over")
        XCTAssertTrue(FolderActions.folderIsInRegisteredVault("/w/ICS4U", registryData: try Data(contentsOf: list)))
    }

    /// A list that is there but cannot be read is left exactly as it is, and
    /// the course counts as not added. Until #1008 a new list, holding this
    /// course alone, was written over it.
    func testAListThatCannotBeReadIsNeverReplaced() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        let cutShort: Data = Data("{\"vaults\":{\"a\":{\"path\":\"/w/ICS3U\"".utf8)
        try cutShort.write(to: list)
        XCTAssertThrowsError(try FolderActions.registerVault(at: URL(fileURLWithPath: "/w/MPM2D"), registryFileURL: list))
        XCTAssertEqual(try Data(contentsOf: list), cutShort)
    }

    /// The course joins the list beside what is there, once.
    func testTheCourseJoinsTheListOnce() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        let first: URL = URL(fileURLWithPath: "/w/ICS3U")
        let second: URL = URL(fileURLWithPath: "/w/MPM2D")
        try FolderActions.registerVault(at: first, registryFileURL: list)
        try FolderActions.registerVault(at: second, registryFileURL: list)
        try FolderActions.registerVault(at: second, registryFileURL: list)
        let registry: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: list)) as? [String: Any])
        let vaults: [String: Any] = try XCTUnwrap(registry["vaults"] as? [String: Any])
        XCTAssertEqual(vaults.count, 2)
    }

    /// A folder that takes no writing: the write fails, and says so.
    func testAWriteThatFailsIsNotSwallowed() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("obsidian-list-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o500], ofItemAtPath: folder.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: folder.path)
            try? FileManager.default.removeItem(at: folder)
        }
        let list: URL = folder.appendingPathComponent("obsidian.json")
        XCTAssertThrowsError(try FolderActions.registerVault(at: URL(fileURLWithPath: "/w/MPM2D"), registryFileURL: list))
    }

    // MARK: - The sheet

    /// The sheet says what the drawing says, and Escape is its Cancel.
    func testTheSheetSaysTheDrawingsWordsAndEscapeCancels() throws {
        var cancels: Int = 0
        let host: SheetHost = SheetHost(ObsidianWaitingSheet(courseCode: "ICS3U", cancel: { cancels += 1 }))
        defer {
            host.close()
        }
        let sheet: NSWindow = try XCTUnwrap(host.sheet, "no sheet was presented")
        let escape: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: sheet.windowNumber,
            context: nil, characters: "\u{1b}", charactersIgnoringModifiers: "\u{1b}", isARepeat: false, keyCode: 53
        ))
        XCTAssertTrue(sheet.performKeyEquivalent(with: escape), "Escape reached no button")
        XCTAssertEqual(cancels, 1)
        XCTAssertFalse(host.reachedAScreen, "the sheet reached a display")
    }

    // MARK: - Helpers

    /// Plays one case of the contract through the route.
    private func play(_ testCase: [String: Any]) async throws {
        let name: String = try XCTUnwrap(testCase["name"] as? String)
        let closes: String = try XCTUnwrap(testCase["closes"] as? String, name)
        let cancelsTheWait: Bool = try XCTUnwrap(testCase["cancelsTheWait"] as? Bool, name)
        let answer: String? = testCase["answer"] as? String
        let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any], name)

        ObsidianWait.forgetTheCancelledOne()
        let made: ObsidianNeverClosedUnaskedTests.Driven = try ObsidianNeverClosedUnaskedTests.drive(for: self)
        let standIn: StandIn = StandIn()
        standIn.failedWritesLeft = try XCTUnwrap(testCase["failedWrites"] as? Int, name)
        standIn.closesAfterCancelSeconds = testCase["closesAfterCancelSeconds"] as? Double ?? 0
        let isRunning: Bool = closes != "notRunning"
        standIn.running = isRunning
        let sheetComesUp: Bool = isRunning && closes != "atOnce"
        stand(in: standIn, for: made, sheetComesUp: sheetComesUp)

        let closing: Task<Void, Never>
        if isRunning {
            closing = try agreeToClose(made)
        } else {
            made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
            XCTAssertNil(made.workspace.obsidianClosingRequest, name + ": asked with nothing to close")
            let adding: Task<ObsidianHandOver, Never>? = made.workspace.obsidianAddingWork
            closing = Task { @MainActor in
                _ = await adding?.value
            }
        }
        if sheetComesUp {
            try await reach(name + ": the sheet") { made.workspace.obsidianWaitingRequest != nil }
            standIn.shown.append("waiting")
            if cancelsTheWait {
                made.workspace.cancelWaitingForObsidian()
                XCTAssertNil(made.workspace.obsidianWaitingRequest, name)
                await settle()
            }
            if closes == "afterTheSheet" {
                standIn.close()
            }
        }
        if closes != "never" {
            await closing.value
            XCTAssertNil(made.workspace.obsidianWaitingRequest, name + ": the sheet stayed up")
        }
        if let failed = made.workspace.obsidianNotAddedRequest {
            standIn.shown.append("couldNotOpen")
            XCTAssertNotNil(answer, name + ": an alert nobody expected")
            await made.workspace.answerObsidianNotAdded(failed, tryAgain: answer == "tryAgain")
            if made.workspace.obsidianNotAddedRequest != nil {
                standIn.shown.append("couldNotOpen")
            }
        }

        XCTAssertEqual(standIn.shown, expected["shows"] as? [String], name)
        XCTAssertEqual(standIn.opened, expected["opensTheCourse"] as? Bool, name)
        XCTAssertEqual(standIn.registered, expected["opensTheCourse"] as? Bool, name + ": in the list")
        let opensAgain: Bool = try XCTUnwrap(expected["opensAgain"] as? Bool, name)
        XCTAssertEqual(standIn.reopened, opensAgain ? [["/w/ICS3U"]] : [], name)
        XCTAssertNil(made.workspace.obsidianClosingRequest, name + ": asked again")

        var lines: [String] = []
        for key in try XCTUnwrap(expected["trail"] as? [String], name) {
            let outcome: ObsidianClosingTrail.Outcome = try XCTUnwrap(ObsidianClosingTrail.Outcome(rawValue: key), name)
            lines.append(ObsidianClosingTrail.line(outcome, course: made.course.code))
        }
        XCTAssertEqual(ObsidianWaitingTests.closingLines(course: made.course.code), lines, name)

        // A wait that never ends is let go, so nothing outlives the test.
        if closes == "never" {
            ObsidianWait.forgetTheCancelledOne()
            made.workspace.obsidianWait?.end()
            standIn.close()
            await closing.value
        }
    }

    /// Opens the course, and answers "Close Obsidian and Open".
    private func agreeToClose(_ made: ObsidianNeverClosedUnaskedTests.Driven) throws -> Task<Void, Never> {
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        let request: ObsidianClosingRequest = try XCTUnwrap(made.workspace.obsidianClosingRequest, "no question")
        return Task { @MainActor in
            await made.workspace.answerObsidianClosing(request, closeObsidian: true)
        }
    }

    /// Puts the stand-in behind every door of the route. Obsidian closes the
    /// moment it is asked to, unless the sheet is to come up first.
    private func stand(in standIn: StandIn, for made: ObsidianNeverClosedUnaskedTests.Driven, sheetComesUp: Bool) {
        let course: Course = made.course
        made.workspace.obsidianOpening.isRunning = { return standIn.running }
        made.workspace.obsidianOpening.registryData = {
            var vaults: [String] = ["/w/ICS3U"]
            if standIn.registered {
                vaults.append(course.directoryURL.path)
            }
            return try? ObsidianFigureAddOnsTests.registry(vaults: vaults, open: true)
        }
        made.workspace.obsidianOpening.askToQuit = {
            if !sheetComesUp {
                standIn.close()
            }
        }
        made.workspace.obsidianOpening.untilClosed = { await standIn.untilClosed() }
        made.workspace.obsidianOpening.beforeTheWaitingSheet = {
            if !sheetComesUp {
                // Longer than any test: cancelled when Obsidian closes.
                try? await Task.sleep(for: .seconds(600))
            }
        }
        made.workspace.obsidianOpening.afterCancel = { seconds in
            // The limit is over before Obsidian closes, or never comes.
            if standIn.closesAfterCancelSeconds <= seconds {
                try? await Task.sleep(for: .seconds(600))
            }
        }
        made.workspace.obsidianOpening.betweenTries = {}
        made.workspace.obsidianOpening.register = { _ in
            if standIn.failedWritesLeft > 0 {
                standIn.failedWritesLeft -= 1
                throw TheListIsBusy()
            }
            standIn.registered = true
        }
        made.workspace.obsidianOpening.reopen = { paths in
            standIn.reopened.append(paths)
        }
        made.workspace.obsidianOpening.open = { _, vault in
            // As FolderActions.open: added first when it is not in the list.
            if !standIn.registered {
                do {
                    try made.workspace.obsidianOpening.register(vault)
                } catch {
                    return .notAdded
                }
            }
            standIn.opened = true
            return .handedOver
        }
    }

    /// Lets everything that can run do so.
    private func settle() async {
        for _ in 1...50 {
            await Task.yield()
        }
    }

    /// Lets the route run until `condition` holds.
    private func reach(_ what: String, _ condition: () -> Bool) async throws {
        for _ in 1...1000 {
            if condition() {
                return
            }
            await Task.yield()
        }
        XCTFail("never reached " + what)
    }

    /// The closing question's own lines on the trail, in order.
    private static func closingLines(course: String) -> [String] {
        var found: [String] = []
        for line in ObsidianNeverClosedUnaskedTests.trail().components(separatedBy: "\n") {
            for outcome in ObsidianClosingTrail.Outcome.allCases {
                if line.contains(ObsidianClosingTrail.line(outcome, course: course)) {
                    found.append(ObsidianClosingTrail.line(outcome, course: course))
                }
            }
        }
        return found
    }
}

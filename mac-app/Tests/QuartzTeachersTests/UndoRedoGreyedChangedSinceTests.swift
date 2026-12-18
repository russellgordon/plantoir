import AppKit
import Synchronization
import XCTest
@testable import QuartzTeachers

/// A web host whose FIRST reading of the live version is held, after it is
/// read, until the test lets it go: a late answer, made without a clock.
nonisolated final class HeldWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    let base: FakeWebsiteHost

    /// The hold as it stands, under one lock (#1094): the reading parks on
    /// one task while the test waits and releases on another.
    struct State: Sendable {

        // MARK: - Stored properties

        var heldOnce: Bool = false

        var released: Bool = false

        var waiting: CheckedContinuation<Void, Never>? = nil

        /// Whether the held reading has been read and is waiting.
        var holding: Bool = false

        var waitingForTheHold: CheckedContinuation<Void, Never>? = nil
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Initializer

    init(base: FakeWebsiteHost) {
        self.base = base
    }

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return base.live(destination: destination, site: site)
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return base.makeLive(destination: destination, site: site, version: version)
    }

    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive {
        let read: UndoWebsiteLive = base.live(destination: destination, site: site)
        if takeTheHold() {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                park(continuation)
            }
        }
        return read
    }

    /// Returns once the first reading has been read and is held, so a test
    /// knows what it read before it changes the website.
    func untilHeld() async {
        await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
            let isHolding: Bool = state.withLock { (held: inout State) -> Bool in
                if held.holding {
                    return true
                }
                held.waitingForTheHold = continuation
                return false
            }
            if isHolding {
                continuation.resume()
            }
        }
    }

    /// Lets the held reading answer.
    func release() {
        let parked: CheckedContinuation<Void, Never>? = state.withLock { (held: inout State) -> CheckedContinuation<Void, Never>? in
            held.released = true
            let parked: CheckedContinuation<Void, Never>? = held.waiting
            held.waiting = nil
            return parked
        }
        parked?.resume()
    }

    private func takeTheHold() -> Bool {
        return state.withLock { (held: inout State) -> Bool in
            if held.heldOnce {
                return false
            }
            held.heldOnce = true
            return true
        }
    }

    private func park(_ continuation: CheckedContinuation<Void, Never>) {
        let (watcher, isReleased): (CheckedContinuation<Void, Never>?, Bool) = state.withLock { (held: inout State) -> (CheckedContinuation<Void, Never>?, Bool) in
            held.holding = true
            let watcher: CheckedContinuation<Void, Never>? = held.waitingForTheHold
            held.waitingForTheHold = nil
            if held.released {
                return (watcher, true)
            }
            held.waiting = continuation
            return (watcher, false)
        }
        watcher?.resume()
        if isReleased {
            continuation.resume()
        }
    }
}

/// #1071 D7: "Redo shouldn't be offered if the website was changed after
/// an undo." When the step Redo would take next is a Deploy on Netlify or
/// Cloudflare, Plantoir asks the host which version is live, off the main
/// actor, once when that step becomes the next Redo and again when
/// Plantoir comes to the front, and greys Redo Deploy with the line
/// `redoGreyedChangedSince` when it is not the one the Undo left. Until an
/// answer comes, or when none comes: offered. The answer is kept with the
/// step and the list's state it was asked for.
///
/// Built on `UndoDeployGreyedTests` (its stand-in deploy, list and fake
/// facts); the host is `FakeWebsiteHost`, never a real one.
extension UndoDeployGreyedTests {

    // MARK: - Helpers

    /// The menu's state over this folder's list, asking `website` about a
    /// Redo Deploy.
    func menuState(asking website: UndoWebsiteHost) throws -> UndoMenuState {
        let list: UndoJournal = try journal()
        let workingFolder: URL = root
        return UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder },
            deployFacts: facts.facts,
            redoHost: { () -> UndoWebsiteHost? in
                return website
            }
        )
    }

    /// How many times the host was asked which version is live.
    func liveReadings() -> Int {
        var count: Int = 0
        for call in host.everyCall() where call.hasPrefix("live ") {
            count += 1
        }
        return count
    }

    /// A Netlify deploy, then Undo Deploy: the website shows 5a9e01 again.
    func deployAndUndo() async throws {
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", UndoWebsiteLive.version("6751b2"))
        try await choose(.backward)
        XCTAssertEqual(said, [], "the Undo went in")
        XCTAssertEqual(host.shown("netlify", "3f1c"), UndoWebsiteLive.version("5a9e01"))
    }

    var changedSinceLine: String {
        return "Section 1\u{2019}s website was changed after you undid this deploy."
    }

    // MARK: - Tests (#1071 D7)

    /// (D7-1) The website changed after the Undo: Redo Deploy is greyed,
    /// titled, with the ruled line; offered until the answer comes.
    func testRedoIsGreyedWhenTheWebsiteChangedAfterTheUndo() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        let redo: UndoMenuAnswer = state.answers.redo
        XCTAssertFalse(redo.isEnabled)
        XCTAssertTrue(redo.title.hasPrefix("Redo Deploy"), redo.title)
        XCTAssertEqual(redo.reason, changedSinceLine)
        XCTAssertEqual(redo.reason, words("redoGreyedChangedSince", host: "Netlify"), "the contract's line")
    }

    /// (D7-2) The website still shows what the Undo left: offered.
    func testRedoIsOfferedWhenTheWebsiteShowsWhatTheUndoLeft() async throws {
        try await deployAndUndo()
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        XCTAssertTrue(state.answers.redo.isEnabled)
        XCTAssertNil(state.answers.redo.reason)
    }

    /// (D7-3) The host does not answer: "cannot tell", offered.
    func testNoAnswerFromTheHostIsOffered() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.notAnswered)
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        XCTAssertTrue(state.answers.redo.isEnabled)
        XCTAssertNil(state.answers.redo.reason)
    }

    /// (D7-4) Asked once for the step, never on reading the menu, and again
    /// when Plantoir comes to the front.
    func testAskedOnceAndAgainWhenPlantoirComesToTheFront() async throws {
        try await deployAndUndo()
        let before: Int = liveReadings()
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        XCTAssertEqual(liveReadings(), before + 1, "asked when the step became the next Redo")
        await state.refresh()
        await state.hostAnswered()
        _ = state.answers
        XCTAssertEqual(liveReadings(), before + 1, "not again at another refresh, nor on reading the menu")
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        state.startListening()
        let refreshed: XCTestExpectation = expectation(description: "a refresh after Plantoir came to the front")
        refreshed.assertForOverFulfill = false
        state.answered = {
            refreshed.fulfill()
        }
        NotificationCenter.default.post(name: NSApplication.didBecomeActiveNotification, object: nil)
        await fulfillment(of: [refreshed], timeout: 30)
        state.answered = nil
        await state.hostAnswered()
        state.stopListening()
        XCTAssertEqual(liveReadings(), before + 2, "asked again when Plantoir came to the front")
        XCTAssertFalse(state.answers.redo.isEnabled)
        XCTAssertEqual(state.answers.redo.reason, changedSinceLine)
    }

    /// (D7-5) A late answer, asked for the same step in an earlier state
    /// of the list, changes nothing.
    func testALateAnswerForAnotherStateChangesNothing() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        let held: HeldWebsiteHost = HeldWebsiteHost(base: host)
        let state: UndoMenuState = try menuState(asking: held)
        // Asked, read "changed", held before it answers. Wait until the
        // reading is taken: the asking runs on its own, so without this the
        // website could be changed back before it reads (the director's
        // proof of row 2, 2026-12-17).
        await state.refresh()
        await held.untilHeld()
        // Meanwhile the website shows the Undo's version again, and the
        // teacher redoes and undoes the deploy: the list's state moves on.
        host.show("netlify", "3f1c", UndoWebsiteLive.version("5a9e01"))
        try await choose(.forward)
        try await choose(.backward)
        XCTAssertEqual(said, [], "the Redo and the second Undo went in")
        await state.refresh()
        held.release()
        await state.hostAnswered()
        await state.refresh()
        XCTAssertTrue(state.answers.redo.isEnabled, "the late answer was for the list as it was")
        XCTAssertNil(state.answers.redo.reason)
    }

    /// (D7-6) A deploy made inside Plantoir after the Undo drops the Redo;
    /// the host is not asked.
    func testASiblingDeployDropsTheRedoAndAsksNothing() async throws {
        try await deployAndUndo()
        try await deploy(to: [netlify])
        let before: Int = liveReadings()
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        XCTAssertFalse(state.answers.redo.isEnabled)
        XCTAssertNil(state.answers.redo.reason)
        XCTAssertEqual(liveReadings(), before, "no asking for a Redo that is gone")
    }

    /// (D7-7) A Redo chosen before the answer comes, and refused by the
    /// move: no alert, and its trail line.
    func testARedoChosenBeforeTheAnswerWritesItsTrailLine() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        try await choose(.forward)
        XCTAssertEqual(said, [])
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("Redo Deploy"), trail)
        XCTAssertTrue(trail.contains("from the Edit menu was refused"), trail)
    }

    /// (D7-8) Under the test host the app asks no real host.
    func testUnderTheTestHostTheAppAsksNoHost() {
        XCTAssertNil(UndoRedoChangedSince.appsHost())
    }

    /// (D7-9) An Undo Deploy next is never asked about: only a Redo.
    func testAnUndoDeployIsNeverAsked() async throws {
        try await deploy(to: [netlify])
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        XCTAssertEqual(host.everyCall(), [], "the host is asked only about a Redo Deploy")
    }

    /// (D7-10) Redo chosen from the built-in assistant's window is greyed
    /// by the same kept answer, and moves nothing.
    func testTheAssistantWindowsRedoIsGreyedToo() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        await state.hostAnswered()
        let rollBacksBefore: [String] = host.rollBacks()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return UndoOutcome.nothingToUndo
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (_: String) in },
            sayTitled: { (_: String, _: String) in },
            showSection: { (_: String, _: Int, _: String?, _: WorkspaceModel?) in }
        )
        let folderPath: String = UndoMenuFront.canonicalFolderPath(of: root) ?? root.path
        let result: EditUndoForTheWindow = await model.chooseFromTheAssistantWindow(
            .forward, folderPath: folderPath, courseCode: "ICS3U"
        )
        XCTAssertEqual(result, EditUndoForTheWindow.greyed)
        XCTAssertEqual(host.rollBacks(), rollBacksBefore)
    }

    // MARK: - Tests (the D7 review's three LOWs)

    /// (D7-11) Plantoir comes to the front with no Redo Deploy in front
    /// (here, no working folder): the folder's Redo Deploy is asked again
    /// when it is in front once more, not passed over.
    func testComingToTheFrontIsKeptUntilTheRedoIsInFront() async throws {
        try await deployAndUndo()
        let list: UndoJournal = try journal()
        let workingFolder: URL = root
        let folderPath: String? = UndoMenuFront.canonicalFolderPath(of: workingFolder)
        var front: UndoMenuFront = UndoMenuFront(workingFolderPath: folderPath, courseCode: "ICS3U")
        let website: FakeWebsiteHost = host
        let state: UndoMenuState = UndoMenuState(
            listOfFolder: { (path: String?) -> UndoJournal? in
                if path == nil {
                    return nil
                }
                return list
            },
            frontWindow: { front },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder },
            deployFacts: facts.facts,
            redoHost: { () -> UndoWebsiteHost? in
                return website
            }
        )
        let before: Int = liveReadings()
        await state.refresh()
        await state.hostAnswered()
        XCTAssertEqual(liveReadings(), before + 1)
        XCTAssertTrue(state.answers.redo.isEnabled)
        // Away: the website is changed; Plantoir comes back with no folder in front.
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        front = UndoMenuFront.noWindow
        state.noteCameToTheFront()
        await state.refresh()
        await state.hostAnswered()
        // The folder's window comes to the front.
        front = UndoMenuFront(workingFolderPath: folderPath, courseCode: "ICS3U")
        await state.refresh()
        await state.hostAnswered()
        XCTAssertEqual(liveReadings(), before + 2, "asked again once the Redo Deploy was in front")
        XCTAssertFalse(state.answers.redo.isEnabled)
        XCTAssertEqual(state.answers.redo.reason, changedSinceLine)
    }

    /// (D7-12) A finished asking is not kept.
    func testAFinishedAskingIsNotKept() async throws {
        try await deployAndUndo()
        let state: UndoMenuState = try menuState(asking: host)
        await state.refresh()
        let refreshedByTheAnswer: XCTestExpectation = expectation(description: "the answer refreshed the menu")
        refreshedByTheAnswer.assertForOverFulfill = false
        state.answered = {
            refreshedByTheAnswer.fulfill()
        }
        await fulfillment(of: [refreshedByTheAnswer], timeout: 30)
        state.answered = nil
        XCTAssertEqual(state.askingsUnanswered, 0)
    }

    /// (D7-13) Two askings for one Redo in flight: the older one, landing
    /// last, does not overwrite the newer answer.
    func testAnOlderAskingLandingLastIsDropped() async throws {
        try await deployAndUndo()
        host.show("netlify", "3f1c", UndoWebsiteLive.version("67later"))
        let held: HeldWebsiteHost = HeldWebsiteHost(base: host)
        let state: UndoMenuState = try menuState(asking: held)
        await state.refresh()
        await held.untilHeld()
        // Put back before Plantoir comes to the front: the newer asking reads it.
        host.show("netlify", "3f1c", UndoWebsiteLive.version("5a9e01"))
        state.noteCameToTheFront()
        await state.refresh()
        let newerAnswered: XCTestExpectation = expectation(description: "the newer asking answered")
        newerAnswered.assertForOverFulfill = false
        state.answered = {
            newerAnswered.fulfill()
        }
        await fulfillment(of: [newerAnswered], timeout: 30)
        state.answered = nil
        held.release()
        await state.hostAnswered()
        await state.refresh()
        XCTAssertTrue(state.answers.redo.isEnabled, "the older answer landed last and was dropped")
        XCTAssertNil(state.answers.redo.reason)
    }
}

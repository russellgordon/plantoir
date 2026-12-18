import XCTest
import Foundation
@testable import QuartzTeachers

/// #1094 P1: every box a thread waits on, and every holder of observer
/// tokens, is checkably `Sendable`. The boxes hand one answer from one thread
/// to another that blocks for it, so each test here runs the hand-over for
/// real, across threads. A waiting thread fulfils an expectation with a 5 s
/// timeout, so a broken box fails the test rather than hanging the run.
final class ConditionBoxesTests: XCTestCase {

    // MARK: - UndoWebsiteAnswerBox

    func testAnAnswerFinishedBeforeTheWaitIsHandedOn() {
        let box: UndoWebsiteAnswerBox = UndoWebsiteAnswerBox()
        let body: Data = Data("the host's answer".utf8)
        box.finish(status: 204, data: body)
        let answer: (status: Int, data: Data)? = box.waitForTheAnswer()
        XCTAssertEqual(answer?.status, 204)
        XCTAssertEqual(answer?.data, body)
    }

    func testAnAnswerFinishedOnAnotherThreadWakesTheWaitingThread() {
        let box: UndoWebsiteAnswerBox = UndoWebsiteAnswerBox()
        let body: Data = Data("from URLSession's thread".utf8)
        let seen: LockedValue<(status: Int, data: Data)?> = LockedValue(nil)
        let waited: XCTestExpectation = expectation(description: "the waiting thread was handed the answer")
        let waiter: Thread = Thread {
            seen.value = box.waitForTheAnswer()
            waited.fulfill()
        }
        waiter.start()
        let finisher: Thread = Thread {
            box.finish(status: 200, data: body)
        }
        finisher.start()
        wait(for: [waited], timeout: 5)
        XCTAssertEqual(seen.value?.status, 200)
        XCTAssertEqual(seen.value?.data, body)
    }

    func testAnAnswerWithNoStatusGivesNothing() {
        let box: UndoWebsiteAnswerBox = UndoWebsiteAnswerBox()
        let seen: LockedValue<(status: Int, data: Data)?> = LockedValue((status: -1, data: Data()))
        let waited: XCTestExpectation = expectation(description: "the waiting thread was handed nothing")
        let waiter: Thread = Thread {
            seen.value = box.waitForTheAnswer()
            waited.fulfill()
        }
        waiter.start()
        let finisher: Thread = Thread {
            box.finish(status: nil, data: Data("ignored".utf8))
        }
        finisher.start()
        wait(for: [waited], timeout: 5)
        XCTAssertNil(seen.value)
    }

    // MARK: - UndoStandInOutput

    func testAStandInRunFinishedBeforeTheWaitIsHandedOn() {
        let output: UndoStandInOutput = UndoStandInOutput()
        output.finish((text: "PLANTOIR_DEPLOY_REPLACED: 7", status: 0))
        let result: (text: String, status: Int32)? = output.waitForTheEnd()
        XCTAssertEqual(result?.text, "PLANTOIR_DEPLOY_REPLACED: 7")
        XCTAssertEqual(result?.status, 0)
    }

    func testAStandInRunFinishedOnAnotherThreadWakesTheWaitingThread() {
        let output: UndoStandInOutput = UndoStandInOutput()
        let seen: LockedValue<(text: String, status: Int32)?> = LockedValue(nil)
        let waited: XCTestExpectation = expectation(description: "the swap's thread was handed the run's result")
        let waiter: Thread = Thread {
            seen.value = output.waitForTheEnd()
            waited.fulfill()
        }
        waiter.start()
        let finisher: Thread = Thread {
            output.finish((text: "the upload failed", status: 3))
        }
        finisher.start()
        wait(for: [waited], timeout: 5)
        XCTAssertEqual(seen.value?.text, "the upload failed")
        XCTAssertEqual(seen.value?.status, 3)
    }

    func testAStandInRunThatCouldNotStartGivesNothing() {
        let output: UndoStandInOutput = UndoStandInOutput()
        let seen: LockedValue<(text: String, status: Int32)?> = LockedValue((text: "not handed on", status: -1))
        let waited: XCTestExpectation = expectation(description: "the swap's thread was handed nothing")
        let waiter: Thread = Thread {
            seen.value = output.waitForTheEnd()
            waited.fulfill()
        }
        waiter.start()
        let finisher: Thread = Thread {
            output.finish(nil)
        }
        finisher.start()
        wait(for: [waited], timeout: 5)
        XCTAssertNil(seen.value)
    }

    // MARK: - UndoLockRequest

    func testALockRequestGrantedBeforeItsDeadlineGivesTrue() throws {
        let lockFile: URL = try makeTemporaryLockFile()
        let descriptor: Int32 = openTheLockFile(lockFile)
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        let request: UndoLockRequest = UndoLockRequest(descriptor: descriptor)
        let thread: Thread = Thread {
            request.blockUntilGranted()
        }
        thread.start()
        let granted: Bool = request.waitForGrant(until: Date().addingTimeInterval(5))
        XCTAssertTrue(granted)
        // Granted: the descriptor is the caller's to let go.
        flock(descriptor, LOCK_UN)
        close(descriptor)
    }

    func testAnAbandonedLockRequestLetsTheLockGoAndClosesItsFile() throws {
        let lockFile: URL = try makeTemporaryLockFile()
        // Another open file holds the lock, as another process would.
        let holder: Int32 = openTheLockFile(lockFile)
        XCTAssertGreaterThanOrEqual(holder, 0)
        XCTAssertEqual(flock(holder, LOCK_EX | LOCK_NB), 0)

        let abandonedDescriptor: Int32 = openTheLockFile(lockFile)
        let abandoned: UndoLockRequest = UndoLockRequest(descriptor: abandonedDescriptor)
        let abandonedThread: Thread = Thread {
            abandoned.blockUntilGranted()
        }
        abandonedThread.start()
        let grantedInTime: Bool = abandoned.waitForGrant(until: Date().addingTimeInterval(0.3))
        XCTAssertFalse(grantedInTime, "the lock was held elsewhere, so the wait passes its deadline")

        // The holder lets go: the abandoned request is granted late, and must
        // let the lock go at once and close its file.
        flock(holder, LOCK_UN)
        close(holder)

        let thirdDescriptor: Int32 = openTheLockFile(lockFile)
        let third: UndoLockRequest = UndoLockRequest(descriptor: thirdDescriptor)
        let thirdThread: Thread = Thread {
            third.blockUntilGranted()
        }
        thirdThread.start()
        let thirdGranted: Bool = third.waitForGrant(until: Date().addingTimeInterval(2))
        XCTAssertTrue(thirdGranted, "the abandoned request kept the lock after its late grant, so the list would stay locked for ever")
        if thirdGranted {
            flock(thirdDescriptor, LOCK_UN)
            close(thirdDescriptor)
        }
    }

    // MARK: - NotificationTokens

    func testRemovingTheTokensStopsTheirObservers() {
        let name: Notification.Name = Notification.Name("ConditionBoxesTests.private." + UUID().uuidString)
        let count: LockedValue<Int> = LockedValue(0)
        let token: any NSObjectProtocol = NotificationCenter.default.addObserver(
            forName: name, object: nil, queue: nil
        ) { (_: Notification) in
            count.change { (counted: inout Int) -> Void in
                counted += 1
            }
        }
        let tokens: NotificationTokens = NotificationTokens([token])
        NotificationCenter.default.post(name: name, object: nil)
        XCTAssertEqual(count.value, 1)

        tokens.removeAll()
        NotificationCenter.default.post(name: name, object: nil)
        XCTAssertEqual(count.value, 1, "the observer was still registered after removeAll()")

        // A second removal does nothing.
        tokens.removeAll()
        NotificationCenter.default.post(name: name, object: nil)
        XCTAssertEqual(count.value, 1)
    }

    // MARK: - Functions

    /// A lock file of its own in a temporary folder (never a real list's).
    func makeTemporaryLockFile() throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ConditionBoxesTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: folder)
        }
        return folder.appendingPathComponent(".lock")
    }

    func openTheLockFile(_ url: URL) -> Int32 {
        return url.withUnsafeFileSystemRepresentation { (path: UnsafePointer<CChar>?) -> Int32 in
            guard let path else {
                return -1
            }
            return open(path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        }
    }
}

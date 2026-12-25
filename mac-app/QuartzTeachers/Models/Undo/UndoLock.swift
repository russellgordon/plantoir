import Foundation
import Synchronization

/// The list's one exclusive lock: `flock(LOCK_EX)` on `undo/.lock`.
///
/// `flock` belongs to the open file, so the app, an `--mcp-stdio` process, a
/// scheduled run and two `UndoJournal` objects in one process all exclude
/// each other through it, and the kernel lets it go when the holder dies.
/// The contract names the rule, not this mechanism (`undo.rule.oneLock`).
///
/// **How it is waited for.** First a try that does not block; when the lock
/// is held, a BLOCKING `flock` on a thread of its own, which the kernel
/// queues, while the caller waits on a condition for that thread's answer or
/// its deadline, whichever comes first. Nothing spins and nothing sleeps for
/// a guessed time: the caller is woken by the grant itself. A wait that runs
/// out abandons the thread's request, and the thread lets the lock go the
/// moment it is granted.
///
/// *Rejected, measured* (the core review, 2026-11-13): a non-blocking poll
/// with a pause, which starved waiters (8 processes making 200 steps each:
/// 663 of 1,600 gave up), and a pause that grew to a tenth of a second,
/// which was worse.
nonisolated final class UndoLock {

    // MARK: - Stored properties

    private var descriptor: Int32

    /// For tests: called on the waiting thread as a blocking wait for the
    /// lock begins (`UndoMainActorNeverWaitsTests`).
    static let aWaitBeginsSeam: UndoSeam<(@Sendable () -> Void)?> = UndoSeam(nil)

    // MARK: - Computed properties

    /// `aWaitBeginsSeam`'s value, read and written under its lock.
    static var aWaitBegins: (@Sendable () -> Void)? {
        get {
            return aWaitBeginsSeam.value
        }
        set {
            aWaitBeginsSeam.value = newValue
        }
    }

    // MARK: - Initializer

    private init(descriptor: Int32) {
        self.descriptor = descriptor
    }

    // MARK: - Functions

    /// Takes the lock, waiting at most `seconds`. `makingIt` false opens
    /// only a file that is there.
    static func take(at url: URL, waitingAtMost seconds: Double, makingIt: Bool = true) throws -> UndoLock {
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, makingIt ? O_RDWR | O_CREAT | O_CLOEXEC : O_RDWR | O_CLOEXEC, 0o644)
        }
        if descriptor < 0 {
            throw UndoJournalError.couldNotOpenTheLock(errno)
        }
        if UndoLock.tryOnce(descriptor) {
            return UndoLock(descriptor: descriptor)
        }
        let wait: Double = seconds
        if wait <= 0 {
            close(descriptor)
            throw UndoJournalError.lockBusy
        }
        let request: UndoLockRequest = UndoLockRequest(descriptor: descriptor)
        let thread: Thread = Thread {
            request.blockUntilGranted()
        }
        thread.start()
        UndoLock.aWaitBegins?()
        if request.waitForGrant(until: Date().addingTimeInterval(wait)) {
            return UndoLock(descriptor: descriptor)
        }
        throw UndoJournalError.lockBusy
    }

    static func tryOnce(_ descriptor: Int32) -> Bool {
        var result: Int32 = flock(descriptor, LOCK_EX | LOCK_NB)
        while result != 0 && errno == EINTR {
            result = flock(descriptor, LOCK_EX | LOCK_NB)
        }
        return result == 0
    }

    /// Whether the file locked is still the one at `url`: a lock waited for
    /// can be granted on a file its last holder has removed.
    func isStillTheFile(at url: URL) -> Bool {
        var locked: stat = stat()
        if fstat(descriptor, &locked) != 0 {
            return false
        }
        return UndoFoldCache.fileNumber(of: url) == UInt64(locked.st_ino)
    }

    func release() {
        if descriptor < 0 {
            return
        }
        flock(descriptor, LOCK_UN)
        close(descriptor)
        descriptor = -1
    }

    deinit {
        release()
    }
}

/// One blocking request for the lock, answered on a condition.
///
/// Checked `Sendable` (#1094): the caller must block until the request is
/// granted or abandoned, so `condition` does the waiting and signalling,
/// and the request's state sits in `state`, a `Mutex` taken only while
/// `condition` is locked and never held across a wait. The order is always
/// condition, then mutex, so the two cannot deadlock.
nonisolated final class UndoLockRequest: Sendable {

    // MARK: - Stored properties

    /// What the request's thread and the caller's thread hand each other.
    struct State: Sendable {
        var granted: Bool = false
        var abandoned: Bool = false
        /// The blocking request came back, granted or not.
        var finished: Bool = false
    }

    private let descriptor: Int32

    private let condition: NSCondition = NSCondition()

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Initializer

    init(descriptor: Int32) {
        self.descriptor = descriptor
    }

    // MARK: - Functions

    /// On the request's own thread: block in the kernel's queue.
    func blockUntilGranted() {
        var result: Int32 = flock(descriptor, LOCK_EX)
        while result != 0 && errno == EINTR {
            result = flock(descriptor, LOCK_EX)
        }
        condition.lock()
        let callerHasGone: Bool = state.withLock { (request: inout State) -> Bool in
            if request.abandoned {
                return true
            }
            request.granted = result == 0
            request.finished = true
            return false
        }
        if callerHasGone {
            // The caller has gone: let the lock go at once, and the file.
            condition.unlock()
            if result == 0 {
                flock(descriptor, LOCK_UN)
            }
            close(descriptor)
            return
        }
        condition.signal()
        condition.unlock()
    }

    /// On the caller's thread: true when granted by the deadline. False
    /// abandons the request; the request's thread then owns the descriptor.
    func waitForGrant(until deadline: Date) -> Bool {
        condition.lock()
        while !hasFinished() {
            if !condition.wait(until: deadline) {
                break
            }
        }
        let answer: State = state.withLock { (request: inout State) -> State in
            if !request.granted && !request.finished {
                request.abandoned = true
            }
            return request
        }
        if answer.granted {
            condition.unlock()
            return true
        }
        if answer.finished {
            // The kernel refused outright: the descriptor is still ours.
            condition.unlock()
            close(descriptor)
            return false
        }
        condition.unlock()
        return false
    }

    /// Whether the request's thread has answered. Called only while
    /// `condition` is locked.
    private func hasFinished() -> Bool {
        return state.withLock { (request: inout State) -> Bool in
            return request.finished
        }
    }
}

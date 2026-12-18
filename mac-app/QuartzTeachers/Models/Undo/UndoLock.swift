import Foundation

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

    /// Takes the lock, waiting at most `seconds`.
    static func take(at url: URL, waitingAtMost seconds: Double) throws -> UndoLock {
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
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
/// Stays `@unchecked Sendable` (#1094): every stored `var` is read and
/// written only while `condition` is locked, and the caller must block on
/// the condition until the request is granted or abandoned, which a `Mutex`
/// cannot do.
nonisolated final class UndoLockRequest: @unchecked Sendable {

    // MARK: - Stored properties

    private let descriptor: Int32

    private let condition: NSCondition = NSCondition()

    private var granted: Bool = false

    private var abandoned: Bool = false

    /// The blocking request came back, granted or not.
    private var finished: Bool = false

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
        if abandoned {
            // The caller has gone: let the lock go at once, and the file.
            condition.unlock()
            if result == 0 {
                flock(descriptor, LOCK_UN)
            }
            close(descriptor)
            return
        }
        granted = result == 0
        finished = true
        condition.signal()
        condition.unlock()
    }

    /// On the caller's thread: true when granted by the deadline. False
    /// abandons the request; the request's thread then owns the descriptor.
    func waitForGrant(until deadline: Date) -> Bool {
        condition.lock()
        while !finished {
            if !condition.wait(until: deadline) {
                break
            }
        }
        if granted {
            condition.unlock()
            return true
        }
        if finished {
            // The kernel refused outright: the descriptor is still ours.
            condition.unlock()
            close(descriptor)
            return false
        }
        abandoned = true
        condition.unlock()
        return false
    }
}

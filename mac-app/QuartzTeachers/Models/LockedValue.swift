import Foundation
import Synchronization

/// One value that more than one thread may read and change at the same
/// moment, kept behind a lock so the compiler can check it (#1094).
///
/// Most uses are a test seam: a static a test sets on its own thread while
/// the app's background work (the Undo menu's refresh, a recovery pass, a
/// sweep) may read it. Unguarded, a read overlapping a write can take a
/// value already freed: that is how `UndoJournalLocation.folderOverride`
/// crashed the suite twice on 2026-12-17. The value sits in a `Mutex`, so
/// every read and write goes through the lock: the value must be
/// `Sendable`, so a closure kept here is `@Sendable`.
///
/// A read hands back a copy and lets go of the lock before the caller uses
/// it, so a seam's closure may itself read another seam without waiting.
///
/// `value` takes the lock once to read and once to write, so
/// `seam.value += 1` or `seam.value.append(x)` is NOT atomic: two threads
/// doing it at once can lose one change. Any read-then-write goes through
/// `change(_:)`, which holds the lock for the whole of it.

nonisolated final class LockedValue<Value: Sendable>: Sendable {

    // MARK: - Stored properties

    private let storage: Mutex<Value>

    // MARK: - Computed properties

    /// The value as it stands now. Safe to read and write from any thread,
    /// but a read-then-write through it is two locks: use `change(_:)`.
    var value: Value {
        get {
            return storage.withLock { (storedValue: inout Value) -> Value in
                return storedValue
            }
        }
        set {
            storage.withLock { (storedValue: inout Value) -> Void in
                storedValue = newValue
            }
        }
    }

    // MARK: - Initializer

    init(_ initialValue: Value) {
        storage = Mutex(initialValue)
    }

    // MARK: - Functions

    /// Changes the value in place under the lock, so a read-then-write (an
    /// append, a count) cannot interleave with another thread's.
    func change(_ body: (inout Value) -> Void) {
        storage.withLock { (storedValue: inout Value) -> Void in
            body(&storedValue)
        }
    }
}

/// Undo named `LockedValue` first, as `UndoSeam`; the old name stays so its
/// call sites read as they did.
typealias UndoSeam<Value: Sendable> = LockedValue<Value>

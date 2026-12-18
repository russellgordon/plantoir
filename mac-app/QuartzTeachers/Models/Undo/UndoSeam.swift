import Foundation
import Synchronization

/// One value that a test sets and the app's own work reads, possibly on
/// another thread at the same moment (#1094).
///
/// Most of Undo's test seams are a static a test sets on its own thread
/// while the app's background work (the Undo menu's refresh, a recovery
/// pass) may read it. Unguarded, a read overlapping a write can take a value
/// already freed: that is how `UndoJournalLocation.folderOverride` crashed
/// the suite twice on 2026-12-17. A seam keeps its value in a `Mutex`, so
/// every read and write goes through the lock and the compiler can check it:
/// the value must be `Sendable`, so a closure kept here is `@Sendable`.
///
/// A read hands back a copy and lets go of the lock before the caller uses
/// it, so a seam's closure may itself read another seam without waiting.
nonisolated final class UndoSeam<Value: Sendable>: Sendable {

    // MARK: - Stored properties

    private let storage: Mutex<Value>

    // MARK: - Computed properties

    /// The value as it stands now. Safe to read and write from any thread.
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

import Foundation
import Synchronization

/// A thread-safe holding pen for script output.
///
/// Chunks arrive on a background reading queue, often far faster than
/// the interface can absorb them; they wait here until the next flush.
/// What it holds sits in a `Mutex`, so the compiler checks every read and
/// write (#1094).
nonisolated final class OutputBuffer: Sendable {

    // MARK: - Stored properties

    /// What is waiting, and whether a flush is already on its way.
    private struct Held {

        // MARK: - Stored properties

        var text: String = ""
        var chunkCount: Int = 0
        var isFlushScheduled: Bool = false
    }

    private let held: Mutex<Held> = Mutex(Held())

    // MARK: - Functions

    /// Stores a chunk. Returns true when the caller should schedule a
    /// flush (i.e. no flush is already pending).
    nonisolated func add(_ chunk: String) -> Bool {
        return held.withLock { (state: inout Held) -> Bool in
            state.text += chunk
            state.chunkCount += 1
            if state.isFlushScheduled {
                return false
            }
            state.isFlushScheduled = true
            return true
        }
    }

    /// Takes everything buffered so far.
    nonisolated func take() -> (text: String, chunkCount: Int) {
        return held.withLock { (state: inout Held) -> (text: String, chunkCount: Int) in
            let result: (text: String, chunkCount: Int) = (text: state.text, chunkCount: state.chunkCount)
            state.text = ""
            state.chunkCount = 0
            state.isFlushScheduled = false
            return result
        }
    }
}

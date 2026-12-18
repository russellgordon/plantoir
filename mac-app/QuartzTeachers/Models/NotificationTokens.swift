import Foundation
import Synchronization

/// The tokens of block observers on `NotificationCenter.default`, kept so
/// they can be removed later from any thread (#1094).
///
/// A stream's builder registers its observers at once, then hands the
/// tokens here; the stream's `onTermination`, which may run on any thread,
/// calls `removeAll()`. The tokens are not `Sendable`, so they sit in a
/// `Mutex` and are touched only under it: the compiler checks this, where a
/// comment used to promise it.
nonisolated final class NotificationTokens: Sendable {

    // MARK: - Stored properties

    private let tokens: Mutex<[any NSObjectProtocol]>

    // MARK: - Initializer

    init(_ tokens: sending [any NSObjectProtocol]) {
        self.tokens = Mutex(tokens)
    }

    // MARK: - Functions

    /// Removes every observer from the notification centre, once. A second
    /// call finds none left and does nothing.
    func removeAll() {
        tokens.withLock { (registered: inout [any NSObjectProtocol]) -> Void in
            for token in registered {
                NotificationCenter.default.removeObserver(token)
            }
            registered = []
        }
    }
}

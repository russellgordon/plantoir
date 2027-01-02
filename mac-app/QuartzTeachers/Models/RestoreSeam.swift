import Foundation

/// Tests only: told, where the work is done, of each long piece of a
/// restore, so that a test can see that none of them is done on the thread
/// the window needs (#1257). Nil everywhere else.
nonisolated enum RestoreSeam {

    // MARK: - Types

    enum Work: Hashable, Sendable {
        /// The course and its materials, against the free space.
        case counting
        case unpacking
        /// The materials, against the folder that is there.
        case comparing
    }

    // MARK: - Stored properties

    static let whenItBegins: LockedValue<(@Sendable (Work) -> Void)?> = LockedValue(nil)

    // MARK: - Functions

    static func begins(_ work: Work) {
        whenItBegins.value?(work)
    }
}

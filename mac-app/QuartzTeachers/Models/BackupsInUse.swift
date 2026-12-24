import Foundation

/// The backups being put back, or opened for reference, right now in this
/// app (#1063): the limit on what backups use never removes one.
///
/// Taken on the main actor before anything reads the zip, and let go of when
/// the reading is over, so `BackupSpaceKeeper`, which asks and removes in one
/// turn of the main actor, always sees it.
enum BackupsInUse {

    // MARK: - Stored properties

    /// How many readers each backup has, by comparable path.
    private static var readers: [String: Int] = [:]

    // MARK: - Computed properties

    static var paths: Set<String> {
        return Set(readers.keys)
    }

    // MARK: - Functions

    static func begin(_ zipURL: URL) {
        readers[BackupSpace.comparablePath(zipURL), default: 0] += 1
    }

    static func end(_ zipURL: URL) {
        let path: String = BackupSpace.comparablePath(zipURL)
        let left: Int = readers[path, default: 1] - 1
        readers[path] = left > 0 ? left : nil
    }
}

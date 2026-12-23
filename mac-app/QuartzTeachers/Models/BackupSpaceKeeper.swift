import Foundation

/// What the one alert about the space backups use says (#1063).
nonisolated struct BackupSpaceNotice: Equatable, Sendable {

    // MARK: - Stored properties

    let inUse: Int64

    let limit: BackupSpaceLimit
}

/// Keeps one working folder's backups under the limit (#1063), after a
/// backup is saved: measures off the main actor, moves Plantoir's own
/// oldest ones to the Trash, sweeps the shared pictures once, writes one
/// trail line, and tells the teacher once when they are close to the limit.
///
/// Nothing in the product awaits it, as nothing awaits a sweep. Who holds a
/// backup is asked AFTER the measuring, on the main actor, in the same turn
/// as the removals, so a conversation or an Undo step that took hold of one
/// meanwhile keeps it.
enum BackupSpaceKeeper {

    // MARK: - Types

    /// What one pass did.
    struct Outcome: Equatable {

        // MARK: - Stored properties

        var moved: [URL] = []

        var couldNotMove: Int = 0

        /// The drive has no Trash, so nothing was moved.
        var hasNoTrash: Bool = false

        /// What the backups use once the pass is over.
        var inUse: Int64 = 0
    }

    // MARK: - Stored properties

    #if DEBUG
    /// The pass started last, so a test can await it.
    static var lastStarted: Task<Outcome, Never>?
    #endif

    // MARK: - Functions

    /// Starts one pass after `backupURL` was saved, and returns at once. A
    /// Back Up the teacher pressed removes nothing.
    @discardableResult
    static func start(
        after backupURL: URL,
        for occasion: BackupOccasion,
        coursesDirectoryURL: URL,
        settings: AppSettings = AppSettings.shared
    ) -> Task<Outcome, Never> {
        let removes: Bool = occasion.isPlantoirsOwn
        let pass: Task<Outcome, Never> = Task {
            return await keepUnderTheLimit(
                after: backupURL, removes: removes, coursesDirectoryURL: coursesDirectoryURL, settings: settings
            )
        }
        #if DEBUG
        lastStarted = pass
        #endif
        return pass
    }

    static func keepUnderTheLimit(
        after backupURL: URL,
        removes: Bool,
        coursesDirectoryURL: URL,
        settings: AppSettings
    ) async -> Outcome {
        let entries: [BackupSpace.Entry] = await BackupSpace.measured(inCoursesDirectory: coursesDirectoryURL)
        let limit: BackupSpaceLimit = settings.backupSpaceLimit
        var outcome: Outcome = Outcome()
        var staying: [BackupSpace.Entry] = entries
        if removes {
            var held: Set<String> = heldPaths(inCoursesDirectory: coursesDirectoryURL)
            held.insert(BackupSpace.comparablePath(backupURL))
            let decision: BackupSpace.Decision = BackupSpace.decide(entries, limit: limit, heldPaths: held)
            staying = moveToTheTrash(decision.toRemove, of: entries, outcome: &outcome)
        }
        outcome.inUse = BackupSpace.inUse(staying)
        if !outcome.moved.isEmpty {
            SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
        }
        if let line = trailLine(for: outcome) {
            ActivityTrail.note(.backupsMovedForSpace, line)
        }
        bringWindowsUpToDate(
            coursesDirectoryURL: coursesDirectoryURL, outcome: outcome, limit: limit, settings: settings
        )
        return outcome
    }

    /// Moves `leaving` to the Trash and answers what is still there. A drive
    /// with no Trash says so at the first, and nothing more is tried.
    private static func moveToTheTrash(
        _ leaving: [BackupSpace.Entry],
        of entries: [BackupSpace.Entry],
        outcome: inout Outcome
    ) -> [BackupSpace.Entry] {
        var gonePaths: Set<String> = []
        for entry in leaving {
            do {
                _ = try UndoTrashLocation.forThisProcess.moveToTrash(entry.fileURL)
                outcome.moved.append(entry.fileURL)
                gonePaths.insert(entry.fileURL.path)
            } catch {
                if WorkspaceModel.isNoTrashOnThatDrive(error) {
                    outcome.hasNoTrash = true
                    break
                }
                if FileManager.default.fileExists(atPath: entry.fileURL.path) {
                    outcome.couldNotMove += 1
                } else {
                    gonePaths.insert(entry.fileURL.path)
                }
            }
        }
        var staying: [BackupSpace.Entry] = []
        for entry in entries where !gonePaths.contains(entry.fileURL.path) {
            staying.append(entry)
        }
        return staying
    }

    /// Every backup something still needs, as comparable paths: named by a
    /// step on the folder's Undo list, or restorable from an open
    /// conversation in this app or in another program.
    static func heldPaths(inCoursesDirectory coursesDirectoryURL: URL) -> Set<String> {
        let root: URL = coursesDirectoryURL.deletingLastPathComponent()
        var held: Set<String> = WorkspaceModel.heldBackupPaths()
        held.formUnion(WorkspaceModel.backupPathsHeldByOtherSessions(inWorkingFolder: root))
        if let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: root) {
            for path in UndoHeldByZip.zipsNamedOnTheList(list, root: root) {
                held.insert(FolderIdentity.canonicalPath(path))
            }
        }
        return held
    }

    /// The line on the trail, or nil when nothing had to go. Never a size.
    static func trailLine(for outcome: Outcome) -> String? {
        var parts: [String] = []
        if !outcome.moved.isEmpty {
            var names: [String] = []
            for url in outcome.moved {
                names.append(url.lastPathComponent)
            }
            let backups: String = names.count == 1 ? "1 backup" : "\(names.count) backups"
            parts.append("moved \(backups) Plantoir made to the Trash to stay under the limit: "
                + names.joined(separator: ", "))
        }
        if outcome.hasNoTrash {
            parts.append("moved no backups to the Trash: this drive has no Trash")
        }
        if outcome.couldNotMove > 0 {
            let backups: String = outcome.couldNotMove == 1 ? "1 backup" : "\(outcome.couldNotMove) backups"
            parts.append("could not move \(backups) to the Trash")
        }
        if parts.isEmpty {
            return nil
        }
        return parts.joined(separator: "; ")
    }

    /// Whether `inUse` is close to `limit`: at 80% of it, or past.
    static func isClose(_ inUse: Int64, to limit: BackupSpaceLimit) -> Bool {
        guard let limitBytes = limit.bytes else {
            return false
        }
        return inUse * 100 >= limitBytes * 80
    }

    /// Every window on the folder lists what is there now, and the first of
    /// them carries the one alert when it is due.
    private static func bringWindowsUpToDate(
        coursesDirectoryURL: URL,
        outcome: Outcome,
        limit: BackupSpaceLimit,
        settings: AppSettings
    ) {
        let folder: String = BackupSpace.comparablePath(coursesDirectoryURL)
        var isDue: Bool = !settings.hasBeenToldAboutBackupSpace && isClose(outcome.inUse, to: limit)
        for model in WorkspaceModel.windowModels {
            guard let theirs = model.coursesDirectoryURL, BackupSpace.comparablePath(theirs) == folder else {
                continue
            }
            if !outcome.moved.isEmpty {
                model.backupItems = WorkspaceModel.findBackupItems(in: theirs)
                model.letGoOfBackupsThatAreGone()
            }
            if isDue {
                model.backupSpaceNotice = BackupSpaceNotice(inUse: outcome.inUse, limit: limit)
                isDue = false
            }
        }
    }
}

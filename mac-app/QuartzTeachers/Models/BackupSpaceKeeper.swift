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
/// Nothing in the product awaits it, as nothing awaits a sweep. The passes of
/// one working folder run one after another. Who holds a backup is asked
/// AFTER the measuring, on the main actor, in the same turn as the removals,
/// so a conversation, a restore or an Undo step that took hold of one
/// meanwhile keeps it.
///
/// Only the app runs it: the process an outside assistant talks to cannot
/// see what the app's windows hold, so it removes nothing.
enum BackupSpaceKeeper {

    // MARK: - Types

    /// What one pass did.
    struct Outcome: Equatable {

        // MARK: - Stored properties

        var moved: [URL] = []

        var couldNotMove: Int = 0

        /// The drive has no Trash, so nothing was moved.
        var hasNoTrash: Bool = false

        /// Something had to go, but who still needs a backup could not be
        /// told, so nothing was moved.
        var couldNotTell: Bool = false

        /// What the backups use once the pass is over.
        var inUse: Int64 = 0
    }

    // MARK: - Stored properties

    /// The pass started last for each working folder: the next one waits
    /// for it.
    private static var newestPasses: [String: Task<Outcome, Never>] = [:]

    /// The backups whose own pass has not finished, as comparable paths,
    /// with how many passes each waits for. Every pass keeps them.
    private static var waitingForTheirPass: [String: Int] = [:]

    #if DEBUG
    /// Run once a pass has measured, before it asks who holds a backup, so
    /// a test can take hold of one there. Nil in the app.
    static var onceMeasuredForTests: (() -> Void)?

    /// How many passes are between their measuring and their end, so a test
    /// can see they never overlap.
    static var passesUnderWay: Int = 0
    #endif

    // MARK: - Functions

    /// Starts one pass after `backupURL` was saved, and returns at once. A
    /// Back Up the teacher pressed removes nothing, and neither does a backup
    /// saved before the teacher answered the one alert (ruling 181).
    @discardableResult
    static func start(
        after backupURL: URL,
        for occasion: BackupOccasion,
        coursesDirectoryURL: URL,
        settings: AppSettings = AppSettings.shared
    ) -> Task<Outcome, Never> {
        if AssistMCPServer.isServing {
            return Task {
                return Outcome()
            }
        }
        let removes: Bool = occasion.isPlantoirsOwn && settings.storedToldAboutBackupSpace
        let folder: String = BackupSpace.comparablePath(coursesDirectoryURL)
        let backupPath: String = BackupSpace.comparablePath(backupURL)
        let passBefore: Task<Outcome, Never>? = newestPasses[folder]
        waitingForTheirPass[backupPath, default: 0] += 1
        let pass: Task<Outcome, Never> = Task {
            if let passBefore {
                _ = await passBefore.value
            }
            let outcome: Outcome = await keepUnderTheLimit(
                removes: removes, coursesDirectoryURL: coursesDirectoryURL, settings: settings
            )
            finishWaiting(for: backupPath)
            return outcome
        }
        newestPasses[folder] = pass
        return pass
    }

    private static func finishWaiting(for backupPath: String) {
        let left: Int = waitingForTheirPass[backupPath, default: 1] - 1
        waitingForTheirPass[backupPath] = left > 0 ? left : nil
    }

    private static func keepUnderTheLimit(
        removes: Bool,
        coursesDirectoryURL: URL,
        settings: AppSettings
    ) async -> Outcome {
        #if DEBUG
        passesUnderWay += 1
        defer {
            passesUnderWay -= 1
        }
        #endif
        // The fives of every course first (#1145), alert answered or not:
        // copies an outside assistant made are cleared by nothing else.
        let prunedByTheFives: Int = await CourseArchiver.pruneEveryCourse(coursesDirectoryURL: coursesDirectoryURL)
        let measured: [BackupSpace.Entry] = await BackupSpace.measured(inCoursesDirectory: coursesDirectoryURL)
        #if DEBUG
        onceMeasuredForTests?()
        #endif
        // From here to the end there is no `await`: one turn.
        let limit: BackupSpaceLimit = settings.storedBackupSpaceLimitNow
        var outcome: Outcome = Outcome()
        var staying: [BackupSpace.Entry] = stillThere(measured)
        if removes {
            if let held = heldPaths(of: staying, inCoursesDirectory: coursesDirectoryURL) {
                let decision: BackupSpace.Decision = BackupSpace.decide(staying, limit: limit, heldPaths: held)
                staying = moveToTheTrash(
                    decision.toRemove, of: staying, coursesDirectoryURL: coursesDirectoryURL, outcome: &outcome
                )
            } else {
                let ifNothingWereHeld: BackupSpace.Decision = BackupSpace.decide(staying, limit: limit, heldPaths: [])
                outcome.couldNotTell = !ifNothingWereHeld.toRemove.isEmpty
            }
        }
        outcome.inUse = BackupSpace.inUse(staying)
        if !outcome.moved.isEmpty || prunedByTheFives > 0 {
            SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
        }
        if let line = trailLine(for: outcome) {
            ActivityTrail.note(.backupsMovedForSpace, line)
        }
        let isDue: Bool = !settings.storedToldAboutBackupSpace && BackupSpace.isAlertDue(staying, limit: limit)
        bringWindowsUpToDate(
            coursesDirectoryURL: coursesDirectoryURL, outcome: outcome, limit: limit, alertIsDue: isDue
        )
        return outcome
    }

    /// The backups whose file is still there: one deleted while the pass
    /// measured is not counted.
    private static func stillThere(_ measured: [BackupSpace.Entry]) -> [BackupSpace.Entry] {
        var found: [BackupSpace.Entry] = []
        for entry in measured where FileManager.default.fileExists(atPath: entry.fileURL.path) {
            found.append(entry)
        }
        return found
    }

    /// Moves `leaving` to the Trash and answers what is still there. A drive
    /// with no Trash says so at the first, and nothing more is tried.
    ///
    /// The pictures of a small backup are held first, as Delete Backup holds
    /// them (`SharedMediaStore.keepForUndo`, 61 days), so one put back from
    /// the Trash is whole. No hold, no move.
    private static func moveToTheTrash(
        _ leaving: [BackupSpace.Entry],
        of entries: [BackupSpace.Entry],
        coursesDirectoryURL: URL,
        outcome: inout Outcome
    ) -> [BackupSpace.Entry] {
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
        var gonePaths: Set<String> = []
        for entry in leaving {
            let holdID: String = "space-" + UUID().uuidString
            if !entry.pictures.isEmpty {
                do {
                    try store.keepForUndo(stepID: holdID, checksums: Set(entry.pictures.keys), writtenAt: Date())
                } catch {
                    outcome.couldNotMove += 1
                    continue
                }
            }
            do {
                _ = try UndoTrashLocation.forThisProcess.moveToTrash(entry.fileURL)
                outcome.moved.append(entry.fileURL)
                gonePaths.insert(entry.fileURL.path)
            } catch {
                if !entry.pictures.isEmpty {
                    store.releaseForUndo(stepID: holdID)
                }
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

    /// Every backup something still needs, those of `backups` included, as
    /// comparable paths (`backups.spaceLimit.neverRemoved`), or nil when that
    /// cannot be told: then nothing is removed. The one question for every
    /// removal Plantoir makes by itself: this limit, and the five newest
    /// (`CourseArchiver.pruneBackups`, #1145), and a backup a newer one
    /// replaces, which waits for no pass (`countingThoseWaitingForTheirPass`).
    static func heldPaths(
        of backups: [any StampedBackup], inCoursesDirectory coursesDirectoryURL: URL,
        countingThoseWaitingForTheirPass: Bool = true
    ) -> Set<String>? {
        let root: URL = coursesDirectoryURL.deletingLastPathComponent()
        guard let onTheUndoList = UndoHeldByZip.zipsTheListMayNeed(root: root),
              let others = WorkLeaseFiles.whatOtherProgramsMayNeed(coursesDirectory: coursesDirectoryURL) else {
            return nil
        }
        var held: Set<String> = WorkspaceModel.heldBackupPaths()
        held.formUnion(BackupsInUse.paths)
        if countingThoseWaitingForTheirPass {
            for (path, _) in waitingForTheirPass {
                held.insert(path)
            }
        }
        for model in WorkspaceModel.windowModels {
            if let asked = model.backupRestoreRequest {
                held.insert(BackupSpace.comparablePath(asked.fileURL))
            }
        }
        for path in onTheUndoList.union(others.backupPaths) {
            held.insert(FolderIdentity.canonicalPath(path))
        }
        // The courses being copied or put back, here or in another program.
        var busyCourses: Set<String> = others.courses
        for copy in CourseActivity.activeCopies where FolderIdentity.isSameFolder(copy.folderPath, root.path) {
            busyCourses.insert(copy.courseCode.lowercased())
        }
        for restore in CourseActivity.activeRestores where FolderIdentity.isSameFolder(restore.folderPath, root.path) {
            busyCourses.insert(restore.courseCode.lowercased())
        }
        for backup in backups {
            let course: String = backup.fileURL.deletingLastPathComponent().lastPathComponent.lowercased()
            var isHeld: Bool = busyCourses.contains(course)
            if backup.isTheAssistants, let sessionBegan = others.earliestSession, backup.backedUpAt >= sessionBegan {
                isHeld = true
            }
            if isHeld {
                held.insert(BackupSpace.comparablePath(backup.fileURL))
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
        if outcome.couldNotTell {
            parts.append("moved no backups to the Trash: Plantoir could not tell which backups are still needed")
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

    /// Every window on the folder lists what is there now, and the first of
    /// them carries the one alert when it is due.
    private static func bringWindowsUpToDate(
        coursesDirectoryURL: URL,
        outcome: Outcome,
        limit: BackupSpaceLimit,
        alertIsDue: Bool
    ) {
        if !outcome.moved.isEmpty {
            WorkspaceModel.readTheBackupsAgain(inCoursesDirectory: coursesDirectoryURL)
        }
        let folder: String = BackupSpace.comparablePath(coursesDirectoryURL)
        var isStillDue: Bool = alertIsDue
        for model in WorkspaceModel.windowModels {
            guard let theirs = model.coursesDirectoryURL, BackupSpace.comparablePath(theirs) == folder else {
                continue
            }
            if isStillDue {
                model.backupSpaceNotice = BackupSpaceNotice(inUse: outcome.inUse, limit: limit)
                isStillDue = false
            }
        }
    }
}

import Foundation

/// A working folder that cannot be opened now, found when a command asked
/// (#1068, ruling 225.5): `contracts/shared-rules.json` →
/// `aCommandWhileTheFolderIsAway`. The greying is the other half
/// (`WorkspaceModel.folderIsAway`); this is for a command chosen before the
/// drive was seen to have gone, or when the folder was moved.
nonisolated struct FolderThatIsAway: Equatable, Sendable {

    // MARK: - Types

    /// The raw values are the contract's keys, and `RememberedFolder.Reason`'s.
    enum Reason: String, CaseIterable, Sendable {
        case driveNotConnected
        case gone
    }

    // MARK: - Stored properties

    let reason: Reason
    let path: String

    // MARK: - Computed properties

    var folderName: String {
        return URL(fileURLWithPath: path).lastPathComponent
    }

    // MARK: - Functions

    /// Asks the disk about the folder at `path`, or nil when it is there. By
    /// its path and never its bookmark: a window works at the path, so a
    /// folder found somewhere else is still away.
    static func look(atPath path: String) -> FolderThatIsAway? {
        guard let reason = whyAway(
            driveIsMissing: RememberedFolder.volumeIsMissing(for: path),
            presence: RememberedFolder.presence(atPath: path)
        ) else {
            return nil
        }
        return FolderThatIsAway(reason: reason, path: path)
    }

    /// The pure half. A folder that is there and may not be read is not away.
    static func whyAway(driveIsMissing: Bool, presence: RememberedFolder.Presence) -> Reason? {
        switch presence {
        case .folder, .denied:
            return nil
        case .missing:
            if driveIsMissing {
                return .driveNotConnected
            }
            return .gone
        }
    }
}

/// What a command says while the folder is away. The title is Open Recent's;
/// `CommandWhileTheFolderIsAwayTests` pins the words against the contract.
nonisolated enum FolderAwayWording {

    // MARK: - Stored properties

    static let cancelButton: String = "Cancel"
    static let tryAgainButton: String = "Try Again"
    static let okButton: String = "OK"

    // MARK: - Functions

    static func title(folderName: String) -> String {
        return OpenRecentWording.title(folderName: folderName)
    }

    /// What is wrong, then what to do.
    static func paragraphs(for reason: FolderThatIsAway.Reason) -> [String] {
        switch reason {
        case .driveNotConnected:
            return ["It is on a drive that isn’t connected.", "Connect the drive, then choose Try Again."]
        case .gone:
            return ["It can’t be found.", "If you moved it, choose File ▸ Open Working Folder…, then choose it again."]
        }
    }
}

/// The one door every command that needs the working folder goes through
/// before its own work (#1068, ruling 225.5).
extension WorkspaceModel {

    // MARK: - Functions

    /// Runs `command` when the working folder is there. Otherwise nothing of
    /// it is done: the window says why, and Try Again goes on with it.
    ///
    /// Asked of the disk at the press, on this thread, as the command's own
    /// first reading of the folder would be. `folderIsAway` is only the last
    /// look, and never knows of a folder that was moved.
    func whenTheFolderIsThere(_ command: @escaping @MainActor () -> Void) {
        if stopsBecauseTheFolderIsAway(goingOnWith: command) {
            return
        }
        command()
    }

    /// Whether the folder is away now, having said so. Asked again by a
    /// command whose reading of the folder found nothing, before it says so.
    func stopsBecauseTheFolderIsAway(goingOnWith command: @escaping @MainActor () -> Void) -> Bool {
        guard let folderPath = workspaceURL?.path, let away = lookForTheFolder(folderPath) else {
            return false
        }
        say(away, goingOnWith: command)
        return true
    }

    /// Says that the folder is away, in this window's alert.
    func say(_ away: FolderThatIsAway, goingOnWith command: @escaping @MainActor () -> Void) {
        say(StoppedChange.theFolderIsAway(away), goingOnWith: command)
    }

    /// Says what stopped a command, in the same alert of the window: the
    /// working folder, or a course's materials (#1257).
    func say(_ stopped: StoppedChange, goingOnWith command: @escaping @MainActor () -> Void) {
        commandWaitingForTheFolder = command
        goesOnWhenTheMessageHasClosed = false
        commandStoppedByTheFolder = stopped
    }

    /// Cancel, or OK.
    func leaveTheCommandTheFolderStopped() {
        commandStoppedByTheFolder = nil
        commandWaitingForTheFolder = nil
        goesOnWhenTheMessageHasClosed = false
    }

    /// Try Again. A command may open a sheet, and most refuse while one is
    /// on the window, so it goes on once the message has left the window.
    func tryTheStoppedCommandAgain() {
        commandStoppedByTheFolder = nil
        goesOnWhenTheMessageHasClosed = true
        goOnWithTheStoppedCommand()
    }

    /// Goes on with the command Try Again was chosen for, once nothing is on
    /// the window and the folder's drive is known to be back. Called at each
    /// of those events, and does nothing when no command waits.
    func goOnWithTheStoppedCommand() {
        if !goesOnWhenTheMessageHasClosed || sheetIsUp {
            return
        }
        guard let command = commandWaitingForTheFolder else {
            goesOnWhenTheMessageHasClosed = false
            return
        }
        if stopsBecauseTheFolderIsAway(goingOnWith: command) {
            return
        }
        if folderIsAway {
            // The folder is there, and the last look, which greys every
            // command, is older. The next one comes here again.
            lookAtTheFoldersDrive()
            return
        }
        commandWaitingForTheFolder = nil
        goesOnWhenTheMessageHasClosed = false
        command()
    }
}

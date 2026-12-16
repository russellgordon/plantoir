import Foundation

/// A working folder's own identifier: `courses/.internal/folder-id`, one
/// UUID, made the first time either app or an outside-assistant process
/// records a step in the folder (plan 4.1).
///
/// Needed because the folder's other name is a hash of its PATH
/// (`BuildOutputLocation.folderIdentifier`), and a step has to know its
/// folder again after the folder moves, or tell it apart from a different
/// folder now at the same path. Inside the folder, so it travels with it,
/// including to the other computer on a synced folder (where that computer's
/// own list then sees this one's changes as hand edits, and the content
/// checks refuse over them).
///
/// Made exclusively (`UndoIdentifierFile.readOrCreate`): two processes
/// making it at once agree on one, on a volume with hard links or without
/// (exFAT, FAT, SMB). A file there that holds no identifier is set aside
/// and a new one made, so a damaged file never blocks the folder for good;
/// steps recorded under the old identifier then cannot reach the folder,
/// and Undo waits for them as for an unplugged drive (ruling 10). Not a
/// step, and never undone.
nonisolated enum FolderIdentityFile {

    // MARK: - Functions

    static func fileURL(forWorkingFolder root: URL) -> URL {
        return root
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(".internal", isDirectory: true)
            .appendingPathComponent("folder-id")
    }

    /// The folder's identifier, made now if it has none.
    static func identifier(forWorkingFolder root: URL) throws -> String {
        return try UndoIdentifierFile.readOrCreate(at: fileURL(forWorkingFolder: root))
    }

    /// The folder's identifier, or nil when it has none yet. Never makes one.
    static func existingIdentifier(forWorkingFolder root: URL) -> String? {
        return UndoIdentifierFile.read(at: fileURL(forWorkingFolder: root))
    }
}

/// Whether a step's working folder can be reached, and where it is.
///
/// Two places, in order (#899 u7-18, `shared-rules.json` → `undo.reachCases`):
/// first the path the step was made at, accepted only when the folder there
/// carries the step's identifier; then File ▸ Open Recent, each entry where
/// it leads now (its bookmark first and its path second, as Open Recent
/// opens it; never into a Trash or onto a drive that is not connected),
/// accepted only when exactly ONE of those folders carries the identifier.
/// A working folder duplicated in the Finder copies its `folder-id`, so two
/// recents can carry one identifier: that is not reached either, since
/// Plantoir cannot tell which the teacher means (the #899 sweep's F7). A
/// folder that cannot be reached is nil, and Undo waits for it, greyed
/// (ruling 10).
nonisolated enum UndoReach {

    // MARK: - Functions

    /// Where every caller looks: the step's own path, then the folders
    /// File ▸ Open Recent shows now. Safe off the main actor.
    @Sendable static func root(for folder: UndoWorkingFolder) -> URL? {
        let recents: [RememberedFolder] = RecentWorkingFolders.listForUndo.withLock { list in
            return list
        }
        return root(for: folder, recents: recents)
    }

    /// The step's own path, then `recents`, newest first.
    static func root(for folder: UndoWorkingFolder, recents: [RememberedFolder]) -> URL? {
        let wanted: String = folder.id.lowercased()
        let original: URL = URL(fileURLWithPath: folder.pathAtTheTime, isDirectory: true)
        if carries(original, identifier: wanted) {
            return original
        }
        var matchingPaths: [String] = []
        for entry in recents {
            let facts: RememberedFolder.Facts = RememberedFolder.observe(entry)
            if facts.isInsideTrash || facts.volumeIsMissing || !facts.existsAsDirectory {
                continue
            }
            let place: URL = URL(fileURLWithPath: facts.resolvedPath, isDirectory: true)
            if !carries(place, identifier: wanted) {
                continue
            }
            var alreadyCounted: Bool = false
            for path in matchingPaths where FolderIdentity.isSameFolder(path, facts.resolvedPath) {
                alreadyCounted = true
            }
            if !alreadyCounted {
                matchingPaths.append(facts.resolvedPath)
            }
        }
        if matchingPaths.count != 1 {
            return nil
        }
        return URL(fileURLWithPath: matchingPaths[0], isDirectory: true)
    }

    /// True when the folder at `root` carries `identifier`. Never makes one.
    static func carries(_ root: URL, identifier: String) -> Bool {
        guard let found = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) else {
            return false
        }
        return found == identifier
    }
}

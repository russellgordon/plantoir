import Foundation

/// How much space one working folder's backups may use (#1063): an app-level
/// choice, `backups.spaceLimit.choices` in the contract.
nonisolated enum BackupSpaceLimit: String, CaseIterable, Identifiable, Sendable {

    case megabytes500 = "500MB"
    case gigabytes1 = "1GB"
    case gigabytes2 = "2GB"
    case gigabytes5 = "5GB"
    case none = "noLimit"

    // MARK: - Computed properties

    var id: String {
        return rawValue
    }

    /// The limit in bytes, counted as the Finder counts, or nil for none.
    var bytes: Int64? {
        switch self {
        case .megabytes500:
            return 500_000_000
        case .gigabytes1:
            return 1_000_000_000
        case .gigabytes2:
            return 2_000_000_000
        case .gigabytes5:
            return 5_000_000_000
        case .none:
            return nil
        }
    }

    /// Its line in the pop-up menu.
    var title: String {
        switch self {
        case .megabytes500:
            return "500 MB"
        case .gigabytes1:
            return "1 GB"
        case .gigabytes2:
            return "2 GB"
        case .gigabytes5:
            return "5 GB"
        case .none:
            return "No Limit"
        }
    }

    // MARK: - Functions

    /// The stored choice; 1 GB for none, or for one that cannot be read.
    static func reading(stored: String?) -> BackupSpaceLimit {
        return BackupSpaceLimit(rawValue: stored ?? "") ?? .gigabytes1
    }
}

/// What one working folder's backups use on the disk, and which of them the
/// limit removes (#1063). Pure but for `entries(inCoursesDirectory:)`, which
/// only reads. The contract's `backups.spaceLimit` is the rule.
nonisolated enum BackupSpace {

    // MARK: - Types

    /// One backup, as the rule sees it.
    struct Entry: Equatable, Sendable {

        // MARK: - Stored properties

        let fileURL: URL

        let backedUpAt: Date

        /// Whether Backups says "You made this one": never removed.
        let isTheTeachers: Bool

        /// The zip's own bytes.
        let bytes: Int64

        /// The shared pictures it lists, by checksum, with their sizes.
        let pictures: [String: Int64]
    }

    /// What the limit asks for.
    struct Decision: Equatable, Sendable {

        // MARK: - Stored properties

        /// Oldest first; empty when nothing is to go.
        let toRemove: [Entry]

        /// Whether the rest fit the limit once `toRemove` is gone.
        let fits: Bool
    }

    // MARK: - Functions

    /// What `entries` use together: each zip, and each picture once.
    static func inUse(_ entries: [Entry]) -> Int64 {
        var total: Int64 = 0
        var countedPictures: Set<String> = []
        for entry in entries {
            total += entry.bytes
            for (checksum, size) in entry.pictures where !countedPictures.contains(checksum) {
                countedPictures.insert(checksum)
                total += size
            }
        }
        return total
    }

    /// What the teacher's own backups use together.
    static func inUseByTheTeachersOwn(_ entries: [Entry]) -> Int64 {
        var own: [Entry] = []
        for entry in entries where entry.isTheTeachers {
            own.append(entry)
        }
        return inUse(own)
    }

    /// Which backups go. `heldPaths` holds comparable paths
    /// (`comparablePath`) of those that must stay: named on the Undo list,
    /// restorable from an open conversation, or just made.
    static func decide(_ entries: [Entry], limit: BackupSpaceLimit, heldPaths: Set<String>) -> Decision {
        guard let limitBytes = limit.bytes else {
            return Decision(toRemove: [], fits: true)
        }
        var staying: [Entry] = []
        var removable: [Entry] = []
        for entry in entries {
            let isHeld: Bool = heldPaths.contains(comparablePath(entry.fileURL))
            if entry.isTheTeachers || isHeld || !ArchiveStamp.couldHaveBeenStamped(entry.backedUpAt) {
                staying.append(entry)
            } else {
                removable.append(entry)
            }
        }
        if inUse(entries) <= limitBytes {
            return Decision(toRemove: [], fits: true)
        }
        // They cannot be made to fit: Plantoir's own stay too (R43-92).
        if inUse(staying) > limitBytes {
            return Decision(toRemove: [], fits: false)
        }
        removable.sort { (first: Entry, second: Entry) -> Bool in
            if first.backedUpAt == second.backedUpAt {
                return first.fileURL.lastPathComponent < second.fileURL.lastPathComponent
            }
            return first.backedUpAt < second.backedUpAt
        }
        var toRemove: [Entry] = []
        while !removable.isEmpty && inUse(staying + removable) > limitBytes {
            toRemove.append(removable.removeFirst())
        }
        return Decision(toRemove: toRemove, fits: true)
    }

    /// One spelling of a backup's path, for comparing.
    static func comparablePath(_ url: URL) -> String {
        return FolderIdentity.canonicalPath(url.standardizedFileURL.path)
    }

    /// Every backup of the working folder, with what each uses. A picture
    /// list that cannot be read counts its zip alone.
    static func entries(inCoursesDirectory coursesDirectoryURL: URL) -> [Entry] {
        let backupsURL: URL = coursesDirectoryURL.appendingPathComponent("_backups", isDirectory: true)
        var found: [Entry] = []
        for courseFolderURL in contents(of: backupsURL) {
            let courseCode: String = courseFolderURL.lastPathComponent
            for fileURL in contents(of: courseFolderURL) {
                guard let backup = BackupItem.from(fileURL: fileURL, courseCode: courseCode) else {
                    continue
                }
                found.append(entry(for: backup))
            }
        }
        return found
    }

    /// `entries(inCoursesDirectory:)`, always off the main actor: it opens
    /// every small backup to read its picture list.
    @concurrent
    static func measured(inCoursesDirectory coursesDirectoryURL: URL) async -> [Entry] {
        return entries(inCoursesDirectory: coursesDirectoryURL)
    }

    private static func entry(for backup: BackupItem) -> Entry {
        var pictures: [String: Int64] = [:]
        if backup.isSmall, let list = try? SharedMediaStore.list(insideZipAt: backup.fileURL) {
            for file in list.media {
                pictures[file.sha256] = file.size
            }
        }
        var isTheTeachers: Bool = false
        if case .teacher = backup.maker {
            isTheTeachers = true
        }
        let values: URLResourceValues? = try? backup.fileURL.resourceValues(forKeys: [.fileSizeKey])
        return Entry(
            fileURL: backup.fileURL,
            backedUpAt: backup.backedUpAt,
            isTheTeachers: isTheTeachers,
            bytes: Int64(values?.fileSize ?? 0),
            pictures: pictures
        )
    }

    private static func contents(of folderURL: URL) -> [URL] {
        let found: [URL]? = try? FileManager.default.contentsOfDirectory(
            at: folderURL, includingPropertiesForKeys: [.fileSizeKey], options: [.skipsHiddenFiles]
        )
        return found ?? []
    }
}

/// Every word about the space backups use (#1063, R43-80 and R43-92), and
/// the only place their size is put into words.
nonisolated enum BackupSpaceWording {

    // MARK: - Stored properties

    static let paneTitle: String = "Backups"

    static let alertTitle: String = "Your backups are close to their limit."

    static let notNowButton: String = "Not Now"

    static let openSettingsButton: String = "Open Settings…"

    // MARK: - Functions

    static func uses(_ bytes: Int64) -> String {
        return "Backups use \(size(bytes))"
    }

    static func alertMessage(inUse: Int64, limit: BackupSpaceLimit) -> String {
        return "They use \(size(inUse)) of \(limit.title). "
            + "At the limit, Plantoir moves the oldest backups it made on its own to the Trash."
            + "\n\nBackups you made with Back Up Now are never removed."
    }

    static func overTheLimit(teachersOwn: Int64) -> String {
        return "Backups you made with Back Up Now use \(size(teachersOwn)). Plantoir never removes those. "
            + "To make room, delete some or choose a higher limit."
    }

    /// A size in the words of `spaceLimit.sizeWords`: whole KB and MB, GB to
    /// one decimal place and none when it is a whole number.
    static func size(_ bytes: Int64) -> String {
        if bytes <= 0 {
            return "0 KB"
        }
        let kilobytes: Int64 = max(1, (bytes + 500) / 1_000)
        if kilobytes < 1_000 {
            return "\(kilobytes) KB"
        }
        let megabytes: Int64 = (bytes + 500_000) / 1_000_000
        if megabytes < 1_000 {
            return "\(max(1, megabytes)) MB"
        }
        let tenths: Int64 = (bytes + 50_000_000) / 100_000_000
        if tenths % 10 == 0 {
            return "\(tenths / 10) GB"
        }
        return "\(tenths / 10).\(tenths % 10) GB"
    }
}

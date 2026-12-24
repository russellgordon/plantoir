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

/// A backup by its file, its stamp and whether the assistant made it: all
/// that asking who holds one needs (`BackupSpaceKeeper.heldPaths`).
nonisolated protocol StampedBackup {

    var fileURL: URL { get }

    var backedUpAt: Date { get }

    /// Only one of these can be an outside session's own.
    var isTheAssistants: Bool { get }
}

/// What one working folder's backups use on the disk, and which of them the
/// limit removes (#1063). Pure but for `entries(inCoursesDirectory:)`, which
/// only reads. The contract's `backups.spaceLimit` is the rule.
nonisolated enum BackupSpace {

    // MARK: - Types

    /// One backup, as the rule sees it.
    struct Entry: Equatable, Sendable, StampedBackup {

        // MARK: - Stored properties

        let fileURL: URL

        let backedUpAt: Date

        /// Whether Backups says "You made this one": never removed.
        let isTheTeachers: Bool

        /// The zip's own bytes.
        let bytes: Int64

        /// The shared pictures it lists, by checksum, with their sizes.
        let pictures: [String: Int64]

        /// A small backup whose picture list did not read: which pictures it
        /// needs is not known, so it is never removed.
        var listIsUnreadable: Bool = false

        /// True unless said otherwise, which only keeps a backup longer.
        var isTheAssistants: Bool = true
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

    /// The newest backup, by its stamp and then its name, of those whose
    /// stamp can be true.
    static func newest(of entries: [Entry]) -> Entry? {
        var newest: Entry?
        for entry in entries where ArchiveStamp.couldHaveBeenStamped(entry.backedUpAt) {
            guard let soFar = newest else {
                newest = entry
                continue
            }
            if isOlder(soFar, than: entry) {
                newest = entry
            }
        }
        return newest
    }

    private static func isOlder(_ first: Entry, than second: Entry) -> Bool {
        if first.backedUpAt == second.backedUpAt {
            return first.fileURL.lastPathComponent < second.fileURL.lastPathComponent
        }
        return first.backedUpAt < second.backedUpAt
    }

    /// Whether the one alert is due: at 80% of the limit or past it, unless
    /// the teacher's own backups alone pass it, which the pane says.
    static func isAlertDue(_ entries: [Entry], limit: BackupSpaceLimit) -> Bool {
        guard let limitBytes = limit.bytes else {
            return false
        }
        if inUseByTheTeachersOwn(entries) > limitBytes {
            return false
        }
        return inUse(entries) * 100 >= limitBytes * 80
    }

    /// Which backups go. `heldPaths` holds comparable paths
    /// (`comparablePath`) of those that must stay (`BackupSpaceKeeper.heldPaths`).
    /// The newest always stays.
    static func decide(_ entries: [Entry], limit: BackupSpaceLimit, heldPaths: Set<String>) -> Decision {
        guard let limitBytes = limit.bytes else {
            return Decision(toRemove: [], fits: true)
        }
        let newestURL: URL? = newest(of: entries)?.fileURL
        var staying: [Entry] = []
        var removable: [Entry] = []
        for entry in entries {
            let isHeld: Bool = heldPaths.contains(comparablePath(entry.fileURL))
            let isTheNewest: Bool = entry.fileURL == newestURL
            if entry.isTheTeachers || isHeld || isTheNewest || entry.listIsUnreadable
                || !ArchiveStamp.couldHaveBeenStamped(entry.backedUpAt) {
                staying.append(entry)
            } else {
                removable.append(entry)
            }
        }
        var stillInUse: Int64 = inUse(entries)
        if stillInUse <= limitBytes {
            return Decision(toRemove: [], fits: true)
        }
        // They cannot be made to fit: Plantoir's own stay too (R43-92).
        if inUse(staying) > limitBytes {
            return Decision(toRemove: [], fits: false)
        }
        removable.sort { (first: Entry, second: Entry) -> Bool in
            return isOlder(first, than: second)
        }
        // How many backups list each picture: it is freed with the last.
        var timesListed: [String: Int] = [:]
        for entry in entries {
            for (checksum, _) in entry.pictures {
                timesListed[checksum, default: 0] += 1
            }
        }
        var toRemove: [Entry] = []
        for entry in removable {
            if stillInUse <= limitBytes {
                break
            }
            toRemove.append(entry)
            stillInUse -= entry.bytes
            for (checksum, size) in entry.pictures {
                let others: Int = timesListed[checksum, default: 1] - 1
                timesListed[checksum] = others
                if others == 0 {
                    stillInUse -= size
                }
            }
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
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
        var found: [Entry] = []
        for courseFolderURL in contents(of: backupsURL) {
            let courseCode: String = courseFolderURL.lastPathComponent
            for fileURL in contents(of: courseFolderURL) {
                guard let backup = BackupItem.from(fileURL: fileURL, courseCode: courseCode) else {
                    continue
                }
                found.append(entry(for: backup, in: store))
            }
        }
        return found
    }

    /// `entries(inCoursesDirectory:)`, always off the main actor: it reads
    /// every small backup's picture list.
    @concurrent
    static func measured(inCoursesDirectory coursesDirectoryURL: URL) async -> [Entry] {
        noteTheThread()
        return entries(inCoursesDirectory: coursesDirectoryURL)
    }

    #if DEBUG
    /// Whether the last measuring ran on the main thread, read by one test:
    /// `@concurrent` can be lost in an edit without anything failing.
    static let lastMeasuredOnTheMainThread: LockedValue<Bool?> = LockedValue(nil)
    #endif

    /// A synchronous function, so `Thread.isMainThread` can be asked.
    private static func noteTheThread() {
        #if DEBUG
        lastMeasuredOnTheMainThread.value = Thread.isMainThread
        #endif
    }

    private static func entry(for backup: BackupItem, in store: SharedMediaStore) -> Entry {
        var pictures: [String: Int64] = [:]
        var listIsUnreadable: Bool = false
        if backup.isSmall {
            do {
                let list: SharedMediaList = try store.list(
                    ofBackupNamed: backup.fileURL.lastPathComponent, zipURL: backup.fileURL
                )
                for file in list.media {
                    pictures[file.sha256] = file.size
                }
            } catch {
                listIsUnreadable = true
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
            pictures: pictures,
            listIsUnreadable: listIsUnreadable,
            isTheAssistants: backup.isTheAssistants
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

    static let showAllBackupsButton: String = "Show All Backups…"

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
        return "Backups that are kept until you delete them use \(size(teachersOwn)), which is over the limit."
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

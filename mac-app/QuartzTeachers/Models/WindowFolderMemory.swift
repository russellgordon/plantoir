import Foundation

/// Remembers each open window's folder and frame, for windows macOS
/// reopens without their value — and, separately, the LAST working folder,
/// which comes back whatever macOS does with the windows (#311).
///
/// macOS owns window restoration: it reopens the windows (when the system
/// setting keeps them) with their frames, and usually their values. When a
/// value comes back empty, the window finds its folder here — matched by
/// frame, since the reopening order is macOS's own.
///
/// The system setting governs the window SET only. The folder does not
/// depend on it: when no window is replayed, the first window reopens
/// `lastWorkingFolder` (see `WindowStartRule`).
@MainActor
enum WindowFolderMemory {

    // MARK: - Types

    struct Entry {
        let path: String
        let frame: String


        /// The sidebar as the teacher left it: which courses' disclosure
        /// triangles were open, and whether the Archived and Backups
        /// groups were. Restored with the folder, so a reopened window
        /// shows the same courses unfolded that were being worked on.
        var expandedCourses: [String] = []
        var archivedExpanded: Bool = false

        /// The groups in Archived that are folded open, by id (#1002).
        var expandedArchivedGroups: [String] = []

        /// The courses in Archived that are folded open, by their archives'
        /// file names (#1002).
        var expandedArchivedCourses: [String] = []
        var backupsExpanded: Bool = false

        /// The "Reference Courses" group and each school-year group inside
        /// it, remembered the same way and for the same reason: a teacher
        /// who folded last year's shelf away should not find it open again
        /// every time they reopen the window.
        ///
        /// A year is its starting calendar year; "Other" is 0, which is not
        /// a year and never will be — the offered range starts at 2022.
        var referenceExpanded: Bool = false
        var expandedReferenceYears: [Int] = []

        /// The groups the teacher MADE on the shelf that are folded open, by
        /// their id in the shelf's arrangement (#572, third piece). A key of
        /// its own beside the years, so an entry written before groups reads
        /// exactly as it did: no made group open.
        var expandedReferenceGroups: [String] = []

        /// The selected course, section, or archived item, in
        /// `SidebarSelection`'s storage form; empty for none.
        var selection: String = ""

        /// A plain bookmark of the folder, so a window whose folder was
        /// renamed or moved on the same disk finds it (#311). Nil in an entry
        /// written by an older build, which then finds its folder by path.
        var bookmark: Data? = nil
    }

    // MARK: - Stored properties

    /// Where the list is kept between launches.
    static let storageKey: String = "openWindowFolders"

    /// Where the last working folder is kept: the folder of the window last
    /// in front, as `["path": …, "bookmark": base64]` (#311).
    static let lastFolderKey: String = "lastWorkingFolder"

    /// True in the app a UI test launches. That app is NOT the hosted unit
    /// suite (`WorkspaceModel.isRunningTests` is false in it) and writes the
    /// real preferences — so before #311 every XCUITest run wrote its
    /// fixture folders into the teacher's remembered windows. Nothing is
    /// read or written from it now.
    /// `RealHome.isUnderUITest` is the one reading of the environment; this
    /// name stays because a UI test's state folder (#154) does not lift the
    /// rule — see `documentation/09-mac-app.md` for what that would take.
    static let isUnderUITest: Bool = RealHome.isUnderUITest

    /// Entries not yet taken by a window this launch.
    private static var unclaimed: [Entry] = []

    private static var hasLoaded: Bool = false

    /// Claims are a launch-time affair: after this moment, a window with
    /// no value simply starts fresh. Without a deadline, a window opened
    /// mid-session could inherit an entry left over from launch.
    static var claimsOpenUntil: Date = Date().addingTimeInterval(10)

    /// Lets a test decide what the system setting says, since the real one
    /// belongs to the machine the tests happen to run on.
    static var systemRestoresWindowsOverride: Bool?

    // MARK: - Computed properties

    /// Whether the teacher's system-wide setting asks for windows back.
    ///
    /// System Settings ▸ Desktop & Dock ▸ "Close windows when quitting an
    /// application" reaches apps as `NSQuitAlwaysKeepsWindows` — true means
    /// quitting KEEPS windows, so the toggle being on reads as false. An
    /// absent key is false, matching the system default of the toggle
    /// being on.
    static var systemRestoresWindows: Bool {
        if let overridden = systemRestoresWindowsOverride {
            return overridden
        }
        return PlantoirDefaults.shared.bool(forKey: "NSQuitAlwaysKeepsWindows")
    }

    // MARK: - Functions

    /// The remembered window whose frame matches this one, when there is
    /// one. macOS reopens windows in an order of its own choosing, so the
    /// frame — which it restores faithfully — is what pairs each window
    /// with ITS folder.
    static func claimEntry(matchingFrame frame: String, defaults: UserDefaults = PlantoirDefaults.shared) -> Entry? {
        if Date() > claimsOpenUntil {
            return nil
        }
        loadIfNeeded(defaults: defaults)
        for (index, entry) in unclaimed.enumerated() {
            // A folder that has gone is still handed out (#311): the window
            // that takes it says why it could not be reopened, where it used
            // to be skipped and the teacher met a picker with no word.
            if entry.frame == frame && !entry.frame.isEmpty {
                unclaimed.remove(at: index)
                return entry
            }
        }
        return nil
    }

    /// Whether any remembered windows are still waiting to be claimed.
    static func hasEntriesToClaim(defaults: UserDefaults = PlantoirDefaults.shared) -> Bool {
        loadIfNeeded(defaults: defaults)
        return !unclaimed.isEmpty
    }

    /// True while a launching window might yet receive a remembered
    /// folder: claims are still open and entries remain unclaimed. While
    /// this holds, a window with no folder should wait quietly rather
    /// than flash the folder picker it is about to replace.
    static func aClaimMayStillArrive(asOf now: Date = Date(),
                                     defaults: UserDefaults = PlantoirDefaults.shared) -> Bool {
        if now > claimsOpenUntil {
            return false
        }
        return hasEntriesToClaim(defaults: defaults)
    }

    /// The next remembered window, in order — a gone folder included, so
    /// its window can say what happened to it (#311).
    ///
    /// `skippingFrames`: frames of other open windows. An entry remembered at
    /// one of them is left for that window (#998).
    static func claimNextEntry(skippingFrames reservedFrames: [String] = [],
                               defaults: UserDefaults = PlantoirDefaults.shared) -> Entry? {
        if Date() > claimsOpenUntil {
            return nil
        }
        loadIfNeeded(defaults: defaults)
        for (index, entry) in unclaimed.enumerated() {
            if !entry.frame.isEmpty && reservedFrames.contains(entry.frame) {
                continue
            }
            unclaimed.remove(at: index)
            return entry
        }
        return nil
    }

    /// Records the open windows as folder-and-frame pairs, in order.
    static func record(_ entries: [Entry], defaults: UserDefaults = PlantoirDefaults.shared) {
        if WindowFolderMemory.mayNotTouch(defaults) {
            return
        }
        var stored: [[String: String]] = []
        for entry in entries {
            // Course codes never contain commas, so a joined list stores
            // safely in the same string-to-string shape as the rest.
            stored.append([
                "path": entry.path,
                "frame": entry.frame,
                "expanded": entry.expandedCourses.joined(separator: ","),
                "archived": entry.archivedExpanded ? "1" : "0",
                "archivedGroups": entry.expandedArchivedGroups.sorted().joined(separator: ","),
                "archivedCourses": entry.expandedArchivedCourses.sorted().joined(separator: ","),
                "backups": entry.backupsExpanded ? "1" : "0",
                "reference": entry.referenceExpanded ? "1" : "0",
                "referenceYears": WindowFolderMemory.joined(entry.expandedReferenceYears),
                // A group id is `g-` and hex digits, so it never holds a comma.
                "referenceGroups": entry.expandedReferenceGroups.sorted().joined(separator: ","),
                "selection": entry.selection,
                "bookmark": entry.bookmark?.base64EncodedString() ?? "",
            ])
        }
        defaults.set(stored, forKey: storageKey)
    }

    /// The years as one string, in the same comma-joined shape the course
    /// codes already use — an absent key reads as none, so an entry written
    /// by an older build simply has no reference groups open.
    static func joined(_ years: [Int]) -> String {
        var spelled: [String] = []
        for year in years.sorted() {
            spelled.append(String(year))
        }
        return spelled.joined(separator: ",")
    }

    static func years(_ stored: String?) -> [Int] {
        guard let stored, !stored.isEmpty else {
            return []
        }
        var result: [Int] = []
        for piece in stored.components(separatedBy: ",") {
            if let year = Int(piece) {
                result.append(year)
            }
        }
        return result
    }

    /// The made groups' ids as stored; an absent or empty key is none.
    static func groupIDs(_ stored: String?) -> [String] {
        guard let stored, !stored.isEmpty else {
            return []
        }
        var result: [String] = []
        for piece in stored.components(separatedBy: ",") where !piece.isEmpty {
            result.append(piece)
        }
        return result
    }

    private static func loadIfNeeded(defaults: UserDefaults) {
        if hasLoaded {
            return
        }
        hasLoaded = true
        // The hosted test suite must never replay the teacher's own
        // windows: the app's real window would adopt a remembered folder
        // mid-test and stomp whatever fixture the test had chosen.
        if WindowFolderMemory.mayNotTouch(defaults) {
            unclaimed = []
            return
        }
        // The teacher asked for windows NOT to come back: the list is
        // still recorded (so toggling the setting later restores the most
        // recent session), but no WINDOW is replayed from it. This governs
        // the window set only: the folder comes back regardless, through
        // `lastWorkingFolder` (#311, reversing row 62 for the folder).
        if !WindowFolderMemory.systemRestoresWindows {
            unclaimed = []
            return
        }
        var loaded: [Entry] = []
        if let stored = defaults.array(forKey: storageKey) {
            for element in stored {
                if let pair = element as? [String: String], let path = pair["path"] {
                    var expandedCourses: [String] = []
                    if let joined = pair["expanded"], !joined.isEmpty {
                        expandedCourses = joined.components(separatedBy: ",")
                    }
                    loaded.append(Entry(
                        path: path,
                        frame: pair["frame"] ?? "",
                        expandedCourses: expandedCourses,
                        archivedExpanded: pair["archived"] == "1",
                        expandedArchivedGroups: WindowFolderMemory.groupIDs(pair["archivedGroups"]),
                        expandedArchivedCourses: WindowFolderMemory.groupIDs(pair["archivedCourses"]),
                        backupsExpanded: pair["backups"] == "1",
                        referenceExpanded: pair["reference"] == "1",
                        expandedReferenceYears: WindowFolderMemory.years(pair["referenceYears"]),
                        expandedReferenceGroups: WindowFolderMemory.groupIDs(pair["referenceGroups"]),
                        selection: pair["selection"] ?? "",
                        bookmark: WindowFolderMemory.bookmark(fromStored: pair["bookmark"])
                    ))
                }
                // An entry from the earlier format: a bare path string.
                if let path = element as? String {
                    loaded.append(Entry(path: path, frame: ""))
                }
            }
        }
        unclaimed = loaded
    }

    /// True when this store must be neither read nor written: the REAL
    /// preferences under the hosted unit suite, or anything in the app a UI
    /// test drives.
    static func mayNotTouch(_ defaults: UserDefaults) -> Bool {
        if WindowFolderMemory.isUnderUITest {
            return true
        }
        if WorkspaceModel.isRunningTests && defaults === PlantoirDefaults.shared {
            return true
        }
        return false
    }

    static func bookmark(fromStored stored: String?) -> Data? {
        guard let stored, !stored.isEmpty else {
            return nil
        }
        return Data(base64Encoded: stored)
    }

    /// Writes down the last working folder. Skips the write when the path
    /// is the one already there with a bookmark — it is called every time a
    /// window comes to the front, which is every app switch.
    static func recordLastWorkingFolder(_ folder: RememberedFolder, defaults: UserDefaults) {
        if WindowFolderMemory.mayNotTouch(defaults) {
            return
        }
        if let stored = defaults.dictionary(forKey: lastFolderKey) as? [String: String],
           stored["path"] == folder.path,
           let storedBookmark = stored["bookmark"], !storedBookmark.isEmpty {
            return
        }
        defaults.set([
            "path": folder.path,
            "bookmark": folder.bookmark?.base64EncodedString() ?? "",
        ], forKey: lastFolderKey)
    }

    /// The last working folder, or nil when there is none. Falls back to the
    /// folder last CHOSEN (`WorkspaceModel.storedPathKey`), which every
    /// earlier build wrote, so a teacher upgrading is reopened on their
    /// first launch rather than after it.
    static func lastWorkingFolder(defaults: UserDefaults) -> RememberedFolder? {
        if WindowFolderMemory.mayNotTouch(defaults) {
            return nil
        }
        if let stored = defaults.dictionary(forKey: lastFolderKey) as? [String: String],
           let path = stored["path"], !path.isEmpty {
            return RememberedFolder(path: path, bookmark: WindowFolderMemory.bookmark(fromStored: stored["bookmark"]))
        }
        if let chosen = defaults.string(forKey: WorkspaceModel.storedPathKey), !chosen.isEmpty {
            return RememberedFolder(path: chosen, bookmark: nil)
        }
        return nil
    }

    /// Starts again from a given list — for tests.
    static func reset(with entries: [Entry]) {
        unclaimed = entries
        hasLoaded = true
        claimsOpenUntil = Date().addingTimeInterval(10)
    }

    /// Empties the memory and forces the next claim to read from the given
    /// store — for tests exercising the load path itself.
    static func resetForLoading() {
        unclaimed = []
        hasLoaded = false
        claimsOpenUntil = Date().addingTimeInterval(10)
    }
}

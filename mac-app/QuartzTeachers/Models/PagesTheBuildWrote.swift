import CryptoKit
import Foundation

/// The pages of the course that a build wrote itself after its coverage map
/// had started, or reported for the app to write: `writtenByTheBuild` in the
/// map's record (`contracts/file-formats.json` → `coverageTabMap`). They are
/// the note in a folder taken out of the website, the quotes round a front
/// page's title, and the dates pages take from their classes. A map just made
/// is not out of date because of them (#811).
/// `contracts/shared-rules.json` → `coverageTab.tab.whatTheBuildWrote`.
nonisolated struct PagesTheBuildWrote: Equatable, Sendable {

    // MARK: - Stored properties

    /// Each page's path below the course folder → the SHA-256 of what the
    /// build left in it, so a change made to it since is still told.
    let pages: [String: String]

    /// Each folder, below the top of the course, that holds one of those
    /// pages → the names in it as the build started, hidden ones left out.
    /// Putting a page in place moves its folder's own time, so the names are
    /// asked instead.
    let folders: [String: Set<String>]

    // MARK: - Functions

    /// `writtenByTheBuild` from the map's record, or nil when it is not
    /// there or is not one.
    static func parse(_ value: Any?) -> PagesTheBuildWrote? {
        guard let object = value as? [String: Any],
              let pages = object["pages"] as? [String: String],
              let listed = object["folders"] as? [String: [String]] else {
            return nil
        }
        var folders: [String: Set<String>] = [:]
        for (folder, names) in listed {
            folders[folder] = Set(names)
        }
        return PagesTheBuildWrote(pages: pages, folders: folders)
    }

    /// Whether `place` is a page the build wrote that still holds exactly
    /// what it left there. False for any other page, and for one that cannot
    /// be read.
    func stillHoldsWhatTheBuildLeft(_ place: String, at file: URL) -> Bool {
        guard let left = pages[place], let data = try? Data(contentsOf: file) else {
            return false
        }
        var now: String = ""
        for byte in SHA256.hash(data: data) {
            now += String(format: "%02x", byte)
        }
        return now == left
    }
}

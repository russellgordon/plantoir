import Foundation

/// One side of a `replaceContents` op (#899 u7-5a): the zip that holds the
/// course's contents on that side, which zip it is, the course's place
/// inside it, and the listing the course folder has when that side's
/// contents are in it (`contracts/file-formats.json` ->
/// `undoJournal.opKinds.replaceContents`).
nonisolated struct UndoContentsSide: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The zip's path inside the working folder, forward slashes.
    var zip: String

    /// Which zip it was, read when the step was made, never by opening it.
    var identity: UndoFileIdentity

    /// The course's place inside the zip; empty when the zip's top is it.
    var inZip: String

    /// The SHA-256 of the course folder's listing with this side's contents
    /// in it (`UndoReplaceContents.listing`).
    var listingSha: String

    /// Exactly these keys: another makes the op unreadable.
    static let keys: Set<String> = ["zip", "identity", "inZip", "listingSha"]
}

/// The rules for a course folder whose contents were replaced in place
/// (#899 u7-5a, ORDER section 13): its listing, the judgement the Edit menu
/// and the door read, the move in either direction (always
/// `RestoreSwap.restore`, the one staged, kill-proof swap #909 built), and
/// recovery's settle.
nonisolated enum UndoReplaceContents {

    // MARK: - Functions: the listing

    /// The course folder's listing by `undo.listingCases`' rule for a
    /// course's own folder, also leaving out what a restore never moves:
    /// the names it keeps in place at the top
    /// (`WholeCourseRestore.keptInPlace`) and
    /// `RestoreSwap.leftOutNamesMadeAgain` at any depth. Nil when the folder
    /// cannot be listed (absent, unreadable, not a folder).
    static func listing(ofCourseAt url: URL) -> UndoTreeListing? {
        let reading: UndoTreeReading = UndoTreeReading.read(at: url, rule: UndoTreeListing.Rule.courseFolder)
        guard case .tree(let listing, _) = reading else {
            return nil
        }
        var folders: [String] = []
        for folder in listing.folders where !isLeftOutOfTheListing(folder) {
            folders.append(folder)
        }
        var files: [UndoTreeListing.File] = []
        for file in listing.files where !isLeftOutOfTheListing(file.path) {
            files.append(file)
        }
        var links: [UndoTreeListing.File] = []
        for link in listing.links where !isLeftOutOfTheListing(link.path) {
            links.append(link)
        }
        var result: UndoTreeListing = UndoTreeListing(folders: folders, files: files)
        result.links = links
        return result
    }

    /// Whether a path inside the course is one a restore never moves.
    static func isLeftOutOfTheListing(_ inside: String) -> Bool {
        let parts: [Substring] = inside.split(separator: "/", omittingEmptySubsequences: false)
        guard let first = parts.first else {
            return false
        }
        if WholeCourseRestore.keptInPlace.contains(String(first)) {
            return true
        }
        for part in parts where RestoreSwap.leftOutNamesMadeAgain.contains(String(part)) {
            return true
        }
        return false
    }

    /// What the course's safety archive leaves out that a restore moves
    /// (u7-3's `CourseArchiver.leftOutOfTheArchive`, the one copy of that
    /// rule), without the names a restore keeps in place at the top: those
    /// never move, so they are never held.
    static func leftOutToHold(inCourseAt url: URL) -> CourseArchiver.LeftOutOfTheArchive {
        let found: CourseArchiver.LeftOutOfTheArchive = CourseArchiver.leftOutOfTheArchive(
            inFolderAt: url, rule: UndoTreeListing.Rule.courseFolder, carriedAddOns: UndoHeldByZip.carriedAddOnsURL
        )
        var held: [String] = []
        for path in found.held where !isLeftOutOfTheListing(path) {
            held.append(path)
        }
        return CourseArchiver.LeftOutOfTheArchive(held: held, addOns: found.addOns)
    }

    // MARK: - Functions: the judgement

    /// The contract's judgement (`undo.replaceContentsCases`).
    static func isAvailable(
        direction: UndoDirection,
        listing: UndoOpState,
        beforeZip: UndoHeldByAnswer,
        afterZip: UndoHeldByAnswer,
        leftOutZip: UndoHeldByAnswer?,
        unsettled: Bool
    ) -> Bool {
        return false
    }

    // MARK: - Functions: the move

    /// Replaces the course's contents with one side's, in place.
    static func perform(
        _ op: UndoOp,
        direction: UndoDirection,
        root: URL,
        journalStep: String,
        hooks: RestoreSwap.Hooks = RestoreSwap.Hooks.real
    ) throws {
        throw RestoreSwap.Failure.unreadable("not yet")
    }
}

nonisolated extension UndoOp {

    // MARK: - Functions

    /// A course folder's contents replaced in place (#899 u7-5a).
    static func replaceContents(
        path: String,
        before: UndoContentsSide,
        after: UndoContentsSide,
        leftOut: UndoHeldLeftOut?,
        addOns: [String]?
    ) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.replaceContents.rawValue, path: path)
        op.contentsBefore = before
        op.contentsAfter = after
        op.leftOut = leftOut
        op.addOns = addOns
        op.blobs = [before.listingSha, after.listingSha]
        return op
    }
}

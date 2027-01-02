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

/// Any key of a JSON object, to list the keys it holds.
nonisolated struct UndoAnyKey: CodingKey {

    // MARK: - Stored properties

    var stringValue: String

    var intValue: Int?

    // MARK: - Initializer

    init?(stringValue: String) {
        self.stringValue = stringValue
        self.intValue = nil
    }

    init?(intValue: Int) {
        self.stringValue = String(intValue)
        self.intValue = intValue
    }
}

/// Whether a course's contents replaced in place can be put back or put
/// again now (#1240 tells the last two apart; the Edit menu greys both).
nonisolated enum UndoReplaceContentsAnswer: Equatable, Sendable {
    case available
    case notAvailable
    /// The course's listing or a zip could not be read just now.
    case cannotTellNow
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

    /// The contract's judgement (`undo.replaceContentsCases`): undo when the
    /// course lists as the step left it and the safety archive (and the
    /// leftOut zip, when there is one) is still that very zip; redo when it
    /// lists as it was and the backup is still that very zip. An unsettled
    /// restore of the course greys both. Greyed, never refused.
    static func isAvailable(
        direction: UndoDirection,
        listing: UndoOpState,
        beforeZip: UndoHeldByAnswer,
        afterZip: UndoHeldByAnswer,
        leftOutZip: UndoHeldByAnswer?,
        unsettled: Bool
    ) -> Bool {
        if unsettled {
            return false
        }
        if direction == .backward {
            if listing != .after || beforeZip != .available {
                return false
            }
            if let leftOutZip, leftOutZip != .available {
                return false
            }
            return true
        }
        return listing == .before && afterZip == .available
    }

    /// The same judgement, telling "not available" from "could not be read
    /// just now" (#1240): the course's listing or one of the zips.
    static func answer(
        direction: UndoDirection,
        listing: UndoOpState,
        beforeZip: UndoHeldByAnswer,
        afterZip: UndoHeldByAnswer,
        leftOutZip: UndoHeldByAnswer?,
        unsettled: Bool
    ) -> UndoReplaceContentsAnswer {
        let available: Bool = isAvailable(
            direction: direction, listing: listing, beforeZip: beforeZip, afterZip: afterZip,
            leftOutZip: leftOutZip, unsettled: unsettled
        )
        if available {
            return .available
        }
        if listing == .cannotTell || beforeZip == .cannotTellNow || afterZip == .cannotTellNow || leftOutZip == .cannotTellNow {
            return .cannotTellNow
        }
        return .notAvailable
    }

    /// The course's state against the op: `.after` when it lists as the
    /// step left it, `.before` as it was, `.cannotTell` when it cannot be
    /// listed now, else `.neither`.
    static func state(of op: UndoOp, root: URL) -> UndoOpState {
        guard let path = op.path, let before = op.contentsBefore, let after = op.contentsAfter else {
            return .neither
        }
        guard let listing = listing(of: op, root: root) else {
            return .cannotTell
        }
        if listing.sha == after.listingSha {
            return .after
        }
        if listing.sha == before.listingSha {
            return .before
        }
        return .neither
    }

    /// The course's state as `direction` asks for it. A course restored to
    /// just what it was lists as both sides, and is then the side this
    /// direction starts from: its materials may have come back in the same
    /// step (#1257), and Redo must bring them back again.
    static func listingToStartFrom(of op: UndoOp, direction: UndoDirection, root: URL) -> UndoOpState {
        let listingNow: UndoOpState = state(of: op, root: root)
        guard let before = op.contentsBefore, let after = op.contentsAfter else {
            return listingNow
        }
        let bothSidesListTheSame: Bool = before.listingSha == after.listingSha
        if direction == .forward && bothSidesListTheSame && listingNow == .after {
            return .before
        }
        return listingNow
    }

    /// Where a side's zip is now (#1162, `undo.replaceContentsZipPlaceCases`).
    /// A step that moves the zip itself (a restore from Archived takes its
    /// archive into the held place) names it where the step LEAVES it; until
    /// the step is made again it is at that move's `from`.
    static func zipPlaceNow(_ zip: String, root: URL, in step: UndoStep?) -> String {
        guard let step else {
            return zip
        }
        if FileManager.default.fileExists(atPath: UndoPlacePath.join(root: root.path, relative: zip)) {
            return zip
        }
        for other in step.ops where other.knownKind == .move && other.to == zip {
            if let from = other.from, FileManager.default.fileExists(atPath: UndoPlacePath.join(root: root.path, relative: from)) {
                return from
            }
        }
        return zip
    }

    /// What a zip is now, by identity alone (never opened).
    static func zipAnswer(_ zip: String, identity: UndoFileIdentity, root: URL) -> UndoHeldByAnswer {
        let zipPath: String = UndoPlacePath.join(root: root.path, relative: zip)
        switch UndoFileIdentity.read(atPath: zipPath) {
        case .absent:
            return .zipGone
        case .notAFile:
            return .zipChanged
        case .unreadable:
            return .cannotTellNow
        case .file(let found):
            return found == identity ? .available : .zipChanged
        }
    }

    /// The judgement read from the disk for one op.
    static func isAvailable(_ op: UndoOp, direction: UndoDirection, root: URL, in step: UndoStep? = nil) -> Bool {
        return answer(op, direction: direction, root: root, in: step) == .available
    }

    /// The same, telling "could not be read just now" apart (#1240).
    static func answer(_ op: UndoOp, direction: UndoDirection, root: URL, in step: UndoStep? = nil) -> UndoReplaceContentsAnswer {
        guard let path = op.path, let before = op.contentsBefore, let after = op.contentsAfter else {
            return .notAvailable
        }
        var leftOutZip: UndoHeldByAnswer? = nil
        if let leftOut = op.leftOut {
            leftOutZip = zipAnswer(leftOut.zip, identity: leftOut.identity, root: root)
        }
        let coursesDirectoryURL: URL = root.appendingPathComponent("courses", isDirectory: true)
        let unsettled: Bool = RestoreSettle.unsettledRecordExists(
            forCourse: courseCode(ofPlace: path), coursesDirectoryURL: coursesDirectoryURL
        )
        return answer(
            direction: direction,
            listing: listingToStartFrom(of: op, direction: direction, root: root),
            beforeZip: zipAnswer(zipPlaceNow(before.zip, root: root, in: step), identity: before.identity, root: root),
            afterZip: zipAnswer(zipPlaceNow(after.zip, root: root, in: step), identity: after.identity, root: root),
            leftOutZip: leftOutZip,
            unsettled: unsettled
        )
    }

    /// Whether every `replaceContents` of a step may go `direction` now.
    /// True for a step that holds none.
    static func isAvailable(_ step: UndoStep, direction: UndoDirection, root: URL) -> Bool {
        return answer(step, direction: direction, root: root) == .available
    }

    /// The first answer of the step's `replaceContents` that is not
    /// `.available`, or `.available` (#1240).
    static func answer(_ step: UndoStep, direction: UndoDirection, root: URL) -> UndoReplaceContentsAnswer {
        for op in step.ops where op.knownKind == .replaceContents {
            let opAnswer: UndoReplaceContentsAnswer = answer(op, direction: direction, root: root, in: step)
            if opAnswer != .available {
                return opAnswer
            }
        }
        return .available
    }

    // MARK: - Functions: the move

    /// Replaces the course's contents with one side's, in place, by
    /// `RestoreSwap.restore` alone: Undo from the safety archive, Redo from
    /// the backup, the other zip as the restore's archive when it is still
    /// that very zip (so its keeping rule keeps only what neither holds).
    /// Before the first move, the staged contents get the leftOut zip and
    /// the add-ons (Undo only), a small zip's pictures from the shared store
    /// (as a restore's are, `WholeCourseRestore.restore`), and only then
    /// must list as that side's `listingSha`. No new safety archive is made.
    /// Throws what the restore throws.
    static func perform(
        _ op: UndoOp,
        direction: UndoDirection,
        root: URL,
        journalStep: String,
        in step: UndoStep? = nil,
        hooks: RestoreSwap.Hooks = RestoreSwap.Hooks.real,
        sectionHooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks.real
    ) throws {
        guard let path = op.path, let before = op.contentsBefore, let after = op.contentsAfter else {
            throw RestoreSwap.Failure.unreadable("the step cannot be read")
        }
        if sectionNumber(ofPlace: path) != nil {
            try performASection(op, direction: direction, root: root, journalStep: journalStep, in: step, hooks: sectionHooks)
            return
        }
        let side: UndoContentsSide = direction == .backward ? before : after
        let other: UndoContentsSide = direction == .backward ? after : before
        let courseCode: String = UndoPlacePath.lastPart(of: path)
        let coursesDirectoryURL: URL = root.appendingPathComponent("courses", isDirectory: true)
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
        let zipURL: URL = UndoPlacePath.url(root: root, relative: zipPlaceNow(side.zip, root: root, in: step))
        var archiveURL: URL? = nil
        let otherZip: String = zipPlaceNow(other.zip, root: root, in: step)
        if zipAnswer(otherZip, identity: other.identity, root: root) == .available {
            archiveURL = UndoPlacePath.url(root: root, relative: otherZip)
        }
        var leftOutURL: URL? = nil
        var addOns: [String] = []
        if direction == .backward {
            if let leftOut = op.leftOut {
                leftOutURL = UndoPlacePath.url(root: root, relative: leftOut.zip)
            }
            addOns = op.addOns ?? []
        }
        let workingFolderURL: URL = root
        // A small zip's pictures (#912): the store's shared lock is taken
        // when they are searched for and let go here, whether the restore
        // returns or throws, as `WholeCourseRestore.restore` does.
        var mediaRestore: SharedMediaRestore? = nil
        defer {
            mediaRestore?.end()
        }
        // The staged contents, kept from the payload check so the listing
        // is checked once the pictures are in, still before the first move.
        var stagedPayload: URL? = nil
        var context: RestoreSwap.Context = RestoreSwap.Context(
            computer: SharedMediaStore.thisComputer,
            owner: ProcessLiveness.leaseBody(),
            now: { () -> String in
                return RestoreSettle.momentText(Date())
            },
            stamp: { () -> String in
                return ArchiveStamp.text(for: Date())
            },
            keptInPlace: WholeCourseRestore.keptInPlace,
            archiveURL: archiveURL,
            checkPayload: { (payload: URL) throws in
                stagedPayload = payload
                try prepare(payload, side: side, leftOutURL: leftOutURL, addOns: addOns)
            },
            putMediaBack: { (unpacked: URL, payload: URL, liveCourse: URL?) throws in
                // A whole zip carries no list and passes straight on.
                let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
                _ = try store.putPicturesBack(
                    unpackedAt: unpacked,
                    intoCourseAt: payload,
                    currentCourseFolderURL: liveCourse,
                    backupFileName: zipURL.lastPathComponent,
                    holding: { (restore: SharedMediaRestore) in
                        mediaRestore = restore
                    }
                )
            },
            refuseUnlessMediaWasPutBack: { (unpacked: URL) throws in
                try SharedMediaStore.refuseUnlessItsMediaWasPutBack(unpackedAt: unpacked, backupFileName: zipURL.lastPathComponent)
            },
            beforeTheSwap: { (_: URL) throws in
                guard let stagedPayload else {
                    throw RestoreSwap.Failure.unreadable(contentsDifferReason)
                }
                try checkListing(stagedPayload, side: side)
            },
            justBeforeTheSwap: { () in
                if !WholeCourseRestore.aLockedItemAtTheTopChangesNothing {
                    WholeCourseRestore.clearLocksAtTheTop(of: courseURL)
                }
                BuildOutputLocation.discardBuiltSites(forWorkingFolder: workingFolderURL, courseCode: courseCode)
            },
            afterCommit: { () in
            },
            keepingWhatWasReplaced: nil,
            leftOutOnPurpose: WholeCourseRestore.leftOutOnPurpose(courseURL: courseURL)
        )
        context.journalStep = journalStep
        let restored: RestoreSwap.Restored
        do {
            restored = try RestoreSwap.restore(
                fromZipAt: zipURL,
                courseCode: courseCode,
                backupFileName: zipURL.lastPathComponent,
                coursesDirectoryURL: coursesDirectoryURL,
                context: context,
                hooks: hooks
            )
        } catch RestoreSwap.Failure.stoppedPartWay(let keptAt, let holdsSomethingToOpen) {
            // Nothing of the teacher's stays hidden with nothing said: the
            // same line a restore writes (the review of u7-5a, L1).
            UndoTrailHook.restoreStoppedPartWayLine?(courseCode, keptAt, false)
            throw RestoreSwap.Failure.stoppedPartWay(keptAt: keptAt, holdsSomethingToOpen: holdsSomethingToOpen)
        }
        noteWhatWasKept(restored, courseCode: courseCode)
    }

    /// The `course restore kept files` lines for what an Undo or Redo of a
    /// restore kept in Backups, as `WholeCourseRestore.noteWhatWasKept`
    /// writes them for a restore.
    static func noteWhatWasKept(_ restored: RestoreSwap.Restored, courseCode: String) {
        if let keptAt = restored.keptWhatWasReplacedAt {
            UndoTrailHook.restoreKeptFilesLine?(courseCode, keptAt, true)
        }
        if let keptAt = restored.keptWhatTheArchiveMayNotHoldAt {
            UndoTrailHook.restoreKeptFilesLine?(courseCode, keptAt, false)
        }
    }

    /// A section's contents replaced in place (#899 u7-6b-1): the side's
    /// zip unpacked into a staging folder beside the courses (the course's
    /// place inside it), leftOut and the add-ons over it on Undo, its
    /// section listing checked against the side's, and only then the section
    /// swap with the route `undo` (`CourseRestorer.swapASectionForUndo`),
    /// which writes no keys: the step's `editLine`s move the shared lines.
    /// No new safety archive is made. Throws with nothing moved when the
    /// staged contents do not list as the side.
    static func performASection(
        _ op: UndoOp,
        direction: UndoDirection,
        root: URL,
        journalStep: String,
        in step: UndoStep? = nil,
        hooks: CourseRestorer.SectionSwapHooks
    ) throws {
        guard let path = op.path, let section = sectionNumber(ofPlace: path),
              let before = op.contentsBefore, let after = op.contentsAfter else {
            throw RestoreSwap.Failure.unreadable("the step cannot be read")
        }
        let side: UndoContentsSide = direction == .backward ? before : after
        let courseCode: String = courseCode(ofPlace: path)
        let coursesDirectoryURL: URL = root.appendingPathComponent("courses", isDirectory: true)
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
        let zipURL: URL = UndoPlacePath.url(root: root, relative: zipPlaceNow(side.zip, root: root, in: step))
        let staging: URL = CourseRestorer.stagingFolderBesideTheCourses(coursesDirectoryURL)
        let unpacked: URL = staging.appendingPathComponent(RestoreSwap.unpackName)
        let fileManager: FileManager = FileManager.default
        do {
            try fileManager.createDirectory(at: unpacked, withIntermediateDirectories: true)
            let nameInZip: String = side.inZip.isEmpty ? courseCode : UndoPlacePath.lastPart(of: side.inZip)
            let payload: URL = try RestoreSwap.unpack(zipURL, named: nameInZip, into: unpacked)
            if direction == .backward {
                var leftOutURL: URL? = nil
                if let leftOut = op.leftOut {
                    leftOutURL = UndoPlacePath.url(root: root, relative: leftOut.zip)
                }
                try prepare(payload, side: side, leftOutURL: leftOutURL, addOns: op.addOns ?? [])
            }
            let staged: UndoTreeListing? = sectionListing(courseURL: payload, section: section, outside: op.outside ?? [])
            if staged?.sha != side.listingSha {
                throw RestoreSwap.Failure.unreadable(contentsDifferReason)
            }
            try CourseRestorer.swapASectionForUndo(
                section, inCourseAt: courseURL, from: payload, staging: staging,
                backupName: zipURL.lastPathComponent, journalStep: journalStep, hooks: hooks
            )
        } catch let stopped as RestoreSwap.Failure {
            if case .stoppedPartWay(let keptAt, _) = stopped {
                UndoTrailHook.restoreStoppedPartWayLine?(courseCode, keptAt, false)
            } else {
                RestoreSwap.removeStaging(staging)
            }
            throw stopped
        } catch {
            RestoreSwap.removeStaging(staging)
            throw error
        }
    }

    // MARK: - Functions: a section's place (#899 u7-6b-1)

    /// The section number of a section's own folder, `courses/<CODE>/
    /// section<N>` (exactly three parts, the third `section` and digits);
    /// nil for any other path.
    static func sectionNumber(ofPlace path: String) -> Int? {
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count != 3 || parts[0] != "courses" || parts[1].isEmpty {
            return nil
        }
        let name: Substring = parts[2]
        let prefix: String = "section"
        if !name.hasPrefix(prefix) {
            return nil
        }
        let digits: Substring = name.dropFirst(prefix.count)
        if digits.isEmpty {
            return nil
        }
        for character in digits where !("0"..."9").contains(character) {
            return nil
        }
        return Int(digits)
    }

    /// The course a `replaceContents` place names: its second part.
    static func courseCode(ofPlace path: String) -> String {
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count >= 2 {
            return String(parts[1])
        }
        return UndoPlacePath.lastPart(of: path)
    }

    /// The section's files outside its folder that a restore of it brings
    /// back from the backup (`OneSectionRestore.filesOutsideTheSection`,
    /// treatment `fromTheBackup`), in the restore's order, as paths inside
    /// the working folder: what a section's op names under `outside`.
    static func outsidePaths(courseCode: String, section: Int) -> [String] {
        var paths: [String] = []
        for file in OneSectionRestore.filesOutsideTheSection where file.treatment == .fromTheBackup {
            paths.append("courses/" + courseCode + "/" + file.path(forSection: section))
        }
        return paths
    }

    /// A `replaceContents` place's listing now: a course's own folder's
    /// (`listing(ofCourseAt:)`), or a section's with its outside files.
    static func listing(of op: UndoOp, root: URL) -> UndoTreeListing? {
        guard let path = op.path else {
            return nil
        }
        if let section = sectionNumber(ofPlace: path) {
            // Judged on the list the swap moves (the review of u7-6b-1,
            // LOW 1): a step naming another list, an older release's or
            // another app's, cannot be told, so it greys.
            if (op.outside ?? []) != outsidePaths(courseCode: courseCode(ofPlace: path), section: section) {
                return nil
            }
            let courseURL: URL = UndoPlacePath.url(root: root, relative: "courses/" + courseCode(ofPlace: path))
            return sectionListing(courseURL: courseURL, section: section, outside: op.outside ?? [])
        }
        return listing(ofCourseAt: UndoPlacePath.url(root: root, relative: path))
    }

    /// A section's listing inside the course at `courseURL` (#899 u7-6b-1):
    /// the section folder's every item, `RestoreSwap.leftOutNamesMadeAgain`
    /// at any depth left out, each written `section<N>/...`; then each
    /// outside path (inside the working folder, its first two parts the
    /// course's place) as it is now: a file, a folder and everything in it,
    /// or nothing when absent. Nil when anything cannot be read.
    static func sectionListing(courseURL: URL, section: Int, outside: [String]) -> UndoTreeListing? {
        let folderName: String = "section\(section)"
        var folders: [String] = []
        var files: [UndoTreeListing.File] = []
        var links: [UndoTreeListing.File] = []
        let sectionReading: UndoTreeReading = UndoTreeReading.read(
            at: courseURL.appendingPathComponent(folderName), rule: UndoTreeListing.Rule.everyItem
        )
        switch sectionReading {
        case .tree(let listing, _):
            addListing(listing, under: folderName, folders: &folders, files: &files, links: &links)
        case .absent:
            break
        case .notATree, .cannotRead:
            return nil
        }
        for place in outside {
            let parts: [Substring] = place.split(separator: "/", omittingEmptySubsequences: false)
            if parts.count < 3 {
                return nil
            }
            var inside: String = ""
            for part in parts.dropFirst(2) {
                inside += inside.isEmpty ? String(part) : "/" + String(part)
            }
            let url: URL = courseURL.appendingPathComponent(inside)
            var isFolder: ObjCBool = false
            if !FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
                continue
            }
            if isFolder.boolValue {
                guard case .tree(let listing, _) = UndoTreeReading.read(at: url, rule: UndoTreeListing.Rule.everyItem) else {
                    return nil
                }
                folders.append(inside)
                addListing(listing, under: inside, folders: &folders, files: &files, links: &links)
            } else {
                guard let sha = UndoHash.sha256(ofFileAt: url) else {
                    return nil
                }
                files.append(UndoTreeListing.File(path: inside, sha: sha))
            }
        }
        var result: UndoTreeListing = UndoTreeListing(folders: folders, files: files)
        result.links = links
        return result
    }

    /// A folder's listing added under `prefix`, leaving out
    /// `RestoreSwap.leftOutNamesMadeAgain` at any depth.
    static func addListing(
        _ listing: UndoTreeListing,
        under prefix: String,
        folders: inout [String],
        files: inout [UndoTreeListing.File],
        links: inout [UndoTreeListing.File]
    ) {
        for folder in listing.folders where !holdsALeftOutName(folder) {
            folders.append(prefix + "/" + folder)
        }
        for file in listing.files where !holdsALeftOutName(file.path) {
            files.append(UndoTreeListing.File(path: prefix + "/" + file.path, sha: file.sha))
        }
        for link in listing.links where !holdsALeftOutName(link.path) {
            links.append(UndoTreeListing.File(path: prefix + "/" + link.path, sha: link.sha))
        }
    }

    /// Whether any part of a path is a name a restore never moves.
    static func holdsALeftOutName(_ inside: String) -> Bool {
        for part in inside.split(separator: "/") where RestoreSwap.leftOutNamesMadeAgain.contains(String(part)) {
            return true
        }
        return false
    }

    /// The staged contents made exactly as the side held them, before the
    /// first move: what the zip leaves out unzipped over them and Plantoir's
    /// add-ons made from the app's carried copy. The listing is checked by
    /// `checkListing` once a small zip's pictures are in too.
    static func prepare(_ payload: URL, side: UndoContentsSide, leftOutURL: URL?, addOns: [String]) throws {
        if let leftOutURL {
            // Laid out as the main zip is: the course's place inside it at
            // its top, so it is unzipped beside the payload, over it.
            let target: URL = side.inZip.isEmpty ? payload : payload.deletingLastPathComponent()
            if !UndoHeldByZip.unzip(zipPath: leftOutURL.path, into: target) {
                throw RestoreSwap.Failure.unreadable(RestoreSwap.reasonWhenTheUnpackerFails)
            }
        }
        if !addOns.isEmpty && !UndoHeldByZip.putBackAddOns(addOns, into: payload) {
            throw RestoreSwap.Failure.unreadable(RestoreSwap.reasonWhenTheUnpackerFails)
        }
    }

    /// The staged contents, whole (leftOut, add-ons and pictures in), must
    /// list as the side: throws, with nothing moved, when they do not.
    static func checkListing(_ payload: URL, side: UndoContentsSide) throws {
        if listing(ofCourseAt: payload)?.sha != side.listingSha {
            throw RestoreSwap.Failure.unreadable(contentsDifferReason)
        }
    }

    /// Why the staged contents were refused: they do not list as the step
    /// recorded them (never shown; the step is greyed before it gets here).
    static let contentsDifferReason: String = "it no longer holds the course as the step recorded it"

    /// Puts back, newest first, the contents `perform` moved going
    /// `direction`, by `perform` the other way: the same one staged swap,
    /// its record naming the step, so a stop part way is settled by
    /// `RestoreSettle` and nothing else. False when any could not be put
    /// back now: the step must then stay in flight, never closed (the
    /// review of u7-5a, HIGH).
    static func putBack(
        _ moved: [UndoOp], movedGoing direction: UndoDirection, root: URL, journalStep: String, in step: UndoStep? = nil
    ) -> Bool {
        let back: UndoDirection = direction == .backward ? .forward : .backward
        var index: Int = moved.count - 1
        while index >= 0 {
            do {
                try perform(moved[index], direction: back, root: root, journalStep: journalStep, in: step)
            } catch {
                return false
            }
            index -= 1
        }
        return true
    }

    // MARK: - Functions: recovery

    /// Settles every unfinished restore of the course each `replaceContents`
    /// of `step` names (and the course an arrival from Backups makes,
    /// u7-5c), by `RestoreSettle` alone, before the step is judged.
    /// Run inside the list's lock: `writer` is handed to the settle, so a
    /// restore it finishes sets aside through it (#899 u7-10b).
    ///
    /// Returns the place of a course that another settle of this process is
    /// working on now, or nil: that settle was left to it, so the course may
    /// be half moved and the step must not be judged yet (#1082).
    @discardableResult
    static func settleTheCourses(of step: UndoStep, root: URL, writer: UndoJournalWriter) -> String? {
        var stillBeingSettled: String? = nil
        let coursesDirectoryURL: URL = root.appendingPathComponent("courses", isDirectory: true)
        let isAnArrival: Bool = UndoRestoreBackupStep.isAnArrival(step)
        for op in step.ops where op.knownKind == .replaceContents || (isAnArrival && op.knownKind == .createTree) {
            guard let path = op.path else {
                continue
            }
            var context: RestoreSettle.Context = settleContext(coursesDirectoryURL: coursesDirectoryURL)
            context.heldList = writer
            let settled: [RestoreSettle.Settled] = RestoreSettle.settle(
                coursesDirectoryURL: coursesDirectoryURL, onlyCourse: courseCode(ofPlace: path),
                context: context
            )
            noteWhatTheSettleKept(settled)
            if RestoreSettle.isBeingSettledHere(course: courseCode(ofPlace: path), coursesDirectoryURL: coursesDirectoryURL) {
                stillBeingSettled = path
            }
        }
        return stillBeingSettled
    }

    /// The two lines `WholeCourseRestore.settleUnfinishedRestoresTelling`
    /// writes for a settle that kept files: a stop part way, and a finish
    /// that kept what the archive may not hold (the review of u7-5a, L1).
    /// Nothing is said to the teacher: the list's recovery says nothing for
    /// a step it settles.
    static func noteWhatTheSettleKept(_ settled: [RestoreSettle.Settled]) {
        for outcome in settled {
            guard let keptAt = outcome.keptAt else {
                continue
            }
            if outcome.says == .stoppedPartWay {
                UndoTrailHook.restoreStoppedPartWayLine?(outcome.course ?? "", keptAt, true)
            }
            if outcome.action == .finish {
                UndoTrailHook.restoreKeptFilesLine?(outcome.course ?? "", keptAt, outcome.says == .keptWhatWasInTheFolder)
            }
        }
    }

    /// The settle's context for an Undo's own restore: the same owner rule
    /// as the app's reading (`WholeCourseRestore.ownerIsAlive`).
    static func settleContext(coursesDirectoryURL: URL) -> RestoreSettle.Context {
        return RestoreSettle.Context(
            computer: SharedMediaStore.thisComputer,
            owner: ProcessLiveness.leaseBody(),
            processID: getpid(),
            ownerIsAlive: { (body: String) -> Bool in
                return WholeCourseRestore.ownerIsAlive(leaseBody: body)
            },
            now: Date(),
            stamp: { () -> String in
                return ArchiveStamp.text(for: Date())
            },
            afterCommit: { (_: String) in
            },
            afterPuttingBack: { (_: String) in
            },
            hooks: RestoreSwap.Hooks.real,
            afterASectionCommit: { (record: RestoreSwap.Record, payload: URL) in
                CourseRestorer.finishASectionAfterItsCommit(
                    record, payload: payload, coursesDirectoryURL: coursesDirectoryURL
                )
            }
        )
    }

    /// Whether a step holds a `replaceContents`.
    static func holdsOne(_ step: UndoStep) -> Bool {
        for op in step.ops where op.knownKind == .replaceContents {
            return true
        }
        return false
    }

    /// Every zip an op names, as paths inside the working folder.
    static func zipsNamed(by op: UndoOp) -> [String] {
        var zips: [String] = []
        if let before = op.contentsBefore {
            zips.append(before.zip)
        }
        if let after = op.contentsAfter {
            zips.append(after.zip)
        }
        if let leftOut = op.leftOut {
            zips.append(leftOut.zip)
        }
        return zips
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
        addOns: [String]?,
        outside: [String]? = nil
    ) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.replaceContents.rawValue, path: path)
        op.contentsBefore = before
        op.contentsAfter = after
        op.leftOut = leftOut
        op.addOns = addOns
        op.outside = outside
        op.blobs = [before.listingSha, after.listingSha]
        return op
    }

    /// The shape `undoJournal.opKinds.replaceContents` reads: a course's
    /// own folder (`courses/<CODE>`, exactly two parts), both sides with
    /// plain relative zips and places inside them, blobs that hold the two
    /// listings and nothing else, a leftOut zip in the held place alone, and
    /// each add-on one name.
    static func replaceContentsShapeIsKnown(_ op: UndoOp) -> Bool {
        guard let path = op.path, let before = op.contentsBefore, let after = op.contentsAfter, let blobs = op.blobs else {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        if !UndoOp.isAPlainRelativePath(path) || parts.count < 2 || parts[0] != "courses" || parts[1].isEmpty {
            return false
        }
        if let section = UndoReplaceContents.sectionNumber(ofPlace: path) {
            // A section's own folder (#899 u7-6b-1): it names its outside
            // files, each in the course, none inside the section, no two the
            // same.
            guard let outside = op.outside, !outside.isEmpty else {
                return false
            }
            let coursePrefix: String = "courses/" + String(parts[1]) + "/"
            let sectionPlace: String = coursePrefix + "section" + String(section)
            var seen: Set<String> = []
            for place in outside {
                if !UndoOp.isAPlainRelativePath(place) || !place.hasPrefix(coursePrefix) || place.count == coursePrefix.count {
                    return false
                }
                if place == sectionPlace || place.hasPrefix(sectionPlace + "/") || seen.contains(place) {
                    return false
                }
                seen.insert(place)
            }
        } else if parts.count != 2 || op.outside != nil {
            return false
        }
        for side in [before, after] {
            if !UndoOp.isAPlainRelativePath(side.zip) {
                return false
            }
            if !side.inZip.isEmpty && !UndoOp.isAPlainRelativePath(side.inZip) {
                return false
            }
        }
        if !blobs.contains(before.listingSha) || !blobs.contains(after.listingSha) {
            return false
        }
        for blob in blobs where blob != before.listingSha && blob != after.listingSha {
            return false
        }
        if let leftOut = op.leftOut {
            if !UndoOp.isAPlainRelativePath(leftOut.zip) || !UndoHeldByZip.isInTheHeldPlace(leftOut.zip) {
                return false
            }
        }
        for id in op.addOns ?? [] {
            if !UndoOp.isAPlainRelativePath(id) || id.contains("/") {
                return false
            }
        }
        return true
    }
}

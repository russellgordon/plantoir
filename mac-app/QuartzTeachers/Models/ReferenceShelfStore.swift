import Foundation

/// Reads and changes the Reference Courses shelf's arrangement,
/// `courses/.internal/reference-shelf.json` (#572, third piece).
///
/// **Where it lives, and why.** In the WORKING FOLDER, beside `profile.json`,
/// `timetable/` and `activity/`, because the arrangement belongs to the
/// folder: a second Mac on the same folder in iCloud Drive sees the same
/// groups, and so will Windows once it reads the file. Not in each course's
/// `course_config.json`, because a group exists with no course in it, and
/// not in the app's preferences, because a second Mac would then disagree
/// about where every course is.
///
/// **It does not travel with a backup or an archive, deliberately.** Both
/// are of ONE course (`courses/<FOLDER>/`), and a group is the folder's, not
/// the course's. A backup restored in place keeps the folder name, so the
/// course stays in its group; a course that was REMOVED and comes back from
/// Archived or from a backup lands by its school year, like every other
/// arrival, and the teacher moves it again (plan review H2: a freed folder
/// name is the name the next course of that code and year is given, so a
/// placement that outlived its course would file a stranger in its group).
///
/// **Every change is read, decided and written under one lock**: an
/// exclusive `flock` on `courses/.internal`, taken by every window and every
/// process on this Mac (the MCP server is the app, run again), so two windows
/// changing groups at once queue rather than undo each other. The file is
/// read FRESH inside the lock, the change is decided against what it says
/// then, and the result is written atomically (a temporary file renamed over
/// the old one). Two Macs writing at the same moment through iCloud: the
/// later write wins, which costs at most one rename or one move.
///
/// **A file it cannot read is never written over.** Unreadable, or written
/// by a newer Plantoir: the shelf shows the year layout (or what it
/// understands) and every change is refused with a sentence, so a half-synced
/// copy of the teacher's groups is not replaced by an empty one.
///
/// **Nothing here touches a course folder.** It reads whether a folder is
/// there, and that is all.
///
/// `nonisolated`: it does nothing a window owns, and a removal or a restore
/// may run it off the main actor.
nonisolated enum ReferenceShelfStore {

    // MARK: - Types

    /// How a change ended.
    enum Outcome {
        /// Changed and written. Carries what the file now says.
        case changed(ReferenceShelf.Arrangement)

        /// Nothing needed changing; nothing was written.
        case unchanged(ReferenceShelf.Arrangement)

        /// Refused, with the sentence the teacher reads.
        case refused(String)

        // MARK: - Computed properties

        var refusal: String? {
            if case .refused(let sentence) = self {
                return sentence
            }
            return nil
        }
    }

    /// A course to move into the group New Group makes, when New Group was
    /// chosen from inside that course's Move to Group submenu.
    struct Moving {

        // MARK: - Stored properties

        let entry: ReferenceShelf.Entry

        /// Every course on the shelf, for the shelf rule.
        let entries: [ReferenceShelf.Entry]
    }

    /// What New Group did: the group made (its id) or the sentence, and,
    /// when it was also to move a course, the sentence that move was
    /// refused with (nil when it moved).
    struct MadeGroup {

        // MARK: - Stored properties

        var group: Result<String, ReferenceShelfRefusal>

        var moveRefusal: ReferenceShelfRefusal?
    }

    /// What a change decided (#899 U4c-9), before anything is written:
    /// refused with a sentence, nothing to write, or the bytes to write
    /// over the file's bytes as read (nil when there was no file).
    enum Decision {
        case refused(String)
        case unchanged(ReferenceShelf.Arrangement)
        case write(newData: Data, over: Data?, arrangement: ReferenceShelf.Arrangement)
    }

    /// The shelf's lock, held from `take` until `release` (#899 U4c-3): a
    /// change plans its step and makes it through the door while this is
    /// held, so the order is always the shelf's lock, then the list's.
    final class HeldLock {

        // MARK: - Stored properties

        private var folder: Int32

        // MARK: - Initializer

        init(on folderURL: URL) {
            folder = ReferenceShelfStore.takeLock(on: folderURL)
            if let hook = ReferenceShelfStore.lockTakenHook {
                hook()
            }
        }

        // MARK: - Functions

        /// Lets the lock go; a second call does nothing.
        func release() {
            ReferenceShelfStore.releaseLock(folder)
            folder = -1
        }
    }

    // MARK: - Stored properties

    /// Posted on the main actor after a change is written, with the courses
    /// folder's path as the object, so another window on the same folder
    /// redraws its shelf.
    static let didChange: Notification.Name = Notification.Name("ReferenceShelfStore.didChange")

    /// The action keys of the five shelf changes' steps (#899 U4c-3), each a
    /// menu command; U7 names their words (Undo New Group, Undo Rename
    /// Group, Undo Move to Group, Undo Remove Group, Undo Start the Groups
    /// Again).
    static let newGroupAction: String = "newReferenceGroup"
    static let renameGroupAction: String = "renameReferenceGroup"
    static let moveToGroupAction: String = "moveToReferenceGroup"
    static let removeGroupAction: String = "removeReferenceGroup"
    static let startAgainAction: String = "startReferenceGroupsAgain"

    /// A test's look at the moment the shelf's lock has just been taken
    /// (#899 U4c-9: another window's change written then must be what the
    /// change is decided against). Nil in the app.
    nonisolated static let lockTakenHookSeam: LockedValue<(@Sendable () -> Void)?> = LockedValue(nil)

    /// `lockTakenHookSeam`'s value, read and written under its lock (#1094).
    nonisolated static var lockTakenHook: (@Sendable () -> Void)? {
        get {
            return lockTakenHookSeam.value
        }
        set {
            lockTakenHookSeam.value = newValue
        }
    }

    /// The file's place in a step, under the working folder.
    static let stepPath: String = "courses/" + ReferenceShelf.relativePath

    // MARK: - Functions

    /// The file, for a courses folder.
    static func fileURL(inCoursesDirectory coursesDirectoryURL: URL) -> URL {
        return coursesDirectoryURL.appendingPathComponent(ReferenceShelf.relativePath)
    }

    /// What the file says now. A file that is not there is `.absent`; one
    /// that is there and cannot be opened is `.unreadable`.
    static func read(inCoursesDirectory coursesDirectoryURL: URL) -> ReferenceShelf.Reading {
        let url: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        if !FileManager.default.fileExists(atPath: url.path) {
            return .absent
        }
        guard let data = try? Data(contentsOf: url) else {
            return .unreadable
        }
        return ReferenceShelf.reading(data)
    }

    /// The menu's maker for one of the shelf's changes.
    static func menu(_ actionKey: String) -> UndoStepMaker {
        return UndoStepMaker(madeBy: "menu", action: actionKey)
    }

    /// Changes the arrangement: under the lock, read fresh, let `apply`
    /// decide (it returns a sentence to refuse, or nil), prune what nobody
    /// needs, and write when something changed.
    ///
    /// Given a `maker` (the teacher's five group changes, #899 U4c-3), the
    /// write is planned as ONE step with no course and made through the
    /// door BEFORE the lock is let go: the shelf's lock, then the list's,
    /// never the other way. With none, it is written atomically as before. A course landing as a step plans its arrival into its own
    /// step instead (`landAsOneStep`).
    ///
    /// A folder with no file and nothing to keep gets no file: an arrival
    /// clearing a placement that was never there writes nothing.
    static func change(
        inCoursesDirectory coursesDirectoryURL: URL,
        madeBy maker: UndoStepMaker? = nil,
        _ apply: (inout ReferenceShelf.Arrangement) -> String?
    ) -> Outcome {
        let internalURL: URL = coursesDirectoryURL.appendingPathComponent(".internal")
        do {
            try FileManager.default.createDirectory(at: internalURL, withIntermediateDirectories: true)
        } catch {
            return .refused(ReferenceGroupWording.couldNotSaveGroups)
        }
        let lock: HeldLock = HeldLock(on: internalURL)
        defer {
            lock.release()
        }

        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        switch ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL, apply) {
        case .refused(let sentence):
            return .refused(sentence)
        case .unchanged(let arrangement):
            return .unchanged(arrangement)
        case .write(let newData, let oldData, let arrangement):
            if let maker {
                // Read when planned, inside the lock (the U3a trap): the
                // bytes planned over are the file as the change was decided
                // against.
                let step: JournaledStep = JournaledStep(
                    workingFolder: coursesDirectoryURL.deletingLastPathComponent(), maker: maker
                )
                ReferenceShelfStore.planWrite(newData, over: oldData, at: fileURL, into: step)
                do {
                    try step.make()
                } catch {
                    return .refused(ReferenceGroupWording.couldNotSaveGroups)
                }
                return .changed(arrangement)
            }
            do {
                try newData.write(to: fileURL, options: [.atomic])
            } catch {
                return .refused(ReferenceGroupWording.couldNotSaveGroups)
            }
            return .changed(arrangement)
        }
    }

    /// What a change decides, from the file read fresh (#899 U4c-9: the
    /// caller holds the shelf's lock): let `apply` decide, prune what
    /// nobody needs, and say whether anything is to be written. Writes
    /// nothing; `change` writes it or plans it as a step of its own, and
    /// `landAsOneStep` plans it into the landing course's step.
    static func decide(
        inCoursesDirectory coursesDirectoryURL: URL,
        _ apply: (inout ReferenceShelf.Arrangement) -> String?
    ) -> Decision {
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        let reading: ReferenceShelf.Reading = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL)
        if let refusal = reading.refusal {
            return .refused(refusal)
        }
        let before: ReferenceShelf.Arrangement = reading.arrangement
        var arrangement: ReferenceShelf.Arrangement = before
        if let refusal = apply(&arrangement) {
            return .refused(refusal)
        }
        // Listed once for the change, not once per entry.
        var archives: ArchivesListed = ArchivesListed()
        if !arrangement.archivedGroups.isEmpty {
            archives = ArchivesListed.read(inCoursesDirectory: coursesDirectoryURL)
        }
        arrangement = ReferenceShelf.pruned(
            arrangement,
            folderIsThere: { folderName in
                return ReferenceShelfStore.folderIsThere(folderName, inCoursesDirectory: coursesDirectoryURL)
            },
            archiveIsThere: { archiveName in
                return archives.mayHold(archiveName)
            }
        )

        if case .absent = reading, arrangement.isEmpty {
            return .unchanged(arrangement)
        }
        // Nothing the change or the pruning moved: the file is left exactly
        // as it is, hand-written layout and all.
        if case .read = reading, ReferenceShelf.saysTheSame(arrangement, before) {
            return .unchanged(arrangement)
        }
        guard let newData = try? ReferenceShelf.encoded(arrangement) else {
            return .refused(ReferenceGroupWording.couldNotSaveGroups)
        }
        let onDisk: Data? = try? Data(contentsOf: fileURL)
        if let onDisk, onDisk == newData {
            return .unchanged(arrangement)
        }
        var oldData: Data? = nil
        if case .read = reading {
            oldData = onDisk
        }
        return .write(newData: newData, over: oldData, arrangement: arrangement)
    }

    /// The shelf file with nothing on it yet, which a new file is spelled from
    /// (`file-formats.json` → `referenceShelf.writing.newFile`, #1143).
    static let newFileStart: String = "{\n  \"version\": 1,\n  \"groups\": [],\n  \"placements\": {}\n}"

    /// The bytes of a NEW shelf file that says what `newData` says (#1143):
    /// `newFileStart` with each member put in by the member rule. Undo takes
    /// a made file back only while its bytes are exactly these, and the Undo
    /// of every later change puts members back in the member rule's own
    /// spelling. A file spelled in any other way would not come back to its
    /// bytes, so the Undo of the change that made it would be refused.
    static func newFileBytes(saying newData: Data) -> Data {
        let start: Data = Data(ReferenceShelfStore.newFileStart.utf8)
        guard let members = ReferenceShelfStore.memberChanges(from: start, to: newData) else {
            return newData
        }
        return members.bytes
    }

    /// Plans the file's write into `step` (#899 U4c-3), as a Save of Course
    /// Settings plans `course_config.json` (`CourseConfiguration.planWrite`):
    /// a file that is not there is planned whole as new, spelled by
    /// `newFileBytes`; otherwise one
    /// `editJSON` per top-level member the change moves (`version`,
    /// `noYearGroupName`, `groups` as one list, and whatever else the top
    /// level keeps), except `placements`, which is planned by FOLDER
    /// (`["placements", "<folder>"]`), and `archivedGroups` by archive when
    /// the file has it before and after, so an Undo of one course's move never
    /// takes back another's. A file whose bytes the member rule cannot move
    /// is planned whole.
    static func planWrite(_ newData: Data, over oldData: Data?, at fileURL: URL, into step: JournaledStep) {
        guard let oldData else {
            step.writeNew(ReferenceShelfStore.newFileBytes(saying: newData), to: fileURL)
            return
        }
        guard let members = ReferenceShelfStore.memberChanges(from: oldData, to: newData), !members.changes.isEmpty else {
            step.editJSON(at: fileURL, read: oldData, members: [], leaving: newData)
            return
        }
        step.editJSON(at: fileURL, read: oldData, members: members.changes, leaving: members.bytes)
    }

    /// The members whose values differ between the file's bytes and the
    /// bytes the change would write, each as an `editJSON` change, and the
    /// bytes the file holds once each is moved in turn by the member rule
    /// (`UndoJSONMember.moved`); nil when either is not one JSON object, a
    /// value cannot be held as JSON, or a member cannot be moved exactly.
    static func memberChanges(
        from read: Data, to written: Data
    ) -> (changes: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)], bytes: Data)? {
        guard let onDisk = UndoJSONMember.topLevel(of: read),
              let wanted = UndoJSONMember.topLevel(of: written),
              let wantedTree = UndoJSON.from(foundation: wanted) else {
            return nil
        }
        var changes: [(keyPath: [String], before: UndoJSON?, after: UndoJSON?)] = []
        for key in ReferenceShelfStore.sortedKeys(onDisk, wanted) {
            var beforeValue: UndoJSON? = nil
            if let value = onDisk[key] {
                guard let converted = UndoJSON.from(foundation: value) else {
                    return nil
                }
                beforeValue = converted
            }
            var afterValue: UndoJSON? = nil
            if let value = wanted[key] {
                guard let converted = UndoJSON.from(foundation: value) else {
                    return nil
                }
                afterValue = converted
            }
            if beforeValue == afterValue {
                continue
            }
            if key == "placements" || key == "archivedGroups", case .object(let beforeMap)? = beforeValue, case .object(let afterMap)? = afterValue {
                for folderName in ReferenceShelfStore.sortedKeys(beforeMap, afterMap) {
                    let beforePlacement: UndoJSON? = beforeMap[folderName]
                    let afterPlacement: UndoJSON? = afterMap[folderName]
                    if beforePlacement != afterPlacement {
                        changes.append((keyPath: [key, folderName], before: beforePlacement, after: afterPlacement))
                    }
                }
                continue
            }
            changes.append((keyPath: [key], before: beforeValue, after: afterValue))
        }
        var bytes: Data = read
        for change in changes {
            let op: UndoOp = UndoOp.editJSON(
                path: ReferenceShelfStore.stepPath, keyPath: change.keyPath, before: change.before, after: change.after
            )
            guard case .file(let moved)? = UndoJSONMember.moved(op, from: .file(bytes), direction: .forward) else {
                return nil
            }
            bytes = moved
        }
        guard let readBack = UndoJSONMember.topLevel(of: bytes), UndoJSON.from(foundation: readBack) == wantedTree else {
            return nil
        }
        return (changes: changes, bytes: bytes)
    }

    /// The keys of two objects together, sorted.
    static func sortedKeys<Value>(_ first: [String: Value], _ second: [String: Value]) -> [String] {
        var keys: Set<String> = []
        for key in first.keys {
            keys.insert(key)
        }
        for key in second.keys {
            keys.insert(key)
        }
        var sorted: [String] = []
        for key in keys {
            sorted.append(key)
        }
        sorted.sort()
        return sorted
    }

    /// True while a course of that folder name is on disk, or a replace or
    /// an import of it is part way (its hidden folder is there).
    static func folderIsThere(_ folderName: String, inCoursesDirectory coursesDirectoryURL: URL) -> Bool {
        if folderName.isEmpty || folderName.contains("/") {
            return false
        }
        let fileManager: FileManager = FileManager.default
        let names: [String] = [
            folderName,
            ReferenceReplacer.asideName(for: folderName),
            ReferenceStaging.stagingName(for: folderName),
        ]
        for name in names {
            if fileManager.fileExists(atPath: coursesDirectoryURL.appendingPathComponent(name).path) {
                return true
            }
        }
        return false
    }

    /// The archives under Archived (`courses/_backups/<folder>/`), and those
    /// held there for an Undo or for the step that will list them
    /// (`UndoHeldByZip.heldPlace` is a folder of it), as one listing.
    struct ArchivesListed {

        // MARK: - Stored properties

        var names: Set<String> = []

        /// A folder that is there could not be listed just now, so no
        /// archive may be called gone.
        var isIncomplete: Bool = false

        // MARK: - Functions

        /// False only when the archive is known to be gone.
        func mayHold(_ archiveName: String) -> Bool {
            return isIncomplete || names.contains(archiveName)
        }

        static func read(inCoursesDirectory coursesDirectoryURL: URL) -> ArchivesListed {
            let fileManager: FileManager = FileManager.default
            let backupsURL: URL = coursesDirectoryURL.appendingPathComponent("_backups", isDirectory: true)
            var listed: ArchivesListed = ArchivesListed()
            let folderNames: [String]
            do {
                folderNames = try fileManager.contentsOfDirectory(atPath: backupsURL.path)
            } catch CocoaError.fileReadNoSuchFile {
                return listed
            } catch {
                listed.isIncomplete = true
                return listed
            }
            for folderName in folderNames {
                let folderURL: URL = backupsURL.appendingPathComponent(folderName)
                var isAFolder: ObjCBool = false
                if !fileManager.fileExists(atPath: folderURL.path, isDirectory: &isAFolder) || !isAFolder.boolValue {
                    continue
                }
                do {
                    listed.names.formUnion(try fileManager.contentsOfDirectory(atPath: folderURL.path))
                } catch {
                    listed.isIncomplete = true
                }
            }
            return listed
        }
    }

    /// Tells every window on that folder to read the shelf again.
    static func announceChange(inCoursesDirectory coursesDirectoryURL: URL) {
        let path: String = coursesDirectoryURL.path
        Task { @MainActor in
            NotificationCenter.default.post(name: ReferenceShelfStore.didChange, object: path)
        }
    }

    // MARK: - What the teacher does

    /// New Group…: makes an empty group. Returns its id, or the sentence.
    static func makeGroup(
        named typed: String,
        coursesDirectoryURL: URL,
        madeBy maker: UndoStepMaker = ReferenceShelfStore.menu(ReferenceShelfStore.newGroupAction)
    ) -> Result<String, ReferenceShelfRefusal> {
        let made: MadeGroup = ReferenceShelfStore.makeGroup(
            named: typed, coursesDirectoryURL: coursesDirectoryURL, thenMoving: nil, madeBy: maker
        )
        return made.group
    }

    /// New Group… chosen from inside a course's Move to Group submenu makes
    /// the group AND moves the course into it, as ONE change and so one
    /// step (#899 U4c-3): the teacher chose one command. A move the shelf
    /// rule refuses leaves the group made and says why, as it always did.
    static func makeGroup(
        named typed: String,
        coursesDirectoryURL: URL,
        thenMoving moving: Moving?,
        madeBy maker: UndoStepMaker
    ) -> MadeGroup {
        let name: String = ReferenceShelf.normalizedName(typed)
        var madeID: String = ""
        var moveRefusal: String? = nil
        var moved: Bool = false
        var fromTitle: String = ""
        var toTitle: String = ""
        let outcome: Outcome = ReferenceShelfStore.change(inCoursesDirectory: coursesDirectoryURL, madeBy: maker) { arrangement in
            if let problem = ReferenceShelf.nameProblem(typed, renaming: nil, arrangement: arrangement) {
                return problem.sentence
            }
            madeID = ReferenceShelf.newGroupID(avoiding: arrangement)
            arrangement.groups.append(ReferenceShelf.MadeGroup(id: madeID, name: name))
            if let moving {
                let before: [String: String] = arrangement.placements
                moveRefusal = ReferenceShelfStore.applyMove(
                    moving.entry, to: .made(madeID), entries: moving.entries,
                    in: &arrangement, fromTitle: &fromTitle, toTitle: &toTitle
                )
                moved = moveRefusal == nil && arrangement.placements != before
            }
            return nil
        }
        if let refusal = outcome.refusal {
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(asked: "make the group \"\(name)\"", sentence: refusal)
            )
            return MadeGroup(group: .failure(ReferenceShelfRefusal(sentence: refusal)), moveRefusal: nil)
        }
        ActivityTrail.note(.referenceGroupMade, "made the group \"\(name)\" on the Reference Courses shelf")
        var result: MadeGroup = MadeGroup(group: .success(madeID), moveRefusal: nil)
        if let moving {
            let course: String = "\(moving.entry.displayCode) (\(moving.entry.folderName))"
            if let moveRefusal {
                ActivityTrail.note(
                    .referenceGroupsNotChanged,
                    ReferenceShelfStore.notChangedLine(asked: "move \(course) to \"\(toTitle)\"", sentence: moveRefusal)
                )
                result.moveRefusal = ReferenceShelfRefusal(sentence: moveRefusal)
            } else if moved {
                ActivityTrail.note(
                    .referenceCourseMovedToAGroup, "moved \(course) from \"\(fromTitle)\" to \"\(toTitle)\""
                )
            }
        }
        ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        return result
    }

    /// Rename Group…: a made group, or the no-year group. A year group has
    /// no name of its own to change (Russell, 2026-11-12).
    static func renameGroup(
        _ place: ReferenceShelf.Place,
        to typed: String,
        coursesDirectoryURL: URL,
        madeBy maker: UndoStepMaker = ReferenceShelfStore.menu(ReferenceShelfStore.renameGroupAction)
    ) -> ReferenceShelfRefusal? {
        let name: String = ReferenceShelf.normalizedName(typed)
        var oldName: String = ""
        let outcome: Outcome = ReferenceShelfStore.change(inCoursesDirectory: coursesDirectoryURL, madeBy: maker) { arrangement in
            if let problem = ReferenceShelf.nameProblem(typed, renaming: place, arrangement: arrangement) {
                return problem.sentence
            }
            switch place {
            case .year:
                return ReferenceGroupWording.couldNotSaveGroups
            case .noYear:
                oldName = arrangement.noYearTitle
                // "Other" typed back is the default, and is kept as no name.
                if name == SchoolYear.otherGroupName {
                    arrangement.noYearGroupName = nil
                } else {
                    arrangement.noYearGroupName = name
                }
            case .made(let id):
                var renamed: [ReferenceShelf.MadeGroup] = []
                var found: Bool = false
                for group in arrangement.groups {
                    if group.id == id {
                        oldName = group.name
                        renamed.append(ReferenceShelf.MadeGroup(id: id, name: name))
                        found = true
                    } else {
                        renamed.append(group)
                    }
                }
                if !found {
                    return ReferenceGroupWording.couldNotSaveGroups
                }
                arrangement.groups = renamed
            }
            return nil
        }
        if let refusal = outcome.refusal {
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(asked: "rename a group to \"\(name)\"", sentence: refusal)
            )
            return ReferenceShelfRefusal(sentence: refusal)
        }
        if case .changed = outcome {
            var line: String = "renamed the group \"\(oldName)\" to \"\(name)\""
            if place == .noYear {
                line += " (the group for courses with no school year)"
            }
            ActivityTrail.note(.referenceGroupRenamed, line)
            ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        }
        return nil
    }

    /// The folders of the courses in a made group, read fresh, in name order.
    static func foldersInGroup(withID id: String, coursesDirectoryURL: URL) -> [String] {
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        return ReferenceShelfStore.foldersInGroup(withID: id, in: arrangement, coursesDirectoryURL: coursesDirectoryURL)
    }

    static func foldersInGroup(
        withID id: String, in arrangement: ReferenceShelf.Arrangement, coursesDirectoryURL: URL
    ) -> [String] {
        var folders: [String] = []
        for (folderName, placedIn) in arrangement.placements where placedIn == id {
            if ReferenceShelfStore.folderIsThere(folderName, inCoursesDirectory: coursesDirectoryURL) {
                folders.append(folderName)
            }
        }
        return folders.sorted()
    }

    /// Plans Remove Group's change to the shelf's file into the removal's
    /// own step, as ONE change (#1002): the group goes, with its courses'
    /// placements, and `archivedGroups` says which group each course's
    /// archive (`archiveNames`, by folder) was in. The caller holds the
    /// shelf's lock (`HeldLock`) until the step is made. Throws, with the
    /// sentence, when the file cannot be read or changed, and when the group
    /// no longer holds exactly the courses that were archived.
    static func planGroupRemoval(
        withID id: String,
        archiveNames: [String: String],
        coursesDirectoryURL: URL,
        into step: JournaledStep
    ) throws {
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        let decision: Decision = ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL) { arrangement in
            let heldNow: [String] = ReferenceShelfStore.foldersInGroup(
                withID: id, in: arrangement, coursesDirectoryURL: coursesDirectoryURL
            )
            guard let group = arrangement.group(withID: id), heldNow == archiveNames.keys.sorted() else {
                return ReferenceGroupWording.couldNotSaveGroups
            }
            ReferenceShelfStore.takeOut(group, from: &arrangement)
            for archiveName in archiveNames.values {
                arrangement.archivedGroups[archiveName] = group
            }
            return nil
        }
        switch decision {
        case .refused(let sentence):
            throw ReferenceShelfRefusal(sentence: sentence)
        case .unchanged:
            return
        case .write(let newData, let oldData, _):
            ReferenceShelfStore.planWrite(newData, over: oldData, at: fileURL, into: step)
        }
    }

    /// Plans a group's return from Archived into the restore's own step, as
    /// ONE change (#1002): the group with its own id and name, a placement
    /// for each course (`archiveNames`, by the folder it comes back in), and
    /// their `archivedGroups` entries gone. The caller holds the shelf's lock
    /// (`HeldLock`) until the step is made. Throws, with the sentence, when
    /// the file cannot be read or changed, and when one of the archives is no
    /// longer in that group.
    static func planGroupArrival(
        of group: ReferenceShelf.MadeGroup,
        archiveNames: [String: String],
        coursesDirectoryURL: URL,
        into step: JournaledStep
    ) throws {
        let decision: Decision = ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL) { arrangement in
            for archiveName in archiveNames.values where arrangement.archivedGroups[archiveName]?.id != group.id {
                return ReferenceGroupWording.couldNotSaveGroups
            }
            if arrangement.group(withID: group.id) == nil {
                arrangement.groups.append(group)
            }
            for (folderName, archiveName) in archiveNames {
                arrangement.keptPlacementEntries.removeValue(forKey: folderName)
                arrangement.placements[folderName] = group.id
                arrangement.archivedGroups.removeValue(forKey: archiveName)
            }
            return nil
        }
        switch decision {
        case .refused(let sentence):
            throw ReferenceShelfRefusal(sentence: sentence)
        case .unchanged:
            return
        case .write(let newData, let oldData, _):
            ReferenceShelfStore.planWrite(
                newData, over: oldData, at: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL), into: step
            )
        }
    }

    /// Takes a made group and every placement in it out of `arrangement`.
    private static func takeOut(_ group: ReferenceShelf.MadeGroup, from arrangement: inout ReferenceShelf.Arrangement) {
        var groups: [ReferenceShelf.MadeGroup] = []
        for kept in arrangement.groups where kept.id != group.id {
            groups.append(kept)
        }
        arrangement.groups = groups
        // An entry the reader left aside because it repeated this id goes
        // too, or the group would come back under that entry's name the next
        // time the file is read.
        var keptEntries: [Any] = []
        for entry in arrangement.keptGroupEntries {
            if let object = entry as? [String: Any], let keptID = object["id"] as? String, keptID == group.id {
                continue
            }
            keptEntries.append(entry)
        }
        arrangement.keptGroupEntries = keptEntries
        var placements: [String: String] = [:]
        for (folderName, placedIn) in arrangement.placements where placedIn != group.id {
            placements[folderName] = placedIn
        }
        arrangement.placements = placements
    }

    /// Move to Group ▸: puts one reference course in a made group, or back
    /// where its school year puts it (`.year` or `.noYear` for its own year;
    /// any other year is refused, since the year is Set School Year's). The
    /// shelf rule is asked of the target, ignoring the course itself.
    static func move(
        _ entry: ReferenceShelf.Entry,
        to target: ReferenceShelf.Place,
        coursesDirectoryURL: URL,
        entries: [ReferenceShelf.Entry],
        madeBy maker: UndoStepMaker = ReferenceShelfStore.menu(ReferenceShelfStore.moveToGroupAction)
    ) -> ReferenceShelfRefusal? {
        var fromTitle: String = ""
        var toTitle: String = ""
        let outcome: Outcome = ReferenceShelfStore.change(inCoursesDirectory: coursesDirectoryURL, madeBy: maker) { arrangement in
            return ReferenceShelfStore.applyMove(
                entry, to: target, entries: entries, in: &arrangement, fromTitle: &fromTitle, toTitle: &toTitle
            )
        }
        let course: String = "\(entry.displayCode) (\(entry.folderName))"
        if let refusal = outcome.refusal {
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(asked: "move \(course) to \"\(toTitle)\"", sentence: refusal)
            )
            return ReferenceShelfRefusal(sentence: refusal)
        }
        if case .changed = outcome {
            ActivityTrail.note(
                .referenceCourseMovedToAGroup, "moved \(course) from \"\(fromTitle)\" to \"\(toTitle)\""
            )
            ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        }
        return nil
    }

    /// Move to Group's decision, made on `arrangement`: the sentence to
    /// refuse with, or nil (moved, or already there). Sets the titles of
    /// where the course was and where it was asked to go.
    static func applyMove(
        _ entry: ReferenceShelf.Entry,
        to target: ReferenceShelf.Place,
        entries: [ReferenceShelf.Entry],
        in arrangement: inout ReferenceShelf.Arrangement,
        fromTitle: inout String,
        toTitle: inout String
    ) -> String? {
        let from: ReferenceShelf.Place = ReferenceShelf.place(
            ofFolder: entry.folderName, schoolYear: entry.schoolYear, in: arrangement
        )
        fromTitle = ReferenceShelf.title(of: from, in: arrangement)
        switch target {
        case .year, .noYear:
            if target != ReferenceShelf.Place.forYear(entry.schoolYear) {
                return ReferenceGroupWording.couldNotSaveGroups
            }
        case .made(let id):
            if arrangement.group(withID: id) == nil {
                return ReferenceGroupWording.couldNotSaveGroups
            }
        }
        toTitle = ReferenceShelf.title(of: target, in: arrangement)
        if from == target {
            return nil
        }
        let shelved: [ReferenceCourseRule.Shelved] = ReferenceShelfStore.shelved(entries, in: arrangement)
        if let trouble = ReferenceCourseRule.trouble(
            placing: entry.displayCode, in: target, named: toTitle, among: shelved, ignoring: entry.folderName
        ) {
            return trouble.sentence
        }
        if case .made(let id) = target {
            arrangement.placements[entry.folderName] = id
        } else {
            arrangement.placements.removeValue(forKey: entry.folderName)
        }
        return nil
    }

    /// Start the Groups Again: the way out of an arrangement that cannot be
    /// read. The file is MOVED aside, never deleted and never written over,
    /// under a dated name beside it (`reference-shelf.unreadable-<stamp>.json`,
    /// with `-2`, `-3`… when that name is taken), and the shelf is the year
    /// layout again with every control working. Refused for a file a NEWER
    /// Plantoir wrote, which an older one leaves exactly as it is, and does
    /// nothing at all to a file that can be read or is not there. Returns the
    /// name the file was kept under, or the refusal.
    ///
    /// The move aside is ONE step with no course (#899 U4c-3): one `move`
    /// (a folder standing at the path, its folder's move), planned and made
    /// through the door under the same lock.
    static func startAgain(
        coursesDirectoryURL: URL,
        at moment: Date = Date(),
        madeBy maker: UndoStepMaker = ReferenceShelfStore.menu(ReferenceShelfStore.startAgainAction)
    ) -> Result<String?, ReferenceShelfRefusal> {
        let internalURL: URL = coursesDirectoryURL.appendingPathComponent(".internal")
        let lock: HeldLock = HeldLock(on: internalURL)
        defer {
            lock.release()
        }
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        switch ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL) {
        case .absent, .read:
            return .success(nil)
        case .newer:
            let sentence: String = ReferenceGroupWording.arrangedByANewerPlantoir
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(asked: "start the groups again", sentence: sentence)
            )
            return .failure(ReferenceShelfRefusal(sentence: sentence))
        case .unreadable:
            break
        }
        let stamp: String = ArchiveStamp.text(for: moment)
        var attempt: Int = 1
        while attempt < 1000 {
            var keptName: String = "reference-shelf.unreadable-\(stamp).json"
            if attempt > 1 {
                keptName = "reference-shelf.unreadable-\(stamp)-\(attempt).json"
            }
            let keptURL: URL = internalURL.appendingPathComponent(keptName)
            if FileManager.default.fileExists(atPath: keptURL.path) {
                attempt += 1
                continue
            }
            do {
                // A move, which refuses a name that is there: an earlier
                // copy kept aside is never written over.
                let step: JournaledStep = JournaledStep(
                    workingFolder: coursesDirectoryURL.deletingLastPathComponent(), maker: maker
                )
                if step.move(fileURL, to: keptURL) || step.moveFolder(fileURL, to: keptURL) {
                    try step.make()
                } else {
                    // Nothing at the path can be read to name it in a step
                    // (no permission to read it): moved as it always was.
                    try FileManager.default.moveItem(at: fileURL, to: keptURL)
                }
            } catch {
                break
            }
            ActivityTrail.note(
                .referenceGroupsStartedAgain,
                "started the groups on the Reference Courses shelf again; the arrangement that could not be read "
                    + "was kept beside it as \(keptName)"
            )
            ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
            return .success(keptName)
        }
        let sentence: String = ReferenceGroupWording.couldNotSaveGroups
        ActivityTrail.note(
            .referenceGroupsNotChanged,
            ReferenceShelfStore.notChangedLine(asked: "start the groups again", sentence: sentence)
        )
        return .failure(ReferenceShelfRefusal(sentence: sentence))
    }

    // MARK: - What every door that lands a course does

    /// Where an arriving course goes: the made group it was given while
    /// that group still exists, else no placement at all (the kept entries
    /// cleared too), so a folder name freed by a removal never inherits the
    /// old course's group.
    static func placeArrival(of folderName: String, inMadeGroup id: String?, in arrangement: inout ReferenceShelf.Arrangement) {
        if let id, arrangement.group(withID: id) != nil {
            arrangement.placements[folderName] = id
        } else {
            arrangement.placements.removeValue(forKey: folderName)
            arrangement.keptPlacementEntries.removeValue(forKey: folderName)
        }
    }

    /// The line an arrival's placement that could not be written leaves.
    static func noteArrivalNotRecorded(of folderName: String, sentence: String) {
        ActivityTrail.note(
            .referenceGroupsNotChanged,
            ReferenceShelfStore.notChangedLine(asked: "record which group \(folderName) is in", sentence: sentence)
        )
    }

    /// Lands a reference course as ONE step (#899 U4c-9): the staged, already
    /// locked course taken in at `courses/<folderName>` (`takeInTree`, one
    /// rename that never replaces anything) and its arrival on the shelf
    /// (`placeArrival`, planned as the group changes plan theirs: one
    /// `editJSON` per changed member, `placements` by folder), together.
    /// The shelf is read inside its lock and the step is made before that
    /// lock is let go: the shelf's lock, then the list's, never the other
    /// way. The wizard's reference course (`ReferenceCreation.finish`) lands
    /// through here, and Keep a Copy for Reference and Import for Reference
    /// reuse it.
    ///
    /// No shelf file: the take-in alone, and no file made. A shelf that
    /// cannot be read: the take-in alone, and the shelf's line saying
    /// it was not changed; the course still lands. Throws, having changed nothing, when
    /// the door refuses (something already at the place); the staged folder
    /// is then still the caller's.
    static func landAsOneStep(
        stagedAt stagingURL: URL,
        folderName: String,
        inMadeGroup id: String?,
        coursesDirectoryURL: URL,
        maker: UndoStepMaker
    ) throws {
        let placeURL: URL = coursesDirectoryURL.appendingPathComponent(folderName, isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: folderName, courseDirectory: placeURL, section: nil, maker: maker, holds: "course"
        )
        // A folder with no `.internal` has no shelf to lock: the lock is
        // then nothing, and the file check below finds no file.
        let lock: HeldLock = HeldLock(on: coursesDirectoryURL.appendingPathComponent(".internal"))
        defer {
            lock.release()
        }

        var shelfWillChange: Bool = false
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        // A folder with no arrangement has no placement to clear, and no
        // group to put a course in: nothing to plan.
        if FileManager.default.fileExists(atPath: fileURL.path) {
            let decision: Decision = ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL) { arrangement in
                ReferenceShelfStore.placeArrival(of: folderName, inMadeGroup: id, in: &arrangement)
                return nil
            }
            switch decision {
            case .refused(let sentence):
                ReferenceShelfStore.noteArrivalNotRecorded(of: folderName, sentence: sentence)
            case .unchanged:
                break
            case .write(let newData, let oldData, _):
                ReferenceShelfStore.planWrite(newData, over: oldData, at: fileURL, into: step)
                shelfWillChange = true
            }
        }
        try step.takeInTree(from: stagingURL, at: placeURL)
        do {
            try step.make()
        } catch JournaledStepError.couldNotRecordTheStep where step.theListHadNoRoom {
            throw NoRoomToRecordTheStep()
        }
        if shelfWillChange {
            ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        }
    }

    /// Plans the forgetting of a course being REMOVED (Remove Course) into
    /// the removal's own step (#899 u7-3), so its folder name, freed by the
    /// step, carries no group to the next course given it, and Undo Remove
    /// Course puts its placement back with the folder. The same change as
    /// an arrival with no group (`placeArrival`), planned as an arrival
    /// plans its own (`landAsOneStep`): one `editJSON` per changed member,
    /// `placements` by folder. The caller holds the shelf's lock
    /// (`HeldLock`) from here until the step is made: the shelf's lock,
    /// then the list's. True when the shelf will change. No shelf file, or
    /// nothing placed: nothing planned. A shelf that cannot be read: nothing
    /// planned and the line an arrival leaves; the course is still removed.
    ///
    /// Remove Group never calls this: it plans every course and the group
    /// as one change (`planGroupRemoval`), since this decides from the file
    /// on disk and knows nothing of what a step already plans.
    /// `restoredFrom` is the archive a restored course comes out of: its
    /// `archivedGroups` entry goes in the same change (#1002).
    static func forgetRemoved(
        _ folderName: String, restoredFrom archiveName: String? = nil, coursesDirectoryURL: URL, into step: JournaledStep
    ) -> Bool {
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        if !FileManager.default.fileExists(atPath: fileURL.path) {
            return false
        }
        let decision: Decision = ReferenceShelfStore.decide(inCoursesDirectory: coursesDirectoryURL) { arrangement in
            ReferenceShelfStore.placeArrival(of: folderName, inMadeGroup: nil, in: &arrangement)
            if let archiveName {
                arrangement.archivedGroups.removeValue(forKey: archiveName)
            }
            return nil
        }
        switch decision {
        case .refused(let sentence):
            ReferenceShelfStore.noteArrivalNotRecorded(of: folderName, sentence: sentence)
            return false
        case .unchanged:
            return false
        case .write(let newData, let oldData, _):
            ReferenceShelfStore.planWrite(newData, over: oldData, at: fileURL, into: step)
            return true
        }
    }

    /// Plans a RESTORED course's arrival from Archived into the restore's
    /// own step (#899 u7-4): filed by its school year, as every arrival
    /// with no group, so Undo puts the shelf back with
    /// the folder. The same change, planned the same way, as a removed
    /// course's forgetting (`forgetRemoved(_:coursesDirectoryURL:into:)`);
    /// the caller holds the shelf's lock (`HeldLock`) until the step is
    /// made. True when the shelf will change.
    static func planArrival(
        of folderName: String, restoredFrom archiveName: String, coursesDirectoryURL: URL, into step: JournaledStep
    ) -> Bool {
        return ReferenceShelfStore.forgetRemoved(
            folderName, restoredFrom: archiveName, coursesDirectoryURL: coursesDirectoryURL, into: step
        )
    }

    // MARK: - Helpers

    /// The shelf rule's view of the courses, with each one's made group as
    /// `arrangement` says it.
    static func shelved(
        _ entries: [ReferenceShelf.Entry],
        in arrangement: ReferenceShelf.Arrangement
    ) -> [ReferenceCourseRule.Shelved] {
        var result: [ReferenceCourseRule.Shelved] = []
        for entry in entries {
            var madeGroupID: String?
            if case .made(let id) = ReferenceShelf.place(
                ofFolder: entry.folderName, schoolYear: entry.schoolYear, in: arrangement
            ) {
                madeGroupID = id
            }
            result.append(ReferenceCourseRule.Shelved(
                displayCode: entry.displayCode,
                schoolYear: entry.schoolYear,
                folderName: entry.folderName,
                madeGroupID: madeGroupID
            ))
        }
        return result
    }

    /// The shelf as the folder holds it NOW, whatever a window last listed:
    /// what the three doors ask about, and act on, when their own button is
    /// pressed (#1002). Another window, or the Finder, may have added or
    /// removed a course since.
    @MainActor
    static func shelvedOnDisk(
        inCoursesDirectory coursesDirectoryURL: URL,
        on day: CalendarDay = CalendarDay.today()
    ) -> [ReferenceCourseRule.Shelved] {
        var entries: [ReferenceShelf.Entry] = []
        for name in ReferenceShelfStore.folderNamesOnDisk(inCoursesDirectory: coursesDirectoryURL) {
            guard let course = ReferenceReplacer.courseOnTheShelf(
                folderName: name, coursesDirectoryURL: coursesDirectoryURL
            ) else {
                continue
            }
            entries.append(ReferenceShelf.Entry(
                folderName: name, displayCode: course.displayCode, schoolYear: course.schoolYear(on: day)
            ))
        }
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(
            inCoursesDirectory: coursesDirectoryURL
        ).arrangement
        return ReferenceShelfStore.shelved(entries, in: arrangement)
    }

    /// The names inside `courses` that a new course folder cannot take,
    /// hidden ones left out.
    static func folderNamesOnDisk(inCoursesDirectory coursesDirectoryURL: URL) -> [String] {
        let found: [String]? = try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)
        var names: [String] = []
        for name in found ?? [] {
            if !name.hasPrefix(".") {
                names.append(name)
            }
        }
        return names.sorted()
    }

    /// `shelved` with one course's made group changed.
    static func replacing(
        _ folderName: String,
        with madeGroupID: String?,
        in shelved: [ReferenceCourseRule.Shelved]
    ) -> [ReferenceCourseRule.Shelved] {
        var result: [ReferenceCourseRule.Shelved] = []
        for existing in shelved {
            if existing.folderName == folderName {
                result.append(ReferenceCourseRule.Shelved(
                    displayCode: existing.displayCode,
                    schoolYear: existing.schoolYear,
                    folderName: existing.folderName,
                    madeGroupID: madeGroupID
                ))
            } else {
                result.append(existing)
            }
        }
        return result
    }

    /// The trail line for a change that did not happen.
    static func notChangedLine(asked: String, sentence: String) -> String {
        return "did not \(asked) on the Reference Courses shelf: \(sentence)"
    }

    /// An exclusive lock on the folder, waiting for whoever holds it. -1
    /// when the folder cannot be opened, and the change goes ahead unlocked
    /// (the atomic write still keeps the file whole).
    static func takeLock(on folderURL: URL) -> Int32 {
        let folder: Int32 = folderURL.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_RDONLY | O_CLOEXEC)
        }
        if folder < 0 {
            return -1
        }
        var result: Int32 = flock(folder, LOCK_EX)
        while result != 0 && errno == EINTR {
            result = flock(folder, LOCK_EX)
        }
        return folder
    }

    static func releaseLock(_ folder: Int32) {
        if folder < 0 {
            return
        }
        flock(folder, LOCK_UN)
        close(folder)
    }
}

/// A group change the teacher asked for that did not happen, as the sentence
/// they read.
nonisolated struct ReferenceShelfRefusal: Error, Equatable {

    // MARK: - Stored properties

    let sentence: String
}

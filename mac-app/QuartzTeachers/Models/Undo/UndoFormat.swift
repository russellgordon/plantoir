import Foundation
import Synchronization

// The journal's lines, steps and ops, as `contracts/file-formats.json` →
// `undoJournal` describes them (#899, U1).
//
// **Every object here is OPEN.** A reader keeps a line, a step or an op it
// cannot fully read: it never drops it, never reuses its number, and never
// deletes what it might name. Lines are never rewritten, so "keeping" is the
// same as leaving the bytes where they are; what matters is that nothing a
// reader does not understand is treated as absent (the director's rulings 1
// and 2 on U1's review). So every decoder below is lenient: it never throws,
// and says instead whether what it read is readable by this version.

/// One line of the journal, as written.
nonisolated struct UndoEventLine: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The format's version: the number 1.
    var v: Int

    /// The step the event is about; for `cleared`, the highest step number
    /// in the journal when the clearing was written.
    var seq: Int

    /// One of `UndoEventKind`.
    var event: String

    /// When it was written: UTC, ISO 8601 to the second.
    var at: String?

    /// The whole step, on `begin` only.
    var step: UndoStep?

    /// Which process started the work, on `begin`, `undoing` and `redoing`.
    var process: UndoProcess?

    /// What a `failed`, `rolledBack` or `interrupted` ended: `begin`,
    /// `undoing` or `redoing`.
    var phase: String?

    /// A word, never page text.
    var reason: String?

    /// `interrupted`: the files left neither before nor after, inside the
    /// working folder; `filesReplacedByARestore`: the files a restore replaced. Paths,
    /// never content.
    var paths: [String]?

    /// `begin` of a step moved from the no-folder list onto a working
    /// folder's (#899 M5): `<the no-folder list's computer-id>/<its seq
    /// there>`, so a hand-over stopped before the no-folder list was cleared
    /// passes over a step already moved.
    var movedFrom: String?

    /// `scheduleRan` (#1071 D2): the label of the deploy set for later that
    /// has run, which the step named by `seq` set.
    var job: String?

    /// `undoing` and `undone` of an Undo of a section's first deploy
    /// (#1071 D4d): the one-page version that stands in for the class
    /// site, by the op's target. On `undoing` when it is known before the
    /// swap (Netlify's draft), on a second `undoing` written at the upload
    /// (Cloudflare Pages: a line that moves nothing, ignored by every
    /// reader's table of moves), and on `undone`.
    var stoodIn: [String: UndoJSON]?

    // MARK: - Initializer

    init(
        seq: Int,
        event: UndoEventKind,
        at moment: Date? = nil,
        step: UndoStep? = nil,
        process: UndoProcess? = nil,
        phase: UndoPhase? = nil,
        reason: String? = nil,
        paths: [String]? = nil,
        movedFrom: String? = nil,
        job: String? = nil,
        stoodIn: [String: UndoJSON]? = nil
    ) {
        self.v = UndoJournal.formatVersion
        self.seq = seq
        self.event = event.rawValue
        if let moment {
            self.at = UndoMoment.text(moment)
        }
        self.step = step
        self.process = process
        self.phase = phase?.rawValue
        self.reason = reason
        self.paths = paths
        self.movedFrom = movedFrom
        self.job = job
        self.stoodIn = stoodIn
    }

    // MARK: - Functions

    /// The line's bytes: one JSON object, keys sorted, no line feed inside.
    /// Readers never compare these bytes; the sorting is for a person
    /// reading a diff.
    func encoded() throws -> Data {
        let encoder: JSONEncoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let data: Data = try encoder.encode(self)
        for byte in data where byte == 0x0A {
            throw UndoJournalError.couldNotEncode
        }
        return data
    }

    /// The line typed, or nil when this version cannot read it. Lenient
    /// about what it can (a step's or an op's unknown fields are kept and
    /// marked); strict about the envelope (`v`, `event`, `seq`).
    static func decoded(from line: Data) -> UndoEventLine? {
        return UndoReadLine.read(line).event
    }
}

/// A line as read: its number whenever it has one, even when nothing else
/// of it can be read, so a newer version's step number is never reused.
nonisolated struct UndoReadLine: Sendable {

    // MARK: - Stored properties

    /// The line's `seq` when it holds a whole number there, whatever else.
    let seq: Int?

    /// When it says it was written, when it says so in a form this reads.
    let at: Date?

    /// The event, or nil: the line is not one this version can read.
    let event: UndoEventLine?

    /// For a line this version cannot read, and for a `begin` whose step it
    /// cannot read: every blob name its text holds (64 lower-case hex
    /// characters standing alone), so pruning keeps exactly what such a
    /// line could need (the director's ruling 5 on U1's second reviews).
    /// Empty for every line this version reads.
    var referencedBlobs: [String] = []

    // MARK: - Functions

    static func read(_ line: Data) -> UndoReadLine {
        guard let object = try? JSONSerialization.jsonObject(with: line) as? [String: Any] else {
            return UndoReadLine(seq: nil, at: nil, event: nil, referencedBlobs: blobNames(in: line))
        }
        let seq: Int? = wholeNumber(object["seq"])
        var at: Date? = nil
        if let text = object["at"] as? String {
            at = UndoMoment.date(text)
        }
        guard wholeNumber(object["v"]) == UndoJournal.formatVersion,
              let kindText = object["event"] as? String,
              let kind = UndoEventKind(rawValue: kindText),
              let seq else {
            return UndoReadLine(seq: seq, at: at, event: nil, referencedBlobs: blobNames(in: line))
        }
        if kind == .note {
            // Neutral: whatever else it carries, every reader passes over it.
            var note: UndoEventLine = UndoEventLine(seq: seq, event: .note)
            note.at = object["at"] as? String
            return UndoReadLine(seq: seq, at: at, event: note)
        }
        guard let event = try? JSONDecoder().decode(UndoEventLine.self, from: line) else {
            return UndoReadLine(seq: seq, at: at, event: nil, referencedBlobs: blobNames(in: line))
        }
        if kind == .begin {
            guard let step = event.step, step.seq == seq else {
                return UndoReadLine(seq: seq, at: at, event: nil, referencedBlobs: blobNames(in: line))
            }
            if !step.isReadable {
                return UndoReadLine(seq: seq, at: at, event: event, referencedBlobs: blobNames(in: line))
            }
        }
        if let phase = event.phase, UndoPhase(rawValue: phase) == nil {
            return UndoReadLine(seq: seq, at: at, event: nil, referencedBlobs: blobNames(in: line))
        }
        return UndoReadLine(seq: seq, at: at, event: event)
    }

    /// Every run of exactly 64 lower-case hexadecimal characters in the
    /// bytes, bounded by anything else: a blob name, wherever it sits.
    static func blobNames(in line: Data) -> [String] {
        var names: [String] = []
        var run: [UInt8] = []
        func endTheRun() {
            if run.count == 64 {
                let name: String = String(decoding: run, as: UTF8.self)
                if !names.contains(name) {
                    names.append(name)
                }
            }
            run = []
        }
        for byte in line {
            let isDigit: Bool = byte >= 0x30 && byte <= 0x39
            let isLowerHex: Bool = byte >= 0x61 && byte <= 0x66
            if isDigit || isLowerHex {
                run.append(byte)
            } else {
                endTheRun()
            }
        }
        endTheRun()
        return names
    }

    /// A JSON number that is a whole number (never a Boolean), or nil.
    static func wholeNumber(_ value: Any?) -> Int? {
        guard let number = value as? NSNumber else {
            return nil
        }
        if CFGetTypeID(number) == CFBooleanGetTypeID() {
            return nil
        }
        let double: Double = number.doubleValue
        if double.rounded() != double || double < 0 || double > 9_000_000_000_000_000 {
            return nil
        }
        return number.intValue
    }
}

/// The events a line can carry: the table of moves is `UndoFold.phase`.
nonisolated enum UndoEventKind: String, Sendable, CaseIterable {
    case begin
    case applied
    case rolledBack
    case interrupted
    case undoing
    case undone
    case redoing
    case redone
    case failed
    case dropped
    case pruned
    /// The whole list cleared: a refused Undo (ruling 13) and an interrupted
    /// step (the director's ruling 7 on U1's first reviews).
    case cleared
    /// A neutral line every reader passes over: it moves no step, is never a
    /// barrier, never stops deletion and never clears. Known to every reader
    /// from the first version, so a later version can record something an
    /// older reader must simply skip (the director's ruling 2 on U1's second
    /// reviews); U1 writes none outside the contract's cases and traces.
    case note
    /// Some of a step's files were replaced by a restore (#899): named in
    /// `paths`, never judged or written by recovery again; the step stays
    /// where it stands and its other files are judged as before.
    /// Named apart from the `setAside` op kind (U3b), which it is not.
    case filesReplacedByARestore
    /// A deploy set for later has run (#1071 D2, Round 9 Q4): the step that
    /// set it (`seq`, its job's label in `job`) leaves the list, nothing
    /// shown, when it is done and sets `scheduledDeploy:<job>`; ignored
    /// otherwise.
    case scheduleRan
}

/// What a `failed`, `rolledBack` or `interrupted` event ended.
nonisolated enum UndoPhase: String, Sendable {
    case begin
    case undoing
    case redoing
}

/// One thing the teacher did once: everything it changed, in order.
///
/// Open: only `seq`, `madeAt` and `ops` are required. A step with no
/// working folder (a preference, from U4) or no course is readable as long
/// as none of its ops needs a folder.
nonisolated struct UndoStep: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    var seq: Int

    /// When it was made, UTC. For display and the limits only: never a check
    /// of whether a file has changed since (ruling 4, W6).
    var madeAt: String

    var action: UndoAction?

    /// `menu`, `sheet`, `wizard` or `builtInAssistant:<conversation id>`;
    /// an open string, so another version's value is read and kept. An
    /// outside assistant's change is no step (#899 M7).
    var madeBy: String?

    var workingFolder: UndoWorkingFolder?

    var course: String?

    var section: Int?

    /// A, B or D (`undo.classes`, from U3).
    var actionClass: String?

    /// `section` or `course`.
    var holds: String?

    var ops: [UndoOp]

    /// The pages the command was asked for and found right already, so in no
    /// op (#1068, `undoJournal.stepKeys.foundRight`): a step left part way
    /// before this one no longer holds them (`UndoLaterChange`). Written only
    /// while such a step is in flight.
    var foundRight: [String]? = nil

    /// False when this version cannot read the whole step: then it is kept,
    /// and Undo and Redo are not available while it is at or above the head.
    /// Worked out when read; never written.
    var isReadable: Bool = true

    /// The `holds` values this version knows. A step carrying any other is
    /// one it cannot read: it would take the wrong lease, or none, to undo
    /// it (`undoJournal.stepKeys.holds`, the Fable sweep's T2). Absent is
    /// readable. `madeBy`, `class` and `action.key` are open: never checked.
    static let holdsThisVersionKnows: Set<String> = ["section", "course"]

    enum CodingKeys: String, CodingKey {
        case seq
        case madeAt
        case action
        case madeBy
        case workingFolder
        case course
        case section
        case actionClass = "class"
        case holds
        case ops
        case foundRight
    }

    // MARK: - Initializer

    init(
        seq: Int,
        madeAt: String,
        action: UndoAction?,
        madeBy: String?,
        workingFolder: UndoWorkingFolder?,
        course: String?,
        section: Int?,
        actionClass: String?,
        holds: String?,
        ops: [UndoOp]
    ) {
        self.seq = seq
        self.madeAt = madeAt
        self.action = action
        self.madeBy = madeBy
        self.workingFolder = workingFolder
        self.course = course
        self.section = section
        self.actionClass = actionClass
        self.holds = holds
        self.ops = ops
    }

    /// Never throws for a step it cannot read; marks it instead. Throws only
    /// when there is no object at all, or no number.
    init(from decoder: Decoder) throws {
        let container: KeyedDecodingContainer<CodingKeys> = try decoder.container(keyedBy: CodingKeys.self)
        seq = try container.decode(Int.self, forKey: .seq)
        var readable: Bool = true
        let made: String? = UndoLenient.string(container, .madeAt, &readable)
        madeAt = made ?? ""
        if made == nil || UndoMoment.date(madeAt) == nil {
            readable = false
        }
        action = UndoLenient.value(UndoAction.self, container, .action, &readable)
        madeBy = UndoLenient.string(container, .madeBy, &readable)
        workingFolder = UndoLenient.value(UndoWorkingFolder.self, container, .workingFolder, &readable)
        course = UndoLenient.string(container, .course, &readable)
        section = UndoLenient.int(container, .section, &readable)
        actionClass = UndoLenient.string(container, .actionClass, &readable)
        holds = UndoLenient.string(container, .holds, &readable)
        if let given = holds, !UndoStep.holdsThisVersionKnows.contains(given) {
            readable = false
        }
        if let decoded = try? container.decode([UndoOp].self, forKey: .ops) {
            ops = decoded
        } else {
            ops = []
            readable = false
        }
        // Never makes the step unreadable: nothing of the step itself is in it.
        foundRight = try? container.decodeIfPresent([String].self, forKey: .foundRight)
        var needsAFolder: Bool = false
        for op in ops {
            if !op.isReadable {
                readable = false
            }
            if !op.pathsNamed.isEmpty {
                needsAFolder = true
            }
        }
        if needsAFolder && workingFolder == nil {
            readable = false
        }
        if !UndoStep.wholeOpsStandAlone(ops) {
            readable = false
        }
        isReadable = readable
    }

    /// A move's places, a tree's folder and everything in it, and an
    /// external op's target are named by no other op of the step (U2). Such
    /// an op is checked and changed as a whole against the disk as it is,
    /// never against what an earlier op of the same step would leave, so a
    /// step where two ops share a place is one this version cannot read: it
    /// is a barrier, never undone in a guessed order.
    static func wholeOpsStandAlone(_ ops: [UndoOp]) -> Bool {
        var index: Int = 0
        while index < ops.count {
            let op: UndoOp = ops[index]
            // A `replaceContents` names its course folder and everything
            // inside it, as a tree op does (#899 u7-5a).
            if op.isWhole || op.knownKind == .replaceContents {
                var other: Int = 0
                while other < ops.count {
                    // u7-7a: a replacement pair, a removeTree immediately
                    // followed by a createTree at the same path, is one
                    // place judged and moved as one (opKinds.wholeOps'
                    // second exception). Only its two ops may share it.
                    if (other == index + 1 && UndoOp.isReplacementPair(op, ops[other]))
                        || (index == other + 1 && UndoOp.isReplacementPair(ops[other], op)) {
                        other += 1
                        continue
                    }
                    if other != index {
                        let second: UndoOp = ops[other]
                        if let target = op.target, second.target == target {
                            return false
                        }
                        // U4b: an edit inside what a move moved, named at its
                        // new place and written after it, is the one op that
                        // may share a move's place (opKinds.wholeOps' order).
                        if other > index && UndoOp.moveCarries(op, second) {
                            other += 1
                            continue
                        }
                        for mine in op.pathsNamed {
                            for theirs in second.pathsNamed where UndoOp.placesOverlap(mine, theirs) {
                                return false
                            }
                        }
                    }
                    other += 1
                }
            }
            index += 1
        }
        return true
    }

    func encode(to encoder: Encoder) throws {
        var container: KeyedEncodingContainer<CodingKeys> = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(seq, forKey: .seq)
        try container.encode(madeAt, forKey: .madeAt)
        try container.encodeIfPresent(action, forKey: .action)
        try container.encodeIfPresent(madeBy, forKey: .madeBy)
        try container.encodeIfPresent(workingFolder, forKey: .workingFolder)
        try container.encodeIfPresent(course, forKey: .course)
        try container.encodeIfPresent(section, forKey: .section)
        try container.encodeIfPresent(actionClass, forKey: .actionClass)
        try container.encodeIfPresent(holds, forKey: .holds)
        try container.encode(ops, forKey: .ops)
        try container.encodeIfPresent(foundRight, forKey: .foundRight)
    }
}

/// A step's name, as data.
nonisolated struct UndoAction: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    var key: String

    var arguments: [String: String]
}

/// Which working folder a step was made in.
nonisolated struct UndoWorkingFolder: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The folder's own identifier (`courses/.internal/folder-id`), lower case.
    var id: String

    /// Where it was, canonical, when the step was made.
    var pathAtTheTime: String
}

/// The process that started a piece of work.
nonisolated struct UndoProcess: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// For a person reading the file. Never compared.
    var host: String

    var pid: Int32

    /// The name the process table reports.
    var name: String

    /// When it started, as `ProcessLiveness.startTimeText` writes it.
    var started: String

    // MARK: - Functions

    /// This process.
    static func current() -> UndoProcess {
        let pid: Int32 = getpid()
        var name: String = ProcessInfo.processInfo.processName
        var started: String = ""
        let table: ProcessLiveness.TableAnswer = ProcessLiveness.askTheProcessTable(pid: pid)
        if case .found(let tableName, _, let startTime) = table {
            if !tableName.isEmpty {
                name = tableName
            }
            started = startTime
        }
        return UndoProcess(host: UndoProcess.hostName(), pid: pid, name: name, started: started)
    }

    /// The work leases' liveness rule.
    @Sendable static func isStillRunning(_ process: UndoProcess) -> Bool {
        return ProcessLiveness.ownerIsAlive(
            pid: process.pid,
            recordedName: process.name,
            recordedStart: process.started
        )
    }

    /// The host name from the kernel, which answers at once.
    static func hostName() -> String {
        var buffer: [CChar] = [CChar](repeating: 0, count: 256)
        if gethostname(&buffer, buffer.count) != 0 {
            return ""
        }
        var bytes: [UInt8] = []
        for character in buffer {
            if character == 0 {
                break
            }
            bytes.append(UInt8(bitPattern: character))
        }
        return String(decoding: bytes, as: UTF8.self)
    }
}

/// One thing a step changed, recorded so it can be checked and reversed.
///
/// Open: `kind` is the only key every op has. An op inside a working folder
/// has `path` (a `move` has `from` and `to` instead); one that needs content
/// from the journal names every blob in `blobs`, whatever its kind, so a
/// pruner that cannot read the op still keeps what it needs. U1 wrote
/// `writeFile` and `editLine` and recorded `recompute`; U2 defines
/// `replaceText`, `editJSON`, `move`, `createTree`, `removeTree` and
/// `external`, U5a `trash` and U5d `storeHeld` (`undoJournal.opKinds`).
/// An op this version cannot read makes its step unreadable; it is never
/// guessed at.
nonisolated struct UndoOp: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    var kind: String

    /// Inside the working folder (relative to the folder that holds
    /// `courses/`), forward slashes, as the file system spells it.
    var path: String?

    /// Every blob this op needs from `content/`.
    var blobs: [String]?

    /// `writeFile`: the whole file's SHA-256 before and after, nil for none.
    var beforeSha: String?
    var afterSha: String?

    /// `writeFile` that makes or removes its file (#961): the file's
    /// permissions, as `UndoFilePermissions` spells them, so an Undo or a
    /// Redo that writes it back where nothing is gives it the ones it had.
    /// Nil for the plain ones (644). A file written over keeps its own.
    var permissions: String?

    /// `editLine`: the key, and its entry before and after. `replaceText`:
    /// the hunk's text before and after.
    var key: String?
    var before: String?
    var after: String?

    /// `editLine`: the key of the entry before this one.
    var afterKey: String?

    /// `editLine`: the step gave the page its front matter.
    var createdTheBlock: Bool?

    /// `recompute`: the maintainer, and for which section.
    var maintainer: String?
    var section: Int?

    /// `replaceText`: the text either side of the hunk, kept as it was.
    var contextBefore: String?
    var contextAfter: String?

    /// `editJSON`: the members to walk, from the top-level object down.
    var keyPath: [String]?

    /// `editJSON` and `external`: the value before and after, any JSON. Nil
    /// is "no such member" (or "not set"); `.null` is JSON's null.
    var valueBefore: UndoJSON?
    var valueAfter: UndoJSON?

    /// `move`: where the item was and where it went.
    var from: String?
    var to: String?

    /// `move` of a file: its SHA-256. Never a blob: the file itself is
    /// what moves.
    var sha: String?

    /// `move` of a folder, `createTree` and `removeTree`: the SHA-256 of
    /// the folder's listing (`UndoTreeListing`).
    var listingSha: String?

    /// `external`: what outside the working folder it changed.
    var target: String?

    /// `trash` (#899 U5a): where the Trash put the file, an absolute path
    /// outside the working folder, exactly as the trash call gave it back.
    var resultingPath: String?

    /// `trash`: which file it was (`UndoFileIdentity`), read just before
    /// the trash call.
    var identity: UndoFileIdentity?

    /// `removeTree` and `createTree` (#899 u7-2): the zip that holds the
    /// folder's content in place of the list's blobs (`UndoHeldBy`).
    var heldBy: UndoHeldBy?

    /// `replaceContents` (#899 u7-5a): the zip and listing of the course's
    /// contents before the step, written under `before`.
    var contentsBefore: UndoContentsSide?

    /// `replaceContents`: the zip and listing of the contents after it,
    /// written under `after`.
    var contentsAfter: UndoContentsSide?

    /// `replaceContents`: what the safety archive leaves out, held in a zip
    /// in the held place (u7-3's `heldBy.leftOut`, on the before side).
    var leftOut: UndoHeldLeftOut?

    /// `replaceContents`: Plantoir's add-ons the safety archive leaves out,
    /// by id (u7-3's `heldBy.addOns`, on the before side).
    var addOns: [String]?

    /// `replaceContents` at a section's own folder (#899 u7-6b-1): the
    /// section's files outside its folder that a restore of it brings back,
    /// as paths inside the working folder, written under `outside`.
    var outside: [String]?

    /// `storeHeld` (#899 U5d): the 785 store's folder, relative to the
    /// working folder (`SharedMediaStore.storeRelativePath`).
    var store: String?

    /// `storeHeld`: the hold's list in the store's `lists` folder,
    /// `undo-<computer id>-<seq>.json`.
    var listName: String?

    /// `external` on a `website:` target (#1071 D2): when the version live
    /// before the deploy was made (Netlify only), UTC, ISO 8601.
    var beforeCreated: String?

    /// `folderDeploy` (#1071 D2): the folder the deploy copied the website
    /// into, an absolute path outside every working folder.
    var destination: String?

    /// `folderDeploy`: where the files the deploy replaced or removed are
    /// kept, inside the working folder, in the held place.
    var keptIn: String?

    /// `folderDeploy`: every file kept in `keptIn`, by its path inside the
    /// destination, and its SHA-256.
    var keptFiles: [String: String]?

    /// `folderDeploy`: every file the deploy wrote, by its path inside the
    /// destination, and its SHA-256.
    var written: [String: String]?

    /// `folderDeploy`: what the deploy added, files then folders deepest
    /// first, as `deploy.sh` printed them (D1).
    var added: [String]?

    /// False when this version cannot read the op. Never written.
    var isReadable: Bool = true

    /// The `recompute` maintainers this version can run. Any other makes the
    /// op unreadable (`undoJournal.opKinds.recompute`).
    static let maintainersThisVersionKnows: Set<String> = ["sectionFrontPage"]

    /// The `external` targets this version can read and write, by the part
    /// before the first colon: `preference:<name>` is one of the app's own
    /// preferences; `scheduledDeploy:<label>` (U3b) is a deploy set for
    /// later, its LaunchAgent and the script it runs. Any other makes the op
    /// unreadable.
    static let externalTargetsThisVersionKnows: Set<String> = ["preference", UndoOp.scheduledDeployFamily, UndoDeployStep.family]

    /// The family of a deploy set for later (`scheduledDeploy:<label>`).
    static let scheduledDeployFamily: String = "scheduledDeploy"

    enum CodingKeys: String, CodingKey {
        case kind
        case path
        case blobs
        case beforeSha
        case afterSha
        case permissions
        case key
        case before
        case after
        case afterKey
        case createdTheBlock
        case maintainer
        case section
        case contextBefore
        case contextAfter
        case keyPath
        case from
        case to
        case sha
        case listingSha
        case target
        case resultingPath
        case identity
        case store
        case listName
        case heldBy
        case leftOut
        case addOns
        case outside
        case beforeCreated
        case destination
        case keptIn
        case keptFiles
        case written
        case added
        // Read only to say the op cannot be read: a later piece's meaning.
        case element
    }

    // MARK: - Initializer

    init(kind: String, path: String?) {
        self.kind = kind
        self.path = path
    }

    /// Never throws: an op that is not an object, or that this version
    /// cannot read, comes back marked unreadable.
    init(from decoder: Decoder) throws {
        guard let container = try? decoder.container(keyedBy: CodingKeys.self) else {
            kind = ""
            isReadable = false
            return
        }
        var readable: Bool = true
        kind = UndoLenient.string(container, .kind, &readable) ?? ""
        path = UndoLenient.string(container, .path, &readable)
        blobs = UndoLenient.value([String].self, container, .blobs, &readable)
        beforeSha = UndoLenient.string(container, .beforeSha, &readable)
        afterSha = UndoLenient.string(container, .afterSha, &readable)
        // `permissions` (#961): read on a `writeFile` alone.
        if container.contains(.permissions) {
            permissions = UndoLenient.string(container, .permissions, &readable)
            if kind != UndoOpKind.writeFile.rawValue || UndoFilePermissions.mode(of: permissions) == nil {
                readable = false
            }
        }
        key = UndoLenient.string(container, .key, &readable)
        let valuesAreJSON: Bool = kind == UndoOpKind.editJSON.rawValue || kind == UndoOpKind.external.rawValue
        let replacesContents: Bool = kind == UndoOpKind.replaceContents.rawValue
        if replacesContents {
            // `replaceContents` (#899 u7-5a): each side an object of exactly
            // its four keys; anything else makes the op unreadable.
            contentsBefore = UndoOp.contentsSide(container, .before, &readable)
            contentsAfter = UndoOp.contentsSide(container, .after, &readable)
        } else if valuesAreJSON {
            // Any JSON, null included: a member that is there holding null
            // is not a member that is absent.
            valueBefore = UndoLenient.json(container, .before, &readable)
            valueAfter = UndoLenient.json(container, .after, &readable)
        } else {
            before = UndoLenient.string(container, .before, &readable)
            after = UndoLenient.string(container, .after, &readable)
        }
        afterKey = UndoLenient.string(container, .afterKey, &readable)
        createdTheBlock = UndoLenient.value(Bool.self, container, .createdTheBlock, &readable)
        maintainer = UndoLenient.string(container, .maintainer, &readable)
        section = UndoLenient.int(container, .section, &readable)
        contextBefore = UndoLenient.string(container, .contextBefore, &readable)
        contextAfter = UndoLenient.string(container, .contextAfter, &readable)
        keyPath = UndoLenient.value([String].self, container, .keyPath, &readable)
        from = UndoLenient.string(container, .from, &readable)
        to = UndoLenient.string(container, .to, &readable)
        sha = UndoLenient.string(container, .sha, &readable)
        listingSha = UndoLenient.string(container, .listingSha, &readable)
        target = UndoLenient.string(container, .target, &readable)
        resultingPath = UndoLenient.string(container, .resultingPath, &readable)
        identity = UndoLenient.value(UndoFileIdentity.self, container, .identity, &readable)
        store = UndoLenient.string(container, .store, &readable)
        listName = UndoLenient.string(container, .listName, &readable)
        // `heldBy` (#899 u7-2): a tree's content held by a zip, read on a
        // `removeTree` and a `createTree` alone.
        let treeKind: Bool = kind == UndoOpKind.removeTree.rawValue || kind == UndoOpKind.createTree.rawValue
        if container.contains(.heldBy) {
            if treeKind {
                heldBy = UndoLenient.value(UndoHeldBy.self, container, .heldBy, &readable)
                if heldBy == nil {
                    readable = false
                }
            } else {
                readable = false
            }
        }
        // `element` (editJSON) is the reserved shape's key for a meaning a
        // later piece settles: an op carrying it is one this version cannot
        // undo by its own rule, so it is one it cannot read
        // (`undoJournal.unknown.keys`).
        if container.contains(.element) && kind == UndoOpKind.editJSON.rawValue {
            readable = false
        }
        // `leftOut` and `addOns` (#899 u7-5a): read on a `replaceContents`
        // alone.
        if container.contains(.leftOut) || container.contains(.addOns) {
            if replacesContents {
                leftOut = UndoLenient.value(UndoHeldLeftOut.self, container, .leftOut, &readable)
                addOns = UndoLenient.value([String].self, container, .addOns, &readable)
                if container.contains(.leftOut) && leftOut == nil {
                    readable = false
                }
            } else {
                readable = false
            }
        }
        // `outside` (#899 u7-6b-1): read on a `replaceContents` alone.
        if container.contains(.outside) {
            if replacesContents {
                outside = UndoLenient.value([String].self, container, .outside, &readable)
                if outside == nil {
                    readable = false
                }
            } else {
                readable = false
            }
        }
        // `beforeCreated` (#1071 D2): on an `external` op alone; the
        // folder deploy's keys on a `folderDeploy` alone.
        if container.contains(.beforeCreated) {
            if kind == UndoOpKind.external.rawValue {
                beforeCreated = UndoLenient.string(container, .beforeCreated, &readable)
            } else {
                readable = false
            }
        }
        let foldersKeys: [CodingKeys] = [.destination, .keptIn, .keptFiles, .written, .added]
        for folderKey in foldersKeys where container.contains(folderKey) {
            // A GitHub Pages leg keeps what it replaced too (#669): which
            // web host may carry `keptIn` is `UndoDeployStep.shapeIsKnown`'s.
            if folderKey == .keptIn && kind == UndoOpKind.external.rawValue {
                keptIn = UndoLenient.string(container, .keptIn, &readable)
            } else if kind != UndoOpKind.folderDeploy.rawValue {
                readable = false
            }
        }
        if kind == UndoOpKind.folderDeploy.rawValue {
            destination = UndoLenient.string(container, .destination, &readable)
            keptIn = UndoLenient.string(container, .keptIn, &readable)
            keptFiles = UndoLenient.value([String: String].self, container, .keptFiles, &readable)
            written = UndoLenient.value([String: String].self, container, .written, &readable)
            added = UndoLenient.value([String].self, container, .added, &readable)
        }
        isReadable = readable && UndoOp.shapeIsKnown(self)
    }

    /// One side of a `replaceContents`: nil, and the op unreadable, unless
    /// it is an object of exactly `UndoContentsSide.keys`, each readable.
    static func contentsSide(
        _ container: KeyedDecodingContainer<CodingKeys>, _ key: CodingKeys, _ readable: inout Bool
    ) -> UndoContentsSide? {
        guard let members = try? container.nestedContainer(keyedBy: UndoAnyKey.self, forKey: key) else {
            readable = false
            return nil
        }
        var names: Set<String> = []
        for member in members.allKeys {
            names.insert(member.stringValue)
        }
        guard names == UndoContentsSide.keys, let side = try? container.decode(UndoContentsSide.self, forKey: key) else {
            readable = false
            return nil
        }
        return side
    }

    func encode(to encoder: Encoder) throws {
        var container: KeyedEncodingContainer<CodingKeys> = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(kind, forKey: .kind)
        try container.encodeIfPresent(path, forKey: .path)
        try container.encodeIfPresent(blobs, forKey: .blobs)
        try container.encodeIfPresent(beforeSha, forKey: .beforeSha)
        try container.encodeIfPresent(afterSha, forKey: .afterSha)
        try container.encodeIfPresent(permissions, forKey: .permissions)
        try container.encodeIfPresent(key, forKey: .key)
        if let contentsBefore {
            try container.encode(contentsBefore, forKey: .before)
        } else if let valueBefore {
            try container.encode(valueBefore, forKey: .before)
        } else {
            try container.encodeIfPresent(before, forKey: .before)
        }
        if let contentsAfter {
            try container.encode(contentsAfter, forKey: .after)
        } else if let valueAfter {
            try container.encode(valueAfter, forKey: .after)
        } else {
            try container.encodeIfPresent(after, forKey: .after)
        }
        try container.encodeIfPresent(afterKey, forKey: .afterKey)
        try container.encodeIfPresent(createdTheBlock, forKey: .createdTheBlock)
        try container.encodeIfPresent(maintainer, forKey: .maintainer)
        try container.encodeIfPresent(section, forKey: .section)
        try container.encodeIfPresent(contextBefore, forKey: .contextBefore)
        try container.encodeIfPresent(contextAfter, forKey: .contextAfter)
        try container.encodeIfPresent(keyPath, forKey: .keyPath)
        try container.encodeIfPresent(from, forKey: .from)
        try container.encodeIfPresent(to, forKey: .to)
        try container.encodeIfPresent(sha, forKey: .sha)
        try container.encodeIfPresent(listingSha, forKey: .listingSha)
        try container.encodeIfPresent(target, forKey: .target)
        try container.encodeIfPresent(resultingPath, forKey: .resultingPath)
        try container.encodeIfPresent(identity, forKey: .identity)
        try container.encodeIfPresent(store, forKey: .store)
        try container.encodeIfPresent(listName, forKey: .listName)
        try container.encodeIfPresent(heldBy, forKey: .heldBy)
        try container.encodeIfPresent(leftOut, forKey: .leftOut)
        try container.encodeIfPresent(addOns, forKey: .addOns)
        try container.encodeIfPresent(outside, forKey: .outside)
        try container.encodeIfPresent(beforeCreated, forKey: .beforeCreated)
        try container.encodeIfPresent(destination, forKey: .destination)
        try container.encodeIfPresent(keptIn, forKey: .keptIn)
        try container.encodeIfPresent(keptFiles, forKey: .keptFiles)
        try container.encodeIfPresent(written, forKey: .written)
        try container.encodeIfPresent(added, forKey: .added)
    }

    // MARK: - Computed properties

    var knownKind: UndoOpKind? {
        if !isReadable {
            return nil
        }
        return UndoOpKind(rawValue: kind)
    }

    /// Every blob the op names, from `blobs`, its two hashes and its
    /// listing.
    var namedBlobs: [String] {
        var names: [String] = []
        for name in blobs ?? [] {
            names.append(name)
        }
        if let beforeSha {
            names.append(beforeSha)
        }
        if let afterSha {
            names.append(afterSha)
        }
        // A moved folder's listing is never a blob: the folder itself is
        // what moves (opKinds.move). Found by the first folder moved through
        // the door (U4b).
        let isAMove: Bool = knownKind == .move || knownKind == .moveApart || knownKind == .setAside
        if let listingSha, !isAMove, !names.contains(listingSha) {
            names.append(listingSha)
        }
        return names
    }

    /// Every path inside the working folder the op names: its `path`, or a
    /// move's `from` and `to`. Empty for an `external` op.
    var pathsNamed: [String] {
        var paths: [String] = []
        if let path {
            paths.append(path)
        }
        if let from {
            paths.append(from)
        }
        if let to {
            paths.append(to)
        }
        // A section's files outside its folder (#899 u7-6b-1).
        for place in outside ?? [] {
            paths.append(place)
        }
        return paths
    }

    /// The name recovery and a refusal use for this op's place: its path, a
    /// move's `from`, or an external op's target.
    var placeName: String {
        if let path {
            return path
        }
        if let from {
            return from
        }
        return target ?? kind
    }

    /// Where a teacher finds the item a step names now, going this way: a
    /// `move`'s `to` before it is undone and its `from` before it is redone
    /// (U4b: a refused Undo of a rename names the renamed folder, never the
    /// place it had before the step); `placeName` for every other op.
    func placeAsFound(going direction: UndoDirection) -> String {
        if knownKind == .move, let from, let to {
            return direction == .backward ? to : from
        }
        return placeName
    }

    /// A move, a tree or an external op: checked and changed as a whole, on
    /// its own, never folded into another op's file (`UndoStep`'s rule that
    /// no other op of the step names its places).
    var isWhole: Bool {
        guard let kind = knownKind else {
            return false
        }
        return kind == .move || kind == .moveApart || kind == .setAside || kind == .createTree || kind == .removeTree
            || kind == .external || kind == .trash || kind == .folderDeploy
    }

    /// Whether an undo or a redo that finds this op changed since leaves it
    /// where it is and goes on with the rest of the step, reporting it
    /// (`moveApart`, `setAside`, and an `external` op on a scheduled deploy:
    /// the rollover's records, its leftovers and the schedule it removed,
    /// U3b). Making the
    /// step never leaves one apart: a step is made whole or not at all.
    var standsApart: Bool {
        guard let kind = knownKind else {
            return false
        }
        if kind == .moveApart || kind == .setAside {
            return true
        }
        if kind == .external, let target = target {
            return target.hasPrefix(UndoOp.scheduledDeployFamily + ":")
        }
        return false
    }

    /// Whether this is a rollover's change to a course's custom domains,
    /// which goes with the step's website records (#957): an undo or a redo
    /// that leaves those where they are leaves this too, so a domain never
    /// goes back while the section still uses the new website. The contract:
    /// `subjectMenus.rollOverSheet.customDomain.oneStep`.
    var goesWithTheWebsiteRecords: Bool {
        return knownKind == .editJSON && keyPath?.first == RollOverCustomDomain.settingKey
    }

    // MARK: - Functions

    static func writeFile(path: String, beforeSha: String?, afterSha: String?, permissions: String? = nil) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.writeFile.rawValue, path: path)
        op.beforeSha = beforeSha
        op.afterSha = afterSha
        op.permissions = permissions
        var named: [String] = []
        if let beforeSha {
            named.append(beforeSha)
        }
        if let afterSha {
            named.append(afterSha)
        }
        op.blobs = named
        return op
    }

    static func editLine(
        path: String,
        key: String,
        before: String?,
        after: String?,
        afterKey: String?,
        createdTheBlock: Bool
    ) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.editLine.rawValue, path: path)
        op.key = key
        op.before = before
        op.after = after
        op.afterKey = afterKey
        if createdTheBlock {
            op.createdTheBlock = true
        }
        return op
    }

    static func recompute(path: String, maintainer: String, section: Int?) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.recompute.rawValue, path: path)
        op.maintainer = maintainer
        op.section = section
        return op
    }

    static func replaceText(
        path: String,
        before: String,
        after: String,
        contextBefore: String,
        contextAfter: String
    ) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.replaceText.rawValue, path: path)
        op.before = before
        op.after = after
        op.contextBefore = contextBefore
        op.contextAfter = contextAfter
        return op
    }

    static func editJSON(path: String, keyPath: [String], before: UndoJSON?, after: UndoJSON?) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.editJSON.rawValue, path: path)
        op.keyPath = keyPath
        op.valueBefore = before
        op.valueAfter = after
        return op
    }

    static func moveFile(from: String, to: String, sha: String) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.move.rawValue, path: nil)
        op.from = from
        op.to = to
        op.sha = sha
        return op
    }

    /// A file moved that stands apart from its step (`moveApart`).
    static func moveFileApart(from: String, to: String, sha: String) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.moveApart.rawValue, path: nil)
        op.from = from
        op.to = to
        op.sha = sha
        return op
    }

    /// A leftover file set aside, standing apart from its step on its own
    /// (`setAside`).
    static func setFileAside(from: String, to: String, sha: String) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.setAside.rawValue, path: nil)
        op.from = from
        op.to = to
        op.sha = sha
        return op
    }

    static func moveFolder(from: String, to: String, listingSha: String) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.move.rawValue, path: nil)
        op.from = from
        op.to = to
        op.listingSha = listingSha
        return op
    }

    /// `createTree` or `removeTree`: blobs are the listing's and every
    /// file's content, so the tree can be made again.
    static func tree(_ kind: UndoOpKind, path: String, listing: UndoTreeListing) -> UndoOp {
        var op: UndoOp = UndoOp(kind: kind.rawValue, path: path)
        op.listingSha = listing.sha
        var names: [String] = [listing.sha]
        for file in listing.files where !names.contains(file.sha) {
            names.append(file.sha)
        }
        op.blobs = names
        return op
    }

    /// A FILE moved to the Trash (#899 U5a): `path` inside the working
    /// folder, `resultingPath` where the Trash put it, and the file's
    /// identity read just before the call.
    static func trash(path: String, resultingPath: String, identity: UndoFileIdentity) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.trash.rawValue, path: path)
        op.resultingPath = resultingPath
        op.identity = identity
        return op
    }

    /// Pictures of the 785 store held for the step (#899 U5d): the store's
    /// folder inside the working folder, and the hold's list name.
    static func storeHeld(store: String, listName: String) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.storeHeld.rawValue, path: nil)
        op.store = store
        op.listName = listName
        return op
    }

    static func external(target: String, before: UndoJSON?, after: UndoJSON?) -> UndoOp {
        var op: UndoOp = UndoOp(kind: UndoOpKind.external.rawValue, path: nil)
        op.target = target
        op.valueBefore = before
        op.valueAfter = after
        return op
    }

    /// Whether an op read from the journal has a shape this version can act
    /// on: a known kind, safe paths, and the fields that kind needs.
    static func shapeIsKnown(_ op: UndoOp) -> Bool {
        guard let kind = UndoOpKind(rawValue: op.kind) else {
            return false
        }
        for name in op.namedBlobs where !UndoOp.isBlobName(name) {
            return false
        }
        if let sha = op.sha, !UndoOp.isBlobName(sha) {
            return false
        }
        switch kind {
        case .move, .moveApart, .setAside:
            // No `path`: `from` and `to` follow path's rules, differ, and
            // neither holds the other. Exactly one of a file's `sha` and a
            // folder's `listingSha`.
            guard op.path == nil, let from = op.from, let to = op.to else {
                return false
            }
            if !UndoOp.isSafeRelativePath(from) || !UndoOp.isSafeRelativePath(to) {
                return false
            }
            // One exception (U4b): a capitalisation-only rename, the two
            // spellings one place on a case-insensitive volume.
            if UndoOp.placesOverlap(from, to) && !op.isCaseOnlyMove {
                return false
            }
            return (op.sha != nil) != (op.listingSha != nil)
        case .external:
            guard op.path == nil, let target = op.target else {
                return false
            }
            guard let colon = target.firstIndex(of: ":") else {
                return false
            }
            let family: String = String(target[target.startIndex..<colon])
            let name: String = String(target[target.index(after: colon)...])
            if name.isEmpty || !UndoOp.externalTargetsThisVersionKnows.contains(family) {
                return false
            }
            if family == UndoDeployStep.family {
                return UndoDeployStep.shapeIsKnown(op)
            }
            if op.beforeCreated != nil || op.keptIn != nil {
                return false
            }
            return op.valueBefore != nil || op.valueAfter != nil
        case .folderDeploy:
            return UndoDeployStep.folderShapeIsKnown(op)
        case .storeHeld:
            // No path, no blobs (the pictures are the store's), nothing of
            // another kind's; the store's own folder and an Undo list name.
            guard op.path == nil, op.blobs == nil, op.from == nil, op.to == nil, op.target == nil,
                  op.resultingPath == nil, op.store == SharedMediaStore.storeRelativePath,
                  let listName = op.listName else {
                return false
            }
            return UndoOp.holdStepID(inListName: listName) != nil
        case .trash:
            // `path` follows path's rules (below); `resultingPath` is an
            // absolute path outside every working folder; the identity is
            // there; no move's places, no target.
            guard op.from == nil, op.to == nil, op.target == nil, op.identity != nil,
                  let resultingPath = op.resultingPath, resultingPath.hasPrefix("/"),
                  !resultingPath.contains("\u{0}") else {
                return false
            }
        default:
            break
        }
        guard let path = op.path, UndoOp.isSafeRelativePath(path) else {
            return false
        }
        switch kind {
        case .writeFile:
            return op.beforeSha != nil || op.afterSha != nil
        case .editLine:
            return op.key != nil && (op.before != nil || op.after != nil)
        case .recompute:
            // A maintainer this version does not know is a re-derivation it
            // cannot run, so the op is one it cannot read and its step is a
            // barrier (`undoJournal.opKinds.recompute`, the Fable sweep's T1).
            guard let maintainer = op.maintainer else {
                return false
            }
            return UndoOp.maintainersThisVersionKnows.contains(maintainer)
        case .replaceText:
            // Every part present (an empty string is a part), and the two
            // windows differ, or the hunk could never tell its states apart.
            guard let before = op.before, let after = op.after,
                  let contextBefore = op.contextBefore, let contextAfter = op.contextAfter else {
                return false
            }
            return !UndoText.same(contextBefore + before + contextAfter, contextBefore + after + contextAfter)
        case .editJSON:
            guard let keyPath = op.keyPath, !keyPath.isEmpty else {
                return false
            }
            if op.valueBefore == nil && op.valueAfter == nil {
                return false
            }
            return op.valueBefore != op.valueAfter
        case .createTree, .removeTree:
            guard let listingSha = op.listingSha, let blobs = op.blobs else {
                return false
            }
            // A zip that holds the folder (#899 u7-2) is inside the working
            // folder, and so is the folder's place inside the zip.
            if let heldBy = op.heldBy {
                if !UndoOp.isAPlainRelativePath(heldBy.zip) {
                    return false
                }
                if !heldBy.inZip.isEmpty && !UndoOp.isAPlainRelativePath(heldBy.inZip) {
                    return false
                }
                // What the zip leaves out (#899 u7-3): held in the held
                // place alone; an add-on is one name under `plugins`.
                if let leftOut = heldBy.leftOut {
                    if !UndoOp.isAPlainRelativePath(leftOut.zip) || !UndoHeldByZip.isInTheHeldPlace(leftOut.zip) {
                        return false
                    }
                }
                for id in heldBy.addOns ?? [] {
                    if !UndoOp.isAPlainRelativePath(id) || id.contains("/") {
                        return false
                    }
                }
            }
            return blobs.contains(listingSha)
        case .trash:
            return true
        case .replaceContents:
            return UndoOp.replaceContentsShapeIsKnown(op)
        case .move, .moveApart, .setAside, .external, .storeHeld, .folderDeploy:
            return false
        }
    }

    /// The step id in a `storeHeld` op's list name (`undo-<id>.json`), or
    /// nil when the name is not one the store's seam takes.
    static func holdStepID(inListName listName: String) -> String? {
        let prefix: String = "undo-"
        let ending: String = ".json"
        if !listName.hasPrefix(prefix) || !listName.hasSuffix(ending) || listName.count <= prefix.count + ending.count {
            return nil
        }
        let stepID: String = String(listName.dropFirst(prefix.count).dropLast(ending.count))
        if !SharedMediaStore.isUsableStepID(stepID) {
            return nil
        }
        return stepID
    }

    /// u7-7a: whether `removal` and `creation`, taken as adjacent ops of
    /// one step in this order, are a REPLACEMENT PAIR: a `removeTree` then a
    /// `createTree` at the very same path, spelled alike byte for byte
    /// (opKinds.wholeOps' second exception). Adjacency is the caller's.
    static func isReplacementPair(_ removal: UndoOp, _ creation: UndoOp) -> Bool {
        guard removal.knownKind == .removeTree, creation.knownKind == .createTree else {
            return false
        }
        guard let removedAt = removal.path, let madeAt = creation.path else {
            return false
        }
        return removedAt == madeAt
    }

    /// u7-7a: every replacement pair among a step's ops, in order: each a
    /// `removeTree` and the `createTree` right after it at the same path.
    static func replacementPairs(in ops: [UndoOp]) -> [(removal: UndoOp, creation: UndoOp)] {
        var pairs: [(removal: UndoOp, creation: UndoOp)] = []
        var index: Int = 0
        while index + 1 < ops.count {
            if UndoOp.isReplacementPair(ops[index], ops[index + 1]) {
                pairs.append((removal: ops[index], creation: ops[index + 1]))
                index += 2
                continue
            }
            index += 1
        }
        return pairs
    }

    /// u7-7a: the replacement pair `op` belongs to among `ops`, or nil.
    static func replacementPair(holding op: UndoOp, in ops: [UndoOp]) -> (removal: UndoOp, creation: UndoOp)? {
        for pair in UndoOp.replacementPairs(in: ops) where pair.removal == op || pair.creation == op {
            return pair
        }
        return nil
    }

    /// Whether `edit` is an edit (a `writeFile`, an `editLine`, a
    /// `replaceText` or an `editJSON`) of the file a `move` moved, or of a
    /// file inside the folder it moved, named at the NEW place and naming
    /// nothing inside the old one (U4b, opKinds.wholeOps). Such an edit is
    /// made, and redone, after the move, and taken back before it; the move
    /// is judged against what it holds once that step's own edits inside
    /// are taken back. Whether it comes after the move in the step's ops is
    /// the caller's to check. "At or inside `to`" is `partInside`, the one
    /// comparison, without regard to case (U4b2-9).
    static func moveCarries(_ move: UndoOp, _ edit: UndoOp) -> Bool {
        guard move.knownKind == .move, let from = move.from, let to = move.to, let path = edit.path else {
            return false
        }
        switch edit.knownKind {
        case .writeFile, .editLine, .replaceText, .editJSON:
            break
        default:
            return false
        }
        if edit.from != nil || edit.to != nil || edit.target != nil {
            return false
        }
        if UndoOp.partInside(to, of: path) == nil {
            return false
        }
        if move.isCaseOnlyMove {
            // The two spellings are one place: the edit is named at the new
            // spelling, never at the old one. Only the moved item's own part
            // is compared as spelled, the parts above it by `partInside`
            // (review 1 of U4b2-9, L3).
            let fromParts: [Substring] = from.split(separator: "/", omittingEmptySubsequences: false)
            let pathParts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
            return pathParts[fromParts.count - 1] != fromParts[fromParts.count - 1]
        }
        return !UndoOp.placesOverlap(from, path)
    }

    /// U4b: a `move` whose `from` and `to` are spelled alike but for case,
    /// and differ in their last part only (`Media` to `media`): a
    /// capitalisation-only rename, readable although the two places overlap
    /// as `placesOverlap` compares them (opKinds.move). On a case-insensitive
    /// volume the two spellings are one place, judged by the spelling its
    /// folder lists (`UndoMoveSide.spellingListed`); on a case-sensitive one
    /// they are two places, judged as any move.
    var isCaseOnlyMove: Bool {
        guard knownKind == .move, let from, let to, from != to, from.lowercased() == to.lowercased() else {
            return false
        }
        return (from as NSString).deletingLastPathComponent == (to as NSString).deletingLastPathComponent
    }

    /// The place `path`, named inside a move's `to`, had before the move:
    /// the same path under its `from`.
    static func placeBeforeTheMove(_ path: String, from: String, to: String) -> String {
        guard let inside = UndoOp.partInside(to, of: path) else {
            return path
        }
        return inside.isEmpty ? from : from + "/" + inside
    }

    /// U4b2-9: the part of `path` inside `place`, spelled as `path` spells
    /// it: "" when `path` is `place` itself, nil when it is neither the
    /// place nor inside it. Compared part by part WITHOUT regard to case,
    /// the ONE comparison for "at or inside": `placesOverlap`,
    /// `moveCarries`, a swap's own files inside a moved folder
    /// (`ownFilesInside`) and following them when it moves
    /// (`followTheMove`), and a carried page's place before the move. The
    /// working folder's volume is case-insensitive on the Mac by default
    /// and on Windows, so `Renamed/a.md` is inside `renamed` there; the
    /// part-two review of U4b, LOW 2, found `moveCarries` matching without
    /// regard to case while the swap compared as spelled.
    static func partInside(_ place: String, of path: String) -> String? {
        let placeParts: [Substring] = place.split(separator: "/", omittingEmptySubsequences: false)
        let pathParts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        if pathParts.count < placeParts.count {
            return nil
        }
        var index: Int = 0
        while index < placeParts.count {
            if placeParts[index].lowercased() != pathParts[index].lowercased() {
                return nil
            }
            index += 1
        }
        var rest: [Substring] = []
        while index < pathParts.count {
            rest.append(pathParts[index])
            index += 1
        }
        return rest.joined(separator: "/")
    }

    /// Whether two places are the same, or one is a folder holding the
    /// other (compared part by part, by `partInside`).
    ///
    /// Compared WITHOUT regard to case: a Mac's volume (and Windows') is
    /// usually case-insensitive, so `a.json` and `A.json` are one place
    /// there, and a move between them or two ops naming them is refused as
    /// a step this version cannot read (the hard review of U2b, MEDIUM 7).
    static func placesOverlap(_ first: String, _ second: String) -> Bool {
        return UndoOp.partInside(first, of: second) != nil || UndoOp.partInside(second, of: first) != nil
    }

    /// A path a step may name: relative, forward slashes, no `.` or `..`
    /// part, no empty part, no drive letter, no backslash, no NUL.
    static func isSafeRelativePath(_ path: String) -> Bool {
        if path.isEmpty || path.hasPrefix("/") || path.contains("\\") || path.contains("\u{0}") {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        for part in parts {
            if part.isEmpty || part == "." || part == ".." {
                return false
            }
        }
        let characters: [Character] = Array(path)
        if characters.count >= 2 && characters[1] == ":" && characters[0].isLetter {
            return false
        }
        return true
    }

    /// 64 lower-case hexadecimal characters.
    static func isBlobName(_ name: String) -> Bool {
        if name.count != 64 {
            return false
        }
        for scalar in name.unicodeScalars {
            let isDigit: Bool = scalar.value >= 48 && scalar.value <= 57
            let isLowerHex: Bool = scalar.value >= 97 && scalar.value <= 102
            if !isDigit && !isLowerHex {
                return false
            }
        }
        return true
    }
}

/// The kinds of op this version can act on.
nonisolated enum UndoOpKind: String, Sendable {
    case writeFile
    case editLine
    case recompute
    /// U2: a hunk of a page's body, found by the text either side of it.
    case replaceText
    /// U2: one member of a JSON file, found by its key path.
    case editJSON
    /// U2: a file or a folder moved, reversed only as a whole pair.
    case move
    /// U3b: a move judged as `move` is, which STANDS APART from the rest of
    /// its step: when an undo or a redo finds its pair changed since (a
    /// deploy wrote a new marker in the place a rollover emptied), it is
    /// left where it is and reported, and the rest of the step goes ahead
    /// (Russell's ruling of 2026-11-19 on Q3; #959). A kind of its own,
    /// never a key on `move`: an older reader would undo a key's meaning by
    /// the old rule (`undoJournal.unknown.keys`).
    case moveApart
    /// U3b: a move judged as `move` is, which stands apart from its step ON
    /// ITS OWN: a leftover no deploy reads, set aside by a rollover (an old
    /// website record brought in from the built output, or a current record
    /// no deploy can read). An undo or a redo that finds its pair changed
    /// since leaves it and names it, as for `moveApart`, but it is never one
    /// of the step's group of `moveApart` records: a file no deploy reads
    /// never decides which website the section is on (the review of U3b's
    /// fixes, LOW 3). Its own kind for the reason `moveApart` is.
    case setAside
    /// U2: a folder made, with everything in it.
    case createTree
    /// U2: a folder removed, with everything in it kept in the list.
    case removeTree
    /// U2: something outside every working folder (one of the app's
    /// preferences in this version).
    case external
    /// U5a: a FILE moved to the Trash, put back by renaming that very file
    /// (told by its identity) and returned to the same Trash place the same
    /// way (ruling 12).
    case trash
    /// U5d: pictures of the 785 store a step holds (its list in the store's
    /// `lists` folder), written before the step changes anything and
    /// released when the prune deletes the step's content. It changes no
    /// file on Undo or Redo and is never in the way.
    case storeHeld
    /// u7-5a: a course folder's CONTENTS replaced in place from one zip by
    /// another, the folder itself never moved (it is Obsidian's vault);
    /// moved only by `RestoreSwap.restore` (`UndoReplaceContents`).
    case replaceContents
    /// #1071 D2: a deploy's folder leg, outside every working folder: the
    /// files it added taken away and the files it replaced or removed put
    /// back from where they are kept in the held place (Undo), or the
    /// reverse (Redo). Read now; performed from D4b.
    case folderDeploy
}

/// Reading a field without throwing: absent and null are nil; a value of
/// the wrong type is nil AND marks what holds it unreadable.
nonisolated enum UndoLenient {

    // MARK: - Functions

    static func string<Key: CodingKey>(_ container: KeyedDecodingContainer<Key>, _ key: Key, _ readable: inout Bool) -> String? {
        return value(String.self, container, key, &readable)
    }

    static func int<Key: CodingKey>(_ container: KeyedDecodingContainer<Key>, _ key: Key, _ readable: inout Bool) -> Int? {
        return value(Int.self, container, key, &readable)
    }

    static func value<Value: Decodable, Key: CodingKey>(
        _ type: Value.Type,
        _ container: KeyedDecodingContainer<Key>,
        _ key: Key,
        _ readable: inout Bool
    ) -> Value? {
        if !container.contains(key) {
            return nil
        }
        if (try? container.decodeNil(forKey: key)) == true {
            return nil
        }
        if let found = try? container.decode(type, forKey: key) {
            return found
        }
        readable = false
        return nil
    }

    /// Any JSON value, null included: absent is nil, a null is `.null`. A
    /// value no JSON reader takes marks what holds it unreadable.
    static func json<Key: CodingKey>(_ container: KeyedDecodingContainer<Key>, _ key: Key, _ readable: inout Bool) -> UndoJSON? {
        if !container.contains(key) {
            return nil
        }
        if let found = try? container.decode(UndoJSON.self, forKey: key) {
            return found
        }
        readable = false
        return nil
    }
}

/// The one spelling of a moment in the journal: UTC, to the second.
///
/// Read by hand for the form every line is written in, because the fold reads
/// a moment for every line and every step: a date formatter made per call
/// cost about 80 microseconds each, which made a one-page publish cost 83 ms
/// against a 4 MB journal (measured in the U1 harness, M4 Pro). Any other
/// ISO 8601 form falls back to the formatter.
nonisolated enum UndoMoment {

    // MARK: - Stored properties

    /// Made once and never changed. `ISO8601DateFormatter` is not marked
    /// `Sendable`, so each is used under its own lock (#1094); the journal's
    /// own form is read without a formatter (`quickDate`), so these are rare.
    private static let writing: Mutex<ISO8601DateFormatter> = Mutex(UndoMoment.makeTheWritingFormatter())

    private static let readingWithFractions: Mutex<ISO8601DateFormatter> = Mutex(UndoMoment.makeTheFractionsFormatter())

    // MARK: - Functions

    static func makeTheWritingFormatter() -> ISO8601DateFormatter {
        let formatter: ISO8601DateFormatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime]
        formatter.timeZone = TimeZone(identifier: "UTC")
        return formatter
    }

    static func makeTheFractionsFormatter() -> ISO8601DateFormatter {
        let formatter: ISO8601DateFormatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return formatter
    }

    static func text(_ moment: Date) -> String {
        return writing.withLock { (formatter: inout ISO8601DateFormatter) -> String in
            return formatter.string(from: moment)
        }
    }

    /// A moment as the journal writes it, or any ISO 8601 moment with an
    /// offset or fractions of a second.
    static func date(_ text: String) -> Date? {
        if let quick = UndoMoment.quickDate(text) {
            return quick
        }
        let plain: Date? = writing.withLock { (formatter: inout ISO8601DateFormatter) -> Date? in
            return formatter.date(from: text)
        }
        if let plain {
            return plain
        }
        return readingWithFractions.withLock { (formatter: inout ISO8601DateFormatter) -> Date? in
            return formatter.date(from: text)
        }
    }

    /// `2026-11-13T21:04:05Z` exactly, read without a formatter; nil for any
    /// other shape (which the formatter then reads).
    static func quickDate(_ text: String) -> Date? {
        let bytes: [UInt8] = Array(text.utf8)
        if bytes.count != 20 || bytes[4] != 0x2D || bytes[7] != 0x2D || bytes[10] != 0x54
            || bytes[13] != 0x3A || bytes[16] != 0x3A || bytes[19] != 0x5A {
            return nil
        }
        func number(_ from: Int, _ count: Int) -> Int? {
            var value: Int = 0
            var index: Int = from
            while index < from + count {
                let byte: UInt8 = bytes[index]
                if byte < 0x30 || byte > 0x39 {
                    return nil
                }
                value = value * 10 + Int(byte - 0x30)
                index += 1
            }
            return value
        }
        guard let year = number(0, 4), let month = number(5, 2), let day = number(8, 2),
              let hour = number(11, 2), let minute = number(14, 2), let second = number(17, 2) else {
            return nil
        }
        if month < 1 || month > 12 || day < 1 || day > 31 || hour > 23 || minute > 59 || second > 60 {
            return nil
        }
        // Days from 1970-01-01 to the date in the proleptic Gregorian
        // calendar (Howard Hinnant's days_from_civil).
        let shiftedYear: Int = month <= 2 ? year - 1 : year
        let era: Int = (shiftedYear >= 0 ? shiftedYear : shiftedYear - 399) / 400
        let yearOfEra: Int = shiftedYear - era * 400
        let shiftedMonth: Int = month > 2 ? month - 3 : month + 9
        let dayOfYear: Int = (153 * shiftedMonth + 2) / 5 + day - 1
        let dayOfEra: Int = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear
        let days: Int = era * 146_097 + dayOfEra - 719_468
        let seconds: Int = days * 86_400 + hour * 3_600 + minute * 60 + second
        return Date(timeIntervalSince1970: TimeInterval(seconds))
    }
}

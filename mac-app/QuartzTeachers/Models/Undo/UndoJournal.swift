import CryptoKit
import Foundation
import Synchronization

/// The list of changes for the whole app, kept on disk (#899, piece U1).
///
/// **The format** is `contracts/file-formats.json` → `undoJournal`, shared by
/// both apps and every outside-assistant process; **the rule** for writing it
/// is `contracts/shared-rules.json` → `undo.rule`. In short:
///
/// - It lives in `Library/Application Support/Plantoir/undo/` under the home
///   `RealHome.forFiles` answers, never in a working folder.
/// - Nothing in it is ever replaced in place. Events are APPENDED, one JSON
///   object per line, to `journal-000001.jsonl` and its successors; content
///   too large for a line is a blob under `content/`.
/// - The head is never stored. It is FOLDED from the events (`UndoFold`).
///   The fold is kept per process and read on from where it stopped, with the
///   bytes before that point checked, so a lock hold reads only what is new
///   (the core review's W4).
/// - Every change takes the one exclusive lock (`UndoLock`), reads the
///   journal fresh inside it, and holds it only for journal events (and, the
///   one exception, recovery's own repair of a dead process's step).
/// - A line this version cannot read is kept, its number is never reused,
///   every blob it names is kept with its segment until that segment is past
///   the limits on the disk (`UndoPruning`), and Undo and Redo are not
///   available while it stands at or above the head (`UndoFold.offer`). A
///   `note` line is the one kind every reader passes over.
///
/// Rejected, with the reasons in `documentation/09-mac-app.md` → "Undo and
/// Redo: one list for the app": a `head.json`, one file per step plus a head
/// pointer, a database, and AppKit's `UndoManager`.
nonisolated final class UndoJournal: Sendable {

    // MARK: - Stored properties

    /// The `undo/` folder itself.
    let folderURL: URL

    /// Which process this is, written into every event that starts work.
    let process: UndoProcess

    /// Whether the process an unfinished event names is still running.
    let processIsAlive: @Sendable (UndoProcess) -> Bool

    /// The clock. Injectable so a test can be thirty days on.
    let now: @Sendable () -> Date

    /// What renames and removes a folder deploy's files (#1111): the real
    /// one, unless a test gives this list one that refuses.
    let folderMover: UndoFolderMover

    /// True for the list of one change made outside Undo
    /// (`OutsideUndoLists`): its folder and `.lock` are made once, by the
    /// change, and go with it, so taking its lock never makes either again.
    let isMadeOnce: Bool

    /// The version every line written today carries.
    static let formatVersion: Int = 1

    /// The prefix and suffix of a segment's name.
    static let segmentPrefix: String = "journal-"
    static let segmentSuffix: String = ".jsonl"

    // MARK: - Initializer

    init(
        folderURL: URL,
        process: UndoProcess = UndoProcess.current(),
        processIsAlive: @escaping @Sendable (UndoProcess) -> Bool = UndoProcess.isStillRunning,
        now: @escaping @Sendable () -> Date = { Date() },
        folderMover: UndoFolderMover = UndoFolderMover.standard,
        isMadeOnce: Bool = false
    ) {
        self.folderURL = folderURL
        self.process = process
        self.processIsAlive = processIsAlive
        self.now = now
        self.folderMover = folderMover
        self.isMadeOnce = isMadeOnce
    }

    // MARK: - Computed properties

    var lockFileURL: URL {
        return folderURL.appendingPathComponent(".lock")
    }

    var contentFolderURL: URL {
        return folderURL.appendingPathComponent("content", isDirectory: true)
    }

    var computerIDFileURL: URL {
        return folderURL.appendingPathComponent("computer-id")
    }

    // MARK: - Functions

    /// The list as it stands, read without the lock. Safe because the file
    /// is only ever appended to. Reads on from where this process last
    /// stopped (`UndoFoldCache`).
    func read() throws -> UndoFold {
        return try UndoFoldCache.read(self)
    }

    /// The list as Undo and Redo see it now, the limits applied.
    func offer() throws -> UndoOffer {
        return try read().offer(now: now())
    }

    /// Runs `body` holding the list's lock, with the journal read fresh,
    /// any torn last line cut off, and any closing event this process could
    /// not write earlier written first.
    @discardableResult
    func withLock<Result>(
        waitingAtMost seconds: Double = UndoSwitch.lockWaitSeconds,
        _ body: (UndoJournalWriter) throws -> Result
    ) throws -> Result {
        if !isMadeOnce {
            try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        }
        // Once the lock is given back after a line was written, the Edit
        // menu's answer is asked for again (#899 u7-13).
        var wroteALine: Bool = false
        defer {
            if wroteALine {
                UndoMenuReading.postListChanged()
            }
        }
        let lock: UndoLock = try takeTheLock(waitingAtMost: seconds)
        defer {
            lock.release()
        }
        try cutTornLastLine()
        let writer: UndoJournalWriter = UndoJournalWriter(journal: self, fold: try read())
        defer {
            wroteALine = writer.hasWritten
            writer.close()
        }
        let pendingClosings: [UndoEventLine] = UndoFoldCache.takePendingClosings(for: folderURL)
        var index: Int = 0
        while index < pendingClosings.count {
            let pending: UndoEventLine = pendingClosings[index]
            if writer.fold.records[pending.seq]?.phase.isInFlight == true {
                do {
                    if pending.event == UndoEventKind.applied.rawValue {
                        JournaledWrite.dropTheRedoBranch(below: pending.seq, writer)
                    }
                    try writer.append(pending)
                } catch {
                    // Kept for the next lock, this one and every one after
                    // it (the core review's second MINOR 2).
                    var rest: Int = index
                    while rest < pendingClosings.count {
                        UndoFoldCache.keepPendingClosing(pendingClosings[rest], for: folderURL)
                        rest += 1
                    }
                    throw error
                }
            }
            index += 1
        }
        let result: Result = try body(writer)
        try writer.syncIfWritten()
        return result
    }

    /// The list's lock. For a list made once, `theListIsGone` when it has
    /// been removed, by the time it is asked for or while it was waited for.
    private func takeTheLock(waitingAtMost seconds: Double) throws -> UndoLock {
        if !isMadeOnce {
            return try UndoLock.take(at: lockFileURL, waitingAtMost: seconds)
        }
        let lock: UndoLock
        do {
            lock = try UndoLock.take(at: lockFileURL, waitingAtMost: seconds, makingIt: false)
        } catch UndoJournalError.couldNotOpenTheLock(ENOENT) {
            throw UndoJournalError.theListIsGone
        }
        if !lock.isStillTheFile(at: lockFileURL) {
            lock.release()
            throw UndoJournalError.theListIsGone
        }
        return lock
    }

    /// This computer's identifier, made once and never changed.
    func computerID() throws -> String {
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        return try UndoIdentifierFile.readOrCreate(at: computerIDFileURL)
    }

    /// Segment numbers present, in order. A folder that is not there is no
    /// segments; one that is there and cannot be listed throws
    /// `couldNotRead`, never an empty list (#1004-a).
    func segmentNumbers() throws -> [Int] {
        var numbers: [Int] = []
        for name in try UndoJournal.namesListed(in: folderURL) {
            if let number = UndoJournal.segmentNumber(inName: name) {
                numbers.append(number)
            }
        }
        numbers.sort()
        return numbers
    }

    /// The names in a folder of the list, listed with `opendir` and
    /// `readdir` so the failure is the folder's own `errno`: only `ENOENT`
    /// or `ENOTDIR` (no such folder) is no names, and anything else throws
    /// `couldNotRead`. Not `FileManager.contentsOfDirectory` with
    /// `fileExists`: `fileExists` answers false for a folder it may not
    /// look at, and measured on macOS 26 (#1004-a) Foundation reports a
    /// folder whose parent may not be searched (`EACCES`) as Cocoa's
    /// `fileReadNoSuchFile` over `fnfErr`, so neither can tell a folder
    /// that is not there from one that is out of reach.
    static func namesListed(in folder: URL) throws -> [String] {
        var failure: Int32 = 0
        let directory: UnsafeMutablePointer<DIR>? = folder.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                failure = ENOENT
                return nil
            }
            let opened: UnsafeMutablePointer<DIR>? = opendir(path)
            if opened == nil {
                failure = errno
            }
            return opened
        }
        guard let directory else {
            if failure == ENOENT || failure == ENOTDIR {
                return []
            }
            throw UndoJournalError.couldNotRead
        }
        defer {
            closedir(directory)
        }
        var names: [String] = []
        while true {
            errno = 0
            guard let entry = readdir(directory) else {
                if errno != 0 {
                    throw UndoJournalError.couldNotRead
                }
                break
            }
            let length: Int = Int(entry.pointee.d_namlen)
            let name: String = withUnsafeBytes(of: entry.pointee.d_name) { bytes in
                return String(decoding: bytes.prefix(length), as: UTF8.self)
            }
            if name != "." && name != ".." {
                names.append(name)
            }
        }
        return names
    }

    func segmentURL(number: Int) -> URL {
        return folderURL.appendingPathComponent(UndoJournal.segmentName(number: number))
    }

    /// `journal-000001.jsonl` for 1.
    static func segmentName(number: Int) -> String {
        var digits: String = String(number)
        while digits.count < 6 {
            digits = "0" + digits
        }
        return segmentPrefix + digits + segmentSuffix
    }

    /// The number in a segment's name, or nil for any other file.
    static func segmentNumber(inName name: String) -> Int? {
        if !name.hasPrefix(segmentPrefix) || !name.hasSuffix(segmentSuffix) {
            return nil
        }
        let middle: String = String(name.dropFirst(segmentPrefix.count).dropLast(segmentSuffix.count))
        if middle.isEmpty {
            return nil
        }
        for character in middle where !character.isASCII || !character.isNumber {
            return nil
        }
        return Int(middle)
    }

    /// Every line that ends in a line feed, without it, and where each ends.
    static func completeLines(in data: Data) -> [Data] {
        var lines: [Data] = []
        for found in completeLinesWithEnds(in: data) {
            lines.append(found.line)
        }
        return lines
    }

    static func completeLinesWithEnds(in data: Data) -> [(line: Data, end: Int)] {
        var lines: [(line: Data, end: Int)] = []
        var start: Int = data.startIndex
        var index: Int = data.startIndex
        while index < data.endIndex {
            if data[index] == 0x0A {
                if index > start {
                    lines.append((line: data.subdata(in: start..<index), end: index + 1))
                }
                start = index + 1
            }
            index += 1
        }
        return lines
    }

    /// Cuts a torn last line off the newest segment, reading one byte and,
    /// only when it is not a line feed, back to the last line feed. Inside
    /// the lock only.
    func cutTornLastLine() throws {
        guard let last = try segmentNumbers().last else {
            return
        }
        let url: URL = segmentURL(number: last)
        // Gone since it was listed (pruned): nothing to cut. Any other
        // failure to open it is an unreadable list (the review of U2a).
        guard let handle = try UndoFileReads.openFile(url, forUpdating: true) else {
            return
        }
        defer {
            try? handle.close()
        }
        let size: UInt64 = try UndoFileReads.size(of: handle)
        if size == 0 {
            return
        }
        try handle.seek(toOffset: size - 1)
        let lastByte: Data = try UndoFileReads.read(handle, upToCount: 1)
        if lastByte.first == 0x0A {
            return
        }
        var keep: UInt64 = 0
        var chunkEnd: UInt64 = size
        while chunkEnd > 0 {
            let chunkStart: UInt64 = chunkEnd > 65_536 ? chunkEnd - 65_536 : 0
            try handle.seek(toOffset: chunkStart)
            let chunk: Data = try UndoFileReads.read(handle, upToCount: Int(chunkEnd - chunkStart))
            var index: Int = chunk.count - 1
            var found: Bool = false
            while index >= 0 {
                if chunk[chunk.startIndex + index] == 0x0A {
                    keep = chunkStart + UInt64(index) + 1
                    found = true
                    break
                }
                index -= 1
            }
            if found {
                break
            }
            chunkEnd = chunkStart
        }
        try handle.truncate(atOffset: keep)
        try handle.synchronize()
    }

    /// Where a blob with this hash lives: `content/<first two>/<hash>`.
    func blobURL(sha: String) -> URL {
        let prefix: String = String(sha.prefix(2))
        return contentFolderURL
            .appendingPathComponent(prefix, isDirectory: true)
            .appendingPathComponent(sha)
    }

    /// A blob's bytes, or nil when it is missing or does not hash to its own
    /// name.
    func readBlob(sha: String) -> Data? {
        guard let found = try? blobContent(sha: sha) else {
            return nil
        }
        return found
    }

    /// A blob's bytes, nil when it is missing or does not hash to its own
    /// name, and a throw (`couldNotRead`) when it is there and cannot be
    /// read: content missing can never come back, so it clears the list,
    /// and a read error can, so it must not (the review of U2a).
    func blobContent(sha: String) throws -> Data? {
        guard let data = try UndoFileReads.readWhole(blobURL(sha: sha)) else {
            return nil
        }
        if UndoHash.sha256(of: data) != sha {
            return nil
        }
        return data
    }
}

/// The fold each process keeps of each list, read on from where it stopped.
///
/// Per process rather than per `UndoJournal`, because the app makes a new
/// `UndoJournal` for every action. Each segment's remembered end is checked
/// before it is trusted: the file must be the same file, at least that long,
/// with the bytes just before the end the ones read last time, and no
/// segment may have appeared below the newest one read or gone from
/// anywhere but the oldest end (where pruning deletes, and only what is off
/// the list). Anything else, a rewrite by another process included, and the
/// whole journal is read again.
nonisolated enum UndoFoldCache {

    // MARK: - Stored properties

    /// One folder's fold and how far it has been read.
    struct Entry: Sendable {

        // MARK: - Stored properties

        var fold: UndoFold

        /// Each segment's byte offset read up to: always just after a line feed.
        var ends: [Int: Int]

        /// The bytes just before each end, compared before reading on.
        var tails: [Int: Data]

        /// How many complete lines of each segment have been read.
        var lineCounts: [Int: Int]

        /// Each segment's file number, so a file put in its place (by any
        /// means) is read whole again.
        var fileNumbers: [Int: UInt64] = [:]
    }

    /// Everything the cache keeps, together under one lock: the Undo menu
    /// reads lists off the main actor while an action writes on it.
    struct State: Sendable {

        // MARK: - Stored properties

        var entries: [String: Entry] = [:]

        var pendingClosings: [String: [UndoEventLine]] = [:]

        var fullReads: Int = 0

        var readOns: Int = 0
    }

    private static let state: Mutex<State> = Mutex(State())

    /// How many bytes before a remembered end are compared.
    static let tailBytes: Int = 64

    // MARK: - Computed properties

    /// How many full reads and how many read-ons this process has made,
    /// for the harness's measurements.
    static var fullReads: Int {
        return state.withLock { (cache: inout State) -> Int in
            return cache.fullReads
        }
    }

    static var readOns: Int {
        return state.withLock { (cache: inout State) -> Int in
            return cache.readOns
        }
    }

    // MARK: - Functions

    static func read(_ journal: UndoJournal) throws -> UndoFold {
        let key: String = journal.folderURL.standardizedFileURL.path
        let cached: Entry? = state.withLock { (cache: inout State) -> Entry? in
            return cache.entries[key]
        }

        let numbers: [Int] = try journal.segmentNumbers()
        UndoKillPoints.afterTheSegmentsAreListed?(journal.folderURL)
        let newestListed: Int? = numbers.last
        var entry: Entry
        let readingOn: Bool
        if let cached, stillValid(cached, numbers: numbers, journal: journal) {
            entry = cached
            for (number, _) in cached.ends where !numbers.contains(number) {
                entry.ends[number] = nil
                entry.tails[number] = nil
                entry.lineCounts[number] = nil
                entry.fileNumbers[number] = nil
                entry.fold.forgetSegment(number)
            }
            readingOn = true
        } else {
            entry = Entry(fold: UndoFold(), ends: [:], tails: [:], lineCounts: [:])
            readingOn = false
        }
        state.withLock { (cache: inout State) -> Void in
            if readingOn {
                cache.readOns += 1
            } else {
                cache.fullReads += 1
            }
        }
        for number in numbers {
            let from: Int = entry.ends[number] ?? 0
            let url: URL = journal.segmentURL(number: number)
            // Only an OLDER segment that is gone (pruned from the oldest end
            // by another process since it was listed) is passed over; one
            // that cannot be opened or measured is an unreadable list (the
            // review of U2a, MEDIUM). The newest listed is never pruned, so
            // the newest gone was taken by something else (a sync service,
            // a person), and a fold without it would reuse step numbers: an
            // unreadable list too (#1004-a; Windows' `ReadSegments` the same).
            guard let handle = try UndoFileReads.openFile(url) else {
                if number == newestListed {
                    throw UndoJournalError.couldNotRead
                }
                continue
            }
            let size: UInt64
            do {
                size = try UndoFileReads.size(of: handle)
            } catch {
                try? handle.close()
                throw error
            }
            if Int(size) <= from {
                try? handle.close()
                entry.fold.segmentsSeen.insert(number)
                continue
            }
            let data: Data
            do {
                try handle.seek(toOffset: UInt64(from))
                data = try UndoFileReads.read(handle, upToCount: Int(size) - from)
            } catch {
                // Unreadable for this attempt: nothing of this read is kept,
                // so the next read starts again from the fold remembered.
                try? handle.close()
                throw UndoJournalError.couldNotRead
            }
            try? handle.close()
            var lineIndex: Int = entry.lineCounts[number] ?? 0
            var newEnd: Int = from
            for found in UndoJournal.completeLinesWithEnds(in: data) {
                entry.fold.take(UndoReadLine.read(found.line), at: UndoPosition(segment: number, line: lineIndex))
                lineIndex += 1
                newEnd = from + found.end
            }
            // A blank line still moves the end on.
            var index: Int = data.count - 1
            while index >= 0 {
                if data[data.startIndex + index] == 0x0A {
                    newEnd = max(newEnd, from + index + 1)
                    break
                }
                index -= 1
            }
            entry.ends[number] = newEnd
            entry.lineCounts[number] = lineIndex
            entry.tails[number] = try tail(of: url, endingAt: newEnd)
            entry.fileNumbers[number] = fileNumber(of: url)
            entry.fold.segmentsSeen.insert(number)
        }
        let finished: Entry = entry
        state.withLock { (cache: inout State) -> Void in
            cache.entries[key] = finished
        }
        return entry.fold
    }

    /// Whether a remembered fold can be read on from.
    static func stillValid(_ entry: Entry, numbers: [Int], journal: UndoJournal) -> Bool {
        var newestRead: Int = 0
        for (number, _) in entry.ends {
            newestRead = max(newestRead, number)
        }
        var lowestPresent: Int = Int.max
        for number in numbers {
            lowestPresent = min(lowestPresent, number)
        }
        for (number, end) in entry.ends {
            if !numbers.contains(number) {
                // Deleted from the oldest end, as pruning deletes: what it
                // held is off the list, so the fold stays good.
                if number < lowestPresent {
                    continue
                }
                return false
            }
            let url: URL = journal.segmentURL(number: number)
            guard let attributes = try? FileManager.default.attributesOfItem(atPath: url.path),
                  let size = (attributes[.size] as? NSNumber)?.intValue else {
                return false
            }
            if size < end {
                return false
            }
            if let remembered = entry.fileNumbers[number], remembered != fileNumber(of: url) {
                return false
            }
            // A tail that cannot be read is not trusted: the list is read
            // whole, which then says whether it can be read at all.
            guard let tailNow = try? tail(of: url, endingAt: end), tailNow == (entry.tails[number] ?? Data()) else {
                return false
            }
        }
        for number in numbers where number < newestRead && entry.ends[number] == nil {
            return false
        }
        return true
    }

    /// The file's number on its volume, or 0 when it cannot be read.
    static func fileNumber(of url: URL) -> UInt64 {
        var information: stat = stat()
        let result: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return stat(path, &information)
        }
        if result != 0 {
            return 0
        }
        return UInt64(information.st_ino)
    }

    /// The last bytes before a position in a file. Throws when they cannot
    /// be read (`UndoFileReads`).
    static func tail(of url: URL, endingAt end: Int) throws -> Data {
        if end <= 0 {
            return Data()
        }
        // Gone: no bytes, which never matches what was remembered, so the
        // fold is read whole again. Any other failure throws.
        guard let handle = try UndoFileReads.openFile(url) else {
            return Data()
        }
        defer {
            try? handle.close()
        }
        let start: Int = max(0, end - tailBytes)
        do {
            try handle.seek(toOffset: UInt64(start))
        } catch {
            throw UndoJournalError.couldNotRead
        }
        return try UndoFileReads.read(handle, upToCount: end - start)
    }

    /// How many complete lines of a segment this process has read: where
    /// the next line appended to it will stand.
    static func lineCount(of journal: UndoJournal, segment: Int) -> Int {
        let key: String = journal.folderURL.standardizedFileURL.path
        return state.withLock { (cache: inout State) -> Int in
            return cache.entries[key]?.lineCounts[segment] ?? 0
        }
    }

    /// Forgets a folder's fold, so the next read is a full one.
    static func forget(_ folderURL: URL) {
        let key: String = folderURL.standardizedFileURL.path
        state.withLock { (cache: inout State) -> Void in
            cache.entries[key] = nil
        }
    }

    /// Forgets everything kept for a list that is gone for good (#899 M7's
    /// temporary list, the review of M7, LOW 1): its fold and any closing
    /// event still waiting, so nothing stays for the life of the process.
    static func forgetAListGone(_ folderURL: URL) {
        let key: String = folderURL.standardizedFileURL.path
        state.withLock { (cache: inout State) -> Void in
            cache.entries[key] = nil
            cache.pendingClosings[key] = nil
        }
    }

    /// Whether anything is kept for the list at `folderURL` (a test asks).
    static func remembersAnything(of folderURL: URL) -> Bool {
        let key: String = folderURL.standardizedFileURL.path
        return state.withLock { (cache: inout State) -> Bool in
            return cache.entries[key] != nil || cache.pendingClosings[key] != nil
        }
    }

    /// A closing event this process could not write (the lock was busy):
    /// written at its next lock instead, so a step it made is not left in
    /// flight for the life of the process (the core review's I3).
    static func keepPendingClosing(_ event: UndoEventLine, for folderURL: URL) {
        let key: String = folderURL.standardizedFileURL.path
        state.withLock { (cache: inout State) -> Void in
            cache.pendingClosings[key, default: []].append(event)
        }
    }

    static func takePendingClosings(for folderURL: URL) -> [UndoEventLine] {
        let key: String = folderURL.standardizedFileURL.path
        return state.withLock { (cache: inout State) -> [UndoEventLine] in
            let found: [UndoEventLine] = cache.pendingClosings[key] ?? []
            cache.pendingClosings[key] = nil
            return found
        }
    }
}

/// The list's events, written by one holder of the lock.
nonisolated final class UndoJournalWriter {

    // MARK: - Stored properties

    let journal: UndoJournal

    /// The list as it was read when the lock was taken, kept up to date with
    /// every event this writer appends.
    private(set) var fold: UndoFold

    /// Whether recovery ran in this hold. Pruning refuses without it
    /// (`UndoPruning.prune`).
    var recoveredInThisHold: Bool = false

    /// The steps recovery tried in this hold and left in flight, by number,
    /// with the refusal that stopped it (a file in use, a page it cannot
    /// read now): what an Undo or a Redo answers when that step is the
    /// newest, never "another change is under way" (`UndoJournal.move`).
    var leftByRecovery: [Int: UndoRefusal] = [:]

    /// The segment being appended to, open for the lock's length.
    private var openSegment: (number: Int, handle: FileHandle, lines: Int)?

    private var wroteSomething: Bool = false

    // MARK: - Computed properties

    /// Whether this hold of the lock has written a line.
    var hasWritten: Bool {
        return wroteSomething
    }

    // MARK: - Initializer

    init(journal: UndoJournal, fold: UndoFold) {
        self.journal = journal
        self.fold = fold
    }

    // MARK: - Functions

    /// Appends one event as one line, stamped with the clock.
    func append(_ event: UndoEventLine) throws {
        var stamped: UndoEventLine = event
        if stamped.at == nil {
            stamped.at = UndoMoment.text(journal.now())
        }
        var line: Data = try stamped.encoded()
        let encodedLine: Data = line
        line.append(0x0A)
        let handle: FileHandle = try segmentFor(adding: line.count)
        try handle.seekToEnd()
        UndoKillPoints.asALineIsWritten?()
        try handle.write(contentsOf: line)
        wroteSomething = true
        if let segment = openSegment {
            fold.take(UndoReadLine.read(encodedLine), at: UndoPosition(segment: segment.number, line: segment.lines))
            openSegment = (number: segment.number, handle: segment.handle, lines: segment.lines + 1)
        }
    }

    /// Makes every line appended so far durable before anything else
    /// happens: `F_FULLFSYNC`, which also flushes the drive's own cache.
    /// Used for `begin`, `undoing` and `redoing`, which recovery cannot do
    /// without; every other release of the lock is a plain `fsync`
    /// (measured: 4.0 ms against 0.03 ms on an M4 Pro).
    func sync() throws {
        guard let handle = openSegment?.handle else {
            return
        }
        if UndoKillPoints.syncFails?() == true {
            throw UndoJournalError.couldNotSync(EIO)
        }
        let descriptor: Int32 = handle.fileDescriptor
        if fcntl(descriptor, F_FULLFSYNC) != 0 {
            if fsync(descriptor) != 0 {
                throw UndoJournalError.couldNotSync(errno)
            }
        }
    }

    func syncIfWritten() throws {
        if !wroteSomething {
            return
        }
        guard let handle = openSegment?.handle else {
            return
        }
        if fsync(handle.fileDescriptor) != 0 {
            throw UndoJournalError.couldNotSync(errno)
        }
    }

    func close() {
        if let handle = openSegment?.handle {
            try? handle.close()
        }
        openSegment = nil
    }

    /// Forgets a segment this writer has just deleted from the oldest end.
    func forgetSegment(_ number: Int) {
        fold.forgetSegment(number)
    }

    /// Stores content as an immutable blob named by its SHA-256: written
    /// under a temporary name and renamed onto its own with a rename that
    /// fails if the name exists. Where the volume has no such rename (exFAT
    /// answers ENOTSUP: the core review's second MINOR 3), the name itself
    /// is made with an exclusive create and written whole; a blob that does
    /// not hash to its name is treated as missing and written again.
    @discardableResult
    func writeBlob(_ data: Data) throws -> String {
        let sha: String = UndoHash.sha256(of: data)
        let finalURL: URL = journal.blobURL(sha: sha)
        if journal.readBlob(sha: sha) != nil {
            return sha
        }
        let folder: URL = finalURL.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let temporaryURL: URL = folder.appendingPathComponent(".tmp-" + UUID().uuidString)
        try UndoFiles.writeDurably(data, to: temporaryURL)
        let renamed: Int32 = temporaryURL.withUnsafeFileSystemRepresentation { from in
            return finalURL.withUnsafeFileSystemRepresentation { to in
                guard let from, let to else {
                    return -1
                }
                return renamex_np(from, to, UInt32(RENAME_EXCL))
            }
        }
        if renamed != 0 {
            let failure: Int32 = errno
            try? FileManager.default.removeItem(at: temporaryURL)
            if failure == EEXIST {
                if journal.readBlob(sha: sha) != nil {
                    return sha
                }
                try? FileManager.default.removeItem(at: finalURL)
                return try writeBlob(data)
            }
            if failure == ENOTSUP || failure == EINVAL {
                do {
                    try UndoFiles.writeDurably(data, to: finalURL)
                } catch UndoJournalError.couldNotStoreContent(let reason) where reason == EEXIST {
                    if journal.readBlob(sha: sha) != nil {
                        return sha
                    }
                    try? FileManager.default.removeItem(at: finalURL)
                    try UndoFiles.writeDurably(data, to: finalURL)
                }
                UndoFiles.syncFolder(folder)
                return sha
            }
            throw UndoJournalError.couldNotStoreContent(failure)
        }
        UndoFiles.syncFolder(folder)
        return sha
    }

    /// Stores a file's bytes as a blob (#899 U4c-1): an APFS clone of the
    /// file where the disk allows (#899 U4c-5b), else read and written a
    /// megabyte at a time and hashed as they go, so a large file is never
    /// held whole in memory. Throws `UndoBlobFileChanged` when the bytes no
    /// longer hash to `blobFile.sha`, the name the step gives them, and
    /// stores nothing then.
    func writeBlob(copying blobFile: UndoBlobFile) throws {
        let finalURL: URL = journal.blobURL(sha: blobFile.sha)
        if UndoHash.sha256(ofFileAt: finalURL) == blobFile.sha {
            // Already held; the file must still hold those bytes.
            if UndoHash.sha256(ofFileAt: blobFile.url) != blobFile.sha {
                throw UndoBlobFileChanged(place: blobFile.place)
            }
            return
        }
        let folder: URL = finalURL.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let temporaryURL: URL = folder.appendingPathComponent(".tmp-" + UUID().uuidString)
        let copiedSha: String
        do {
            // A clone where the disk allows (#899 U4c-5b), so the file and
            // the kept bytes share their blocks; a plain copy where it does
            // not. Either way the bytes are hashed as kept and checked below.
            if let clonedSha = try UndoFiles.cloneDurably(from: blobFile.url, to: temporaryURL) {
                copiedSha = clonedSha
            } else {
                copiedSha = try UndoFiles.copyDurably(from: blobFile.url, to: temporaryURL)
            }
        } catch {
            try? FileManager.default.removeItem(at: temporaryURL)
            // Removed since the step was planned (row 1's review, LOW 1): a
            // change since, never "could not record".
            if error is UndoFiles.SourceIsGone {
                throw UndoBlobFileChanged(place: blobFile.place)
            }
            throw error
        }
        if copiedSha != blobFile.sha {
            try? FileManager.default.removeItem(at: temporaryURL)
            throw UndoBlobFileChanged(place: blobFile.place)
        }
        let renamed: Int32 = temporaryURL.withUnsafeFileSystemRepresentation { from in
            return finalURL.withUnsafeFileSystemRepresentation { to in
                guard let from, let to else {
                    return -1
                }
                return renamex_np(from, to, UInt32(RENAME_EXCL))
            }
        }
        if renamed != 0 {
            let failure: Int32 = errno
            if failure == EEXIST && UndoHash.sha256(ofFileAt: finalURL) == blobFile.sha {
                try? FileManager.default.removeItem(at: temporaryURL)
                return
            }
            // A blob under this name that does not hash to it is missing,
            // and a volume without the exclusive rename takes a plain one:
            // the bytes going in are checked to be the name's own.
            let replaced: Int32 = temporaryURL.withUnsafeFileSystemRepresentation { from in
                return finalURL.withUnsafeFileSystemRepresentation { to in
                    guard let from, let to else {
                        return -1
                    }
                    return rename(from, to)
                }
            }
            if replaced != 0 {
                let replaceFailure: Int32 = errno
                try? FileManager.default.removeItem(at: temporaryURL)
                throw UndoJournalError.couldNotStoreContent(replaceFailure)
            }
        }
        UndoFiles.syncFolder(folder)
    }

    /// The segment a line goes in: the newest, unless it has passed the size
    /// where a new one starts.
    private func segmentFor(adding byteCount: Int) throws -> FileHandle {
        if let openSegment {
            let size: UInt64 = try openSegment.handle.seekToEnd()
            if size < UInt64(UndoSwitch.segmentBytes) {
                return openSegment.handle
            }
            try? openSegment.handle.synchronize()
            try? openSegment.handle.close()
            self.openSegment = nil
            return try openNewSegment(number: openSegment.number + 1)
        }
        let numbers: [Int] = try journal.segmentNumbers()
        guard let last = numbers.last else {
            return try openNewSegment(number: 1)
        }
        let url: URL = journal.segmentURL(number: last)
        let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: url.path)
        let size: Int = (attributes[.size] as? NSNumber)?.intValue ?? 0
        if size >= UndoSwitch.segmentBytes {
            return try openNewSegment(number: last + 1)
        }
        let handle: FileHandle = try FileHandle(forWritingTo: url)
        openSegment = (number: last, handle: handle, lines: UndoFoldCache.lineCount(of: journal, segment: last))
        return handle
    }

    private func openNewSegment(number: Int) throws -> FileHandle {
        let url: URL = journal.segmentURL(number: number)
        if !FileManager.default.fileExists(atPath: url.path) {
            let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
                guard let path else {
                    errno = ENOENT
                    return -1
                }
                return open(path, O_WRONLY | O_CREAT | O_CLOEXEC, 0o644)
            }
            if descriptor < 0 {
                throw UndoJournalError.couldNotStartASegment(url.lastPathComponent, systemError: errno)
            }
            Darwin.close(descriptor)
            UndoFiles.syncFolder(journal.folderURL)
        }
        let handle: FileHandle = try FileHandle(forWritingTo: url)
        openSegment = (number: number, handle: handle, lines: UndoFoldCache.lineCount(of: journal, segment: number))
        return handle
    }
}

/// Why the list could not be written.
nonisolated enum UndoJournalError: Error, Equatable {
    case lockBusy
    case couldNotOpenTheLock(Int32)
    case couldNotSync(Int32)
    case couldNotStoreContent(Int32)
    /// The segment's name, and the system's number for why, a full disk's
    /// among them (#595).
    case couldNotStartASegment(String, systemError: Int32)
    case couldNotEncode
    case notTheNewestStep(Int)
    case identifierBeingMade
    /// A read of the list itself failed (a failing disk, a network home
    /// that dropped mid-read): the list is unreadable for this attempt.
    case couldNotRead
    /// A step's draft names a path outside its one working folder (#899
    /// M1): a step belongs to one folder's list, so it is refused before
    /// anything is written.
    case namesTwoWorkingFolders
    /// The list of one change made outside Undo, removed because that change
    /// has ended (`OutsideUndoLists`): there is nothing to do.
    case theListIsGone
}

/// The one way the list's own files are read (the Fable sweep of U1, F4).
///
/// `FileHandle.read(upToCount:)` throws on a read error, where the legacy
/// `readData(ofLength:)` raises an Objective-C exception that Swift cannot
/// catch, which would end the app inside Publish. A throw here makes the
/// list unreadable for this attempt: a step, Undo or Redo is refused
/// before anything changes.
nonisolated enum UndoFileReads {

    // MARK: - Functions

    /// A file of the list opened for reading (or for updating), or nil
    /// ONLY when it is gone: a segment pruned by another process, a blob
    /// never stored. Every other failure (a failing disk, a permission, too
    /// many open files) throws `couldNotRead`, because a file passed over
    /// as if it were gone makes a list that reads as valid and is not (the
    /// review of U2a: a fold missing its newest segment reuses step numbers
    /// and lets Undo act on an older step past a newer one).
    static func openFile(_ url: URL, forUpdating: Bool = false) throws -> FileHandle? {
        if UndoKillPoints.openFails?(url) == true {
            throw UndoJournalError.couldNotRead
        }
        var failure: Int32 = 0
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                failure = ENOENT
                return -1
            }
            // Opening for updating is a writer (the torn-line cut truncates), and
            // the writer scan counts it on this line.
            let opened: Int32 = forUpdating ? open(path, O_RDWR | O_CLOEXEC) : open(path, O_RDONLY | O_CLOEXEC)
            if opened < 0 {
                failure = errno
            }
            return opened
        }
        if descriptor < 0 {
            if failure == ENOENT || failure == ENOTDIR {
                return nil
            }
            throw UndoJournalError.couldNotRead
        }
        return FileHandle(fileDescriptor: descriptor, closeOnDealloc: true)
    }

    /// Where the end of an open file is, as a throw when it cannot be found.
    static func size(of handle: FileHandle) throws -> UInt64 {
        do {
            return try handle.seekToEnd()
        } catch {
            throw UndoJournalError.couldNotRead
        }
    }

    /// The whole of a small file of the list (a blob, an identifier file),
    /// or nil when it is gone. Throws when it is there and cannot be read.
    static func readWhole(_ url: URL) throws -> Data? {
        return try readWholeWithStatus(url)?.data
    }

    /// The whole of a small file of the list and the status (`fstat`) of
    /// the very descriptor that read it, so what is known of the file
    /// (its number, size and time) is known of the file whose bytes these
    /// are, never of whatever holds the name a moment later (#1004-a). Nil
    /// when it is gone; a throw when it is there and cannot be read.
    static func readWholeWithStatus(_ url: URL) throws -> (data: Data, status: stat)? {
        guard let handle = try openFile(url) else {
            return nil
        }
        defer {
            try? handle.close()
        }
        var data: Data = Data()
        while true {
            let chunk: Data = try read(handle, upToCount: 1_048_576)
            if chunk.isEmpty {
                break
            }
            data.append(chunk)
        }
        var status: stat = stat()
        if fstat(handle.fileDescriptor, &status) != 0 {
            throw UndoJournalError.couldNotRead
        }
        return (data: data, status: status)
    }

    /// Up to `count` bytes from where the handle stands; empty at the end.
    static func read(_ handle: FileHandle, upToCount count: Int) throws -> Data {
        if UndoKillPoints.readOfTheListFails?() == true {
            throw UndoJournalError.couldNotRead
        }
        if count <= 0 {
            return Data()
        }
        do {
            return try handle.read(upToCount: count) ?? Data()
        } catch {
            throw UndoJournalError.couldNotRead
        }
    }
}

/// The one hash.
nonisolated enum UndoHash {

    // MARK: - Functions

    /// The hash of the bytes, or nil for no file.
    static func sha256(ofOptional data: Data?) -> String? {
        guard let data else {
            return nil
        }
        return sha256(of: data)
    }

    /// The hash of a file's bytes, read a megabyte at a time, so a large
    /// file in a folder is never held whole in memory (the hard review of
    /// U2b, LOW b). Nil when it cannot be read.
    static func sha256(ofFileAt url: URL) -> String? {
        guard let handle = try? FileHandle(forReadingFrom: url) else {
            return nil
        }
        defer {
            try? handle.close()
        }
        var hasher: SHA256 = SHA256()
        while true {
            let chunk: Data?
            do {
                chunk = try handle.read(upToCount: 1_048_576)
            } catch {
                return nil
            }
            guard let chunk, !chunk.isEmpty else {
                break
            }
            hasher.update(data: chunk)
        }
        return hex(hasher.finalize())
    }

    static func sha256(of data: Data) -> String {
        return hex(SHA256.hash(data: data))
    }

    static func hex(_ digest: SHA256.Digest) -> String {
        var text: String = ""
        for byte in digest {
            let pair: String = String(byte, radix: 16)
            if pair.count == 1 {
                text += "0"
            }
            text += pair
        }
        return text
    }
}

/// Small file-system helpers the list and the swaps share.
nonisolated enum UndoFiles {

    // MARK: - Stored properties

    /// No file at a copy's source (#899 U4c-5).
    struct SourceIsGone: Error, Equatable {}

    // MARK: - Functions

    /// Whether opening a file failed because nothing is there.
    static func isNoSuchFile(_ error: Error) -> Bool {
        let failure: NSError = error as NSError
        if failure.domain == NSCocoaErrorDomain
            && (failure.code == CocoaError.fileReadNoSuchFile.rawValue || failure.code == CocoaError.fileNoSuchFile.rawValue) {
            return true
        }
        if failure.domain == NSPOSIXErrorDomain && failure.code == Int(ENOENT) {
            return true
        }
        if let underlying = failure.userInfo[NSUnderlyingErrorKey] as? NSError {
            return underlying.domain == NSPOSIXErrorDomain && underlying.code == Int(ENOENT)
        }
        return false
    }

    /// Writes bytes to a NEW file (exclusive create) and pushes them to the
    /// disk before returning.
    static func writeDurably(_ data: Data, to url: URL, mode: mode_t = 0o644) throws {
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, mode)
        }
        try writeDurably(data, into: descriptor, mode: mode)
    }

    /// `writeDurably` at a place given as a String path (#899 U4d-0a): the
    /// new file has exactly the String's bytes as its name
    /// (`undo.namesAreBytes`), where a URL built from it would re-spell é.
    static func writeDurably(_ data: Data, toPath path: String, mode: mode_t = 0o644) throws {
        let descriptor: Int32 = open(path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, mode)
        try writeDurably(data, into: descriptor, mode: mode)
    }

    /// Writes into a file just made by an exclusive create, then pushes it
    /// to the disk; closes it.
    private static func writeDurably(_ data: Data, into descriptor: Int32, mode: mode_t) throws {
        if descriptor < 0 {
            throw UndoJournalError.couldNotStoreContent(errno)
        }
        defer {
            close(descriptor)
        }
        var written: Int = 0
        let total: Int = data.count
        try data.withUnsafeBytes { buffer in
            guard let base = buffer.baseAddress else {
                return
            }
            while written < total {
                let result: Int = Darwin.write(descriptor, base.advanced(by: written), total - written)
                if result < 0 {
                    if errno == EINTR {
                        continue
                    }
                    throw UndoJournalError.couldNotStoreContent(errno)
                }
                written += result
            }
        }
        fchmod(descriptor, mode)
        if fsync(descriptor) != 0 {
            throw UndoJournalError.couldNotSync(errno)
        }
    }

    /// Copies a file into a NEW file (exclusive create) a megabyte at a
    /// time, then pushes it to the disk: the SHA-256 of the bytes copied
    /// (#899 U4c-1). Nothing is held whole in memory. Throws `SourceIsGone`
    /// when there is no file at `source` to open (#899 U4c-5); any other
    /// failure to open it is `couldNotStoreContent`.
    static func copyDurably(from source: URL, to url: URL) throws -> String {
        let reader: FileHandle
        do {
            reader = try FileHandle(forReadingFrom: source)
        } catch {
            if isNoSuchFile(error) {
                throw SourceIsGone()
            }
            throw UndoJournalError.couldNotStoreContent(ENOENT)
        }
        defer {
            try? reader.close()
        }
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0o644)
        }
        if descriptor < 0 {
            throw UndoJournalError.couldNotStoreContent(errno)
        }
        defer {
            close(descriptor)
        }
        var hasher: SHA256 = SHA256()
        while true {
            let chunk: Data?
            do {
                chunk = try reader.read(upToCount: 1_048_576)
            } catch {
                throw UndoJournalError.couldNotStoreContent(EIO)
            }
            guard let chunk, !chunk.isEmpty else {
                break
            }
            hasher.update(data: chunk)
            var written: Int = 0
            let total: Int = chunk.count
            try chunk.withUnsafeBytes { buffer in
                guard let base = buffer.baseAddress else {
                    return
                }
                while written < total {
                    let result: Int = Darwin.write(descriptor, base.advanced(by: written), total - written)
                    if result < 0 {
                        if errno == EINTR {
                            continue
                        }
                        throw UndoJournalError.couldNotStoreContent(errno)
                    }
                    written += result
                }
            }
        }
        if fsync(descriptor) != 0 {
            throw UndoJournalError.couldNotSync(errno)
        }
        return UndoHash.hex(hasher.finalize())
    }

    /// Makes a NEW file at `url` as an APFS clone of `source` (#899
    /// U4c-5b): it shares the file's blocks until either changes, so a
    /// copied course does not take its size twice on disk. The clone is
    /// then given a plain copy's settings (the locked flag lifted, mode 644,
    /// the file's extended attributes taken off, best effort) and pushed to
    /// the disk: the SHA-256 of the bytes it holds, read back from it. Nil
    /// when the disk refuses a clone (another volume, a file system without
    /// clones, a file provider that refuses them) or its settings cannot be
    /// made plain; nothing is left at `url` then, and the caller copies
    /// instead (`copyDurably`). Throws `SourceIsGone` when there is no file
    /// at `source`.
    ///
    /// `COPYFILE_CLONE_FORCE` clones or fails; it never falls back to a
    /// copy of its own, which would carry the file's settings. Measured on
    /// APFS: a clone carries the source's mode, its locked flag and its
    /// extended attributes, and a locked clone refuses the rename into the
    /// store (`EPERM`).
    static func cloneDurably(from source: URL, to url: URL) throws -> String? {
        var refusal: Int32 = 0
        if let answered = UndoKillPoints.cloneIntoTheStoreRefused?(source) {
            refusal = answered
        } else {
            let cloned: Int32 = source.withUnsafeFileSystemRepresentation { from in
                return url.withUnsafeFileSystemRepresentation { to in
                    guard let from, let to else {
                        return EINVAL
                    }
                    if copyfile(from, to, nil, copyfile_flags_t(COPYFILE_CLONE_FORCE)) != 0 {
                        return errno
                    }
                    return 0
                }
            }
            refusal = cloned
        }
        if refusal == ENOENT {
            throw SourceIsGone()
        }
        if refusal != 0 {
            discardHalfMade(url)
            return nil
        }
        let descriptor: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_RDONLY | O_NOFOLLOW | O_CLOEXEC)
        }
        if descriptor < 0 {
            discardHalfMade(url)
            return nil
        }
        var madePlain: Bool = fchflags(descriptor, 0) == 0
        if madePlain {
            madePlain = fchmod(descriptor, 0o644) == 0
        }
        if madePlain {
            takeOffExtendedAttributes(descriptor)
            madePlain = fsync(descriptor) == 0
        }
        close(descriptor)
        if !madePlain {
            discardHalfMade(url)
            return nil
        }
        guard let clonedSha = UndoHash.sha256(ofFileAt: url) else {
            discardHalfMade(url)
            return nil
        }
        return clonedSha
    }

    /// Takes every extended attribute off an open file. Best effort: an
    /// attribute the system keeps for itself stays, and the bytes kept are
    /// the same either way.
    static func takeOffExtendedAttributes(_ descriptor: Int32) {
        let length: Int = flistxattr(descriptor, nil, 0, 0)
        if length <= 0 {
            return
        }
        var names: [CChar] = [CChar](repeating: 0, count: length)
        let filled: Int = flistxattr(descriptor, &names, length, 0)
        if filled <= 0 {
            return
        }
        // The names come one after another, each ended by a zero byte.
        var name: [CChar] = []
        for index in 0..<filled {
            let byte: CChar = names[index]
            name.append(byte)
            if byte == 0 {
                fremovexattr(descriptor, name, 0)
                name = []
            }
        }
    }

    /// Removes a clone that could not be finished. Best effort.
    static func discardHalfMade(_ url: URL) {
        try? FileManager.default.removeItem(at: url)
    }

    /// Pushes a folder's entries to the disk. Best effort.
    static func syncFolder(_ folderURL: URL) {
        let descriptor: Int32 = folderURL.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return open(path, O_RDONLY | O_CLOEXEC)
        }
        if descriptor < 0 {
            return
        }
        fsync(descriptor)
        close(descriptor)
    }
}

/// A file that holds one identifier, made once: the list's `computer-id` and
/// a working folder's `folder-id` (`undoJournal.identifierFiles`).
///
/// Written as the UUID in lower case and a line feed. Read leniently: a
/// byte-order mark, white space and carriage returns are ignored and either
/// case is accepted; the identifier is compared in lower case.
///
/// Made exclusively, so two processes making it at once agree on one: a
/// hard link onto the name where the volume has links (the file appears
/// whole), and where it has none (exFAT, FAT, many SMB shares: the core
/// review's I2) an exclusive create of the name, written in one write. A file
/// that holds no identifier never blocks for good: one that is not empty, or
/// that has been empty for more than ten seconds (a creator that died
/// between creating it and writing it; ten, not two, because FAT keeps a
/// modification time to two seconds: the core review's second MINOR 4), is
/// set aside under a new name and a new identifier made. One empty and
/// younger than that is a creator at work: not yet, and the next attempt
/// reads its identifier. Setting aside never takes a good identifier: the
/// file must still be the one inspected, and a file found to hold one once
/// it is aside is put back (the contract review's second MINOR 6). The file
/// inspected is the file whose bytes were read, known by the number the
/// descriptor that read them answers, never by a second look at the name
/// (#1004-a): the name is compared with it just before the rename, and the
/// file moved is compared with it just after.
nonisolated enum UndoIdentifierFile {

    /// A file on its volume, whatever its name.
    struct FileIdentity: Equatable {

        // MARK: - Stored properties

        var device: UInt64

        var number: UInt64

        // MARK: - Initializer

        init(_ status: stat) {
            device = UInt64(UInt32(bitPattern: status.st_dev))
            number = UInt64(status.st_ino)
        }
    }

    /// What one read of an identifier file found, all of it from the
    /// descriptor that read the bytes.
    struct Inspection {

        // MARK: - Stored properties

        /// The identifier, lower case, or nil when the bytes hold none.
        var identifier: String?

        var file: FileIdentity

        var size: Int

        var modified: Date
    }

    // MARK: - Stored properties

    /// How long an empty file may be a creator at work.
    static let emptyFileGraceSeconds: Double = 10.0

    // MARK: - Functions

    static func readOrCreate(at url: URL) throws -> String {
        // A file that is there and cannot be read (not one that holds no
        // identifier) is never set aside: a new identifier would put every
        // step under the old one out of reach for good (the review of U2a).
        let inspection: Inspection? = try inspect(at: url)
        if let existing = inspection?.identifier {
            return existing
        }
        UndoKillPoints.afterAnIdentifierFileIsRead?(url)
        let folder: URL = url.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        if let inspection {
            // Its size, time and number are the read's own (`fstat` of the
            // descriptor that read it), so a file put at the name since is
            // never the one judged (#1004-a).
            if inspection.size == 0 && Date().timeIntervalSince(inspection.modified) < emptyFileGraceSeconds {
                throw UndoJournalError.identifierBeingMade
            }
            if let good = setAside(url, ifStillTheFileRead: inspection.file) {
                return good
            }
        }
        let identifier: String = UUID().uuidString.lowercased()
        let contents: Data = Data((identifier + "\n").utf8)
        let temporaryURL: URL = folder.appendingPathComponent(".tmp-" + url.lastPathComponent + "-" + UUID().uuidString)
        try UndoFiles.writeDurably(contents, to: temporaryURL)
        let linked: Int32 = temporaryURL.withUnsafeFileSystemRepresentation { from in
            return url.withUnsafeFileSystemRepresentation { to in
                guard let from, let to else {
                    return -1
                }
                return link(from, to)
            }
        }
        let linkFailure: Int32 = errno
        try? FileManager.default.removeItem(at: temporaryURL)
        if linked == 0 {
            UndoFiles.syncFolder(folder)
            return identifier
        }
        if linkFailure == EEXIST {
            if let existing = read(at: url) {
                return existing
            }
            throw UndoJournalError.identifierBeingMade
        }
        // No hard links here: an exclusive create of the name itself.
        do {
            try UndoFiles.writeDurably(contents, to: url)
        } catch UndoJournalError.couldNotStoreContent(let failure) where failure == EEXIST {
            if let existing = read(at: url) {
                return existing
            }
            throw UndoJournalError.identifierBeingMade
        }
        UndoFiles.syncFolder(folder)
        return identifier
    }

    /// The identifier, lower case, or nil when the file is missing or does
    /// not hold one.
    static func read(at url: URL) -> String? {
        guard let found = try? readStrictly(at: url) else {
            return nil
        }
        return found
    }

    /// The identifier, lower case, or nil when the file is missing or does
    /// not hold one; a throw when it is there and cannot be read.
    static func readStrictly(at url: URL) throws -> String? {
        return try inspect(at: url)?.identifier
    }

    /// One read of the file: its identifier (or none) and what the
    /// descriptor that read it says of the file. Nil when the file is
    /// missing; a throw when it is there and cannot be read.
    static func inspect(at url: URL) throws -> Inspection? {
        guard let read = try UndoFileReads.readWholeWithStatus(url) else {
            return nil
        }
        let seconds: Double = Double(read.status.st_mtimespec.tv_sec) + Double(read.status.st_mtimespec.tv_nsec) / 1_000_000_000
        return Inspection(
            identifier: identifier(in: read.data),
            file: FileIdentity(read.status),
            size: Int(read.status.st_size),
            modified: Date(timeIntervalSince1970: seconds)
        )
    }

    /// The identifier the bytes hold, lower case, or nil.
    static func identifier(in data: Data) -> String? {
        var text: String = String(decoding: data, as: UTF8.self)
        if text.unicodeScalars.first == "\u{FEFF}" {
            text = String(String.UnicodeScalarView(text.unicodeScalars.dropFirst()))
        }
        text = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let parsed = UUID(uuidString: text) else {
            return nil
        }
        return parsed.uuidString.lowercased()
    }

    /// The file the name holds itself (a link is not followed), or nil
    /// when nothing can be looked at there.
    static func identity(at url: URL) -> FileIdentity? {
        var status: stat = stat()
        let result: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return lstat(path, &status)
        }
        if result != 0 {
            return nil
        }
        return FileIdentity(status)
    }

    /// Moves a file that holds no identifier out of the way, keeping it,
    /// only while the name still holds the very file read (`inspected`,
    /// from the descriptor that read it). macOS has no rename by
    /// descriptor, so the name is compared immediately before the rename,
    /// and the file moved is compared again just after it: the window left
    /// is the moment between that last look and the rename, the smallest a
    /// rename by path allows. A file moved that is not the file read, or
    /// that turns out to hold an identifier after all (another process
    /// made it in that moment), is put back where nothing has taken its
    /// place since, and any identifier it holds is the answer.
    static func setAside(_ url: URL, ifStillTheFileRead inspected: FileIdentity) -> String? {
        if identity(at: url) != inspected {
            return read(at: url)
        }
        let asideURL: URL = url.deletingLastPathComponent()
            .appendingPathComponent(url.lastPathComponent + ".unreadable-" + UUID().uuidString.lowercased())
        UndoKillPoints.beforeAnIdentifierFileIsSetAside?(url)
        if (try? FileManager.default.moveItem(at: url, to: asideURL)) == nil {
            return read(at: url)
        }
        let movedTheFileRead: Bool = identity(at: asideURL) == inspected
        let identifier: String? = read(at: asideURL)
        if movedTheFileRead && identifier == nil {
            return nil
        }
        UndoKillPoints.beforeAnIdentifierFileIsPutBack?(url)
        let putBack: Int32 = asideURL.withUnsafeFileSystemRepresentation { from in
            return url.withUnsafeFileSystemRepresentation { to in
                guard let from, let to else {
                    return -1
                }
                return UndoPlacePath.renameRefusingWhatIsThere(from, to)
            }
        }
        if putBack == 0 {
            return identifier
        }
        return read(at: url)
    }
}

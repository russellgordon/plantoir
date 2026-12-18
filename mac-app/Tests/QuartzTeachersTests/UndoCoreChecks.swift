import Foundation
@testable import QuartzTeachers

/// Checks of the journal core that are not contract cases, because they are
/// about how the mac's own pieces behave rather than what the list answers:
/// reading on from where the fold stopped, the identifier file on a damaged
/// or half-made file, and the lock's waiting (#899, U1, after its two
/// reviews). Each returns what it found wrong, so the standalone harness and
/// `UndoJournalCoreTests` run the same code.
enum UndoCoreChecks {

    // MARK: - Functions

    /// The fold is read on from where it stopped (the core review's W4), and
    /// read whole again when the bytes it read are no longer there.
    static func foldReadsOnFromWhereItStopped(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "read-on")
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: "p.md", in: place.root)
        // Four steps leave the page as it began, so the next one changes it.
        _ = UndoContractReplay.writeSteps(count: 4, onPage: "p.md", root: place.root, journalFolder: place.journalFolder)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        _ = try journal.read()

        let fullBefore: Int = UndoFoldCache.fullReads
        _ = UndoContractReplay.writeSteps(count: 1, onPage: "p.md", root: place.root, journalFolder: place.journalFolder)
        let readOn: UndoFold = try journal.read()
        if UndoFoldCache.fullReads != fullBefore {
            failures.append("a step appended by this process made the next read a full one")
        }
        UndoFoldCache.forget(place.journalFolder)
        let whole: UndoFold = try journal.read()
        if readOn != whole {
            failures.append("the fold read on is not the fold read whole")
        }
        if whole.records.count != 5 || whole.highestSeq != 5 {
            failures.append("expected 5 steps, read \(whole.records.count) (highest \(whole.highestSeq))")
        }

        // Another process rewrites the bytes already read (it never should):
        // the cache must notice and read everything again.
        let segment: URL = journal.segmentURL(number: 1)
        var bytes: Data = try Data(contentsOf: segment)
        // Damage the newest complete line's closing brace, keeping the length
        // and the file itself (written in place, not replaced).
        bytes[bytes.count - 2] = 0x78
        let handle: FileHandle = try FileHandle(forUpdating: segment)
        try handle.seek(toOffset: 0)
        try handle.write(contentsOf: bytes)
        try handle.close()
        let fullBeforeDamage: Int = UndoFoldCache.fullReads
        let afterDamage: UndoFold = try journal.read()
        if UndoFoldCache.fullReads != fullBeforeDamage + 1 {
            failures.append("bytes rewritten under the cache did not make a full read")
        }
        if afterDamage.unreadableLines != 1 {
            failures.append("the damaged line was not counted as unreadable (\(afterDamage.unreadableLines))")
        }

        // A segment replaced by another file is read whole again too.
        UndoFoldCache.forget(place.journalFolder)
        _ = try journal.read()
        let replacement: URL = place.journalFolder.appendingPathComponent("replacement")
        try Data(contentsOf: segment).write(to: replacement)
        _ = try FileManager.default.replaceItemAt(segment, withItemAt: replacement)
        let fullBeforeReplacing: Int = UndoFoldCache.fullReads
        _ = try journal.read()
        if UndoFoldCache.fullReads != fullBeforeReplacing + 1 {
            failures.append("a segment replaced by another file did not make a full read")
        }
        return failures
    }

    /// A `folder-id` that holds no identifier is set aside and a new one made;
    /// an empty one made a moment ago is a creator at work (the contract
    /// review's INCOMPLETE 3, the core review's I2).
    static func identifierFileNeverBlocksForGood(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let folder: URL = parent.appendingPathComponent("identifier", isDirectory: true)
        try? FileManager.default.removeItem(at: folder)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)

        let damaged: URL = folder.appendingPathComponent("folder-id")
        try Data("not an identifier, a sync conflict's leftovers\n".utf8).write(to: damaged)
        let made: String = try UndoIdentifierFile.readOrCreate(at: damaged)
        if UndoIdentifierFile.read(at: damaged) != made {
            failures.append("a damaged identifier file was not replaced by a readable one")
        }
        if made != made.lowercased() || UUID(uuidString: made) == nil {
            failures.append("the new identifier is not a lower-case UUID: \(made)")
        }
        var setAside: Int = 0
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) where name.hasPrefix("folder-id.unreadable-") {
            setAside += 1
        }
        if setAside != 1 {
            failures.append("the damaged file was not kept aside (\(setAside) kept)")
        }

        let young: URL = folder.appendingPathComponent("young-id")
        try Data().write(to: young)
        do {
            _ = try UndoIdentifierFile.readOrCreate(at: young)
            failures.append("an empty identifier file made a moment ago was replaced")
        } catch UndoJournalError.identifierBeingMade {
            // A creator at work: not yet.
        }
        try FileManager.default.setAttributes(
            [.modificationDate: Date().addingTimeInterval(-60)], ofItemAtPath: young.path
        )
        let afterTheGrace: String = try UndoIdentifierFile.readOrCreate(at: young)
        if UndoIdentifierFile.read(at: young) != afterTheGrace {
            failures.append("an empty identifier file left by a dead creator still blocks")
        }

        let upper: URL = folder.appendingPathComponent("upper-id")
        let identifier: String = UUID().uuidString
        try Data(("\u{FEFF}" + identifier + "\r\n").utf8).write(to: upper)
        if UndoIdentifierFile.read(at: upper) != identifier.lowercased() {
            failures.append("an identifier in upper case with a mark and CR LF was not read as the same one")
        }
        return failures
    }

    /// A waiter is woken by the grant itself, and a wait that runs out never
    /// keeps the lock (the core review's I3).
    static func lockWaitsForTheGrant(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let folder: URL = parent.appendingPathComponent("lock", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent(".lock")

        let holder: UndoLock = try UndoLock.take(at: url, waitingAtMost: 1)
        let releaser: Thread = Thread {
            Thread.sleep(forTimeInterval: 0.2)
            holder.release()
        }
        releaser.start()
        let started: Date = Date()
        let waiter: UndoLock = try UndoLock.take(at: url, waitingAtMost: 5)
        let waited: Double = Date().timeIntervalSince(started)
        if waited > 1.5 {
            failures.append("the waiter took \(waited) s for a lock freed after 0.2 s")
        }
        waiter.release()

        let second: UndoLock = try UndoLock.take(at: url, waitingAtMost: 1)
        do {
            _ = try UndoLock.take(at: url, waitingAtMost: 0.1)
            failures.append("a held lock was taken twice")
        } catch UndoJournalError.lockBusy {
            // Gave up, as it should.
        }
        second.release()
        do {
            let third: UndoLock = try UndoLock.take(at: url, waitingAtMost: 2)
            third.release()
        } catch {
            failures.append("a wait that ran out kept the lock: \(error)")
        }
        return failures
    }

    /// A step closed `interrupted` leaves nothing of the journal's in a
    /// course (the director's ruling 6 on U1's third round): a dead
    /// process's step left a staged file beside its page, its folder went
    /// away, and pruning closed the step past the limits; when the folder
    /// comes back, the next recovery removes the file.
    static func aClosedStepLeavesNoStagedFile(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let a: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "tidy-a")
        let b: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "tidy-b")
        let pageB: String = "courses/TST2O/Section 1/Classes/Day 1.md"
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: pageB, in: b.root)
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: "p.md", in: a.root)

        let changesB: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: pageB, key: "publish", line: "publish: true")], in: b.root)
        let draftB: UndoStepDraft = UndoContractReplay.draft(changes: changesB, root: b.root, action: "publishPages")
        let dying: UndoJournal = UndoJournal(folderURL: a.journalFolder, process: UndoContractReplay.goneProcess)
        let seq: Int = try JournaledWrite.begin(draftB, ops: JournaledWrite.ops(for: draftB), in: dying)
        let staged: URL = UndoSwap.besideURL(for: b.root.appendingPathComponent(pageB), label: "\(seq)-apply", role: "new")
        try Data("half of a swap".utf8).write(to: staged)

        let away: URL = b.root.deletingLastPathComponent().appendingPathComponent("wf-away", isDirectory: true)
        try FileManager.default.moveItem(at: b.root, to: away)
        _ = UndoContractReplay.writeSteps(count: 51, onPage: "p.md", root: a.root, journalFolder: a.journalFolder)
        let closed: UndoStepPhase? = try UndoJournal(folderURL: a.journalFolder).read().records[seq]?.phase
        if closed != .interrupted {
            failures.append("the dead step past the limits is \(String(describing: closed)), not interrupted")
        }
        try FileManager.default.moveItem(at: away, to: b.root)
        // A step in A (writeSteps starts at "publish: true", which page p
        // already reads after 51, so it is the second call that writes).
        _ = UndoContractReplay.writeSteps(count: 2, onPage: "p.md", root: a.root, journalFolder: a.journalFolder)
        if FileManager.default.fileExists(atPath: staged.path) {
            failures.append("the closed step's staged file was left in the course")
        }
        return failures
    }

    /// A segment holding only lines with no readable time is bounded like
    /// any other (the director's ruling 7 on U1's third round): judged by the
    /// first later segment that has a time, it goes once that one is past
    /// the limits, and so does the segment after it. Before the rule it kept
    /// itself and every later segment for good.
    static func aSegmentWithNoTimeIsBounded(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "timeless")
        let folder: URL = place.journalFolder
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: "p.md", in: place.root)
        let journal: UndoJournal = UndoJournal(folderURL: folder)
        // Segment 1: junk, and a newer version's line with no `at`.
        try Data("not a JSON object\n{\"v\":2,\"seq\":1,\"event\":\"later\"}\n".utf8).write(to: journal.segmentURL(number: 1))
        // Segment 2: one step, made seventy days ago.
        try Data().write(to: journal.segmentURL(number: 2))
        let seventyDaysAgo: Date = Date().addingTimeInterval(-70 * 86_400)
        let then: UndoJournal = UndoJournal(folderURL: folder, now: { seventyDaysAgo })
        let oldStep: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: "p.md", key: "publish", line: "publish: true")], in: place.root)
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: oldStep, root: place.root, action: "publishPages"), in: then)
        // Segment 3: a step today, whose finish prunes.
        try Data().write(to: journal.segmentURL(number: 3))
        let newStep: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: "p.md", key: "publish", line: "publish: false")], in: place.root)
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: newStep, root: place.root, action: "publishPages"), in: journal)
        let left: [Int] = try journal.segmentNumbers()
        if left != [3] {
            failures.append("the segments left are \(left), not [3]")
        }
        UndoFoldCache.forget(folder)
        let fold: UndoFold = try journal.read()
        if fold.highestSeq != 3 || fold.records[3]?.phase != .done {
            failures.append("the list read whole afterwards is not the newest step alone (highest \(fold.highestSeq))")
        }
        return failures
    }

    /// A staging write that fails, as on a full disk, removes the staged
    /// file it made and refuses with its own word, not `fileIsInUse` (the
    /// Fable sweep of U1, F1: measured on a 3 MB disk image, a refused step
    /// left `.a.md.plantoir-undo-2-apply-new` beside the page for good).
    static func aStagingWriteThatFailsLeavesNothing(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "staging-fails")
        let pages: [String] = ["courses/TST1O/Section 1/Classes/a.md", "courses/TST1O/Section 1/Classes/b.md"]
        var edits: [(path: String, key: String, line: String)] = []
        for page in pages {
            try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
            edits.append((path: page, key: "publish", line: "publish: true"))
        }
        var before: [String?] = []
        for page in pages {
            before.append(UndoContractReplay.hash(of: page, in: place.root))
        }
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        defer {
            UndoKillPoints.stagingWriteFailsAt = nil
        }
        UndoKillPoints.stagingWriteFailsAt = { index in index == 1 }
        let changes: [UndoFileChange] = UndoContractReplay.changes(setting: edits, in: place.root)
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: changes, root: place.root, action: "publishPages"), in: journal
        )
        UndoKillPoints.stagingWriteFailsAt = nil
        // The kill point fails the write as a full disk does (ENOSPC), so the
        // refusal also says the disk is full (Round 33 number 1 of
        // 2026-12-12-RULINGS-pm; Windows' UndoSwapTests made the same change).
        if outcome != .refused(.couldNotWrite(path: pages[1], diskIsFull: true)) {
            failures.append("the step came to \(outcome), not refused couldNotWrite naming b.md with the disk full")
        }
        var after: [String?] = []
        for page in pages {
            after.append(UndoContractReplay.hash(of: page, in: place.root))
        }
        if after != before {
            failures.append("a page was written")
        }
        if UndoContractReplay.staysBeside(place.root) {
            failures.append("a staged file was left beside a page")
        }
        let fold: UndoFold = try journal.read()
        if fold.records[1]?.phase != .failed {
            failures.append("the step is \(fold.records[1]?.phase.rawValue ?? "missing"), not failed")
        }
        return failures
    }

    /// A read of the list that fails, as on a failing disk or a network home
    /// that drops mid-read, is a throw, never an exception that ends the
    /// app (the Fable sweep of U1, F4): the list is unreadable for this
    /// attempt, a live step and an Undo are refused before anything changes,
    /// and a step in shadow goes ahead without a record.
    static func aReadThatFailsIsAnUnreadableList(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "read-fails")
        let page: String = "p.md"
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
        _ = UndoContractReplay.writeSteps(count: 1, onPage: page, root: place.root, journalFolder: place.journalFolder)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        _ = try journal.read()
        defer {
            UndoKillPoints.readOfTheListFails = nil
        }

        // Reading on from a warm fold, and reading whole.
        let back: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: page, key: "publish", line: "publish: false")], in: place.root)
        let second: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: back, root: place.root, action: "publishPages"), in: journal
        )
        if second != .applied(seq: 2) {
            failures.append("the second step came to \(second), not applied as step 2")
        }
        UndoKillPoints.readOfTheListFails = { true }
        do {
            _ = try journal.read()
            failures.append("reading on from a warm fold did not throw")
        } catch {
            if error as? UndoJournalError != .couldNotRead {
                failures.append("reading on threw \(error), not couldNotRead")
            }
        }
        UndoFoldCache.forget(place.journalFolder)
        do {
            _ = try journal.read()
            failures.append("reading whole did not throw")
        } catch {
            if error as? UndoJournalError != .couldNotRead {
                failures.append("reading whole threw \(error), not couldNotRead")
            }
        }

        // A live step is refused before anything changes.
        let pageBefore: String? = UndoContractReplay.hash(of: page, in: place.root)
        let flip: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: page, key: "publish", line: "publish: true")], in: place.root)
        let live: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: flip, root: place.root, action: "publishPages"), in: journal
        )
        if live != .couldNotRecordTheStep {
            failures.append("a live step came to \(live), not couldNotRecordTheStep")
        }
        if UndoContractReplay.hash(of: page, in: place.root) != pageBefore {
            failures.append("a live step changed the page")
        }

        // An Undo is refused before anything changes.
        let undo: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        if undo != .listUnavailable {
            failures.append("an undo came to \(undo), not listUnavailable")
        }
        if UndoContractReplay.hash(of: page, in: place.root) != pageBefore {
            failures.append("an undo changed the page")
        }

        // Once reads work again, the list is as it was: two steps.
        UndoKillPoints.readOfTheListFails = nil
        UndoFoldCache.forget(place.journalFolder)
        let fold: UndoFold = try journal.read()
        if fold.highestSeq != 2 {
            failures.append("the list read afterwards holds \(fold.highestSeq) steps, not 2")
        }
        if UndoContractReplay.staysBeside(place.root) {
            failures.append("a staged file was left beside a page")
        }
        return failures
    }

    /// A segment of the list that cannot be OPENED (EIO, EACCES, EMFILE) is
    /// an unreadable list, never a segment skipped (the review of U2a,
    /// MEDIUM): a fold missing its newest segment would reuse step numbers
    /// and let Undo act on an older step past a newer one. Only a segment
    /// that is gone (pruned by another process) is passed over.
    static func aSegmentThatCannotBeOpenedIsAnUnreadableList(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "open-fails")
        let page: String = "p.md"
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
        _ = UndoContractReplay.writeSteps(count: 2, onPage: page, root: place.root, journalFolder: place.journalFolder)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        _ = try journal.read()
        defer {
            UndoKillPoints.openFails = nil
        }
        UndoKillPoints.openFails = { url in url.deletingLastPathComponent().standardizedFileURL == place.journalFolder.standardizedFileURL }
        do {
            _ = try journal.read()
            failures.append("reading on with a segment that cannot be opened did not throw")
        } catch {
            if error as? UndoJournalError != .couldNotRead {
                failures.append("reading on threw \(error), not couldNotRead")
            }
        }
        UndoFoldCache.forget(place.journalFolder)
        do {
            _ = try journal.read()
            failures.append("reading whole with a segment that cannot be opened did not throw")
        } catch {
            if error as? UndoJournalError != .couldNotRead {
                failures.append("reading whole threw \(error), not couldNotRead")
            }
        }
        let pageBefore: String? = UndoContractReplay.hash(of: page, in: place.root)
        let flip: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: page, key: "publish", line: "publish: true")], in: place.root)
        let live: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: flip, root: place.root, action: "publishPages"), in: journal
        )
        if live != .couldNotRecordTheStep {
            failures.append("a live step came to \(live), not couldNotRecordTheStep")
        }
        let undo: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        if undo != .listUnavailable {
            failures.append("an undo came to \(undo), not listUnavailable")
        }
        if UndoContractReplay.hash(of: page, in: place.root) != pageBefore {
            failures.append("the page was changed while the list could not be opened")
        }
        UndoKillPoints.openFails = nil
        UndoFoldCache.forget(place.journalFolder)
        let fold: UndoFold = try journal.read()
        if fold.highestSeq != 2 || fold.records[2]?.phase != .done {
            failures.append("the list afterwards holds \(fold.highestSeq) steps with the newest \(fold.records[2]?.phase.rawValue ?? "missing"), not 2 with the newest done")
        }
        return failures
    }

    /// A blob that is there but cannot be read is not content missing: an
    /// Undo is refused as the list being unavailable, and the list is NOT
    /// cleared (the review of U2a's sweep of `try?` reads). Missing content
    /// can never come back; a read error can.
    static func aBlobThatCannotBeReadLeavesTheListAlone(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "blob-fails")
        let page: String = "p.md"
        let before: String = "---\npublish: false\n---\nBody.\n"
        let after: String = "---\npublish: true\n---\nBody.\nA new line.\n"
        try UndoContractReplay.write(before, to: page, in: place.root)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let change: UndoFileChange = UndoFileChange(relativePath: page, before: Data(before.utf8), after: Data(after.utf8))
        if JournaledWrite.ops(for: change).first?.knownKind != .writeFile {
            failures.append("the step is not a whole-file step")
        }
        try UndoContractReplay.write(before, to: page, in: place.root)
        let made: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: [change], root: place.root, action: "publishPages"), in: journal
        )
        if made != .applied(seq: 1) {
            failures.append("the step came to \(made)")
        }
        defer {
            UndoKillPoints.openFails = nil
        }
        UndoKillPoints.openFails = { url in url.path.contains("/content/") }
        let refused: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        if refused != .listUnavailable {
            failures.append("an undo with a blob that cannot be read came to \(refused), not listUnavailable")
        }
        if UndoContractReplay.hash(of: page, in: place.root) != UndoHash.sha256(of: Data(after.utf8)) {
            failures.append("the page was changed")
        }
        UndoKillPoints.openFails = nil
        let fold: UndoFold = try journal.read()
        if fold.records[1]?.phase != .done || fold.offer(now: Date()).head?.step.seq != 1 {
            failures.append("the list was changed: the step is \(fold.records[1]?.phase.rawValue ?? "missing")")
        }
        let undone: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        if undone != .undone(seq: 1) {
            failures.append("once the blob could be read the undo came to \(undone)")
        }
        return failures
    }

    /// A folder's identifier file that cannot be read for an error (not one
    /// holding no identifier) is never set aside: setting it aside would
    /// give the folder a new identifier, and every step under the old one
    /// would be out of reach for good. The step is not recorded instead.
    static func anIdentifierThatCannotBeReadIsNotSetAside(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "identifier-fails")
        let page: String = "p.md"
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
        let identifier: String = try FolderIdentityFile.identifier(forWorkingFolder: place.root)
        let fileURL: URL = FolderIdentityFile.fileURL(forWorkingFolder: place.root)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        defer {
            UndoKillPoints.openFails = nil
        }
        UndoKillPoints.openFails = { url in url.lastPathComponent == "folder-id" }
        let flip: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: page, key: "publish", line: "publish: true")], in: place.root)
        let live: JournaledWriteOutcome = JournaledWrite.perform(
            UndoContractReplay.draft(changes: flip, root: place.root, action: "publishPages"), in: journal
        )
        if live != .couldNotRecordTheStep {
            failures.append("a live step came to \(live), not couldNotRecordTheStep")
        }
        UndoKillPoints.openFails = nil
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: fileURL.deletingLastPathComponent().path)) ?? []
        for name in names where name.hasPrefix("folder-id.unreadable-") {
            failures.append("the identifier file was set aside as \(name)")
        }
        if (try? FolderIdentityFile.identifier(forWorkingFolder: place.root)) != identifier {
            failures.append("the folder's identifier changed")
        }
        return failures
    }

    /// Keeping the original under a second name falls back to a copy on a
    /// volume without hard links, and a copy that fails for room or
    /// permission is `couldNotWrite`, not `fileIsInUse` (the review of
    /// U2a, LOW 1), carrying the disk full or read-only it was told. Any
    /// other failure there stays `fileIsInUse`.
    static func keepingTheOriginalWithNoRoomIsCouldNotWrite(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let answers: [(failure: Int32, word: String)] = [(failure: ENOSPC, word: "couldNotWrite"), (failure: EACCES, word: "couldNotWrite"), (failure: EBUSY, word: "fileIsInUse")]
        defer {
            UndoKillPoints.keepingTheOriginalFails = nil
        }
        var number: Int = 0
        for answer in answers {
            number += 1
            let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "keep-fails-\(number)")
            let pages: [String] = ["a.md", "b.md"]
            var edits: [(path: String, key: String, line: String)] = []
            for page in pages {
                try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
                edits.append((path: page, key: "publish", line: "publish: true"))
            }
            var before: [String?] = []
            for page in pages {
                before.append(UndoContractReplay.hash(of: page, in: place.root))
            }
            let failure: Int32 = answer.failure
            UndoKillPoints.keepingTheOriginalFails = { index in index == 1 ? failure : nil }
            let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
            let outcome: JournaledWriteOutcome = JournaledWrite.perform(
                UndoContractReplay.draft(changes: UndoContractReplay.changes(setting: edits, in: place.root), root: place.root, action: "publishPages"),
                in: journal
            )
            UndoKillPoints.keepingTheOriginalFails = nil
            var word: String = "\(outcome)"
            // The kept copy's own error number is carried (the re-review
            // of Mac E, MEDIUM 1): a full disk or a read-only place.
            if outcome == .refused(.couldNotWrite(path: "b.md", diskIsFull: true)) && failure == ENOSPC {
                word = "couldNotWrite"
            } else if outcome == .refused(.couldNotWrite(path: "b.md", problem: .readOnly)) && failure == EACCES {
                word = "couldNotWrite"
            } else if outcome == .refused(.fileIsInUse(path: "b.md")) {
                word = "fileIsInUse"
            }
            if word != answer.word {
                failures.append("keeping the original failing with \(failure) came to \(word), not \(answer.word)")
            }
            var after: [String?] = []
            for page in pages {
                after.append(UndoContractReplay.hash(of: page, in: place.root))
            }
            if after != before {
                failures.append("with \(failure) a page was left changed")
            }
            if UndoContractReplay.staysBeside(place.root) {
                failures.append("with \(failure) a staged file was left beside a page")
            }
        }
        return failures
    }

    /// A later op on a path whose content is missing from the list is not
    /// judged against the content as it was before that op (the review of
    /// U2a, LOW 2): two whole-file ops on one page, the blob between them
    /// gone, answer contentMissing, never changedSince.
    static func aLaterOpOnAPathWithMissingContentIsNotJudgedStale(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "stale-path")
        let first: Data = Data("first\n".utf8)
        let second: Data = Data("second\n".utf8)
        let third: Data = Data("third\n".utf8)
        try third.write(to: place.root.appendingPathComponent("p.md"))
        let ops: [UndoOp] = [
            UndoOp.writeFile(path: "p.md", beforeSha: UndoHash.sha256(of: first), afterSha: UndoHash.sha256(of: second)),
            UndoOp.writeFile(path: "p.md", beforeSha: UndoHash.sha256(of: second), afterSha: UndoHash.sha256(of: third)),
        ]
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let plan: UndoPlan = UndoCheck.plan(ops, direction: .backward, root: place.root, journal: journal)
        if plan != .refused(.contentMissing(path: "p.md")) {
            failures.append("the plan came to \(plan), not contentMissing for p.md")
        }
        return failures
    }

    // MARK: - #1004-a: the journal's own files are judged by what was read

    /// Writes bytes under a temporary name and renames them onto the name,
    /// so the name holds a NEW file (a new file number), as a sync service
    /// or another process replacing a file does.
    static func replace(_ url: URL, with text: String) throws {
        let temporaryURL: URL = url.deletingLastPathComponent().appendingPathComponent(".swap-" + UUID().uuidString)
        try Data(text.utf8).write(to: temporaryURL)
        let renamed: Int32 = temporaryURL.withUnsafeFileSystemRepresentation { from in
            return url.withUnsafeFileSystemRepresentation { to in
                guard let from, let to else {
                    return -1
                }
                return rename(from, to)
            }
        }
        if renamed != 0 {
            throw UndoJournalError.couldNotRead
        }
    }

    /// The identifiers the files set aside from an identifier file hold.
    static func identifiersSetAside(from url: URL) -> [String] {
        var found: [String] = []
        let folder: URL = url.deletingLastPathComponent()
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        for name in names where name.hasPrefix(url.lastPathComponent + ".unreadable-") {
            if let identifier = UndoIdentifierFile.read(at: folder.appendingPathComponent(name)) {
                found.append(identifier)
            }
        }
        return found
    }

    /// A folder-id that holds no identifier, replaced by a good one between
    /// the read and anything else looking at the name: the good file is
    /// never set aside (never moved at all) and its identifier is the
    /// answer; and with a third file taking the name the moment a file set
    /// aside would be put back, the good identifier is still never
    /// stranded under a set-aside name (#1004-a, gap 1). On the base the
    /// file number was taken by a second look at the name, so the good file
    /// was the one moved aside, and the third file stranded it.
    static func aFolderIDReplacedByAGoodOneIsNeverSetAside(under parent: URL) throws -> [String] {
        var failures: [String] = []
        defer {
            UndoKillPoints.afterAnIdentifierFileIsRead = nil
            UndoKillPoints.beforeAnIdentifierFileIsPutBack = nil
        }
        for thirdTakesTheName in [false, true] {
            let label: String = thirdTakesTheName ? "with a third file at the put-back" : "alone"
            let folder: URL = parent.appendingPathComponent(thirdTakesTheName ? "replaced-id-third" : "replaced-id", isDirectory: true)
            try? FileManager.default.removeItem(at: folder)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url: URL = folder.appendingPathComponent("folder-id")
            try Data("not an identifier, a sync conflict's leftovers\n".utf8).write(to: url)
            let good: String = UUID().uuidString.lowercased()
            let third: String = UUID().uuidString.lowercased()
            let replaced: UndoSeam<Bool> = UndoSeam(false)
            let putBackTried: UndoSeam<Bool> = UndoSeam(false)
            UndoKillPoints.afterAnIdentifierFileIsRead = { place in
                if place.standardizedFileURL == url.standardizedFileURL && !replaced.value {
                    replaced.value = true
                    try? replace(url, with: good + "\n")
                }
            }
            UndoKillPoints.beforeAnIdentifierFileIsPutBack = { place in
                if place.standardizedFileURL == url.standardizedFileURL {
                    putBackTried.value = true
                    if thirdTakesTheName {
                        try? Data((third + "\n").utf8).write(to: url)
                    }
                }
            }
            let answer: String? = try? UndoIdentifierFile.readOrCreate(at: url)
            UndoKillPoints.afterAnIdentifierFileIsRead = nil
            UndoKillPoints.beforeAnIdentifierFileIsPutBack = nil
            if !replaced.value {
                failures.append("\(label): the seam between the read and the look never ran")
            }
            if putBackTried.value {
                failures.append("\(label): the good folder-id was moved aside (a put-back was needed)")
            }
            if answer != good {
                failures.append("\(label): the answer was \(answer ?? "none"), not the good identifier")
            }
            if UndoIdentifierFile.read(at: url) != good {
                failures.append("\(label): the name holds \(UndoIdentifierFile.read(at: url) ?? "no identifier"), not the good identifier")
            }
            if identifiersSetAside(from: url).contains(good) {
                failures.append("\(label): the good identifier is stranded under a set-aside name")
            }
        }
        return failures
    }

    /// A file put at the name in the last moment before the rename (after
    /// the last look that it is still the file read) is not the file read:
    /// once moved it is found to be another file and put back, never left
    /// aside (#1004-a, gap 1: the file moved is confirmed by its number).
    static func aFileThatIsNotTheOneReadIsPutBack(under parent: URL) throws -> [String] {
        var failures: [String] = []
        defer {
            UndoKillPoints.beforeAnIdentifierFileIsSetAside = nil
        }
        let folder: URL = parent.appendingPathComponent("swapped-at-the-rename", isDirectory: true)
        try? FileManager.default.removeItem(at: folder)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent("folder-id")
        try Data("not an identifier, the first leftovers\n".utf8).write(to: url)
        let other: String = "not an identifier either, another process's leftovers\n"
        let swapped: UndoSeam<Bool> = UndoSeam(false)
        UndoKillPoints.beforeAnIdentifierFileIsSetAside = { place in
            if place.standardizedFileURL == url.standardizedFileURL && !swapped.value {
                swapped.value = true
                try? replace(url, with: other)
            }
        }
        _ = try? UndoIdentifierFile.readOrCreate(at: url)
        UndoKillPoints.beforeAnIdentifierFileIsSetAside = nil
        if !swapped.value {
            failures.append("the seam before the rename never ran")
        }
        let held: String? = try? String(contentsOf: url, encoding: .utf8)
        if held != other {
            failures.append("the name holds \(held ?? "nothing"), not the file put there before the rename")
        }
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        for name in names where name.hasPrefix("folder-id.unreadable-") {
            failures.append("a file that was not the one read was left aside as \(name)")
        }
        return failures
    }

    /// The newest segment taken away between the listing and its open is an
    /// unreadable list, never a shorter fold, whether the fold is read on or
    /// read whole; an older segment taken away the same way is still passed
    /// over, as pruning from the oldest end by another process (#1004-a,
    /// gap 2; the older half passes on the base too).
    static func theNewestSegmentGoneAfterTheListingIsAnUnreadableList(under parent: URL) throws -> [String] {
        var failures: [String] = []
        defer {
            UndoKillPoints.afterTheSegmentsAreListed = nil
        }
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "newest-gone")
        let page: String = "p.md"
        try UndoContractReplay.write("---\npublish: false\n---\nBody.\n", to: page, in: place.root)
        _ = UndoContractReplay.writeSteps(count: 2, onPage: page, root: place.root, journalFolder: place.journalFolder)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        _ = try journal.read()
        let newestURL: URL = journal.segmentURL(number: 1)
        let awayURL: URL = place.journalFolder.deletingLastPathComponent().appendingPathComponent("segment-away")
        for readingWhole in [false, true] {
            let label: String = readingWhole ? "read whole" : "read on"
            if readingWhole {
                UndoFoldCache.forget(place.journalFolder)
            }
            let taken: UndoSeam<Bool> = UndoSeam(false)
            UndoKillPoints.afterTheSegmentsAreListed = { folder in
                if folder.standardizedFileURL == place.journalFolder.standardizedFileURL && !taken.value {
                    taken.value = true
                    try? FileManager.default.moveItem(at: newestURL, to: awayURL)
                }
            }
            do {
                let fold: UndoFold = try journal.read()
                failures.append("\(label): the newest segment gone after the listing gave a fold of \(fold.highestSeq) steps, not an unreadable list")
            } catch {
                if error as? UndoJournalError != .couldNotRead {
                    failures.append("\(label): threw \(error), not couldNotRead")
                }
            }
            UndoKillPoints.afterTheSegmentsAreListed = nil
            if !taken.value {
                failures.append("\(label): the seam after the listing never ran")
            }
            try? FileManager.default.moveItem(at: awayURL, to: newestURL)
        }
        UndoFoldCache.forget(place.journalFolder)
        let back: UndoFold = try journal.read()
        if back.highestSeq != 2 {
            failures.append("the list afterwards holds \(back.highestSeq) steps, not 2")
        }

        // An older segment: the steps move to segment 2, an empty segment 1
        // below them is taken away after the listing.
        UndoFoldCache.forget(place.journalFolder)
        try FileManager.default.moveItem(at: newestURL, to: journal.segmentURL(number: 2))
        try Data().write(to: newestURL)
        let olderTaken: UndoSeam<Bool> = UndoSeam(false)
        UndoKillPoints.afterTheSegmentsAreListed = { folder in
            if folder.standardizedFileURL == place.journalFolder.standardizedFileURL && !olderTaken.value {
                olderTaken.value = true
                try? FileManager.default.removeItem(at: newestURL)
            }
        }
        do {
            let fold: UndoFold = try journal.read()
            if fold.highestSeq != 2 {
                failures.append("with an older segment gone the fold holds \(fold.highestSeq) steps, not 2")
            }
        } catch {
            failures.append("an older segment gone after the listing threw \(error); it is passed over")
        }
        UndoKillPoints.afterTheSegmentsAreListed = nil
        if !olderTaken.value {
            failures.append("the seam after the listing never ran for the older segment")
        }
        return failures
    }

    /// The folder `aListFolderThatCannotBeListedIsUnreadable` makes unreadable
    /// (no permissions on it), so the test can give them back in its
    /// tear-down even when it fails.
    static func unlistableParent(under parent: URL) -> URL {
        return parent.appendingPathComponent("unlistable", isDirectory: true)
    }

    /// The list's folder there but not listable (its parent may not be
    /// searched, so `fileExists` answers false for it) throws, never
    /// answers no segments; a folder that is not there is still no
    /// segments (#1004-a, item 3).
    static func aListFolderThatCannotBeListedIsUnreadable(under parent: URL) throws -> [String] {
        var failures: [String] = []
        let shut: URL = unlistableParent(under: parent)
        try? FileManager.default.removeItem(at: shut)
        let folder: URL = shut.appendingPathComponent("undo", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("{}\n".utf8).write(to: folder.appendingPathComponent("journal-000001.jsonl"))
        let journal: UndoJournal = UndoJournal(folderURL: folder)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: shut.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shut.path)
        }
        do {
            let numbers: [Int] = try journal.segmentNumbers()
            failures.append("a list folder that cannot be listed answered \(numbers), not a throw")
        } catch {
            if error as? UndoJournalError != .couldNotRead {
                failures.append("a list folder that cannot be listed threw \(error), not couldNotRead")
            }
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shut.path)
        let missing: UndoJournal = UndoJournal(folderURL: shut.appendingPathComponent("not-there", isDirectory: true))
        do {
            let numbers: [Int] = try missing.segmentNumbers()
            if !numbers.isEmpty {
                failures.append("a list folder that is not there answered \(numbers)")
            }
        } catch {
            failures.append("a list folder that is not there threw \(error), not no segments")
        }
        return failures
    }
}

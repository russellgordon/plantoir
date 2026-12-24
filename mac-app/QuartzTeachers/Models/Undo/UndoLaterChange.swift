import Foundation

/// A later change of the same pages as a step left part way (#1068): the unit
/// only some of which was published, published again after Not Now, say. It is
/// the teacher's newer wish, so neither Plantoir's own tries, nor Put
/// Everything Back, nor a recovery may take it back. Recovery judges by
/// content alone and cannot see the difference, so what the later step wrote
/// is set aside from the earlier one, exactly as a restore sets aside what it
/// replaced (`UndoRestoreSetAside`).
///
/// Looked for by every recovery, the one in the lock that writes the later
/// step's `applied` included, and before the teacher's own answer settles the
/// step (`UndoLeftPartWay.settle`), so nothing is judged in between.
/// `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenPuttingBackFails.aLaterChange`.
nonisolated enum UndoLaterChange {

    // MARK: - Stored properties

    /// The reason word on the lines (`file-formats.json` →
    /// `undoJournal.lineKeys.reason`).
    static let reason: String = "setAsideByALaterChange"

    // MARK: - Functions

    /// Sets aside, from each step left part way, the files a later step on
    /// the list wrote. When every file of it then stands where it was going,
    /// or every one where it began, nothing is part way any more and the
    /// whole step is closed: a page the later change found right already is
    /// in no op of it, and is still what the teacher asked for.
    static func setAsideWhatLaterStepsWrote(_ writer: UndoJournalWriter, resolveRoot: (UndoWorkingFolder) -> URL?) {
        for record in writer.fold.inFlight where record.phase == .begun && record.isReadable {
            guard isLeftPartWay(record, writer),
                  let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) else {
                continue
            }
            var written: [String] = []
            for later in stepsAfter(record, writer) where later.phase == .done {
                for path in filesWritten(by: later.step) {
                    written.append(path)
                }
            }
            if UndoRestoreSetAside.pathsInside(record.step, replaced: written).inside.isEmpty {
                continue
            }
            if nothingIsPartWay(record.step, setAside: written, root: root, journal: writer.journal) {
                written = UndoRestoreSetAside.pathsNamed(by: record.step)
            }
            // A line the list would not take is written at the next lock.
            _ = try? UndoRestoreSetAside.setAside(
                record, inside: written, because: reason, root: root, course: record.step.course ?? "", writer: writer
            )
        }
    }

    /// Whether a later step of the same files is being made at this moment,
    /// or stands part way itself: it is settled first.
    static func isUnderWay(over record: UndoStepRecord, _ writer: UndoJournalWriter) -> Bool {
        for later in stepsAfter(record, writer) where later.phase.isInFlight {
            if !UndoRestoreSetAside.pathsInside(record.step, replaced: filesWritten(by: later.step)).inside.isEmpty {
                return true
            }
        }
        return false
    }

    /// Takes away the copies kept beside its pages of a step set aside, where
    /// a copy differs from its page only by lines the step itself names. Any
    /// other is kept, as for a restore.
    static func tidyWhatOnlyDiffersByALine(of step: UndoStep, root: URL, journal: UndoJournal) {
        var lineEdits: [UndoOp] = []
        for op in step.ops where op.knownKind == .editLine {
            lineEdits.append(op)
        }
        var itsLineEdits: UndoStep = step
        itsLineEdits.ops = lineEdits
        _ = UndoRecovery.tidyStagedFiles(
            of: itsLineEdits, root: root, keepingOnlyCopies: true, unlessTheListHoldsFrom: journal
        )
    }

    /// Left by this process, or by one that is gone: never a step being made.
    private static func isLeftPartWay(_ record: UndoStepRecord, _ writer: UndoJournalWriter) -> Bool {
        if UndoStepsLeftHere.holds(record.step.seq, in: writer.journal) {
            return true
        }
        guard let process = record.process else {
            return false
        }
        return !writer.journal.processIsAlive(process)
    }

    /// The later steps of the same working folder on the list.
    private static func stepsAfter(_ record: UndoStepRecord, _ writer: UndoJournalWriter) -> [UndoStepRecord] {
        guard let folder = record.step.workingFolder else {
            return []
        }
        var later: [UndoStepRecord] = []
        for other in writer.fold.stepsOnTheList where other.step.seq > record.step.seq {
            if UndoRestoreSetAside.isMade(other.step, inWorkingFolder: folder.id) {
                later.append(other)
            }
        }
        return later
    }

    /// Every file the step itself writes: not one it keeps true by a rule,
    /// the section's front page.
    private static func filesWritten(by step: UndoStep) -> [String] {
        var contentAlone: UndoStep = step
        contentAlone.ops = []
        for op in step.ops where op.knownKind != .recompute {
            contentAlone.ops.append(op)
        }
        return UndoRestoreSetAside.pathsNamed(by: contentAlone)
    }

    private static func nothingIsPartWay(
        _ step: UndoStep, setAside written: [String], root: URL, journal: UndoJournal
    ) -> Bool {
        var everyFileIsWritten: Bool = true
        for path in filesWritten(by: step) where !UndoRestoreSetAside.isInsideAny(path, written) {
            everyFileIsWritten = false
        }
        if everyFileIsWritten {
            return true
        }
        var isWhollyBefore: Bool = true
        var isWhollyAfter: Bool = true
        for file in UndoRecovery.fileStates(of: step, root: root, journal: journal) {
            if file.state != .before {
                isWhollyBefore = false
            }
            if file.state != .after {
                isWhollyAfter = false
            }
        }
        return isWhollyBefore || isWhollyAfter
    }
}

import Foundation

/// A step by its number on the list it was made on.
nonisolated struct UndoStepOnItsList: Equatable, Sendable {

    // MARK: - Stored properties

    let seq: Int
    let list: UndoJournal

    // MARK: - Functions

    static func == (first: UndoStepOnItsList, second: UndoStepOnItsList) -> Bool {
        return first.seq == second.seq && first.list.folderURL == second.list.folderURL
    }
}

/// The classes unticked at Deploy, published again as Cancel is chosen over a
/// front page that could not follow (#1068, ruling 227.2; `class-planning.json`
/// → `sectionIndexPointer.whenItCannotFollow.atDeploy`): the hide is undone by
/// the one path every Undo takes, and its step is then off the list.
nonisolated enum UndoTakenBack {

    // MARK: - Functions

    /// Takes back `step` and no other, under later steps too (`answer`), with
    /// the section held as an Undo holds it. True when the pages are as they
    /// were before it.
    @MainActor
    static func takeBack(
        _ step: UndoStepOnItsList, folderPath: String, courseCode: String, sectionNumber: Int
    ) async -> Bool {
        let lease: UndoStepLease = UndoStepLease(folderPath: folderPath, courseCode: courseCode, section: sectionNumber)
        CourseActivity.beginUndoMove(lease)
        defer {
            CourseActivity.endUndoMove(lease)
        }
        let outcome: UndoOutcome = await step.list.undoNewestAndRederive(judged: .takingBack(step.seq))
        guard case .undone = outcome else {
            return false
        }
        await takeOffTheList(step)
        return true
    }

    /// What Undo would act on for a step that is taken back: `seq` itself,
    /// the newest or under later steps none of which writes one of its files,
    /// as a deploy of another section that ended meanwhile does not. Its files
    /// are the pages it changed and the front page it keeps true; a later step
    /// that only keeps the front page true by the same rule does not write
    /// it. Otherwise what Undo has, another step, so nothing moves. A later
    /// step or line that cannot be read may have written anything.
    static func answer(_ seq: Int, offer: UndoOffer, fold: UndoFold) -> UndoAvailability {
        if case .step(let newest) = offer.undo, newest.step.seq == seq {
            return offer.undo
        }
        var named: UndoStepRecord? = nil
        for record in offer.offered where record.step.seq == seq {
            named = record
        }
        guard let named, named.phase == .done, named.isReadable,
              !fold.barrierBlocks(above: named, expiredThrough: seq - 1) else {
            return offer.undo
        }
        for later in fold.stepsOnTheList where later.step.seq > seq {
            if !later.isReadable || UndoLaterChange.writesAFile(of: named.step, later.step) {
                return offer.undo
            }
        }
        return .step(named)
    }

    /// Redo does not have it either.
    @concurrent
    private static func takeOffTheList(_ step: UndoStepOnItsList) async {
        try? step.list.withLock(waitingAtMost: UndoSwitch.finishWaitSeconds) { (writer: UndoJournalWriter) in
            guard writer.fold.records[step.seq]?.phase == .undone else {
                return
            }
            try writer.append(UndoEventLine(seq: step.seq, event: .dropped))
            try writer.sync()
        }
    }
}

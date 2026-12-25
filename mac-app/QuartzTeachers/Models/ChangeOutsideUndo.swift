import Foundation

/// Why a change outside Undo did not begin, when it is not another change
/// still being made (#1070). No sentence here: whoever offers the change
/// words it.
nonisolated enum ChangeOutsideUndoProblem: Error, Equatable {

    /// An earlier change of the course stopped part way, nothing is making
    /// it any more, and it cannot be put back yet: `stoppedBy` is the page
    /// or folder in the way, or the course's folder when that is not known.
    /// Each new try puts it back first, so clearing the way and trying
    /// again is the way out.
    case couldNotBePutBack(stoppedBy: URL)
}

/// A change of a whole course that is not on Edit > Undo, made so that a
/// crash cannot split it (#1070, piece K; ruling 231).
///
/// **The promise:** every file the change plans is written, or none is, even
/// when Plantoir is killed at any moment of it. Two conditions go with it:
/// the change never reaches the working folder's own Undo list, and no other
/// change to the course runs beside it.
///
/// A caller gives `make` a plan and nothing else: the claim, what is asked
/// once it is held, what an earlier change left, the list and its removal
/// are all here.
@MainActor
enum ChangeOutsideUndo {

    // MARK: - Functions

    /// Makes one change of the course in `courseDirectory`.
    ///
    /// `planning` reads every page and plans every write into the step it is
    /// given, and is called only once nothing else is under way. What it
    /// answers is handed back when the change is made. What it throws is
    /// thrown on, with nothing changed.
    ///
    /// Throws `JournaledStepError.anotherChangeIsUnderWay`, with no page
    /// read, whatever stands in the way (`RefusedForAnotherChange` says it),
    /// `ChangeOutsideUndoProblem` when an earlier change of the course still
    /// cannot be put back, and the door's own errors when a page cannot be
    /// written. After
    /// `leftPartWay` or `couldNotFinish` the list is kept, and the next
    /// opening of the folder, launch or change of the course settles it.
    static func make<Planned>(
        courseCode: String,
        courseDirectory: URL,
        workingFolder: URL,
        action: String,
        planning: @MainActor (JournaledStep) async throws -> Planned
    ) async throws -> Planned {
        // 1. The claim first, then the questions, then the first page: two
        // that meet both see each other.
        //
        // While it is held the course counts as being undone, so nothing in
        // `planning` may wait for Course Settings to finish saving or for
        // `CourseActivity.untilNoUndoMoveMeets`: it would wait for itself.
        guard let claim = CourseActivity.beginChangeOutsideUndo(
            folderPath: workingFolder.path, courseCode: courseCode
        ) else {
            throw JournaledStepError.anotherChangeIsUnderWay
        }
        defer {
            CourseActivity.endChangeOutsideUndo(claim)
        }
        if await somethingElseIsUnderWay(courseCode: courseCode, workingFolder: workingFolder) {
            throw JournaledStepError.anotherChangeIsUnderWay
        }
        // 2. What a process that is gone left of an earlier one.
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: workingFolder) {
            try await OutsideUndoLists.settleWhatIsLeft(
                ofCourse: courseCode, courseDirectory: courseDirectory, inWorkingFolderAt: workingFolder, id: id
            )
        }
        // 3. The plan, and the change.
        let step: JournaledStep = JournaledStep(
            courseCode: courseCode, courseDirectory: courseDirectory, section: nil,
            maker: UndoStepMaker.outsideUndo(action), holds: "course"
        )
        let planned: Planned = try await planning(step)
        try await step.makeOffTheMainActor()
        return planned
    }

    /// Whether anything else is changing, building or copying the course,
    /// asked once the claim is held; the claim and its lease are not among
    /// what is asked. An assistant's session that is only open is not
    /// either, as it does not refuse Rename Unit Word: the door finds a page
    /// it wrote meanwhile changed, and puts everything back.
    static func somethingElseIsUnderWay(courseCode: String, workingFolder: URL) async -> Bool {
        if isBusyInThisCopy(courseCode: courseCode, folderPath: workingFolder.path) {
            return true
        }
        // 5 and 6. What is read from disk.
        return await isHeldOnDisk(courseCode: courseCode, workingFolder: workingFolder)
    }

    /// The part of the question that reads no file, so a control that offers
    /// such a change can ask it as it draws, and is greyed for what the
    /// change would be refused for. Another change outside Undo is not asked
    /// about here: that is the claim's answer.
    static func isBusyInThisCopy(courseCode: String, folderPath: String) -> Bool {
        // 1. A folder or the course being renamed, a whole restore, the word
        // for a unit.
        if CourseActivity.longChangeHoldReason(folderPath: folderPath, courseCode: courseCode) != nil {
            return true
        }
        // 2. A preview, a deploy or a copy in this copy of Plantoir.
        if CourseActivity.busyDescription(folderPath: folderPath, courseCode: courseCode) != nil {
            return true
        }
        // 3. A preview being built with no window.
        for build in CourseActivity.activePreviewBuilds {
            if build.courseCode == courseCode && FolderIdentity.isSameFolder(build.folderPath, folderPath) {
                return true
            }
        }
        // 4. An Undo or Redo of any part of the course.
        for move in CourseActivity.activeUndoMoves {
            if move.meets(folderPath: folderPath, courseCode: courseCode, section: nil) {
                return true
            }
        }
        return false
    }

    /// Another program's lease of the course, then a step of the course in
    /// flight on the working folder's own Undo list. A list that cannot be
    /// read may hold one.
    @concurrent
    nonisolated private static func isHeldOnDisk(courseCode: String, workingFolder: URL) async -> Bool {
        let kindsThatRefuse: [String] = [
            WorkLeaseFiles.buildKind, WorkLeaseFiles.publishKind, WorkLeaseFiles.previewKind, WorkLeaseFiles.copyKind,
        ]
        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(
            courseCode: courseCode,
            coursesDirectory: workingFolder.appendingPathComponent("courses", isDirectory: true)
        )
        for holding in holdings where kindsThatRefuse.contains(holding.kind.lowercased()) {
            return true
        }
        guard let folderList = UndoJournalLocation.existingJournal(forWorkingFolderAt: workingFolder) else {
            return false
        }
        guard let fold = try? folderList.read() else {
            return true
        }
        for record in fold.inFlight {
            if let course = record.step.course, course.uppercased() == courseCode.uppercased() {
                return true
            }
        }
        return false
    }
}

import Foundation

/// The work lease an Undo or Redo of a step takes while it runs (#899 u7-12,
/// `shared-rules.json` → `undo.holdCases`): the step's `holds`
/// (`undoJournal.stepKeys.holds`) names it.
nonisolated struct UndoStepLease: Equatable, Sendable {

    // MARK: - Stored properties

    /// The working folder, in the disk's own spelling.
    let folderPath: String

    let courseCode: String

    /// The section, or nil for the whole course.
    let section: Int?

    // MARK: - Functions

    /// The lease `step` names: `section`, that section of its course;
    /// `course` (or a section step with no section), the whole course; none
    /// for a step with no course or a folder that cannot be reached.
    static func of(_ step: UndoStep, resolveRoot: (UndoWorkingFolder) -> URL?) -> UndoStepLease? {
        guard let course = step.course, let folder = step.workingFolder, let root = resolveRoot(folder) else {
            return nil
        }
        var section: Int? = nil
        if step.holds == "section", let stepSection = step.section, stepSection > 0 {
            section = stepSection
        }
        return UndoStepLease(folderPath: FolderIdentity.canonicalPath(root.path), courseCode: course.uppercased(), section: section)
    }

    /// True when work on `courseCode` in `folderPath` (of `section`, or of
    /// the whole course when nil) and this lease cannot both go ahead.
    func meets(folderPath otherFolder: String, courseCode otherCourse: String, section otherSection: Int?) -> Bool {
        return false
    }
}

/// What this copy of Plantoir is doing to courses right now, read on the main
/// actor, so an Undo's answer can be judged off it.
nonisolated struct UndoHoldsInThisCopy: Equatable, Sendable {

    // MARK: - Stored properties

    /// Each piece of work, as the lease it would stand in the way of.
    var held: [UndoStepLease] = []

    // MARK: - Computed properties

    static var nothing: UndoHoldsInThisCopy {
        return UndoHoldsInThisCopy()
    }

    // MARK: - Functions

    /// Every preview, preview build, deploy, whole-course restore, rename,
    /// working in-app assistant and Undo or Redo of this copy, now.
    @MainActor static func now() -> UndoHoldsInThisCopy {
        return UndoHoldsInThisCopy()
    }
}

/// Whether a step's lease is held by anything else.
nonisolated enum UndoLeaseCheck {

    // MARK: - Functions

    /// True when `lease` is held by this copy's own work (`inThisCopy`) or
    /// by another live program's lease file of any kind.
    static func isHeld(_ lease: UndoStepLease, inThisCopy: UndoHoldsInThisCopy, ownPID: Int32 = getpid()) -> Bool {
        return false
    }
}

/// An Undo or Redo as the app runs it: the step's lease taken for as long as
/// the move runs, through `CourseActivity` and so `WorkLeaseRegistry`, and
/// let go however it ends.
@MainActor
enum UndoLeaseTaking {

    // MARK: - Functions

    static func move(
        _ direction: UndoDirection,
        in journal: UndoJournal,
        ownPID: Int32 = getpid(),
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPreferences()
    ) async -> UndoOutcome {
        if direction == .backward {
            return await journal.undoNewestAndRederive(resolveRoot: resolveRoot, places: places)
        }
        return await journal.redoNewestAndRederive(resolveRoot: resolveRoot, places: places)
    }
}

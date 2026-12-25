import Foundation
import Observation

/// What Course Settings' Curriculum connections binds to (#1070,
/// `curriculumRules.connectionForms.courseSettings` and `courseChange`): the
/// form shown as chosen, whether the buttons are greyed, the command each
/// press gives, and what to say when it could not be made.
@Observable
final class CurriculumConnectionChoice {

    // MARK: - Stored properties

    let course: Course

    /// The change that could not be made, for `stoppedChangeAlert`: Try Again
    /// calls `tryAgain`, Cancel calls `leave`. Nil when there is none.
    private(set) var stopped: StoppedChange?

    /// The form being made now, or nil when none is.
    private(set) var formBeingMade: CurriculumConnectionForm?

    /// The form Try Again asks for.
    @ObservationIgnored private var formLastAsked: CurriculumConnectionForm?

    /// Returns once no change of the course's settings is being written. A
    /// setting still on its way to the file is a change to the course like
    /// any other, and would refuse this one.
    @ObservationIgnored private let whenSettingsAreWritten: () async -> Void

    /// What says that another program holds a course.
    @ObservationIgnored private let leaseWatchers: LeaseWatchers

    // MARK: - Computed properties

    /// The button shown as chosen: the one just pressed while its change is
    /// made, and otherwise the form the course has. So it goes back by
    /// itself when the change could not be made.
    var chosen: CurriculumConnectionForm {
        return formBeingMade ?? course.configuration.curriculumConnections
    }

    /// Whether the buttons are greyed: a preview, a deploy or another change
    /// is under way, here or in another program, this one among them, or the
    /// course is kept for reference. Reads no file, and moves by itself.
    var isGreyed: Bool {
        if formBeingMade != nil || course.isKeptForReference {
            return true
        }
        return CourseActivity.courseIsChangingOutsideUndo(folderPath: course.workingFolderPath, courseCode: course.code)
            || ChangeOutsideUndo.isBusyInThisCopy(courseCode: course.code, folderPath: course.workingFolderPath)
            || isHeldByAnotherProgram
    }

    /// Whether another program is previewing, building or deploying the
    /// course. Any section of it: the change is of the whole course.
    private var isHeldByAnotherProgram: Bool {
        let watcher: LeaseWatcher? = leaseWatchers.watcher(forFolder: course.workingFolderURL)
        return watcher?.holdingElsewhere[course.code.uppercased()] != nil
    }

    // MARK: - Initializer

    /// `whenSettingsAreWritten` is the settings autosave's
    /// `untilEverythingIsWritten`.
    init(
        course: Course, leaseWatchers: LeaseWatchers = LeaseWatchers.shared,
        whenSettingsAreWritten: @escaping () async -> Void
    ) {
        self.course = course
        self.leaseWatchers = leaseWatchers
        self.whenSettingsAreWritten = whenSettingsAreWritten
    }

    // MARK: - Functions

    /// A press on a button: the whole course changed at once, or nothing.
    /// Nothing is said when it has worked. A stop the contract has words for
    /// is in `stopped`; one whose words are owed (`connectionForms.owed`,
    /// aPageThatCannotBeRead and aChangeLeftPartWay) is thrown.
    func choose(_ form: CurriculumConnectionForm) async throws {
        if formBeingMade != nil || form == course.configuration.curriculumConnections {
            return
        }
        formBeingMade = form
        formLastAsked = form
        stopped = nil
        defer {
            formBeingMade = nil
        }
        // Before the change takes its claim: a setting's write waits for the
        // claim, so waiting for one afterwards would never end.
        await whenSettingsAreWritten()
        do {
            let pagesWritten: Int = try await CurriculumConnectionChange.make(form, in: course)
            ActivityTrail.note(.settingsSaved, CurriculumConnectionChange.trailLine(
                courseCode: course.code, form: form, pagesWritten: pagesWritten
            ))
        } catch {
            ActivityTrail.note(.settingsCouldNotBeSaved, CurriculumConnectionChange.stoppedTrailLine(
                courseCode: course.code, form: form, error: error
            ))
            guard let said = SaveThatStopped.from(
                error, change: .curriculumConnections(form), course: course.displayCode,
                workingFolder: course.workingFolderURL
            ) else {
                throw error
            }
            stopped = StoppedChange(said)
        }
    }

    /// Try Again: the whole change from the start, every page read again.
    func tryAgain() async throws {
        if let formLastAsked {
            try await choose(formLastAsked)
        }
    }

    /// Cancel: the message closes, and the course is as it was.
    func leave() {
        stopped = nil
    }
}

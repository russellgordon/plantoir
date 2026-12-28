import Foundation
import Observation

/// What Course Settings' Curriculum connections binds to (#1070,
/// `curriculumRules.connectionForms.courseSettings` and `courseChange`): the
/// form shown as chosen, whether the buttons are greyed and why, the command
/// each press gives, and what to say when it could not be made.
@Observable
final class CurriculumConnectionChoice {

    // MARK: - Stored properties

    let course: Course

    /// The change that could not be made, or only some of which was, for
    /// `stoppedChangeAlert`: Try Again calls `tryAgain`, Cancel and Not Now
    /// `leave`, Finish and Put Everything Back `settle`. Nil when there is none.
    private(set) var stopped: StoppedChange?

    /// A button has worked, and another program's versions of two or more
    /// pages were kept: said in a table (`versionsKeptSheet`, ruling 224.G1).
    var versionsKept: AnotherProgramChangedAPage?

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

    /// The one line under the buttons while they are greyed
    /// (`courseSettings.whyGreyed`, ruling 238.5): of the things in the way,
    /// the first in the contract's order, any other work of another program
    /// last (ruling 240.2). Nil while nothing is in the way, and for what no
    /// line is ruled for: a course kept for reference, and this change or an
    /// Undo, each over in a moment.
    var whyGreyed: String? {
        if formBeingMade != nil || course.isKeptForReference {
            return nil
        }
        let folderPath: String = course.workingFolderPath
        if let longChange = CourseActivity.longChangeHoldReason(folderPath: folderPath, courseCode: course.code) {
            return longChange
        }
        if CourseActivity.courseIsBeingCopied(folderPath: folderPath, courseCode: course.code) || isCopiedByAnotherProgram {
            return CourseActivity.availableOnceTheCopyIsSaved
        }
        if let previewOrDeploy = CourseActivity.availableOnce(isPreviewing: isPreviewed, isDeploying: isDeployed) {
            return previewOrDeploy
        }
        return isHeldByAnotherProgram ? CourseActivity.availableOnceAnotherProgramHasFinished : nil
    }

    /// This course's change left part way after Not Now, for the line at the
    /// top of its page (ruling 240.1); nil when there is none.
    var leftPartWay: ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: course.workingFolderPath, courseCode: course.code, sectionNumber: nil
        )
    }

    /// Whether a preview of any section is open or being made, here or in
    /// another program.
    private var isPreviewed: Bool {
        if CourseActivity.coursePreviewIsOpen(folderPath: course.workingFolderPath, courseCode: course.code) {
            return true
        }
        for build in CourseActivity.activePreviewBuilds {
            if build.courseCode == course.code && FolderIdentity.isSameFolder(build.folderPath, course.workingFolderPath) {
                return true
            }
        }
        for holding in leaseWatcher?.holdingElsewhere[course.code.uppercased()] ?? [] {
            if holding.kind.lowercased() == WorkLeaseFiles.previewKind {
                return true
            }
        }
        return false
    }

    /// Whether a deploy of any section is running, here or in another program.
    private var isDeployed: Bool {
        return CourseActivity.coursePublishIsRunning(folderPath: course.workingFolderPath, courseCode: course.code)
            || leaseWatcher?.aDeployIsRunning(forCourse: course.code) == true
    }

    private var isCopiedByAnotherProgram: Bool {
        return leaseWatcher?.copiedElsewhere.contains(course.code.uppercased()) == true
    }

    /// Whether another program is previewing, building, deploying or saving a
    /// copy of the course. Any section of it: the change is of the whole
    /// course.
    private var isHeldByAnotherProgram: Bool {
        return leaseWatcher?.holdingElsewhere[course.code.uppercased()] != nil || isCopiedByAnotherProgram
    }

    private var leaseWatcher: LeaseWatcher? {
        return leaseWatchers.watcher(forFolder: course.workingFolderURL)
    }

    /// Whether a change is being made, or one that stopped is still to be
    /// answered: the course read again meanwhile does not end either.
    var isStillNeeded: Bool {
        return formBeingMade != nil || stopped != nil || versionsKept != nil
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
    /// Nothing is said when it has worked. What stopped it is in
    /// `stopped`, a page that cannot be read included, and so is a change
    /// left part way (`courseChange.leftPartWay`). Thrown only when such a
    /// change can no longer be found, to finish or put back from here.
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
        // One left part way before this press is put back first, or it stands.
        let leftBefore: ChangeLeftPartWay? = leftPartWay
        do {
            let pagesWritten: Int = try await CurriculumConnectionChange.make(form, in: course)
            ActivityTrail.note(.settingsSaved, CurriculumConnectionChange.trailLine(
                courseCode: course.code, form: form, pagesWritten: pagesWritten
            ))
            if let leftBefore {
                await ChangesLeftPartWay.shared.tryNow(leftBefore)
            }
        } catch {
            ActivityTrail.note(.settingsCouldNotBeSaved, CurriculumConnectionChange.stoppedTrailLine(
                courseCode: course.code, form: form, error: error
            ))
            if let left = ChangeLeftPartWay.from(
                error, change: .curriculumConnections(form), course: course, section: nil
            ) {
                if let leftBefore {
                    // Put back before this press stopped too: only this one is left.
                    await ChangesLeftPartWay.shared.tryNow(leftBefore)
                }
                stopped = StoppedChange(left)
                return
            }
            if let leftBefore, error is ChangeOutsideUndoProblem {
                // It still cannot be put back: its own message again.
                stopped = StoppedChange(leftBefore.asItStandsNow())
                return
            }
            guard let said = SaveThatStopped.from(
                error, change: .curriculumConnections(form), course: course.displayCode,
                workingFolder: course.workingFolderURL
            ) else {
                throw error
            }
            stopped = StoppedChange(said)
            if let leftBefore {
                // Put back on this press's way, so the line goes too.
                await ChangesLeftPartWay.shared.tryNow(leftBefore)
            }
        }
    }

    /// Try Again: the whole change from the start, every page read again.
    func tryAgain() async throws {
        if let formLastAsked {
            try await choose(formLastAsked)
        }
    }

    /// Cancel: the message closes, and the course is as it was. Not Now: it
    /// closes, and the line stands (`leftPartWay`).
    func leave() {
        stopped = nil
    }

    /// Finish or Put Everything Back in the message: it closes when that has
    /// worked, and otherwise says what there is to say now.
    func settle(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async {
        say(await settled(left, wish))
    }

    /// The same two on the line, which stays when they have not worked: as on
    /// a section, only another program's version of a page is told.
    func settleFromTheLine(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async {
        if let toSay = await settled(left, wish), toSay.anotherProgramsVersion != nil {
            say(toSay)
        }
    }

    /// What a button's answer leaves to say: nothing, an alert, or a table of
    /// the versions another program saved.
    func say(_ toSay: ChangeLeftPartWay?) {
        stopped = nil
        guard let toSay else {
            return
        }
        if let kept = toSay.anotherProgramsVersion, kept.isSaidInATable {
            versionsKept = kept
        } else {
            stopped = StoppedChange(toSay)
        }
    }

    private func settled(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async -> ChangeLeftPartWay? {
        if wish == .everythingMade {
            return await ChangesLeftPartWay.shared.finish(left)
        }
        return await ChangesLeftPartWay.shared.putEverythingBack(left)
    }
}

import Foundation

/// Changes a course's code.
///
/// A teacher looks a course up by its code — it is how the wizard finds
/// ready-made content — but the code they typed at setup can turn out to be
/// the wrong one, and a course they cannot rename is a course they have to
/// build again. So this exists, and it is deliberately small: renaming moves
/// the folder and rewrites the code inside the course's own settings, and
/// that is all.
///
/// **What renaming deliberately does NOT touch**, each for its own reason:
///
/// * **The course's NAME.** "Introduction to Computer Science, Grade 11" is
///   the teacher's own wording, editable in Course Settings. Rewriting a
///   title they may have hand-written, because they changed a code, is the
///   kind of helpfulness that loses work.
/// * **Backups and archives.** They stay in `courses/_backups/<OLD CODE>/`
///   under the names they were made with, because that is what they are: a
///   copy of the course as it stood, when it was called that. Restoring one
///   still works — `CourseRestorer` names the restored folder after the item
///   rather than after whatever the zip happens to hold inside.
/// * **The published website.** Where a section publishes to is recorded
///   INSIDE the course folder (`.netlify_sites/section<N>.json`), so it
///   travels with the move and the site's address does not change. A rename
///   is a change to the teacher's filing, not a move of their students' URL.
///
/// The one thing renaming has to break is a scheduled publish: those are
/// alarms held outside the working folder, addressed by the old code, and
/// after a rename they would fire at a course that is no longer there. They
/// are turned off, and the teacher is TOLD — see `noticeAfterRenaming`.
enum CourseRenamer {

    // MARK: - Types

    /// Why a rename could not go ahead, in words a teacher can act on.
    enum Problem: LocalizedError {
        case codeCannotBeUsed(String)
        case somethingIsAlreadyThere(String)
        case settingsCouldNotBeWritten(String)
        case folderCouldNotBeMoved(String)

        var errorDescription: String? {
            switch self {
            case .codeCannotBeUsed(let reason):
                return reason
            case .somethingIsAlreadyThere(let code):
                return "There is already something called \(code) in this working folder."
            case .settingsCouldNotBeWritten(let reason):
                return "The course's settings could not be saved: \(reason)"
            case .folderCouldNotBeMoved(let reason):
                return "The course's folder could not be renamed: \(reason)"
            }
        }
    }

    /// Something a teacher has to be told after a rename that otherwise
    /// succeeded.
    struct Notice: Identifiable {

        // MARK: - Stored properties

        let title: String
        let message: String

        // MARK: - Computed properties

        var id: String {
            return title + message
        }
    }

    /// A rename held up by a question about Obsidian.
    ///
    /// Renaming moves the course's folder, and that folder IS the Obsidian
    /// vault. Obsidian's file watcher is anchored to a folder's identity, so
    /// a vault open on that course goes on showing files that are no longer
    /// there — the same thing that happens if the folder is renamed in
    /// Finder. Obsidian has no way to close ONE vault, so putting it right
    /// means closing Obsidian altogether, which is a big enough thing to do
    /// to somebody else's application that it is asked about first.
    struct ObsidianRequest: Identifiable {

        // MARK: - Stored properties

        let course: Course
        let requestedCode: String

        /// EVERY vault open when the rename was asked for, not just this
        /// course's. Closing Obsidian closes all of them, and relaunching
        /// does not bring them back — measured — so the whole set has to be
        /// remembered and opened again.
        let openVaultPaths: [String]

        // MARK: - Computed properties

        var id: String {
            return "\(course.code)-\(requestedCode)"
        }
    }

    /// What renaming did BEYOND moving the folder, so the teacher can be
    /// told rather than left to find out when a publish does not happen.
    struct Outcome {

        // MARK: - Stored properties

        /// The code the course now has.
        let newCode: String

        /// Sections whose scheduled publish was turned off.
        let stoppedScheduledSections: [Int]

        /// Sections whose scheduled publish could not be turned off — rare,
        /// and worth saying out loud, because one of those may still try to
        /// run against a course that has moved.
        let unstoppedScheduledSections: [Int]

        // MARK: - Computed properties

        /// True when nothing happened that the teacher needs telling about.
        var isQuiet: Bool {
            return stoppedScheduledSections.isEmpty && unstoppedScheduledSections.isEmpty
        }
    }

    /// The scheduled publishes a rename plans off: each one planned, by its
    /// target and section, and the sections with one whose files cannot be
    /// read now.
    nonisolated struct PlannedSchedules: Sendable {

        // MARK: - Stored properties

        let planned: [PlannedSchedule]
        let unreadableSections: [Int]
    }

    /// One scheduled publish planned off: its target and its section.
    nonisolated struct PlannedSchedule: Sendable {

        // MARK: - Stored properties

        let target: String
        let section: Int
    }

    /// A scheduled publish of the course, as `agentsOwnedBy` listed it: its
    /// own label and its section (#899 pm-5).
    nonisolated struct OwnedSchedule: Sendable {

        // MARK: - Stored properties

        let label: String
        let section: Int
    }

    /// How making a rename's step ended (#899 pm-5): made, with each
    /// schedule launchd would not let go, or refused, with what it said.
    nonisolated enum MadeStep: Sendable {
        case made(schedulesNotLetGo: [String])
        case refused(said: String)
        /// Refused because the Undo list is held by another change to the
        /// course (#899 u7-22): nothing moved.
        case refusedForAnotherChange(listIsBusy: Bool)
    }

    /// Why a rename could not go ahead, with the title for the course it was
    /// asked of: the selection may have moved on by the time it is shown.
    struct CouldNotRename: Equatable {

        // MARK: - Stored properties

        let title: String
        let message: String

        // MARK: - Initializer

        init(course: Course, message: String) {
            self.title = CourseRenamer.couldNotRenameTitle(course: course.displayCode)
            self.message = message
        }
    }

    // MARK: - Stored properties

    /// The action a rename's step is named for (U7g's title: Undo Rename
    /// Course), made by the menu, as the shelf's group rename is.
    static let renameCourseAction: String = "renameCourse"

    /// The titles of `noticeAfterRenaming` (`problemMessages.afterRenamingACourse`).
    nonisolated static let scheduledDeploysTurnedOffTitle: String = "Deploying on a schedule was turned off."
    nonisolated static let scheduledDeployMayStillRunTitle: String = "A scheduled deploy may still run."

    /// A test's seam: run once the rename's step is planned and before it
    /// is made (nil in the app).
    nonisolated static let stepIsPlannedSeam: LockedValue<(@Sendable () -> Void)?> = LockedValue(nil)

    /// `stepIsPlannedSeam`'s value, read and written under its lock (#1094).
    nonisolated static var stepIsPlanned: (@Sendable () -> Void)? {
        get {
            return stepIsPlannedSeam.value
        }
        set {
            stepIsPlannedSeam.value = newValue
        }
    }

    // MARK: - Functions

    /// The title when a course or a club could not be renamed, naming it as
    /// the sidebar still shows it: Windows' words too (ruling 225.9;
    /// `shared-rules.json` → `problemMessages`, `couldNotRename`).
    static func couldNotRenameTitle(course: String) -> String {
        return "\(course) could not be renamed."
    }

    /// Renames a course as ONE step through the door (#899 U4d-6), and
    /// reports what else had to change.
    ///
    /// Every refusal decided before the step is decided before anything is
    /// planned, exactly as before. Then the step is planned whole from what
    /// was read: the course's folder moved from `courses/<OLD>` to
    /// `courses/<NEW>`, judged by its listing; then `course_code` changed in
    /// `course_config.json`, named at its NEW place, the place the move takes
    /// it to (`undoJournal.opKinds.wholeOps`), from the bytes read now; then
    /// each scheduled publish of the course in this working folder taken off
    /// (`scheduledDeploy:<label>` to nil, standing apart). The door makes all
    /// of it or none, so the old fault this function's order used to guard
    /// against (a folder called one thing carrying settings that say another)
    /// cannot happen: the app reads the code from the folder name and the
    /// site builder from the settings, and the two change together.
    ///
    /// Planned and made off the main actor (#899 pm-5), so the window never
    /// freezes while a course with many pages is judged and moved: the
    /// folder's listing and the scheduled publishes are planned, and the
    /// step made, in a detached task, the step (`Sendable`, #1094) handed
    /// over as `SpecialFolderRenamer.make` hands it (pm-4 lets launchd's schedules
    /// be written from any thread). What touches `Course`, an `@Observable`
    /// model of the main actor, is read before and finished after, on the
    /// main actor. From the first claim to the answer the course is claimed
    /// under its old code and its new one (`CourseActivity.beginCourseRename`),
    /// so every other act on it greys or is refused and a quit waits. The
    /// built website outside the working folder is no op of the step, but
    /// goes with the folder before the step is closed (#1158).
    @discardableResult
    static func rename(
        _ course: Course,
        to requestedCode: String,
        coursesDirectoryURL: URL,
        existingCodes: [String],
        runner: LaunchControlRunning = LaunchControl()
    ) async throws -> Outcome {
        // A reference course's folder name carries its school year and its
        // `course_code` is deliberately the real code — the one pair in the
        // product allowed to disagree. Renaming rewrites `course_code` to
        // match the folder, which would replace the code a teacher reads with
        // a suffixed one on every surface. The year is changed from its own
        // menu item instead; the folder is not renamed at all.
        if course.isKeptForReference {
            throw ReferenceCourseIsFrozen(displayCode: course.displayCode)
        }
        let newCode: String = CourseCodeRule.normalized(requestedCode)
        if let reason = CourseCodeRule.problem(
            requestedCode, existingCodes: existingCodes, currentCode: course.code
        ) {
            throw Problem.codeCannotBeUsed(reason)
        }
        if newCode.isEmpty || newCode == course.code {
            // Nothing typed, or the same code typed again. Not an error —
            // the teacher changed their mind, which is allowed.
            return Outcome(newCode: course.code, stoppedScheduledSections: [], unstoppedScheduledSections: [])
        }

        let destinationURL: URL = coursesDirectoryURL.appendingPathComponent(newCode)
        if FileManager.default.fileExists(atPath: destinationURL.path) {
            throw Problem.somethingIsAlreadyThere(newCode)
        }

        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let previousCode: String = course.code
        // Claimed before the first wait, and given back however the rename
        // ends.
        guard let claim = CourseActivity.beginCourseRename(
            folderPath: workingFolderURL.path, from: previousCode, to: newCode
        ) else {
            throw Problem.codeCannotBeUsed(CourseActivity.folderRenameIsUnderWay(course: previousCode))
        }
        defer {
            CourseActivity.endFolderRename(claim)
        }
        // A change of the whole course outside Undo that began before the
        // claim (#1070): it asks about a rename once it holds its own.
        if CourseActivity.courseIsChangingOutsideUndo(folderPath: workingFolderURL.path, courseCode: previousCode) {
            throw Problem.codeCannotBeUsed(RefusedForAnotherChange.said(
                RefusedForAnotherChange.renameCourse(course: course.displayCode, listIsBusy: false)
            ))
        }

        // Named under the NEW code: the course the sidebar shows once the
        // step has landed, and the one an Undo names.
        let step: JournaledStep = JournaledStep(
            courseCode: newCode, courseDirectory: destinationURL, section: nil,
            maker: UndoStepMaker(madeBy: "menu", action: renameCourseAction), holds: "course"
        )
        step.places = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))

        // The folder's move, judged by its listing, off the main actor. A
        // folder whose content cannot be read cannot be judged as a pair, so
        // nothing is planned and nothing is changed.
        let sourceURL: URL = course.directoryURL
        let moveIsPlanned: Bool = await Task.detached(priority: .userInitiated) {
            return step.moveFolder(sourceURL, to: destinationURL)
        }.value
        if !moveIsPlanned {
            let refusal: UndoRefusal = .cannotTellNow(path: sourceURL.path)
            let refused: JournaledStepError = .refused(refusal, fileName: sourceURL.lastPathComponent)
            throw Problem.folderCouldNotBeMoved(refused.localizedDescription)
        }

        // `course_code`, from the bytes read now, named at its new place.
        let changeTheCode: ([String: Any]) -> [String: Any] = { values in
            var changed: [String: Any] = values
            changed["course_code"] = newCode
            return changed
        }
        let plannedCode: CourseConfiguration.PlannedWrite
        do {
            let read: Data = try Data(contentsOf: course.configFileURL)
            plannedCode = try course.configuration.planRecordOnDisk(
                changeTheCode,
                at: destinationURL.appendingPathComponent(course.configFileURL.lastPathComponent),
                read: read,
                into: step
            )
        } catch {
            throw Problem.settingsCouldNotBeWritten(error.localizedDescription)
        }

        // Asked BEFORE anything moves: after the move these are addressed by
        // a code no course has any more, and there would be no way to find
        // them. The alarms are listed here and read off the main actor.
        var owned: [OwnedSchedule] = []
        for agent in ScheduledDeployCleanup.agentsOwnedBy(
            courseCode: previousCode,
            sectionNumber: nil,
            inWorkingFolder: workingFolderURL
        ) {
            owned.append(OwnedSchedule(label: agent.label, section: agent.sectionNumber))
        }
        let schedules: PlannedSchedules = await Task.detached(priority: .userInitiated) {
            return CourseRenamer.planScheduledPublishesOff(owned, into: step)
        }.value

        stepIsPlanned?()
        let plannedCount: Int = schedules.planned.count
        let made: MadeStep = await Task.detached(priority: .userInitiated) {
            return CourseRenamer.make(step, lettingGoOfUpTo: plannedCount)
        }.value
        let notTurnedOff: [String]
        switch made {
        case .made(let schedulesNotLetGo):
            notTurnedOff = schedulesNotLetGo
        case .refused(let said):
            throw Problem.folderCouldNotBeMoved(said)
        case .refusedForAnotherChange(let listIsBusy):
            throw RefusedForAnotherChange(
                firstParagraph: RefusedForAnotherChange.renameCourse(course: course.displayCode, listIsBusy: listIsBusy)
            )
        }
        course.configuration.finishRecord(plannedCode, changeTheCode)

        // The built website, outside the working folder and named after the
        // course's code, has gone with the folder inside the step
        // (`BuildOutputLocation.followRenamedCourse`), so a stop never leaves
        // it under the old code (#1158).

        var stopped: [Int] = []
        var unstopped: [Int] = schedules.unreadableSections
        for schedule in schedules.planned where notTurnedOff.contains(schedule.target) {
            if !unstopped.contains(schedule.section) {
                unstopped.append(schedule.section)
            }
        }
        for schedule in schedules.planned {
            if !unstopped.contains(schedule.section) && !stopped.contains(schedule.section) {
                stopped.append(schedule.section)
            }
        }
        return Outcome(newCode: newCode, stoppedScheduledSections: stopped, unstoppedScheduledSections: unstopped)
    }

    /// Makes the planned step, off the main actor (#899 pm-5). launchd may
    /// refuse to let a schedule go: the rest of the step is then made
    /// without it, and it is named as not turned off, as the rollover does,
    /// at most once per schedule planned.
    nonisolated static func make(_ step: JournaledStep, lettingGoOfUpTo plannedCount: Int) -> MadeStep {
        var notTurnedOff: [String] = []
        var tries: Int = 0
        while true {
            tries += 1
            do {
                try step.make()
                return .made(schedulesNotLetGo: notTurnedOff)
            } catch JournaledStepError.refused(.couldNotWrite(let path, _, _), _)
                where path.hasPrefix(UndoOp.scheduledDeployFamily + ":") && tries <= plannedCount {
                step.forgetExternal(path)
                notTurnedOff.append(path)
            } catch {
                if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                    return .refusedForAnotherChange(listIsBusy: RefusedForAnotherChange.listIsBusy(error))
                }
                return .refused(said: error.localizedDescription)
            }
        }
    }

    /// Plans each scheduled publish of the course in THIS working folder
    /// off, one `external` op per job, by its OWN label, read off disk
    /// (`ScheduledDeployCleanup.agentsOwnedBy`, asked by `rename` on the
    /// main actor), as the rollover plans them
    /// (`AssistToolRunner.planScheduledPublishesOff`). launchd is reached
    /// through the step's places, given the runner `rename` was given, so
    /// the suite never reaches the real `launchctl`; off the main actor
    /// since #899 pm-5.
    ///
    /// Asked of the alarms themselves rather than of a note of ours, the way
    /// the sidebar's clock is: a teacher can take one away without telling
    /// us, and acting on a list that says otherwise is how a rename ends up
    /// reporting that it turned off something that was never on.
    ///
    /// **Scoped to the working folder since 2026-09-20**, and it was a real
    /// fault before: a label was once the course code and section and
    /// nothing else (until #237), so a teacher with last year's working
    /// folder and this year's, both holding ICS3U section 1, would have a
    /// rename in the one cancel the other's live deploy and report success.
    /// Asking the agent list also finds a section whose alarm outlived its
    /// entry in the settings, which a walk over the settings cannot.
    nonisolated static func planScheduledPublishesOff(
        _ owned: [OwnedSchedule], into step: JournaledStep
    ) -> PlannedSchedules {
        var planned: [PlannedSchedule] = []
        var unreadable: [Int] = []
        for schedule in owned {
            let target: String = UndoScheduledDeploys.target(label: schedule.label)
            switch step.places.read(target) {
            case .value(let value):
                step.setExternal(target, from: value, to: nil)
                planned.append(PlannedSchedule(target: target, section: schedule.section))
            case .notSet:
                continue
            case .cannotTell:
                // Its files cannot be read now: left as it is, and said as
                // not turned off, which is true.
                if !unreadable.contains(schedule.section) {
                    unreadable.append(schedule.section)
                }
            }
        }
        return PlannedSchedules(planned: planned, unreadableSections: unreadable)
    }

    /// What the teacher is told after a rename, or nil when there is nothing
    /// to say — which is the ordinary case, and gets no interruption.
    ///
    /// The notice carries its own TITLE because it is not always about the
    /// same thing: turning a scheduled publish off is news a teacher can
    /// act on, while failing to turn one off is a warning. An alert headed
    /// "Renamed" would be true of both and useful for neither.
    static func noticeAfterRenaming(_ outcome: Outcome) -> Notice? {
        if outcome.isQuiet {
            return nil
        }

        var sentences: [String] = []
        if !outcome.stoppedScheduledSections.isEmpty {
            let sections: String = listed(outcome.stoppedScheduledSections)
            let isOne: Bool = outcome.stoppedScheduledSections.count == 1
            sentences.append(
                "\(sections) of \(outcome.newCode) \(isOne ? "was" : "were") set to deploy on "
                + "\(isOne ? "its" : "their") own. Renaming turned that off — set "
                + "\(isOne ? "it" : "them") again from the section's menu if you still want "
                + "\(isOne ? "it" : "them")."
            )
        }
        if !outcome.unstoppedScheduledSections.isEmpty {
            let sections: String = listed(outcome.unstoppedScheduledSections)
            let isOne: Bool = outcome.unstoppedScheduledSections.count == 1
            sentences.append(
                "\(sections) \(isOne ? "was" : "were") also set to deploy on "
                + "\(isOne ? "its" : "their") own, and Plantoir could not turn that off. "
                + "\(isOne ? "It" : "They") may still try to deploy under the old name."
            )
        }

        let title: String = outcome.unstoppedScheduledSections.isEmpty
            ? scheduledDeploysTurnedOffTitle
            : scheduledDeployMayStillRunTitle
        return Notice(title: title, message: sentences.joined(separator: "\n\n"))
    }

    /// What the teacher is asked before Obsidian is closed for them.
    ///
    /// Written as a whole sentence about what will happen rather than a
    /// warning about what might: Plantoir knows exactly what it is going to
    /// do, and an alert that says "may" when it means "will" teaches people
    /// to stop reading alerts.
    static func obsidianQuestion(openVaultCount: Int) -> String {
        let ending: String = openVaultCount > 1 ? "open your vaults again" : "open it again"
        return """
            Renaming moves this course’s folder, and Obsidian would keep showing files that are no longer there.

            Plantoir can close Obsidian, rename the course, and \(ending).
            """
    }

    /// What the teacher is asked before Obsidian is closed for an Undo or a
    /// Redo that moves a course's folder or takes it away (#899 U4d-6b,
    /// `UndoObsidianHold`), in Russell's words of 2026-12-12
    /// (`contracts/shared-rules.json` → `undo.wording`). Set in two short
    /// paragraphs, as the rename's own question is: what the step does to
    /// the folder Obsidian has open, then why Obsidian should be closed and
    /// the question. Redo Rename Course asks the forward rename's own
    /// question, word for word, because it is the rename happening again.
    static func obsidianQuestion(for question: UndoObsidianHold.Question, openVaultCount: Int) -> String {
        let removedReason: String = "To ensure that Obsidian does not show you files that have been removed by Plantoir, "
            + "Obsidian should be closed. Proceed, closing Obsidian for you?"
        switch question {
        case .redoRenameCourse:
            return obsidianQuestion(openVaultCount: openVaultCount)
        case .undoRenameCourse:
            return "Undo Rename Course moves this course’s folder back to its old name, "
                + "and the course is currently open in Obsidian.\n\n"
                + "To ensure that Obsidian does not show you files that are no longer there, "
                + "Obsidian should be closed. Proceed, closing Obsidian for you?"
        case .undoNewCourse:
            return "Undo New Course removes this course’s folder, which is currently open in Obsidian.\n\n"
                + removedReason
        case .undoInstallExampleCourse:
            return "Undo Install Example Course removes the example course’s folder, "
                + "which is currently open in Obsidian.\n\n" + removedReason
        case .undoImportForReference:
            return "Undo Import for Reference removes the imported course’s folder, "
                + "which is currently open in Obsidian.\n\n" + removedReason
        case .undoKeepACopyForReference:
            return "Undo Keep a Copy for Reference removes the copy’s folder, "
                + "which is currently open in Obsidian.\n\n" + removedReason
        case .undoRestoreFromArchive:
            return "Undo Restore from Archive removes this course’s folder, which is currently open in Obsidian.\n\n"
                + removedReason
        case .undoRestoreFromBackup:
            return "Undo Restore from Backup removes this course’s folder, which is currently open in Obsidian.\n\n"
                + removedReason
        case .redoRemoveCourse:
            return "Redo Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\n"
                + removedReason
        }
    }

    /// Redo Remove Course's question when the course has a deploy set for
    /// later (Round 39 number 3,
    /// `undo.wording.redoRemoveCourseObsidianQuestionWithScheduledDeploys`):
    /// Remove Course's own sentence about it, in a paragraph above
    /// "Proceed, closing Obsidian for you?".
    static func redoRemoveCourseObsidianQuestion(scheduledDeployWarning: String) -> String {
        return "Redo Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\n"
            + "To ensure that Obsidian does not show you files that have been removed by Plantoir, "
            + "Obsidian should be closed.\n\n"
            + scheduledDeployWarning + "\n\n"
            + "Proceed, closing Obsidian for you?"
    }

    /// The title of that question's alert, and of the rename's own (#1074):
    /// "<course> is open in Obsidian.", with its full stop (Russell, pm
    /// round 4: "Add to both").
    static func obsidianHoldTitle(course: String) -> String {
        return "\(course) is open in Obsidian."
    }

    /// Its button that closes Obsidian and takes the step; the other is
    /// Cancel, on Escape.
    static func obsidianHoldButton(for direction: UndoObsidianHold.Direction) -> String {
        switch direction {
        case .undo:
            return "Close Obsidian and Undo"
        case .redo:
            return "Close Obsidian and Redo"
        }
    }

    /// "Section 1", "Sections 1 and 2", "Sections 1, 2 and 4".
    static func listed(_ sectionNumbers: [Int]) -> String {
        var numbers: [String] = []
        for sectionNumber in sectionNumbers {
            numbers.append("\(sectionNumber)")
        }
        if numbers.count <= 1 {
            return "Section \(numbers.first ?? "")"
        }
        let last: String = numbers[numbers.count - 1]
        var leading: [String] = []
        for index in 0..<(numbers.count - 1) {
            leading.append(numbers[index])
        }
        return "Sections \(leading.joined(separator: ", ")) and \(last)"
    }
}

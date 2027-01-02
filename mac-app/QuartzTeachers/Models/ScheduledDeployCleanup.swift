import Foundation

/// A scheduled deploy must not outlive the course it was set for.
///
/// **The fault.** Removing a course, or one of its sections, archived the
/// folder and left the alarm standing. The plist is outside the working folder,
/// addressed by the course code, and `StartCalendarInterval` carries no year —
/// so it was loaded again at the next login and came due on the same date the
/// following year, against whatever was in the folder by then. Usually that
/// ends in `deploy.sh` refusing ("Course folder not found on host"); the edge
/// that does not is a teacher who removes last year's ICS3U and creates this
/// year's with the same code, which is the ordinary September sequence.
/// Measured, and worse than the issue said: a course that deploys to a FOLDER
/// or to Cloudflare Pages does not refuse at all — it builds the NEW course and
/// reports success.
///
/// **Why the orchestration is here and not in the sidebar.** The cancel has to
/// be somewhere a test can drive: no test in the suite constructs `SidebarView`
/// — every reference to it is to a static member — so a cancel living in the
/// view could be proved only by proving the helper it calls, and a later edit
/// that dropped the call would leave the suite green.
///
/// **Why it is not inside `CourseArchiver`.** `CourseArchiverTests` and
/// `CourseRestorerTests` build an ICS3U fixture and set no
/// `launchAgentsDirectoryOverride`. A cancel inside the archiver, with the real
/// `LaunchControl` as its default, would boot out and delete a REAL ICS3U
/// schedule on the machine running the suite. So the runner is injected here
/// and the archiver stays as it is.
///
/// **The order is read first, archive, then ONE step** (#899 u7-3;
/// `contracts/shared-rules.json` → `scheduledDeployCancellation.order`): the
/// scheduled deploys are read, the course or section is archived, and then
/// the folder's removal and the deploys' cancellation are made as one Undo
/// step, all or none. A removal that fails leaves the deploy set, so a course
/// still there never loses its alarm, and a course that is gone never keeps
/// one.
///
/// **Everything here is scoped to ONE working folder** by the plist's
/// `WorkingDirectory` — see `ScheduledDeploy.agents(inWorkingFolder:)` for what
/// goes wrong without that.
@MainActor
enum ScheduledDeployCleanup {

    // MARK: - Types

    /// Why a scheduled deploy was turned off, in the words the trail uses.
    ///
    /// One trail event with several reasons rather than one event each: a
    /// teacher reading the trail wants to know their overnight deploy was
    /// turned off and by what, and the difference between two ways of removing
    /// something means nothing to them. Three when this was written; four
    /// since a course could be kept for reference.
    nonisolated enum Reason {

        /// The whole course was removed from the sidebar.
        case courseWasRemoved

        /// One section was removed from the sidebar.
        case sectionWasRemoved

        /// The moment it was set for had gone by, by more than the course
        /// allows.
        case theDayItWasSetForHadGoneBy

        /// The course is kept for reference now, so it is never deployed —
        /// and an alarm set before that is an alarm for a deploy that will be
        /// refused at half six with nobody there to read the refusal.
        case theCourseIsKeptForReference

        /// The run read the course's settings when it fired and could not
        /// deploy the way the course is set now (#323).
        case itCouldNotDeployAsTheCourseIsSetNow

        // MARK: - Computed properties

        /// The end of the trail line: "turned off a scheduled deploy …".
        var trailPhrase: String {
            switch self {
            case .courseWasRemoved:
                return "because the course was removed"
            case .sectionWasRemoved:
                return "because that section was removed"
            case .theDayItWasSetForHadGoneBy:
                return "because the day it was set for had gone by"
            case .theCourseIsKeptForReference:
                return "because the course is kept for reference"
            case .itCouldNotDeployAsTheCourseIsSetNow:
                return "because it could not deploy the way the course is set now"
            }
        }
    }

    /// What turning scheduled deploys off actually managed.
    struct Outcome: Equatable {

        // MARK: - Stored properties

        /// Sections whose scheduled deploy was turned off.
        let stopped: [Int]

        /// Sections whose scheduled deploy could not be turned off — rare, and
        /// never swallowed, because one of those may still try to run.
        let unstopped: [Int]

        /// The deploys that were turned off.
        var turnedOff: [ScheduledDeploy.Agent] = []

        // MARK: - Computed properties

        /// True when nothing happened that anybody needs telling about.
        var isQuiet: Bool {
            return stopped.isEmpty && unstopped.isEmpty
        }
    }

    /// What a removal did, for the view to turn into an alert or into nothing.
    struct RemovalResult {

        // MARK: - Stored properties

        /// Sections whose scheduled deploy was turned off on the way.
        let stoppedSections: [Int]

        /// True when the course or section really was archived and removed.
        let didRemove: Bool

        /// What to tell the teacher, or nil when it all went through.
        ///
        /// Nothing is said here about a cancel that WORKED: `stoppedSections`
        /// becomes the window's banner (`TurnedOffDeployBanner`).
        let problem: String?

        /// The course's materials could not be copied, so nothing was done:
        /// said in an alert of its own (`WorkspaceModel.say`).
        var materialsNotCopied: MaterialsNotCopied? = nil
    }

    // MARK: - Stored properties

    /// The sentences a teacher reads.
    ///
    /// Retyped from `contracts/shared-rules.json` →
    /// `scheduledDeployCancellation.wording` and pinned against it by
    /// `ScheduledDeployCleanupTests`, the same arrangement
    /// `ScheduledPublishOutcome.sentence(for:course:section:)` uses. They are
    /// NOT in `AssistWording`: the assistant says none of this, and a sentence
    /// belongs beside the act that produces it.
    ///
    /// The singular and plural renderings are separate strings rather than one
    /// string with a verb placeholder, for the reason
    /// `AssistWording.linkedClassesWereLeftAlone` is a pair: one rendering
    /// cannot show both branches, and a contract holding half a sentence is a
    /// contract the other platform has to finish by guessing.
    static func warningForRemovingACourse(courseCode: String, sections: [Int]) -> String {
        let listed: String = CourseRenamer.listed(sections)
        if sections.count == 1 {
            return "\(listed) of \(courseCode) is set to deploy on its own. "
                + "Removing \(courseCode) turns that off."
        }
        return "\(listed) of \(courseCode) are set to deploy on their own. "
            + "Removing \(courseCode) turns that off."
    }

    static func couldNotTurnItOff(courseCode: String, sections: [Int]) -> String {
        let listed: String = CourseRenamer.listed(sections)
        if sections.count == 1 {
            return "\(listed) of \(courseCode) is set to deploy on its own, and Plantoir could not "
                + "turn that off — so nothing has been removed. Turn off the scheduled deploy from "
                + "the section’s menu, then try again."
        }
        return "\(listed) of \(courseCode) are set to deploy on their own, and Plantoir could not "
            + "turn that off — so nothing has been removed. Turn off the scheduled deploys from "
            + "the section’s menu, then try again."
    }

    static func removalFailedAfterTurningItOff(
        courseCode: String, sections: [Int], reason: String
    ) -> String {
        let listed: String = CourseRenamer.listed(sections)
        if sections.count == 1 {
            return "\(listed) of \(courseCode) will no longer deploy on its own — that was turned "
                + "off first. Removing it then failed: \(reason)"
        }
        return "\(listed) of \(courseCode) will no longer deploy on their own — that was turned "
            + "off first. Removing it then failed: \(reason)"
    }

    // MARK: - Functions

    /// The scheduled deploys THIS working folder holds for one course, or for
    /// one of its sections.
    ///
    /// Asked of the agents themselves rather than of the course's section
    /// list, which is what Rename Course used to do before it read them here
    /// (`CourseRenamer.planScheduledPublishesOff`, #899 U4d-6): a section
    /// removed on an earlier build left an alarm behind and took its number
    /// out of the settings, so a walk over the settings cannot see it. A teacher can also delete an agent in Finder without telling
    /// us, and acting on a list of our own is how a removal ends up reporting
    /// that it turned off something that was never on.
    static func agentsOwnedBy(
        courseCode: String,
        sectionNumber: Int?,
        inWorkingFolder workingFolderURL: URL
    ) -> [ScheduledDeploy.Agent] {
        // Both codes sanitised, never raw, inside the scan: a plist written
        // before v1.2.0 has no course code of its own, so its code comes back
        // out of the LABEL in sanitised form, and a raw comparison would miss
        // it. Both label spellings (before and after #237) are read.
        return ScheduledDeploy.agents(
            inWorkingFolder: workingFolderURL, courseCode: courseCode, sectionNumber: sectionNumber
        )
    }

    /// The sentence Remove Course's Obsidian question, and its Redo's, says
    /// about the deploys set for later, or nil when there is none. Only for
    /// deploys set IN THIS WORKING FOLDER.
    static func warningForConfirmation(courseCode: String, inWorkingFolder workingFolderURL: URL) -> String? {
        let agents: [ScheduledDeploy.Agent] = agentsOwnedBy(
            courseCode: courseCode,
            sectionNumber: nil,
            inWorkingFolder: workingFolderURL
        )
        if agents.isEmpty {
            return nil
        }
        var sections: [Int] = []
        for agent in agents {
            sections.append(agent.sectionNumber)
        }
        return warningForRemovingACourse(courseCode: courseCode, sections: sections)
    }

    /// Turns these scheduled deploys off, and leaves a line for each.
    ///
    /// The runner is taken explicitly so no test can reach the real
    /// `launchctl`; see the note on the type for what that would cost.
    @discardableResult
    static func cancel(
        agents: [ScheduledDeploy.Agent],
        because reason: Reason,
        runner: LaunchControlRunning
    ) -> Outcome {
        var stopped: [Int] = []
        var unstopped: [Int] = []
        var turnedOff: [ScheduledDeploy.Agent] = []
        for agent in agents {
            // By the agent's OWN name and plist, read off disk — never a label
            // rebuilt from the course, which for a job set before #237 would
            // name a job that does not exist and leave the real one standing.
            let problem: String? = ScheduledDeploy.cancel(agent: agent, runner: runner)
            if problem == nil {
                // One section can hold two jobs in one folder — one set before
                // #237 beside one set after, left by an older copy of the app —
                // and both go. The teacher is told about the SECTION once.
                if stopped.contains(agent.sectionNumber) {
                    continue
                }
                stopped.append(agent.sectionNumber)
                turnedOff.append(agent)
                ActivityTrail.note(
                    .scheduledDeployTurnedOff,
                    "turned off a scheduled deploy " + reason.trailPhrase,
                    course: agent.courseCode,
                    section: agent.sectionNumber
                )
            } else {
                unstopped.append(agent.sectionNumber)
            }
        }
        return Outcome(stopped: stopped, unstopped: unstopped, turnedOff: turnedOff)
    }

    // MARK: - Remove Course with the course open in Obsidian (#1092)

    /// Remove Course's question when Obsidian has the course open (Round 37
    /// number 10 of 2026-12-12-RULINGS-pm, `contracts/shared-rules.json` →
    /// `undo.wording.removeCourseObsidianQuestion`), the only question
    /// Remove Course asks, titled `CourseRenamer.obsidianHoldTitle`.
    static let removeCourseObsidianQuestion: String =
        "Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\n"
        + "To ensure that Obsidian does not show you files that have been removed by Plantoir, "
        + "Obsidian should be closed. Proceed, closing Obsidian for you?"

    /// The same question when the course has a deploy set for later
    /// (Round 38 number 2, `undo.wording.removeCourseObsidianQuestionWithScheduledDeploys`):
    /// the sentence `warningForConfirmation` gives,
    /// in a paragraph above "Proceed, closing Obsidian for you?".
    static func removeCourseObsidianQuestion(scheduledDeployWarning: String) -> String {
        return "Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\n"
            + "To ensure that Obsidian does not show you files that have been removed by Plantoir, "
            + "Obsidian should be closed.\n\n"
            + scheduledDeployWarning + "\n\n"
            + "Proceed, closing Obsidian for you?"
    }

    /// Remove Course's Obsidian question as it is asked now, with the
    /// sentence about the course's deploys set for later when there are any.
    static func removeCourseObsidianQuestionNow(courseCode: String, inWorkingFolder workingFolderURL: URL) -> String {
        guard let warning = warningForConfirmation(courseCode: courseCode, inWorkingFolder: workingFolderURL) else {
            return removeCourseObsidianQuestion
        }
        return removeCourseObsidianQuestion(scheduledDeployWarning: warning)
    }

    /// Its button that closes Obsidian and removes the course; the other is
    /// Cancel, on Escape (`undo.wording.removeCourseObsidianHoldButton`).
    static let removeCourseObsidianButton: String = "Close Obsidian and Remove"

    /// Said, titled `EditUndoWording.obsidianDidNotCloseTitle`, when
    /// Obsidian is still running after Plantoir quit it: nothing was changed
    /// (`undo.wording.removeCourseObsidianDidNotClose`).
    static let removeCourseObsidianDidNotClose: String =
        "Plantoir did not remove this course, because Obsidian is still open. Close Obsidian, then choose Remove Course again."

    /// Whether removing this course takes away a folder Obsidian has open:
    /// the rename's own test (`FolderActions.openVaultWouldBeStranded`), so
    /// there is one way of telling "open in Obsidian".
    static func courseIsOpenInObsidian(_ course: Course, openVaultPaths: [String]) -> Bool {
        return FolderActions.openVaultWouldBeStranded(
            byMoving: course.directoryURL.path, openVaultPaths: openVaultPaths
        )
    }

    /// The answer "Close Obsidian and Remove": quits Obsidian, and only once
    /// it has gone removes the course through `removeCourse` (the archive
    /// is made there, so nothing at all is written before), then opens the
    /// other vaults again; the rename's and Undo's sequence,
    /// `WorkspaceModel.closingObsidian`. Obsidian still running: nothing is
    /// removed, nothing reopened, and the result says so.
    static func removeCourseClosingObsidian(
        _ course: Course,
        coursesDirectoryURL: URL,
        openVaultPaths: [String],
        calls: WorkspaceModel.ObsidianCalls = WorkspaceModel.ObsidianCalls.real,
        runner: LaunchControlRunning = LaunchControl()
    ) async -> RemovalResult {
        var removal: RemovalResult? = nil
        let acted: Bool = await WorkspaceModel.closingObsidian(
            from: course.directoryURL.path,
            after: .takenOut,
            openVaultPaths: openVaultPaths,
            calls: calls,
            stopIfStillRunning: true
        ) {
            let result: RemovalResult = await removeCourse(course, coursesDirectoryURL: coursesDirectoryURL, runner: runner)
            removal = result
            return result.didRemove
        }
        if !acted {
            ActivityTrail.note(
                .removalBlocked,
                "\(course.code) · did not remove the course, because Obsidian was still open"
            )
            return RemovalResult(stoppedSections: [], didRemove: false, problem: removeCourseObsidianDidNotClose)
        }
        return removal ?? RemovalResult(stoppedSections: [], didRemove: false, problem: nil)
    }

    /// Removes a whole course: its scheduled deploys and the folder in one step.
    ///
    /// The ONE function per removal kind that the sidebar calls, so a later
    /// piece adding a step to a removal — unlocking a reference course, say —
    /// adds it here rather than in the view.
    static func removeCourse(
        _ course: Course,
        coursesDirectoryURL: URL,
        runner: LaunchControlRunning = LaunchControl()
    ) async -> RemovalResult {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        if let renaming = folderRenameRefusal(course, workingFolderURL: workingFolderURL) {
            return RemovalResult(stoppedSections: [], didRemove: false, problem: renaming)
        }
        if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
            return refusedForAnotherChange(
                RefusedForAnotherChange.removeCourse(course: course.displayCode, listIsBusy: false)
            )
        }
        // Before anything is turned off or zipped (#351's second review).
        if isBusy(course, workingFolderURL: workingFolderURL) {
            return RemovalResult(
                stoppedSections: [], didRemove: false,
                problem: removalWaitsWhileBusy(course: course.displayCode)
            )
        }
        let agents: [ScheduledDeploy.Agent] = agentsOwnedBy(
            courseCode: course.code,
            sectionNumber: nil,
            inWorkingFolder: workingFolderURL
        )
        // Each deploy set for later is turned off IN the removal's step
        // (#899 u7-3), so Undo sets it again with the course. One whose
        // files cannot be read now refuses the removal before anything is
        // zipped, as a cancel that failed always did.
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        let planned: PlannedDeploys = planTurningOff(agents, places: places)
        if !planned.unreadableSections.isEmpty {
            return RemovalResult(
                stoppedSections: [],
                didRemove: false,
                problem: couldNotTurnItOff(courseCode: course.code, sections: planned.unreadableSections)
            )
        }
        // A reference course's pages are locked: the door takes the folder
        // out whole and lifts the locks only once it is out of its place
        // (#899 U4c-4), so a removal refused part way leaves the course
        // locked, where it started, and nothing is unlocked here (#351's
        // unlock between the zip and the delete is the door's now).
        //
        // The teacher is told nothing about this. A delete confirmation that
        // mentioned the lock would be the app talking about its own plumbing.
        do {
            try await CourseArchiver.archiveAndRemoveCourse(
                course, coursesDirectoryURL: coursesDirectoryURL,
                deploysToTurnOff: planned.deploys, places: places
            ) {
                // Asked again after the zip: the archive is made, the step
                // is not (#351's second review).
                if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
                    throw JournaledStepError.anotherChangeIsUnderWay
                }
                if isBusy(course, workingFolderURL: workingFolderURL) {
                    throw BecameBusy(sentence: removalWaitsWhileBusy(course: course.displayCode))
                }
            }
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return refusedForAnotherChange(RefusedForAnotherChange.removeCourse(
                    course: course.displayCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                ))
            }
            return failedRemoval(courseCode: course.code, planned: planned, error: error)
        }
        let stopped: [Int] = noteTurnedOff(planned, because: .courseWasRemoved, courseCode: course.code)
        return RemovalResult(stoppedSections: stopped, didRemove: true, problem: nil)
    }

    /// Removes a made group with every course in it, their scheduled
    /// deploys turned off, in one step (#1002). `stoppedCourses` in the
    /// result are the courses a deploy set for later was turned off for.
    static func removeGroup(
        withID groupID: String,
        named groupName: String,
        courses: [Course],
        coursesDirectoryURL: URL,
        runner: LaunchControlRunning = LaunchControl()
    ) async -> GroupRemovalResult {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        var plannedByCourse: [(course: Course, planned: PlannedDeploys)] = []
        var deploys: [CourseArchiver.DeployToTurnOff] = []
        for course in courses {
            if let renaming = folderRenameRefusal(course, workingFolderURL: workingFolderURL) {
                return GroupRemovalResult(problem: renaming)
            }
            if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
                return GroupRemovalResult(problem: RefusedForAnotherChange.said(
                    RefusedForAnotherChange.removeGroup(group: groupName, listIsBusy: false)
                ))
            }
            if isBusy(course, workingFolderURL: workingFolderURL) {
                return GroupRemovalResult(problem: removalWaitsWhileBusy(course: course.displayCode))
            }
            let agents: [ScheduledDeploy.Agent] = agentsOwnedBy(
                courseCode: course.code, sectionNumber: nil, inWorkingFolder: workingFolderURL
            )
            let planned: PlannedDeploys = planTurningOff(agents, places: places)
            if !planned.unreadableSections.isEmpty {
                return GroupRemovalResult(
                    problem: couldNotTurnItOff(courseCode: course.code, sections: planned.unreadableSections)
                )
            }
            plannedByCourse.append((course: course, planned: planned))
            deploys.append(contentsOf: planned.deploys)
        }
        // Every course is held whole until the removal ends, all or none, as
        // its Undo holds them (#1127): while one is zipped, nothing starts on
        // another. Nothing is awaited between the look and the taking.
        let leases: [UndoStepLease] = leasesOfAGroup(courses, workingFolderURL: workingFolderURL)
        if isAnyHeldInThisCopy(leases) {
            return GroupRemovalResult(wasHeld: true)
        }
        for lease in leases {
            CourseActivity.beginUndoMove(lease)
        }
        defer {
            for lease in leases {
                CourseActivity.endUndoMove(lease)
            }
        }
        // Known only now, so no menu item could be greyed by it: it is said.
        if await isAnyBuiltElsewhere(leases) {
            return GroupRemovalResult(problem: RefusedForAnotherChange.said(
                RefusedForAnotherChange.removeGroup(group: groupName, listIsBusy: false)
            ))
        }
        do {
            try await CourseArchiver.archiveAndRemoveGroup(
                withID: groupID, courses: courses, coursesDirectoryURL: coursesDirectoryURL,
                deploysToTurnOff: deploys, places: places
            ) {
                for course in courses {
                    if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
                        throw JournaledStepError.anotherChangeIsUnderWay
                    }
                    if isBusy(course, workingFolderURL: workingFolderURL) {
                        throw BecameBusy(sentence: removalWaitsWhileBusy(course: course.displayCode))
                    }
                }
            }
        } catch {
            if let refusal = error as? ReferenceShelfRefusal {
                return GroupRemovalResult(problem: refusal.sentence)
            }
            if let stopped = error as? MaterialsNotCopied {
                return GroupRemovalResult(materialsNotCopied: stopped)
            }
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return GroupRemovalResult(problem: RefusedForAnotherChange.said(RefusedForAnotherChange.removeGroup(
                    group: groupName, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                )))
            }
            guard let first = plannedByCourse.first else {
                return GroupRemovalResult(problem: ReferenceGroupWording.couldNotSaveGroups)
            }
            // A deploy that could not be turned off is named by its course.
            for one in plannedByCourse {
                for deploy in one.planned.deploys {
                    if case JournaledStepError.refused(.couldNotWrite(deploy.target, _, _), _) = error {
                        return GroupRemovalResult(
                            problem: failedRemoval(courseCode: one.course.code, planned: one.planned, error: error).problem
                        )
                    }
                }
            }
            return GroupRemovalResult(
                problem: failedRemoval(courseCode: first.course.code, planned: first.planned, error: error).problem
            )
        }
        var stoppedCourses: [Course] = []
        for one in plannedByCourse {
            let stopped: [Int] = noteTurnedOff(one.planned, because: .courseWasRemoved, courseCode: one.course.code)
            if !stopped.isEmpty {
                stoppedCourses.append(one.course)
            }
        }
        return GroupRemovalResult(didRemove: true, stoppedCourses: stoppedCourses)
    }

    /// The whole-course lease of each course of a group.
    static func leasesOfAGroup(_ courses: [Course], workingFolderURL: URL) -> [UndoStepLease] {
        var folderNames: [String] = []
        for course in courses {
            folderNames.append(course.code)
        }
        return leasesOfAGroup(folderNames: folderNames, workingFolderURL: workingFolderURL)
    }

    /// The same, for courses known by their folders: a group in Archived.
    static func leasesOfAGroup(folderNames: [String], workingFolderURL: URL) -> [UndoStepLease] {
        let folderPath: String = FolderIdentity.canonicalPath(workingFolderURL.path)
        var leases: [UndoStepLease] = []
        for folderName in folderNames {
            leases.append(UndoStepLease(folderPath: folderPath, courseCode: folderName.uppercased(), section: nil))
        }
        return leases
    }

    /// Whether anything this copy of Plantoir is doing, an Undo among it,
    /// holds one of `leases`: what Remove Group is greyed by.
    static func isAnyHeldInThisCopy(_ leases: [UndoStepLease]) -> Bool {
        let holds: UndoHoldsInThisCopy = UndoHoldsInThisCopy.now()
        for lease in leases {
            for work in holds.held where lease.meets(
                folderPath: work.folderPath, courseCode: work.courseCode, section: work.section
            ) {
                return true
            }
        }
        return false
    }

    /// Whether another program is building or deploying one of the courses,
    /// read off the main actor. An outside assistant's session holds back no
    /// removal (#458's ruling 2), and neither does a preview only up there.
    @concurrent
    nonisolated static func isAnyBuiltElsewhere(_ leases: [UndoStepLease]) async -> Bool {
        for lease in leases {
            let coursesDirectory: URL = URL(fileURLWithPath: lease.folderPath, isDirectory: true)
                .appendingPathComponent("courses", isDirectory: true)
            for holding in WorkLeaseFiles.heldElsewhere(courseCode: lease.courseCode, coursesDirectory: coursesDirectory) {
                let kind: String = holding.kind.lowercased()
                if kind == WorkLeaseFiles.buildKind || kind == WorkLeaseFiles.publishKind {
                    return true
                }
            }
        }
        return false
    }

    /// What became of a group's removal.
    struct GroupRemovalResult {

        // MARK: - Stored properties

        /// True when the group and all its courses are in Archived; false
        /// when nothing was removed.
        var didRemove: Bool = false

        /// The courses a deploy set for later was
        /// turned off for.
        var stoppedCourses: [Course] = []

        /// Why nothing was removed, in words for the teacher.
        var problem: String?

        /// The materials of a course in it could not be copied, which has an
        /// alert of its own.
        var materialsNotCopied: MaterialsNotCopied?

        /// True when this copy of Plantoir held a course of the group for
        /// other work, so nothing was removed and nothing is said: Remove Group is greyed meanwhile.
        var wasHeld: Bool = false
    }

    /// The deploys set for later a removal turns off, each planned as an
    /// `external` op of its step (#899 u7-3), and the sections whose
    /// deploy's files cannot be read now.
    struct PlannedDeploys {

        // MARK: - Stored properties

        let deploys: [CourseArchiver.DeployToTurnOff]

        let unreadableSections: [Int]
    }

    /// Reads each agent's files by its OWN label, as the rename and the
    /// rollover plan theirs (`CourseRenamer.planScheduledPublishesOff`).
    static func planTurningOff(_ agents: [ScheduledDeploy.Agent], places: UndoExternalPlaces) -> PlannedDeploys {
        var deploys: [CourseArchiver.DeployToTurnOff] = []
        var unreadable: [Int] = []
        for agent in agents {
            let target: String = UndoScheduledDeploys.target(label: agent.label)
            switch places.read(target) {
            case .value(let value):
                deploys.append(CourseArchiver.DeployToTurnOff(target: target, value: value, section: agent.sectionNumber))
            case .notSet:
                continue
            case .cannotTell:
                if !unreadable.contains(agent.sectionNumber) {
                    unreadable.append(agent.sectionNumber)
                }
            }
        }
        return PlannedDeploys(deploys: deploys, unreadableSections: unreadable)
    }

    /// The sections turned off by a removal's step, each told once, and a
    /// trail line for each.
    static func noteTurnedOff(_ planned: PlannedDeploys, because reason: Reason, courseCode: String) -> [Int] {
        var stopped: [Int] = []
        for deploy in planned.deploys {
            // One section can hold two jobs in one folder; the teacher is
            // told about the SECTION once.
            if stopped.contains(deploy.section) {
                continue
            }
            stopped.append(deploy.section)
            ActivityTrail.note(
                .scheduledDeployTurnedOff,
                "turned off a scheduled deploy " + reason.trailPhrase,
                course: courseCode,
                section: deploy.section
            )
        }
        return stopped
    }

    /// What a removal whose step did not go in says: nothing was removed
    /// and nothing turned off (all or none). launchd refusing to let a
    /// deploy go says so in today's words.
    /// A removal refused because the Undo list is held by another change (#899 u7-22, Round 15): the removal's own two paragraphs,
    /// never the removal sentence with "The file couldn’t be saved.".
    static func refusedForAnotherChange(_ firstParagraph: String) -> RemovalResult {
        return RemovalResult(
            stoppedSections: [],
            didRemove: false,
            problem: RefusedForAnotherChange.said(firstParagraph)
        )
    }

    static func failedRemoval(courseCode: String, planned: PlannedDeploys, error: Error) -> RemovalResult {
        if let stopped = error as? MaterialsNotCopied {
            return RemovalResult(stoppedSections: [], didRemove: false, problem: nil, materialsNotCopied: stopped)
        }
        if case JournaledStepError.refused(.couldNotWrite(let path, _, _), _) = error,
           path.hasPrefix(UndoOp.scheduledDeployFamily + ":") {
            var sections: [Int] = []
            for deploy in planned.deploys where deploy.target == path && !sections.contains(deploy.section) {
                sections.append(deploy.section)
            }
            return RemovalResult(
                stoppedSections: [],
                didRemove: false,
                problem: couldNotTurnItOff(courseCode: courseCode, sections: sections)
            )
        }
        return RemovalResult(
            stoppedSections: [],
            didRemove: false,
            problem: removalProblemSentence(courseCode: courseCode, stopped: [], reason: error.localizedDescription)
        )
    }

    /// Removes one section: its scheduled deploy and the folder in one step.
    static func removeSection(
        _ sectionNumber: Int,
        from course: Course,
        coursesDirectoryURL: URL,
        runner: LaunchControlRunning = LaunchControl()
    ) async -> RemovalResult {
        // A reference course is frozen, and removing a section CHANGES it —
        // so this is refused rather than unlocked. The sidebar does not offer
        // the item at all, which is where a teacher meets this; the refusal
        // is here so that no other caller can get past it, and so that what
        // they read is a sentence rather than the file system's own words
        // about an operation not being permitted.
        //
        // Removing the WHOLE course is a different act and is allowed: it is
        // the teacher putting the shelf away, not changing what is on it.
        if course.isKeptForReference {
            return RemovalResult(
                stoppedSections: [],
                didRemove: false,
                problem: ReferenceWording.staysAsItIs(course: course.displayCode)
            )
        }
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        if let renaming = folderRenameRefusal(course, workingFolderURL: workingFolderURL) {
            return RemovalResult(stoppedSections: [], didRemove: false, problem: renaming)
        }
        if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
            return refusedForAnotherChange(RefusedForAnotherChange.removeSection(
                section: sectionNumber, course: course.displayCode, listIsBusy: false
            ))
        }
        if isBusy(course, workingFolderURL: workingFolderURL) {
            return RemovalResult(
                stoppedSections: [], didRemove: false,
                problem: removalWaitsWhileBusy(course: course.displayCode)
            )
        }
        let agents: [ScheduledDeploy.Agent] = agentsOwnedBy(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            inWorkingFolder: workingFolderURL
        )
        // In the removal's step, as for a whole course (#899 u7-3).
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        let planned: PlannedDeploys = planTurningOff(agents, places: places)
        if !planned.unreadableSections.isEmpty {
            return RemovalResult(
                stoppedSections: [],
                didRemove: false,
                problem: couldNotTurnItOff(courseCode: course.code, sections: planned.unreadableSections)
            )
        }
        do {
            try await CourseArchiver.archiveAndRemoveSection(
                sectionNumber, from: course, coursesDirectoryURL: coursesDirectoryURL,
                deploysToTurnOff: planned.deploys, places: places
            ) {
                if isChangingOutsideUndo(course, workingFolderURL: workingFolderURL) {
                    throw JournaledStepError.anotherChangeIsUnderWay
                }
                if isBusy(course, workingFolderURL: workingFolderURL) {
                    throw BecameBusy(sentence: removalWaitsWhileBusy(course: course.displayCode))
                }
            }
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return refusedForAnotherChange(
                    RefusedForAnotherChange.removeSection(
                        section: sectionNumber, course: course.displayCode,
                        listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                    )
                )
            }
            return failedRemoval(courseCode: course.code, planned: planned, error: error)
        }
        let stopped: [Int] = noteTurnedOff(planned, because: .sectionWasRemoved, courseCode: course.code)
        return RemovalResult(stoppedSections: stopped, didRemove: true, problem: nil)
    }

    /// Clears this working folder's scheduled deploys whose moment has gone by
    /// by more than the course allows.
    ///
    /// **Provably harmless, and that is why it is only the overdue ones.** A
    /// job this far past its moment would stand itself down the next time it
    /// tried to fire (`ScheduledDeployLateness`), so removing it destroys
    /// nothing that could have run — it stops the sidebar and what is
    /// written down as waiting disagreeing with reality, and stops the annual
    /// repeat for a job on a Mac whose owner has not opened Plantoir since.
    ///
    /// **The teacher is told, as the run tells them.** At a login macOS can
    /// open Plantoir before the run that would cancel the deploy has begun,
    /// so each one cleared here leaves the run's own record for the section;
    /// `clearDeploysThatAreTooLate` sends the notification after it.
    ///
    /// **One-sided on purpose.** The run's own check is `abs(now − intended)`,
    /// which also allows a job firing EARLY after a time-zone move; the sweep
    /// asks only whether the moment has PASSED, so a deploy set three weeks
    /// ahead is never touched.
    ///
    /// **A job with no recorded moment is left alone**, whatever its age. The
    /// run fails open on one of those, so sweeping it would destroy a deploy
    /// that would otherwise still happen.
    ///
    /// A COURSE-ABSENCE sweep was considered and rejected; the reasons are in
    /// `documentation/07-deployment.md`.
    @discardableResult
    static func sweepDeploysThatAreTooLate(
        inWorkingFolder workingFolderURL: URL,
        now: Date = Date(),
        runner: LaunchControlRunning = LaunchControl()
    ) -> Outcome {
        var overdue: [ScheduledDeploy.Agent] = []
        for agent in ScheduledDeploy.agents(inWorkingFolder: workingFolderURL) {
            guard let moment = agent.scheduledFor else {
                continue
            }
            let allowedDays: Int = ScheduledDeployLateness.days(
                forCourseCode: agent.courseCode, inWorkingFolder: workingFolderURL
            )
            let lateBy: TimeInterval = now.timeIntervalSince(moment)
            if lateBy > ScheduledDeployLateness.allowedLateness(days: allowedDays) {
                overdue.append(agent)
            }
        }
        if overdue.isEmpty {
            return Outcome(stopped: [], unstopped: [])
        }
        let outcome: Outcome = cancel(agents: overdue, because: .theDayItWasSetForHadGoneBy, runner: runner)
        for agent in outcome.turnedOff {
            ScheduledDeploy.recordTheStandDown(
                label: agent.label,
                section: section(of: agent, inWorkingFolder: workingFolderURL), now: now, kind: .tooLateToRun
            )
        }
        return outcome
    }

    /// The sweep, and then a notification for each deploy it cleared, in the
    /// words a run that stood down uses.
    static func clearDeploysThatAreTooLate(
        inWorkingFolder workingFolderURL: URL,
        now: Date = Date(),
        runner: LaunchControlRunning = LaunchControl()
    ) async {
        let outcome: Outcome = sweepDeploysThatAreTooLate(
            inWorkingFolder: workingFolderURL, now: now, runner: runner
        )
        for agent in outcome.turnedOff {
            await ScheduledPublishNotice.announce(
                inHomeFolder: RealHome.forFiles, course: agent.courseCode, section: agent.sectionNumber,
                folderID: ScheduledDeploy.folderIDForRun(
                    label: agent.label, section: section(of: agent, inWorkingFolder: workingFolderURL)
                ),
                workingFolderPath: workingFolderURL.path
            )
        }
    }

    private static func section(
        of agent: ScheduledDeploy.Agent, inWorkingFolder workingFolderURL: URL
    ) -> (courseDirectory: URL, courseCode: String, sectionNumber: Int) {
        return (
            courseDirectory: workingFolderURL.appendingPathComponent("courses")
                .appendingPathComponent(agent.courseCode),
            courseCode: agent.courseCode,
            sectionNumber: agent.sectionNumber
        )
    }

    /// What a removal that failed AFTER the cancel had worked says.
    ///
    /// When nothing was scheduled there is nothing extra to say and the
    /// teacher gets the plain reason, exactly as they did before this existed.
    /// Said when the course is previewing, publishing or being copied (#351's
    /// second review, SF1). Before, the frozen window made a removal during a
    /// preview's start or a publish unreachable for the length of the
    /// archive; now the zip is off the main actor, and a removal that
    /// deleted a folder a build or publish is reading would break both.
    static func removalWaitsWhileBusy(course: String) -> String {
        return "\(course) is previewing, deploying or being copied right now. Let that finish, then remove it."
    }

    /// Thrown from the step between the archive and the delete when the
    /// course became busy during the zip: nothing is deleted.
    struct BecameBusy: LocalizedError {

        // MARK: - Stored properties

        let sentence: String

        // MARK: - Computed properties

        var errorDescription: String? {
            return sentence
        }
    }

    /// The sentence a removal is refused with while a Rename folder of the
    /// course is under way in any window (#899 U4b), or nil: the archive
    /// would zip, and the removal take away, a course half renamed.
    private static func folderRenameRefusal(_ course: Course, workingFolderURL: URL) -> String? {
        if CourseActivity.courseIsRenamingAFolder(folderPath: workingFolderURL.path, courseCode: course.code) {
            return CourseActivity.folderRenameIsUnderWay(course: course.displayCode)
        }
        return nil
    }

    /// Whether the whole course is being changed outside Undo in any window
    /// (#1070): the archive would zip it half changed. The menus are greyed;
    /// this is the press, as from a question left open meanwhile.
    private static func isChangingOutsideUndo(_ course: Course, workingFolderURL: URL) -> Bool {
        return CourseActivity.courseIsChangingOutsideUndo(folderPath: workingFolderURL.path, courseCode: course.code)
    }

    /// Whether the course is busy in this process, by the one reading every
    /// busy check makes (`CourseActivity.courseIsBusy`).
    private static func isBusy(_ course: Course, workingFolderURL: URL) -> Bool {
        return CourseActivity.courseIsBusy(folderPath: workingFolderURL.path, courseCode: course.code)
    }

    private static func removalProblemSentence(
        courseCode: String, stopped: [Int], reason: String
    ) -> String {
        if stopped.isEmpty {
            return reason
        }
        return removalFailedAfterTurningItOff(
            courseCode: courseCode, sections: stopped, reason: reason
        )
    }
}

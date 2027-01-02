import Foundation

/// What the −, the menus and the Delete key are about to remove: a whole
/// course, or one of its sections. Worked out from the selected row at the
/// press, so a row chosen a moment later changes nothing.
nonisolated struct CourseRemoval: Equatable {

    // MARK: - Stored properties

    let courseCode: String

    /// nil means the whole course.
    let sectionNumber: Int?
}

/// The one question Remove Course still asks (#1002, Round 42 number 3): the
/// course is open in Obsidian, which is closed first (#1092). Every other
/// removal happens at once, and Edit ▸ Undo takes it back.
nonisolated struct RemovalRequest: Identifiable {

    // MARK: - Stored properties

    let courseCode: String

    let title: String

    let message: String

    /// The vaults open when the course was found open in Obsidian: the
    /// others are opened again afterwards.
    let openVaultPaths: [String]

    // MARK: - Computed properties

    var id: String {
        return courseCode
    }
}

/// The band across the top of the window after a removal turned off a deploy
/// set for later (`contracts/shared-rules.json` →
/// `scheduledDeployCancellation.wording.turnedOffBanner`). It stays until
/// the teacher dismisses it (Round 42 number 22) or Edit ▸ Undo takes the
/// removal back, and a Redo shows it again (Round 43 number 67).
nonisolated struct TurnedOffDeployBanner: Identifiable {

    // MARK: - Stored properties

    static let dismissButton: String = "Dismiss"

    let id: UUID = UUID()

    /// The course as the teacher reads it.
    let course: String

    /// The course's folder name: what a step of the undo list calls it.
    let courseCode: String

    /// nil when the whole course was removed.
    let sectionNumber: Int?

    // MARK: - Computed properties

    var sentence: String {
        var removed: String = course
        if let sectionNumber {
            removed = "\(course) Section \(sectionNumber)"
        }
        return "\(removed) was set to deploy on its own. That is now turned off. "
            + "To take this back, choose Edit > Undo."
    }

    // MARK: - Initializer

    init(course: String, courseCode: String? = nil, sectionNumber: Int?) {
        self.course = course
        self.courseCode = courseCode ?? course
        self.sectionNumber = sectionNumber
    }
}

/// Remove Course and Remove Section, as the sidebar runs them. The order of
/// the work, the trail and the refusals are `ScheduledDeployCleanup`'s.
extension WorkspaceModel {

    // MARK: - Functions

    /// What the remove button would remove, or nil for a row it does not
    /// act on: an archived item is already put away, and a backup is deleted
    /// only through its own menu item.
    func removalOfTheSelection() -> CourseRemoval? {
        guard let selection, let course = selectedCourse else {
            return nil
        }
        switch selection {
        case .course:
            return CourseRemoval(courseCode: course.code, sectionNumber: nil)
        case .section(_, let sectionNumber):
            // Removing the only section leaves nothing behind, so the whole
            // course goes to Archived.
            if course.sectionNumbers.count <= 1 {
                return CourseRemoval(courseCode: course.code, sectionNumber: nil)
            }
            return CourseRemoval(courseCode: course.code, sectionNumber: sectionNumber)
        case .archived, .backup, .allBackups, .referenceGroup, .archivedGroup, .archivedSection:
            return nil
        }
    }

    /// Removes it at once. A whole course open in Obsidian is asked about
    /// instead (`removalRequest`), and nothing is done until the answer.
    /// Returns nil when nothing was tried. `showAgain` is given what a Try
    /// Again under the alert about the materials did.
    func remove(
        _ removal: CourseRemoval,
        openVaultPaths: [String] = FolderActions.openVaultPathsNow,
        runner: LaunchControlRunning = LaunchControl(),
        showAgain: @escaping @MainActor (ScheduledDeployCleanup.RemovalResult?) -> Void = { (_: ScheduledDeployCleanup.RemovalResult?) in }
    ) async -> ScheduledDeployCleanup.RemovalResult? {
        guard let coursesDirectoryURL, let course = courseToRemove(withCode: removal.courseCode) else {
            return nil
        }
        if let sectionNumber = removal.sectionNumber {
            let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeSection(
                sectionNumber, from: course, coursesDirectoryURL: coursesDirectoryURL, runner: runner
            )
            finish(removal, of: course, result: result, coursesDirectoryURL: coursesDirectoryURL)
            return result
        }
        if ScheduledDeployCleanup.courseIsOpenInObsidian(course, openVaultPaths: openVaultPaths) {
            removalRequest = RemovalRequest(
                courseCode: course.code,
                title: CourseRenamer.obsidianHoldTitle(course: course.displayCode),
                message: ScheduledDeployCleanup.removeCourseObsidianQuestionNow(
                    courseCode: course.code, inWorkingFolder: coursesDirectoryURL.deletingLastPathComponent()
                ),
                openVaultPaths: openVaultPaths
            )
            return nil
        }
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourse(
            course, coursesDirectoryURL: coursesDirectoryURL, runner: runner
        )
        finish(removal, of: course, result: result, coursesDirectoryURL: coursesDirectoryURL)
        sayTheMaterialsStopped(
            result, removing: removal, of: course, from: coursesDirectoryURL, runner: runner, showAgain: showAgain
        )
        return result
    }

    /// The answer "Close Obsidian and Remove".
    func removeClosingObsidian(
        _ request: RemovalRequest,
        calls: ObsidianCalls = ObsidianCalls.real,
        runner: LaunchControlRunning = LaunchControl(),
        showAgain: @escaping @MainActor (ScheduledDeployCleanup.RemovalResult?) -> Void = { (_: ScheduledDeployCleanup.RemovalResult?) in }
    ) async -> ScheduledDeployCleanup.RemovalResult? {
        guard let coursesDirectoryURL, let course = courseToRemove(withCode: request.courseCode) else {
            return nil
        }
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourseClosingObsidian(
            course,
            coursesDirectoryURL: coursesDirectoryURL,
            openVaultPaths: request.openVaultPaths,
            calls: calls,
            runner: runner
        )
        let removal: CourseRemoval = CourseRemoval(courseCode: course.code, sectionNumber: nil)
        finish(removal, of: course, result: result, coursesDirectoryURL: coursesDirectoryURL)
        sayTheMaterialsStopped(
            result, removing: removal, of: course, from: coursesDirectoryURL, runner: runner, showAgain: showAgain
        )
        return result
    }

    /// The alert for a removal the course's materials stopped; Try Again
    /// removes the course again.
    private func sayTheMaterialsStopped(
        _ result: ScheduledDeployCleanup.RemovalResult, removing removal: CourseRemoval, of course: Course,
        from removedFrom: URL, runner: LaunchControlRunning,
        showAgain: @escaping @MainActor (ScheduledDeployCleanup.RemovalResult?) -> Void
    ) {
        // The window may show another working folder by now.
        guard let stopped = result.materialsNotCopied, coursesDirectoryURL == removedFrom else {
            return
        }
        say(stopped, title: MaterialsNotCopied.Wording.notRemovedTitle(course: course.displayCode), goingOnWith: {
            Task { @MainActor in
                showAgain(await self.remove(removal, runner: runner, showAgain: showAgain))
            }
        })
    }

    /// Takes one banner away: its Dismiss button.
    func dismiss(_ banner: TurnedOffDeployBanner) {
        var stillShown: [TurnedOffDeployBanner] = []
        for shown in turnedOffDeployBanners {
            if shown.id != banner.id {
                stillShown.append(shown)
            }
        }
        turnedOffDeployBanners = stillShown
    }

    /// After an Undo or a Redo of a removal that turned a deploy off, every
    /// window on its working folder follows: Undo takes the banner away, a
    /// Redo shows it again, one dismissed before included (Round 43 number
    /// 67). Any other step or outcome changes no banner.
    static func moveTheRemovalBanners(
        after outcome: UndoOutcome, of step: UndoStep, folderPath: String,
        in models: [WorkspaceModel] = windowModels
    ) {
        let isShown: Bool
        let leftApart: [String]
        switch outcome {
        case .undone:
            isShown = false
            leftApart = []
        case .redone(_, let left, _):
            isShown = true
            leftApart = left
        default:
            return
        }
        let removals: [CourseRemoval] = removalsThatTurnedADeployOff(in: step, leavingOut: leftApart)
        if removals.isEmpty {
            return
        }
        for model in models {
            guard let shownPath = model.undoMenuFolderPath, FolderIdentity.isSameFolder(shownPath, folderPath) else {
                continue
            }
            for removal in removals {
                if isShown {
                    model.showTheBanner(of: removal)
                } else {
                    model.takeAwayTheBanner(of: removal)
                }
            }
        }
    }

    /// What a step removed whose scheduled deploy it turned off: the section
    /// or the course, one for each course of a group. Empty for a step that
    /// is no removal. `leavingOut` are targets the move left as they were.
    static func removalsThatTurnedADeployOff(in step: UndoStep, leavingOut leftApart: [String] = []) -> [CourseRemoval] {
        let isASection: Bool = step.action?.key == CourseArchiver.removeSectionAction
        let isWholeCourses: Bool = step.action?.key == CourseArchiver.removeCourseAction
            || step.action?.key == ReferenceShelfStore.removeGroupAction
        if !isASection && !isWholeCourses {
            return []
        }
        var removals: [CourseRemoval] = []
        for op in step.ops {
            guard let target = op.target, op.valueBefore != nil, op.valueAfter == nil, !leftApart.contains(target),
                  let label = UndoScheduledDeploys.label(of: target),
                  let named = ScheduledDeploy.codeAndSection(fromLabel: label) else {
                continue
            }
            guard let folderName = courseFolder(labelled: named.courseCode, in: step) else {
                continue
            }
            let removal: CourseRemoval = CourseRemoval(
                courseCode: folderName, sectionNumber: isASection ? named.sectionNumber : nil
            )
            if !removals.contains(removal) {
                removals.append(removal)
            }
        }
        return removals
    }

    /// The folder of the course a deploy's label names. The label holds the
    /// code in capitals with a dash for each space, so the name is taken from
    /// the step: its own course, or for a group the folder it took out.
    private static func courseFolder(labelled labelledCode: String, in step: UndoStep) -> String? {
        if let course = step.course {
            return course
        }
        for folderName in UndoStepLease.coursesMoved(byAStepWithNoCourse: step) {
            if ScheduledDeploy.sanitizedCode(folderName) == labelledCode {
                return folderName
            }
        }
        return nil
    }

    private func showTheBanner(of removal: CourseRemoval) {
        var name: String = removal.courseCode
        for course in courses {
            if course.code == removal.courseCode {
                name = course.displayCode
            }
        }
        turnedOffDeployBanners.append(
            TurnedOffDeployBanner(course: name, courseCode: removal.courseCode, sectionNumber: removal.sectionNumber)
        )
    }

    /// The newest banner of that removal: an earlier removal of the same
    /// course, since restored, keeps its own.
    private func takeAwayTheBanner(of removal: CourseRemoval) {
        var newest: TurnedOffDeployBanner? = nil
        for banner in turnedOffDeployBanners {
            if banner.courseCode == removal.courseCode && banner.sectionNumber == removal.sectionNumber {
                newest = banner
            }
        }
        if let newest {
            dismiss(newest)
        }
    }

    /// The course as the window holds it now, or nil when it is gone or a
    /// copy of it is being made (#351: one archive at a time; the button is
    /// greyed then too).
    private func courseToRemove(withCode code: String) -> Course? {
        if isBeingCopied(code) {
            return nil
        }
        for course in courses {
            if course.code == code {
                return course
            }
        }
        return nil
    }

    /// What the window shows once a removal has gone in.
    private func finish(
        _ removal: CourseRemoval,
        of course: Course,
        result: ScheduledDeployCleanup.RemovalResult,
        coursesDirectoryURL removedFrom: URL
    ) {
        // The archive is made off the main actor: the window may show
        // another working folder by now, and none of this is about that one.
        if !result.didRemove || coursesDirectoryURL != removedFrom {
            return
        }
        if !result.stoppedSections.isEmpty {
            turnedOffDeployBanners.append(
                TurnedOffDeployBanner(
                    course: course.displayCode, courseCode: course.code, sectionNumber: removal.sectionNumber
                )
            )
        }
        // A row chosen while the archive was being made stays chosen.
        if selectionIsGone(with: removal) {
            selection = nil
        }
        // Course Settings typed in another course stay as they were typed.
        reloadCourses(keepingUnsavedEdits: true)
    }

    /// Whether the selected row is what was removed, or inside it.
    private func selectionIsGone(with removal: CourseRemoval) -> Bool {
        switch selection {
        case .course(let code):
            return code == removal.courseCode && removal.sectionNumber == nil
        case .section(let code, let sectionNumber):
            if code != removal.courseCode {
                return false
            }
            return removal.sectionNumber == nil || removal.sectionNumber == sectionNumber
        default:
            return false
        }
    }
}

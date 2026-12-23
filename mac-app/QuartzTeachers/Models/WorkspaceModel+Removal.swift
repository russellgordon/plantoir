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
/// the teacher dismisses it (Round 42 number 22).
nonisolated struct TurnedOffDeployBanner: Identifiable {

    // MARK: - Stored properties

    static let dismissButton: String = "Dismiss"

    let id: UUID = UUID()

    let course: String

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

    init(course: String, sectionNumber: Int?) {
        self.course = course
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
        case .archived, .backup, .allBackups:
            return nil
        }
    }

    /// Removes it at once. A whole course open in Obsidian is asked about
    /// instead (`removalRequest`), and nothing is done until the answer.
    /// Returns nil when nothing was tried.
    func remove(
        _ removal: CourseRemoval,
        openVaultPaths: [String] = FolderActions.openVaultPathsNow,
        runner: LaunchControlRunning = LaunchControl()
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
        return result
    }

    /// The answer "Close Obsidian and Remove".
    func removeClosingObsidian(
        _ request: RemovalRequest,
        calls: ObsidianCalls = ObsidianCalls.real,
        runner: LaunchControlRunning = LaunchControl()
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
        finish(
            CourseRemoval(courseCode: course.code, sectionNumber: nil),
            of: course, result: result, coursesDirectoryURL: coursesDirectoryURL
        )
        return result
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
                TurnedOffDeployBanner(course: course.displayCode, sectionNumber: removal.sectionNumber)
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

import Foundation

/// One choice in a reference course's Move to Group ▸ submenu.
struct ReferenceMoveTarget: Identifiable, Equatable {

    // MARK: - Stored properties

    let place: ReferenceShelf.Place

    /// The year label, the no-year group's name, or a made group's name.
    let title: String

    /// The group the course is in now: drawn with a checkmark, does nothing.
    let isCurrent: Bool

    // MARK: - Computed properties

    var id: String {
        return ReferenceShelf.identifier(for: place)
    }
}

/// The groups on the Reference Courses shelf, as the window's sidebar, its
/// sheets and the Course menu change them (#572, third piece). Every one of
/// these calls `ReferenceShelfStore`, which decides against the file as it is
/// at the click, and then reads the shelf again. None of them but
/// Remove Group touches a course folder: groups are a view.
extension WorkspaceModel {

    // MARK: - Functions

    /// What Move to Group ▸ offers for a course: where its school year puts
    /// it first (the year, or the no-year group by its name), then every
    /// group the teacher made, A to Z. The group it is in is marked.
    func referenceMoveTargets(for course: Course, on day: CalendarDay = CalendarDay.today()) -> [ReferenceMoveTarget] {
        let arrangement: ReferenceShelf.Arrangement = referenceShelf.arrangement
        let current: ReferenceShelf.Place = referenceShelfPlace(of: course, on: day)
        let own: ReferenceShelf.Place = ReferenceShelf.Place.forYear(course.schoolYear(on: day))
        var result: [ReferenceMoveTarget] = [ReferenceMoveTarget(
            place: own, title: ReferenceShelf.title(of: own, in: arrangement), isCurrent: current == own
        )]
        for group in ReferenceShelf.madeGroupsInOrder(arrangement.groups) {
            let place: ReferenceShelf.Place = .made(group.id)
            result.append(ReferenceMoveTarget(place: place, title: group.name, isCurrent: current == place))
        }
        return result
    }

    /// True when the teacher can change the groups right now: the file is
    /// absent or readable by this version, and the drive it is on is connected.
    var referenceGroupsMayChange: Bool {
        return referenceShelf.refusal == nil && !folderIsAway
    }

    /// Moves a course; on a refusal, the alert says why.
    func moveReferenceCourse(_ course: Course, to place: ReferenceShelf.Place, on day: CalendarDay = CalendarDay.today()) {
        guard let coursesDirectoryURL else {
            return
        }
        let entry: ReferenceShelf.Entry = ReferenceShelf.Entry(
            folderName: course.code, displayCode: course.displayCode, schoolYear: course.schoolYear(on: day)
        )
        let refusal: ReferenceShelfRefusal? = ReferenceShelfStore.move(
            entry, to: place, coursesDirectoryURL: coursesDirectoryURL, entries: referenceShelfEntries(on: day),
            madeBy: ReferenceShelfStore.menu(ReferenceShelfStore.moveToGroupAction)
        )
        refreshReferenceShelf()
        if let refusal {
            referenceGroupProblem = ReferenceGroupProblem(
                title: ReferenceGroupWording.couldNotMoveTitle(course: course.displayCode),
                sentence: refusal.sentence
            )
            return
        }
        isShowingReferenceCourses = true
        openReferenceGroup(place)
        WorkspaceModel.rememberOpenFolders()
    }

    /// The sentence under the New Group or Rename Group field, live, or nil.
    func referenceGroupNameProblem(_ typed: String, renaming: ReferenceShelf.Place?) -> String? {
        if let refusal = referenceShelf.refusal {
            return refusal
        }
        let problem: ReferenceShelf.NameProblem? = ReferenceShelf.nameProblem(
            typed, renaming: renaming, arrangement: referenceShelf.arrangement
        )
        return problem?.sentence
    }

    /// Start the Groups Again (an arrangement that cannot be read): moves
    /// it aside and reads the shelf again; on a refusal, the alert says why.
    func startReferenceGroupsAgain() {
        guard let coursesDirectoryURL else {
            return
        }
        let outcome: Result<String?, ReferenceShelfRefusal> = ReferenceShelfStore.startAgain(
            coursesDirectoryURL: coursesDirectoryURL,
            madeBy: ReferenceShelfStore.menu(ReferenceShelfStore.startAgainAction)
        )
        refreshReferenceShelf()
        if case .failure(let refusal) = outcome {
            referenceGroupProblem = ReferenceGroupProblem(
                title: ReferenceGroupWording.couldNotStartAgainTitle, sentence: refusal.sentence
            )
        }
    }

    /// New Group…: makes it, opens it, and — when it was chosen from inside
    /// a course's Move to Group submenu — moves that course into it, in the
    /// same change and so ONE step (#899 U4c-3). A move that is refused
    /// leaves the group made and the alert says why.
    /// Returns the sentence to show in the sheet, or nil when it was made.
    func makeReferenceGroup(named typed: String, on day: CalendarDay = CalendarDay.today()) -> String? {
        guard let coursesDirectoryURL else {
            return ReferenceGroupWording.couldNotSaveGroups
        }
        var moving: ReferenceShelfStore.Moving? = nil
        if let folderName = newGroupThenMove {
            for course in courses where course.code == folderName && course.isKeptForReference {
                let entry: ReferenceShelf.Entry = ReferenceShelf.Entry(
                    folderName: course.code, displayCode: course.displayCode, schoolYear: course.schoolYear(on: day)
                )
                moving = ReferenceShelfStore.Moving(entry: entry, entries: referenceShelfEntries(on: day))
            }
        }
        let made: ReferenceShelfStore.MadeGroup = ReferenceShelfStore.makeGroup(
            named: typed, coursesDirectoryURL: coursesDirectoryURL, thenMoving: moving,
            madeBy: ReferenceShelfStore.menu(ReferenceShelfStore.newGroupAction)
        )
        refreshReferenceShelf()
        switch made.group {
        case .failure(let refusal):
            return refusal.sentence
        case .success(let id):
            isShowingReferenceCourses = true
            openReferenceGroup(.made(id))
            WorkspaceModel.rememberOpenFolders()
            if newGroupThenMove != nil {
                newGroupThenMove = nil
            }
            if let moving, let refusal = made.moveRefusal {
                referenceGroupProblem = ReferenceGroupProblem(
                    title: ReferenceGroupWording.couldNotMoveTitle(course: moving.entry.displayCode),
                    sentence: refusal.sentence
                )
            }
            return nil
        }
    }

    /// Rename Group…: returns the sentence to show in the sheet, or nil.
    func renameReferenceGroup(_ group: ReferenceShelfGroup, to typed: String) -> String? {
        guard let coursesDirectoryURL else {
            return ReferenceGroupWording.couldNotSaveGroups
        }
        let refusal: ReferenceShelfRefusal? = ReferenceShelfStore.renameGroup(
            group.place, to: typed, coursesDirectoryURL: coursesDirectoryURL,
            madeBy: ReferenceShelfStore.menu(ReferenceShelfStore.renameGroupAction)
        )
        refreshReferenceShelf()
        return refusal?.sentence
    }

    /// The courses in a group, filtered out of view or not.
    func referenceCourses(in group: ReferenceShelfGroup, on day: CalendarDay = CalendarDay.today()) -> [Course] {
        var inTheGroup: [Course] = []
        for course in courses where course.isKeptForReference {
            if referenceShelfPlace(of: course, on: day) == group.place {
                inTheGroup.append(course)
            }
        }
        return inTheGroup
    }

    /// The group whose own row is selected, as the shelf draws it now, or nil
    /// (#1014, ruling 210). A group that is not drawn (gone, emptied of its
    /// last course, narrowed away by the filter, or under the folded Reference
    /// Courses heading) is not selected: a command never acts on a row the teacher cannot see.
    var selectedReferenceGroup: ReferenceShelfGroup? {
        guard case .referenceGroup(let identifier) = selection else {
            return nil
        }
        if !isShowingReferenceCourses {
            return nil
        }
        for group in referenceShelfGroups() where group.id == identifier {
            return group
        }
        return nil
    }

    /// Tells the menu bar about the selected group, by the questions its
    /// right-click menu asks. With no such group drawn, nothing is selected.
    func putTheSelectedGroup(into situation: inout SubjectMenuRules.Situation) {
        guard let group = selectedReferenceGroup else {
            situation.row = .none
            return
        }
        situation.row = .referenceGroup
        switch group.place {
        case .year:
            situation.groupKind = .year
        case .noYear:
            situation.groupKind = .noYear
        case .made:
            situation.groupKind = .made
        }
        situation.groupsCannotChange = !referenceGroupsMayChange
        situation.groupHeld = group.group.isMade && !mayRemoveReferenceGroup(group)
    }

    /// Whether Remove Group can act: not while the groups cannot be
    /// changed, while the group is already going, and while any of its
    /// courses is busy or open in Obsidian, or has materials that cannot be
    /// copied (#1257).
    ///
    /// `askingTheMaterials` is false for Try Again under the alert that said
    /// they could not be copied: the copy asks the disk itself, and says so
    /// again when nothing has changed.
    func mayRemoveReferenceGroup(_ group: ReferenceShelfGroup, askingTheMaterials: Bool = true) -> Bool {
        if !referenceGroupsMayChange || referenceGroupsBeingRemoved.contains(group.id) {
            return false
        }
        guard let workspaceURL else {
            return false
        }
        if askingTheMaterials && materialsHold(ofGroup: group) != nil {
            return false
        }
        let inTheGroup: [Course] = referenceCourses(in: group)
        if ScheduledDeployCleanup.isAnyHeldInThisCopy(
            ScheduledDeployCleanup.leasesOfAGroup(inTheGroup, workingFolderURL: workspaceURL)
        ) {
            return false
        }
        var coursePaths: [String] = []
        for course in inTheGroup {
            if restoreFromArchivedWaits(course.code) || CourseActivity.courseIsBusy(
                folderPath: workspaceURL.path, courseCode: course.code
            ) {
                return false
            }
            coursePaths.append(course.directoryURL.path)
        }
        return !ReferenceGroupObsidianHold.greys(coursePaths: coursePaths, openVaultPaths: vaultsLastSeenOpen)
    }

    /// Reads what is open in Obsidian now, for `mayRemoveReferenceGroup`.
    func readWhatIsOpenInObsidian() {
        let openNow: [String] = FolderActions.openVaultPathsNow
        if openNow != vaultsLastSeenOpen {
            vaultsLastSeenOpen = openNow
        }
    }

    /// Remove Group (#1002): the group and every course in it go to
    /// Archived at once, in one step; Edit ▸ Undo brings them back.
    /// `isTryAgain` is true from the alert that said the materials could not
    /// be copied.
    func removeReferenceGroup(
        _ group: ReferenceShelfGroup, runner: LaunchControlRunning = LaunchControl(), isTryAgain: Bool = false
    ) async {
        guard let coursesDirectoryURL, case .made(let id) = group.place else {
            return
        }
        // Something may have changed since the menu was drawn.
        readWhatIsOpenInObsidian()
        if !mayRemoveReferenceGroup(group, askingTheMaterials: !isTryAgain) {
            return
        }
        referenceGroupsBeingRemoved.insert(group.id)
        defer {
            referenceGroupsBeingRemoved.remove(group.id)
        }
        let leaving: [Course] = referenceCourses(in: group)
        let result: ScheduledDeployCleanup.GroupRemovalResult = await ScheduledDeployCleanup.removeGroup(
            withID: id, named: group.title, courses: leaving, coursesDirectoryURL: coursesDirectoryURL, runner: runner
        )
        if result.wasHeld {
            return
        }
        if let stopped = result.materialsNotCopied {
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(
                    asked: "remove the group \"\(group.title)\"", sentence: stopped.localizedDescription
                )
            )
            // The archives are made off the main actor, as below.
            if self.coursesDirectoryURL == coursesDirectoryURL {
                refreshReferenceShelf()
                say(stopped, title: MaterialsNotCopied.Wording.groupNotRemovedTitle(group: group.title), goingOnWith: {
                    Task { @MainActor in
                        await self.removeReferenceGroup(group, runner: runner, isTryAgain: true)
                    }
                })
            }
            return
        }
        if !result.didRemove {
            let sentence: String = result.problem ?? ReferenceGroupWording.couldNotSaveGroups
            ActivityTrail.note(
                .referenceGroupsNotChanged,
                ReferenceShelfStore.notChangedLine(asked: "remove the group \"\(group.title)\"", sentence: sentence)
            )
            // The archives are made off the main actor: the window may show
            // another working folder by now.
            if self.coursesDirectoryURL == coursesDirectoryURL {
                refreshReferenceShelf()
                referenceGroupProblem = ReferenceGroupProblem(
                    title: ReferenceGroupWording.couldNotRemoveTitle(group: group.title), sentence: sentence
                )
            }
            return
        }
        ActivityTrail.note(
            .referenceGroupRemoved,
            "removed the group \"\(group.title)\"; \(ReferenceGroupWording.courses(leaving.count)) went to Archived with it"
        )
        if self.coursesDirectoryURL != coursesDirectoryURL {
            return
        }
        for stopped in result.stoppedCourses {
            turnedOffDeployBanners.append(
                TurnedOffDeployBanner(course: stopped.displayCode, courseCode: stopped.code, sectionNumber: nil)
            )
        }
        expandedReferenceGroups.remove(id)
        if selection == .referenceGroup(group.id) {
            selection = nil
        }
        for course in leaving {
            switch selection {
            case .course(let code) where code == course.code:
                selection = nil
            case .section(let code, _) where code == course.code:
                selection = nil
            default:
                break
            }
        }
        // Course Settings typed in another course stay as they were typed.
        reloadCourses(keepingUnsavedEdits: true)
        refreshReferenceShelf()
        WorkspaceModel.rememberOpenFolders()
    }
}

/// Remove Group, and Redo Remove Group, while a course of the group is open
/// in Obsidian: greyed, in both directions, by this one rule (#1002, H11).
/// Both stay greyed until Obsidian closes the course, and nothing is asked
/// (Russell's ruling 50, 2026-12-23).
nonisolated enum ReferenceGroupObsidianHold {

    // MARK: - Functions

    static func greys(coursePaths: [String], openVaultPaths: [String]) -> Bool {
        for coursePath in coursePaths {
            if FolderActions.openVaultWouldBeStranded(byMoving: coursePath, openVaultPaths: openVaultPaths) {
                return true
            }
        }
        return false
    }
}

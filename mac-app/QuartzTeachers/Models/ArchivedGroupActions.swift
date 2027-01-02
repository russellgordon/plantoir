import Foundation

/// A group in Archived, as the window shows it, brings it back and deletes
/// it (#1002, Russell's rulings 23, 79 and 269.2).
extension WorkspaceModel {

    // MARK: - Computed properties

    /// What the sidebar's Archived shows.
    var archivedRows: [ArchivedShelf.Row] {
        return ArchivedShelf.rows(of: archivedItems, archivedGroups: referenceShelf.arrangement.archivedGroups)
    }

    /// The group whose own row in Archived is selected, or nil.
    var selectedArchivedGroup: ArchivedGroup? {
        guard case .archivedGroup(let identifier) = selection else {
            return nil
        }
        return archivedGroup(withIdentifier: identifier)
    }

    // MARK: - Functions

    func archivedGroup(withIdentifier identifier: String) -> ArchivedGroup? {
        for row in archivedRows {
            if case .group(let group) = row, group.id == identifier {
                return group
            }
        }
        return nil
    }

    /// Whether an archive's own row is under no folded group.
    func archivedRowIsUnfolded(_ item: ArchivedItem) -> Bool {
        for row in archivedRows {
            if case .group(let group) = row, group.items.contains(item) {
                return expandedArchivedGroups.contains(group.id)
            }
        }
        return true
    }

    /// Whether Restore for a group in Archived is grey, at every door: while
    /// the groups cannot be changed, and while any one of its courses could
    /// not be restored on its own.
    func restoreArchivedGroupWaits(_ group: ArchivedGroup) -> Bool {
        if !referenceGroupsMayChange {
            return true
        }
        for item in group.items where restoreFromArchivedWaits(item) {
            return true
        }
        return false
    }

    /// Whether Delete on a group in Archived is grey: it is for any one of
    /// its archives.
    func deleteArchivedGroupWaits(_ group: ArchivedGroup) -> Bool {
        for item in group.items where deleteArchiveWaits(item) {
            return true
        }
        return folderIsAway
    }

    /// Restore on a group in Archived: the group and every course still in
    /// it come back, in one step. Nothing is asked; Edit ▸ Undo puts all of
    /// it back in Archived.
    func restoreArchivedGroup(_ group: ArchivedGroup) async {
        // Something may have changed since the menu was drawn.
        guard let coursesDirectoryURL, let workspaceURL, !restoreArchivedGroupWaits(group) else {
            return
        }
        // Every course is held whole until the restore ends, all or none, as
        // Remove Group holds them. Nothing is awaited between the look and
        // the taking.
        var folderNames: [String] = []
        for item in group.items {
            folderNames.append(item.courseCode)
        }
        let leases: [UndoStepLease] = ScheduledDeployCleanup.leasesOfAGroup(
            folderNames: folderNames, workingFolderURL: workspaceURL
        )
        if ScheduledDeployCleanup.isAnyHeldInThisCopy(leases) {
            return
        }
        for lease in leases {
            CourseActivity.beginUndoMove(lease)
        }
        defer {
            for lease in leases {
                CourseActivity.endUndoMove(lease)
            }
        }
        var problem: String? = nil
        var landed: [CourseRestorer.LandedFromArchived] = []
        do {
            // Known only now, so no menu item could be greyed by it.
            if await ScheduledDeployCleanup.isAnyBuiltElsewhere(leases) {
                throw JournaledStepError.anotherChangeIsUnderWay
            }
            landed = try await CourseRestorer.restoreGroup(group, coursesDirectoryURL: coursesDirectoryURL)
        } catch let refusal as ReferenceShelfRefusal {
            problem = refusal.sentence
        } catch let courseProblem as CourseRestorer.Problem {
            problem = courseProblem.wordsForRestoreFromArchived
        } catch where RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
            let listIsBusy: Bool = RefusedForAnotherChange.listIsBusy(error)
            ActivityTrail.note(
                .courseRestoreLeftAsItWas,
                RefusedForAnotherChange.restoreCourseTrailLine(course: group.title, listIsBusy: listIsBusy)
            )
            // The one course's sentence with the group's name, as Remove
            // Group's has it (ruling 57).
            problem = RefusedForAnotherChange.said(
                RefusedForAnotherChange.restoreCourse(course: group.title, listIsBusy: listIsBusy)
            )
        } catch {
            problem = error.localizedDescription
        }
        for one in landed {
            ActivityTrail.note(
                .courseRestoredFromABackup,
                WorkspaceModel.restoredFromArchivedTrailLine(
                    item: one.item, landedIn: one.folderName, coursesDirectoryURL: coursesDirectoryURL
                )
            )
        }
        // The archives are unpacked off the main actor: the window may show
        // another working folder by now.
        if self.coursesDirectoryURL != coursesDirectoryURL {
            return
        }
        if let problem {
            restoreProblem = problem
            refreshReferenceShelf()
            return
        }
        var told: [(course: String, news: MaterialsNews)] = []
        for one in landed {
            if let news = one.materialsNews {
                told.append((course: one.item.courseCode, news: news))
            }
        }
        sayOfMaterials(told, title: RestoreWholeCourseWording.restoredTitle(course: group.title))
        // Course Settings typed in another course stay as they were typed.
        reloadCourses(keepingUnsavedEdits: true)
        refreshReferenceShelf()
        expandedArchivedGroups.remove(group.id)
        // Unfolded and selected, as a restored course is (ruling 24).
        isShowingReferenceCourses = true
        openReferenceGroup(.made(group.id))
        selection = .referenceGroup(ReferenceShelf.identifier(for: .made(group.id)))
        WorkspaceModel.rememberOpenFolders()
    }

    /// Delete on a group in Archived: every archive in it goes to the Trash
    /// as ONE Undo step (action `deleteArchive`, one `trash` op for each),
    /// with nothing asked, and Undo brings the group back with all of them:
    /// `reference-shelf.json` still says which group each was in, since
    /// nothing is written there. A group of one is the delete of that
    /// archive. A drive with no Trash asks once: how many, which group, and
    /// why Undo could not bring them back.
    func deleteArchivedGroup(_ group: ArchivedGroup) {
        if group.items.count == 1 {
            deleteArchive(group.items[0])
            return
        }
        archiveDeleteForGoodRequest = nil
        guard let root = workspaceURL?.standardizedFileURL else {
            return
        }
        var paths: [String] = []
        var itemOfPath: [String: ArchivedItem] = [:]
        var courses: Set<String> = []
        var reasons: [String] = []
        for item in group.items {
            guard let path = UndoFolderPlaces.relativePath(of: item.fileURL, under: root) else {
                reasons.append(CocoaError(.fileNoSuchFile).localizedDescription)
                continue
            }
            paths.append(path)
            itemOfPath[path] = item
            courses.insert(item.courseCode)
        }
        // The step names a course only when every archive is of that one.
        let course: String? = courses.count == 1 ? courses.first : nil
        let draft: UndoOpsDraft = UndoOpsDraft(
            action: UndoAction(key: "deleteArchive", arguments: [:]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: FolderIdentity.canonicalPath(root.path),
            course: course,
            section: nil,
            actionClass: "A",
            holds: course == nil ? nil : "course",
            ops: [],
            blobs: []
        )
        let each: UndoTrashEachOutcome = JournaledWrite.perform(
            trashingEach: paths, draft: draft, in: nil,
            trashing: UndoTrashLocation.forThisProcess
        )
        let went: PathsToTheTrash = WorkspaceModel.whatWentToTheTrash(
            each, asked: paths, under: root, thing: "archive", command: BackupDeleteWording.deleteArchivesCommand(count:)
        )
        var moved: [ArchivedItem] = []
        for path in went.moved {
            if let item = itemOfPath[path] {
                moved.append(item)
            }
        }
        var withNoTrash: [ArchivedItem] = []
        for failure in went.failed {
            guard let item = itemOfPath[failure.path] else {
                continue
            }
            if WorkspaceModel.isNoTrashOnThatDrive(failure.error) {
                withNoTrash.append(item)
            } else if FileManager.default.fileExists(atPath: item.fileURL.path) {
                // One already gone from the disk leaves the list, and
                // nothing is said.
                reasons.append(failure.error.localizedDescription)
            }
        }
        if withNoTrash.isEmpty {
            showArchivesProblem(reasons)
        } else {
            archiveDeleteForGoodRequest = ArchivesToDeleteForGood(items: withNoTrash, groupName: group.title)
        }
        finishArchiveDeletion(moved, deletedForGood: false)
    }

    /// Lets the selection go when it is a group in Archived with no archive
    /// left, so the window does not say that a course was not found.
    func letGoOfAnArchivedGroupThatIsGone() {
        guard case .archivedGroup(let identifier) = selection else {
            return
        }
        if archivedGroup(withIdentifier: identifier) == nil {
            selection = nil
        }
    }

    /// Tells the menu bar about the selected group in Archived. With no such
    /// group there, nothing is selected.
    func putTheSelectedArchivedGroup(into situation: inout SubjectMenuRules.Situation) {
        guard let group = selectedArchivedGroup else {
            situation.row = .none
            return
        }
        situation.row = .archivedGroup
        situation.structuralHold = restoreArchivedGroupWaits(group)
        situation.restoring = deleteArchivedGroupWaits(group)
    }
}

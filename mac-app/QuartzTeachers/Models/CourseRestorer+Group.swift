import Foundation

/// Restore on a group in Archived (#1002, Russell's ruling 79;
/// `referenceCourses.groups.archived.restore` in `contracts/shared-rules.json`).
extension CourseRestorer {

    // MARK: - Types

    /// One course a group's restore put back, and the folder it came back in.
    struct LandedFromArchived {

        // MARK: - Stored properties

        let item: ArchivedItem

        let folderName: String
    }

    /// One course of the group, unpacked and checked, waiting for the step.
    nonisolated private struct ComingBack: Sendable {

        // MARK: - Stored properties

        let archiveURL: URL

        let payload: URL

        let folderName: String
    }

    // MARK: - Functions

    /// Brings a group in Archived back to the shelf with every course still
    /// in it, and says where each came back.
    ///
    /// **One step** with no course, made of what the restore of one course
    /// plans for each (a `createTree` held by its archive, and the archive's
    /// move to the held place), then the shelf's file as ONE change
    /// (`ReferenceShelfStore.planGroupArrival`). Every archive is unpacked
    /// and checked before anything moves: all or none. The shelf's lock is
    /// taken before the list's, and held off the main actor.
    static func restoreGroup(_ group: ArchivedGroup, coursesDirectoryURL: URL) async throws -> [LandedFromArchived] {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let heldPlaceURL: URL = workingFolderURL.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        var landing: [LandedFromArchived] = []
        var comingBack: [ComingBack] = []
        var stagings: [URL] = []
        defer {
            for staging in stagings {
                RestoreSwap.removeStaging(staging)
            }
            for one in landing {
                ReferenceStaging.remove(
                    at: coursesDirectoryURL.appendingPathComponent(ReferenceStaging.stagingName(for: one.folderName))
                )
                ReferenceStaging.giveBack(one.folderName, inCoursesDirectory: coursesDirectoryURL)
            }
        }

        for item in group.items {
            // Each name is claimed until the step is made, so no other
            // arrival, nor another course of the group, is given it.
            switch ReferenceStaging.claimTheNextFreeName(
                item.courseCode, inCoursesDirectory: coursesDirectoryURL, passingOverAFolderThere: true
            ) {
            case .claimed(let claimedName):
                landing.append(LandedFromArchived(item: item, folderName: claimedName))
            case .couldNotStart(let reason):
                throw Problem.refused(reason)
            }
        }
        for one in landing {
            let archiveName: String = one.item.fileURL.lastPathComponent
            var unpackerSaid: String? = nil
            do {
                let staging: URL = try stagingWhereItIsSwept(
                    coursesDirectoryURL, courseCode: one.item.courseCode, archiveName: archiveName
                )
                stagings.append(staging)
                let unpacked: Unpacked = await unpackOffTheMainActor(
                    one.item.fileURL, named: one.item.courseCode, into: staging.appendingPathComponent(RestoreSwap.unpackName)
                )
                unpackerSaid = unpacked.unpackerSaid
                let payload: URL = try unpacked.payload.get()
                try checkAnArchivedCourse(payload, courseCode: one.item.courseCode)
                comingBack.append(ComingBack(archiveURL: one.item.fileURL, payload: payload, folderName: one.folderName))
            } catch {
                noteArchivedCourseLeftAsItWas(
                    error, unpackerSaid: unpackerSaid, courseCode: one.item.courseCode, archiveName: archiveName
                )
                throw error
            }
        }

        // No built site is left of a course an Undo takes out, nor published
        // over the one coming back, as when one course is restored.
        for one in landing {
            BuildOutputLocation.discardBuiltSites(forWorkingFolder: workingFolderURL, courseCode: one.folderName)
        }
        let step: JournaledStep = JournaledStep(
            workingFolder: workingFolderURL, maker: UndoStepMaker(madeBy: "menu", action: restoreArchivedAction)
        )
        let returning: [ComingBack] = comingBack
        let made: ReferenceShelf.MadeGroup = group.group
        do {
            try await Task.detached(priority: .userInitiated) {
                var archiveNames: [String: String] = [:]
                for one in returning {
                    let heldZipURL: URL = heldPlaceURL.appendingPathComponent(one.archiveURL.lastPathComponent)
                    try step.takeInTree(
                        from: one.payload, at: coursesDirectoryURL.appendingPathComponent(one.folderName),
                        heldBy: one.archiveURL, heldAt: heldZipURL, inZip: one.payload.lastPathComponent
                    )
                    try planTheArchivesMove(one.archiveURL, to: heldZipURL, into: step)
                    archiveNames[one.folderName] = one.archiveURL.lastPathComponent
                }
                let shelfLock: ReferenceShelfStore.HeldLock = ReferenceShelfStore.HeldLock(
                    on: coursesDirectoryURL.appendingPathComponent(".internal")
                )
                defer {
                    shelfLock.release()
                }
                try ReferenceShelfStore.planGroupArrival(
                    of: made, archiveNames: archiveNames, coursesDirectoryURL: coursesDirectoryURL, into: step
                )
                try step.make()
            }.value
        } catch {
            // Another change under way is the caller's to say and to write
            // down, with the group's name.
            if !RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                noteNothingWasChangedIfTheListCouldNotTakeIt(error, course: group.title, section: nil)
                for one in landing {
                    noteArchivedCourseLeftAsItWas(
                        error, unpackerSaid: nil, courseCode: one.item.courseCode,
                        archiveName: one.item.fileURL.lastPathComponent
                    )
                }
            }
            throw error
        }
        for one in landing {
            WholeCourseRestore.afterTheCommit(courseURL: coursesDirectoryURL.appendingPathComponent(one.folderName))
        }
        ReferenceShelfStore.announceChange(inCoursesDirectory: coursesDirectoryURL)
        return landing
    }
}

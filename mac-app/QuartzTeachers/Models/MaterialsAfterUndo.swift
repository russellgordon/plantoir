import Foundation

/// A course's materials after an Undo or a Redo of a step that brought the
/// course back (#1257; `contracts/course-management.json` ->
/// `backups.materials.afterUndo`). A step says nothing of a materials folder
/// it did not make, so one deleted since, on the strength of the copy in the
/// archive, is put back here, by a restore's own rule.
nonisolated enum MaterialsAfterUndo {

    // MARK: - Functions

    /// Puts back the materials of every course the move brought back, from the
    /// zip that holds the course. A folder that is there is kept. What cannot
    /// be put back is told, and stays in that zip, which then is never deleted
    /// (`UndoHeldByZip.releaseZipsInTheHeldPlace`).
    @concurrent
    static func putBack(
        byAMoveOf step: UndoStep, _ direction: UndoDirection, resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> [(course: String, news: MaterialsNews)] {
        guard let folder = step.workingFolder, let root = resolveRoot(folder) else {
            return []
        }
        var told: [(course: String, news: MaterialsNews)] = []
        for op in step.ops where op.knownKind == (direction == .backward ? .removeTree : .createTree) {
            guard let path = op.path, UndoHeldByZip.isACoursesPlace(path),
                  let zip = UndoHeldByZip.zipNow(of: op, in: step, direction: direction == .backward ? .forward : .backward) else {
                continue
            }
            let courseURL: URL = UndoPlacePath.url(root: root, relative: path)
            let zipURL: URL = UndoPlacePath.url(root: root, relative: zip)
            if !MaterialsInAZip.isAFolder(courseURL.path) || !MaterialsInAZip.areIn(zipURL) {
                continue
            }
            let news: MaterialsNews?
            do {
                news = try putBack(from: zipURL, toCourseAt: courseURL)
            } catch {
                news = .notPutBack(direction)
            }
            if let news {
                told.append((course: MaterialsInAZip.name(ofCourseAt: courseURL), news: news))
            }
        }
        return told
    }

    /// One course's. Returns what the teacher is told, if anything.
    private static func putBack(from zipURL: URL, toCourseAt courseURL: URL) throws -> MaterialsNews? {
        let recorded: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: courseURL)
        if MaterialsInAZip.isAFolder(recorded.path) {
            return nil
        }
        let staging: URL = try CourseRestorer.stagingWhereItIsSwept(
            courseURL.deletingLastPathComponent(), courseCode: courseURL.lastPathComponent, archiveName: zipURL.lastPathComponent
        )
        defer {
            RestoreSwap.removeStaging(staging)
        }
        let unpacked: URL = staging.appendingPathComponent(RestoreSwap.unpackName)
        if !MaterialsInAZip.take(MaterialsInAZip.nameInTheZip, outOf: zipURL, into: unpacked) {
            throw CocoaError(.fileReadUnknown)
        }
        // The course's record alone stands for the unpacked course.
        let payload: URL = unpacked.appendingPathComponent(courseURL.lastPathComponent)
        if recorded.isRecorded {
            try MaterialsFolder.record(recorded.path, inTheCourseAt: payload)
        }
        guard let materials = try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL) else {
            return nil
        }
        try materials.put()
        if materials.isInstead {
            do {
                try MaterialsFolder.record(materials.placeURL.lastPathComponent, inTheCourseAt: courseURL)
            } catch {
                materials.takeAway()
                throw error
            }
        }
        return materials.news
    }
}

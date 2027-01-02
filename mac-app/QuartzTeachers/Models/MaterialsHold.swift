import Foundation
import Observation

/// Why no copy of a course can be made with its materials in it, known before
/// the teacher acts (#1257, ruling 384;
/// `contracts/course-management.json` → `backups.materials.greyed`). The
/// commands that would make one are greyed, and the reason shows in place.
nonisolated enum MaterialsHold: String, Equatable, Sendable {
    case driveIsNotConnected
    /// The folder is, or holds, the working folder, as only an assistant can
    /// have recorded: which files in it are materials cannot be told.
    case holdsTheCourses

    // MARK: - Functions

    /// The line under the course's Materials row.
    func rowLine(course: String) -> String {
        switch self {
        case .driveIsNotConnected:
            return CourseSettingsWording.materialsFolderDriveAway(course: course)
        case .holdsTheCourses:
            return CourseSettingsWording.materialsFolderHasTheCourses(course: course)
        }
    }

    /// What the sidebar's greyed remove button says under the pointer.
    func removeButtonHelp(course: String) -> String {
        switch self {
        case .driveIsNotConnected:
            return "\(course)’s materials are on a drive that is not connected"
        case .holdsTheCourses:
            return "\(course)’s materials folder has your courses in it"
        }
    }

    /// The line on the page of a backup or an archive whose Restore is greyed.
    func restoreLine(course: String) -> String {
        switch self {
        case .driveIsNotConnected:
            return "\(course)’s materials are on a drive that is not connected. "
                 + "Connect it, or choose another folder beside Materials for \(course), then restore."
        case .holdsTheCourses:
            return "\(course)’s materials folder has your courses in it. "
                 + "Choose another folder beside Materials for \(course) and move the materials into it, then restore."
        }
    }
}

/// What the last look found of each course's materials, one answer for the
/// whole app: the menus, the remove button, the Materials row and the pages
/// of backups and archives all read it here, so they never disagree.
///
/// The disk is asked off the main actor, because a network drive that has
/// stopped answering can hold the question for half a minute. Meanwhile the
/// last answer stands. One look at a course runs at a time.
@Observable
@MainActor
final class MaterialsLooks {

    // MARK: - Stored properties

    static let shared: MaterialsLooks = MaterialsLooks()

    /// The courses that cannot be copied now, by the path of their folder.
    private(set) var holds: [String: MaterialsHold] = [:]

    /// The archives, by path, that hold a course kept for reference, which
    /// comes back beside the course that is there. What an archive holds
    /// never changes, so each is read once.
    private(set) var archivesKeptForReference: Set<String> = []

    @ObservationIgnored private var archivesLookedAt: Set<String> = []

    /// The courses being looked at now.
    @ObservationIgnored private var beingLookedAt: Set<String> = []

    /// Courses asked about again while a look was running: another follows.
    @ObservationIgnored private var askedAgain: Set<String> = []

    /// Asks the disk about one course. A test hands in its own.
    @ObservationIgnored private let holdOnDisk: @Sendable (URL) -> MaterialsHold?

    // MARK: - Initializer

    init(holdOnDisk: @escaping @Sendable (URL) -> MaterialsHold? = MaterialsInAZip.hold(ofCourseAt:)) {
        self.holdOnDisk = holdOnDisk
    }

    // MARK: - Functions

    func hold(ofCourseAt courseURL: URL) -> MaterialsHold? {
        return holds[courseURL.path]
    }

    /// Looks at a course again and returns at once; the answer arrives in
    /// `holds`.
    func look(atCourse courseURL: URL) {
        let path: String = courseURL.path
        if beingLookedAt.contains(path) {
            askedAgain.insert(path)
            return
        }
        beingLookedAt.insert(path)
        Task { @MainActor in
            var found: MaterialsHold? = await answer(forCourse: courseURL)
            while askedAgain.remove(path) != nil {
                found = await answer(forCourse: courseURL)
            }
            beingLookedAt.remove(path)
            if holds[path] != found {
                holds[path] = found
            }
        }
    }

    /// Reads, once, whether an archive holds a course kept for reference.
    func look(atArchive item: ArchivedItem) {
        if !archivesLookedAt.insert(item.fileURL.path).inserted {
            return
        }
        Task { @MainActor in
            let isKept: Bool = await Task.detached(priority: .userInitiated) {
                return CourseRestorer.isKeptForReference(item)
            }.value
            if isKept {
                archivesKeptForReference.insert(item.fileURL.path)
            }
        }
    }

    func isKnownToBeKeptForReference(_ item: ArchivedItem) -> Bool {
        return archivesKeptForReference.contains(item.fileURL.path)
    }

    /// The disk's answer, waited for off the main actor.
    private func answer(forCourse courseURL: URL) async -> MaterialsHold? {
        let holdOnDisk: @Sendable (URL) -> MaterialsHold? = self.holdOnDisk
        return await Task.detached(priority: .userInitiated) {
            return holdOnDisk(courseURL)
        }.value
    }
}

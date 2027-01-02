import Foundation

/// The folder where an assistant puts the materials it is asked to make for a
/// course (#1257; `contracts/app-rules.json` →
/// `configurationRules.materialsFolderRow`).
///
/// The value has one home: the file the assistants' handouts skill reads and
/// writes, `contracts/file-formats.json` → `handoutsFolder`.
nonisolated enum MaterialsFolder {

    // MARK: - Types

    struct Location: Equatable {

        // MARK: - Stored properties

        /// The folder's full path.
        let path: String

        /// False for the default, before the first material is made in it.
        let isRecorded: Bool
    }

    // MARK: - Functions

    static func fileURL(courseDirectory: URL) -> URL {
        return courseDirectory.appendingPathComponent(".internal/handouts/handouts.json", isDirectory: false)
    }

    /// The folder a course has from the start, in the working folder beside
    /// `courses`. Only an assistant makes it, with the first material.
    static func defaultLocation(courseDirectory: URL) -> Location {
        let name: String = courseDirectory.lastPathComponent + " Materials"
        let folder: URL = workingFolder(courseDirectory: courseDirectory).appendingPathComponent(name)
        return Location(path: folder.path, isRecorded: false)
    }

    /// The folder this course uses now. It may not be on the disk.
    /// `recordedIn` is a copy of the course whose record is read instead: one
    /// unpacked from an archive, before it goes to `courseDirectory`.
    static func location(courseDirectory: URL, recordedIn copy: URL? = nil) -> Location {
        let recorded: String = remembered(courseDirectory: copy ?? courseDirectory)["folder"] as? String ?? ""
        if recorded.isEmpty {
            return defaultLocation(courseDirectory: courseDirectory)
        }
        if recorded.hasPrefix("/") {
            return Location(path: recorded, isRecorded: true)
        }
        let folder: URL = workingFolder(courseDirectory: courseDirectory).appendingPathComponent(recorded)
        return Location(path: folder.path, isRecorded: true)
    }

    /// What is written for a folder chosen: from the working folder when it is
    /// in there, so that it moves with the courses.
    static func record(forChosen path: String, courseDirectory: URL) -> String {
        let parts: [String] = URL(fileURLWithPath: path).standardizedFileURL.pathComponents
        let workingParts: [String] = workingFolder(courseDirectory: courseDirectory).standardizedFileURL.pathComponents
        if parts.count > workingParts.count && parts.starts(with: workingParts) {
            return parts.dropFirst(workingParts.count).joined(separator: "/")
        }
        return path
    }

    /// Whether a course's page has the row: with an assistant to make the
    /// materials, or with a folder one has recorded, which is copied with the
    /// course and can keep it from being archived. One rule for every course,
    /// one kept for reference too (ruling 383).
    @MainActor
    static func rowIsShown(for course: Course, presence: OutsideAssistantPresence) -> Bool {
        if presence.claudeIsInstalled || presence.codexIsInstalled || presence.copilotIsInstalled {
            return true
        }
        return location(courseDirectory: course.directoryURL).isRecorded
    }

    /// Remembers `path`, as one step on the Undo list. Nothing when it is the
    /// course's folder already.
    @MainActor
    static func choose(_ path: String, for course: Course, on day: CalendarDay) async throws {
        if path == location(courseDirectory: course.directoryURL).path {
            return
        }
        var values: [String: Any] = remembered(courseDirectory: course.directoryURL)
        values["folder"] = record(forChosen: path, courseDirectory: course.directoryURL)
        values["recorded"] = day.text
        // What the teacher told an assistant was about the folder before.
        values.removeValue(forKey: "teacherSaid")
        let data: Data = try JSONSerialization.data(
            withJSONObject: values, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        // A reference course an earlier version locked has this file locked
        // too; now it never is (`ReferenceLock.neverLocked`).
        if ReferenceLock.isLocked(fileURL(courseDirectory: course.directoryURL)) {
            ReferenceLock.clearLock(at: fileURL(courseDirectory: course.directoryURL))
        }
        let step: JournaledStep = JournaledStep(
            course: course, section: nil, maker: UndoStepMaker.sheet("saveCourseSettings"), holds: "course"
        )
        step.write(data, to: fileURL(courseDirectory: course.directoryURL))
        try await step.makeOffTheMainActor()
    }

    /// Writes `folder` as the record of a course that is coming back, with no
    /// step of its own: one unpacked from an archive, not yet in its place; or
    /// one in its place that an Undo or a Redo has just brought back, whose
    /// materials had to get a new folder (`MaterialsAfterUndo`).
    static func record(_ folder: String, inTheCourseAt copy: URL) throws {
        var values: [String: Any] = remembered(courseDirectory: copy)
        values["folder"] = folder
        values.removeValue(forKey: "teacherSaid")
        let url: URL = fileURL(courseDirectory: copy)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(
            withJSONObject: values, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        ).write(to: url, options: .atomic)
    }

    private static func workingFolder(courseDirectory: URL) -> URL {
        return courseDirectory.deletingLastPathComponent().deletingLastPathComponent()
    }

    private static func remembered(courseDirectory: URL) -> [String: Any] {
        guard let data = try? Data(contentsOf: fileURL(courseDirectory: courseDirectory)) else {
            return [:]
        }
        let values: Any? = try? JSONSerialization.jsonObject(with: data)
        return values as? [String: Any] ?? [:]
    }
}

/// How the materials folder's row reads.
nonisolated struct MaterialsFolderRow: Equatable {

    // MARK: - Stored properties

    let trail: DeployFolderRow.Trail

    /// What is wrong with the folder, or nil for the caption.
    let line: String?

    // MARK: - Initializer

    /// `trail` is how the deploy folder's rule draws the same folder. A
    /// default that was never made is not missing. `hold` is why the course,
    /// called `course`, cannot be copied with the folder.
    init(location: MaterialsFolder.Location, trail: DeployFolderRow.Trail, hold: MaterialsHold?, course: String) {
        if let hold {
            self.trail = hold == .driveIsNotConnected ? .questioned : .plain
            line = hold.rowLine(course: course)
        } else if location.isRecorded && trail == .questioned {
            self.trail = .questioned
            line = CourseSettingsWording.materialsFolderGone
        } else {
            self.trail = .plain
            line = nil
        }
    }
}

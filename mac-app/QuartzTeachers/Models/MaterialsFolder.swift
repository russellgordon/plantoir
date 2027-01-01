import Foundation

/// The folder where an assistant puts the materials it is asked to make for a
/// course (#1257; `contracts/app-rules.json` →
/// `configurationRules.materialsFolderRow`).
///
/// The value has one home: the file the assistants' handouts skill reads and
/// writes, `contracts/file-formats.json` → `handoutsFolder`.
nonisolated enum MaterialsFolder {

    // MARK: - Functions

    static func fileURL(courseDirectory: URL) -> URL {
        return courseDirectory.appendingPathComponent(".internal/handouts/handouts.json", isDirectory: false)
    }

    /// The folder's full path, or "" with none chosen.
    static func path(courseDirectory: URL) -> String {
        let values: [String: Any] = remembered(courseDirectory: courseDirectory)
        return values["folder"] as? String ?? ""
    }

    /// Remembers `path`, as one step on the Undo list. Nothing when it is the
    /// folder remembered already.
    @MainActor
    static func choose(_ path: String, for course: Course, on day: CalendarDay) async throws {
        if path == MaterialsFolder.path(courseDirectory: course.directoryURL) {
            return
        }
        var values: [String: Any] = remembered(courseDirectory: course.directoryURL)
        values["folder"] = path
        values["recorded"] = day.text
        // What the teacher told an assistant was about the folder before.
        values.removeValue(forKey: "teacherSaid")
        let data: Data = try JSONSerialization.data(
            withJSONObject: values, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        let step: JournaledStep = JournaledStep(
            course: course, section: nil, maker: UndoStepMaker.sheet("saveCourseSettings"), holds: "course"
        )
        step.write(data, to: fileURL(courseDirectory: course.directoryURL))
        try await step.makeOffTheMainActor()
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

    /// What is said when the folder is gone, or nil for the caption.
    let line: String?

    let caption: String

    // MARK: - Initializer

    /// `trail` is how the deploy folder's rule draws the same folder.
    init(trail: DeployFolderRow.Trail) {
        self.trail = trail
        line = trail == .questioned ? CourseSettingsWording.materialsFolderGone : nil
        if trail == .none {
            caption = MaterialsFolderRow.captionWithNothingChosen()
        } else {
            caption = CourseSettingsWording.materialsFolderCaption
        }
    }

    // MARK: - Functions

    /// The one place that says what a course with no folder chosen shows.
    static func captionWithNothingChosen() -> String {
        return CourseSettingsWording.materialsFolderCaption + " " + CourseSettingsWording.materialsFolderNotChosen
    }
}

import Foundation

/// Reads which sections an archived course holds, from the settings inside
/// its zip (#1002, Russell's ruling 79; `referenceCourses.groups.archived` →
/// `theCoursesRow` in `contracts/shared-rules.json`).
///
/// An archive's name says its course and its moment, never its sections. The
/// zip holds the whole course, so its own `course_config.json` names them,
/// as it does for a course in the sidebar.
nonisolated enum ArchivedCourseSections {

    // MARK: - Functions

    /// The section numbers of an archived course, in order, or nil when the
    /// zip or the settings in it could not be read.
    @MainActor
    static func sectionNumbers(of item: ArchivedItem) async -> [Int]? {
        guard let settings = await settingsInside(item.fileURL, courseFolder: item.courseCode),
              let values = try? JSONSerialization.jsonObject(with: settings) as? [String: Any] else {
            return nil
        }
        return CourseConfiguration(values: values, lastSavedData: settings).sectionNumbers
    }

    /// The course's settings file as the zip holds it. Only that one file is
    /// read, nothing is unpacked, and it runs off the main actor.
    @concurrent
    private static func settingsInside(_ zipURL: URL, courseFolder: String) async -> Data? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
        process.arguments = ["-p", zipURL.path, "\(courseFolder)/course_config.json"]
        let output: Pipe = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return nil
        }
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        if process.terminationStatus != 0 {
            return nil
        }
        return data
    }
}

/// The sections of an archived course, as the window shows them.
extension WorkspaceModel {

    // MARK: - Computed properties

    /// The section whose row under an archived course is selected, or nil.
    var selectedArchivedSection: (item: ArchivedItem, sectionNumber: Int)? {
        guard case .archivedSection(let identifier, let sectionNumber) = selection else {
            return nil
        }
        for item in archivedItems where item.id == identifier {
            return (item: item, sectionNumber: sectionNumber)
        }
        return nil
    }

    /// Whether that row is one the list is showing.
    var selectedArchivedSectionIsInTheList: Bool {
        guard isShowingArchived, let selected = selectedArchivedSection else {
            return false
        }
        if !archivedRowIsUnfolded(selected.item) || !archivedCourseIsOpen(selected.item) {
            return false
        }
        return archivedSectionNumbers(of: selected.item).contains(selected.sectionNumber)
    }

    // MARK: - Functions

    /// The sections drawn under an archived course: none until they are read.
    func archivedSectionNumbers(of item: ArchivedItem) -> [Int] {
        return archivedSectionsByPath[item.id] ?? []
    }

    func archivedCourseIsOpen(_ item: ArchivedItem) -> Bool {
        return expandedArchivedCourses.contains(item.fileURL.lastPathComponent)
    }

    func setArchivedCourse(_ item: ArchivedItem, isOpen: Bool) {
        if isOpen {
            expandedArchivedCourses.insert(item.fileURL.lastPathComponent)
        } else {
            expandedArchivedCourses.remove(item.fileURL.lastPathComponent)
        }
        WorkspaceModel.rememberOpenFolders()
    }

    /// Reads an open archived course's sections, once: an archive does not
    /// change. One that could not be read is not kept, so opening the course
    /// again tries again.
    func readTheSectionsIfOpen(_ item: ArchivedItem) async {
        if !archivedCourseIsOpen(item) || archivedSectionsByPath[item.id] != nil {
            return
        }
        if let numbers = await ArchivedCourseSections.sectionNumbers(of: item) {
            archivedSectionsByPath[item.id] = numbers
        }
    }
}

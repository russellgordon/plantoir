import XCTest
@testable import QuartzTeachers

/// U4d-6y of #899: Rename Course, recorded from the real code
/// (`CourseRenamer.rename`, the call the Rename Course sheet makes) into
/// `undo-action-steps.json`, after Site Health's repair.
///
/// ICS3U renamed ICS4U: one step of the course folder's move
/// (`folderMoves`), then `course_code` an `editJSON` named at the NEW place
/// (`members`), made by the menu. With a publish set for section 1, the same
/// step also turns it off: an `external` op on `scheduledDeploy:<label>`
/// from its value to nil, standing apart (`externals`).
///
/// launchd is a fake (`FakeLaunchControl`), so the suite never reaches the
/// real `launchctl`, and the schedule lives in folders of the recording's
/// own. Its working folder has a FIXED path, so the job's label (named
/// after the folder) and its plist (which names the folder) are the same
/// text on every Mac and every run, and its moment is fixed far ahead.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `renameCourse` and `renameCourseWithASchedule`.
    @MainActor
    func recordTheRenameCourseActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []

        let scheduledRoot: URL = URL(fileURLWithPath: "/private/tmp/plantoir-undo-action-steps-rename-course", isDirectory: true)
        try? FileManager.default.removeItem(at: scheduledRoot)
        try FileManager.default.createDirectory(at: scheduledRoot, withIntermediateDirectories: true)
        TemporaryFolders.removeWhenThisTestEnds(scheduledRoot)
        let previousAgents: URL? = ScheduledDeploy.launchAgentsDirectoryOverride
        let previousScripts: URL? = ScheduledDeploy.scheduledScriptsDirectoryOverride
        let previousBuilds: URL? = BuildOutputLocation.buildsRootOverride
        defer {
            ScheduledDeploy.launchAgentsDirectoryOverride = previousAgents
            ScheduledDeploy.scheduledScriptsDirectoryOverride = previousScripts
            BuildOutputLocation.buildsRootOverride = previousBuilds
        }
        // Beside the working folders, never inside them: the step lists only
        // the course's own folder. Both recordings use them, so neither
        // reads the Mac's own LaunchAgents or builds.
        let agentsFolder: URL = scheduledRoot.appendingPathComponent("LaunchAgents", isDirectory: true)
        let scriptsFolder: URL = scheduledRoot.appendingPathComponent("scheduled", isDirectory: true)
        let workingFolder: URL = scheduledRoot.appendingPathComponent("working", isDirectory: true)
        try FileManager.default.createDirectory(at: agentsFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: scriptsFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: workingFolder, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agentsFolder
        ScheduledDeploy.scheduledScriptsDirectoryOverride = scriptsFolder
        BuildOutputLocation.buildsRootOverride = scheduledRoot.appendingPathComponent("builds", isDirectory: true)
        let plainRoot: URL = try UndoActionStepsTests.settingsRoot()
        let plainCourse: Course = try UndoActionStepsTests.courseToRename(in: plainRoot)
        recorded.append(try await record("renameCourse", root: plainRoot) {
            try await CourseRenamer.rename(
                plainCourse, to: "ICS4U", coursesDirectoryURL: plainRoot.appendingPathComponent("courses"),
                existingCodes: [plainCourse.code], runner: FakeLaunchControl()
            )
        })

        let scheduledCourse: Course = try UndoActionStepsTests.courseToRename(in: workingFolder)
        try UndoActionStepsTests.scheduleSectionOne(of: "ICS3U", in: workingFolder)
        recorded.append(try await record("renameCourseWithASchedule", root: workingFolder) {
            try await CourseRenamer.rename(
                scheduledCourse, to: "ICS4U", coursesDirectoryURL: workingFolder.appendingPathComponent("courses"),
                existingCodes: [scheduledCourse.code], runner: FakeLaunchControl()
            )
        })
        return recorded
    }

    /// ICS3U with one section, a class page and its settings, in `root`.
    static func courseToRename(in root: URL) throws -> Course {
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let pages: [(String, String)] = [
            ("section1/index.md", "---\ntitle: Section 1\npublish: true\n---\n# Most Recent Class\n"),
            ("section1/All Classes/Unit 1, Day 1.md", "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n"),
        ]
        for (path, text) in pages {
            let url: URL = courseURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }

    /// A publish set for section 1 of `code`, in `workingFolder`, at a fixed
    /// moment far ahead: its plist written as fixed text, with its wrapper
    /// script.
    static func scheduleSectionOne(of code: String, in workingFolder: URL) throws {
        let label: String = ScheduledDeploy.agentLabel(courseCode: code, sectionNumber: 1, workingFolder: workingFolder)
        let folderPath: String = workingFolder.path
        let plist: String = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\">\n<dict>\n"
            + "\t<key>EnvironmentVariables</key>\n\t<dict>\n"
            + "\t\t<key>\(ScheduledDeploy.scheduledForKey)</key>\n\t\t<string>2099-09-08T11:00:00Z</string>\n\t</dict>\n"
            + "\t<key>Label</key>\n\t<string>\(label)</string>\n"
            + "\t<key>ProgramArguments</key>\n\t<array>\n"
            + "\t\t<string>/Applications/Plantoir.app/Contents/MacOS/Plantoir</string>\n"
            + "\t\t<string>\(ScheduledDeploy.runFlag)</string>\n"
            + "\t\t<string>\(ScheduledDeploy.scriptURL(label: label).path)</string>\n"
            + "\t\t<string>\(ScheduledDeploy.sectionFlag)</string>\n"
            + "\t\t<string>\(folderPath)</string>\n"
            + "\t\t<string>\(code)</string>\n"
            + "\t\t<string>1</string>\n"
            + "\t</array>\n"
            + "\t<key>WorkingDirectory</key>\n\t<string>\(folderPath)</string>\n"
            + "</dict>\n</plist>\n"
        try Data(plist.utf8).write(to: ScheduledDeploy.plistURL(label: label))
        try Data("#!/bin/bash\necho deploy\n".utf8).write(to: ScheduledDeploy.scriptURL(label: label))
    }
}

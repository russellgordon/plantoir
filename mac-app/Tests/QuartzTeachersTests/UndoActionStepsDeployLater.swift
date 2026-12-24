import XCTest
@testable import QuartzTeachers

/// u7-9 of #899: setting and cancelling a deploy for later, recorded from
/// the real code (`ScheduledDeploy.scheduleDeploy`, the call the Schedule
/// Deploy sheet makes, and `ScheduledDeploy.cancelScheduledDeploy`, the
/// sidebar's) into `undo-action-steps.json`, after Rename Course.
///
/// Three steps, each ONE `external` op on `scheduledDeploy:<label>` and no
/// file: `scheduleDeploy` (made by the sheet) from not set to the new job;
/// `scheduleDeployReplacing` (the same action, setting the section again)
/// from the earlier job to the new one; `cancelScheduledDeploy` (made by
/// the menu) from the job to not set.
///
/// launchd is a fake (`FakeLaunchControl`), and the jobs live in folders of
/// the recording's own. The working folder has a FIXED path, so the job's
/// label (named after the folder) and the folder the plist and script name
/// are the same text on every Mac; the moments are fixed far ahead and the
/// calendar's time zone is fixed while the jobs are made. What the real
/// plist and script carry that belongs to the Mac running the suite (the
/// test host's own program, the throwaway home folder) is put in fixed
/// words before the value is written into the contract
/// (`fixedForTheContract`), the way Rename Course's fixed text does.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `scheduleDeploy`, `scheduleDeployReplacing` and `cancelScheduledDeploy`.
    @MainActor
    func recordTheDeployLaterActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []

        let scheduledRoot: URL = URL(fileURLWithPath: "/private/tmp/plantoir-undo-action-steps-deploy-later", isDirectory: true)
        try? FileManager.default.removeItem(at: scheduledRoot)
        try FileManager.default.createDirectory(at: scheduledRoot, withIntermediateDirectories: true)
        TemporaryFolders.removeWhenThisTestEnds(scheduledRoot)
        let previousAgents: URL? = ScheduledDeploy.launchAgentsDirectoryOverride
        let previousScripts: URL? = ScheduledDeploy.scheduledScriptsDirectoryOverride
        let previousZone: TimeZone = NSTimeZone.default
        defer {
            ScheduledDeploy.launchAgentsDirectoryOverride = previousAgents
            ScheduledDeploy.scheduledScriptsDirectoryOverride = previousScripts
            NSTimeZone.default = previousZone
        }
        // Beside the working folder, never inside it: the step names no file
        // of the working folder.
        let agentsFolder: URL = scheduledRoot.appendingPathComponent("LaunchAgents", isDirectory: true)
        let scriptsFolder: URL = scheduledRoot.appendingPathComponent("scheduled", isDirectory: true)
        let workingFolder: URL = scheduledRoot.appendingPathComponent("working", isDirectory: true)
        try FileManager.default.createDirectory(at: agentsFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: scriptsFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: workingFolder, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agentsFolder
        ScheduledDeploy.scheduledScriptsDirectoryOverride = scriptsFolder
        NSTimeZone.default = try XCTUnwrap(TimeZone(identifier: "America/Toronto"))
        try "#!/usr/bin/env bash\nexit 0\n".write(
            to: workingFolder.appendingPathComponent(DeployCommand.scriptName), atomically: true, encoding: .utf8
        )
        let course: Course = try UndoActionStepsTests.courseToDeployLater(in: workingFolder)
        let first: Date = try XCTUnwrap(ISO8601DateFormatter().date(from: "2099-09-08T10:30:00Z"))
        let second: Date = try XCTUnwrap(ISO8601DateFormatter().date(from: "2099-09-10T10:30:00Z"))

        recorded.append(try await record("scheduleDeploy", root: workingFolder) {
            XCTAssertNil(ScheduledDeploy.scheduleDeploy(
                course: course, sectionNumber: 1, when: first, workspaceURL: workingFolder,
                cloudflareAccountID: "", maker: UndoStepMaker.sheet(ScheduledDeploy.setActionKey),
                runner: FakeLaunchControl()
            ))
        })
        recorded.append(try await record("scheduleDeployReplacing", root: workingFolder) {
            XCTAssertNil(ScheduledDeploy.scheduleDeploy(
                course: course, sectionNumber: 1, when: second, workspaceURL: workingFolder,
                cloudflareAccountID: "", maker: UndoStepMaker.sheet(ScheduledDeploy.changeActionKey),
                runner: FakeLaunchControl()
            ))
        })
        recorded.append(try await record("cancelScheduledDeploy", root: workingFolder) {
            XCTAssertNil(ScheduledDeploy.cancelScheduledDeploy(
                courseCode: "ICS3U", sectionNumber: 1, inWorkingFolder: workingFolder,
                maker: UndoStepMaker(madeBy: "menu", action: ScheduledDeploy.cancelActionKey),
                runner: FakeLaunchControl()
            ))
        })

        var fixed: [Recorded] = []
        for step in recorded {
            var copy: Recorded = step
            var externals: [(target: String, before: UndoJSON?, after: UndoJSON?)] = []
            for external in step.externals {
                externals.append((
                    target: external.target,
                    before: UndoActionStepsTests.fixedForTheContract(external.before),
                    after: UndoActionStepsTests.fixedForTheContract(external.after)
                ))
            }
            copy.externals = externals
            fixed.append(copy)
        }
        return fixed
    }

    /// ICS3U with one section, deploying to Netlify, in `root`.
    static func courseToDeployLater(in root: URL) throws -> Course {
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let values: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "deploy_target": "netlify",
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: data)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    /// A job's value (`{"plist": <base64>, "script": <base64>}`) with what
    /// belongs to the Mac running the suite put in fixed words: the test
    /// host's own program as the installed app's, and the suite's
    /// throwaway home folder as one teacher's home. Anything else is left
    /// as the real code wrote it.
    static func fixedForTheContract(_ value: UndoJSON?) -> UndoJSON? {
        guard case .object(let members) = value else {
            return value
        }
        var replacements: [(String, String)] = []
        if let program = Bundle.main.executableURL?.path {
            replacements.append((program, "/Applications/Plantoir.app/Contents/MacOS/Plantoir"))
        }
        replacements.append((ScheduledDeploy.homeForScheduledNotes.path, "/Users/teacher"))
        replacements.append((RealHome.forFiles.path, "/Users/teacher"))
        var fixed: [String: UndoJSON] = [:]
        for (key, member) in members {
            guard case .string(let encoded) = member, let data = Data(base64Encoded: encoded),
                  var text = String(data: data, encoding: .utf8) else {
                fixed[key] = member
                continue
            }
            for (real, fixedWords) in replacements where real != "/" && !real.isEmpty {
                text = text.replacingOccurrences(of: real, with: fixedWords)
            }
            fixed[key] = .string(Data(text.utf8).base64EncodedString())
        }
        return .object(fixed)
    }
}

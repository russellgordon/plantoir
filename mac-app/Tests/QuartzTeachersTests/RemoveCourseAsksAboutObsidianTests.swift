import XCTest
@testable import QuartzTeachers

/// #1092 (Round 37 number 10 of 2026-12-12-RULINGS-pm, "Ask both times"):
/// Remove Course, and Redo Remove Course, ask before a course open in
/// Obsidian is taken away; on yes Obsidian is quit first, and nothing is
/// written, the archive included, until it has gone. The suite never quits
/// or opens the real Obsidian: `WorkspaceModel.ObsidianCalls` stands in.
@MainActor
final class RemoveCourseAsksAboutObsidianTests: XCTestCase {

    // MARK: - Stored properties

    var workingFolderURL: URL = URL(fileURLWithPath: "/")

    var coursesDirectoryURL: URL = URL(fileURLWithPath: "/")

    var calls: [String] = []

    var launchControl: FakeLaunchControl = FakeLaunchControl()

    // MARK: - Functions

    func prepare() throws {
        let root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("remove-obsidian-\(UUID().uuidString)")
        let agentsDirectory: URL = root.appendingPathComponent("LaunchAgents")
        workingFolderURL = root.appendingPathComponent("workspace")
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses")
        try FileManager.default.createDirectory(at: agentsDirectory, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agentsDirectory
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        launchControl = FakeLaunchControl()
        calls = []
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        addTeardownBlock {
            MainActor.assumeIsolated {
                ScheduledDeploy.launchAgentsDirectoryOverride = nil
                ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
                ActivityTrail.store = previousStore
            }
            try? FileManager.default.removeItem(at: root)
        }
    }

    func makeCourse(code: String = "ICS3U") throws -> Course {
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent(code)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        try Data("# lesson\n".utf8).write(to: courseURL.appendingPathComponent("section1/index.md"))
        let values: [String: Any] = [
            "course_code": code,
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values)
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: data)
        return Course(code: code, directoryURL: courseURL, configuration: configuration)
    }

    /// Every path under the working folder, to show nothing was written.
    func everythingInTheWorkingFolder() -> [String] {
        var paths: [String] = []
        let enumerator = FileManager.default.enumerator(atPath: workingFolderURL.path)
        while let path = enumerator?.nextObject() as? String {
            paths.append(path)
        }
        return paths.sorted()
    }

    func fakes(stillRunning: Bool, onQuit: @escaping () -> Void = {}) -> WorkspaceModel.ObsidianCalls {
        return WorkspaceModel.ObsidianCalls(
            quit: {
                onQuit()
                self.calls.append("quit")
            },
            repoint: { (oldFolder: String, newFolder: String) in
                self.calls.append("repoint \(oldFolder) -> \(newFolder)")
            },
            reopen: { (vaultPaths: [String]) in
                self.calls.append("reopen \(vaultPaths.joined(separator: " | "))")
            },
            isStillRunning: { () -> Bool in
                return stillRunning
            }
        )
    }

    // MARK: - 1. Remove Course

    func testOnlyACourseOpenInObsidianIsAskedAbout() throws {
        try prepare()
        let course: Course = try makeCourse()
        let other: String = coursesDirectoryURL.appendingPathComponent("MPM2D").path
        XCTAssertTrue(ScheduledDeployCleanup.courseIsOpenInObsidian(course, openVaultPaths: [course.directoryURL.path]))
        XCTAssertTrue(ScheduledDeployCleanup.courseIsOpenInObsidian(
            course, openVaultPaths: [course.directoryURL.appendingPathComponent("section1").path]
        ))
        XCTAssertFalse(ScheduledDeployCleanup.courseIsOpenInObsidian(course, openVaultPaths: [other]))
        XCTAssertFalse(ScheduledDeployCleanup.courseIsOpenInObsidian(course, openVaultPaths: []))
    }

    /// MUST FAIL with `stopIfStillRunning: true` dropped from
    /// `removeCourseClosingObsidian`.
    func testObsidianStillOpenRemovesNothingWritesNothingAndSaysSo() async throws {
        try prepare()
        let course: Course = try makeCourse()
        let before: [String] = everythingInTheWorkingFolder()
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourseClosingObsidian(
            course, coursesDirectoryURL: coursesDirectoryURL,
            openVaultPaths: [course.directoryURL.path],
            calls: fakes(stillRunning: true), runner: launchControl
        )
        XCTAssertFalse(result.didRemove)
        XCTAssertEqual(result.problem, ScheduledDeployCleanup.removeCourseObsidianDidNotClose)
        XCTAssertEqual(everythingInTheWorkingFolder(), before)
        XCTAssertEqual(calls, ["quit"])
    }

    /// The quit comes before anything is written: at the quit the working
    /// folder is as it was. Then the course goes, and only the other vault
    /// opens again.
    func testObsidianClosedRemovesTheCourseAfterTheQuitAndReopensTheOthers() async throws {
        try prepare()
        let course: Course = try makeCourse()
        let other: String = coursesDirectoryURL.appendingPathComponent("MPM2D").path
        let before: [String] = everythingInTheWorkingFolder()
        var atTheQuit: [String] = []
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourseClosingObsidian(
            course, coursesDirectoryURL: coursesDirectoryURL,
            openVaultPaths: [other, course.directoryURL.path],
            calls: fakes(stillRunning: false, onQuit: { atTheQuit = self.everythingInTheWorkingFolder() }),
            runner: launchControl
        )
        XCTAssertTrue(result.didRemove)
        XCTAssertNil(result.problem)
        XCTAssertEqual(atTheQuit, before)
        XCTAssertFalse(FileManager.default.fileExists(atPath: course.directoryURL.path))
        XCTAssertEqual(calls, ["quit", "reopen \(other)"])
    }

    // MARK: - 2. Redo Remove Course

    func removeCourseStep(action: String = "removeCourse") -> UndoStep {
        var tree: UndoOp = UndoOp(kind: "removeTree", path: "courses/ICS3U")
        tree.listingSha = "listing"
        return UndoStep(
            seq: 1,
            madeAt: "2026-12-17T10:00:00Z",
            action: UndoAction(key: action, arguments: [:]),
            madeBy: "menu",
            workingFolder: UndoWorkingFolder(id: "folder", pathAtTheTime: "/Users/teacher/Teaching"),
            course: "ICS3U",
            section: nil,
            actionClass: "course",
            holds: "course",
            ops: [tree]
        )
    }

    /// The sidebar's choice (review L5): a whole course open in Obsidian is
    /// asked the Obsidian question in place of the plain one; a course not
    /// open there, and a section's removal, keep the plain question. MUST
    /// FAIL if a course not open there is asked about Obsidian.
    func testTheSidebarAsksAboutObsidianOnlyForACourseOpenThere() throws {
        try prepare()
        let course: Course = try makeCourse()
        let plain: RemovalRequest = RemovalRequest(
            courseCode: course.code, sectionNumber: nil, title: "Remove ICS3U?", message: "The plain question."
        )
        let notOpen: RemovalRequest = RemovalRequest.askingAboutObsidianIfOpenThere(
            plain, course: course, openVaultPaths: ["/elsewhere/vault"]
        )
        XCTAssertEqual(notOpen.title, "Remove ICS3U?")
        XCTAssertNil(notOpen.openVaultPaths)
        XCTAssertEqual(notOpen.removeButton, "Remove")

        let open: RemovalRequest = RemovalRequest.askingAboutObsidianIfOpenThere(
            plain, course: course, openVaultPaths: [course.directoryURL.path]
        )
        XCTAssertEqual(open.title, CourseRenamer.obsidianHoldTitle(course: course.displayCode))
        XCTAssertEqual(open.message, ScheduledDeployCleanup.removeCourseObsidianQuestion)
        XCTAssertEqual(open.removeButton, ScheduledDeployCleanup.removeCourseObsidianButton)
        XCTAssertEqual(open.openVaultPaths, [course.directoryURL.path])

        let section: RemovalRequest = RemovalRequest(
            courseCode: course.code, sectionNumber: 2, title: "Remove Section 2 of ICS3U?", message: "The plain question."
        )
        let sectionAsked: RemovalRequest = RemovalRequest.askingAboutObsidianIfOpenThere(
            section, course: course, openVaultPaths: [course.directoryURL.path]
        )
        XCTAssertEqual(sectionAsked.title, "Remove Section 2 of ICS3U?")
        XCTAssertNil(sectionAsked.openVaultPaths)
    }
    /// MUST FAIL with the `removeTree` clause gone from `UndoObsidianHold.answer`.
    func testRedoRemoveCourseWithTheCourseOpenAsks() {
        let root: URL = URL(fileURLWithPath: "/Users/teacher/Teaching", isDirectory: true)
        let place: String = root.appendingPathComponent("courses/ICS3U").path
        let expected: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: .redoRemoveCourse, from: place, after: .takenOut, openVaultPaths: [place]
        )
        XCTAssertEqual(
            UndoObsidianHold.answer(for: removeCourseStep(), direction: .redo, root: root, openVaultPaths: [place]),
            .closeObsidianFirst(expected)
        )
    }

    func testUndoRemoveCourseAndAnotherStepsRemovalAskNothing() {
        let root: URL = URL(fileURLWithPath: "/Users/teacher/Teaching", isDirectory: true)
        let place: String = root.appendingPathComponent("courses/ICS3U").path
        XCTAssertEqual(
            UndoObsidianHold.answer(for: removeCourseStep(), direction: .undo, root: root, openVaultPaths: [place]),
            .noQuestion
        )
        XCTAssertEqual(
            UndoObsidianHold.answer(for: removeCourseStep(action: "restoreFromArchive"), direction: .redo, root: root, openVaultPaths: [place]),
            .noQuestion
        )
        XCTAssertEqual(
            UndoObsidianHold.answer(for: removeCourseStep(), direction: .redo, root: root, openVaultPaths: []),
            .noQuestion
        )
    }

    /// Round 38 number 2: with a scheduled deploy, the Obsidian question
    /// also says it is turned off, the plain question's own sentence, in a
    /// paragraph above "Proceed, closing Obsidian for you?". Without one it
    /// is as before. MUST FAIL with the sentence left out.
    func testTheObsidianQuestionSaysTheScheduledDeploysAreTurnedOff() throws {
        try prepare()
        let course: Course = try makeCourse()
        let warning: String = ScheduledDeployCleanup.warningForRemovingACourse(courseCode: course.code, sections: [1, 2])
        let plain: RemovalRequest = RemovalRequest(
            courseCode: course.code, sectionNumber: nil, title: "Remove ICS3U?", message: "The plain question.\n\n" + warning
        )
        let open: RemovalRequest = RemovalRequest.askingAboutObsidianIfOpenThere(
            plain, course: course, openVaultPaths: [course.directoryURL.path], scheduledDeployWarning: warning
        )
        XCTAssertEqual(
            open.message,
            "Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\n"
            + "To ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed.\n\n"
            + warning + "\n\n"
            + "Proceed, closing Obsidian for you?"
        )
        let noDeploy: RemovalRequest = RemovalRequest.askingAboutObsidianIfOpenThere(
            plain, course: course, openVaultPaths: [course.directoryURL.path], scheduledDeployWarning: nil
        )
        XCTAssertEqual(noDeploy.message, ScheduledDeployCleanup.removeCourseObsidianQuestion)
    }

    /// A deploy set for later for a section of this course in this working
    /// folder, as `ScheduledDeploy.propertyList` writes one.
    func plantAScheduledDeploy(courseCode: String = "ICS3U", sectionNumber: Int) throws {
        let label: String = ScheduledDeploy.agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workingFolderURL
        )
        var plist: [String: Any] = [:]
        plist["Label"] = label
        plist["WorkingDirectory"] = workingFolderURL.path
        plist["ProgramArguments"] = [
            "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
            ScheduledDeploy.runFlag,
            "/tmp/\(label).sh",
            ScheduledDeploy.sectionFlag,
            workingFolderURL.path,
            courseCode,
            String(sectionNumber),
        ]
        plist["EnvironmentVariables"] = [
            ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: Date().addingTimeInterval(3600))
        ]
        let data: Data = try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
        let agentsDirectory: URL = try XCTUnwrap(ScheduledDeploy.launchAgentsDirectoryOverride)
        try data.write(to: agentsDirectory.appendingPathComponent("\(label).plist"))
    }

    /// The deploy a planted section had is gone: its moment passed while
    /// Remove Course was undone, so the Undo did not set it again.
    func takeAwayTheScheduledDeploy(courseCode: String = "ICS3U", sectionNumber: Int) throws {
        let label: String = ScheduledDeploy.agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workingFolderURL
        )
        let agentsDirectory: URL = try XCTUnwrap(ScheduledDeploy.launchAgentsDirectoryOverride)
        try FileManager.default.removeItem(at: agentsDirectory.appendingPathComponent("\(label).plist"))
    }

    /// The contract's Redo question with its paragraph filled as Remove
    /// Course's is: the plain question's own sentence for these sections.
    func redoQuestionInTheContractsWords(sections: [Int]) throws -> String {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let cancellation: [String: Any] = try XCTUnwrap(rules["scheduledDeployCancellation"] as? [String: Any])
        let cancellationWording: [String: Any] = try XCTUnwrap(cancellation["wording"] as? [String: Any])
        var sentenceKey: String = "confirmationCourseRemovedSeveralSections"
        if sections.count == 1 {
            sentenceKey = "confirmationCourseRemovedOneSection"
        }
        let sentence: String = try XCTUnwrap(cancellationWording[sentenceKey] as? String)
            .replacingOccurrences(of: "{sections}", with: CourseRenamer.listed(sections))
            .replacingOccurrences(of: "{course}", with: "ICS3U")
        let question: String = try XCTUnwrap(wording["redoRemoveCourseObsidianQuestionWithScheduledDeploys"] as? String)
        return question.replacingOccurrences(of: "{scheduledDeploys}", with: sentence)
    }

    /// The hold's request for Redo Remove Course of this test's course.
    func redoRemoveCourseRequest() -> UndoObsidianHold.Request {
        let place: String = coursesDirectoryURL.appendingPathComponent("ICS3U").path
        return UndoObsidianHold.Request(question: .redoRemoveCourse, from: place, after: .takenOut, openVaultPaths: [place])
    }

    /// Round 39 number 3: with a deploy set for later, Redo Remove Course's
    /// question says it, filled as Remove Course's own question is, for one
    /// section and for several. MUST FAIL with the paragraph left out, or
    /// the several-sections sentence used for one.
    func testRedoRemoveCourseWithAScheduledDeploySaysItInTheQuestion() throws {
        try prepare()
        _ = try makeCourse()
        try plantAScheduledDeploy(sectionNumber: 1)
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            try redoQuestionInTheContractsWords(sections: [1])
        )
        try plantAScheduledDeploy(sectionNumber: 2)
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            try redoQuestionInTheContractsWords(sections: [1, 2])
        )
    }

    /// Without a deploy set for later, the plain Redo question, byte for
    /// byte. MUST FAIL with the paragraph added when none is set.
    func testRedoRemoveCourseWithNoScheduledDeployAsksThePlainQuestion() throws {
        try prepare()
        _ = try makeCourse()
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            try XCTUnwrap(wording["redoRemoveCourseObsidianQuestion"] as? String)
        )
        // Another course's deploy is not this course's.
        try plantAScheduledDeploy(courseCode: "MPM2D", sectionNumber: 1)
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            try XCTUnwrap(wording["redoRemoveCourseObsidianQuestion"] as? String)
        )
    }

    /// The deploys are read at the Redo: one whose moment passed while
    /// Remove Course was undone was not set again, so it is not named.
    /// MUST FAIL with the sections Remove Course turned off named instead.
    func testRedoRemoveCourseReadsTheDeploysAtTheRedo() throws {
        try prepare()
        _ = try makeCourse()
        try plantAScheduledDeploy(sectionNumber: 1)
        try plantAScheduledDeploy(sectionNumber: 2)
        try takeAwayTheScheduledDeploy(sectionNumber: 1)
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            try redoQuestionInTheContractsWords(sections: [2])
        )
        try takeAwayTheScheduledDeploy(sectionNumber: 2)
        XCTAssertEqual(
            EditUndoCommandsModel.obsidianQuestionNow(for: redoRemoveCourseRequest()),
            CourseRenamer.obsidianQuestion(for: .redoRemoveCourse, openVaultCount: 1)
        )
    }

    // MARK: - 3. The words are the contract's

    func testTheWordsAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(ScheduledDeployCleanup.removeCourseObsidianQuestion, wording["removeCourseObsidianQuestion"] as? String)
        XCTAssertEqual(
            ScheduledDeployCleanup.removeCourseObsidianQuestion(scheduledDeployWarning: "{scheduledDeploys}"),
            wording["removeCourseObsidianQuestionWithScheduledDeploys"] as? String
        )
        XCTAssertEqual(ScheduledDeployCleanup.removeCourseObsidianButton, wording["removeCourseObsidianHoldButton"] as? String)
        XCTAssertEqual(ScheduledDeployCleanup.removeCourseObsidianDidNotClose, wording["removeCourseObsidianDidNotClose"] as? String)
        XCTAssertEqual(EditUndoWording.obsidianDidNotCloseTitle, wording["renameCourseObsidianDidNotCloseTitle"] as? String)
        for vaultCount in [1, 3] {
            XCTAssertEqual(
                CourseRenamer.obsidianQuestion(for: .redoRemoveCourse, openVaultCount: vaultCount),
                wording["redoRemoveCourseObsidianQuestion"] as? String
            )
        }
        XCTAssertEqual(
            EditUndoWording.obsidianDidNotClose(.forward, action: EditUndoWording.actionName(of: .redoRemoveCourse)),
            wording["redoRemoveCourseObsidianDidNotClose"] as? String
        )
    }
}

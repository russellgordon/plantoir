import XCTest
@testable import QuartzTeachers

/// Keep-five passes over a backup something still needs, and deletes it the
/// next time, once it is free (#1145; `backups.pruneHolds`). The first tests
/// go through the real work: real copies, a real conversation's hold, a real
/// restore. The last replays the contract's cases.
@MainActor
final class KeepFiveHoldsTests: BackupSpaceTestCase {

    // MARK: - Setting up

    override func tearDown() async throws {
        WorkspaceModel.whileAWholeCourseRestoreIsUnderWayForTests = nil
        try await super.tearDown()
    }

    // MARK: - The real work

    /// Five newer copies are saved while an assistant window holds an older
    /// one. It stays until the window is closed, and the next copy's pruning
    /// deletes it.
    func testTheCopyOfAnOpenConversationStaysWhileFiveNewerAreSaved() async throws {
        let course: Course = try makeCourse()
        let conversations: URL = try makeAssistants(day: 1, megabytes: 1)
        AssistActivity.begin(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
        AssistActivity.holdBackups(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1) {
            return [conversations]
        }

        for _ in 1...5 {
            try await saveAnAssistantsCopy(of: course)
        }
        XCTAssertTrue(isThere(conversations), "the open conversation's copy was deleted")

        AssistActivity.end(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
        try await saveAnAssistantsCopy(of: course)
        XCTAssertFalse(isThere(conversations), "kept after the window closed")
        XCTAssertEqual(try backupNames().count, 5, "the five newest are left")
    }

    /// The assistant's Restore Section reads the copy after its window has
    /// closed, while five newer ones are saved.
    func testACopyBeingRestoredFromStaysWhileFiveNewerAreSaved() async throws {
        let course: Course = try makeCourse()
        let copy: URL = try makeAssistants(day: 1, megabytes: 1)
        AssistActivity.begin(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
        let session: AssistSession = AssistSession(courseCode: "ICS3U", sectionNumber: 1, workingFolder: rootURL)
        var wasThere: Bool?
        session.putTheSectionBack = { _, _ in
            session.finish()
            for _ in 1...5 {
                try await self.saveAnAssistantsCopy(of: course)
            }
            wasThere = self.isThere(copy)
            throw CocoaError(.fileReadUnknown)
        }

        await session.restoreSection(from: copy)?.value

        XCTAssertEqual(wasThere, true, "deleted while it was being read")
    }

    /// A whole-course restore, held at its seam once it is under way.
    func testACourseBeingPutBackKeepsItsBackups() async throws {
        _ = try makeCourse()
        let restoring: URL = try makeAssistants(day: 1, megabytes: 1)
        for day in 2...6 {
            _ = try makeAssistants(day: day, megabytes: 1)
        }
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: restoring, courseCode: "ICS3U"))
        let model: WorkspaceModel = openAWindow()
        var wasThere: Bool?
        WorkspaceModel.whileAWholeCourseRestoreIsUnderWayForTests = { _ in
            CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: self.courses)
            wasThere = self.isThere(restoring)
        }

        await model.restoreBackup(item)

        XCTAssertEqual(wasThere, true, "deleted while the course was being put back")
    }

    /// The copy just saved is never the one deleted, though the five others
    /// carry later stamps.
    func testTheCopyJustSavedIsNotDeleted() async throws {
        let course: Course = try makeCourse()
        for minutes in 1...5 {
            let stamp: String = ArchiveStamp.text(for: Date().addingTimeInterval(Double(minutes) * 60))
            _ = try makeBackup("ICS3U_backup_\(stamp)_assistant-section1.zip", course: "ICS3U", megabytes: 1)
        }
        let saved: URL = try await saveAnAssistantsCopy(of: course)
        XCTAssertTrue(isThere(saved))
    }

    /// An Undo list that cannot be read holds everything.
    func testAnUndoListThatCannotBeReadDeletesNothing() throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 1)
        for day in 2...6 {
            _ = try makeAssistants(day: day, megabytes: 1)
        }
        let identifier: URL = FolderIdentityFile.fileURL(forWorkingFolder: rootURL)
        try FileManager.default.createDirectory(at: identifier.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("no identifier\n".utf8).write(to: identifier)

        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)

        XCTAssertTrue(isThere(oldest))
        XCTAssertEqual(try timesRecorded(), 1)
    }

    /// Ruling 209.24N: with nothing past the five nothing is written, and
    /// once it could be told in between it is written again.
    func testKeepingEveryOlderBackupIsRecordedOnlyWhenOneWouldHaveGone() async throws {
        for day in 1...5 {
            _ = try makeAssistants(day: day, megabytes: 0)
        }
        let letGo: () async throws -> Void = try othersRecord(saying: "")
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
        XCTAssertEqual(try timesRecorded(), 0)

        _ = try makeAssistants(day: 6, megabytes: 0)
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
        XCTAssertEqual(try timesRecorded(), 1, "a saved copy prunes twice")

        try await letGo()
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
        XCTAssertEqual(try backupNames().count, 5)
        _ = try makeAssistants(day: 7, megabytes: 0)
        let letGoAgain: () async throws -> Void = try othersRecord(saying: "")
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
        XCTAssertEqual(try timesRecorded(), 2)
        try await letGoAgain()
    }

    // MARK: - Copies an outside assistant made

    /// Its process deletes nothing, so the app does when it opens the folder:
    /// every course back to five, a held one passed over, the teacher's own
    /// and an archive untouched, and the window's list with it.
    func testOpeningTheFolderBringsAnOutsideAssistantsCopiesBackToFive() async throws {
        let course: Course = try makeCourse()
        let teachers: URL = try makeBackup("ICS3U_backup_2026-08-01_120000.zip", course: "ICS3U", megabytes: 0)
        let archive: URL = try makeBackup("ICS3U_2026-08-01_120000.zip", course: "ICS3U", megabytes: 0)
        AssistMCPServer.isServing = true
        for _ in 1...8 {
            try await saveAnAssistantsCopy(of: course)
        }
        AssistMCPServer.isServing = false
        XCTAssertEqual(try backupNames().count, 10, "its own process deletes nothing")
        var others: [URL] = []
        for day in 1...7 {
            others.append(try makeAssistants(day: day, course: "MPM2D", megabytes: 0))
        }
        BackupsInUse.begin(others[1])
        defer {
            BackupsInUse.end(others[1])
        }

        let model: WorkspaceModel = openAWindow()
        _ = await CourseArchiver.lastPrunedEveryCourse?.value

        XCTAssertEqual(try backupNames().count, 7, "five of the assistant's, the teacher's own and the archive")
        XCTAssertTrue(isThere(teachers))
        XCTAssertTrue(isThere(archive))
        XCTAssertFalse(isThere(others[0]))
        XCTAssertTrue(isThere(others[1]), "deleted while it was being read")
        XCTAssertEqual(model.backupItems.count, 12, "the window lists what is there now")
    }

    /// In a space pass too, for every course, before the alert was answered.
    func testASpacePassBringsEveryCourseBackToFive() async throws {
        for day in 1...7 {
            _ = try makeAssistants(day: day, megabytes: 0)
        }
        let saved: URL = try makeAssistants(day: 8, course: "MPM2D", megabytes: 0)

        _ = await startPass(after: saved, settings: makeSettings(told: false)).value

        XCTAssertEqual(try backupNames().count, 5)
        XCTAssertTrue(isThere(saved))
    }

    /// Opening the folder in the process an outside assistant talks to, or
    /// with holds that cannot be read, deletes nothing.
    func testOpeningTheFolderDeletesNothingWhenItCannotKnow() async throws {
        for day in 1...7 {
            _ = try makeAssistants(day: day, megabytes: 0)
        }
        AssistMCPServer.isServing = true
        _ = openAWindow()
        _ = await CourseArchiver.lastPrunedEveryCourse?.value
        XCTAssertEqual(try backupNames().count, 7)
        AssistMCPServer.isServing = false

        let letGo: () async throws -> Void = try othersRecord(saying: "")
        _ = openAWindow()
        _ = await CourseArchiver.lastPrunedEveryCourse?.value
        XCTAssertEqual(try backupNames().count, 7)
        try await letGo()
    }

    /// Twenty courses of 28 copies each come back to five. The times are
    /// printed, not judged: how long one takes differs from Mac to Mac.
    func testAFullFolderComesBackToFiveInEveryCourse() async throws {
        for courseNumber in 10...29 {
            for day in 1...28 {
                _ = try makeAssistants(day: day, course: "FUL\(courseNumber)", megabytes: 0)
            }
        }
        let clock: ContinuousClock = ContinuousClock()
        var deleted: Int = 0
        let withMuchToDo: Duration = await clock.measure {
            deleted = await CourseArchiver.pruneEveryCourse(coursesDirectoryURL: courses)
        }
        let withNothingToDo: Duration = await clock.measure {
            _ = await CourseArchiver.pruneEveryCourse(coursesDirectoryURL: courses)
        }
        print("KEEP-FIVE TIMES 460 to delete: \(withMuchToDo); nothing to delete: \(withNothingToDo)")
        XCTAssertEqual(deleted, 20 * 23)
        XCTAssertEqual(WorkspaceModel.findBackupItems(in: courses).count, 20 * 5)
    }

    // MARK: - The contract

    func testThePruneHoldsAreWhatTheContractSays() async throws {
        let holds: [String: Any] = try XCTUnwrap(try backupsContract()["pruneHolds"] as? [String: Any])
        let kinds: [String: Any] = try XCTUnwrap(holds["heldByValues"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(holds["cases"] as? [[String: Any]])
        var kindsSeen: Set<String> = []
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let existing: [String] = try XCTUnwrap(each["existing"] as? [String])
            let heldBy: String = try XCTUnwrap(each["heldBy"] as? String)
            let expectDeleted: [String] = try XCTUnwrap(each["expectDeleted"] as? [String])
            kindsSeen.insert(heldBy)
            // An Undo list of its own: a step stays on the list.
            UndoJournalLocation.folderOverride = rootURL.appendingPathComponent("undo-list-\(UUID().uuidString)")
            for fileName in existing {
                _ = try makeBackup(fileName, course: "ICS3U", megabytes: 0)
            }
            let folder: URL = courses.appendingPathComponent("_backups/ICS3U", isDirectory: true)
            var heldBackup: URL?
            if let fileName = each["heldBackup"] as? String {
                heldBackup = folder.appendingPathComponent(fileName)
            }

            let letGo: () async throws -> Void = try hold(
                heldBackup, by: heldBy, sessionBegan: each["sessionBegan"] as? String, caseName: name
            )
            let recordedBefore: Int = try timesRecorded()
            CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
            XCTAssertEqual(try backupNames(), names(existing, without: expectDeleted), name)
            let isRecorded: Bool = each["expectRecorded"] as? String == "older backups kept"
            XCTAssertEqual(try timesRecorded() - recordedBefore, isRecorded ? 1 : 0, "\(name): on the trail")

            try await letGo()
            if let onceFree = each["expectDeletedOnceFree"] as? [String] {
                CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: courses)
                XCTAssertEqual(
                    try backupNames(), names(existing, without: expectDeleted + onceFree), "\(name): once free"
                )
            }
            _ = await SharedMediaSweeping.lastStarted?.value
            try FileManager.default.removeItem(at: folder)
        }
        XCTAssertEqual(kindsSeen, Set(kinds.keys), "every kind of hold has a case")
    }

    // MARK: - Helpers

    /// Puts one of the contract's holds in force; the answer lets it go.
    private func hold(
        _ backup: URL?, by kind: String, sessionBegan: String?, caseName: String
    ) throws -> () async throws -> Void {
        switch kind {
        case "conversation":
            let held: URL = try XCTUnwrap(backup)
            AssistActivity.begin(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
            AssistActivity.holdBackups(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1) {
                return [held]
            }
            return {
                AssistActivity.end(folderPath: self.rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
            }
        case "outsideSession":
            return try othersRecord(saying: try XCTUnwrap(backup).path)
        case "cannotTell":
            return try othersRecord(saying: "")
        case "courseBeingPutBack":
            CourseActivity.beginRestore(folderPath: rootURL.path, courseCode: "ICS3U")
            return {
                CourseActivity.endRestore(folderPath: self.rootURL.path, courseCode: "ICS3U")
            }
        case "beingRead":
            let held: URL = try XCTUnwrap(backup)
            BackupsInUse.begin(held)
            return {
                BackupsInUse.end(held)
            }
        case "restoreQuestion":
            let model: WorkspaceModel = openAWindow()
            model.backupRestoreRequest = try XCTUnwrap(
                BackupItem.from(fileURL: try XCTUnwrap(backup), courseCode: "ICS3U")
            )
            return {
                model.backupRestoreRequest = nil
            }
        case "undoList":
            try recordAStep(naming: try XCTUnwrap(backup))
            return {}
        case "outsideAssistantsProcess":
            AssistMCPServer.isServing = true
            return {
                AssistMCPServer.isServing = false
            }
        case "anotherCopy":
            CourseActivity.beginCopy(folderPath: rootURL.path, courseCode: "ICS3U")
            return {
                CourseActivity.endCopy(folderPath: self.rootURL.path, courseCode: "ICS3U")
            }
        case "outsideBuild":
            return try othersLease(kind: "build", taken: "2026-09-04T00:00:00.0000000Z")
        case "sinceASessionBegan":
            return try othersLease(kind: "assist", taken: try XCTUnwrap(sessionBegan))
        case "waitingForItsPass":
            let pass: Task<BackupSpaceKeeper.Outcome, Never> = startPass(
                after: try XCTUnwrap(backup), settings: makeSettings()
            )
            return {
                _ = await pass.value
            }
        default:
            XCTFail("\(caseName): no such hold \(kind)")
            return {}
        }
    }

    private func othersRecord(saying text: String) throws -> () async throws -> Void {
        let name: String = "ICS3U.held-backup.\(try otherProgram())"
        try writeOthers(name, text)
        return {
            try FileManager.default.removeItem(at: self.activityFolder.appendingPathComponent(name))
        }
    }

    private func othersLease(kind: String, taken: String) throws -> () async throws -> Void {
        try writeOthersLease(kind: kind, taken: taken)
        let name: String = WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: kind, pid: try otherProgram())
        return {
            try FileManager.default.removeItem(at: self.activityFolder.appendingPathComponent(name))
        }
    }

    private func names(_ existing: [String], without deleted: [String]) -> [String] {
        var left: [String] = []
        for name in existing where !deleted.contains(name) {
            left.append(name)
        }
        return left.sorted()
    }

    /// How often the trail says the older backups were kept, in the
    /// contract's own words.
    private func timesRecorded() throws -> Int {
        let events: [[String: Any]] = try XCTUnwrap(
            try SharedRulesContractTests.section("activityTrail")["mustRecord"] as? [[String: Any]]
        )
        var line: String?
        for event in events where event["event"] as? String == ActivityTrail.Event.olderBackupsKept.rawValue {
            line = event["line"] as? String
        }
        let wanted: String = "· " + (try XCTUnwrap(line))
        var times: Int = 0
        for written in ActivityTrail.store.activityText(includingPrompts: true).components(separatedBy: "\n")
        where written.hasSuffix(wanted) {
            times += 1
        }
        return times
    }

    private func backupNames() throws -> [String] {
        let folder: URL = courses.appendingPathComponent("_backups/ICS3U", isDirectory: true)
        return try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted()
    }

    @discardableResult
    private func saveAnAssistantsCopy(of course: Course) async throws -> URL {
        return try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: courses, for: .assistant(sectionNumber: 1)
        )
    }

    /// A course of one section in the test's working folder.
    private func makeCourse() throws -> Course {
        let courseURL: URL = courses.appendingPathComponent("ICS3U", isDirectory: true)
        let sectionURL: URL = courseURL.appendingPathComponent("section1", isDirectory: true)
        try FileManager.default.createDirectory(at: sectionURL, withIntermediateDirectories: true)
        try Data("# lesson\n".utf8).write(to: sectionURL.appendingPathComponent("index.md"))
        let values: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Intro to Comp Sci", "section_numbers": [1], "num_sections": 1,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values)
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        return Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: CourseConfiguration(values: values, lastSavedData: data)
        )
    }
}

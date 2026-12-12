import XCTest
@testable import QuartzTeachers

/// Removing a course or section must ARCHIVE it, never destroy it.
final class CourseArchiverTests: XCTestCase {

    // MARK: - Functions

    /// Builds a courses/ directory holding one two-section course.
    @MainActor
    func makeCourse() throws -> (course: Course, coursesURL: URL) {
        let coursesURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("cq4t-archive-\(UUID().uuidString)")
            .appendingPathComponent("courses")
        removeWhenTestEnds(coursesURL.deletingLastPathComponent())
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section2"), withIntermediateDirectories: true)
        try Data("# lesson\n".utf8).write(to: courseURL.appendingPathComponent("section1/index.md"))
        try Data("# lesson two\n".utf8).write(to: courseURL.appendingPathComponent("section2/index.md"))

        let values: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Intro to Comp Sci",
            "section_numbers": [1, 2],
            "num_sections": 2,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values)
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))

        let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: data)
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
        return (course: course, coursesURL: coursesURL)
    }

    /// Small copies are counted with whole ones of the same maker: six small
    /// assistant copies and one whole keep the five newest of the seven,
    /// small and whole alike (785b-5a-1, THE MODEL line 1).
    @MainActor
    func testSmallAndWholeAssistantCopiesArePrunedTogether() throws {
        let coursesURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("cq4t-prune-\(UUID().uuidString)")
            .appendingPathComponent("courses")
        removeWhenTestEnds(coursesURL.deletingLastPathComponent())
        let folderURL: URL = coursesURL.appendingPathComponent("_backups").appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)

        // Newest first: days 1 to 7 ago; the whole one is the third newest.
        var namesNewestFirst: [String] = []
        let secondsPerDay: TimeInterval = 24 * 60 * 60
        for daysAgo in 1...7 {
            let moment: Date = Date().addingTimeInterval(-secondsPerDay * TimeInterval(daysAgo))
            let stamp: String = ArchiveStamp.text(for: moment)
            var name: String = "ICS3U_backup_\(stamp)_assistant-section1_shared-media.zip"
            if daysAgo == 3 {
                name = "ICS3U_backup_\(stamp)_assistant-section1.zip"
            }
            namesNewestFirst.append(name)
            try Data("planted".utf8).write(to: folderURL.appendingPathComponent(name))
        }

        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: coursesURL)

        for (position, name) in namesNewestFirst.enumerated() {
            let stillThere: Bool = FileManager.default.fileExists(
                atPath: folderURL.appendingPathComponent(name).path
            )
            XCTAssertEqual(stillThere, position < 5, "\(name): the five newest are kept, small or whole")
        }
    }

    @MainActor
    func testRemovingASectionArchivesItAndUpdatesTheCourse() async throws {
        let fixture = try makeCourse()
        let archiveURL: URL = try await CourseArchiver.archiveAndRemoveSection(
            2,
            from: fixture.course,
            coursesDirectoryURL: fixture.coursesURL
        )

        // Archived…
        XCTAssertTrue(FileManager.default.fileExists(atPath: archiveURL.path), "An archive should be written")
        XCTAssertTrue(archiveURL.path.contains("_backups/ICS3U"), "Archives live in _backups/<CODE>: \(archiveURL.path)")
        let archiveSize: Int = (try Data(contentsOf: archiveURL)).count
        XCTAssertGreaterThan(archiveSize, 0, "The archive should have contents")

        // …removed from the working folder…
        let sectionPath: String = fixture.course.sectionDirectoryURL(forSection: 2).path
        XCTAssertFalse(FileManager.default.fileExists(atPath: sectionPath), "The section folder should be gone")

        // …and no longer listed, on disk as well as in memory.
        XCTAssertEqual(fixture.course.sectionNumbers, [1])
        let savedData: Data = try Data(contentsOf: fixture.course.configFileURL)
        let saved: [String: Any] = (try JSONSerialization.jsonObject(with: savedData)) as? [String: Any] ?? [:]
        XCTAssertEqual(saved["num_sections"] as? Int, 1)

        // The other section is untouched.
        XCTAssertTrue(FileManager.default.fileExists(atPath: fixture.course.sectionDirectoryURL(forSection: 1).path))
    }

    @MainActor
    func testRemovingACourseArchivesTheWholeFolder() async throws {
        let fixture = try makeCourse()
        let archiveURL: URL = try await CourseArchiver.archiveAndRemoveCourse(
            fixture.course,
            coursesDirectoryURL: fixture.coursesURL
        )

        XCTAssertTrue(FileManager.default.fileExists(atPath: archiveURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: fixture.course.directoryURL.path), "The course folder should be gone")

        // The archive must survive INSIDE the courses folder, so the
        // teacher can find it (and the scripts ignore _backups).
        XCTAssertTrue(archiveURL.path.contains("_backups"))
    }

    // MARK: - Plantoir's own copies keep pictures once (785b-5b)

    /// A working folder whose course `ICS3U` holds a page and
    /// `Media/diagram.png`, and `extraMedia` if given.
    func makeCourseWithAPicture(extraMedia: String? = nil) throws -> (courseURL: URL, coursesURL: URL, picture: Data) {
        let coursesURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("cq4t-small-\(UUID().uuidString)")
            .appendingPathComponent("courses")
        removeWhenTestEnds(coursesURL.deletingLastPathComponent())
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: courseURL.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(Data("# lesson\n".utf8), to: courseURL.appendingPathComponent("section1/index.md"))
        let picture: Data = SharedMediaTestFiles.randomData(2_000)
        try SharedMediaTestFiles.write(picture, to: courseURL.appendingPathComponent("Media/diagram.png"))
        if let extraMedia {
            try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: courseURL.appendingPathComponent(extraMedia))
        }
        return (courseURL: courseURL, coursesURL: coursesURL, picture: picture)
    }

    /// The copy the door makes for `occasion`, through the real door.
    func copy(of courseURL: URL, in coursesURL: URL, for occasion: BackupOccasion) async throws -> URL {
        return try await CourseArchiver.backingUp(
            courseDirectoryPath: courseURL.path,
            code: "ICS3U",
            coursesDirectoryPath: coursesURL.path,
            for: occasion
        )
    }

    /// The names in `_backups/ICS3U/`, store and hidden files left out.
    func backupNames(in coursesURL: URL) -> [String] {
        let folderURL: URL = coursesURL.appendingPathComponent("_backups/ICS3U")
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folderURL.path)) ?? []
        var shown: [String] = []
        for name in names.sorted() {
            if !name.hasPrefix(".") {
                shown.append(name)
            }
        }
        return shown
    }

    /// The pressed Back Up is the same whole zip as before 785b: its name
    /// carries no ending, it holds the picture, and no store is made. A
    /// guard: green on the base.
    func testThePressedBackUpIsAWholeZip() async throws {
        let fixture = try makeCourseWithAPicture()
        let zipURL: URL = try await copy(of: fixture.courseURL, in: fixture.coursesURL, for: .teacherPressedBackUp)

        XCTAssertTrue(zipURL.lastPathComponent.hasPrefix("ICS3U_backup_"), zipURL.lastPathComponent)
        XCTAssertFalse(SharedMediaStore.isSmallBackupName(zipURL.lastPathComponent), zipURL.lastPathComponent)
        let entries: String = SharedMediaTestFiles.zipEntries(zipURL)
        XCTAssertTrue(entries.contains("ICS3U/Media/diagram.png"), "the whole zip carries its picture: \(entries)")
        let storePath: String = fixture.coursesURL.appendingPathComponent("_backups/.shared-media").path
        XCTAssertFalse(FileManager.default.fileExists(atPath: storePath), "the pressed Back Up never touches the store")
    }

    /// Every other occasion writes a small backup: named as its whole twin
    /// with the ending after the maker's piece, no Media in the zip, the
    /// picture's bytes once in the store, listed as its maker's.
    @MainActor
    func testEveryOtherOccasionWritesASmallBackup() async throws {
        let occasions: [BackupOccasion] = [
            .beforeAnAction,
            .assistant(sectionNumber: 1),
            .menu(sectionNumber: 2, inMenu: .classes),
        ]
        for occasion in occasions {
            let fixture = try makeCourseWithAPicture()
            let zipURL: URL = try await copy(of: fixture.courseURL, in: fixture.coursesURL, for: occasion)
            let name: String = zipURL.lastPathComponent

            XCTAssertTrue(
                name.hasSuffix(occasion.maker.nameSuffix + SharedMediaStore.smallBackupEnding + ".zip"),
                "\(occasion): \(name)"
            )
            let entries: String = SharedMediaTestFiles.zipEntries(zipURL)
            XCTAssertFalse(entries.contains("Media/"), "\(occasion): the zip holds no Media: \(entries)")
            XCTAssertTrue(entries.contains("ICS3U/section1/index.md"), "\(occasion): the page is in the zip: \(entries)")

            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: fixture.coursesURL)
            XCTAssertEqual(SharedMediaTestFiles.storeEntryCount(store), 1, "\(occasion): the picture is kept once")
            let checksum: String = try XCTUnwrap(
                SharedMediaStore.checksum(ofFileAt: fixture.courseURL.appendingPathComponent("Media/diagram.png"))
            )
            let keptURL: URL = store.filesURL
                .appendingPathComponent(String(checksum.prefix(2)))
                .appendingPathComponent(checksum)
            XCTAssertEqual(try? Data(contentsOf: keptURL), fixture.picture, "\(occasion): the store holds its bytes")

            let item: BackupItem? = BackupItem.from(fileURL: zipURL, courseCode: "ICS3U")
            XCTAssertEqual(item?.isSmall, true, "\(occasion): listed as small")
            XCTAssertEqual(item?.maker, occasion.maker, "\(occasion): listed as its maker's")
            XCTAssertEqual(backupNames(in: fixture.coursesURL), [name], "\(occasion): one copy published")
        }
    }

    /// Two copies in one second: the second takes the counter, before the
    /// maker's piece and the ending, as a whole copy's does.
    @MainActor
    func testTwoCopiesInOneSecondTakeTheCounter() throws {
        let folderURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("cq4t-small-name-\(UUID().uuidString)")
        removeWhenTestEnds(folderURL)
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        let occasion: BackupOccasion = .menu(sectionNumber: 2, inMenu: .classes)

        let first: String = CourseArchiver.backupName(
            code: "ICS3U", stamp: "2026-11-13_183800", for: occasion, inFolder: folderURL.path
        )
        XCTAssertEqual(first, "ICS3U_backup_2026-11-13_183800_classes-section2_shared-media.zip")
        try Data("planted".utf8).write(to: folderURL.appendingPathComponent(first))
        let second: String = CourseArchiver.backupName(
            code: "ICS3U", stamp: "2026-11-13_183800", for: occasion, inFolder: folderURL.path
        )
        XCTAssertEqual(second, "ICS3U_backup_2026-11-13_183800-2_classes-section2_shared-media.zip")
        for name in [first, second] {
            let item: BackupItem? = BackupItem.from(fileURL: folderURL.appendingPathComponent(name), courseCode: "ICS3U")
            XCTAssertEqual(item?.isSmall, true, "\(name) is listed as small")
            XCTAssertEqual(item?.maker, occasion.maker, "\(name) is listed as the menu's")
        }
    }

    /// A copy the store refuses throws the store's own sentence and
    /// publishes nothing: no whole zip is written in its place (ANSWERS
    /// 2026-12-06, reading 1).
    func testARefusedCopyThrowsTheStoresSentenceAndPublishesNothing() async throws {
        let fixture = try makeCourseWithAPicture(extraMedia: "Media/back\\slash.png")
        do {
            _ = try await copy(of: fixture.courseURL, in: fixture.coursesURL, for: .assistant(sectionNumber: 1))
            XCTFail("a course the store refuses was copied")
        } catch let problem as SharedMediaStore.Problem {
            XCTAssertEqual(problem, .mediaNameCannotBeKept("Media/back\\slash.png"))
            let sentence: String = SharedMediaWording.mediaNameCannotBeKept
                .replacingOccurrences(of: "{PATH}", with: "Media/back\\slash.png")
            XCTAssertEqual(problem.localizedDescription, sentence)
        } catch {
            XCTFail("not the store's refusal: \(error)")
        }
        XCTAssertEqual(backupNames(in: fixture.coursesURL), [], "nothing published")
    }

    /// The pressed Back Up's failure shows the store's plain sentence; the
    /// program's own words, which can name a file under `_backups/`, go to
    /// the trail only (THE MODEL, line 4).
    @MainActor
    func testAFailedBackUpShowsAPlainSentenceAndTrailsTheWords() throws {
        let trailURL: URL = useThrowawayTrail(prefix: "cq4t-backup-failed")
        let words: String = "Could not write the archive: zip I/O error: /Users/x/courses/_backups/ICS3U/ICS3U_backup_x.zip"
        let failure: NSError = NSError(domain: "CourseArchiver", code: 15, userInfo: [NSLocalizedDescriptionKey: words])

        let sentence: String = CourseArchiver.sentenceForAFailedBackUp(courseCode: "ICS3U", error: failure)

        XCTAssertEqual(sentence, SharedMediaWording.couldNotSave)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("ICS3U · could not save a backup: "), trail)
        XCTAssertTrue(trail.contains("zip I/O error"), "the words reach the trail: \(trail)")
        XCTAssertFalse(trailURL.path.isEmpty)

        let refused: SharedMediaStore.Problem = .mediaNameCannotBeKept("Media/a.png")
        XCTAssertEqual(
            CourseArchiver.sentenceForAFailedBackUp(courseCode: "ICS3U", error: refused),
            refused.localizedDescription,
            "a sentence Plantoir wrote itself is shown as it is"
        )
    }

    /// `WorkspaceModel.backUp(_:)` shows that sentence, never the error's
    /// own words: through `CourseArchiver.alertForAFailedBackUpNow`, which
    /// says it under "Could not back up {CODE}" or, for the plain failure,
    /// says Back Up Now's approved pair (#785 MP3;
    /// `BackUpNowCouldNotBeSavedTests`).
    func testThePressedBackUpShowsTheDoorsSentence() throws {
        let sourceURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Models/WorkspaceModel.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        guard let start = source.range(of: "func backUp(_ course: Course) async {"),
              let end = source.range(of: "// MARK: - Renaming a course", range: start.upperBound..<source.endIndex) else {
            XCTFail("WorkspaceModel.backUp(_:) not found")
            return
        }
        let body: String = String(source[start.upperBound..<end.lowerBound])
        XCTAssertTrue(body.contains("CourseArchiver.alertForAFailedBackUpNow("), body)
        XCTAssertFalse(body.contains("backupProblem = error.localizedDescription"), body)
    }
}

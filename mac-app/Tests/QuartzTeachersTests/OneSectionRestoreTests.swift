import XCTest
@testable import QuartzTeachers

/// Restore from Backup…'s "Restore Section N" for a backup made for one
/// section (#897, piece C), and the staged swap the assistant window's
/// "Restore Section N…" now shares (Russell's ruling on #897, 2026-11-13).
///
/// Each test is one of the faults that reported success before: another
/// section's work coming back, a section half old and half new, a section
/// emptied by a failure part way, and a shared page made after the backup
/// left published to the section.
final class OneSectionRestoreTests: XCTestCase {

    // MARK: - Only this section comes back

    /// Section 1's folder and Section 1's keys on a shared page stay byte for
    /// byte as they are now; Section 2's come back from the backup.
    @MainActor
    func testOnlySectionTwoComesBackAndSectionOneIsLeftByteForByte() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let sectionOneDates: URL = fixture.outside(".internal/timetable/section1.json")
        let sectionTwoDates: URL = fixture.outside(".internal/timetable/section2.json")
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: sectionOneDates)
        try fixture.write("{\"days\":[\"2025-09-04\"]}", to: sectionTwoDates)
        let item: BackupItem = try await fixture.backUp()
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: sectionOneDates)
        try fixture.write("{\"days\":[\"2026-09-03\"]}", to: sectionTwoDates)

        // The evening's marking in Section 1, and a ruined Section 2.
        try "Section one, marked tonight.".write(to: fixture.page(in: 1), atomically: true, encoding: .utf8)
        try "ruined".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        let outlineNow: String = """
        ---
        title: Course Outline
        publishForSection1: false
        publishForSection2: true
        ---
        The outline every section shares.
        """
        try outlineNow.write(to: fixture.outlineURL, atomically: true, encoding: .utf8)
        let sectionOneBefore: [String: Data] = try OneSectionFixture.snapshot(of: fixture.sectionURL(1))

        _ = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.sectionURL(1)), sectionOneBefore,
                       "Section 1's folder is byte for byte what it was")
        XCTAssertEqual(try String(contentsOf: fixture.page(in: 2), encoding: .utf8), OneSectionFixture.sectionPage(2))
        let outlineAfter: String = try String(contentsOf: fixture.outlineURL, encoding: .utf8)
        XCTAssertTrue(outlineAfter.contains("publishForSection1: false"), "Section 1's key is the live one")
        XCTAssertTrue(outlineAfter.contains("publishForSection2: false"), "Section 2's key is the backup's")
        // New behaviour, which the window's restore never had: Section 2's
        // class dates come back, and Section 1's are left as they are now.
        XCTAssertEqual(try String(contentsOf: sectionTwoDates, encoding: .utf8), "{\"days\":[\"2025-09-04\"]}")
        XCTAssertEqual(try String(contentsOf: sectionOneDates, encoding: .utf8), "{\"days\":[\"2026-09-02\"]}")
    }

    // MARK: - The files outside the section's folder

    /// After a rollover sets the record aside and the dates move, the
    /// pre-rollover backup puts back the class dates and the published
    /// record; a file the backup had none of goes away.
    @MainActor
    func testTheClassDatesAndThePublishedRecordComeBackFromBeforeARollover() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let timetable: URL = fixture.outside(".internal/timetable/section2.json")
        let record: URL = fixture.outside(".publish_state/section2.published-pages")
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: timetable)
        try FileManager.default.createDirectory(at: record, withIntermediateDirectories: true)
        try fixture.write("{\"places\":[\"Unit 1, Day 1\"]}", to: record.appendingPathComponent("a.json"))
        let item: BackupItem = try await fixture.backUp()

        // The rollover: this year's dates, the record set aside, and an
        // answer the backup never had.
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: timetable)
        try FileManager.default.removeItem(at: record)
        let notToday: URL = fixture.outside(".publish_state/section2.front-page-not-today.json")
        try fixture.write("{\"day\":\"2026-09-02\",\"class\":\"x\"}", to: notToday)

        _ = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try String(contentsOf: timetable, encoding: .utf8), "{\"days\":[\"2025-09-03\"]}")
        XCTAssertEqual(
            try String(contentsOf: record.appendingPathComponent("a.json"), encoding: .utf8),
            "{\"places\":[\"Unit 1, Day 1\"]}"
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: notToday.path),
                       "A file the backup had none of is removed")
    }

    /// The deploy stamp and the website markers describe the live site and
    /// stay; the links checklist offer goes with the built site; and the
    /// finished line is told the website record differs.
    @MainActor
    func testTheWebsiteRecordsStayAndTheChecklistOfferGoes() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        let marker: URL = fixture.outside(".netlify_sites/section2.json")
        let stamp: URL = fixture.outside(".publish_state/section2.json")
        let offer: URL = fixture.outside(".publish_state/section2.links-checklist.json")
        try fixture.write("{\"site_id\":\"made-after\"}", to: marker)
        try fixture.write("{\"at\":\"now\"}", to: stamp)
        try fixture.write("{}", to: offer)

        let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "{\"site_id\":\"made-after\"}")
        XCTAssertEqual(try String(contentsOf: stamp, encoding: .utf8), "{\"at\":\"now\"}")
        XCTAssertFalse(FileManager.default.fileExists(atPath: offer.path))
        XCTAssertTrue(outcome.websiteRecordDiffers)
    }

    // MARK: - A failure never empties the section

    /// Stopped between staging and the swap: nothing in the course has moved,
    /// and the staging folder is gone.
    @MainActor
    func testARestoreInterruptedBetweenStagingAndTheSwapLeavesTheSectionAsItWas() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                if point == .staged {
                    throw OneSectionFixture.Stop.here
                }
            }
        )
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks
        ))

        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
        XCTAssertEqual(fixture.leftInRestoring(), 0, "Nothing is left staged")
    }

    /// Stopped at the moment the old code had an EMPTY section folder: every
    /// live file set aside, none of the backup's moved in. The section and
    /// its class dates are as they were, which the old code (empty, then
    /// refill) could not be.
    @MainActor
    func testARestoreStoppedAfterTheLiveFilesAreSetAsideLeavesTheSectionAsItWas() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                if point == .setAside {
                    throw OneSectionFixture.Stop.here
                }
            }
        )
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks
        )) { (error: Error) in
            guard case CourseRestorer.Problem.sectionLeftAsItWas(2, _) = error else {
                XCTFail("Expected sectionLeftAsItWas, got \(error)")
                return
            }
        }
        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// A move that fails while the backup's files OUTSIDE the folder move in
    /// (the last phase) sends everything back, the section's own files too.
    @MainActor
    func testAMoveThatFailsAmongTheOutsideFilesLeavesTheSectionAsItWas() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let dates: URL = fixture.outside(".internal/timetable/section2.json")
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: dates)
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: dates)
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        // Out: index.md (1), the dates (2). In: index.md (3), the dates (4).
        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 4, failUntil: 4)
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
        ))
        XCTAssertEqual(counter.count, 7, "three moves made, then three made backwards")
        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
    }

    /// A move that fails part way through the swap sends every moved file
    /// back: the section, and the files outside it, are as they were.
    @MainActor
    func testAMoveThatFailsPartWayLeavesTheSectionAsItWas() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        try "another".write(to: fixture.sectionURL(2).appendingPathComponent("second.md"), atomically: true, encoding: .utf8)
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 4, failUntil: 4)
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
        )) { (error: Error) in
            guard case CourseRestorer.Problem.sectionLeftAsItWas(2, _) = error else {
                XCTFail("Expected sectionLeftAsItWas, got \(error)")
                return
            }
        }

        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// When sending things back fails too, nothing is deleted: what the
    /// section held is kept aside, and the teacher is told.
    @MainActor
    func testAWayBackThatCannotFinishDeletesNothing() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)

        // The first move (the live page out) works; every move after fails.
        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 2, failUntil: Int.max)
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
        )) { (error: Error) in
            guard case CourseRestorer.Problem.sectionRestoreStoppedPartWay(2, let keptAtOrNil, true) = error,
                  let keptAt = keptAtOrNil else {
                XCTFail("Expected sectionRestoreStoppedPartWay naming a folder, got \(error)")
                return
            }
            XCTAssertTrue(keptAt.hasPrefix("courses/_backups/ICS3U/Section 2 before a restore "), keptAt)
            XCTAssertTrue(error.localizedDescription.contains(keptAt), "the sentence says where")
            XCTAssertTrue(error.localizedDescription.contains("Archived"), "the menu's route archived first")
        }
        XCTAssertTrue(fixture.holds(text: "tonight's work", under: "_backups/ICS3U"),
                      "The live page is kept where Finder shows it")
        XCTAssertTrue(
            fixture.trailText().contains(ActivityTrail.sectionRestoreStoppedPartWayLine(keptAt: "courses/_backups/ICS3U/")
                .components(separatedBy: "courses/_backups/ICS3U/")[0]),
            "the trail says the section may be a mix"
        )
        XCTAssertFalse(fixture.trailText().contains("tonight's work"), "never a page")
    }

    /// The assistant window's restore shares the swap (Russell's ruling):
    /// a failed move leaves its section as it was too, and on success it
    /// brings back the folder alone, as before.
    @MainActor
    func testTheWindowsRestoreIsStagedAndOtherwiseUnchanged() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let timetable: URL = fixture.outside(".internal/timetable/section2.json")
        try fixture.write("{\"days\":[\"2025-09-03\"]}", to: timetable)
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        try fixture.write("{\"days\":[\"2026-09-02\"]}", to: timetable)
        let madeSince: URL = fixture.courseURL.appendingPathComponent("Made Since.md")
        try "---\ntitle: Made Since\n---\nNew.".write(to: madeSince, atomically: true, encoding: .utf8)
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 2, failUntil: 2)
        XCTAssertThrowsError(try CourseRestorer.restoreSection(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
        ))
        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before,
                       "The window's failed restore leaves the section as it was")

        try CourseRestorer.restoreSection(2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL)
        XCTAssertEqual(try String(contentsOf: fixture.page(in: 2), encoding: .utf8), OneSectionFixture.sectionPage(2))
        XCTAssertEqual(try String(contentsOf: timetable, encoding: .utf8), "{\"days\":[\"2026-09-02\"]}",
                       "The window's restore leaves the class dates as they are, as it always has")
        XCTAssertEqual(try String(contentsOf: madeSince, encoding: .utf8), "---\ntitle: Made Since\n---\nNew.",
                       "The window's restore leaves a page made since alone, as it always has")
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    // MARK: - A shared page made since the backup

    /// Three shapes of a page the backup does not have: one already hidden
    /// for Section 2 by its own key (left byte for byte, never published),
    /// one hidden by its plain line but published for Section 2, and one
    /// with no keys at all. The last two are hidden from Section 2 and still
    /// shown to Section 1.
    @MainActor
    func testASharedPageMadeSinceTheBackupIsHiddenFromTheSection() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        let hiddenByItsKey: String = "---\ntitle: A\npublish: true\npublishForSection2: false\n---\nA."
        let publishedByItsKey: String = "---\ntitle: B\npublish: false\npublishForSection2: true\n---\nB."
        let saysNothing: String = "---\ntitle: C\n---\nC."
        let urlA: URL = fixture.courseURL.appendingPathComponent("Reference/A.md")
        let urlB: URL = fixture.courseURL.appendingPathComponent("Reference/B.md")
        let urlC: URL = fixture.courseURL.appendingPathComponent("C.md")
        try hiddenByItsKey.write(to: urlA, atomically: true, encoding: .utf8)
        try publishedByItsKey.write(to: urlB, atomically: true, encoding: .utf8)
        try saysNothing.write(to: urlC, atomically: true, encoding: .utf8)

        let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try String(contentsOf: urlA, encoding: .utf8), hiddenByItsKey,
                       "Taking its key off would have PUBLISHED it (amendment 18)")
        let afterB: String = try String(contentsOf: urlB, encoding: .utf8)
        let afterC: String = try String(contentsOf: urlC, encoding: .utf8)
        XCTAssertEqual(AssistPageVisibility.answer(in: afterB, forSection: 2), .hidden)
        XCTAssertEqual(AssistPageVisibility.answer(in: afterC, forSection: 2), .hidden)
        XCTAssertTrue(AssistPageVisibility.publishes(in: afterC, forSection: 1), "Section 1 still sees it")
        XCTAssertEqual(outcome.pagesMadeSinceHidden, 2)
    }

    /// A template made since the backup is never given a key: every page
    /// made from it later would carry it.
    @MainActor
    func testAPageQuartzNeverPublishesIsLeftAlone() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        let template: URL = fixture.courseURL.appendingPathComponent("templates/Lesson.md")
        try fixture.write("---\ntitle: Lesson\n---\nTemplate.", to: template)

        let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
        XCTAssertEqual(try String(contentsOf: template, encoding: .utf8), "---\ntitle: Lesson\n---\nTemplate.")
        XCTAssertEqual(outcome.pagesMadeSinceHidden, 0)
    }

    // MARK: - Refusals

    /// A shared folder RENAMED since the backup (Concepts to Ideas): refused
    /// with the folder sentence, and nothing moves.
    @MainActor
    func testARestoreIsRefusedWhenASharedFolderWasRenamed() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        try fixture.writeConfig(unitWord: nil, sharedFolders: ["Concepts", "Media"])
        let item: BackupItem = try await fixture.backUp()
        try fixture.writeConfig(unitWord: nil, sharedFolders: ["Ideas", "Media"])
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )) { (error: Error) in
            guard case CourseRestorer.Problem.foldersChangedSinceTheBackup("ICS3U", 2) = error else {
                XCTFail("Expected foldersChangedSinceTheBackup, got \(error)")
                return
            }
        }
        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
    }

    /// Folders ADDED since the backup, as every preview build adds them (the
    /// fix review, WRONG 1), never stand in the way.
    @MainActor
    func testFoldersAddedSinceTheBackupDoNotStandInTheWay() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        try fixture.writeConfig(unitWord: nil, sharedFolders: ["Concepts", "Media"])
        let item: BackupItem = try await fixture.backUp()
        try fixture.writeConfig(
            unitWord: nil, sharedFolders: ["Concepts", "Media", "Quizzes"], perSectionFolders: ["All Classes", "Labs"]
        )
        try "ruined".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)

        _ = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
        XCTAssertEqual(try String(contentsOf: fixture.page(in: 2), encoding: .utf8), OneSectionFixture.sectionPage(2))
    }

    // MARK: - The assistant window's route on a double failure

    /// The window's restore, when a move fails AND a move back fails: the
    /// files are kept where Finder shows them, the sentence names no
    /// archive (the window makes none), the trail says so, and the
    /// conversation does not put "Nothing was put back:" before it.
    @MainActor
    func testTheWindowsStoppedRestoreKeepsTheFilesAndSaysSoTruly() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)

        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 2, failUntil: Int.max)
        var caught: Error?
        do {
            try CourseRestorer.restoreSection(
                2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
            )
        } catch {
            caught = error
        }
        let error: Error = try XCTUnwrap(caught)
        guard case CourseRestorer.Problem.sectionRestoreStoppedPartWay(2, let keptAtOrNil, false) = error,
              let keptAt = keptAtOrNil else {
            XCTFail("Expected sectionRestoreStoppedPartWay with archived false, got \(error)")
            return
        }
        XCTAssertTrue(keptAt.hasPrefix("courses/_backups/ICS3U/Section 2 before a restore "), keptAt)
        XCTAssertFalse(error.localizedDescription.contains("Archived"), "the window archived nothing")
        XCTAssertTrue(fixture.holds(text: "tonight's work", under: "_backups/ICS3U"))
        XCTAssertTrue(fixture.trailText().contains(keptAt), "the trail names where the files are")

        let said: String = AssistSession.restoreProblemText(for: error)
        XCTAssertEqual(said, error.localizedDescription)
        XCTAssertFalse(said.hasPrefix("Nothing was put back"))
        XCTAssertTrue(AssistSession.restoreProblemText(for: CourseRestorer.Problem.courseMissing("ICS3U"))
            .hasPrefix("Nothing was put back: "), "every other failure keeps the window's own words")
    }

    /// When the files cannot be moved into the backups folder, they stay in
    /// `courses/.internal/restoring/` and that path is what is said.
    @MainActor
    func testAStoppedRestoreFallsBackToTheStagingFolderWhenTheBackupsFolderRefuses() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        try "tonight's work".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: shelf.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shelf.path) }

        let counter: OneSectionFixture.MoveCounter = OneSectionFixture.MoveCounter(failFrom: 2, failUntil: Int.max)
        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: counter.hooks
        )) { (error: Error) in
            guard case CourseRestorer.Problem.sectionRestoreStoppedPartWay(2, let keptAtOrNil, true) = error,
                  let keptAt = keptAtOrNil else {
                XCTFail("Expected sectionRestoreStoppedPartWay naming a folder, got \(error)")
                return
            }
            XCTAssertTrue(keptAt.hasPrefix("courses/.internal/restoring/"), keptAt)
        }
        XCTAssertTrue(fixture.holds(text: "tonight's work", under: ".internal/restoring"),
                      "the staging folder is kept, because it holds the only copy")
    }

    // MARK: - The website record

    /// Compared as parsed JSON: the same site written with other spacing is
    /// no difference; no live marker says nothing; another site is said.
    @MainActor
    func testTheWebsiteRecordIsComparedAsParsedJSON() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let marker: URL = fixture.outside(".netlify_sites/section2.json")
        try fixture.write("{\n  \"site_id\": \"abc\"\n}", to: marker)
        let item: BackupItem = try await fixture.backUp()

        try fixture.write("{\"site_id\":\"abc\"}", to: marker)
        let sameSite: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
        XCTAssertFalse(sameSite.websiteRecordDiffers, "the same site, written differently")

        try FileManager.default.removeItem(at: marker)
        let noLiveMarker: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
        XCTAssertFalse(noLiveMarker.websiteRecordDiffers, "no address now, so nothing is said about one")

        try fixture.write("{\"site_id\":\"xyz\"}", to: marker)
        let otherSite: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
        XCTAssertTrue(otherSite.websiteRecordDiffers)
    }

    /// The course's word for a unit changed since the backup: refused, and
    /// nothing moves.
    @MainActor
    func testARestoreIsRefusedWhenTheCoursesNamingChanged() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()
        try fixture.writeConfig(unitWord: "Module")
        let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)

        XCTAssertThrowsError(try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )) { (error: Error) in
            guard case CourseRestorer.Problem.namingChangedSinceTheBackup("ICS3U", 2, .class) = error else {
                XCTFail("Expected namingChangedSinceTheBackup, got \(error)")
                return
            }
        }
        XCTAssertEqual(try OneSectionFixture.snapshot(of: fixture.courseURL), before)
    }

    // MARK: - What the alert reads from a zip

    /// The zip's listing says which section folders it holds, and its
    /// settings file its naming, without unpacking anything else.
    @MainActor
    func testTheBackupsFactsAreReadFromItsListing() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try await fixture.backUp()

        let facts: OneSectionRestore.BackupFacts = OneSectionRestore.readFacts(ofBackupAt: item.fileURL)
        XCTAssertEqual(facts.sectionsInside, [1, 2])
        XCTAssertEqual(facts.naming, OneSectionRestore.Naming(
            word: "Unit", scheme: "unit_day", classFolder: "All Classes", sharedFolders: [], perSectionFolders: ["All Classes"]
        ))
        let unreadable: URL = fixture.coursesDirectoryURL.appendingPathComponent("not-a-zip.zip")
        try "not a zip".write(to: unreadable, atomically: true, encoding: .utf8)
        XCTAssertEqual(OneSectionRestore.readFacts(ofBackupAt: unreadable),
                       OneSectionRestore.BackupFacts(sectionsInside: [], naming: nil),
                       "an unreadable zip reads as holding nothing, so it is never offered")
    }

    /// Each path in the list is the one the file's owner writes, so a file
    /// that moves cannot leave the restore pointing at nothing.
    @MainActor
    func testTheListNamesTheSameFilesTheirOwnersDo() throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let course: Course = fixture.course
        let directory: URL = course.directoryURL
        var expected: [String] = [
            SectionTimetableStore.fileURL(forSection: 2, in: course).path,
            PublishedPagesRecord.folderURL(courseDirectory: directory, section: 2).path,
            LinksChecklistAnswered.fileURL(courseDirectory: directory, section: 2).path,
            ClassesDatedLater.KeptRecord.fileURL(courseDirectory: directory, section: 2).path,
            TodaysClassOnTheFrontPage.NotToday.fileURL(courseDirectory: directory, section: 2).path,
            FrontPageLeftBehind.fileURL(courseDirectory: directory, section: 2).path,
            LinksChecklistOffer.fileURL(courseDirectory: directory, section: 2).path,
            SectionPublishState.stampURL(courseDirectory: directory, sectionNumber: 2).path,
        ]
        for destinationType in ["netlify", "cloudflare_pages"] {
            if let marker = DeployCommand.firstDeployMarkerURL(forSection: 2, in: course, destinationType: destinationType) {
                expected.append(marker.path)
            }
        }
        // The name waiting for the section's next new website (#915).
        expected.append(RollOverAddressWord.waitingURL(forSection: 2, in: directory).path)
        // The same two files for GitHub Pages (#669).
        if let marker = DeployCommand.firstDeployMarkerURL(forSection: 2, in: course, destinationType: "github_pages") {
            expected.append(marker.path)
        }
        expected.append(RollOverAddressWord.waitingURL(forSection: 2, in: directory, destinationType: "github_pages").path)
        var listed: [String] = []
        for file in OneSectionRestore.filesOutsideTheSection {
            listed.append(directory.appendingPathComponent(file.path(forSection: 2)).path)
        }
        XCTAssertEqual(listed, expected)
    }

    /// The trail line names the backup, the archive and a count, never a page.
    @MainActor
    func testTheTrailLineNamesFilesAndACount() {
        XCTAssertEqual(
            ActivityTrail.restoredOneSectionFromTheMenuLine(
                backupFileName: "ICS3U_backup_2026-11-13_201500_menu-section2.zip",
                archiveFileName: "ICS3U_2026-11-13_210000.zip",
                pagesMadeSinceHidden: 2
            ),
            "put the section back from ICS3U_backup_2026-11-13_201500_menu-section2.zip, from Restore from Backup…; "
                + "the course as it was is in Archived as ICS3U_2026-11-13_210000.zip; "
                + "2 shared pages made since the backup are now hidden from this section"
        )
    }

    // MARK: - A small backup, section by section (785b-6c)

    /// Restore from Backup…'s Restore Section 1 from a small backup leaves
    /// the course exactly as the same restore from its whole twin does: the
    /// section's pages and its key on a shared page are the backup's, and
    /// the course's Media is left as it is now (a section restore never
    /// touches Media, small backup or whole).
    @MainActor
    func testTheMenuRestoresASectionFromASmallBackupAsFromItsWholeTwin() async throws {
        let twins: SmallSectionBackupFixture = try await SmallSectionBackupFixture()
        defer { twins.sections.tearDown() }

        let fromTheWholeBackup: [String: Data] = try twins.restoredByTheMenu(from: twins.wholeItem)
        let fromTheSmallBackup: [String: Data] = try twins.restoredByTheMenu(from: twins.smallItem)

        SmallSectionBackupFixture.assertSameFiles(fromTheSmallBackup, fromTheWholeBackup)
        twins.assertTheSectionIsTheBackupsAndMediaIsLive(fromTheSmallBackup, door: "the small backup")
        twins.assertTheSectionIsTheBackupsAndMediaIsLive(fromTheWholeBackup, door: "the whole backup")
    }

    /// The offer reads the same sections and the same naming from a small
    /// backup as from its whole twin: the small backup's marker at the
    /// zip's root is neither a section nor the settings.
    @MainActor
    func testTheOfferReadsTheSameSectionsFromASmallBackup() async throws {
        let twins: SmallSectionBackupFixture = try await SmallSectionBackupFixture()
        defer { twins.sections.tearDown() }

        let fromTheSmallBackup: OneSectionRestore.BackupFacts = OneSectionRestore.readFacts(
            ofBackupAt: twins.smallItem.fileURL
        )
        let fromTheWholeBackup: OneSectionRestore.BackupFacts = OneSectionRestore.readFacts(
            ofBackupAt: twins.wholeItem.fileURL
        )
        XCTAssertEqual(fromTheSmallBackup, fromTheWholeBackup)
        XCTAssertEqual(fromTheSmallBackup.sectionsInside, [1, 2])
        XCTAssertNotNil(fromTheSmallBackup.naming, "the small backup's settings are read")
    }

    // MARK: - What backups leave out (#909, Russell's ruling of 2026-11-25)

    /// Restore from Backup…'s "Restore Section N": a `.git`, `build`, `out`,
    /// `dist` or `node_modules` folder inside the section, which no backup
    /// holds, is kept beside the backups under #909's name, at its path
    /// inside the course; the same names at the course's top and at the
    /// working folder's top are left where they are.
    @MainActor
    func testTheMenusRestoreKeepsTheFoldersBackupsLeaveOut() async throws {
        try await checkTheFoldersBackupsLeaveOutAreKept(fromTheMenu: true)
    }

    /// The assistant window's "Restore Section N…", which shares the swap.
    @MainActor
    func testTheWindowsRestoreKeepsTheFoldersBackupsLeaveOut() async throws {
        try await checkTheFoldersBackupsLeaveOutAreKept(fromTheMenu: false)
    }

    /// When the kept folder cannot be made beside the backups, the set-aside
    /// copy stays staged, where the next reading keeps it in the backups
    /// folder: the `.git` is never removed with it.
    @MainActor
    func testAKeptFolderThatCannotBeMadeLeavesTheCopyStaged() async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        try fixture.write("ref: refs/heads/main", to: fixture.sectionURL(2).appendingPathComponent(".git/HEAD"))
        let item: BackupItem = try await fixture.backUp()
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: shelf.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shelf.path) }

        let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertNil(outcome.leftOutFoldersKeptAt)
        XCTAssertEqual(fixture.leftInRestoring(), 1, "the set-aside copy stays staged")
        XCTAssertTrue(fixture.holds(text: "ref: refs/heads/main", under: ".internal/restoring"),
                      "the section's .git is in the staged copy, not removed")
    }

    @MainActor
    private func checkTheFoldersBackupsLeaveOutAreKept(fromTheMenu: Bool) async throws {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        let workingFolder: URL = fixture.coursesDirectoryURL.deletingLastPathComponent()
        let names: [String] = RestoreSwap.leftOutNamesKeptAtAnyDepth

        // Left where they are: the working folder's top and the course's top.
        var leftInPlace: [URL: String] = [:]
        for name in names {
            leftInPlace[workingFolder.appendingPathComponent(name).appendingPathComponent("marker")] =
                "working folder \(name)"
            leftInPlace[fixture.courseURL.appendingPathComponent(name).appendingPathComponent("marker")] =
                "course \(name)"
        }
        // Kept beside the backups: inside the section, at its top and deeper.
        var keptInside: [String: String] = [:]
        for name in names {
            keptInside["section2/\(name)/marker"] = "section \(name)"
        }
        keptInside["section2/Unit 1/My App/.git/HEAD"] = "ref: refs/heads/main"
        // A link inside the section to a folder outside the course that
        // holds a `.git`: never followed, so its target is never touched.
        let outsideTarget: URL = workingFolder.appendingPathComponent("Elsewhere")
        let outsideGit: URL = outsideTarget.appendingPathComponent(".git").appendingPathComponent("HEAD")
        try fixture.write("elsewhere's own history", to: outsideGit)

        for (url, text) in leftInPlace {
            try fixture.write(text, to: url)
        }
        for (inside, text) in keptInside {
            try fixture.write(text, to: fixture.courseURL.appendingPathComponent(inside))
        }
        let item: BackupItem = try await fixture.backUp()
        try "ruined".write(to: fixture.page(in: 2), atomically: true, encoding: .utf8)
        try FileManager.default.createSymbolicLink(
            at: fixture.sectionURL(2).appendingPathComponent("Linked"), withDestinationURL: outsideTarget
        )

        if fromTheMenu {
            let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
                2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
            )
            let keptAt: String = outcome.leftOutFoldersKeptAt ?? ""
            XCTAssertTrue(keptAt.hasPrefix("courses/_backups/ICS3U/ICS3U not in the archive "), keptAt)
        } else {
            try CourseRestorer.restoreSection(2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL)
        }

        XCTAssertEqual(try String(contentsOf: fixture.page(in: 2), encoding: .utf8), OneSectionFixture.sectionPage(2),
                       "the section came back")
        for (url, text) in leftInPlace {
            XCTAssertEqual(try? String(contentsOf: url, encoding: .utf8), text, "left in place: \(url.path)")
        }
        XCTAssertEqual(try? String(contentsOf: outsideGit, encoding: .utf8), "elsewhere's own history",
                       "a link inside the section is never followed")

        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        let keptName: String = RestoreSwap.notInTheArchiveName("ICS3U") + " "
        var keptFolders: [URL] = []
        let shelfEntries: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: shelf, includingPropertiesForKeys: nil, options: []
        )) ?? []
        for entry in shelfEntries where entry.lastPathComponent.hasPrefix(keptName) {
            keptFolders.append(entry)
        }
        XCTAssertEqual(keptFolders.count, 1, "one kept folder beside the backups, under #909's name")
        let kept: [String: Data] = keptFolders.isEmpty ? [:] : try OneSectionFixture.snapshot(of: keptFolders[0])
        var expected: [String: Data] = [:]
        for (inside, text) in keptInside {
            expected[inside] = Data(text.utf8)
        }
        XCTAssertEqual(kept, expected, "each left-out folder inside the section, at its path inside the course")
        for inside in keptInside.keys {
            XCTAssertFalse(FileManager.default.fileExists(atPath: fixture.courseURL.appendingPathComponent(inside).path),
                           "kept beside the backups, not left in the restored section: \(inside)")
        }
        XCTAssertEqual(fixture.leftInRestoring(), 0, "nothing left staged")
    }

    // MARK: - The teacher is told (#909, Russell's wording of 2026-11-26)

    /// Restore from Backup…'s finished line: nothing new when none was kept;
    /// the one-folder sentence, naming the folder by its path inside the
    /// section, for one; the many sentence, with the count, for several.
    @MainActor
    func testTheMenusFinishedLineSaysWhichLeftOutFoldersWereKept() async throws {
        let none: OneSectionRestore.Outcome = try await restoreFromTheMenu(keeping: [])
        XCTAssertEqual(none.leftOutFoldersKept, [])
        let noneSaid: String = OneSectionRestoreWording.done(section: 2, when: "then", outcome: none)
        XCTAssertFalse(noneSaid.contains("Backups leave out"), noneSaid)

        let one: OneSectionRestore.Outcome = try await restoreFromTheMenu(keeping: ["Unit 1/My App/.git"])
        XCTAssertEqual(one.leftOutFoldersKept, ["Unit 1/My App/.git"])
        let keptName: String = URL(fileURLWithPath: one.leftOutFoldersKeptAt ?? "").lastPathComponent
        XCTAssertTrue(keptName.hasPrefix("ICS3U not in the archive "), keptName)
        XCTAssertEqual(
            OneSectionRestoreWording.done(section: 2, when: "then", outcome: one),
            "Section 2 is back to how it was on then. Nothing in your other sections changed.\n\n"
                + "Backups leave out the folder \u{201C}Unit 1/My App/.git\u{201D}, so it was not put back. "
                + "It is kept in \u{201C}\(keptName)\u{201D} beside your backups."
        )

        let several: OneSectionRestore.Outcome = try await restoreFromTheMenu(keeping: [".git", "build", "Unit 1/dist"])
        XCTAssertEqual(several.leftOutFoldersKept.count, 3)
        let severalName: String = URL(fileURLWithPath: several.leftOutFoldersKeptAt ?? "").lastPathComponent
        XCTAssertEqual(
            OneSectionRestoreWording.done(section: 2, when: "then", outcome: several),
            "Section 2 is back to how it was on then. Nothing in your other sections changed.\n\n"
                + "Backups leave out 3 folders in this section, so they were not put back. "
                + "They are kept in \u{201C}\(severalName)\u{201D} beside your backups."
        )
    }

    /// The assistant window: its success sentence, frozen by #897, is the
    /// first line and unchanged; the kept folders are a line of their own
    /// after it, and there is no second line when none was kept.
    @MainActor
    func testTheWindowSaysTheLeftOutFoldersInALineOfItsOwn() async throws {
        let frozen: String = AssistSectionRestore.doneMessage(courseCode: "ICS3U", sectionNumber: 2)

        let none: CourseRestorer.SectionPutBack = try await restoreFromTheWindow(keeping: [])
        XCTAssertEqual(AssistSectionRestore.doneLines(courseCode: "ICS3U", sectionNumber: 2, putBack: none), [frozen])

        let one: CourseRestorer.SectionPutBack = try await restoreFromTheWindow(keeping: [".git"])
        let keptName: String = URL(fileURLWithPath: one.leftOutFoldersKeptAt ?? "").lastPathComponent
        XCTAssertTrue(keptName.hasPrefix("ICS3U not in the archive "), keptName)
        XCTAssertEqual(
            AssistSectionRestore.doneLines(courseCode: "ICS3U", sectionNumber: 2, putBack: one),
            [frozen, "Backups leave out the folder \u{201C}.git\u{201D}, so it was not put back. "
                + "It is kept in \u{201C}\(keptName)\u{201D} beside your backups."]
        )

        let several: CourseRestorer.SectionPutBack = try await restoreFromTheWindow(keeping: ["node_modules", "Unit 1/out"])
        let severalName: String = URL(fileURLWithPath: several.leftOutFoldersKeptAt ?? "").lastPathComponent
        XCTAssertEqual(
            AssistSectionRestore.doneLines(courseCode: "ICS3U", sectionNumber: 2, putBack: several),
            [frozen, "Backups leave out 2 folders in this section, so they were not put back. "
                + "They are kept in \u{201C}\(severalName)\u{201D} beside your backups."]
        )
    }

    /// The trail line names the kept folder by path and counts what is in
    /// it; nothing is written when nothing was kept.
    @MainActor
    func testTheTrailSaysWhereTheLeftOutFoldersWereKept() throws {
        let keptAt: String = "courses/_backups/ICS3U/ICS3U not in the archive 2026-11-26_101500"
        XCTAssertEqual(ActivityTrail.Event.sectionRestoreKeptFiles.rawValue, "section restore kept files")
        XCTAssertEqual(
            ActivityTrail.sectionRestoreKeptFilesLine(keptAt: keptAt, folders: 1),
            "a one-section restore kept 1 folder backups leave out, from inside the section, instead of "
                + "removing it; it is in " + keptAt
        )
        XCTAssertEqual(
            ActivityTrail.sectionRestoreKeptFilesLine(keptAt: keptAt, folders: 3),
            "a one-section restore kept 3 folders backups leave out, from inside the section, instead of "
                + "removing them; they are in " + keptAt
        )

        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("left-out-trail-\(UUID().uuidString)", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratch)
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: scratch)
        }
        ActivityTrail.noteSectionRestoreKeptFiles(keptAt: nil, folders: 0, course: "ICS3U", section: 2)
        XCTAssertFalse(ActivityTrail.store.activityText(includingPrompts: true).contains("one-section restore kept"))
        ActivityTrail.noteSectionRestoreKeptFiles(keptAt: keptAt, folders: 2, course: "ICS3U", section: 2)
        let written: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(written.contains("ICS3U/2"), written)
        XCTAssertTrue(written.contains("kept 2 folders backups leave out"), written)
        XCTAssertTrue(written.contains(keptAt), written)
    }

    /// A course whose Section 2 holds each of `inside` (paths inside the
    /// section, each a folder holding one file), backed up, then restored
    /// by Restore from Backup…'s Restore Section 2.
    @MainActor
    private func restoreFromTheMenu(keeping inside: [String]) async throws -> OneSectionRestore.Outcome {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        for path in inside {
            try fixture.write(path, to: fixture.sectionURL(2).appendingPathComponent(path).appendingPathComponent("marker"))
        }
        let item: BackupItem = try await fixture.backUp()
        return try CourseRestorer.restoreSectionFromTheMenu(2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL)
    }

    /// The same, by the assistant window's Restore Section 2….
    @MainActor
    private func restoreFromTheWindow(keeping inside: [String]) async throws -> CourseRestorer.SectionPutBack {
        let fixture: OneSectionFixture = try OneSectionFixture()
        defer { fixture.tearDown() }
        for path in inside {
            try fixture.write(path, to: fixture.sectionURL(2).appendingPathComponent(path).appendingPathComponent("marker"))
        }
        let item: BackupItem = try await fixture.backUp()
        return try CourseRestorer.restoreSectionSayingWhatWasKept(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL
        )
    }
}

/// A course with two sections, a shared outline and a shared folder, backed
/// up by the Section menu before a change to Section 2.
@MainActor
final class OneSectionFixture {

    // MARK: - Types

    enum Stop: Error {
        case here
        case failedMove
    }

    /// Counts moves and fails the ones in `failFrom...failUntil` (1-based).
    /// The count is under a lock, since the restore may move files off the
    /// main actor (#1094).
    nonisolated final class MoveCounter: Sendable {

        // MARK: - Stored properties

        let failFrom: Int
        let failUntil: Int
        private let counted: LockedValue<Int> = LockedValue(0)

        // MARK: - Computed properties

        var count: Int {
            return counted.value
        }

        var hooks: CourseRestorer.SectionSwapHooks {
            return CourseRestorer.SectionSwapHooks(
                move: { (source: URL, destination: URL) throws in
                    var moveNumber: Int = 0
                    self.counted.change { (count: inout Int) -> Void in
                        count += 1
                        moveNumber = count
                    }
                    if moveNumber >= self.failFrom && moveNumber <= self.failUntil {
                        throw Stop.failedMove
                    }
                    try FileManager.default.moveItem(at: source, to: destination)
                },
                reached: { (_: CourseRestorer.SwapPoint) throws in
                }
            )
        }

        // MARK: - Initializer

        init(failFrom: Int, failUntil: Int) {
            self.failFrom = failFrom
            self.failUntil = failUntil
        }
    }

    // MARK: - Stored properties

    let coursesDirectoryURL: URL
    let courseURL: URL
    var course: Course

    /// The trail as it was before the fixture pointed it at a folder of its
    /// own, put back by `tearDown`.
    let previousTrail: ProblemReportStore

    // MARK: - Computed properties

    var outlineURL: URL {
        return courseURL.appendingPathComponent("Course Outline.md")
    }

    // MARK: - Initializer

    init() throws {
        let fileManager: FileManager = FileManager.default
        let workingFolder: URL = fileManager.temporaryDirectory
            .appendingPathComponent("one-section-restore-\(UUID().uuidString)")
        coursesDirectoryURL = workingFolder.appendingPathComponent("courses")
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: workingFolder.appendingPathComponent("trail"))
        courseURL = coursesDirectoryURL.appendingPathComponent("ICS3U")
        for number in [1, 2] {
            let folder: URL = courseURL.appendingPathComponent("section\(number)")
            try fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
            try OneSectionFixture.sectionPage(number).write(
                to: folder.appendingPathComponent("index.md"), atomically: true, encoding: .utf8
            )
        }
        try fileManager.createDirectory(
            at: courseURL.appendingPathComponent("Reference"), withIntermediateDirectories: true
        )
        let outline: String = """
        ---
        title: Course Outline
        publishForSection1: true
        publishForSection2: false
        ---
        The outline every section shares.
        """
        try outline.write(to: courseURL.appendingPathComponent("Course Outline.md"), atomically: true, encoding: .utf8)
        course = Course(
            code: "ICS3U",
            directoryURL: courseURL,
            configuration: CourseConfiguration(values: [:], lastSavedData: Data())
        )
        try writeConfig(unitWord: nil)
    }

    // MARK: - Functions

    static func sectionPage(_ number: Int) -> String {
        return "---\ntitle: Section \(number)\npublish: true\n---\nSection \(number)'s landing page."
    }

    func writeConfig(unitWord: String?, sharedFolders: [String]? = nil, perSectionFolders: [String] = ["All Classes"]) throws {
        var values: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "One Section Restore Test Course",
            "section_numbers": [1, 2],
            "per_section_folders": perSectionFolders,
        ]
        if let unitWord {
            values["unit_word"] = unitWord
        }
        if let sharedFolders {
            values["shared_folders"] = sharedFolders
        }
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.sortedKeys])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        course = Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: CourseConfiguration(values: values, lastSavedData: data)
        )
    }

    func sectionURL(_ number: Int) -> URL {
        return courseURL.appendingPathComponent("section\(number)")
    }

    func page(in section: Int) -> URL {
        return sectionURL(section).appendingPathComponent("index.md")
    }

    func outside(_ relativePath: String) -> URL {
        return courseURL.appendingPathComponent(relativePath)
    }

    func write(_ text: String, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
    }

    /// The copy the Section menu saves before changing Section 2.
    func backUp() async throws -> BackupItem {
        let backupURL: URL = try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: coursesDirectoryURL, for: .menu(sectionNumber: 2, inMenu: .section)
        )
        return try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))
    }

    /// How many restores are still staged under `courses/.internal/restoring`.
    func leftInRestoring() -> Int {
        let folder: URL = coursesDirectoryURL.appendingPathComponent(".internal/restoring")
        let entries: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: folder, includingPropertiesForKeys: nil, options: []
        )) ?? []
        return entries.count
    }

    /// Whether any file under a folder inside `courses/` holds this text.
    func holds(text: String, under relativeFolder: String) -> Bool {
        let folder: URL = coursesDirectoryURL.appendingPathComponent(relativeFolder)
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: nil) else {
            return false
        }
        while let entry = walker.nextObject() as? URL {
            if let contents = try? String(contentsOf: entry, encoding: .utf8), contents == text {
                return true
            }
        }
        return false
    }

    /// Every file under a folder, by relative path, with its bytes.
    static func snapshot(of folder: URL) throws -> [String: Data] {
        var result: [String: Data] = [:]
        let rootPath: String = folder.standardizedFileURL.path + "/"
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: [.isDirectoryKey]) else {
            return result
        }
        while let entry = walker.nextObject() as? URL {
            let values: URLResourceValues = try entry.resourceValues(forKeys: [.isDirectoryKey])
            if values.isDirectory == true {
                continue
            }
            let path: String = entry.standardizedFileURL.path
            result[String(path.dropFirst(rootPath.count))] = try Data(contentsOf: entry)
        }
        return result
    }

    /// Everything written on the trail since the fixture was made.
    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    func tearDown() {
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: coursesDirectoryURL.deletingLastPathComponent())
    }
}

/// A course whose Section 1 holds a class page, with a shared page carrying
/// a per-section key and `Media/diagram.png`; a small backup of it
/// (`SharedMediaStore.writeSmallBackup`) and its whole twin
/// (`CourseArchiver.backingUp`, as Back Up Now makes it); then the live
/// course changed: the class page edited, Section 1's key changed and the
/// picture replaced by other bytes (785b-6c).
@MainActor
final class SmallSectionBackupFixture {

    // MARK: - Stored properties

    static let smallZipName: String = "ICS3U_backup_2026-12-06_101500_menu-section1_shared-media.zip"
    static let classPagePath: String = "section1/All Classes/Unit 1, Day 1.md"
    static let backedUpClassPage: String = "---\ntitle: Unit 1, Day 1\npublish: true\n---\nAs it was backed up."
    static let backedUpDiagram: Data = Data("BACKUP diagram bytes\n".utf8)
    static let liveDiagram: Data = Data("LIVE diagram, replaced since the backup\n".utf8)

    let sections: OneSectionFixture
    let smallItem: BackupItem
    let wholeItem: BackupItem

    /// A copy of the course as changed since both backups, put back before
    /// each restore so each starts from the same course.
    let changedCourseCopyURL: URL

    // MARK: - Initializer

    init() async throws {
        let fileManager: FileManager = FileManager.default
        sections = try OneSectionFixture()
        try sections.write(
            SmallSectionBackupFixture.backedUpClassPage,
            to: sections.outside(SmallSectionBackupFixture.classPagePath)
        )
        let diagramURL: URL = sections.outside("Media/diagram.png")
        try fileManager.createDirectory(at: diagramURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try SmallSectionBackupFixture.backedUpDiagram.write(to: diagramURL)

        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: sections.coursesDirectoryURL)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: sections.courseURL, courseCode: "ICS3U",
            zipName: SmallSectionBackupFixture.smallZipName,
            rules: CourseArchiver.archiveRules(forFolderAt: sections.courseURL)
        )
        smallItem = try XCTUnwrap(BackupItem.from(fileURL: written.zipURL, courseCode: "ICS3U"))
        let wholeURL: URL = try await CourseArchiver.backingUp(
            courseDirectoryPath: sections.courseURL.path, code: "ICS3U",
            coursesDirectoryPath: sections.coursesDirectoryURL.path, for: .teacherPressedBackUp
        )
        wholeItem = try XCTUnwrap(BackupItem.from(fileURL: wholeURL, courseCode: "ICS3U"))

        // The course changed since both backups.
        try sections.write("Changed tonight.", to: sections.outside(SmallSectionBackupFixture.classPagePath))
        let outlineNow: String = """
        ---
        title: Course Outline
        publishForSection1: false
        publishForSection2: false
        ---
        The outline every section shares.
        """
        try outlineNow.write(to: sections.outlineURL, atomically: true, encoding: .utf8)
        try SmallSectionBackupFixture.liveDiagram.write(to: diagramURL)

        changedCourseCopyURL = sections.coursesDirectoryURL.deletingLastPathComponent()
            .appendingPathComponent("changed-course-copy")
        try fileManager.copyItem(at: sections.courseURL, to: changedCourseCopyURL)
    }

    // MARK: - Functions

    /// Puts the changed course back, restores Section 1 from `item` through
    /// the Section menu's restore, and returns the course's files.
    func restoredByTheMenu(from item: BackupItem) throws -> [String: Data] {
        try putTheChangedCourseBack()
        _ = try CourseRestorer.restoreSectionFromTheMenu(
            1, from: item, coursesDirectoryURL: sections.coursesDirectoryURL
        )
        return try OneSectionFixture.snapshot(of: sections.courseURL)
    }

    /// The same through the assistant window's Restore Section 1….
    func restoredByTheWindow(from item: BackupItem) throws -> [String: Data] {
        try putTheChangedCourseBack()
        _ = try AssistSectionRestore.restoreSayingWhatWasKept(
            backupURL: item.fileURL, courseCode: "ICS3U", sectionNumber: 1,
            coursesDirectoryURL: sections.coursesDirectoryURL
        )
        return try OneSectionFixture.snapshot(of: sections.courseURL)
    }

    func putTheChangedCourseBack() throws {
        let fileManager: FileManager = FileManager.default
        if fileManager.fileExists(atPath: sections.courseURL.path) {
            try fileManager.removeItem(at: sections.courseURL)
        }
        try fileManager.copyItem(at: changedCourseCopyURL, to: sections.courseURL)
    }

    /// The class page and Section 1's key are the backup's; the picture is
    /// the live one.
    func assertTheSectionIsTheBackupsAndMediaIsLive(
        _ files: [String: Data], door: String,
        file: StaticString = #filePath, line: UInt = #line
    ) {
        XCTAssertEqual(
            files[SmallSectionBackupFixture.classPagePath], Data(SmallSectionBackupFixture.backedUpClassPage.utf8),
            "from \(door): the class page is the backup's", file: file, line: line
        )
        let outline: String = String(decoding: files["Course Outline.md"] ?? Data(), as: UTF8.self)
        XCTAssertTrue(
            outline.contains("publishForSection1: true"),
            "from \(door): Section 1's key is the backup's; got \(outline)", file: file, line: line
        )
        XCTAssertEqual(
            files["Media/diagram.png"], SmallSectionBackupFixture.liveDiagram,
            "from \(door): Media/diagram.png is the live picture", file: file, line: line
        )
    }

    /// Equal file for file, each difference named.
    static func assertSameFiles(
        _ fromTheSmallBackup: [String: Data], _ fromTheWholeBackup: [String: Data],
        file: StaticString = #filePath, line: UInt = #line
    ) {
        var allPaths: Set<String> = Set(fromTheSmallBackup.keys)
        for path in fromTheWholeBackup.keys {
            allPaths.insert(path)
        }
        for path in allPaths.sorted() {
            XCTAssertEqual(
                fromTheSmallBackup[path], fromTheWholeBackup[path],
                "\(path) differs between the small backup's restore and its whole twin's", file: file, line: line
            )
        }
    }
}

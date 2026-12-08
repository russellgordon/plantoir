import CryptoKit
import XCTest
@testable import QuartzTeachers

/// A whole-course restore through `CourseRestorer.restoreBackup`, the door
/// every whole-course restore goes through (#909). Each test is a fault the
/// old in-place restore reported, or reported as success, measured in the
/// #909 plan's 1.2; each is proven red on the old restore body.
final class CourseRestorerStagedTests: XCTestCase {

    // MARK: - Functions

    @MainActor
    func testAReadOnlyFolderAtTheTopLeavesTheCourseAsItWas() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        XCTAssertEqual(chmod(fixture.courseURL.appendingPathComponent("Concepts").path, 0o555), 0)
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        XCTAssertThrowsError(try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL)) { error in
            XCTAssertEqual(
                error.localizedDescription,
                RestoreWholeCourseWording.leftAsItWasLocked(course: "ICS3U", name: "Concepts") + " " + RestoreWholeCourseWording.unlockIt
            )
        }
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), live, "the old restore emptied the course up to Concepts")
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    @MainActor
    func testALockedFileAtTheTopLeavesTheCourseAsItWas() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        XCTAssertEqual(lchflags(fixture.courseURL.appendingPathComponent("index.md").path, UInt32(UF_IMMUTABLE)), 0)
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        XCTAssertThrowsError(try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), live)
        XCTAssertTrue(RestoreSwap.itemExists(at: fixture.courseURL.appendingPathComponent("course_config.json")),
                      "the course is still in the sidebar")
    }

    @MainActor
    func testALockedPageInsideStillRestoresAndLeavesNothingStaged() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let page: URL = fixture.courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        XCTAssertEqual(lchflags(page.path, UInt32(UF_IMMUTABLE)), 0)
        let liveGit: Data = try Data(contentsOf: fixture.courseURL.appendingPathComponent(".git/HEAD"))

        // As the door runs it, with the course archived first: without an
        // archive the old copy is kept rather than removed (the
        // implementation review's I1), and this is about the removal.
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupWithWhatIsKeptInPlace(liveGit: liveGit))
        XCTAssertEqual(fixture.leftInRestoring(), 0, "the old copy is unlocked on its way out")
        XCTAssertFalse(fixture.somethingWasKept(), "with an archive made first, the old copy is removed, not kept")
    }

    @MainActor
    func testWhatBackupsLeaveOutStaysWhereItIs() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL)
        XCTAssertEqual(
            try String(contentsOf: fixture.courseURL.appendingPathComponent(".git/HEAD"), encoding: .utf8),
            "ref: refs/heads/main\n",
            "the old restore deleted .git, which is in neither the backup nor the archive"
        )
        XCTAssertEqual(try String(contentsOf: fixture.courseURL.appendingPathComponent("index.md"), encoding: .utf8), "BACKUP front page\n")
    }

    @MainActor
    func testARenameRecordSurvivesARestoreLeftAsItWas() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: fixture.courseURL)
        let record: URL = UnitWordRenamer.renameMarkerURL(courseDirectory: fixture.courseURL)
        XCTAssertTrue(RestoreSwap.itemExists(at: record))
        XCTAssertEqual(chmod(fixture.courseURL.appendingPathComponent("section1").path, 0o555), 0)

        XCTAssertThrowsError(try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL))
        XCTAssertTrue(RestoreSwap.itemExists(at: record), "a restore that did not happen must not clear the record of a rename under way")
    }

    @MainActor
    func testASmallBackupIsRefusedUntilItsMediaIsPutBack() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture(smallBackupNoPicturesFound: true)
        defer { fixture.tearDown() }
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        XCTAssertThrowsError(try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL)) { error in
            XCTAssertEqual(
                error.localizedDescription,
                SharedMediaStore.Problem.mediaNotPutBack(fixture.zipURL.lastPathComponent).localizedDescription
            )
        }
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), live, "the old restore deleted Media and said nothing")
    }

    @MainActor
    func testAnArrivalIsStagedBesideTheCourses() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try FileManager.default.removeItem(at: fixture.courseURL)
        var parents: [String] = []
        let hooks: RestoreSwap.Hooks = RestoreSwap.Hooks(
            step: { (_: String) throws in
            },
            move: { (source: URL, destination: URL) throws in
                parents.append(source.deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().lastPathComponent)
                try FileManager.default.moveItem(at: source, to: destination)
            },
            moveBack: { (source: URL, destination: URL) throws in
                try FileManager.default.moveItem(at: source, to: destination)
            },
            flushes: false
        )
        try CourseRestorer.restoreBackup(try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks)
        XCTAssertEqual(parents, ["restoring"], "one move, from courses/.internal/restoring/<id>/backup/")
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupFiles)
    }

    /// The third case: a name backups leave out, found deeper than the top
    /// of the course (`section1/Sample App/.git`), is in neither the backup
    /// nor the archive, so it is kept when the copy set aside is removed.
    /// `.DS_Store` is not: Finder makes it again. MUST FAIL on db38ed112,
    /// which removed the `.git`, the `build` and the `out` with the copy.
    @MainActor
    func testNamesBackupsLeaveOutDeeperThanTheTopAreKept() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let deeper: [String: String] = [
            "section1/Sample App/.git/HEAD": "ref: refs/heads/sample\n",
            "section1/Sample App/build/app.o": "object\n",
            "Concepts/Unit 1/out/result.txt": "output\n",
        ]
        for (path, text) in deeper {
            try WholeCourseFixture.write(text, to: fixture.courseURL.appendingPathComponent(path))
        }
        try WholeCourseFixture.write("finder\n", to: fixture.courseURL.appendingPathComponent("section1/.DS_Store"))
        let liveGit: Data = try Data(contentsOf: fixture.courseURL.appendingPathComponent(".git/HEAD"))

        // As the door runs it, with the course archived first, after every
        // file above, so only their names can make them kept.
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupWithWhatIsKeptInPlace(liveGit: liveGit))
        var expected: [String: Data] = [:]
        for (path, text) in deeper {
            expected[path] = Data(text.utf8)
        }
        XCTAssertEqual(try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "), expected)
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// Round four, INCOMPLETE 1 of the round-three review: a file that
    /// ARRIVES after the zip's scan keeps its old dates (moved, `cp -p`,
    /// Finder's copy, a folder dragged in), so a rule of times alone found
    /// it in neither the archive nor a kept folder. Whether a file is in
    /// the archive is now read from the archive's own listing (path, size,
    /// recorded time). Each arrival below is dated an hour before the
    /// archive, and a page is replaced at its path by another of the same
    /// size and old dates. MUST FAIL on 66f645649, which lost all five.
    @MainActor
    func testFilesThatArriveWithOldDatesAfterTheArchiveAreKept() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        let hourBefore: Date = archive.began.addingTimeInterval(-3_600)
        let outside: URL = fixture.rootURL.appendingPathComponent("Downloads")
        var arrivals: [String: Data] = [:]
        func arrive(_ text: String, at inside: String) throws {
            let source: URL = outside.appendingPathComponent(UUID().uuidString)
            try WholeCourseFixture.write(text, to: source)
            try FileManager.default.setAttributes([.modificationDate: hourBefore, .creationDate: hourBefore], ofItemAtPath: source.path)
            let destination: URL = fixture.courseURL.appendingPathComponent(inside)
            try FileManager.default.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
            // rename(2): over a page that is there, a plain replace, as `mv` does.
            XCTAssertEqual(rename(source.path, destination.path), 0, inside)
            arrivals[inside] = Data(text.utf8)
        }
        try arrive("moved in from Downloads\n", at: "Concepts/Dropped.md")
        try arrive("a handout dragged to the top\n", at: "Handout.md")
        // A folder of old pages moved in whole.
        let folder: URL = outside.appendingPathComponent("Unit 9")
        for index in 1...2 {
            let page: URL = folder.appendingPathComponent("Lesson \(index).md")
            try WholeCourseFixture.write("lesson \(index)\n", to: page)
            try FileManager.default.setAttributes([.modificationDate: hourBefore, .creationDate: hourBefore], ofItemAtPath: page.path)
            arrivals["section1/Unit 9/Lesson \(index).md"] = Data("lesson \(index)\n".utf8)
        }
        try FileManager.default.moveItem(at: folder, to: fixture.courseURL.appendingPathComponent("section1/Unit 9"))
        // The same size as the page it replaces ("LIVE front page\n").
        try arrive("XXXX front page\n", at: "index.md")

        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "), arrivals)
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// Round four: a HIDDEN file changed after the archive began is the
    /// teacher's too (the timetable, Obsidian's settings), kept by the same
    /// rule. MUST FAIL on 66f645649, which left every hidden file out of
    /// the rule (the round-three review: the timetable edit was lost).
    @MainActor
    func testAHiddenFileChangedAfterTheArchiveIsKept() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let timetable: URL = fixture.courseURL.appendingPathComponent(".internal/timetable/section1.json")
        try WholeCourseFixture.write("{\"days\": 4}\n", to: timetable)
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        try WholeCourseFixture.write("{\"days\": 5, \"edited\": true}\n", to: timetable)
        let newer: Date = archive.began.addingTimeInterval(WholeCourseFixture.secondsBeforeTheStart)
        try WholeCourseFixture.date(timetable, changed: newer, made: newer)

        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(
            try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "),
            [".internal/timetable/section1.json": Data("{\"days\": 5, \"edited\": true}\n".utf8)]
        )
    }

    /// The engine's rule at the edge, pinned on purpose (director's
    /// decision, 2026-11-26): a page whose change is dated at EXACTLY the
    /// archive's start, to the millisecond, counts as written after it and
    /// is kept as well. It errs toward keeping a teacher's work: the
    /// archive may hold it too, and nothing is lost. The archive holds
    /// this page at its path, its size and a recorded time within zip's
    /// rounding, so the equal date is the only thing that keeps it.
    @MainActor
    func testAPageChangedAtExactlyTheArchivesStartIsKeptAsWell() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse(changedAtTheStart: ["index.md"])
        let listing: RestoreSwap.ArchiveListing = try XCTUnwrap(RestoreSwap.ArchiveListing.read(archive.url))
        let recorded: Date = try XCTUnwrap(listing.file(at: "index.md")?.recordedTime)
        XCTAssertLessThanOrEqual(abs(recorded.timeIntervalSince(archive.began)), RestoreSwap.zipTimeRoundingSeconds, "held by the listing")
        let changed: Date? = try fixture.courseURL.appendingPathComponent("index.md")
            .resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate
        XCTAssertEqual(changed, archive.began, "changed at exactly the start")

        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(
            try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "),
            ["index.md": Data("LIVE front page\n".utf8)]
        )
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// Round four: whether the old copy is kept whole is decided by the
    /// ENGINE, under its hold, in the step that writes the moves, not by
    /// the door a moment before (the round-three review forced a gap: no
    /// folder at the door, one page in it at the engine, the page lost).
    /// With no archive over a folder that is there, every file is kept.
    /// MUST FAIL on 66f645649, whose engine took the door's word (false).
    @MainActor
    func testTheEngineKeepsTheFolderWholeWhenNoArchiveWasMade() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        var live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        live[".git/HEAD"] = nil

        try WholeCourseRestore.restore(
            fromZipAt: fixture.zipURL, courseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try fixture.keptIn(folderStartingWith: "ICS3U as it was before restoring again "), live)
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// Plantoir's own Obsidian add-ons are left out of an archive on
    /// purpose and put back by the next pass: removed with the old copy,
    /// never kept as files the archive does not hold (12.9 MB a restore).
    @MainActor
    func testAddOnsLeftOutOfTheArchiveOnPurposeAreNotKept() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let addOn: URL = fixture.courseURL.appendingPathComponent(".obsidian/plugins/tikzjax")
        try WholeCourseFixture.write("add-on\n", to: addOn.appendingPathComponent("main.js"))
        try WholeCourseFixture.write("marker\n", to: addOn.appendingPathComponent(ObsidianFigureAddOns.markerName))
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()

        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertFalse(fixture.somethingWasKept(), "nothing kept: the archive holds every other file as it is")
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// An archive whose listing cannot be read holds nothing that is
    /// known: every file of the old copy is kept, none removed.
    @MainActor
    func testAnArchiveThatCannotBeReadKeepsEveryFile() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        var live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        live[".git/HEAD"] = nil
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        try Data("not a zip".utf8).write(to: archive.url)
        XCTAssertNil(RestoreSwap.ArchiveListing.read(archive.url))

        try CourseRestorer.restoreBackup(
            try item(fixture), coursesDirectoryURL: fixture.coursesDirectoryURL, archiveURL: archive.url,
            archiveBegan: archive.began
        )

        XCTAssertEqual(try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "), live)
    }

    /// The listing is read from the central directory: every file's path
    /// inside the course, in Unicode's composed form, with its size.
    @MainActor
    func testTheArchiveListingReadsPathsAndSizes() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let decomposed: String = "Concepts/Cafe\u{0301}.md"
        try WholeCourseFixture.write("accent\n", to: fixture.courseURL.appendingPathComponent(decomposed))
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()

        let listing: RestoreSwap.ArchiveListing = try XCTUnwrap(RestoreSwap.ArchiveListing.read(archive.url))

        XCTAssertEqual(listing.file(at: "index.md")?.size, UInt64("LIVE front page\n".utf8.count))
        XCTAssertEqual(listing.file(at: "Concepts/Caf\u{00E9}.md")?.size, 7, "found in either Unicode form")
        XCTAssertNil(listing.file(at: ".git/HEAD"), "left out by the archive")
        XCTAssertTrue(listing.holdsAnything(at: "section1/All Classes"))
        let recorded: Date = try XCTUnwrap(listing.file(at: "index.md")?.recordedTime)
        let changed: Date = try XCTUnwrap(
            try fixture.courseURL.appendingPathComponent("index.md").resourceValues(forKeys: [.contentModificationDateKey])
                .contentModificationDate
        )
        XCTAssertLessThanOrEqual(abs(recorded.timeIntervalSince(changed)), RestoreSwap.zipTimeRoundingSeconds)
    }

    /// Round four, found measuring on exFAT: `skipDescendants()` after an
    /// entry that is not a folder skips the contents of the NEXT folder the
    /// walk meets, so a link just before a folder hid every file in it. A
    /// link and twenty folders with a page each; whatever order the disk
    /// lists them in, every page is judged (here, with no listing, kept).
    /// MUST FAIL on the mutant `RestoreSwap.skip-after-a-link.swift`
    /// (66f645649's skip after a link) whenever a folder follows the link.
    @MainActor
    func testAWalkAfterALinkStillSeesTheNextFolder() throws {
        let root: URL = FileManager.default.temporaryDirectory.appendingPathComponent("walk-\(UUID().uuidString)")
        let courses: URL = root.appendingPathComponent("courses")
        let aside: URL = courses.appendingPathComponent(".internal/restoring/X/as-it-was")
        defer { try? FileManager.default.removeItem(at: root) }
        try FileManager.default.createDirectory(at: aside, withIntermediateDirectories: true)
        try FileManager.default.createSymbolicLink(at: aside.appendingPathComponent(".merged_output"), withDestinationURL: root)
        var pages: [String] = []
        for index in 0..<20 {
            let page: String = "F\(index)/page.md"
            try WholeCourseFixture.write("page \(index)\n", to: aside.appendingPathComponent(page))
            pages.append(page)
        }
        let context: RestoreSwap.Context = RestoreSwap.Context(
            computer: "here", owner: "me", now: { () -> String in return "" }, stamp: { () -> String in return "2026-11-14_080000" },
            keptInPlace: [], archiveURL: nil,
            checkPayload: { (_: URL) throws in }, putMediaBack: { (_: URL, _: URL, _: URL?) throws in },
            refuseUnlessMediaWasPutBack: { (_: URL) throws in }, beforeTheSwap: { (_: URL) throws in },
            justBeforeTheSwap: { () in }, afterCommit: { () in }, keepingWhatWasReplaced: nil
        )

        let kept: (keptAt: String?, everythingMoved: Bool) = RestoreSwap.keepWhatTheArchiveMayNotHold(
            aside, courseCode: "ICS3U", listing: nil, archiveBegan: nil, leftOutOnPurpose: [],
            coursesDirectoryURL: courses, context: context
        )

        XCTAssertTrue(kept.everythingMoved)
        let folder: URL = courses.appendingPathComponent("_backups/ICS3U/ICS3U not in the archive 2026-11-14_080000")
        for page in pages {
            XCTAssertTrue(RestoreSwap.itemExists(at: folder.appendingPathComponent(page)), page)
        }
    }

    /// The two lists of names a backup leaves out are together exactly
    /// `CourseArchiver.excludedFromArchives`.
    func testTheNamesLeftOutAreTheArchivesNames() {
        var names: Set<String> = Set(RestoreSwap.leftOutNamesKeptAtAnyDepth)
        for name in RestoreSwap.leftOutNamesMadeAgain {
            names.insert(name)
        }
        XCTAssertEqual(names, Set(CourseArchiver.excludedFromArchives))
        XCTAssertEqual(
            RestoreSwap.leftOutNamesKeptAtAnyDepth.count + RestoreSwap.leftOutNamesMadeAgain.count,
            CourseArchiver.excludedFromArchives.count
        )
    }

    /// The walk that unlocks the old copy before removing it never follows
    /// a link (the plan review, M7): a locked file in a folder OUTSIDE the
    /// course, reached through a link in the old copy, stays locked and in
    /// place.
    func testTheUnlockingRemovalNeverFollowsALink() throws {
        let root: URL = FileManager.default.temporaryDirectory.appendingPathComponent("unlock-walk-\(UUID().uuidString)")
        let outside: URL = root.appendingPathComponent("outside")
        let old: URL = root.appendingPathComponent("as-it-was")
        try FileManager.default.createDirectory(at: outside, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: old, withIntermediateDirectories: true)
        let precious: URL = outside.appendingPathComponent("precious.md")
        try Data("keep\n".utf8).write(to: precious)
        XCTAssertEqual(lchflags(precious.path, UInt32(UF_IMMUTABLE)), 0)
        try FileManager.default.createSymbolicLink(at: old.appendingPathComponent("link"), withDestinationURL: outside)
        defer {
            _ = lchflags(precious.path, 0)
            try? FileManager.default.removeItem(at: root)
        }

        XCTAssertTrue(RestoreSwap.removeUnlocking(old))

        var status: stat = stat()
        XCTAssertEqual(lstat(precious.path, &status), 0, "the file behind the link is still there")
        XCTAssertNotEqual(status.st_flags & UInt32(UF_IMMUTABLE), 0, "and still locked")
    }

    /// A working folder reached through a link on purpose: the folder is
    /// named by the link, and a place in it is spelled by the link's target
    /// (as a walk spells it). The place is still found inside, by the
    /// names below the folder (#909, 2026-11-26).
    @MainActor
    func testAPlaceSpelledThroughTheLinkAboveTheFolderIsStillInside() throws {
        let fixture: LinkedWorkingFolder = try LinkedWorkingFolder.make()
        defer { fixture.remove() }
        let realPage: URL = fixture.realCourses.appendingPathComponent("ICS3U/Unit 1/page.md")
        try WholeCourseFixture.write("page\n", to: realPage)

        XCTAssertEqual(RestoreSwap.relative(realPage, to: fixture.linkedCourses), "ICS3U/Unit 1/page.md")
        XCTAssertEqual(RestoreSwap.placeInside(realPage, of: fixture.linkedCourses), "ICS3U/Unit 1/page.md")
        XCTAssertNil(RestoreSwap.placeInside(fixture.outside.appendingPathComponent("elsewhere.md"), of: fixture.linkedCourses))
        XCTAssertNil(RestoreSwap.placeInside(fixture.realCourses, of: fixture.linkedCourses), "the folder itself is not inside")
    }

    /// One walk resolves its folder once: the spelling the first entry
    /// found is remembered, and later entries are compared as text, with
    /// the same answers (the review after the merge, LOW 3). A memo handed
    /// another folder starts again.
    @MainActor
    func testAWalkRemembersTheFoldersSpellingAndGivesTheSameAnswers() throws {
        let fixture: LinkedWorkingFolder = try LinkedWorkingFolder.make()
        defer { fixture.remove() }
        let first: URL = fixture.realCourses.appendingPathComponent("ICS3U/Unit 1/page.md")
        let second: URL = fixture.realCourses.appendingPathComponent("ICS3U/Unit 2/other.md")
        try WholeCourseFixture.write("one\n", to: first)
        try WholeCourseFixture.write("two\n", to: second)
        var spellings: PlaceSpellings = PlaceSpellings()

        XCTAssertEqual(RestoreSwap.placeInside(first, of: fixture.linkedCourses, remembering: &spellings), "ICS3U/Unit 1/page.md")
        XCTAssertEqual(spellings.spellingsOfTheFolder, [RestoreSwap.trimmedPath(fixture.realCourses)], "the spelling found is remembered")
        XCTAssertNotNil(spellings.folderOnDisk, "the folder is resolved once")
        XCTAssertEqual(RestoreSwap.placeInside(second, of: fixture.linkedCourses, remembering: &spellings), "ICS3U/Unit 2/other.md")
        XCTAssertEqual(spellings.spellingsOfTheFolder.count, 1, "the second entry is compared as text")
        XCTAssertNil(RestoreSwap.placeInside(fixture.realCourses, of: fixture.linkedCourses, remembering: &spellings), "the folder itself is not inside")
        XCTAssertNil(
            RestoreSwap.placeInside(fixture.outside.appendingPathComponent("elsewhere.md"), of: fixture.linkedCourses, remembering: &spellings)
        )

        XCTAssertEqual(RestoreSwap.placeInside(first, of: fixture.outside, remembering: &spellings), nil)
        XCTAssertEqual(spellings.spellingsOfTheFolder, [], "another folder starts a new memo")
    }

    /// The walk through a working folder reached by a link keeps every
    /// file the archive does not hold, at its own place, and a link inside
    /// the course is kept as a link: never followed, its target untouched.
    @MainActor
    func testAWalkThroughALinkedWorkingFolderKeepsEachFileAndALinkInsideStaysALink() throws {
        let fixture: LinkedWorkingFolder = try LinkedWorkingFolder.make()
        defer { fixture.remove() }
        let aside: URL = fixture.linkedCourses.appendingPathComponent(".internal/restoring/X/as-it-was")
        try FileManager.default.createDirectory(at: aside, withIntermediateDirectories: true)
        try WholeCourseFixture.write("one\n", to: aside.appendingPathComponent("Unit 1/page.md"))
        try WholeCourseFixture.write("two\n", to: aside.appendingPathComponent("index.md"))
        let target: URL = fixture.outside.appendingPathComponent("Shared")
        try WholeCourseFixture.write("theirs\n", to: target.appendingPathComponent("handout.md"))
        try FileManager.default.createSymbolicLink(at: aside.appendingPathComponent("Shared"), withDestinationURL: target)
        let context: RestoreSwap.Context = RestoreSwap.Context(
            computer: "here", owner: "me", now: { () -> String in return "" }, stamp: { () -> String in return "2026-11-26_080000" },
            keptInPlace: [], archiveURL: nil,
            checkPayload: { (_: URL) throws in }, putMediaBack: { (_: URL, _: URL, _: URL?) throws in },
            refuseUnlessMediaWasPutBack: { (_: URL) throws in }, beforeTheSwap: { (_: URL) throws in },
            justBeforeTheSwap: { () in }, afterCommit: { () in }, keepingWhatWasReplaced: nil
        )

        let kept: (keptAt: String?, everythingMoved: Bool) = RestoreSwap.keepWhatTheArchiveMayNotHold(
            aside, courseCode: "ICS3U", listing: nil, archiveBegan: nil, leftOutOnPurpose: [],
            coursesDirectoryURL: fixture.linkedCourses, context: context
        )

        XCTAssertTrue(kept.everythingMoved)
        XCTAssertEqual(kept.keptAt, "courses/_backups/ICS3U/ICS3U not in the archive 2026-11-26_080000")
        let folder: URL = fixture.realCourses.appendingPathComponent("_backups/ICS3U/ICS3U not in the archive 2026-11-26_080000")
        XCTAssertTrue(RestoreSwap.itemExists(at: folder.appendingPathComponent("Unit 1/page.md")))
        XCTAssertTrue(RestoreSwap.itemExists(at: folder.appendingPathComponent("index.md")))
        var status: stat = stat()
        XCTAssertEqual(lstat(folder.appendingPathComponent("Shared").path, &status), 0, "the link is kept at its own place")
        XCTAssertEqual(status.st_mode & S_IFMT, S_IFLNK, "as a link, not as a copy of what it points at")
        XCTAssertEqual(
            try String(contentsOf: target.appendingPathComponent("handout.md"), encoding: .utf8), "theirs\n",
            "what the link points at is untouched"
        )
        XCTAssertEqual(
            try FileManager.default.destinationOfSymbolicLink(atPath: folder.appendingPathComponent("Shared").path), target.path,
            "and still pointing where it did"
        )
    }

    /// A "not in the archive" folder that nothing could be moved into is
    /// never named (the review after the merge, LOW 2): the files are still
    /// in the set-aside copy, which is kept. One that some reached is named,
    /// and still says the copy must be kept.
    @MainActor
    func testAKeptFolderIsNamedOnlyWhenSomethingReachedIt() throws {
        let root: URL = FileManager.default.temporaryDirectory.appendingPathComponent("kept-named-\(UUID().uuidString)")
        let courses: URL = root.appendingPathComponent("courses")
        let aside: URL = courses.appendingPathComponent(".internal/restoring/X/as-it-was")
        try FileManager.default.createDirectory(at: aside, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }

        let nothingReached: (keptAt: String?, everythingMoved: Bool) = RestoreSwap.keepInANotInTheArchiveFolder(
            ["section2/.git", "section2/build"], from: aside, courseCode: "ICS3U",
            coursesDirectoryURL: courses, stamp: "2026-11-26_080000"
        )
        XCTAssertNil(nothingReached.keptAt, "no folder is named when nothing moved into it")
        XCTAssertFalse(nothingReached.everythingMoved, "so the copy is kept")

        try WholeCourseFixture.write("ref\n", to: aside.appendingPathComponent("section2/.git/HEAD"))
        let someReached: (keptAt: String?, everythingMoved: Bool) = RestoreSwap.keepInANotInTheArchiveFolder(
            ["section2/.git", "section2/build"], from: aside, courseCode: "ICS3U",
            coursesDirectoryURL: courses, stamp: "2026-11-26_090000"
        )
        XCTAssertEqual(someReached.keptAt, "courses/_backups/ICS3U/ICS3U not in the archive 2026-11-26_090000")
        XCTAssertFalse(someReached.everythingMoved, "one could not be moved, so the copy is kept")
        XCTAssertTrue(RestoreSwap.itemExists(
            at: courses.appendingPathComponent("_backups/ICS3U/ICS3U not in the archive 2026-11-26_090000/section2/.git/HEAD")
        ))
    }

    // MARK: - A small backup restores with its pictures (785b-6a)

    /// The course's pages and both pictures come back byte for byte, and
    /// nothing of the mechanism is left in the course. On the base the
    /// restore was refused with `mediaNotPutBack`.
    @MainActor
    func testASmallBackupRestoresWithItsPictures() throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try WholeCourseFixture.write("CHANGED front page\n", to: small.fixture.courseURL.appendingPathComponent("index.md"))
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("Media"))

        let restored: RestoreSwap.Restored = try CourseRestorer.restoreBackup(
            try small.item(), coursesDirectoryURL: small.fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: small.fixture.courseURL), small.courseAsBackedUp)
        XCTAssertEqual(try Data(contentsOf: small.fixture.courseURL.appendingPathComponent("Media/diagram.png")), SmallBackupFixture.diagram)
        XCTAssertEqual(try Data(contentsOf: small.fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png")), SmallBackupFixture.graph)
        XCTAssertFalse(SmallBackupFixture.holdsAMarker(small.fixture.courseURL), "no .plantoir-backup.json in the course")
        XCTAssertEqual(small.fixture.leftInRestoring(), 0)
        XCTAssertEqual(restored.picturesNotPutBack, [])
    }

    /// A guard (green on the base): none found is refused by the existing
    /// guard, naming the backup by its Course and Made columns.
    @MainActor
    func testASmallBackupWithNoPicturesFoundIsRefusedWithNothingChanged() throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        let filesURL: URL = small.store.filesURL
        for name in try FileManager.default.contentsOfDirectory(atPath: filesURL.path) {
            try FileManager.default.removeItem(at: filesURL.appendingPathComponent(name))
        }
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("Media"))
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: small.fixture.courseURL)

        XCTAssertThrowsError(try CourseRestorer.restoreBackup(try small.item(), coursesDirectoryURL: small.fixture.coursesDirectoryURL)) { error in
            XCTAssertEqual(
                error.localizedDescription,
                SharedMediaStore.Problem.mediaNotPutBack(small.zipURL.lastPathComponent).localizedDescription
            )
            XCTAssertFalse(error.localizedDescription.contains("_backup_"), "named by its Course and Made columns")
        }
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: small.fixture.courseURL), live)
        XCTAssertEqual(small.fixture.leftInRestoring(), 0)
    }

    /// Some missing: the restore goes ahead with what was found; the
    /// trail carries the count only.
    @MainActor
    func testSomePicturesMissingGoAheadAndAreHandedBack() throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try FileManager.default.removeItem(at: small.store.fileURL(forChecksum: SmallBackupFixture.checksum(SmallBackupFixture.graph)))
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png"))

        let restored: RestoreSwap.Restored = try CourseRestorer.restoreBackup(
            try small.item(), coursesDirectoryURL: small.fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try Data(contentsOf: small.fixture.courseURL.appendingPathComponent("Media/diagram.png")), SmallBackupFixture.diagram)
        XCTAssertEqual(restored.picturesNotPutBack, ["Media/unit 2/graph.png"])
        let trail: String = small.fixture.trailText()
        XCTAssertTrue(trail.contains("1 of 2 Media files could not be found"), trail)
        XCTAssertFalse(trail.contains("graph"), "no picture's name on the trail")
        XCTAssertFalse(trail.contains("diagram"), "no picture's name on the trail")
    }

    /// The store's shared lock is held through the swap, so no sweep can
    /// take a picture away under the restore, and let go when it returns.
    @MainActor
    func testTheStoreIsHeldUntilTheRestoreEnds() throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        let lockURL: URL = small.store.lockURL
        var heldBeforeTheSwap: Bool = false
        try CourseRestorer.restoreBackup(
            try small.item(), coursesDirectoryURL: small.fixture.coursesDirectoryURL,
            beforeTheSwap: { (_: URL) throws in
                if let sweep = SharedMediaLock.exclusiveIfFree(at: lockURL) {
                    sweep.release()
                } else {
                    heldBeforeTheSwap = true
                }
            }
        )
        XCTAssertTrue(heldBeforeTheSwap, "a sweep could have run during the restore")
        let afterwards: SharedMediaLock? = SharedMediaLock.exclusiveIfFree(at: lockURL)
        XCTAssertNotNil(afterwards, "the store is let go when the restore returns")
        afterwards?.release()
    }

    /// A guard (green on the base): a whole zip never makes the store.
    @MainActor
    func testAWholeZipNeverTouchesTheStore() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let whole: URL = try await CourseArchiver.backingUp(
            courseDirectoryPath: fixture.courseURL.path, code: "ICS3U",
            coursesDirectoryPath: fixture.coursesDirectoryURL.path, for: .teacherPressedBackUp
        )
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        try WholeCourseFixture.write("CHANGED front page\n", to: fixture.courseURL.appendingPathComponent("index.md"))

        try CourseRestorer.restoreBackup(
            try XCTUnwrap(BackupItem.from(fileURL: whole, courseCode: "ICS3U")), coursesDirectoryURL: fixture.coursesDirectoryURL
        )

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), live)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: fixture.coursesDirectoryURL)
        XCTAssertFalse(FileManager.default.fileExists(atPath: store.storeURL.path), "_backups/.shared-media was made")
    }

    // MARK: - Helpers

    @MainActor
    private func item(_ fixture: WholeCourseFixture) throws -> BackupItem {
        return try XCTUnwrap(BackupItem.from(fileURL: fixture.zipURL, courseCode: "ICS3U"))
    }
}

/// A working folder whose course holds two pictures, and a REAL small
/// backup of it (`SharedMediaStore.writeSmallBackup`) in
/// `courses/_backups/ICS3U/` (785b-6a).
@MainActor
struct SmallBackupFixture {

    // MARK: - Stored properties

    static let diagram: Data = SmallBackupFixture.knownBytes(seed: 7, count: 4096)
    static let graph: Data = SmallBackupFixture.knownBytes(seed: 11, count: 3072)
    static let zipName: String = "ICS3U_backup_2026-12-06_101500_menu-section1_shared-media.zip"

    let fixture: WholeCourseFixture
    let store: SharedMediaStore
    let zipURL: URL

    /// The course as it was when backed up, by path, with its bytes.
    let courseAsBackedUp: [String: Data]

    // MARK: - Initializer

    init() throws {
        fixture = try WholeCourseFixture()
        let diagramURL: URL = fixture.courseURL.appendingPathComponent("Media/diagram.png")
        let graphURL: URL = fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png")
        try FileManager.default.createDirectory(at: graphURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try SmallBackupFixture.diagram.write(to: diagramURL)
        try SmallBackupFixture.graph.write(to: graphURL)
        store = SharedMediaStore(coursesDirectoryURL: fixture.coursesDirectoryURL)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: fixture.courseURL, courseCode: "ICS3U", zipName: SmallBackupFixture.zipName,
            rules: CourseArchiver.archiveRules(forFolderAt: fixture.courseURL)
        )
        zipURL = written.zipURL
        courseAsBackedUp = try WholeCourseFixture.snapshot(of: fixture.courseURL)
    }

    // MARK: - Functions

    func item() throws -> BackupItem {
        return try XCTUnwrap(BackupItem.from(fileURL: zipURL, courseCode: "ICS3U"))
    }

    static func knownBytes(seed: UInt8, count: Int) -> Data {
        var bytes: [UInt8] = []
        for index in 0..<count {
            bytes.append(UInt8(truncatingIfNeeded: index &* Int(seed) &+ Int(seed)))
        }
        return Data(bytes)
    }

    static func checksum(_ data: Data) -> String {
        var text: String = ""
        for byte in SHA256.hash(data: data) {
            text += String(format: "%02x", byte)
        }
        return text
    }

    /// Whether a small backup's marker is anywhere inside `folder`.
    static func holdsAMarker(_ folder: URL) -> Bool {
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return false
        }
        for case let path as String in walker {
            if (path as NSString).lastPathComponent == SharedMediaList.nameInsideTheZip {
                return true
            }
        }
        return false
    }
}

/// A working folder reached through a link made on purpose: `real` is the
/// folder in the disk's own spelling (so the temporary folder's `/var`
/// spelling plays no part), and `linked` is a link to it, the name the app
/// is given. `outside` is a folder beside both, outside the working folder.
struct LinkedWorkingFolder {

    // MARK: - Stored properties

    let root: URL
    let realCourses: URL
    let linkedCourses: URL
    let outside: URL

    // MARK: - Functions

    static func make() throws -> LinkedWorkingFolder {
        let made: URL = FileManager.default.temporaryDirectory.appendingPathComponent("linked-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: made, withIntermediateDirectories: true)
        let root: URL = URL(fileURLWithPath: FolderIdentity.canonicalPath(made.path))
        let real: URL = root.appendingPathComponent("real")
        try FileManager.default.createDirectory(at: real.appendingPathComponent("courses"), withIntermediateDirectories: true)
        let linked: URL = root.appendingPathComponent("linked")
        try FileManager.default.createSymbolicLink(at: linked, withDestinationURL: real)
        let outside: URL = root.appendingPathComponent("outside")
        try FileManager.default.createDirectory(at: outside, withIntermediateDirectories: true)
        return LinkedWorkingFolder(
            root: root,
            realCourses: real.appendingPathComponent("courses"),
            linkedCourses: linked.appendingPathComponent("courses"),
            outside: outside
        )
    }

    func remove() {
        try? FileManager.default.removeItem(at: root)
    }
}

extension CourseRestorerStagedTests {

    // MARK: - A section restore whose unpack fails (785b-5b0)

    /// A full disk while a section restore unpacks says the disk ran out of
    /// room, as the whole-course restore says, never that a good backup is
    /// damaged (785b-6 review 1, parked one-line fix).
    @MainActor
    func testASectionUnpackOnAFullDiskSaysTheDiskIsFull() {
        let said: String = CourseRestorer.problemWhenTheUnpackerFails(
            said: "ditto: /tmp/x/ICS3U/section1/a.png: No space left on device\n", courseCode: "ICS3U"
        ).localizedDescription

        XCTAssertEqual(said, RestoreWholeCourseWording.ranOutOfSpace(course: "ICS3U"))
    }

    /// A guard (#785 MP2): a full disk on the unpacker is the disk running
    /// out of room, never the case that says the backup could not be opened.
    @MainActor
    func testAFullDiskOnTheUnpackerIsStillTheDiskRunningOutOfRoom() {
        let problem: CourseRestorer.Problem = CourseRestorer.problemWhenTheUnpackerFails(
            said: "ditto: /tmp/x/ICS3U/section1/a.png: No space left on device\n", courseCode: "ICS3U"
        )

        guard case .courseRanOutOfSpace(let courseCode) = problem else {
            return XCTFail("a full disk gave \(problem)")
        }
        XCTAssertEqual(courseCode, "ICS3U")
    }

    /// A guard, green on the base: any other failure is the unpacker's
    /// reason in Plantoir's words, never its own.
    @MainActor
    func testASectionUnpackThatFailsOtherwiseSaysItIsDamaged() {
        let said: String = CourseRestorer.problemWhenTheUnpackerFails(
            said: "ditto: Couldn't read PKZip signature\n", courseCode: "ICS3U"
        ).localizedDescription

        XCTAssertEqual(said, "The archive could not be opened: \(RestoreSwap.reasonWhenTheUnpackerFails)")
        XCTAssertFalse(said.contains("PKZip"), said)
    }

    /// The unpacker's own words go to the app's log, where support can tell
    /// a damaged zip from a permissions or disk fault (785b-6 review 1, L2),
    /// and to no trail event.
    func testTheUnpackersOwnWordsGoToTheAppLog() throws {
        let testsFolder: URL = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        let appFolder: URL = testsFolder.deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        let restorer: String = try String(
            contentsOf: appFolder.appendingPathComponent("Models/CourseRestorer.swift"), encoding: .utf8
        )
        let appLog: String = try String(
            contentsOf: appFolder.appendingPathComponent("Scripting/AppLog.swift"), encoding: .utf8
        )
        XCTAssertTrue(appLog.contains("static let restore: Logger"), "AppLog has no restore category")
        guard let start = restorer.range(of: "static func problemWhenTheUnpackerFails(") else {
            return XCTFail("CourseRestorer has no problemWhenTheUnpackerFails")
        }
        let body: Substring = restorer[start.upperBound...].prefix(1200)
        XCTAssertTrue(body.contains("AppLog.restore."), "the unpacker's words are not written to the app's log")
        XCTAssertTrue(body.contains("privacy: .private"), "the unpacker's words name a file: private in the log")
        XCTAssertFalse(body.contains("ActivityTrail"), "no trail event for it")
    }
}

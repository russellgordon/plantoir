import XCTest
@testable import QuartzTeachers

/// Classes ▸ Roll Over… (#897 piece B), the two safety rules
/// the implementation review asked for, kept in a class of their own so
/// each can be proven red on the code before the fixes:
///
/// - an Undo Last Change after a deploy never deletes last year's kept
///   marker (the review's I1, its own reproduction);
/// - a rollover whose copy of the course cannot be saved first is refused
///   before anything changes (the director's ruling on the review's I2).
///
/// Only names that existed before the fixes are used here, so this file
/// compiles against either version.
@MainActor
final class RollOverFromTheMenuSafetyTests: XCTestCase {

    // MARK: - Set up and tear down

    override func tearDown() async throws {
        SectionMenuActivity.reset()
        try await super.tearDown()
    }

    // MARK: - An undo after a deploy (I1)

    /// The review's reproduction: a rollover onto a new website, then a
    /// deploy writes a new marker, then Undo Last Change. The new marker is
    /// left alone (it changed since), and last year's kept marker must still
    /// be there. Red before the fix: the kept copy matched its recorded
    /// half and was deleted, leaving only the new marker.
    func testAnUndoAfterADeployNeverDeletesTheKeptMarker() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let folder: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites")
        let marker: URL = folder.appendingPathComponent("section1.json")
        try "{\"site_id\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)

        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        let kept: [String] = RollOverFromTheMenuSafetyTests.keptMarkers(in: folder)
        XCTAssertEqual(kept.count, 1, "the rollover kept last year's marker aside")

        // The deploy that follows names a new website.
        try "{\"site_id\": \"this-year\"}".write(to: marker, atomically: true, encoding: .utf8)

        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(
            RollOverFromTheMenuSafetyTests.keptMarkers(in: folder), kept,
            "Undo Last Change must never delete last year's kept marker"
        )
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "{\"site_id\": \"this-year\"}",
                       "the marker the deploy wrote is left alone")

        // A second press changes neither.
        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(RollOverFromTheMenuSafetyTests.keptMarkers(in: folder), kept)
    }

    /// The same for an outside assistant, whose own undo is still today's
    /// in-memory list (#959): its website entry never deletes last year's
    /// kept record either. FAILED before: the first undo deleted it, the
    /// only record of last year's website.
    func testAnOutsideAssistantsUndoAfterADeployNeverDeletesTheKeptMarker() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .mcp, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let page: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let pageBefore: String = try String(contentsOf: page, encoding: .utf8)
        let folder: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites")
        let marker: URL = folder.appendingPathComponent("section1.json")
        try "{\"site_id\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
        _ = await AssistFixture.run("re_date_classes", with: ["rollover": "yes", "website": "new"], on: made.runner)
        let kept: [String] = RollOverFromTheMenuSafetyTests.keptMarkers(in: folder)
        XCTAssertEqual(kept.count, 1, "the rollover kept last year's marker aside")
        XCTAssertNotEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "the rollover re-dated the page")
        try "{\"site_id\": \"this-year\"}".write(to: marker, atomically: true, encoding: .utf8)

        let changes: Int = made.runner.changeCount
        let first: AssistToolOutcome = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertEqual(RollOverFromTheMenuSafetyTests.keptMarkers(in: folder), kept, "last year's kept marker is never deleted")
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "{\"site_id\": \"this-year\"}",
                       "the marker the deploy wrote is left alone")

        // Round 42 number 13: it gives up on the website and says so, in
        // Edit > Undo's own words, and the next undo puts the dates back.
        // FAILED before: the entry stayed and the dates were never reached.
        XCTAssertEqual(
            first.summary,
            "The new website you deployed is still online, and this section still uses it. The old website was not changed."
        )
        XCTAssertEqual(first.detail, first.summary, "nothing says the change is still on the list")
        XCTAssertEqual(made.runner.changeCount, changes - 1, "the website came off the list")
        XCTAssertNotEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "the dates are the next undo's")
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "the dates came back")
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "{\"site_id\": \"this-year\"}")
        XCTAssertEqual(RollOverFromTheMenuSafetyTests.keptMarkers(in: folder), kept)
    }

    /// #961 through the rollover itself, with no deploy between: the marker
    /// and the links checklist's answers, readable by the teacher alone, go
    /// back so. MUST FAIL with either caller not passing the permissions.
    func testAnOutsideAssistantsUndoPutsTheRolloversFilesBackWithTheirPermissions() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .mcp, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        try "{\"site_id\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
        try UndoFilePermissionsTests.set("600", on: marker)
        try RollOverFromTheMenuTests.writePublishedRecord(in: made.course)
        let answered: URL = LinksChecklistAnswered.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try "{\"offered\": [], \"leftUnticked\": []}\n".write(to: answered, atomically: true, encoding: .utf8)
        try UndoFilePermissionsTests.set("600", on: answered)
        _ = await AssistFixture.run("re_date_classes", with: ["rollover": "yes", "website": "new"], on: made.runner)
        XCTAssertNil(UndoFilePermissionsTests.permissions(of: marker), "the rollover moved the marker")
        XCTAssertNil(UndoFilePermissionsTests.permissions(of: answered), "and removed the answers")
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertEqual(UndoFilePermissionsTests.permissions(of: marker), "600")
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertEqual(UndoFilePermissionsTests.permissions(of: answered), "600")
    }

    /// With no deploy between, one undo puts the marker back where deploying
    /// reads it, and the kept copy is not deleted either.
    func testAnUndoWithNoDeployPutsTheMarkerBackAndKeepsTheCopy() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let folder: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites")
        let marker: URL = folder.appendingPathComponent("section1.json")
        try "{\"site_id\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path))
        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "{\"site_id\": \"last-year\"}")
        XCTAssertEqual(RollOverFromTheMenuSafetyTests.keptMarkers(in: folder).count, 1)
    }

    // MARK: - No copy, no rollover (I2)

    /// The copy cannot be saved: refused with the ruled message (223.1),
    /// and nothing changed (the page, the marker, the undo list). Red before
    /// the fix: the rollover went ahead with no copy and said nothing.
    func testARolloverWithNoCopyIsRefusedBeforeAnythingChanges() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        RollOverFromTheMenuSafetyTests.failEveryCopy(of: made)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        let page: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let pageBefore: String = try String(contentsOf: page, encoding: .utf8)
        let changesBefore: Int = made.runner.changeCount

        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(outcome.backupStopped?.title, "ICS3U could not be backed up, so nothing was changed.", outcome.summary)
        XCTAssertEqual(
            outcome.backupStopped?.sentence, "Make sure your working folder is available and has free space, then try again."
        )
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "no page was re-dated")
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "no marker was moved")
        XCTAssertEqual(made.runner.changeCount, changesBefore)

        // Try Again with a backup that can be saved: one is made, then the
        // section is rolled over.
        var copies: [URL] = []
        made.runner.backUpACourse = { (course: Course, folder: URL, occasion: BackupOccasion) in
            let copy: URL = try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
            copies.append(copy)
            return copy
        }
        made.runner.isTryingAgain = true
        let again: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertNil(again.backupStopped, again.summary)
        XCTAssertEqual(copies.count, 1, "Try Again made no backup")
        XCTAssertNotEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, again.summary)
    }

    /// The same where the dates are already right: refused, the marker and
    /// the published-pages record where they were.
    func testARolloverWithTheDatesAlreadyRightAndNoCopyIsRefused() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        _ = await made.runner.run(call: SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false))
        try RollOverFromTheMenuTests.writePublishedRecord(in: made.course)
        RollOverFromTheMenuSafetyTests.failEveryCopy(of: made)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        let changesBefore: Int = made.runner.changeCount

        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(outcome.backupStopped?.title, "ICS3U could not be backed up, so nothing was changed.", outcome.summary)
        XCTAssertEqual(
            outcome.backupStopped?.sentence, "Make sure your working folder is available and has free space, then try again."
        )
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path))
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: made.course.directoryURL, section: 1), ["Concepts/Worksheet"])
        XCTAssertEqual(made.runner.changeCount, changesBefore)
    }

    // MARK: - Functions

    /// The kept copies of Section 1's marker, by name, sorted.
    static func keptMarkers(in folder: URL) -> [String] {
        let entries: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        var kept: [String] = []
        for entry in entries where entry.hasPrefix("section1.previous-") {
            kept.append(entry)
        }
        kept.sort()
        return kept
    }

    /// Every copy of the course the runner tries to save fails, as on a full disk.
    static func failEveryCopy(of made: AssistFixture.Made) {
        made.runner.backUpACourse = { (course: Course, coursesDirectoryURL: URL, occasion: BackupOccasion) in
            throw NSError(domain: "test", code: 1, userInfo: [NSLocalizedDescriptionKey: "the disk is full"])
        }
    }
}

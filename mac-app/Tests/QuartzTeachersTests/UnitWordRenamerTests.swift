import XCTest
@testable import QuartzTeachers

/// Renaming a course's word for a unit after the course is in use — against
/// real files, because the whole point of the piece is what happens on disk.
@MainActor
final class UnitWordRenamerTests: XCTestCase {

    // MARK: - Fixture

    /// A two-section course, a shared page that links at class pages, and a
    /// page that is nobody's class.
    func makeCourse(word: String? = nil) throws -> (course: Course, coursesURL: URL) {
        let coursesURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("unit-word-\(UUID().uuidString)")
            .appendingPathComponent("courses")
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        for section in [1, 2] {
            try FileManager.default.createDirectory(
                at: courseURL.appendingPathComponent("section\(section)/All Classes"),
                withIntermediateDirectories: true
            )
        }
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("Concepts"), withIntermediateDirectories: true
        )
        var configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1, 2],
            "num_sections": 2,
            "per_section_folders": ["All Classes"],
            "shared_folders": ["Concepts"],
            "per_section_files": [],
        ]
        if let word {
            configuration["unit_word"] = word
        }
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        let loaded: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)

        let term: String = word ?? "Unit"
        try writeClass("\(term) 1, Day 1", section: 1, in: course)
        try writeClass("\(term) 1, Day 2", section: 1, in: course)
        try writeClass("Field Trip", section: 1, in: course)
        try writeClass("\(term) 2, Day 1", section: 2, in: course)
        try """
        ---
        title: All Classes
        ---
        Start at [[\(term) 1, Day 1|the first day]], then ![[\(term) 1, Day 2#Agenda]].
        By the end of \(term) 3 you will have met [[\(term) 2, Day 1]].
        """.write(
            to: courseURL.appendingPathComponent("section1/All Classes/index.md"),
            atomically: true, encoding: .utf8
        )
        try """
        ---
        title: Loops
        ---
        Taught in [[\(term) 1, Day 2]]. See also [[\(term) 2 Test]].
        """.write(
            to: courseURL.appendingPathComponent("Concepts/Loops.md"),
            atomically: true, encoding: .utf8
        )
        return (course: course, coursesURL: coursesURL)
    }

    func writeClass(_ title: String, section: Int, in course: Course) throws {
        let page: String = """
        ---
        title: \(title)
        publish: true
        created: 2026-09-08T07:00:00.000-0400
        ---

        \(title)
        """
        try page.write(
            to: ClassPages.folderURL(forSection: section, in: course).appendingPathComponent(title + ".md"),
            atomically: true, encoding: .utf8
        )
    }

    func text(of relativePath: String, in course: Course) -> String? {
        return try? String(contentsOf: course.directoryURL.appendingPathComponent(relativePath), encoding: .utf8)
    }

    func exists(_ relativePath: String, in course: Course) -> Bool {
        return FileManager.default.fileExists(atPath: course.directoryURL.appendingPathComponent(relativePath).path)
    }

    func backups(in coursesURL: URL) -> [URL] {
        let folder: URL = coursesURL.appendingPathComponent("_backups/ICS3U")
        return (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? []
    }

    // MARK: - What a word may not be

    func testTheIdenticalWordIsUnchangedButACapitalisationChangeIsNot() {
        XCTAssertEqual(UnitWordRenamer.problem(renaming: "Unit", to: "Unit"), UnitWordRenameWording.problemUnchanged)
        XCTAssertEqual(UnitWordRenamer.problem(renaming: "Unit", to: " Unit "), UnitWordRenameWording.problemUnchanged)
        XCTAssertNil(UnitWordRenamer.problem(renaming: "Unit", to: "unit"))
        XCTAssertEqual(UnitWordRenamer.problem(renaming: "Unit", to: "  "), UnitWordRenameWording.problemEmpty)
        XCTAssertNotNil(UnitWordRenamer.problem(renaming: "Unit", to: "Module2"))
        XCTAssertNotNil(UnitWordRenamer.problem(renaming: "Unit", to: "Mod,ule"))
        XCTAssertNil(UnitWordRenamer.problem(renaming: "Unit", to: "Module"))
    }

    // MARK: - The plan

    func testThePlanCountsPagesSectionsAndLinksAndLeavesOtherPagesAlone() throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.canProceed)
        XCTAssertEqual(plan.renames.count, 3)
        XCTAssertEqual(plan.sectionsTouched, [1, 2])
        // Four links point at class pages: the alias, the transclusion, the
        // plain one on the index, and the one on the shared Concepts page.
        // "[[Unit 2 Test]]" is not a class page and does not count.
        XCTAssertEqual(plan.linksToRewrite, 4)
        var froms: [String] = []
        for rename in plan.renames {
            froms.append(rename.from)
        }
        XCTAssertFalse(froms.contains("Field Trip"))
        XCTAssertFalse(froms.contains("index"))
    }

    // MARK: - Carrying it out

    func testRenamingMovesRetitlesRelinksBacksUpAndRecords() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)

        XCTAssertEqual(outcome.pagesRenamed, 3)
        XCTAssertEqual(outcome.linksRewritten, 4)
        XCTAssertTrue(exists("section1/All Classes/Module 1, Day 1.md", in: course))
        XCTAssertTrue(exists("section1/All Classes/Module 1, Day 2.md", in: course))
        XCTAssertTrue(exists("section2/All Classes/Module 2, Day 1.md", in: course))
        XCTAssertFalse(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        XCTAssertTrue(exists("section1/All Classes/Field Trip.md", in: course))

        // The title inside follows the file name.
        let page: String = try XCTUnwrap(text(of: "section1/All Classes/Module 1, Day 1.md", in: course))
        XCTAssertTrue(page.hasPrefix("---\ntitle: Module 1, Day 1\n"), page)

        // Links follow; the alias, the heading and the prose do not change.
        let index: String = try XCTUnwrap(text(of: "section1/All Classes/index.md", in: course))
        XCTAssertTrue(index.contains("[[Module 1, Day 1|the first day]]"), index)
        XCTAssertTrue(index.contains("![[Module 1, Day 2#Agenda]]"), index)
        XCTAssertTrue(index.contains("By the end of Unit 3"), "Prose is the teacher's own and is left alone")
        let shared: String = try XCTUnwrap(text(of: "Concepts/Loops.md", in: course))
        XCTAssertTrue(shared.contains("[[Module 1, Day 2]]"), "A SHARED page's link follows too")
        XCTAssertTrue(shared.contains("[[Unit 2 Test]]"), "A link to a page that is not a class page is left alone")

        // The way back, and the record.
        XCTAssertEqual(backups(in: root).count, 1)
        XCTAssertEqual(outcome.backupURL.lastPathComponent, backups(in: root)[0].lastPathComponent)
        let onDisk: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: course.configFileURL)) as? [String: Any]
        )
        XCTAssertEqual(onDisk["unit_word"] as? String, "Module")
        XCTAssertEqual(course.configuration.unitWord, "Module", "The in-memory configuration follows the disk")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course), "The record is cleared once the settings are written")

        // And the course reads back as a Module course.
        let listed: [ClassPageSummary] = ClassPages.list(forSection: 1, in: course)
        var numbered: Int = 0
        for summary in listed where summary.unitAndDay != nil {
            numbered += 1
        }
        XCTAssertEqual(numbered, 2)
    }

    /// A class page saved with a byte-order mark is retitled like any other:
    /// one settings block, and no mark (#1247, `file-formats.json` → `pageText`).
    func testAClassPageWithAByteOrderMarkIsRetitledInItsOwnSettings() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let pageURL: URL = course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let asItWas: Data = try Data(contentsOf: pageURL)
        try (Data([0xEF, 0xBB, 0xBF]) + asItWas).write(to: pageURL)

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        _ = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)

        let renamedURL: URL = course.directoryURL.appendingPathComponent("section1/All Classes/Module 1, Day 1.md")
        let before: String = try XCTUnwrap(String(data: asItWas, encoding: .utf8))
        let expected: String = before.replacingOccurrences(
            of: "title: Unit 1, Day 1", with: "title: Module 1, Day 1"
        )
        XCTAssertEqual(try Data(contentsOf: renamedURL), Data(expected.utf8))
    }

    /// The operation is its own inverse — which is the undo.
    func testRenamingBackPutsEverythingAsItWas() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let before: String = try XCTUnwrap(text(of: "section1/All Classes/index.md", in: course))

        let there: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        try await UnitWordRenamer.rename(there, in: course, coursesDirectoryURL: root)
        let back: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Module", to: "Unit", in: course)
        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(back, in: course, coursesDirectoryURL: root)

        XCTAssertEqual(outcome.pagesRenamed, 3)
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        XCTAssertEqual(text(of: "section1/All Classes/index.md", in: course), before)
        XCTAssertEqual(course.configuration.unitWord, "Unit")
    }

    func testAChangeOfCapitalisationAloneIsCarriedOut() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "unit", in: course)
        XCTAssertTrue(plan.canProceed, plan.problems.joined(separator: " "))
        XCTAssertEqual(plan.renames.count, 3)
        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
        XCTAssertEqual(outcome.pagesRenamed, 3)

        let listed: [URL] = try FileManager.default.contentsOfDirectory(
            at: course.directoryURL.appendingPathComponent("section1/All Classes"), includingPropertiesForKeys: nil
        )
        var names: [String] = []
        for url in listed {
            names.append(url.lastPathComponent)
        }
        names.sort()
        XCTAssertEqual(names, ["Field Trip.md", "index.md", "unit 1, Day 1.md", "unit 1, Day 2.md"])
        XCTAssertEqual(course.configuration.unitWord, "unit")
        let page: String = try XCTUnwrap(text(of: "section1/All Classes/unit 1, Day 1.md", in: course))
        XCTAssertTrue(page.hasPrefix("---\ntitle: unit 1, Day 1\n"), page)
        // The links follow the new spelling too — the rewriter matches names
        // without regard to case, which is what makes this work at all.
        XCTAssertEqual(outcome.linksRewritten, 4)
        let index: String = try XCTUnwrap(text(of: "section1/All Classes/index.md", in: course))
        XCTAssertTrue(index.contains("[[unit 1, Day 1|the first day]]"), index)
        let shared: String = try XCTUnwrap(text(of: "Concepts/Loops.md", in: course))
        XCTAssertTrue(shared.contains("[[unit 1, Day 2]]"), shared)

        // Run again — as if it had stopped part way — and nothing is moved
        // onto itself.
        let again: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "unit", in: course)
        XCTAssertTrue(again.canProceed, again.problems.joined(separator: " "))
        XCTAssertTrue(again.renames.isEmpty, "Pages already spelled the new way have nothing to move")
        XCTAssertEqual(again.linkMap["unit 1, Day 1"], "unit 1, Day 1")
    }

    // MARK: - Only the stopped rename's own word may finish it

    func testWhileARenameIsUnderWayOnlyItsTargetWordIsAccepted() {
        XCTAssertEqual(
            UnitWordRenamer.problem(renaming: "Unit", to: "Thread", interruptedTarget: "Module"),
            UnitWordRenameWording.problemMustFinishFirst(target: "Module")
        )
        XCTAssertNil(UnitWordRenamer.problem(renaming: "Unit", to: "Module", interruptedTarget: "Module"))
        XCTAssertNil(UnitWordRenamer.problem(renaming: "Unit", to: " Module ", interruptedTarget: "Module"))
    }

    // MARK: - The survey the sheet shows

    func testTheSurveyCountsWhatThePlanWouldRename() throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let survey: UnitWordSurvey = UnitWordRenamer.survey(facts: UnitWordRenamer.facts(for: course))
        XCTAssertEqual(survey.pages, 3)
        XCTAssertEqual(survey.sections, [1, 2])
        XCTAssertEqual(survey.links, 4)
    }

    // MARK: - A record nobody should believe

    func testARecordWithNoPageUnderTheNewWordIsCleared() throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        // As after restoring a pre-rename backup by hand: the record says a
        // rename is under way, and no page shows it.
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: course.directoryURL)
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: UnitWordRenamer.renameMarkerURL(courseDirectory: course.directoryURL).path
        ))
    }

    /// Something appears at a page's new name after the plan was made (a
    /// folder, here): the step is refused whole (#899 U4d-3), so no page is
    /// retitled or moved, the settings keep the old word, and the problem
    /// says the course did not change.
    func testSomethingAtANewNameAfterThePlanChangesNothing() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let first: UnitWordPageRename = plan.renames[0]
        try FileManager.default.createDirectory(at: first.toURL, withIntermediateDirectories: false)
        do {
            try await UnitWordRenamer.carryOut(plan, in: course, backupURL: root)
            XCTFail("a rename onto a folder in the way went ahead")
        } catch {
            let problem: UnitWordRenameProblem? = error as? UnitWordRenameProblem
            XCTAssertEqual(problem?.pagesRenamed, 0)
            XCTAssertEqual(problem?.changedTheCourse, false, "a refused step changes nothing")
        }
        let page: String = try XCTUnwrap(try? String(contentsOf: first.fromURL, encoding: .utf8))
        XCTAssertTrue(page.hasPrefix("---\ntitle: Unit 1, Day 1\n"), "the page was retitled by a step that did not land")
        XCTAssertTrue(exists("section2/All Classes/Unit 2, Day 1.md", in: course))
        XCTAssertEqual(course.configuration.unitWord, "Unit")
    }

    /// A folder the step cannot write in: refused whole, and the course did
    /// NOT change.
    func testAFolderThatCannotBeWrittenRefusesTheWholeRename() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let folder: URL = course.directoryURL.appendingPathComponent("section1/All Classes")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path) }
        do {
            try await UnitWordRenamer.carryOut(plan, in: course, backupURL: root)
            XCTFail("a rename in a folder that cannot be written went ahead")
        } catch {
            let problem: UnitWordRenameProblem? = error as? UnitWordRenameProblem
            XCTAssertEqual(problem?.pagesRenamed, 0)
            XCTAssertEqual(problem?.changedTheCourse, false)
        }
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        XCTAssertTrue(exists("section2/All Classes/Unit 2, Day 1.md", in: course))
        XCTAssertEqual(course.configuration.unitWord, "Unit")
    }

    /// A page whose links cannot be written back: the step is refused whole
    /// (#899 U4d-3, as `SpecialFolderRenamer`'s relink is since U4b), so no
    /// page moves and no link is left pointing at a name that is gone.
    func testALinkPageThatCannotBeWrittenRefusesTheWholeRename() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let shared: URL = course.directoryURL.appendingPathComponent("Concepts")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: shared.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shared.path) }
        do {
            try await UnitWordRenamer.carryOut(plan, in: course, backupURL: root)
            XCTFail("a rename whose link page cannot be written went ahead")
        } catch {
            let problem: UnitWordRenameProblem? = error as? UnitWordRenameProblem
            XCTAssertEqual(problem?.changedTheCourse, false)
        }
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        let index: String = try XCTUnwrap(text(of: "section1/All Classes/index.md", in: course))
        XCTAssertTrue(index.contains("[[Unit 1, Day 1|the first day]]"), index)
        XCTAssertEqual(course.configuration.unitWord, "Unit")
    }

    /// Finishing a rename that stopped during its link pass moves nothing
    /// and rewrites plenty — and the sentence says so.
    func testFinishingARenameStoppedDuringTheLinkPassReportsTheLinks() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        // Every page moved, no link followed, the record still there.
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: course.directoryURL)
        for (section, title) in [(1, "Unit 1, Day 1"), (1, "Unit 1, Day 2"), (2, "Unit 2, Day 1")] {
            let folder: URL = course.directoryURL.appendingPathComponent("section\(section)/All Classes")
            try FileManager.default.moveItem(
                at: folder.appendingPathComponent(title + ".md"),
                to: folder.appendingPathComponent(title.replacingOccurrences(of: "Unit", with: "Module") + ".md")
            )
        }
        XCTAssertEqual(UnitWordRenamer.interruptedRenameTarget(in: course), "Module")
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.renames.isEmpty)
        XCTAssertEqual(plan.linksToRewrite, 4)
        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
        XCTAssertEqual(outcome.pagesRenamed, 0)
        XCTAssertEqual(outcome.linksRewritten, 4)
        let sentence: String = UnitWordRenameWording.doneSentence(from: "Unit", to: "Module", pages: 0, links: 4)
        XCTAssertTrue(sentence.contains(UnitWordRenameWording.doneLinks(count: 4)), sentence)
        XCTAssertTrue(sentence.contains(UnitWordRenameWording.donePublish), sentence)
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
    }

    // MARK: - Which records are believed

    /// The tell for a moved page is being SPELLED the new way. Right for the
    /// four shapes a pair of words can take.
    func testARecordIsBelievedOnlyWhenAPageIsSpelledTheNewWay() throws {
        // An old word that is a prefix of the new one: "Units 1, Day 1" begins
        // with "Unit", and must still count as moved.
        do {
            let (course, root) = try makeCourse()
            defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
            try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Units", courseDirectory: course.directoryURL)
            let folder: URL = course.directoryURL.appendingPathComponent("section1/All Classes")
            try FileManager.default.moveItem(
                at: folder.appendingPathComponent("Unit 1, Day 1.md"), to: folder.appendingPathComponent("Units 1, Day 1.md")
            )
            XCTAssertEqual(UnitWordRenamer.interruptedRenameTarget(in: course), "Units")
        }
        // A change of capitalisation: "Unit 1, Day 1" parses under "unit" but
        // is not spelled that way, so an unmoved course clears the record…
        do {
            let (course, root) = try makeCourse()
            defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
            try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "unit", courseDirectory: course.directoryURL)
            XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
        }
        // …and a course with one page moved keeps it.
        do {
            let (course, root) = try makeCourse()
            defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
            try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "unit", courseDirectory: course.directoryURL)
            let folder: URL = course.directoryURL.appendingPathComponent("section1/All Classes")
            try FileManager.default.moveItem(
                at: folder.appendingPathComponent("Unit 1, Day 1.md"), to: folder.appendingPathComponent("unit 1, Day 1.md")
            )
            XCTAssertEqual(UnitWordRenamer.interruptedRenameTarget(in: course), "unit")
        }
        // A new word that is a prefix of the old: nothing moved, nothing believed.
        do {
            let (course, root) = try makeCourse(word: "Units")
            defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
            try UnitWordRenamer.recordRenameStarting(from: "Units", to: "Unit", courseDirectory: course.directoryURL)
            XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
        }
    }

    /// Restoring a backup puts the pages back and takes the record with them.
    func testRestoringABackupClearsTheRecordOfARenameUnderWay() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let backupURL: URL = try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: root, for: .teacherPressedBackUp)
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: course.directoryURL)
        let folder: URL = course.directoryURL.appendingPathComponent("section1/All Classes")
        try FileManager.default.moveItem(
            at: folder.appendingPathComponent("Unit 1, Day 1.md"), to: folder.appendingPathComponent("Module 1, Day 1.md")
        )
        XCTAssertEqual(UnitWordRenamer.interruptedRenameTarget(in: course), "Module")

        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))
        try CourseRestorer.restoreBackup(item, coursesDirectoryURL: root)
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: UnitWordRenamer.renameMarkerURL(courseDirectory: course.directoryURL).path
        ))
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
    }

    // MARK: - What refuses it

    func testAPageAlreadyInTheWayRefusesTheWholeRenameAndTouchesNothing() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        try writeClass("Module 1, Day 2", section: 1, in: course)

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertFalse(plan.canProceed)
        XCTAssertTrue(plan.renames.isEmpty, "A refused plan lists no renames, so it cannot be carried out by accident")
        XCTAssertEqual(
            plan.problems,
            [UnitWordRenameWording.problemPageInTheWay(courseCode: "ICS3U", sectionNumber: 1, name: "Module 1, Day 2")]
        )
        do {
            try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
            XCTFail("A refused plan must not be carried out")
        } catch {
        }
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course))
        XCTAssertEqual(backups(in: root).count, 0, "Nothing was backed up because nothing was about to change")
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
    }

    func testAPageThatCannotBeReadRefusesEverythingBeforeAnythingMoves() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        let locked: URL = course.directoryURL.appendingPathComponent("section2/All Classes/Unit 2, Day 1.md")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: locked.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: locked.path) }

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.canProceed)
        do {
            try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
            XCTFail("A page that cannot be read must stop the rename")
        } catch {
            XCTAssertEqual(
                error.localizedDescription,
                UnitWordRenameWording.problemPageUnreadable(courseCode: "ICS3U", sectionNumber: 2, name: "Unit 2, Day 1")
            )
        }
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md", in: course), "Section 1 was not renamed while section 2 could not be")
        XCTAssertEqual(backups(in: root).count, 0)
        XCTAssertEqual(course.configuration.unitWord, "Unit")
    }

    // MARK: - A course with nothing to rename

    func testACourseWithNoClassPagesOnlyChangesItsSettings() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        for name in ["section1/All Classes/Unit 1, Day 1.md", "section1/All Classes/Unit 1, Day 2.md", "section2/All Classes/Unit 2, Day 1.md"] {
            try FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(name))
        }

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.canProceed)
        XCTAssertEqual(plan.renames.count, 0)
        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
        XCTAssertEqual(outcome.pagesRenamed, 0)
        XCTAssertEqual(course.configuration.unitWord, "Module")
        XCTAssertEqual(
            UnitWordRenameWording.doneSentence(from: "Unit", to: "Module", pages: 0, links: 0),
            UnitWordRenameWording.done(from: "Unit", to: "Module") + " " + UnitWordRenameWording.donePagesNone
            + " " + UnitWordRenameWording.doneBackup
        )
    }

    // MARK: - A rename that stopped part way

    func testAnInterruptedRenameIsRecognisedAndFinishedByRunningItAgain() async throws {
        let (course, root) = try makeCourse()
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }

        // As if the first page had moved and then the app quit: the record is
        // there, one page is under the new word, the settings say the old one
        // and a link still points at the old name.
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: course.directoryURL)
        try FileManager.default.moveItem(
            at: course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md"),
            to: course.directoryURL.appendingPathComponent("section1/All Classes/Module 1, Day 1.md")
        )
        XCTAssertEqual(UnitWordRenamer.interruptedRenameTarget(in: course), "Module")

        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.canProceed)
        XCTAssertEqual(plan.renames.count, 2, "The page already moved is not planned again")
        XCTAssertEqual(plan.linkMap["Unit 1, Day 1"], "Module 1, Day 1", "…but links to its old name are still followed")
        XCTAssertEqual(plan.linksToRewrite, 4)

        let outcome: UnitWordRenameOutcome = try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: root)
        XCTAssertEqual(outcome.pagesRenamed, 2)
        XCTAssertEqual(outcome.linksRewritten, 4)
        let index: String = try XCTUnwrap(text(of: "section1/All Classes/index.md", in: course))
        XCTAssertTrue(index.contains("[[Module 1, Day 1|the first day]]"), index)
        XCTAssertEqual(course.configuration.unitWord, "Module")
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
    }

    func testAStaleRecordIsClearedRatherThanBelieved() throws {
        let (course, root) = try makeCourse(word: "Module")
        defer { try? FileManager.default.removeItem(at: root.deletingLastPathComponent()) }
        // The settings were written and only the clearing failed.
        try UnitWordRenamer.recordRenameStarting(from: "Unit", to: "Module", courseDirectory: course.directoryURL)
        XCTAssertNil(UnitWordRenamer.interruptedRenameTarget(in: course))
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: UnitWordRenamer.renameMarkerURL(courseDirectory: course.directoryURL).path
        ))
    }
    /// The activity record's line when the step was left part way (ruled
    /// 2026-12-12, round 8): "may have stopped part way", never a count of
    /// class pages, which the door cannot know.
    func testTheStoppedLineSaysItMayHaveStoppedPartWay() {
        let line: String = UnitWordRenamer.stoppedLine(
            courseCode: "ICS3U", from: "Unit", to: "Module",
            backupName: "ICS3U 2026-12-12 10.30.zip", sentence: "The disk is full."
        )
        XCTAssertEqual(
            line,
            "started renaming the word for a unit in ICS3U from Unit to Module and may have stopped part way"
            + " (backup ICS3U 2026-12-12 10.30.zip) — The disk is full."
        )
    }
}

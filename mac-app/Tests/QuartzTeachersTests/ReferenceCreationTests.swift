import CryptoKit
import XCTest
@testable import QuartzTeachers

/// Runs `contracts/shared-rules.json` → `referenceCourses.creating` and
/// `referenceCourses.importing.zips` (#572): a course made straight onto the
/// Reference Courses shelf from the New Course wizard, and a backup or
/// archive zip imported for reference, both beside a LIVE course of the same
/// code that no step may touch.
///
/// Every case is data from the contract. Setup itself is not run here (it
/// needs the website builder, and `scripts/test_setup_course_reference_staging.py`
/// drives the real one); a case's run is stood in for by writing what setup
/// writes into the staging folder, and the two halves of the act on either
/// side of it are the real ones.
@MainActor
final class ReferenceCreationTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")
    var workingFolderURL: URL = URL(fileURLWithPath: "/")
    var coursesDirectoryURL: URL = URL(fileURLWithPath: "/")

    // MARK: - Setting up

    /// A throwaway working folder holding a LIVE ICS3U, and a trail of its
    /// own. Nothing here touches the real home folder.
    func prepareWorkingFolder() throws {
        rootURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("reference-creation-\(UUID().uuidString)")
        workingFolderURL = rootURL.appendingPathComponent("workspace")
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses")
        let live: URL = coursesDirectoryURL.appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(
            at: live.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        try Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"deploy_target\": \"cloudflare_pages\"}\n".utf8)
            .write(to: live.appendingPathComponent("course_config.json"))
        try Data("---\ntitle: Live\npublish: true\n---\nTaught this year.\n".utf8)
            .write(to: live.appendingPathComponent("section1").appendingPathComponent("index.md"))

        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        let root: URL = rootURL
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousStore
                ReferenceLock.clearLock(at: root)
            }
            try? FileManager.default.removeItem(at: root)
        }
    }

    // MARK: - Wording

    func testTheSentencesAreTheContracts() throws {
        let wording: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.creatingRules()["wording"] as? [String: Any]
        )
        XCTAssertEqual(ReferenceCreationWording.toggleLabel, wording["toggleLabel"] as? String)
        XCTAssertEqual(ReferenceCreationWording.toggleCaption, wording["toggleCaption"] as? String)
        XCTAssertEqual(
            ReferenceCreationWording.noReadyMadePages(code: "{code}"), wording["noReadyMadePages"] as? String
        )
        XCTAssertEqual(
            ReferenceCreationWording.offerUnderTheRefusal(code: "{code}"), wording["offerUnderTheRefusal"] as? String
        )
        XCTAssertEqual(ReferenceCreationWording.offerButton, wording["offerButton"] as? String)
        XCTAssertEqual(ReferenceCreationWording.createButton, wording["createButton"] as? String)
        XCTAssertEqual(ReferenceCreationWording.creatingTitle, wording["creatingTitle"] as? String)
        XCTAssertEqual(
            ReferenceCreationWording.couldNotBeMade(code: "{code}"), wording["couldNotBeMade"] as? String
        )
        XCTAssertEqual(
            ReferenceCreationWording.pagesDidNotLand(code: "{code}"), wording["pagesDidNotLand"] as? String
        )
        XCTAssertEqual(ReferenceCreationWording.stopped, wording["stopped"] as? String)
        XCTAssertEqual(
            ReferenceCreationWording.newReferenceCourseMenuItem, wording["newReferenceCourseMenuItem"] as? String
        )

        let importWording: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.referenceRules(["importing", "wording"])
        )
        XCTAssertEqual(
            ReferenceImportWording.zipCouldNotBeOpened(zip: "{zip}"), importWording["zipCouldNotBeOpened"] as? String
        )
        XCTAssertEqual(
            ReferenceImportWording.zipIsNotSafeToOpen(zip: "{zip}"), importWording["zipIsNotSafeToOpen"] as? String
        )
        XCTAssertEqual(
            ReferenceImportWording.zipHoldsNoCourse(zip: "{zip}"), importWording["zipHoldsNoCourse"] as? String
        )
        XCTAssertEqual(
            ReferenceImportWording.zipHoldsSeveralCourses(zip: "{zip}"),
            importWording["zipHoldsSeveralCourses"] as? String
        )
        XCTAssertEqual(
            ReferenceImportWording.zipIsFarLargerThanACourse(zip: "{zip}"),
            importWording["zipIsFarLargerThanACourse"] as? String
        )
        XCTAssertEqual(
            ReferenceImportWording.zipNeedsMoreRoom(zip: "{zip}"),
            importWording["zipNeedsMoreRoom"] as? String
        )
        XCTAssertEqual(ReferenceImportWording.chooserMessage, importWording["chooserMessage"] as? String)
        XCTAssertEqual(
            ReferenceImportWording.importForReferenceMenuItem, importWording["importForReferenceMenuItem"] as? String
        )
        XCTAssertEqual(ReferenceImportWording.explanation, importWording["explanation"] as? String)
        XCTAssertEqual(ReferenceCreationWording.noCode, wording["noCode"] as? String)
    }

    /// The marker setup prints is the one this side looks for.
    func testThePagesMarkerIsTheOneSetupPrints() throws {
        let setupURL: URL = ReferenceCreationTests.repositoryURL()
            .appendingPathComponent("scripts/setup_course.py")
        let setup: String = try String(contentsOf: setupURL, encoding: .utf8)
        XCTAssertTrue(
            setup.contains("📖 \(ReferenceCreation.pagesInstalledMarker): "),
            "setup_course.py no longer prints the line ReferenceCreation.pagesLanded reads."
        )
    }

    // MARK: - When the choice is offered

    func testWhenTheChoiceIsOffered() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.creatingRules()["whenOffered"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "The contract's cases did not load.")
        for testCase in cases {
            let offered: ReferenceChoice = ReferenceChoice.offered(
                code: try XCTUnwrap(testCase["code"] as? String),
                hasReadyMadePages: try XCTUnwrap(testCase["hasReadyMadePages"] as? Bool),
                isClub: try XCTUnwrap(testCase["isClub"] as? Bool),
                takenByACourseHere: try XCTUnwrap(testCase["takenByACourseHere"] as? Bool),
                keepsForReference: try XCTUnwrap(testCase["keepsForReference"] as? Bool),
                cameForReference: try XCTUnwrap(testCase["cameForReference"] as? Bool)
            )
            XCTAssertEqual(
                ReferenceCreationTests.name(of: offered), testCase["expect"] as? String,
                "whenOffered: \(testCase)"
            )
        }
    }

    // MARK: - The Group picker (#572, third piece)

    /// A course the wizard put in a group the teacher made lands in it: the
    /// placement is written before the course is visible, the shelf rule is
    /// asked of that group and not of the year, and the trail line names it.
    func testTheWizardPutsTheCourseInTheChosenGroup() throws {
        try prepareWorkingFolder()
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        let shelfURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        try Data((
            "{\"version\": 1, \"groups\": [{\"id\": \"g-00000001\", \"name\": \"From colleagues\"}], "
            + "\"placements\": {\"ICS3U-2026\": \"g-gone0000\"}}"
        ).utf8).write(to: shelfURL)
        // An ICS3U already in 2026–27's year group does not stand in the way
        // of one going into From colleagues.
        let shelved: [ReferenceCourseRule.Shelved] = [
            ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2026, folderName: "ICS3U-2026-OLD"),
        ]
        XCTAssertNil(ReferenceCourseRule.takenName(placing: "ICS3U", in: .made("g-00000001"), among: shelved))
        let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U"], shelved: shelved,
            madeGroupID: "g-00000001"
        )
        XCTAssertEqual(prepared.madeGroupName, "From colleagues")
        try ReferenceCreationTests.writeWhatSetupWrites(into: prepared.stagingURL, withPages: true)
        let made: ReferenceCopier.Made = try ReferenceCreation.finish(
            prepared, setupSucceeded: true, wasStopped: false,
            transcript: "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page"
        )
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(
            inCoursesDirectory: coursesDirectoryURL
        ).arrangement
        XCTAssertEqual(arrangement.placements[made.folderName], "g-00000001")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains(", in the group \"From colleagues\""), trail)

        // "Its school year": the same folder name, freed and made again,
        // carries no group (plan review H2).
        XCTAssertTrue(ReferenceStaging.remove(at: coursesDirectoryURL.appendingPathComponent(made.folderName)))
        let again: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U"], shelved: []
        )
        XCTAssertEqual(again.folderName, made.folderName)
        try ReferenceCreationTests.writeWhatSetupWrites(into: again.stagingURL, withPages: true)
        _ = try ReferenceCreation.finish(
            again, setupSucceeded: true, wasStopped: false,
            transcript: "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page"
        )
        let after: ReferenceShelf.Arrangement = ReferenceShelfStore.read(
            inCoursesDirectory: coursesDirectoryURL
        ).arrangement
        XCTAssertNil(after.placements[again.folderName], "A freed folder name kept the old course's group.")
    }

    // MARK: - The code check

    func testTheCodeCheck() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.creatingRules()["codeCheck"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "The contract's cases did not load.")
        for testCase in cases {
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            let existing: [String] = try XCTUnwrap(testCase["existingFolderNames"] as? [String])
            let keeps: Bool = try XCTUnwrap(testCase["keepsForReference"] as? Bool)
            let year: Int? = testCase["schoolYear"] as? Int
            var shelved: [ReferenceCourseRule.Shelved] = []
            for entry in try XCTUnwrap(testCase["shelved"] as? [[String: Any]]) {
                shelved.append(ReferenceCourseRule.Shelved(
                    displayCode: try XCTUnwrap(entry["displayCode"] as? String),
                    schoolYear: entry["schoolYear"] as? Int,
                    folderName: try XCTUnwrap(entry["folderName"] as? String)
                ))
            }
            let problem: String? = ReferenceCreation.courseCodeProblem(
                typed: typed,
                existingFolderNames: existing,
                keepsForReference: keeps
            )
            let taken: ReferenceCourseRule.TakenName? = ReferenceCourseRule.takenName(
                placing: typed, in: ReferenceShelf.Place.forYear(year), among: shelved
            )
            XCTAssertEqual(taken != nil, (testCase["asks"] as? Bool) ?? false, "codeCheck asks: \(testCase)")
            let code: String = CourseCodeRule.normalized(typed)
            var expected: String?
            switch testCase["expect"] as? String {
            case "alreadyTaken":
                expected = CourseCodeRule.Trouble.alreadyTaken(code).sentence
            case "keptForPlantoir":
                expected = CourseCodeRule.Trouble.keptForPlantoir(code).sentence
            case "charactersThatAreNotAllowed":
                expected = CourseCodeRule.Trouble.charactersThatAreNotAllowed.sentence
            default:
                expected = nil
            }
            XCTAssertEqual(problem, expected, "codeCheck: \(testCase)")
            if let folderName = testCase["folderName"] as? String {
                XCTAssertEqual(
                    ReferenceCourseRule.proposedFolderName(forCode: code, schoolYear: year, existingFolderNames: existing),
                    folderName
                )
            }
        }
    }

    // MARK: - The settings written before setup runs

    /// #899 night-5: another window is making the same reference course.
    /// This one lands as the next free folder name; its settings keep the
    /// real code; nothing is refused.
    func testASecondReferenceCourseOfTheSameNameLandsAsTheNextName() throws {
        try prepareWorkingFolder()
        let plain: String = ReferenceCourseRule.proposedFolderName(
            forCode: "ICS3U", schoolYear: 2026, existingFolderNames: ["ICS3U"]
        )
        XCTAssertEqual(ReferenceStaging.claim(plain, inCoursesDirectory: coursesDirectoryURL), .claimed)
        defer {
            ReferenceStaging.giveBack(plain, inCoursesDirectory: coursesDirectoryURL)
        }
        let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U"], shelved: []
        )
        XCTAssertEqual(prepared.folderName, plain + " 2")
        XCTAssertEqual(prepared.displayCode, "ICS3U")
        try ReferenceCreationTests.writeWhatSetupWrites(into: prepared.stagingURL, withPages: true)
        let made: ReferenceCopier.Made = try ReferenceCreation.finish(
            prepared, setupSucceeded: true, wasStopped: false,
            transcript: "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page"
        )
        XCTAssertEqual(made.folderName, plain + " 2")
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: coursesDirectoryURL.appendingPathComponent(plain + " 2").appendingPathComponent("course_config.json")
        )
        XCTAssertEqual(configuration.courseCode, "ICS3U", "the course's code changed with its folder name")
    }

    /// Round 6 Q1: a reference course made in the wizard to replace one on
    /// the shelf, while another window is already replacing that course, is
    /// refused with the sentence that says so, and nothing is left behind.
    func testAReplaceThatMeetsAnotherReplaceSaysSo() throws {
        try prepareWorkingFolder()
        let shelved: [ReferenceCourseRule.Shelved] = [
            ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2026, folderName: "ICS3U-2026"),
        ]
        XCTAssertEqual(ReferenceStaging.claim("ICS3U-2026", inCoursesDirectory: coursesDirectoryURL), .claimed)
        defer {
            ReferenceStaging.giveBack("ICS3U-2026", inCoursesDirectory: coursesDirectoryURL)
        }
        XCTAssertThrowsError(try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U"],
            schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL,
            existingFolderNames: ["ICS3U", "ICS3U-2026"],
            shelved: shelved,
            answer: .replace(folderName: "ICS3U-2026")
        )) { error in
            XCTAssertEqual(error.localizedDescription, ReferenceReplaceWording.alreadyBeingReplaced(folder: "ICS3U-2026"))
        }
    }

    func testTheSettingsWrittenBeforeSetupRuns() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.creatingRules()["settingsWritten"] as? [String: Any]
        )
        let wizard: [String: Any] = [
            "course_code": "ICS3U",
            "section_numbers": [1, 2],
            "prepopulate_example_content": false,
            "use_skeleton": true,
            "deploy_target": "cloudflare_pages",
            "deploy_folder_path": "/somewhere",
            "additional_deploy_targets": [["type": "netlify"]],
            "custom_domains": ["section1": "class.example.org"],
        ]
        let settings: CourseConfiguration = ReferenceCreation.referenceSettings(wizard, schoolYear: 2026)
        let expected: [String: Any] = try XCTUnwrap(rules["expectKeys"] as? [String: Any])
        for (key, value) in expected {
            let written: Any? = settings.values[key]
            XCTAssertNotNil(written, "\(key) was not written")
            if let flag = value as? Bool, CFGetTypeID(value as CFTypeRef) == CFBooleanGetTypeID() {
                XCTAssertEqual(written as? Bool, flag, key)
            } else if let number = value as? Int {
                XCTAssertEqual(written as? Int, number, key)
            } else if let text = value as? String {
                XCTAssertEqual(written as? String, text, key)
            }
        }
        for key in try XCTUnwrap(rules["absentKeys"] as? [String]) {
            XCTAssertNil(settings.values[key], "\(key) should not be written")
        }
        let other: CourseConfiguration = ReferenceCreation.referenceSettings(wizard, schoolYear: nil)
        XCTAssertNil(other.values["reference_school_year"], "Other writes no year")
    }

    // MARK: - The act, end to end on either side of setup

    func testEveryWayTheActEnds() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try ReferenceCreationTests.creatingRules()["sequence"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4, "The contract's cases did not load.")
        for testCase in cases {
            try prepareWorkingFolder()
            let liveURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U")
            let liveBefore: [String: String] = try ReferenceCreationTests.digest(of: liveURL)
            let shelvedBefore: [ReferenceCourseRule.Shelved] = [
                ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2025, folderName: "ICS3U-2025"),
            ]

            let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
                configuration: ["course_code": "ics3u", "section_numbers": [1, 2], "deploy_target": "cloudflare_pages"],
                schoolYear: 2026,
                coursesDirectoryURL: coursesDirectoryURL,
                existingFolderNames: ["ICS3U"],
                shelved: shelvedBefore
            )
            XCTAssertEqual(prepared.folderName, "ICS3U-2026")
            XCTAssertEqual(prepared.stagingName, ReferenceStaging.stagingName(for: "ICS3U-2026"))
            let staged: CourseConfiguration = try CourseConfiguration(
                contentsOf: prepared.stagingURL.appendingPathComponent("course_config.json")
            )
            XCTAssertTrue(staged.keptForReference, "The marker is written before setup runs.")
            XCTAssertTrue(
                ReferenceStaging.claimedStagingKeys.contains(
                    ReferenceStaging.claimKey(for: "ICS3U-2026", inCoursesDirectory: coursesDirectoryURL)
                ),
                "The staging folder is claimed for the length of the run."
            )

            let setup: String = try XCTUnwrap(testCase["setup"] as? String)
            var transcript: String = ""
            if setup == "succeeded" || setup == "succeededWithoutPages" {
                try ReferenceCreationTests.writeWhatSetupWrites(
                    into: prepared.stagingURL, withPages: setup == "succeeded"
                )
                if setup == "succeeded" {
                    transcript = "📖 Example content installed: 3 pages.\n✅ Course 'ICS3U' set up successfully"
                } else {
                    transcript = "✅ Course 'ICS3U' set up successfully"
                }
            }

            let expect: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            var said: String?
            do {
                let made: ReferenceCopier.Made = try ReferenceCreation.finish(
                    prepared,
                    setupSucceeded: setup == "succeeded" || setup == "succeededWithoutPages",
                    wasStopped: setup == "stopped",
                    transcript: transcript
                )
                XCTAssertEqual(made.folderName, "ICS3U-2026")
                XCTAssertEqual(made.displayCode, "ICS3U")
                XCTAssertEqual(made.schoolYear, 2026)
            } catch {
                said = error.localizedDescription
            }

            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let finalURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2026")
            let onTheShelf: Bool = try XCTUnwrap(expect["onTheShelf"] as? Bool)
            XCTAssertEqual(FileManager.default.fileExists(atPath: finalURL.path), onTheShelf, name)
            XCTAssertFalse(
                FileManager.default.fileExists(atPath: prepared.stagingURL.path),
                "\(name): the staging folder was left behind."
            )
            XCTAssertFalse(
                ReferenceStaging.claimedStagingKeys.contains(
                    ReferenceStaging.claimKey(for: "ICS3U-2026", inCoursesDirectory: coursesDirectoryURL)
                ),
                "\(name): the claim was not given back."
            )
            let lease: URL = ReferenceStaging.activityDirectory(inCoursesDirectory: coursesDirectoryURL)
                .appendingPathComponent(ReferenceStaging.leaseName(for: "ICS3U-2026"))
            XCTAssertFalse(FileManager.default.fileExists(atPath: lease.path), "\(name): the lease was left.")
            XCTAssertEqual(
                try ReferenceCreationTests.digest(of: liveURL), liveBefore,
                "\(name): the live ICS3U was changed."
            )

            switch expect["said"] as? String {
            case "couldNotBeMade":
                XCTAssertEqual(said, ReferenceCreationWording.couldNotBeMade(code: "ICS3U"), name)
            case "pagesDidNotLand":
                XCTAssertEqual(said, ReferenceCreationWording.pagesDidNotLand(code: "ICS3U"), name)
            case "stopped":
                XCTAssertEqual(said, ReferenceCreationWording.stopped, name)
            default:
                XCTAssertNil(said, name)
            }

            if onTheShelf {
                let settings: CourseConfiguration = try CourseConfiguration(
                    contentsOf: finalURL.appendingPathComponent("course_config.json")
                )
                XCTAssertTrue(settings.keptForReference, "\(name): not marked.")
                XCTAssertEqual(settings.referenceSchoolYear, 2026)
                XCTAssertEqual(settings.values["deploy_target"] as? String, "local_folder")
                XCTAssertEqual(settings.values["course_code"] as? String, "ICS3U")
                let page: URL = finalURL.appendingPathComponent("Lessons").appendingPathComponent("Variables.md")
                XCTAssertTrue(ReferenceLock.isLocked(page), "\(name): the pages are not locked.")
            }

            // The trail keeps the line, not the event's name; each event's
            // line opens in its own words.
            let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
            let event: String = try XCTUnwrap(expect["trail"] as? String)
            var opening: String = "could not create ICS3U for reference as ICS3U-2026"
            if event == ActivityTrail.Event.courseCreatedForReference.rawValue {
                opening = "· created ICS3U for reference as ICS3U-2026 — 2026–27, 2 sections"
            } else {
                XCTAssertEqual(event, ActivityTrail.Event.courseCouldNotBeCreatedForReference.rawValue)
            }
            XCTAssertTrue(trail.contains(opening), "\(name): no '\(event)' line on the trail: \(trail)")
            if let said {
                XCTAssertTrue(trail.contains(said), "\(name): the trail line does not carry the sentence.")
            }
        }
    }

    /// The shelf rule refuses at the act as well as in the caption, and the
    /// refusal leaves nothing behind but a line.
    func testTheShelfRuleRefusesAtTheAct() throws {
        try prepareWorkingFolder()
        let shelved: [ReferenceCourseRule.Shelved] = [
            ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2026, folderName: "ICS3U-2026"),
        ]
        XCTAssertThrowsError(try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U"],
            schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL,
            existingFolderNames: ["ICS3U", "ICS3U-2026"],
            shelved: shelved
        )) { error in
            XCTAssertEqual(
                error.localizedDescription,
                ReferenceCourseRule.Trouble.codeAlreadyInThatYear(code: "ICS3U", schoolYear: 2026).sentence
            )
        }
        let children: [String] = try FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)
        XCTAssertEqual(children.sorted(), ["ICS3U"], "Something was left in courses/.")
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: true)
                .contains("could not create ICS3U for reference — You already have a ICS3U")
        )
    }

    // MARK: - Zips

    func testTheZipNameAndListingRules() throws {
        let zips: [String: Any] = try XCTUnwrap(try ReferenceCreationTests.referenceRules(["importing", "zips"]))
        let namesCases: [[String: Any]] = try XCTUnwrap(zips["namesCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(namesCases.count, 6)
        for testCase in namesCases {
            let names: [String] = try XCTUnwrap(testCase["names"] as? [String])
            XCTAssertEqual(
                ReferenceZipSource.namesStayInside(names), try XCTUnwrap(testCase["stayInside"] as? Bool),
                "namesCases: \(names)"
            )
        }
        let listingCases: [[String: Any]] = try XCTUnwrap(zips["listingCases"] as? [[String: Any]])
        for testCase in listingCases {
            let lines: [String] = try XCTUnwrap(testCase["lines"] as? [String])
            XCTAssertEqual(
                ReferenceZipSource.listingHoldsALink(lines), try XCTUnwrap(testCase["holdsALink"] as? Bool),
                "listingCases: \(lines)"
            )
        }
    }

    /// The listing's closing line, and every size the contract names.
    func testTheZipSizeRules() throws {
        let zips: [String: Any] = try XCTUnwrap(try ReferenceCreationTests.referenceRules(["importing", "zips"]))
        XCTAssertEqual(zips["mostFiles"] as? Int, ReferenceZipSource.mostFiles)
        XCTAssertEqual((zips["mostBytes"] as? NSNumber)?.int64Value, ReferenceZipSource.mostBytes)
        XCTAssertEqual((zips["mostGrowth"] as? NSNumber)?.int64Value, ReferenceZipSource.mostGrowth)
        XCTAssertEqual((zips["growthAskedAbove"] as? NSNumber)?.int64Value, ReferenceZipSource.growthAskedAbove)
        XCTAssertEqual((zips["roomToSpare"] as? NSNumber)?.int64Value, ReferenceZipSource.roomToSpare)

        for testCase in try XCTUnwrap(zips["summaryCases"] as? [[String: Any]]) {
            let line: String = try XCTUnwrap(testCase["line"] as? String)
            let totals: ReferenceZipSource.ListingTotals? = ReferenceZipSource.totals(fromSummaryLine: line)
            guard let files = testCase["files"] as? Int else {
                XCTAssertNil(totals, line)
                continue
            }
            XCTAssertEqual(totals?.files, files, line)
            XCTAssertEqual(totals?.uncompressedBytes, (testCase["uncompressed"] as? NSNumber)?.int64Value, line)
            XCTAssertEqual(totals?.compressedBytes, (testCase["compressed"] as? NSNumber)?.int64Value, line)
        }

        let sizeCases: [[String: Any]] = try XCTUnwrap(zips["sizeCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(sizeCases.count, 6)
        for testCase in sizeCases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let totals: ReferenceZipSource.ListingTotals = ReferenceZipSource.ListingTotals(
                files: try XCTUnwrap(testCase["files"] as? Int),
                uncompressedBytes: try XCTUnwrap((testCase["uncompressed"] as? NSNumber)?.int64Value),
                compressedBytes: try XCTUnwrap((testCase["compressed"] as? NSNumber)?.int64Value)
            )
            let trouble: ReferenceZipSource.SizeTrouble? = ReferenceZipSource.sizeTrouble(
                totals,
                freeWhereOpened: try roomSaid(testCase["freeWhereOpened"]),
                freeWhereCopied: try roomSaid(testCase["freeWhereCopied"]),
                sameDisk: try XCTUnwrap(testCase["sameDisk"] as? Bool)
            )
            var said: String?
            switch trouble {
            case .tooManyFiles:
                said = "tooManyFiles"
            case .farLargerThanACourse:
                said = "farLargerThanACourse"
            case .needsMoreRoom:
                said = "needsMoreRoom"
            case nil:
                said = nil
            }
            XCTAssertEqual(said, testCase["expect"] as? String, name)
        }
    }

    /// The contract's free room: null is a disk that will not say.
    private func roomSaid(_ value: Any?) throws -> Int64? {
        if value is NSNull {
            return nil
        }
        return try XCTUnwrap((value as? NSNumber)?.int64Value)
    }

    /// Ruling 209.24O, through the real opening: a drive that will not say
    /// how much room it has refuses no course, and one that says it has none
    /// still does.
    func testADriveThatWillNotSayItsRoomRefusesNoCourse() throws {
        try prepareWorkingFolder()
        let zipURL: URL = try ReferenceCreationTests.makeZip(
            "backupOfALiveCourse", under: rootURL.appendingPathComponent("made")
        )
        let openParent: URL = rootURL.appendingPathComponent("opened")
        try FileManager.default.createDirectory(at: openParent, withIntermediateDirectories: true)

        let unknown: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
            zipURL, into: openParent, copyingInto: coursesDirectoryURL, freeSpace: { _ in return nil }
        )
        guard case .opened = unknown else {
            return XCTFail("refused: \(unknown)")
        }
        let full: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
            zipURL, into: openParent, copyingInto: coursesDirectoryURL, freeSpace: { _ in return 0 }
        )
        XCTAssertEqual(full, .refused(ReferenceImportWording.zipNeedsMoreRoom(zip: zipURL.lastPathComponent)))
    }

    /// The first four rows are what macOS answered for real disks: its own,
    /// ExFAT, MS-DOS and Mac OS Extended.
    func testTheRoomADiskSaysItHas() {
        XCTAssertEqual(
            ReferenceZipSource.room(forImportantUsage: 29_997_513_146, available: 13_770_665_984, total: 1_995_218_165_760),
            29_997_513_146
        )
        XCTAssertEqual(ReferenceZipSource.room(forImportantUsage: 0, available: 41_791_488, total: 41_811_968), 41_791_488)
        XCTAssertEqual(ReferenceZipSource.room(forImportantUsage: 0, available: 41_842_688, total: 41_844_736), 41_842_688)
        XCTAssertEqual(ReferenceZipSource.room(forImportantUsage: 0, available: 40_923_136, total: 41_902_080), 40_923_136)
        XCTAssertEqual(ReferenceZipSource.room(forImportantUsage: 0, available: 0, total: 41_902_080), 0, "a full disk")
        XCTAssertNil(ReferenceZipSource.room(forImportantUsage: 0, available: nil, total: nil))
        XCTAssertNil(ReferenceZipSource.room(forImportantUsage: 0, available: 0, total: 0))
        XCTAssertNil(ReferenceZipSource.room(forImportantUsage: nil, available: nil, total: nil))
    }

    func testEveryZipCase() async throws {
        let zips: [String: Any] = try XCTUnwrap(try ReferenceCreationTests.referenceRules(["importing", "zips"]))
        let cases: [[String: Any]] = try XCTUnwrap(zips["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "The contract's cases did not load.")
        for testCase in cases {
            try prepareWorkingFolder()
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let kind: String = try XCTUnwrap(testCase["zip"] as? String)
            let zipURL: URL = try ReferenceCreationTests.makeZip(kind, under: rootURL.appendingPathComponent("made"))
            let zipBefore: Data = try Data(contentsOf: zipURL)
            let liveURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U")
            let liveBefore: [String: String] = try ReferenceCreationTests.digest(of: liveURL)
            let openParent: URL = rootURL.appendingPathComponent("opened")
            try FileManager.default.createDirectory(at: openParent, withIntermediateDirectories: true)

            let outcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
                zipURL, into: openParent, copyingInto: coursesDirectoryURL
            )

            if testCase["expect"] as? String == "refused" {
                let zipName: String = zipURL.lastPathComponent
                var expected: String = ""
                switch testCase["said"] as? String {
                case "zipIsNotSafeToOpen":
                    expected = ReferenceImportWording.zipIsNotSafeToOpen(zip: zipName)
                case "zipHoldsNoCourse":
                    expected = ReferenceImportWording.zipHoldsNoCourse(zip: zipName)
                case "zipHoldsSeveralCourses":
                    expected = ReferenceImportWording.zipHoldsSeveralCourses(zip: zipName)
                case "zipIsFarLargerThanACourse":
                    expected = ReferenceImportWording.zipIsFarLargerThanACourse(zip: zipName)
                default:
                    expected = ReferenceImportWording.zipCouldNotBeOpened(zip: zipName)
                }
                XCTAssertEqual(outcome, .refused(expected), name)
                let leftOpen: [String] = try FileManager.default.contentsOfDirectory(atPath: openParent.path)
                XCTAssertEqual(leftOpen, [], "\(name): what was unpacked was left behind.")
                XCTAssertFalse(
                    FileManager.default.fileExists(atPath: rootURL.appendingPathComponent("escaped.txt").path),
                    "\(name): a file was written outside."
                )
            } else {
                guard case .opened(let courseFolderURL, let openedIntoURL) = outcome else {
                    XCTFail("\(name): not opened: \(outcome)")
                    continue
                }
                // Read as a lone course folder, exactly as the sheet reads it.
                let read: ReferenceImportSource.Outcome = ReferenceImportSource.resolve(
                    chosen: courseFolderURL,
                    workingFolderURL: workingFolderURL,
                    leavingBehind: ReferenceImporter.leftBehindNames
                )
                guard case .found(let source) = read else {
                    XCTFail("\(name): the opened course was refused")
                    continue
                }
                XCTAssertEqual(source.courses.count, 1, name)
                XCTAssertEqual(source.courses.first?.courseCode, testCase["courseCode"] as? String)
                XCTAssertEqual(source.tickedWhenOpened, [source.courses[0].id])

                let outcomes: [ReferenceImporter.Outcome] = await ReferenceImporter.importCourses(
                    [ReferenceImporter.Request(course: source.courses[0], schoolYear: 2025)],
                    into: coursesDirectoryURL,
                    existingFolderNames: ["ICS3U"],
                    alreadyShelved: [],
                    from: zipURL,
                    progress: { _ in }
                )
                guard case .imported(let made) = outcomes.first else {
                    XCTFail("\(name): not imported: \(outcomes)")
                    continue
                }
                XCTAssertEqual(made.folderName, "ICS3U-2025")
                let landed: CourseConfiguration = try CourseConfiguration(
                    contentsOf: coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
                        .appendingPathComponent("course_config.json")
                )
                XCTAssertTrue(landed.keptForReference)
                XCTAssertEqual(landed.values["deploy_target"] as? String, "local_folder")
                XCTAssertFalse(
                    FileManager.default.fileExists(
                        atPath: coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
                            .appendingPathComponent(".netlify_sites").appendingPathComponent("section1.json").path
                    ),
                    "\(name): last year's site marker came along."
                )
                XCTAssertTrue(
                    ActivityTrail.store.activityText(includingPrompts: true)
                        .contains("imported ICS3U for reference from \(zipURL.lastPathComponent) as ICS3U-2025")
                )
                let landedURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
                for path in (testCase["addOnsLeftBehind"] as? [String]) ?? [] {
                    XCTAssertFalse(
                        FileManager.default.fileExists(atPath: landedURL.appendingPathComponent(path).path),
                        "\(name): \(path) came along."
                    )
                }
                for path in (testCase["kept"] as? [String]) ?? [] {
                    XCTAssertTrue(
                        FileManager.default.fileExists(atPath: landedURL.appendingPathComponent(path).path),
                        "\(name): \(path) was left behind."
                    )
                }
                for path in (testCase["markersGone"] as? [String]) ?? [] {
                    XCTAssertFalse(
                        FileManager.default.fileExists(atPath: landedURL.appendingPathComponent(path).path),
                        "\(name): the marker \(path) came along."
                    )
                }
                XCTAssertTrue(ReferenceZipSource.remove(openedIntoURL))
                XCTAssertFalse(FileManager.default.fileExists(atPath: openedIntoURL.path))
            }

            XCTAssertEqual(try Data(contentsOf: zipURL), zipBefore, "\(name): the zip was changed.")
            XCTAssertEqual(
                try ReferenceCreationTests.digest(of: liveURL), liveBefore,
                "\(name): the live ICS3U was changed."
            )
        }
    }

    // MARK: - Helpers

    static func name(of choice: ReferenceChoice) -> String {
        switch choice {
        case .notShown:
            return "notShown"
        case .toggle:
            return "toggle"
        case .offerUnderTheRefusal:
            return "offerUnderTheRefusal"
        case .noReadyMadePages:
            return "noReadyMadePages"
        }
    }

    static func repositoryURL() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    static func referenceRules(_ path: [String]) throws -> [String: Any]? {
        let url: URL = ReferenceCreationTests.repositoryURL().appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        var node: [String: Any] = try XCTUnwrap(all["referenceCourses"] as? [String: Any])
        for key in path {
            node = try XCTUnwrap(node[key] as? [String: Any], "No referenceCourses.\(key)")
        }
        return node
    }

    static func creatingRules() throws -> [String: Any] {
        return try XCTUnwrap(try ReferenceCreationTests.referenceRules(["creating"]))
    }

    /// Every file under a folder with its bytes' digest, and every folder.
    static func digest(of folderURL: URL) throws -> [String: String] {
        var result: [String: String] = [:]
        let walker = try XCTUnwrap(FileManager.default.enumerator(at: folderURL, includingPropertiesForKeys: nil))
        for case let entryURL as URL in walker {
            let relative: String = String(entryURL.path.dropFirst(folderURL.path.count))
            var isDirectory: ObjCBool = false
            FileManager.default.fileExists(atPath: entryURL.path, isDirectory: &isDirectory)
            if isDirectory.boolValue {
                result[relative] = "folder"
            } else {
                let bytes: Data = try Data(contentsOf: entryURL)
                result[relative] = SHA256.hash(data: bytes).description
            }
        }
        return result
    }

    /// What the real setup leaves in the staging folder, in miniature.
    static func writeWhatSetupWrites(into stagingURL: URL, withPages: Bool) throws {
        let fileManager: FileManager = FileManager.default
        for section in ["section1", "section2"] {
            let folder: URL = stagingURL.appendingPathComponent(section)
            try fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("---\ntitle: Front\n---\n".utf8).write(to: folder.appendingPathComponent("index.md"))
        }
        let lessons: URL = stagingURL.appendingPathComponent("Lessons")
        try fileManager.createDirectory(at: lessons, withIntermediateDirectories: true)
        try Data("---\ntitle: Lessons\n---\n".utf8).write(to: lessons.appendingPathComponent("index.md"))
        if withPages {
            try Data("---\ntitle: Variables\n---\nA ready-made page.\n".utf8)
                .write(to: lessons.appendingPathComponent("Variables.md"))
        }
        try fileManager.createDirectory(
            at: stagingURL.appendingPathComponent("Media"), withIntermediateDirectories: true
        )
    }

    /// Makes one of the contract's zips with the system's own tools.
    static func makeZip(_ kind: String, under folderURL: URL) throws -> URL {
        let fileManager: FileManager = FileManager.default
        try fileManager.createDirectory(at: folderURL, withIntermediateDirectories: true)
        let source: URL = folderURL.appendingPathComponent("source-\(kind)")
        let course: URL = source.appendingPathComponent("ICS3U")
        try fileManager.createDirectory(at: course.appendingPathComponent("section1"), withIntermediateDirectories: true)
        try Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"deploy_target\": \"netlify\"}\n".utf8)
            .write(to: course.appendingPathComponent("course_config.json"))
        try Data("---\ntitle: Last year\n---\nA page.\n".utf8)
            .write(to: course.appendingPathComponent("section1").appendingPathComponent("index.md"))
        let markers: URL = course.appendingPathComponent(".netlify_sites")
        try fileManager.createDirectory(at: markers, withIntermediateDirectories: true)
        try Data("{\"site_id\": \"last-year\"}\n".utf8).write(to: markers.appendingPathComponent("section1.json"))

        let zipURL: URL = folderURL.appendingPathComponent("ICS3U_backup_2025-06-20_\(kind).zip")
        switch kind {
        case "backupOfALiveCourse":
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
        case "holdsALink":
            try fileManager.createSymbolicLink(
                at: course.appendingPathComponent("link"), withDestinationURL: URL(fileURLWithPath: "/etc")
            )
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
        case "twoFolders":
            try fileManager.createDirectory(
                at: source.appendingPathComponent("Another"), withIntermediateDirectories: true
            )
            try Data("x".utf8).write(to: source.appendingPathComponent("Another").appendingPathComponent("a.md"))
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", source.path, zipURL.path])
        case "folderWithoutSettings":
            try fileManager.removeItem(at: course.appendingPathComponent("course_config.json"))
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
        case "climbsOut":
            // `zip`, run from inside the course, stores the name as typed:
            // ../escaped.txt.
            try Data("x".utf8).write(to: source.appendingPathComponent("escaped.txt"))
            try ReferenceCreationTests.run(
                "/usr/bin/zip", ["-q", zipURL.path, "course_config.json", "../escaped.txt"],
                in: course
            )
        case "holdsALinkFromAnotherSystem":
            // Written by hand, as another system's zipper writes it: a link
            // stored with an MS-DOS host byte, which `zipinfo` lists as an
            // ordinary file, inside a folder whose own entry (mode 0600, no
            // search bit) comes AFTER the link.
            let link: UInt32 = 0o120777
            let file: UInt32 = 0o100644
            let openFolder: UInt32 = 0o040755
            let shutFolder: UInt32 = 0o040600
            let config: Data = Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1]}\n".utf8)
            try ReferenceCreationTests.writeStoredZip([
                StoredEntry(name: "ICS3U/", data: Data(), mode: openFolder, host: 3),
                StoredEntry(name: "ICS3U/course_config.json", data: config, mode: file, host: 3),
                StoredEntry(name: "ICS3U/locked/out", data: Data("/Users".utf8), mode: link, host: 0),
                StoredEntry(name: "ICS3U/locked/", data: Data(), mode: shutFolder, host: 3),
            ], to: zipURL)
        case "twoCourses":
            let second: URL = source.appendingPathComponent("ICS4U")
            try fileManager.createDirectory(at: second, withIntermediateDirectories: true)
            try Data("{\"course_code\": \"ICS4U\"}\n".utf8).write(to: second.appendingPathComponent("course_config.json"))
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", source.path, zipURL.path])
        case "unpacksFarLarger":
            // A gigabyte of zeros, sparse on disk, zipped to about a megabyte.
            let zeros: URL = course.appendingPathComponent("zeros.bin")
            fileManager.createFile(atPath: zeros.path, contents: nil)
            let handle: FileHandle = try FileHandle(forWritingTo: zeros)
            try handle.truncate(atOffset: 1_073_741_824)
            try handle.close()
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
            try fileManager.removeItem(at: zeros)
        case "carriesObsidianAddOns":
            let obsidian: URL = course.appendingPathComponent(".obsidian")
            let plugin: URL = obsidian.appendingPathComponent("plugins").appendingPathComponent("someones-plugin")
            try fileManager.createDirectory(at: plugin, withIntermediateDirectories: true)
            try Data("console.log('ran');\n".utf8).write(to: plugin.appendingPathComponent("main.js"))
            try Data("[\"someones-plugin\"]\n".utf8).write(to: obsidian.appendingPathComponent("community-plugins.json"))
            let snippets: URL = obsidian.appendingPathComponent("snippets")
            try fileManager.createDirectory(at: snippets, withIntermediateDirectories: true)
            try Data("body { max-width: 60em; }\n".utf8).write(to: snippets.appendingPathComponent("wide.css"))
            try Data("{\"theme\": \"obsidian\"}\n".utf8).write(to: obsidian.appendingPathComponent("appearance.json"))
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
        case "markerForAnUnlistedSection":
            try Data("{\"site_id\": \"someone-elses\"}\n".utf8).write(to: markers.appendingPathComponent("section7.json"))
            try ReferenceCreationTests.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", course.path, zipURL.path])
        default:
            try Data("not a zip at all".utf8).write(to: zipURL)
        }
        return zipURL
    }

    /// One entry of a zip written by hand: stored, not compressed.
    struct StoredEntry {
        let name: String
        let data: Data
        let mode: UInt32
        let host: UInt8
    }

    /// Writes a zip of stored entries, so a test can make the shapes no
    /// zipper on this Mac writes.
    static func writeStoredZip(_ entries: [StoredEntry], to zipURL: URL) throws {
        var body: Data = Data()
        var directory: Data = Data()
        for entry in entries {
            let offset: UInt32 = UInt32(body.count)
            let name: Data = Data(entry.name.utf8)
            let checksum: UInt32 = ReferenceCreationTests.crc32(entry.data)
            let size: UInt32 = UInt32(entry.data.count)

            ReferenceCreationTests.append32(0x04034b50, to: &body)
            ReferenceCreationTests.append16(10, to: &body)
            ReferenceCreationTests.append16(0, to: &body)
            ReferenceCreationTests.append16(0, to: &body)
            ReferenceCreationTests.append16(0, to: &body)
            ReferenceCreationTests.append16(0x21, to: &body)
            ReferenceCreationTests.append32(checksum, to: &body)
            ReferenceCreationTests.append32(size, to: &body)
            ReferenceCreationTests.append32(size, to: &body)
            ReferenceCreationTests.append16(UInt16(name.count), to: &body)
            ReferenceCreationTests.append16(0, to: &body)
            body.append(name)
            body.append(entry.data)

            ReferenceCreationTests.append32(0x02014b50, to: &directory)
            ReferenceCreationTests.append16(UInt16(entry.host) << 8 | 20, to: &directory)
            ReferenceCreationTests.append16(10, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0x21, to: &directory)
            ReferenceCreationTests.append32(checksum, to: &directory)
            ReferenceCreationTests.append32(size, to: &directory)
            ReferenceCreationTests.append32(size, to: &directory)
            ReferenceCreationTests.append16(UInt16(name.count), to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append16(0, to: &directory)
            ReferenceCreationTests.append32(entry.mode << 16, to: &directory)
            ReferenceCreationTests.append32(offset, to: &directory)
            directory.append(name)
        }
        var end: Data = Data()
        ReferenceCreationTests.append32(0x06054b50, to: &end)
        ReferenceCreationTests.append16(0, to: &end)
        ReferenceCreationTests.append16(0, to: &end)
        ReferenceCreationTests.append16(UInt16(entries.count), to: &end)
        ReferenceCreationTests.append16(UInt16(entries.count), to: &end)
        ReferenceCreationTests.append32(UInt32(directory.count), to: &end)
        ReferenceCreationTests.append32(UInt32(body.count), to: &end)
        ReferenceCreationTests.append16(0, to: &end)
        var whole: Data = body
        whole.append(directory)
        whole.append(end)
        try whole.write(to: zipURL)
    }

    static func append16(_ value: UInt16, to data: inout Data) {
        data.append(UInt8(value & 0xff))
        data.append(UInt8(value >> 8))
    }

    static func append32(_ value: UInt32, to data: inout Data) {
        data.append(UInt8(value & 0xff))
        data.append(UInt8((value >> 8) & 0xff))
        data.append(UInt8((value >> 16) & 0xff))
        data.append(UInt8(value >> 24))
    }

    static func crc32(_ data: Data) -> UInt32 {
        var crc: UInt32 = 0xffffffff
        for byte in data {
            crc ^= UInt32(byte)
            for _ in 0..<8 {
                if crc & 1 == 1 {
                    crc = (crc >> 1) ^ 0xedb88320
                } else {
                    crc = crc >> 1
                }
            }
        }
        return crc ^ 0xffffffff
    }

    static func run(_ executable: String, _ arguments: [String], in folderURL: URL? = nil) throws {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = arguments
        if let folderURL {
            process.currentDirectoryURL = folderURL
        }
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        XCTAssertEqual(process.terminationStatus, 0, "\(executable) \(arguments)")
    }
}

// MARK: - Import for Reference from a small backup (785b-6d)

/// A working folder whose course ICS3U-2025, kept for reference, holds pages
/// and `Media/diagram.png`, and a backup of it in
/// `courses/_backups/ICS3U-2025/`: small (`SharedMediaStore.writeSmallBackup`)
/// or whole (`CourseArchiver.backingUp`, as Back Up Now makes it).
@MainActor
struct SmallReferenceBackupFixture {

    // MARK: - Stored properties

    static let smallZipName: String = "ICS3U-2025_backup_2026-12-06_101500_shared-media.zip"
    static let diagram: Data = Data("BACKUP diagram bytes\n".utf8)

    // MARK: - Functions

    /// The course's pages (as `ReferenceReplacerTests` writes them) and its
    /// picture.
    static func writeCourse(at courseURL: URL, says: String) throws {
        try ReferenceReplacerTests.writeCourse(at: courseURL, reference: true, says: says)
        let mediaURL: URL = courseURL.appendingPathComponent("Media")
        try FileManager.default.createDirectory(at: mediaURL, withIntermediateDirectories: true)
        try SmallReferenceBackupFixture.diagram.write(to: mediaURL.appendingPathComponent("diagram.png"))
    }

    /// A small backup of the course at `courseURL`, under `courseCode`, in
    /// the working folder whose `courses` folder is `coursesDirectoryURL`.
    static func writeSmallBackup(
        ofCourseAt courseURL: URL,
        courseCode: String,
        zipName: String = SmallReferenceBackupFixture.smallZipName,
        coursesDirectoryURL: URL
    ) throws -> URL {
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: courseURL, courseCode: courseCode, zipName: zipName,
            rules: CourseArchiver.archiveRules(forFolderAt: courseURL)
        )
        return written.zipURL
    }

    /// Removes every file the store keeps: none of the backup's pictures can
    /// be found.
    static func emptyTheStore(of coursesDirectoryURL: URL) throws {
        let filesURL: URL = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL).filesURL
        ReferenceLock.clearLock(at: filesURL)
        for name in try FileManager.default.contentsOfDirectory(atPath: filesURL.path) {
            try FileManager.default.removeItem(at: filesURL.appendingPathComponent(name))
        }
    }
}

extension ReferenceCreationTests {

    // MARK: - Functions

    /// The reference course and the folder a zip is opened into.
    func prepareAReferenceCourse() throws -> (courseURL: URL, openParent: URL) {
        try prepareWorkingFolder()
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
        try SmallReferenceBackupFixture.writeCourse(at: courseURL, says: "old")
        let openParent: URL = rootURL.appendingPathComponent("opened")
        try FileManager.default.createDirectory(at: openParent, withIntermediateDirectories: true)
        return (courseURL, openParent)
    }

    func testImportingASmallBackupBringsItsPictures() throws {
        let prepared: (courseURL: URL, openParent: URL) = try prepareAReferenceCourse()
        let zipURL: URL = try SmallReferenceBackupFixture.writeSmallBackup(
            ofCourseAt: prepared.courseURL, courseCode: "ICS3U-2025", coursesDirectoryURL: coursesDirectoryURL
        )

        let outcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
            zipURL, into: prepared.openParent, copyingInto: coursesDirectoryURL
        )

        guard case .opened(let courseFolderURL, let openedIntoURL) = outcome else {
            return XCTFail("Not opened: \(outcome)")
        }
        let picture: Data? = try? Data(contentsOf: courseFolderURL.appendingPathComponent("Media/diagram.png"))
        XCTAssertEqual(picture, SmallReferenceBackupFixture.diagram, "The picture did not come in with the course.")
        let fileManager: FileManager = FileManager.default
        XCTAssertFalse(
            fileManager.fileExists(atPath: openedIntoURL.appendingPathComponent(SharedMediaList.nameInsideTheZip).path),
            "The list is left beside the course."
        )
        XCTAssertFalse(
            fileManager.fileExists(atPath: courseFolderURL.appendingPathComponent(SharedMediaList.nameInsideTheZip).path),
            "The list is inside the course."
        )
        // The import lets go of the store's lock once the pictures are in
        // (785b-6 review 1, L4): a sweep could take it now.
        let lockURL: URL = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL).lockURL
        let sweep: SharedMediaLock? = SharedMediaLock.exclusiveIfFree(at: lockURL)
        XCTAssertNotNil(sweep, "The import still holds the store.")
        sweep?.release()
    }

    func testImportingASmallBackupWithNoPicturesFoundIsRefused() throws {
        let prepared: (courseURL: URL, openParent: URL) = try prepareAReferenceCourse()
        let zipURL: URL = try SmallReferenceBackupFixture.writeSmallBackup(
            ofCourseAt: prepared.courseURL, courseCode: "ICS3U-2025", coursesDirectoryURL: coursesDirectoryURL
        )
        try SmallReferenceBackupFixture.emptyTheStore(of: coursesDirectoryURL)

        let outcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
            zipURL, into: prepared.openParent, copyingInto: coursesDirectoryURL
        )

        let expected: String = SharedMediaStore.Problem
            .mediaNotPutBack(SmallReferenceBackupFixture.smallZipName).localizedDescription
        XCTAssertEqual(outcome, .refused(expected))
        XCTAssertFalse(expected.contains("_backup_"), expected)
        XCTAssertFalse(expected.contains("shared"), expected)
        let left: [String] = try FileManager.default.contentsOfDirectory(atPath: prepared.openParent.path)
        XCTAssertEqual(left, [], "The opened folder was not removed.")
    }

    /// A guard, green on the base: a whole zip is read exactly as today.
    func testImportingAWholeZipIsAsToday() async throws {
        let prepared: (courseURL: URL, openParent: URL) = try prepareAReferenceCourse()
        let wholeURL: URL = try await CourseArchiver.backingUp(
            courseDirectoryPath: prepared.courseURL.path, code: "ICS3U-2025",
            coursesDirectoryPath: coursesDirectoryURL.path, for: .teacherPressedBackUp
        )

        let outcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(
            wholeURL, into: prepared.openParent, copyingInto: coursesDirectoryURL
        )

        guard case .opened(let courseFolderURL, _) = outcome else {
            return XCTFail("Not opened: \(outcome)")
        }
        let picture: Data? = try? Data(contentsOf: courseFolderURL.appendingPathComponent("Media/diagram.png"))
        XCTAssertEqual(picture, SmallReferenceBackupFixture.diagram)
        let storeURL: URL = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL).storeURL
        XCTAssertFalse(FileManager.default.fileExists(atPath: storeURL.path), "The store was made for a whole zip.")
    }
}

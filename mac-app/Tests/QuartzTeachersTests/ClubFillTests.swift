import XCTest
@testable import QuartzTeachers

/// "This is a club" in the New Course wizard (#267): the contract's
/// `wizard.clubToggle` block, and the wizard's own use of it.
@MainActor
final class ClubFillTests: XCTestCase {

    // MARK: - Functions

    /// "Show the grade in the site title" starts off for a new club (ruling
    /// 238.6, #1185): every case, and the window asks it.
    func testANewClubsTitleStartsWithNoGrade() throws {
        let rule: [String: Any] = try XCTUnwrap(clubToggle()["gradeInTitle"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let isClub: Bool = try XCTUnwrap(testCase["isClub"] as? Bool)
            let starts: Bool = ClubFill.showsGradeInTitle(
                isClub: isClub, teachersChoice: testCase["teachersChoice"] as? Bool
            )
            XCTAssertEqual(starts, try XCTUnwrap(testCase["expect"] as? Bool), name)
        }
        XCTAssertFalse(NewCourseWizardView(courseCode: "FRC2026", isClubCourse: true).showsGradeInTitle)
        XCTAssertFalse(NewCourseWizardView(courseCode: "ROBOT12").showsGradeInTitle, "a club by its code")
        XCTAssertTrue(NewCourseWizardView(courseCode: "ICS3U").showsGradeInTitle)
    }

    /// A section added to a new club has no grade in its title either, and one
    /// added to a club already made is as it was (ruling 238.6, #1185).
    func testASectionAddedToANewClubHasNoGradeEither() throws {
        let rule: [String: Any] = try XCTUnwrap(clubToggle()["gradeInTitle"] as? [String: Any])
        let added: [String: Any] = try XCTUnwrap(rule["addingASection"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(added["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let sections: [Int] = try XCTUnwrap(testCase["sections"] as? [Int])
            let adding: Int = try XCTUnwrap(testCase["adding"] as? Int)
            let saves: Bool? = testCase["saves"] as? Bool
            let root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
                .appendingPathComponent("club-section-\(UUID().uuidString)")
            defer { try? FileManager.default.removeItem(at: root) }
            let courseURL: URL = root.appendingPathComponent("courses/FRC2026")
            for number in sections {
                try FileManager.default.createDirectory(
                    at: courseURL.appendingPathComponent("section\(number)"), withIntermediateDirectories: true
                )
            }
            var settings: [String: Any] = [
                "course_code": "FRC2026", "course_name": "Robotics Club", "class_page_scheme": "numbered",
                "section_numbers": sections, "num_sections": sections.count,
            ]
            if let saved = testCase["saved"], !(saved is NSNull) {
                settings["show_grade_in_title"] = saved
            }
            let configURL: URL = courseURL.appendingPathComponent("course_config.json")
            try JSONSerialization.data(withJSONObject: settings).write(to: configURL)
            let before: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
            let shownBefore: Bool = before.showsGradeInTitle(forSection: adding)
            let course: Course = Course(code: "FRC2026", directoryURL: courseURL, configuration: before)

            try SectionAdder.addSection(adding, to: course)

            let after: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
            let shows: Bool = saves ?? shownBefore
            XCTAssertEqual(after.showsGradeInTitle(forSection: adding), shows, name)
            for number in sections {
                XCTAssertEqual(
                    after.showsGradeInTitle(forSection: number), before.showsGradeInTitle(forSection: number), name
                )
            }
            if saves == nil {
                let earlier: NSObject? = settings["show_grade_in_title"] as? NSObject
                let kept: NSObject? = after.values["show_grade_in_title"] as? NSObject
                XCTAssertEqual(kept, earlier, name)
            }
            let frontPageURL: URL = courseURL.appendingPathComponent("section\(adding)/index.md")
            let frontPage: String = try String(contentsOf: frontPageURL, encoding: .utf8)
            XCTAssertEqual(frontPage.contains("Grade 10 Robotics Club, Section \(adding)"), shows, name)
            XCTAssertTrue(frontPage.contains("Robotics Club, Section \(adding)"), name)
        }
    }

    private func clubToggle() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let wizard: [String: Any] = try XCTUnwrap(all["wizard"] as? [String: Any])
        return try XCTUnwrap(wizard["clubToggle"] as? [String: Any])
    }

    private func fields(from raw: [String: Any]) throws -> ClubFillFields {
        return ClubFillFields(
            sharedFolders: try XCTUnwrap(raw["sharedFolders"] as? [String]),
            perSectionFolders: try XCTUnwrap(raw["perSectionFolders"] as? [String]),
            classFolder: try XCTUnwrap(raw["classFolder"] as? String),
            unitWord: try XCTUnwrap(raw["unitWord"] as? String),
            frontPageHeading: try XCTUnwrap(raw["frontPageHeading"] as? String),
            noun: ClassNoun.reading(raw["noun"] as? String)
        )
    }

    /// The panel's words follow the tick box (#368): a club says Meetings,
    /// Club code and Create Club; a course keeps the course's words. Each
    /// side is compared key by key with the contract, and every key the
    /// contract names on either side must be one the app says.
    func testThePanelsWordsFollowTheToggle() throws {
        let club: [String: Any] = try clubToggle()
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let wizard: [String: Any] = try XCTUnwrap(all["wizard"] as? [String: Any])
        XCTAssertNotNil(club["panelWordsFollow"] as? String)

        let clubWords: WizardPanelWords = WizardWording.panelWords(isClub: true)
        let courseWords: WizardPanelWords = WizardWording.panelWords(isClub: false)
        let pairs: [(key: String, club: String, course: String)] = [
            ("namingHeading", clubWords.namingHeading, courseWords.namingHeading),
            ("namingCaption", clubWords.namingCaption, courseWords.namingCaption),
            ("creatingTitle", clubWords.creatingTitle, courseWords.creatingTitle),
            ("codeLabel", clubWords.codeLabel, courseWords.codeLabel),
            ("nameLabel", clubWords.nameLabel, courseWords.nameLabel),
            ("sectionMarkerCaption", clubWords.sectionMarkerCaption, courseWords.sectionMarkerCaption),
            ("gradeCaption", clubWords.gradeCaption, courseWords.gradeCaption),
            ("structureCaption", clubWords.structureCaption, courseWords.structureCaption),
        ]
        for pair in pairs {
            XCTAssertEqual(pair.club, club[pair.key] as? String, "club " + pair.key)
            XCTAssertEqual(pair.course, wizard[pair.key] as? String, "course " + pair.key)
            XCTAssertNotEqual(pair.club, pair.course, pair.key + " says the same for a club and a course")
        }
        XCTAssertEqual(clubWords.createButton, club["createButton"] as? String)
        XCTAssertEqual(courseWords.createButton, wizard["createCourseButton"] as? String)
        XCTAssertEqual(courseWords.createButton, WizardWording.createCourseButton)
        // The marks list's caption: a course's is the gradedFolders one Course
        // Settings shows; a club's names no coverage map (review N3).
        let graded: [String: Any] = try XCTUnwrap(all["gradedFolders"] as? [String: Any])
        let gradedWording: [String: Any] = try XCTUnwrap(graded["wording"] as? [String: Any])
        XCTAssertEqual(GradedFolderWording.captionFor(isClub: false), gradedWording["caption"] as? String)
        XCTAssertEqual(GradedFolderWording.captionFor(isClub: true), club["gradedFolderCaption"] as? String)
        XCTAssertFalse(GradedFolderWording.captionFor(isClub: true).contains("Most courses"))
        XCTAssertFalse(GradedFolderWording.captionFor(isClub: true).contains("shows an expectation"))
        // The club caption beside the tick box says club, not course: it
        // contradicted the club's naming caption a few rows below.
        XCTAssertTrue(WizardWording.clubToggleCaption.hasSuffix("not once the club is made."))
    }

    /// No course-only sentence is left written into the panel (#368): each
    /// goes through `WizardWording.panelWords(isClub:)`, or a club reads it.
    func testThePanelHasNoCourseOnlyWordsOfItsOwn() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Wizard/NewCourseWizardView.swift")
        let text: String = try String(contentsOf: url, encoding: .utf8)
        let courseWords: WizardPanelWords = WizardWording.coursePanelWords
        let literals: [String] = [
            "\"" + courseWords.namingHeading + "\"",
            "\"Chosen once, when the course is made",
            "\"" + courseWords.creatingTitle + "\"",
            "\"" + courseWords.codeLabel + "\"",
            "\"" + courseWords.nameLabel + "\"",
            "\"" + courseWords.sectionMarkerCaption + "\"",
            "\"" + courseWords.gradeCaption + "\"",
            "\"" + courseWords.structureCaption + "\"",
            "WizardWording.createCourseButton",
            "\"Course Website\"",
            "Text(GradedFolderWording.caption)",
        ]
        for literal in literals {
            XCTAssertFalse(text.contains(literal), "NewCourseWizardView still says \(literal) whatever is being made (#368)")
        }
        // Positive control: the panel does ask. Counted whatever the argument
        // is called, because a helper the panel calls asks with its own
        // parameter (`nameToWrite(typed:isClub:)`, #780, passes `isClub`);
        // what matters is that each word is asked of `panelWords`, not which
        // variable carries the club switch there.
        XCTAssertGreaterThanOrEqual(text.components(separatedBy: "WizardWording.panelWords(isClub:").count - 1, 10)
    }

    func testTheFillMatchesTheContract() throws {
        for testCase in try XCTUnwrap(clubToggle()["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: ClubFillFields = try fields(from: try XCTUnwrap(testCase["given"] as? [String: Any]))
            let expected: ClubFillFields = try fields(from: try XCTUnwrap(testCase["expect"] as? [String: Any]))
            let filled: ClubFillFields = ClubFill.applying(
                isClub: try XCTUnwrap(testCase["isClub"] as? Bool),
                to: given,
                usesLCSTerminology: testCase["usesLCSTerminology"] as? Bool ?? false
            )
            XCTAssertEqual(filled, expected, name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let block: [String: Any] = try clubToggle()
        XCTAssertEqual(WizardWording.clubToggleLabel, block["label"] as? String)
        XCTAssertEqual(WizardWording.clubToggleCaption, block["caption"] as? String)
        XCTAssertEqual(WizardWording.clubStartingContentNote, block["startingContentNote"] as? String)
        let rows: [String: Any] = try XCTUnwrap(block["rows"] as? [String: Any])
        XCTAssertEqual(WizardWording.clubClassFolderLabel, rows["classFolder"] as? String)
        XCTAssertEqual(WizardWording.clubFrontPageHeadingLabel, rows["frontPageHeading"] as? String)
        XCTAssertEqual(WizardWording.clubPageWordLabel, rows["pageWord"] as? String)
        XCTAssertEqual(WizardWording.clubNounLabel, rows["noun"] as? String)
        XCTAssertEqual(
            WizardWording.clubPageWordCaption(word: "Week"),
            (rows["pageWordCaption"] as? String)?.replacingOccurrences(of: "{word}", with: "Week")
        )
        let settings: [String: Any] = try XCTUnwrap(block["settingsRows"] as? [String: Any])
        XCTAssertEqual(WizardWording.settingsPageNamingLabel(noun: .class), settings["pageNaming"] as? String)
        XCTAssertEqual(WizardWording.settingsFrontPageHeadingLabel, settings["frontPageHeading"] as? String)
        XCTAssertEqual(WizardWording.settingsNounLabel, settings["noun"] as? String)
        XCTAssertEqual(WizardWording.settingsLockedCaption, settings["lockedCaption"] as? String)
        // Retired in #376: the row is not drawn for a course that recorded
        // no heading, so the contract must not carry the sentence either —
        // a key left behind is one somebody implements again.
        XCTAssertNil(settings["frontPageHeadingNotSet"], "frontPageHeadingNotSet was retired in #376")

        let club: [String: Any] = try XCTUnwrap(block["club"] as? [String: Any])
        XCTAssertEqual(ClubVocabulary.club.classFolder, club["classFolder"] as? String)
        XCTAssertEqual(ClubVocabulary.club.unitWord, club["unitWord"] as? String)
        XCTAssertEqual(ClubVocabulary.club.frontPageHeading, club["frontPageHeading"] as? String)
        XCTAssertEqual(ClubVocabulary.club.noun.rawValue, club["noun"] as? String)
        XCTAssertEqual(ClubFill.curriculumFolders, block["curriculumFolders"] as? [String])
    }

    /// The locked rows are drawn only for what a course RECORDED (#376), and
    /// the heading row shows it verbatim — never a default: CODING has no
    /// `front_page_heading` and its front page reads "Most Recent Meeting",
    /// so "Most Recent Class" there would be false.
    func testTheLockedRowsAreShownOnlyWhenRecorded() throws {
        let block: [String: Any] = try clubToggle()
        let settings: [String: Any] = try XCTUnwrap(block["settingsRows"] as? [String: Any])
        XCTAssertNotNil(settings["shownWhen"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(settings["shownWhenCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8, "shownWhenCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
            let expected: [String] = try XCTUnwrap(testCase["expect"] as? [String])
            let configuration: CourseConfiguration = CourseConfiguration(values: given, lastSavedData: Data())
            let rows: [ClassPagesLockedRows.Row] = ClassPagesLockedRows.rows(for: configuration)
            var keys: [String] = []
            for row in rows {
                keys.append(row.key)
            }
            XCTAssertEqual(keys, expected, name)
            if let values = testCase["values"] as? [String: String] {
                for row in rows {
                    if let value = values[row.key] {
                        XCTAssertEqual(row.value, value, name + ": " + row.key)
                    }
                }
            }
        }
    }

    /// The club's class-pages folder gets the checks every other folder
    /// name gets, in the same sentences (#267 review): it is typed into a
    /// field of its own, so the list's checks never saw it.
    func testTheClubsClassFolderNameIsChecked() {
        XCTAssertNil(NewCourseWizardView.clubClassFolderProblem(
            "All Meetings", perSectionFolders: ["All Meetings", "Private Notes"]
        ))
        XCTAssertEqual(
            NewCourseWizardView.clubClassFolderProblem("  ", perSectionFolders: ["  ", "Private Notes"]),
            SpecialNames.renameFolderProblemEmpty
        )
        XCTAssertEqual(
            NewCourseWizardView.clubClassFolderProblem("Weeks/All", perSectionFolders: ["Weeks/All"]),
            SpecialNames.renameFolderProblemHasSeparator
        )
        XCTAssertEqual(
            NewCourseWizardView.clubClassFolderProblem(
                "Private Notes", perSectionFolders: ["Private Notes", "Private Notes"]
            ),
            SpecialNames.renameFolderProblemAlreadyUsed(name: "Private Notes")
        )
        XCTAssertEqual(
            NewCourseWizardView.clubClassFolderProblem(
                "private notes", perSectionFolders: ["private notes", "Private Notes"]
            ),
            SpecialNames.renameFolderProblemAlreadyUsed(name: "private notes")
        )
    }

    /// What the wizard WRITES for a club: the numbered scheme and the four
    /// words, the recorded class folder, no skeleton, no ready-made pages,
    /// no curriculum — for CODING, whose code offers the general skeleton.
    func testAClubsConfigurationIsAClubs() throws {
        let fill: ClubFillFields = ClubFill.applying(
            isClub: true,
            to: ClubFillFields(
                sharedFolders: WizardDefaults.sharedFolders,
                perSectionFolders: ["Resources", "All Classes"],
                classFolder: "All Classes", unitWord: "Unit",
                frontPageHeading: "Most Recent Class", noun: .class
            ),
            usesLCSTerminology: false
        )
        let wizard: NewCourseWizardView = NewCourseWizardView(
            courseCode: "CODING",
            sharedFolders: fill.sharedFolders,
            perSectionFolders: fill.perSectionFolders,
            isClubCourse: true,
            classFolderName: fill.classFolder,
            unitWord: fill.unitWord,
            frontPageHeading: fill.frontPageHeading,
            classNoun: fill.noun
        )
        let config: [String: Any] = wizard.buildConfigurationDictionary(code: "CODING", name: "Coding Club")

        XCTAssertEqual(config["class_page_scheme"] as? String, "numbered")
        XCTAssertEqual(config["unit_word"] as? String, "Week")
        XCTAssertEqual(config["class_folder"] as? String, "All Meetings", "recorded, not guessed")
        XCTAssertEqual(config["front_page_heading"] as? String, "Most Recent Meeting")
        XCTAssertEqual(config["class_noun"] as? String, "meeting")
        XCTAssertEqual(config["use_skeleton"] as? Bool, false)
        XCTAssertEqual(config["prepopulate_example_content"] as? Bool, false)
        XCTAssertEqual(config["include_curriculum_pages"] as? Bool, false)
        XCTAssertEqual(config["include_curriculum_coverage"] as? Bool, false)
        XCTAssertEqual(config["include_coverage_notes"] as? Bool, false)
        let shared: [String] = try XCTUnwrap(config["shared_folders"] as? [String])
        for folder in ClubFill.curriculumFolders {
            XCTAssertFalse(shared.contains(folder), "a club has no \(folder) folder")
        }
        XCTAssertEqual(config["per_section_folders"] as? [String], ["Resources", "All Meetings"])

        // The protection follows the chosen folder: "All Meetings" is the
        // class folder and cannot be removed.
        // It says so in the club's words, by the folder's name (#1031).
        XCTAssertEqual(
            wizard.wizardPerSectionFolderProtection(for: "All Meetings"),
            .blocked(reason: SpecialNames.classFolderBlocked(folder: "All Meetings", noun: .meeting))
        )
    }

    /// A club whose own folder is named All Classes reads its club's
    /// sentence, by that name; one whose teacher chose the word class reads
    /// the ordinary one (#1031, ruling 221.13).
    func testAClubsFolderNamedAllClassesIsBlockedInTheClubsWords() {
        for noun in [ClassNoun.meeting, ClassNoun.class] {
            let wizard: NewCourseWizardView = NewCourseWizardView(
                courseCode: "CODING",
                perSectionFolders: ["Resources", "All Classes"],
                isClubCourse: true,
                classFolderName: "All Classes",
                classNoun: noun
            )
            XCTAssertEqual(
                wizard.wizardPerSectionFolderProtection(for: "All Classes"),
                .blocked(reason: SpecialNames.classFolderBlocked(folder: "All Classes", noun: noun))
            )
        }
    }

    /// The same wizard, NOT a club, writes none of the three keys — and takes
    /// the general skeleton CODING is offered today.
    func testAnOrdinaryCourseWritesTheOrdinaryWords() throws {
        let wizard: NewCourseWizardView = NewCourseWizardView(courseCode: "ICS3U", prepopulatesExampleContent: false)
        let config: [String: Any] = wizard.buildConfigurationDictionary(code: "ICS3U", name: "Computer Science")
        XCTAssertNil(config["class_page_scheme"], "absent means Unit/Day; the file is unchanged")
        XCTAssertNil(config["front_page_heading"])
        XCTAssertNil(config["class_noun"])
        XCTAssertEqual(config["use_skeleton"] as? Bool, true)
    }
}

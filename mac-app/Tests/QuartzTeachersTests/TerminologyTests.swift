import XCTest
@testable import QuartzTeachers

/// The "Use Grove-specific terminology" switch (#891): school-neutral factory
/// defaults, with one toggle offering one school's own folder and file names.
/// The setting keeps its older name, `use_lcs_terminology`.
final class TerminologyTests: XCTestCase {

    // MARK: - Functions

    @MainActor
    func testTheNeutralDefaultsCarryNoSchoolTerms() {
        XCTAssertFalse(WizardDefaults.sharedFolders.contains("College Board Curriculum"))
        XCTAssertFalse(WizardDefaults.sharedFiles.contains("SIC Drop-In Sessions.md"))
        XCTAssertFalse(WizardDefaults.sharedFiles.contains("Grove Time.md"))
        XCTAssertTrue(WizardDefaults.sharedFiles.contains("Extra Help.md"))
    }

    @MainActor
    func testTheGroveSetHoldsTheSchoolsOwnNames() {
        XCTAssertTrue(WizardDefaults.lcsSharedFolders.contains("College Board Curriculum"))
        XCTAssertTrue(WizardDefaults.lcsSharedFiles.contains("SIC Drop-In Sessions.md"))
        XCTAssertTrue(WizardDefaults.lcsSharedFiles.contains("Grove Time.md"))
        XCTAssertFalse(WizardDefaults.lcsSharedFiles.contains("Extra Help.md"))
    }

    @MainActor
    func testSwitchingReplacesFactoryItemsAndKeepsCustomOnes() {
        var files: [String] = WizardDefaults.sharedFiles
        files.append("Course Calendar.md")

        let switched: [String] = WizardDefaults.switchingFactoryItems(
            in: files,
            toFactory: WizardDefaults.lcsSharedFiles,
            fromFactory: WizardDefaults.sharedFiles
        )
        XCTAssertTrue(switched.contains("Grove Time.md"))
        XCTAssertFalse(switched.contains("Extra Help.md"))
        XCTAssertTrue(switched.contains("Course Calendar.md"),
                      "A file the teacher added themselves survives the switch")

        let switchedBack: [String] = WizardDefaults.switchingFactoryItems(
            in: switched,
            toFactory: WizardDefaults.sharedFiles,
            fromFactory: WizardDefaults.lcsSharedFiles
        )
        XCTAssertEqual(switchedBack, WizardDefaults.sharedFiles + ["Course Calendar.md"])
    }

    @MainActor
    func testHiddenDefaultsCoverBothTerminologies() {
        for name in ["Extra Help.md", "Grove Time.md", "SIC Drop-In Sessions.md", "College Board Curriculum"] {
            XCTAssertTrue(WizardDefaults.hiddenItems.contains(name), "\(name) missing from hidden defaults")
        }
    }

    @MainActor
    func testTheWizardWritesTheTerminologyChoice() {
        let wizard: NewCourseWizardView = NewCourseWizardView()
        let configuration: [String: Any] = wizard.buildConfigurationDictionary(
            code: "ICS3U", name: "Computer Science"
        )
        XCTAssertEqual(configuration["use_lcs_terminology"] as? Bool, false,
                       "School-neutral is the factory default")
    }

    /// Russell's label (ruling 105), the same on both platforms, and no
    /// other words about the switch in the wizard. Must fail on the code
    /// before it came back.
    @MainActor
    func testTheSwitchIsShownUnderItsRuledLabel() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        let rules: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(
            with: Data(contentsOf: repository.appendingPathComponent("contracts/shared-rules.json"))
        ) as? [String: Any])
        let wizard: [String: Any] = try XCTUnwrap(rules["wizard"] as? [String: Any])
        XCTAssertEqual(WizardWording.terminologySwitchLabel, "Use Grove-specific terminology")
        XCTAssertEqual(wizard["terminologySwitchLabel"] as? String, WizardWording.terminologySwitchLabel)

        let source: String = try String(contentsOf: repository.appendingPathComponent(
            "mac-app/QuartzTeachers/Views/Wizard/NewCourseWizardView.swift"
        ), encoding: .utf8)
        XCTAssertTrue(source.contains("Toggle(WizardWording.terminologySwitchLabel, isOn: $usesLCSTerminology)"))
        XCTAssertFalse(source.contains("LCS-specific"), "the older label names the school")
    }

    /// An earlier course's file keeps the key when the app saves a change to
    /// another setting, so
    /// nothing about that course changes behind the teacher's back.
    @MainActor
    func testAnEarlierCoursesKeySurvivesASave() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("terminology-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let file: URL = folder.appendingPathComponent("course_config.json")
        let earlier: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Computer Science",
            "num_sections": 1,
            "section_numbers": [1],
            "shared_files": ["SIC Drop-In Sessions.md", "Grove Time.md", "Learning Goals.md"],
            "use_lcs_terminology": true,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: earlier, options: [.prettyPrinted])
        try data.write(to: file)

        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: file)
        configuration.setColourSchemeID("coastal-breeze", forSection: 1)
        try configuration.write(to: file)

        let saved: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        XCTAssertEqual(saved["use_lcs_terminology"] as? Bool, true)
        XCTAssertEqual(saved["shared_files"] as? [String], ["SIC Drop-In Sessions.md", "Grove Time.md", "Learning Goals.md"])
    }
}

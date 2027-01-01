import XCTest
@testable import QuartzTeachers

/// Runs `contracts/file-formats.json` — the two files both apps WRITE and the
/// Python then reads.
///
/// Everything else in these contracts describes behaviour. This describes a
/// FORMAT, and the failure mode is different in kind: a behaviour that differs
/// is a bug someone reports, while a format that drifts is a setting the site
/// build silently ignores, or a page published that a teacher held back.
///
/// Both halves have already caused a real one. `SectionAdder` was found
/// writing the OLD frontmatter key on both platforms — a section added through
/// the app was born in a schema everything else had moved off — and it was
/// missed because the TEST agreed with the code. A contract read by both sides
/// is the answer to a test that agrees with the code.
@MainActor
final class FileFormatsContractTests: XCTestCase {

    // MARK: - course_config.json

    /// Every key the contract documents is one this app really reads.
    ///
    /// Not the reverse — the app may read a key the contract has not caught up
    /// with, and that failure is caught by the count check below rather than
    /// by pretending this list is exhaustive.
    func testEveryDocumentedConfigKeyIsOneTheAppReads() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("courseConfigKeys")
        let source: String = try FileFormatsContractTests.readSource(
            "QuartzTeachers/Models/CourseConfiguration.swift"
        )
        for entry in try XCTUnwrap(section["keys"] as? [[String: Any]]) {
            let key: String = try XCTUnwrap(entry["key"] as? String)
            XCTAssertTrue(
                source.contains("\"\(key)\""),
                "contracts/file-formats.json documents \"\(key)\", which CourseConfiguration no longer "
                + "mentions. A key that has been renamed here and not there is a setting the Python "
                + "silently ignores."
            )
        }
    }

    /// And the reverse, as a count: if the app grows a key, this fails and
    /// somebody has to decide whether Windows needs to know about it.
    func testNoConfigKeyHasBeenAddedWithoutTellingWindows() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("courseConfigKeys")
        let documented: Int = try XCTUnwrap(section["keys"] as? [[String: Any]]).count
        let source: String = try FileFormatsContractTests.readSource(
            "QuartzTeachers/Models/CourseConfiguration.swift"
        )

        var found: Set<String> = []
        var search: Substring = source[...]
        while let range = search.range(of: "forKey: \"") {
            let rest: Substring = search[range.upperBound...]
            if let end = rest.firstIndex(of: "\"") {
                found.insert(String(rest[rest.startIndex..<end]))
            }
            search = rest
        }
        // `section_numbers` is read through its own accessor rather than
        // `forKey:`, so it is counted here deliberately.
        found.insert("section_numbers")

        let difference: [String] = found.symmetricDifference(Set(try documentedKeys())).sorted()
        XCTAssertEqual(
            found.count, documented,
            "CourseConfiguration reads \(found.count) keys and the contract documents \(documented). "
            + "The difference: \(difference). "
            + "Add it to contracts/file-formats.json — Windows writes this file too."
        )
    }

    /// The wizard's own answer keys — the second group, which a first draft
    /// of this contract missed entirely because they are written at creation
    /// rather than round-tripped by the settings form.
    func testTheWizardStillWritesItsAnswerKeys() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("courseConfigKeys")
        let group: [String: Any] = try XCTUnwrap(section["wizardAnswerKeys"] as? [String: Any])
        let wizard: String = try FileFormatsContractTests.readSource(
            "QuartzTeachers/Views/Wizard/NewCourseWizardView.swift"
        )
        for entry in try XCTUnwrap(group["keys"] as? [[String: Any]]) {
            let key: String = try XCTUnwrap(entry["key"] as? String)
            XCTAssertTrue(
                wizard.contains("\"\(key)\""),
                "The wizard no longer writes \"\(key)\". setup_course.py reads it as the default for a "
                + "question it would otherwise ASK, so dropping it hands the teacher's choice to the "
                + "Python's own default."
            )
        }
    }

    // MARK: - Frontmatter: who sees a page

    func testVisibilityIsReadAsTheContractSays() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("pageVisibility")
        let readingCases: [[String: Any]] = try XCTUnwrap(section["readingCases"] as? [[String: Any]])
        // A floor, for the reason the writing list gives below: a loop over a
        // list an edit has emptied passes having read nothing.
        XCTAssertGreaterThanOrEqual(
            readingCases.count, 59, "contracts/file-formats.json → pageVisibility.readingCases has shrunk"
        )
        for testCase in readingCases {
            let frontmatter: String = try XCTUnwrap(testCase["page"] as? String)
            let page: String = """
            ---
            \(frontmatter)
            ---

            The lesson.
            """
            // Every case carries `sectionLocal`, and the READ deliberately
            // does not use it: the build consults all four keys on every page
            // it copies, wherever that page lives. It is unwrapped anyway so
            // that a case written without it fails here rather than on
            // Windows, whose writing side still needs it.
            _ = try XCTUnwrap(
                testCase["sectionLocal"] as? Bool,
                "A reading case must still say whether the page is section-local: \(frontmatter)"
            )
            let visible: Bool = AssistPageVisibility.publishes(
                in: page,
                forSection: testCase["section"] as? Int ?? 1
            )
            var message: String = frontmatter
            if let reason = testCase["why"] as? String {
                message = frontmatter + " — " + reason
            }
            XCTAssertEqual(visible, testCase["expectVisible"] as? Bool, message)
        }
    }

    /// `pageText.cases` (#1247): a page saved with a byte-order mark has the
    /// settings and the words it has without one, by both ways the app reads
    /// a page: from its file, and from bytes it has read already.
    func testAPageWithAByteOrderMarkReadsAsItDoesWithoutOne() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("pageText")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "contracts/file-formats.json → pageText.cases has shrunk")
        let pageURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("byte-order-mark-\(UUID().uuidString).md")
        defer { try? FileManager.default.removeItem(at: pageURL) }
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            let bytes: Data = Data([0xEF, 0xBB, 0xBF]) + Data(page.utf8)
            try bytes.write(to: pageURL)
            let fromTheFile: String = try String(contentsOf: pageURL, encoding: .utf8)
            let fromTheBytes: String = try XCTUnwrap(SectionAdder.text(of: bytes), name)
            for text in [fromTheFile, fromTheBytes] {
                XCTAssertEqual(Data(text.utf8), Data(page.utf8), name)
                XCTAssertEqual(
                    AssistPageVisibility.publishes(in: text, forSection: 1), testCase["visible"] as? Bool, name
                )
                XCTAssertEqual(
                    PageFrontmatter.rawValue(forKey: "title", in: text), testCase["title"] as? String, name
                )
            }
        }
    }

    /// The writing rules, run as data rather than restated here.
    ///
    /// This test used to assert the OPPOSITE — that a page written as `draft:`
    /// kept that key, inverted — in sentences typed into this file. The
    /// contract said migrate, from 2026-09-07; the app kept inverting; and the
    /// suite stayed green for two days because the test agreed with the code
    /// instead of with the contract. Reading `writingCases` is what stops that
    /// happening again.
    ///
    /// Windows runs the same list as of 2026-09-19 —
    /// `FileFormatContractTests.TheWritingCasesInTheContractAreFollowed`,
    /// issue #138, which replaced five of these cases retyped into that file.
    /// Until then this comment said Windows did NOT run it, which was true when
    /// written and is the second time in two days this paragraph has been
    /// wrong: a claim about what the other side runs is how a divergence
    /// survives review, so it is worth re-checking rather than repeating.
    /// (Corrected from the Windows side, 2026-09-19, comment only.)
    func testTheLegacySpellingIsMigratedToTheCurrentOne() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("pageVisibility")
        let group: [String: Any] = try XCTUnwrap(section["writingCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(group["cases"] as? [[String: Any]])
        // A FLOOR, not a census — Windows' own runner carries one for the same
        // reason (`>= 10`, raised here to what the list holds today). A loop
        // over a list an edit has emptied passes having run nothing, which is
        // exactly the failure this whole file exists to prevent. Raise it when
        // cases are added; never lower it to make an edit go through.
        XCTAssertGreaterThanOrEqual(
            cases.count, 21,
            "contracts/file-formats.json → pageVisibility.writingCases has shrunk"
        )

        for testCase in cases {
            let before: String = try XCTUnwrap(testCase["before"] as? String)
            let why: String = (testCase["why"] as? String) ?? ""
            let result: (text: String, outcome: FrontmatterWriteOutcome) = AssistPageVisibility.setting(
                published: try XCTUnwrap(testCase["setVisible"] as? Bool),
                in: before,
                forSection: testCase["section"] as? Int ?? 1,
                isSectionLocal: try XCTUnwrap(testCase["sectionLocal"] as? Bool)
            )
            XCTAssertEqual(result.text, try XCTUnwrap(testCase["after"] as? String), why)
            XCTAssertEqual(
                result.outcome == .written, try XCTUnwrap(testCase["expectChanged"] as? Bool), why
            )
            // Since #186 a case may also say WHICH of the two unchanged
            // outcomes it expects: "the page already said it" and "the writer
            // declined" were both `changed: false`, and that is the lie #186
            // is about.
            if let expected = testCase["expectOutcome"] as? String {
                XCTAssertEqual(FileFormatsContractTests.outcomeName(result.outcome), expected, why)
            }
        }
    }

    /// The date and title writers take a key's continuation lines with it
    /// (GitHub #199), run as data. Compared as bytes: a check that the new
    /// value APPEARS passes the two-values-joined output this exists to stop,
    /// and Swift's `==` reads "\r\n" as one character.
    func testTheDateAndTitleWritersTakeAKeysWholeValue() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("datesAndTitles")
        let group: [String: Any] = try XCTUnwrap(section["writingCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(group["cases"] as? [[String: Any]])
        // A floor, for the reason the visibility list gives above.
        XCTAssertGreaterThanOrEqual(
            cases.count, 16, "contracts/file-formats.json → datesAndTitles.writingCases has shrunk"
        )
        for testCase in cases {
            let before: String = try XCTUnwrap(testCase["before"] as? String)
            let after: String = try XCTUnwrap(testCase["after"] as? String)
            let why: String = (testCase["why"] as? String) ?? ""
            let write: [String: Any] = try XCTUnwrap(testCase["write"] as? [String: Any])
            var written: String
            if let title = write["title"] as? String {
                written = PageFrontmatter.settingTitle(in: before, to: title)
            } else {
                let day: CalendarDay = try XCTUnwrap(CalendarDay(text: try XCTUnwrap(write["day"] as? String)))
                let key: String = try XCTUnwrap(write["key"] as? String)
                let result: (text: String, outcome: FrontmatterWriteOutcome) =
                    PageFrontmatter.settingCreated(in: before, key: key, to: day)
                written = result.text
                if let expected = testCase["expectOutcome"] as? String {
                    XCTAssertEqual(FileFormatsContractTests.outcomeName(result.outcome), expected, why)
                }
            }
            XCTAssertEqual(Data(written.utf8), Data(after.utf8), "\(why) — wrote \(written.debugDescription)")
        }
    }

    /// Shapes of an open value the contract list does not carry, run straight
    /// against the writer: an escaped `\"` and a doubled `''` do not close
    /// their quote; a value closed on its own line takes nothing below it; a
    /// quote that never closes inside the block takes nothing (that page does
    /// not build either way, and guessing where it ends would be worse).
    func testAnOpenValueRunsUntilItReallyCloses() {
        let escaped: String = "---\ntitle: \"Unit \\\" 1,\nDay 1\"\npublish: true\n---\nBody.\n"
        XCTAssertEqual(
            PageFrontmatter.settingTitle(in: escaped, to: "Unit 1, Day 2"),
            "---\ntitle: Unit 1, Day 2\npublish: true\n---\nBody.\n"
        )
        let doubled: String = "---\ntitle: 'Unit 1''s,\nDay 1'\npublish: true\n---\nBody.\n"
        XCTAssertEqual(
            PageFrontmatter.settingTitle(in: doubled, to: "Unit 1, Day 2"),
            "---\ntitle: Unit 1, Day 2\npublish: true\n---\nBody.\n"
        )
        let closed: String = "---\ntitle: \"Unit 1, Day 1\"\npublish: true\n---\nBody.\n"
        XCTAssertEqual(
            PageFrontmatter.settingTitle(in: closed, to: "Unit 1, Day 2"),
            "---\ntitle: Unit 1, Day 2\npublish: true\n---\nBody.\n"
        )
        let neverCloses: String = "---\ntitle: \"Unit 1,\npublish: true\n---\nBody.\n"
        XCTAssertEqual(
            PageFrontmatter.settingTitle(in: neverCloses, to: "Unit 1, Day 2"),
            "---\ntitle: Unit 1, Day 2\npublish: true\n---\nBody.\n"
        )
    }

    /// The two properties the case list cannot state as a before-and-after
    /// pair, both of them about a file this app did not write.
    func testMigrationLeavesAWindowsWrittenFileAsItFoundIt() throws {
        // A page saved on Windows carries CRLF. Migrating a line must put the
        // carriage return back, or that one line quietly becomes LF and the
        // teacher's next commit shows a whole-file change.
        let windowsWritten: String = "---\r\ntitle: Day one\r\ndraftSection1: true\r\n---\r\nBody.\r\n"
        let migrated = AssistPageVisibility.setting(
            published: true, in: windowsWritten, forSection: 1, isSectionLocal: false
        )
        XCTAssertEqual(migrated.outcome, .written)
        XCTAssertEqual(
            migrated.text,
            "---\r\ntitle: Day one\r\npublishForSection1: true\r\n---\r\nBody.\r\n"
        )

        // An INDENTED key belongs to some other mapping, not to the page. A
        // migration that touched it would change something the teacher never
        // asked about — so the page's own key is added instead.
        let nested: String = "---\nsomething:\n  draft: true\n---\nBody.\n"
        let added = AssistPageVisibility.setting(
            published: false, in: nested, forSection: 1, isSectionLocal: true
        )
        XCTAssertEqual(added.text, "---\npublish: false\nsomething:\n  draft: true\n---\nBody.\n")
    }

    // MARK: - Has this section ever been deployed to where it is going NOW?

    /// The marker is per DESTINATION, and that is the whole point of it.
    ///
    /// A course deployed to Netlify and then switched to Cloudflare has never
    /// been deployed to Cloudflare. Accepting the old marker as proof
    /// schedules the one deploy that will stop at a prompt at half six with
    /// nobody there.
    func testTheFirstDeployMarkerIsReadPerDestination() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("firstDeployMarkers")
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("markers-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: root) }

        // A course configured for Cloudflare, carrying only a NETLIFY marker.
        let courseURL: URL = root.appendingPathComponent("courses/MCV4U")
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent(".netlify_sites"), withIntermediateDirectories: true
        )
        try "{}".write(
            to: courseURL.appendingPathComponent(".netlify_sites/section1.json"),
            atomically: true, encoding: .utf8
        )
        let values: [String: Any] = ["course_code": "MCV4U", "deploy_target": "cloudflare_pages"]
        try JSONSerialization.data(withJSONObject: values)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        let course: Course = Course(
            code: "MCV4U",
            directoryURL: courseURL,
            configuration: try CourseConfiguration(
                contentsOf: courseURL.appendingPathComponent("course_config.json")
            )
        )

        XCTAssertFalse(
            DeployCommand.hasDeployedBefore(section: 1, in: course),
            "\((section["why"] as? String) ?? "")"
        )
        XCTAssertEqual(
            DeployCommand.firstDeployMarkerURL(forSection: 1, in: course)?.lastPathComponent,
            "section1.json"
        )
        XCTAssertTrue(
            DeployCommand.firstDeployMarkerURL(forSection: 1, in: course)?.path
                .contains(".cloudflare_sites") ?? false,
            "A Cloudflare course looks for its Cloudflare marker"
        )

        // A folder deploy keeps no marker and counts as always-deployed.
        let folderValues: [String: Any] = [
            "course_code": "MCV4U", "deploy_target": "local_folder", "deploy_folder_path": root.path,
        ]
        try JSONSerialization.data(withJSONObject: folderValues)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        let toFolder: Course = Course(
            code: "MCV4U",
            directoryURL: courseURL,
            configuration: try CourseConfiguration(
                contentsOf: courseURL.appendingPathComponent("course_config.json")
            )
        )
        XCTAssertNil(DeployCommand.firstDeployMarkerURL(forSection: 1, in: toFolder))
        XCTAssertTrue(DeployCommand.hasDeployedBefore(section: 1, in: toFolder))
    }

    // MARK: - Which remembered class dates are believed (#377)

    /// `sectionTimetable.believable`: the two bounds, and every case asked of
    /// the READER and of the WRITER separately — never a round trip alone,
    /// because a writer and a reader that both forgot the window would agree
    /// with each other and pass. A case not believed must be read as nothing
    /// remembered (with a line on the trail naming the date), and refused by
    /// the writer; a case believed must be read back and accepted.
    func testARememberedTimetableIsBelievedOnlyInsideTheWindow() throws {
        let section: [String: Any] = try FileFormatsContractTests.section("sectionTimetable")
        let believable: [String: Any] = try XCTUnwrap(section["believable"] as? [String: Any])
        XCTAssertEqual(believable["earliest"] as? String, SectionTimetableStore.earliestBelievable.text)
        XCTAssertEqual(believable["yearsAhead"] as? Int, SectionTimetableStore.yearsAheadBelievable)

        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("believable-\(UUID().uuidString)")
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U")
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: root)
        }
        let values: [String: Any] = ["course_code": "ICS3U", "section_numbers": [1]]
        try JSONSerialization.data(withJSONObject: values)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        let course: Course = Course(
            code: "ICS3U",
            directoryURL: courseURL,
            configuration: try CourseConfiguration(
                contentsOf: courseURL.appendingPathComponent("course_config.json")
            )
        )

        let cases: [[String: Any]] = try XCTUnwrap(believable["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8, "sectionTimetable.believable has shrunk")
        for testCase in cases {
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            let datesText: [String] = try XCTUnwrap(testCase["dates"] as? [String])
            let today: CalendarDay = try XCTUnwrap(CalendarDay(text: try XCTUnwrap(testCase["today"] as? String)))
            let believed: Bool = try XCTUnwrap(testCase["believed"] as? Bool)

            // The READER, given the file as another machine left it.
            let fileURL: URL = SectionTimetableStore.fileURL(forSection: 1, in: course)
            try FileManager.default.createDirectory(
                at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            let stored: [String: Any] = [
                "section": 1, "dates": datesText, "source": "block H", "recorded": today.text,
            ]
            try JSONSerialization.data(withJSONObject: stored).write(to: fileURL)
            let trailBefore: String = ActivityTrail.store.activityText(includingPrompts: true)
            let read: SectionTimetable? = try SectionTimetableStore.read(forSection: 1, in: course, today: today)
            let trailAfter: String = ActivityTrail.store.activityText(includingPrompts: true)
            let newTrail: String = String(trailAfter.dropFirst(trailBefore.count))
            if believed {
                XCTAssertNotNil(read, "reader, \(why): should be believed")
                XCTAssertFalse(newTrail.contains("set aside"), "reader, \(why): \(newTrail)")
            } else {
                XCTAssertNil(read, "reader, \(why): should be read as nothing remembered")
                var sortedDays: [CalendarDay] = []
                for text in datesText {
                    sortedDays.append(try XCTUnwrap(CalendarDay(text: text)))
                }
                sortedDays.sort()
                let impossible: CalendarDay = try XCTUnwrap(
                    SectionTimetableStore.firstDateThatCannotBeAClassDate(in: sortedDays, today: today),
                    "reader, \(why)"
                )
                XCTAssertTrue(
                    newTrail.contains("ICS3U/1 · " + SectionTimetableStore.setAsideTrailLine(naming: impossible)),
                    "reader, \(why): the trail should say the dates were set aside, got \(newTrail.debugDescription)"
                )
            }
            try FileManager.default.removeItem(at: fileURL)

            // The WRITER, asked to remember the same list with nothing on disk.
            do {
                let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
                    dates: datesText, source: "block H", forSection: 1, in: course, today: today
                )
                XCTAssertTrue(believed, "writer, \(why): should have been refused, planned \(plan.dates)")
            } catch SectionTimetableStore.Problem.cannotBeClassDates(_, _, let offenders) {
                XCTAssertFalse(believed, "writer, \(why): refused \(offenders)")
            }
        }
    }

    // MARK: - A section's custom domain (#904)

    /// Every case of `customDomainReading` through the app's own reader,
    /// the one the deploy's live-site link and the settings form use. The
    /// shared Python runs the same cases (scripts/test_custom_domains.py).
    func testACustomDomainIsReadTheContractsWay() throws {
        let rule: [String: Any] = try FileFormatsContractTests.section("customDomainReading")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let values: [String: Any] = try XCTUnwrap(testCase["config"] as? [String: Any])
            let destination: String = try XCTUnwrap(testCase["destination"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: Data())
            XCTAssertEqual(
                configuration.customDomain(forSection: 1, destinationType: destination),
                expected,
                name
            )
        }
    }

    // MARK: - Private

    private func documentedKeys() throws -> [String] {
        let section: [String: Any] = try FileFormatsContractTests.section("courseConfigKeys")
        var keys: [String] = []
        for entry in try XCTUnwrap(section["keys"] as? [[String: Any]]) {
            keys.append(try XCTUnwrap(entry["key"] as? String))
        }
        return keys
    }

    private static func repositoryRoot() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private static func readSource(_ relativePath: String) throws -> String {
        return try String(
            contentsOf: repositoryRoot().appendingPathComponent("mac-app").appendingPathComponent(relativePath),
            encoding: .utf8
        )
    }


    /// The contract's spelling of a writer's outcome (#186).
    static func outcomeName(_ outcome: FrontmatterWriteOutcome) -> String {
        switch outcome {
        case .written:
            return "written"
        case .alreadyRight:
            return "alreadyRight"
        case .noRoomForAKey:
            return "noRoomForAKey"
        }
    }
    /// One section of `contracts/file-formats.json`. Not private: the wizard's
    /// integration test reads `pageVisibility.keys` through it (#139).
    static func section(_ name: String) throws -> [String: Any] {
        let url: URL = repositoryRoot().appendingPathComponent("contracts/file-formats.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[name] as? [String: Any], "No \(name) in file-formats.json")
    }
}

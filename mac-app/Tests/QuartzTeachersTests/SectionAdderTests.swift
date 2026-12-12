import XCTest
@testable import QuartzTeachers

/// Adding a brand-new section to an existing course — the reverse of
/// removing one.
final class SectionAdderTests: XCTestCase {

    // MARK: - Functions

    /// `SectionAdder.extendedFrontmatter` on the page at `url`, written
    /// back when it changed: what adding a section does to one course-level
    /// page, which since #899 U4d-2 the step writes.
    @MainActor
    @discardableResult
    static func extendPage(at url: URL, toInclude sectionNumber: Int, created: String) -> SectionAdder.PageOutcome {
        guard let read = try? Data(contentsOf: url), let text = SectionAdder.text(of: read),
              let extended = SectionAdder.extendedFrontmatter(of: text, toInclude: sectionNumber, created: created) else {
            return .untouched
        }
        try? Data(extended.text.utf8).write(to: url)
        return extended.outcome
    }

    /// `SectionAdder.replicatedMarkdown` written to `destinationURL`: one
    /// sibling page as the new section holds it.
    @MainActor
    static func replicate(
        from sourceURL: URL, to destinationURL: URL, relativePath: String,
        course: Course, sectionNumber: Int, created: String
    ) throws {
        let bytes: Data = try SectionAdder.replicatedMarkdown(
            from: sourceURL, relativePath: relativePath, course: course, sectionNumber: sectionNumber, created: created
        )
        try bytes.write(to: destinationURL)
    }

    /// A working folder holding one course with sections 1 and 3 — a gap on
    /// purpose, since a teacher's section numbers need not be contiguous.
    @MainActor
    func makeWorkspace() throws -> (root: URL, course: Course) {
        let root: URL = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("add-section-\(UUID().uuidString)")
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U")
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section3"), withIntermediateDirectories: true)

        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1, 3],
            "num_sections": 2,
            "per_section_folders": ["All Classes", "Notes"],
            "per_section_files": ["Snippets.md", "Private Notes.md"],
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))

        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
        return (root, course)
    }

    @MainActor
    func testAddingASectionScaffoldsWhatTheWizardWould() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        try SectionAdder.addSection(2, to: course)

        let sectionURL: URL = course.sectionDirectoryURL(forSection: 2)
        let indexText: String = try String(contentsOf: sectionURL.appendingPathComponent("index.md"), encoding: .utf8)
        XCTAssertTrue(indexText.contains("title: Grade 11 Introduction to Computer Science, Section 2"),
                      "The landing page is titled the way the wizard titles one")
        XCTAssertTrue(indexText.contains("publish: true"))

        for folderName in ["All Classes", "Notes"] {
            let folderIndex: URL = sectionURL.appendingPathComponent(folderName).appendingPathComponent("index.md")
            XCTAssertTrue(FileManager.default.fileExists(atPath: folderIndex.path),
                          "\(folderName) should be scaffolded with its own index")
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: sectionURL.appendingPathComponent("Snippets.md").path),
                      "Per-section files should be scaffolded too")

        // Even with no sibling to imitate (the fixture's sections are bare
        // folders), the teacher's private pages start held back — that is
        // what keeps them from being published.
        let privateNotes: String = try String(contentsOf: sectionURL.appendingPathComponent("Private Notes.md"), encoding: .utf8)
        XCTAssertTrue(privateNotes.contains("publish: false"),
                      "Private Notes.md must start unpublished")
        let snippets: String = try String(contentsOf: sectionURL.appendingPathComponent("Snippets.md"), encoding: .utf8)
        XCTAssertTrue(snippets.contains("publish: true"),
                      "An ordinary per-section file still starts published")

        let reloaded: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(reloaded.sectionNumbers, [1, 2, 3], "The new number joins the settings, in order")
    }

    @MainActor
    func testAClubGetsNoGradeInItsTitle() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        // Rename the course a club: the code has no grade digit.
        course.configuration.courseName = "Coding Club"
        XCTAssertEqual(SectionAdder.gradeLabel(forCourseCode: "CODING"), "")
        XCTAssertEqual(SectionAdder.gradeLabel(forCourseCode: "SNC1W"), "Grade 9")
        XCTAssertEqual(SectionAdder.gradeLabel(forCourseCode: "ICS3U"), "Grade 11")
        XCTAssertEqual(SectionAdder.gradeLabel(forCourseCode: "ABC5X"), "Grade ?")
    }

    @MainActor
    func testAnExistingSectionIsRefused() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        XCTAssertThrowsError(try SectionAdder.addSection(3, to: course)) { error in
            XCTAssertTrue(error.localizedDescription.contains("already exists"),
                          "The refusal should say the section already exists")
        }
        let reloaded: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(reloaded.sectionNumbers, [1, 3], "A refused add changes nothing")
    }

    @MainActor
    func testALeftoverFolderIsNeverWrittenOver() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        // A section2 folder on disk but not in the settings — perhaps put
        // there by hand. Its content must survive an attempted add.
        let strayURL: URL = course.sectionDirectoryURL(forSection: 2)
        try FileManager.default.createDirectory(at: strayURL, withIntermediateDirectories: true)
        try "precious work".write(to: strayURL.appendingPathComponent("notes.md"), atomically: true, encoding: .utf8)

        XCTAssertThrowsError(try SectionAdder.addSection(2, to: course))
        let preserved: String = try String(contentsOf: strayURL.appendingPathComponent("notes.md"), encoding: .utf8)
        XCTAssertEqual(preserved, "precious work")
    }

    /// The Exemplar bug: a course whose sections keep some pages as
    /// unpublished drafts grew a new section whose copies of those pages
    /// were suddenly published. A new section must behave like the sections
    /// beside it, so each scaffolded file carries its sibling's frontmatter.
    @MainActor
    func testANewSectionKeepsItsSiblingsDraftsAndFlags() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let siblingSnippets: String = """
        ---
        title: Snippets
        draft: true
        created: 2020-01-15T07:00:00.000-0400
        transcludeTitleSize: h2
        ---
        Kept out of the published site on purpose.
        """
        try siblingSnippets.write(to: course.sectionDirectoryURL(forSection: 1).appendingPathComponent("Snippets.md"), atomically: true, encoding: .utf8)

        let siblingIndex: String = """
        ---
        title: Grade 11 Introduction to Computer Science, Section 1
        created: 2020-01-15T07:00:00.000-0400
        enableToc: false
        excludeBacklinks: true
        draft: false
        ---
        # Most Recent Class
        """
        try siblingIndex.write(to: course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md"), atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let newSnippets: String = try String(contentsOf: course.sectionDirectoryURL(forSection: 2).appendingPathComponent("Snippets.md"), encoding: .utf8)
        XCTAssertTrue(newSnippets.contains("draft: true"),
                      "A page the siblings keep as a draft must start as a draft here too")
        XCTAssertTrue(newSnippets.contains("transcludeTitleSize: h2"),
                      "Display flags the teacher set should carry over")
        XCTAssertFalse(newSnippets.contains("2020-01-15"),
                       "created: should be freshened, not copied. The sibling's date is "
                       + "deliberately in the PAST: this assertion used to use a date that was "
                       + "\"today\" when it was written, and it began failing on 2026-09-08 when "
                       + "the clock reached it — the freshened value it was proving correct was "
                       + "the very string it was checking for.")

        let newIndex: String = try String(contentsOf: course.sectionDirectoryURL(forSection: 2).appendingPathComponent("index.md"), encoding: .utf8)
        XCTAssertTrue(newIndex.contains("title: Grade 11 Introduction to Computer Science, Section 2"),
                      "The landing page takes its sibling's title with the number swapped")
        XCTAssertTrue(newIndex.contains("enableToc: false"))
        XCTAssertTrue(newIndex.contains("excludeBacklinks: true"))
    }

    /// A page at the course level belongs to every section, and each
    /// section decides for itself when it appeared and whether it is
    /// published. A section added later must gain its own pair of keys, or
    /// it builds those pages with no date and no publishing state.
    @MainActor
    func testAddingASectionGivesCourseLevelPagesTheirOwnKeys() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        title: Learning Goals
        createdSection1: 2026-09-08T07:00:00.000
        publishForSection1: true
        createdSection3: 2026-09-08T07:00:00.000
        publishForSection3: false
        enableToc: false
        ---
        A page with `draft: true` in its frontmatter is skipped.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Learning Goals.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("createdSection2:"),
                      "The new section needs its own created date")
        XCTAssertTrue(updated.contains("publishForSection2: true"),
                      "It takes the LOWEST existing section's publishing state")
        XCTAssertTrue(updated.contains("createdSection1: 2026-09-08T07:00:00.000"),
                      "The sections already there are untouched")
        XCTAssertTrue(updated.contains("publishForSection3: false"),
                      "Including one deliberately held back")
        XCTAssertTrue(updated.contains("enableToc: false"),
                      "Everything else in the frontmatter survives")
        XCTAssertEqual(updated.components(separatedBy: "draft: true").count - 1, 1,
                       "Prose that mentions draft: true is not metadata and is left alone")
    }

    /// A course made before the `draft:` → `publish:` rename still carries
    /// `draftSectionN`, whose polarity is the OPPOSITE. Carrying that value
    /// across unchanged would publish a page the teacher had held back, so
    /// the old key is read and inverted.
    @MainActor
    func testALegacyDraftSectionKeyIsReadAndInverted() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        title: Held Back Everywhere
        createdSection1: 2026-09-08T07:00:00.000
        draftSection1: true
        ---
        Not ready for students yet.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Held Back Everywhere.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("publishForSection2: false"),
                      "draftSection1: true means held back, so the new section is publish false")
        XCTAssertFalse(updated.contains("publishForSection2: true"),
                       "Inverting the polarity is the whole point — this would publish it")
        XCTAssertTrue(updated.contains("draftSection1: true"),
                      "The existing section's own key is left exactly as it was")
    }

    /// The legacy key with a value that is not literally `true`.
    ///
    /// `draftSection1: yes` holds a page back — YAML 1.1's `yes` is the
    /// boolean true, and the build reads it that way. Comparing the value with
    /// the literal string "true" said otherwise, and PUBLISHED the page into
    /// the new section while the build went on hiding the original. Measured
    /// against the real image on 2026-09-18; the table is in
    /// contracts/file-formats.json → pageVisibility.readingCases.
    @MainActor
    func testALegacyDraftValueIsReadTheWayTheBuildReadsIt() throws {
        let heldBack: [String] = ["yes", "on", "True", "ON", "\"true\"", "TrUe"]
        let published: [String] = ["false", "no", "off", "maybe", "\"yes\"", "1"]

        for value in heldBack + published {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            title: Held Back
            createdSection1: 2026-09-08T07:00:00.000
            draftSection1: \(value)
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Held Back.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            let expected: String = heldBack.contains(value) ? "false" : "true"
            XCTAssertTrue(
                updated.contains("publishForSection2: \(expected)"),
                "draftSection1: \(value) should carry across as publishForSection2: \(expected)"
            )
        }
    }

    /// A draft value this app cannot read is carried across as HELD BACK.
    /// A page wrongly held back is one a teacher notices and fixes; a page
    /// wrongly published is one nobody notices at all.
    @MainActor
    func testAnUnreadableLegacyValueCarriesAcrossAsHeldBack() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        title: Unreadable
        createdSection1: 2026-09-08T07:00:00.000
        draftSection1: !!str true
        ---
        Body.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Unreadable.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("publishForSection2: false"))
    }

    /// The CURRENT key's value is copied character for character, whatever it
    /// says. That is what makes the copy safe: whatever the build makes of the
    /// original it makes of the copy, so no reader standing between the two
    /// can invert it by misreading it.
    @MainActor
    func testTheCurrentKeysValueIsCopiedExactly() throws {
        for value in ["true", "false", "oN", "maybe", "\"False\"", "no # for now"] {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            title: Carried Across
            createdSection1: 2026-09-08T07:00:00.000
            publishForSection1: \(value)
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Carried Across.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            XCTAssertTrue(
                updated.contains("publishForSection2: \(value)"),
                "publishForSection1: \(value) should be copied as it stands"
            )
        }
    }

    /// The build keeps the LAST of two identical keys, so the carry has to
    /// read the last one too. Taking the first published a page into the new
    /// section that the build was hiding.
    @MainActor
    func testTheLastOfTwoIdenticalKeysIsTheOneCarriedAcross() throws {
        let pages: [(frontmatter: String, expected: String)] = [
            ("publishForSection1: true\npublishForSection1: false", "false"),
            ("publishForSection1: false\npublishForSection1: true", "true"),
            ("draftSection1: false\ndraftSection1: true", "false"),
        ]
        for page in pages {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            createdSection1: 2026-09-08T07:00:00.000
            \(page.frontmatter)
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Twice.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            XCTAssertTrue(
                updated.contains("publishForSection2: \(page.expected)"),
                "\(page.frontmatter) should carry across as \(page.expected)"
            )
        }
    }

    /// A legacy value written on the line BELOW its key. The build reads it
    /// and holds the page back; a carry that looked only at the key's own line
    /// saw an empty value, called it "not a draft", and published it.
    @MainActor
    func testALegacyValueOnTheNextLineIsCarriedAcrossAsHeldBack() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        createdSection1: 2026-09-08T07:00:00.000
        draftSection1:
          true
        ---
        Body.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Below.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("publishForSection2: false"))
        XCTAssertFalse(updated.contains("publishForSection2: true"))
    }

    /// A key with nothing after it is a null, which PUBLISHES the page. The
    /// copy keeps it a null rather than deciding for the teacher.
    @MainActor
    func testAKeyWithNothingAfterItIsCarriedAcrossAsItStands() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        createdSection1: 2026-09-08T07:00:00.000
        publishForSection1:
        title: Learning Goals
        ---
        Body.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Null.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("publishForSection2:\n"))
        XCTAssertFalse(updated.contains("publishForSection2: false"))
    }

    /// The CURRENT key's value can run onto the next line too, and then it
    /// cannot be copied onto another key's line at all.
    @MainActor
    func testACurrentValueOnTheNextLineIsCarriedAcrossAsHeldBack() throws {
        for frontmatter in ["publishForSection1:\n  false", "publishForSection1: >-\n  false"] {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            createdSection1: 2026-09-08T07:00:00.000
            \(frontmatter)
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Below.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            XCTAssertTrue(updated.contains("publishForSection2: false"), frontmatter)
            XCTAssertFalse(updated.contains("publishForSection2: true"), frontmatter)
        }
    }

    /// A legacy key with NOTHING after it is not a draft — `_as_bool` of null
    /// is false — so the new section is published, like the old one.
    @MainActor
    func testAnEmptyLegacyValueIsCarriedAcrossAsPublished() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        createdSection1: 2026-09-08T07:00:00.000
        draftSection1:
        title: Learning Goals
        ---
        Body.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("EmptyDraft.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertTrue(updated.contains("publishForSection2: true"))
    }

    /// A LEGACY value whose key line looks complete, with a value under it.
    ///
    /// `publishValue` asks the one reader, so correcting the reader (issue
    /// #176) moved what a new section inherits here. Measured 2026-09-19:
    /// `draftSection1: false` with `  x` under it reaches the site as the
    /// plain scalar `"false x"`, which `_as_bool` cannot make a boolean of, so
    /// the page is PUBLISHED — and until this landed the mac carried that
    /// across as `true` on the strength of reading the key's line alone.
    ///
    /// **Neither app reproduces the site here and neither is trying to.** Both
    /// err HELD BACK, which is the documented preference — a page wrongly held
    /// back is one a teacher notices and fixes — and it is what
    /// `setup_course.per_section_frontmatter` writes. Windows pins the same
    /// rows in `SectionCarryVisibilityTests
    /// .ALegacyValueThatRunsOntoTheNextLineIsHeldBack`.
    @MainActor
    func testALegacyValueThatRunsOntoTheNextLineIsCarriedAcrossAsHeldBack() throws {
        for keyLine in [
            "draftSection1: false", "draftSection1: no", "draftSection1: true",
            "draftSection1: yes", "draftSection1:", "draftSection1: >-",
        ] {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            createdSection1: 2026-09-08T07:00:00.000
            \(keyLine)
              x
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Continues.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            XCTAssertTrue(updated.contains("publishForSection2: false"), keyLine)
            XCTAssertFalse(updated.contains("publishForSection2: true"), keyLine)
        }
    }

    /// And the same key lines with NOTHING under them are read normally, so
    /// the theory above cannot pass for the wrong reason.
    @MainActor
    func testALegacyValueOnItsOwnIsStillReadNormally() throws {
        for row in [
            (keyLine: "draftSection1: false", carried: "publishForSection2: true"),
            (keyLine: "draftSection1: no", carried: "publishForSection2: true"),
            (keyLine: "draftSection1: true", carried: "publishForSection2: false"),
            (keyLine: "draftSection1: yes", carried: "publishForSection2: false"),
        ] {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }

            let shared: String = """
            ---
            createdSection1: 2026-09-08T07:00:00.000
            \(row.keyLine)
            title: Learning Goals
            ---
            Body.
            """
            let sharedURL: URL = course.directoryURL.appendingPathComponent("Alone.md")
            try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
            XCTAssertTrue(updated.contains(row.carried), row.keyLine)
        }
    }

    /// A page written with plain `created:` applies to every section
    /// already, including the new one. Splitting it would change what the
    /// existing sections show, so it is left exactly as it is.
    @MainActor
    func testAPlainCreatedDateIsLeftAlone() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let shared: String = """
        ---
        title: Help Sessions
        created: 2026-09-08T07:00:00.000
        draft: false
        ---
        Thursdays at lunch.
        """
        let sharedURL: URL = course.directoryURL.appendingPathComponent("Help Sessions.md")
        try shared.write(to: sharedURL, atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let updated: String = try String(contentsOf: sharedURL, encoding: .utf8)
        XCTAssertEqual(updated, shared, "A page with no per-section keys is not rewritten")
    }

    /// The other Exemplar bug: SNC1W is named "Grade 9 Science", and the
    /// scaffolded title read "Grade 9 Grade 9 Science, Section 3".
    @MainActor
    func testTheGradeSwitchAloneDecidesTheTitle() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        course.configuration.courseName = "Introduction to Computer Science"
        XCTAssertEqual(SectionAdder.sectionTitle(for: course, sectionNumber: 2),
                       "Grade 11 Introduction to Computer Science, Section 2")

        // Deliberately literal: the switch alone decides, even when the
        // name already carries the grade — the settings WARN about the
        // repetition, and resolving it is the teacher's call.
        course.configuration.courseName = "Computer Science, Grade 11, U"
        XCTAssertEqual(SectionAdder.sectionTitle(for: course, sectionNumber: 2),
                       "Grade 11 Computer Science, Grade 11, U, Section 2")

        // The switch is per section, like the marker: off for this one
        // turns the grade off entirely, and only here.
        course.configuration.setShowsGradeInTitle(false, forSection: 2)
        course.configuration.courseName = "Introduction to Computer Science"
        XCTAssertEqual(SectionAdder.sectionTitle(for: course, sectionNumber: 2),
                       "Introduction to Computer Science, Section 2")
        XCTAssertTrue(course.configuration.showsGradeInTitle(forSection: 3),
                      "Another section keeps its own default")
    }

    /// The warning that keeps the literal switch honest: it appears
    /// exactly when the grade would repeat, and never otherwise.
    @MainActor
    func testTheGradeRepetitionWarning() {
        XCTAssertNotNil(CourseConfiguration.gradeInTitleWarning(
            courseName: "Computer Science, Grade 11, U", courseCode: "ICS3U", showsGrade: true))
        XCTAssertNotNil(CourseConfiguration.gradeInTitleWarning(
            courseName: "Grade 11 Computer Science", courseCode: "ICS3U", showsGrade: true))
        XCTAssertNil(CourseConfiguration.gradeInTitleWarning(
            courseName: "Computer Science", courseCode: "ICS3U", showsGrade: true),
            "A clean name earns no warning")
        XCTAssertNil(CourseConfiguration.gradeInTitleWarning(
            courseName: "Computer Science, Grade 11, U", courseCode: "ICS3U", showsGrade: false),
            "With the switch off there is nothing to warn about")
        XCTAssertNil(CourseConfiguration.gradeInTitleWarning(
            courseName: "Coding Club", courseCode: "CODING", showsGrade: true),
            "A club has no grade to repeat")
    }

    @MainActor
    func testTheSuggestionIsTheSmallestFreeNumber() {
        XCTAssertEqual(SectionAdder.suggestedNumber(existing: [1, 3]), 2)
        XCTAssertEqual(SectionAdder.suggestedNumber(existing: [1, 2, 3]), 4)
        XCTAssertEqual(SectionAdder.suggestedNumber(existing: [2, 4, 5]), 1,
                       "Sections need not start at 1, so 1 can be the one that is missing")
        XCTAssertEqual(SectionAdder.suggestedNumber(existing: []), 1)
    }

    @MainActor
    func testTypedEntriesAreJudgedLikeTheWizardJudgesThem() {
        // Nothing typed yet: no warning, but nothing to add either.
        XCTAssertNil(SectionAdder.entryProblem("", existing: [1], courseCode: "ICS3U"))
        XCTAssertFalse(SectionAdder.entryIsAddable("", existing: [1]))

        // A duplicate is called out by name.
        XCTAssertEqual(SectionAdder.entryProblem("1", existing: [1], courseCode: "ICS3U"),
                       "Section 1 of ICS3U already exists.")
        XCTAssertFalse(SectionAdder.entryIsAddable("1", existing: [1]))

        // Zero is not a section, said the same careful way the wizard says it.
        XCTAssertEqual(SectionAdder.entryProblem("0", existing: [1], courseCode: "ICS3U"),
                       "“0” isn’t a section number — sections are 1 or higher.")

        // A fresh number passes without comment.
        XCTAssertNil(SectionAdder.entryProblem("2", existing: [1], courseCode: "ICS3U"))
        XCTAssertTrue(SectionAdder.entryIsAddable("2", existing: [1]))
    }

    @MainActor
    func testTheTimestampMatchesTheWizardsForm() {
        let stamp: String = SectionAdder.timestamp(for: Date(timeIntervalSince1970: 1_754_800_000))
        // e.g. 2026-08-10T14:26:40.000-0400 — digits, T, and a zone offset
        // with no colon, exactly as the wizard writes it.
        let pattern: String = #"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.000[+-]\d{4}$"#
        XCTAssertNotNil(stamp.range(of: pattern, options: .regularExpression),
                        "\(stamp) should match the wizard's created: form")
    }

    // MARK: - Quoted per-section keys (GitHub #408)

    /// Which lines are per-section keys is the READER's answer: a quoted key
    /// counts, and so does a key with nothing after it on a page saved with
    /// Windows line endings. The shared contract case
    /// (`sectionNumbers.addingKeysToAPage`, "the per-section keys written with
    /// quotes") runs the whole page; this pins the matcher itself.
    @MainActor
    func testAQuotedKeyIsAPerSectionKey() {
        XCTAssertEqual(SectionAdder.perSectionKeyNumber(in: "\"publishForSection1\": false"), 1)
        XCTAssertEqual(SectionAdder.perSectionKeyNumber(in: "'createdSection12': 2026-09-08"), 12)
        XCTAssertEqual(SectionAdder.perSectionKeyNumber(in: "draftSection3: true"), 3)
        XCTAssertEqual(SectionAdder.perSectionKeyNumber(in: "publishForSection1:\r"), 1)
        XCTAssertEqual(SectionAdder.perSectionKeyNumber(in: "publishForSection2 : false"), 2)
        XCTAssertNil(SectionAdder.perSectionKeyNumber(in: "publishForSection1:false"), "not a key to YAML")
        XCTAssertNil(SectionAdder.perSectionKeyNumber(in: "  publishForSection1: false"), "nested, not top level")
        XCTAssertNil(SectionAdder.perSectionKeyNumber(in: "publishForSection: false"))
        XCTAssertNil(SectionAdder.perSectionKeyNumber(in: "publish: false"))
    }

    /// A page that already carries the new section's keys QUOTED is left
    /// alone, rather than given a second, unquoted copy of each.
    @MainActor
    func testAPageAlreadyCarryingTheNewSectionsQuotedKeysIsLeftAlone() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("quoted-keys-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }

        let before: String = "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1: false\n\"createdSection2\": 2026-09-20T07:00:00.000-0400\n"
            + "\"publishForSection2\": false\n---\nBody.\n"
        let pageURL: URL = folder.appendingPathComponent("Loops.md")
        try Data(before.utf8).write(to: pageURL)

        SectionAdderTests.extendPage(
            at: pageURL, toInclude: 2, created: "2026-09-25T07:00:00.000-0400"
        )

        let written: Data = try Data(contentsOf: pageURL)
        XCTAssertEqual(written, Data(before.utf8), String(decoding: written, as: UTF8.self))
    }

    // MARK: - However the frontmatter is fenced (GitHub #175)

    /// The whole road, through `addSection`: a course-level page HIDDEN in
    /// section 1, saved with Windows line endings. It used to be skipped —
    /// the old finder wanted exactly `---` on the first line — and a page with
    /// no key for a section is SHOWN in it, so the new section published a
    /// page the teacher had hidden. The rest of the file must not move.
    @MainActor
    func testAHiddenWindowsPageStaysHiddenInTheNewSection() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let before: String = "---\r\ntitle: Loops\r\ncreatedSection1: 2026-09-08T07:00:00.000-0400\r\n"
            + "publishForSection1: false\r\n---\r\nBody line one.\r\n"
        let pageURL: URL = course.directoryURL.appendingPathComponent("Loops.md")
        try Data(before.utf8).write(to: pageURL)

        try SectionAdder.addSection(2, to: course)

        let written: String = String(decoding: try Data(contentsOf: pageURL), as: UTF8.self)
        let created: String = try XCTUnwrap(
            SectionAdderTests.value(ofKey: "createdSection2", in: written),
            "the page got no key for the new section: \(written.debugDescription)"
        )
        let expected: String = "---\r\ntitle: Loops\r\ncreatedSection1: 2026-09-08T07:00:00.000-0400\r\n"
            + "publishForSection1: false\r\ncreatedSection2: \(created)\r\n"
            + "publishForSection2: false\r\n---\r\nBody line one.\r\n"
        XCTAssertEqual(Data(written.utf8), Data(expected.utf8), written.debugDescription)
    }

    /// The same through `addSection` for a four-dash fence, also hidden.
    @MainActor
    func testAHiddenFourDashPageStaysHiddenInTheNewSection() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let before: String = "----\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1: false\n----\nBody line one.\n"
        let pageURL: URL = course.directoryURL.appendingPathComponent("Shared/Loops.md")
        try FileManager.default.createDirectory(
            at: pageURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        try Data(before.utf8).write(to: pageURL)

        try SectionAdder.addSection(2, to: course)

        let written: String = String(decoding: try Data(contentsOf: pageURL), as: UTF8.self)
        let created: String = try XCTUnwrap(
            SectionAdderTests.value(ofKey: "createdSection2", in: written),
            "the page got no key for the new section: \(written.debugDescription)"
        )
        let expected: String = "----\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1: false\ncreatedSection2: \(created)\n"
            + "publishForSection2: false\n----\nBody line one.\n"
        XCTAssertEqual(written, expected)
    }

    /// A section's pages copied into the new one: on a landing page fenced
    /// with four dashes, the title and date are replaced and NOTHING else —
    /// not the fence, not the body. (The old copy rebuilt "---" plus the block
    /// and cut the old text by a character count; with this fence it did not
    /// find the block at all and copied the old title and date across.)
    @MainActor
    func testACopiedFourDashLandingPageKeepsItsFenceAndBody() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let source: String = "----\ntitle: Grade 11 Introduction to Computer Science, Section 1\n"
            + "created: 2026-08-10T14:30:00.000-0400\npublish: true\n----\n# Most Recent Class\n![[Unit 1, Day 2]]\n"
        let sourceURL: URL = course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md")
        try Data(source.utf8).write(to: sourceURL)
        let destinationURL: URL = root.appendingPathComponent("copied-index.md")

        try SectionAdderTests.replicate(
            from: sourceURL, to: destinationURL, relativePath: "index.md",
            course: course, sectionNumber: 2, created: "2026-09-25T07:00:00.000-0400"
        )

        let expected: String = "----\ntitle: Grade 11 Introduction to Computer Science, Section 2\n"
            + "created: 2026-09-25T07:00:00.000-0400\npublish: true\n----\n# Most Recent Class\n![[Unit 1, Day 2]]\n"
        XCTAssertEqual(try String(contentsOf: destinationURL, encoding: .utf8), expected)
    }

    /// And a landing page saved with Windows line endings keeps them: the
    /// replaced lines end the way the lines they replace ended, and the
    /// title read from it carries no carriage return into the new one.
    @MainActor
    func testACopiedWindowsLandingPageKeepsItsLineEndings() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let source: String = "---\r\ntitle: Grade 11 Introduction to Computer Science, Section 1\r\n"
            + "created: 2026-08-10T14:30:00.000-0400\r\npublish: true\r\n---\r\n# Most Recent Class\r\n"
        let sourceURL: URL = course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md")
        try Data(source.utf8).write(to: sourceURL)
        let destinationURL: URL = root.appendingPathComponent("copied-index.md")

        try SectionAdderTests.replicate(
            from: sourceURL, to: destinationURL, relativePath: "index.md",
            course: course, sectionNumber: 2, created: "2026-09-25T07:00:00.000-0400"
        )

        let expected: String = "---\r\ntitle: Grade 11 Introduction to Computer Science, Section 2\r\n"
            + "created: 2026-09-25T07:00:00.000-0400\r\npublish: true\r\n---\r\n# Most Recent Class\r\n"
        let written: Data = try Data(contentsOf: destinationURL)
        XCTAssertEqual(written, Data(expected.utf8), String(decoding: written, as: UTF8.self).debugDescription)
        XCTAssertEqual(
            SectionAdder.sectionTitle(for: course, sectionNumber: 2),
            "Grade 11 Introduction to Computer Science, Section 2"
        )
    }

    /// Rule 5: adding a section writes into pages the teacher never opened,
    /// so the trail says it happened and how many shared pages it touched —
    /// and names none of them. Counted, not assumed: the plain page with no
    /// per-section keys is left alone and is not counted.
    @MainActor
    func testAddingASectionLeavesALineOnTheTrail() throws {
        let (root, course) = try makeWorkspace()
        let scratchFolderURL: URL = root.appendingPathComponent("trail", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchFolderURL)
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: root)
        }

        let keyed: String = "----\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1: false\n----\nBody.\n"
        try Data(keyed.utf8).write(to: course.directoryURL.appendingPathComponent("Loops.md"))
        let plain: String = "---\ntitle: Plain\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n"
        try Data(plain.utf8).write(to: course.directoryURL.appendingPathComponent("Plain.md"))

        try SectionAdder.addSection(2, to: course)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains(SectionAdder.trailLine(sectionNumber: 2, pagesGivenKeys: 1)),
            "the line says a section was added and counts the one page given keys: \(trail)"
        )
        XCTAssertTrue(trail.contains("ICS3U/2"), trail)
        XCTAssertFalse(trail.contains("Loops"), "no page is named: \(trail)")
    }

    /// A refused add writes nothing: the trail would otherwise say a section
    /// exists that does not.
    @MainActor
    func testARefusedAddLeavesNoLine() throws {
        let (root, course) = try makeWorkspace()
        let scratchFolderURL: URL = root.appendingPathComponent("trail", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchFolderURL)
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: root)
        }

        XCTAssertThrowsError(try SectionAdder.addSection(1, to: course))
        XCTAssertFalse(
            ActivityTrail.store.activityText(includingPrompts: true).contains("added section"),
            "a section that already exists was refused, so nothing was added"
        )
    }

    /// A page whose section-1 setting sits on the line BELOW its key, on a
    /// four-dash fence, hidden. The pair must go after the whole value — put
    /// between key and value it left section 1 with no setting (published)
    /// and section 2 reading "false false" (also published) — and the new
    /// section is held back, counted on the trail as a setting that could not
    /// be read (review of #175).
    @MainActor
    func testASettingOnTheLineBelowItsKeyStaysWholeAndHidden() throws {
        let (root, course) = try makeWorkspace()
        let scratchFolderURL: URL = root.appendingPathComponent("trail", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchFolderURL)
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: root)
        }

        let before: String = "----\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1:\n  false\n----\nBody line one.\n"
        let pageURL: URL = course.directoryURL.appendingPathComponent("Loops.md")
        try Data(before.utf8).write(to: pageURL)

        try SectionAdder.addSection(2, to: course)

        let written: String = String(decoding: try Data(contentsOf: pageURL), as: UTF8.self)
        let created: String = try XCTUnwrap(
            SectionAdderTests.value(ofKey: "createdSection2", in: written), written.debugDescription
        )
        let expected: String = "----\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1:\n  false\ncreatedSection2: \(created)\n"
            + "publishForSection2: false\n----\nBody line one.\n"
        XCTAssertEqual(written, expected)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains(
                SectionAdder.trailLine(sectionNumber: 2, pagesGivenKeys: 1, pagesKeptHiddenUnreadable: 1)
            ),
            trail
        )
    }

    /// A section's landing page copied into a new one, its date on the line
    /// BELOW the key (GitHub #199): the new date replaces the old one whole.
    /// Replacing the key's line alone left the old date underneath, and the
    /// new section's page read the two dates joined.
    @MainActor
    func testACopiedLandingPageTakesADateBelowItsKeyAway() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let source: String = "---\ntitle:\n  Grade 11 Introduction to Computer Science, Section 1\n"
            + "created:\n  2026-08-10T14:30:00.000-0400\npublish: true\n---\n# Most Recent Class\n"
        let sourceURL: URL = course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md")
        try Data(source.utf8).write(to: sourceURL)
        let destinationURL: URL = root.appendingPathComponent("copied-index.md")

        try SectionAdderTests.replicate(
            from: sourceURL, to: destinationURL, relativePath: "index.md",
            course: course, sectionNumber: 2, created: "2026-09-25T07:00:00.000-0400"
        )

        // The title below its key is not one `sectionTitle` can read, so the
        // wizard's form stands in — and it too replaces the old title whole.
        let expected: String = "---\ntitle: \(SectionAdder.sectionTitle(for: course, sectionNumber: 2))\n"
            + "created: 2026-09-25T07:00:00.000-0400\npublish: true\n---\n# Most Recent Class\n"
        XCTAssertEqual(try String(contentsOf: destinationURL, encoding: .utf8), expected)
    }

    /// The same for the frontmatter a missing file is scaffolded from.
    @MainActor
    func testAScaffoldTakesADateBelowItsKeyAway() throws {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("scaffold-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let siblingURL: URL = root.appendingPathComponent("Snippets.md")
        try Data("---\ntitle: Snippets\ncreated: >-\n  2026-08-10T14:30:00.000-0400\npublish: true\n---\nBody.\n".utf8)
            .write(to: siblingURL)

        let frontmatter: String = SectionAdder.scaffoldFrontmatter(
            sibling: siblingURL, replacingTitleWith: nil, created: "2026-09-25T07:00:00.000-0400"
        )
        XCTAssertEqual(frontmatter, "title: Snippets\ncreated: 2026-09-25T07:00:00.000-0400\npublish: true")
    }

    /// #575: a course name holding ": ". The sibling's title may already be
    /// quoted (setup and this file write it that way now), single-quoted by
    /// hand, or plain and broken (a course made before the fix); each is read
    /// back, keeps its wording, and the new section's title is quoted. Before
    /// #575 the quoted ones lost the teacher's wording to the form's, and
    /// every one was written plain — a front page the build could not read.
    @MainActor
    func testAQuotedOrBrokenSiblingTitleIsReadBackAndQuoted() throws {
        let siblings: [(written: String, expected: String)] = [
            ("title: \"Grade 11 Physics: Mechanics, Section 1\"", "title: \"Grade 11 Physics: Mechanics, Section 2\""),
            ("title: 'Grade 11 Rock ''n'' Roll: Live, Section 1'", "title: \"Grade 11 Rock 'n' Roll: Live, Section 2\""),
            ("title: Grade 11 Physics: Mechanics, Section 1", "title: \"Grade 11 Physics: Mechanics, Section 2\""),
            ("title: 'Tis the Season, Section 1", "title: \"'Tis the Season, Section 2\""),
            ("title: \"Grade 11 \\\"Real\\\" World, Section 1\"", "title: Grade 11 \"Real\" World, Section 2"),
        ]
        for sibling in siblings {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }
            let siblingIndex: URL = course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md")
            try "---\n\(sibling.written)\ncreated: 2026-09-01T08:00:00.000-0400\npublish: true\n---\n# Welcome\n"
                .write(to: siblingIndex, atomically: true, encoding: .utf8)

            try SectionAdder.addSection(2, to: course)

            let written: String = try String(
                contentsOf: course.sectionDirectoryURL(forSection: 2).appendingPathComponent("index.md"),
                encoding: .utf8
            )
            let titleValue: String = try XCTUnwrap(SectionAdderTests.value(ofKey: "title", in: written), written)
            XCTAssertEqual("title: " + titleValue, sibling.expected, sibling.written)
        }
    }

    /// A double-quoted sibling this reader cannot decode — a YAML-only escape
    /// such as `\x3A`, or a comment after the closing quote — gives the
    /// wizard's form, which is what an unreadable sibling has always given.
    @MainActor
    func testASiblingTitleOnlyYAMLCouldDecodeFallsBackToTheForm() throws {
        for written in ["title: \"Grade 11 Physics\\x3A Mechanics, Section 1\"",
                        "title: \"Grade 11 Physics: Mechanics, Section 1\" # mine"] {
            let (root, course) = try makeWorkspace()
            defer { try? FileManager.default.removeItem(at: root) }
            let siblingIndex: URL = course.sectionDirectoryURL(forSection: 1).appendingPathComponent("index.md")
            try "---\n\(written)\npublish: true\n---\n".write(to: siblingIndex, atomically: true, encoding: .utf8)

            XCTAssertEqual(SectionAdder.sectionTitle(for: course, sectionNumber: 2),
                           "Grade 11 Introduction to Computer Science, Section 2", written)
        }
        XCTAssertEqual(SectionAdder.plainTitle(fromValue: "Labs"), "Labs")
        XCTAssertEqual(SectionAdder.plainTitle(fromValue: "'Tis open"), "'Tis open",
                       "a quote that never closes is taken as written")
    }

    /// The scaffold taken from a sibling's frontmatter quotes the swapped
    /// title by the same rule (#575).
    @MainActor
    func testAScaffoldQuotesTheTitleItSwapsIn() throws {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("scaffold-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let siblingURL: URL = root.appendingPathComponent("index.md")
        try Data("---\ntitle: Section 1\ncreated: 2026-08-10T14:30:00.000-0400\npublish: true\n---\n".utf8)
            .write(to: siblingURL)

        let frontmatter: String = SectionAdder.scaffoldFrontmatter(
            sibling: siblingURL, replacingTitleWith: "Physics: Mechanics, Section 2",
            created: "2026-09-25T07:00:00.000-0400"
        )
        XCTAssertEqual(frontmatter,
                       "title: \"Physics: Mechanics, Section 2\"\ncreated: 2026-09-25T07:00:00.000-0400\npublish: true")
    }

    /// The value on a `key: value` line, whatever the line ends with.
    static func value(ofKey key: String, in text: String) -> String? {
        for line in text.components(separatedBy: "\n") {
            let plainLine: String = line.hasSuffix("\r") ? String(line.dropLast()) : line
            if plainLine.hasPrefix(key + ": ") {
                return String(plainLine.dropFirst(key.count + 2))
            }
        }
        return nil
    }

    /// When a section is added to a course that already has a sibling section,
    /// all class pages in All Classes/, transclusions, notes, links, and body
    /// content are replicated into the new section.
    @MainActor
    func testAddingASectionCopiesAllClassPagesAndBodiesFromSiblingSection() throws {
        let (root, course) = try makeWorkspace()
        defer { try? FileManager.default.removeItem(at: root) }

        let sec1URL: URL = course.sectionDirectoryURL(forSection: 1)
        let allClassesURL: URL = sec1URL.appendingPathComponent("All Classes")
        try FileManager.default.createDirectory(at: allClassesURL, withIntermediateDirectories: true)

        let siblingIndex: String = """
        ---
        title: Grade 11 Introduction to Computer Science, Section 1
        created: 2026-08-10T14:30:00.000-0400
        enableToc: false
        excludeBacklinks: true
        publish: true
        ---
        # Most Recent Class
        ![[Unit 1, Day 2]]

        ![[Help Sessions]]
        ![[Key Links]]
        """
        try siblingIndex.write(to: sec1URL.appendingPathComponent("index.md"), atomically: true, encoding: .utf8)

        let siblingDay1: String = """
        ---
        title: Unit 1, Day 1
        publish: true
        created: 2026-09-08T07:00:00.000+0000
        tags:
          - unit-1
        ---
        ## Agenda

        1. Welcome to ICS3U
        """
        try siblingDay1.write(to: allClassesURL.appendingPathComponent("Unit 1, Day 1.md"), atomically: true, encoding: .utf8)

        let siblingDay2: String = """
        ---
        title: Unit 1, Day 2
        publish: true
        created: 2026-09-09T07:00:00.000+0000
        tags:
          - unit-1
        ---
        ## Agenda

        1. Variables and types
        """
        try siblingDay2.write(to: allClassesURL.appendingPathComponent("Unit 1, Day 2.md"), atomically: true, encoding: .utf8)

        let siblingKeyLinks: String = """
        ---
        title: Key Links
        publish: true
        created: 2026-08-10T14:30:00.000-0400
        ---
        - [[How This Class Works]]
        - [[Learning Goals]]
        """
        try siblingKeyLinks.write(to: sec1URL.appendingPathComponent("Key Links.md"), atomically: true, encoding: .utf8)

        let siblingPrivateNotes: String = """
        ---
        title: Private Notes
        publish: false
        created: 2026-08-10T14:30:00.000-0400
        ---
        %% Private teacher observations %%
        """
        try siblingPrivateNotes.write(to: sec1URL.appendingPathComponent("Private Notes.md"), atomically: true, encoding: .utf8)

        try SectionAdder.addSection(2, to: course)

        let sec2URL: URL = course.sectionDirectoryURL(forSection: 2)

        // Root index has new section title, freshened created date, and preserved body
        let index2: String = try String(contentsOf: sec2URL.appendingPathComponent("index.md"), encoding: .utf8)
        XCTAssertTrue(index2.contains("title: Grade 11 Introduction to Computer Science, Section 2"))
        XCTAssertTrue(index2.contains("# Most Recent Class"))
        XCTAssertTrue(index2.contains("![[Unit 1, Day 2]]"))
        XCTAssertTrue(index2.contains("![[Help Sessions]]"))

        // Class pages in All Classes/ are replicated with original dates and bodies
        let day1Path: URL = sec2URL.appendingPathComponent("All Classes/Unit 1, Day 1.md")
        XCTAssertTrue(FileManager.default.fileExists(atPath: day1Path.path))
        let day1Text: String = try String(contentsOf: day1Path, encoding: .utf8)
        XCTAssertTrue(day1Text.contains("created: 2026-09-08T07:00:00.000+0000"), "Class schedule date is preserved")
        XCTAssertTrue(day1Text.contains("Welcome to ICS3U"))
        XCTAssertTrue(day1Text.contains("tags:"))

        let day2Path: URL = sec2URL.appendingPathComponent("All Classes/Unit 1, Day 2.md")
        XCTAssertTrue(FileManager.default.fileExists(atPath: day2Path.path))
        let day2Text: String = try String(contentsOf: day2Path, encoding: .utf8)
        XCTAssertTrue(day2Text.contains("Variables and types"))

        // Key Links and Private Notes bodies are preserved
        let keyLinksText: String = try String(contentsOf: sec2URL.appendingPathComponent("Key Links.md"), encoding: .utf8)
        XCTAssertTrue(keyLinksText.contains("- [[How This Class Works]]"))
        XCTAssertTrue(keyLinksText.contains("- [[Learning Goals]]"))

        let privateNotesText: String = try String(contentsOf: sec2URL.appendingPathComponent("Private Notes.md"), encoding: .utf8)
        XCTAssertTrue(privateNotesText.contains("publish: false"))
        XCTAssertTrue(privateNotesText.contains("%% Private teacher observations %%"))
    }
}

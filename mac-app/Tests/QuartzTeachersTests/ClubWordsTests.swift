import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `clubWords` (#1031): in a club, every
/// sentence a teacher reads says the club's word, by the one rule #1027 set
/// (a twin under the same key with `ForAMeeting` on the end); any other
/// course reads the plain key, letter for letter.
@MainActor
final class ClubWordsTests: XCTestCase {

    // MARK: - Stored properties

    /// One sentence of a table: where the contract keeps it, and what the app
    /// says there for a noun.
    private struct Said {
        let place: [String: Any]
        let key: String
        let sentence: (ClassNoun) -> String
    }

    // MARK: - Functions

    /// Whether `text` says "class" or "classes" as a word of its own.
    private func saysClass(_ text: String) -> Bool {
        return text.range(of: #"\b[Cc]lass(es)?\b"#, options: .regularExpression) != nil
    }

    /// The object at `path`, inside `object`.
    private func object(_ path: String, in object: [String: Any]) throws -> [String: Any] {
        var found: [String: Any] = object
        for part in path.components(separatedBy: ".") {
            found = try XCTUnwrap(found[part] as? [String: Any], path)
        }
        return found
    }

    /// The trail's row for one event.
    private func trailRow(_ event: ActivityTrail.Event, in rules: [String: Any]) throws -> [String: Any] {
        let rows: [[String: Any]] = try XCTUnwrap(
            try object("activityTrail", in: rules)["mustRecord"] as? [[String: Any]]
        )
        for row in rows where row["event"] as? String == event.rawValue {
            return row
        }
        return try XCTUnwrap(nil, "no row for \(event.rawValue)")
    }

    /// The sentences the contract holds whole, each as the app says it.
    private func wholeSentences() throws -> [Said] {
        let rules: [String: Any] = try SharedRulesContractTests.section("copyingAPageBetweenCourses")
        let copying: [String: Any] = try object("wording", in: rules)
        let links: [String: Any] = try object("wording", in: SharedRulesContractTests.section("linksChecklist"))
        let settings: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        let names: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let printed: [String: Any] = try object("words", in: SharedRulesContractTests.section("printablePages"))
        let wizard: [String: Any] = try SharedRulesContractTests.section("wizard")
        let trail: [String: Any] = ["activityTrail": try SharedRulesContractTests.section("activityTrail")]
        let folders: [[String: Any]] = try XCTUnwrap(
            try SharedRulesContractTests.section("specialFoldersHelp")["rows"] as? [[String: Any]]
        )
        let copyRow: [String: Any] = try trailRow(.classCopyNotMade, in: trail)
        let settingsRow: [String: Any] = try trailRow(.pageSettingsLeftAsTheyWere, in: trail)
        return [
            Said(place: copying, key: "aClassPageWillBeLeftAlone") { noun in
                CopyPageWording.aClassPageWillBeLeftAlone(page: "{page}", noun: noun)
            },
            Said(place: copying, key: "aPageInsideOneSectionsFolderWillNotBeCopied") { noun in
                CopyPageWording.aPageInsideOneSectionsFolderWillNotBeCopied(page: "{page}", noun: noun)
            },
            Said(place: copying, key: "aClassPageWasLeftAlone") { noun in
                CopyPageWording.aClassPageWasLeftAlone(page: "{page}", noun: noun)
            },
            Said(place: copying, key: "aPageInsideOneSectionsFolderIsNotCopied") { noun in
                CopyPageWording.aPageInsideOneSectionsFolderIsNotCopied(page: "{page}", noun: noun)
            },
            Said(place: links, key: "fromAClassHeading") { noun in
                LinksChecklistWording.fromAClassHeading(noun: noun)
            },
            Said(place: links, key: "classesHeading") { noun in
                LinksChecklistWording.classesHeading(noun: noun)
            },
            Said(place: links, key: "firstUsedIn") { noun in
                LinksChecklistWording.firstUsedIn(name: "{name}", noun: noun)
            },
            Said(place: links, key: "classRow") { noun in
                LinksChecklistWording.classRow(noun: noun)
            },
            Said(place: links, key: "datedAsTheFirstClass") { noun in
                LinksChecklistWording.datedAsTheFirstClass(name: "{name}", noun: noun)
            },
            Said(place: links, key: "comesWithAClass") { noun in
                LinksChecklistWording.comesWithAClass(name: "{name}", noun: noun)
            },
            Said(place: links, key: "frontPageStaysPut") { noun in
                LinksChecklistWording.frontPageStaysPut(noun: noun)
            },
            Said(place: settings, key: "sectionPreviewWelcome") { noun in
                CourseSettingsWording.sectionPreviewWelcome(noun: noun)
            },
            Said(place: settings, key: "sectionPreviewWelcomeLink") { noun in
                CourseSettingsWording.sectionPreviewWelcomeLink(noun: noun)
            },
            Said(place: settings, key: "printingBlankClassNumber") { noun in
                CourseSettingsWording.printingBlank("class_number", noun: noun)
            },
            Said(place: printed, key: "blankClassNumber") { noun in
                CourseSettingsWording.printingBlank("class_number", noun: noun)
            },
            Said(place: try object("classFolderBlocked", in: names), key: "reason") { noun in
                SpecialNames.classFolderBlocked(folder: "{folder}", noun: noun)
            },
            Said(place: try object("lastPerSectionFolderBlocked", in: names), key: "reason") { noun in
                SpecialNames.lastPerSectionFolderBlocked(noun: noun)
            },
            Said(place: try object("renameUnitWord", in: names), key: "rowCaptionNumbered") { noun in
                UnitWordRenameWording.rowCaption(naming: ClassPageNaming(word: "{word}", scheme: .numbered), noun: noun)
            },
            Said(place: try object("clubToggle.settingsRows", in: wizard), key: "pageNaming") { noun in
                WizardWording.settingsPageNamingLabel(noun: noun)
            },
            Said(place: try XCTUnwrap(folders.first), key: "why") { noun in
                SpecialFoldersHelpView.lessonsWhy(noun: noun)
            },
            Said(place: copyRow, key: "lineThePlaceIsTaken") { noun in
                ActivityTrail.copyPlaceTakenLine(noun: noun)
            },
            Said(place: copyRow, key: "lineNotCertainlyHidden") { noun in
                ActivityTrail.copyNotCertainlyHiddenLine(noun: noun)
            },
            Said(place: settingsRow, key: "actMakingRoom") { noun in
                ActivityTrail.makingRoomAct(noun: noun)
            },
            Said(place: settingsRow, key: "actReDating") { noun in
                ActivityTrail.reDatingAct(noun: noun)
            },
        ]
    }

    /// Every sentence: the plain key's words in a course, the twin's in a
    /// club, and no "class" left in the club's.
    /// MUST FAIL with any of them said with the class word typed in.
    func testAClubHearsItsOwnWordAndACourseHearsWhatItDid() throws {
        for said in try wholeSentences() {
            XCTAssertEqual(said.sentence(.class), said.place[said.key] as? String, said.key)
            let club: String = said.sentence(.meeting)
            XCTAssertEqual(club, said.place[said.key + "ForAMeeting"] as? String, said.key)
            XCTAssertFalse(saysClass(club), "\(said.key): \(club)")
        }
        let settings: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        XCTAssertEqual(
            CourseSettingsWording.sectionPreviewSidebar(noun: .meeting),
            settings["sectionPreviewSidebarForAMeeting"] as? [String]
        )
    }

    /// The links sheet's own row, not only its sentence: the first meeting's
    /// date in a club, the first class's in a course (#1031, ruling 221.14).
    /// MUST FAIL with the sheet passing the class word.
    func testTheLinksSheetsRowSaysTheClubsFirstMeeting() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let offer: LinksChecklistOffer = try LinksChecklistTests.offer(from: [
            ["place": "Concepts/Loops", "group": "notReachedByAClass", "ticked": true,
             "why": "datedAsTheFirstClass", "date": "2026-09-08"]
        ])
        let row: LinksChecklistOffer.Row = try XCTUnwrap(offer.rows.first)
        for noun in [ClassNoun.class, ClassNoun.meeting] {
            made.course.configuration.classNoun = noun
            let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
                course: made.course, sectionNumber: 1, workspaceURL: made.root,
                offer: offer, answered: nil, occasion: .fromTheBand
            )
            let line: String = model.dateLine(for: row)
            XCTAssertTrue(line.hasSuffix(noun == .meeting ? ", the club’s first meeting" : ", the first class of the year"), line)
        }
    }

    /// The activity lines with counts in them, against the contract's lines
    /// with the same values put in.
    /// MUST FAIL with a count's word or a line's noun typed in.
    func testTheActivityLinesSayTheCoursesWord() throws {
        let rules: [String: Any] = ["activityTrail": try SharedRulesContractTests.section("activityTrail")]
        let start: String = "{course}/{section} · "
        for noun in [ClassNoun.class, ClassNoun.meeting] {
            let key: String = noun == .meeting ? "lineForAMeeting" : "line"
            func line(_ event: ActivityTrail.Event) throws -> String {
                return try XCTUnwrap(try trailRow(event, in: rules)[key] as? String, event.rawValue)
            }
            let held: String = try line(.laterClassesHeldADeployBack)
            XCTAssertEqual(
                start + ClassesDatedLater.heldBackLine(count: 1, noun: noun),
                held.replacingOccurrences(of: "{N}", with: "1 \(noun.singular)")
            )
            XCTAssertEqual(
                start + ClassesDatedLater.heldBackLine(count: 2, noun: noun),
                held.replacingOccurrences(of: "{N}", with: "2 \(noun.plural)")
            )
            let asked: String = ClassesDatedLater.askedLine(
                route: "Deploy", flagged: 3, hidden: 1, kept: 2, cancelled: false, noun: noun
            )
            let askedStart: String = try XCTUnwrap(try line(.laterClassesAsked).components(separatedBy: "{route}").first)
            XCTAssertTrue((start + asked).hasPrefix(askedStart), asked)
            let page: ClassesDatedLater.Flagged = ClassesDatedLater.Flagged(
                place: "section1/Week 3", title: "Week 3", date: try XCTUnwrap(CalendarDay(text: "2026-09-30"))
            )
            let wentOutStart: String = try XCTUnwrap(try line(.laterClassesWentOut).components(separatedBy: "{places}").first)
            XCTAssertTrue(
                (start + (try XCTUnwrap(ClassesDatedLater.wentOutLine([page], noun: noun)))).hasPrefix(wentOutStart)
            )

            let offer: TodaysClassOnTheFrontPage.Offer = TodaysClassOnTheFrontPage.Offer(
                classTitle: "Week 3", shownTitle: "Week 2", courseCode: "TEST",
                sectionNumber: 1, day: try XCTUnwrap(CalendarDay(text: "2026-09-30")), noun: noun
            )
            XCTAssertEqual(
                start + TodaysClassOnTheFrontPage.trailLine(for: .shown(from: "Week 2", to: "Week 3"), offer: offer).what,
                try line(.putTodaysClassOnTheFrontPage)
                    .replacingOccurrences(of: "{class}", with: "Week 3")
                    .replacingOccurrences(of: "{shown}", with: "Week 2")
            )
            XCTAssertTrue(
                TodaysClassOnTheFrontPage.trailLine(for: .alreadyRight, offer: offer).what
                    .contains("already showed today's \(noun.singular)")
            )

            let ready: String = ActivityTrail.sectionMadeReadyLine(
                source: "app", classes: 2, otherPagesByReason: [:], leftAsTheyWere: 0,
                backupFileName: "a.zip", previewRebuilt: true, noun: noun
            )
            XCTAssertTrue(ready.contains("— 2 \(noun.plural) and 0 other pages put into draft"), ready)

            var outcome: LinksChecklistPublisher.Outcome = LinksChecklistPublisher.Outcome()
            outcome.classesPublished = 1
            let published: String = LinksChecklistPublisher.publishedLine(outcome, noun: noun)
            XCTAssertTrue(published.contains("(0 dated from a \(noun.singular), 0 dated as the first \(noun.singular), "), published)
            XCTAssertTrue(published.contains("1 \(noun.singular) bringing 0 more"), published)

            let dated: PagesDatedByTheBuild = PagesDatedByTheBuild(
                course: "TEST", section: 1, pages: ["A"], classNoun: noun
            )
            XCTAssertEqual(dated.trailSentence, "the build gave 1 page the date of their \(noun.singular): A")
            if noun == .meeting {
                for text in [asked, ready, published, dated.trailSentence] {
                    XCTAssertFalse(saysClass(text), text)
                }
            }
        }
    }

    /// The build's line carries the noun only for a club, and the reader
    /// takes a line without one as any other course's.
    func testTheBuildsLineCarriesAClubsNoun() throws {
        let marker: [String: Any] = try object(
            "marker", in: SharedRulesContractTests.section("pagesDatedByTheBuild")
        )
        let example: String = try XCTUnwrap((marker["examples"] as? [String])?.first)
        XCTAssertEqual(PagesDatedByTheBuild.reports(in: example).first?.classNoun, ClassNoun.class)
        let clubs: String = example.replacingOccurrences(of: "\"section\": 1,", with: "\"section\": 1, \"noun\": \"meeting\",")
        XCTAssertEqual(PagesDatedByTheBuild.reports(in: clubs).first?.classNoun, .meeting)
    }

    /// Restore Section's row and its refusal (course-management.json).
    func testRestoringASectionSaysTheClubsWord() throws {
        let block: [String: Any] = try OneSectionRestoreContractTests.block()
        let wording: [String: Any] = try object("wording", in: block)
        let rows: [[String: Any]] = try XCTUnwrap(block["questionRows"] as? [[String: Any]])
        for noun in [ClassNoun.class, ClassNoun.meeting] {
            let twin: String = noun == .meeting ? "ForAMeeting" : ""
            XCTAssertEqual(
                OneSectionRestoreWording.namingChanged(section: 2, course: "TEST", noun: noun),
                (wording["namingChanged" + twin] as? String)?
                    .replacingOccurrences(of: "{N}", with: "2").replacingOccurrences(of: "{CODE}", with: "TEST")
            )
            let said: [FactsQuestionRow] = OneSectionRestoreWording.rows(
                course: "TEST", section: 2, madeBy: "you", when: "today", noun: noun
            )
            XCTAssertEqual(said[2].value, rows[2]["value" + twin] as? String)
        }
    }

    /// A change stopped part way: the teacher reads the course's word, and a
    /// reply that is not that sentence is left as it is.
    func testAStoppedChangeIsNamedInTheCoursesWord() {
        let what: AssistWording.PartWayWhat = .theClassesAndTheCopy
        let said: String = AssistWording.publishStoppedPartWay(what: what.said(noun: .class), problem: "the disk is full")
        XCTAssertEqual(
            what.inTheCoursesWords(said, noun: .meeting),
            AssistWording.publishStoppedPartWay(what: "the meetings and the copy", problem: "the disk is full")
        )
        XCTAssertEqual(what.inTheCoursesWords(said, noun: .class), said)
        XCTAssertEqual(AssistWording.PartWayWhat.theCopyOfTheClass.said(noun: .meeting), "the copy of the meeting")
        XCTAssertEqual(AssistWording.PartWayWhat.theCopyOfTheClass.said(noun: .class), "the copy of the class")
        XCTAssertEqual(what.inTheCoursesWords("Nothing was changed: x", noun: .meeting), "Nothing was changed: x")
    }

    /// A deploy set for later: the teacher's copy says the club's word, the
    /// model's stays the class form (#267).
    func testAScheduledDeploysPlanSaysTheClubsWordToTheTeacherOnly() {
        let plan: ScheduledDeployPlan = ScheduledDeployPlan(
            courseCode: "TEST", sectionNumber: 1, when: Date(timeIntervalSince1970: 1_800_000_000),
            destinations: ["Netlify"], problem: nil, refusedOver: nil, noun: .meeting
        )
        XCTAssertTrue(plan.forTheTeacher.contains("well after the meeting it was meant for."), plan.forTheTeacher)
        XCTAssertTrue(plan.description.contains("well after the class it was meant for."), plan.description)
    }
}

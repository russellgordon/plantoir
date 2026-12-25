import XCTest
@testable import QuartzTeachers

/// Runs `contracts/schedule-rules.json` — how a teacher's own list of class
/// dates is read.
///
/// All of it is pure input to output, which is why all of it is portable: a
/// date form that reads as the 8th of September on a Mac has to read as the
/// 8th of September on Windows, and neither app is entitled to its own answer.
/// The stakes are why it is worth pinning as data rather than as prose — a
/// date read the wrong way round does not fail, it dates a class wrongly and
/// waits for a teacher to notice.
@MainActor
final class ScheduleRulesContractTests: XCTestCase {

    // MARK: - The forms a teacher writes

    func testEveryAcceptedFormReadsToTheSameDay() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("acceptedDateForms")
        let expected: String = try XCTUnwrap(section["expectDate"] as? String)

        for written in try XCTUnwrap(section["inputs"] as? [String]) {
            let outcome: SectionScheduleSource.Outcome = try SectionScheduleSource.read(fromTypedText: written)
            guard case .dates(let reading) = outcome else {
                XCTFail("“\(written)” did not read as a date at all")
                continue
            }
            XCTAssertEqual(reading.datesText, [expected], "“\(written)”")
        }
    }

    // MARK: - The ambiguity that is settled, and the one that is asked about

    func testSlashOrderingIsSettledByTheColumnOrAsked() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("slashOrdering")

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let rows: [String] = try XCTUnwrap(testCase["input"] as? [String])
            let outcome: SectionScheduleSource.Outcome = try SectionScheduleSource.read(
                fromTypedText: rows.joined(separator: "\n")
            )
            let asks: Bool = try XCTUnwrap(testCase["expectAsksTheTeacher"] as? Bool)

            switch outcome {
            case .dates(let reading):
                XCTAssertFalse(asks, "\(name): the contract says this asks, and it did not")
                if let expected = testCase["expectDates"] as? [String] {
                    XCTAssertEqual(reading.datesText, expected, name)
                }
                XCTAssertNil(reading.chosenOrdering, "\(name): nobody was asked, so nothing was chosen")
            case .question(let question):
                XCTAssertTrue(asks, "\(name): the contract says this is settled, and it asked")
                if let quoted = testCase["expectQuestionQuotes"] as? String {
                    XCTAssertEqual(question.written, quoted, "\(name): the question quotes the teacher's own value")
                }
                // Both readings offered in words, never as a format string.
                XCTAssertFalse(question.dayFirstSpoken.isEmpty)
                XCTAssertFalse(question.monthFirstSpoken.isEmpty)
                XCTAssertNotEqual(question.dayFirstSpoken, question.monthFirstSpoken)
            }
        }
    }

    // MARK: - Where the dates came from

    func testWhereTheDatesCameFromIsSaidAsTheContractSays() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("whereTheyCameFrom")
        let suggested: [String: String] = try XCTUnwrap(section["suggested"] as? [String: String])
        let notes: [String: String] = try XCTUnwrap(section["orderingNotes"] as? [String: String])
        XCTAssertEqual(notes["dayThenMonth"], SectionScheduleSource.ColumnOrdering.dayThenMonth.note)
        XCTAssertEqual(notes["monthThenDay"], SectionScheduleSource.ColumnOrdering.monthThenDay.note)

        // What the typed way in suggests by itself; the sheet's is held to the
        // same words by SectionScheduleSourceTests.
        guard case .dates(let typed) = try SectionScheduleSource.read(fromTypedText: "2026-09-08") else {
            return XCTFail("a plain date asked a question")
        }
        XCTAssertEqual(typed.suggestedSource, suggested["typed"])

        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let words: String = try XCTUnwrap(testCase["teachersWords"] as? String)
            let readFrom: String = try XCTUnwrap(testCase["readFrom"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            var ordering: SectionScheduleSource.ColumnOrdering?
            if let answered = testCase["answered"] as? String {
                ordering = answered == "dayThenMonth" ? .dayThenMonth : .monthThenDay
            }
            let reading: SectionScheduleSource.Reading = SectionScheduleSource.Reading(
                dates: typed.dates,
                suggestedSource: suggested[readFrom] ?? "timetable.csv",
                chosenOrdering: ordering
            )
            XCTAssertEqual(reading.cameFrom(inTheTeachersWords: words), expected)
        }
    }

    // MARK: - What a teacher checks before the dates are remembered

    /// Every case of `rowsBeforeRemembering`, and beside each one an
    /// assistant's plan, which keeps its sentences (rulings 222.12, 223.19).
    func testTheRowsBeforeRememberingAreTheContracts() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("rowsBeforeRemembering")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let plan: RememberTimetablePlan = try ScheduleRulesContractTests.plan(in: testCase)
            var drawn: [[String: String]] = []
            for row in plan.rowsToCheck {
                drawn.append(["label": row.label, "value": row.value])
            }
            let expected: [[String: String]]? = testCase["expectRows"] as? [[String: String]]
            XCTAssertEqual(drawn, expected ?? [], name)
            XCTAssertEqual(plan.changesNothing, expected == nil, name)

            // What an assistant reads is still said in sentences.
            if expected == nil {
                XCTAssertEqual(plan.description, plan.alreadyRecorded(noun: .class), name)
            } else {
                XCTAssertTrue(plan.description.hasPrefix("Remember \(plan.dates.count) class date"), plan.description)
                XCTAssertTrue(plan.description.contains(AssistWording.classDatesCameFrom(plan.source)), plan.description)
                XCTAssertEqual(plan.description.contains("This replaces the "), plan.replacing != nil, plan.description)
            }
        }
    }

    /// The contract's own `labels`, `values` and `days` make the rows its
    /// cases expect, so none of them can say something else.
    func testTheRowsFormsMakeTheRowsOfTheCases() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("rowsBeforeRemembering")
        let labels: [String: String] = try XCTUnwrap(section["labels"] as? [String: String])
        let values: [String: String] = try XCTUnwrap(section["values"] as? [String: String])
        let days: [String: String] = try XCTUnwrap(section["days"] as? [String: String])
        var used: Set<String> = []
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            guard let expected = testCase["expectRows"] as? [[String: String]] else {
                continue
            }
            let plan: RememberTimetablePlan = try ScheduleRulesContractTests.plan(in: testCase)
            let first: CalendarDay = plan.dates[0]
            let last: CalendarDay = plan.dates[plan.dates.count - 1]
            var form: String = "datesInTwoYears"
            if plan.dates.count == 1 {
                form = "oneDate"
            } else if first.year == last.year {
                form = "datesInOneYear"
            }
            used.insert(form)
            let datesValue: String = try XCTUnwrap(values[form])
                .replacingOccurrences(of: "{count}", with: String(plan.dates.count))
                .replacingOccurrences(of: "{firstWithoutItsYear}", with: try Self.written(first, as: days["withoutItsYear"]))
                .replacingOccurrences(of: "{first}", with: try Self.written(first, as: days["withItsYear"]))
                .replacingOccurrences(of: "{last}", with: try Self.written(last, as: days["withItsYear"]))
            var made: [[String: String]] = [
                ["label": try XCTUnwrap(labels["dates"]), "value": datesValue],
                ["label": try XCTUnwrap(labels["from"]), "value": plan.source],
            ]
            if let replacing = plan.replacing {
                var replacesForm: String = "replaces"
                if replacing.dates.count == 1 {
                    replacesForm = replacing.recorded == nil ? "replacesOneWithNoDay" : "replacesNamingOne"
                } else if replacing.recorded == nil {
                    replacesForm = "replacesWithNoDay"
                }
                used.insert(replacesForm)
                var value: String = try XCTUnwrap(values[replacesForm])
                    .replacingOccurrences(of: "{count}", with: String(replacing.dates.count))
                    .replacingOccurrences(of: "{source}", with: replacing.source)
                if let recorded = replacing.recorded {
                    value = value.replacingOccurrences(of: "{recorded}", with: try Self.written(recorded, as: days["recorded"]))
                }
                made.append(["label": try XCTUnwrap(labels["replaces"]), "value": value])
            }
            XCTAssertEqual(made, expected)
        }
        XCTAssertEqual(used, Set(values.keys), "a form no case uses")
    }

    /// A day in one of the contract's forms, each an example in September 2026.
    private static func written(_ day: CalendarDay, as example: String?) throws -> String {
        let monthAndDay: String = "\(day.day) \(SectionScheduleSource.monthName(day.month))"
        return try XCTUnwrap(example)
            .replacingOccurrences(of: "Tuesday", with: day.weekdayName)
            .replacingOccurrences(of: "8 September", with: monthAndDay)
            .replacingOccurrences(of: "1 September", with: monthAndDay)
            .replacingOccurrences(of: "2026", with: String(day.year))
    }

    /// The plan a case of `rowsBeforeRemembering` describes.
    static func plan(in testCase: [String: Any]) throws -> RememberTimetablePlan {
        var replacing: SectionTimetable?
        if let old = testCase["replacing"] as? [String: Any] {
            var recorded: CalendarDay?
            if let recordedText = old["recorded"] as? String {
                recorded = try XCTUnwrap(CalendarDay(text: recordedText))
            }
            replacing = SectionTimetable(
                sectionNumber: 1,
                dates: try ScheduleRulesContractTests.days(old["dates"]),
                source: try XCTUnwrap(old["source"] as? String),
                recorded: recorded
            )
        }
        return RememberTimetablePlan(
            courseCode: "ICS3U",
            sectionNumber: 1,
            dates: try ScheduleRulesContractTests.days(testCase["dates"]),
            source: try XCTUnwrap(testCase["source"] as? String),
            recorded: try XCTUnwrap(CalendarDay(text: "2026-12-24")),
            replacing: replacing,
            fileURL: URL(fileURLWithPath: "/nowhere/section1.json")
        )
    }

    private static func days(_ written: Any?) throws -> [CalendarDay] {
        var days: [CalendarDay] = []
        for text in try XCTUnwrap(written as? [String]) {
            days.append(try XCTUnwrap(CalendarDay(text: text)))
        }
        return days
    }

    // MARK: - The address a teacher pastes

    func testGoogleSheetLinksBecomeTheirCSVAddress() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("googleSheetLinks")

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let link: String = try XCTUnwrap(testCase["input"] as? String)
            if let expected = testCase["expectCSVURL"] as? String {
                XCTAssertEqual(
                    try SectionScheduleSource.csvURL(forGoogleSheetLink: link).absoluteString, expected, link
                )
                continue
            }
            let expectedProblem: String = try XCTUnwrap(testCase["expectProblem"] as? String)
            do {
                _ = try SectionScheduleSource.csvURL(forGoogleSheetLink: link)
                XCTFail("\(link) should have been refused as \(expectedProblem)")
            } catch let problem as SectionScheduleSource.Problem {
                XCTAssertEqual(
                    ScheduleRulesContractTests.name(of: problem), expectedProblem,
                    "\(link): refused, but not for the reason the contract names"
                )
            }
        }
    }

    func testTheTabIdentifierIsCarriedAcross() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("tabIdentifier")
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let link: String = try XCTUnwrap(testCase["input"] as? String)
            XCTAssertEqual(
                SectionScheduleSource.tabIdentifier(inGoogleSheetLink: link),
                testCase["expectTab"] as? String, link
            )
        }
    }

    // MARK: - The words that arrive literally

    func testTheRelativeDaysAreUnderstoodOrRefused() throws {
        let section: [String: Any] = try ScheduleRulesContractTests.section("relativeDays")
        let today: CalendarDay = try XCTUnwrap(
            CalendarDay(text: try XCTUnwrap(section["today"] as? String))
        )
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let written: String = try XCTUnwrap(testCase["input"] as? String)
            XCTAssertEqual(
                AssistToolRunner.day(named: written, today: today)?.text,
                testCase["expectDate"] as? String,
                "“\(written)” read against \(today.text)"
            )
        }
    }

    // MARK: - Private

    /// The contract names problems by case, not by message: the MESSAGE is a
    /// sentence a teacher reads and belongs to the wording contract, while
    /// WHICH refusal it is has to be the same on both platforms.
    private static func name(of problem: SectionScheduleSource.Problem) -> String {
        switch problem {
        case .notAGoogleSheetLink:
            return "notAGoogleSheetLink"
        case .aPublishedSheetLink:
            return "aPublishedSheetLink"
        case .sheetIsNotShared:
            return "sheetIsNotShared"
        case .nothingToRead:
            return "nothingToRead"
        case .unreadableEntries:
            return "unreadableEntries"
        case .contradictoryOrdering:
            return "contradictoryOrdering"
        case .couldNotFetch:
            return "couldNotFetch"
        case .unsupportedFile:
            return "unsupportedFile"
        case .couldNotReadFile:
            return "couldNotReadFile"
        case .noStartDatesInCalendar:
            return "noStartDatesInCalendar"
        }
    }

    nonisolated static func section(_ name: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/schedule-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[name] as? [String: Any], "No \(name) in schedule-rules.json")
    }
}

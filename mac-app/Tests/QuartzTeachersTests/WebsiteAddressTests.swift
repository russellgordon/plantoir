import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `websiteAddress`, run (#1019): the address
/// rule against every case, and the words of the sheets a deploy shows.
@MainActor
final class WebsiteAddressTests: XCTestCase {

    // MARK: - Functions

    func rules() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.sharedRules(["websiteAddress"])
    }

    /// A sheet's own words, by the contract's name for the moment it is for.
    func sheetWords(for moment: String, _ key: String) throws -> String {
        let sheets: [[String: Any]] = try XCTUnwrap(try rules()["sheets"] as? [[String: Any]])
        let words: [String: Any] = try XCTUnwrap(try rules()["words"] as? [String: Any])
        for sheet in sheets where sheet["moment"] as? String == moment {
            return try XCTUnwrap(words[try XCTUnwrap(sheet[key] as? String)] as? String)
        }
        return try XCTUnwrap(nil as String?, "the contract has no sheet for \(moment)")
    }

    func filled(_ words: String, address: String = "") -> String {
        return words.replacingOccurrences(of: "{section}", with: "2")
            .replacingOccurrences(of: "{course}", with: "ICS3U")
            .replacingOccurrences(of: "{address}", with: address)
    }

    func sheet(_ question: NamedQuestion) -> WebsiteAddressQuestionSheet {
        return WebsiteAddressQuestionSheet(
            question: question, course: "ICS3U", section: "2", onUse: { (_: String) in }, onStop: {}
        )
    }

    // MARK: - Tests: the rule

    func testEverySuggestedAddress() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rules()["suggestedCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 10)
        for one in cases {
            let lastName: String = try XCTUnwrap(one["lastName"] as? String)
            let suggested: String = WebsiteAddress.suggested(
                course: try XCTUnwrap(one["course"] as? String), section: try XCTUnwrap(one["section"] as? String),
                year: try XCTUnwrap(one["year"] as? Int), lastName: lastName
            )
            XCTAssertEqual(suggested, one["expect"] as? String, "“\(lastName)”")
        }
    }

    func testEveryTypedAddress() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rules()["typedCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 12)
        for one in cases {
            let typed: String = try XCTUnwrap(one["typed"] as? String)
            let held: String = WebsiteAddress.held(typed: typed)
            XCTAssertEqual(held, one["holds"] as? String, "“\(typed)”")
            let state: WebsiteAddress.State = WebsiteAddress.state(of: held)
            XCTAssertEqual(state.rawValue, one["state"] as? String, "“\(typed)”")
            XCTAssertEqual(WebsiteAddressField.lineUnder(held).rawValue, one["under"] as? String, "“\(typed)”")
            XCTAssertEqual(WebsiteAddressQuestionSheet.canUse(held), one["state"] as? String == "canBeUsed", "“\(typed)”")
        }
    }

    /// `websiteAddress.lastName.rule`: whether a letter is left.
    func testALastNameNeedsALetterLeft() {
        for lastName in ["Quillfeather", "Côté", "Van der Berg", "Łukasz"] {
            XCTAssertTrue(WebsiteAddress.hasALetterLeft(inLastName: lastName), lastName)
        }
        for lastName in ["", "  ", "-", "Ł", "42", "’"] {
            XCTAssertFalse(WebsiteAddress.hasALetterLeft(inLastName: lastName), "“\(lastName)”")
        }
    }

    // MARK: - Tests: the words

    func testTheSheetForADeletedWebsiteHasTheContractsWords() throws {
        let deleted: WebsiteAddressQuestionSheet = sheet(
            NamedQuestion(name: "siteName", facts: ["suggested": "ics3u-s2-2026-quillfeather"])
        )
        XCTAssertEqual(deleted.title, filled(try sheetWords(for: "websiteDeleted", "title")))
        XCTAssertEqual(deleted.explanation, filled(try sheetWords(for: "websiteDeleted", "explanation")))
        XCTAssertEqual(deleted.steps, [])
        XCTAssertEqual(deleted.address, "ics3u-s2-2026-quillfeather")
    }

    func testTheSheetForATakenAddressHasTheContractsWords() throws {
        let words: [String: Any] = try XCTUnwrap(try rules()["words"] as? [String: Any])
        let taken: WebsiteAddressQuestionSheet = sheet(
            NamedQuestion(name: "siteNameConflict", facts: ["taken": "ics3u-s2", "suggested": "ics3u-s2-01"])
        )
        XCTAssertEqual(taken.title, try sheetWords(for: "addressTaken", "title"))
        XCTAssertEqual(taken.explanation, filled(try sheetWords(for: "addressTaken", "explanation"), address: "ics3u-s2"))
        XCTAssertEqual(taken.steps, try XCTUnwrap(words["takenSteps"] as? [String]))
        XCTAssertEqual(taken.steps.count, 3)
        XCTAssertEqual(taken.address, "ics3u-s2-01")
    }

    func testTheButtonsAndTheBoxHaveTheContractsWords() throws {
        for moment in ["websiteDeleted", "addressTaken"] {
            XCTAssertEqual(WebsiteAddressWording.stopButton, try sheetWords(for: moment, "cancelButton"))
            XCTAssertEqual(WebsiteAddressWording.useButton, try sheetWords(for: moment, "defaultButton"))
        }
        let words: [String: Any] = try XCTUnwrap(try rules()["words"] as? [String: Any])
        XCTAssertEqual(WebsiteAddressWording.addressLabel, words["addressLabel"] as? String)
        XCTAssertEqual(WebsiteAddressWording.addressSuffix, words["addressSuffix"] as? String)
        XCTAssertEqual(WebsiteAddressWording.addressCannotBeUsed, words["addressCannotBeUsed"] as? String)
        // Ruling 340, 2a: the comma, in both sentences of the sheet.
        XCTAssertEqual(WebsiteAddressWording.addressCannotBeUsed, "Use only lowercase letters, numbers, and hyphens.")
        XCTAssertEqual(
            WebsiteAddressWording.addressNote(address: "maple-ics3u"),
            filled(try XCTUnwrap(words["addressNote"] as? String), address: "maple-ics3u")
        )
    }
}

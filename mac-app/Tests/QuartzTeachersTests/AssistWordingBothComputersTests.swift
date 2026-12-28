import XCTest
@testable import QuartzTeachers

/// The assistant's sentences the owner settled for both computers (ruling
/// 283, with 211.F3 and 211.19): the exact words he chose, in every form, on
/// a Mac and on a PC, and that the tools say them.
@MainActor
final class AssistWordingBothComputersTests: XCTestCase {

    // MARK: - Functions

    /// A sentence of the contract with one platform's own words put in, all
    /// of them read from the contract: `platform` is "mac" or "windows".
    private func said(_ key: String, on platform: String) throws -> String {
        let wording: [String: Any] = try WorkLeaseLivenessTests.contract("assist-wording.json", ["wording"])
        var sentence: String = try XCTUnwrap(wording[key] as? String, "No \(key) in assist-wording.json")
        for record in ["machine", "awakeThen", "assistantSettings"] {
            let words: [String: Any] = try WorkLeaseLivenessTests.contract(
                "shared-rules.json", ["specialNames", "platformWording", record]
            )
            sentence = sentence.replacingOccurrences(
                of: try XCTUnwrap(words["placeholder"] as? String),
                with: try XCTUnwrap(words[platform] as? String)
            )
        }
        return sentence
    }

    /// The owner's words, typed out here so that a change to one is red even
    /// when the app and the contract change together.
    func testTheContractHasTheChosenWordsForAMacAndForAPC() throws {
        let sameOnBoth: [String: String] = [
            "noSuchCourse": "There is no course called “{otherCourse}” in this working folder. "
                + "The courses here are ICS3U and MPM2D.",
            "noSuchCourseNamingOne": "There is no course called “{otherCourse}” in this working folder. "
                + "The only course here is ICS3U.",
            "noCoursesYet": "This working folder has no courses in it yet. Add one in Plantoir, and it "
                + "will appear here.",
            "unreadableTime": "“{given}” isn’t a time I can read. Use YYYY-MM-DD HH:MM, for example "
                + "2026-09-09 06:30.",
            "unreadableDate": "“{given}” isn’t a date {argument} can use. Give it as YYYY-MM-DD, for "
                + "example 2026-09-15.",
            "noClassPagesInTheUnit": "I can’t find any class pages in Unit 9 of {course} Section {section}.",
            "visiblePagesLinkedFromNowhere": "2 visible pages are linked from nowhere. Students can still "
                + "reach these through the site’s explorer, and no publish or hide rule that follows links "
                + "will ever touch them:",
            "visiblePagesLinkedFromNowhereNamingOne": "1 visible page is linked from nowhere. Students can "
                + "still reach these through the site’s explorer, and no publish or hide rule that follows "
                + "links will ever touch them:",
            "doNotKnowWhenItMeets": "I don’t know when {course} Section {section} meets yet.",
        ]
        for (key, sentence) in sameOnBoth {
            XCTAssertEqual(try said(key, on: "mac"), sentence, key)
            XCTAssertEqual(try said(key, on: "windows"), sentence, key)
        }

        let awake: String = "scheduledDeployNeedsTheComputerAwake"
        XCTAssertEqual(
            try said(awake, on: "mac"),
            "This Mac has to be on and awake then, with the lid open. Plantoir cannot wake it up. "
                + "To cancel the deploy, ask me."
        )
        XCTAssertEqual(
            try said(awake, on: "windows"),
            "This PC has to be on and awake then, with the lid open and you signed in. Plantoir cannot "
                + "wake it up. To cancel the deploy, ask me."
        )
        let card: String = "scheduleDeployCard"
        XCTAssertEqual(
            try said(card, on: "mac"),
            "Set this Mac to deploy {course} Section {section} to {destination} at {moment}. It has to be "
                + "on and awake then, with the lid open. Plantoir cannot wake it up."
        )
        XCTAssertEqual(
            try said(card, on: "windows"),
            "Set this PC to deploy {course} Section {section} to {destination} at {moment}. It has to be "
                + "on and awake then, with the lid open and you signed in. Plantoir cannot wake it up."
        )
    }

    /// Ruling 286.1: the card shown after fifteen accepted plans. The same
    /// words on both, but for the menu Settings is in.
    func testTheContractHasTheChosenWordsForTheCardAfterFifteenPlans() throws {
        let menus: [String: String] = ["mac": "Plantoir", "windows": "File"]
        for (platform, menu) in menus {
            XCTAssertEqual(try said("stopAskingOfferTitle", on: platform), "There is a setting for this")
            XCTAssertEqual(
                try said("stopAskingOffer", on: platform),
                "You have said yes to 15 of my plans now. If you would rather I just did what you ask, there "
                    + "is a switch for it in \(menu) ▸ Settings ▸ Assistant — “Ask me before changing "
                    + "anything”. You can turn it back on there whenever you like, and “Undo that” still "
                    + "takes back anything I do. I always ask before deploying."
            )
            XCTAssertEqual(try said("stopAskingOfferJustDoIt", on: platform), "Just Do It")
            XCTAssertEqual(try said("stopAskingOfferKeepChecking", on: platform), "Keep Checking")
        }
        let wording: [String: Any] = try WorkLeaseLivenessTests.contract("assist-wording.json", ["wording"])
        XCTAssertNil(wording["whereToChangeAskingFirst"], "Ruling 283.3's sentence is not used any more")
    }

    /// The card shows the contract's four words and types none of them, its
    /// buttons stand in the contract's order, and Return keeps the checking.
    func testTheCardIsDrawnFromTheContractsWords() throws {
        let shownAs: [String: Any] = try WorkLeaseLivenessTests.contract(
            "shared-rules.json", ["assistantConfirmation", "mentionedAfter", "shownAs"]
        )
        XCTAssertEqual(shownAs["form"] as? String, "card")
        let buttons: [String] = try XCTUnwrap(shownAs["buttons"] as? [String])
        XCTAssertEqual(buttons.count, 2)
        let defaultButton: String = try XCTUnwrap(shownAs["defaultButton"] as? String)

        let sourceURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Assist/AssistWindowView.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        let start: Range<String.Index> = try XCTUnwrap(source.range(of: "struct AssistStopAskingOfferView"))
        let end: Range<String.Index> = try XCTUnwrap(
            source.range(of: "\n}\n", range: start.upperBound..<source.endIndex)
        )
        let card: String = String(source[start.lowerBound..<end.lowerBound])

        var lastPlace: String.Index = card.startIndex
        for key in [try XCTUnwrap(shownAs["title"] as? String), try XCTUnwrap(shownAs["message"] as? String) + "("] + buttons {
            let found: Range<String.Index> = try XCTUnwrap(
                card.range(of: "AssistWording." + key, range: lastPlace..<card.endIndex),
                "The card does not show \(key) in its place"
            )
            lastPlace = found.upperBound
        }
        let defaultPlace: Range<String.Index> = try XCTUnwrap(card.range(of: "AssistWording." + defaultButton))
        let shortcut: Range<String.Index> = try XCTUnwrap(card.range(of: ".keyboardShortcut(.defaultAction)"))
        XCTAssertGreaterThan(shortcut.lowerBound, defaultPlace.lowerBound, "Return keeps the checking")
        for typed in ["You have said yes", "\"Just Do It\"", "\"Keep Checking\"", "There is a setting"] {
            XCTAssertFalse(card.contains(typed), "The card types “\(typed)” itself")
        }
    }

    /// The app fills the placeholders with the contract's words for a Mac.
    func testThisAppSaysTheMacsForms() throws {
        XCTAssertEqual(
            AssistWording.scheduledDeployNeedsTheComputerAwake(),
            try said("scheduledDeployNeedsTheComputerAwake", on: "mac")
        )
        XCTAssertEqual(
            AssistWording.scheduleDeployCard("{course} Section {section}", to: "{destination}", at: "{moment}"),
            try said("scheduleDeployCard", on: "mac")
        )
    }

    /// The two new platform records name every sentence that carries them.
    func testThePlatformRecordsNameEverySentenceThatCarriesThem() throws {
        let wording: [String: Any] = try WorkLeaseLivenessTests.contract("assist-wording.json", ["wording"])
        for record in ["awakeThen", "assistantSettings"] {
            let words: [String: Any] = try WorkLeaseLivenessTests.contract(
                "shared-rules.json", ["specialNames", "platformWording", record]
            )
            let placeholder: String = try XCTUnwrap(words["placeholder"] as? String)
            var found: [String] = []
            for (key, value) in wording {
                if (value as? String)?.contains(placeholder) == true {
                    found.append("assist-wording.json:wording." + key)
                }
            }
            XCTAssertEqual(found.sorted(), (words["usedIn"] as? [String])?.sorted(), record)
        }
    }

    /// Two courses: both are listed, by a tool that needs a section and by
    /// the back-up, which finds its course by itself.
    func testACourseThatIsNotHereListsTheCoursesThatAre() async throws {
        let made = try AssistFixture.makeRunner(alsoCourse: "MPM2D")
        defer { try? FileManager.default.removeItem(at: made.root) }
        let expected: String = try said("noSuchCourse", on: "mac")
            .replacingOccurrences(of: "{otherCourse}", with: "ICS4Y")

        for tool in ["check_section", "back_up_course"] {
            let outcome: AssistToolOutcome = await AssistFixture.run(
                tool, with: ["course": "ICS4Y"], on: made.runner
            )
            XCTAssertEqual(outcome.detail, expected, tool)
        }
    }

    func testACourseThatIsNotHereNamesTheOnlyCourse() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let expected: String = try said("noSuchCourseNamingOne", on: "mac")
            .replacingOccurrences(of: "{otherCourse}", with: "ICS4Y")

        for tool in ["check_section", "back_up_course"] {
            let outcome: AssistToolOutcome = await AssistFixture.run(
                tool, with: ["course": "ICS4Y"], on: made.runner
            )
            XCTAssertEqual(outcome.detail, expected, tool)
        }
    }

    /// No courses: only the sentence both apps already have.
    func testAFolderWithNoCoursesSaysOnlyThat() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try FileManager.default.removeItem(at: made.root.appendingPathComponent("courses/ICS3U"))
        let expected: String = try said("noCoursesYet", on: "mac")

        for tool in ["check_section", "back_up_course"] {
            let outcome: AssistToolOutcome = await AssistFixture.run(
                tool, with: ["course": "ICS4Y"], on: made.runner
            )
            XCTAssertEqual(outcome.detail, expected, tool)
        }
    }

    func testATimeAndADateThatCannotBeRead() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }

        for tool in ["plan_scheduled_deploy", "schedule_deploy"] {
            let outcome: AssistToolOutcome = await AssistFixture.run(tool, with: ["when": "06:30"], on: made.runner)
            let expected: String = try said("unreadableTime", on: "mac")
                .replacingOccurrences(of: "{given}", with: "06:30")
            XCTAssertTrue(outcome.detail.contains(expected), "\(tool): \(outcome.detail)")
        }

        XCTAssertEqual(
            AssistToolRefusal.unreadableDate("someday", "onOrAfter").errorDescription,
            try said("unreadableDate", on: "mac")
                .replacingOccurrences(of: "{given}", with: "someday")
                .replacingOccurrences(of: "{argument}", with: "onOrAfter")
        )
    }
}

import XCTest
@testable import QuartzTeachers

/// The Add Dates… card for Duplicate and for the class taught on a day
/// (#1198): with no dates on file the assistant's window offers to ask for
/// them, saying why in the contract's sentence, whether or not the assistant
/// asks before changing.
@MainActor
final class ClassDatesOfferTests: XCTestCase {

    // MARK: - Functions

    override func setUp() async throws {
        SectionSchedulePrompt.shared.stopAsking()
    }

    override func tearDown() async throws {
        SectionSchedulePrompt.shared.stopAsking()
    }

    /// A course of weeks with one page, "Week 1" on 2026-09-08 (the fixture's
    /// today), and no dates on file.
    private func makeCourse(noun: ClassNoun) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        try AssistFixture.setClubNaming(noun, in: made.course)
        try AssistFixture.write(page: "Week 1", publish: "false", body: "One.", in: made.course)
        return made
    }

    /// The contract's sentence for a key, in the course's noun.
    private func contractSentence(_ key: String, noun: ClassNoun) throws -> String {
        let wording: [String: Any] = try XCTUnwrap(AssistContract.wording()["wording"] as? [String: Any])
        let keyForTheNoun: String = noun == .meeting ? key + "ForAMeeting" : key
        return try XCTUnwrap(wording[keyForTheNoun] as? String, keyForTheNoun)
    }

    /// What a teacher types, answered by the window's own agent. MUST FAIL
    /// with the plan for a day's class refusing without the offer: asking
    /// before changing is on unless the teacher turned it off.
    func testBothCommandsOfferTheDatesWhateverAsksBeforeChangingIsSetTo() async throws {
        let nouns: [ClassNoun] = [.class, .meeting]
        for noun in nouns {
            let commands: [(typed: String, key: String)] = [
                ("Publish tomorrow's \(noun.singular)", "datesToFindADaysPage"),
                ("Duplicate Week 1 as my next \(noun.singular)", "datesToDuplicate"),
            ]
            for command in commands {
                for asksBeforeChanging in [true, false] {
                    let made: AssistFixture.Made = try makeCourse(noun: noun)
                    defer { try? FileManager.default.removeItem(at: made.root) }
                    SectionSchedulePrompt.shared.stopAsking()
                    let agent: AssistAgent = AssistFixture.makeAgent(
                        tools: made.runner, asksBeforeChanging: asksBeforeChanging
                    )

                    await agent.say(command.typed)

                    let circumstances: String = "\(command.typed), asks before changing: \(asksBeforeChanging)"
                    XCTAssertEqual(
                        SectionSchedulePrompt.shared.offer?.reason,
                        try contractSentence(command.key, noun: noun),
                        circumstances
                    )
                    XCTAssertNil(agent.pendingApproval, circumstances)
                }
            }
        }
    }

    /// With dates on file, no class on the day has another cause, and the
    /// plan offers nothing, as the change offers nothing.
    func testThePlanOffersNothingWhenDatesAreOnFile() async throws {
        let made: AssistFixture.Made = try makeCourse(noun: .class)
        defer { try? FileManager.default.removeItem(at: made.root) }
        _ = await AssistFixture.run(
            "remember_timetable", with: ["dates": "2026-09-08; 2026-09-10"], on: made.runner
        )
        SectionSchedulePrompt.shared.stopAsking()

        let plan: AssistToolOutcome = await AssistFixture.run(
            "plan_publish_class_on", with: ["date": "2026-09-09"], on: made.runner
        )

        XCTAssertFalse(plan.isPlan)
        XCTAssertNil(SectionSchedulePrompt.shared.offer)
    }

    /// Beside a card that says "the meeting", the plan's answer says meeting
    /// too, as the change's does; the model reads the class form (#267).
    func testNoMeetingOnThatDayIsSaidInTheClubsWordByThePlanToo() async throws {
        let made: AssistFixture.Made = try makeCourse(noun: .meeting)
        defer { try? FileManager.default.removeItem(at: made.root) }

        for tool in ["plan_publish_class_on", "publish_class_on"] {
            let answer: AssistToolOutcome = await AssistFixture.run(
                tool, with: ["date": "2026-09-09"], on: made.runner
            )
            XCTAssertEqual(
                answer.summary,
                AssistWording.noClassOnThatDay(
                    weekday: "Wednesday", date: "2026-09-09", code: "ICS3U", number: 1, noun: .meeting
                ),
                tool
            )
            XCTAssertEqual(
                answer.detail,
                AssistWording.noClassOnThatDay(weekday: "Wednesday", date: "2026-09-09", code: "ICS3U", number: 1),
                tool
            )
        }
    }
}

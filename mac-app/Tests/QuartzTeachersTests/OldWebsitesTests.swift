import Synchronization
import XCTest
@testable import QuartzTeachers

/// Answers for Cloudflare: each deletion takes the next answer, and what was
/// asked is kept. No test reaches a real host, the Keychain or the network.
nonisolated final class StandInOldWebsiteHost: OldWebsiteHost, Sendable {

    // MARK: - Stored properties

    struct State: Sendable {

        // MARK: - Stored properties

        var answers: [OldWebsiteNotDeleted?]

        var asked: [String] = []
    }

    private let state: Mutex<State>

    // MARK: - Initializer

    /// `answers` in order; nil is "deleted".
    init(answers: [OldWebsiteNotDeleted?]) {
        self.state = Mutex(State(answers: answers))
    }

    // MARK: - Functions

    func whyTheOldWebsiteWasNotDeleted(name: String) async -> OldWebsiteNotDeleted? {
        return state.withLock { (now: inout State) -> OldWebsiteNotDeleted? in
            now.asked.append(name)
            if now.answers.isEmpty {
                return OldWebsiteNotDeleted(why: "asked more often than the test expected", cloudflareSaid: [])
            }
            return now.answers.removeFirst()
        }
    }

    func asked() -> [String] {
        return state.withLock { (now: inout State) -> [String] in
            return now.asked
        }
    }
}

/// The websites a class left behind at Roll Over, and deleting one (#723,
/// ruling 244.1): `shared-rules.json` → `fullCloudflareAccount`, driven
/// against `OldWebsites`.
@MainActor
final class OldWebsitesTests: XCTestCase {

    // MARK: - Helpers

    /// A working folder with no course, removed when the test ends.
    func emptyWorkingFolder() throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("old-websites-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent("courses"), withIntermediateDirectories: true
        )
        removeWhenTestEnds(folder)
        return folder
    }

    func recordURL(_ workingFolder: URL, course: String, file: String) -> URL {
        return workingFolder.appendingPathComponent("courses").appendingPathComponent(course)
            .appendingPathComponent(".cloudflare_sites").appendingPathComponent(file)
    }

    /// One website record, and its course's settings.
    func layARecord(
        _ workingFolder: URL, course: String, file: String,
        name: String, subdomain: String? = nil, isForReference: Bool = false
    ) throws {
        let place: URL = recordURL(workingFolder, course: course, file: file)
        try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        var record: [String: String] = ["name": name]
        if let subdomain {
            record["subdomain"] = subdomain
        }
        try JSONSerialization.data(withJSONObject: record).write(to: place)
        var settings: [String: Any] = ["course_code": course]
        if isForReference {
            settings["kept_for_reference"] = true
        }
        let settingsURL: URL = workingFolder.appendingPathComponent("courses").appendingPathComponent(course)
            .appendingPathComponent("course_config.json")
        try JSONSerialization.data(withJSONObject: settings).write(to: settingsURL)
    }

    /// A class with one website in two kept records, another website, and
    /// the one it deploys to now. Returns the website in two records.
    func layAClassWithTwoOldWebsites(_ workingFolder: URL) throws -> OldWebsite {
        try layARecord(workingFolder, course: "ICS3U", file: "section1.previous-2024-08-27_091000.json", name: "ics3u-s1-2023")
        try layARecord(workingFolder, course: "ICS3U", file: "section1.previous-2025-08-27_091000.json", name: "ics3u-s1-2023")
        try layARecord(workingFolder, course: "ICS3U", file: "section1.previous-2026-08-25_101500.json", name: "ics3u-s1-2025")
        try layARecord(workingFolder, course: "ICS3U", file: "section1.json", name: "ics3u-s1-2026")
        let websites: [OldWebsite] = OldWebsites.list(inWorkingFolder: workingFolder)
        XCTAssertEqual(websites.count, 2)
        return try XCTUnwrap(websites.first)
    }

    func recordFiles(_ workingFolder: URL) throws -> [String] {
        let folder: URL = recordURL(workingFolder, course: "ICS3U", file: "x").deletingLastPathComponent()
        return try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted()
    }

    /// The trail's lines about an old website.
    func trailLines() -> [String] {
        var lines: [String] = []
        for line in ActivityTrail.store.activityText(includingPrompts: true).components(separatedBy: "\n") {
            if line.contains("the old website ") {
                lines.append(line)
            }
        }
        return lines
    }

    // MARK: - The list

    /// Every `list.cases` case. MUST FAIL if a website a class deploys to is
    /// offered, or a copy kept for reference is read, or the order changes.
    func testEveryCaseOfTheListIsAsTheContractSays() throws {
        let list: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "list"])
        let cases: [[String: Any]] = try XCTUnwrap(list["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for theCase in cases {
            let why: String = try XCTUnwrap(theCase["why"] as? String)
            let workingFolder: URL = try emptyWorkingFolder()
            for record in try XCTUnwrap(theCase["records"] as? [[String: Any]]) {
                try layARecord(
                    workingFolder,
                    course: try XCTUnwrap(record["course"] as? String),
                    file: try XCTUnwrap(record["record"] as? String),
                    name: try XCTUnwrap(record["name"] as? String),
                    subdomain: record["subdomain"] as? String,
                    isForReference: record["reference"] as? Bool ?? false
                )
            }
            var rows: [[String]] = []
            for website in OldWebsites.list(inWorkingFolder: workingFolder) {
                rows.append([website.classShown, website.address, website.rolledOverDay])
            }
            XCTAssertEqual(rows, try XCTUnwrap(theCase["rows"] as? [[String]]), why)
        }
    }

    /// The rule that cannot be put right if it is wrong: a website ANY
    /// course's section deploys to is never offered, one in a course whose
    /// settings cannot be read among them (W1-L1).
    func testAWebsiteAnotherCourseDeploysToIsNeverOffered() throws {
        let workingFolder: URL = try emptyWorkingFolder()
        try layARecord(workingFolder, course: "ICS3U", file: "section1.previous-2026-08-25_101500.json", name: "shared-site")
        XCTAssertEqual(OldWebsites.list(inWorkingFolder: workingFolder).count, 1)
        try layARecord(workingFolder, course: "ICS4U", file: "section2.json", name: "shared-site")
        XCTAssertEqual(OldWebsites.list(inWorkingFolder: workingFolder), [])
        try Data("not settings".utf8).write(
            to: workingFolder.appendingPathComponent("courses/ICS4U/course_config.json")
        )
        XCTAssertEqual(OldWebsites.list(inWorkingFolder: workingFolder), [])
    }

    func testAWorkingFolderWithNoRecordsHasNoOldWebsites() throws {
        XCTAssertEqual(OldWebsites.list(inWorkingFolder: try emptyWorkingFolder()), [])
    }

    /// The name Roll Over gives a record is one the list reads.
    func testTheNamesRollOverGivesAreRead() {
        let given: String = DeployCommand.releasedMarkerName(forSection: 12, at: Date(timeIntervalSince1970: 1_787_000_000))
        XCTAssertEqual(OldWebsites.keptName(given)?.section, 12)
        XCTAssertEqual(OldWebsites.keptName("section1.previous-2026-08-25_101500.3.json")?.count, 3)
        for other in [
            "section1.json", "section.previous-2026-08-25_101500.json", "section1.previous-2026-13-45_101500.json",
            "section1.previous-2026-08-25_101500.txt", "section1.previous-2026-08-25_101500.x.json", "plans-2026.json",
        ] {
            XCTAssertNil(OldWebsites.keptName(other), other)
        }
        XCTAssertTrue(OldWebsites.isASectionsOwnRecord("section12.json"))
        XCTAssertFalse(OldWebsites.isASectionsOwnRecord("section1.previous-2026-08-25_101500.json"))
        XCTAssertFalse(OldWebsites.isASectionsOwnRecord("section.json"))
    }

    // MARK: - The words

    func testEveryWordIsTheContracts() throws {
        let message: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "message"])
        let list: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "list"])
        let columns: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "list", "columns"])
        let question: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "confirmation"])
        XCTAssertEqual(FullCloudflareAccountWording.messageTitle, message["title"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.openCloudflareButton, message["openCloudflareButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.openCloudflareAddress, message["openCloudflareAddress"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.deleteAnOldWebsiteButton, message["deleteAnOldWebsiteButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.doneButton, message["doneButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.listTitle, list["title"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.listQuestion, list["question"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.classColumn, columns["class"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.addressColumn, columns["address"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.rolledOverColumn, columns["rolledOver"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.classValue, list["classValue"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.cancelButton, list["cancelButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.deleteButton, list["deleteButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.dateShown, list["dateShown"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.questionTitle, question["title"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.questionAddressLabel, question["addressLabel"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.questionMessage, question["message"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.cancelButton, question["cancelButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountWording.deleteButton, question["deleteButton"] as? String)
    }

    func testTheQuestionNamesTheClassAndTheAddress() {
        let website: OldWebsite = OldWebsite(
            course: "ICS4U", section: 1, name: "ics4u-s1-2024", address: "ics4u-s1-2024.pages.dev",
            rolledOverStamp: "2025-08-28_140000"
        )
        let question: FactsQuestion = OldWebsites.question(about: website)
        XCTAssertEqual(question.title, "Delete the old website of ICS4U Section 1?")
        XCTAssertEqual(question.rows, [FactsQuestionRow(label: "Address", value: "ics4u-s1-2024.pages.dev")])
        XCTAssertNil(question.otherAction)
    }

    // MARK: - Deleting

    /// Deleted: every kept record of that name goes and no other, and one
    /// line says so. MUST FAIL if one is left, or another is taken.
    func testADeletedWebsiteTakesItsRecordsWithItAndNoOther() async throws {
        _ = useThrowawayTrail(prefix: "old-websites-trail")
        let workingFolder: URL = try emptyWorkingFolder()
        let website: OldWebsite = try layAClassWithTwoOldWebsites(workingFolder)
        let host: StandInOldWebsiteHost = StandInOldWebsiteHost(answers: [nil])
        let notDeleted: OldWebsiteNotDeleted? = await OldWebsites.delete(website, workingFolder: workingFolder, host: host)
        XCTAssertNil(notDeleted)
        XCTAssertEqual(host.asked(), ["ics3u-s1-2023"])
        XCTAssertEqual(try recordFiles(workingFolder), ["section1.json", "section1.previous-2026-08-25_101500.json"])
        let lines: [String] = trailLines()
        XCTAssertEqual(lines.count, 1)
        XCTAssertTrue(lines.first?.contains(
            "ICS3U/1 · the old website ics3u-s1-2023.pages.dev was deleted on Cloudflare, asked for from the message that the account has no room"
        ) == true, lines.joined())
    }

    /// Not deleted: no record goes, the website is still listed, the trail
    /// says why and never Cloudflare's own words; asked again, a line again.
    func testAWebsiteThatWasNotDeletedKeepsItsRecordsAndEachPressIsWrittenOnce() async throws {
        _ = useThrowawayTrail(prefix: "old-websites-trail")
        let workingFolder: URL = try emptyWorkingFolder()
        let website: OldWebsite = try layAClassWithTwoOldWebsites(workingFolder)
        let filesBefore: [String] = try recordFiles(workingFolder)
        let refusal: OldWebsiteNotDeleted = OldWebsiteNotDeleted(why: "the host answered 500", cloudflareSaid: ["Cloudflare's own words"])
        let host: StandInOldWebsiteHost = StandInOldWebsiteHost(answers: [refusal, nil])
        let first: OldWebsiteNotDeleted? = await OldWebsites.delete(website, workingFolder: workingFolder, host: host)
        XCTAssertEqual(first, refusal)
        XCTAssertEqual(try recordFiles(workingFolder), filesBefore)
        XCTAssertTrue(OldWebsites.list(inWorkingFolder: workingFolder).contains(website))
        let second: OldWebsiteNotDeleted? = await OldWebsites.delete(website, workingFolder: workingFolder, host: host)
        XCTAssertNil(second)
        XCTAssertEqual(host.asked().count, 2)
        let lines: [String] = trailLines()
        XCTAssertEqual(lines.count, 2)
        XCTAssertTrue(lines.first?.contains("was not deleted (the host answered 500) on Cloudflare") == true, lines.joined())
        XCTAssertFalse(lines.joined().contains("own words"))
    }

    /// What each answer of Cloudflare's means. MUST FAIL if a 200 whose body
    /// says success is false counts as deleted.
    func testWhatEachAnswerOfCloudflaresMeans() {
        let good: Data = Data("{\"success\": true, \"errors\": []}".utf8)
        let failed: Data = Data("{\"success\": false, \"errors\": [{\"code\": 1, \"message\": \" Too many deployments. \"}, {\"code\": 2}]}".utf8)
        for (status, body) in [(200, good), (204, Data()), (200, Data("not JSON".utf8)), (404, failed)] {
            let whyNot: String? = UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: status)
            XCTAssertNil(UndoWebsiteHostOverHTTPS.oldWebsiteNotDeleted(whyNot: whyNot, answer: (status: status, data: body)), "\(status)")
        }
        XCTAssertEqual(
            UndoWebsiteHostOverHTTPS.oldWebsiteNotDeleted(whyNot: nil, answer: (status: 200, data: failed)),
            OldWebsiteNotDeleted(why: "the host answered 200", cloudflareSaid: ["Too many deployments."])
        )
        XCTAssertEqual(
            UndoWebsiteHostOverHTTPS.oldWebsiteNotDeleted(whyNot: "the host answered 403", answer: (status: 403, data: failed)),
            OldWebsiteNotDeleted(why: "the host answered 403", cloudflareSaid: ["Too many deployments."])
        )
        for why in ["no token", "no account", "did not answer"] {
            XCTAssertEqual(
                UndoWebsiteHostOverHTTPS.oldWebsiteNotDeleted(whyNot: why, answer: nil),
                OldWebsiteNotDeleted(why: why, cloudflareSaid: [])
            )
        }
    }

    // MARK: - Which failed deploy it is

    /// Only the refusal for want of room is a full account.
    func testOnlyTheRefusalForWantOfRoomIsAFullAccount() throws {
        let explanations: [String: Any] = try WorkLeaseLivenessTests.contract("app-rules.json", ["failureExplanations"])
        var fullAccounts: Int = 0
        for theCase in try XCTUnwrap(explanations["cases"] as? [[String: Any]]) {
            let output: String = try XCTUnwrap(theCase["output"] as? String)
            let expected: String = theCase["expect"] as? String ?? ""
            let isFull: Bool = expected.contains("has no room for another website.")
            if isFull {
                fullAccounts += 1
            }
            XCTAssertEqual(FailureExplainer.cloudflareAccountIsFull(in: output), isFull, output)
        }
        XCTAssertGreaterThanOrEqual(fullAccounts, 1)
        // What sharing unit plans prints has a message of its own.
        XCTAssertFalse(FailureExplainer.cloudflareAccountIsFull(
            in: "❌ Your Cloudflare account has no room for another website.\n   On Cloudflare, delete a website."
        ))
    }
}

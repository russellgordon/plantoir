import Synchronization
import XCTest
@testable import QuartzTeachers

/// A host that deletes only when told to, and counts what it was asked: no
/// test reaches a real host, the Keychain or the network.
nonisolated final class DeletingWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    /// What it was asked and how many failures are left, under one lock
    /// (#1094).
    struct State: Sendable {

        // MARK: - Stored properties

        var deletions: [String] = []

        var failuresLeft: Int
    }

    private let state: Mutex<State>

    let deletes: Bool

    // MARK: - Initializer

    init(deletes: Bool, failsFirst: Int = 0) {
        self.deletes = deletes
        self.state = Mutex(State(failuresLeft: failsFirst))
    }

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return .notAnswered
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return false
    }

    func deleteSite(destination: String, site: String) async -> Bool {
        let failsThisTime: Bool = state.withLock { (guarded: inout State) -> Bool in
            guarded.deletions.append(destination + "/" + site)
            if guarded.failuresLeft > 0 {
                guarded.failuresLeft -= 1
                return true
            }
            return false
        }
        if failsThisTime {
            return false
        }
        return deletes
    }

    func asked() -> [String] {
        return state.withLock { (guarded: inout State) -> [String] in
            return guarded.deletions
        }
    }
}

/// #899 u7-28 (Round 22 number 1): after Edit ▸ Undo takes back a Roll Over
/// whose new website has been deployed since and is still online, the
/// teacher is asked once what becomes of that website, and only Delete
/// Website deletes it.
@MainActor
final class UndoNewWebsiteAfterRollOverTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var listFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let markerPath: String = "courses/ICS3U/.netlify_sites/section1.json"

    static let cloudflarePath: String = "courses/ICS3U/.cloudflare_sites/section1.json"

    static let gitHubPath: String = "courses/ICS3U/.github_sites/section1.json"

    static let lastYear: String = "{\"site_id\": \"last-year\"}"

    static let thisYear: String = "{\"site_id\": \"this-year\"}"

    // MARK: - Setting up

    func freshList() {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-new-website-\(UUID().uuidString)", isDirectory: true)
        listFolders.append(listFolder)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        freshList()
        UndoContractReplay.registerTheFrontPageMaintainer()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        for folder in listFolders {
            try? FileManager.default.removeItem(at: folder)
        }
        listFolders = []
        SectionMenuActivity.reset()
    }

    // MARK: - The fixture

    /// A section on last year's Netlify website, an earlier step, then
    /// Roll Over with a new website.
    func rolledOver(cloudflareRecord: String? = nil, gitHubRecord: String? = nil) async throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        freshList()
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        try UndoNewWebsiteAfterRollOverTests.lastYear.write(to: url(UndoNewWebsiteAfterRollOverTests.markerPath, made), atomically: true, encoding: .utf8)
        if let cloudflareRecord {
            // The section's one website is on Cloudflare (#723).
            try FileManager.default.removeItem(at: url(UndoNewWebsiteAfterRollOverTests.markerPath, made))
            let place: URL = url(UndoNewWebsiteAfterRollOverTests.cloudflarePath, made)
            try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
            try cloudflareRecord.write(to: place, atomically: true, encoding: .utf8)
        }
        if let gitHubRecord {
            // The section's one website is on GitHub Pages (#669).
            try FileManager.default.removeItem(at: url(UndoNewWebsiteAfterRollOverTests.markerPath, made))
            let place: URL = url(UndoNewWebsiteAfterRollOverTests.gitHubPath, made)
            try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
            try gitHubRecord.write(to: place, atomically: true, encoding: .utf8)
        }
        try RollOverFromTheMenuTests.writePublishedRecord(in: made.course)
        try "{\"offered\": [], \"leftUnticked\": []}\n".write(
            to: LinksChecklistAnswered.fileURL(courseDirectory: made.course.directoryURL, section: 1),
            atomically: true, encoding: .utf8
        )
        let earlier: JournaledStep = JournaledStep(course: made.course, section: 1, maker: UndoStepMaker.sheet("earlierStep"))
        earlier.write("An earlier change.\n", to: made.course.directoryURL.appendingPathComponent("notes.md"))
        try earlier.make()
        _ = await made.runner.run(call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false))
        return made
    }

    func url(_ path: String, _ made: AssistFixture.Made) -> URL {
        return made.root.appendingPathComponent(path)
    }

    func text(_ path: String, _ made: AssistFixture.Made) -> String? {
        return try? String(contentsOf: url(path, made), encoding: .utf8)
    }

    /// A deploy since the Roll Over: the new website's record in the place.
    func deploySince(_ made: AssistFixture.Made, record: String = UndoNewWebsiteAfterRollOverTests.thisYear) throws {
        try record.write(to: url(UndoNewWebsiteAfterRollOverTests.markerPath, made), atomically: true, encoding: .utf8)
    }

    /// Undo of the Roll Over: its step (as read before the move) and the
    /// records it left apart.
    func undoTheRollOver(_ made: AssistFixture.Made) throws -> (step: UndoStep, leftApart: [String]) {
        let list: UndoJournal = UndoJournal(folderURL: listFolder)
        let fold = try list.read()
        let seq: Int = try XCTUnwrap(list.offer().head?.step.seq)
        let record = try XCTUnwrap(fold.records[seq])
        let outcome: UndoOutcome = list.undoNewest(resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return made.root
        })
        guard case .undone(_, let leftApart, _) = outcome else {
            XCTFail("the Roll Over was not undone: \(outcome)")
            throw CocoaError(.featureUnsupported)
        }
        return (record.step, leftApart)
    }

    /// The question, answered `delete`, counting how often it was asked.
    func ask(
        _ made: AssistFixture.Made, _ undone: (step: UndoStep, leftApart: [String]),
        delete: Bool, host: DeletingWebsiteHost, asked: inout [String]
    ) async -> UndoNewWebsiteAfterRollOver.Answer {
        var told: [String] = []
        return await ask(made, undone, delete: delete, host: host, asked: &asked, tryAgainTimes: 0, told: &told)
    }

    /// The question, then the alert each time the deletion fails, answered
    /// Try Again `tryAgainTimes` times and then Keep Website; `told` holds
    /// each alert's title and text, in order.
    func ask(
        _ made: AssistFixture.Made, _ undone: (step: UndoStep, leftApart: [String]),
        delete: Bool, host: DeletingWebsiteHost, asked: inout [String],
        tryAgainTimes: Int, told: inout [String]
    ) async -> UndoNewWebsiteAfterRollOver.Answer {
        var words: [String] = []
        var alerts: [String] = []
        var triesLeft: Int = tryAgainTimes
        let answer: UndoNewWebsiteAfterRollOver.Answer = await UndoNewWebsiteAfterRollOver.afterTheUndo(
            step: undone.step, leftApart: undone.leftApart, root: made.root, course: "ICS3U", section: 1,
            ask: { (title: String, message: String) async -> Bool in
                words.append(title)
                words.append(message)
                return delete
            },
            tellNotDeleted: { (title: String, message: String) async -> Bool in
                alerts.append(title)
                alerts.append(message)
                if triesLeft > 0 {
                    triesLeft -= 1
                    return true
                }
                return false
            },
            host: host
        )
        asked = words
        told = alerts
        return answer
    }

    // MARK: - Tests

    /// Keep Website changes nothing: the host is asked nothing, both
    /// records stay. MUST FAIL if Keep deletes.
    func testKeepWebsiteDeletesNothing() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: false, host: host, asked: &asked)
        XCTAssertEqual(answer, .kept)
        XCTAssertEqual(asked.count, 2, "asked once")
        XCTAssertEqual(host.asked(), [], "Keep Website deletes nothing")
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.thisYear)
    }

    /// Delete Website deletes the new website, named by the record in the
    /// step's own place, and puts last year's record back. MUST FAIL if
    /// last year's website is deleted, or the record is not put back.
    func testDeleteWebsiteDeletesTheNewOneAndTheSectionGoesBackToLastYears() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked)
        XCTAssertEqual(answer, .deleted)
        XCTAssertEqual(host.asked(), ["netlify/this-year"], "only the new website, once")
        XCTAssertFalse(host.asked().contains("netlify/last-year"), "last year's website is never deleted")
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.lastYear)
        let kept: [String] = RollOverFromTheMenuSafetyTests.keptMarkers(in: made.course.directoryURL.appendingPathComponent(".netlify_sites"))
        XCTAssertEqual(kept.count, 0, "last year's record is back in its place, not kept aside")
    }

    /// The words, Round 22 number 1, letter for letter. MUST FAIL on any
    /// changed word.
    func testTheWordsAreRuled() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        var asked: [String] = []
        _ = await ask(made, undone, delete: false, host: DeletingWebsiteHost(deletes: true), asked: &asked)
        XCTAssertEqual(asked.first, "Delete the new website too?")
        XCTAssertEqual(
            asked.last,
            "Section 1 of ICS3U is back as it was before Roll Over. The new website you deployed is still online, "
                + "and this section still uses it. The old website was not changed.\n\n"
                + "If you delete the new website, links students have saved to it will stop working, and Undo can’t bring it back."
        )
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.keepButton, "Keep Website")
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.deleteButton, "Delete Website")
    }

    /// A deletion that fails says so, once, in Russell's words (Round 35
    /// number 1); Keep Website then leaves the website and its record and
    /// says nothing more. MUST FAIL with nothing said.
    func testAFailedDeletionSaysSoAndKeepWebsiteLeavesIt() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: false)
        var asked: [String] = []
        var told: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked, tryAgainTimes: 0, told: &told)
        XCTAssertEqual(answer, .notDeleted)
        XCTAssertEqual(told, [
            "The new website wasn’t deleted.",
            "Netlify didn’t answer, so the website you deployed for Section 1 is still online. "
                + "Check your internet connection. To delete it yourself, open Netlify and delete the website there.",
        ], "said once, then Keep Website says nothing more")
        XCTAssertEqual(host.asked(), ["netlify/this-year"], "Keep Website asks the host nothing more")
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.thisYear)
    }

    /// Try Again really asks the host again, and a second failure shows the
    /// same alert; once the host deletes it, last year's record is back and
    /// nothing more is said. MUST FAIL if Try Again does not ask again.
    func testTryAgainAsksTheHostAgainUntilItDeletes() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true, failsFirst: 2)
        var asked: [String] = []
        var told: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked, tryAgainTimes: 5, told: &told)
        XCTAssertEqual(answer, .deleted)
        XCTAssertEqual(host.asked(), ["netlify/this-year", "netlify/this-year", "netlify/this-year"])
        XCTAssertEqual(told.count, 4, "the alert twice, once per failure")
        // Compared only when both alerts were told, so a Try Again that
        // never goes round fails here rather than stopping the suite.
        if told.count == 4 {
            XCTAssertEqual(told[0], told[2], "a second failure shows the same alert")
            XCTAssertEqual(told[1], told[3], "a second failure shows the same alert")
        }
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.lastYear)
    }

    /// Keep Website after a Try Again that failed: the host is asked twice,
    /// the record stays. MUST FAIL if Keep Website asks the host again.
    func testKeepWebsiteAfterATryAgainStopsAsking() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: false)
        var asked: [String] = []
        var told: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked, tryAgainTimes: 1, told: &told)
        XCTAssertEqual(answer, .notDeleted)
        XCTAssertEqual(host.asked().count, 2)
        XCTAssertEqual(told.count, 4)
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.thisYear)
    }

    /// Cloudflare's words follow Netlify's (Round 37 number 8), and both
    /// are the contract's. MUST FAIL on any changed word.
    func testTheNotDeletedWordsForBothHostsAreRuled() throws {
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.notDeletedTitle, "The new website wasn’t deleted.")
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.notDeletedMessage(destination: "netlify", site: "this-year", section: 2),
            "Netlify didn’t answer, so the website you deployed for Section 2 is still online. "
                + "Check your internet connection. To delete it yourself, open Netlify and delete the website there."
        )
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.notDeletedMessage(destination: "cloudflare_pages", site: "this-year", section: 2),
            "Cloudflare didn’t answer, so the website you deployed for Section 2 is still online. "
                + "Check your internet connection. To delete it yourself, open Cloudflare and delete the website there."
        )
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.tryAgainButton, "Try Again")
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let hosts: [String: Any] = try XCTUnwrap(wording["undoRollOverNewWebsiteNotDeletedHost"] as? [String: Any])
        XCTAssertEqual(hosts["netlify"] as? String, UndoNewWebsiteAfterRollOver.hostName(destination: "netlify"))
        XCTAssertEqual(hosts["cloudflare_pages"] as? String, UndoNewWebsiteAfterRollOver.hostName(destination: "cloudflare_pages"))
    }

    /// "Offered, not deleted" says why on the support log (#899 u7-11b-3,
    /// the sweep of tree 35, LOW 3): the kind of error, never a token, a
    /// site id or the host's address. MUST FAIL with the line saying no why.
    /// #669: which GitHub website is asked about, and what GitHub's answers
    /// leave to do, from the contract's own cases.
    func testAGitHubWebsiteIsDeletedOnlyWhenItIsTheOnePlantoirMade() async throws {
        let rules: [String: Any] = try SharedRulesContractTests.section("githubPages")
        let undoDeploy: [String: Any] = try XCTUnwrap(rules["undoDeploy"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(undoDeploy["removingTheWebsiteCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String, name)
            let newRecord: [String: Any] = try XCTUnwrap(testCase["newRecord"] as? [String: Any], name)
            let root: URL = FileManager.default.temporaryDirectory
                .appendingPathComponent("github-website-" + UUID().uuidString, isDirectory: true)
            try FileManager.default.createDirectory(
                at: root.appendingPathComponent(".github_sites"), withIntermediateDirectories: true
            )
            defer {
                try? FileManager.default.removeItem(at: root)
            }
            let place: String = ".github_sites/section1.json"
            let keptPlace: String = ".github_sites/section1.previous-2027-09-01_080000.json"
            try JSONSerialization.data(withJSONObject: newRecord).write(to: root.appendingPathComponent(place))
            if let kept = testCase["keptRecord"] as? [String: Any] {
                try JSONSerialization.data(withJSONObject: kept).write(to: root.appendingPathComponent(keptPlace))
            }
            var op: UndoOp = UndoOp(kind: UndoOpKind.moveApart.rawValue, path: nil)
            op.from = place
            op.to = keptPlace
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2027-09-01T08:00:00Z", action: UndoAction(key: "rollOver", arguments: [:]),
                madeBy: "menu", workingFolder: UndoWorkingFolder(id: "x", pathAtTheTime: root.path),
                course: "ICS3U", section: 1, actionClass: nil, holds: "section", ops: [op]
            )
            let found: UndoNewWebsiteAfterRollOver.NewWebsite? = UndoNewWebsiteAfterRollOver.newWebsite(
                step: step, leftApart: [place], root: root
            )
            guard let found else {
                XCTAssertEqual(expected, "notOffered", name)
                continue
            }
            XCTAssertEqual(found.destination, "github_pages", name)
            let github: [String: Any] = try XCTUnwrap(testCase["github"] as? [String: Any], name)
            let deletion: UndoWebsiteHostOverHTTPS.RepositoryDeletion = UndoWebsiteHostOverHTTPS.repositoryDeletion(
                owner: try XCTUnwrap(newRecord["owner"] as? String), tokenIsFor: testCase["tokenIsFor"] as? String,
                number: try XCTUnwrap(found.repositoryNumber, name),
                status: github["status"] as? Int, foundNumber: github["id"] as? Int
            )
            switch deletion {
            case .delete:
                XCTAssertEqual(expected, "delete", name)
            case .countsAsDeleted:
                XCTAssertEqual(expected, "countsAsDeleted", name)
            case .notDeleted:
                XCTAssertEqual(expected, "notDeleted", name)
            }
        }
    }

    /// Ruling 313.14: on GitHub the alert names the section's own repository,
    /// without the account in front, in a paragraph of its own. MUST FAIL with
    /// the other hosts' sentence, or with the account's name.
    func testGitHubsNotDeletedWordsNameTheRepository() throws {
        let said: String = UndoNewWebsiteAfterRollOver.notDeletedMessage(
            destination: "github_pages", site: "quillfeather/ics3u-s1-2026-quillfeather", section: 1
        )
        XCTAssertEqual(
            said,
            "GitHub didn’t answer, so the website you deployed for Section 1 is still online. Check your internet connection.\n\n"
                + "To delete it yourself, open GitHub and delete the repository “ics3u-s1-2026-quillfeather”."
        )
        let undo: [String: Any] = try SharedRulesContractTests.section("undo")
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let ruled: String = try XCTUnwrap(wording["undoRollOverNewWebsiteNotDeletedMessageOnGitHub"] as? String)
        XCTAssertEqual(
            said,
            ruled.replacingOccurrences(of: "{section}", with: "1")
                .replacingOccurrences(of: "{repository}", with: "ics3u-s1-2026-quillfeather")
        )
    }

    /// Ruling 304.8: on GitHub the repository goes too, and only there is it said.
    func testOnlyGitHubsQuestionSaysTheRepositoryGoesToo() throws {
        let undo: [String: Any] = try SharedRulesContractTests.section("undo")
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let also: [String: Any] = try XCTUnwrap(wording["undoRollOverNewWebsiteAlsoDeleted"] as? [String: Any])
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.repositoryGoesToo, also["github_pages"] as? String)
        let words: String = UndoNewWebsiteAfterRollOver.message(course: "ICS3U", section: 1)
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.message(course: "ICS3U", section: 1, destination: "github_pages"),
            words + "\n\nIts repository on GitHub will be deleted too, with anything you added to it. "
                + "Its pages may stay visible for up to 10 minutes."
        )
        for destination in ["netlify", "cloudflare_pages"] {
            XCTAssertEqual(
                UndoNewWebsiteAfterRollOver.message(course: "ICS3U", section: 1, destination: destination), words
            )
        }
    }

    func testNotDeletedSaysWhy() {
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.trailLine(.notDeleted, why: "no token"),
            "Undo Roll Over: the new website offered, not deleted (no token)"
        )
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.trailLine(.kept, why: nil),
            "Undo Roll Over: the new website offered, kept"
        )
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: false, hasAddress: true, status: nil), "no token")
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: false, status: nil), "no account")
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: nil), "did not answer")
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: 403), "the host answered 403")
        XCTAssertNil(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: 404))
        XCTAssertNil(UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: 200))
    }

    /// A record naming last year's website (the deploy went on with it) is
    /// never offered. MUST FAIL if it is.
    func testARecordNamingLastYearsWebsiteOffersNothing() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made, record: "{\"id\": \"last-year\"}")
        let undone = try undoTheRollOver(made)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked)
        XCTAssertEqual(answer, .notOffered)
        XCTAssertEqual(asked, [])
        XCTAssertEqual(host.asked(), [])
    }

    /// Last year's kept record gone (moved or rewritten outside Plantoir):
    /// nothing says which website is last year's, so nothing is offered.
    /// MUST FAIL if the website the record now names is offered.
    func testAKeptRecordMissingOffersNothing() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        var keptRecordsRemoved: Int = 0
        for op in undone.step.ops {
            guard let from = op.from, let to = op.to, undone.leftApart.contains(from) else {
                continue
            }
            try FileManager.default.removeItem(at: made.root.appendingPathComponent(to))
            keptRecordsRemoved += 1
        }
        XCTAssertGreaterThan(keptRecordsRemoved, 0)
        let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: host, asked: &asked)
        XCTAssertEqual(answer, .notOffered)
        XCTAssertEqual(asked, [])
        XCTAssertEqual(host.asked(), [])
    }

    /// #723: the old website deleted from the list, then Undo of the Roll
    /// Over that left it: the rest goes back, the website records stay as
    /// they are, deployed since or not, and nothing is asked. MUST FAIL if
    /// the missing kept record stops the Undo or a record comes back.
    func testAnUndoAfterTheOldWebsiteWasDeletedLeavesTheWebsiteRecords() async throws {
        let path: String = UndoNewWebsiteAfterRollOverTests.cloudflarePath
        for wasDeployedSince in [false, true] {
            let made: AssistFixture.Made = try await rolledOver(cloudflareRecord: "{\"name\": \"ics3u-s1-2025\"}\n")
            let websites: [OldWebsite] = await OldWebsites.readList(inWorkingFolder: made.root)
            XCTAssertEqual(websites.count, 1)
            let website: OldWebsite = try XCTUnwrap(websites.first)
            XCTAssertEqual(website.name, "ics3u-s1-2025")
            var recordNow: String? = nil
            if wasDeployedSince {
                recordNow = "{\"name\": \"ics3u-s1-2026\"}\n"
                try recordNow?.write(to: url(path, made), atomically: true, encoding: .utf8)
            }
            let notDeleted: OldWebsiteNotDeleted? = await OldWebsites.delete(
                website, workingFolder: made.root, host: StandInOldWebsiteHost(answers: [nil])
            )
            XCTAssertNil(notDeleted)

            let undone = try undoTheRollOver(made)

            XCTAssertTrue(undone.leftApart.contains(path), "deployed since: \(wasDeployedSince), \(undone.leftApart)")
            XCTAssertEqual(text(path, made), recordNow, "deployed since: \(wasDeployedSince)")
            let host: DeletingWebsiteHost = DeletingWebsiteHost(deletes: true)
            var asked: [String] = []
            let answer = await ask(made, undone, delete: true, host: host, asked: &asked)
            XCTAssertEqual(answer, .notOffered)
            XCTAssertEqual(asked, [])
            XCTAssertEqual(host.asked(), [])
            freshList()
        }
    }

    /// A record that names no site offers nothing.
    func testARecordNamingNoSiteOffersNothing() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made, record: "{}")
        let undone = try undoTheRollOver(made)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: DeletingWebsiteHost(deletes: true), asked: &asked)
        XCTAssertEqual(answer, .notOffered)
    }

    /// No deploy since: the record goes back with the Undo, nothing is left
    /// apart, nothing is asked.
    func testNoDeploySinceAsksNothing() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        let undone = try undoTheRollOver(made)
        XCTAssertEqual(undone.leftApart, [])
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: DeletingWebsiteHost(deletes: true), asked: &asked)
        XCTAssertEqual(answer, .notOffered)
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.lastYear)
    }

    /// The question is asked with the list let go: an Undo made while it is
    /// open goes ahead at once. MUST FAIL if the question holds the lock.
    func testTheQuestionNeverHoldsTheList() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        let list: UndoJournal = UndoJournal(folderURL: listFolder)
        var whileAsking: UndoOutcome? = nil
        _ = await UndoNewWebsiteAfterRollOver.afterTheUndo(
            step: undone.step, leftApart: undone.leftApart, root: made.root, course: "ICS3U", section: 1,
            ask: { (_: String, _: String) async -> Bool in
                whileAsking = list.undoNewest(resolveRoot: { (_: UndoWorkingFolder) -> URL? in
                    return made.root
                })
                return false
            },
            tellNotDeleted: { (_: String, _: String) async -> Bool in
                return false
            },
            host: DeletingWebsiteHost(deletes: true)
        )
        guard case .undone = whileAsking else {
            XCTFail("the earlier step was not undone while the question was open: \(String(describing: whileAsking))")
            return
        }
    }

    /// The trail says what became of it, and never a site id.
    func testTheTrailSaysKeptOrDeletedAndNoSite() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        var asked: [String] = []
        _ = await ask(made, undone, delete: true, host: DeletingWebsiteHost(deletes: true), asked: &asked)
        let lines: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(lines.contains("the new website offered, deleted"))
        XCTAssertFalse(lines.contains("this-year"))
    }
}

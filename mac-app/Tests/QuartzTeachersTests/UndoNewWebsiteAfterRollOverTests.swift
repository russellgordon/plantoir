import XCTest
@testable import QuartzTeachers

/// A host that deletes only when told to, and counts what it was asked: no
/// test reaches a real host, the Keychain or the network.
nonisolated final class DeletingWebsiteHost: UndoWebsiteHost, @unchecked Sendable {

    // MARK: - Stored properties

    private let guardLock: NSLock = NSLock()

    private var deletions: [String] = []

    let deletes: Bool

    // MARK: - Initializer

    init(deletes: Bool) {
        self.deletes = deletes
    }

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return .notAnswered
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return false
    }

    func deleteSite(destination: String, site: String) async -> Bool {
        guardLock.withLock {
            deletions.append(destination + "/" + site)
        }
        return deletes
    }

    func asked() -> [String] {
        guardLock.lock()
        let copy: [String] = deletions
        guardLock.unlock()
        return copy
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
    func rolledOver() async throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        freshList()
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        try UndoNewWebsiteAfterRollOverTests.lastYear.write(to: url(UndoNewWebsiteAfterRollOverTests.markerPath, made), atomically: true, encoding: .utf8)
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
        var words: [String] = []
        let answer: UndoNewWebsiteAfterRollOver.Answer = await UndoNewWebsiteAfterRollOver.afterTheUndo(
            step: undone.step, leftApart: undone.leftApart, root: made.root, course: "ICS3U", section: 1,
            ask: { (title: String, message: String) async -> Bool in
                words.append(title)
                words.append(message)
                return delete
            },
            host: host
        )
        asked = words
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
                + "and this section still uses it. Last year's website was not changed.\n\n"
                + "If you delete the new website, links students have saved to it will stop working, and Undo can't bring it back."
        )
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.keepButton, "Keep Website")
        XCTAssertEqual(UndoNewWebsiteAfterRollOver.deleteButton, "Delete Website")
    }

    /// A deletion the host turns down: the record stays, nothing is said,
    /// the trail says not deleted.
    func testADeletionTurnedDownLeavesTheRecord() async throws {
        let made: AssistFixture.Made = try await rolledOver()
        try deploySince(made)
        let undone = try undoTheRollOver(made)
        var asked: [String] = []
        let answer = await ask(made, undone, delete: true, host: DeletingWebsiteHost(deletes: false), asked: &asked)
        XCTAssertEqual(answer, .notDeleted)
        XCTAssertEqual(text(UndoNewWebsiteAfterRollOverTests.markerPath, made), UndoNewWebsiteAfterRollOverTests.thisYear)
    }

    /// "Offered, not deleted" says why on the support log (#899 u7-11b-3,
    /// the sweep of tree 35, LOW 3): the kind of error, never a token, a
    /// site id or the host's address. MUST FAIL with the line saying no why.
    func testNotDeletedSaysWhy() {
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.trailLine(.notDeleted, why: "no token"),
            "Undo Roll Over to a New Year: the new website offered, not deleted (no token)"
        )
        XCTAssertEqual(
            UndoNewWebsiteAfterRollOver.trailLine(.kept, why: nil),
            "Undo Roll Over to a New Year: the new website offered, kept"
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

import XCTest
@testable import QuartzTeachers

/// #1071 D2: the list's format holds a deploy (`shared-rules.json` →
/// `undo.deployStep`, `undo.websiteCheckCases`, `undo.websiteReachCases`,
/// `undo.deployStepCases`; `file-formats.json` → `undoJournal.opKinds`
/// `external` family `website` and `folderDeploy`). Reading only: nothing
/// performs a website or folder op yet (D4a, D4b).
final class UndoWebsiteOpFormatTests: XCTestCase {

    // MARK: - Functions

    func decodeOp(_ json: String) throws -> UndoOp {
        return try JSONDecoder().decode(UndoOp.self, from: Data(json.utf8))
    }

    func roundTrip(_ op: UndoOp) throws -> UndoOp {
        let data: Data = try JSONEncoder().encode(op)
        return try JSONDecoder().decode(UndoOp.self, from: data)
    }

    func deployStep() throws -> [String: Any] {
        return try XCTUnwrap(UndoContractReplay.undoBlock()["deployStep"] as? [String: Any])
    }

    func words() throws -> [String: Any] {
        return try XCTUnwrap(deployStep()["words"] as? [String: Any])
    }

    func jsonValue(_ value: Any?) throws -> UndoJSON? {
        guard let value else {
            return nil
        }
        let data: Data = try JSONSerialization.data(withJSONObject: ["v": value])
        let wrapped: [String: UndoJSON] = try JSONDecoder().decode([String: UndoJSON].self, from: data)
        return wrapped["v"]
    }

    func opFromCase(_ given: [String: Any]) throws -> UndoOp {
        let data: Data = try JSONSerialization.data(withJSONObject: given)
        return try JSONDecoder().decode(UndoOp.self, from: data)
    }

    // (1) A `website` op round-trips.
    func testAWebsiteOpRoundTrips() throws {
        let json: String = """
        {"kind":"external","target":"website:ICS3U/section1/netlify",\
        "before":{"site":"s-1","version":"d-old"},"after":{"site":"s-1","version":"d-new"},\
        "beforeCreated":"2026-12-01T10:00:00Z"}
        """
        let op: UndoOp = try decodeOp(json)
        XCTAssertTrue(op.isReadable, "a website op is one this version reads")
        XCTAssertEqual(op.target, "website:ICS3U/section1/netlify")
        XCTAssertEqual(op.beforeCreated, "2026-12-01T10:00:00Z")
        XCTAssertTrue(UndoDeployStep.isWebsiteTarget(op.target ?? ""))
        let again: UndoOp = try roundTrip(op)
        XCTAssertEqual(again, op)
        XCTAssertTrue(again.isReadable)

        // A first deploy (before null) and a before that could not be read.
        let first: UndoOp = try decodeOp("""
        {"kind":"external","target":"website:ICS3U/section1/cloudflare_pages","before":null,\
        "after":{"project":"p-1","version":"c-new"}}
        """)
        XCTAssertTrue(first.isReadable)
        XCTAssertEqual(first.valueBefore, .null)
        XCTAssertEqual(try roundTrip(first), first)
        let unknown: UndoOp = try decodeOp("""
        {"kind":"external","target":"website:ICS3U/section1/netlify","before":"unknown",\
        "after":{"site":"s-1","version":"d-new"}}
        """)
        XCTAssertTrue(unknown.isReadable)
        XCTAssertEqual(try roundTrip(unknown), unknown)

        // A destination that is not a web host is not a website op.
        let wrong: UndoOp = try decodeOp("""
        {"kind":"external","target":"website:ICS3U/section1/local_folder","before":null,"after":{"version":"x"}}
        """)
        XCTAssertFalse(wrong.isReadable, "a folder leg is a folderDeploy op, never a website op")
    }

    // (2) The folder op round-trips with its added list.
    func testTheFolderOpRoundTripsWithItsAddedList() throws {
        let sha1: String = String(repeating: "a", count: 64)
        let sha2: String = String(repeating: "b", count: 64)
        let json: String = """
        {"kind":"folderDeploy","destination":"/Users/t/Sites/ICS3U","section":1,\
        "keptIn":"courses/_backups/.plantoir-undo-held/deploy-c1-7-section1",\
        "keptFiles":{"index.html":"\(sha1)"},"written":{"index.html":"\(sha2)","new/page.html":"\(sha2)"},\
        "added":["new/page.html","new"]}
        """
        let op: UndoOp = try decodeOp(json)
        XCTAssertTrue(op.isReadable, "a folder deploy op is one this version reads")
        XCTAssertEqual(op.added ?? [], ["new/page.html", "new"])
        XCTAssertEqual(op.keptFiles?["index.html"], sha1)
        XCTAssertEqual(op.written?["new/page.html"], sha2)
        XCTAssertEqual(op.destination, "/Users/t/Sites/ICS3U")
        XCTAssertEqual(op.keptIn, "courses/_backups/.plantoir-undo-held/deploy-c1-7-section1")
        let again: UndoOp = try roundTrip(op)
        XCTAssertEqual(again, op)
        XCTAssertEqual(again.added ?? [], ["new/page.html", "new"], "the added list survives a round trip")

        // Kept outside the held place, or a destination that is not absolute: unreadable.
        let outside: UndoOp = try decodeOp("""
        {"kind":"folderDeploy","destination":"/Users/t/Sites/ICS3U","keptIn":"courses/ICS3U/kept",\
        "keptFiles":{},"written":{},"added":[]}
        """)
        XCTAssertFalse(outside.isReadable)
        let relative: UndoOp = try decodeOp("""
        {"kind":"folderDeploy","destination":"Sites/ICS3U",\
        "keptIn":"courses/_backups/.plantoir-undo-held/k","keptFiles":{},"written":{},"added":[]}
        """)
        XCTAssertFalse(relative.isReadable)
    }

    // (3) A `deploySection` step from the contract's step cases decodes.
    func testADeploySectionStepFromTheCasesDecodes() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["deployStepCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4, "one destination, two destinations, a first deploy, a folder deploy")
        for testCase in cases {
            let name: String = testCase["name"] as? String ?? "?"
            let stepObject: Any = try XCTUnwrap(testCase["step"], name)
            let data: Data = try JSONSerialization.data(withJSONObject: stepObject)
            let step: UndoStep = try JSONDecoder().decode(UndoStep.self, from: data)
            XCTAssertTrue(step.isReadable, "\(name): the step is one this version reads")
            XCTAssertEqual(step.action?.key, UndoDeployOffer.deployActionKey, name)
            var websiteOps: Int = 0
            var folderOps: Int = 0
            for op in step.ops {
                XCTAssertTrue(op.isReadable, "\(name): every op reads")
                if op.knownKind == .external && UndoDeployStep.isWebsiteTarget(op.target ?? "") {
                    websiteOps += 1
                }
                if op.knownKind == .folderDeploy {
                    folderOps += 1
                }
            }
            XCTAssertEqual(websiteOps, testCase["websiteOps"] as? Int, name)
            XCTAssertEqual(folderOps, testCase["folderOps"] as? Int, name)
        }
    }

    // (4) An external family this version does not know is still unreadable.
    func testAnUnknownFamilyStillMakesTheOpUnreadable() throws {
        let op: UndoOp = try decodeOp("""
        {"kind":"external","target":"githubPages:ICS3U/section1","before":null,"after":{"version":"x"}}
        """)
        XCTAssertFalse(op.isReadable)
        let website: UndoOp = try decodeOp("""
        {"kind":"external","target":"website:","before":null,"after":{"version":"x"}}
        """)
        XCTAssertFalse(website.isReadable, "a website target with no name")
    }

    // (5) The reason lines and alert words in the contract are Russell's,
    // letter for letter (Round 9 Q2 and Q3, Round 12 R1), and Swift's.
    func testTheWordsAreRussellsLetterForLetter() throws {
        let words: [String: Any] = try words()
        let expected: [String: String] = [
            "undoGreyedNoInternet": "Connect to the internet to undo this deploy.",
            "undoGreyedNoToken": "Add your {host} token in Settings ▸ Deploying to undo this deploy.",
            "undoGreyedTooOld": "Netlify no longer keeps the website as it was before this deploy, so it cannot be put back.",
            "redoGreyedNoInternet": "Connect to the internet to redo this deploy.",
            "redoGreyedNoToken": "Add your {host} token in Settings ▸ Deploying to redo this deploy.",
            "redoGreyedChangedSince": "Section {number}\u{2019}s website was changed after you undid this deploy.",
            "undoChangedSinceTitle": "Section {number}\u{2019}s website was changed after this deploy.",
            "undoChangedSinceMessage": "It now shows a later deploy, so Plantoir did not put it back. Nothing was changed.",
            "undoChangedSinceNext": "To change the website, deploy section {number} again.",
            "undoNotAnsweredTitle": "Section {number}\u{2019}s website could not be put back.",
            "undoNotAnsweredMessage": "{host} did not answer, so the website still shows this deploy. Nothing in your course was changed.",
            "undoNotAnsweredNext": "Check that you are connected to the internet, then choose Edit ▸ Undo Deploy again.",
            "undoBeforeUnknownMessage": "Plantoir could not tell what the website showed before this deploy, so it changed nothing.",
            "redoNotAnsweredTitle": "Section {number}\u{2019}s website could not be brought back to this deploy.",
            "redoNotAnsweredMessage": "{host} did not answer, so the website still shows what it showed before. Nothing in your course was changed.",
            "redoNotAnsweredNext": "Check that you are connected to the internet, then choose Edit ▸ Redo Deploy again."
        ]
        for (key, text) in expected {
            let inContract: String = try XCTUnwrap(words[key] as? String, key)
            XCTAssertEqual(Array(inContract.utf8), Array(text.utf8), "\(key) differs from the ruled words")
            XCTAssertEqual(UndoDeployStep.words[key], text, "\(key): Swift's copy differs from the contract")
        }
        XCTAssertEqual(UndoDeployStep.words.count, expected.count, "Swift carries no word the contract does not")

        // Filled in as Russell read them.
        XCTAssertEqual(
            UndoDeployStep.fill(UndoDeployStep.words["undoNotAnsweredMessage"] ?? "", number: 1, host: "Cloudflare"),
            "Cloudflare did not answer, so the website still shows this deploy. Nothing in your course was changed."
        )
        XCTAssertEqual(
            UndoDeployStep.fill(UndoDeployStep.words["undoGreyedNoToken"] ?? "", number: 1, host: "Netlify"),
            "Add your Netlify token in Settings ▸ Deploying to undo this deploy."
        )
        XCTAssertEqual(
            UndoDeployStep.fill(UndoDeployStep.words["undoChangedSinceTitle"] ?? "", number: 1, host: "Netlify"),
            "Section 1’s website was changed after this deploy."
        )

        // The rule beside alert 2: it is not a refusal and never clears the list.
        let alerts: [String: Any] = try XCTUnwrap(deployStep()["alerts"] as? [String: Any])
        let changedSince: [String: Any] = try XCTUnwrap(alerts["changedSince"] as? [String: Any])
        let notAnswered: [String: Any] = try XCTUnwrap(alerts["hostDidNotAnswer"] as? [String: Any])
        XCTAssertEqual(changedSince["clearsTheList"] as? Bool, true)
        XCTAssertEqual(notAnswered["clearsTheList"] as? Bool, false)
        XCTAssertEqual(UndoDeployStep.alertClearsTheList(.changedSince), true)
        XCTAssertEqual(UndoDeployStep.alertClearsTheList(.hostDidNotAnswer), false)

        // Round 34 number 3: the version before could not be read. Its own
        // message, the host alert's title (Round 37 number 15), no Next line,
        // a refusal that clears the list; Redo has no such alert.
        let beforeUnknown: [String: Any] = try XCTUnwrap(alerts["beforeUnknown"] as? [String: Any])
        XCTAssertEqual(beforeUnknown["title"] as? String, "undoNotAnsweredTitle")
        XCTAssertEqual(beforeUnknown["message"] as? String, "undoBeforeUnknownMessage")
        XCTAssertNil(beforeUnknown["next"])
        XCTAssertEqual(beforeUnknown["clearsTheList"] as? Bool, true)
        XCTAssertEqual(UndoDeployStep.alertClearsTheList(.beforeUnknown), true)
        let shown = try XCTUnwrap(UndoDeployStep.alertWords(.beforeUnknown, redo: false, target: "website:ICS3U/section2/netlify"))
        XCTAssertEqual(shown.title, "Section 2\u{2019}s website could not be put back.")
        XCTAssertEqual(shown.message, "Plantoir could not tell what the website showed before this deploy, so it changed nothing.")
        XCTAssertNil(UndoDeployStep.alertWords(.beforeUnknown, redo: true, target: "website:ICS3U/section2/netlify"))
    }

    // (6) Every new check and greyed row has a Swift reader that matches.
    func testTheContractReplaysThroughSwiftsReaders() throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let checks: [[String: Any]] = try XCTUnwrap(undo["websiteCheckCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(checks.count, 4)
        for testCase in checks {
            let name: String = testCase["name"] as? String ?? "?"
            let op: UndoOp = try opFromCase(try XCTUnwrap(testCase["op"] as? [String: Any], name))
            XCTAssertTrue(op.isReadable, name)
            let current: [String: Any] = testCase["current"] as? [String: Any] ?? [:]
            let live: UndoJSON? = try jsonValue(current["live"])
            let stoodIn: UndoJSON? = try jsonValue(current["stoodIn"])
            XCTAssertEqual(UndoDeployStep.undoVerdict(op, live: live, stoodIn: stoodIn).rawValue, testCase["undo"] as? String, "\(name): undo")
            XCTAssertEqual(UndoDeployStep.redoVerdict(op, live: live, stoodIn: stoodIn).rawValue, testCase["redo"] as? String, "\(name): redo")
        }

        let reaches: [[String: Any]] = try XCTUnwrap(undo["websiteReachCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(reaches.count, 4)
        let now: Date = Date(timeIntervalSince1970: 1_800_000_000)
        for testCase in reaches {
            let name: String = testCase["name"] as? String ?? "?"
            let destination: String = try XCTUnwrap(testCase["destination"] as? String, name)
            let direction: String = try XCTUnwrap(testCase["direction"] as? String, name)
            var beforeCreated: Date? = nil
            if let days = testCase["beforeCreatedDaysAgo"] as? Double {
                beforeCreated = now.addingTimeInterval(-days * 86_400)
            }
            let situation: UndoDeployStep.Situation = UndoDeployStep.Situation(
                connected: testCase["connected"] as? Bool ?? true,
                tokenInSettings: testCase["tokenInSettings"] as? Bool ?? true,
                beforeCreated: beforeCreated,
                changedAfterTheUndo: testCase["changedAfterTheUndo"] as? Bool ?? false,
                now: now
            )
            let reason: String? = UndoDeployStep.greyedReason(
                destination: destination, redo: direction == "redo", section: 1, situation: situation
            )
            XCTAssertEqual(reason, testCase["reason"] as? String, name)
        }
    }

    // (7) A deploy set for later that has run: its Schedule Deploy step
    // leaves the list by one `scheduleRan` line, and nothing else moves
    // (Round 9 Q4; `undoJournal.events.scheduleRan`).
    func testAScheduleRanLineTakesOnlyThatStepOffTheList() throws {
        let label: String = "ca.russellgordon.plantoir.deploy.ICS3U.section1"
        func line(_ object: [String: Any]) throws -> UndoReadLine {
            return UndoReadLine.read(try JSONSerialization.data(withJSONObject: object))
        }
        func begin(_ seq: Int, _ ops: [[String: Any]], _ key: String) -> [String: Any] {
            let step: [String: Any] = [
                "seq": seq, "madeAt": "2026-12-14T10:00:00Z", "ops": ops,
                "action": ["key": key, "arguments": ["section": "1"]]
            ]
            return ["v": 1, "seq": seq, "event": "begin", "at": "2026-12-14T10:00:00Z", "step": step]
        }
        func applied(_ seq: Int) -> [String: Any] {
            return ["v": 1, "seq": seq, "event": "applied", "at": "2026-12-14T10:00:01Z"]
        }
        let pref: [String: Any] = ["kind": "external", "target": "preference:aPreferenceForTheCases", "before": "a", "after": "b"]
        let schedule: [String: Any] = [
            "kind": "external", "target": "scheduledDeploy:" + label, "before": NSNull(),
            "after": ["plist": "cA==", "script": "cw=="]
        ]
        let website: [String: Any] = [
            "kind": "external", "target": "website:ICS3U/section1/netlify",
            "before": ["site": "s-1", "version": "d-old"], "after": ["site": "s-1", "version": "d-new"]
        ]
        let lines: [[String: Any]] = [
            begin(1, [pref], "changeSetting"), applied(1),
            begin(2, [schedule], "scheduleDeploy"), applied(2),
            begin(3, [website], UndoDeployOffer.deployActionKey), applied(3),
            ["v": 1, "seq": 2, "event": "scheduleRan", "job": "another.label"],
            ["v": 1, "seq": 1, "event": "scheduleRan", "job": label],
            ["v": 1, "seq": 2, "event": "scheduleRan", "job": label]
        ]
        var fold: UndoFold = UndoFold()
        var index: Int = 0
        for object in lines {
            let read: UndoReadLine = try line(object)
            XCTAssertNotNil(read.event, "line \(index) reads")
            fold.take(read, at: UndoPosition(segment: 0, line: index))
            index += 1
        }
        XCTAssertEqual(fold.records[1]?.phase, .done, "a step that set no such job stays")
        XCTAssertEqual(fold.records[2]?.phase, .ranOut, "the Schedule Deploy step leaves the list")
        XCTAssertEqual(fold.records[3]?.phase, .done, "the deploy stays at the head")
        XCTAssertEqual(fold.records[2]?.phase.isOnTheList, false)
        XCTAssertEqual(fold.barriers.count, 0, "the line is never a barrier")
    }
}

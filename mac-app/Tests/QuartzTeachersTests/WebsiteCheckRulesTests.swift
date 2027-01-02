import JavaScriptCore
import XCTest
@testable import QuartzTeachers

/// Runs `contracts/shared-rules.json` → `websiteCheck` (#1233): the rules,
/// every case of them, and every sentence. Nothing here opens a page.
@MainActor
final class WebsiteCheckRulesTests: XCTestCase {

    // MARK: - Functions

    func section() throws -> [String: Any] {
        return try SharedRulesContractTests.section("websiteCheck")
    }

    func part(_ name: String) throws -> [String: Any] {
        return try XCTUnwrap(try section()[name] as? [String: Any], name)
    }

    func cases(_ part: [String: Any], _ key: String = "cases") throws -> [[String: Any]] {
        let found: [[String: Any]] = try XCTUnwrap(part[key] as? [[String: Any]], key)
        XCTAssertFalse(found.isEmpty, key)
        return found
    }

    // MARK: - Tests: when and what

    func testADeployIsOwedACheckAsTheContractSays() throws {
        let when: [String: Any] = try part("when")
        for testCase in try cases(try XCTUnwrap(when["owed"] as? [String: Any])) {
            XCTAssertEqual(
                WebsiteCheckRules.isOwed(
                    newestDeploy: testCase["newestDeploy"] as? String, lastChecked: testCase["lastChecked"] as? String
                ),
                testCase["owed"] as? Bool, "\(testCase["name"] ?? "")"
            )
        }
    }

    func testTheWebsitesAddressIsTheContracts() throws {
        for testCase in try cases(try part("website")) {
            let address: URL? = WebsiteCheckRules.address(
                destination: try XCTUnwrap(testCase["destination"] as? String),
                ownDomain: try XCTUnwrap(testCase["ownDomain"] as? String),
                record: try XCTUnwrap(testCase["record"] as? [String: Any])
            )
            XCTAssertEqual(address?.absoluteString, testCase["address"] as? String, "\(testCase["name"] ?? "")")
        }
    }

    func testOnlyPagesThatHoldSomethingAreOpened() throws {
        let pages: [String: Any] = try part("pages")
        XCTAssertEqual(pages["holds"] as? [String], WebsiteCheckRules.holds)
        for testCase in try cases(pages) {
            XCTAssertEqual(
                WebsiteCheckRules.isOpened(html: try XCTUnwrap(testCase["html"] as? String)),
                testCase["opened"] as? Bool, "\(testCase["name"] ?? "")"
            )
        }
    }

    func testTheLimitsAreTheContracts() throws {
        let limits: [String: Any] = try part("limits")
        let ours: [String: Int] = [
            "secondsForAPage": WebsiteCheckRules.secondsForAPage,
            "pagesAtOnce": WebsiteCheckRules.pagesAtOnce,
            "millisecondsBetweenLooks": WebsiteCheckRules.millisecondsBetweenLooks,
            "drawingClockMilliseconds": WebsiteCheckRules.drawingClockMilliseconds,
            "secondsBeforeAskingForFiles": WebsiteCheckRules.secondsBeforeAskingForFiles,
            "secondsBetweenAsksForTheNewVersion": WebsiteCheckRules.secondsBetweenAsksForTheNewVersion,
            "secondsGitHubMayShowTheOldVersion": WebsiteCheckRules.secondsGitHubMayShowTheOldVersion,
            "secondsAPageGivesUpAfter": WebsiteCheckRules.secondsAPageGivesUpAfter,
            "triesBeforeAProblem": WebsiteCheckRules.triesBeforeAProblem,
        ]
        var theirs: [String: Int] = [:]
        for (key, value) in limits {
            if let number = value as? Int {
                theirs[key] = number
            }
        }
        XCTAssertEqual(ours, theirs)
    }

    func testAPagesAddressIsItsPlaceOnTheWebsite() throws {
        let website: URL = try XCTUnwrap(URL(string: "https://ics3u-s1.netlify.app/"))
        XCTAssertEqual(WebsiteCheckRules.pageAddress(slug: "index", website: website).absoluteString, website.absoluteString)
        XCTAssertEqual(
            WebsiteCheckRules.pageAddress(slug: "Unit-1/index", website: website).absoluteString,
            "https://ics3u-s1.netlify.app/Unit-1/"
        )
        XCTAssertEqual(
            WebsiteCheckRules.pageAddress(slug: "Unit-1/Été", website: website).absoluteString,
            "https://ics3u-s1.netlify.app/Unit-1/%C3%89t%C3%A9"
        )
    }

    // MARK: - Tests: what an answer means

    /// Each case's tries, through the same steps a check takes.
    func testOutcomesOfTriesAreTheContracts() throws {
        for testCase in try cases(try part("outcomes")) {
            let tries: [String] = try XCTUnwrap(testCase["tries"] as? [String])
            var items: [WebsiteCheckItem] = [WebsiteCheckItem(kind: "sketch", number: 1, state: tries[0])]
            if tries.count > 1 {
                XCTAssertTrue(WebsiteCheckRules.isTriedAgain(items, tries: 1))
                items = WebsiteCheckRules.joining(
                    first: items, second: [WebsiteCheckItem(kind: "sketch", number: 1, state: tries[1])]
                )
            }
            XCTAssertEqual(
                WebsiteCheckRules.outcome(ofTries: [items[0].state]).rawValue, testCase["outcome"] as? String,
                "\(testCase["name"] ?? "")"
            )
        }
        XCTAssertFalse(WebsiteCheckRules.isTriedAgain([WebsiteCheckItem(kind: "sketch", number: 1, state: "wait")], tries: 1))
    }

    /// Running out of time is never a problem: the page could not be checked.
    func testTimeRunningOutReadsCouldNotBeChecked() {
        let late: WebsiteCheckPageResult = WebsiteCheckPageResult(
            place: "Unit 1/Loops", wasReached: true,
            items: [WebsiteCheckItem(kind: "code", number: 1, state: "wait", language: "python")]
        )
        XCTAssertTrue(late.couldNotBeChecked)
        XCTAssertTrue(WebsiteCheckRules.rows(
            pages: [late], courseShown: "ICS3U", section: 1, checkedAt: "now", before: []
        ).isEmpty)
        let nothing: WebsiteCheckPageResult = WebsiteCheckPageResult(place: "a", wasReached: false, items: [])
        XCTAssertTrue(nothing.couldNotBeChecked)
    }

    /// The words inside a YouTube player, read by the bundled script itself.
    func testAYouTubePlayersWordsAreReadAsTheContractSays() throws {
        let script: String = try XCTUnwrap(WebsiteCheckScripts.bundled()).videoPlayer
        let videos: [String: Any] = try part("videos")
        for testCase in try cases(videos, "playerWordCases") {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let host: String = try XCTUnwrap(URL(string: try XCTUnwrap(testCase["address"] as? String))?.host())
            var response: [String: Any] = [:]
            if let says = testCase["says"] as? [String: Any] {
                response["previewPlayabilityStatus"] = says
            }
            let context: JSContext = try XCTUnwrap(JSContext())
            let said: Data = try JSONSerialization.data(withJSONObject: response)
            context.setObject(String(decoding: said, as: UTF8.self), forKeyedSubscript: "said" as NSString)
            context.setObject(host, forKeyedSubscript: "host" as NSString)
            context.evaluateScript("""
                var location = { hostname: host }
                var document = { querySelector: () => null }
                var window = { ytcfg: { data_: { PLAYER_VARS: { embedded_player_response: said } } } }
                """)
            let answer: String = try XCTUnwrap(context.evaluateScript(script)?.toString(), name)
            let facts: [String: Any] = try XCTUnwrap(
                try JSONSerialization.jsonObject(with: Data(answer.utf8)) as? [String: Any], name
            )
            XCTAssertEqual(facts["status"] as? String, testCase["status"] as? String, name)
        }
    }

    func testVideosAreJudgedAsTheContractSays() throws {
        let videos: [String: Any] = try part("videos")
        for number in try cases(videos, "byNumber") {
            for host in ["youtube", "vimeo"] where (number["host"] as? String ?? host) == host {
                let outcome: WebsiteCheckRules.Outcome? = WebsiteCheckRules.videoOutcome(
                    publicStatus: number["status"] as? Int, host: host
                )
                XCTAssertEqual(outcome?.rawValue ?? "askThePlayer", number["means"] as? String, host)
            }
        }
        for testCase in try cases(videos, "playerCases") {
            XCTAssertEqual(
                WebsiteCheckRules.videoState(
                    host: try XCTUnwrap(testCase["host"] as? String),
                    publicAnswered: testCase["publicAnswered"] as? Int,
                    playerAnswered: try XCTUnwrap(testCase["answered"] as? Int),
                    status: testCase["status"] as? String, hasVideo: try XCTUnwrap(testCase["video"] as? Bool)
                ),
                testCase["outcome"] as? String, "\(testCase["name"] ?? "")"
            )
        }
        for testCase in try cases(videos, "addressCases") {
            XCTAssertEqual(
                WebsiteCheckRules.videoAddress(
                    player: try XCTUnwrap(testCase["player"] as? String), host: try XCTUnwrap(testCase["host"] as? String)
                ),
                testCase["video"] as? String
            )
        }
        XCTAssertEqual(
            WebsiteCheckRules.publicAddress(video: "https://vimeo.com/76979871", host: "vimeo")?.absoluteString,
            "https://vimeo.com/api/oembed.json?url=https%3A%2F%2Fvimeo.com%2F76979871"
        )
        XCTAssertEqual(
            WebsiteCheckRules.publicAddress(video: "https://www.youtube.com/watch?v=WUvTyaaNkzM", host: "youtube")?.absoluteString,
            "https://www.youtube.com/oembed?format=json&url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3DWUvTyaaNkzM"
        )
    }

    /// The page the website serves is the one just deployed, whatever the
    /// deploy did to its links and the host to what is round the article.
    func testTheVersionJustDeployedIsKnownByItsArticle() throws {
        for testCase in try cases(try part("newVersion")) {
            let address: String = (testCase["website"] as? String) ?? "https://ics3u-s1.netlify.app/"
            XCTAssertEqual(
                WebsiteCheckRules.isTheSameVersion(
                    built: try XCTUnwrap(testCase["built"] as? String), served: try XCTUnwrap(testCase["served"] as? String),
                    folder: WebsiteCheckRules.folder(of: try XCTUnwrap(URL(string: address)))
                ),
                testCase["same"] as? Bool, "\(testCase["name"] ?? "")"
            )
        }
    }

    /// GitHub may show a page's old version for ten minutes (ruling 318.5), so
    /// a check within that time compares each page, whatever began it.
    func testAPageIsComparedWhileTheOldVersionMayBeShown() throws {
        let reasons: [String: WebsiteCheckReason] = ["deploy": .deploy, "owed": .owed, "command": .command]
        let formatter: ISO8601DateFormatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withYear, .withMonth, .withDay, .withTime, .withTimeZone]
        let asks: [String: Any] = try XCTUnwrap(try part("newVersion")["asks"] as? [String: Any])
        for testCase in try cases(asks) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            XCTAssertEqual(
                WebsiteCheckRules.asksForTheNewVersion(
                    why: try XCTUnwrap(reasons[try XCTUnwrap(testCase["why"] as? String)]),
                    deploy: try XCTUnwrap(testCase["deploy"] as? String),
                    servedAt: testCase["servedAt"] as? String,
                    now: try XCTUnwrap(formatter.date(from: try XCTUnwrap(testCase["now"] as? String)), name)
                ),
                testCase["asks"] as? Bool, name
            )
        }
    }

    // MARK: - Tests: the record

    /// Beside something broken, what could not be judged keeps the row it had.
    func testWhatIsNotKnownKeepsItsRowBesideSomethingBroken() throws {
        let one: WebsiteCheckItem = WebsiteCheckItem(kind: "sketch", number: 1, state: "broken")
        let two: WebsiteCheckItem = WebsiteCheckItem(kind: "sketch", number: 2, state: "broken")
        let line: WebsiteCheckItem = WebsiteCheckItem(kind: "sketchLine", number: 2, state: "broken", line: 4, text: "x")
        let before: [[String: Any]] = WebsiteCheckRules.rows(
            pages: [WebsiteCheckPageResult(place: "a", wasReached: true, items: [two, line])],
            courseShown: "MPM2D", section: 1, checkedAt: "T1", before: []
        )
        let after: [[String: Any]] = WebsiteCheckRules.rows(
            pages: [WebsiteCheckPageResult(place: "a", wasReached: true, items: [one, two.changed(to: "wait")])],
            courseShown: "MPM2D", section: 1, checkedAt: "T2", before: before
        )
        var ids: Set<String> = []
        for row in after {
            ids.insert((row["id"] as? String) ?? "")
        }
        XCTAssertEqual(ids, [
            "sketchNotOpenOnTheWebsite|a|1", "sketchNotOpenOnTheWebsite|a|2", "sketchLineNotUnderstood|a|2|4",
        ])
    }

    func testAPageThatCouldNotBeCheckedKeepsItsRows() throws {
        let broken: WebsiteCheckItem = WebsiteCheckItem(kind: "sketch", number: 2, state: "broken")
        let first: [[String: Any]] = WebsiteCheckRules.rows(
            pages: [
                WebsiteCheckPageResult(place: "a", wasReached: true, items: [broken]),
                WebsiteCheckPageResult(place: "b", wasReached: true, items: [broken]),
                WebsiteCheckPageResult(place: "c", wasReached: true, items: [broken]),
            ],
            courseShown: "MPM2D", section: 1, checkedAt: "T1", before: []
        )
        XCTAssertEqual(first.count, 3)
        XCTAssertEqual(first[0]["id"] as? String, "sketchNotOpenOnTheWebsite|a|2")
        let second: [[String: Any]] = WebsiteCheckRules.rows(
            pages: [
                WebsiteCheckPageResult(place: "a", wasReached: true, items: [broken]),
                WebsiteCheckPageResult(place: "b", wasReached: true, items: [broken.changed(to: "wait")]),
                WebsiteCheckPageResult(place: "c", wasReached: true, items: [broken.changed(to: "ok")]),
            ],
            courseShown: "MPM2D", section: 1, checkedAt: "T2", before: first
        )
        XCTAssertEqual(second.count, 2, "c works now, so its row goes")
        let still: [String: Any] = try XCTUnwrap(second.first)
        XCTAssertEqual(still["firstSeen"] as? String, "T1")
        XCTAssertEqual(still["lastSeen"] as? String, "T2")
        let kept: [String: Any] = try XCTUnwrap(second.last)
        XCTAssertEqual(kept["page"] as? String, "b")
        XCTAssertEqual(kept["carried"] as? Bool, true)
    }

    func testTheChecksRowsJoinTheBuilds() throws {
        for testCase in try cases(try part("record"), "joinCases") {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let build: [String: Any] = try XCTUnwrap(testCase["build"] as? [String: Any])
            var buildRows: [SectionProblemRow] = []
            for id in try XCTUnwrap(build["rows"] as? [String]) {
                buildRows.append(SectionProblemRow(id: id, kind: "figuresCouldNotBeDrawn", page: "p"))
            }
            let record: SectionProblemsRecord = SectionProblemsRecord(
                course: "MPM2D", section: 1, buildId: "B", builtAt: nil, occasion: "deploy", rows: buildRows,
                pagesShown: [], newIDs: Set(try XCTUnwrap(build["new"] as? [String])).sorted(), goneIDs: [],
                siteSaidComplete: true, alertKey: try XCTUnwrap(build["alertKey"] as? String)
            )
            var check: WebsiteCheckRecord?
            if let ids = testCase["check"] as? [String] {
                var checkRows: [SectionProblemRow] = []
                for id in ids {
                    checkRows.append(SectionProblemRow(id: id, kind: "sketchNotOpenOnTheWebsite", page: "p", source: "check"))
                }
                check = WebsiteCheckRecord(course: "MPM2D", section: 1, deploy: "D", rows: checkRows)
            }
            let joined: SectionProblemsRecord = try XCTUnwrap(WebsiteCheckRules.joined(
                build: record, check: check, buildWasAnswered: try XCTUnwrap(testCase["buildAnswered"] as? Bool)
            ))
            let expect: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            var ids: [String] = []
            for row in joined.rows {
                ids.append(row.id)
            }
            XCTAssertEqual(joined.alertKey, expect["alertKey"] as? String, name)
            XCTAssertEqual(ids, expect["rows"] as? [String], name)
            XCTAssertEqual(Array(joined.newIDs), expect["new"] as? [String], name)
        }
        XCTAssertEqual(WebsiteCheckRules.buildKey(ofJoined: "B1+check-2d711642"), "B1")
        XCTAssertNil(WebsiteCheckRules.buildKey(ofJoined: "B1"))
    }

    // MARK: - Tests: the words

    func testEverySentenceIsTheContracts() throws {
        let words: [String: Any] = try part("words")
        let ours: [String: String] = [
            "menuItem": WebsiteCheckWording.menuItem,
            "title": WebsiteCheckWording.title(course: "{course}", section: "{section}"),
            "progress": WebsiteCheckWording.progress(page: "{page}", count: "{count}"),
            "done": WebsiteCheckWording.done,
            "cancel": WebsiteCheckWording.cancel,
            "pagesChecked": WebsiteCheckWording.pagesChecked(count: "{count}"),
            "pagesCheckedOne": WebsiteCheckWording.pagesCheckedOne,
            "noProblems": WebsiteCheckWording.noProblems,
            "problems": WebsiteCheckWording.problems(count: "{count}"),
            "problemsOne": WebsiteCheckWording.problemsOne,
            "couldNotBeChecked": WebsiteCheckWording.couldNotBeChecked(count: "{count}"),
            "couldNotBeCheckedOne": WebsiteCheckWording.couldNotBeCheckedOne,
            "nothingToCheck": WebsiteCheckWording.nothingToCheck,
            "websiteNotReached": WebsiteCheckWording.websiteNotReached,
            "python": try XCTUnwrap(WebsiteCheckWording.languageNames["python"]),
            "swift": try XCTUnwrap(WebsiteCheckWording.languageNames["swift"]),
            "youtube": try XCTUnwrap(WebsiteCheckWording.hostNames["youtube"]),
            "vimeo": try XCTUnwrap(WebsiteCheckWording.hostNames["vimeo"]),
        ]
        var theirs: [String: String] = [:]
        let notSaid: Set<String> = ["note", "howTheyJoin", "websiteNotReachedMark", "confirmed", "where"]
        for (key, value) in words where !notSaid.contains(key) {
            if let sentence = value as? String {
                theirs[key] = sentence
            }
        }
        XCTAssertEqual(ours, theirs)
        for testCase in try cases(words, "summaryCases") {
            var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
            count.checked = try XCTUnwrap(testCase["checked"] as? Int)
            count.notChecked = try XCTUnwrap(testCase["notChecked"] as? Int)
            count.problemIDs = Array(repeating: "x", count: try XCTUnwrap(testCase["problems"] as? Int))
            XCTAssertEqual(WebsiteCheckWording.summary(count), testCase["lines"] as? [String])
        }
    }

    func testEveryRowIsTheContracts() throws {
        var ours: [String: WebsiteCheckWording.RowTemplate] = [:]
        for (kind, value) in try part("rows") {
            guard let row = value as? [String: String] else {
                continue
            }
            ours[try XCTUnwrap(row["judged"])] = WebsiteCheckWording.RowTemplate(
                kind: kind, item: try XCTUnwrap(row["item"]), sentence: try XCTUnwrap(row["sentence"]),
                detail: try XCTUnwrap(row["detail"]), prompt: row["prompt"],
                name: try XCTUnwrap(row["name"]), place: try XCTUnwrap(row["place"]),
                whatWentWrong: try XCTUnwrap(row["whatWentWrong"]), likelyCause: row["likelyCause"],
                whatToDo: try XCTUnwrap(row["whatToDo"])
            )
        }
        XCTAssertEqual(ours, WebsiteCheckWording.rows)

        var kinds: Set<String> = []
        for (_, template) in WebsiteCheckWording.rows {
            kinds.insert(template.kind)
        }
        XCTAssertEqual(kinds, FixWithAssistant.websiteCheckKinds)
        var fromACheck: Set<String> = []
        let problems: [String: Any] = try SharedRulesContractTests.section("sectionProblems")
        for kind in try cases(problems, "kinds") where (kind["from"] as? String) == "check" {
            fromACheck.insert(try XCTUnwrap(kind["kind"] as? String))
        }
        XCTAssertEqual(kinds, fromACheck)
    }

    /// The parts of a row (306) say what its `item`, `sentence` and `detail`
    /// say, so the two cannot drift apart (#1235).
    func testTheRowsPartsAreTodaysWords() throws {
        for (kind, value) in try part("rows") {
            guard let row = value as? [String: String] else {
                continue
            }
            XCTAssertFalse(try XCTUnwrap(row["name"], kind).isEmpty, kind)
            XCTAssertFalse(try XCTUnwrap(row["whatWentWrong"], kind).isEmpty, kind)
            XCTAssertTrue(try XCTUnwrap(row["place"], kind).hasPrefix("{page}"), kind)
            var detail: String = try XCTUnwrap(row["whatToDo"], kind)
            if row["prompt"] != nil {
                // Its few words name no place, so pointing at it does.
                let place: String = try XCTUnwrap(row["place"], kind)
                detail = [place, try XCTUnwrap(row["likelyCause"], kind), detail].joined(separator: "\n\n")
                XCTAssertEqual(row["name"], row["item"], kind)
                XCTAssertEqual(row["whatWentWrong"], row["sentence"], kind)
            } else if let cause = row["likelyCause"] {
                detail = cause + " " + detail
            }
            XCTAssertEqual(detail, row["detail"], kind)
        }
    }

    func testARowNamesWhatIsWrongAndTheFrontPageByItsName() throws {
        let line: WebsiteCheckItem = WebsiteCheckItem(
            kind: "sketchLine", number: 1, state: "broken", line: 2, text: "Cirle(A, 3)"
        )
        let row: WebsiteCheckWording.RowWords = try XCTUnwrap(
            WebsiteCheckWording.row(for: line, page: "Unit 1/Circles", courseShown: "MPM2D", section: 1)
        )
        XCTAssertEqual(row.item, "“Unit 1/Circles”, sketch 1, line 2: GeoGebra did not understand “Cirle(A, 3)”.")
        let front: WebsiteCheckWording.RowWords = try XCTUnwrap(
            WebsiteCheckWording.row(for: line, page: "section1/index", courseShown: "MPM2D", section: 1)
        )
        XCTAssertTrue(front.item.hasPrefix(SaveThatStopped.Wording.frontPage + ", sketch 1"), front.item)
        XCTAssertTrue(front.handedOn.contains("section1/index"))
    }

    /// Every row the check writes carries its short name and explanation
    /// (#1235): filled, the front page by its name, the line on the name of a
    /// sketch's line only, and no likelyCause where the contract gives none.
    func testEveryRowTheCheckWritesCarriesItsParts() throws {
        for place in ["Unit 1/Circles", "section1/index"] {
            let shown: String = place == "section1/index" ? "Front page" : place
            for (kind, value) in try part("rows") {
                guard let words = value as? [String: String] else {
                    continue
                }
                let judged: String = try XCTUnwrap(words["judged"])
                let isALine: Bool = judged == "sketchLine"
                let item: WebsiteCheckItem = WebsiteCheckItem(
                    kind: judged, number: 2, state: "broken", language: "python", line: isALine ? 5 : nil,
                    text: isALine ? "Cirle({page}, 3)" : nil, host: "youtube"
                )
                let rows: [[String: Any]] = WebsiteCheckRules.rows(
                    pages: [WebsiteCheckPageResult(place: place, wasReached: true, items: [item])],
                    courseShown: "MPM2D", section: 1, checkedAt: "2026-11-01T13:00:00Z", before: []
                )
                XCTAssertEqual(rows.count, 1, kind)
                let row: SectionProblemRow = try XCTUnwrap(SectionProblemRow(try XCTUnwrap(rows.first)), kind)
                var expected: [String: String] = [:]
                for key in ["name", "place", "whatWentWrong", "likelyCause", "whatToDo"] {
                    expected[key] = words[key]?
                        .replacingOccurrences(of: "{page}", with: shown)
                        .replacingOccurrences(of: "{number}", with: "2")
                        .replacingOccurrences(of: "{line}", with: "5")
                        .replacingOccurrences(of: "{language}", with: "Python")
                        .replacingOccurrences(of: "{host}", with: "YouTube")
                        .replacingOccurrences(of: "{text}", with: "Cirle({page}, 3)")
                }
                if isALine {
                    expected["name"] = try XCTUnwrap(expected["name"]) + ", line 5"
                }
                XCTAssertEqual(row.name, expected["name"], kind)
                XCTAssertEqual(row.place, expected["place"], kind)
                XCTAssertEqual(row.whatWentWrong, expected["whatWentWrong"], kind)
                XCTAssertEqual(row.likelyCause, expected["likelyCause"], kind)
                XCTAssertEqual(row.whatToDo, expected["whatToDo"], kind)
            }
        }
    }

    /// A 3D model's and a tune's row (ruling 318.6): the ruled few words in
    /// the list, the ruled sentences below, and which one it is, for the
    /// teacher and for an assistant alike.
    func testAModelsAndATunesRowsAreTheRuledWords() throws {
        let tune: WebsiteCheckWording.RowWords = try XCTUnwrap(WebsiteCheckWording.row(
            for: WebsiteCheckItem(kind: "tune", number: 1, state: "broken"),
            page: "Unit 3/Folk songs", courseShown: "AMU2O", section: 1
        ))
        XCTAssertEqual(tune.item, "Did not play on the website")
        XCTAssertEqual(tune.sentence, "A tune did not play on the website.")
        XCTAssertEqual(
            tune.detail,
            "Unit 3/Folk songs, tune 1\n\n"
                + "Part of the page may not have arrived. Until it is fixed, students may not be able to play the tune.\n\n"
                + "Open the page on the website. If the tune does not play there either, deploy the section again."
        )
        XCTAssertEqual(tune.handedOn, "Unit 3/Folk songs, tune 1: A tune did not play on the website.")
        XCTAssertEqual(SectionProblemsWording.kindLabels[tune.kind], "Music")

        let model: WebsiteCheckWording.RowWords = try XCTUnwrap(WebsiteCheckWording.row(
            for: WebsiteCheckItem(kind: "model", number: 2, state: "broken"),
            page: "section1/index", courseShown: "AMU2O", section: 1
        ))
        XCTAssertEqual(model.item, "Did not open on the website")
        XCTAssertEqual(model.sentence, "A 3D model did not open on the website.")
        XCTAssertEqual(
            model.detail,
            SaveThatStopped.Wording.frontPage + ", model 2\n\n"
                + "Part of the page may not have arrived. Until it is fixed, students may not be able to open the model.\n\n"
                + "Open the page on the website. If the model does not open there either, deploy the section again."
        )
        XCTAssertEqual(model.handedOn, "section1/index, model 2: A 3D model did not open on the website.")
        XCTAssertEqual(SectionProblemsWording.kindLabels[model.kind], "3D model")
    }

    // MARK: - Tests: what the rows are handed on with

    func testAnAssistantIsToldToDeployAgain() throws {
        let fixWith: [String: Any] = try FixWithAssistantTests.fixWith()
        let closings: [String: String] = [
            "closingPreview": FixWithAssistant.closingPreview,
            "closingDeploy": FixWithAssistant.closingDeploy,
            "closingBoth": FixWithAssistant.closingBoth,
            "closingDeployAgain": FixWithAssistant.closingDeployAgain,
        ]
        for testCase in try cases(fixWith, "closingCases") {
            var rows: [SectionProblemRow] = []
            for kind in try XCTUnwrap(testCase["kinds"] as? [String]) {
                rows.append(SectionProblemRow(id: kind, kind: kind, page: "p"))
            }
            let name: String = try XCTUnwrap(testCase["closing"] as? String)
            XCTAssertEqual(FixWithAssistant.closing(for: rows), closings[name], "\(rows.count) rows, \(name)")
        }
        let sketch: SectionProblemRow = SectionProblemRow(id: "a", kind: "sketchLineNotUnderstood", page: "p")
        let figure: SectionProblemRow = SectionProblemRow(id: "b", kind: "figuresCouldNotBeDrawn", page: "p")
        XCTAssertEqual(FixWithAssistant.occasionNamed(for: [sketch], buildOccasion: "deploy"), "check")
        XCTAssertEqual(FixWithAssistant.occasionNamed(for: [sketch, figure], buildOccasion: "deploy"), "deploy")
    }

    func testTheTrailLineSaysCountsAndNeverAPage() throws {
        let trail: [String: Any] = try SharedRulesContractTests.section("activityTrail")
        var event: [String: Any]?
        for recorded in try cases(trail, "mustRecord") where (recorded["event"] as? String) == "website checked" {
            event = recorded
        }
        let why: [String: String] = try XCTUnwrap(event?["whyStarted"] as? [String: String])
        XCTAssertEqual(why["deploy"], WebsiteCheckReason.deploy.trailWords)
        XCTAssertEqual(why["owed"], WebsiteCheckReason.owed.trailWords)
        XCTAssertEqual(why["command"], WebsiteCheckReason.command.trailWords)
        XCTAssertEqual(ActivityTrail.Event.websiteChecked.rawValue, "website checked")
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.checked = 8
        count.notChecked = 1
        count.problemIDs = ["pictureMissingOnTheWebsite|Unit 1/Secret Page|1"]
        let line: String = WebsiteCheckRules.trailLine(ending: .finished(count), why: .deploy)
        XCTAssertTrue(line.contains("8 pages checked, 1 not, 1 problems"), line)
        XCTAssertFalse(line.contains("Secret Page"), line)
    }
}

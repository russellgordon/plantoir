import XCTest
@testable import QuartzTeachers

/// The site-health contract, run against this app's own reading of it.
///
/// Without this the contract's `siteHealth` section was exercised only by the
/// Python that WRITES those lines — so the marker prefix and the wording were
/// unpinned across exactly the boundary the contract exists to protect. A
/// toolchain that changed its prefix would have gone on printing findings that
/// neither app could see, and nothing would have failed.
@MainActor
final class SiteHealthContractTests: XCTestCase {

    // MARK: - Stored properties

    private var siteHealth: [String: Any] = [:]

    // MARK: - Functions

    override func setUpWithError() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        siteHealth = try XCTUnwrap(all["siteHealth"] as? [String: Any])
    }

    /// Ruling 340, 4a: an assistant is given a circuit's faults a line each,
    /// under the sentence. A check not named there keeps its one paragraph.
    /// Ruling 349.4: what students see is said only when a circuit cannot be shown.
    func testACircuitsFaultsAreALineEachInAnAssistantsAnswer() throws {
        let rule: [String: Any] = try XCTUnwrap(siteHealth["detailUnderItsSentence"] as? [String: Any])
        XCTAssertEqual(rule["checks"] as? [String], SiteHealthFinding.checksWithTheDetailUnderTheSentence)
        var wasTried: Bool = false
        for check in try XCTUnwrap(siteHealth["checks"] as? [[String: Any]])
        where check["name"] as? String == "circuitsNotReady" {
            let circuitStillShows: [String] = try XCTUnwrap(check["circuitStillShows"] as? [String])
            for one in try XCTUnwrap(check["cases"] as? [[String: Any]]) {
                let sentence: String = try XCTUnwrap(one["sentence"] as? String)
                let detail: String = try XCTUnwrap(one["detail"] as? String)
                var aCircuitCannotBeShown: Bool = false
                for circuit in try XCTUnwrap(one["circuits"] as? [[String: Any]]) {
                    let reason: String = try XCTUnwrap(circuit["reason"] as? String)
                    if !circuitStillShows.contains(reason) {
                        aCircuitCannotBeShown = true
                    }
                }
                let whatStudentsSee: String = "Until a circuit can be shown, students see its block’s lines as you wrote them.\n\n"
                XCTAssertEqual(detail.hasPrefix(whatStudentsSee), aCircuitCannotBeShown, detail)
                XCTAssertEqual(try answer(naming: "circuitsNotReady", sentence, detail), "Done.\n\n\(sentence)\n\n\(detail)")
                wasTried = true
            }
        }
        XCTAssertTrue(wasTried)
        XCTAssertEqual(try answer(naming: "mediaFolderMissing", "One.", "Two."), "Done.\n\nOne. Two.")
    }

    /// What an assistant is told after a build that found this one problem.
    private func answer(naming name: String, _ sentence: String, _ detail: String) throws -> String {
        let finding: [String: Any] = [
            "name": name, "sentence": sentence, "detail": detail, "fixable": false, "course": "SNC2D", "section": 2,
        ]
        let line: String = String(decoding: try JSONSerialization.data(withJSONObject: finding), as: UTF8.self)
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(SiteHealthFinding.markerPrefix + " " + line + "\n")
        return SiteHealthFinding.appending(to: "Done.", from: runner)
    }

    /// `siteHealth.linksIntoHiddenPages.cases` through the mac's own reader of
    /// the same question, `AssistSectionGraph.linksIntoHiddenPages` — the one
    /// check_section answers with (#333). The build's reader runs the same
    /// cases in `scripts/test_links_into_hidden_pages.py`; if the two stopped
    /// agreeing, a teacher would be told different things by the build and by
    /// the assistant about the same links.
    func testTheLinksIntoHiddenPagesCasesHoldForTheSectionGraph() throws {
        let block: [String: Any] = try XCTUnwrap(siteHealth["linksIntoHiddenPages"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10, "the contract lost cases")
        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            let laidOut: [[String: Any]] = try XCTUnwrap(oneCase["pages"] as? [[String: Any]], name)
            var pages: [AssistSectionPage] = []
            for laid in laidOut {
                let path: String = try XCTUnwrap(laid["path"] as? String, name)
                let body: String = laid["body"] as? String ?? ""
                let visible: Bool = laid["visible"] as? Bool ?? true
                let url: URL = URL(fileURLWithPath: "/c/ICS3U/\(path)")
                var withinSection: String = path
                if path.hasPrefix("section1/") {
                    withinSection = String(path.dropFirst("section1/".count))
                }
                pages.append(AssistSectionPage(
                    title: url.deletingPathExtension().lastPathComponent,
                    displayTitle: url.deletingPathExtension().lastPathComponent,
                    fileURL: url, relativePath: path,
                    isSectionLocal: path.hasPrefix("section1/"),
                    isVisibleToStudents: visible, visibilityIsCertain: true, date: nil,
                    linkedTitles: AssistSectionGraph.linkTargets(in: body),
                    classFolderNames: ["All Classes"], pathWithinSection: withinSection
                ))
            }
            let graph: AssistSectionGraph = AssistSectionGraph(courseCode: "ICS3U", sectionNumber: 1, pages: pages)
            var found: [[String]] = []
            for link in graph.linksIntoHiddenPages() {
                var from: String = link.fromRelativePath
                if from.lowercased().hasSuffix(".md") {
                    from = String(from.dropLast(3))
                }
                found.append([from, link.toTitle])
            }
            let expected: [[String]] = try XCTUnwrap(oneCase["expect"] as? [[String]], name)
            var expectedByTitle: [[String]] = []
            for pair in expected {
                let to: String = (pair[1] as NSString).lastPathComponent
                expectedByTitle.append([pair[0], to])
            }
            XCTAssertEqual(found, expectedByTitle, name)
        }
    }

    func testTheMarkerPrefixMatchesTheContract() throws {
        let marker: [String: Any] = try XCTUnwrap(siteHealth["marker"] as? [String: Any])
        let prefix: String = try XCTUnwrap(marker["prefix"] as? String)
        XCTAssertEqual(SiteHealthFinding.markerPrefix, prefix,
                       "the app would stop seeing findings the toolchain still prints")
    }

    /// Every sentence in the contract must survive the round trip the real
    /// path takes — printed as a marker line, read back by the app — with its
    /// placeholders filled in and nothing left showing.
    func testEveryContractSentenceSurvivesTheRoundTrip() throws {
        let checks: [[String: Any]] = try XCTUnwrap(siteHealth["checks"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(checks.count, 5, "the contract lost checks")

        for check in checks {
            let name: String = try XCTUnwrap(check["name"] as? String)
            let sentence: String = try XCTUnwrap(check["sentence"] as? String)
                .replacingOccurrences(of: "{course}", with: "ICS3U")
                .replacingOccurrences(of: "{section}", with: "1")
                .replacingOccurrences(of: "{page}", with: "College Board Curriculum Coverage")
            // Filled as the build fills it, so nothing is left in braces (#128
            // gave handWrittenCoveragePage a {page} of its own).
            XCTAssertFalse(sentence.contains("{page}"), name)
            let detail: String = try XCTUnwrap(check["detail"] as? String)
            let fixable: Bool = try XCTUnwrap(check["fixable"] as? Bool)

            let payload: [String: Any] = [
                "name": name, "sentence": sentence, "detail": detail,
                "fixable": fixable, "course": "ICS3U", "section": 1,
            ]
            let data: Data = try JSONSerialization.data(withJSONObject: payload)
            let line: String = SiteHealthFinding.markerPrefix + " "
                + (String(data: data, encoding: .utf8) ?? "")

            let found: [SiteHealthFinding] = SiteHealthFinding.findings(in: line)
            XCTAssertEqual(found.count, 1, name)
            XCTAssertEqual(found.first?.name, name)
            XCTAssertEqual(found.first?.sentence, sentence, name)
            XCTAssertEqual(found.first?.fixable, fixable, name)
        }
    }

    /// Parses lines the TOOLCHAIN actually printed.
    ///
    /// The round-trip test above builds its own JSON, so it proves the app can
    /// read the app — it would not catch `section` emitted as a string, a
    /// renamed key, or a changed separator. These examples are captured from
    /// `site_health.announce` and re-checked against it by
    /// `scripts/test_site_health.py`, so the two halves cannot drift apart
    /// without one of the two suites failing.
    func testRealToolchainOutputIsUnderstood() throws {
        let marker: [String: Any] = try XCTUnwrap(siteHealth["marker"] as? [String: Any])
        let examples: [String] = try XCTUnwrap(marker["examples"] as? [String])
        XCTAssertFalse(examples.isEmpty, "the contract carries no example output")

        for example in examples {
            let found: [SiteHealthFinding] = SiteHealthFinding.findings(in: example)
            XCTAssertEqual(found.count, 1, example)
            let finding: SiteHealthFinding = try XCTUnwrap(found.first)
            XCTAssertFalse(finding.name.isEmpty)
            XCTAssertFalse(finding.sentence.isEmpty)
            XCTAssertFalse(finding.detail.isEmpty, "the dialog shows the detail too")
            XCTAssertEqual(finding.course, "ICS3U")
            XCTAssertEqual(finding.section, 1,
                           "section must arrive as a number, not fall back to 0")
        }
    }

    /// The repair lists in the contract must match what the app will actually
    /// offer.
    ///
    /// Nothing read `siteHealth.repair` when it was added, so the lists could
    /// have drifted from `canRepair` silently — a contract section that is
    /// documentation rather than a gate. The `neverOffered` half is the one
    /// that matters: those are the checks a fix would SATISFY without fixing.
    func testTheRepairListsMatchWhatTheAppWillOffer() throws {
        let repair: [String: Any] = try XCTUnwrap(siteHealth["repair"] as? [String: Any])

        let offered: [String] = try XCTUnwrap(
            (repair["offered"] as? [String: Any])?["checks"] as? [String]
        )
        let neverOffered: [String] = try XCTUnwrap(
            (repair["neverOffered"] as? [String: Any])?["checks"] as? [String]
        )

        for name in offered {
            XCTAssertTrue(
                SiteHealthRepair.canRepair(sample(named: name, fixable: true)),
                "\(name) is listed as repairable and the app will not offer it"
            )
        }
        for name in neverOffered {
            XCTAssertFalse(
                SiteHealthRepair.canRepair(sample(named: name, fixable: true)),
                "\(name) must never be offered a fix, even when the toolchain "
                + "marks it fixable — a fix that satisfies the check without "
                + "restoring the feature is worse than none"
            )
        }

        // And between them they must account for every check, or a new one
        // silently belongs to neither list.
        let checks: [[String: Any]] = try XCTUnwrap(siteHealth["checks"] as? [[String: Any]])
        var everyName: [String] = []
        for check in checks {
            everyName.append(try XCTUnwrap(check["name"] as? String))
        }
        XCTAssertEqual(
            Set(offered).union(Set(neverOffered)), Set(everyName),
            "every check must be in exactly one of the repair lists"
        )
    }

    /// The sentence a teacher reads when a FOLDER is sitting where a section's
    /// front page belongs, deserialised rather than retyped.
    ///
    /// Both apps have to say one thing about one problem. Windows answered
    /// `Failed` here until 2026-09-07, with the generic "check the folder isn't
    /// locked or read-only", which sent a teacher to look at permissions on a
    /// folder that is not locked — so this is the sentence it adopted, and both
    /// apps say it now.
    func testTheRefusalSentenceIsTheOneInTheContract() throws {
        let repair: [String: Any] = try XCTUnwrap(siteHealth["repair"] as? [String: Any])
        let refused: [String: Any] = try XCTUnwrap(
            repair["refusedWhenSomethingIsInTheWay"] as? [String: Any]
        )
        let cases: [[String: Any]] = try XCTUnwrap(refused["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty, "the contract carries no refusal case")

        for refusal in cases {
            XCTAssertEqual(refusal["check"] as? String, "sectionIndexMissing",
                           "an unknown refusal case has appeared with nothing behind it")
            XCTAssertEqual(refusal["expect"] as? String, "refused")
            let sentence: String = try XCTUnwrap(refusal["sentence"] as? String)
                .replacingOccurrences(of: "{course}", with: "ICS3U")
                .replacingOccurrences(of: "{section}", with: "2")
            XCTAssertEqual(
                SiteHealthRepair.folderWhereTheFrontPageBelongs(course: "ICS3U", section: 2),
                sentence,
                "the app and the contract word the same refusal differently"
            )
        }
    }

    /// Rule 1 again, for the refusal — which `testNoCheckNamesTheMachinery`
    /// below does not reach, because it walks `checks` and this sentence lives
    /// under `repair`.
    func testTheRefusalSentenceNamesNoMachinery() throws {
        let said: String = SiteHealthRepair
            .folderWhereTheFrontPageBelongs(course: "ICS3U", section: 1)
            .lowercased()
        for word in ["toolchain", "script", "docker", "container", "wsl", "python",
                     "stdout", "quartz", "repository", "config"] {
            XCTAssertFalse(said.contains(word), "the refusal says \"\(word)\" to a teacher")
        }
    }

    private func sample(named name: String, fixable: Bool) -> SiteHealthFinding {
        return SiteHealthFinding(
            name: name, sentence: "s", detail: "d",
            fixable: fixable, course: "ICS3U", section: 1
        )
    }

    /// Rule 1: the interface never names the machinery. These sentences are
    /// shown to a teacher verbatim — in a dialog, and in the assistant's
    /// answer — so a stray "container" or "script" would reach them directly.
    ///
    /// EVERY string of a check is swept, not only `sentence` and `detail`:
    /// since #246 a check can carry pieces the toolchain assembles into them
    /// (`sentenceForSeveral`, `pageWithLine`, `frontPage`…), and a word in
    /// one of those reaches a teacher just the same. `name` is an identifier,
    /// and `why` and `fill` are written for whoever maintains the check.
    func testNoCheckNamesTheMachinery() throws {
        let checks: [[String: Any]] = try XCTUnwrap(siteHealth["checks"] as? [[String: Any]])
        let forbidden: [String] = [
            "toolchain", "script", "docker", "container", "wsl", "python",
            "json", "stdout", "quartz", "repository", "config",
            "yaml", "frontmatter", "symlink", "vault",
        ]
        let notShown: Set<String> = ["name", "why", "fill"]
        for check in checks {
            let name: String = (check["name"] as? String) ?? "unnamed"
            for (key, value) in check {
                if notShown.contains(key) {
                    continue
                }
                guard let shown = value as? String else {
                    continue
                }
                for word in forbidden {
                    XCTAssertFalse(
                        shown.lowercased().contains(word),
                        "\(name).\(key) says \"\(word)\" to a teacher"
                    )
                }
            }
        }
    }

    /// The rule that must not be quietly softened later: a scheduled deploy
    /// publishes anyway. A slightly inaccurate map is a paper cut; a site
    /// update a teacher was counting on that silently did not happen is not.
    func testTheScheduledDeployRuleIsStillWrittenDown() throws {
        let rule: String = try XCTUnwrap(siteHealth["scheduledDeployPublishesAnyway"] as? String)
        XCTAssertTrue(rule.lowercased().contains("never refuses"), rule)
    }

    /// `siteHealth.marker.consoleCases` (#153), each played through ONE fresh
    /// runner chunk by chunk as `howToRunACase` says: what the console shows,
    /// after every chunk where the case asks, and which findings were read.
    func testTheConsoleCasesHold() throws {
        let marker: [String: Any] = try XCTUnwrap(siteHealth["marker"] as? [String: Any])
        let consoleCases: [String: Any] = try XCTUnwrap(marker["consoleCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(consoleCases["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4, "the contract lost console cases")

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let chunks: [String] = try XCTUnwrap(testCase["chunks"] as? [String], name)
            let expectShown: [String] = try XCTUnwrap(testCase["expectShown"] as? [String], name)
            let expectFindings: [String] = try XCTUnwrap(testCase["expectFindings"] as? [String], name)
            let afterEachChunk: [[String]]? = testCase["expectShownAfterEachChunk"] as? [[String]]
            if let afterEachChunk {
                XCTAssertEqual(afterEachChunk.count, chunks.count, "\(name): one entry per chunk")
            }

            let runner: ScriptRunner = ScriptRunner()
            var chunkIndex: Int = 0
            for chunk in chunks {
                runner.receiveOutput(chunk)
                if let afterEachChunk, chunkIndex < afterEachChunk.count {
                    XCTAssertEqual(
                        runner.transcript.displayText,
                        afterEachChunk[chunkIndex].joined(separator: "\n"),
                        "\(name): after chunk \(chunkIndex + 1)"
                    )
                }
                chunkIndex += 1
            }
            XCTAssertEqual(runner.transcript.displayText, expectShown.joined(separator: "\n"), name)

            var foundNames: [String] = []
            for finding in runner.healthFindings {
                foundNames.append(finding.name)
            }
            XCTAssertEqual(foundNames, expectFindings, name)
        }
    }
}

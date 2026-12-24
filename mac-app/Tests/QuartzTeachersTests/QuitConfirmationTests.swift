import XCTest
@testable import QuartzTeachers

/// ⌘Q landing on work in flight.
///
/// The DECISION is tested, never the dialog: a modal cannot be put up in a
/// suite, and the part that can be got wrong is which facts count as work
/// under way and when the question must never be asked at all.
@MainActor
final class QuitConfirmationTests: XCTestCase {

    // MARK: - The contract's own cases

    /// `contracts/shared-rules.json` → `quittingWhileWorkIsUnderWay.cases`,
    /// run rather than retyped.
    func testTheRuleIsTheOneTheContractWritesDown() async throws {
        // The shows a case starts write trail lines: into a scratch trail.
        let trailFolder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("quit-trail-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        defer {
            ActivityTrail.store = previousTrail
            try? FileManager.default.removeItem(at: trailFolder)
        }
        let section: [String: Any] = try QuitConfirmationTests.section("quittingWhileWorkIsUnderWay")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 3, "The case list has shrunk — a rule with no cases is a paragraph")

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
            let expectAsk: Bool = try XCTUnwrap(testCase["expectAsk"] as? Bool)

            let publishCount: Int = try XCTUnwrap(given["publishesUnderWay"] as? Int)
            let previewCount: Int = try XCTUnwrap(given["previewsOpen"] as? Int)
            // Unwrapped rather than defaulted, so a case written without it
            // fails here instead of quietly meaning "none being built".
            let buildCount: Int = try XCTUnwrap(
                given["previewsBeingBuilt"] as? Int, "\(name): no previewsBeingBuilt"
            )
            let copyCount: Int = try XCTUnwrap(
                given["copiesBeingSaved"] as? Int, "\(name): no copiesBeingSaved"
            )
            // #850: 0 when a case leaves it out (the contract says so).
            let shownCount: Int = (given["deployedFoldersShown"] as? Int) ?? 0
            // #855: 0 when a case leaves it out (the contract says so).
            let setUpCount: Int = (given["assistantsBeingSetUp"] as? Int) ?? 0
            let reasonName: String = try XCTUnwrap(given["quitReason"] as? String)
            let reason: QuitConfirmation.Reason = reasonName == "theMacIsLoggingOutOrShuttingDown"
                ? .theMacIsLoggingOutOrShuttingDown
                : .theTeacherAskedToQuit

            CourseActivity.reset()
            PreviewLeases.reset()
            DeployedFolderShows.shared.resetForTests()
            SetUpsUnderWay.reset()
            defer {
                CourseActivity.reset()
                PreviewLeases.reset()
                DeployedFolderShows.shared.resetForTests()
                SetUpsUnderWay.reset()
            }
            for index in 0..<setUpCount {
                SetUpsUnderWay.begin("Assistant \(index + 1)")
            }
            // REAL shows, so a quit rule that counted them would fail here
            // (the Fable sweep: a pretended count was read by nothing).
            var shownFolders: [URL] = []
            for index in 0..<shownCount {
                let folder: URL = FileManager.default.temporaryDirectory
                    .appendingPathComponent("quit-shown-\(UUID().uuidString)")
                    .appendingPathComponent("section\(index + 1)")
                try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
                try Data("home".utf8).write(to: folder.appendingPathComponent("index.html"))
                shownFolders.append(folder)
                let opened: Bool = await DeployedFolderShows.shared.open(
                    sectionFolder: folder, courseCode: "MPM2D", sectionNumber: index + 1,
                    workingFolderPath: folder.deletingLastPathComponent().path, from: .result,
                    defaults: TestDefaults.make(), openInBrowser: { _ in true }
                )
                XCTAssertTrue(opened, "\(name): the show for the case did not start")
            }
            defer {
                for folder in shownFolders {
                    try? FileManager.default.removeItem(at: folder.deletingLastPathComponent())
                }
            }
            XCTAssertEqual(DeployedFolderShows.shared.shows.count, shownCount, name)
            for index in 0..<publishCount {
                CourseActivity.beginPublish(
                    folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: index + 1
                )
            }
            for index in 0..<previewCount {
                _ = try PreviewLeases.lease(
                    folderPath: "/pretend", courseCode: "ICS3U", sectionNumber: index + 1
                )
            }
            for index in 0..<buildCount {
                CourseActivity.beginPreviewBuild(
                    folderPath: "/pretend", courseCode: "ENG2D", sectionNumber: index + 1
                )
            }
            for _ in 0..<copyCount {
                CourseActivity.beginCopy(folderPath: "/pretend", courseCode: "SCH3U")
            }

            // The no-argument form, on purpose: it is the one the delegate
            // calls and the one that chooses its own sources, so the case
            // below with previews open and nothing publishing can actually
            // fail. Handing it `activePublishes` here would make that case
            // pass for any implementation.
            let underWay: String? = QuitConfirmation.workUnderWay()
            XCTAssertEqual(
                QuitConfirmation.shouldAsk(reason: reason, workUnderWay: underWay),
                expectAsk,
                "\(name): the rule and the contract disagree"
            )
            // #855, then #987: the question's Cancel, where the case names
            // it. Every question has the same one since #987.
            if let cancelTitle = testCase["expectCancelButton"] as? String {
                var cancelling: [QuitConfirmation.Button] = []
                for button in QuitConfirmation.buttonsInOrder where button.choice == .keepWorking {
                    cancelling.append(button)
                }
                XCTAssertEqual(cancelling.count, 1, name)
                XCTAssertEqual(cancelling.first?.title, cancelTitle, name)
            }
        }
    }

    /// `quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words` (#863):
    /// every fragment the question and the message are made of is this
    /// app's own template, key by key, so a fragment changed on one side
    /// only fails here.
    func testEveryShareFragmentIsTheContractsKeyByKey() throws {
        let section: [String: Any] = try QuitConfirmationTests.section("quittingWhileWorkIsUnderWay")
        let block: [String: Any] = try XCTUnwrap(section["whileUnitPlansAreShared"] as? [String: Any])
        let words: [String: Any] = try XCTUnwrap(block["words"] as? [String: Any])
        let mine: [String: String] = [
            "deployingOne": QuitConfirmation.deployingOne,
            "deployingSeveral": QuitConfirmation.deployingSeveral,
            "sharingOne": QuitConfirmation.sharingOne,
            "sharingSeveral": QuitConfirmation.sharingSeveral,
            "changingPasswordOne": QuitConfirmation.changingPasswordOne,
            "changingPasswordSeveral": QuitConfirmation.changingPasswordSeveral,
            "stoppingOne": QuitConfirmation.stoppingOne,
            "stoppingSeveral": QuitConfirmation.stoppingSeveral,
            "messageOne": QuitConfirmation.messageOne,
            "deployClause": QuitConfirmation.deployClause,
            "passwordClause": QuitConfirmation.passwordClause,
            "stopClause": QuitConfirmation.stopClause,
            "deployMessage": QuitConfirmation.explanation(publishing: true),
            "question": QuitConfirmation.question(about: "{underWay}"),
            "shareMessage": QuitConfirmation.shareMessage,
            "shareMessagePastTakingBack": QuitConfirmation.shareMessagePastTakingBack,
            "severalThingsTitle": QuitConfirmation.severalThingsTitle,
            "severalThingsMessage": QuitConfirmation.severalThingsMessage,
            "listSeparator": QuitConfirmation.listSeparator,
            "lastSeparator": QuitConfirmation.lastSeparator,
        ]
        for (key, value) in mine {
            XCTAssertEqual(words[key] as? String, value, key)
        }
        XCTAssertEqual(
            words["trailLine"] as? String,
            QuitConfirmation.trailLine(workUnderWay: "{underWay}", choice: .keepWorking)
                .replacingOccurrences(of: "chose to keep working", with: "{answer}")
        )
        let rows: [String: [String: String]] = try XCTUnwrap(words["rows"] as? [String: [String: String]])
        XCTAssertEqual(rows.count, QuitConfirmation.Kind.allCases.count)
        for kind in QuitConfirmation.Kind.allCases {
            let row: [String: String] = try XCTUnwrap(rows["\(kind)"], "\(kind)")
            var mineForTheRow: [String: String] = [
                "one": kind.rowLabels.one, "several": kind.rowLabels.several, "ifYouQuit": kind.rowValue,
            ]
            if kind == .shares {
                mineForTheRow["ifYouQuitPastTakingBack"] = QuitConfirmation.shareRowPastTakingBack
            }
            XCTAssertEqual(row, mineForTheRow, "\(kind)")
        }
        XCTAssertEqual(QuitConfirmation.joined(["A", "B", "C"]), "A, B and C")
        XCTAssertEqual(QuitConfirmation.joined(["A", "B"]), "A and B")
        XCTAssertNil(words["shareClause"], "a share has sentences of its own (ruling 209.12)")
        XCTAssertNil(words["messageSeveral"], "several kinds are always a list (ruling 211.2)")
        for key in ["passwordClause", "stopClause"] {
            let clause: String = try XCTUnwrap(words[key] as? String, key)
            XCTAssertFalse(clause.contains("class website"), "\(key): a plans run does not touch the class website")
            XCTAssertFalse(clause.contains("anyone"), "\(key): says nothing about who can open the plans")
        }
    }

    /// `whileUnitPlansAreShared.cases` (#863): sharing, changing the plans'
    /// password and stopping sharing are each asked about in their own
    /// words, alone and beside deploys, and none is counted as a section
    /// being deployed. Run through the no-argument forms the delegate calls,
    /// with each run held the way `PlanShareRunner` holds it: the lease and
    /// the record of what it was started to do.
    func testSharingUnitPlansIsAskedAboutInTheContractsWords() throws {
        let section: [String: Any] = try QuitConfirmationTests.section("quittingWhileWorkIsUnderWay")
        let block: [String: Any] = try XCTUnwrap(section["whileUnitPlansAreShared"] as? [String: Any])
        XCTAssertNil(block["notSettledHere"], "Settled by Russell on 2026-11-13 (#863)")
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 21)

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
            let shares: [String] = try XCTUnwrap(given["sharesUnderWay"] as? [String], name)
            let passwordChanges: [String] = try XCTUnwrap(given["passwordChangesUnderWay"] as? [String], name)
            let stops: [String] = try XCTUnwrap(given["stopsUnderWay"] as? [String], name)
            let publishCount: Int = try XCTUnwrap(given["sectionPublishesUnderWay"] as? Int, name)
            let buildCount: Int = try XCTUnwrap(given["previewsBeingBuilt"] as? Int, name)
            let copyCount: Int = try XCTUnwrap(given["copiesBeingSaved"] as? Int, name)
            let reasonName: String = try XCTUnwrap(given["quitReason"] as? String, name)
            let reason: QuitConfirmation.Reason = reasonName == "theMacIsLoggingOutOrShuttingDown"
                ? .theMacIsLoggingOutOrShuttingDown
                : .theTeacherAskedToQuit
            let expectAsk: Bool = try XCTUnwrap(testCase["expectAsk"] as? Bool, name)

            CourseActivity.reset()
            PreviewLeases.reset()
            defer {
                CourseActivity.reset()
                PreviewLeases.reset()
            }
            let laterTries: [String] = given["laterTriesUnderWay"] as? [String] ?? []
            let runs: [(courses: [String], work: CourseActivity.PlanWork, isALaterTry: Bool)] = [
                (shares, .sharing, false), (passwordChanges, .changingPassword, false), (stops, .stopping, false),
                (laterTries, .sharing, true),
            ]
            for run in runs {
                for code in run.courses {
                    CourseActivity.beginPublish(
                        folderPath: "/pretend", courseCode: code, sectionNumber: PlanSharing.leaseSection
                    )
                    CourseActivity.beginPlanWork(folderPath: "/pretend", courseCode: code, work: run.work, isALaterTry: run.isALaterTry)
                }
            }
            for index in 0..<publishCount {
                CourseActivity.beginPublish(
                    folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: index + 1
                )
            }
            for index in 0..<buildCount {
                CourseActivity.beginPreviewBuild(
                    folderPath: "/pretend", courseCode: "ENG2D", sectionNumber: index + 1
                )
            }
            for _ in 0..<copyCount {
                CourseActivity.beginCopy(folderPath: "/pretend", courseCode: "SCH3U")
            }

            let settingUp: [String] = given["assistantsBeingSetUp"] as? [String] ?? []
            for tool in settingUp {
                SetUpsUnderWay.begin(tool)
            }
            defer {
                for tool in settingUp {
                    SetUpsUnderWay.end(tool)
                }
            }

            let underWay: String? = QuitConfirmation.workUnderWay()
            XCTAssertEqual(
                QuitConfirmation.shouldAsk(reason: reason, workUnderWay: underWay),
                expectAsk,
                "\(name): the rule and the contract disagree"
            )
            if !expectAsk {
                continue
            }
            let asked: String = try XCTUnwrap(underWay, name)
            var kinds: QuitConfirmation.Kinds = QuitConfirmation.Kinds.now()
            XCTAssertEqual(kinds.phrase(), asked, name)
            if given["sharesPastTakingBack"] == nil {
                // What the alert itself is built from.
                XCTAssertEqual(QuitConfirmation.title(about: asked), testCase["expectQuestion"] as? String, name)
                XCTAssertEqual(QuitConfirmation.explanation(), testCase["expectMessage"] as? String, name)
                XCTAssertEqual(QuitConfirmation.rows(), kinds.rows(), name)
            } else {
                kinds.aShareIsPastTakingBack = true
                XCTAssertEqual(kinds.title(about: asked), testCase["expectQuestion"] as? String, name)
            }
            XCTAssertEqual(kinds.message(), testCase["expectMessage"] as? String, name)
            var rows: [[String]] = []
            for row in kinds.rows() ?? [] {
                rows.append([row.label, row.value])
            }
            XCTAssertEqual(rows, testCase["expectRows"] as? [[String]] ?? [], name)
            XCTAssertEqual(
                QuitConfirmation.trailLine(workUnderWay: asked, choice: .keepWorking),
                testCase["expectTrailKept"] as? String,
                name
            )
            XCTAssertEqual(
                QuitConfirmation.trailLine(workUnderWay: asked, choice: .quitAnyway),
                testCase["expectTrailQuit"] as? String,
                name
            )
            if publishCount == 0 && settingUp.isEmpty {
                XCTAssertFalse(asked.contains("deploy"), "\(name): a plans run is never called a deploy")
            }
        }
    }

    /// The share bar's choices map to the work the question names: Change
    /// Password and Stop Sharing are their own, every other choice shares.
    func testEachShareChoiceIsTheWorkItStarts() {
        for choice in PlanSharing.Choice.allCases {
            let work: CourseActivity.PlanWork = CourseActivity.PlanWork.of(choice)
            switch choice {
            case .changePassword:
                XCTAssertEqual(work, .changingPassword)
            case .stop:
                XCTAssertEqual(work, .stopping)
            case .shareOpen, .shareProtected, .shareAgain, .removePassword, .addPassword:
                XCTAssertEqual(work, .sharing, choice.rawValue)
            }
        }
    }

    // MARK: - What the teacher is shown

    /// The question names what is happening in the teacher's own terms, and
    /// never in the machinery's (rule 1).
    func testTheQuestionSaysWhatIsHappening() throws {
        let one: String = try XCTUnwrap(QuitConfirmation.workUnderWay(publishes: [
            CourseActivity.PublishRecord(folderPath: "/p", courseCode: "ADA1O", sectionNumber: 2)
        ], previews: []))
        XCTAssertEqual(one, "deploying Section 2 of ADA1O")

        let several: String = try XCTUnwrap(QuitConfirmation.workUnderWay(publishes: [
            CourseActivity.PublishRecord(folderPath: "/p", courseCode: "ADA1O", sectionNumber: 1),
            CourseActivity.PublishRecord(folderPath: "/p", courseCode: "ICS3U", sectionNumber: 1)
        ], previews: []))
        XCTAssertEqual(several, "deploying 2 sections")

        XCTAssertNil(QuitConfirmation.workUnderWay(publishes: [], previews: []))

        // A preview being built (issue #232), one and several.
        let building: String = try XCTUnwrap(QuitConfirmation.workUnderWay(
            publishes: [],
            previews: [],
            previewBuilds: [
                CourseActivity.PreviewBuildRecord(folderPath: "/p", courseCode: "ICS3U", sectionNumber: 2)
            ]
        ))
        XCTAssertEqual(building, "building the preview of Section 2 of ICS3U")
        let buildingSeveral: String = try XCTUnwrap(QuitConfirmation.workUnderWay(
            publishes: [],
            previews: [],
            previewBuilds: [
                CourseActivity.PreviewBuildRecord(folderPath: "/p", courseCode: "ICS3U", sectionNumber: 1),
                CourseActivity.PreviewBuildRecord(folderPath: "/p", courseCode: "ICS3U", sectionNumber: 2)
            ]
        ))
        XCTAssertEqual(buildingSeveral, "building 2 previews")

        // Both are named, the publish first (ruling 207).
        let both: String = try XCTUnwrap(QuitConfirmation.workUnderWay(
            publishes: [
                CourseActivity.PublishRecord(folderPath: "/p", courseCode: "ADA1O", sectionNumber: 2)
            ],
            previews: [],
            previewBuilds: [
                CourseActivity.PreviewBuildRecord(folderPath: "/p", courseCode: "ICS3U", sectionNumber: 1)
            ]
        ))
        XCTAssertEqual(both, "deploying Section 2 of ADA1O and building the preview of Section 1 of ICS3U")

        // A preview build never touches the class website, so it cannot
        // borrow the publish's sentence, which says the website is part way
        // updated.
        XCTAssertNotEqual(
            QuitConfirmation.explanation(publishing: true),
            QuitConfirmation.explanation(publishing: false)
        )

        let shown: String = QuitConfirmation.question(about: one)
            + " " + QuitConfirmation.question(about: building)
            + " " + QuitConfirmation.explanation(publishing: true)
            + " " + QuitConfirmation.explanation(publishing: false)
            + " " + QuitConfirmation.keepWorkingButton
            + " " + QuitConfirmation.quitAnywayButton
        for word in ["container", "docker", "colima", "script", "toolchain", "process"] {
            XCTAssertFalse(
                shown.lowercased().contains(word),
                "\"\(word)\" is machinery and a teacher reads this: \(shown)"
            )
        }
    }

    /// The no-argument explanation reads the same record the question does,
    /// so a question about a preview build never arrives with the publish's
    /// sentence under it.
    func testTheExplanationBelongsToTheQuestionItSitsUnder() {
        CourseActivity.reset()
        defer { CourseActivity.reset() }

        CourseActivity.beginPreviewBuild(folderPath: "/pretend", courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(QuitConfirmation.explanation(), QuitConfirmation.explanation(publishing: false))

        CourseActivity.beginPublish(folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: 1)
        XCTAssertEqual(QuitConfirmation.explanation(), QuitConfirmation.severalThingsMessage)

        CourseActivity.reset()
        CourseActivity.beginPublish(folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: 1)
        XCTAssertEqual(QuitConfirmation.explanation(), QuitConfirmation.explanation(publishing: true))
    }

    /// Two things: the alert holds a row for each, all of it in view, and one
    /// thing alone keeps the plain alert (ruling 207).
    func testTheAlertHoldsARowForEachThing() throws {
        CourseActivity.reset()
        defer { CourseActivity.reset() }
        CourseActivity.beginPublish(folderPath: "/pretend", courseCode: "ADA1O", sectionNumber: 1)
        let one: NSAlert = AppDelegate.quitAlert(about: try XCTUnwrap(QuitConfirmation.workUnderWay()))
        XCTAssertEqual(one.messageText, "Plantoir is still deploying Section 1 of ADA1O.")
        XCTAssertNil(one.accessoryView)

        CourseActivity.beginPreviewBuild(folderPath: "/pretend", courseCode: "ICS3U", sectionNumber: 1)
        let two: NSAlert = AppDelegate.quitAlert(about: try XCTUnwrap(QuitConfirmation.workUnderWay()))
        XCTAssertEqual(two.messageText, "Plantoir is still working.")
        XCTAssertEqual(two.informativeText, "If you quit now:")
        let rows: NSView = try XCTUnwrap(two.accessoryView)
        XCTAssertEqual(rows.frame.width, 420, accuracy: 1)
        XCTAssertGreaterThan(rows.frame.height, 50, "two rows and their margins")
        XCTAssertEqual(rows.frame.size, rows.fittingSize)
    }

    /// Both answers reach the trail, and the line says which was chosen.
    func testBothAnswersAreWrittenDown() {
        let kept: String = QuitConfirmation.trailLine(
            workUnderWay: "deploying Section 1 of ADA1O", choice: .keepWorking
        )
        let went: String = QuitConfirmation.trailLine(
            workUnderWay: "deploying Section 1 of ADA1O", choice: .quitAnyway
        )
        XCTAssertNotEqual(kept, went)
        XCTAssertTrue(kept.contains("keep working"))
        XCTAssertTrue(went.contains("quit anyway"))
    }

    /// Which button leads, which answers Escape and that none is the
    /// default, as the contract says rather than the code saying so alone.
    ///
    /// **The ORDER is what this pins, not a spelling.** `NSAlert` reports a
    /// POSITION — `.alertFirstButtonReturn` for whichever title went in
    /// first — so putting the two titles up as two separate lines meant a
    /// one-line reorder could swap what each answer MEANS and make Cancel
    /// quit, with nothing red anywhere. Title and meaning now travel
    /// together in one ordered list that the alert builds itself from, and
    /// this reads the same list.
    ///
    /// Since #987 (Apple's HIG, Alerts) the safe answer is Cancel, which
    /// answers Escape, leads, and is NOT the default: no button is, so a
    /// Return pressed without reading does nothing.
    func testCancelLeadsAndAnswersEscapeAndNoButtonIsTheDefault() throws {
        let section: [String: Any] = try QuitConfirmationTests.section("quittingWhileWorkIsUnderWay")
        let buttons: [String: Any] = try XCTUnwrap(section["buttons"] as? [String: Any])
        XCTAssertTrue(buttons["default"] is NSNull, "the contract names no default button")
        XCTAssertEqual(buttons["escape"] as? String, "keepWorking")
        XCTAssertEqual(buttons["order"] as? [String], ["keepWorking", "quitAnyway"])
        XCTAssertNotNil(buttons["keepWorking"] as? String)
        XCTAssertNotNil(buttons["quitAnyway"] as? String)

        // NSAlert's first button trails, so the leading-to-trailing order
        // is the list read backwards.
        XCTAssertEqual(QuitConfirmation.buttonsInOrder.count, 2)
        XCTAssertEqual(QuitConfirmation.buttonsInOrder.last?.choice, .keepWorking, "Cancel leads")
        XCTAssertEqual(QuitConfirmation.buttonsInOrder.first?.choice, .quitAnyway, "Quit Anyway trails")
        XCTAssertEqual(QuitConfirmation.buttonsInOrder.last?.title, QuitConfirmation.keepWorkingButton)
        XCTAssertEqual(QuitConfirmation.keepWorkingButton, "Cancel")
        for button in QuitConfirmation.buttonsInOrder {
            XCTAssertNotEqual(button.keyEquivalent, "\r", "\(button.title) is the default")
        }
        XCTAssertEqual(QuitConfirmation.buttonsInOrder.last?.keyEquivalent, "\u{1b}", "Cancel answers Escape")
        XCTAssertEqual(QuitConfirmation.choice(atButtonIndex: 0), .quitAnyway)
        XCTAssertEqual(QuitConfirmation.choice(atButtonIndex: 1), .keepWorking)
        XCTAssertEqual(
            QuitConfirmation.choice(atButtonIndex: 7), .keepWorking,
            "An answer nobody recognises must be the safe one"
        )
    }

    // MARK: - What quitting stops, and what it deliberately does not

    /// Quitting ends a live PREVIEW the way the Stop button does, and leaves
    /// a PUBLISH alone — which is what the teacher was just told would
    /// happen. Without the first half the launcher outlives the app (a child
    /// on a pseudo-terminal is reparented, not killed), the quit script's
    /// host-side check sees it, and the quit frees nothing at all.
    ///
    /// Run against REAL launchers that sit there doing nothing, because the
    /// question is about runs that are actually in flight: a filter asserted
    /// against four runners that had already exited would pass saying
    /// nothing.
    func testQuittingEndsPreviewsAndLeavesPublishesAlone() async throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("quit-runner-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        for name in ["preview.sh", "deploy.sh"] {
            // `exec`, so terminating the launcher terminates the sleep with
            // it. Without it bash exits in 0.06s and its foreground sleep is
            // reparented to launchd, leaving four strays per suite run.
            try Data("exec sleep 20\n".utf8).write(to: folder.appendingPathComponent(name))
        }

        let preview: ScriptRunner = ScriptRunner()
        let build: ScriptRunner = ScriptRunner()
        let publish: ScriptRunner = ScriptRunner()
        let stopping: ScriptRunner = ScriptRunner()
        XCTAssertFalse(preview.isALivePreview, "A runner that has run nothing is not a live preview")

        preview.run(scriptNamed: "preview.sh", arguments: ["ADA1O", "1"], workingDirectory: folder)
        build.run(
            scriptNamed: "preview.sh",
            arguments: ["ADA1O", "1", "--build-only"],
            workingDirectory: folder
        )
        publish.run(scriptNamed: "deploy.sh", arguments: ["ADA1O", "1"], workingDirectory: folder)
        stopping.run(
            scriptNamed: "preview.sh",
            arguments: ["ADA1O", "1", "--stop"],
            workingDirectory: folder
        )
        defer {
            preview.terminate()
            build.terminate()
            publish.terminate()
            stopping.terminate()
        }

        XCTAssertTrue(preview.isRunning, "The stand-in launcher did not start")
        XCTAssertTrue(preview.isALivePreview)
        XCTAssertFalse(
            build.isALivePreview,
            "A publish's own build wears preview.sh's name and must not be ended at quit"
        )
        XCTAssertFalse(publish.isALivePreview)
        XCTAssertFalse(stopping.isALivePreview, "A stop is the thing being asked for")

        var held: Int = 0
        for runner in ScriptRunner.runsInFlight where runner === preview || runner === publish {
            held += 1
        }
        XCTAssertEqual(held, 2, "A run in flight must be reachable from outside the window that started it")

        ScriptRunner.stopEveryLivePreview()
        var waitsLeft: Int = 100
        while preview.isRunning && waitsLeft > 0 {
            try await Task.sleep(for: .milliseconds(50))
            waitsLeft -= 1
        }
        XCTAssertFalse(preview.isRunning, "The preview was not ended")
        XCTAssertTrue(
            publish.isRunning,
            "Plantoir ended the teacher's publish. It may well stop on its own once the app's terminal goes — deploy.sh runs under set -euo pipefail — but the app must not be the thing that kills it."
        )
    }

    // MARK: - The Mac logging out

    /// A modal in the quit handler blocks a log out until macOS gives up and
    /// names the app as the one that would not go. The signal that tells the
    /// two apart is the quit reason on the Apple event being handled.
    func testTheMacLoggingOutIsNeverHeldUp() {
        for code in QuitConfirmation.systemQuitReasonCodes {
            XCTAssertEqual(
                QuitConfirmation.reason(forQuitReasonCode: code),
                .theMacIsLoggingOutOrShuttingDown,
                "A system quit was read as the teacher's own"
            )
            XCTAssertFalse(QuitConfirmation.shouldAsk(
                reason: .theMacIsLoggingOutOrShuttingDown,
                workUnderWay: "deploying Section 1 of ADA1O"
            ))
        }
        XCTAssertEqual(QuitConfirmation.reason(forQuitReasonCode: nil), .theTeacherAskedToQuit)
        XCTAssertEqual(
            QuitConfirmation.reason(forQuitReasonCode: OSType(0x7A7A7A7A)),
            .theTeacherAskedToQuit,
            "A reason code nobody recognises is an ordinary quit, not a log out"
        )
    }

    // MARK: - Why Plantoir closed (#560)

    /// Each system quit code names its own reason; no code is the teacher's;
    /// an install the app decided on is "to install a new version" unless
    /// the system's reason says otherwise.
    func testEachQuitReasonCodeClosesForItsOwnReason() {
        let expectations: [(code: OSType?, installing: Bool, reason: QuitConfirmation.ClosingReason)] = [
            (nil, false, .quitByTheTeacher),
            (nil, true, .toInstallANewVersion),
            (OSType(kAELogOut), false, .theMacIsLoggingOut),
            (OSType(kAEReallyLogOut), false, .theMacIsLoggingOut),
            (OSType(kAEShowRestartDialog), false, .theMacIsRestarting),
            (OSType(kAERestart), false, .theMacIsRestarting),
            (OSType(kAEShowShutdownDialog), false, .theMacIsShuttingDown),
            (OSType(kAEShutDown), true, .theMacIsShuttingDown),
            (OSType(0x61626364), false, .quitByTheTeacher),
        ]
        for expectation in expectations {
            XCTAssertEqual(
                QuitConfirmation.closingReason(
                    quitReasonCode: expectation.code, installingAnUpdate: expectation.installing
                ),
                expectation.reason,
                "code \(String(describing: expectation.code)), installing \(expectation.installing)"
            )
        }
    }

    /// Every system code the question already stands down for has a closing
    /// reason of its own, so a seventh code added to one list and not the
    /// other is caught.
    func testEverySystemQuitCodeIsASystemClosingReason() {
        for code in QuitConfirmation.systemQuitReasonCodes {
            let reason: QuitConfirmation.ClosingReason = QuitConfirmation.closingReason(
                quitReasonCode: code, installingAnUpdate: false
            )
            XCTAssertNotEqual(reason, .quitByTheTeacher, "code \(code)")
        }
    }

    /// The words, as the trail writes them.
    func testTheClosedLineReadsAsASentenceWithThePid() {
        XCTAssertEqual(
            ActivityTrail.closedLine(reason: .quitByTheTeacher, processIdentifier: 4711),
            "Plantoir closed — quit by the teacher · pid 4711"
        )
        XCTAssertEqual(
            ActivityTrail.closedLine(reason: .toInstallANewVersion, processIdentifier: 4711),
            "Plantoir closed — to install a new version · pid 4711"
        )
        XCTAssertEqual(
            ActivityTrail.closedLine(reason: .theMacIsLoggingOut, processIdentifier: 4711),
            "Plantoir closed — because the Mac is logging out · pid 4711"
        )
    }

    // MARK: - Functions

    private static func section(_ name: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[name] as? [String: Any], "No \(name) in shared-rules.json")
    }
}

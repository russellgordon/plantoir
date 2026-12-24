import AppKit
import XCTest
@testable import QuartzTeachers

/// #1084: a run that ended by a crash or a Force Quit is offered a report
/// exactly once at the next launch; one that ended by a quit, an update, a
/// log out, a restart, a shut down or a power cut never is.
@MainActor
final class EndedByItselfTests: XCTestCase {

    // MARK: - Stored properties

    let openedAt: String = "2026-12-16 21:12:03"
    let pid: Int32 = 4711

    // MARK: - Functions

    func moment(_ text: String) -> Date {
        return ActivityTrail.formatter().date(from: text)!
    }

    func openedLine(version: String = "2.0.0", pid: Int32 = 4711, at: String? = nil, fromXcode: Bool = false) -> String {
        let words: String = ActivityTrail.openedLine(
            appDescription: "Plantoir \(version) (12) · pid \(pid) · /Applications/Plantoir.app",
            fromXcode: fromXcode
        )
        return (at ?? openedAt) + " · " + words
    }

    func closedLine(_ reason: QuitConfirmation.ClosingReason, pid: Int32 = 4711, at: String = "2026-12-16 21:30:00") -> String {
        return at + " · " + ActivityTrail.closedLine(reason: reason, processIdentifier: pid)
    }

    func facts(
        macStartedAt: String = "2026-12-01 08:00:00",
        running: [Int32] = [],
        crashReportFor: Int32? = nil
    ) -> EndedByItself.Facts {
        let started: Date = moment(macStartedAt)
        let crashedAt: Date = moment("2026-12-16 21:40:00")
        return EndedByItself.Facts(
            macStartedAt: started,
            isPlantoirRunning: { candidate in
                return running.contains(candidate)
            },
            crashReport: { candidate, _ in
                if candidate == crashReportFor {
                    return ("Plantoir-2026-12-16-214000.ips", crashedAt)
                }
                return nil
            }
        )
    }

    func lastLine(at: String = "2026-12-16 21:39:00") -> String {
        return at + " · ICS3U/1 · started building the preview"
    }

    // MARK: - Which runs are offered

    func testACrashIsOfferedAsQuitUnexpectedly() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(), lastLine()], facts: facts(crashReportFor: pid)
        )
        XCTAssertEqual(ended.count, 1)
        XCTAssertEqual(ended.first?.ending, .crashed(reportFileName: "Plantoir-2026-12-16-214000.ips"))
        XCTAssertEqual(ended.first?.isOffered, true)
        XCTAssertEqual(ended.first?.endedAt, moment("2026-12-16 21:40:00"))
        XCTAssertEqual(ProblemReportPresenter.title(after: ended.first), "Plantoir quit unexpectedly.")
    }

    func testAForceQuitIsOfferedAsForcedToQuit() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(), lastLine()], facts: facts()
        )
        XCTAssertEqual(ended.first?.ending, .forcedToQuit)
        XCTAssertEqual(ended.first?.isOffered, true)
        XCTAssertEqual(ended.first?.endedAt, moment("2026-12-16 21:39:00"))
        XCTAssertEqual(ProblemReportPresenter.title(after: ended.first), "Plantoir was forced to quit.")
    }

    func testAQuitAnUpdateALogOutARestartAndAShutDownAreNeverOffered() {
        let reasons: [QuitConfirmation.ClosingReason] = [
            .quitByTheTeacher, .toInstallANewVersion, .theMacIsLoggingOut, .theMacIsRestarting, .theMacIsShuttingDown,
        ]
        for reason in reasons {
            let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
                trailLines: [openedLine(), lastLine(), closedLine(reason)], facts: facts(crashReportFor: pid)
            )
            XCTAssertEqual(ended, [], "\(reason)")
        }
    }

    func testAPowerCutOrARestartWithNoClosingLineIsWrittenButNotOffered() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(), lastLine()],
            facts: facts(macStartedAt: "2026-12-16 22:05:00")
        )
        XCTAssertEqual(ended.first?.ending, .macStartedSince)
        XCTAssertEqual(ended.first?.isOffered, false)
    }

    func testACrashFollowedByARestartIsStillOfferedAsQuitUnexpectedly() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(), lastLine()],
            facts: facts(macStartedAt: "2026-12-16 22:05:00", crashReportFor: pid)
        )
        XCTAssertEqual(ended.first?.ending, .crashed(reportFileName: "Plantoir-2026-12-16-214000.ips"))
        XCTAssertEqual(ended.first?.isOffered, true)
    }

    func testAUITestRunJudgesNothingAndIsNeverJudgedLater() {
        XCTAssertFalse(EndedRunOffer.judgesAtThisLaunch(isRunningTests: false, isUnderUITest: true, isRunFromXcode: false))
        XCTAssertFalse(EndedRunOffer.judgesAtThisLaunch(isRunningTests: true, isUnderUITest: false, isRunFromXcode: false))
        XCTAssertFalse(EndedRunOffer.judgesAtThisLaunch(isRunningTests: false, isUnderUITest: false, isRunFromXcode: true))
        XCTAssertTrue(EndedRunOffer.judgesAtThisLaunch(isRunningTests: false, isUnderUITest: false, isRunFromXcode: false))
        let words: String = ActivityTrail.openedLine(
            appDescription: "Plantoir 2.0.0 (12) · pid 4711 · /Applications/Plantoir.app", fromXcode: false, byATest: true
        )
        XCTAssertTrue(words.hasSuffix(" · run by a test"))
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedAt + " · " + words, lastLine()], facts: facts(crashReportFor: pid)
        )
        XCTAssertEqual(ended.first?.isOffered, false)
    }

    func testTheTrailBeforeThisLaunchStopsAtThisRunsOwnOpening() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ended-by-itself-" + UUID().uuidString, isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let store: ProblemReportStore = ProblemReportStore(folderURL: folder)
        store.appendActivityLine(openedLine())
        store.appendActivityLine(lastLine())
        store.appendActivityLine(openedLine(pid: 900, at: "2026-12-17 08:00:00"))
        store.appendActivityLine("2026-12-17 08:00:00 · running on macOS")
        let before: [String] = EndedRunOffer.trailLinesBeforeThisLaunch(store: store, processIdentifier: 900)
        XCTAssertEqual(before, [openedLine(), lastLine()])
    }

    func testASecondCopyStillRunningIsNotAnEnding() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(), lastLine()], facts: facts(running: [pid])
        )
        XCTAssertEqual(ended, [])
    }

    func testARunFromXcodeIsNeverOffered() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(fromXcode: true), lastLine()], facts: facts()
        )
        XCTAssertEqual(ended.first?.ending, .fromXcode)
        XCTAssertEqual(ended.first?.isOffered, false)
    }

    func testAVersionThatNeverWroteItsClosingIsNeverJudged() {
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(
            trailLines: [openedLine(version: "1.7.2"), lastLine()], facts: facts()
        )
        XCTAssertEqual(ended, [])
        XCTAssertTrue(EndedByItself.writesItsClosing("Plantoir opened — Plantoir 1.8.0 (5) · pid 1"))
        XCTAssertTrue(EndedByItself.writesItsClosing("Plantoir opened — Plantoir 1.10.1 (5) · pid 1"))
        XCTAssertFalse(EndedByItself.writesItsClosing("Plantoir opened — Plantoir 1.7.9 (5) · pid 1"))
    }

    func testTheSamePidClosedOnceAndThenEndedIsStillAnEnding() {
        let lines: [String] = [
            openedLine(at: "2026-12-15 09:00:00"),
            closedLine(.quitByTheTeacher, at: "2026-12-15 10:00:00"),
            openedLine(),
            lastLine(),
        ]
        let ended: [EndedByItself.EndedRun] = EndedByItself.runsThatEnded(trailLines: lines, facts: facts())
        XCTAssertEqual(ended.count, 1)
        XCTAssertEqual(ended.first?.openedAt, moment(openedAt))
    }

    // MARK: - Exactly once

    func testARunIsJudgedOnceAndOfferedOnce() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ended-by-itself-" + UUID().uuidString, isDirectory: true)
        let saved: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder)
        defer {
            ActivityTrail.store = saved
            try? FileManager.default.removeItem(at: folder)
        }
        let firstLaunch: EndedByItself.EndedRun? = EndedRunOffer.judge(
            linesBefore: [openedLine(), lastLine()], facts: facts(crashReportFor: pid)
        )
        XCTAssertEqual(firstLaunch?.processIdentifier, pid)

        let trail: [String] = EndedRunOffer.trailLinesBeforeThisLaunch(store: ActivityTrail.store)
        var endedLines: [String] = []
        for line in trail {
            if line.contains(") ended by itself: it quit unexpectedly; macOS's crash report Plantoir-2026-12-16-214000.ips") {
                endedLines.append(line)
            }
        }
        XCTAssertEqual(endedLines.count, 1)

        let secondLaunch: EndedByItself.EndedRun? = EndedRunOffer.judge(
            linesBefore: [openedLine(), lastLine()] + trail, facts: facts(crashReportFor: pid)
        )
        XCTAssertNil(secondLaunch)
    }

    func testSeveralEndingsAtOnceOfferTheNewestOnly() {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ended-by-itself-" + UUID().uuidString, isDirectory: true)
        let saved: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder)
        defer {
            ActivityTrail.store = saved
            try? FileManager.default.removeItem(at: folder)
        }
        let offered: EndedByItself.EndedRun? = EndedRunOffer.judge(
            linesBefore: [openedLine(pid: 100, at: "2026-12-14 09:00:00"), openedLine(pid: 200), lastLine()],
            facts: facts()
        )
        XCTAssertEqual(offered?.processIdentifier, 200)
    }

    // MARK: - The crash record in the report

    func testTheCrashRecordLosesTheAccountNameAndHomeFolder() {
        let ips: String = """
            {"app_name":"Plantoir","timestamp":"2026-12-16 21:40:00.00 -0500"}
            {
              "pid" : 4711,
              "procPath" : "\\/Users\\/russellgordon\\/Applications\\/Plantoir.app\\/Contents\\/MacOS\\/Plantoir",
              "userID" : 501
            }
            """
        let cleaned: String = EndedByItself.cleanedCrashReport(ips)
        XCTAssertFalse(cleaned.contains("russellgordon"))
        let identified: String = """
            "crashReporterKey" : "A1B2C3D4-0000-1111-2222-333344445555",
            "storeInfo" : {"deviceIdentifierForVendor":"F00DF00D-1234-5678-9ABC-DEF012345678","thirdParty":true},
            "bootSessionUUID" : "B007B007-1111-2222-3333-444455556666",
            "sleepWakeUUID" : "51EE9000-1111-2222-3333-444455556666",
            """
        let withoutThem: String = EndedByItself.cleanedCrashReport(identified)
        XCTAssertFalse(withoutThem.contains("A1B2C3D4"))
        XCTAssertFalse(withoutThem.contains("F00DF00D"))
        XCTAssertFalse(withoutThem.contains("B007B007"))
        XCTAssertFalse(withoutThem.contains("51EE9000"))
        XCTAssertTrue(withoutThem.contains("\"thirdParty\":true"))
        XCTAssertTrue(cleaned.contains("/Applications/Plantoir.app"))
        XCTAssertTrue(EndedByItself.namesProcess(4711, ips))
        XCTAssertFalse(EndedByItself.namesProcess(471, ips))
    }

    func testTheReportCarriesTheCrashRecordTheTrailNames() throws {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ended-report-" + UUID().uuidString, isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: root)
        }
        let logs: URL = root.appendingPathComponent("Logs", isDirectory: true)
        let crashes: URL = root.appendingPathComponent("DiagnosticReports", isDirectory: true)
        let parent: URL = root.appendingPathComponent("out", isDirectory: true)
        try FileManager.default.createDirectory(at: logs, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: crashes, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: parent, withIntermediateDirectories: true)
        let store: ProblemReportStore = ProblemReportStore(folderURL: logs)
        let run: EndedByItself.EndedRun = EndedByItself.EndedRun(
            processIdentifier: pid, openedAt: moment(openedAt), endedAt: moment("2026-12-16 21:40:00"),
            ending: .crashed(reportFileName: "Plantoir-2026-12-16-214000.ips")
        )
        store.appendActivityLine(ActivityTrail.line(EndedByItself.endedLine(run), at: moment("2026-12-17 08:00:00")))
        try "\"pid\" : 4711,\n\"procPath\" : \"\\/Users\\/russellgordon\\/x\"".write(
            to: crashes.appendingPathComponent("Plantoir-2026-12-16-214000.ips"), atomically: true, encoding: .utf8
        )
        let folder: URL = try XCTUnwrap(ProblemReportBuilder(store: store).assembleFolder(
            includingAssistantPrompts: false, in: parent, crashReportsFolder: crashes
        ))
        let copied: URL = folder.appendingPathComponent("crash reports/Plantoir-2026-12-16-214000.ips.txt")
        let text: String = try String(contentsOf: copied, encoding: .utf8)
        XCTAssertTrue(text.contains("\"pid\" : 4711"))
        XCTAssertFalse(text.contains("russellgordon"))
    }

    // MARK: - The words

    func testTheWordsAreTheContractsLetterForLetter() throws {
        let dialog: [String: Any] = try SharedRulesContractTests.section("problemReportDialog")
        let wording: [String: Any] = try XCTUnwrap(dialog["wording"] as? [String: Any])
        XCTAssertEqual(wording["helpTitle"] as? String, ProblemReportPresenter.helpTitle)
        XCTAssertEqual(wording["quitUnexpectedlyTitle"] as? String, ProblemReportPresenter.quitUnexpectedlyTitle)
        XCTAssertEqual(wording["forcedToQuitTitle"] as? String, ProblemReportPresenter.forcedToQuitTitle)
        XCTAssertEqual(wording["usualParagraphs"] as? String, ProblemReportPresenter.usualParagraphs)
        XCTAssertEqual(wording["saveReportButton"] as? String, ProblemReportPresenter.saveReportButton)
        XCTAssertEqual(wording["cancelButton"] as? String, ProblemReportPresenter.cancelButton)
        XCTAssertEqual(wording["notNowButton"] as? String, ProblemReportPresenter.notNowButton)
        XCTAssertEqual(wording["savedTitle"] as? String, ProblemReportPresenter.savedTitle)
        XCTAssertEqual(wording["doneButton"] as? String, ProblemReportPresenter.doneButton)
        XCTAssertEqual(wording["showInFinderButton"] as? String, ProblemReportPresenter.showInFinderButton)
        let savedText: String = try XCTUnwrap(wording["savedText"] as? String)
        XCTAssertEqual(
            savedText.replacingOccurrences(of: "{fileName}", with: "Plantoir Report.zip"),
            ProblemReportPresenter.savedText(fileName: "Plantoir Report.zip")
        )
        let example: String = try XCTUnwrap(wording["happenedExample"] as? String)
        let ninePM: Date = moment("2026-12-16 21:40:00")
        XCTAssertEqual(
            ProblemReportPresenter.happenedParagraph(
                endedAt: ninePM, timeZone: TimeZone.current, locale: Locale(identifier: "en_US")
            ).replacingOccurrences(of: "\u{202F}", with: " "),
            example
        )
    }

    func testTheOfferAtLaunchOpensWithWhenItHappened() {
        let run: EndedByItself.EndedRun = EndedByItself.EndedRun(
            processIdentifier: pid, openedAt: moment(openedAt), endedAt: moment("2026-12-16 21:40:00"),
            ending: .forcedToQuit
        )
        let text: String = ProblemReportPresenter.informativeText(after: run)
        XCTAssertTrue(text.hasPrefix("This happened on "))
        XCTAssertTrue(text.hasSuffix("Save the report first. Plantoir will then help you send it."))
        XCTAssertEqual(ProblemReportPresenter.informativeText(after: nil), ProblemReportPresenter.usualParagraphs)
    }

    // MARK: - Never over a sheet

    func testTheOfferWaitsForAWindowAndNeverCoversAnotherDialog() {
        XCTAssertFalse(EndedRunOffer.isClearToOffer(windows: [], modalWindow: nil))
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100),
            styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        window.orderFront(nil)
        defer {
            window.orderOut(nil)
        }
        XCTAssertTrue(EndedRunOffer.isClearToOffer(windows: [window], modalWindow: nil))
        XCTAssertFalse(EndedRunOffer.isClearToOffer(windows: [window], modalWindow: window))
    }
}

import XCTest
@testable import QuartzTeachers

/// The tripwire for issue #1094: no new opt-out of Swift 6's data-race check.
///
/// The Mac app builds in Swift 6 mode, so the compiler proves that shared
/// state is not read on one thread while another changes it. Two spellings
/// switch that proof off at the place they stand: `nonisolated(unsafe)` and
/// `@unchecked Sendable`. On 2026-12-17 one of them
/// (`UndoJournalLocation.folderOverride`) crashed the suite twice, because a
/// test wrote it on the main actor while the Undo menu read it off it.
///
/// This reads the SOURCE, the way `RealHomeTripwireTests` does (it borrows
/// that file's reading of a line, so a comment that names an opt-out is not
/// counted and code after a string holding `//` is). The allowances are
/// counted per FILE and per SPELLING: one more in an allowed file is as red
/// as a first one in a new file, and one fewer is red as a stale entry, so
/// the table only ever goes down. A file not in the table allows none.
final class DataRaceOptOutTripwireTests: XCTestCase {

    // MARK: - Stored properties

    /// The two ways to tell the compiler not to check a data race.
    static let optOutSpellings: [String] = [
        "nonisolated(unsafe)",
        "@unchecked Sendable",
    ]

    /// What to do instead, said in every failure.
    static let whatToDoInstead: String =
        "Do not opt out of Swift 6 data-race checking. Instead, first that fits: "
        + "make it a `let`; pass it as a parameter; isolate it to the main actor or an actor; "
        + "or, when it is truly shared and changed across threads, keep it in a `Mutex` "
        + "(import Synchronization) or behind a lock, so every read and write goes through it. "
        + "If one truly cannot be avoided, ask Russell before writing it (#1094)."

    /// Opt-outs the PRODUCT still has, by file (path under `QuartzTeachers/`)
    /// and spelling, with how many: the counts of 2026-12-17, to be lowered
    /// as #1094 removes them. Never raise one.
    static let productAllowances: [String: Int] = [
        "App/UnitTestHostWindows.swift | nonisolated(unsafe)": 1,
        "Models/AppSettings.swift | @unchecked Sendable": 1,
        "Models/Assist/AssistModelStore.swift | @unchecked Sendable": 1,
        "Models/Assist/AssistModelStore.swift | nonisolated(unsafe)": 1,
        "Models/Assist/ClaudeCodeLauncher.swift | nonisolated(unsafe)": 1,
        "Models/BuildOutputLocation.swift | nonisolated(unsafe)": 1,
        "Models/CourseArchiver.swift | nonisolated(unsafe)": 1,
        "Models/CoursePageCopier.swift | nonisolated(unsafe)": 2,
        "Models/CourseRenamer.swift | nonisolated(unsafe)": 1,
        "Models/CourseRestorer.swift | nonisolated(unsafe)": 1,
        "Models/DeployCommand.swift | nonisolated(unsafe)": 1,
        "Models/DeployedFolder/DeployedFolderCommandLine.swift | @unchecked Sendable": 1,
        "Models/DeployedFolder/DeployedFolderServer.swift | @unchecked Sendable": 1,
        "Models/LegacyNetlifyRecord.swift | nonisolated(unsafe)": 1,
        "Models/ObsidianFigureAddOns.swift | nonisolated(unsafe)": 3,
        "Models/PlantoirDefaults.swift | nonisolated(unsafe)": 1,
        "Models/ReferenceLock.swift | nonisolated(unsafe)": 1,
        "Models/ReferenceReplacer.swift | @unchecked Sendable": 1,
        "Models/ReferenceShelfStore.swift | nonisolated(unsafe)": 1,
        "Models/ScheduledDeploy.swift | @unchecked Sendable": 1,
        "Models/ScheduledDeploy.swift | nonisolated(unsafe)": 4,
        "Models/ScheduledPublishNotice.swift | nonisolated(unsafe)": 1,
        "Models/ScheduledPublishWatcher.swift | nonisolated(unsafe)": 1,
        "Models/SectionAdder.swift | nonisolated(unsafe)": 1,
        "Models/SharedMedia/SharedMediaFiles.swift | @unchecked Sendable": 1,
        "Models/SharedMedia/SharedMediaStore.swift | @unchecked Sendable": 3,
        "Models/SharedMedia/SharedMediaSweeping.swift | nonisolated(unsafe)": 4,
        "Models/SiteHealthRepair.swift | nonisolated(unsafe)": 1,
        "Models/SpecialFolderRenamer.swift | @unchecked Sendable": 1,
        "Models/SpecialFolderRenamer.swift | nonisolated(unsafe)": 2,
        "Models/Undo/JournaledStep.swift | nonisolated(unsafe)": 2,
        "Models/Undo/JournaledWrite.swift | nonisolated(unsafe)": 27,
        "Models/Undo/UndoAppSeams.swift | nonisolated(unsafe)": 3,
        "Models/Undo/UndoDeployGreying.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoFolderDeploy.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoFormat.swift | nonisolated(unsafe)": 2,
        "Models/Undo/UndoJournal.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoJournal.swift | nonisolated(unsafe)": 4,
        "Models/Undo/UndoLaunchRecovery.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoLock.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoLock.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoMenuAnswer.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoOpKinds.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoOpKinds.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoRecovery.swift | nonisolated(unsafe)": 3,
        "Models/Undo/UndoScheduledDeployRun.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoUITestSeam.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoWebsiteHost.swift | @unchecked Sendable": 6,
        "Models/Undo/UndoWebsiteRecovery.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoWebsiteRecovery.swift | nonisolated(unsafe)": 2,
        "Models/UndoMenuState.swift | @unchecked Sendable": 1,
        "Models/UndoMenuState.swift | nonisolated(unsafe)": 1,
        "Models/UnitWordRenamer.swift | nonisolated(unsafe)": 1,
        "Models/WorkingFolderReach.swift | nonisolated(unsafe)": 1,
        "Scripting/ActivityTrail.swift | nonisolated(unsafe)": 1,
        "Scripting/OutputBuffer.swift | @unchecked Sendable": 1,
        "Scripting/ProblemReport.swift | nonisolated(unsafe)": 1,
        "Views/Helpers/RevealChevronButton.swift | nonisolated(unsafe)": 1,
    ]

    /// Opt-outs the TESTS still have, by file (path under `Tests/`) and
    /// spelling. Never raise one.
    static let testAllowances: [String: Int] = [
        "QuartzTeachersTests/AboutWindowLinksTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/ActivationHandBack.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/AppKitBookkeepingGuardTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/AssistRestoreSectionStepTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/AssistRestoreSectionStepTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/AssistScenarioTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/AssistantSettingsTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/CourseDetailStructureTests.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/CoverageRefreshInThePageTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/CoverageTabTests.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/CoverageWebViewGuardTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/DeployWhileItsSectionDeploysTests.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/DeployedFolderHeadlessTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/DetailTabsLayoutTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/FolderRenameGreysMenuBarTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/PlanWebViewGuardTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/PlanningTabTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/QuestionKeysTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/ReferenceImportTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/ScheduledPublishNoticeTests.swift | @unchecked Sendable": 2,
        "QuartzTeachersTests/SectionScheduleSourceTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/SharedMediaStoreTests.swift | @unchecked Sendable": 2,
        "QuartzTeachersTests/SheetAnimationSuppressor.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/SheetHost.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/StubEngine.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/TemporaryFolders.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/TemporaryFoldersTests.swift | nonisolated(unsafe)": 1,
        "QuartzTeachersTests/UndoContractReplay.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/UndoContractReplayKinds.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoCopyAPageStepTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoCourseSettingsStepTests.swift | nonisolated(unsafe)": 3,
        "QuartzTeachersTests/UndoDeployGreyedTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoDeployWebHostTests.swift | @unchecked Sendable": 2,
        "QuartzTeachersTests/UndoFirstDeployStandInTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoLaunchRecoveryTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoNewWebsiteAfterRollOverTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoOpKindsTests.swift | @unchecked Sendable": 2,
        "QuartzTeachersTests/UndoRedoGreyedChangedSinceTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoRenameFolderStepTests.swift | @unchecked Sendable": 3,
        "QuartzTeachersTests/UndoRolloverStepTests.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersTests/UndoStoreHoldTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersTests/UndoTrashOpTests.swift | @unchecked Sendable": 1,
        "QuartzTeachersUITests/IsolatedLaunch.swift | nonisolated(unsafe)": 2,
        "QuartzTeachersUITests/UITestFolders.swift | nonisolated(unsafe)": 1,
    ]

    // MARK: - The product adds no opt-out

    func testTheProductAddsNoOptOutOfDataRaceChecking() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let productFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: productFolder)
        // A scan that read nothing passes vacuously; the product has hundreds.
        XCTAssertGreaterThan(productFiles.count, 50, "The scan found no product source at \(productFolder.path), so it checked nothing.")
        try DataRaceOptOutTripwireTests.assertOptOuts(
            in: productFiles,
            under: productFolder,
            skipping: "",
            match: DataRaceOptOutTripwireTests.productAllowances,
            side: "productAllowances"
        )
    }

    // MARK: - The tests add no opt-out

    func testTheTestsAddNoOptOutOfDataRaceChecking() throws {
        let testsFolder: URL = RealHomeTripwireTests.testsFolderURL()
        let testFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: testsFolder)
        XCTAssertGreaterThan(testFiles.count, 50, "The scan found no test source at \(testsFolder.path), so it checked nothing.")
        // This file spells both opt-outs as the text it looks for, so it is
        // the one file the scan cannot read.
        try DataRaceOptOutTripwireTests.assertOptOuts(
            in: testFiles,
            under: testsFolder,
            skipping: "QuartzTeachersTests/DataRaceOptOutTripwireTests.swift",
            match: DataRaceOptOutTripwireTests.testAllowances,
            side: "testAllowances"
        )
    }

    // MARK: - The scan counts code, not comments

    func testAnOptOutIsCountedInCodeAndNotInAComment() {
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "nonisolated(unsafe)", inLine: "    nonisolated(unsafe) static var x: Int = 0"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "nonisolated(unsafe)", inLine: "    /// nonisolated(unsafe) is not used here"), 0)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "@unchecked Sendable", inLine: "final class Box: @unchecked Sendable { // @unchecked Sendable"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "nonisolated(unsafe)", inLine: "nonisolated(unsafe) var a = 0; nonisolated(unsafe) var b = 0"), 2)
    }

    // MARK: - Functions

    /// How many times `spelling` stands in the CODE of one line.
    static func optOutCount(of spelling: String, inLine line: String) -> Int {
        let code: String = RealHomeTripwireTests.codePart(of: line)
        var count: Int = 0
        var searchStart: String.Index = code.startIndex
        while let found = code.range(of: spelling, range: searchStart..<code.endIndex) {
            count += 1
            searchStart = found.upperBound
        }
        return count
    }

    /// Counts every opt-out in `files` and checks the count against
    /// `allowances`, file by file: a new one is red, and so is a stale entry.
    static func assertOptOuts(
        in files: [URL],
        under folder: URL,
        skipping skippedPath: String,
        match allowances: [String: Int],
        side: String
    ) throws {
        var found: [String: Int] = [:]
        var unexpected: [String] = []
        for fileURL in files {
            let relativePath: String = RealHomeTripwireTests.path(of: fileURL, under: folder)
            if relativePath == skippedPath {
                continue
            }
            let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
            var lineNumber: Int = 0
            for line in contents.components(separatedBy: "\n") {
                lineNumber += 1
                for spelling in optOutSpellings {
                    let count: Int = optOutCount(of: spelling, inLine: line)
                    if count == 0 {
                        continue
                    }
                    let key: String = relativePath + " | " + spelling
                    found[key, default: 0] += count
                    if allowances[key] == nil {
                        unexpected.append("\(relativePath):\(lineNumber) opts out with `\(spelling)`")
                    }
                }
            }
        }
        XCTAssertEqual(unexpected, [], whatToDoInstead)
        for (key, allowed) in allowances {
            let actual: Int = found[key] ?? 0
            var advice: String = ""
            if actual < allowed {
                advice = "Lower or remove the entry, so the opt-out cannot come back."
            } else {
                advice = "A new opt-out was added beside the allowed ones. " + whatToDoInstead
            }
            XCTAssertEqual(actual, allowed, "\(side)[\(key)] allows \(allowed) and the source has \(actual). " + advice)
        }
    }
}

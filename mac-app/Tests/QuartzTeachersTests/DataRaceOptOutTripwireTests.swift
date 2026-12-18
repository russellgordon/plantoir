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

    /// The two ways to tell the compiler not to check a data race, by the
    /// name the tables use.
    static let optOutSpellings: [String] = [
        "nonisolated(unsafe)",
        "@unchecked Sendable",
    ]

    /// What each name in `optOutSpellings` matches in code. The compiler
    /// takes spaces inside `nonisolated( unsafe )`, and `@unchecked` means
    /// nothing in Swift but an unchecked conformance, so it is counted alone:
    /// `@unchecked  Sendable`, `@unchecked Swift.Sendable` and `@unchecked`
    /// with `Sendable` on the next line are all one opt-out.
    static let optOutPatterns: [String: String] = [
        "nonisolated(unsafe)": #"nonisolated\s*\(\s*unsafe\s*\)"#,
        "@unchecked Sendable": #"@unchecked\b"#,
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
        "Models/Undo/UndoLock.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoOpKinds.swift | @unchecked Sendable": 1,
        "Models/Undo/UndoScheduledDeployRun.swift | nonisolated(unsafe)": 1,
        "Models/Undo/UndoWebsiteHost.swift | @unchecked Sendable": 2,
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
        "QuartzTeachersTests/UndoRenameFolderStepTests.swift | @unchecked Sendable": 2,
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
        // Other spellings the compiler takes are the same opt-out.
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "nonisolated(unsafe)", inLine: "    nonisolated( unsafe ) static var x: Int = 0"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "@unchecked Sendable", inLine: "final class Box: @unchecked  Sendable {}"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "@unchecked Sendable", inLine: "extension Box: @unchecked Swift.Sendable {}"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "@unchecked Sendable", inLine: "final class Box: @unchecked"), 1)
        XCTAssertEqual(DataRaceOptOutTripwireTests.optOutCount(of: "@unchecked Sendable", inLine: "let isUncheckedSendable: Bool = true"), 0)
    }

    // MARK: - Functions

    /// How many times `spelling` stands in the CODE of one line.
    static func optOutCount(of spelling: String, inLine line: String) -> Int {
        let code: String = RealHomeTripwireTests.codePart(of: line)
        let pattern: String = optOutPatterns[spelling] ?? NSRegularExpression.escapedPattern(for: spelling)
        guard let expression = try? NSRegularExpression(pattern: pattern) else {
            XCTFail("The tripwire's pattern for \(spelling) does not compile: \(pattern)")
            return 0
        }
        let wholeLine: NSRange = NSRange(code.startIndex..<code.endIndex, in: code)
        return expression.numberOfMatches(in: code, range: wholeLine)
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

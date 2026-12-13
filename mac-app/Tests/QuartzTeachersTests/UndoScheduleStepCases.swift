import XCTest
@testable import QuartzTeachers

/// u7-9 of #899: `shared-rules.json` -> `undo.stepCases`, the cases whose
/// `step` is a deploy set for later (`scheduleDeploy`), set again
/// (`scheduleDeployReplacing`) or cancelled (`cancelScheduledDeploy`), run
/// through the REAL `ScheduledDeploy.scheduleDeploy` and
/// `cancelScheduledDeploy` with launchd a fake, in folders of each case's
/// own. The page cases stay `UndoContractReplay.runStepCases`'s.
///
/// Keys: `launchd` (`refusesAtMake`: launchd refuses the job as the step is
/// made), `undoAt` (`afterTheMoment`: the Undo comes a day after the job's
/// moment), `undo` (the outcome word), `leftApart` (true: the job's target
/// is named as left apart) and `jobAfterUndo` (`notSet`: neither plist nor
/// script; `set`: the job as it was before the cancel; `earlier`: the job
/// the replace took down).
@MainActor
enum UndoScheduleStepCases {

    // MARK: - Functions

    /// Every schedule case: how many ran, and what failed.
    static func run(under parent: URL) throws -> (cases: Int, failures: [String]) {
        let cases: [[String: Any]] = try UndoContractReplay.undoBlock()["stepCases"] as? [[String: Any]] ?? []
        var failures: [String] = []
        var ran: Int = 0
        let previousAgents: URL? = ScheduledDeploy.launchAgentsDirectoryOverride
        let previousScripts: URL? = ScheduledDeploy.scheduledScriptsDirectoryOverride
        let previousList: URL? = UndoJournalLocation.folderOverride
        let previousMode: UndoMode? = JournaledStep.modeOverride
        defer {
            ScheduledDeploy.launchAgentsDirectoryOverride = previousAgents
            ScheduledDeploy.scheduledScriptsDirectoryOverride = previousScripts
            UndoJournalLocation.folderOverride = previousList
            JournaledStep.modeOverride = previousMode
        }
        for testCase in cases {
            let kind: String = UndoContractReplay.string(testCase["step"]) ?? ""
            if !UndoContractReplay.scheduleStepKinds.contains(kind) {
                continue
            }
            ran += 1
            failures += try runOne(testCase, kind: kind, folder: parent.appendingPathComponent("schedule-\(ran)", isDirectory: true))
        }
        return (cases: ran, failures: failures)
    }

    /// One case, in `folder`: its working folder, list, LaunchAgents and
    /// scripts each a folder inside it.
    static func runOne(_ testCase: [String: Any], kind: String, folder: URL) throws -> [String] {
        let name: String = UndoContractReplay.string(testCase["name"]) ?? "?"
        var failures: [String] = []
        let root: URL = folder.appendingPathComponent("working", isDirectory: true)
        let list: URL = folder.appendingPathComponent("list", isDirectory: true)
        let agents: URL = folder.appendingPathComponent("LaunchAgents", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        ScheduledDeploy.scheduledScriptsDirectoryOverride = folder.appendingPathComponent("scheduled", isDirectory: true)
        UndoJournalLocation.folderOverride = list
        JournaledStep.modeOverride = .live
        try "#!/usr/bin/env bash\nexit 0\n".write(
            to: root.appendingPathComponent(DeployCommand.scriptName), atomically: true, encoding: .utf8
        )
        let course: Course = try UndoActionStepsTests.courseToDeployLater(in: root)
        let label: String = ScheduledDeploy.agentLabel(courseCode: "ICS3U", sectionNumber: 1, workingFolder: root)
        let plistURL: URL = ScheduledDeploy.plistURL(label: label)
        let scriptURL: URL = ScheduledDeploy.scriptURL(label: label)

        let afterTheMoment: Bool = UndoContractReplay.string(testCase["undoAt"]) == "afterTheMoment"
        let moment: Date = ahead(days: afterTheMoment ? 1 : 3)
        let launchd: FakeLaunchControl = FakeLaunchControl()
        if UndoContractReplay.string(testCase["launchd"]) == "refusesAtMake" {
            launchd.bootstrapFailure = "Bootstrap failed: 5: Input/output error"
        }

        var earlier: (plist: Data?, script: Data?) = (plist: nil, script: nil)
        var beforeTheCancel: (plist: Data?, script: Data?) = (plist: nil, script: nil)
        switch kind {
        case "scheduleDeploy":
            _ = set(course, at: moment, in: root, launchd: launchd)
        case "scheduleDeployReplacing":
            if let said = set(course, at: moment, in: root, launchd: FakeLaunchControl()) {
                failures.append("stepCases '\(name)': the earlier job was not set: \(said)")
            }
            earlier = (plist: try? Data(contentsOf: plistURL), script: try? Data(contentsOf: scriptURL))
            _ = set(course, at: ahead(days: 5), in: root, launchd: launchd)
        default:
            if let said = set(course, at: moment, in: root, launchd: FakeLaunchControl()) {
                failures.append("stepCases '\(name)': the job was not set: \(said)")
            }
            beforeTheCancel = (plist: try? Data(contentsOf: plistURL), script: try? Data(contentsOf: scriptURL))
            if let said = ScheduledDeploy.cancelScheduledDeploy(
                courseCode: "ICS3U", sectionNumber: 1, inWorkingFolder: root,
                maker: UndoStepMaker(madeBy: "menu", action: ScheduledDeploy.cancelActionKey), runner: launchd
            ) {
                failures.append("stepCases '\(name)': the cancel said \(said)")
            }
        }

        let undoNow: Date = afterTheMoment ? moment.addingTimeInterval(86_400) : Date()
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl(), now: { undoNow }))
        let outcome: UndoOutcome = UndoJournal(folderURL: list).undoNewest(resolveRoot: { _ in root }, places: places)
        if UndoContractReplay.outcomeWord(outcome) != UndoContractReplay.string(testCase["undo"]) {
            failures.append("stepCases '\(name)': undo came to \(UndoContractReplay.outcomeWord(outcome))")
        }
        var namedApart: [String] = []
        if case .undone(_, let leftApart, _) = outcome {
            namedApart = leftApart
        }
        let wantsApart: Bool = testCase["leftApart"] as? Bool ?? false
        let expectedApart: [String] = wantsApart ? [UndoScheduledDeploys.target(label: label)] : []
        if namedApart != expectedApart {
            failures.append("stepCases '\(name)': left apart \(namedApart)")
        }

        let now: (plist: Data?, script: Data?) = (plist: try? Data(contentsOf: plistURL), script: try? Data(contentsOf: scriptURL))
        switch UndoContractReplay.string(testCase["jobAfterUndo"]) ?? "" {
        case "notSet":
            if now.plist != nil || now.script != nil {
                failures.append("stepCases '\(name)': a job's plist or script is still there")
            }
        case "set":
            if now.plist == nil || now.plist != beforeTheCancel.plist || now.script != beforeTheCancel.script {
                failures.append("stepCases '\(name)': the cancelled job is not set again as it was")
            }
        case "earlier":
            if now.plist == nil || now.plist != earlier.plist || now.script != earlier.script {
                failures.append("stepCases '\(name)': the earlier job is not back as it was")
            }
        default:
            failures.append("stepCases '\(name)': jobAfterUndo '\(UndoContractReplay.string(testCase["jobAfterUndo"]) ?? "")' is not a value this replay knows")
        }
        return failures
    }

    /// Sets a deploy for later from the sheet, through `launchd`.
    static func set(_ course: Course, at moment: Date, in root: URL, launchd: FakeLaunchControl) -> String? {
        return ScheduledDeploy.scheduleDeploy(
            course: course, sectionNumber: 1, when: moment, workspaceURL: root,
            cloudflareAccountID: "", maker: UndoStepMaker.sheet(ScheduledDeploy.setActionKey), runner: launchd
        )
    }

    /// A moment `days` ahead, on the minute.
    static func ahead(days: Double) -> Date {
        let moment: Date = Date().addingTimeInterval(days * 86_400)
        return Date(timeIntervalSince1970: (moment.timeIntervalSince1970 / 60).rounded(.down) * 60)
    }
}

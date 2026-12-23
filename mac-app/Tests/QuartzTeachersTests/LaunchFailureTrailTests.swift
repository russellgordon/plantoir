import XCTest
@testable import QuartzTeachers

/// Any run that cannot be launched leaves why on the trail (#930):
/// `contracts/shared-rules.json` → `activityTrail.mustRecord`,
/// "run could not be launched".
@MainActor
final class LaunchFailureTrailTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = FileManager.default.temporaryDirectory
    private var previousStore: ProblemReportStore = ActivityTrail.store

    // MARK: - Functions

    override func setUpWithError() throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("launch-failure-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder.appendingPathComponent("trail"))
    }

    override func tearDown() {
        ScriptRunner.shell = URL(fileURLWithPath: "/bin/bash")
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: folder)
    }

    /// A deploy the system refuses to launch.
    func testADeployTheSystemRefusesLeavesItsReason() throws {
        try writeTheDeployScript()
        ScriptRunner.shell = folder.appendingPathComponent("no-such-shell").appendingPathComponent("bash")
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "deploy.sh", arguments: ["ICS3U", "1"], workingDirectory: folder)
        XCTAssertEqual(runner.launchProblem, ScriptRunner.couldNotGetStarted)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(trail.contains("deploy.sh could not be launched: the system said: "), trail)
    }

    /// A deploy whose launcher is missing from the working folder.
    func testAMissingLauncherLeavesItsReason() {
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "deploy.sh", arguments: ["ICS3U", "1"], workingDirectory: folder)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(
            trail.contains("deploy.sh could not be launched: the working folder has no deploy.sh"), trail
        )
    }

    /// A refused launch gives its terminal back: twenty of them leave no
    /// pair of descriptors open each.
    func testARefusedLaunchGivesItsTerminalBack() throws {
        try writeTheDeployScript()
        ScriptRunner.shell = folder.appendingPathComponent("no-such-shell").appendingPathComponent("bash")
        let openBefore: Int = LaunchFailureTrailTests.openTerminals()
        for _ in 1...20 {
            let runner: ScriptRunner = ScriptRunner()
            runner.run(scriptNamed: "deploy.sh", arguments: [], workingDirectory: folder)
        }
        XCTAssertLessThan(LaunchFailureTrailTests.openTerminals() - openBefore, 5)
    }

    private func writeTheDeployScript() throws {
        try "exit 0\n".write(
            to: folder.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8
        )
    }

    /// How many of this process's open files are terminals.
    private static func openTerminals() -> Int {
        var count: Int = 0
        for descriptor in Int32(0)..<Int32(2048) {
            if isatty(descriptor) == 1 {
                count += 1
            }
        }
        return count
    }
}

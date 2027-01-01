import XCTest
@testable import QuartzTeachers

/// Plantoir has ONE job with macOS for every deploy set for later (#1062,
/// ruling 357.1): made at the first scheduled deploy, never deleted, and only
/// its dates change.
///
/// `launchctl` is always a stand-in (`PretendLaunchctl`), and every folder is
/// the test's own: nothing here reaches this Mac's launchd or its
/// `~/Library/LaunchAgents`.
@MainActor
final class ScheduledDeployJobTests: XCTestCase {

    // MARK: - Types

    /// Stands in for `launchctl`: notes each call, and keeps what a job of
    /// each name was last loaded with.
    nonisolated final class PretendLaunchctl: Sendable {

        // MARK: - Types

        struct State: Sendable {
            var calls: [[String]] = []
            var loaded: [String: Data] = [:]
            var refusal: String?
            /// How many times it refuses yet; nil for every time.
            var refusalsLeft: Int?
        }

        // MARK: - Stored properties

        let state: LockedValue<State> = LockedValue(State())

        // MARK: - Computed properties

        var calls: [[String]] {
            return state.value.calls
        }

        var loadedNames: [String] {
            return state.value.loaded.keys.sorted()
        }

        // MARK: - Functions

        func refuse(with words: String?, times: Int? = nil) {
            state.change { held in
                held.refusal = words
                held.refusalsLeft = times
            }
        }

        func forgetTheCalls() {
            state.change { held in
                held.calls = []
            }
        }

        func timesKicked() -> Int {
            var count: Int = 0
            for call in calls where call.first == "kickstart" {
                count += 1
            }
            return count
        }

        func run(_ arguments: [String]) -> (exitCode: Int32, output: String) {
            var answer: (exitCode: Int32, output: String) = (0, "")
            state.change { held in
                held.calls.append(arguments)
                let name: String = URL(fileURLWithPath: arguments.last ?? "").lastPathComponent
                switch arguments.first {
                case "bootstrap":
                    if let refusal = held.refusal, held.refusalsLeft != 0 {
                        if let left = held.refusalsLeft {
                            held.refusalsLeft = left - 1
                        }
                        answer = (5, refusal)
                        return
                    }
                    let url: URL = URL(fileURLWithPath: arguments[2])
                    held.loaded[String(name.dropLast(".plist".count))] = (try? Data(contentsOf: url)) ?? Data()
                case "bootout":
                    if held.loaded.removeValue(forKey: name) == nil {
                        answer = (3, "No such process")
                    }
                case "print":
                    if held.loaded[name] == nil {
                        answer = (113, "Could not find service")
                    }
                default:
                    break
                }
            }
            return answer
        }
    }

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory
    var agentsFolder: URL = FileManager.default.temporaryDirectory
    var waitingFolder: URL = FileManager.default.temporaryDirectory
    let launchctl: PretendLaunchctl = PretendLaunchctl()
    let clock: LockedValue<Date> = LockedValue(Date())
    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("one-job-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(root)
        agentsFolder = root.appendingPathComponent("LaunchAgents", isDirectory: true)
        waitingFolder = root.appendingPathComponent("scheduled/waiting", isDirectory: true)
        try FileManager.default.createDirectory(at: waitingFolder, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agentsFolder
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled", isDirectory: true)
        ScheduledDeploy.waitingDeploysDirectoryOverrideSeam.value = waitingFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail", isDirectory: true))
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list", isDirectory: true)
        clock.value = moment("2027-01-04 20:00")
    }

    override func tearDown() async throws {
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ScheduledDeploy.waitingDeploysDirectoryOverrideSeam.value = nil
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
    }

    // MARK: - The fixture

    /// A moment on this Mac's clock, "2027-01-04 20:00".
    func moment(_ text: String) -> Date {
        let reader: DateFormatter = DateFormatter()
        reader.locale = Locale(identifier: "en_US_POSIX")
        reader.dateFormat = "yyyy-MM-dd HH:mm"
        return reader.date(from: text) ?? Date.distantPast
    }

    var job: ScheduledDeployJob {
        let launchctl: PretendLaunchctl = self.launchctl
        let clock: LockedValue<Date> = self.clock
        return ScheduledDeployJob(
            launchctl: { arguments in return launchctl.run(arguments) },
            now: { return clock.value }
        )
    }

    var runner: LaunchControl {
        return LaunchControl(jobInATest: job)
    }

    func workingFolder(_ name: String) -> URL {
        return root.appendingPathComponent(name, isDirectory: true)
    }

    /// Writes one waiting deploy as Plantoir does, in `folder`.
    @discardableResult
    func write(_ code: String, _ section: Int, _ when: String, from name: String = "This Year", in folder: URL? = nil) throws -> URL {
        let plist: [String: Any] = ScheduledDeploy.propertyList(
            courseCode: code, sectionNumber: section, when: moment(when), workspaceURL: workingFolder(name),
            homeFolder: root
        )
        let data: Data = try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
        let label: String = plist["Label"] as? String ?? ""
        let url: URL = (folder ?? waitingFolder).appendingPathComponent(label + ".plist")
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url)
        return url
    }

    /// Writes one and tells macOS, as scheduling does.
    @discardableResult
    func set(_ code: String, _ section: Int, _ when: String, from name: String = "This Year") throws -> String? {
        let url: URL = try write(code, section, when, from: name)
        return runner.bootstrap(plistURL: url)
    }

    func label(_ code: String, _ section: Int, from name: String = "This Year") -> String {
        return ScheduledDeploy.agentLabel(courseCode: code, sectionNumber: section, workingFolder: workingFolder(name))
    }

    /// The jobs there are files for, in the folder macOS reads.
    func filesMacOSReads() -> [String] {
        return ((try? FileManager.default.contentsOfDirectory(atPath: agentsFolder.path)) ?? []).sorted()
    }

    func jobFile() throws -> [String: Any] {
        let data: Data = try Data(contentsOf: ScheduledDeployJob.fileURL)
        return try XCTUnwrap(PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any])
    }

    /// The dates in a job, as "month-day hour:minute".
    func dates(in plist: [String: Any]) throws -> [String] {
        let entries: [[String: Int]] = try XCTUnwrap(plist["StartCalendarInterval"] as? [[String: Int]])
        var result: [String] = []
        for entry in entries {
            result.append("\(entry["Month"] ?? 0)-\(entry["Day"] ?? 0) \(entry["Hour"] ?? 0):\(entry["Minute"] ?? 0)")
        }
        return result
    }

    /// The dates macOS has, from what the job was last loaded with.
    func datesMacOSHas() throws -> [String] {
        let data: Data = try XCTUnwrap(launchctl.state.value.loaded[ScheduledDeployJob.label])
        return try dates(
            in: XCTUnwrap(PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any])
        )
    }

    let onlyFile: [String] = [ScheduledDeployJob.label + ".plist"]

    // MARK: - One job

    func testThereIsNoJobBeforeTheFirstScheduledDeploy() {
        XCTAssertNil(job.bringUpToDate())
        runner.bootOut(label: label("ICS3U", 1))
        XCTAssertEqual(filesMacOSReads(), [])
        XCTAssertEqual(launchctl.loadedNames, [])
    }

    func testEveryCourseAndFolderSharesOneJobThatNamesPlantoir() throws {
        XCTAssertNil(try set("ICS3U", 1, "2027-01-06 06:30"))
        XCTAssertNil(try set("ICS3U", 2, "2027-01-05 06:30"))
        XCTAssertNil(try set("MPM2D", 1, "2027-01-05 06:30"))
        XCTAssertNil(try set("ICS3U", 1, "2027-01-07 07:15", from: "Last Year"))

        XCTAssertEqual(filesMacOSReads(), onlyFile)
        XCTAssertEqual(launchctl.loadedNames, [ScheduledDeployJob.label])
        let file: [String: Any] = try jobFile()
        XCTAssertEqual(file["AssociatedBundleIdentifiers"] as? String, "ca.russellgordon.Plantoir")
        XCTAssertEqual(file["Label"] as? String, ScheduledDeployJob.label)
        XCTAssertEqual(file["AbandonProcessGroup"] as? Bool, true)
        XCTAssertEqual((file["ProgramArguments"] as? [String])?.last, ScheduledDeployJob.lookAfterFlag)
        XCTAssertEqual(try dates(in: file), ["1-5 6:30", "1-6 6:30", "1-7 7:15"])
        XCTAssertEqual(try datesMacOSHas(), ["1-5 6:30", "1-6 6:30", "1-7 7:15"])
    }

    func testWithNothingWaitingTheJobStaysAndHoldsNoDates() throws {
        try set("ICS3U", 1, "2027-01-06 06:30")
        let agents: [ScheduledDeploy.Agent] = ScheduledDeploy.agents(inWorkingFolder: workingFolder("This Year"))
        XCTAssertEqual(agents.count, 1)
        for agent in agents {
            XCTAssertNil(ScheduledDeploy.cancel(agent: agent, runner: runner))
        }

        XCTAssertEqual(filesMacOSReads(), onlyFile)
        XCTAssertEqual(launchctl.loadedNames, [ScheduledDeployJob.label])
        XCTAssertEqual(try dates(in: jobFile()), [])
        XCTAssertEqual(try datesMacOSHas(), [])
        XCTAssertTrue(ScheduledDeploy.agents(inWorkingFolder: workingFolder("This Year")).isEmpty)
    }

    /// Setting, moving, cancelling, Undo and Redo, by the app's own functions.
    func testSettingMovingCancellingAndUndoingOnlyChangeTheDates() throws {
        clock.value = Date()
        let folder: URL = workingFolder("This Year")
        let course: Course = try makeCourse(in: folder)
        let first: Date = Date().addingTimeInterval(3 * 86_400)
        let second: Date = Date().addingTimeInterval(5 * 86_400)
        for when in [first, second] {
            XCTAssertNil(ScheduledDeploy.scheduleDeploy(
                course: course, sectionNumber: 1, when: when, workspaceURL: folder, cloudflareAccountID: "",
                maker: UndoStepMaker.sheet("scheduleDeploy"), runner: runner
            ))
            XCTAssertEqual(filesMacOSReads(), onlyFile)
            XCTAssertEqual(try datesMacOSHas(), [text(when)])
        }

        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        let target: String = UndoScheduledDeploys.target(label: label("ICS3U", 1))
        guard case .value(let waiting) = places.read(target) else {
            return XCTFail("the deploy can be read for Undo")
        }
        XCTAssertNil(ScheduledDeploy.cancelScheduledDeploy(
            courseCode: "ICS3U", sectionNumber: 1, inWorkingFolder: folder,
            maker: UndoStepMaker(madeBy: "menu", action: "cancelScheduledDeploy"), runner: runner
        ))
        XCTAssertEqual(try datesMacOSHas(), [])
        XCTAssertEqual(filesMacOSReads(), onlyFile)

        // What Undo of the cancel writes, and Redo after it.
        XCTAssertTrue(places.write(target, waiting))
        XCTAssertEqual(try datesMacOSHas(), [text(second)])
        XCTAssertTrue(places.write(target, nil))
        XCTAssertEqual(try datesMacOSHas(), [])
        XCTAssertEqual(filesMacOSReads(), onlyFile)
    }

    func makeCourse(in folder: URL) throws -> Course {
        let courseURL: URL = folder.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        try "#!/usr/bin/env bash\nexit 0\n".write(
            to: folder.appendingPathComponent(DeployCommand.scriptName), atomically: true, encoding: .utf8
        )
        let values: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Introduction to Computer Science",
            "section_numbers": [1], "num_sections": 1, "per_section_folders": ["All Classes"],
            "deploy_target": "netlify",
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.sortedKeys])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        return Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: CourseConfiguration(values: values, lastSavedData: data)
        )
    }

    /// A moment as `dates(in:)` writes one.
    func text(_ when: Date) -> String {
        let parts: DateComponents = Calendar.current.dateComponents([.month, .day, .hour, .minute], from: when)
        return "\(parts.month ?? 0)-\(parts.day ?? 0) \(parts.hour ?? 0):\(parts.minute ?? 0)"
    }

    func testWhenMacOSRefusesTheOtherDeploysKeepTheirDates() throws {
        try set("ICS3U", 1, "2027-01-06 06:30")
        launchctl.refuse(with: "Input/output error")
        XCTAssertEqual(try set("MPM2D", 1, "2027-01-05 06:30"), "Input/output error")
        XCTAssertEqual(try dates(in: jobFile()), ["1-6 6:30"])
    }

    func testARefusedFirstScheduleLeavesNoJobBehind() throws {
        launchctl.refuse(with: "Input/output error")
        XCTAssertEqual(try set("ICS3U", 1, "2027-01-06 06:30"), "Input/output error")
        XCTAssertEqual(filesMacOSReads(), [])
    }

    func testAfterOneRefusalTheEarlierJobIsLoadedAgain() throws {
        try set("ICS3U", 1, "2027-01-06 06:30")
        launchctl.refuse(with: "Input/output error", times: 1)
        XCTAssertEqual(try set("MPM2D", 1, "2027-01-05 06:30"), "Input/output error")
        XCTAssertEqual(try datesMacOSHas(), ["1-6 6:30"])
        XCTAssertFalse(ScheduledDeployJob.wasRefused)
    }

    /// As the job ends, macOS is given dates the file already holds: taken the
    /// second time, nothing was refused.
    func testARefusalAsTheJobEndsIsAskedAgainAtOnce() throws {
        try set("ICS3U", 1, "2027-01-06 06:30")
        launchctl.refuse(with: "Input/output error", times: 1)
        XCTAssertNil(job.bringUpToDate(lookedUntil: clock.value))
        XCTAssertEqual(try datesMacOSHas(), ["1-6 6:30"])
        XCTAssertFalse(ScheduledDeployJob.wasRefused)
    }

    /// Refused twice: a line on the trail for the deploy left out, and macOS
    /// is asked again when a folder next opens. One whose time came meanwhile
    /// is then run late, as after a sleep.
    func testARefusalThatStandsIsWrittenDownAndAskedAgainLater() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-06 06:30")
        launchctl.refuse(with: "Input/output error")
        XCTAssertNotNil(job.bringUpToDate(lookedUntil: clock.value))
        XCTAssertEqual(launchctl.loadedNames, [])
        XCTAssertTrue(ScheduledDeployJob.wasRefused)
        let trail: String = try trailText()
        XCTAssertTrue(trail.contains("would not take back the scheduled deploy for"), trail)
        XCTAssertTrue(trail.contains("ICS3U"), trail)
        XCTAssertTrue(trail.contains("MPM2D"), trail)

        clock.value = moment("2027-01-05 08:00")
        launchctl.refuse(with: nil)
        job.askAgainIfRefused()
        XCTAssertEqual(try datesMacOSHas(), ["1-6 6:30"])
        XCTAssertEqual(launchctl.timesKicked(), 1)
        XCTAssertFalse(ScheduledDeployJob.wasRefused)

        launchctl.forgetTheCalls()
        job.askAgainIfRefused()
        XCTAssertEqual(launchctl.calls, [], "asked only after a refusal")
    }

    /// Everything on this test's own trail.
    func trailText() throws -> String {
        let folder: URL = root.appendingPathComponent("trail", isDirectory: true)
        var text: String = ""
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) {
            text += (try? String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)) ?? ""
        }
        return text
    }

    // MARK: - What is due

    func dueNames() -> [String] {
        var names: [String] = []
        for deploy in job.due(among: ScheduledDeployJob.waiting()) {
            names.append(deploy.label)
        }
        return names
    }

    func testEveryDeployOfTheSameMinuteIsDueAndALaterOneIsNot() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-05 06:30", from: "Last Year")
        try set("ICS4U", 1, "2027-01-05 06:31")
        XCTAssertEqual(dueNames(), [])
        clock.value = moment("2027-01-05 06:30")
        XCTAssertEqual(dueNames(), [label("ICS3U", 1), label("MPM2D", 1, from: "Last Year")].sorted())
    }

    // MARK: - One missed while the Mac was off (ruling 367.2)

    /// What macOS does at a login: it loads the job's file, and starts the job
    /// then and there when the file says so. Returns the deploys it started.
    func logIn() throws -> [String] {
        let file: Data = try Data(contentsOf: ScheduledDeployJob.fileURL)
        launchctl.state.change { held in
            held.loaded = [ScheduledDeployJob.label: file]
        }
        var started: [String] = []
        if try startsWhenLoaded(file) {
            let ended = job.lookAfterDeploys(start: { deploy in
                started.append(deploy.label)
                return nil
            })
            ended?.working.release()
        }
        return started
    }

    func startsWhenLoaded(_ file: Data) throws -> Bool {
        let plist = try PropertyListSerialization.propertyList(from: file, format: nil) as? [String: Any]
        return try XCTUnwrap(plist?["RunAtLoad"] as? Bool)
    }

    func testTwoMissedWhileTheMacWasOffAreEachRunOnceAtTheNextLogin() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-05 07:00", from: "Last Year")
        try set("ICS4U", 1, "2027-01-09 06:30")
        clock.value = moment("2027-01-05 08:00")
        XCTAssertEqual(
            try logIn().sorted(), [label("ICS3U", 1), label("MPM2D", 1, from: "Last Year")].sorted()
        )
        XCTAssertEqual(try logIn(), [], "never twice, though their notes are still there")
        XCTAssertNil(job.bringUpToDate())
        XCTAssertEqual(launchctl.timesKicked(), 0)
        XCTAssertEqual(try datesMacOSHas(), ["1-9 6:30"])
    }

    func testOneTurnedOffSinceIsNotRunAtTheNextLogin() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-05 06:30")
        for agent in ScheduledDeploy.agents(inWorkingFolder: workingFolder("This Year"))
        where agent.courseCode == "ICS3U" {
            XCTAssertNil(ScheduledDeploy.cancel(agent: agent, runner: runner))
        }
        clock.value = moment("2027-01-05 08:00")
        XCTAssertEqual(try logIn(), [label("MPM2D", 1)])
    }

    /// Its run is started, since the run is what cancels it and tells the
    /// teacher, and the moment that run is given makes it stand down.
    func testOneThatIsTooLateAtTheLoginStandsDown() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        for (now, mayRun) in [("2027-01-12 06:00", true), ("2027-01-12 07:00", false)] {
            clock.value = moment(now)
            let due: [ScheduledDeployJob.Waiting] = job.due(among: ScheduledDeployJob.waiting())
            XCTAssertEqual(due.count, 1, now)
            let intended: Date? = ScheduledDeploy.intendedMoment(
                forScript: ScheduledDeploy.scriptURL(label: label("ICS3U", 1)).path,
                environment: due.first?.environment ?? [:]
            )
            XCTAssertEqual(intended, moment("2027-01-05 06:30"))
            XCTAssertEqual(
                ScheduledDeployLateness.mayStillRun(
                    intendedMoment: intended, now: clock.value, allowedDays: ScheduledDeployLateness.defaultDays
                ),
                mayRun, now
            )
        }
    }

    /// Only the login starts it: macOS is given the job itself with the start
    /// off, whether it takes it at once, after a refusal, or as the job ends.
    func testGivingMacOSTheJobStartsNothing() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-06 06:30")
        runner.bootOut(label: label("MPM2D", 1))
        for refusesFirst in [false, true] {
            if refusesFirst {
                launchctl.refuse(with: "Input/output error", times: 1)
                XCTAssertNotNil(try set("ICS4U", 1, "2027-01-07 06:30"))
            }
            let given: Data = try XCTUnwrap(launchctl.state.value.loaded[ScheduledDeployJob.label])
            XCTAssertFalse(try startsWhenLoaded(given))
            XCTAssertTrue(try startsWhenLoaded(Data(contentsOf: ScheduledDeployJob.fileURL)), "for the next login")
        }
    }

    /// Or macOS would be given the job again at every login.
    func testALoginWithNothingToSendLeavesMacOSAsItIs() throws {
        try set("ICS3U", 1, "2027-01-09 06:30")
        launchctl.forgetTheCalls()
        let nothing: ScheduledDeployJob.Ended = try XCTUnwrap(job.lookAfterDeploys(start: { _ in return nil }))
        XCTAssertTrue(job.leavesNothingToSettle(nothing))
        XCTAssertFalse(ScheduledDeployJob.isWorking(), "a change made now gives the job to macOS itself")
        XCTAssertEqual(launchctl.calls, [])

        let changed: ScheduledDeployJob.Ended = try XCTUnwrap(job.lookAfterDeploys(start: { _ in return nil }))
        try set("MPM2D", 1, "2027-01-10 06:30")
        XCTAssertFalse(job.leavesNothingToSettle(changed), "macOS does not have this one yet")
        XCTAssertTrue(ScheduledDeployJob.isWorking())
        changed.working.release()

        clock.value = moment("2027-01-09 06:30")
        let sent: ScheduledDeployJob.Ended = try XCTUnwrap(job.lookAfterDeploys(start: { _ in return nil }))
        XCTAssertFalse(job.leavesNothingToSettle(sent))
        sent.working.release()
    }

    /// The switch in System Settings takes the job out of launchd, so nothing
    /// runs at 6:30; setting another deploy afterwards must not bring that
    /// one with it.
    func testOneMissedWhileMacOSDidNotHaveTheJobIsNotDue() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        launchctl.state.change { held in
            held.loaded = [:]
        }
        clock.value = moment("2027-01-05 08:00")
        try set("MPM2D", 1, "2027-01-05 09:00")
        XCTAssertEqual(launchctl.timesKicked(), 0)
        clock.value = moment("2027-01-05 09:00")
        XCTAssertEqual(dueNames(), [label("MPM2D", 1)])
    }

    /// Changing the job takes it out of launchd for a moment, and with it a
    /// start macOS was about to make (a Mac waking after 6:30).
    func testADeployThatIsDueSurvivesAChangeToAnother() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-06 06:30")
        clock.value = moment("2027-01-05 08:00")
        runner.bootOut(label: label("MPM2D", 1))
        XCTAssertEqual(launchctl.timesKicked(), 1)
    }

    /// macOS reads the job's dates by the clock on the wall, so a Mac taken
    /// to another time zone runs a 6:30 deploy at 6:30 there.
    func testADeployComesDueByTheClockOnTheWall() throws {
        let url: URL = try write("ICS3U", 1, "2027-01-05 06:30")
        let waiting: ScheduledDeployJob.Waiting = try XCTUnwrap(ScheduledDeployJob.waiting(readingNoteAt: url))
        var elsewhere: Calendar = Calendar(identifier: .gregorian)
        let here: Int = TimeZone.current.secondsFromGMT(for: moment("2027-01-05 06:30"))
        elsewhere.timeZone = try XCTUnwrap(TimeZone(secondsFromGMT: here + 3600))
        XCTAssertEqual(
            waiting.comesDue(calendar: elsewhere), moment("2027-01-05 06:30").addingTimeInterval(-3600)
        )
        // Over the new year, the year nearest the moment it was set for.
        let newYear: URL = try write("ICS4U", 1, "2027-12-31 23:30")
        let late: ScheduledDeployJob.Waiting = try XCTUnwrap(ScheduledDeployJob.waiting(readingNoteAt: newYear))
        XCTAssertEqual(late.comesDue(calendar: Calendar.current), moment("2027-12-31 23:30"))
    }

    // MARK: - When a date comes

    /// Two at once run side by side, each once; one whose time comes while
    /// they work is started too, since launchd starts nothing for a job that
    /// is already working.
    func testTheJobStartsEachDueDeployOnceAndStaysUntilTheyEnd() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-05 06:30")
        try set("ICS4U", 1, "2027-01-05 06:40")
        try set("ICS4U", 2, "2027-01-06 06:30")
        clock.value = moment("2027-01-05 06:30")
        launchctl.forgetTheCalls()

        var started: [String] = []
        let ends: Date = moment("2027-01-05 06:50")
        let clock: LockedValue<Date> = self.clock
        var mostAtOnce: Int = 0
        job.lookAfterDeploys(
            start: { deploy in
                started.append(deploy.label)
                if started.count > 10 {
                    // Started again and again: end, so that this fails
                    // rather than never finishing.
                    return nil
                }
                mostAtOnce = max(mostAtOnce, started.count)
                return { return clock.value < ends }
            },
            pause: { _ in
                clock.change { now in
                    now = now.addingTimeInterval(60)
                }
            }
        )

        XCTAssertEqual(started, [label("ICS3U", 1), label("MPM2D", 1), label("ICS4U", 1)])
        XCTAssertEqual(mostAtOnce, 3, "none waited for another")
        XCTAssertEqual(dueNames(), [], "nor is any started again by another look")
        XCTAssertGreaterThanOrEqual(clock.value, ends, "it stays until they have ended")
        XCTAssertEqual(try dates(in: jobFile()), ["1-6 6:30"])
        XCTAssertEqual(launchctl.calls, [], "the job never takes itself out of launchd")
    }

    /// A deploy set while another runs changes only the file: giving the job
    /// to macOS again would end it. The dates are given when it has ended.
    func testAChangeWhileTheJobWorksReachesMacOSOnceItHasEnded() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        clock.value = moment("2027-01-05 06:30")
        let clock: LockedValue<Date> = self.clock
        let launchctl: PretendLaunchctl = self.launchctl
        let runner: LaunchControl = self.runner
        let ends: Date = moment("2027-01-05 06:35")
        let later: URL = try write("MPM2D", 1, "2027-01-07 06:30")
        job.lookAfterDeploys(
            start: { _ in return { return clock.value < ends } },
            pause: { _ in
                launchctl.forgetTheCalls()
                XCTAssertNil(runner.bootstrap(plistURL: later))
                XCTAssertEqual(launchctl.calls, [])
                clock.value = ends
            }
        )
        XCTAssertEqual(try dates(in: jobFile()), ["1-7 6:30"])
        XCTAssertEqual(try datesMacOSHas(), ["1-5 6:30"], "not yet")
        XCTAssertNil(job.bringUpToDate())
        XCTAssertEqual(try datesMacOSHas(), ["1-7 6:30"])
    }

    /// A mark that cannot be written (a full disk) must not start the same
    /// deploy at every look, nor again as the job ends.
    func testADeployIsStartedOnceEvenWhenItsMarkCannotBeWritten() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try FileManager.default.createDirectory(
            at: ScheduledDeployJob.startedMarkURL(label: label("ICS3U", 1)), withIntermediateDirectories: true
        )
        clock.value = moment("2027-01-05 06:30")
        let clock: LockedValue<Date> = self.clock
        let ends: Date = moment("2027-01-05 06:50")
        var timesStarted: Int = 0
        let ended = job.lookAfterDeploys(
            start: { _ in
                timesStarted += 1
                if timesStarted > 10 {
                    return nil
                }
                return { return clock.value < ends }
            },
            pause: { _ in
                clock.change { now in
                    now = now.addingTimeInterval(60)
                }
            }
        )
        XCTAssertEqual(timesStarted, 1)
        let lookedUntil: Date = try XCTUnwrap(ended?.lookedUntil)
        ended?.working.release()
        launchctl.forgetTheCalls()
        XCTAssertNil(job.bringUpToDate(lookedUntil: lookedUntil))
        XCTAssertEqual(launchctl.timesKicked(), 0)
    }

    /// A deploy whose time comes as the job ends is not lost with it.
    func testADeployThatComesDueAsTheJobEndsIsStarted() throws {
        try set("ICS3U", 1, "2027-01-05 06:31")
        clock.value = moment("2027-01-05 06:31")
        XCTAssertNil(job.bringUpToDate(lookedUntil: moment("2027-01-05 06:30")))
        XCTAssertEqual(launchctl.timesKicked(), 1)
        XCTAssertEqual(
            ScheduledDeployJob.lookedUntil(from: ["Plantoir", ScheduledDeployJob.settleFlag, "2027-01-05T11:30:00Z"]),
            ISO8601DateFormatter().date(from: "2027-01-05T11:30:00Z")
        )
    }

    /// The job's lock is held past its last look, until its process ends, and
    /// the helper waits for just that.
    func testTheHelperWaitsUntilTheJobLetsGo() async throws {
        let ended = try XCTUnwrap(job.lookAfterDeploys(start: { _ in return nil }))
        XCTAssertTrue(ScheduledDeployJob.isWorking(), "held after the last look")
        let waits: XCTestExpectation = expectation(description: "the helper is waiting")
        waits.assertForOverFulfill = false
        UndoLock.aWaitBegins = { waits.fulfill() }
        defer {
            UndoLock.aWaitBegins = nil
        }
        let hasReturned: LockedValue<Bool> = LockedValue(false)
        let helper: Task<Void, Never> = Task.detached {
            ScheduledDeployJob.waitUntilTheJobHasEnded()
            hasReturned.value = true
        }
        await fulfillment(of: [waits], timeout: 20)
        XCTAssertFalse(hasReturned.value)
        ended.working.release()
        await helper.value
        XCTAssertFalse(ScheduledDeployJob.isWorking())
    }

    /// One a few seconds away is waited for rather than left to a job that is
    /// just then being given to macOS again.
    func testADeployThatIsSoonIsWaitedFor() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        try set("MPM2D", 1, "2027-01-05 06:40")
        clock.value = moment("2027-01-05 06:30").addingTimeInterval(-4)
        let clock: LockedValue<Date> = self.clock
        var started: [String] = []
        job.lookAfterDeploys(
            start: { deploy in
                started.append(deploy.label)
                return nil
            },
            pause: { seconds in
                clock.change { now in
                    now = now.addingTimeInterval(seconds)
                }
            }
        )
        XCTAssertEqual(started, [label("ICS3U", 1)])
        XCTAssertLessThan(clock.value, moment("2027-01-05 06:31"), "and the later one is not")
    }

    func testTheMarkOfADeployThatIsGoneIsTakenAway() throws {
        try set("ICS3U", 1, "2027-01-05 06:30")
        let note: URL = try write("MPM2D", 1, "2027-01-05 06:30")
        for deploy in ScheduledDeployJob.waiting() {
            ScheduledDeployJob.markStarted(deploy)
        }
        try FileManager.default.removeItem(at: note)
        XCTAssertNil(job.bringUpToDate())
        let marks: FileManager = FileManager.default
        XCTAssertFalse(marks.fileExists(atPath: ScheduledDeployJob.startedMarkURL(label: label("MPM2D", 1)).path))
        XCTAssertTrue(marks.fileExists(atPath: ScheduledDeployJob.startedMarkURL(label: label("ICS3U", 1)).path))
    }

    /// The clock follows both kinds of scheduled deploy: this version's, and
    /// one a released version set.
    func testBothFoldersAreWatched() async throws {
        let watcher: ScheduledDeployJobsWatcher = ScheduledDeployJobsWatcher()
        watcher.start()
        for folder in [waitingFolder, agentsFolder] {
            let before: Int = watcher.generation
            try write("ICS3U", 1, "2027-01-05 06:30", in: folder)
            let moved: XCTNSPredicateExpectation = XCTNSPredicateExpectation(
                predicate: NSPredicate { _, _ in
                    return MainActor.assumeIsolated { return watcher.generation > before }
                },
                object: nil
            )
            await fulfillment(of: [moved], timeout: 10)
        }
    }

    /// A run is started as launchd started it: the note's own arguments,
    /// folder and environment, its output at the end of its own log.
    func testARunGetsItsOwnFolderEnvironmentAndLog() throws {
        let log: URL = root.appendingPathComponent("logs/one.log")
        try FileManager.default.createDirectory(at: log.deletingLastPathComponent(), withIntermediateDirectories: true)
        try "before\n".write(to: log, atomically: true, encoding: .utf8)
        try FileManager.default.createDirectory(at: workingFolder("This Year"), withIntermediateDirectories: true)
        let deploy: ScheduledDeployJob.Waiting = ScheduledDeployJob.Waiting(
            label: label("ICS3U", 1), date: [:], stamp: "",
            arguments: ["-c", "echo \"$\(ScheduledDeploy.scheduledForKey)\"; echo \"${PWD##*/}\" >&2"],
            environment: [ScheduledDeploy.scheduledForKey: "the moment"],
            workingFolderPath: workingFolder("This Year").path, logPath: log.path
        )
        let isWorking: () -> Bool = try XCTUnwrap(ScheduledDeployJob.startRun(deploy, program: "/bin/bash"))
        let ended: XCTNSPredicateExpectation = XCTNSPredicateExpectation(
            predicate: NSPredicate { _, _ in return !isWorking() }, object: nil
        )
        wait(for: [ended], timeout: 20)
        XCTAssertEqual(try String(contentsOf: log, encoding: .utf8), "before\nthe moment\nThis Year\n")
    }

    func testOnlyTheRunOfThatDeployIsEndedWithIt() {
        let wanted: String = label("ICS3U", 1)
        let script: String = ScheduledDeploy.scriptURL(label: wanted).path
        let program: String = ScheduledDeployJob.program
        XCTAssertTrue(ScheduledDeployJob.isTheRun(ofLabel: wanted, arguments: [program, ScheduledDeploy.runFlag, script]))
        XCTAssertFalse(ScheduledDeployJob.isTheRun(
            ofLabel: label("ICS3U", 2), arguments: [program, ScheduledDeploy.runFlag, script]
        ))
        XCTAssertFalse(ScheduledDeployJob.isTheRun(ofLabel: wanted, arguments: [program, ScheduledDeployJob.lookAfterFlag]))
        XCTAssertFalse(ScheduledDeployJob.isTheRun(ofLabel: wanted, arguments: [program]))
    }

    // MARK: - A deploy a released version set

    /// 1.9 and before gave each deploy a job of its own. It is still shown,
    /// still cancelled under its own name, and never put in the one job.
    func testAReleasedVersionsDeployIsShownAndCancelledUnderItsOwnName() throws {
        let url: URL = try write("ICS3U", 1, "2027-01-06 06:30", in: agentsFolder)
        _ = launchctl.run(["bootstrap", "gui/501", url.path])
        let agents: [ScheduledDeploy.Agent] = ScheduledDeploy.agents(inWorkingFolder: workingFolder("This Year"))
        XCTAssertEqual(agents.count, 1)
        XCTAssertEqual(agents.first?.plistURL.path, url.path)
        XCTAssertNil(job.bringUpToDate())
        XCTAssertEqual(filesMacOSReads(), [url.lastPathComponent], "it is not converted")

        let target: String = UndoScheduledDeploys.target(label: label("ICS3U", 1))
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        guard case .value = places.read(target) else {
            return XCTFail("it can be read for Undo")
        }
        XCTAssertTrue(places.write(target, nil))
        XCTAssertEqual(filesMacOSReads(), [])
        XCTAssertEqual(launchctl.loadedNames, [])
    }

    func testSettingAgainReplacesAReleasedVersionsDeploy() throws {
        let old: URL = try write("ICS3U", 1, "2027-01-06 06:30", in: agentsFolder)
        _ = launchctl.run(["bootstrap", "gui/501", old.path])
        let new: URL = try write("ICS3U", 1, "2027-01-08 06:30")
        let bytes: Data = try Data(contentsOf: new)
        try FileManager.default.removeItem(at: new)

        let target: String = UndoScheduledDeploys.target(label: label("ICS3U", 1))
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        XCTAssertTrue(places.write(target, .object(["plist": .string(bytes.base64EncodedString())])))
        XCTAssertEqual(filesMacOSReads(), onlyFile)
        XCTAssertEqual(launchctl.loadedNames, [ScheduledDeployJob.label])
        XCTAssertEqual(try datesMacOSHas(), ["1-8 6:30"])
    }

    /// The script's first line takes the alarm away wherever its file is.
    func testARunTakesAwayItsFileInEitherPlace() {
        let command: String = ScheduledDeploy.oneShotCommand(
            courseCode: "ICS3U", sectionNumber: 1, workspaceURL: workingFolder("This Year"),
            deployArgumentsList: [], homeFolder: root
        )
        let wanted: String = label("ICS3U", 1)
        XCTAssertTrue(command.contains(ScheduledDeploy.plistURL(label: wanted).path))
        XCTAssertTrue(command.contains(ScheduledDeploy.ownJobURL(label: wanted).path))
    }
}

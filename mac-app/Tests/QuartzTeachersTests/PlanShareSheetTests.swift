import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one sheet a share of unit plans has (#992): contracts/shared-rules.json
/// → unitPlanning.share.oneSheet. The sheets drawn here are the real share
/// bar's, over a launcher that asks what `deploy.sh` asks and shares nothing.
@MainActor
final class PlanShareSheetTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = FileManager.default.temporaryDirectory
    private var previousStore: ProblemReportStore = ActivityTrail.store
    private var screens: [ScreenUnderTest] = []

    /// The settings the share bar is given, never the installed app's (#1270).
    private var settingsStore: PreferenceStore = .theApps

    /// Stands in for another program working on the course.
    private var otherProgram: StrangerProcess?

    private let year: Int = PlanSharing.schoolYear(on: CalendarDay.today())

    // MARK: - Set up and tear down

    override func setUp() async throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plan-share-sheet-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder.appendingPathComponent("trail"))
        settingsStore = TestDefaults.makeStore()
    }

    override func tearDown() async throws {
        for screen in screens {
            screen.close()
        }
        screens = []
        PlanShareAnnouncer.hears = nil
        otherProgram?.terminate()
        otherProgram = nil
        // The unit host has no Dock tile or menu bar (#633); bringing it
        // forward gave it both.
        if NSApp.activationPolicy() != .accessory {
            NSApp.setActivationPolicy(.accessory)
        }
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: folder)
    }

    // MARK: - Functions

    private static func oneSheet() throws -> [String: Any] {
        return try XCTUnwrap(try PlanSharingTests.share()["oneSheet"] as? [String: Any])
    }

    private static func words() throws -> [String: String] {
        return try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
    }

    private static func choices(of row: [String: Any]) throws -> [PlanSharing.Choice] {
        var found: [PlanSharing.Choice] = []
        for name in try XCTUnwrap(row["choices"] as? [String]) {
            found.append(try XCTUnwrap(PlanSharing.Choice(rawValue: name), name))
        }
        return found
    }

    private var markerURL: URL {
        return PlanSharing.markerURL(courseDirectory: folder.appendingPathComponent("courses/SNC2D"), year: year)
    }

    /// A working folder whose deploy.sh is `script`, with one course in it,
    /// and with a last name saved unless a test says otherwise.
    private func course(launcher script: String, savedLastName: String? = "quillfeather") throws -> Course {
        let launcher: URL = folder.appendingPathComponent("deploy.sh")
        try Data(("#!/bin/bash\n" + script).utf8).write(to: launcher)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: launcher.path)
        let courseDirectory: URL = folder.appendingPathComponent("courses/SNC2D", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseDirectory.appendingPathComponent(".cloudflare_sites"), withIntermediateDirectories: true
        )
        let secrets: URL = folder.appendingPathComponent("courses/.internal", isDirectory: true)
        try FileManager.default.createDirectory(at: secrets, withIntermediateDirectories: true)
        if let savedLastName {
            try Data("{\"teacher_last_name\": \"\(savedLastName)\"}".utf8)
                .write(to: secrets.appendingPathComponent("profile.json"))
        }
        let settings: URL = courseDirectory.appendingPathComponent("course_config.json")
        try Data(#"{"course_code": "SNC2D"}"#.utf8).write(to: settings)
        return Course(
            code: "SNC2D", directoryURL: courseDirectory, configuration: try CourseConfiguration(contentsOf: settings)
        )
    }

    /// Prints the two lists: a quiz in Shared and its answers in Not shared.
    private var printsTheLists: String {
        return """
            echo "PLANTOIR_PLAN_LISTS_BEGIN: \(year) protected:no tick:no ownFiles:4"
            echo 'PLANTOIR_PLAN_LISTS_DOCUMENT: {"place": "u/Quiz.pdf", "name": "Quiz.pdf", "unit": "u", "unitOrder": 0, "folder": "", "kind": "PDF", "answerKey": null, "movable": true, "start": "shared"}'
            echo 'PLANTOIR_PLAN_LISTS_DOCUMENT: {"place": "u/Notes.pdf", "name": "Notes.pdf", "unit": "u", "unitOrder": 0, "folder": "", "kind": "PDF", "answerKey": null, "movable": true, "start": "notShared"}'
            echo "PLANTOIR_PLAN_LISTS_END:"

            """
    }

    /// Asks the lists' question and notes the answer in answers.txt.
    private var asksAboutTheLists: String {
        return """
            echo 'PLANTOIR_QUESTION: unitPlanLists {"protected": false}'
            read -rp "Share these files with anyone who has the address? [y/N]: " yes; echo
            echo "lists $yes" >> answers.txt
            if [ "$yes" != y ]; then echo "Nothing was shared."; exit 0; fi

            """
    }

    /// Sends until a file called "go" appears.
    private let sendsUntilToldToGoOn: String = """
        echo "PLANTOIR_PLAN_STEP: SNC2D sending"
        while [ ! -e go ]; do sleep 0.1; done

        """

    private func answers() -> String {
        return (try? String(contentsOf: folder.appendingPathComponent("answers.txt"), encoding: .utf8)) ?? ""
    }

    /// The real share bar, with a share started from it.
    private func start(
        _ choice: PlanSharing.Choice, warns: Bool, launcher: String, savedLastName: String? = "quillfeather"
    ) throws -> (planRunner: PlanShareRunner, screen: ScreenUnderTest) {
        let course: Course = try course(launcher: launcher, savedLastName: savedLastName)
        let planRunner: PlanShareRunner = PlanShareRunner()
        let screen: ScreenUnderTest = ScreenUnderTest(showing: PlanShareBar(
            course: course, folder: folder, settings: AppSettings(store: settingsStore), planRunner: planRunner
        ))
        screens.append(screen)
        planRunner.start(
            course: course, folder: folder, choice: choice, includeAnswerKeys: false, year: year,
            cloudflareAccountID: "", warns: warns
        )
        XCTAssertEqual(planRunner.runner.isRunning, savedLastName != nil, planRunner.runner.launchProblem ?? "")
        // The bar settles the end of a run only when it has drawn that run,
        // and a launcher here can end at once.
        screen.window.layoutIfNeeded()
        screen.wait("the sheet comes up") { return screen.window.attachedSheet != nil }
        return (planRunner: planRunner, screen: screen)
    }

    private func wait(
        for step: PlanShareSheetStep, of planRunner: PlanShareRunner, on screen: ScreenUnderTest, line: UInt = #line
    ) {
        let isShowing: Bool = screen.wait("the step is \(step), and drawn", line: line) {
            return planRunner.step == step && isDrawn(controlOnlyOn(step), on: screen)
        }
        if !isShowing {
            XCTAssertEqual(planRunner.step, step, "the step it stayed at", line: line)
        }
        // VoiceOver is told of a step before the window's own views are laid
        // out from it; until they are, a key goes to the step before.
        screen.window.attachedSheet?.layoutIfNeeded()
    }

    /// A step too tall for the sheet runs over it at both ends, up into the
    /// room over the title and down into the room under the buttons, and the
    /// sheet does not grow. (The content view's own fitting size is always
    /// nothing here, so it cannot say.)
    private func assertTheStepFits(downTo button: String, on screen: ScreenUnderTest, line: UInt = #line) throws {
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: screen.window.title)
        var sheetFrame: CGRect = CGRect.null
        for element in tree.elements {
            if element.role == "AXSheet" {
                sheetFrame = element.frame
            }
        }
        XCTAssertFalse(sheetFrame.isNull, "no sheet", line: line)
        let title: CGRect = try XCTUnwrap(tree.elements(identifiedAs: "planShareSheetTitle").first, line: line).frame
        let lowest: CGRect = try XCTUnwrap(tree.elements(identifiedAs: button).first, line: line).frame
        XCTAssertGreaterThanOrEqual(title.minY - sheetFrame.minY, 16, "the step runs over the top of the sheet", line: line)
        XCTAssertGreaterThanOrEqual(sheetFrame.maxY - lowest.maxY, 16, "the step runs over the foot of the sheet", line: line)
    }

    /// A control that this step draws and no other step does.
    private func controlOnlyOn(_ step: PlanShareSheetStep) -> String {
        switch step {
        case .lastName:
            return "planShareLastNameContinue"
        case .usernameAndPassword:
            return "planShareCredentialContinue"
        case .working:
            return "taskCancelButton"
        case .credential:
            return "credentialSendButton"
        case .files:
            return "planShareListsShare"
        case .passwordQuestion:
            return "planShareWarningGoAhead"
        case .newPasswordQuestion:
            return "planShareNewPasswordGoAhead"
        case .result:
            return "planShareDone"
        }
    }

    /// Exactly one sheet, the one that opened, and nothing over it.
    private func assertOneSheet(_ sheet: NSWindow?, on screen: ScreenUnderTest, _ what: String, line: UInt = #line) {
        XCTAssertNotNil(sheet, what, line: line)
        XCTAssertTrue(screen.window.attachedSheet === sheet, "\(what): another sheet took its place", line: line)
        XCTAssertNil(sheet?.attachedSheet, "\(what): a sheet is over the sheet", line: line)
    }

    private func press(_ characters: String, code: UInt16, modifiers: NSEvent.ModifierFlags = [], in window: NSWindow?) throws {
        let window: NSWindow = try XCTUnwrap(window)
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: modifiers, timestamp: 0,
            windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters, isARepeat: false, keyCode: code
        ))
        if !window.performKeyEquivalent(with: event) {
            window.sendEvent(event)
        }
    }

    private func pressEscape(on screen: ScreenUnderTest) throws {
        try press("\u{1b}", code: 53, in: screen.window.attachedSheet)
    }

    private func pressReturn(on screen: ScreenUnderTest) throws {
        try press("\r", code: 36, in: screen.window.attachedSheet)
    }

    /// Hands out events as the app's own loop does, so that the app coming to
    /// the front, and a key in the menu bar, arrive while a test waits.
    @discardableResult
    private func runUntil(timeout: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            if let event = NSApp.nextEvent(matching: .any, until: Date(timeIntervalSinceNow: 0.02), inMode: .default, dequeue: true) {
                NSApp.sendEvent(event)
            }
        }
        return condition()
    }

    /// Brings the screen's sheet to the front, as a teacher has it: the menu
    /// bar acts on the window with the keys. Asked the way
    /// `ProgressCancelKeysTests` asks, and skipped where macOS refuses.
    private func bringToTheFront(_ screen: ScreenUnderTest) throws {
        let sheet: NSWindow = try XCTUnwrap(screen.window.attachedSheet)
        NSApp.activate()
        for _ in 1...2 where !NSApp.isActive {
            let opener: Process = Process()
            opener.executableURL = URL(fileURLWithPath: "/usr/bin/open")
            opener.arguments = [Bundle.main.bundleURL.path]
            try? opener.run()
            opener.waitUntilExit()
            runUntil(timeout: 10) { return NSApp.isActive }
        }
        sheet.makeKeyAndOrderFront(nil)
        if !runUntil(timeout: 5, { return NSApp.isActive && sheet.isKeyWindow }) {
            throw XCTSkip("The test host could not be made the active app with its sheet key (a locked screen, or another account using the Mac).")
        }
    }

    private func isDrawn(_ identifier: String, on screen: ScreenUnderTest) -> Bool {
        return AccessibilityTree.firstElement(identifiedAs: identifier, inWindowTitled: screen.window.title) != nil
    }

    /// Whether a control is drawn, and drawn as `enabled` says.
    private func isDrawn(_ identifier: String, enabled: Bool, on screen: ScreenUnderTest) -> Bool {
        let control: AccessibilityTree.Element? = AccessibilityTree.firstElement(
            identifiedAs: identifier, inWindowTitled: screen.window.title
        )
        return control?.enabled == (enabled ? "1" : "0")
    }

    /// Lets a putting back end, once the share bar has seen it begin: its own
    /// Share button is grey again. The bar settles the end of a run only when
    /// it has drawn that run.
    private func letItPutThingsBack(_ planRunner: PlanShareRunner, on screen: ScreenUnderTest) throws {
        screen.wait("things are put back, and the share bar has seen it") {
            return planRunner.stopping == .puttingBack && planRunner.runner.isRunning
                && isDrawn("planShareButton", enabled: false, on: screen)
        }
        try Data().write(to: folder.appendingPathComponent("back"))
    }

    /// The buttons of the alert over the share's sheet, by title.
    private func alertButtons(on screen: ScreenUnderTest) -> [String: NSButton] {
        var found: [String: NSButton] = [:]
        var queue: [NSView] = []
        if let contentView = screen.window.attachedSheet?.attachedSheet?.contentView {
            queue.append(contentView)
        }
        while !queue.isEmpty {
            let view: NSView = queue.removeFirst()
            if let button = view as? NSButton, !button.title.isEmpty {
                found[button.title] = button
            }
            queue.append(contentsOf: view.subviews)
        }
        return found
    }

    /// Another program, a real one, begins to build the course.
    private func anotherProgramTakesTheCourse() throws {
        // A child of the app's own would not count as another program.
        let process: StrangerProcess = try StrangerProcess(seconds: 60)
        otherProgram = process
        let pid: Int32 = process.processIdentifier
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: folder.appendingPathComponent("courses"))
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let taken: String = ProcessLiveness.leaseMomentText(Date().addingTimeInterval(-1))
        let started: String = ProcessLiveness.startTime(ofProcess: pid) ?? ""
        try Data("\(pid)\nsleep\n\(taken)\n\(started)\n".utf8).write(
            to: directory.appendingPathComponent(WorkLeaseFiles.fileName(courseCode: "SNC2D", kind: "build", pid: pid))
        )
    }

    // MARK: - Tests: the step, the title and the words

    /// The step comes from the running share alone.
    func testTheStepIsWorkedOutFromTheRunningShare() {
        typealias Situation = PlanShareSheetStep.Situation
        let cases: [(what: String, situation: Situation, step: PlanShareSheetStep)] = [
            ("nothing asked", Situation(isUnderWay: true), .working),
            ("a line of output came while the files showed", Situation(isUnderWay: true, asksAboutTheFiles: true, isAtThePasswordQuestion: true), .working),
            ("before anything starts", Situation(asksForTheLastName: true), .lastName),
            ("a username", Situation(isUnderWay: true, isAwaitingInput: true, asksForACredential: true, asksForTheUsernameAndPassword: true), .usernameAndPassword),
            ("a line of output came while a username was asked for", Situation(isUnderWay: true, asksForTheUsernameAndPassword: true), .working),
            ("a token", Situation(isUnderWay: true, isAwaitingInput: true, asksForACredential: true), .credential),
            ("the lists", Situation(isUnderWay: true, isAwaitingInput: true, asksAboutTheFiles: true), .files),
            ("after Continue", Situation(isUnderWay: true, isAwaitingInput: true, asksAboutTheFiles: true, isAtThePasswordQuestion: true), .passwordQuestion),
            ("a question with no step", Situation(isUnderWay: true, isAwaitingInput: true), .working),
            ("stopped at a question", Situation(isUnderWay: true, isPuttingBack: true, isAwaitingInput: true, asksAboutTheFiles: true), .working),
            ("ended", Situation(), .result),
            ("ended while it asked", Situation(isAwaitingInput: true, asksAboutTheFiles: true), .result),
            ("a new password waits", Situation(asksAboutTheNewPassword: true), .newPasswordQuestion),
            ("Share Again under way", Situation(isUnderWay: true, asksAboutTheNewPassword: true), .working),
        ]
        for each in cases {
            XCTAssertEqual(PlanShareSheetStep.of(each.situation), each.step, each.what)
        }
    }

    /// oneSheet.titles: by what was pressed, and the same at every step.
    func testTheSheetHasOneTitleByWhatWasPressed() throws {
        let words: [String: String] = try PlanShareSheetTests.words()
        let rows: [[String: Any]] = try XCTUnwrap(try PlanShareSheetTests.oneSheet()["titles"] as? [[String: Any]])
        var seen: Int = 0
        for row in rows {
            let title: String = try XCTUnwrap(words[try XCTUnwrap(row["title"] as? String)])
            for choice in try PlanShareSheetTests.choices(of: row) {
                let planRunner: PlanShareRunner = PlanShareRunner()
                planRunner.year = 2026
                planRunner.choice = choice
                XCTAssertEqual(planRunner.sheetTitle, title.replacingOccurrences(of: "{year}", with: "2026-27"))
                planRunner.isAskingAboutNewPassword = true
                XCTAssertEqual(planRunner.sheetTitle, title.replacingOccurrences(of: "{year}", with: "2026-27"))
                seen += 1
            }
        }
        XCTAssertEqual(seen, PlanSharing.Choice.allCases.count)
    }

    /// oneSheet.failed: what did not happen, by what was pressed.
    func testAFailedRunSaysWhatDidNotHappen() throws {
        let words: [String: String] = try PlanShareSheetTests.words()
        let failed: [String: Any] = try XCTUnwrap(try PlanShareSheetTests.oneSheet()["failed"] as? [String: Any])
        var seen: Int = 0
        for row in try XCTUnwrap(failed["says"] as? [[String: Any]]) {
            let sentence: String = try XCTUnwrap(words[try XCTUnwrap(row["words"] as? String)])
            let wasShared: Bool = try XCTUnwrap(row["alreadyShared"] as? Bool)
            for choice in try PlanShareSheetTests.choices(of: row) {
                XCTAssertEqual(
                    PlanShareOutcome.failure(choice: choice, wasShared: wasShared, output: "❌ Something this app does not know"),
                    .failed(says: sentence, why: nil), choice.rawValue
                )
                seen += 1
            }
        }
        XCTAssertEqual(seen, 12)
    }

    /// Why it did not happen, when Plantoir knows. A share that did reach the
    /// website never says that it was not shared.
    func testAFailedRunSaysWhy() throws {
        let offline: String = " Cloudflare said: <urlopen error [Errno -3] Temporary failure in name resolution>\n"
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .shareOpen, wasShared: false, output: offline),
            .failed(says: "The unit plans were not shared.",
                    why: "Plantoir could not reach Cloudflare. Check that this computer is online, then try again.")
        )
        // What an offline Mac normally prints: the check of the saved token,
        // in words for a section (`deploy.sh`).
        let savedToken: String = """
            ❌ Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.
               The token is still saved. Check that this computer is online, then try again in a few minutes.

            """
        for output in [savedToken, "<urlopen error timed out>\n", "getaddrinfo ENOTFOUND api.cloudflare.com\n"] {
            XCTAssertEqual(
                PlanShareOutcome.failure(choice: .shareOpen, wasShared: false, output: output),
                .failed(says: PlanSharingWording.notShared, why: PlanSharingWording.couldNotReachCloudflare), output
            )
        }
        let refusals: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["refusals"] as? [String: Any])
        let notConfirmed: String = try XCTUnwrap(refusals["notProtectedYet"] as? String)
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .addPassword, wasShared: true, output: "❌ \(notConfirmed)\n"),
            .failed(says: nil, why: notConfirmed)
        )
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .addPassword, wasShared: true, output: "<urlopen error timed out>\n❌ \(notConfirmed)\n"),
            .failed(says: nil, why: notConfirmed), "they did reach Cloudflare"
        )
        let stopFailed: String = try XCTUnwrap(try PlanShareSheetTests.words()["stopFailed"])
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .stop, wasShared: true, output: "❌ \(stopFailed)\n"),
            .failed(says: "The unit plans are still shared.", why: stopFailed)
        )
    }

    /// A refusal the contract has words for is said in them.
    func testARefusedShareSaysWhy() throws {
        let share: [String: Any] = try PlanSharingTests.share()
        let refusals: [String: Any] = try XCTUnwrap(share["refusals"] as? [String: Any])
        for key in ["tooLarge", "noPassword", "listNotShareable", "stillSharing"] {
            let sentence: String = try XCTUnwrap(refusals[key] as? String)
            XCTAssertEqual(
                PlanShareOutcome.failure(choice: .shareOpen, wasShared: false, output: "❌ \(sentence)\n"),
                .failed(says: PlanSharingWording.notShared, why: sentence), key
            )
        }
        let several: String = try XCTUnwrap(refusals["checkFound"] as? String).replacingOccurrences(of: "{n}", with: "4")
        let ofOne: [String: String] = try XCTUnwrap(share["refusalsOfOne"] as? [String: String])
        for sentence in [several, try XCTUnwrap(ofOne["checkFound"])] {
            XCTAssertEqual(
                PlanShareOutcome.failure(choice: .shareAgain, wasShared: true, output: "   • A page\n❌ \(sentence)\n"),
                .failed(says: PlanSharingWording.notSharedAgain, why: sentence)
            )
        }
        // Its sentence points to words above it, which the sheet has not.
        let saidNo: String = try XCTUnwrap(refusals["cloudflareSaidNo"] as? String)
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .shareOpen, wasShared: false, output: "❌ \(saidNo)\n"),
            .failed(says: PlanSharingWording.notShared, why: nil)
        )
    }

    /// A share says "Checking the plans…" until it says something else.
    func testAShareSaysItIsCheckingUntilItSaysMore() {
        XCTAssertEqual(PlanSharing.statusLines(steps: [], isPuttingBack: false, isAShare: true), ["Checking the plans…"])
        XCTAssertEqual(PlanSharing.statusLines(steps: [], isPuttingBack: false, isAShare: false), [])
        XCTAssertEqual(
            PlanSharing.statusLines(steps: [.sending], isPuttingBack: false, isAShare: true), [PlanSharingWording.sendingThePlans]
        )
    }

    // MARK: - Tests: the sheet, from the real share bar

    /// One sheet from the press to the end, through every question there is,
    /// and Back loses nothing the teacher did.
    func testOneSheetFromThePressToTheEnd() throws {
        let launcher: String = """
            echo 'PLANTOIR_QUESTION: unitPlanUsername {"course": "SNC2D"}'
            IFS= read -rsp "Choose a username for these unit plans: " username; echo
            echo 'PLANTOIR_QUESTION: unitPlanPassword {"course": "SNC2D"}'
            IFS= read -rsp "Choose a password for these unit plans: " password; echo
            echo "given $username $password" >> answers.txt

            """ + printsTheLists + asksAboutTheLists + sendsUntilToldToGoOn + """
            echo '{"name": "x", "address": "https://x.pages.dev/", "state": "shared", "asked": "open"}' > "\(markerURL.path)"
            exit 0
            """
        let opened = try start(.shareOpen, warns: true, launcher: launcher)
        let planRunner: PlanShareRunner = opened.planRunner
        let screen: ScreenUnderTest = opened.screen
        let sheet: NSWindow? = screen.window.attachedSheet
        assertOneSheet(sheet, on: screen, "working")
        let size: CGSize = try XCTUnwrap(sheet).frame.size
        XCTAssertGreaterThanOrEqual(size.width, 900, "a share is the tables' size from its start")

        wait(for: .usernameAndPassword, of: planRunner, on: screen)
        assertOneSheet(sheet, on: screen, "the username and password")
        XCTAssertEqual(try XCTUnwrap(sheet).frame.size, size, "the sheet changed size")
        XCTAssertTrue(isDrawn("planShareUsernameField", on: screen))
        let shown: String = AccessibilityTree(ofWindowTitled: screen.window.title).described()
        XCTAssertTrue(shown.contains(PlanShareAnswersWording.usernameNote), "the line under Username is there from the start")
        XCTAssertTrue(shown.contains(PlanShareAnswersWording.passwordNote))
        XCTAssertTrue(isDrawn("planSharePasswordField", on: screen), "the password is a question of its own")
        screen.wait("Continue is grey") { return isDrawn("planShareCredentialContinue", enabled: false, on: screen) }
        planRunner.typedUsername = "science"
        planRunner.typedPassword = "seven77"
        // Both boxes are drawn from what is typed, in one drawing with Continue.
        screen.wait("what is typed is drawn") {
            let boxes: [AccessibilityTree.Element] = AccessibilityTree(ofWindowTitled: screen.window.title)
                .elements(identifiedAs: "planShareUsernameField")
            return boxes.first?.value == "science"
        }
        XCTAssertTrue(isDrawn("planShareCredentialContinue", enabled: false, on: screen), "a password of seven")
        planRunner.typedPassword = " quiet river 9 "
        screen.wait("Continue may be pressed") { return isDrawn("planShareCredentialContinue", enabled: true, on: screen) }
        screen.press("planShareCredentialContinue")

        wait(for: .files, of: planRunner, on: screen)
        XCTAssertEqual(answers(), "given science  quiet river 9 \n")
        assertOneSheet(sheet, on: screen, "the files")
        XCTAssertEqual(try XCTUnwrap(sheet).frame.size, size, "the sheet changed size between its steps")
        try assertTheStepFits(downTo: "planShareListsShare", on: screen)
        let tables: PlanShareTablesModel = try XCTUnwrap(planRunner.runner.planShareTables)
        tables.selection[.notShared] = ["u/Notes.pdf"]
        screen.wait("the file can be moved") { return isDrawn("planShareMoveToShared", enabled: true, on: screen) }
        screen.press("planShareMoveToShared")
        XCTAssertEqual(tables.places["u/Notes.pdf"], .shared)
        tables.query = "quiz"
        screen.press("planShareListsShare")
        wait(for: .passwordQuestion, of: planRunner, on: screen)
        // Return shares nothing (#973), and by then a sheet over this one would
        // be up.
        try pressReturn(on: screen)
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.3))
        XCTAssertEqual(planRunner.step, .passwordQuestion, "Return shared the plans")
        assertOneSheet(sheet, on: screen, "the question about a password")
        XCTAssertFalse(answers().contains("lists"), "Continue shared the plans")
        screen.press("planShareWarningBack")
        wait(for: .files, of: planRunner, on: screen)
        XCTAssertTrue(planRunner.runner.planShareTables === tables)
        XCTAssertEqual(tables.places["u/Notes.pdf"], .shared, "Back lost a move")
        XCTAssertEqual(tables.query, "quiz", "Back lost the search")
        screen.press("planShareListsShare")
        wait(for: .passwordQuestion, of: planRunner, on: screen)
        screen.press("planShareWarningGoAhead")

        screen.wait("the plans are sent") { return planRunner.statusLines == [PlanSharingWording.sendingThePlans] }
        XCTAssertEqual(planRunner.step, .working)
        assertOneSheet(sheet, on: screen, "sending")
        XCTAssertEqual(answers(), "given science  quiet river 9 \nlists y\n")
        XCTAssertEqual(PlanSharing.rememberedChoices(markerURL: markerURL), ["u/Notes.pdf": "shared"], "the move was not written before the yes")
        try Data().write(to: folder.appendingPathComponent("go"))
        wait(for: .result, of: planRunner, on: screen)
        assertOneSheet(sheet, on: screen, "the result")
        XCTAssertEqual(planRunner.outcome, .done)
        XCTAssertEqual(planRunner.sharedAddress, "https://x.pages.dev/")
        try pressEscape(on: screen)
        screen.wait("the sheet closes") { return screen.window.attachedSheet == nil }
        XCTAssertFalse(planRunner.isShowingSheet)
    }

    /// Escape and Command-Period end the whole share on every step that asks
    /// something, the question about a password included, and share nothing.
    func testEscapeCancelsTheWholeShareOnEveryStep() throws {
        try checkThatCancelEndsTheShare { (screen: ScreenUnderTest) in
            try self.pressEscape(on: screen)
        }
    }

    func testCommandPeriodCancelsTheWholeShareOnEveryStep() throws {
        try checkThatCancelEndsTheShare { (screen: ScreenUnderTest) in
            try self.press(".", code: 47, modifiers: .command, in: screen.window.attachedSheet)
        }
    }

    private func checkThatCancelEndsTheShare(pressing pressCancel: (ScreenUnderTest) throws -> Void) throws {
        let username: String = """
            echo 'PLANTOIR_QUESTION: unitPlanUsername {"course": "SNC2D"}'
            IFS= read -rsp "Choose a username for these unit plans: " username; echo
            echo "username $username" >> answers.txt
            exit 1
            """
        for step in [PlanShareSheetStep.usernameAndPassword, .files, .passwordQuestion] {
            try? FileManager.default.removeItem(at: folder.appendingPathComponent("answers.txt"))
            let launcher: String = step == .usernameAndPassword ? username : printsTheLists + asksAboutTheLists + "exit 1"
            let opened = try start(.shareOpen, warns: step == .passwordQuestion, launcher: launcher)
            wait(for: step == .usernameAndPassword ? .usernameAndPassword : .files, of: opened.planRunner, on: opened.screen)
            if step == .passwordQuestion {
                // Continue is the default here: it shares nothing.
                try pressReturn(on: opened.screen)
                wait(for: .passwordQuestion, of: opened.planRunner, on: opened.screen)
            }
            try pressCancel(opened.screen)
            opened.screen.wait("\(step): the sheet closes") { return opened.screen.window.attachedSheet == nil }
            opened.screen.wait("\(step): the share ends") { return !opened.planRunner.runner.isRunning }
            XCTAssertFalse(opened.planRunner.isShowingSheet, "\(step)")
            XCTAssertEqual(answers(), step == .usernameAndPassword ? "" : "lists n\n", "\(step)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: markerURL.path), "\(step): a marker was left")
            XCTAssertTrue(PlanShareRunner.sharesUnderWay.isEmpty, "\(step): the course is still held")
        }
    }

    /// The last name comes first, on the same sheet, before the launcher runs;
    /// Escape on it closes the sheet and nothing has started.
    func testTheLastNameIsAskedForBeforeAnythingStarts() throws {
        let launcher: String = """
            echo ran >> answers.txt
            echo 'PLANTOIR_QUESTION: teacherSurname {}'
            read -rp "First time setup... what is your last name? (letters only): " name
            echo "name $name" >> answers.txt
            exit 0
            """
        let cancelled = try start(.shareOpen, warns: false, launcher: launcher, savedLastName: nil)
        wait(for: .lastName, of: cancelled.planRunner, on: cancelled.screen)
        cancelled.screen.wait("Continue is grey") {
            return isDrawn("planShareLastNameContinue", enabled: false, on: cancelled.screen)
        }
        try pressEscape(on: cancelled.screen)
        cancelled.screen.wait("the sheet closes") { return cancelled.screen.window.attachedSheet == nil }
        XCTAssertFalse(cancelled.planRunner.isShowingSheet)
        XCTAssertEqual(answers(), "", "the launcher ran")

        let opened = try start(.shareOpen, warns: false, launcher: launcher, savedLastName: nil)
        let sheet: NSWindow? = opened.screen.window.attachedSheet
        wait(for: .lastName, of: opened.planRunner, on: opened.screen)
        let size: CGSize = try XCTUnwrap(sheet).frame.size
        opened.planRunner.typedLastName = "Quillfeather"
        opened.screen.wait("Continue may be pressed") {
            return isDrawn("planShareLastNameContinue", enabled: true, on: opened.screen)
        }
        try pressReturn(on: opened.screen)
        wait(for: .result, of: opened.planRunner, on: opened.screen)
        assertOneSheet(sheet, on: opened.screen, "the result")
        XCTAssertEqual(try XCTUnwrap(sheet).frame.size, size, "the sheet changed size")
        XCTAssertEqual(answers(), "ran\nname Quillfeather\n")
    }

    /// The two boxes and the longest thing said under them fit the smaller
    /// sheet a Change Password has.
    func testTheTwoBoxesFitTheSheetOfAChangePassword() throws {
        let opened = try start(.changePassword, warns: false, launcher: """
            echo 'PLANTOIR_QUESTION: unitPlanUsername {"course": "SNC2D"}'
            IFS= read -rsp "Choose a username for these unit plans: " username; echo
            exit 1
            """)
        let screen: ScreenUnderTest = opened.screen
        let size: CGSize = try XCTUnwrap(screen.window.attachedSheet).frame.size
        wait(for: .usernameAndPassword, of: opened.planRunner, on: screen)
        opened.planRunner.typedPassword = "invented-pass\u{2028}word"
        let said: String = PlanPasswordCheck.lineBreakWords[1]
        screen.wait("what is wrong with the password") {
            return AccessibilityTree(ofWindowTitled: screen.window.title).described().contains(said)
        }
        XCTAssertFalse(
            AccessibilityTree(ofWindowTitled: screen.window.title).described().contains(PlanShareAnswersWording.passwordNote),
            "its words take the note's place"
        )
        try assertTheStepFits(downTo: "planShareCredentialContinue", on: screen)
        XCTAssertEqual(try XCTUnwrap(screen.window.attachedSheet).frame.size, size, "the sheet grew to fit the step")
        try pressEscape(on: screen)
        screen.wait("the sheet closes") { return screen.window.attachedSheet == nil }
        screen.wait("the run ends") { return !opened.planRunner.runner.isRunning }
    }

    /// With no question to follow, the button is Share and takes no Return;
    /// with one, it is Continue.
    func testTheFilesButtonIsShareOnlyWhenItShares() throws {
        for warns in [false, true] {
            let opened = try start(.shareAgain, warns: warns, launcher: printsTheLists + asksAboutTheLists + sendsUntilToldToGoOn)
            wait(for: .files, of: opened.planRunner, on: opened.screen)
            let button: AccessibilityTree.Element = try XCTUnwrap(
                AccessibilityTree(ofWindowTitled: opened.screen.window.title).elements(identifiedAs: "planShareListsShare").first
            )
            XCTAssertEqual(button.title + button.label, warns ? "Continue" : "Share")
            try pressReturn(on: opened.screen)
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.4))
            XCTAssertEqual(opened.planRunner.step, warns ? .passwordQuestion : .files, "Return")
            XCTAssertEqual(answers(), "", "Return shared the plans")
            try pressEscape(on: opened.screen)
            opened.screen.wait("the share ends") { return !opened.planRunner.runner.isRunning }
            try? FileManager.default.removeItem(at: folder.appendingPathComponent("answers.txt"))
        }
    }

    /// A share that fails says so, and Try Again starts the same share in the
    /// same sheet with the teacher's moves kept.
    func testTryAgainKeepsTheChoicesInTheSameSheet() throws {
        let launcher: String = printsTheLists + asksAboutTheLists + """
            rm -f "\(markerURL.path)"
            echo " Cloudflare said: <urlopen error [Errno -3] Temporary failure in name resolution>"
            exit 1
            """
        let opened = try start(.shareOpen, warns: true, launcher: launcher)
        let planRunner: PlanShareRunner = opened.planRunner
        let screen: ScreenUnderTest = opened.screen
        let sheet: NSWindow? = screen.window.attachedSheet
        wait(for: .files, of: planRunner, on: screen)
        try XCTUnwrap(planRunner.runner.planShareTables).move(["u/Quiz.pdf"], to: .notShared)
        screen.press("planShareListsShare")
        wait(for: .passwordQuestion, of: planRunner, on: screen)
        screen.press("planShareWarningGoAhead")
        wait(for: .result, of: planRunner, on: screen)
        assertOneSheet(sheet, on: screen, "the failure")
        XCTAssertEqual(
            planRunner.outcome,
            .failed(says: PlanSharingWording.notShared, why: PlanSharingWording.couldNotReachCloudflare)
        )
        try pressReturn(on: screen)
        wait(for: .files, of: planRunner, on: screen)
        assertOneSheet(sheet, on: screen, "Try Again")
        XCTAssertEqual(planRunner.choice, .shareOpen)
        XCTAssertEqual(planRunner.runner.planShareTables?.places["u/Quiz.pdf"], .notShared, "Try Again lost a move")
        XCTAssertTrue(planRunner.runner.planShareWarns, "Try Again forgot that the share is open to anyone")
        try pressEscape(on: screen)
        screen.wait("the share ends") { return !planRunner.runner.isRunning }
    }

    /// A file that is too large is the reason, with the details closed; what
    /// needs fixing is listed in the details, so those open.
    func testTheSheetSaysWhyTheShareWasRefused() throws {
        let cases: [(prints: String, marker: String, why: String, details: String)] = [
            (PlanSharingWording.tooLarge, "tooLarge", PlanSharingWording.tooLarge, "Show Details"),
            (PlanSharingWording.checkFoundOne, "checkFound 1", PlanSharingWording.checkFoundOne, "Hide Details"),
        ]
        for each in cases {
            let opened = try start(.shareOpen, warns: true, launcher: """
                echo "   • Unit 1: a page"
                echo "❌ \(each.prints)"
                echo "PLANTOIR_PLAN_REFUSED: SNC2D \(each.marker)"
                exit 1
                """)
            wait(for: .result, of: opened.planRunner, on: opened.screen)
            XCTAssertEqual(opened.planRunner.outcome, .failed(says: PlanSharingWording.notShared, why: each.why))
            XCTAssertTrue(isDrawn("planShareFailureWhy", on: opened.screen), each.marker)
            // The details open once the step has appeared, so closed ones prove
            // little by themselves: what opens them is asked for as well.
            XCTAssertEqual(opened.planRunner.theDetailsListWhatToFix, each.details == "Hide Details", each.marker)
            opened.screen.wait("\(each.marker): \(each.details)") {
                let button: AccessibilityTree.Element? = AccessibilityTree.firstElement(
                    identifiedAs: "taskDetailsDisclosure", inWindowTitled: opened.screen.window.title
                )
                return ((button?.title ?? "") + (button?.label ?? "")).contains(each.details)
            }
            opened.planRunner.closeTheSheet()
            opened.screen.wait("the sheet closes") { return opened.screen.window.attachedSheet == nil }
        }
    }

    /// Ruling 269.5: with no known cause the sheet says what did not happen,
    /// then the contract's two lines, and the details stay closed, whatever
    /// was pressed.
    func testAFailureWithNoKnownCauseSaysWhatToDoAndKeepsTheDetailsClosed() throws {
        let failed: [String: Any] = try XCTUnwrap(try PlanShareSheetTests.oneSheet()["failed"] as? [String: Any])
        let noKnownCause: [String: Any] = try XCTUnwrap(failed["noKnownCause"] as? [String: Any])
        XCTAssertEqual(noKnownCause["words"] as? [String], ["tryAgainAdvice", "reportIfItHappensAgain"])
        let words: [String: String] = try PlanShareSheetTests.words()
        let lines: [(identifier: String, words: String)] = [
            ("planShareFailureTryAgain", try XCTUnwrap(words["tryAgainAdvice"])),
            ("planShareFailureReport", try XCTUnwrap(words["reportIfItHappensAgain"])),
        ]
        let choices: [PlanSharing.Choice] = [.shareOpen, .shareAgain, .changePassword, .stop]
        for choice in choices {
            let opened = try start(choice, warns: false, launcher: """
                echo "Unexpected answer (code 8000013)"
                exit 1
                """)
            wait(for: .result, of: opened.planRunner, on: opened.screen)
            guard case .failed(let says, let why) = opened.planRunner.outcome else {
                XCTFail("\(choice): \(opened.planRunner.outcome)")
                continue
            }
            XCTAssertNotNil(says, choice.rawValue)
            XCTAssertNil(why, choice.rawValue)
            // The details would open once the step has appeared.
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.4))
            for line in lines {
                let drawn: AccessibilityTree.Element? = AccessibilityTree.firstElement(
                    identifiedAs: line.identifier, inWindowTitled: opened.screen.window.title
                )
                XCTAssertTrue(
                    drawn?.value == line.words || drawn?.names.contains(line.words) == true,
                    "\(choice): \(line.identifier) says \(String(describing: drawn))"
                )
            }
            let button: AccessibilityTree.Element? = AccessibilityTree.firstElement(
                identifiedAs: "taskDetailsDisclosure", inWindowTitled: opened.screen.window.title
            )
            XCTAssertTrue(((button?.title ?? "") + (button?.label ?? "")).contains("Show Details"), choice.rawValue)
            opened.planRunner.closeTheSheet()
            opened.screen.wait("the sheet closes") { return opened.screen.window.attachedSheet == nil }
        }
    }

    /// The two lines are only for a failure Plantoir cannot explain.
    func testAKnownCauseIsSaidAlone() throws {
        let opened = try start(.shareOpen, warns: false, launcher: """
            echo "getaddrinfo ENOTFOUND api.cloudflare.com"
            exit 1
            """)
        wait(for: .result, of: opened.planRunner, on: opened.screen)
        XCTAssertTrue(isDrawn("planShareFailureWhy", on: opened.screen))
        XCTAssertFalse(isDrawn("planShareFailureTryAgain", on: opened.screen))
        XCTAssertFalse(isDrawn("planShareFailureReport", on: opened.screen))
    }

    /// Ruling 269.4: under the sheet's title, which is `.headline`, the
    /// question is bold and a little smaller, and the sentence under it is the
    /// question's size. Measured by width, so a text style that changes nothing
    /// on screen would not pass.
    func testTheQuestionIsALittleSmallerThanTheTitle() {
        let question: String = PlanSharingWording.crawlerWarningTitle
        let asked: CGFloat = width(of: PlanShareStepHeading(question: question, explanation: "", identifier: "measured"))
        XCTAssertLessThan(asked, width(of: Text(question).font(.headline)), "the question is as large as the title")
        XCTAssertGreaterThan(asked, width(of: Text(question).font(.callout)), "the question is not bold")
        XCTAssertEqual(asked, width(of: Text(question).font(.callout.bold())), accuracy: 0.5)

        let sentence: String = PlanSharingWording.crawlerWarningMessage
        XCTAssertEqual(
            width(of: PlanShareStepHeading(question: "?", explanation: sentence, identifier: "measured")),
            width(of: Text(sentence).font(.callout)), accuracy: 0.5, "the sentence is not the question's size"
        )
        XCTAssertLessThan(width(of: Text(sentence).font(.callout)), width(of: Text(sentence)), "the measure tells no sizes apart")
    }

    /// The width a view asks for.
    private func width(of view: some View) -> CGFloat {
        let host: NSHostingView = NSHostingView(rootView: AnyView(view))
        host.layoutSubtreeIfNeeded()
        return host.fittingSize.width
    }

    /// A Stop Sharing, a Change Password or a share that was cancelled closes
    /// its sheet, which neither draws nor says "Done" as it goes.
    func testACancelledRunNeverSaysDone() throws {
        let cases: [(choice: PlanSharing.Choice, step: String)] = [
            (.stop, ""), (.stop, "handedOver"), (.changePassword, "handedOver"), (.shareAgain, "sending"),
        ]
        for each in cases {
            let what: String = "\(each.choice) \(each.step)"
            var said: [String] = []
            PlanShareAnnouncer.hears = { (sentence: String) in
                said.append(sentence)
            }
            let opened = try start(each.choice, warns: false, launcher: """
                case " $* " in
                  *" --put-back "*) while [ ! -e back ]; do sleep 0.1; done; exit 0 ;;
                esac
                if [ -n "\(each.step)" ]; then echo "PLANTOIR_PLAN_STEP: SNC2D \(each.step)"; fi
                echo READY
                trap 'exit 130' INT
                read -r _
                exit 1
                """)
            opened.screen.wait("\(what): it runs") { return opened.planRunner.runner.transcript.lines.contains("READY") }
            try? FileManager.default.removeItem(at: folder.appendingPathComponent("back"))
            var drewDone: Bool = false
            opened.planRunner.cancel()
            if !each.step.isEmpty {
                try letItPutThingsBack(opened.planRunner, on: opened.screen)
            }
            opened.screen.wait("\(what): the sheet closes") {
                if isDrawn("planShareIsDone", on: opened.screen) || isDrawn("planShareDone", on: opened.screen) {
                    drewDone = true
                }
                return opened.screen.window.attachedSheet == nil
            }
            XCTAssertFalse(opened.planRunner.isShowingSheet, what)
            XCTAssertEqual(opened.planRunner.outcome, .nothingToTell, what)
            XCTAssertNil(opened.planRunner.sharedAddress, what)
            XCTAssertFalse(drewDone, "\(what): the closing sheet drew Done")
            XCTAssertFalse(said.contains(PlanShareResultStep.done), "\(what): VoiceOver was told Done")
        }
    }

    /// Not Now, after a Change Password, closes the sheet, and VoiceOver
    /// hears nothing more of it.
    func testNotNowClosesTheSheetWithoutAWord() throws {
        var said: [String] = []
        PlanShareAnnouncer.hears = { (sentence: String) in
            said.append(sentence)
        }
        let opened = try start(.changePassword, warns: false, launcher: """
            echo "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D \(year) waiting"
            exit 0
            """)
        wait(for: .newPasswordQuestion, of: opened.planRunner, on: opened.screen)
        opened.screen.wait("VoiceOver is told the question") { return !said.isEmpty }
        XCTAssertEqual(said, [PlanSharingWording.newPasswordSavedTitle])
        opened.screen.press("planShareNewPasswordCancel")
        opened.screen.wait("the sheet closes") { return opened.screen.window.attachedSheet == nil }
        XCTAssertFalse(opened.planRunner.isShowingSheet)
        XCTAssertEqual(said, [PlanSharingWording.newPasswordSavedTitle])
    }

    /// A Stop Sharing that ran to its end still says "Done".
    func testAFinishedStopSharingSaysDone() throws {
        var said: [String] = []
        PlanShareAnnouncer.hears = { (sentence: String) in
            said.append(sentence)
        }
        let opened = try start(.stop, warns: false, launcher: "exit 0")
        wait(for: .result, of: opened.planRunner, on: opened.screen)
        XCTAssertEqual(opened.planRunner.outcome, .done)
        XCTAssertTrue(isDrawn("planShareIsDone", on: opened.screen))
        opened.screen.wait("VoiceOver is told Done") { return said.contains(PlanShareResultStep.done) }
    }

    /// "Stop this share?": Cancel lets the share go on; Stop Share ends it and
    /// puts everything back.
    func testStopShareStopsTheShareAndCancelLetsItGoOn() throws {
        let opened = try start(.shareAgain, warns: false, launcher: """
            echo "$*" >> answers.txt
            case " $* " in
              *" --put-back "*) while [ ! -e back ]; do sleep 0.1; done; exit 0 ;;
            esac
            echo "PLANTOIR_PLAN_STEP: SNC2D sending"
            trap 'exit 130' INT
            read -r _
            exit 1
            """)
        let planRunner: PlanShareRunner = opened.planRunner
        let screen: ScreenUnderTest = opened.screen
        screen.wait("the plans are sent") { return planRunner.runner.planShareSteps.contains(.sending) }
        for button in [ShareStopWording.cancelButton, ShareStopWording.stopButton] {
            screen.press("taskCancelButton")
            screen.wait("\(button) is asked") { return alertButtons(on: screen)[button] != nil }
            XCTAssertEqual(planRunner.stopping, .no, "Cancel stopped the share without asking")
            alertButtons(on: screen)[button]?.performClick(nil)
            if button == ShareStopWording.cancelButton {
                screen.wait("the question goes") { return screen.window.attachedSheet?.attachedSheet == nil }
                XCTAssertTrue(planRunner.runner.isRunning, "Cancel in the question stopped the share")
                XCTAssertEqual(planRunner.stopping, .no)
            }
        }
        try letItPutThingsBack(planRunner, on: screen)
        screen.wait("the sheet closes") { return screen.window.attachedSheet == nil }
        XCTAssertFalse(planRunner.runner.isRunning)
        XCTAssertTrue(answers().contains("--put-back --cancelled"), answers())
    }

    /// With the question turned off in the settings the bar was given, Cancel
    /// stops the share at once.
    func testCancelAsksNothingWhenTheGivenSettingsSaySo() throws {
        TestDefaults.open(settingsStore).set(false, forKey: AppSettings.asksBeforeStoppingAShareKey)
        let opened = try start(.shareAgain, warns: false, launcher: """
            echo "$*" >> answers.txt
            case " $* " in
              *" --put-back "*) while [ ! -e back ]; do sleep 0.1; done; exit 0 ;;
            esac
            echo "PLANTOIR_PLAN_STEP: SNC2D sending"
            trap 'exit 130' INT
            read -r _
            exit 1
            """)
        opened.screen.wait("the plans are sent") {
            return opened.planRunner.runner.planShareSteps.contains(.sending)
        }
        opened.screen.press("taskCancelButton")
        XCTAssertNotEqual(opened.planRunner.stopping, .no, "Cancel asked, or did nothing")
        try letItPutThingsBack(opened.planRunner, on: opened.screen)
        opened.screen.wait("the sheet closes") { return opened.screen.window.attachedSheet == nil }
    }

    /// Try Again, or Share Again after a Change Password, while another
    /// program has the course: the sheet says that, and only that.
    func testABusyCourseIsSaidInTheSheet() throws {
        let opened = try start(.changePassword, warns: false, launcher: """
            echo "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D \(year) waiting"
            exit 0
            """)
        let planRunner: PlanShareRunner = opened.planRunner
        wait(for: .newPasswordQuestion, of: planRunner, on: opened.screen)
        try anotherProgramTakesTheCourse()
        planRunner.shareAgain()
        wait(for: .result, of: planRunner, on: opened.screen)
        XCTAssertEqual(planRunner.outcome, .failed(says: nil, why: PlanSharingWording.courseBusy), "the password was changed")
        XCTAssertEqual(planRunner.choice, .shareAgain, "Try Again would change the password again")
        XCTAssertTrue(isDrawn("planShareFailureWhy", on: opened.screen))
        XCTAssertFalse(isDrawn("planShareFailure", on: opened.screen))

        // The same over an ending with a notice of its own, which shows until
        // something could not start.
        planRunner.couldNotStart = nil
        planRunner.stopping = .notPutBack
        opened.screen.wait("the ending's own notice") { return isDrawn("planShareNotPutBack", on: opened.screen) }
        planRunner.couldNotStart = PlanSharingWording.courseBusy
        opened.screen.wait("why nothing started, over the old notice") { return isDrawn("planShareFailureWhy", on: opened.screen) }
        XCTAssertFalse(isDrawn("planShareNotPutBack", on: opened.screen))
        planRunner.stopping = .no
    }

    /// Plans shared before say that they are still there.
    func testAnUpdateThatFailsSaysThePlansAreStillThere() async throws {
        let course: Course = try course(launcher: "exit 1")
        try Data(#"{"name": "x", "address": "https://x.pages.dev/", "state": "shared", "asked": "open"}"#.utf8).write(to: markerURL)
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.start(
            course: course, folder: folder, choice: .shareAgain, includeAnswerKeys: false, year: year, cloudflareAccountID: ""
        )
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.outcome, .failed(says: PlanSharingWording.notSharedAgain, why: nil))
    }

    /// Moves that cannot be written are never a share, and never "Done".
    func testAShareThatCouldNotKeepTheMovesIsNotDone() throws {
        let opened = try start(.shareAgain, warns: false, launcher: printsTheLists + asksAboutTheLists + "exit 0")
        wait(for: .files, of: opened.planRunner, on: opened.screen)
        opened.planRunner.runner.planShareCourseDirectory = nil
        opened.screen.press("planShareListsShare")
        wait(for: .result, of: opened.planRunner, on: opened.screen)
        XCTAssertEqual(answers(), "lists n\n")
        XCTAssertEqual(opened.planRunner.outcome, .failed(says: PlanSharingWording.notShared, why: nil))
    }

    /// A share first puts back one stopped earlier, and then asks: the files
    /// show, though its last word was that it puts things back.
    func testTheFilesShowAfterAnEarlierShareWasPutBack() throws {
        let opened = try start(
            .shareAgain, warns: false,
            launcher: "echo 'PLANTOIR_PLAN_STEP: SNC2D puttingBack'\n" + printsTheLists + asksAboutTheLists
        )
        wait(for: .files, of: opened.planRunner, on: opened.screen)
        try pressEscape(on: opened.screen)
        opened.screen.wait("the share ends") { return !opened.planRunner.runner.isRunning }
    }

    /// After a Change Password the question is a step of the same sheet, and
    /// Share Again goes on in it.
    func testTheNewPasswordQuestionIsAStepOfTheSameSheet() throws {
        let launcher: String = """
            case " $* " in
              *" --change-password "*) echo "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D \(year) waiting"; exit 0 ;;
            esac

            """ + printsTheLists + asksAboutTheLists
        let opened = try start(.changePassword, warns: false, launcher: launcher)
        let sheet: NSWindow? = opened.screen.window.attachedSheet
        wait(for: .newPasswordQuestion, of: opened.planRunner, on: opened.screen)
        assertOneSheet(sheet, on: opened.screen, "after Change Password")
        try pressReturn(on: opened.screen)
        wait(for: .files, of: opened.planRunner, on: opened.screen)
        assertOneSheet(sheet, on: opened.screen, "Share Again")
        opened.screen.wait("the sheet grows for the tables") { return (sheet?.frame.width ?? 0) >= 900 }
        try pressEscape(on: opened.screen)
        opened.screen.wait("the share ends") { return !opened.planRunner.runner.isRunning }
    }

    // MARK: - Tests: the Edit menu

    /// An item of the Edit menu, asked for as an opening menu is: SwiftUI fills
    /// a menu in as it is told that it needs an update (`MenuBarTreeTests`).
    private func editItem(titled title: String, inFind: Bool = false) throws -> NSMenuItem {
        var menu: NSMenu = try XCTUnwrap(NSApp.mainMenu?.item(withTitle: "Edit")?.submenu)
        menu.delegate?.menuNeedsUpdate?(menu)
        menu.update()
        if inFind {
            menu = try XCTUnwrap(menu.item(withTitle: "Find")?.submenu, "no Edit ▸ Find")
            menu.delegate?.menuNeedsUpdate?(menu)
            menu.update()
        }
        return try XCTUnwrap(menu.item(withTitle: title), title)
    }

    /// Edit ▸ Find ▸ Find… and Edit's two moves, with their keys, act on the
    /// files in front and are grey everywhere else.
    func testTheEditMenuFindsAndMovesOnlyWhileTheFilesAreInFront() throws {
        // It takes the front from whoever is at the Mac, so it runs only when
        // asked, as `ProgressCancelKeysTests` does.
        if ProcessInfo.processInfo.environment["PLANTOIR_KEY_TESTS"] != "1" {
            throw XCTSkip("Takes the front to press real keys; set PLANTOIR_KEY_TESTS=1 (TEST_RUNNER_PLANTOIR_KEY_TESTS=1 for xcodebuild) on a Mac nobody is using.")
        }
        XCTAssertFalse(try editItem(titled: "Find…", inFind: true).isEnabled)
        XCTAssertFalse(try editItem(titled: "Move to Shared").isEnabled)
        let opened = try start(.shareAgain, warns: false, launcher: printsTheLists + asksAboutTheLists)
        wait(for: .files, of: opened.planRunner, on: opened.screen)
        try bringToTheFront(opened.screen)
        let sheet: NSWindow = try XCTUnwrap(opened.screen.window.attachedSheet)
        let tables: PlanShareTablesModel = try XCTUnwrap(opened.planRunner.runner.planShareTables)
        opened.screen.wait("the files are in front") { return PlanShareFilesInFront.shared.tables === tables }
        opened.screen.wait("Find… can be chosen") { return (try? editItem(titled: "Find…", inFind: true).isEnabled) == true }
        XCTAssertFalse(try editItem(titled: "Move to Shared").isEnabled, "nothing is selected")

        let find: NSMenuItem = try editItem(titled: "Find…", inFind: true)
        XCTAssertEqual(find.keyEquivalent, "f")
        XCTAssertEqual(find.keyEquivalentModifierMask, .command)
        sheet.makeFirstResponder(nil)
        XCTAssertFalse(KeyWindowTextEditing.isEditingText(in: sheet))
        try pressInTheMenu("f", code: 3, modifiers: .command, in: sheet)
        XCTAssertTrue(KeyWindowTextEditing.isEditingText(in: sheet), "⌘F did not reach the search field")

        tables.selection[.shared] = ["u/Quiz.pdf"]
        opened.screen.wait("Move to Not Shared can be chosen") {
            return (try? editItem(titled: "Move to Not Shared").isEnabled) == true
        }
        XCTAssertFalse(try editItem(titled: "Move to Shared").isEnabled, "the file is already shared")
        let right: String = String(Character(UnicodeScalar(UInt16(NSRightArrowFunctionKey)) ?? " "))
        let left: String = String(Character(UnicodeScalar(UInt16(NSLeftArrowFunctionKey)) ?? " "))
        XCTAssertEqual(try editItem(titled: "Move to Not Shared").keyEquivalent, right)
        XCTAssertEqual(try editItem(titled: "Move to Not Shared").keyEquivalentModifierMask, [.option, .command])
        XCTAssertEqual(try editItem(titled: "Move to Shared").keyEquivalent, left)
        // The old keys are the system's own, and move nothing.
        try pressInTheMenu(right, code: 124, modifiers: [.command, .function, .numericPad], in: sheet)
        XCTAssertEqual(tables.places["u/Quiz.pdf"], .shared, "Command-Right Arrow moved a file")
        try pressInTheMenu(right, code: 124, modifiers: [.option, .command, .function, .numericPad], in: sheet)
        XCTAssertEqual(tables.places["u/Quiz.pdf"], .notShared, "Option-Command-Right Arrow moved nothing")

        try pressEscape(on: opened.screen)
        opened.screen.wait("the sheet closes") { return opened.screen.window.attachedSheet == nil }
        opened.screen.wait("Find… is grey again") { return (try? editItem(titled: "Find…", inFind: true).isEnabled) == false }
        opened.screen.wait("the share ends") { return !opened.planRunner.runner.isRunning }
    }

    /// The menu acts on the files that came to the front last, and files that
    /// already lost the front take nothing away.
    func testTheEditMenuActsOnTheFilesInFront() {
        var lists: PlanShareLists = PlanShareLists()
        lists.documents = [PlanShareDocument(
            place: "u/Quiz.pdf", name: "Quiz.pdf", unit: "u", unitOrder: 0, folder: "", kind: "PDF",
            answerKey: nil, movable: true, start: .shared
        )]
        let first: PlanShareTablesModel = PlanShareTablesModel(lists: lists)
        let second: PlanShareTablesModel = PlanShareTablesModel(lists: lists)
        let inFront: PlanShareFilesInFront = PlanShareFilesInFront()
        XCTAssertFalse(inFront.canMove(to: .notShared), "no files are in front")
        inFront.comeToTheFront(first, searchField: nil)
        XCTAssertFalse(inFront.canMove(to: .notShared), "nothing is selected")
        first.selection[.shared] = ["u/Quiz.pdf"]
        XCTAssertTrue(inFront.canMove(to: .notShared))
        XCTAssertFalse(inFront.canMove(to: .shared))
        first.query = "nothing has this name"
        XCTAssertFalse(inFront.canMove(to: .notShared), "a file that is not showing is not moved")
        first.query = ""
        inFront.comeToTheFront(second, searchField: nil)
        inFront.leaveTheFront(first)
        XCTAssertTrue(inFront.tables === second)
        second.selection[.shared] = ["u/Quiz.pdf"]
        inFront.move(to: .notShared)
        XCTAssertEqual(second.places["u/Quiz.pdf"], .notShared)
        XCTAssertEqual(first.places["u/Quiz.pdf"], .shared, "the files behind moved")
        inFront.leaveTheFront(second)
        XCTAssertNil(inFront.tables)
    }

    /// Presses a key the way the application hands it out: to the window in
    /// front, then to the menu bar.
    private func pressInTheMenu(_ characters: String, code: UInt16, modifiers: NSEvent.ModifierFlags, in window: NSWindow) throws {
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: modifiers, timestamp: ProcessInfo.processInfo.systemUptime,
            windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters, isARepeat: false, keyCode: code
        ))
        NSApp.sendEvent(event)
        runUntil(timeout: 0.2) { return false }
    }

    // MARK: - Tests: what the source holds

    /// No key is caught behind the teacher's back, and only the share bar puts
    /// up a sheet.
    func testNothingInTheSheetCatchesKeysOrPutsUpASheet() throws {
        for file in ["PlanShareSheet", "PlanShareSteps", "PlanShareAnswerSteps", "PlanShareFilesStep", "PlanShareDocumentTable"] {
            let code: String = TextFieldStyleScanTests.codeWithoutComments(
                try AccessibilityNamesTests.source("Views/Planning/\(file).swift")
            )
            for forbidden in ["addLocalMonitorForEvents", ".sheet(", "actsQuestionSheet(isPresented", "FactsQuestionSheet(\n", ".alert("] {
                XCTAssertFalse(code.contains(forbidden), "\(file): \(forbidden)")
            }
        }
        let bar: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareBar.swift")
        XCTAssertTrue(bar.contains("PlanShareSheet(planRunner: planRunner, settings: settings)"))
    }

    /// The deploy's panel is its own again: nothing of a share is in it.
    func testTheDeploysPanelKnowsNothingOfAShare() throws {
        let panel: String = TextFieldStyleScanTests.codeWithoutComments(
            try AccessibilityNamesTests.source("Views/Console/TaskProgressView.swift")
        )
        XCTAssertFalse(panel.contains("PlanShare"))
        XCTAssertFalse(panel.contains("planShare"))
    }
}

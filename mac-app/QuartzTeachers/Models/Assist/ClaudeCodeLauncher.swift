import AppKit
import Foundation

/// Starting a Claude Code session already connected to this working folder's
/// Plantoir tools, locked to one course.
///
/// The teacher never types a command. Everything the connection needs is
/// written for them and thrown away with the session:
///
/// * **No global configuration is touched.** The connection is passed with
///   `--mcp-config`, and `--strict-mcp-config` means only that server is
///   loaded — so a teacher's own MCP servers are neither used nor disturbed,
///   and nothing is left behind when the session ends.
/// * **Nothing lands in the teacher's folder.** The config sits in the app's
///   own data directory, not in the vault Obsidian is watching.
/// * **The course points the session in the opening message, and is HELD
///   through the server's environment — it never narrows it.** `--mcp-stdio`
///   takes the WORKING FOLDER, so every course in it is reachable, and the
///   only thing that points the session at one course is the greeting. Since
///   #458 the configuration also names the course in the server's `env`
///   (`AssistMCPServer.doorCourseVariable`), so the server holds an `assist`
///   lease on it — the session's backup is kept, a second session is
///   refused, and rename, Add Section and restore wait — exactly as Windows'
///   Claude door has since #430. (Until 2026-09-19 this comment claimed the
///   session was "locked to the course", which was never true; it still is
///   not. The Codex door names its course the same way, as a fifth `-c`
///   override — Russell, #458, 2026-10-07: both doors — and so does
///   Windows' Codex door since #468, so there is no asymmetry left to
///   infer.)
///
/// The menu item only appears when this returns true from
/// `isAvailable` — a teacher without Claude Code should not be offered a
/// door that opens onto an error.
///
/// `CodexLauncher` is the same door for `codex`, and `CopilotLauncher` for
/// GitHub's `copilot` (#783); both borrow the helpers below rather than
/// copying them.
nonisolated enum ClaudeCodeLauncher {

    // MARK: - Stored properties

    /// A folder a test can name for `supportDirectory` explicitly. Nil in the
    /// app, where the real folder is always the answer.
    nonisolated static let supportDirectoryOverrideSeam: LockedValue<URL?> = LockedValue(nil)

    /// `supportDirectoryOverrideSeam`'s value, read and written under its lock (#1094).
    nonisolated static var supportDirectoryOverride: URL? {
        get {
            return supportDirectoryOverrideSeam.value
        }
        set {
            supportDirectoryOverrideSeam.value = newValue
        }
    }

    /// The one throwaway folder for a whole test run, so a test that writes
    /// through one door and reads back through the other still finds it.
    static let supportDirectoryWhileTesting: URL = FileManager.default.temporaryDirectory
        .appendingPathComponent("plantoir-assist-under-test-" + RealHome.testRunIdentifier, isDirectory: true)

    /// The three sentences this door shows a teacher, in one place, because
    /// `contracts/app-rules.json` → `outsideAgents` carries them and a test
    /// compares the two. A sentence typed into the view and again into the
    /// contract is a sentence that will disagree with itself.
    ///
    /// The item's title INSIDE Revise With ▸ — in the menu bar's Course and
    /// Section menus and, since the HIG sweep (#457), in every row's context
    /// menu too, so a command has one name everywhere. "Revise with Claude"
    /// is still the command's name in a sentence (`WorkspaceWait`).
    static let menuItemTitle: String = "Claude…"

    static let didNotOpenTitle: String = "Claude didn’t open."

    // MARK: - Computed properties

    /// Both halves have to be present: the assistant, and the tools for it to use.
    static var isAvailable: Bool {
        return findClaude() != nil && findServer() != nil
    }

    // MARK: - Functions

    /// Where Claude Code is, or nil.
    static func findClaude() -> String? {
        return findCommandLineTool(named: "claude")
    }

    /// Where a command-line assistant is, or nil. Checked on PATH first, then
    /// the places its own installers put it.
    ///
    /// The explicit list does nearly all of the work, and it is the first
    /// thing somebody will try to simplify away: an app launched from the Dock
    /// inherits launchd's minimal PATH, so `onPath` usually finds nothing even
    /// on a Mac where the teacher's own shell finds the tool immediately.
    ///
    /// The same directories serve every door — Codex's official installer
    /// script and GitHub's install script for Copilot use `$HOME/.local/bin`,
    /// and Homebrew, npm-global and bun land where they always do — so the
    /// list is written once with the name as a parameter rather than copied
    /// with one word changed.
    static func findCommandLineTool(named name: String) -> String? {
        for candidate in commandLineToolCandidates(named: name) {
            if FileManager.default.isExecutableFile(atPath: candidate) {
                return candidate
            }
        }
        return nil
    }

    /// The first of `candidates` that is executable AND passes `accepting`,
    /// or nil. The Copilot door's search (#783): a `copilot` on the list may
    /// be another maker's program (Homebrew's own `copilot` formula is AWS's
    /// tool, and writes the same `/opt/homebrew/bin/copilot`), so a candidate
    /// that is not GitHub's is skipped and the search goes on down the list.
    static func firstCommandLineTool(
        among candidates: [String],
        accepting isTheRightProgram: (String) -> Bool
    ) -> String? {
        for candidate in candidates {
            if !FileManager.default.isExecutableFile(atPath: candidate) {
                continue
            }
            if isTheRightProgram(candidate) {
                return candidate
            }
        }
        return nil
    }

    /// Every place a command-line assistant called `name` is looked for, in
    /// order: each folder on PATH, then the places its own installers put it
    /// (`contracts/app-rules.json` → `outsideAgents.searchedForInOrder`).
    /// `findCommandLineTool(named:)` takes the first that is executable,
    /// which is what it always did: PATH first, then the list.
    static func commandLineToolCandidates(named name: String) -> [String] {
        var candidates: [String] = []
        if let pathVariable = ProcessInfo.processInfo.environment["PATH"] {
            for directory in pathVariable.components(separatedBy: ":") {
                let trimmed: String = directory.trimmingCharacters(in: .whitespacesAndNewlines)
                candidates.append((trimmed as NSString).appendingPathComponent(name))
            }
        }

        let homeDirectory: URL = RealHome.forFiles
        let installerPlaces: [String] = [
            homeDirectory.appendingPathComponent(".local/bin/\(name)").path,
            "/opt/homebrew/bin/\(name)",
            "/usr/local/bin/\(name)",
            homeDirectory.appendingPathComponent(".npm-global/bin/\(name)").path,
            homeDirectory.appendingPathComponent(".bun/bin/\(name)").path,
        ]
        for place in installerPlaces {
            candidates.append(place)
        }

        let nvmNodeDirectory: URL = homeDirectory.appendingPathComponent(".nvm/versions/node")
        if let nodeVersions = try? FileManager.default.contentsOfDirectory(atPath: nvmNodeDirectory.path) {
            for version in nodeVersions {
                let nvmToolPath: String = nvmNodeDirectory.appendingPathComponent("\(version)/bin/\(name)").path
                candidates.append(nvmToolPath)
            }
        }
        return candidates
    }

    /// The MCP server, which is the Plantoir binary itself answering `--mcp-stdio`.
    static func findServer() -> String? {
        if let executablePath = Bundle.main.executablePath,
           FileManager.default.isExecutableFile(atPath: executablePath) {
            return executablePath
        }
        if let firstArgument = ProcessInfo.processInfo.arguments.first,
           FileManager.default.isExecutableFile(atPath: firstArgument) {
            return firstArgument
        }
        return nil
    }

    /// Check if a binary exists and is executable in any folder listed in PATH.
    static func onPath(_ name: String) -> String? {
        guard let pathVariable = ProcessInfo.processInfo.environment["PATH"] else {
            return nil
        }
        let directories: [String] = pathVariable.components(separatedBy: ":")
        for directory in directories {
            let candidate: String = (directory.trimmingCharacters(in: .whitespacesAndNewlines) as NSString)
                .appendingPathComponent(name)
            if FileManager.default.isExecutableFile(atPath: candidate) {
                return candidate
            }
        }
        return nil
    }

    /// Open a session for one course. Returns false when it could not be
    /// started, so the caller can say so rather than leaving a teacher looking
    /// at nothing.
    /// - Parameter greeting: the opening message, when it is not the plain
    ///   one — Fix with Claude… (#717) hands over the problems a teacher
    ///   ticked (`FixWithAssistant`). Nil sends `greeting(courseCode:…)`.
    /// - Parameter unitPlans: the course's unit plans, read at the click
    ///   (`UnitPlans.toMention(for:)`), on the Revise door only. Nil says
    ///   nothing about unit planning: Fix with Claude… passes none, and its
    ///   own message replaces the greeting anyway (#707, ruling 4).
    @discardableResult
    static func open(
        workspacePath: String,
        courseCode: String,
        courseName: String,
        referenceCourses: [String] = [],
        unitPlans: UnitPlans.Reading? = nil,
        greeting openingMessage: String? = nil
    ) -> Bool {
        guard let claude: String = findClaude(),
              let server: String = findServer() else {
            return false
        }

        let scriptPath: String
        do {
            scriptPath = try prepareSession(
                workspacePath: workspacePath,
                courseCode: courseCode,
                courseName: courseName,
                claudePath: claude,
                serverPath: server,
                referenceCourses: referenceCourses,
                unitPlans: unitPlans,
                greeting: openingMessage
            )
        } catch {
            return false
        }

        return launchTerminal(scriptPath: scriptPath)
    }

    /// Everything the door does except hand the script to a terminal: writes
    /// the configuration and the script and records the line on the trail,
    /// returning the script's path — `CodexLauncher.prepareSession`'s shape,
    /// split out so a test can read what is written without a terminal
    /// window opening on somebody's Mac.
    static func prepareSession(
        workspacePath: String,
        courseCode: String,
        courseName: String,
        claudePath: String,
        serverPath: String,
        referenceCourses: [String] = [],
        unitPlans: UnitPlans.Reading? = nil,
        greeting openingMessage: String? = nil
    ) throws -> String {
        let configPath: String = try writeConfig(
            workspacePath: workspacePath, courseCode: courseCode, serverPath: serverPath
        )

        var prompt: String = greeting(
            courseCode: courseCode, courseName: courseName, referenceCourses: referenceCourses,
            unitPlans: unitPlans?.plans
        )
        var said: UnitPlans.Reading? = unitPlans
        if let openingMessage {
            prompt = openingMessage.replacingOccurrences(of: "\"", with: "'")
            said = nil
        }

        let scriptPath: String = try writeLauncherScript(
            workspacePath: workspacePath,
            courseCode: courseCode,
            claudePath: claudePath,
            configPath: configPath,
            prompt: prompt
        )

        ActivityTrail.note(.assistantOpened, trailSentence(courseCode: courseCode, unitPlans: said))

        return scriptPath
    }

    /// What a teacher is told when the door did not open.
    static func couldNotStartSentence(courseCode: String) -> String {
        return "Plantoir couldn’t start a Claude session for \(courseCode). "
            + "If Claude Code was updated or moved recently, restarting Plantoir may be enough."
    }

    /// The line the trail carries. It names WHICH assistant was started.
    static func trailSentence(courseCode: String) -> String {
        return "started Claude Code for \(courseCode)"
    }

    /// The same line, with what the greeting said about unit planning when
    /// it said anything (#707): `UnitPlans.trailClause`, on a Revise door
    /// only. A report of "the assistant started talking about planning"
    /// starts here.
    static func trailSentence(courseCode: String, unitPlans: UnitPlans.Reading?) -> String {
        var line: String = trailSentence(courseCode: courseCode)
        if let unitPlans {
            line += UnitPlans.trailClause(unitPlans)
        }
        return line
    }

    /// The sentence that asks the session to read the teacher's How I Teach
    /// page (#209), verbatim from `contracts/app-rules.json` →
    /// `outsideAgents.greetingHowITeachSentence`.
    ///
    /// The same whether or not a page exists: the read tool's answer handles
    /// a missing one (and offers a draft), so neither platform looks at the
    /// disk when the menu item is clicked, and it is one string both pin. The
    /// load-bearing channel for the page: measured for the Codex door, a tool
    /// description saying "call first" was deferred while the greeting was
    /// acted on at once.
    static let howITeachGreetingSentence: String =
        "Then read my How I Teach page for this course, and keep to it in anything you write for me."

    /// The greeting's first sentence, naming the course by code and by its
    /// name when that differs, filled from `contracts/app-rules.json` →
    /// `outsideAgents.greetingOpening` (#791): `withName` or `withoutName`.
    static let openingWithNameTemplate: String = "I'm a teacher working on {course} ({courseName}) in Plantoir."
    static let openingWithoutNameTemplate: String = "I'm a teacher working on {course} in Plantoir."

    /// The sentence saying how a page's words are changed, verbatim from
    /// `outsideAgents.greetingEditingSentence` (#1243): no tool rewrites a
    /// page, and an assistant told only about the tools changed nothing. Said
    /// on the Revise doors and, after the rows, in Fix with's message.
    static let editingGreetingSentence: String =
        "To change the words on a page, edit the page's file yourself, and back up the course before your first edit."

    /// The sentence saying what the plantoir tools are for, straight after
    /// the one above, verbatim from `outsideAgents.greetingToolsSentence`.
    static let toolsGreetingSentence: String =
        "Use the plantoir tools for the backup and for everything else to do with this course."

    /// The sentence asking the session to list the course's sections first,
    /// verbatim from `outsideAgents.greetingSectionsSentence` (#791).
    static let sectionsGreetingSentence: String = "Start by listing its sections so we both know what's there."

    /// The sentence naming the guide to read before writing on a page, which
    /// the tools hand over, verbatim from
    /// `outsideAgents.greetingGuideSentence` (#1243).
    static let guideGreetingSentence: String =
        "Before you write on a page, ask the plantoir tools for the plantoir-page-authoring guide, and follow it."

    /// The sentence that holds every change until a plan has been shown and
    /// agreed to, verbatim from `outsideAgents.greetingPlanFirstSentence`
    /// (#791). The handouts sentence comes straight after it.
    static let planFirstGreetingSentence: String =
        "Before changing anything, show me in plain words what you will change, "
        + "using the matching plan tool where there is one, and wait for me to agree."

    /// The greeting's first sentence for one course: the name in brackets
    /// only when there is one and it is not the code itself.
    static func greetingOpening(courseCode: String, courseName: String) -> String {
        let trimmedName: String = courseName.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmedName.isEmpty && trimmedName != courseCode {
            return openingWithNameTemplate
                .replacingOccurrences(of: "{course}", with: courseCode)
                .replacingOccurrences(of: "{courseName}", with: trimmedName)
        }
        return openingWithoutNameTemplate.replacingOccurrences(of: "{course}", with: courseCode)
    }

    /// The sentence that has the session tell the teacher it can make printed
    /// handouts (#859), verbatim from `contracts/app-rules.json` →
    /// `outsideAgents.greetingHandoutsSentence`.
    ///
    /// Said on EVERY door, for every assistant: the Revise greeting, Fix
    /// with's message and Plan a Unit's message each carry it straight after
    /// the sentence that holds every change until the teacher agrees. The same
    /// in every session, because the `plantoir-handouts` guide is always
    /// written into the working folder, so nothing is read from the disk at
    /// the click. It names none of the held skills (`held.skills` in the
    /// contract), which are never advertised in a greeting.
    static let handoutsGreetingSentence: String =
        "In your first reply, also tell me in one sentence that you can make printed handouts, "
        + "worksheets and quizzes for this course, each with its answer key, as good-looking PDFs "
        + "with diagrams and graphs, following the plantoir-handouts guide."

    /// The opening message. It names the course, says how a page's words are
    /// changed (#1243) and points at the plan tools,
    /// because the safety of every write here depends on a plan being shown to
    /// the teacher first — and an assistant that starts by reading is far more
    /// useful than one that starts by asking what to do.
    /// - Parameter referenceCourses: courses kept for reference that show the
    ///   SAME code as this one, each as "ICS3U-2025 (2025–26)". Empty for the
    ///   overwhelming majority of courses, and then the greeting is the same
    ///   paragraph for every course, with no sentence about them.
    /// - Parameter unitPlans: the course's unit plans (#707), or nil to say
    ///   nothing about planning. An empty list is a course with no plan yet,
    ///   and gets `UnitPlans.noneSentence` (Russell, 2026-11-12: every
    ///   session, until a plan exists); a list names them. The sentence goes
    ///   LAST, so the opening instructions keep their order.
    static func greeting(
        courseCode: String,
        courseName: String,
        referenceCourses: [String] = [],
        unitPlans: [UnitPlans.Plan]? = nil
    ) -> String {
        var text: String = ClaudeCodeLauncher.greetingOpening(courseCode: courseCode, courseName: courseName)
        text.append(" " + ClaudeCodeLauncher.editingGreetingSentence)
        text.append(" " + ClaudeCodeLauncher.toolsGreetingSentence)
        text.append(" " + ClaudeCodeLauncher.sectionsGreetingSentence)
        text.append(" " + ClaudeCodeLauncher.howITeachGreetingSentence)
        text.append(" " + ClaudeCodeLauncher.guideGreetingSentence)
        text.append(" " + ClaudeCodeLauncher.planFirstGreetingSentence)
        // The handouts sentence (#859) comes straight after the plan-first
        // sentence, before the reference courses and the unit plans, so the
        // greeting with reference courses is still the plain greeting, a
        // space and that sentence (`greetingReferenceCourses.casesHow`).
        text.append(" " + ClaudeCodeLauncher.handoutsGreetingSentence)
        // **Decision (s): the two Revise doors are NOT offered on a reference
        // course. Instead a LIVE course's session is told the reference
        // courses exist**, so the agent's first reply can tell the teacher
        // they may point it at last year's material. Named here rather than
        // left to `list_courses`, because this paragraph is the one thing the
        // teacher and the agent both read at launch.
        //
        // It promises nothing Plantoir does: the agent reads them with its
        // own file tools and with the read tools it already has. In v1.3.0
        // there is no copy feature, and a sentence pointing at one would be
        // pointing at #207.
        if let sentence = referenceCoursesSentence(courseCode: courseCode, referenceCourses: referenceCourses) {
            text.append(" " + sentence)
        }
        if let unitPlans {
            text.append(" " + UnitPlans.greetingSentence(unitPlans, courseCode: courseCode))
        }
        return text.replacingOccurrences(of: "\"", with: "'")
    }

    /// The sentence naming the same-code courses kept for reference, as
    /// `contracts/app-rules.json` → `outsideAgents.greetingReferenceCourses`
    /// writes it (#856), or nil when there are none. `{course}` is the
    /// course's code and `{courses}` the list `referenceCoursesToMention`
    /// gives, joined by `referenceCoursesSeparator`.
    static let referenceCoursesSentenceTemplate: String =
        "I also keep earlier {course} courses for reference: {courses}. "
        + "You can read them and build on what is there; they are never deployed, "
        + "and nothing in them can be changed."

    /// What goes between two of the listed courses.
    static let referenceCoursesSeparator: String = ", "

    /// The reference-courses sentence for `courseCode`, filled, or nil for
    /// an empty list, which says nothing at all.
    static func referenceCoursesSentence(courseCode: String, referenceCourses: [String]) -> String? {
        if referenceCourses.isEmpty {
            return nil
        }
        let listed: String = referenceCourses.joined(separator: referenceCoursesSeparator)
        return referenceCoursesSentenceTemplate
            .replacingOccurrences(of: "{course}", with: courseCode)
            .replacingOccurrences(of: "{courses}", with: listed)
    }

    /// The reference courses a session on `course` should be told about:
    /// those showing the SAME code, each as "ICS3U-2025 (2025–26)".
    ///
    /// Same code only. A teacher opening an assistant on ICS3U is not helped
    /// by being told about last year's MPM2D, and a greeting that lists a
    /// teacher's whole shelf is one they stop reading.
    @MainActor
    static func referenceCoursesToMention(
        for course: Course,
        among courses: [Course],
        today: CalendarDay = CalendarDay.today()
    ) -> [String] {
        if course.isKeptForReference {
            return []
        }
        var listed: [String] = []
        for candidate in courses
        where candidate.isKeptForReference
            && candidate.realCode.lowercased() == course.realCode.lowercased() {
            var year: String = SchoolYear.otherGroupName
            if let startingYear = candidate.schoolYear(on: today) {
                year = SchoolYear.label(forStartingYear: startingYear)
            }
            listed.append("\(candidate.code) (\(year))")
        }
        listed.sort()
        return listed
    }

    /// The connection, written per course into the app's own data directory.
    /// One file per course so two sessions on different courses do not
    /// overwrite each other's configuration mid-launch.
    static func writeConfig(workspacePath: String, courseCode: String, serverPath: String) throws -> String {
        let appSupportDirectory: URL = try supportDirectory()

        let configuration: [String: Any] = [
            "mcpServers": [
                "plantoir": [
                    "command": serverPath,
                    "args": [
                        "--mcp-stdio",
                        workspacePath
                    ],
                    // The course this door was opened from, for the server to
                    // HOLD (#458, as Windows since #430): an `assist` lease,
                    // never a narrowing — `args` stays the folder alone.
                    "env": [
                        AssistMCPServer.doorCourseVariable: courseCode,
                        // Which door, so the hold can name it (#783).
                        AssistMCPServer.doorAssistantVariable: "claude"
                    ]
                ]
            ]
        ]

        let data: Data = try JSONSerialization.data(
            withJSONObject: configuration,
            options: [.prettyPrinted, .sortedKeys]
        )
        let targetFile: URL = appSupportDirectory.appendingPathComponent("mcp-\(courseCode).json")
        try data.write(to: targetFile)
        return targetFile.path
    }

    /// Writes an executable `.command` launcher script in the app's data directory.
    static func writeLauncherScript(
        workspacePath: String,
        courseCode: String,
        claudePath: String,
        configPath: String,
        prompt: String
    ) throws -> String {
        let appSupportDirectory: URL = try supportDirectory()

        let scriptContent: String = """
        #!/bin/bash
        cd \(escapeForShell(workspacePath)) || exit 1
        \(escapeForShell(claudePath)) --mcp-config \(escapeForShell(configPath)) --strict-mcp-config \(escapeForShell(prompt))
        """

        let scriptFile: URL = appSupportDirectory.appendingPathComponent("launch-\(courseCode).command")
        try scriptContent.write(to: scriptFile, atomically: true, encoding: .utf8)

        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: scriptFile.path)
        return scriptFile.path
    }

    /// The app's own data directory for these sessions, created if needed.
    /// Deliberately not the teacher's working folder: nothing either door
    /// writes should appear in the vault Obsidian is watching.
    ///
    /// **Under the test suite, a throwaway folder instead** (issue #240). The
    /// launcher tests write real `mcp-<CODE>.json` and `launch-<CODE>.command`
    /// files through both doors and delete them afterwards — into the
    /// teacher's own `…/Plantoir/assist`, beside the ones Plantoir wrote for
    /// their real courses, until this. One such file outlived its test:
    /// `launch-ICS3U_ROUNDTRIP_TEST.command` (826 bytes, 2026-09-19) was found
    /// there on 2026-09-23, left by an earlier shape of the round-trip test
    /// that nothing cleans up. It is Russell's to delete, not the suite's.
    static func supportDirectory() throws -> URL {
        let appSupportDirectory: URL
        if let supportDirectoryOverride {
            appSupportDirectory = supportDirectoryOverride
        } else {
            appSupportDirectory = supportDirectory(
                isInsideTestBundle: RealHome.isInsideTestBundle,
                isUnderUITest: RealHome.isUnderUITest,
                stateDirectory: RealHome.stateDirectory,
                homeForFiles: RealHome.forFiles
            )
        }
        try FileManager.default.createDirectory(at: appSupportDirectory, withIntermediateDirectories: true)
        return appSupportDirectory
    }

    /// Where the launch files go, as a pure function: the throwaway folder
    /// while test state belongs in one, otherwise `…/Plantoir/assist` in the
    /// home `RealHome` resolves — a UI test's state folder (#154) included.
    /// `homeForFiles` is only consulted without a state folder.
    static func supportDirectory(
        isInsideTestBundle: Bool,
        isUnderUITest: Bool,
        stateDirectory: URL?,
        homeForFiles: URL
    ) -> URL {
        if RealHome.keepsTestStateInThrowawayFolders(
            isInsideTestBundle: isInsideTestBundle,
            isUnderUITest: isUnderUITest,
            stateDirectory: stateDirectory
        ) {
            return supportDirectoryWhileTesting
        }
        return (stateDirectory ?? homeForFiles)
            .appendingPathComponent("Library/Application Support/Plantoir/assist")
    }

    /// Single-quote a string safely for POSIX shell execution.
    static func escapeForShell(_ text: String) -> String {
        return "'" + text.replacingOccurrences(of: "'", with: "'\\''") + "'"
    }

    /// Launches a terminal emulator running the generated .command script.
    ///
    /// Uses LaunchServices via `NSWorkspace` instead of AppleScript/AppleEvents
    /// so macOS does not require Automation / AppleEvents permissions.
    static func launchTerminal(scriptPath: String) -> Bool {
        let itermBundleID: String = "com.googlecode.iterm2"
        let isITermRunning: Bool = !NSRunningApplication.runningApplications(
            withBundleIdentifier: itermBundleID
        ).isEmpty

        if isITermRunning {
            if NSWorkspace.shared.openFile(scriptPath, withApplication: "iTerm") {
                return true
            }
        }

        if NSWorkspace.shared.openFile(scriptPath, withApplication: "Terminal") {
            return true
        }

        let scriptURL: URL = URL(fileURLWithPath: scriptPath)
        return NSWorkspace.shared.open(scriptURL)
    }
}

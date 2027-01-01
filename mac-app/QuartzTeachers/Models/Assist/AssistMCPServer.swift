import Foundation

/// Serves the assistant's tools over stdio as an MCP server, so Claude Code
/// drives exactly what the built-in assistant drives.
///
/// **One tool surface, two clients.** The safety rules — coarse tools,
/// publish and unpublish as separate verbs, nothing destructive — live in
/// `AssistToolSurface` and `AssistToolRunner`. Serving a SECOND surface here,
/// or reimplementing the tools for this client, would let the two drift; the
/// day they drift is the day one of them is missing a rule.
///
/// This client is offered MORE of that one surface, not a different one. The
/// local model's list is kept as short as the job allows, because a small model
/// routes worse the more it is shown; Claude Code is not that model, so it also
/// gets the
/// tools it alone is offered: three that ask for a judgement about meaning —
/// reading a course's curriculum
/// expectations and pointing a page at the ones that fit. Same definitions,
/// same runner, same rules; `runner.mcpDefinitions` is simply the longer list.
///
/// **Why this is inside the app rather than a separate binary.** The tools
/// are written against the app's own model layer, so a standalone executable
/// would need that layer extracted into a shared framework — a large refactor
/// whose only benefit is a second binary to sign, notarise and keep in step.
/// Instead the app answers a flag:
///
/// ```
/// /Applications/Plantoir.app/Contents/MacOS/Plantoir --mcp-stdio <working-folder>
/// ```
///
/// It ships with the app automatically, cannot be forgotten by a packaging
/// script the way Windows' `plantoir-mcp.exe` was, and is signed with the app
/// because it IS the app.
@MainActor
enum AssistMCPServer {

    // MARK: - Types

    /// The flag that turns the app into a server.
    static let flag: String = "--mcp-stdio"

    /// True in the process `serve` is running in — so a trail line written
    /// by code the app and the server share can say which of the two wrote it.
    static var isServing: Bool = false

    /// The environment variable both doors name their course in (#458):
    /// `"env": {"PLANTOIR_DOOR_COURSE": "<CODE>"}` in the Claude session's
    /// `mcp-<CODE>.json`, beside `args`, and a fifth `-c
    /// mcp_servers.plantoir.env.PLANTOIR_DOOR_COURSE="<CODE>"` for Codex. Windows' `AssistWorkspace
    /// .DoorCourseVariable`, by the same name.
    ///
    /// **It HOLDS the course and never narrows to it.** The server is still
    /// handed the working folder alone (`outsideAgents.serverArguments`), so
    /// every course stays reachable (#430); the course named here is the one
    /// this process takes an `assist` lease on, which keeps the session's
    /// backup (#283), refuses a second session, and holds rename, Add
    /// Section and restore in the app while the conversation is open. Both
    /// doors name it (Russell, #458, 2026-10-07), on both platforms: Windows'
    /// Codex door has passed it as a fifth `-c` override since #468.
    nonisolated static let doorCourseVariable: String = "PLANTOIR_DOOR_COURSE"

    /// Which door started this server, by key ("claude", "codex",
    /// "copilot"), written into its environment by each door beside
    /// `doorCourseVariable` (#783), so the hold records it and the other
    /// programs' busy sentences name the assistant. Unset or unknown names
    /// none, and the sentences then list all three.
    nonisolated static let doorAssistantVariable: String = "PLANTOIR_DOOR_ASSISTANT"

    // MARK: - Functions

    /// The working folder given on the command line, when the flag is present.
    ///
    /// Returns nil for an ordinary launch, which is the overwhelmingly common
    /// case and must stay cheap: this runs before the first window.
    static func requestedWorkingFolder(from arguments: [String]) -> URL? {
        guard let index = arguments.firstIndex(of: flag) else {
            return nil
        }
        let next: Int = arguments.index(after: index)
        guard next < arguments.count else {
            return nil
        }
        let path: String = arguments[next]
        if path.isEmpty || path.hasPrefix("-") {
            return nil
        }
        return URL(fileURLWithPath: RealHome.expandingTilde(in: path))
    }

    /// The course a door's session should hold an `assist` lease on, or nil
    /// (#458; Windows' `CourseToHoldForTheConversation`).
    ///
    /// The value is trimmed; nothing, or blank, is nil. Otherwise it must be
    /// one of this folder's courses, matched without regard to case, and the
    /// answer is that course's code AS THE FOLDER SPELLS IT. A course the
    /// folder does not have is nil — never a refusal and never a lock: the
    /// session simply holds nothing, as a server started by hand does.
    nonisolated static func courseToHoldForTheConversation(
        _ doorCourse: String?,
        among courseCodes: [String]
    ) -> String? {
        guard let doorCourse else {
            return nil
        }
        let asked: String = doorCourse.trimmingCharacters(in: .whitespacesAndNewlines)
        if asked.isEmpty {
            return nil
        }
        for code in courseCodes {
            if code.lowercased() == asked.lowercased() {
                return code
            }
        }
        return nil
    }

    /// Takes the conversation's `assist` lease on the course the door named,
    /// when there is one this folder has (#458), and says so on the trail.
    static func holdTheDoorsCourse(
        in workspace: WorkspaceModel,
        environment: [String: String] = ProcessInfo.processInfo.environment
    ) {
        guard let folderPath = workspace.workspaceURL?.path else {
            return
        }
        var courseCodes: [String] = []
        for course in workspace.courses {
            courseCodes.append(course.code)
        }
        guard let held = courseToHoldForTheConversation(
            environment[doorCourseVariable], among: courseCodes
        ) else {
            return
        }
        let assistant: String? = doorAssistant(environment[doorAssistantVariable])
        WorkLeaseRegistry.holdForTheConversation(folderPath: folderPath, courseCode: held, assistant: assistant)
        if WorkLeaseRegistry.holdsACourseForTheConversation {
            ActivityTrail.note(
                .outsideSessionHeldACourse,
                AssistMCPServer.holdingTrailLine(courseCode: held, assistant: assistant)
            )
        }
    }

    /// The door key a server's environment names, trimmed and lower-cased,
    /// or nil when it names none or a door nobody has (#783).
    nonisolated static func doorAssistant(_ value: String?) -> String? {
        guard let value else {
            return nil
        }
        let key: String = value.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if AssistWording.outsideAssistantName(forKey: key) == nil {
            return nil
        }
        return key
    }

    /// The trail line for a session that holds its course (#458), naming
    /// its assistant as the busy sentences do (#783).
    nonisolated static func holdingTrailLine(courseCode: String, assistant: String?) -> String {
        let named: String = AssistWording.outsideAssistantNamed([assistant])
        return "a \(named) session started from Plantoir is holding \(courseCode) while it is open"
    }

    /// Read requests from stdin, write replies to stdout, until stdin closes.
    ///
    /// Never returns — MCP servers live until their client goes away, and the
    /// caller uses this to replace the app's ordinary startup.
    static func serve(workingFolder: URL) -> Never {
        isServing = true
        let workspace: WorkspaceModel = WorkspaceModel()
        workspace.adoptRestoredPath(workingFolder.path)
        let runner: AssistToolRunner = AssistToolRunner(workspace: workspace, surface: .mcp)
        holdTheDoorsCourse(in: workspace)

        // The folder's tools may still be being copied by the `reloadCourses`
        // above (#476, off the main actor). Requests are read AT ONCE — a
        // client's start-up timeout must not wait on a copy that can take a
        // minute on a slow Mac — and the two tools that build
        // (`AssistToolchainWork.rebuildPreview` and `deploy`) wait for the
        // copy themselves, so nothing the client sends is refused for a copy
        // this process itself started. (Another PROCESS copying at the same
        // time is not seen — `ToolchainReadiness`'s header says why that is
        // accepted.)
        AssistMCPServer.readRequests(workspace: workspace, runner: runner)
        dispatchMain()
    }

    /// Reads requests from stdin until the client goes away, answering each
    /// on the main actor.
    private static func readRequests(workspace: WorkspaceModel, runner: AssistToolRunner) {
        DispatchQueue.global(qos: .userInitiated).async {
            while let line = readLine(strippingNewline: true) {
                if line.isEmpty {
                    continue
                }
                guard let data = line.data(using: .utf8) else {
                    continue
                }
                Task { @MainActor in
                    guard let request = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                        return
                    }
                    if let reply = await handle(request: request, runner: runner) {
                        write(reply)
                    }
                }
            }
            Task { @MainActor in
                await AssistMCPServer.stopOwnWorkBeforeLeaving()
                // Never leave in the middle of the folder's tools copy
                // (#476): a client that closes its input within seconds of
                // starting the server would otherwise kill the detached copy
                // part-way and leave `.toolchain/` half old and half new —
                // the same reason the app's quit waits.
                await ToolchainReadiness.shared.waitForAllCopies()
                exit(0)
            }
        }
    }

    /// The client has gone: stop what THIS process started, and only then
    /// take its leases down (#156).
    ///
    /// Leaving at once (`exit(0)` as soon as stdin closed, which is what this
    /// did) took the `build` lease down with the process while the launcher it
    /// had started carried on — a child on a pseudo-terminal is reparented
    /// rather than killed when its parent goes (measured for the quit path),
    /// so the build went on writing into the section's folder with nothing on
    /// disk saying so, and the window was then free to start a second one:
    /// the fault the lease exists to prevent.
    ///
    /// In order: no new launcher may start (a deploy's next leg would
    /// otherwise begin the moment its build is stopped); the leases stop
    /// following the records, so that the runs ending their own records as
    /// they are stopped cannot take the leases down early; every launcher
    /// this process has in flight is stopped and WAITED for — each resumes
    /// when its own process has actually exited, a real dependency rather
    /// than a guessed delay; then each section it was building is stopped
    /// inside the website builder as well (`PreviewStopper`, whose own wait
    /// is bounded); and only then are the leases removed.
    ///
    /// A client that KILLS the server rather than closing its input skips all
    /// of this. The lease is then left behind with a pid that is gone, which
    /// every reader ignores — but the reparented launcher may still be
    /// building. That is a known limit, shared with Windows' `plantoir-mcp`.
    static func stopOwnWorkBeforeLeaving(
        stopInsideTheBuilder: (_ courseCode: String, _ sectionNumber: Int, _ folder: URL) async -> Void
            = AssistMCPServer.stopSectionInsideTheBuilder
    ) async {
        var sections: [CourseActivity.PreviewBuildRecord] = []
        for build in CourseActivity.activePreviewBuilds {
            sections.append(build)
        }
        for publish in CourseActivity.activePublishes {
            // A share of unit plans (#709) builds nothing in a section.
            if publish.sectionNumber == PlanSharing.leaseSection {
                continue
            }
            let asBuild: CourseActivity.PreviewBuildRecord = CourseActivity.PreviewBuildRecord(
                folderPath: publish.folderPath,
                courseCode: publish.courseCode,
                sectionNumber: publish.sectionNumber
            )
            if !sections.contains(asBuild) {
                sections.append(asBuild)
            }
        }

        ScriptRunner.refusesNewRuns = true
        WorkLeaseRegistry.isLeaving = true

        var inFlight: [ScriptRunner] = []
        for runner in ScriptRunner.runsInFlight {
            inFlight.append(runner)
        }
        for runner in inFlight {
            runner.stopByUser()
        }
        for runner in inFlight {
            await runner.waitUntilFinished()
        }

        for section in sections {
            await stopInsideTheBuilder(
                section.courseCode, section.sectionNumber, URL(fileURLWithPath: section.folderPath)
            )
        }

        // Windows' order (Program.cs): the runs stop, then the held-backup
        // records go, then the leases. A record outliving its lease would be
        // ignored anyway; going first means no reader ever has to.
        WorkLeaseRegistry.forgetRecordedBackups()
        WorkLeaseRegistry.releaseEverything()
    }

    /// The real stop for one section inside the website builder.
    static func stopSectionInsideTheBuilder(_ courseCode: String, _ sectionNumber: Int, _ folder: URL) async {
        await PreviewStopper.stopSectionProcessesAndWait(
            courseCode: courseCode, sectionNumber: sectionNumber, workspaceURL: folder
        )
    }

    /// One request, answered. Returns nil for a notification, which by the
    /// JSON-RPC contract is not replied to at all.
    private static func handle(request: [String: Any], runner: AssistToolRunner) async -> [String: Any]? {
        let method: String = (request["method"] as? String) ?? ""
        let identifier: Any? = request["id"]

        // Notifications carry no id and take no answer. Replying to one is a
        // protocol error, not a harmless extra.
        if identifier == nil {
            return nil
        }

        switch method {
        case "initialize":
            var result: [String: Any] = [
                "protocolVersion": "2024-11-05",
                "capabilities": ["tools": [:] as [String: Any]],
                "serverInfo": ["name": "plantoir", "version": "1.0"],
            ]
            // Told BEFORE it can try, rather than refused after. MCP
            // 2024-11-05 carries an `instructions` field and clients surface
            // it as server guidance; it is MCP-only by construction, so it
            // costs the local model's thirteen-tool surface nothing.
            //
            // **Not the only channel**, deliberately: whether a given client
            // reads this could not be measured here, so `list_courses` and
            // the launcher greetings carry the same facts. If one of the
            // three is ignored, nothing is lost.
            if let instructions = AssistMCPServer.instructions(for: runner) {
                result["instructions"] = instructions
            }
            return success(id: identifier, result: result)

        case "tools/list":
            var tools: [[String: Any]] = []
            for definition in runner.mcpDefinitions {
                tools.append(listed(definition))
            }
            return success(id: identifier, result: ["tools": tools])

        case "tools/call":
            let parameters: [String: Any] = (request["params"] as? [String: Any]) ?? [:]
            let name: String = (parameters["name"] as? String) ?? ""
            let arguments: [String: Any] = (parameters["arguments"] as? [String: Any]) ?? [:]
            guard runner.definition(named: name) != nil else {
                return failure(id: identifier, code: -32602, message: "There is no tool called \(name).")
            }

            let encoded: Data = (try? JSONSerialization.data(withJSONObject: arguments)) ?? Data("{}".utf8)
            let call: AssistToolCall = AssistToolCall(
                id: UUID().uuidString,
                type: "function",
                function: AssistToolCall.Function(
                    name: name,
                    arguments: String(data: encoded, encoding: .utf8) ?? "{}"
                )
            )

            // Straight to the runner, with no `settlingTheClassDay` first —
            // which is what the assistant WINDOW does before a plan and an act
            // share one arguments object. Here they are two requests with
            // nothing in between, so each resolves its own words against the
            // clock as it is asked. The runner reads that clock afresh, so a
            // server left open for days is not answering with the day it
            // started on.
            let outcome: AssistToolOutcome = await runner.run(call: call)
            return success(id: identifier, result: [
                "content": [["type": "text", "text": outcome.detail]],
            ])

        default:
            return failure(id: identifier, code: -32601, message: "Unknown method \(method).")
        }
    }

    /// One tool, as `tools/list` sends it.
    static func listed(_ definition: AssistToolDefinition) -> [String: Any] {
        var tool: [String: Any] = [
            "name": definition.name,
            "description": definition.description,
            "inputSchema": definition.parametersJSON,
            // The approval gate reads this rather than a list of its
            // own, on both clients.
            "annotations": [
                "readOnlyHint": definition.readOnly,
                "destructiveHint": false,
            ],
        ]
        if let largest = definition.largestAnswerInCharacters {
            tool["_meta"] = [AssistGuides.largestAnswerKey: largest]
        }
        return tool
    }

    /// What a session is told about this working folder before it does
    /// anything.
    ///
    /// Always, first: back up a course before the first change to it
    /// (#899 M9, Round 27 number 5), and change a page's words by editing its
    /// file (#1243). Then two things, each only when there is
    /// something to say: reference courses, and which live courses have a
    /// How I Teach page (#209). Everything else a session needs it can ask
    /// for, and a briefing that restates the obvious is one that gets
    /// skimmed.
    static func instructions(for runner: AssistToolRunner) -> String? {
        let described: [String] = runner.referenceCourseBriefingLines()
        // Each LIVE course whose How I Teach page exists (#209) — the case
        // the greeting cannot cover, because the greeting names one course.
        // Nothing for a course without one, so a folder with neither sends
        // only the first paragraph (`howITeachPage.briefingInInstructions`).
        let withAPage: [String] = runner.coursesWithAHowITeachPage()
        var paragraphs: [String] = [AssistWording.editingPagesAndBackingUp]
        if let reference = referenceCourseParagraph(described) {
            paragraphs.append(reference)
        }
        if !withAPage.isEmpty {
            paragraphs.append(AssistWording.howITeachBriefing(courses: withAPage))
        }
        return paragraphs.joined(separator: "\n\n")
    }

    /// The reference courses' part of the briefing, or nil when there are none.
    private static func referenceCourseParagraph(_ described: [String]) -> String? {
        if described.isEmpty {
            return nil
        }
        var lines: [String] = []
        lines.append(
            "Some courses in this folder are kept for reference: they are read-only sources, "
            + "and Plantoir never deploys them."
        )
        lines.append("")
        for line in described {
            lines.append(line)
        }
        lines.append("")
        lines.append(
            "Address one by the name on the left. Reading them works as it does anywhere else; "
            + "anything that would change or deploy one is refused."
        )
        return lines.joined(separator: "\n")
    }

    // MARK: - JSON-RPC plumbing

    private static func success(id: Any?, result: [String: Any]) -> [String: Any] {
        var reply: [String: Any] = ["jsonrpc": "2.0", "result": result]
        if let id {
            reply["id"] = id
        }
        return reply
    }

    private static func failure(id: Any?, code: Int, message: String) -> [String: Any] {
        var reply: [String: Any] = ["jsonrpc": "2.0", "error": ["code": code, "message": message]]
        if let id {
            reply["id"] = id
        }
        return reply
    }

    private static func write(_ reply: [String: Any]) {
        guard let data = try? JSONSerialization.data(withJSONObject: reply),
              var text = String(data: data, encoding: .utf8) else {
            return
        }
        text.append("\n")
        FileHandle.standardOutput.write(Data(text.utf8))
    }
}

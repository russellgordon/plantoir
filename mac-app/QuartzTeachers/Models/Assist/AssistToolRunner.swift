import AppKit
import Foundation
import Observation

/// The twenty-three tools that exist — thirteen of them shown to the local
/// model — and what running one does.
///
/// Four rules shape this surface. They are inherited from the Windows work
/// rather than rediscovered, and every one of them is measured:
///
/// 1. **Nothing destructive exists.** No delete, no rename, no archive. In
///    testing the model reliably declined "delete the Unit 1 folder" — not from
///    judgement, but because it had no tool for it. Absence is the strongest
///    guardrail available, so it is the one relied on.
///
/// 2. **Publishing and unpublishing are separate tools, not a flag.** The one
///    genuinely dangerous failure ever observed was polarity inversion: asked
///    to HIDE a page, the model called publish with "include everything it
///    links to" set. A boolean is a coin flip under pressure; a verb is not. So
///    the verb is in the tool NAME, it is fixed at the point the tool is
///    routed, and it is carried by the plan all the way to the write — there is
///    no argument anywhere on this surface that could invert it. That boolean
///    is gone entirely now: how far each verb reaches is `AssistPublishPlanner`'s
///    rule, and no tool anywhere takes a boolean.
///
/// 3. **Every write that changes a page has a matching `plan_` tool that
///    changes nothing**, and the plan is written to be read aloud.
///
/// 4. **The coarse tools resolve their own links.** Given `resolve_links`,
///    `set_publish` and `publish_section` separately and asked to publish
///    tomorrow's class and everything it links to, the model chose
///    `publish_section` 8 times out of 8 — consistent, and wrong. Given one
///    `publish_class_on` that follows the links itself, it was right 8 out of
///    8.
///
/// Approval is declared by the tool, not kept in a list here. Only deploying
/// asks for a button: publishing is backed up and `undo_last_change` takes it
/// back, and a gate in front of every write teaches a teacher to click through
/// gates, which is worse than having no gate at all.
///
/// Observable for one property's sake: `conversationBackupURL` appears part way
/// through a conversation, the moment the first write saves a copy, and the
/// window's Restore banner has to appear with it rather than at whatever redraw
/// happens along next.
@Observable
@MainActor
final class AssistToolRunner {

    // MARK: - Stored properties

    /// Which client this runner is answering.
    ///
    /// The tools are one surface with two clients, and this is the ONE thing
    /// that differs beyond the length of the list: a reference course is not
    /// shown to the local model at all (decision d), while a Claude, Codex or GitHub Copilot
    /// session is told about it on purpose, because reading one is the point
    /// of keeping it. `list_courses` is the only tool that asks.
    ///
    /// Defaults to `.local`, so the only caller that has to say anything is
    /// the MCP server.
    ///
    /// **`.menu` is the third client (#457 batch B):** Section ▸ Publish
    /// Pages…, Hide Pages…, Publish Class for a Date…, Rebuild Preview, Undo
    /// Last Change, Add Class… (Add Next Class until #897), Re-date Classes…
    /// and Make Room for Classes…. The menu builds its call in code (`SectionVerbs`) and runs
    /// it through `run(call:)`, so the reference-course gate and every check
    /// in the tool are the ones the assistant meets — and a teacher who
    /// declined the assistant can use every one of them. It behaves as
    /// `.local` everywhere but three: its sentences are not a conversation
    /// (the `…FromTheMenu` twins in `AssistWording`), it saves a copy of the
    /// course before EVERY change rather than once per conversation, named
    /// for the menu (`BackupMaker.menu`), and it never leaves a request for
    /// class dates in the assistant's window — the section window asks first.
    nonisolated enum Surface: Sendable {
        case local
        case mcp
        case menu
    }

    private let surface: Surface

    /// On `.menu`: which menu the running item is in (#990, "name the real
    /// menu"), set by `SectionVerbs.perform` from `SubjectMenuLayout` for the
    /// length of one call, so the copy it saves and its trail line name
    /// Section or Classes. Section otherwise.
    var menuMakingTheChange: SubjectMenuLayout.Menu = .section

    /// On `.menu`: the course of the section the running item was chosen
    /// on, set by `SectionVerbs.perform` for the length of one call (#1027),
    /// so a sentence with no course of its own, Undo Last Change's "nothing
    /// to undo", names the menus as that course's menu bar titles them (the
    /// Section or Meetings menu in a club). nil otherwise.
    var menuSelectedCourseCode: String?

    /// Where the courses are.
    private let workspace: WorkspaceModel

    /// Building a preview and putting a site on the web.
    private let siteWork: AssistSiteWork

    /// What makes a PDF or a picture of its page (#1254).
    private let materialsWork: AssistMaterialsWork

    /// What this conversation has changed, so `undo_last_change` can take it
    /// back.
    private let history: AssistChangeHistory = AssistChangeHistory()

    /// How a timetable's link is fetched. A test replaces it, so no suite
    /// reaches the network.
    @ObservationIgnored var fetchATimetable: SectionScheduleSource.Fetch = SectionScheduleSource.networkFetch

    /// How the day "tomorrow" is counted from is READ, rather than what it
    /// was when this runner was made.
    ///
    /// A function rather than a date, because this object outlives a day. It
    /// is built once per conversation and once per `--mcp-stdio` process, and
    /// a stored date meant a window left open across midnight resolved
    /// "tomorrow" against the day the conversation BEGAN — publishing the
    /// wrong class and reporting success. Injectable so a test is not a
    /// different test depending on when it runs, and so a test can MOVE it.
    private let readToday: () -> CalendarDay

    /// How a scheduled deploy reaches launchd. Injectable for the same reason
    /// the app's own schedule sheet injects it: a test that really bootstrapped
    /// an agent would leave one on the machine running the suite.
    private let launchControl: LaunchControlRunning

    /// Opens a new "Plantoir" window — present ONLY for the local in-app
    /// assistant (threaded in from `AssistWindowView`'s own `@Environment
    /// (\.openWindow)`), nil for every other caller.
    ///
    /// MCP (`Plantoir --mcp-stdio`) never constructs a Scene graph at all —
    /// `openWindow` would have nothing to act on — and a scheduled deploy
    /// runs with the app closed. Both keep the old silent fallback. Only
    /// the local assistant can make good on "do the same thing as pressing
    /// the Deploy button", because it alone is running inside a real,
    /// on-screen app session.
    private let openMainWindow: (@MainActor () -> Void)?

    /// The backup this conversation has already made of each course it has
    /// changed, by course code.
    ///
    /// One runner is built per assistant window, so this is per-conversation
    /// state — and that is the whole point: a course full of images makes a
    /// slow, fat zip, and a chat with six commands in it used to make six
    /// near-identical ones. The first write of a conversation saves a copy;
    /// every later write in the same conversation is covered by that copy and
    /// the undo history, so it makes none. A conversation that only reads
    /// makes none at all.
    private var conversationBackups: [String: URL] = [:]

    /// The front pages a change of this conversation was refused
    /// (#1175), by section, each with the class it still showed. Asked again,
    /// only these are tried: any other front page that shows an older class
    /// than the newest is as the teacher wants it.
    private var frontPagesLeftBehind: [String: FrontPageRefused] = [:]

    /// A front page a change of this conversation was refused.
    private struct FrontPageRefused {

        // MARK: - Stored properties

        /// The class it still showed.
        let shown: String

        /// How many changes the conversation had made before that one, which
        /// is how many are left once its own undo takes it back.
        let changesBefore: Int

        /// Whether the course remembers it too (`FrontPageLeftBehind`): from
        /// an assistant at once, from the menu at Done.
        var isInTheCourse: Bool
    }

    /// The menu's runner: whether the running call goes on with the change
    /// just put back, as Try Again does (#1068), set for one call by `SectionVerbs`.
    @ObservationIgnored var isTryingAgain: Bool = false

    /// The menu's runner: the copy the last change saved, which its Try Again
    /// uses, or replaces when it was saved before another change finished and
    /// so does not hold that one (`missesAChange`).
    @ObservationIgnored private var copyOfTheLastMenuChange: (courseCode: String, fileURL: URL, missesAChange: Bool)?

    /// The most recent backup this conversation made, for a window that wants
    /// to offer the teacher a way back to where the chat started. Nil until
    /// the conversation changes something.
    private(set) var conversationBackupURL: URL?

    /// The course whose copy is being saved RIGHT NOW, for the line the
    /// window shows under its three dots (#351) — nil the rest of the time,
    /// including after a copy that failed.
    ///
    /// A course full of pictures takes real time to zip (9.7 s for Russell's
    /// ICS4U), and a wait with nothing on screen but dots reads as a hang.
    private(set) var courseBeingBackedUp: String?

    /// The copy under way for each course, so that a second write arriving
    /// while the first is still zipping waits for THAT copy rather than
    /// making another (#351).
    ///
    /// New with #351: while the zip held the main thread, nothing else could
    /// run until it finished. Off the main actor, an outside assistant's
    /// second call can arrive at the await — and without this, one
    /// conversation would make two near-identical zips of the same course.
    /// A copy that FAILED is never remembered: the next write tries again.
    @ObservationIgnored private var backupsInFlight: [String: Task<URL?, Never>] = [:]

    /// Why the newest copy of each course could not be saved, by its code;
    /// none once one is saved. `BackupStopped` says it.
    @ObservationIgnored private var backupProblems: [String: Error] = [:]

    /// How a course is copied. `CourseArchiver.backUpCourse` in the app; a
    /// test replaces it with one it can hold part-way, to see what the
    /// window is shown while a copy is being saved.
    @ObservationIgnored var backUpACourse: @MainActor (Course, URL, BackupOccasion) async throws -> URL = {
        course, coursesDirectoryURL, occasion in
        return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
    }

    /// What getting a section ready for the start of the year does once its
    /// copy is saved (#912 eve-b): nothing in the app; a test holds the run
    /// there, as `StartOfYearPreparation.carryOut`'s `whenTheCopyIsSaved`
    /// holds Go.
    @ObservationIgnored var whenTheStartOfYearCopyIsSaved: @MainActor () async -> Void = {}

    /// Whether a change is followed by bringing the section's preview up to
    /// date — true everywhere but one call: the classes a teacher ticks to
    /// hide at Deploy (#475), where the deploy builds the site anyway and a
    /// preview started first would be stopped again a moment later. Not an
    /// argument and not in any schema: the menu sets it in code, around that
    /// one call.
    @ObservationIgnored var previewFollowsAChange: Bool = true

    /// Whether the running hide is of the classes a teacher unticked at
    /// Deploy: what could not be hidden is then called that, never the pages
    /// ticked (ruling 226.1). Set in code around that one call, as above.
    @ObservationIgnored var hidesWhatWasUntickedAtDeploy: Bool = false

    /// How many times this runner has written the teacher's files WITHOUT
    /// adding an undo entry (#531): Make Room for Classes (which records none
    /// on purpose), an undo that put some files
    /// back but kept its entry because others were in the way, and a publish
    /// or hide that wrote pages and then stopped part way (#412, whose entry
    /// is abandoned on the throw). The Section menu reads it beside the undo
    /// list's depth, so "the workspace wrote something" is one signal rather
    /// than a flag per verb: until #531 the depth alone decided, and every
    /// one of these was written to the trail as "changed nothing".
    @ObservationIgnored private(set) var writesWithNoNewUndoEntry: Int = 0

    /// Which conversation or session this runner is, for the app-wide undo
    /// list's `madeBy` (#899): one runner is one window's conversation, one
    /// `--mcp-stdio` process or one menu runner.
    @ObservationIgnored private let undoSessionID: String = UUID().uuidString

    /// Edit ▸ Undo and Edit ▸ Redo on the built-in assistant window's
    /// working folder (#899 u7-16, ruling 15 as replaced): set by the
    /// window's session (`AssistSession`). `undo_last_change` on `.local`
    /// is Edit ▸ Undo through it, and the window's "redo that" is Edit ▸
    /// Redo. nil on every other surface: an outside assistant keeps its own
    /// undo (Round 27 number 5), and Section ▸ Undo Last Change its own.
    @ObservationIgnored var editUndoFromThisWindow: (@MainActor (UndoDirection) async -> EditUndoForTheWindow)?

    /// Whether the newest `undo_last_change` run through the window's Edit ▸
    /// Undo moved a step (the review of u7-16, LOW 1): only then is "put it
    /// back" straight after it Edit ▸ Redo. False for a greyed or refused
    /// Undo, and on every other surface.
    @ObservationIgnored private(set) var theLastUndoMovedAStep: Bool = false

    // MARK: - Computed properties

    /// The section of the change `undo_last_change` would take back next, or
    /// nil when there is none — for Section ▸ Undo Last Change, which is live
    /// only on the section that change was made in.
    var lastChange: (courseCode: String, sectionNumber: Int)? {
        guard let pending = history.nextToUndo else {
            return nil
        }
        return (pending.courseCode, pending.sectionNumber)
    }

    /// The maker of a step this runner makes, for the door (#899, U3). An
    /// outside assistant's change is no step (#899 M7, Round 27 numbers 3
    /// and 5): the same door, nothing appended to the Undo list, and its
    /// own `undo_last_change` takes it back from `history`.
    func undoMaker(_ actionKey: String) -> UndoStepMaker {
        switch surface {
        case .menu:
            return UndoStepMaker(madeBy: "menu", action: actionKey)
        case .local:
            return UndoStepMaker(madeBy: "builtInAssistant:" + undoSessionID, action: actionKey)
        case .mcp:
            return UndoStepMaker.outsideAssistant(actionKey)
        }
    }

    /// How many changes the undo list holds — so the Section menu can tell
    /// a call that changed something from one that did not, for its line on
    /// the trail.
    var changeCount: Int {
        return history.changes.count
    }

    /// Whether this conversation has saved a copy to go back to yet.
    var hasConversationBackup: Bool {
        return conversationBackupURL != nil
    }

    /// Every backup this conversation has made, one per course it changed —
    /// the ones a delete must leave alone while the window is open (#242).
    var backupsThisConversationMade: [URL] {
        var made: [URL] = []
        for (_, backupURL) in conversationBackups {
            made.append(backupURL)
        }
        return made
    }

    /// The day a relative word is counted from, read afresh every time it is
    /// asked for.
    ///
    /// Not observable, and deliberately: `@Observable` tracks a computed
    /// property through the stored ones it READS, and this one reads a `let`
    /// closure, so there is nothing to track. A view that displayed it would
    /// not redraw when the day turned. Nothing displays it today —
    /// `AssistAgent` is the only reader.
    ///
    /// Readable from outside because `AssistAgent` settles the day of a call
    /// BEFORE the plan twin and the act both run against it, and the two must
    /// use the same clock: a second reading of the machine's own clock there
    /// would be a second clock in the process, and every test that pins this
    /// one would stop pinning what the teacher's request resolves to.
    var today: CalendarDay {
        return readToday()
    }

    /// The courses in the working folder, each with its settings AS SAVED
    /// NOW — read from disk at the moment it is asked for (GitHub #322).
    ///
    /// The ONLY way this file reads the course list, and a source test holds
    /// it to that. The runner's model is made once, when the assistant's
    /// window opens or the outside-assistant server starts, and a Save in
    /// Course Settings never reaches it; reading at the call is what stops a
    /// destination changed to a folder being refused as "never deployed to
    /// Netlify", the approval card naming the old destination, and an outside
    /// assistant's deploy going, silently, to where the course USED to deploy.
    /// Structural rather than one call at the top of `run`: there are six
    /// public ways in, and a seventh added later would be a stale reader
    /// nobody noticed. Each reading costs one directory listing and one small
    /// JSON file per course (measured in docs 10), at human pace. A runner is
    /// never built over a window's model — `init` asserts it — because the
    /// reading leaves a window's copy alone, and such a runner would miss
    /// every write made outside this process.
    private var coursesAsSavedNow: [Course] {
        workspace.readCoursesAsSavedNow()
        return workspace.courses
    }

    /// The tools, as the LOCAL model sees them.
    ///
    /// Thirteen of the twenty-three that exist. A small local model routes worse
    /// the more it is shown, so anything it never has to NAME is kept off the
    /// list: the seven `plan_` twins, which plan mode calls in code, and three
    /// more — `remember_timetable`, whose dates must come from a teacher rather
    /// than from a model, and `re_date_classes` and `open_in_obsidian` (#610,
    /// measured), whose phrasings are matched in code. All of them still run when they are called by CODE — plan mode,
    /// a matched phrasing, or Claude Code over MCP. A model in a section
    /// window that names one of them is refused (#327,
    /// `AssistAgent.sayTheModelNamedAToolItWasNotOffered`).
    var definitions: [AssistToolDefinition] {
        return AssistToolRunner.localTools
    }

    /// What Open in Obsidian asks of the world outside the app (#610): this
    /// runner's own model's, so `open_in_obsidian` asks whether Obsidian is
    /// on this Mac the way the route does, and a test can answer instead.
    var obsidianOpening: ObsidianOpening {
        get {
            return workspace.obsidianOpening
        }
        set {
            workspace.obsidianOpening = newValue
        }
    }

    /// The tools the MCP client sees: everything that exists, plus the ones
    /// it alone is offered — some asking for judgement a small local model has
    /// no business making, the rest simply never needed by a window scoped to
    /// one section, or already reachable there through a fixed phrasing.
    var mcpDefinitions: [AssistToolDefinition] {
        return AssistToolRunner.mcpTools
    }

    // MARK: - Initializer

    init(workspace: WorkspaceModel,
         siteWork: AssistSiteWork? = nil,
         materialsWork: AssistMaterialsWork = AssistMaterialsLauncher(),
         today: @escaping () -> CalendarDay = { return CalendarDay.today() },
         launchControl: LaunchControlRunning = LaunchControl(),
         openMainWindow: (@MainActor () -> Void)? = nil,
         surface: Surface = .local) {
        // Never over a window's model (#322 review, L3): the per-call read
        // refuses one, to keep its unsaved edits, so a runner built over it
        // would quietly miss every write made outside this process.
        assert(
            !WorkspaceModel.isShownInAWindow(workspace),
            "AssistToolRunner is built over its own WorkspaceModel, never a window's"
        )
        self.surface = surface
        self.workspace = workspace
        self.siteWork = siteWork ?? AssistToolchainWork(
            workspace: workspace, aServedPreviewHoldsADeployBack: surface != .mcp
        )
        self.materialsWork = materialsWork
        self.readToday = today
        self.launchControl = launchControl
        self.openMainWindow = openMainWindow
    }

    // MARK: - Functions

    /// The tool by that name, or nil when there is none.
    ///
    /// Looks through everything either client may call, because `run(call:)`
    /// runs everything either client may call — and the approval gate reads
    /// `needsApproval` off whatever this hands back. A name that does not look
    /// up is a write that never meets its gate.
    func definition(named name: String) -> AssistToolDefinition? {
        for tool in AssistToolRunner.mcpTools where tool.name == name {
            return tool
        }
        return nil
    }

    /// The code of the course this working folder holds under this name — as
    /// the FOLDER spells it — or nil when it holds none.
    ///
    /// **A READING, not a guard.** It refuses nothing, changes nothing and is
    /// asked by nobody here: the one caller is `AssistAgent`, which has to
    /// choose between two sentences — one that ends "open that course in
    /// Plantoir" and one that says there is no such course to open. The rule
    /// about which courses a window may act on lives in the AGENT and must
    /// stay there, because this runner also answers Claude Code over
    /// `--mcp-stdio`, where the course genuinely is the caller's to choose.
    /// Deleting this in the belief that it is the guard would take away the
    /// question and leave the guard where it is.
    ///
    /// It hands back the CODE rather than a yes or no because the sentence it
    /// feeds is read by a teacher looking at their sidebar: a model that
    /// answered `mcv4u` should not produce "Open mcv4u's section in Plantoir",
    /// naming something that appears nowhere on screen. The same courtesy the
    /// window's own code already gets on the approval card.
    ///
    /// Compared the way `locate` compares — `whitespacesAndNewlines`, because
    /// `text(_:in:)` trims those before `locate` sees the value — and for that
    /// reason: two answers to "is this the same course" is one more than a
    /// working folder can afford.
    func knownCourseCode(matching code: String) -> String? {
        let wanted: String = code.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        for candidate in coursesAsSavedNow where candidate.code.lowercased() == wanted {
            return candidate.code
        }
        return nil
    }

    /// What pressing the button would do, for the two acts that ask for one.
    ///
    /// Said in the teacher's terms and naming the real destination: "publishes
    /// to the folder you chose" tells a teacher with two courses nothing at
    /// all.
    func explain(call: AssistToolCall) -> String {
        let arguments: [String: Any] = call.argumentValues
        let code: String = text("course", in: arguments)
        // The section the call will act on: the one named, or a course's
        // only section when none was named, exactly as `locate` reads it
        // (#865). A missing section used to be read as 0 here, so a card for
        // a one-section course said "Section 0" about a deploy that would go
        // to Section 1.
        let namedSection: Int? = number("section", in: arguments)
        var number: Int = namedSection ?? 0
        var sectionWords: String = " Section \(number)"
        switch locate(arguments) {
        case .success(let located):
            number = located.sectionNumber
            sectionWords = " Section \(number)"
        case .failure:
            if namedSection == nil {
                // No section named and more than one to choose from: the
                // card names none rather than one that does not exist, and
                // the tool itself says which ones there are.
                sectionWords = ""
            }
        }

        switch call.function.name {
        case "deploy_section":
            // Two sentences, and neither of them restates the request.
            //
            // This has been cut twice. It began as a label with two paragraphs
            // of warning stapled to it — "the one thing that changes what
            // students see, and Plantoir cannot take it back for you" — which
            // announces a limitation of the app to somebody who has already
            // decided, and second-guesses their order of work. It then became
            // "OK, I'll deploy CIA4U Section 3 to Netlify." plus the same two
            // sentences, which read oddly against the "Shall I deploy?" that
            // the agent says next: agreeing to do a thing and then asking
            // permission for it.
            //
            // So what is left is the fact and the advice. The act itself is
            // named by the question that follows this, and the section is on
            // the window's own title bar.
            //
            // `code` and `number` are deliberately unused here. Leave them:
            // `schedule_deploy` below needs both, and the one thing this text
            // must never become is a description of a tool.
            return AssistWording.deployApproval
        case "schedule_deploy":
            // EVERY place the deploy goes, by type (#396) — the card said
            // only the primary until then, and a course that deploys to
            // Netlify and Cloudflare Pages read "to Netlify".
            var destination: String = "the web"
            for course in coursesAsSavedNow where course.code.lowercased() == code.lowercased() {
                destination = AssistToolRunner.everyDestination(of: course)
            }
            let raw: String = text("when", in: arguments)
            let when: String = AssistToolRunner.moment(named: raw)
                .map { moment in ScheduledDeploy.dayAndTimeText(moment) } ?? raw
            let card: String = AssistWording.scheduleDeployCard(code + sectionWords, to: destination, at: when)
            // The deploy this one would replace, if there is one (issue #195).
            // The card is the only moment before anything is written, so it is
            // the only place the teacher can still change their mind about it.
            guard let newMoment = AssistToolRunner.moment(named: raw) else {
                return card
            }
            var filedCode: String = code
            for course in coursesAsSavedNow where course.code.lowercased() == code.lowercased() {
                filedCode = course.code
            }
            // This working folder's deploy only (#237): another folder's of
            // the same section is left standing, so it is not "replaced".
            guard let workingFolderURL = workspace.workspaceURL,
                  let replacing = ScheduledDeploy.momentBeingReplaced(
                      courseCode: filedCode, sectionNumber: number, by: newMoment,
                      inWorkingFolder: workingFolderURL
                  ) else {
                return card
            }
            return card + " " + AssistWording.scheduleReplaces(
                moment: ScheduledDeploy.dayAndTimeText(replacing)
            )
        default:
            return "Run \(call.function.name)."
        }
    }

    /// Tools that may still be run on a course kept for reference, although
    /// they are not read-only.
    ///
    /// Four of them, each for its own reason, and all four are contract DATA
    /// (`shared-rules.json` → `referenceCourses.refusal.toolsStillAllowed`)
    /// rather than a judgement made here — a test asserts that the
    /// non-`readOnly` tools minus these four are exactly the set the gate
    /// refuses, so adding a tool fails the suite rather than opening a hole.
    ///
    /// * `rebuild_preview` — a reference course may be previewed; that is how
    ///   a teacher reads last year's pages with their images and links. It
    ///   writes into the build tree, never into the course.
    /// * `back_up_course` — it reads the course and writes a zip OUTSIDE it.
    /// * `cancel_scheduled_deploy` — **gate by direction.** This is the act
    ///   that STOPS a deploy, and refusing it would strand an alarm set before
    ///   the course was marked, with no way to turn it off from the app.
    /// * `typeset_pdf` — it writes outside every course and refuses a place
    ///   inside one (`AssistMaterials.reasonNotToWrite`), and names none. Judged
    ///   like `undo_last_change`, by the last change made, it would be refused
    ///   for a course it never touches (#1254).
    static let toolsAllowedOnAReferenceCourse: Set<String> = [
        "rebuild_preview",
        "back_up_course",
        "cancel_scheduled_deploy",
        "typeset_pdf",
    ]

    /// The two tools that put a site on the web, so the write gate can say
    /// which of the two refusals applies.
    ///
    /// Their `plan_` twins are read-only and so never meet the gate; they are
    /// refused in `scheduleRequest` instead, with the same deploy sentence, so
    /// a plan never describes a deploy that cannot happen.
    static let toolsThatDeploy: Set<String> = ["deploy_section", "schedule_deploy"]

    /// Whether this call would write to a course that is kept for reference.
    ///
    /// Gated on the tool's OWN `readOnly` flag, never on a hand-kept list of
    /// names — the same reasoning the window binding uses for gating on the
    /// schema, and for the same reason: a list somewhere else is a list
    /// somebody forgets on the day they add a tool.
    ///
    /// **Never gated on "is this the course the session greeted".** There is
    /// no such binding over MCP — a session is scoped to the working folder —
    /// and inventing one here in order to except it would take away the
    /// capability a reference course exists for, which is being READ by a
    /// Claude, Codex or GitHub Copilot session working in the live course.
    private func courseKeptForReference(namedIn call: AssistToolCall) -> Course? {
        guard let tool = definition(named: call.function.name) else {
            return nil
        }
        if tool.readOnly {
            return nil
        }
        if AssistToolRunner.toolsAllowedOnAReferenceCourse.contains(tool.name) {
            return nil
        }
        var code: String = AssistToolRunner.text("course", in: call.argumentValues)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if code.isEmpty {
            // **A write tool that names no course is gated by the course it
            // would actually TOUCH.** Exactly one exists — `undo_last_change`
            // declares no parameters at all — and what it would touch is the
            // change waiting in this conversation's history, which knows its
            // own course. Reading the argument and giving up when it is empty
            // was fail-OPEN on the argument, and the test that "proved"
            // otherwise passed a `course` the schema does not have.
            //
            // Nothing else may join it quietly: a test asserts that
            // `undo_last_change` is the ONLY non-read-only tool without a
            // `course` parameter, so a future one fails the suite rather than
            // slipping past this.
            guard let pending = history.nextToUndo else {
                return nil
            }
            code = pending.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        if code.isEmpty {
            return nil
        }
        for candidate in coursesAsSavedNow
        where candidate.code.lowercased() == code.lowercased() && candidate.isKeptForReference {
            return candidate
        }
        return nil
    }

    /// Run one tool.
    func run(call: AssistToolCall) async -> AssistToolOutcome {
        let arguments: [String: Any] = call.argumentValues
        // The app-wide list read off the main actor first, so a step this
        // call makes reads on from there (#899, U3; `JournaledStep`).
        await JournaledStep.readTheListAhead(forWorkingFolderAt: workspace.workspaceURL)

        // Nothing writes to a course kept for reference, whichever client is
        // calling. First, before the tool is dispatched at all: a refusal that
        // arrives after the work has started is not a refusal.
        if let reference = courseKeptForReference(namedIn: call) {
            // Two sentences, chosen by what was ASKED FOR rather than by what
            // was refused. "It is never deployed" answers a question nobody
            // asked of "add a class to ICS3U", and "it stays as it is" leaves
            // a teacher who asked for a deploy wondering whether deploying it
            // later would work.
            if AssistToolRunner.toolsThatDeploy.contains(call.function.name) {
                return AssistToolOutcome.refused(
                    AssistWording.deployRefusedForAReferenceCourse(course: reference.displayCode)
                )
            }
            return AssistToolOutcome.refused(
                AssistToolRefusal.keptForReference(reference.displayCode).message
            )
        }

        // A change from an outside assistant while a site of the course is
        // being built elsewhere (#433) — refused here, before anything is
        // backed up or written, so a refusal never follows a change.
        if let heldBack = outsideChangeHeldBack(call) {
            return heldBack
        }

        // The assistant's change while the Section menu is changing the same
        // section (#457's ruling: the menu route has its own claim, and the
        // two undo lists must not interleave). Before anything is written.
        if let heldBack = menuChangeHeldBack(call) {
            return heldBack
        }

        switch call.function.name {
        case "list_pages":
            return listPages(arguments)
        case "read_page":
            return readPage(arguments)
        case "check_section":
            return checkSection(arguments)
        case "plan_publish_class_on":
            return planPublishClassOn(arguments)
        case "publish_class_on":
            return await publishClassOn(arguments)
        case "plan_publish_pages":
            return await planPublishPages(arguments)
        case "publish_pages":
            return await publishPages(arguments)
        case "plan_unpublish_pages":
            return await planUnpublishPages(arguments)
        case "unpublish_pages":
            return await unpublishPages(arguments)
        case "rebuild_preview":
            return await rebuildPreview(arguments)
        case "undo_last_change":
            // The built-in assistant's "undo that" is Edit ▸ Undo on its
            // window's working folder (#899 u7-16, ruling 15 as replaced).
            theLastUndoMovedAStep = false
            if surface == .local, let editUndo = editUndoFromThisWindow {
                let answer: EditUndoForTheWindow = await editUndo(UndoDirection.backward)
                if case .moved = answer {
                    theLastUndoMovedAStep = true
                }
                return Self.outcome(ofTheWindows: answer, direction: UndoDirection.backward)
            }
            return await undoLastChange()
        case "deploy_section":
            return await deploySection(arguments)
        case "plan_scheduled_deploy":
            await readTheTokenStore()
            return planScheduledDeploy(arguments)
        case "schedule_deploy":
            await readTheTokenStore()
            return scheduleDeploy(arguments)
        case "cancel_scheduled_deploy":
            return cancelScheduledDeploy(arguments)
        case "read_remembered_timetable":
            return readRememberedTimetable(arguments)
        case "plan_remember_timetable":
            return planRememberTimetable(arguments)
        case "remember_timetable":
            return await rememberTimetable(arguments)
        case "plan_add_next_class":
            return planAddNextClass(arguments)
        case "plan_re_date_classes":
            return await planReDateClasses(arguments)
        case "re_date_classes":
            return await reDateClasses(arguments)
        case "roll_over_section":
            return await rollOverSection(arguments)
        case "add_next_class":
            return await addNextClass(arguments)
        case "explain_publishing":
            return explainPublishing(arguments)
        case "back_up_course":
            return await backUpCourse(arguments)
        case "plan_make_room_for_classes":
            return planMakeRoomForClasses(arguments)
        case "make_room_for_classes":
            return await makeRoomForClasses(arguments)
        case "plan_add_classes":
            if let question = addClassesQuestion(arguments) {
                return AssistToolOutcome.couldNotRead(question.forTheModel, showingTheTeacher: question.forTheTeacher)
            }
            return planAddNextClass(addClassesArguments(from: arguments))
        case "add_classes":
            if let question = addClassesQuestion(arguments) {
                return AssistToolOutcome.refused(question.forTheModel, showingTheTeacher: question.forTheTeacher)
            }
            return await addNextClass(addClassesArguments(from: arguments), actionKey: "addClasses")
        case "list_courses":
            return listCourses()
        case "list_recent_changes":
            return listRecentChanges()
        case "read_timetable":
            return await readTimetable(arguments)
        case "plan_sync_page_dates":
            return planSyncPageDates(arguments)
        case "sync_page_dates":
            return await syncPageDates(arguments)
        case "list_curriculum_expectations":
            return listCurriculumExpectations(arguments)
        case "plan_curriculum_mentions":
            return planCurriculumMentions(arguments)
        case "add_curriculum_mentions":
            return await addCurriculumMentions(arguments)
        case "read_guide":
            return readGuide(arguments)
        case "typeset_pdf":
            return await typesetPDF(arguments)
        case "picture_of_pdf_page":
            return await pictureOfPDFPage(arguments)
        case "read_how_i_teach":
            return readHowITeach(arguments)
        case "plan_write_how_i_teach":
            return planWriteHowITeach(arguments)
        case "write_how_i_teach":
            return await writeHowITeach(arguments)
        case "plan_prepare_for_start_of_year":
            return planPrepareForStartOfYear(arguments)
        case "prepare_for_start_of_year":
            return await prepareForStartOfYear(arguments)
        case "open_in_obsidian":
            return await openInObsidian(arguments)
        default:
            return AssistToolOutcome.couldNotRead(
                "There is no tool called “\(call.function.name)”."
            )
        }
    }

    // MARK: - Looking around

    private func listPages(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }

        let filter: String = text("matching", in: arguments).trimmingCharacters(in: .whitespaces)
        var paths: [String] = []
        for pageURL in ClassPages.pagesTheAssistantLists(forSection: located.sectionNumber, in: located.course) {
            let path: String = AssistSectionGraph.relativePath(
                of: pageURL, workspaceURL: workspace.workspaceURL
            )
            if filter.isEmpty || path.localizedCaseInsensitiveContains(filter) {
                paths.append(path)
            }
        }

        let where_: String = "\(located.course.code) Section \(located.sectionNumber)"
        if paths.isEmpty {
            let reason: String = filter.isEmpty
                ? AssistWording.sectionHasNoPages(where_)
                : AssistWording.noPageMatches(filter, in: where_)
            return AssistToolOutcome.read(AssistWording.nothingMatchedInASection(where_), detail: reason)
        }

        var listed: [String] = []
        for path in paths {
            if listed.count == AssistToolRunner.mostPagesListed {
                break
            }
            listed.append(path)
        }
        var detail: String = listed.joined(separator: "\n")
        if paths.count > listed.count {
            detail += "\n\n" + AssistWording.morePagesThanListed(paths.count - listed.count, of: paths.count)
        }

        return AssistToolOutcome.read(AssistWording.foundPages(paths.count, in: where_), detail: detail)
    }

    private func readPage(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }

        let title: String = text("page", in: arguments)
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        // "What does Unit 2, Day 3 link to?", matched in code (#167). The
        // argument is in no schema; without it, this function is what it was.
        if text("answer", in: arguments) == AssistCardCommand.linksAnswer {
            return linksOnAPage(
                titled: title, asTyped: text(AssistCardCommand.linksAsTypedArgument, in: arguments),
                in: graph, located: located
            )
        }
        guard let page = graph.page(titled: title) else {
            // The model gets another lap, so it is told where the titles are;
            // the teacher never reads a tool's name.
            let refusal: String = AssistToolRefusal.noSuchPage(
                title, located.course.code, located.sectionNumber
            ).message
            return AssistToolOutcome.couldNotRead(
                refusal + " Use list_pages to find its exact title.", showingTheTeacher: refusal
            )
        }
        guard var body = try? String(contentsOf: page.fileURL, encoding: .utf8) else {
            return AssistToolOutcome.couldNotRead("“\(page.displayTitle)” could not be read.")
        }

        // A whole course does not fit in a small model's context, and a page
        // truncated with a note is far better than a question answered from
        // the half of the page that happened to fit.
        if body.count > AssistToolRunner.mostCharactersRead {
            body = String(body.prefix(AssistToolRunner.mostCharactersRead))
                 + "\n\n…the rest of this page was left out; it is longer than the assistant can read at once."
        }

        return AssistToolOutcome.read(
            "Read “\(page.displayTitle)”.",
            detail: "\(page.relativePath)\n\n\(body)"
        )
    }

    /// The answer to "what does <page> link to?", given in full, in code, and
    /// the end of the turn (#167).
    ///
    /// Every link is listed once, in the order the page has them, by the name
    /// a teacher sees for the page it reaches; a link to a page students
    /// cannot see is marked a draft, and a link that reaches NO page is marked
    /// as leading nowhere. **What "leads nowhere" means is stated here once:**
    /// a wiki-link whose target is neither a page of this section (by file
    /// name, whatever the capitals, or a folder with a landing page) nor any
    /// FILE of that name, whatever the capitals, in the course's folder — a
    /// folder with no landing page is not a page and leads nowhere. No extension rule is
    /// involved — "Lab 1.2" is a page and "diagram.png" a picture because of
    /// what is on disk, not because of how they are spelt — and a link to a
    /// picture or a handout that exists is not listed at all, since it is not
    /// a page. Links written as examples inside code are not links
    /// (`AssistSectionGraph.linksAsWritten`, which since #313 reads through
    /// the one mask every reader shares, `WikiLinkRewriter.linkMatches` — its
    /// old stripper dropped 22 real links on four ICS4U pages).
    ///
    /// **The turn ends here** (`AssistToolOutcome.answered`), in every branch.
    /// The model was never asked; handing back would give it a tool result with
    /// no question in front of it. The `detail` names the page all the same, so
    /// a follow-up turn about "it" has something to refer to.
    ///
    /// `asTyped` is "the Water Cycle page" when the card stripped it to
    /// "Water Cycle": only when THAT finds nothing are the phrase's other
    /// readings tried ("The Water Cycle", "Scratch Page"), and only when none
    /// of them finds anything is the teacher told no page is called that
    /// (fix review F1).
    private func linksOnAPage(titled title: String,
                              asTyped: String,
                              in graph: AssistSectionGraph,
                              located: Located) -> AssistToolOutcome {
        let course: String = located.course.code
        let section: String = "\(located.sectionNumber)"
        var candidates: [AssistSectionPage] = graph.pagesATeacherMayMean(title)
        if candidates.isEmpty && !asTyped.isEmpty {
            for alternative in AssistCardCommand.linksTitleAlternatives(asTyped: asTyped) where candidates.isEmpty {
                candidates = graph.pagesATeacherMayMean(alternative)
            }
        }
        if candidates.isEmpty {
            let sentence: String = AssistWording.noPageCalled(page: title, course: course, section: section)
            return AssistToolOutcome.answered(sentence, detail: sentence)
        }
        if candidates.count > 1 {
            var lines: [String] = [
                AssistWording.morePagesThanOneAreCalled(page: title, course: course, section: section),
            ]
            for candidate in candidates {
                lines.append("• " + candidate.relativePath)
            }
            let answer: String = lines.joined(separator: "\n")
            return AssistToolOutcome.answered(answer, detail: answer)
        }
        let page: AssistSectionPage = candidates[0]
        guard let body = try? String(contentsOf: page.fileURL, encoding: .utf8) else {
            let sentence: String = AssistWording.pageCouldNotBeRead(page: page.displayTitle)
            return AssistToolOutcome.answered(sentence, detail: sentence)
        }

        var lines: [String] = []
        var listedPages: Set<String> = []
        var filesInTheCourse: Set<String>? = nil
        for target in AssistSectionGraph.linksAsWritten(in: body) {
            if let linked = graph.pageALinkLeadsTo(target) {
                let identity: String = linked.fileURL.standardizedFileURL.path
                if linked.fileURL == page.fileURL || listedPages.contains(identity) {
                    continue
                }
                listedPages.insert(identity)
                if linked.isVisibleToStudents {
                    lines.append("• " + linked.displayTitle)
                } else {
                    lines.append("• " + linked.displayTitle + " — " + AssistWording.linkedPageIsADraft)
                }
                continue
            }
            // Not a page. A picture or a handout that is there is not a page
            // either, and is not listed; anything else leads nowhere.
            if filesInTheCourse == nil {
                filesInTheCourse = AssistToolRunner.fileNames(under: located.course.directoryURL)
            }
            var named: String = target
            if let lastSlash = target.lastIndex(of: "/") {
                named = String(target[target.index(after: lastSlash)...])
            }
            if filesInTheCourse?.contains(named.lowercased()) == true {
                continue
            }
            lines.append("• " + target + " — " + AssistWording.linkedPageIsMissing)
        }

        if lines.isEmpty {
            let sentence: String = AssistWording.pageLinksToNothing(page: page.displayTitle)
            return AssistToolOutcome.answered(sentence, detail: sentence)
        }
        let answer: String = AssistWording.pageLinksTo(page: page.displayTitle) + "\n"
            + lines.joined(separator: "\n")
        return AssistToolOutcome.answered(answer, detail: page.relativePath + "\n\n" + answer)
    }

    /// Whether this section has a page a teacher may mean by `title` — asked by
    /// `AssistAgent` before answering "What does The Water Cycle link to?" in
    /// code, since the matcher cannot see the pages (fix review F2).
    func sectionHasAPage(called title: String, course code: String, section number: Int) -> Bool {
        var course: Course? = nil
        for candidate in coursesAsSavedNow where candidate.code.lowercased() == code.lowercased() {
            course = candidate
        }
        guard let course else {
            return false
        }
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: number, in: course, workspaceURL: workspace.workspaceURL
        )
        return !graph.pagesATeacherMayMean(title).isEmpty
    }

    /// Every FILE name under a folder, lower-cased — what a link that is not a
    /// page is checked against before it is called one that leads nowhere.
    ///
    /// Files only, never folders: "[[Unit 3]]" written for a folder with no
    /// landing page reaches nothing on the site, so it must be marked, not
    /// dropped as though it were a picture (the implementation review's R2).
    /// Compared without regard to case, as the site resolves a link.
    static func fileNames(under folder: URL) -> Set<String> {
        var names: Set<String> = []
        guard let enumerator = FileManager.default.enumerator(
            at: folder, includingPropertiesForKeys: [.isDirectoryKey], options: [.skipsHiddenFiles]
        ) else {
            return names
        }
        while let entry = enumerator.nextObject() as? URL {
            let name: String = entry.lastPathComponent
            if name == "node_modules" {
                RestoreSwap.skipIfAFolder(enumerator, entry)
                continue
            }
            let values: URLResourceValues? = try? entry.resourceValues(forKeys: [.isDirectoryKey])
            if values?.isDirectory == true {
                continue
            }
            names.insert(name.lowercased())
        }
        return names
    }

    private func checkSection(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }

        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        let dangling: [AssistSectionLink] = graph.linksIntoHiddenPages()
        // Curriculum pages and Key Links (with what it lists) are left out of
        // groups 2 and 3, as Windows has always left them out of group 2
        // (`shared-rules.json` → `sectionCheck`, #96).
        let neverInTheAudit: Set<String> = AssistSectionGraph.pagesNeverInTheAudit(
            of: graph, in: located.course
        )
        let orphans: [AssistSectionPage] = graph.visiblePagesNothingLinksTo(leavingOut: neverInTheAudit)
        let missed: [AssistSectionPage] = graph.visiblePagesLinkedButMissed(leavingOut: neverInTheAudit)

        let visible: Int = graph.visiblePageCount
        var paragraphs: [String] = []
        paragraphs.append(AssistWording.studentsWouldSee(
            visible, in: "\(located.course.code) Section \(located.sectionNumber)"
        ))

        if dangling.isEmpty {
            paragraphs.append(AssistWording.everyLinkWorks)
        } else {
            var lines: [String] = []
            lines.append(AssistWording.linksToAPageThatIsNotThere(dangling.count))
            var listed: Int = 0
            for link in dangling {
                if listed == AssistToolRunner.mostListed {
                    lines.append(AssistWording.andSoManyMore(dangling.count - listed))
                    break
                }
                lines.append("• \(link.fromRelativePath)  →  \(link.toTitle)  (hidden)")
                listed += 1
            }
            lines.append(AssistWording.eitherPublishOrTakeTheLinkOff)
            paragraphs.append(lines.joined(separator: "\n"))
        }

        // Silence when nothing is stranded: the teacher asked what students
        // would see, and "every page is linked from somewhere" is only an
        // answer when it is bad news.
        if !orphans.isEmpty {
            var lines: [String] = []
            lines.append(AssistWording.visiblePagesLinkedFromNowhere(orphans.count))
            var listed: Int = 0
            for page in orphans {
                if listed == AssistToolRunner.mostListed {
                    lines.append(AssistWording.andSoManyMore(orphans.count - listed))
                    break
                }
                lines.append("• " + page.relativePath)
                listed += 1
            }
            paragraphs.append(lines.joined(separator: "\n"))
        }

        // The third group (#96), silent when empty for the same reason: a
        // page a class students cannot see links to, and no class they CAN
        // see links to, is a page a bulk change should have taken down with
        // those classes and did not. Its being empty is what proves "Get
        // Ready for the Start of the Year" — or anything else — finished.
        var missedForTheModel: String = ""
        var missedForTheTeacher: String = ""
        if !missed.isEmpty {
            missedForTheModel = AssistToolRunner.linkedOnlyFromHiddenClasses(missed, noun: .class)
            missedForTheTeacher = AssistToolRunner.linkedOnlyFromHiddenClasses(
                missed, noun: located.course.configuration.classNoun
            )
            paragraphs.append(missedForTheModel)
        }

        // What the preview is doing decides which of three things is worth
        // saying — and for one of them, that nothing is.
        //
        // This used to be one sentence behind one boolean, and the boolean was
        // "is the launcher running", which stays true for as long as the site
        // is SERVED. So a teacher looking at a finished preview was told their
        // pages would appear "once any rebuild in progress finishes", about a
        // rebuild that had finished minutes ago.
        let window = sectionWindow(for: located.course, sectionNumber: located.sectionNumber)
        switch window?.previewState() ?? .notRunning {
        case .building:
            paragraphs.append(AssistWording.previewIsBuildingNow(showing: visible))
        case .showing:
            // Nothing. They are looking at it.
            break
        case .notRunning:
            paragraphs.append(AssistWording.nothingIsBeingPreviewed)
        }

        let answer: String = paragraphs.joined(separator: "\n\n")
        // The teacher's copy says the course's own word; the model's stays
        // the class form (#267, #1031).
        var teachersAnswer: String = answer
        if !missedForTheTeacher.isEmpty {
            teachersAnswer = answer.replacingOccurrences(of: missedForTheModel, with: missedForTheTeacher)
        }

        // The whole answer, once, and the turn is over. This used to be a
        // read — a terse count for the transcript, a "Show me" disclosure
        // with the specifics, and then the model's own paraphrase of the same
        // facts as a second bubble. Three renderings of one answer, and the
        // only one a teacher actually read was the model's — which, being a
        // paraphrase, was also the only one that could get the facts wrong.
        // The answer is deterministic, so it is composed here and shown
        // as-is; a model lap after it could only restate it.
        return AssistToolOutcome(summary: teachersAnswer, detail: answer, shouldContinue: false)
    }

    // MARK: - The commonest request of all

    /// The third group's paragraph (#96), in one noun: the sentence, the
    /// pages, and what to do about them.
    static func linkedOnlyFromHiddenClasses(_ missed: [AssistSectionPage], noun: ClassNoun) -> String {
        var lines: [String] = []
        lines.append(AssistWording.linkedOnlyFromHiddenClasses(count: missed.count, noun: noun))
        var listed: Int = 0
        for page in missed {
            if listed == AssistToolRunner.mostListed {
                lines.append(AssistWording.andSoManyMore(missed.count - listed))
                break
            }
            lines.append("• " + page.relativePath)
            listed += 1
        }
        lines.append(AssistWording.linkedOnlyFromHiddenClassesWhatToDo(noun: noun))
        return lines.joined(separator: "\n")
    }

    /// The plan as rows for the Section menu's sheet (#524), or nil on any
    /// other surface — the assistant's card is text, and the model is never
    /// given a table — so an outcome off the menu is exactly what it was.
    private func planTableForTheMenu(_ plan: AssistPublishPlan, in course: Course) -> AssistPlanTable? {
        if surface != .menu {
            return nil
        }
        return plan.tabulated(
            noun: course.configuration.classNoun, fromTheMenu: true, courseDirectoryURL: course.directoryURL
        )
    }

    private func planPublishClassOn(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch classPlan(arguments) {
        case .failure(let refusal):
            offerTheDatesIfNoneAreOnFile(after: refusal)
            return AssistToolOutcome.couldNotRead(
                sayingWhy(refusal), showingTheTeacher: sayingWhyToTheTeacher(refusal)
            )
        case .success(let planned):
            // In the menu's own sheet too, in place of the table (ruling
            // 227.4): this is the one command of the menu that plans it.
            if planned.plan.nothingToDoSentence != nil,
               let frontPageOnly = planForTheFrontPageOnly(located: planned.located) {
                return frontPageOnly
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutPublishingAClassOnADay(planned.day.text),
                plan: planned.plan.describe(),
                card: planned.plan.describe(
                    noun: planned.located.course.configuration.classNoun, fromTheMenu: surface == .menu
                ),
                table: planTableForTheMenu(planned.plan, in: planned.located.course)
            )
        }
    }

    /// "No class on that day" CAN mean the dates were never given. When it
    /// does, the way forward is the sheet, not a better sentence. Asked by the
    /// plan as well as the change (#1198): with "asks before changing" on, a
    /// plan that refuses ends the turn, and the change never runs.
    private func offerTheDatesIfNoneAreOnFile(after refusal: AssistToolRefusal) {
        guard case .noClassOn(_, let code, let number) = refusal,
              let course = course(withCode: code),
              hasNoTimetable(forSection: number, in: course) else {
            return
        }
        askForTheTimetable(
            courseCode: code, sectionNumber: number,
            because: AssistWording.datesToFindADaysPage(noun: course.configuration.classNoun)
        )
    }

    /// `sayingWhy` for the teacher: no class on that day is said in the
    /// course's noun (#1027 round 4), where the model reads the class form
    /// (#267).
    private func sayingWhyToTheTeacher(_ refusal: AssistToolRefusal) -> String {
        guard surface != .menu, case .noClassOn(let day, let code, let number) = refusal else {
            return sayingWhy(refusal)
        }
        return AssistWording.noClassOnThatDay(
            weekday: day.weekdayName, date: day.text, code: code, number: number,
            noun: classNoun(ofCourse: code)
        )
    }

    private func publishClassOn(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch classPlan(arguments) {
        case .failure(let refusal):
            offerTheDatesIfNoneAreOnFile(after: refusal)
            return AssistToolOutcome.refused(
                sayingWhy(refusal), showingTheTeacher: sayingWhyToTheTeacher(refusal)
            )
        case .success(let planned):
            let outcome: AssistToolOutcome = await carryOut(
                planned.plan,
                forSection: planned.located.sectionNumber,
                in: planned.located.course,
                countingOnlyThePagesNamed: true,
                summary: { classesPublished in
                    return AssistWording.publishedTheClassesOn(
                        planned.day.text, count: classesPublished,
                        noun: planned.located.course.configuration.classNoun
                    )
                },
                // The kept record goes in the publish's own step (#899, U3).
                planningAlso: { step in
                    self.keepTheClassNamedByItsDate(planned, into: step)
                }
            )
            // A plan that changed nothing made no step: the record, when
            // there is one to keep, is a step of its own.
            if planned.plan.changesNothing {
                keepTheClassNamedByItsDate(planned, into: nil)
            }
            return outcome
        }
    }

    /// A class published by naming its DATE is not a mistake to catch (#475,
    /// the plan review's finding 5): the teacher said which day. So a class
    /// this published that the question at Deploy would ask about is
    /// recorded as kept at that date (`file-formats.json` → `laterClassesKept`)
    /// — whoever asked: Section ▸ Publish Class for a Date…, the in-app
    /// assistant, or one working from another app. Re-dated later, it is
    /// asked about again. Nothing is recorded for a class that would not be
    /// asked about, so tomorrow's class leaves no record.
    private func keepTheClassNamedByItsDate(_ planned: PlannedClass, into step: JournaledStep?) {
        let course: Course = planned.located.course
        let section: Int = planned.located.sectionNumber
        var namedPlaces: Set<String> = []
        for page in planned.plan.namedPages {
            namedPlaces.insert(ClassesDatedLater.place(of: page.fileURL, courseDirectory: course.directoryURL))
        }
        var kept: [ClassesDatedLater.Flagged] = []
        for flagged in ClassesDatedLater.flagged(forSection: section, in: course, today: today)
        where namedPlaces.contains(flagged.place) {
            kept.append(flagged)
        }
        ClassesDatedLater.keep(
            kept, forSection: section, in: course, into: step, by: undoMaker("publishClassForADate")
        )
    }

    /// A located class plan: everything the two halves of "publish tomorrow's
    /// class" both need.
    private struct PlannedClass {
        let located: Located
        let day: CalendarDay
        let plan: AssistPublishPlan
    }

    private func classPlan(_ arguments: [String: Any]) -> Result<PlannedClass, AssistToolRefusal> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }

        // `date` is what the schema asks for. `when` is what the assistant
        // window's fixed phrasings send — "publish tomorrow's class" never
        // reaches the model at all, so the word "tomorrow" arrives here
        // literally and has to be understood here.
        var raw: String = text("date", in: arguments)
        if raw.isEmpty {
            raw = text("when", in: arguments)
        }
        guard let day = AssistToolRunner.day(named: raw, today: today) else {
            return .failure(.unreadableDate(raw, "date"))
        }

        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        let classPages: [ClassPageSummary] = ClassPages.list(
            forSection: located.sectionNumber, in: located.course
        )
        let planned = AssistPublishPlanner.planPublishingClass(
            on: day, graph: graph, classPages: classPages,
            forSection: located.sectionNumber, in: located.course
        )
        switch planned {
        case .failure(let refusal):
            return .failure(refusal)
        case .success(let plan):
            return .success(PlannedClass(located: located, day: day, plan: plan))
        }
    }

    // MARK: - Publishing and unpublishing, which are two different verbs

    private func planPublishPages(_ arguments: [String: Any]) async -> AssistToolOutcome {
        if let whole = await wholeUnitPlan(arguments, publishing: true) {
            return whole
        }
        switch pagePlan(arguments, publishing: true) {
        case .failure(let refusal):
            return AssistToolOutcome.couldNotRead(sayingWhy(refusal))
        case .success(let planned):
            // Nothing to agree to. A plan card asking "Shall I go ahead?"
            // about a page that is already published makes a teacher approve
            // a no-op, and then tells them nothing happened.
            if let already = planned.plan.nothingToDoSentence {
                await keepWhatIsRightAlready(
                    planned.plan, forSection: planned.located.sectionNumber, in: planned.located.course
                )
                return planWithNothingToDo(already, located: planned.located)
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutPublishingPages,
                plan: planned.plan.describe(),
                card: planned.plan.describe(
                    noun: planned.located.course.configuration.classNoun, fromTheMenu: surface == .menu
                ),
                table: planTableForTheMenu(planned.plan, in: planned.located.course)
            )
        }
    }

    private func publishPages(_ arguments: [String: Any]) async -> AssistToolOutcome {
        if let whole = await wholeUnitRequested(arguments, publishing: true) {
            return whole
        }
        switch pagePlan(arguments, publishing: true) {
        case .failure(let refusal):
            return AssistToolOutcome.refused(sayingWhy(refusal))
        case .success(let planned):
            return await carryOut(
                planned.plan,
                forSection: planned.located.sectionNumber,
                in: planned.located.course
            )
        }
    }

    private func planUnpublishPages(_ arguments: [String: Any]) async -> AssistToolOutcome {
        if let whole = await wholeUnitPlan(arguments, publishing: false) {
            return whole
        }
        switch pagePlan(arguments, publishing: false) {
        case .failure(let refusal):
            return AssistToolOutcome.couldNotRead(sayingWhy(refusal))
        case .success(let planned):
            if let already = planned.plan.nothingToDoSentence {
                await keepWhatIsRightAlready(
                    planned.plan, forSection: planned.located.sectionNumber, in: planned.located.course
                )
                return planWithNothingToDo(already, located: planned.located)
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutHidingPages,
                plan: planned.plan.describe(),
                card: planned.plan.describe(
                    noun: planned.located.course.configuration.classNoun, fromTheMenu: surface == .menu
                ),
                table: planTableForTheMenu(planned.plan, in: planned.located.course)
            )
        }
    }

    private func unpublishPages(_ arguments: [String: Any]) async -> AssistToolOutcome {
        if let whole = await wholeUnitRequested(arguments, publishing: false) {
            return whole
        }
        switch pagePlan(arguments, publishing: false) {
        case .failure(let refusal):
            return AssistToolOutcome.refused(sayingWhy(refusal))
        case .success(let planned):
            return await carryOut(
                planned.plan,
                forSection: planned.located.sectionNumber,
                in: planned.located.course
            )
        }
    }

    private struct PlannedPages {
        let located: Located
        let plan: AssistPublishPlan
    }

    /// The shared reading of the arguments.
    ///
    /// `publishing` arrives from the CALLER — one of exactly four private
    /// functions above, each of which writes it down literally. It is never
    /// read out of the model's arguments, because that is the one place the
    /// polarity could be inverted.
    /// The card a teacher agrees to before a whole unit moves.
    ///
    /// Needed because plan mode runs the `plan_` twin with the SAME arguments,
    /// and "Unit 4" is not a page — without this the teacher would be told no
    /// page is called that, and the thing they asked for would look broken
    /// rather than pending.
    private func wholeUnitPlan(
        _ arguments: [String: Any],
        publishing: Bool
    ) async -> AssistToolOutcome? {
        let titles: [String] = names("pages", in: arguments)
        guard titles.count == 1 else {
            return nil
        }
        // The course is found BEFORE the sentence is read, because which word
        // names a unit is a fact about the course — "Module 4" in a Module
        // course, where reading only "unit" meant the request found nothing
        // and the teacher was told no page is called that. A course that
        // cannot be found returns nil rather than a refusal, so the request
        // falls through to the ordinary page path and gets that path's own,
        // better-worded answer.
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return nil
        }
        let unitWord: String = located.course.configuration.unitWord
        guard let unit = AssistPublishPlanner.unitNamed(
            titles[0], naming: located.course.configuration.classPageNaming
        ) else {
            return nil
        }

        let all: [ClassPageSummary] = ClassPages.list(
            forSection: located.sectionNumber, in: located.course
        )
        let pages: [ClassPageSummary] = AssistPublishPlanner.classPages(inUnit: unit, from: all)
        if pages.isEmpty {
            return AssistToolOutcome.couldNotRead(
                AssistWording.noClassPagesInTheUnit(
                    unitWord: unitWord, unit: unit,
                    in: "\(located.course.code) Section \(located.sectionNumber)"
                )
            )
        }

        // Only the ones that would actually move.
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        var moving: [String] = []
        for summary in pages {
            // By file (#425's review): a class sharing its file name with a
            // course-level page must be asked about as itself.
            guard let page = graph.page(atFile: summary.fileURL) else {
                continue
            }
            // A page whose flag this app will not read counts as moving, for
            // the reason `AssistPublishPlan.appendChanges` gives: "already the
            // way you asked" needs certainty, or a whole unit can be reported
            // published while the build is holding pages back.
            if page.isVisibleToStudents != publishing || !page.visibilityIsCertain {
                moving.append(page.displayTitle)
            }
        }
        if moving.isEmpty {
            var files: [URL] = []
            for summary in pages {
                files.append(summary.fileURL)
            }
            let plan: AssistPublishPlan = publishing
                ? AssistPublishPlanner.planPublishing(
                    titles: [], files: files, onOrAfter: nil, before: nil, graph: graph, classPages: all,
                    forSection: located.sectionNumber, in: located.course)
                : AssistPublishPlanner.planUnpublishing(
                    titles: [], files: files, onOrAfter: nil, before: nil, graph: graph, classPages: all,
                    forSection: located.sectionNumber, in: located.course)
            await keepWhatIsRightAlready(plan, forSection: located.sectionNumber, in: located.course)
            let unitWord: String = located.course.configuration.unitWord
            var already: String = AssistWording.unitAlreadyHidden(unitWord: unitWord, unit: unit)
            if publishing {
                already = AssistWording.unitAlreadyPublished(unitWord: unitWord, unit: unit)
            }
            return planWithNothingToDo(already, located: located)
        }

        var lines: [String] = []
        lines.append(AssistWording.planForAUnit(
            course: located.course.code, section: String(located.sectionNumber),
            unit: "\(unitWord) \(unit)", publishing: publishing
        ))
        lines.append("")
        lines.append(AssistWording.planClassesInAUnit(
            count: moving.count,
            startingWith: publishing ? moving[moving.count - 1] : moving[0],
            publishing: publishing
        ))
        if publishing {
            lines.append(AssistWording.planLinkedPagesArePublishedToo)
        } else {
            lines.append(AssistWording.planPagesOnlyTheyUseComeDown)
        }

        return AssistToolOutcome.planned(
            AssistWording.workedOutAUnit("\(unitWord) \(unit)", publishing: publishing),
            plan: lines.joined(separator: "\n")
        )
    }

    /// "Publish Unit 5" and "Unpublish Unit 4": a whole unit, one class page
    /// at a time, reported as one thing. Nil when a unit was not what was
    /// asked for, so every other request falls straight through.
    ///
    /// **One page at a time, in order, rather than one plan over all of
    /// them.** Publishing walks Day 1 forwards; unpublishing walks the highest
    /// day backwards. That is the order a teacher would do it by hand, and it
    /// is not only cosmetic: each step's rules — which linked pages come with
    /// it, which are left because something else still needs them, which take
    /// the class's date — are asked against the state as it actually is at
    /// that moment. Walking publish FORWARDS is what makes an earlier class
    /// claim a shared page's date, which is the same first-use rule the course
    /// installer follows.
    ///
    /// **The preview is stopped ONCE, not once per page.** Every page in the
    /// unit is one act as far as the teacher is concerned, so stopping and
    /// starting around each of twenty pages would be twenty rebuilds of a site
    /// nobody is looking at yet.
    ///
    /// **The undo list gets ONE entry.** Every file touched along the way is
    /// merged into a single change, so "undo that" takes the whole unit back
    /// rather than the last page of it.
    private func wholeUnitRequested(
        _ arguments: [String: Any],
        publishing: Bool
    ) async -> AssistToolOutcome? {
        let titles: [String] = names("pages", in: arguments)
        guard titles.count == 1 else {
            return nil
        }
        // The course is found BEFORE the sentence is read, because which word
        // names a unit is a fact about the course — "Module 4" in a Module
        // course, where reading only "unit" meant the request found nothing
        // and the teacher was told no page is called that. A course that
        // cannot be found returns nil rather than a refusal, so the request
        // falls through to the ordinary page path and gets that path's own,
        // better-worded answer.
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return nil
        }
        let unitWord: String = located.course.configuration.unitWord
        guard let unit = AssistPublishPlanner.unitNamed(
            titles[0], naming: located.course.configuration.classPageNaming
        ) else {
            return nil
        }

        var pages: [ClassPageSummary] = AssistPublishPlanner.classPages(
            inUnit: unit,
            from: ClassPages.list(forSection: located.sectionNumber, in: located.course)
        )
        if pages.isEmpty {
            return AssistToolOutcome.refused(
                AssistWording.noClassPagesInTheUnit(
                    unitWord: unitWord, unit: unit,
                    in: "\(located.course.code) Section \(located.sectionNumber)"
                )
            )
        }
        // Highest day first to take a unit down; Day 1 first to put it up.
        if publishing {
            pages.reverse()
        }

        let backedUp: Bool = await backUpOnceForThisConversation(
            located.course, forSection: located.sectionNumber
        )
        if !backedUp {
            return refusedWithoutABackup(located.course, notDone: .nothingChanged)
        }
        _ = await stopThePreviewBeforeWriting(
            for: located.course, sectionNumber: located.sectionNumber
        )

        var touched: [AssistSavedFile] = []
        var changedAnything: Bool = false
        // The pages written, and how the front page followed.
        var movedFiles: Set<URL> = []
        var changedPages: [AssistChangedPages.Page] = []
        var frontPage: SectionIndexPointer.Following = .nothingToChange
        // Pages the writer declined, at plan time or at the write (#186). A
        // unit whose every page was declined is NOT "already hidden".
        var leftAlone: [String] = []
        // The whole unit is ONE step through the door (#899, U3): each
        // class is planned into it, reading what the classes before it
        // planned, and the step is made once they all are.
        let unitStep: JournaledStep = JournaledStep(
            course: located.course, section: located.sectionNumber,
            maker: undoMaker(publishing ? "publishPages" : "hidePages")
        )
        for summary in pages {
            // Read as the classes planned before this one left them.
            let graph: AssistSectionGraph = unitStep.whilePlanning {
                return AssistSectionGraph.read(
                    forSection: located.sectionNumber, in: located.course,
                    workspaceURL: workspace.workspaceURL
                )
            }
            let classPages: [ClassPageSummary] = unitStep.whilePlanning {
                return ClassPages.list(forSection: located.sectionNumber, in: located.course)
            }
            // By the class's FILE, never its title (#425's review, stack 1
            // item 1): a class sharing its file name with a course-level page
            // was otherwise dropped from the plan, and the unit reported done
            // with that class still the way it was.
            let plan: AssistPublishPlan = publishing
                ? AssistPublishPlanner.planPublishing(
                    titles: [], files: [summary.fileURL], onOrAfter: nil, before: nil,
                    graph: graph, classPages: classPages,
                    forSection: located.sectionNumber, in: located.course)
                : AssistPublishPlanner.planUnpublishing(
                    titles: [], files: [summary.fileURL], onOrAfter: nil, before: nil,
                    graph: graph, classPages: classPages,
                    forSection: located.sectionNumber, in: located.course)
            for page in plan.noRoomForAKey where !leftAlone.contains(page.displayTitle) {
                leftAlone.append(page.displayTitle)
            }
            if plan.changesNothing {
                for page in plan.pagesFoundRight {
                    unitStep.isRightAlready(page.fileURL)
                }
                continue
            }
            do {
                let planned: AssistPublishPlanner.PlannedWrites = try AssistPublishPlanner.planWrites(
                    plan, forSection: located.sectionNumber, in: located.course, into: unitStep
                )
                for title in planned.leftAlone where !leftAlone.contains(title) {
                    leftAlone.append(title)
                }
                var written: [AssistPublishChange] = []
                for change in plan.changes
                where planned.movedFiles.contains(change.page.fileURL) && !movedFiles.contains(change.page.fileURL) {
                    written.append(change)
                }
                changedPages.append(contentsOf: AssistChangedPages.pages(
                    of: written, courseDirectoryURL: located.course.directoryURL, courseCode: located.course.code
                ))
                movedFiles.formUnion(planned.movedFiles)
                if !planned.saved.isEmpty {
                    touched = AssistChangeHistory.merging(touched, with: planned.saved)
                    changedAnything = true
                }
            } catch {
                // Nothing of the unit is written: its classes are one step,
                // and the step is made only once every class is planned. So
                // never `publishStoppedPartWay` ("Only part of …"), which is
                // false here (the first review of U3a, MEDIUM 1).
                return AssistToolOutcome.refused("Nothing was changed: \(error.localizedDescription)")
            }
        }
        var raced: UndoRaceOnOnePage? = nil
        if changedAnything {
            unitStep.keepsTheFrontPageTrue(
                of: located.sectionNumber,
                at: SectionIndexPointer.indexURL(forSection: located.sectionNumber, in: located.course)
            )
            do {
                raced = try await unitStep.makeTryingAgain(settlingARaceOnOnePage: true)
            } catch {
                // The door writes every class of the unit or none
                // (`undo.rule.stagedThenSwapped`): a refusal wrote nothing.
                let wholeUnit: String = "\(located.course.configuration.unitWord) \(unit)"
                var asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
                    what: wholeUnit, isSeveral: false, isAWholeUnit: true
                )
                if located.course.configuration.classPageNaming.isNumbered {
                    // No units to name in a numbered course.
                    asked = SaveThatStopped.WhatWasAsked(
                        what: surface == .menu ? SaveThatStopped.Wording.pagesYouTicked : SaveThatStopped.Wording.pagesYouNamed,
                        isSeveral: true
                    )
                }
                return refusedWhenTheSaveStopped(
                    error, change: publishing ? .published(asked) : .hidden(asked), course: located.course,
                    what: .other(wholeUnit), sectionNumber: located.sectionNumber
                )
            }
            // The front page follows the newest visible class once, after
            // the whole unit, as it did after the unit's last class.
            frontPage = SectionIndexPointer.repointIndex(forSection: located.sectionNumber, in: located.course)
            rememberHowTheFrontPageFollowed(frontPage, forSection: located.sectionNumber, in: located.course)
            if let repointed = frontPage.savedFile {
                touched = AssistChangeHistory.merging(touched, with: [repointed])
            }
            SectionProblems.shared.noteThePagesChanged()
        }

        AssistToolRunner.notePagesLeftAsTheyWere(
            leftAlone.count, act: publishing ? "publishing pages" : "hiding pages",
            course: located.course.code, section: located.sectionNumber
        )
        let aboutTheLeftAlone: String = leftAlone.isEmpty
            ? "" : AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: leftAlone)
        if !changedAnything {
            await unitStep.setAsideWhatIsRightAlready()
            if !leftAlone.isEmpty {
                return AssistToolOutcome.wrote(aboutTheLeftAlone, detail: aboutTheLeftAlone)
            }
            let unitWord: String = located.course.configuration.unitWord
            var already: String = AssistWording.unitAlreadyHidden(unitWord: unitWord, unit: unit)
            if publishing {
                already = AssistWording.unitAlreadyPublished(unitWord: unitWord, unit: unit)
            }
            var pagesAsked: [String] = []
            for page in pages {
                pagesAsked.append(page.title)
            }
            return await everythingIsAsAsked(
                already,
                change: publishing
                    ? FrontPageStillShows.publishing(pagesAsked) : .hidden(isSeveral: pagesAsked.count != 1),
                forSection: located.sectionNumber, in: located.course
            )
        }

        history.record(AssistChange(
            whatHappened: "\(AssistWording.whatYouDid(publishing: publishing)) \(located.course.configuration.unitWord) \(unit)",
            courseCode: located.course.code,
            sectionNumber: located.sectionNumber,
            rebuildsThePreview: true,
            files: touched
        ))

        let unitName: String = "\(located.course.configuration.unitWord) \(unit)"
        let unitWasDone: String = publishing
            ? AssistWording.aWholeUnitWasPublished(unitName)
            : AssistWording.aWholeUnitWasHidden(unitName)
        // An assistant names the one page (ruling 321.1); the menu keeps the
        // unit's own sentence.
        var said: String = surface == .menu
            ? unitWasDone
            : AssistChangedPages(changedPages).sentence(publishing: publishing, whenSeveral: unitWasDone)
        if !aboutTheLeftAlone.isEmpty {
            said += " " + aboutTheLeftAlone
        }
        var detail: String = said
        detail += "\n\n" + AssistToolRunner.backedUpNote
        detail += "\n\n" + (await bringThePreviewUpToDate(
            for: located.course, sectionNumber: located.sectionNumber
        ))

        var pagesWritten: [String] = []
        for file in movedFiles {
            pagesWritten.append(file.deletingPathExtension().lastPathComponent)
        }
        var answer: AssistToolOutcome = saying(
            FrontPageStillShows.from(
                frontPage,
                change: publishing
                    ? FrontPageStillShows.publishing(pagesWritten) : .hidden(isSeveral: pagesWritten.count != 1),
                course: located.course, sectionNumber: located.sectionNumber
            ),
            after: telling(raced, publishes: publishing, in: AssistToolOutcome.wrote(said, detail: detail))
        )
        if surface != .menu {
            answer.changedPages = AssistChangedPages(changedPages)
        }
        return answer
    }

    /// Says as well, once, that another program saved the one page published
    /// or hidden at the same moment (#1068, ruling 223.7).
    private func telling(
        _ raced: UndoRaceOnOnePage?, publishes: Bool, in outcome: AssistToolOutcome
    ) -> AssistToolOutcome {
        guard let raced else {
            return outcome
        }
        return outcome.telling(AnotherProgramChangedAPage(raced, publishes: publishes), inTheMenu: surface == .menu)
    }

    /// The trail line for pages whose settings were left as they were
    /// because there was no place a new line could go (#186). A count and the
    /// act, never the pages; nothing at all when the count is 0.
    static func notePagesLeftAsTheyWere(_ count: Int, act: String, course: String, section: Int) {
        if count <= 0 {
            return
        }
        ActivityTrail.note(
            .pageSettingsLeftAsTheyWere,
            ActivityTrail.pageSettingsLeftAsTheyWereLine(act: act, pages: count),
            course: course,
            section: section
        )
    }

    private func pagePlan(
        _ arguments: [String: Any],
        publishing: Bool
    ) -> Result<PlannedPages, AssistToolRefusal> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }

        // The graph is read FIRST, because whether "all" is a word or a page
        // is a fact about the section (#197): one that really has a page
        // called "All" gets that page.
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        let classPages: [ClassPageSummary] = ClassPages.list(
            forSection: located.sectionNumber, in: located.course
        )

        let named: [String] = names("pages", in: arguments)
        let everyPageWord: String? = AssistToolRunner.everyPageWordOnly(in: named, graph: graph)
        // A list that is NOTHING BUT such words names no page, and the rules
        // below for "no page named" decide what it means: dates given are the
        // range, `onOrAfter` alone on a publish is the open-ended refusal, and
        // nothing at all is `askedForEveryPage`. A word beside a real name is
        // left as a name that matches nothing, so the page that WAS named
        // still moves.
        var titles: [String] = named
        if everyPageWord != nil {
            titles = []
        }
        let onOrAfterText: String = text("onOrAfter", in: arguments)
        let beforeText: String = text("before", in: arguments)

        var onOrAfter: CalendarDay? = nil
        var before: CalendarDay? = nil

        // Dates are only evaluated when no specific pages were named. If pages
        // were named, date boundaries are ignored so dateline leakage from the
        // prompt cannot accidentally sweep other classes. A list that was only
        // an every-page word counts as none named (#197), so a range given
        // with "all" is the range.
        if titles.isEmpty {
            if !onOrAfterText.isEmpty {
                guard let day = CalendarDay(text: onOrAfterText) else {
                    return .failure(.unreadableDate(onOrAfterText, "onOrAfter"))
                }
                onOrAfter = day
            }
            if !beforeText.isEmpty {
                guard let day = CalendarDay(text: beforeText) else {
                    return .failure(.unreadableDate(beforeText, "before"))
                }
                before = day
            }
        }

        if titles.isEmpty && onOrAfter == nil && before == nil {
            if let word = everyPageWord,
               let example = AssistToolRunner.exampleOfWhichPages(
                publishing: publishing, graph: graph, classPages: classPages,
                naming: located.course.configuration.classPageNaming
               ) {
                AssistToolRunner.noteNamedNoPage(
                    publishing: publishing, everyPageWord: word, unknownCount: 0,
                    course: located.course.code, section: located.sectionNumber
                )
                return .failure(.askedForEveryPage(publishing: publishing, example: example))
            }
            return .failure(.nothingNamed)
        }

        // An open-ended PUBLISH — no pages named, a start date and no end —
        // means "everything from this day to the end of the course", which is
        // not a thing a teacher asks for. It is, however, what a mistyped
        // request for a single lesson turns into: "publsh tomorows class …
        // and the stuff it links to" routed here 10 times out of 10 and filled
        // in `onOrAfter` alone, quietly offering to publish the rest of the
        // term.
        //
        // The rule lives HERE rather than in the tool's description because
        // the description was tried first and measured worse: naming
        // publish_class_on in the text fixed that probe and broke three
        // others, since a small model reads a sentence naming another tool as
        // a recommendation rather than a boundary. A refusal changes nothing
        // the model reads, so it cannot cost accuracy — and it comes back as
        // ordinary text the assistant reads out, so the model gets to correct
        // itself on the next turn.
        //
        // Publishing only. An open-ended UNPUBLISH hides work rather than
        // exposing it, is undone by the same backup, and a teacher clearing a
        // section down to a date is a real thing to want.
        if publishing && titles.isEmpty && before == nil, let from = onOrAfter {
            return .failure(.openEndedPublish(from))
        }

        // The How I Teach page is never on the website (#209), so the graph
        // leaves it out — and a request for it by name is answered in plain
        // words rather than with "no page is called that", which would be
        // untrue. Only when no ORDINARY page has the title: one inside a
        // folder is a page like any other, and publishing it works.
        for title in titles where HowITeachPage.isItsTitle(title) && graph.page(titled: title) == nil {
            if HowITeachPage.isThere(forSection: located.sectionNumber, in: located.course) {
                return .failure(.howITeachIsNeverPublished(located.course.code))
            }
        }

        // How far each verb reaches is the planner's rule, not an argument.
        // Publishing takes the pages it links to and stops where a link lands
        // on another class (#173); unpublishing takes only the pages nothing
        // else needs, and stops at another class, as publishing does (#201).
        let plan: AssistPublishPlan
        if publishing {
            plan = AssistPublishPlanner.planPublishing(
                titles: titles,
                onOrAfter: onOrAfter, before: before,
                graph: graph, classPages: classPages,
                forSection: located.sectionNumber, in: located.course
            )
        } else {
            plan = AssistPublishPlanner.planUnpublishing(
                titles: titles,
                onOrAfter: onOrAfter, before: before,
                graph: graph, classPages: classPages,
                forSection: located.sectionNumber, in: located.course
            )
        }

        // A name that fits more than one page's file is ASKED about, never
        // guessed (#425, adopted from Windows): nothing is written, not even
        // the pages named unambiguously beside it, because the teacher's
        // answer may change what they wanted together.
        if let ambiguous = plan.ambiguousNames.first {
            return .failure(.whichPageWasMeant(AssistPublishPlanner.askingWhichPageWasMeant(
                ambiguous, course: located.course, sectionNumber: located.sectionNumber
            )))
        }

        // Names were given and NONE of them is a page (#197). This used to be
        // a plan that changes nothing: "Nothing needed changing." on a write,
        // and a Go/Cancel card over nothing in plan mode — both reporting
        // success about a request that found nothing at all. A list where
        // SOME names were found is left alone: the found pages move.
        if !titles.isEmpty && plan.namedPages.isEmpty && !plan.unknownNames.isEmpty {
            AssistToolRunner.noteNamedNoPage(
                publishing: publishing, everyPageWord: nil, unknownCount: plan.unknownNames.count,
                course: located.course.code, section: located.sectionNumber
            )
            return .failure(.noPageByThatName(
                names: plan.unknownNames, course: located.course.code, section: located.sectionNumber
            ))
        }
        return .success(PlannedPages(located: located, plan: plan))
    }

    // MARK: - A page list that names no page (#197)

    /// The words that mean "every page" rather than naming one, as the
    /// contract lists them (`assist-cases.json` → `pagesNamingNoPage` →
    /// `everyPageWords`, and a test holds the two equal). Compared trimmed
    /// and case-folded.
    ///
    /// A CLOSED list on purpose. Reading "all of those" as the pages the last
    /// listing returned, or as the whole section, is a guess this app does not
    /// make on the direction that reaches students; the word is read as "no
    /// page named" and the ordinary rules decide.
    static let everyPageWords: Set<String> = [
        "all", "everything", "all pages", "every page", "all of them", "all of those", "*",
    ]

    /// The every-page word a page list consists of, or nil when the list
    /// names anything else — or is empty.
    ///
    /// Asked AFTER the graph: an entry that is a page in this section is a
    /// page, whatever it is called, so a section with a page titled "All"
    /// publishes that page.
    static func everyPageWordOnly(in names: [String], graph: AssistSectionGraph) -> String? {
        if names.isEmpty {
            return nil
        }
        var first: String? = nil
        for name in names {
            if graph.page(titled: name) != nil {
                return nil
            }
            let folded: String = name.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
            if !AssistToolRunner.everyPageWords.contains(folded) {
                return nil
            }
            if first == nil {
                first = folded
            }
        }
        return first
    }

    /// Something a teacher can type next when they have been told which
    /// pages are needed — "Publish Unit 3", "Hide Week 1" — or nil for a
    /// section with no pages at all.
    ///
    /// The lowest unit that has class pages, because in a Unit course
    /// "Publish Unit 3" and "Hide Unit 3" are both read in CODE (the
    /// whole-unit frames), so following the advice never reaches the model.
    /// The frames are term-blind, so a Module or numbered course's example
    /// is read by the model instead. A numbered course has no
    /// units, so its first class page is named instead; a section with no
    /// class pages names its first page. Built through `ClassPageNaming`,
    /// never typed as "Unit", so a Module course says "Module 3" (#268).
    static func exampleOfWhichPages(
        publishing: Bool,
        graph: AssistSectionGraph,
        classPages: [ClassPageSummary],
        naming: ClassPageNaming
    ) -> String? {
        let verb: String = publishing ? "Publish" : "Hide"
        var lowestUnit: Int? = nil
        var firstNumbered: (number: Int, title: String)? = nil
        for summary in classPages {
            guard let numbers = summary.unitAndDay else {
                continue
            }
            if naming.isNumbered {
                if firstNumbered == nil || numbers.day < (firstNumbered?.number ?? 0) {
                    firstNumbered = (number: numbers.day, title: summary.title)
                }
                continue
            }
            if lowestUnit == nil || numbers.unit < (lowestUnit ?? 0) {
                lowestUnit = numbers.unit
            }
        }
        if let unit = lowestUnit, let unitName = naming.unitName(unit) {
            return "\(verb) \(unitName)"
        }
        if let numbered = firstNumbered {
            return "\(verb) \(numbered.title)"
        }
        if let firstClass = classPages.first {
            return "\(verb) \(firstClass.title)"
        }
        for page in graph.pages where !page.isFolderIndex {
            return "\(verb) \(page.displayTitle)"
        }
        return nil
    }

    /// The trail line for a publish or a hide that named no page (#197):
    /// the act, and either the every-page word (one of the contract's closed
    /// list, so no teacher content) or HOW MANY names matched nothing —
    /// never the names, which are page titles the model wrote.
    static func noteNamedNoPage(publishing: Bool, everyPageWord: String?, unknownCount: Int,
                                course: String, section: Int) {
        ActivityTrail.note(
            .assistantNamedNoPage,
            ActivityTrail.namedNoPageLine(
                act: publishing ? "publishing pages" : "hiding pages",
                everyPageWord: everyPageWord, unknownCount: unknownCount
            ),
            course: course,
            section: section
        )
    }

    // MARK: - Backing up, once per conversation

    /// Makes sure a copy of the course exists from before this conversation
    /// touched it, and says whether one does.
    ///
    /// Lazy and once: the first write saves the copy, and every later write in
    /// the same conversation reuses it rather than saving a near-identical one.
    /// The copy is named for the assistant and the section it was made for, so
    /// a teacher reading the Backups list knows what it was for.
    ///
    /// **Async, and the zip is off the main actor** (#351): it used to hold
    /// the window for up to two minutes after the teacher approved a change.
    /// A second call for the same course while the first copy is still being
    /// saved waits for that copy (`backupsInFlight`); a copy that failed is
    /// not remembered, so the next change tries again. A change whose copy
    /// failed is not made (`refusedWithoutABackup`).
    private func backUpOnceForThisConversation(
        _ course: Course,
        forSection sectionNumber: Int
    ) async -> Bool {
        let code: String = course.code
        // The Section menu saves a copy before EVERY change (#457's ruling on
        // the plan review, blocker 2): its runner lives as long as a window —
        // weeks — so "once" would have been once a month, and the sentence
        // that the copy made before a change is in Backups would have been
        // false whenever the teacher had deleted it since.
        if surface != .menu && conversationBackups[code] != nil {
            return true
        }
        // Try Again after a change that was put back (#1068): the copy that
        // attempt saved still holds the course as it is, so none is added.
        // One stopped by another change does not hold that change, so a new
        // one is saved in its place (`theCopyOfTheCourse`); it is remembered
        // until then, for a new one that cannot be saved.
        var copyToReplace: URL? = nil
        if surface == .menu {
            if isTryingAgain, let copy = copyOfTheLastMenuChange, copy.courseCode == code,
               FileManager.default.fileExists(atPath: copy.fileURL.path) {
                if !copy.missesAChange {
                    return true
                }
                copyToReplace = copy.fileURL
            } else {
                copyOfTheLastMenuChange = nil
            }
        }
        if let underWay = backupsInFlight[code] {
            let sharedURL: URL? = await underWay.value
            return sharedURL != nil
        }
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return false
        }
        let replacedURL: URL? = copyToReplace
        let saving: Task<URL?, Never> = Task { @MainActor in
            let backupURL: URL
            do {
                backupURL = try await CourseArchiver.$copyToReplace.withValue(replacedURL) {
                    return try await self.savingACopy(
                        of: course, forSection: sectionNumber, coursesDirectoryURL: coursesDirectoryURL
                    )
                }
            } catch {
                self.backupProblems[code] = error
                return nil
            }
            self.backupProblems[code] = nil
            // Here, in the same turn as the copy's last step, so nothing that
            // removes backups can run before the conversation holds it (#1063).
            // Another door (start of the year) may have saved one while this
            // was zipping; the first copy stays the conversation's way back.
            self.rememberConversationBackup(backupURL, forCourse: code)
            return backupURL
        }
        backupsInFlight[code] = saving
        let savedURL: URL? = await saving.value
        backupsInFlight[code] = nil
        return savedURL != nil
    }

    /// A change that was not begun, because the backup saved first could not
    /// be (rulings 223.1, 223.2, 224.G4 and 224.2). Said straight after the backup
    /// fails, before the preview is stopped or a page is touched: the menu's
    /// sheet says it in an alert with Try Again, an assistant reads the same
    /// words as sentences.
    private func refusedWithoutABackup(_ course: Course, notDone: BackupStopped.NotDone) -> AssistToolOutcome {
        let stopped: BackupStopped = BackupStopped(
            course: course.displayCode, notDone: notDone, error: backupProblems[course.code]
        )
        return AssistToolOutcome(
            summary: stopped.asSentences, detail: stopped.asSentences, shouldContinue: false, backupStopped: stopped
        )
    }

    /// Makes a backup this conversation's way back for a course, if it has
    /// none yet — the first copy stays — and, in the process an assistant
    /// working from another app talks to, records it beside the session's
    /// lease (`<COURSE>.held-backup.<pid>`, #283 and #458), so the app keeps
    /// it while the session that made it is open. In the app no record is
    /// written: the window's own runner reports its backups in-process
    /// (`AssistActivity.holdBackups`).
    private func rememberConversationBackup(_ backupURL: URL, forCourse code: String) {
        // The menu's newest copy is its way back (`publishStoppedPartWay`);
        // there is no conversation for the first one to belong to.
        if surface == .menu {
            conversationBackups[code] = backupURL
            conversationBackupURL = backupURL
            copyOfTheLastMenuChange = (courseCode: code, fileURL: backupURL, missesAChange: false)
            return
        }
        if conversationBackups[code] != nil {
            return
        }
        conversationBackups[code] = backupURL
        conversationBackupURL = backupURL
        if AssistMCPServer.isServing, let folderPath = workspace.workspaceURL?.path {
            WorkLeaseRegistry.recordConversationBackup(
                folderPath: folderPath, courseCode: code, backupURL: backupURL
            )
        }
    }

    /// Saves one copy of a course for the assistant, with the window's line
    /// showing while it runs and one line on the trail when it is done.
    ///
    /// The ONE place an assistant backup is made — the once-per-conversation
    /// copy and the `back_up_course` tool both come here — so the progress
    /// line and the trail line cannot differ between them. `defer` clears the
    /// line on every way out, a failure included: a line left saying "saving
    /// a copy" after the copy failed would be a claim that is false.
    private func savingACopy(
        of course: Course,
        forSection sectionNumber: Int,
        coursesDirectoryURL: URL
    ) async throws -> URL {
        let code: String = course.code
        courseBeingBackedUp = code
        defer {
            if courseBeingBackedUp == code {
                courseBeingBackedUp = nil
            }
        }
        let started: Date = Date()
        // Named for whoever is making the change: the Backups list says "before
        // a change from the Section menu" about the menu's, never "before an
        // assistant chat" about a copy a teacher who declined the assistant
        // made by choosing a menu item (#457's plan review, blocker 2).
        var occasion: BackupOccasion = .assistant(sectionNumber: sectionNumber)
        var event: ActivityTrail.Event = .assistantBackedUpACourse
        if surface == .menu {
            occasion = .menu(sectionNumber: sectionNumber, inMenu: menuMakingTheChange)
            event = .sectionMenuBackedUpACourse
        }
        do {
            let backupURL: URL = try await backUpACourse(course, coursesDirectoryURL, occasion)
            if surface == .menu {
                ActivityTrail.noteASectionMenuCopy(
                    course: course, section: sectionNumber, inMenu: menuMakingTheChange,
                    started: started, saved: .success(backupURL)
                )
            } else {
                let line: String = ActivityTrail.assistantBackedUpLine(
                    fileName: backupURL.lastPathComponent,
                    seconds: Date().timeIntervalSince(started)
                )
                ActivityTrail.note(event, line, course: code, section: sectionNumber)
            }
            return backupURL
        } catch {
            if surface == .menu {
                ActivityTrail.noteASectionMenuCopy(
                    course: course, section: sectionNumber, inMenu: menuMakingTheChange,
                    started: started, saved: .failure(error)
                )
            } else {
                let line: String = ActivityTrail.assistantCouldNotBackUpLine(reason: error.localizedDescription)
                ActivityTrail.note(event, line, course: code, section: sectionNumber)
            }
            throw error
        }
    }

    /// What a write says when the section changed while its copy was being
    /// saved (#351): the copy is off the main actor now and can take a minute,
    /// so the plan the write was about to carry out is worked out again after
    /// it, and a plan that no longer matches is refused rather than applied.
    /// The rule: documentation/10 → "The gap between a plan and its write".
    private func changedWhileSavingACopy(_ located: Located) -> AssistToolOutcome {
        if surface == .menu {
            return AssistToolOutcome.refused(AssistWording.changedWhileSavingACopyFromTheMenu(
                course: located.course.code, section: String(located.sectionNumber)
            ))
        }
        let said: String = AssistWording.changedWhileSavingACopy(
            course: located.course.code, section: String(located.sectionNumber)
        )
        return AssistToolOutcome.refused(said)
    }

    /// What the teacher is told about that copy. The same sentence whether the
    /// backup was made by this command or by an earlier one in the same chat,
    /// because what matters to them is only that there is a way back.
    private static let backedUpNote: String = AssistWording.backedUpBeforeThisConversation

    /// How a publish or a hide of named pages ends (`carryOut`), for the
    /// model: what it changed, and that nothing reached students. The
    /// PREVIEW is named only when it was restarted in its window (#522).
    /// Named here, not in `AssistWording`: no contract holds them, and
    /// Windows has no such sentence.
    static let changedTheirFiles: String = "This changed the teacher's files. It did not put anything in front "
        + "of students — deploying does that, and only when they ask."

    /// The same, when the change restarted the section's preview.
    static let changedTheirFilesAndPreview: String = "This changed the teacher's files and their PREVIEW. It did not "
        + "put anything in front of students — deploying does that, and only when they ask."

    // MARK: - Writing pages

    /// Back the course up, write the change, remember it, rebuild the preview.
    ///
    /// `summary` is given how many pages' visibility was actually WRITTEN,
    /// not how many the plan listed: a page declined at the write — edited in
    /// Obsidian between the card and Go — is not counted as done (#186's
    /// review, B1). When every page the teacher NAMED was declined, the
    /// caller's sentence (which is about them) is not said at all. With no
    /// `summary` the answer is the pages' own (`whatWasDone`).
    private func carryOut(
        _ plan: AssistPublishPlan,
        forSection sectionNumber: Int,
        in course: Course,
        countingOnlyThePagesNamed: Bool = false,
        summary: ((Int) -> String)? = nil,
        planningAlso: ((JournaledStep) -> Void)? = nil
    ) async -> AssistToolOutcome {
        if plan.changesNothing {
            await keepWhatIsRightAlready(plan, forSection: sectionNumber, in: course)
            // Four words, when four words are the whole answer. A teacher who
            // asks to publish a class that is already published does not want
            // a plan with a heading, a count, and a note that nothing was
            // changed because nothing needed to be.
            if let already = plan.nothingToDoSentence {
                var pagesAsked: [String] = []
                for page in plan.namedPages {
                    pagesAsked.append(page.title)
                }
                return await everythingIsAsAsked(
                    already,
                    change: plan.publishes
                        ? FrontPageStillShows.publishing(pagesAsked) : .hidden(isSeveral: pagesAsked.count != 1),
                    forSection: sectionNumber, in: course
                )
            }
            // Nothing could be written because every page that needed it was
            // declined: say THAT, not "nothing needed changing" (#186).
            if !plan.noRoomForAKey.isEmpty {
                var declined: String = AssistPublishPlan.sayingPagesWithNoRoomForAKey(plan.noRoomForAKey)
                if surface == .menu {
                    declined = AssistPublishPlan.sayingPagesWithNoRoomForAKey(plan.noRoomForAKey, fromTheMenu: true)
                }
                AssistToolRunner.notePagesLeftAsTheyWere(
                    plan.noRoomForAKey.count, act: plan.publishes ? "publishing pages" : "hiding pages",
                    course: course.code, section: sectionNumber
                )
                return AssistToolOutcome.wrote(declined, detail: plan.describe())
            }
            return AssistToolOutcome.wrote(
                AssistWording.nothingNeededChanging,
                detail: plan.describe() + "\n\nNothing was changed, because nothing needed to be."
            )
        }

        // Before anything is touched — but only the first time in a
        // conversation. The undo history covers the rest of it; the backup
        // outlives the conversation.
        let backedUp: Bool = await backUpOnceForThisConversation(course, forSection: sectionNumber)
        if !backedUp {
            return refusedWithoutABackup(course, notDone: .nothingChanged)
        }

        // Stop → write → start, and the stop is HERE rather than beside the
        // start for a reason. A preview left serving while the pages beneath
        // it are rewritten serves a half-changed site, and the teacher's next
        // refresh is a race they cannot see they are in.
        let previewWasStopped: Bool = await stopThePreviewBeforeWriting(for: course, sectionNumber: sectionNumber)

        // The app-wide list (#899): the pages are written through the door
        // as ONE step (`JournaledStep`). Today's history below is unchanged.
        let change: AssistChange
        var leftAlone: [String] = []
        let frontPage: SectionIndexPointer.Following
        let raced: UndoRaceOnOnePage?
        let step: UndoStepOnItsList?
        do {
            let applied: (
                change: AssistChange, leftAlone: [String], frontPage: SectionIndexPointer.Following, raced: UndoRaceOnOnePage?,
                step: UndoStepOnItsList?
            ) = try await AssistPublishPlanner.apply(
                plan, forSection: sectionNumber, in: course,
                by: undoMaker(planningAlso == nil ? (plan.publishes ? "publishPages" : "hidePages") : "publishClassForADate"),
                planningAlso: planningAlso
            )
            change = applied.change
            leftAlone = applied.leftAlone
            frontPage = applied.frontPage
            rememberHowTheFrontPageFollowed(frontPage, forSection: sectionNumber, in: course)
            raced = applied.raced
            step = applied.step
        } catch {
            // "Nothing was changed", as before #412 and true again since U3
            // of #899: the pages are ONE step through the door, written all
            // or none (`undo.rule.stagedThenSwapped`), so a failure leaves
            // every page as it was. #412's `publishStoppedPartWay` ("Only
            // part of …") was true only while the write went page by page
            // (the first review of U3a, MEDIUM 1).
            var named: [URL] = []
            for page in plan.namedPages {
                named.append(page.fileURL)
            }
            let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.whatWasAsked(
                for: named, classes: ClassPages.list(forSection: sectionNumber, in: course),
                unitWord: course.configuration.unitWord, fromASheet: surface == .menu,
                untickedAtDeploy: hidesWhatWasUntickedAtDeploy, noun: course.configuration.classNoun
            )
            return refusedWhenTheSaveStopped(
                error, change: plan.publishes ? .published(asked) : .hidden(asked), course: course,
                what: .other("the pages you named"), sectionNumber: sectionNumber
            )
        }
        history.record(change)

        // The plan's declined pages are already on the card (`describe`);
        // one declined only at the write — edited in Obsidian since the card
        // was read — is said here, because the card promised it (#186).
        var declinedNow: [String] = []
        for title in leftAlone {
            var onTheCard: Bool = false
            for page in plan.noRoomForAKey where page.displayTitle == title {
                onTheCard = true
            }
            if !onTheCard {
                declinedNow.append(title)
            }
        }
        AssistToolRunner.notePagesLeftAsTheyWere(
            plan.noRoomForAKey.count + declinedNow.count,
            act: plan.publishes ? "publishing pages" : "hiding pages",
            course: course.code, section: sectionNumber
        )

        var detail: String = plan.describe() + "\n\nDone: \(change.description)."
        if !declinedNow.isEmpty {
            detail += "\n\n" + AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: declinedNow)
        }
        detail += "\n\n" + AssistToolRunner.backedUpNote

        // Not when the change is the classes a teacher unticked at
        // Deploy (#475, #694): the deploy builds the site itself, straight after.
        var previewNote: String = ""
        if previewFollowsAChange {
            previewNote = await bringThePreviewUpToDate(for: course, sectionNumber: sectionNumber)
            detail += "\n\n" + previewNote
        }
        // "and their PREVIEW" ONLY when the preview was restarted in its
        // window — `previewIsRebuilding` is the one note that means it
        // changed (#522, the director's ruling 2026-10-16). Every other note
        // means it did not: an outside assistant's change left the open
        // preview as it was (#433); a headless rebuild that failed, was
        // refused (#471) or stopped at a question (exit 3, #478/#522); one
        // declined before it ran (a copy being zipped, this section being
        // deployed, no working folder, a build somewhere else, a launch
        // problem); and `builtWithNoWindowOpen`, where the SITE was rebuilt
        // but no preview exists to have changed. Until #522 this listed the
        // notes that meant "left as it was", and every note it did not list
        // made the false claim.
        let previewChanged: Bool = previewFollowsAChange
            && previewNote == AssistWording.previewIsRebuilding(
                course: course.code, section: String(sectionNumber)
            )
        if previewChanged {
            detail += "\n\n" + AssistToolRunner.changedTheirFilesAndPreview
        } else {
            detail += "\n\n" + AssistToolRunner.changedTheirFiles
        }

        var pagesWritten: [String] = []
        for pageChange in plan.changes where !declinedNow.contains(pageChange.page.displayTitle) {
            pagesWritten.append(pageChange.page.title)
        }
        var said: AssistToolOutcome = saying(
            FrontPageStillShows.from(
                frontPage,
                change: plan.publishes
                    ? FrontPageStillShows.publishing(pagesWritten) : .hidden(isSeveral: pagesWritten.count != 1),
                course: course, sectionNumber: sectionNumber
            ),
            after: telling(raced, publishes: plan.publishes, in: AssistToolOutcome.wrote(
                AssistToolRunner.whatWasDone(
                    plan, declinedNow: declinedNow, countingOnlyThePagesNamed: countingOnlyThePagesNamed,
                    summary: summary, fromTheMenu: surface == .menu
                ),
                detail: detail
            ))
        )
        if surface != .menu {
            var written: [AssistPublishChange] = []
            for pageChange in plan.changes where !declinedNow.contains(pageChange.page.displayTitle) {
                written.append(pageChange)
            }
            said.changedPages = AssistChangedPages(AssistChangedPages.pages(
                of: written, courseDirectoryURL: course.directoryURL, courseCode: course.code
            ))
        }
        if !plan.publishes, surface == .menu, let step {
            said.hideMade = AssistToolOutcome.HideMade(
                step: step, pagesHidden: pagesWritten.count, previewWasStopped: previewWasStopped,
                isTheNewestChange: true
            )
        }
        return said
    }

    // MARK: - A front page that could not follow (#1175)

    /// `outcome`, with the front page that could not follow the change: the
    /// menu's sheet says it in an alert with Try Again; an assistant says it
    /// under its answer, to the model and the teacher alike.
    private func saying(_ behind: FrontPageStillShows?, after outcome: AssistToolOutcome) -> AssistToolOutcome {
        guard let behind else {
            return outcome
        }
        if surface == .menu {
            var said: AssistToolOutcome = AssistToolOutcome(
                summary: outcome.summary, detail: outcome.detail, shouldContinue: false, frontPageStillShows: behind
            )
            said.anotherProgramChanged = outcome.anotherProgramChanged
            return said
        }
        let said: String = toldToAnAssistant(behind)
        return AssistToolOutcome.wrote(
            outcome.summary + "\n\n" + said, detail: outcome.detail + "\n\n" + said
        )
    }

    /// What an assistant says of a front page left behind, with its line on
    /// the activity trail.
    private func toldToAnAssistant(_ behind: FrontPageStillShows) -> String {
        behind.noteThatItIsSaid()
        return behind.asSentences
    }

    /// A front page refused is remembered with the class it still shows, and
    /// forgotten once it follows. An assistant's is remembered in the course
    /// as it is said (ruling 230.1), the menu's at Done. Called before the
    /// change is recorded; `changesBefore` is given when it is one of earlier.
    private func rememberHowTheFrontPageFollowed(
        _ frontPage: SectionIndexPointer.Following, forSection sectionNumber: Int, in course: Course,
        changesBefore: Int? = nil
    ) {
        let section: String = AssistToolRunner.frontPageKey(forSection: sectionNumber, in: course)
        guard case .refused(_, let shown) = frontPage, let shown else {
            frontPagesLeftBehind[section] = nil
            FrontPageLeftBehind.forgetUnlessStillBehind(forSection: sectionNumber, in: course)
            return
        }
        var isInTheCourse: Bool = false
        if surface != .menu {
            isInTheCourse = FrontPageLeftBehind.remember(refusedWith: shown, forSection: sectionNumber, in: course)
        }
        frontPagesLeftBehind[section] = FrontPageRefused(
            shown: shown, changesBefore: changesBefore ?? changeCount, isInTheCourse: isInTheCourse
        )
    }

    /// The same, told by Get Ready's sheet, which does not run through this
    /// runner though it is a command of the same window.
    func rememberTheFrontPage(leftBehind behind: FrontPageStillShows?, forSection sectionNumber: Int, in course: Course) {
        let section: String = AssistToolRunner.frontPageKey(forSection: sectionNumber, in: course)
        guard let behind else {
            frontPagesLeftBehind[section] = nil
            return
        }
        frontPagesLeftBehind[section] = FrontPageRefused(
            shown: behind.stillShows, changesBefore: changeCount, isInTheCourse: false
        )
    }

    /// Done was pressed on it (ruling 227.5): remembered in the course too.
    func leaveTheFrontPageBehind(_ behind: FrontPageStillShows) {
        guard let course = course(withCode: behind.courseCode) else {
            return
        }
        let isInTheCourse: Bool = FrontPageLeftBehind.remember(
            refusedWith: behind.stillShows, forSection: behind.sectionNumber, in: course
        )
        frontPagesLeftBehind[AssistToolRunner.frontPageKey(forSection: behind.sectionNumber, in: course)] = FrontPageRefused(
            shown: behind.stillShows, changesBefore: changeCount, isInTheCourse: isInTheCourse
        )
    }

    /// Whether the course has forgotten what this conversation was refused:
    /// a preview or a deploy put it right since, or an Undo took back the
    /// change (`FrontPageLeftBehind`).
    private func theCourseHasForgotten(
        _ left: FrontPageRefused, forSection sectionNumber: Int, in course: Course
    ) -> Bool {
        guard left.isInTheCourse else {
            return false
        }
        return FrontPageLeftBehind.refusedWith(courseDirectory: course.directoryURL, section: sectionNumber) != left.shown
    }

    private static func frontPageKey(forSection sectionNumber: Int, in course: Course) -> String {
        return "\(course.code.lowercased())/\(sectionNumber)"
    }

    /// The class the front page still shows because a change of this
    /// conversation was refused it, with the class it would show, or nil. Nil
    /// too once it shows another class than the one it was refused with:
    /// somebody chose that one.
    private func classLeftOnTheFrontPage(
        forSection sectionNumber: Int, in course: Course
    ) -> SectionIndexPointer.AnotherClassShown? {
        guard let left = frontPagesLeftBehind[AssistToolRunner.frontPageKey(forSection: sectionNumber, in: course)],
              !theCourseHasForgotten(left, forSection: sectionNumber, in: course),
              let due = SectionIndexPointer.anotherClassShown(forSection: sectionNumber, in: course),
              due.shown.lowercased() == left.shown.lowercased() else {
            return nil
        }
        return due
    }

    /// A plan for pages that are all as asked, where this conversation left
    /// the front page behind: it says what the front page would show and is
    /// agreed to like any other; the write then changes the front page alone.
    /// Nil anywhere else.
    private func planForTheFrontPageOnly(located: Located) -> AssistToolOutcome? {
        guard let wouldShow = whatTheFrontPageWouldShow(located: located) else {
            return nil
        }
        return AssistToolOutcome.planned(wouldShow, plan: wouldShow)
    }

    /// What such a plan says (`askedAgain.wouldShow`).
    private func whatTheFrontPageWouldShow(located: Located) -> String? {
        guard let due = classLeftOnTheFrontPage(forSection: located.sectionNumber, in: located.course) else {
            return nil
        }
        return FrontPageStillShows.Wording.wouldShow(due)
    }

    /// A plan for pages that are all as asked: nothing to agree to, but for
    /// the front page this conversation left behind. The menu's sheets keep
    /// their own answer.
    private func planWithNothingToDo(_ already: String, located: Located) -> AssistToolOutcome {
        if surface != .menu, let frontPageOnly = planForTheFrontPageOnly(located: located) {
            return frontPageOnly
        }
        return AssistToolOutcome.wrote(already, detail: already)
    }

    /// The answer when every page is as asked: `already`, and nothing is
    /// touched, unless an earlier change of this conversation was refused
    /// the front page. That one is tried again first: once it goes in, what
    /// it shows now is the whole answer (ruling 227.3), and `already` is not
    /// said while it still cannot be written either.
    private func everythingIsAsAsked(
        _ already: String, change: FrontPageStillShows.Change, forSection sectionNumber: Int, in course: Course
    ) async -> AssistToolOutcome {
        let done: AssistToolOutcome = AssistToolOutcome.wrote(already, detail: already)
        guard classLeftOnTheFrontPage(forSection: sectionNumber, in: course) != nil else {
            return done
        }
        let backedUp: Bool = await backUpOnceForThisConversation(course, forSection: sectionNumber)
        if !backedUp {
            return refusedWithoutABackup(course, notDone: .nothingChanged)
        }
        switch await changeTheFrontPageOnly(after: change, forSection: sectionNumber, in: course) {
        case .nothingToChange:
            return done
        case .nowShows(let className):
            let said: String = FrontPageStillShows.Wording.nowShows(class: className)
            return AssistToolOutcome.wrote(said, detail: said)
        case .behind(var behind):
            if surface == .menu {
                behind.isAllThatWasLeft = true
                return saying(behind, after: done)
            }
            let said: String = toldToAnAssistant(behind)
            return AssistToolOutcome.wrote(said, detail: said)
        }
    }

    /// Try Again on a front page that could not follow: nothing but the
    /// front page is written, and no Undo step is made. Undo of the change
    /// it follows puts it back, as its step says (`keepsTheFrontPageTrue`).
    func tryTheFrontPageAgain(_ behind: FrontPageStillShows) async -> FrontPageStillShows.TriedAgain {
        guard let course = course(withCode: behind.courseCode) else {
            return .behind(behind)
        }
        if SectionIndexPointer.lookAgain(at: behind, in: course) == .couldNotBeRead {
            // Not to be read is not put right: the same again, with the cause
            // it has now.
            var unreadable: FrontPageStillShows = behind
            unreadable.problem = .notTold
            return .behind(unreadable)
        }
        let tried: FrontPageStillShows.TriedAgain = await changeTheFrontPageOnly(
            after: behind.change, forSection: behind.sectionNumber, in: course
        )
        guard case .behind(var stillBehind) = tried else {
            return tried
        }
        stillBehind.isAllThatWasLeft = behind.isAllThatWasLeft
        return .behind(stillBehind)
    }

    /// The section's front page as it is now, or `couldNotBeRead` when the
    /// course is not there.
    func frontPageAsRead(courseCode: String, sectionNumber: Int) -> SectionIndexPointer.AsRead {
        guard let course = course(withCode: courseCode) else {
            return .couldNotBeRead
        }
        return SectionIndexPointer.asRead(forSection: sectionNumber, in: course)
    }

    /// Whether the front page has followed the classes hidden at Deploy
    /// (#1068, rulings 227.2 and 228.2), where the hide's own answer says
    /// nothing of it and after a Finish: it is tried once more, with no Undo
    /// step. One that cannot be read shows what it showed `before` the hide.
    func theFrontPageAfterTheHideAtDeploy(
        courseCode: String, sectionNumber: Int, pagesHidden: Int, before: SectionIndexPointer.AsRead
    ) async -> FrontPageStillShows.AtDeploy {
        guard let course = course(withCode: courseCode) else {
            return .cannotTell
        }
        let change: FrontPageStillShows.Change = .hidden(isSeveral: pagesHidden != 1)
        switch (SectionIndexPointer.asRead(forSection: sectionNumber, in: course), before) {
        case (.nothingToFollow, _):
            return .hasFollowed
        case (.text, _):
            let tried: FrontPageStillShows.TriedAgain = await changeTheFrontPageOnly(
                after: change, forSection: sectionNumber, in: course
            )
            guard let behind = tried.stillBehind else {
                return .hasFollowed
            }
            return .behind(behind)
        case (.couldNotBeRead, .text(let shownBefore)):
            guard let due = SectionIndexPointer.anotherClassShown(
                on: shownBefore, forSection: sectionNumber, in: course
            ) else {
                return .hasFollowed
            }
            let behind: FrontPageStillShows = FrontPageStillShows(
                change: change, stillShows: due.shown, problem: .notTold,
                courseCode: course.code, sectionNumber: sectionNumber
            )
            rememberTheFrontPage(leftBehind: behind, forSection: sectionNumber, in: course)
            return .behind(behind)
        case (.couldNotBeRead, .nothingToFollow), (.couldNotBeRead, .couldNotBeRead):
            return .cannotTell
        }
    }

    /// The hide made for a deploy was taken back: this window's commands no
    /// longer have it, nor the front page it was refused.
    func theHideAtDeployWasTakenBack(courseCode: String, sectionNumber: Int, isTheNewestChange: Bool) {
        if isTheNewestChange {
            history.forgetTheNewestChange(courseCode: courseCode, sectionNumber: sectionNumber)
        }
        if let course = course(withCode: courseCode) {
            rememberTheFrontPage(leftBehind: nil, forSection: sectionNumber, in: course)
        }
    }

    /// The preview a hide at Deploy stopped, once nothing is deployed.
    func startThePreviewStoppedAtDeploy(courseCode: String, sectionNumber: Int) {
        restartThePreviewNothingChanged(true, course: course(withCode: courseCode), sectionNumber: sectionNumber)
    }

    private func changeTheFrontPageOnly(
        after change: FrontPageStillShows.Change, forSection sectionNumber: Int, in course: Course
    ) async -> FrontPageStillShows.TriedAgain {
        let frontPage: SectionIndexPointer.Following = SectionIndexPointer.repointIndex(
            forSection: sectionNumber, in: course
        )
        let section: String = AssistToolRunner.frontPageKey(forSection: sectionNumber, in: course)
        rememberHowTheFrontPageFollowed(
            frontPage, forSection: sectionNumber, in: course,
            changesBefore: frontPagesLeftBehind[section]?.changesBefore
        )
        if let written = frontPage.savedFile {
            writesWithNoNewUndoEntry += 1
            history.addToTheNewestChange(written, courseCode: course.code, sectionNumber: sectionNumber)
            // At Deploy the deploy builds the site itself.
            if previewFollowsAChange {
                _ = await bringThePreviewUpToDate(for: course, sectionNumber: sectionNumber)
            }
        }
        if case .changed(_, let nowShows) = frontPage, let nowShows {
            return .nowShows(nowShows)
        }
        if let behind = FrontPageStillShows.from(
            frontPage, change: change, course: course, sectionNumber: sectionNumber
        ) {
            return .behind(behind)
        }
        return .nothingToChange
    }

    /// A command that ends with "already published", or hidden, has said so
    /// of those pages: an earlier change left part way no longer takes them
    /// back (#1068, `UndoLaterChange`). No page is written.
    private func keepWhatIsRightAlready(
        _ plan: AssistPublishPlan, forSection sectionNumber: Int, in course: Course
    ) async {
        let step: JournaledStep = JournaledStep(
            course: course, section: sectionNumber,
            maker: undoMaker(plan.publishes ? "publishPages" : "hidePages")
        )
        for page in plan.pagesFoundRight {
            step.isRightAlready(page.fileURL)
        }
        await step.setAsideWhatIsRightAlready()
    }

    /// The transcript line after a publish or unpublish: the caller's sentence
    /// about what was WRITTEN, then every page the writer declined — on the
    /// card or at the write — named (#186). Built from the outcome, never
    /// from the plan's count, so a declined page cannot be reported as done.
    ///
    /// `countingOnlyThePagesNamed` is Publish Class for a Date's: its answer
    /// counts the day's classes this published, never the pages they link to
    /// or a class that was already published (ruling 223.13).
    ///
    /// With no `summary` it is the pages' own sentence: an assistant names one
    /// page and counts more, which its table names (ruling 304.11); the
    /// menu, whose table came before Go, counts. An assistant names the one
    /// page with a `summary` too, so a day's class gives no date (ruling 321.1).
    static func whatWasDone(
        _ plan: AssistPublishPlan,
        declinedNow: [String],
        countingOnlyThePagesNamed: Bool = false,
        summary: ((Int) -> String)? = nil,
        fromTheMenu: Bool = false
    ) -> String {
        var declined: [String] = []
        for page in plan.noRoomForAKey {
            declined.append(page.displayTitle)
        }
        for title in declinedNow where !declined.contains(title) {
            declined.append(title)
        }
        var writtenTitles: [String] = []
        for change in plan.changes where !declinedNow.contains(change.page.displayTitle) {
            writtenTitles.append(change.page.displayTitle)
        }
        let written: Int = writtenTitles.count
        var aboutThePages: String = plan.publishes
            ? AssistWording.pagesArePublished(written) : AssistWording.pagesAreNowHidden(written)
        if written == 1 && !fromTheMenu {
            aboutThePages = plan.publishes
                ? AssistWording.publishedThePage(writtenTitles[0]) : AssistWording.thePageIsNowHidden(writtenTitles[0])
        }
        var toCount: Int = written
        if countingOnlyThePagesNamed {
            toCount = 0
            for change in plan.changes
            where !change.becauseLinked && !declinedNow.contains(change.page.displayTitle) {
                toCount += 1
            }
        }
        var everyNamedPageDeclined: Bool = !plan.namedPages.isEmpty
        for page in plan.namedPages where !declined.contains(page.displayTitle) {
            everyNamedPageDeclined = false
        }
        var said: String = ""
        if !everyNamedPageDeclined {
            // One page is named, whatever was asked for (ruling 321.1).
            let namesTheOnePage: Bool = written == 1 && !fromTheMenu
            said = namesTheOnePage ? aboutThePages : summary?(toCount) ?? aboutThePages
        } else if written > 0 {
            said = aboutThePages
        }
        if !declined.isEmpty {
            let sentence: String = AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: declined, fromTheMenu: fromTheMenu)
            said = said.isEmpty ? sentence : said + " " + sentence
        }
        return said
    }

    // MARK: - Preview, undo, deploy

    private func rebuildPreview(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.refused(refusal(from: found).message)
        }
        let answer: SectionWindowControllers.PreviewAnswer = await answerOfBringingThePreviewUpToDate(
            for: located.course, sectionNumber: located.sectionNumber, afterAChange: false
        )
        var message: String = answer.sentence
        // The one sentence on this path that asks to be asked again (#457).
        if surface == .menu && message == AssistWording.courseIsBeingCopied(course: located.course.code) {
            message = AssistWording.courseIsBeingCopiedFromTheMenu(course: located.course.code)
        }
        return AssistToolOutcome.wrote(message, detail: message, isShownInTheWindow: answer.isShownInTheWindow)
    }

    /// Open in Obsidian, asked of the assistant (#610): the section window's
    /// own button, pressed — so the page on screen, the locked-pages note and
    /// the add-ons offer are exactly the button's, and its trail line is the
    /// route's, written once.
    ///
    /// The order is the rulings': the course and section first (the reply
    /// names them); then an assistant working from another app is refused,
    /// because that process has no preview to read and no window to ask in;
    /// then a Mac with no Obsidian; then the window, brought up as a rebuild
    /// or a deploy brings it. REJECTED: opening the section's front page from
    /// another app's process with `FolderActions` directly — that skips the
    /// add-ons offer and the reference note, the "one command, two
    /// behaviours" fault the HIG sweep removed.
    ///
    /// The turn ends here (`answered`/`refused`): a second lap would only
    /// invent a follow-up.
    private func openInObsidian(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.refused(refusal(from: found).message)
        }
        let course: Course = located.course
        let section: String = String(located.sectionNumber)
        if surface == .mcp {
            return AssistToolOutcome.refused(
                AssistWording.openInObsidianIsInTheSectionWindow(course: course.displayCode, section: section)
            )
        }
        if !obsidianOpening.isInstalled() {
            return AssistToolOutcome.refused(AssistWording.obsidianIsNotOnThisMachine())
        }
        if sectionWindow(for: course, sectionNumber: located.sectionNumber) == nil {
            _ = await revealSectionOnScreen(course: course, sectionNumber: located.sectionNumber)
        }
        guard let window = sectionWindow(for: course, sectionNumber: located.sectionNumber) else {
            return AssistToolOutcome.refused(
                AssistWording.openInObsidianFoundNoWindow(course: course.displayCode, section: section)
            )
        }
        let press: OpenInObsidianPress = await window.openInObsidian()
        let said: String = AssistToolRunner.sentence(for: press, course: course.displayCode, section: section)
        if press == .noWindow || press == .didNotOpen {
            return AssistToolOutcome.refused(said)
        }
        return AssistToolOutcome.answered(said, detail: said)
    }

    /// What a press of Open in Obsidian came to, in the teacher's words
    /// (#610). The page is named from the answer read at the press — the
    /// one that opened — never from a second look at the window.
    static func sentence(for press: OpenInObsidianPress, course: String, section: String) -> String {
        switch press {
        case .opened(let answer):
            switch answer {
            case .page(_, let place, _):
                return AssistWording.openedThePageInObsidian(page: AssistToolRunner.lastPart(of: place))
            case .fallback(let reason):
                if reason == .noPageShowing {
                    return AssistWording.openedTheSectionNoPageShowing(course: course, section: section)
                }
                return AssistWording.openedTheSectionPageNotFound(course: course, section: section)
            }
        case .waitingForAnAnswer:
            return AssistWording.obsidianOpensAfterTheQuestion(course: course, section: section)
        case .alreadyOpening:
            return AssistWording.obsidianIsAlreadyOpening(course: course)
        case .noWindow:
            return AssistWording.openInObsidianFoundNoWindow(course: course, section: section)
        case .didNotOpen:
            return AssistWording.openInObsidianDidNotOpen(course: course, section: section)
        }
    }

    /// "section1/All Classes/Unit 2, Day 3" → "Unit 2, Day 3": a page's
    /// place in the course, as the sidebar names it.
    private static func lastPart(of place: String) -> String {
        var parts: [Substring] = place.split(separator: "/")
        guard let last = parts.popLast() else {
            return place
        }
        return String(last)
    }

    /// What is said when a publish or a hide stopped part way (#412): one
    /// key, and — in the in-app assistant, when this conversation saved a copy
    /// — the pointer to the banner's Restore Section button, because the undo
    /// entry is abandoned on a throw and that copy is the way back.
    private func publishStoppedPartWay(what: String, problem: String, sectionNumber: Int) -> String {
        let said: String = AssistWording.publishStoppedPartWay(what: what, problem: problem)
        if surface == .local && hasConversationBackup {
            return said + " " + AssistWording.restoreSectionPutsItBack(section: String(sectionNumber))
        }
        // The menu has no Restore banner; its way back is the copy it made
        // just before this change, in the course's Backups.
        if surface == .menu && hasConversationBackup {
            return said + " " + AssistWording.restoreFromBackupPutsItBack
        }
        return said
    }

    /// What is said when an action's step did not go in (#899, U3): the
    /// action's own "Nothing was …: …" when nothing was written, which the
    /// door makes true (all or none). When a file could not be put back
    /// after the step was refused (`JournaledStepError.leftPartWay`, the
    /// second review of U3a, MEDIUM a) a page holds the new content, so it
    /// is said as part way (`publishStoppedPartWay`, true there), naming
    /// where each page's earlier content is kept, and counted as a write
    /// with no new undo entry (#531), so the Section menu's trail does not
    /// say "changed nothing".
    private func saidWhenTheStepStopped(
        _ error: Error, nothing: String = "Nothing was changed", what: String, sectionNumber: Int
    ) -> String {
        if case JournaledStepError.leftPartWay = error {
            writesWithNoNewUndoEntry += 1
            return publishStoppedPartWay(what: what, problem: error.localizedDescription, sectionNumber: sectionNumber)
        }
        return "\(nothing): \(error.localizedDescription)"
    }

    /// Adding curriculum mentions and writing How I Teach, whose step did not
    /// go in: a full disk, or the page and how to unlock it, after the opening
    /// as a sentence of its own (rulings 222.1 and 222.15). Anything else as
    /// any action's (`saidWhenTheStepStopped`).
    private func saidWhenAPageOfTheTeachersStopped(
        _ error: Error, nothing: String = "Nothing was changed", what: String, course: Course, sectionNumber: Int
    ) -> String {
        if let whatToDo = SaveThatStopped.whatToDoAndAskAgain(error, workingFolder: course.workingFolderURL) {
            return "\(nothing). \(whatToDo)"
        }
        return saidWhenTheStepStopped(error, nothing: nothing, what: what, sectionNumber: sectionNumber)
    }

    /// The refusal of a change of several pages whose step did not go in
    /// (#1068): what was not done, that nothing was changed, and the page in
    /// the way or why, which the menu's sheet shows with Try Again. The model reads
    /// the class form, the teacher the course's own word. A step left part
    /// way says so (`ChangeLeftPartWay`).
    private func refusedWhenTheSaveStopped(
        _ error: Error, change: SaveThatStopped.Change, course: Course,
        nothing: String = "Nothing was changed", what: AssistWording.PartWayWhat, sectionNumber: Int
    ) -> AssistToolOutcome {
        let noun: ClassNoun = course.configuration.classNoun
        if let left = ChangeLeftPartWay.from(error, change: change, course: course, section: sectionNumber) {
            writesWithNoNewUndoEntry += 1
            return AssistToolOutcome(
                summary: left.asSentences, detail: left.inTheClassForm.asSentences, shouldContinue: false,
                leftPartWay: saidOnTheBannerFromTheAssistant(left)
            )
        }
        if ChangeLeftPartWay.isSomeOfItMade(error) {
            // The step cannot be found again to be put right: what is true.
            writesWithNoNewUndoEntry += 1
            return AssistToolOutcome.refused(
                ChangeLeftPartWay.title(of: change, noun: .class),
                showingTheTeacher: ChangeLeftPartWay.title(of: change, noun: noun)
            )
        }
        guard let stopped = SaveThatStopped.from(
                  error, change: change, noun: noun, course: course.displayCode, workingFolder: course.workingFolderURL
              ),
              let forTheModel = SaveThatStopped.from(
                  error, change: change, course: course.displayCode, workingFolder: course.workingFolderURL
              ) else {
            let said: String = saidWhenTheStepStopped(
                error, nothing: nothing, what: what.said(noun: .class), sectionNumber: sectionNumber
            )
            return AssistToolOutcome.refused(said, showingTheTeacher: what.inTheCoursesWords(said, noun: noun))
        }
        if stopped.isForAnotherChange {
            // Saved before the other change finished, so it does not hold it:
            // Try Again saves a new one in its place (`theCopyOfTheCourse`).
            copyOfTheLastMenuChange?.missesAChange = true
        }
        return AssistToolOutcome(
            summary: stopped.asSentences, detail: forTheModel.asSentences, shouldContinue: false, saveStopped: stopped
        )
    }

    /// The menu's sheet says it and asks; an assistant has no buttons, so the
    /// section's banner has them at once (`whenPuttingBackFails.banner`).
    private func saidOnTheBannerFromTheAssistant(_ left: ChangeLeftPartWay) -> ChangeLeftPartWay? {
        if surface == .menu {
            return left
        }
        if !left.left.isOnAListOfItsOwn {
            ChangesLeftPartWay.shared.notNow(left)
        }
        return nil
    }

    /// What another program on this Mac holds that stands in the way of
    /// building this course — the EARLY look, before anything is stopped
    /// (#156). Nil when the way is clear or there is no working folder.
    ///
    /// `section` is the section the build would be of (#835); nil asks for
    /// the whole course, which start-of-year work does.
    private func whatBlocksABuild(
        of course: Course, asker: WorkLeaseFiles.Asker = .aBuild, section: Int? = nil
    ) -> WorkLeaseFiles.Holding? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        return WorkLeaseRegistry.whatBlocksABuild(
            folderPath: folder.path, courseCode: course.code, afterTaking: false, asker: asker, section: section
        )
    }

    /// What an outside assistant's change to this course meets (#433):
    /// clear, a site being built elsewhere, or a preview elsewhere that is
    /// only being served. `.clear` with no working folder. `section` is the
    /// section a rebuild or deploy is of (#835); nil asks for the whole
    /// course.
    private func outsideChangeMeets(_ course: Course, section: Int? = nil) -> WorkLeaseFiles.OutsideChangeMeets {
        guard let folder = workspace.workspaceURL else {
            return .clear
        }
        return WorkLeaseRegistry.whatAnOutsideChangeMeets(
            folderPath: folder.path, courseCode: course.code, section: section
        )
    }

    /// The tools that are not page changes, or that decide about building
    /// themselves, and so are not held back by `outsideChangeHeldBack`
    /// (#433). `rebuild_preview` and `deploy_section` answer for themselves;
    /// a deploy set for later waits for a build when its time comes; a
    /// backup is a copy; the timetable is a note about the teacher's week; a
    /// handout's PDF is in no course.
    static let writingToolsTheBuildingGateLeavesAlone: Set<String> = [
        "rebuild_preview", "deploy_section", "schedule_deploy", "cancel_scheduled_deploy",
        "back_up_course", "remember_timetable", "typeset_pdf",
    ]

    /// An outside assistant's CHANGE to a course while a site of that course
    /// is being BUILT elsewhere is refused before anything is backed up or
    /// written (#433, Russell 2026-10-03; the same rule as Windows'
    /// `RefuseIfPlantoirIsBuilding`). A preview that is only being served
    /// holds nothing back. Nil — go ahead — for the in-app assistant, for a
    /// read, and for anything not held back.
    ///
    /// At the door, on the tool's own `readOnly` flag, for the same reason as
    /// the reference-course gate above it: a list of the writing tools kept
    /// by hand is the list somebody forgets to extend.
    private func outsideChangeHeldBack(_ call: AssistToolCall) -> AssistToolOutcome? {
        if surface != .mcp {
            return nil
        }
        guard let tool = definition(named: call.function.name), !tool.readOnly else {
            return nil
        }
        if AssistToolRunner.writingToolsTheBuildingGateLeavesAlone.contains(tool.name) {
            return nil
        }
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        var code: String = AssistToolRunner.text("course", in: call.argumentValues)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if code.isEmpty, let pending = history.nextToUndo {
            code = pending.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        var course: Course? = nil
        for candidate in coursesAsSavedNow where candidate.code.lowercased() == code.lowercased() {
            course = candidate
        }
        // A course that cannot be found is the tool's own refusal to give.
        guard let course else {
            return nil
        }
        guard case .building(let holding) = WorkLeaseRegistry.whatAnOutsideChangeMeets(
            folderPath: folder.path, courseCode: course.code
        ) else {
            return nil
        }
        let section: Int = number("section", in: call.argumentValues) ?? 0
        WorkLeaseRegistry.noteDeclined(
            act: "an outside assistant's \(tool.name)", courseCode: course.code,
            sectionNumber: section, holding: holding
        )
        return AssistToolOutcome.refused(AssistWording.courseIsBeingBuilt(course: course.code))
    }

    /// The assistant's change to a section the Section menu is changing
    /// right now (#457's ruling: the menu route has its own claim,
    /// `SectionMenuActivity`). Refused before anything is backed up or
    /// written. Nil — go ahead — for the menu itself, for a read, and when
    /// the menu is not changing that section.
    private func menuChangeHeldBack(_ call: AssistToolCall) -> AssistToolOutcome? {
        if surface == .menu {
            return nil
        }
        guard let tool = definition(named: call.function.name), !tool.readOnly else {
            return nil
        }
        // It touches no course, and naming none it would be judged by the
        // last change below.
        if tool.name == "typeset_pdf" {
            return nil
        }
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        var code: String = AssistToolRunner.text("course", in: call.argumentValues)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        var section: Int? = number("section", in: call.argumentValues)
        if code.isEmpty, let pending = history.nextToUndo {
            code = pending.courseCode
            section = pending.sectionNumber
        }
        if code.isEmpty {
            return nil
        }
        guard SectionMenuActivity.isChanging(folderPath: folder.path, courseCode: code, sectionNumber: section) else {
            return nil
        }
        var sectionText: String = "?"
        if let section {
            sectionText = String(section)
        }
        return AssistToolOutcome.refused(AssistWording.sectionIsChangingFromTheMenu(
            course: code, section: sectionText, noun: classNoun(ofCourse: code)
        ))
    }

    /// A refusal's sentence, in the voice of whoever asked (#457 batch B):
    /// the two a code-built call from the Section menu can meet that speak
    /// as a conversation — "ask me", "ask again" — have twins; every other
    /// refusal reads the same either way.
    private func sayingWhy(_ refusal: AssistToolRefusal) -> String {
        if surface != .menu {
            return refusal.message
        }
        switch refusal {
        case .noClassOn(let day, let code, let number):
            return AssistWording.noClassOnFromTheMenu(
                day: AssistWording.laterClassesDay(weekday: day.weekdayName, date: day.text),
                course: code, section: String(number), noun: noun(forCourse: code)
            )
        case .noPageByThatName(let names, let code, let number):
            // The menu sends each page by its folder as well as its name;
            // the teacher is told the name they ticked.
            var titles: [String] = []
            for name in names {
                titles.append(AssistToolRunner.lastPartOfAName(name))
            }
            if titles.count == 1 {
                return AssistWording.noPageCalledFromTheMenu(page: titles[0], course: code, section: String(number))
            }
            return AssistWording.noPagesCalledFromTheMenu(
                pages: AssistPublishPlan.listing(titles), course: code, section: String(number)
            )
        default:
            return refusal.message
        }
    }

    /// "section1/All Classes/Unit 2, Day 5" → "Unit 2, Day 5".
    static func lastPartOfAName(_ name: String) -> String {
        if let lastSlash = name.lastIndex(of: "/") {
            return String(name[name.index(after: lastSlash)...])
        }
        return name
    }

    /// What is said when another program is in the way (#156).
    ///
    /// An assistant working from another app is told `courseIsBeingBuilt`
    /// (#433; `courseIsBusy` until then): it is talking to the program that
    /// is building, nothing was changed, and it can ask again once the build
    /// has finished. Since #433 only a site being BUILT reaches here for it —
    /// a preview that is only open is answered before. The teacher, in the
    /// app, is told `courseIsBeingBuiltElsewhere`, which says where the other
    /// work might be — somewhere they cannot see from this window.
    func builtElsewhereSentence(for course: Course) -> String {
        switch surface {
        case .mcp:
            return AssistWording.courseIsBeingBuilt(course: course.code)
        case .local, .menu:
            return AssistWording.courseIsBeingBuiltElsewhere(course: course.displayCode)
        }
    }

    /// The window this section is open in, if one is on screen.
    private func sectionWindow(
        for course: Course, sectionNumber: Int
    ) -> SectionWindowControllers.Controller? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        return SectionWindowControllers.shared.controller(
            folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
        )
    }

    /// Makes a real window show this section, for the LOCAL assistant only
    /// — `deploy_section` and `bring the preview up to date` both call this
    /// before falling back to running silently, so asking through the
    /// assistant does the same thing pressing the button would: a console,
    /// a progress header, a live-site link, all on screen.
    ///
    /// Reuses an already-open window on the same working folder if one
    /// exists — the common case, since the assistant is almost always
    /// opened FROM an already-open window's sidebar — rather than opening
    /// a new one every time. Only opens a fresh window when none is open
    /// at all (`openMainWindow`, present only for the local assistant).
    ///
    /// Returns once `SectionWindowControllers` has actually registered a
    /// controller for the section, or gives up after a short wait — moving
    /// `.selection` is not itself the section appearing: `SectionDetailView`
    /// still has to mount and run its own `.onAppear` on a real SwiftUI
    /// render pass before there is anything to press.
    /// Not private: `pollInterval`/`maxAttempts` let a test drive this
    /// without a multi-second real-time wait, and the "already-open window
    /// is reused, `openMainWindow` never called" behavior needs to be
    /// checked directly — the eventual `SectionWindowControllers`
    /// registration this waits for only ever happens from a REAL
    /// `SectionDetailView` mounting, which no unit test can produce.
    func revealSectionOnScreen(
        course: Course, sectionNumber: Int,
        pollInterval: Duration = .milliseconds(50), maxAttempts: Int = 40
    ) async -> Bool {
        guard let openMainWindow, let folder = workspace.workspaceURL else {
            return false
        }

        var target: WorkspaceModel? = AssistToolRunner.openWindowModel(forFolderPath: folder.path)

        if target == nil {
            // Snapshot who is already open, by identity — the NEW window's
            // model is whichever one appears in `windowModels` that was not
            // here before, not (yet) one we can find by folder path.
            let alreadyOpen: [ObjectIdentifier] = WorkspaceModel.windowModels.map { ObjectIdentifier($0) }
            // Tell the new window which folder it is for BEFORE it decides:
            // with no other window open it would otherwise reopen the last
            // working folder, write a reopen the teacher never saw, and be
            // moved a moment later (#311 review M1).
            WorkspaceModel.folderForNextNewWindow = folder.path
            openMainWindow()
            var freshModel: WorkspaceModel?
            for _ in 0..<maxAttempts {
                for model in WorkspaceModel.windowModels where !alreadyOpen.contains(ObjectIdentifier(model)) {
                    freshModel = model
                    break
                }
                if freshModel != nil {
                    break
                }
                try? await Task.sleep(for: pollInterval)
            }
            // A brand-new window's own WorkspaceModel starts with no
            // folder at all — `WindowRootView` creates it bare and its own
            // `onAppear` only GUESSES a folder (`adoptFolderForNewWindow`,
            // keyed off whichever window was most recently key in
            // AppKit's own terms). This assistant's workspace already
            // KNOWS the right folder — there is no reason to leave a
            // fresh window guessing at it, or to trust the guess when we
            // have the actual answer. Set it directly, unconditionally: a
            // mid-session window never goes through the launch-time
            // restoration-claim path this could otherwise race with (see
            // `WindowRootView.attemptClaim`'s own comment — "a mid-session
            // window inherits nothing" from that path), so nothing else
            // is going to set this window's folder out from under us.
            if let freshModel {
                freshModel.adoptRestoredPath(folder.path)
                target = freshModel
            }
            // Served or not, the request is over: a window that never came
            // must not hand this folder to the next one the teacher opens.
            WorkspaceModel.folderForNextNewWindow = nil
        }

        guard let target else {
            return false
        }

        target.selection = SidebarSelection.section(course.code, sectionNumber)
        NSApp.activate(ignoringOtherApps: true)
        target.window?.makeKeyAndOrderFront(nil)

        for _ in 0..<maxAttempts {
            if sectionWindow(for: course, sectionNumber: sectionNumber) != nil {
                return true
            }
            try? await Task.sleep(for: pollInterval)
        }
        return sectionWindow(for: course, sectionNumber: sectionNumber) != nil
    }

    /// An already-open window's model working in this folder, if one exists
    /// — however either of them spells the folder (`FolderIdentity`, #189).
    static func openWindowModel(forFolderPath path: String) -> WorkspaceModel? {
        for model in WorkspaceModel.windowModels {
            guard let openPath = model.workspaceURL?.path else {
                continue
            }
            if FolderIdentity.isSameFolder(openPath, path) {
                return model
            }
        }
        return nil
    }

    /// Stop the preview before changing files. Returns whether one was up.
    ///
    /// Called BEFORE the writes, which is the whole point of it being a
    /// separate step. A preview left serving while the pages underneath it are
    /// rewritten is serving a half-changed site, and the teacher's next
    /// refresh is a race they cannot see they are in.
    private func stopThePreviewBeforeWriting(
        for course: Course, sectionNumber: Int
    ) async -> Bool {
        guard let window = sectionWindow(for: course, sectionNumber: sectionNumber) else {
            return false
        }
        // Another program is building or previewing this course (#156), so
        // the restart after the write would be declined — and a preview
        // stopped now would then stay down. The write itself never conflicts
        // with a build (Markdown is not what a build clears), so it goes
        // ahead and the teacher's preview is left up; the note after the
        // write says why it was not refreshed.
        // The restart is of this section, so only work on it counts (#835).
        if whatBlocksABuild(of: course, section: sectionNumber) != nil {
            return false
        }
        if !window.isPreviewRunning() {
            return false
        }
        // Awaited. A stop that is still finishing when the rebuild starts
        // kills the rebuild, and the teacher is left with no preview and a
        // site on disk from before their change.
        await window.stopPreview()
        return true
    }

    /// Put the section's preview back up, built from what is now on disk.
    ///
    /// Always a full stop and restart when one is running, never a quiet
    /// rebuild underneath it: "Preview" asks to be shown the section as it is
    /// NOW, and the running preview is precisely the stale thing being
    /// complained about.
    ///
    /// Two paths, and which one runs depends on whether a section window
    /// ends up open — not on a flag anyone passes. The LOCAL assistant
    /// tries `revealSectionOnScreen` first when none is open yet, exactly
    /// as `deploySection` does (see its own doc comment for why):
    ///
    /// * **A window is open** (already, or because the local assistant just
    ///   put one there). Its own Preview is started, which builds AND
    ///   serves. Nothing else builds, because starting it builds: doing a
    ///   `--build-only` pass first would build the same site twice and make a
    ///   teacher wait through both.
    /// * **No window is open**, and either nothing could open one (MCP, a
    ///   scheduled deploy) or the local assistant tried and it did not work
    ///   out in time. Nobody can be shown anything, so the site is brought
    ///   up to date on disk and the answer says so plainly rather than
    ///   claiming a preview that does not exist.
    private func bringThePreviewUpToDate(
        for course: Course, sectionNumber: Int
    ) async -> String {
        return await answerOfBringingThePreviewUpToDate(
            for: course, sectionNumber: sectionNumber, afterAChange: true
        ).sentence
    }

    /// `bringThePreviewUpToDate`, with whether the section's window has
    /// already shown the answer (#1033).
    ///
    /// `afterAChange` is false only for `rebuild_preview` itself: everywhere
    /// else this runs after a change that has ALREADY been written, so
    /// nothing it says to an outside assistant may read as a refusal (#433).
    private func answerOfBringingThePreviewUpToDate(
        for course: Course, sectionNumber: Int, afterAChange: Bool
    ) async -> SectionWindowControllers.PreviewAnswer {
        // Before anything is stopped (#351's second review, SF1): while a copy
        // of the course is being zipped the window's own Preview refuses, so
        // stopping a running preview first would end it and start nothing.
        if let folder = workspace.workspaceURL,
           CourseActivity.courseIsBeingCopied(folderPath: folder.path, courseCode: course.code) {
            return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.courseIsBeingCopied(course: course.code))
        }
        if let folder = workspace.workspaceURL,
           CourseActivity.courseIsRenamingAFolder(folderPath: folder.path, courseCode: course.code) {
            return SectionWindowControllers.PreviewAnswer(sentence: CourseActivity.folderRenameIsUnderWay(course: course.code))
        }
        // A preview of a section cannot start while this copy of Plantoir is
        // deploying that same section (#381). Asked here, before a window is
        // opened, a preview stopped or a no-window rebuild run, for the same
        // reason as the copy check above: the window's own Preview refuses, so
        // going on would stop the teacher's preview, start nothing, and tell
        // the conversation a preview is on its way (#381's review, S1). Covers
        // both paths below — the window's and the `--build-only` rebuild's.
        if let folder = workspace.workspaceURL,
           CourseActivity.sectionPublishIsRunning(
               folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
           ) {
            WorkLeaseRegistry.noteDeclinedWhileItsSectionDeploys(
                courseCode: course.code, sectionNumber: sectionNumber
            )
            return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.sectionIsBeingDeployed(
                course: course.code, section: String(sectionNumber)
            ))
        }
        // An outside assistant (#433, Russell 2026-10-03). It has no window,
        // so whatever it does here is the headless rebuild, which would end
        // the preview the teacher is reading. So a preview another program is
        // SERVING is left exactly as it is, nothing is built, and the answer
        // is that the change is saved and the teacher will see it after
        // stopping and starting their preview. A site being BUILT elsewhere
        // refuses `rebuild_preview` as before; after a change that has been
        // written it is said as saved, never as busy.
        if surface == .mcp {
            switch outsideChangeMeets(course, section: sectionNumber) {
            case .previewServed:
                return SectionWindowControllers.PreviewAnswer(sentence: leftTheOpenPreviewAlone(course: course, sectionNumber: sectionNumber, afterAChange: afterAChange))
            case .building(let holding):
                if afterAChange {
                    return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.changesAreSavedWhileTheCourseIsBuilt(
                        course: course.code, section: String(sectionNumber)
                    ))
                }
                WorkLeaseRegistry.noteDeclined(
                    act: WorkLeaseRegistry.assistantsAct("rebuild"), courseCode: course.code,
                    sectionNumber: sectionNumber, holding: holding
                )
                return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.courseIsBeingBuilt(course: course.code))
            case .clear:
                break
            }
        }

        // FIRST, before a window is opened or a preview stopped (#156): a
        // build another program is running, or a preview it is showing, is
        // not this conversation's to end.
        if let holding = whatBlocksABuild(of: course, section: sectionNumber) {
            WorkLeaseRegistry.noteDeclined(
                act: WorkLeaseRegistry.assistantsAct("rebuild"), courseCode: course.code,
                sectionNumber: sectionNumber, holding: holding
            )
            return SectionWindowControllers.PreviewAnswer(sentence: builtElsewhereSentence(for: course))
        }
        if sectionWindow(for: course, sectionNumber: sectionNumber) == nil {
            _ = await revealSectionOnScreen(course: course, sectionNumber: sectionNumber)
        }
        if let window = sectionWindow(for: course, sectionNumber: sectionNumber) {
            // Stop whatever is running first, and WAIT for it. "Preview" means
            // show me this section as it is now, so a preview already up is
            // the thing most in need of replacing — leaving it alone would
            // answer the request with the very page it was asked to refresh.
            //
            // The wait is not politeness. Stopping reaches into the container
            // and kills that section's processes, so a stop still finishing
            // when the rebuild starts kills the rebuild, and what gets served
            // is the last build allowed to complete — the site as it was
            // before.
            if window.isPreviewRunning() {
                await window.stopPreview()
            }
            // A preview the teacher asked for, not one that follows a change
            // (#1175, `FrontPageLeftBehind`).
            if !afterAChange {
                FrontPageLeftBehind.putRight(forSection: sectionNumber, in: course)
            }
            if let refusal = await window.startPreviewAndHearHowItWent() {
                return refusal
            }
            return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.previewIsRebuilding(
                course: course.code, section: String(sectionNumber)
            ))
        }

        if !afterAChange {
            FrontPageLeftBehind.putRight(forSection: sectionNumber, in: course)
        }
        let rebuild: AssistSiteWorkResult = await siteWork.rebuildPreview(
            course: course, sectionNumber: sectionNumber, maker: undoMaker(PreviewSettingsStep.actionKey)
        )
        if !rebuild.succeeded {
            if rebuild.wasBuiltElsewhere {
                // Another program started in the moment between the look
                // above and the rebuild's own lease. After a change an outside
                // assistant has made, still said as saved (#433).
                if surface == .mcp && afterAChange {
                    if case .previewServed = outsideChangeMeets(course, section: sectionNumber) {
                        return SectionWindowControllers.PreviewAnswer(sentence: leftTheOpenPreviewAlone(course: course, sectionNumber: sectionNumber, afterAChange: true))
                    }
                    return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.changesAreSavedWhileTheCourseIsBuilt(
                        course: course.code, section: String(sectionNumber)
                    ))
                }
                return SectionWindowControllers.PreviewAnswer(sentence: builtElsewhereSentence(for: course))
            }
            return SectionWindowControllers.PreviewAnswer(sentence: rebuild.message)
        }
        return SectionWindowControllers.PreviewAnswer(sentence: AssistWording.builtWithNoWindowOpen(
            course: course.code, section: String(sectionNumber)
        ))
    }

    /// An outside assistant's change, or its rebuild, left another program's
    /// open preview exactly as it was (#433): recorded on the trail, and
    /// answered with the plain sentence — saved; stop and start the preview.
    private func leftTheOpenPreviewAlone(course: Course, sectionNumber: Int, afterAChange: Bool) -> String {
        var asked: String = "a change"
        if !afterAChange {
            asked = "a rebuild"
        }
        ActivityTrail.note(
            .outsideChangeLeftThePreviewAlone,
            "an outside assistant's \(asked) left the preview open in Plantoir as it was — not rebuilt",
            course: course.code, section: sectionNumber
        )
        return AssistWording.changesAreSavedPreviewShowsTheOldPages(
            course: course.code, section: String(sectionNumber)
        )
    }

    /// Put the last change back — and put the section's preview back with it.
    ///
    /// **The order is stop → restore → start, and it is the same order
    /// `publishPages` uses.** It did not used to be: the undo wrote the files
    /// and stopped, so a teacher who had a preview up watched it go on serving
    /// the state they had just asked to leave. Worse than stale — a preview
    /// left running while the pages beneath it are rewritten is serving a
    /// half-changed site, and the next refresh is a race the teacher cannot see
    /// they are in.
    ///
    /// The stop is AWAITED, and that is load-bearing rather than tidy: stopping
    /// reaches into the container and kills that section's processes, so a stop
    /// still finishing when the next build starts kills the build too, and what
    /// gets served is the site as it was before. `stopThePreviewBeforeWriting`
    /// waits for the stop to actually finish rather than assuming it did.
    ///
    /// Restarting afterwards MATCHES PUBLISH rather than being conditional on a
    /// preview having been up. Undo is the inverse of a write and should leave
    /// the section in the same kind of state the write does; a version that
    /// restarted only when one had been running would make "unpublish" and
    /// "undo that" behave differently for no reason a teacher could see, which
    /// is exactly the sort of difference that gets reported months later.
    private func undoLastChange() async -> AssistToolOutcome {
        // No menu sends this any more (#899 u7-27): Edit ▸ Undo takes back a
        // change made from a menu, so these are the outside assistants' words.
        let nothingToUndo: String = AssistWording.nothingToUndo
        let stillAvailable: String = AssistWording.undoIsStillAvailable
        if history.isEmpty {
            return AssistToolOutcome.refused(nothingToUndo)
        }

        // Looked at before it is taken back, because the preview that has to
        // come down belongs to the section the change was made in, and a
        // change used to know only its files.
        guard let pending = history.nextToUndo else {
            return AssistToolOutcome.refused(nothingToUndo)
        }
        let course: Course? = course(withCode: pending.courseCode)

        // (a) Stop the preview, and wait until it has actually stopped.
        var previewWasStopped: Bool = false
        if let course, pending.rebuildsThePreview {
            previewWasStopped = await stopThePreviewBeforeWriting(
                for: course, sectionNumber: pending.sectionNumber
            )
        }

        // (b) Put the files back.
        let leftBehind: FrontPageAtAnUndo = frontPageAtAnUndo(of: pending, in: course)
        let result: AssistUndoResult = history.undo()
        if let course, result.skipped.isEmpty {
            settleTheFrontPage(leftBehind, afterTheUndoOf: pending, in: course)
        }

        // Getting a section ready for the start of the year is one act with
        // its own line, and so is taking it back (#96).
        if pending.kind == .startOfYear {
            ActivityTrail.note(
                .startOfTheYearChangeUndone,
                ActivityTrail.startOfYearUndoneLine(
                    source: startOfYearSource,
                    putBack: result.restored.count,
                    leftAsTheyAre: result.skipped.count
                ),
                course: pending.courseCode, section: pending.sectionNumber
            )
        }

        let answer: AssistUndoAnswer = result.answer
        if answer == .nothingToUndo {
            restartThePreviewNothingChanged(previewWasStopped, course: course, sectionNumber: pending.sectionNumber)
            return AssistToolOutcome.refused(result.description)
        }

        // Nothing was written, because a file the change touched has been
        // edited since (every other file is back already, or edited too).
        // This must not read like a success, and it used to. A repeat press
        // while a page is still edited lands here too (#555 Q2).
        if answer == .couldNotUndo {
            restartThePreviewNothingChanged(previewWasStopped, course: course, sectionNumber: pending.sectionNumber)
            let leftAloneCount: Int = result.skipped.count + result.leftApart.count
            var whichFiles: String = "\n\n" + listing(result.skipped + result.leftApart)
            if !result.skipped.isEmpty {
                whichFiles += "\n\n" + stillAvailable
            }
            return AssistToolOutcome.refused(
                AssistWording.couldNotUndo(result.whatHappened, leftAlone: leftAloneCount) + whichFiles,
                showingTheTeacher: AssistWording.couldNotUndo(
                    result.whatHappenedForTheTeacher, leftAlone: leftAloneCount
                ) + whichFiles
            )
        }

        // The new website has been deployed since (#959, Round 42 number
        // 13): it is given up and said so, and the change came off the list,
        // so the next undo reaches the dates.
        if answer == .gaveUpOnTheWebsite && result.restored.isEmpty {
            restartThePreviewNothingChanged(previewWasStopped, course: course, sectionNumber: pending.sectionNumber)
            return AssistToolOutcome.refused(UndoNewWebsiteAfterRollOver.stillOnline)
        }

        // The change came off the list — every file is back, whether this
        // press wrote it or an earlier one did (#555: a press that only
        // finds files already back still takes the entry off, and still
        // reaches (c) below, so the preview comes back up).
        var summary: String
        var teachersSummary: String
        if answer == .undid {
            summary = AssistWording.undid(result.whatHappened)
            teachersSummary = AssistWording.undid(result.whatHappenedForTheTeacher)
        } else if answer == .gaveUpOnTheWebsite {
            summary = UndoNewWebsiteAfterRollOver.stillOnline
            teachersSummary = summary
        } else {
            // Some files went back and the entry stayed, so the depth did not
            // move (#531): counted as a write. An old website record left as
            // it is does not hold the entry (#959).
            if !result.skipped.isEmpty {
                writesWithNoNewUndoEntry += 1
            }
            summary = AssistWording.undidPartly(
                result.whatHappened, leftAlone: result.skipped.count + result.leftApart.count
            )
            teachersSummary = AssistWording.undidPartly(
                result.whatHappenedForTheTeacher, leftAlone: result.skipped.count + result.leftApart.count
            )
        }

        var detail: String = summary
        if answer == .undidPartly {
            detail += "\n\n" + AssistWording.theOnesILeftAlone + "\n" + listing(result.skipped + result.leftApart)
        }
        if !result.skipped.isEmpty {
            detail += "\n\n" + stillAvailable
        }

        // (c) Put the preview back up, built from what is on disk now.
        if let course, pending.rebuildsThePreview {
            detail += "\n\n" + (await bringThePreviewUpToDate(
                for: course, sectionNumber: pending.sectionNumber
            ))
        }

        detail += "\n\n" + AssistWording.undoDoesNotReachTheLiveSite

        return AssistToolOutcome.wrote(teachersSummary, detail: detail)
    }

    /// How the front page stands to the change an undo is about to take back.
    private enum FrontPageAtAnUndo {
        case notOfThisChange

        /// That change was refused it, and it is remembered still.
        case stillLeftBehind

        /// That change was refused it, and a preview or a deploy has put it
        /// right since, so it is not among the change's own files.
        case putRightSince
    }

    private func frontPageAtAnUndo(of change: AssistChange, in course: Course?) -> FrontPageAtAnUndo {
        guard let course,
              let left = frontPagesLeftBehind[
                  AssistToolRunner.frontPageKey(forSection: change.sectionNumber, in: course)
              ], left.changesBefore == changeCount - 1 else {
            return .notOfThisChange
        }
        if !theCourseHasForgotten(left, forSection: change.sectionNumber, in: course) {
            return .stillLeftBehind
        }
        // Any class but the one the rule puts there is the teacher's own.
        if SectionIndexPointer.anotherClassShown(forSection: change.sectionNumber, in: course) != nil {
            return .notOfThisChange
        }
        return .putRightSince
    }

    /// Once the change is taken back: the front page is forgotten, or goes
    /// back with it by the rule, as an Undo from the Edit menu has it.
    private func settleTheFrontPage(
        _ frontPage: FrontPageAtAnUndo, afterTheUndoOf change: AssistChange, in course: Course
    ) {
        switch frontPage {
        case .notOfThisChange:
            return
        case .stillLeftBehind:
            FrontPageLeftBehind.forget(courseDirectory: course.directoryURL, section: change.sectionNumber)
        case .putRightSince:
            _ = SectionIndexPointer.repointIndex(forSection: change.sectionNumber, in: course)
        }
        frontPagesLeftBehind[AssistToolRunner.frontPageKey(forSection: change.sectionNumber, in: course)] = nil
    }

    /// The window's "redo that" (and "put it back" straight after an Undo):
    /// Edit ▸ Redo on the window's working folder (#899 u7-16), or nil when
    /// this runner is not a window's.
    func redoFromThisWindow() async -> AssistToolOutcome? {
        guard surface == .local, let editUndo = editUndoFromThisWindow else {
            return nil
        }
        return Self.outcome(ofTheWindows: await editUndo(UndoDirection.forward), direction: UndoDirection.forward)
    }

    /// What the window shows for Edit ▸ Undo or Redo chosen from it: the
    /// approved reply naming the item's own title when the step moved
    /// (Round 34 number 1, Round 37 number 2), the menu's own words when it
    /// refused (Round 21), that Cancel was chosen at the Obsidian question
    /// (Round 37 number 3), and for a greyed item or a move that moved
    /// nothing, that there is nothing to undo or redo in this working folder.
    static func outcome(ofTheWindows answer: EditUndoForTheWindow, direction: UndoDirection) -> AssistToolOutcome {
        switch answer {
        case .moved(let title):
            var reply: String = AssistWording.editRedoDone(title)
            if direction == UndoDirection.backward {
                reply = AssistWording.editUndoDone(title)
            }
            return AssistToolOutcome.wrote(reply, detail: reply)
        case .refused(let words):
            return AssistToolOutcome.refused(words.sentence)
        case .cancelled(let title):
            // Cancel at the Obsidian question (Round 37 number 3): the
            // step's own name, the title less its Undo or Redo.
            if direction == UndoDirection.backward {
                return AssistToolOutcome.refused(AssistWording.editUndoCancelled(AssistWording.theStep(inTitle: title, verb: "Undo ")))
            }
            return AssistToolOutcome.refused(AssistWording.editRedoCancelled(AssistWording.theStep(inTitle: title, verb: "Redo ")))
        case .refusedWithoutWords:
            // Refused, still on the list, and no words ruled for why (the
            // review of Mac A, M1): the window says nothing, as the menu
            // does, never "nothing to undo"; the model is told the truth.
            return AssistToolOutcome(
                summary: "",
                detail: "Nothing was changed. The change is still on the Edit menu's list.",
                shouldContinue: false
            )
        case .greyed, .movedNothing:
            if direction == UndoDirection.backward {
                return AssistToolOutcome.refused(AssistWording.nothingToUndoInThisWorkingFolder)
            }
            return AssistToolOutcome.refused(AssistWording.nothingToRedoInThisWorkingFolder)
        }
    }

    /// An undo that wrote nothing still stopped the preview at step (a), and
    /// the preview has to come back as it was: nothing on disk changed, so
    /// the window's own Preview is started again with no sentence added to
    /// the refusal. Until #555 these two returns left a running preview
    /// stopped, and the review of #555's plan (S4) pointed out that a repeat
    /// press while a page is still edited now always comes this way.
    private func restartThePreviewNothingChanged(_ previewWasStopped: Bool, course: Course?, sectionNumber: Int) {
        guard previewWasStopped, let course else {
            return
        }
        sectionWindow(for: course, sectionNumber: sectionNumber)?.startPreview()
    }

    // MARK: - Getting a section ready for the start of the year (#96)

    /// Why the plan could not be made: the sentence, and the trail's reason.
    private struct StartOfYearRefusal: Error {
        let message: String
        let reason: String
    }

    /// Where this runner's start-of-year acts are recorded as coming from.
    private var startOfYearSource: String {
        switch surface {
        case .mcp:
            return "mcp"
        case .local:
            return "assistant"
        case .menu:
            return "menu"
        }
    }

    /// The plan, worked out afresh from disk.
    private func startOfYearPlan(
        _ arguments: [String: Any]
    ) -> Result<(located: Located, plan: StartOfYearPlan), StartOfYearRefusal> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(StartOfYearRefusal(message: refusal(from: found).message, reason: "noSuchSection"))
        }
        var scheduled: Date? = nil
        if let folder = workspace.workspaceURL {
            scheduled = ScheduledDeploy.nextRun(
                courseCode: located.course.code, sectionNumber: located.sectionNumber,
                inWorkingFolder: folder
            )
        }
        let planned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL, today: today, scheduledDeploy: scheduled
        )
        switch planned {
        case .failure(let problem):
            return .failure(StartOfYearRefusal(message: problem.sentence, reason: problem.trailReason))
        case .success(let plan):
            return .success((located, plan))
        }
    }

    /// What getting the section ready would do. Changes nothing.
    private func planPrepareForStartOfYear(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch startOfYearPlan(arguments) {
        case .failure(let problem):
            return AssistToolOutcome.couldNotRead(problem.message)
        case .success(let found):
            if found.plan.changesNothing {
                if surface != .menu, let wouldShow = whatTheFrontPageWouldShow(located: found.located) {
                    // With its code, which the write asks for, for the
                    // model; the teacher's card is the sentence alone (#1175).
                    return AssistToolOutcome.planned(
                        wouldShow, plan: wouldShow + "\n\n" + StartOfYearPlanner.planCodeLine(found.plan.fingerprint),
                        card: wouldShow
                    )
                }
                let nothing: String = StartOfYearWording.nothingToDo(
                    first: found.plan.firstClass.displayTitle, nouns: found.plan.noun.plural
                )
                return AssistToolOutcome.wrote(nothing, detail: found.plan.describe())
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutTheStartOfTheYear(
                    course: found.located.course.code, section: "\(found.located.sectionNumber)"
                ),
                plan: found.plan.describe()
            )
        }
    }

    /// Carry the plan out — only when the code given is the code of the plan
    /// as it stands NOW, and only with a fresh backup of the course.
    ///
    /// **A fresh backup for this act, and a refusal without one** (the plan
    /// review's M2). `carryOut` goes ahead when its once-per-conversation
    /// backup fails, and that backup may predate earlier changes in the
    /// conversation; this is the largest single write the app makes, and the
    /// app's own button refuses without one, so this refuses too. It is
    /// `.assistant`'s — the file-name form is unchanged.
    private func prepareForStartOfYear(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let source: String = startOfYearSource
        let found: (located: Located, plan: StartOfYearPlan)
        switch startOfYearPlan(arguments) {
        case .failure(let problem):
            if problem.reason == "noFirstClass", case .success(let located) = locate(arguments) {
                ActivityTrail.note(
                    .startOfTheYearNotDone,
                    ActivityTrail.startOfYearNotDoneLine(source: source, reason: problem.reason),
                    course: located.course.code, section: located.sectionNumber
                )
            }
            return AssistToolOutcome.refused(problem.message)
        case .success(let planned):
            found = planned
        }
        let course: Course = found.located.course
        let sectionNumber: Int = found.located.sectionNumber
        let plan: StartOfYearPlan = found.plan
        let code: String = text("planCode", in: arguments).trimmingCharacters(in: .whitespacesAndNewlines)

        if code.isEmpty || code.lowercased() != plan.fingerprint {
            let reason: String = code.isEmpty ? "missingPlanCode" : "changedSinceShown"
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearNotDoneLine(source: source, reason: reason),
                course: course.code, section: sectionNumber
            )
            let said: String = code.isEmpty
                ? AssistWording.startOfYearNeedsItsPlan(course: course.code, section: String(sectionNumber))
                : AssistWording.startOfYearPlanHasChanged(course: course.code, section: String(sectionNumber))
            return AssistToolOutcome(
                summary: said, detail: said + "\n\n" + plan.describe(), shouldContinue: false
            )
        }

        if plan.changesNothing {
            let nothing: String = StartOfYearWording.nothingToDo(
                first: plan.firstClass.displayTitle, nouns: plan.noun.plural
            )
            let writesBefore: Int = writesWithNoNewUndoEntry
            let answer: AssistToolOutcome = await everythingIsAsAsked(
                nothing, change: .madeReady(course: course.displayCode), forSection: sectionNumber, in: course
            )
            // Not when a front page left behind has just been changed (#1175):
            // the line says that nothing was.
            if writesWithNoNewUndoEntry == writesBefore {
                ActivityTrail.note(
                    .startOfTheYearNotDone,
                    ActivityTrail.startOfYearNotDoneLine(source: source, reason: "nothingToDo"),
                    course: course.code, section: sectionNumber
                )
            }
            return answer
        }

        // The copy, the write and its trail line are the run a quit waits
        // for; the preview is brought up to date after it has ended, as Go
        // starts its preview without waiting (#912 eve-b review, M1).
        let carriedOut: (
            outcome: AssistToolOutcome, wasWritten: Bool, frontPage: FrontPageStillShows?
        ) = await carryingOutTheStartOfYear(
            plan, arguments: arguments, in: course, sectionNumber: sectionNumber, source: source
        )
        if !carriedOut.wasWritten {
            return carriedOut.outcome
        }
        let preview: String = await bringThePreviewUpToDate(for: course, sectionNumber: sectionNumber)
        return saying(carriedOut.frontPage, after: AssistToolOutcome.wrote(
            carriedOut.outcome.summary, detail: carriedOut.outcome.detail + "\n\n" + preview
        ))
    }

    /// Saves the copy, writes the start-of-year plan and puts it on the
    /// trail: the span a quit waits for, the copy included, as it waits for
    /// the sheet's Go (#912 eve-b; Russell, 2026-12-12, round 7 Q8). Its own
    /// `defer` ends the run on every way out, before the caller brings the
    /// preview up to date, so a quit never waits for a site build or for a
    /// window to open. `wasWritten` is false for a refusal, whose outcome is
    /// the whole answer. `frontPage` is the one that could not follow (#1175).
    private func carryingOutTheStartOfYear(
        _ plan: StartOfYearPlan, arguments: [String: Any], in course: Course,
        sectionNumber: Int, source: String
    ) async -> (outcome: AssistToolOutcome, wasWritten: Bool, frontPage: FrontPageStillShows?) {
        // From here a quit waits for this run to finish, its copy included,
        // exactly as it waits for the sheet's Go (#912 eve-b; round 7 Q8,
        // "Quit waits for the whole of Go, the copy included, asking
        // nothing"): this run does not go through
        // `StartOfYearPreparation.carryOut`, so it registers itself. Its copy
        // is not asked about (`CourseActivity.copiesAQuitAsksAbout`), and
        // killed part way the run would leave a half-written copy or pages
        // in draft. Ended on every way out.
        let run: CourseActivity.StartOfYearRunRecord = CourseActivity.beginStartOfYearRun(
            folderPath: course.workingFolderPath, courseCode: course.code
        )
        defer {
            CourseActivity.endStartOfYearRun(run)
        }

        // A copy of its OWN, always, through the assistant's one door
        // (`savingACopy`, #351): off the main actor, with the window's line
        // while it runs and "assistant backed up a course" on the trail.
        var savedCopy: URL? = nil
        if let coursesDirectoryURL = workspace.coursesDirectoryURL {
            savedCopy = try? await savingACopy(
                of: course, forSection: sectionNumber, coursesDirectoryURL: coursesDirectoryURL
            )
        }
        guard let backupURL = savedCopy else {
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearNotDoneLine(source: source, reason: "backupFailed"),
                course: course.code, section: sectionNumber
            )
            return (AssistToolOutcome.refused(AssistWording.startOfYearNeedsABackup(course: course.code)), false, nil)
        }
        // The conversation's way back, if it had none yet: the Restore banner
        // offers the copy from before this conversation changed anything.
        rememberConversationBackup(backupURL, forCourse: course.code)
        await whenTheStartOfYearCopyIsSaved()

        // The copy can take a minute, and the teacher can edit in Obsidian
        // meanwhile: held again to the plan the call was given (the rule in
        // documentation/10 → "The gap between a plan and its write").
        // A re-plan that FAILS refuses too (#351's second review, SF2): a
        // first class renamed or deleted during the copy is noFirstClass,
        // and the plan from before the copy must not be carried out.
        let replanned: Result<(located: Located, plan: StartOfYearPlan), StartOfYearRefusal> = startOfYearPlan(arguments)
        if case .failure(let problem) = replanned {
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearNotDoneLine(source: source, reason: problem.reason),
                course: course.code, section: sectionNumber
            )
            return (AssistToolOutcome.refused(problem.message), false, nil)
        }
        if case .success(let afterTheBackup) = replanned,
           afterTheBackup.plan.fingerprint != plan.fingerprint {
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearNotDoneLine(source: source, reason: "changedSinceShown"),
                course: course.code, section: sectionNumber
            )
            let said: String = AssistWording.startOfYearPlanHasChanged(course: course.code, section: String(sectionNumber))
            let refusal: AssistToolOutcome = AssistToolOutcome(
                summary: said, detail: said + "\n\n" + afterTheBackup.plan.describe(), shouldContinue: false
            )
            return (refusal, false, nil)
        }

        let previewCanBeRebuilt: Bool = whatBlocksABuild(of: course) == nil
        let previewWasStopped: Bool = await stopThePreviewBeforeWriting(for: course, sectionNumber: sectionNumber)

        let change: AssistChange
        var leftAlone: [String] = []
        let frontPage: SectionIndexPointer.Following
        do {
            let applied: (
                change: AssistChange, leftAlone: [String], frontPage: SectionIndexPointer.Following
            ) = try await StartOfYearPlanner.apply(
                plan, in: course, by: undoMaker("getReadyForTheStartOfTheYear")
            )
            change = applied.change
            leftAlone = applied.leftAlone
            frontPage = applied.frontPage
        } catch {
            let asked: SaveThatStopped.Change = .madeReady(course: course.displayCode, section: sectionNumber)
            if var left = ChangeLeftPartWay.from(error, change: asked, course: course, section: sectionNumber) {
                left.previewWasStopped = previewWasStopped
                ActivityTrail.note(
                    .startOfTheYearNotDone, ActivityTrail.startOfYearStoppedPartWayLine(
                        source: source, backupFileName: backupURL.lastPathComponent
                    ),
                    course: course.code, section: sectionNumber
                )
                _ = saidOnTheBannerFromTheAssistant(left)
                return (AssistToolOutcome.refused(left.asSentences), false, nil)
            }
            if ChangeLeftPartWay.isSomeOfItMade(error) {
                ActivityTrail.note(
                    .startOfTheYearNotDone, ActivityTrail.startOfYearStoppedPartWayLine(
                        source: source, backupFileName: backupURL.lastPathComponent
                    ),
                    course: course.code, section: sectionNumber
                )
                return (AssistToolOutcome.refused(ChangeLeftPartWay.Wording.onlyPartlyReady(
                    course: course.displayCode, section: String(sectionNumber)
                )), false, nil)
            }
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearNotDoneLine(source: source, reason: "writeFailed"),
                course: course.code, section: sectionNumber
            )
            if let stopped = SaveThatStopped.from(
                error, change: .madeReady(course: course.displayCode, section: sectionNumber),
                course: course.displayCode, workingFolder: course.workingFolderURL
            ) {
                return (AssistToolOutcome.refused(stopped.asSentences), false, nil)
            }
            // Stopped before the step: the title and that nothing was changed.
            let stopped: SaveThatStopped = SaveThatStopped(title: asked.title(noun: .class), row: nil)
            return (AssistToolOutcome.refused(stopped.asSentences), false, nil)
        }
        rememberHowTheFrontPageFollowed(frontPage, forSection: sectionNumber, in: course)
        history.record(change)

        let written: Int = max(0, plan.changeCount - leftAlone.count)
        ActivityTrail.note(
            .sectionMadeReadyForTheStartOfTheYear,
            ActivityTrail.sectionMadeReadyLine(
                source: source,
                classes: plan.classChangeCount,
                otherPagesByReason: plan.otherChangesByReason,
                leftAsTheyWere: plan.publishPlan.noRoomForAKey.count + leftAlone.count,
                backupFileName: backupURL.lastPathComponent,
                previewRebuilt: previewCanBeRebuilt,
                noun: course.configuration.classNoun
            ),
            course: course.code, section: sectionNumber
        )

        var said: String = StartOfYearWording.done(pages: StartOfYearWording.pages(written))
        if !leftAlone.isEmpty {
            said += " " + AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: leftAlone)
        }
        var detail: String = said
        detail += "\n\n" + StartOfYearWording.publishingFromNowOn(noun: plan.noun.singular)
        detail += "\n\nundo_last_change takes this back while this session lasts. "
                + AssistWording.backedUpFirstThenTheWayBack(backupURL.lastPathComponent)
        let behind: FrontPageStillShows? = FrontPageStillShows.from(
            frontPage, change: .madeReady(course: course.displayCode), course: course, sectionNumber: sectionNumber
        )
        return (AssistToolOutcome.wrote(said, detail: detail), true, behind)
    }

    /// What to call the pages a class-page add created, for the sentence an
    /// undo reads back later.
    private static func namingClassesCreated(_ urls: [URL], noun: ClassNoun) -> String {
        var names: [String] = []
        for url in urls {
            names.append(url.deletingPathExtension().lastPathComponent)
        }
        return AssistWording.undoneAddedClassPages(names, noun: noun)
    }

    /// The files an undo left alone, as a list a teacher can go and look at.
    private func listing(_ urls: [URL]) -> String {
        var lines: [String] = []
        var listed: Int = 0
        for url in urls {
            if listed == AssistToolRunner.mostListed {
                lines.append(AssistWording.andSoManyMore(urls.count - listed))
                break
            }
            lines.append("  " + AssistSectionGraph.relativePath(
                of: url, workspaceURL: workspace.workspaceURL
            ))
            listed += 1
        }
        return lines.joined(separator: "\n")
    }

    /// The page word of this course when it names its pages with ONE number
    /// ("Week" in a club, #267), and nil for every other course — what the
    /// card matcher needs to read "make room for a meeting at Week 5" as this
    /// course's page and nothing else (`AssistCardCommand.matching`). Read
    /// at the moment of asking, like everything else here.
    func numberedPageWord(forCourse code: String) -> String? {
        guard let course = course(withCode: code) else {
            return nil
        }
        let naming: ClassPageNaming = course.configuration.classPageNaming
        if naming.isNumbered {
            return naming.word
        }
        return nil
    }

    /// What settler S3 needs to judge a model's add_next_class (#440): how
    /// this course names its pages, what it calls one, and the page a plain
    /// "add the next class" would make — read-only, through the same planner
    /// the tool calls.
    ///
    /// nil when the course cannot be found, or when the plain plan cannot be
    /// made at all — no remembered class dates is the one that matters. S3
    /// then falls through and the call runs, so the runner asks for the dates
    /// exactly as it always has (ruling 7 of the #440 plan review): a sentence
    /// about units is no reason to skip the question the teacher needs first.
    func nextClassReading(forCourse code: String, section number: Int) -> AssistNextClassReading? {
        guard let course = course(withCode: code) else {
            return nil
        }
        let naming: ClassPageNaming = course.configuration.classPageNaming
        do {
            _ = try NextClassPlanner.plan(forSection: number, in: course)
        } catch {
            return nil
        }
        let next: UnitDay = NextClassPlanner.nextUnitAndDay(
            after: ClassPages.list(forSection: number, in: course), naming: naming
        )
        return AssistNextClassReading(
            unitWord: naming.word,
            isNumbered: naming.isNumbered,
            noun: course.configuration.classNoun,
            plainNextUnit: next.unit,
            plainNextDay: next.day
        )
    }

    /// What the course with this code calls its class pages, for a trail
    /// line from a menu that names the Classes menu by the title the course's
    /// menu bar gives it (Meetings in a club, #990); Classes' noun when the
    /// folder has no such course.
    func classNoun(ofCourse code: String) -> ClassNoun {
        return course(withCode: code)?.configuration.classNoun ?? .class
    }

    /// The course with this code, or nil when the working folder no longer has
    /// one — a course renamed or archived mid-conversation.
    private func course(withCode code: String) -> Course? {
        for candidate in coursesAsSavedNow where candidate.code.lowercased() == code.lowercased() {
            return candidate
        }
        return nil
    }

    /// Deploy the section — by doing exactly what the teacher would do with
    /// the two buttons in the section's window: Stop Preview, then Deploy.
    ///
    /// **Why the buttons rather than the toolchain directly.** The old version
    /// ran `deploy.sh` in a `ScriptRunner` the assistant made for itself, which
    /// nothing on screen was watching. Two things went wrong with that, and
    /// they compounded into "I pressed Deploy and nothing happened":
    ///
    /// * **Nothing showed.** No console, no progress header, no live-site link
    ///   at the end — a deploy is minutes long, and every visible sign of it
    ///   belongs to the section window. The teacher had a spinner in the chat
    ///   and a section window sitting there saying "No Preview Running".
    /// * **The preview blocked it.** A running preview is exactly when a
    ///   teacher asks for this, and it made the deploy REFUSE — with
    ///   `busyDescription`'s menu fragment, "Available once preview completed",
    ///   which reads like nothing at all. The window's own Deploy button is
    ///   greyed out then, so what a teacher does is press Stop Preview first.
    ///   The assistant now does the same thing, in the same order.
    ///
    /// Stopping is AWAITED before the deploy starts, for the reason it is
    /// awaited before a write: stop mode finds a section's processes by
    /// working directory, so a stop still finishing when the build begins
    /// kills the build.
    ///
    /// **With no window open, the LOCAL assistant opens one.** `openMainWindow`
    /// is present only on that path (never MCP, never a scheduled deploy —
    /// see its own doc comment); `revealSectionOnScreen` puts the section on
    /// screen exactly as if the teacher had clicked it in the sidebar, and
    /// this proceeds through the button's own path from there. Only when
    /// that genuinely cannot happen — MCP, a scheduled deploy, or the local
    /// assistant failing to get a window on screen in time — does `siteWork`
    /// run the launcher itself, silently: the path Claude Code and a 6:30
    /// a.m. alarm take.
    private func deploySection(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.refused(refusal(from: found).message)
        }

        // BEFORE the preview is stopped, deliberately. A refusal placed any
        // later kills a preview the teacher was reading, for nothing.
        if located.course.isKeptForReference {
            return AssistToolOutcome.refused(
                AssistWording.deployRefusedForAReferenceCourse(course: located.course.displayCode)
            )
        }

        // Another program building or previewing the course (#156) — asked
        // here for the same reason, before anything is stopped. The window's
        // Deploy and the headless deploy each check again after taking their
        // own lease; this look only spares the preview.
        //
        // An outside assistant asks only about BUILDING (#433, Russell
        // 2026-10-03): a preview the teacher is reading does not hold its
        // deploy back. The deploy ends that section's preview the way the
        // window's own Deploy does, and the answer says so.
        var asker: WorkLeaseFiles.Asker = .aBuild
        var aPreviewWasOpenElsewhere: Bool = false
        if surface == .mcp {
            asker = .anOutsideDeploy
            if case .previewServed = outsideChangeMeets(located.course, section: located.sectionNumber) {
                aPreviewWasOpenElsewhere = true
            }
        }
        if let holding = whatBlocksABuild(of: located.course, asker: asker, section: located.sectionNumber) {
            WorkLeaseRegistry.noteDeclined(
                act: WorkLeaseRegistry.assistantsAct("deploy"), courseCode: located.course.code,
                sectionNumber: located.sectionNumber, holding: holding
            )
            return AssistToolOutcome.refused(builtElsewhereSentence(for: located.course))
        }

        // The section's website address, or the last name (#1019): asked
        // first, in the section's window.
        var answersGiven: AnswersAtDeploy = AnswersAtDeploy.nothingAsked
        switch await askForTheWebsiteAddress(located) {
        case .goAhead(let answers):
            answersGiven = answers
        case .cancelled:
            return AssistToolOutcome.refused(AssistWording.deployWasCancelled)
        case .cannotAsk:
            return AssistToolOutcome.refused(AssistWording.deployWaitsForAnOpenQuestion(
                course: located.course.code, section: String(located.sectionNumber)
            ))
        }

        // Classes dated after the next class (#475) — asked, or held back
        // for, BEFORE the preview is stopped, so a Cancel or a refusal leaves
        // the teacher's preview exactly as it was.
        if let heldBack = await classesDatedLaterHoldTheDeploy(located) {
            return heldBack
        }

        _ = await stopThePreviewBeforeWriting(
            for: located.course, sectionNumber: located.sectionNumber
        )

        // The local assistant can put the section on screen itself, so a
        // deploy it starts looks exactly like one the button started —
        // console, progress header and live-site link included, not a
        // spinner in the chat beside a window saying nothing is running.
        if sectionWindow(for: located.course, sectionNumber: located.sectionNumber) == nil {
            _ = await revealSectionOnScreen(course: located.course, sectionNumber: located.sectionNumber)
        }

        let result: AssistSiteWorkResult
        // Who the deploy's step is made by (#1071 D3a): this conversation's
        // assistant; an outside assistant's deploy appends nothing.
        let deployMaker: UndoStepMaker = undoMaker(UndoDeployOffer.deployActionKey)
        if let window = sectionWindow(for: located.course, sectionNumber: located.sectionNumber) {
            result = await window.deploy(deployMaker, answersGiven)
        } else {
            result = await siteWork.deploy(
                course: located.course, sectionNumber: located.sectionNumber, maker: deployMaker
            )
        }

        if !result.succeeded {
            if result.wasBuiltElsewhere {
                return AssistToolOutcome.refused(builtElsewhereSentence(for: located.course))
            }
            return AssistToolOutcome.refused(result.message)
        }
        // The stopped preview is NOT mentioned, and that was a decision.
        //
        // A sentence explaining it was written first, on the theory that a
        // preview window going blank unasked is its own small alarm. Read in
        // place it was three lines of machinery after the one line that
        // mattered — "CIA4U Section 1 is deployed. Students can reach it now."
        // is the whole answer to what was asked, and the teacher can see the
        // window it happened in. Anything that explains what the assistant had
        // to do to obey is talking about itself.
        //
        // An outside assistant is the exception (#433): the teacher may not
        // be looking at Plantoir at all, and Claude, Codex or GitHub Copilot has no window to
        // see, so a preview its deploy closed is said in the same success
        // sentence, plainly. "If" because a lease that names no section holds
        // the whole course: the open preview may be of another section, which
        // the deploy leaves alone (#835 asks about this section only).
        if aPreviewWasOpenElsewhere {
            ActivityTrail.note(
                .outsideChangeLeftThePreviewAlone,
                "an outside assistant deployed while a preview of the course was open in Plantoir",
                course: located.course.code, section: located.sectionNumber
            )
            let said: String = result.message + " " + AssistWording.deployClosedAnOpenPreview(
                course: located.course.code, section: String(located.sectionNumber)
            )
            return AssistToolOutcome.wrote(said, detail: said)
        }
        return AssistToolOutcome.wrote(result.message, detail: result.message)
    }

    /// The in-app assistant's deploy asks for the website address in the
    /// section's window, which is put on screen first when it is not there
    /// (#1019). A deploy with no window asks nothing, and the launcher refuses
    /// it (`deployNeedsAnAnswer`).
    private func askForTheWebsiteAddress(_ located: Located) async -> WebsiteAddressAnswer {
        if surface != .local {
            return .goAhead(AnswersAtDeploy.nothingAsked)
        }
        if sectionWindow(for: located.course, sectionNumber: located.sectionNumber) == nil,
           let workingFolder = workspace.workspaceURL, let saved = try? located.course.asSavedNow(),
           WebsiteAddressAtDeploy.sheet(
               for: saved, section: located.sectionNumber, workingFolder: workingFolder
           ) != nil {
            _ = await revealSectionOnScreen(course: located.course, sectionNumber: located.sectionNumber)
        }
        guard let window = sectionWindow(for: located.course, sectionNumber: located.sectionNumber) else {
            return .goAhead(AnswersAtDeploy.nothingAsked)
        }
        return await window.askForTheWebsiteAddress()
    }

    /// #475 at the assistants' deploy (`shared-rules.json` →
    /// `classesDatedLater`). Nil — go ahead — when nothing is flagged.
    ///
    /// * **In the app**, with the section's window open: the window asks,
    ///   exactly as its Deploy button does, and Cancel is `deployWasCancelled`.
    ///   A window that already has a question or a sheet up is not waited on:
    ///   `deployWaitsForAnOpenQuestion` (the director's ruling).
    /// * **In the app, with no window showing the section**, and **from
    ///   another app**: nobody can be asked here, so the deploy is refused
    ///   with the classes named, before anything is stopped — the outside
    ///   assistant's sentence is shaped like `deployNeedsAnAnswer`: deploy it
    ///   once from the window, and the answer is remembered
    ///   (`laterClassesKept`), after which it can be deployed from there.
    private func classesDatedLaterHoldTheDeploy(_ located: Located) async -> AssistToolOutcome? {
        let course: Course = located.course
        let section: Int = located.sectionNumber
        if surface == .local, let window = sectionWindow(for: course, sectionNumber: section) {
            switch await window.askAboutClassesDatedLater() {
            case .nothingToAsk, .goAhead:
                return nil
            case .cancelled:
                return AssistToolOutcome.refused(AssistWording.deployWasCancelled)
            case .cannotAsk:
                return AssistToolOutcome.refused(AssistWording.deployWaitsForAnOpenQuestion(
                    course: course.code, section: String(section)
                ))
            }
        }
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(forSection: section, in: course, today: today)
        if flagged.isEmpty {
            return nil
        }
        var titles: [String] = []
        for page in flagged {
            titles.append(page.title)
        }
        let pages: String = AssistPublishPlan.listingAFew(titles)
        ActivityTrail.note(
            .laterClassesHeldADeployBack,
            ClassesDatedLater.heldBackLine(count: flagged.count, noun: course.configuration.classNoun),
            course: course.code, section: section
        )
        let noun: ClassNoun = course.configuration.classNoun
        if surface == .mcp {
            return AssistToolOutcome.refused(
                AssistWording.deployHasClassesDatedLater(
                    course: course.code, section: String(section), pages: pages, count: flagged.count
                ),
                showingTheTeacher: AssistWording.deployHasClassesDatedLater(
                    course: course.code, section: String(section), pages: pages, count: flagged.count, noun: noun
                )
            )
        }
        return AssistToolOutcome.refused(
            AssistWording.deployHasClassesDatedLaterAndNoWindow(
                course: course.code, section: String(section), pages: pages, count: flagged.count
            ),
            showingTheTeacher: AssistWording.deployHasClassesDatedLaterAndNoWindow(
                course: course.code, section: String(section), pages: pages, count: flagged.count, noun: noun
            )
        )
    }

    // MARK: - Deploying later

    /// A moment and a section, both read.
    private struct ScheduleRequest {
        let located: Located
        let when: Date
        let plan: ScheduledDeployPlan
    }

    /// The token store's own answer, just before the one rule is asked
    /// (#1129): an outside assistant's server has no window that read it.
    private func readTheTokenStore() async {
        if let folder = workspace.workspaceURL {
            await DeployTokenStates.shared.read(in: folder)
        }
    }

    private func scheduleRequest(_ arguments: [String: Any]) -> Result<ScheduleRequest, AssistToolRefusal> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }
        // Here rather than only in `scheduleDeploy`, so `plan_scheduled_deploy`
        // refuses too: a plan that DESCRIBES a deploy which cannot happen
        // teaches a session to go and try it.
        if located.course.isKeptForReference {
            return .failure(
                .notInThisBuild(
                    AssistWording.deployRefusedForAReferenceCourse(
                        course: located.course.displayCode
                    )
                )
            )
        }
        let raw: String = text("when", in: arguments)
        guard let when = AssistToolRunner.moment(named: raw) else {
            return .failure(.unreadableTime(raw))
        }
        let plan: ScheduledDeployPlan = ScheduledDeploy.plan(
            course: located.course,
            sectionNumber: located.sectionNumber,
            when: when,
            now: Date(),
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens,
            inWorkingFolder: workspace.workspaceURL ?? located.course.directoryURL
        )
        return .success(ScheduleRequest(located: located, when: when, plan: plan))
    }

    private func planScheduledDeploy(_ arguments: [String: Any]) -> AssistToolOutcome {
        let request: Result<ScheduleRequest, AssistToolRefusal> = scheduleRequest(arguments)
        guard case .success(let asked) = request else {
            if case .failure(let refusal) = request {
                return AssistToolOutcome.couldNotRead(refusal.message)
            }
            return AssistToolOutcome.couldNotRead(AssistToolRefusal.noWorkingFolder.message)
        }

        // `ScheduledDeployPlan` already says where the deploy goes and what
        // has to be true of the Mac. Since #396 it no longer lists the
        // section's unpublished classes — later classes are unpublished on
        // purpose all year, so that list fired on every schedule (Russell:
        // "completely unnecessary"). The classes the CALLER names are still
        // checked here, and are the only class check left: a deploy that runs
        // perfectly and ships a site without tomorrow's class is the failure
        // worth catching while somebody is awake.
        var lines: [String] = [asked.plan.description]
        let noun: ClassNoun = asked.located.course.configuration.classNoun
        var teachersLines: [String] = [asked.plan.forTheTeacher]
        let classes: [String] = names("classes", in: arguments)
        if !classes.isEmpty {
            let graph: AssistSectionGraph = AssistSectionGraph.read(
                forSection: asked.located.sectionNumber, in: asked.located.course,
                workspaceURL: workspace.workspaceURL
            )
            var named: [String] = []
            for title in classes {
                guard let page = graph.page(titled: title) else {
                    named.append("  \(title) — no page in this section is called that.")
                    continue
                }
                named.append("  \(page.displayTitle) — "
                             + (page.isVisibleToStudents
                                ? "published, so the deploy would carry it."
                                : AssistWording.hiddenSoTheDeployShipsWithoutIt))
            }
            lines.append("")
            lines.append(AssistWording.theClassesThisDeployCarries())
            lines.append(contentsOf: named)
            teachersLines.append("")
            teachersLines.append(AssistWording.theClassesThisDeployCarries(noun: noun))
            teachersLines.append(contentsOf: named)
        }
        return AssistToolOutcome.planned(
            asked.plan.isSchedulable
                ? AssistWording.workedOutSchedulingADeploy
                : "That deploy cannot be scheduled.",
            plan: lines.joined(separator: "\n"),
            card: teachersLines.joined(separator: "\n")
        )
    }

    private func scheduleDeploy(_ arguments: [String: Any]) -> AssistToolOutcome {
        let request: Result<ScheduleRequest, AssistToolRefusal> = scheduleRequest(arguments)
        guard case .success(let asked) = request else {
            if case .failure(let refusal) = request {
                return AssistToolOutcome.refused(refusal.message)
            }
            return AssistToolOutcome.refused(AssistToolRefusal.noWorkingFolder.message)
        }
        guard let workspaceURL = workspace.workspaceURL else {
            return AssistToolOutcome.refused(AssistToolRefusal.noWorkingFolder.message)
        }

        // Everything the plan refuses is something that would ASK A QUESTION
        // at the scheduled moment, with nobody there to answer it.
        if let problem = asked.plan.problem {
            ScheduledDeploy.noteRefusedBeforeAnythingWasWritten(plan: asked.plan, course: asked.located.course)
            return AssistToolOutcome.refused("\(AssistWording.nothingWasScheduled) \(problem)")
        }

        // What this is about to replace, read BEFORE it goes (issue #195).
        // An outside assistant over MCP sees no card, so the result is the
        // only place it — and through it the teacher — learns that a deploy
        // already set is gone. The same named sentence the card uses.
        let replacing: Date? = ScheduledDeploy.momentBeingReplaced(
            courseCode: asked.located.course.code,
            sectionNumber: asked.located.sectionNumber,
            by: asked.when,
            inWorkingFolder: workspaceURL
        )

        if let problem = ScheduledDeploy.scheduleDeploy(
            course: asked.located.course,
            sectionNumber: asked.located.sectionNumber,
            when: asked.when,
            workspaceURL: workspaceURL,
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            maker: undoMaker(ScheduledDeploy.setActionKey),
            runner: launchControl
        ) {
            return AssistToolOutcome.refused("\(AssistWording.nothingWasScheduled) \(problem)")
        }

        // Ask whether Plantoir may tell the teacher how it went (#212), the
        // first time — but only from Plantoir's own assistant. An outside
        // assistant over MCP runs this same binary with no window: the
        // question would appear with nothing on screen to say why, so that
        // teacher is not asked, and not told (a known limit, docs 07).
        if surface != .mcp {
            let courseCode: String = asked.located.course.code
            let section: Int = asked.located.sectionNumber
            Task {
                await ScheduledPublishNotice.askPermissionIfNotAskedYet(course: courseCode, section: section)
            }
        }

        let moment: String = ScheduledDeploy.dayAndTimeText(asked.when)
        var summary: String = AssistWording.scheduledADeploy(
            "\(asked.located.course.code) Section \(asked.located.sectionNumber)",
            to: asked.plan.destinationsText, at: moment
        )
        if let replacing {
            summary += " " + AssistWording.scheduleReplaces(
                moment: ScheduledDeploy.dayAndTimeText(replacing)
            )
        }
        return AssistToolOutcome.wrote(
            summary,
            detail: summary + "\n\n" + AssistWording.scheduledDeployNeedsTheComputerAwake()
        )
    }

    private func cancelScheduledDeploy(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.refused(refusal(from: found).message)
        }

        let pending: Date? = ScheduledDeploy.nextRun(
            courseCode: located.course.code,
            sectionNumber: located.sectionNumber,
            inWorkingFolder: workspace.workspaceURL ?? located.course.directoryURL
        )
        if pending == nil {
            // Safe to call when nothing is scheduled — and it still tidies
            // away an agent left behind by a Mac that was off, which is why
            // this goes ahead rather than returning here.
            //
            // Gated on the agent belonging to THIS working folder since
            // 2026-09-20. `nextRun` is scoped now, so it answers nil both for
            // "nothing is scheduled here" and for "the one agent this code
            // and section have belongs to another working folder" — and the
            // tidy-up below would have deleted somebody else's live deploy
            // on the strength of that nil.
            let ours: [ScheduledDeploy.Agent] = ScheduledDeployCleanup.agentsOwnedBy(
                courseCode: located.course.code,
                sectionNumber: located.sectionNumber,
                inWorkingFolder: workspace.workspaceURL ?? located.course.directoryURL
            )
            if !ours.isEmpty {
                ScheduledDeploy.cancelScheduledDeploy(
                    courseCode: located.course.code,
                    sectionNumber: located.sectionNumber,
                    inWorkingFolder: workspace.workspaceURL ?? located.course.directoryURL,
                    runner: launchControl
                )
            }
            let place: String = "\(located.course.code) Section \(located.sectionNumber)"
            return AssistToolOutcome.wrote(
                AssistWording.noDeployScheduled(place),
                detail: AssistWording.noDeployScheduledSoNothingToCallOff(place)
            )
        }

        if let problem = ScheduledDeploy.cancelScheduledDeploy(
            courseCode: located.course.code,
            sectionNumber: located.sectionNumber,
            inWorkingFolder: workspace.workspaceURL ?? located.course.directoryURL,
            maker: undoMaker(ScheduledDeploy.cancelActionKey),
            runner: launchControl
        ) {
            return AssistToolOutcome.refused("\(AssistWording.thatCouldNotBeCancelled) \(problem)")
        }
        let message: String = AssistWording.cancelledTheScheduledDeploy(
            "\(located.course.code) Section \(located.sectionNumber)"
        )
        return AssistToolOutcome.wrote(message, detail: message)
    }

    // MARK: - When this class meets

    /// What is remembered about when a section meets, read back with WHERE IT
    /// CAME FROM — so a teacher can recognise a stale answer and say so.
    private func readRememberedTimetable(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }
        let where_: String = "\(located.course.code) Section \(located.sectionNumber)"

        // "I have a revised list of class dates" — the teacher volunteered, so
        // the sheet opens on the spot. Asking "may I ask you for your dates?"
        // in reply to somebody offering them is the kind of politeness that
        // reads as not listening.
        if text("revise", in: arguments).lowercased() == "yes" {
            SectionSchedulePrompt.shared.ask(
                courseCode: located.course.code,
                sectionNumber: located.sectionNumber,
                workingFolder: workspace.workspaceURL ?? located.course.directoryURL,
                because: AssistWording.datesToReplace(
                    for: where_, noun: located.course.configuration.classNoun
                )
            )
            let opening: String = "Here you are — the dates for \(where_) are open for editing. "
                                + "What you save replaces what was there."
            return AssistToolOutcome(summary: opening, detail: opening, shouldContinue: false)
        }

        let remembered: SectionTimetable?
        do {
            remembered = try SectionTimetableStore.read(
                forSection: located.sectionNumber, in: located.course
            )
        } catch {
            return AssistToolOutcome.couldNotRead(error.localizedDescription)
        }

        guard let remembered else {
            askForTheTimetable(courseCode: located.course.code, sectionNumber: located.sectionNumber)
            let asking: String = AssistWording.doNotKnowWhenItMeets(where_) + " "
                               + AssistWording.mayIAskForYourDates
            // The teacher's copy in the course's own noun (#267); the model's
            // as it always was.
            let askingTheTeacher: String = AssistWording.doNotKnowWhenItMeets(where_) + " "
                + AssistWording.mayIAskForYourDates(for: located.course.configuration.classNoun)
            return AssistToolOutcome(summary: askingTheTeacher, detail: asking, shouldContinue: false)
        }

        // "All of them" is asked for by a fixed phrasing the window offers
        // after the short answer — the model is never told this key exists, so
        // the tool's schema is unchanged and its routing is untouched.
        let wantsEveryDate: Bool = text("scope", in: arguments).lowercased() == "all"

        if wantsEveryDate {
            var every: [String] = [AssistWording.everyDateOnFile(where_)]
            for date in remembered.dates {
                every.append("• \(date.weekdayName), \(date.text)")
            }
            let all: String = every.joined(separator: "\n")
            return AssistToolOutcome(
                summary: all,
                detail: all,
                shouldContinue: false
            )
        }

        // Written twice (#267): `lines` for the model, which reads "class"
        // whatever the course says, and `teacherLines` in the course's own
        // noun for the teacher, who reads the summary.
        let noun: ClassNoun = located.course.configuration.classNoun
        var lines: [String] = []
        var teacherLines: [String] = []

        // What the dates are actually FOR: map existing class pages by date or schedule index.
        let existing: [ClassPageSummary] = ClassPages.list(
            forSection: located.sectionNumber, in: located.course
        )
        var classByDate: [String: String] = [:]
        for page in existing {
            if let date = page.date {
                classByDate[date.text] = page.title
            }
        }

        // Determine upcoming classes (up to 3) relative to today.
        var upcomingDates: [CalendarDay] = []
        if today < remembered.firstDate {
            for (idx, date) in remembered.dates.enumerated() {
                if idx < 3 {
                    upcomingDates.append(date)
                }
            }
            let first: CalendarDay = remembered.firstDate
            lines.append(AssistWording.theSemesterBegins(
                on: "\(first.weekdayName), \(first.text)", showing: upcomingDates.count
            ))
            teacherLines.append(AssistWording.theSemesterBegins(
                on: "\(first.weekdayName), \(first.text)", showing: upcomingDates.count, noun: noun
            ))
        } else {
            for date in remembered.dates {
                if date >= today && upcomingDates.count < 3 {
                    upcomingDates.append(date)
                }
            }
            if upcomingDates.isEmpty {
                let last: String = "\(remembered.lastDate.weekdayName), \(remembered.lastDate.text)"
                lines.append(AssistWording.allScheduledDatesHaveConcluded(
                    count: remembered.dates.count, for: where_, last: last
                ))
                teacherLines.append(AssistWording.allScheduledDatesHaveConcluded(
                    count: remembered.dates.count, for: where_, last: last, noun: noun
                ))
            } else {
                lines.append(AssistWording.yourNextUpcoming(count: upcomingDates.count, for: where_))
                teacherLines.append(AssistWording.yourNextUpcoming(
                    count: upcomingDates.count, for: where_, noun: noun
                ))
            }
        }

        for date in upcomingDates {
            var classTitle: String = ""
            if let title = classByDate[date.text] {
                classTitle = title
            } else if let idx = remembered.dates.firstIndex(of: date), idx < existing.count {
                classTitle = existing[idx].title
            } else {
                classTitle = AssistWording.aDateWithNoPageYet
            }
            lines.append("• \(date.weekdayName), \(date.text) — \(classTitle)")
            teacherLines.append("• \(date.weekdayName), \(date.text) — \(classTitle)")
        }

        lines.append("")
        teacherLines.append("")
        let spare: Int = remembered.spareDates(after: existing.count)
        lines.append(AssistWording.pagesAcrossTheDates(
            for: where_, pages: existing.count, dates: remembered.dates.count, spare: spare
        ))
        teacherLines.append(AssistWording.pagesAcrossTheDates(
            for: where_, pages: existing.count, dates: remembered.dates.count, spare: spare, noun: noun
        ))
        if spare == 0 {
            lines.append(AssistWording.everyDateIsSpokenFor())
            teacherLines.append(AssistWording.everyDateIsSpokenFor(noun: noun))
        } else {
            let next: CalendarDay = remembered.dates[existing.count]
            let when: String = "\(next.text) (\(next.weekdayName))"
            lines.append(AssistWording.theNextWouldFallOn(when))
            teacherLines.append(AssistWording.theNextWouldFallOn(when, noun: noun))
        }

        var origin: String = AssistWording.classDatesCameFrom(remembered.source)
        if let when = remembered.recorded {
            origin += " Recorded \(when.text)."
        }
        lines.append("")
        lines.append(origin)
        teacherLines.append("")
        teacherLines.append(origin)

        if remembered.dates.count > upcomingDates.count {
            let rest: Int = remembered.dates.count - upcomingDates.count
            let more: String = AssistWording.thereAreMoreDates(rest)
            lines.append("")
            lines.append(more)
            teacherLines.append("")
            teacherLines.append(more)
        }

        let fullAnswer: String = lines.joined(separator: "\n")
        return AssistToolOutcome(
            summary: teacherLines.joined(separator: "\n"),
            detail: fullAnswer,
            shouldContinue: false
        )
    }

    /// A timetable refusal as the teacher reads it, in the course's noun
    /// (#1027); the model is given `localizedDescription`, the class form.
    private func timetableRefusalForTheTeacher(_ problem: Error, _ arguments: [String: Any]) -> String {
        return refusalForTheTeacher(problem, course: text("course", in: arguments))
    }

    /// Any planner's refusal as the teacher reads it, in the course's noun
    /// (#1027 round 4); the model is given `localizedDescription`, the class
    /// form, as it is given every detail (#267).
    private func refusalForTheTeacher(_ problem: Error, course code: String) -> String {
        guard let refusal = problem as? SaidInACoursesNoun else {
            return problem.localizedDescription
        }
        return refusal.sentence(noun: classNoun(ofCourse: code))
    }

    private struct PlannedTimetable {
        let located: Located
        let plan: RememberTimetablePlan
    }

    /// The shared reading of the arguments for both halves of remembering a
    /// timetable.
    ///
    /// The dates arrive ALREADY WORKED OUT, as `YYYY-MM-DD`. Nothing here reads
    /// a spreadsheet, a `.csv`, an `.ics` or a teacher's pasted paragraph, and
    /// the model is not asked to do it either — a date read loosely is a class
    /// scheduled on the wrong day.
    ///
    /// - Note: turning a Google Sheet link, a `.csv`, an `.ics` or pasted text
    ///   into `[CalendarDay]` belongs to `SectionScheduleSource`, and it plugs
    ///   in one step upstream of here rather than inside this tool: whatever
    ///   read the dates hands `SectionScheduleSource.Reading.datesText` on to
    ///   `planRememberTimetable`, exactly as this does. Reading a source can
    ///   need a question answered — "is 08/09/2026 the 8th of September or the
    ///   9th of August?" — and that is a question for the teacher, not
    ///   something to settle inside a tool call.
    private func timetablePlan(_ arguments: [String: Any]) -> Result<PlannedTimetable, Error> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }
        do {
            let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
                dates: days("dates", in: arguments),
                source: text("source", in: arguments),
                forSection: located.sectionNumber,
                in: located.course,
                today: today
            )
            return .success(PlannedTimetable(located: located, plan: plan))
        } catch {
            return .failure(error)
        }
    }

    private func planRememberTimetable(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch timetablePlan(arguments) {
        case .failure(let problem):
            return AssistToolOutcome.couldNotRead(
                problem.localizedDescription,
                showingTheTeacher: timetableRefusalForTheTeacher(problem, arguments)
            )
        case .success(let asked):
            let noun: ClassNoun = asked.located.course.configuration.classNoun
            return AssistToolOutcome.planned(
                asked.plan.changesNothing
                    ? "Those dates are already remembered."
                    : AssistWording.workedOutTheClassDates(noun: noun),
                plan: asked.plan.description,
                card: asked.plan.description(noun: noun)
            )
        }
    }

    private func rememberTimetable(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch timetablePlan(arguments) {
        case .failure(let problem):
            return AssistToolOutcome.refused(
                problem.localizedDescription,
                showingTheTeacher: timetableRefusalForTheTeacher(problem, arguments)
            )
        case .success(let asked):
            if asked.plan.changesNothing {
                return AssistToolOutcome.wrote(
                    "Those dates were already remembered.",
                    detail: asked.plan.description
                          + "\n\nNothing was changed, because nothing needed to be."
                )
            }

            // Replacing a year's dates is worth having a way back from, and
            // the copy is made once per conversation however many writes
            // follow it.
            let backedUp: Bool = await backUpOnceForThisConversation(
                asked.located.course, forSection: asked.located.sectionNumber
            )
            if !backedUp {
                return refusedWithoutABackup(asked.located.course, notDone: .noDatesChanged)
            }
            // Held again to the plan after the copy (#351's plan/write gap).
            guard case .success(let again) = timetablePlan(arguments),
                  again.plan.description == asked.plan.description else {
                return changedWhileSavingACopy(asked.located)
            }
            do {
                try SectionTimetableStore.applyRememberTimetable(asked.plan, by: undoMaker("rememberTimetable"))
            } catch let problem as SectionTimetableStore.Problem {
                // Said whole, with what to do (ruling 211.25A).
                return AssistToolOutcome.refused(
                    problem.sentence(noun: .class),
                    showingTheTeacher: problem.sentence(noun: asked.located.course.configuration.classNoun)
                )
            } catch {
                let dates: AssistWording.PartWayWhat = .theClassDates
                let said: String = saidWhenTheStepStopped(
                    error, nothing: "Nothing was remembered", what: dates.said(noun: .class),
                    sectionNumber: asked.located.sectionNumber
                )
                return AssistToolOutcome.refused(
                    said, showingTheTeacher: dates.inTheCoursesWords(said, noun: asked.located.course.configuration.classNoun)
                )
            }

            let place: String = "\(asked.plan.courseCode) Section \(asked.plan.sectionNumber)"
            let summary: String = AssistWording.rememberedTheClassDates(count: asked.plan.dates.count, place: place)
            let teachersSummary: String = AssistWording.rememberedTheClassDates(
                count: asked.plan.dates.count, place: place, noun: asked.located.course.configuration.classNoun
            )
            var detail: String = asked.plan.description + "\n\nDone: \(summary)"
            detail += "\n\nNo page was touched and no student saw anything. New class pages take their "
                    + "dates from these, so this is worth reading back if a date ever looks wrong."
            detail += "\n\n" + AssistToolRunner.backedUpNote
            return AssistToolOutcome.wrote(teachersSummary, detail: detail)
        }
    }

    // MARK: - The page for the next class

    private struct PlannedNextClass {
        let located: Located
        let plan: PlaceholderClassPlan
    }

    /// The shared reading of the arguments: which section, and what the next
    /// class page in it would be.
    ///
    /// The failure is carried as the error itself rather than as an
    /// `AssistToolRefusal`, because the two that matter here — no timetable at
    /// all, and a timetable that has run out — belong to `NextClassPlanner`,
    /// and each already says in its own words what to do about it.
    private func nextClassPlan(_ arguments: [String: Any]) -> Result<PlannedNextClass, Error> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }
        do {
            // "Start a new unit for the next class" is a fixed phrasing the
            // window offers, so the word arrives here literally. The model is
            // never told these keys exist, which keeps the tool's schema — and
            // the routing measured against it — unchanged.
            let unitAsked: String = text("unit", in: arguments).lowercased()
            let howMany: Int = number("days", in: arguments) ?? 0

            // "Add five more days to Unit 4": a unit NUMBER rather than the
            // word "next", and a count of days to put on the end of it.
            if howMany > 0, let unit = Int(unitAsked) {
                let plan: PlaceholderClassPlan = try NextClassPlanner.plan(
                    addingDays: howMany, toUnit: unit,
                    forSection: located.sectionNumber, in: located.course
                )
                return .success(PlannedNextClass(located: located, plan: plan))
            }

            let plan: PlaceholderClassPlan = try NextClassPlanner.plan(
                forSection: located.sectionNumber, in: located.course,
                startingANewUnit: unitAsked == "next"
            )
            return .success(PlannedNextClass(located: located, plan: plan))
        } catch {
            return .failure(error)
        }
    }

    /// When the only thing missing is the section's class dates, ASK for them.
    ///
    /// `remember_timetable` is no longer on the local surface — dates the
    /// model supplies are dates it may have invented, and a wrong one silently
    /// puts a class on the wrong day — so a refusal that says "record them
    /// first" is a dead end for the local model: it cannot see the tool it is
    /// being sent to. The sheet is the way a teacher gives dates, and this is
    /// the call that opens it. `SectionSchedulePrompt` exists precisely for
    /// this: the runner knows nothing about windows, so it leaves a request
    /// and whichever assistant window is showing that section presents it.
    ///
    /// Fire and forget on purpose. The tool still refuses THIS turn — the
    /// dates are not there yet — and the teacher answers the sheet and asks
    /// again. Waiting inside the tool would hold the conversation open across
    /// a file picker and a Google Sheets fetch.
    private func askForTheTimetableIfThatIsWhatIsMissing(_ problem: Error) {
        guard case NextClassPlanner.Problem.noTimetable(let code, let number) = problem else {
            return
        }
        askForTheTimetable(
            courseCode: code, sectionNumber: number,
            because: AssistWording.datesForTheNextPage(noun: noun(forCourse: code))
        )
    }

    /// Ask for the section's class dates, when a request needed them and there
    /// are none on file.
    ///
    /// **Every command that needs the schedule goes through here.** The sheet
    /// that collects the dates already existed and was wired to exactly two
    /// paths — adding a class, and reading the timetable back — so any OTHER
    /// request depending on the schedule failed with an explanation and no way
    /// forward. A teacher who has never given their dates cannot act on "I
    /// can't find a class on Monday": what they need is not a better sentence,
    /// it is the question nobody asked them.
    /// What a course calls one of its class pages (#267), for a sentence the
    /// teacher reads — "class" when the course cannot be found.
    private func noun(forCourse code: String) -> ClassNoun {
        return course(withCode: code)?.configuration.classNoun ?? .class
    }

    /// Offers to ask for the class dates. `because` is the line that says
    /// which command needs them; empty when a teacher only asked when the
    /// section meets, and then no line is shown (ruling 231.3).
    private func askForTheTimetable(courseCode: String, sectionNumber: Int, because: String = "") {
        // Never from the Section menu (#457's plan review, blocker 1): only
        // the assistant's window shows an offer, so one left here would ask
        // into nothing and then appear, stale, the next time the assistant
        // opened. The section window asks for dates itself, before the call.
        if surface == .menu {
            return
        }
        guard let folder = workspace.workspaceURL else {
            return
        }
        // OFFERED, not opened. A form that appears on top of the sentence
        // explaining why it appeared is a demand; this asks first.
        SectionSchedulePrompt.shared.offerToAsk(
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            workingFolder: folder,
            because: because
        )
    }

    /// Whether this section has any class dates recorded at all.
    ///
    /// Asked before prompting, so a request that failed for some OTHER reason
    /// does not open a sheet about dates — which would be answering a question
    /// nobody asked.
    private func hasNoTimetable(forSection sectionNumber: Int, in course: Course) -> Bool {
        let remembered: SectionTimetable? = try? SectionTimetableStore.read(
            forSection: sectionNumber, in: course
        )
        return remembered == nil
    }

    private func planAddNextClass(_ arguments: [String: Any]) -> AssistToolOutcome {
        if let waiting = addClassWaitsForARename(arguments) {
            return waiting
        }
        // The Section menu's own duplicate (#897), read on `.menu` only.
        if let fromTheMenu = menuDuplicateAsked(arguments) {
            return planMenuDuplicate(fromTheMenu, arguments)
        }
        // Duplicating renames pages the teacher's links point at, so it is
        // described rather than planned-then-described: one description, from
        // the machinery that will do it.
        if let duplicated = duplicateClassPlan(arguments) {
            return duplicated
        }
        switch nextClassPlan(arguments) {
        case .failure(let problem):
            askForTheTimetableIfThatIsWhatIsMissing(problem)
            return AssistToolOutcome.couldNotRead(
                problem.localizedDescription,
                showingTheTeacher: refusalForTheTeacher(problem, course: text("course", in: arguments))
            )
        case .success(let asked):
            return AssistToolOutcome.planned(
                asked.plan.changesNothing
                    ? AssistWording.theNextClassPageAlreadyExists(noun: asked.located.course.configuration.classNoun)
                    : AssistWording.workedOutTheNextClassPage,
                plan: asked.plan.description,
                card: asked.plan.describe(noun: asked.located.course.configuration.classNoun)
            )
        }
    }

    /// "Duplicate Unit 3, Day 2 as my next class."
    ///
    /// The new page is the NEXT day of the same unit — Unit 3, Day 3 — with
    /// the source's content and a date of its own from the teacher's schedule.
    ///
    /// **Making room is `ClassInsertionPlanner`'s job, not a second copy of
    /// it.** When Unit 3, Day 3 already exists, everything from there on is
    /// renamed a day later, re-dated onto the days the class actually meets,
    /// and every wikilink that pointed at a renamed page is rewritten — which
    /// is the part a teacher called a huge hassle, and the part that is
    /// dangerous to get wrong. That planner renames HIGHEST DAY FIRST, so no
    /// page is ever written over one that has not moved yet. When nothing
    /// needs moving, the same call simply adds the page at the end.
    ///
    /// The copy starts UNPUBLISHED however the source was. A page created by
    /// duplicating a published lesson is a draft of next week's, and putting
    /// it in front of students the moment it is made is the one thing it must
    /// not do.
    private func duplicateClassRequested(_ arguments: [String: Any]) async -> AssistToolOutcome? {
        guard let asked = duplicateAsked(arguments) else {
            return nil
        }
        guard case .success(let request) = asked else {
            if case .failure(let message, let teachersMessage) = asked {
                return AssistToolOutcome.refused(message, showingTheTeacher: teachersMessage ?? message)
            }
            return nil
        }

        let backedUp: Bool = await backUpOnceForThisConversation(
            request.located.course, forSection: request.located.sectionNumber
        )
        if !backedUp {
            return refusedWithoutABackup(request.located.course, notDone: .nothingCopied)
        }
        // Held again to the plan after the copy (#351's plan/write gap): the
        // source's words are compared too, since they are what is copied.
        guard case .success(let again)? = duplicateAsked(arguments),
              again.plan.description == request.plan.description,
              again.sourceText == request.sourceText,
              again.newURL == request.newURL else {
            return changedWhileSavingACopy(request.located)
        }

        // ONE step through the door (#899, U3): the room made and the copy
        // written together. When the copy cannot be made the room alone is
        // made, as it was before U3 (the refusals below say so).
        let duplicateStep: JournaledStep = JournaledStep(
            course: request.located.course, section: request.located.sectionNumber,
            maker: undoMaker("duplicateClass")
        )
        let outcome: ClassChangeOutcome
        do {
            outcome = try await ClassInsertionPlanner.apply(
                request.plan, in: request.located.course, into: duplicateStep, forACopy: true
            )
        } catch {
            return refusedWhenTheSaveStopped(
                error, change: .duplicated, course: request.located.course,
                what: .theClassesAndTheCopy, sectionNumber: request.located.sectionNumber
            )
        }

        // The one case here that could destroy a lesson. `ClassInsertionPlanner`
        // SKIPS a rename whose destination already exists, or whose page it
        // cannot read — right in itself — but a skipped rename leaves the page
        // the copy was meant to BECOME still holding somebody's real class,
        // and the write below is unconditional.
        //
        // **Asked of the planner, not of the file's text.** The obvious guard
        // — "is what is there now what was there before?" — is defeated by the
        // planner's own link rewriting, which touches every page of the
        // section including this one: a lesson that happens to link to a page
        // that WAS renamed comes back with different text, the comparison says
        // "not the same page", and the lesson is written over anyway. The
        // planner already knows exactly which pages it wrote, so ask it.
        //
        // A PRE-check cannot do this job: when the destination exists at plan
        // time it is ALWAYS in `plan.renames` — it is a numbered page at or
        // after the insertion point — so nothing before the shuffle can tell
        // the ordinary duplicate from the dangerous one.
        //
        // Nor is the question "was a page there before the shuffle?", which
        // this used to ask first. `apply` renames, rewrites links and re-dates
        // between that sample and this write, and Obsidian is open in the
        // other window — a page appearing in that gap read as "the planner
        // must have made it", so the copy took it and `before: nil` meant
        // "Undo that" would then delete it. `created` is exact on its own:
        // `apply` cannot take its `changesNothing` early return here, because
        // `duplicateAsked` has already failed if the plan added nothing.
        if !wasCreatedByThisRun(request.newURL, outcome: outcome) {
            // Worth its own line on the trail: the room has been made by the
            // time this is answered, so a teacher sees their classes move and
            // no copy appear, and nothing else recorded would say why.
            // The room alone, made or said as not made: never a reply about
            // classes that moved when none did (the U3 sweep, finding 4).
            do {
                try await duplicateStep.makeTryingAgain()
            } catch {
                return refusedWhenTheSaveStopped(
                    error, change: .duplicated, course: request.located.course,
                    what: .theClasses, sectionNumber: request.located.sectionNumber
                )
            }
            ActivityTrail.note(
                .classCopyNotMade,
                ActivityTrail.copyPlaceTakenLine(noun: request.located.course.configuration.classNoun),
                course: request.located.course.code, section: request.located.sectionNumber
            )
            let backupName: String? = conversationBackups[request.located.course.code]?.lastPathComponent
            // The room made, and any other class left where it was named
            // (ruling 223.11); the refusal names the copy's place itself.
            let leftUndone: String = outcome.leftUndoneToFollow(alreadyNamed: request.newTitle)
            return AssistToolOutcome.refused(
                AssistWording.thePlaceForTheCopyIsStillTaken(page: request.newTitle, backupNamed: backupName)
                    + leftUndone,
                showingTheTeacher: AssistWording.thePlaceForTheCopyIsStillTaken(
                    page: request.newTitle, backupNamed: backupName,
                    noun: request.located.course.configuration.classNoun
                ) + leftUndone
            )
        }

        // The new page exists as a blank class page; give it the source's
        // content, its own title and date, and leave it hidden.
        var copied: String = PageFrontmatter.settingTitle(
            in: request.sourceText, to: request.newTitle
        )
        // Every PER-SECTION key the source happened to carry comes out FIRST,
        // before this writes a date and a visibility flag on the plain keys.
        //
        // The copy lands in one section's own folder, so it is section-local
        // for ever (`AssistPageVisibility.isSectionLocal` decides from the
        // path) and every key written to it from here on is a plain one — but
        // the BUILD resolves `publishForSection<N>` onto `publish` and
        // `createdSection<N>` onto `created` before Quartz reads either. An
        // inherited key therefore beats everything below, and a copy that
        // arrived carrying `publishForSection1: true` was visible to students
        // the moment it existed while its own file read `publish: false`.
        //
        // What was REJECTED, because it is the obvious answer and it is a
        // worse fault than the one it fixes: writing `publishForSection<N>:
        // false` onto the copy as well. It does hide the page — and then the
        // publish path, which picks its key from the path, writes plain
        // `publish: true` and never touches the per-section line, so the page
        // stays hidden while the teacher is told "Published 1 page", every
        // time they ask. A page nobody can publish, reported as published, is
        // worse than a page that starts visible.
        copied = AssistPageVisibility.withoutPerSectionKeys(in: copied)
        copied = PageFrontmatter.settingCreated(
            in: copied,
            key: PageFrontmatter.createdKey(forSection: request.located.sectionNumber,
                                            isSectionLocal: true),
            to: request.newDate,
            fallbackTail: ClassPages.siblingTimeAndOffset(
                from: duplicateStep.whilePlanning {
                    return ClassPages.list(forSection: request.located.sectionNumber, in: request.located.course)
                },
                forSection: request.located.sectionNumber
            )
        ).text
        copied = AssistPageVisibility.setting(
            published: false, in: copied,
            forSection: request.located.sectionNumber, isSectionLocal: true
        ).text

        // Read back what was just written rather than trusting it, and ABANDON
        // the copy rather than write one this app cannot vouch for.
        //
        // The test is `!= .hidden`, not `== .visible`, deliberately. A value
        // the reader will not guess at is one the build may well publish — a
        // key whose value continues on an indented line reaches the site as
        // the string `'false false'` — so "cannot tell" is not an excuse to
        // carry on. It is also strictly stronger than asking `setting` for its
        // outcome: `.noRoomForAKey` (#186) lands here as an answer that is not
        // `.hidden` too, and so does anything the outcome cannot see.
        //
        // Refusing is the safe end state and that is why it is allowed to be
        // this blunt: `ClassInsertionPlanner.apply` has already written the
        // blank class page at this path, and `ClassPages.skeleton` writes
        // `publish: false`, so a teacher who meets this keeps a hidden empty
        // page where the copy would have been rather than a visible copy of a
        // published lesson.
        //
        // **Reachable today, and not only through #186.** The strip above
        // takes out the only KEYS that beat the plain one, but a `cannotTell`
        // has two other causes, neither of which has anything to do with
        // per-section keys and neither of which any write here can mend: a TAB
        // used as indentation anywhere in the source's frontmatter (the reader
        // answers `.unreadable`, because the build's own parser throws on it),
        // and a frontmatter whose first line is indented, where `setting` now
        // declines to write at all (#186) — it used to insert `publish: false`
        // above that line, which adopted the line as its value. Both were
        // measured; both are pages the BUILD cannot read as they stand, which
        // is why stopping is the right answer rather than a shrug.
        if AssistPageVisibility.answer(
            in: copied, forSection: request.located.sectionNumber
        ) != .hidden {
            // The room and the blank page, made or said as not made: never
            // "a blank class page is waiting" when none is (the U3 sweep,
            // finding 4).
            do {
                try await duplicateStep.makeTryingAgain()
            } catch {
                return refusedWhenTheSaveStopped(
                    error, change: .duplicated, course: request.located.course,
                    what: .theClasses, sectionNumber: request.located.sectionNumber
                )
            }
            ActivityTrail.note(
                .classCopyNotMade,
                ActivityTrail.copyNotCertainlyHiddenLine(noun: request.located.course.configuration.classNoun),
                course: request.located.course.code, section: request.located.sectionNumber
            )
            let backupName: String? = conversationBackups[request.located.course.code]?.lastPathComponent
            return AssistToolOutcome.refused(
                AssistWording.theCopyCouldNotBeMadeHidden(
                    page: request.sourceTitle, as: request.newTitle, backupNamed: backupName
                ) + outcome.leftUndoneToFollow(),
                showingTheTeacher: AssistWording.theCopyCouldNotBeMadeHidden(
                    page: request.sourceTitle, as: request.newTitle, backupNamed: backupName,
                    noun: request.located.course.configuration.classNoun
                ) + outcome.leftUndoneToFollow()
            )
        }

        // Nil, and provably so. Past the guard above, either this page did not
        // exist before the shuffle, or it existed, was vacated by a rename and
        // the planner created the blank now standing there — and the branch
        // below only records when nothing was renamed or re-dated at all,
        // which is the case where a page here could not have existed. So an
        // undo DELETES the copy rather than putting a blank class page back,
        // which is what `AssistWording.aCreatedPageCanBeTakenBack` has always
        // said and is only now true.
        let before: String? = nil
        duplicateStep.write(copied, to: request.newURL)
        do {
            try await duplicateStep.makeTryingAgain()
        } catch {
            return refusedWhenTheSaveStopped(
                error, change: .duplicated, course: request.located.course,
                what: .theClassesAndTheCopy, sectionNumber: request.located.sectionNumber
            )
        }

        // Undoable ONLY when nothing else moved — renames AND date moves. A
        // partial undo that deleted the new page and left every later class
        // renamed would be worse than no undo at all, so when classes were
        // shuffled the way back is the backup taken before any of it.
        //
        // Keyed on renames alone this was wrong in the one shape that hurts
        // most: `ClassInsertionPlanner` renames only WITHIN the unit being
        // changed, so duplicating the LAST day of a unit renames nothing while
        // re-dating every class of every later unit — and the undo was offered
        // there, took back the copy, and left the rest of the year moved with
        // nothing said about it. `movesAnythingElse` is the same property, and
        // the same reasoning, `makeRoomForClasses` has always used.
        let shuffled: Bool = request.plan.movesAnythingElse
        if !shuffled {
            history.record(AssistChange(
                whatHappened: "duplicated “\(request.sourceTitle)” as “\(request.newTitle)”",
                courseCode: request.located.course.code,
                sectionNumber: request.located.sectionNumber,
                rebuildsThePreview: false,
                files: [AssistSavedFile(fileURL: request.newURL, before: before, after: copied)]
            ))
        }

        var detail: String = AssistWording.copiedTo(
            page: request.sourceTitle, as: request.newTitle, on: request.newDate.text
        )
        if shuffled {
            detail += "\n\n" + outcome.message
            detail += "\n\n" + AssistWording.otherClassesMoved
        } else {
            // Nothing else moved, so the copy really can be taken away again —
            // which this sentence has always claimed and, until the undo
            // recorded no "before" for a page it created, was not quite true.
            detail += "\n\n" + AssistWording.aCreatedPageCanBeTakenBack
        }
        detail += "\n\n" + AssistToolRunner.backedUpNote

        return AssistToolOutcome.wrote(
            AssistWording.duplicated(page: request.sourceTitle, as: request.newTitle)
                + outcome.leftUndoneToFollow(),
            detail: detail
        )
    }

    /// Whether this run of the planner is what put a page at this URL.
    ///
    /// Content-free on purpose — see the guard that calls it. The comparison
    /// is exact because both URLs come from the same plan object:
    /// `request.newURL` IS `plan.added[0].fileURL`, and `created` carries the
    /// very same values.
    private func wasCreatedByThisRun(_ url: URL, outcome: ClassChangeOutcome) -> Bool {
        for made in outcome.created {
            if made == url {
                return true
            }
        }
        return false
    }

    /// The card a teacher agrees to before a duplicate, which may move other
    /// classes.
    private func duplicateClassPlan(_ arguments: [String: Any]) -> AssistToolOutcome? {
        guard let asked = duplicateAsked(arguments) else {
            return nil
        }
        guard case .success(let request) = asked else {
            if case .failure(let message, let teachersMessage) = asked {
                return AssistToolOutcome.couldNotRead(message, showingTheTeacher: teachersMessage ?? message)
            }
            return nil
        }
        var lines: [String] = []
        lines.append(AssistWording.wouldBeCopiedTo(
            page: request.sourceTitle, as: request.newTitle, on: request.newDate.text
        ))
        lines.append(AssistWording.theCopyStartsHidden)
        // Counted from renames AND date moves, and said whenever either
        // happens. Keyed on the rename count this line was not printed at all
        // when a short unit was widened — the plan said not one word about the
        // whole of the rest of the year being re-dated, and this is the card a
        // teacher reads before pressing Go.
        // The card takes the course's own noun (#267); the model's copy of
        // the plan says "class" whatever the course calls them.
        var cardLines: [String] = lines
        if request.plan.movesAnythingElse {
            lines.append("")
            lines.append(AssistWording.otherClassesWouldMove(
                moving: request.plan.otherClassesMoving,
                renaming: request.plan.renames.count
            ))
            cardLines.append("")
            cardLines.append(AssistWording.otherClassesWouldMove(
                moving: request.plan.otherClassesMoving,
                renaming: request.plan.renames.count,
                noun: request.located.course.configuration.classNoun
            ))
        }
        return AssistToolOutcome.planned(
            AssistWording.workedOutDuplicatingAPage(request.sourceTitle),
            plan: lines.joined(separator: "\n"),
            card: cardLines.joined(separator: "\n")
        )
    }

    /// Everything both halves of a duplicate need, or why it cannot be done.
    private enum DuplicateAsked {
        case success(DuplicateRequest)
        /// Why not, as the model reads it, and as the teacher does when the
        /// two differ by the course's noun (#1027).
        case failure(String, forTheTeacher: String? = nil)
    }

    private struct DuplicateRequest {
        let located: Located
        let plan: ClassInsertionPlan
        let sourceTitle: String
        let sourceText: String
        let newTitle: String
        let newURL: URL
        let newDate: CalendarDay
    }

    private func duplicateAsked(_ arguments: [String: Any]) -> DuplicateAsked? {
        let named: String = text("duplicate", in: arguments)
        guard !named.isEmpty else {
            return nil
        }
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found).message)
        }

        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        guard let source = graph.page(titled: named) else {
            return .failure(
                AssistWording.noPageCalled(
                    page: named, course: located.course.code, section: String(located.sectionNumber)
                )
            )
        }
        guard let numbers = UnitDay(
            pageTitle: source.title, naming: located.course.configuration.classPageNaming
        ) else {
            return .failure(
                AssistWording.notANumberedClassPage(page: source.displayTitle),
                forTheTeacher: AssistWording.notANumberedClassPage(
                    page: source.displayTitle, noun: located.course.configuration.classNoun
                )
            )
        }

        let plan: ClassInsertionPlan
        do {
            plan = try ClassInsertionPlanner.plan(
                unit: numbers.unit, atDay: numbers.day + 1, count: 1,
                forSection: located.sectionNumber, in: located.course
            )
        } catch {
            askForTheTimetableIfDuplicatingNeedsIt(error, located: located)
            return .failure(
                error.localizedDescription,
                forTheTeacher: refusalForTheTeacher(error, course: located.course.code)
            )
        }
        guard let added = plan.added.first else {
            return .failure(
                AssistWording.noClassDateLeftForTheCopy(),
                forTheTeacher: AssistWording.noClassDateLeftForTheCopy(noun: located.course.configuration.classNoun)
            )
        }
        guard let sourceText = try? String(contentsOf: source.fileURL, encoding: .utf8) else {
            return .failure(AssistWording.pageUnreadableNothingChanged(source.displayTitle))
        }

        return .success(DuplicateRequest(
            located: located,
            plan: plan,
            sourceTitle: source.displayTitle,
            sourceText: sourceText,
            newTitle: added.title,
            newURL: added.fileURL,
            newDate: added.date
        ))
    }

    /// Duplicating needs the schedule too — it dates the copy.
    private func askForTheTimetableIfDuplicatingNeedsIt(_ problem: Error, located: Located) {
        guard case ClassInsertionPlanner.Problem.noTimetable = problem else {
            return
        }
        askForTheTimetable(
            courseCode: located.course.code, sectionNumber: located.sectionNumber,
            because: AssistWording.datesToDuplicate(noun: located.course.configuration.classNoun)
        )
    }

    // MARK: - Duplicating a class as the next one, from the menu (#897)

    /// The argument Classes ▸ Add Class…, as a copy of a class, names its
    /// source by:
    /// the page's path inside the course folder, ".md" included
    /// (`SectionVerbs.coursePath(ofPageAt:in:)`).
    ///
    /// **Read on `.menu` ONLY** (the plan review's amendment 1). The built-in
    /// assistant's window and an outside assistant keep `duplicate`, by title,
    /// and today's behaviour with it: the copy lands on the source's next day
    /// and later classes move. No schema shows this key, so the surface the
    /// local model is shown does not move, and an MCP client that sent it
    /// anyway is answered exactly as if it had not.
    ///
    /// **By FILE, never by title.** `AssistSectionGraph.page(titled:)` answers
    /// the first page in path order, and strips any folder in front of the
    /// name, so a course-level "Concepts/Unit 2, Day 3" was copied in place of
    /// the class of that name and the answer said "Duplicated". A path is one
    /// file or none.
    static let menuDuplicateFileArgument: String = "duplicateFileFromTheMenu"

    /// Everything both halves of the menu's duplicate need.
    private struct MenuDuplicateRequest {
        let located: Located
        let plan: PlaceholderClassPlan
        let newPage: QuartzTeachers.PlannedClass
        let sourceTitle: String
        let sourceText: String
        let copyText: String
    }

    private enum MenuDuplicateAsked {
        case success(MenuDuplicateRequest)
        case failure(String)
        /// The copy did not read back hidden: nothing is written, and the
        /// trail says so at the write.
        case copyCannotBeHidden(String)
    }

    /// The menu's duplicate, or nil when this call is not one: not from the
    /// menu, or no source file named.
    ///
    /// **The copy becomes the NEXT class** (Russell, 2026-11-13 evening, on
    /// #897): the page Add Next Class would make, with the source's words.
    /// Planned by `NextClassPlanner`, so nothing else is renamed or re-dated,
    /// and the one created file is the whole change.
    ///
    /// **From THIS section only** (the same ruling): the source must be one
    /// of the section's own class pages (`ClassPages.list`), numbered or not
    /// (the plan review's amendment 8: numbering was needed only for the
    /// insertion the ruling rejected).
    ///
    /// **Built and checked before anything is written.** The copy's text is
    /// made here and read back for visibility here, so a copy that cannot be
    /// made certainly hidden leaves nothing behind. The assistant's path
    /// writes a blank page first and fills it after; that order left a hidden
    /// blank page with no undo entry when the read-back failed (the plan
    /// review's amendment 6), and the menu does not repeat it.
    private func menuDuplicateAsked(_ arguments: [String: Any]) -> MenuDuplicateAsked? {
        if surface != .menu {
            return nil
        }
        let path: String = text(AssistToolRunner.menuDuplicateFileArgument, in: arguments)
        if path.isEmpty {
            return nil
        }
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found).message)
        }
        let course: Course = located.course
        let noun: ClassNoun = course.configuration.classNoun
        if let waiting = UnitWordRenamer.addClassWaits(in: course) {
            return .failure(waiting)
        }

        // Both sides with their FOLDER in the disk's own spelling, as the app
        // compares folders (`FolderIdentity.canonicalPath`): the class folders
        // are listed with links in their ancestors resolved, so a working
        // folder opened through a link would otherwise never match (#897a
        // review, finding 8); the file name is left as it is, so a page that
        // is itself a link is still found (fix review, finding 3).
        let wanted: String = SectionVerbs.canonicalPageSpelling(course.directoryURL.appendingPathComponent(path))
        let classPages: [ClassPageSummary] = ClassPages.list(forSection: located.sectionNumber, in: course)
        var source: ClassPageSummary? = nil
        for page in classPages where SectionVerbs.canonicalPageSpelling(page.fileURL) == wanted {
            source = page
        }
        let shownName: String = URL(fileURLWithPath: path).deletingPathExtension().lastPathComponent
        guard let source else {
            return .failure(AssistWording.noPageCalledFromTheMenu(
                page: shownName, course: course.code, section: String(located.sectionNumber)
            ))
        }
        guard let sourceText = try? String(contentsOf: source.fileURL, encoding: .utf8) else {
            return .failure(AssistWording.noPageCalledFromTheMenu(
                page: source.title, course: course.code, section: String(located.sectionNumber)
            ))
        }

        let plan: PlaceholderClassPlan
        do {
            plan = try NextClassPlanner.plan(forSection: located.sectionNumber, in: course)
        } catch {
            // The dates went missing between the sheet's own check and the
            // press: the menu's sentence, not the conversation's "may I ask
            // for your dates" (#897a review, finding 12).
            if case NextClassPlanner.Problem.noTimetable = error {
                return .failure(AssistWording.menuNeedsClassDatesFirst(noun: noun))
            }
            return .failure((error as? SaidInACoursesNoun)?.sentence(noun: noun) ?? error.localizedDescription)
        }
        guard let newPage = plan.classes.first else {
            return .failure(AssistWording.menuTheNextPageIsAlreadyThere(page: plan.alreadyThere.first ?? ""))
        }

        // The same three steps as the assistant's copy, in the same order:
        // the title, every per-section key out FIRST (the build resolves
        // them over the plain keys, so an inherited `publishForSection1: true`
        // would beat the `publish: false` below), then the date and the flag.
        var copied: String = PageFrontmatter.settingTitle(in: sourceText, to: newPage.title)
        copied = AssistPageVisibility.withoutPerSectionKeys(in: copied)
        copied = PageFrontmatter.settingCreated(
            in: copied,
            key: PageFrontmatter.createdKey(forSection: located.sectionNumber, isSectionLocal: true),
            to: newPage.date,
            fallbackTail: ClassPages.siblingTimeAndOffset(from: classPages, forSection: located.sectionNumber)
        ).text
        copied = AssistPageVisibility.setting(
            published: false, in: copied, forSection: located.sectionNumber, isSectionLocal: true
        ).text
        if AssistPageVisibility.answer(in: copied, forSection: located.sectionNumber) != .hidden {
            return .copyCannotBeHidden(source.title)
        }

        return .success(MenuDuplicateRequest(
            located: located,
            plan: plan,
            newPage: newPage,
            sourceTitle: source.title,
            sourceText: sourceText,
            copyText: copied
        ))
    }

    /// The plan the sheet shows before Duplicate is pressed.
    private func planMenuDuplicate(_ asked: MenuDuplicateAsked, _ arguments: [String: Any]) -> AssistToolOutcome {
        switch asked {
        case .failure(let message):
            return AssistToolOutcome.couldNotRead(message)
        case .copyCannotBeHidden(let page):
            // The plan is where this is nearly always caught, so the trail
            // says so here as well as at the write (#897a review, finding 14).
            noteTheMenusCopyWasNotMade(arguments)
            return AssistToolOutcome.couldNotRead(AssistWording.theCopyCouldNotBeMadeHiddenFromTheMenu(page: page))
        case .success(let request):
            var lines: [String] = []
            lines.append(AssistWording.wouldBeCopiedTo(
                page: request.sourceTitle, as: request.newPage.title, on: request.newPage.date.text
            ))
            lines.append(AssistWording.theCopyStartsHidden)
            let text: String = lines.joined(separator: "\n")
            return AssistToolOutcome.planned(
                AssistWording.workedOutDuplicatingAPage(request.sourceTitle),
                plan: text,
                card: text
            )
        }
    }

    /// The write: one new file, recorded as ONE undo entry with no "before",
    /// so Undo Last Change deletes it (the ruling: "Undo takes it away
    /// whole"). Written with `.withoutOverwriting`, so a page that appeared
    /// at that name while the copy of the course was being saved is never
    /// written over.
    private func duplicateAsTheNextClassFromTheMenu(
        _ arguments: [String: Any], asked: MenuDuplicateAsked
    ) async -> AssistToolOutcome {
        let request: MenuDuplicateRequest
        switch asked {
        case .failure(let message):
            return AssistToolOutcome.refused(message)
        case .copyCannotBeHidden(let page):
            noteTheMenusCopyWasNotMade(arguments)
            return AssistToolOutcome.refused(AssistWording.theCopyCouldNotBeMadeHiddenFromTheMenu(page: page))
        case .success(let made):
            request = made
        }

        let backedUp: Bool = await backUpOnceForThisConversation(
            request.located.course, forSection: request.located.sectionNumber
        )
        if !backedUp {
            return refusedWithoutABackup(request.located.course, notDone: .nothingCopied)
        }
        // Held again to the plan after the copy (#351's plan/write gap): the
        // source's words, the page it becomes and the copy itself.
        guard case .success(let again)? = menuDuplicateAsked(arguments),
              again.plan.description == request.plan.description,
              again.sourceText == request.sourceText,
              again.newPage.fileURL == request.newPage.fileURL,
              again.copyText == request.copyText else {
            return changedWhileSavingACopy(request.located)
        }

        let target: URL = request.newPage.fileURL
        // One step through the door (#899, U3): a page that is not there,
        // staged beside its place and renamed in whole, so nothing half
        // written is ever left (#897a review, finding 11), and a page that
        // appeared at that name meanwhile is never written over.
        let copyStep: JournaledStep = JournaledStep(
            course: request.located.course, section: request.located.sectionNumber,
            maker: undoMaker("duplicateAsTheNextClass")
        )
        copyStep.writeNew(Data(request.copyText.utf8), to: target)
        do {
            try await copyStep.makeTryingAgain()
        } catch JournaledStepError.refused(.changedSince, _) {
            return AssistToolOutcome.refused(AssistWording.menuTheNextPageIsAlreadyThere(page: request.newPage.title))
        } catch let error as CocoaError where error.code == .fileWriteFileExists {
            return AssistToolOutcome.refused(AssistWording.menuTheNextPageIsAlreadyThere(page: request.newPage.title))
        } catch {
            return refusedWhenTheSaveStopped(
                error, change: .duplicated, course: request.located.course,
                nothing: "Nothing was created", what: .theCopyOfTheClass, sectionNumber: request.located.sectionNumber
            )
        }

        history.record(AssistChange(
            whatHappened: "duplicated “\(request.sourceTitle)” as “\(request.newPage.title)”",
            courseCode: request.located.course.code,
            sectionNumber: request.located.sectionNumber,
            // The copy arrives hidden, so neither making it nor taking it
            // away changes what the preview shows.
            rebuildsThePreview: false,
            files: [AssistSavedFile(fileURL: target, before: nil, after: request.copyText)]
        ))

        let summary: String = AssistWording.duplicatedFromTheMenu(
            page: request.sourceTitle, as: request.newPage.title, on: request.newPage.date.text
        )
        return AssistToolOutcome.wrote(summary, detail: request.plan.description + "\n\nDone: " + summary)
    }

    /// The trail line for a menu copy that could not be made certainly
    /// hidden: nothing was written.
    private func noteTheMenusCopyWasNotMade(_ arguments: [String: Any]) {
        guard case .success(let located) = locate(arguments) else {
            return
        }
        ActivityTrail.note(
            .classCopyNotMade,
            // Add Class…, as a copy, is in the Classes menu (#990): the line
            // names the menu the layout puts it in, by the title the course's
            // menu bar gives it (Meetings in a club).
            "did not copy a \(located.course.configuration.classNoun.singular) from the \(SubjectMenuLayout.title(of: SubjectMenuLayout.menu(containing: .addClass) ?? .classes, noun: located.course.configuration.classNoun)) menu — "
            + "the copy could not be made certainly "
            + "hidden, so nothing was written",
            course: located.course.code, section: located.sectionNumber
        )
    }

    /// How many classes a call to add them asks for: its `days`, on the end
    /// of a numbered unit, or the one next class (`nextClassPlan`).
    private func howManyClassesAreAskedFor(_ arguments: [String: Any]) -> Int {
        guard Int(text("unit", in: arguments)) != nil, let howMany = number("days", in: arguments), howMany > 0 else {
            return 1
        }
        return howMany
    }

    /// Every class added waits for the course's Unit word rename (#899
    /// u7-19c and u7-19d, Round 21 number 4): the next class in the current
    /// unit, days on the end of a unit, a class in a new unit and a copy,
    /// on EVERY surface while a rename of the word is under way, in any
    /// window, since the new page would keep the old word among pages that
    /// took the new one (the window's own Add Class is greyed for every
    /// unit too). A stopped rename's record is asked for a new unit on
    /// `.menu` only, as #897 ruled.
    private func addClassWaitsForARename(_ arguments: [String: Any]) -> AssistToolOutcome? {
        guard case .success(let located) = locate(arguments) else {
            return nil
        }
        let course: Course = located.course
        if CourseActivity.anotherChangeHoldsTheCourse(folderPath: course.workingFolderPath, courseCode: course.code) {
            // This attempt saves no backup, so its Try Again makes one. One of
            // an earlier attempt is then replaced; an earlier change's is let go.
            if isTryingAgain {
                copyOfTheLastMenuChange?.missesAChange = true
            } else {
                copyOfTheLastMenuChange = nil
            }
            let change: SaveThatStopped.Change = .added(count: howManyClassesAreAskedFor(arguments))
            let stopped: SaveThatStopped = SaveThatStopped.forAnotherChange(
                change, noun: course.configuration.classNoun, course: course.displayCode, listIsBusy: false
            )
            let forTheModel: SaveThatStopped = SaveThatStopped.forAnotherChange(
                change, course: course.displayCode, listIsBusy: false
            )
            return AssistToolOutcome(
                summary: stopped.asSentences, detail: forTheModel.asSentences, shouldContinue: false, saveStopped: stopped
            )
        }
        let inANewUnit: Bool = text("unit", in: arguments).lowercased() == "next"
        if surface != .menu || !inANewUnit {
            return nil
        }
        guard let waiting = UnitWordRenamer.addClassWaits(in: course) else {
            return nil
        }
        return AssistToolOutcome.refused(waiting)
    }

    // MARK: - Re-dating a whole section

    /// What re-dating would do. Changes nothing.
    private func planReDateClasses(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch await reDatePlan(arguments) {
        case .failure(let problem):
            askForTheTimetableIfReDatingNeedsIt(problem, arguments)
            return AssistToolOutcome.couldNotRead(
                problem.localizedDescription,
                showingTheTeacher: refusalForTheTeacher(problem, course: text("course", in: arguments))
            )
        case .success(let asked):
            // A ROLLOVER carrying an answer is still a plan even when the
            // dates are already right, and this is what makes the answer turn
            // work at all under plan mode — which is ON unless a teacher has
            // turned it off. `showPlan` returns early whenever the twin hands
            // back something that is not a plan, so returning "already on the
            // day it should be" here meant the real call never ran and the
            // website was never settled. In the default configuration that
            // made the release unreachable. A rollover with NO answer is the
            // exception below, and it is not a contradiction: it hands back
            // "already on the day it should be" WITH the question attached,
            // because there is nothing there to press Go on.
            if let refused = refusedForItsCustomDomain(arguments, asked.located) {
                return refused
            }
            let isRollover: Bool = isARollover(arguments)
            let websiteAnswer: String = isRollover ? self.websiteAnswer(arguments, asked.located) : ""
            if asked.plan.changesNothing {
                var already: String = AssistWording.everyPageIsAlreadyOnItsDay(
                    course: asked.located.course.code, section: asked.located.sectionNumber
                )
                guard isRollover else {
                    return planWithNothingToDo(already, located: asked.located)
                }
                // The front page this conversation left behind is said in
                // place of "already" (#1175), and tried when this goes ahead.
                let wouldShow: String? = surface == .menu ? nil : whatTheFrontPageWouldShow(located: asked.located)
                if let wouldShow {
                    already = wouldShow
                }
                guard websiteAnswer == "new" || websiteAnswer == "same" else {
                    // A rollover that has not answered yet, on a section whose
                    // dates are already right — which is exactly where a
                    // teacher lands on their SECOND attempt: roll over, ignore
                    // the question, come back and ask again. Returning
                    // "already on the day it should be" alone left them
                    // reading nothing whatever about the website while the
                    // section stayed pinned to last year's site, so the
                    // question existed or not depending on whether asking
                    // before changing was switched on. It is the mirror of the
                    // trap one branch below, and fixing that one left this one
                    // standing.
                    //
                    // ANSWERED rather than proposed, on purpose: there is
                    // nothing here to say yes to. The dates need no change,
                    // and the website is settled by SAYING one of the two
                    // sentences, not by pressing Go.
                    // The teacher's line takes the course's noun; the model's
                    // copy says "class" whatever the course calls them (#267).
                    let noun: ClassNoun = asked.located.course.configuration.classNoun
                    return AssistToolOutcome.wrote(
                        already + "\n\n" + AssistToolRunner.askingWhichWebsite(noun: noun),
                        detail: already + "\n\n" + AssistToolRunner.askingWhichWebsite()
                    )
                }
                if let asking = askingForAWord(arguments, asked.located) {
                    // Answered rather than proposed, as the question is.
                    let said: String = already + "\n\n" + asking
                    return AssistToolOutcome.wrote(said, detail: said)
                }
                var websitePlan: String = websiteAnswer == "new"
                    ? AssistWording.rollOverPlanStartsANewWebsite
                    : AssistWording.rollOverPlanKeepsTheOldWebsite
                if websiteAnswer != "new", surface != .menu,
                   let noWebsite = noWebsiteToKeep(asked.located.course, sectionNumber: asked.located.sectionNumber) {
                    websitePlan = noWebsite.planned
                }
                if let wouldShow {
                    websitePlan = wouldShow + "\n\n" + websitePlan
                }
                // Classes ▸ Roll Over… (#957): the sheet says the dates need
                // nothing, then a row for each other change. What the model
                // reads (`plan`) is the window's, byte for byte.
                if surface == .menu {
                    return AssistToolOutcome.planned(
                        already, plan: websitePlan, card: already,
                        otherChanges: otherChangesOfTheRollover(websiteAnswer, asked.located, arguments)
                    )
                }
                return AssistToolOutcome.planned(already, plan: websitePlan)
            }
            let noun: ClassNoun = asked.located.course.configuration.classNoun
            // The menu's sheet reads rows (#1118, #957); an assistant's card
            // keeps its sentences.
            let table: ReDateTable? = surface == .menu ? asked.plan.tabulated(noun: noun) : nil
            if isRollover, surface == .menu {
                var plan: String = asked.plan.describe()
                if websiteAnswer == "new" {
                    plan += "\n\n" + AssistToolRunner.menuRolloverStartsANewWebsite
                }
                return AssistToolOutcome.planned(
                    AssistWording.workedOutRollingOver,
                    plan: plan,
                    card: asked.plan.describe(noun: noun),
                    reDateTable: table,
                    otherChanges: otherChangesOfTheRollover(websiteAnswer, asked.located, arguments)
                )
            }
            if isRollover, websiteAnswer == "new" {
                // With no website to move away from, none is started now and
                // "undo that" is said once.
                let noWebsite: String? = noWebsiteToKeep(
                    asked.located.course, sectionNumber: asked.located.sectionNumber
                )?.planned
                let startsANewWebsite: Bool = noWebsite == nil
                let newWebsite: String = "\n\n"
                    + (askingForAWord(arguments, asked.located) ?? noWebsite
                        ?? AssistToolRunner.menuRolloverStartsANewWebsite)
                return AssistToolOutcome.planned(
                    AssistWording.workedOutRollingOver,
                    plan: asked.plan.describe(startsANewWebsite: startsANewWebsite) + newWebsite,
                    card: asked.plan.describe(noun: noun, startsANewWebsite: startsANewWebsite) + newWebsite
                )
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutReDating,
                plan: asked.plan.describe(),
                card: asked.plan.describe(noun: noun),
                reDateTable: table
            )
        }
    }

    /// The key only the menu's sheet sends: what was chosen for each custom
    /// domain, by destination type (#957). No schema shows it.
    static let menuCustomDomainsArgument: String = "custom_domains"

    /// What this rollover does with the section's custom domains (#957).
    enum DomainsOfARollover {
        /// None to ask about, or each one answered in the sheet.
        case settled([RollOverCustomDomain.Question])
        /// One has no answer: Plantoir never guesses it.
        case needsTheMenu
    }

    /// The custom domains a rollover onto a new website asks about, with the
    /// answers the menu's sheet sent. An assistant has no way to ask yet, so
    /// from there one with a domain is never settled, whatever the website
    /// rule offers the menu, and not before its first answer either: the
    /// dates would move ahead of a choice it then refuses.
    private func domainsOfTheRollover(_ arguments: [String: Any], _ located: Located) -> DomainsOfARollover {
        guard isARollover(arguments) else {
            return .settled([])
        }
        let answer: String = websiteAnswer(arguments, located)
        if surface != .menu {
            let needsTheMenu: Bool = RollOverCustomDomain.anAssistantNeedsTheMenu(
                website: RollOverFromTheMenu.website(forSection: located.sectionNumber, in: located.course, today: today),
                answer: answer,
                hasADomain: !RollOverCustomDomain.questions(
                    forSection: located.sectionNumber, in: located.course.configuration
                ).isEmpty
            )
            return needsTheMenu ? .needsTheMenu : .settled([])
        }
        guard answer == "new" else {
            return .settled([])
        }
        let asked: [RollOverCustomDomain.Question] = RollOverFromTheMenu.domainsAskedAbout(
            RollOverFromTheMenu.website(forSection: located.sectionNumber, in: located.course, today: today),
            answer: .startANewWebsite,
            domains: RollOverCustomDomain.questions(forSection: located.sectionNumber, in: located.course.configuration)
        )
        if asked.isEmpty {
            return .settled([])
        }
        guard let sent = arguments[AssistToolRunner.menuCustomDomainsArgument] as? [String: Any],
              let answered = RollOverCustomDomain.answered(asked, with: sent) else {
            return .needsTheMenu
        }
        return .settled(answered)
    }

    /// The word a rollover to a new address goes by (#915).
    enum WordOfARollover {
        /// None is needed, or the one that was given can be used.
        case settled(RollOverAddressWord.Question?)
        /// None was given, or one that is not a word for an address.
        case missing
        /// An earlier website of this section has it.
        case used
    }

    /// The word this rollover's new website is told apart by. Plantoir never
    /// makes one up.
    private func wordOfTheRollover(_ arguments: [String: Any], _ located: Located) -> WordOfARollover {
        guard isARollover(arguments), websiteAnswer(arguments, located) == "new",
              RollOverFromTheMenu.website(
                  forSection: located.sectionNumber, in: located.course, today: today
              ) == .asked,
              var question = RollOverFromTheMenu.wordQuestion(
                  forSection: located.sectionNumber, in: located.course, today: today
              ) else {
            return .settled(nil)
        }
        let given: String = text(RollOverAddressWord.argument, in: arguments).lowercased()
        let word: String = RollOverAddressWord.settled(given)
        if word.isEmpty || word != given {
            return .missing
        }
        question.word = word
        if question.isUsed {
            return .used
        }
        return .settled(question)
    }

    /// What an assistant says when a new address needs a word it was not
    /// given, or one that is used: nil when it needs none.
    private func askingForAWord(_ arguments: [String: Any], _ located: Located) -> String? {
        let question: RollOverAddressWord.Question? = RollOverFromTheMenu.wordQuestion(
            forSection: located.sectionNumber, in: located.course, today: today
        )
        let example: String = RollOverAddressWord.example(kept: question?.kept ?? [], stem: question?.stem ?? "")
        switch wordOfTheRollover(arguments, located) {
        case .settled:
            return nil
        case .missing:
            return AssistWording.rolloverNeedsAWord(example: example) + "\n\n"
                + AssistWording.rolloverSayTheWord(example: example) + "\n\n"
                + AssistWording.rolloverUntilAWordIsChosen
        case .used:
            return AssistWording.menuRollOverWordUsed + "\n\n"
                + AssistWording.rolloverSayTheWord(example: example) + "\n\n"
                + AssistWording.rolloverUntilAWordIsChosen
        }
    }

    /// The refusal of a rollover one of whose answers is missing, before
    /// anything is planned or written; nil when there is nothing in the way.
    private func refusedForItsCustomDomain(_ arguments: [String: Any], _ located: Located) -> AssistToolOutcome? {
        // The sheet never sends a new address without its word; a deploy
        // between its last look and this call can still have used it.
        if surface == .menu {
            switch wordOfTheRollover(arguments, located) {
            case .settled:
                break
            case .missing, .used:
                return AssistToolOutcome.refused(AssistWording.menuRollOverWordUsed)
            }
        }
        guard case .needsTheMenu = domainsOfTheRollover(arguments, located) else {
            return nil
        }
        return AssistToolOutcome.refused(
            AssistWording.rollOverDomainNeedsTheMenu(),
            showingTheTeacher: AssistWording.rollOverDomainNeedsTheMenu(noun: located.course.configuration.classNoun)
        )
    }

    /// The website answer a rollover goes by: what the call says, or "same"
    /// from the assistant's window or an outside assistant when the section
    /// has no website to keep, since there is then nothing to ask (#960;
    /// `rollOverSheet.theAssistantsWindow`).
    private func websiteAnswer(_ arguments: [String: Any], _ located: Located) -> String {
        let said: String = text("website", in: arguments).lowercased()
        if said == "new" || said == "same" || surface == .menu {
            return said
        }
        if noWebsiteToKeep(located.course, sectionNumber: located.sectionNumber) != nil {
            return "same"
        }
        return said
    }

    /// What the assistant says of a section with no website to keep, once
    /// the rollover is made and in its plan, or nil when it has one: the
    /// menu's own sentences, which are true here too (#960). A record of a
    /// host the course no longer deploys to is not a website to keep.
    private func noWebsiteToKeep(
        _ course: Course, sectionNumber: Int
    ) -> (said: String, planned: String, event: ActivityTrail.Event, line: String)? {
        switch RollOverFromTheMenu.website(forSection: sectionNumber, in: course, today: today) {
        case .asked:
            return nil
        case .notDeployedYet:
            return (
                AssistWording.menuRollOverNotDeployedYet, AssistWording.menuRollOverNotDeployedYet,
                .sectionStartedANewWebsiteOnRollover,
                "rolled the section over onto a new website — it was not on a website at the moment"
            )
        case .deploysToAFolder:
            return (
                AssistWording.rolloverDeploysToAFolderFromTheMenu, AssistWording.menuRollOverDeploysToAFolder,
                .sectionKeptItsWebsiteOnRollover, "kept deploying the section to its folder when rolling it over"
            )
        }
    }

    /// What a rollover from the menu changes besides the dates, one row each,
    /// read from the disk as it is now (#957; `RollOverLastStep`).
    private func otherChangesOfTheRollover(
        _ answer: String, _ located: Located, _ arguments: [String: Any]
    ) -> [FactsQuestionRow] {
        var facts: RollOverLastStep.Facts = RollOverLastStep.Facts()
        facts.website = RollOverFromTheMenu.website(forSection: located.sectionNumber, in: located.course, today: today)
        facts.startsANewWebsite = answer == RollOverFromTheMenu.Answer.startANewWebsite.rawValue
        if case .settled(let domains) = domainsOfTheRollover(arguments, located) {
            facts.domains = domains
        }
        facts.aDeployIsScheduled = !scheduledDeploys(of: located.course, sectionNumber: located.sectionNumber).isEmpty
            && DeployCommand.aRolloverWouldLeaveAWebsite(forSection: located.sectionNumber, in: located.course)
        facts.hasARecordOfPublishedPages = PublishedPagesRecord.isThere(
            courseDirectory: located.course.directoryURL, section: located.sectionNumber
        )
        return RollOverLastStep.rows(facts, noun: located.course.configuration.classNoun)
    }

    /// The deploys set for later for one section of this working folder.
    private func scheduledDeploys(of course: Course, sectionNumber: Int) -> [ScheduledDeploy.Agent] {
        return ScheduledDeployCleanup.agentsOwnedBy(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            inWorkingFolder: workspace.workspaceURL ?? course.directoryURL
        )
    }

    /// The plan's line for a new website, after a re-date's card. The window
    /// shows it after its re-date too, with the same bytes as before it was
    /// named (what the model reads is unchanged); the menu also shows it
    /// where the dates are already right, in place of the window's
    /// imperative for that branch (the Fable sweep's T7).
    static let menuRolloverStartsANewWebsite: String = AssistWording.rollOverPlanWouldAlsoStartANewWebsite

    /// The name of the ONE change a rollover from the menu records (#897
    /// piece B, the plan review's amendment 10): the re-date, the record set
    /// aside and the website's markers, so Undo Last Change takes back the
    /// whole year at once rather than the website and not the dates.
    static let menuRolloverChange: String = "rolled the section over"

    /// Classes ▸ Roll Over… on a section whose dates are
    /// already right (#897 piece B). A copy of the course is saved first,
    /// which the window's path does not do here (the plan review's amendment
    /// 11: a teacher who ran Re-date Classes… first lands exactly here), and
    /// the record and the website are ONE change.
    private func menuRolloverWithTheDatesAlreadyRight(
        _ arguments: [String: Any], located: Located, already: String
    ) async -> AssistToolOutcome {
        // No copy, no rollover (the director's ruling on the implementation
        // review's I2): refused before anything is written.
        let backedUp: Bool = await backUpOnceForThisConversation(located.course, forSection: located.sectionNumber)
        if !backedUp {
            return refusedWithoutABackup(located.course, notDone: .nothingChanged)
        }
        // ONE step (#899 U3b): the record and the website, made together
        // or not at all, before anything is said or recorded.
        let step: JournaledStep = rolloverStep(for: located.course, sectionNumber: located.sectionNumber)
        var files: [AssistSavedFile] = PublishedPagesRecord.release(
            courseDirectory: located.course.directoryURL, section: located.sectionNumber, into: step
        )
        let planned: PlannedWebsite = planTheWebsite(
            arguments, course: located.course, sectionNumber: located.sectionNumber, into: step
        )
        let schedule: ScheduledPublishOutcome
        do {
            schedule = try await makeTheRolloverStep(step, planned)
        } catch {
            return refusedWhenTheRolloverStopped(
                error, what: .other("the section's record and website"), course: located.course,
                sectionNumber: located.sectionNumber, pages: []
            )
        }
        // The front page an earlier change made in this window left behind
        // (#1175): tried once the step is made and before it is recorded, so
        // it joins that earlier change, as an assistant's rollover does.
        var triedAgain: FrontPageStillShows.TriedAgain = .nothingToChange
        if classLeftOnTheFrontPage(forSection: located.sectionNumber, in: located.course) != nil {
            triedAgain = await changeTheFrontPageOnly(
                after: .rolledOver(course: located.course.displayCode),
                forSection: located.sectionNumber, in: located.course
            )
        }
        let settled: (said: String, files: [AssistSavedFile]) = finishTheWebsite(
            planned, course: located.course, sectionNumber: located.sectionNumber,
            recordsItsOwnChange: false, schedule: schedule
        )
        for file in settled.files {
            files.append(file)
        }
        if !files.isEmpty {
            history.record(AssistChange(
                whatHappened: AssistToolRunner.menuRolloverChange,
                courseCode: located.course.code,
                sectionNumber: located.sectionNumber,
                rebuildsThePreview: false,
                files: files
            ))
        }
        var said: String = already
        if !settled.said.isEmpty {
            said += "\n\n" + settled.said
        }
        let done: AssistToolOutcome = AssistToolOutcome.wrote(said, detail: said)
        if let behind = triedAgain.stillBehind {
            return saying(behind, after: done)
        }
        return done
    }

    /// Classes ▸ Roll Over… for an outside assistant, which brings the new
    /// year's timetable with it (#1244): the rollover `re_date_classes` makes,
    /// onto a new website, and nothing beside it. An assistant that calls this
    /// has chosen the new website already; the tool's description says so.
    private func rollOverSection(_ arguments: [String: Any]) async -> AssistToolOutcome {
        var rolling: [String: Any] = arguments
        rolling["rollover"] = "yes"
        rolling["website"] = "new"
        let planned: Result<PlannedReDate, Error> = await reDatePlan(rolling, needsATimetable: true)
        var closing: String = "\n\n" + AssistToolRunner.nothingWasHiddenByTheRollover
        if case .success(let asked) = planned, !asked.plan.worthLookingAt.isEmpty {
            closing += "\n\nWorth looking at:"
            for problem in asked.plan.worthLookingAt {
                closing += "\n  • " + problem
            }
        }
        return await carryOutTheReDate(rolling, planned: planned, closing: closing)
    }

    static let nothingWasHiddenByTheRollover: String =
        "Nothing was hidden. Preview the section and check the dates and structure look right, "
        + "then decide what students should see."

    /// Carry it out, then put the preview back.
    private func reDateClasses(_ arguments: [String: Any]) async -> AssistToolOutcome {
        return await carryOutTheReDate(arguments, planned: await reDatePlan(arguments))
    }

    /// The re-date or the rollover that was planned. `closing` ends what the
    /// model reads of one that went ahead, above only the front page's line.
    private func carryOutTheReDate(
        _ arguments: [String: Any], planned plannedReDate: Result<PlannedReDate, Error>, closing: String = ""
    ) async -> AssistToolOutcome {
        switch plannedReDate {
        case .failure(let problem):
            askForTheTimetableIfReDatingNeedsIt(problem, arguments)
            return AssistToolOutcome.refused(
                problem.localizedDescription,
                showingTheTeacher: refusalForTheTeacher(problem, course: text("course", in: arguments))
            )
        case .success(let asked):
            if let refused = refusedForItsCustomDomain(arguments, asked.located) {
                return refused
            }
            if asked.plan.changesNothing && surface == .menu && isARollover(arguments) {
                return await menuRolloverWithTheDatesAlreadyRight(
                    arguments, located: asked.located,
                    already: AssistWording.everyPageIsAlreadyOnItsDay(
                        course: asked.located.course.code, section: asked.located.sectionNumber
                    )
                )
            }
            if asked.plan.changesNothing {
                let already: String = AssistWording.everyPageIsAlreadyOnItsDay(
                    course: asked.located.course.code, section: asked.located.sectionNumber
                )
                // The website is settled HERE TOO, and this is the SECOND TURN
                // of the whole conversation. A teacher answers the website
                // question by saying one of the two sentences, which comes back
                // through this same tool — and by then the pages are already on
                // their dates, so the plan changes nothing. Returning early on
                // that made the answer a no-op: the reply talked about dates,
                // never mentioned the website, and left the section pinned to
                // last year's. An offer that looks like it worked is worse than
                // no offer at all.
                var said: String = already
                // The record and the website are ONE step (#899 U3b), made
                // before either is said or recorded.
                let step: JournaledStep = rolloverStep(
                    for: asked.located.course, sectionNumber: asked.located.sectionNumber
                )
                // The record is set aside on a rollover that moved no page,
                // too (#379): the year still turned over.
                var released: [AssistSavedFile] = []
                if isARollover(arguments) {
                    released = PublishedPagesRecord.release(
                        courseDirectory: asked.located.course.directoryURL,
                        section: asked.located.sectionNumber, into: step
                    )
                }
                let planned: PlannedWebsite = planTheWebsite(
                    arguments, course: asked.located.course,
                    sectionNumber: asked.located.sectionNumber, into: step
                )
                let schedule: ScheduledPublishOutcome
                do {
                    schedule = try await makeTheRolloverStep(step, planned)
                } catch {
                    return AssistToolOutcome.refused(saidWhenTheRolloverStopped(
                        error, what: "the section's record and website", course: asked.located.course,
                        sectionNumber: asked.located.sectionNumber
                    ))
                }
                // The front page an earlier change of this conversation left
                // behind (#1175) is tried once nothing can stop this any more,
                // and before a change is recorded, so it joins that earlier
                // one. "Already" is said only when nothing was left to change.
                var triedAgain: FrontPageStillShows.TriedAgain = .nothingToChange
                if classLeftOnTheFrontPage(
                    forSection: asked.located.sectionNumber, in: asked.located.course
                ) != nil {
                    triedAgain = await changeTheFrontPageOnly(
                        after: AssistToolRunner.reDateForTheFrontPage(
                            isARollover: isARollover(arguments), in: asked.located.course
                        ),
                        forSection: asked.located.sectionNumber, in: asked.located.course
                    )
                }
                if isARollover(arguments) {
                    if !released.isEmpty {
                        history.record(AssistChange(
                            whatHappened: "set aside the old record of published pages",
                            courseCode: asked.located.course.code,
                            sectionNumber: asked.located.sectionNumber,
                            rebuildsThePreview: false,
                            files: released
                        ))
                    }
                }
                let aboutTheWebsite: String = finishTheWebsite(
                    planned, course: asked.located.course, sectionNumber: asked.located.sectionNumber,
                    recordsItsOwnChange: true, schedule: schedule
                ).said
                // Into the SUMMARY, which is what a teacher reads. `detail` is
                // shown only behind a "Show me" disclosure, and only when the
                // outcome carries a `teacherDetail` — which `wrote` does not.
                // Putting the question there made the whole feature invisible
                // in the app and left it working over MCP alone.
                var detail: String = already
                var websiteForTheTeacher: String = ""
                if aboutTheWebsite.isEmpty == false {
                    websiteForTheTeacher = AssistToolRunner.aboutTheWebsiteForTheTeacher(
                        aboutTheWebsite, planned: planned, noun: asked.located.course.configuration.classNoun
                    )
                    detail += "\n\n" + aboutTheWebsite
                    said += "\n\n" + websiteForTheTeacher
                }
                detail += closing
                switch triedAgain {
                case .nothingToChange:
                    return AssistToolOutcome.wrote(said, detail: detail)
                case .nowShows(let className):
                    return AssistToolRunner.saying(
                        FrontPageStillShows.Wording.nowShows(class: className),
                        afterTheWebsite: websiteForTheTeacher, forTheModel: aboutTheWebsite + closing
                    )
                case .behind(let behind):
                    if surface == .menu {
                        return saying(behind, after: AssistToolOutcome.wrote(said, detail: detail))
                    }
                    return AssistToolRunner.saying(
                        toldToAnAssistant(behind), afterTheWebsite: websiteForTheTeacher, forTheModel: aboutTheWebsite + closing
                    )
                }
            }

            let backedUp: Bool = await backUpOnceForThisConversation(
                asked.located.course, forSection: asked.located.sectionNumber
            )
            // Roll Over runs here too, and has its own ending.
            if !backedUp {
                return refusedWithoutABackup(
                    asked.located.course, notDone: isARollover(arguments) ? .nothingChanged : .noDatesChanged
                )
            }
            _ = await stopThePreviewBeforeWriting(
                for: asked.located.course, sectionNumber: asked.located.sectionNumber
            )

            var change: AssistChange
            var leftAlone: [String] = []
            var classesReDated: Int = 0
            var pagesTheyUseReDated: Int = 0
            // A rollover is ONE step (#899 U3b; #897 piece B, seam 3): the
            // re-dated pages, the record set aside, and from either surface
            // the website's markers and any deploy set for later, planned
            // into one `JournaledStep` and made together, or not at all,
            // before anything is said or recorded. An ordinary re-date
            // makes its own step, as U3a has it.
            let rolling: Bool = isARollover(arguments)
            let step: JournaledStep? = rolling
                ? rolloverStep(for: asked.located.course, sectionNumber: asked.located.sectionNumber)
                : nil
            var released: [AssistSavedFile] = []
            var planned: PlannedWebsite = PlannedWebsite()
            var schedule: ScheduledPublishOutcome = .noneWasSet
            var frontPage: SectionIndexPointer.Following = .nothingToChange
            do {
                let applied: (
                    change: AssistChange, leftAlone: [String], classesReDated: Int, pagesTheyUseReDated: Int,
                    frontPage: SectionIndexPointer.Following
                ) = try await SectionReDatePlanner.apply(
                    asked.plan, forSection: asked.located.sectionNumber, in: asked.located.course,
                    by: undoMaker(rolling ? "rollOver" : "reDateClasses"),
                    into: step
                )
                change = applied.change
                leftAlone = applied.leftAlone
                classesReDated = applied.classesReDated
                pagesTheyUseReDated = applied.pagesTheyUseReDated
                frontPage = applied.frontPage
                if let step {
                    // A rollover sets aside the section's published-pages
                    // record (#379, plan review finding 12): a new year's
                    // site has published nothing yet. Whichever website
                    // answer is given, and inside the rollover's own change,
                    // so taking the rollover back brings it back.
                    released = PublishedPagesRecord.release(
                        courseDirectory: asked.located.course.directoryURL,
                        section: asked.located.sectionNumber, into: step
                    )
                    planned = planTheWebsite(
                        arguments, course: asked.located.course,
                        sectionNumber: asked.located.sectionNumber, into: step
                    )
                    try SectionReDatePlanner.writeDownTheDates(of: asked.plan, into: step)
                    schedule = try await makeTheRolloverStep(step, planned)
                }
            } catch let stopped as SectionReDatePlanner.StoppedAfterWriting {
                // Pages before the one that failed ARE re-dated, and the undo
                // entry is abandoned (#531, ruling M3): said as part way, with
                // the pages written named, and counted as a write.
                writesWithNoNewUndoEntry += 1
                let dates: AssistWording.PartWayWhat = .theSectionsClassDates
                let said: String = publishStoppedPartWay(
                    what: dates.said(noun: .class),
                    problem: stopped.localizedDescription,
                    sectionNumber: asked.located.sectionNumber
                ) + "\n\nThe pages already re-dated:\n" + listing(stopped.written)
                return AssistToolOutcome.refused(
                    said, showingTheTeacher: dates.inTheCoursesWords(said, noun: asked.located.course.configuration.classNoun)
                )
            } catch {
                if !rolling {
                    return refusedWhenTheSaveStopped(
                        error, change: .reDated(section: asked.located.sectionNumber), course: asked.located.course,
                        what: .theSectionsClassDates, sectionNumber: asked.located.sectionNumber
                    )
                }
                return refusedWhenTheRolloverStopped(
                    error, what: .theSectionsClassDates, course: asked.located.course,
                    sectionNumber: asked.located.sectionNumber, pages: asked.plan.moves
                )
            }
            if rolling {
                // The front page follows the step, once it is made, as the
                // re-date's own step repoints it (`SectionReDatePlanner.apply`),
                // and today's undo holds it in the same place among the files.
                var files: [AssistSavedFile] = change.files
                frontPage = SectionIndexPointer.repointIndex(
                    forSection: asked.located.sectionNumber, in: asked.located.course
                )
                if let repointed = frontPage.savedFile {
                    files.append(repointed)
                }
                for file in released {
                    files.append(file)
                }
                change = AssistChange(
                    whatHappened: change.whatHappened, whatHappenedForTheTeacher: change.whatHappenedForTheTeacher,
                    courseCode: change.courseCode,
                    sectionNumber: change.sectionNumber, rebuildsThePreview: change.rebuildsThePreview,
                    files: files, appliesToTheWholeCourse: change.appliesToTheWholeCourse, kind: change.kind
                )
            }
            rememberHowTheFrontPageFollowed(
                frontPage, forSection: asked.located.sectionNumber, in: asked.located.course
            )
            SectionProblems.shared.noteThePagesChanged()
            // From the menu, the website is settled HERE, before the preview
            // is rebuilt, and its markers join the same change (#897 piece B,
            // the plan review's amendment 10): one entry, which Undo Last
            // Change takes back whole. The window keeps its two, its second
            // recorded just after the first (below).
            var settledFromTheMenu: String? = nil
            if surface == .menu && rolling {
                let settled: (said: String, files: [AssistSavedFile]) = finishTheWebsite(
                    planned, course: asked.located.course, sectionNumber: asked.located.sectionNumber,
                    recordsItsOwnChange: false, schedule: schedule
                )
                var files: [AssistSavedFile] = change.files
                for file in settled.files {
                    files.append(file)
                }
                change = AssistChange(
                    whatHappened: AssistToolRunner.menuRolloverChange, courseCode: change.courseCode,
                    sectionNumber: change.sectionNumber, rebuildsThePreview: change.rebuildsThePreview,
                    files: files, appliesToTheWholeCourse: change.appliesToTheWholeCourse, kind: change.kind
                )
                settledFromTheMenu = settled.said
            }
            history.record(change)
            // The window's website, its own entry after the re-date's as
            // before; its markers were moved with the step above, before
            // the preview is rebuilt (the one step cannot be split around it).
            var settledInTheWindow: String = ""
            if surface != .menu && rolling {
                settledInTheWindow = finishTheWebsite(
                    planned, course: asked.located.course, sectionNumber: asked.located.sectionNumber,
                    recordsItsOwnChange: true, schedule: schedule
                ).said
            }

            // The model's copy says "class" whatever the course calls them;
            // only the line the teacher reads takes the course's noun (#267).
            // Both counts are what was WRITTEN, each from its own kind (#343):
            // never one subtracted from the other.
            let summary: String = AssistToolRunner.sayingWhatWasReDated(
                classes: classesReDated, pagesTheyUse: pagesTheyUseReDated, noun: .class,
                course: asked.located.course.code, section: asked.located.sectionNumber,
                anyDeclined: !leftAlone.isEmpty
            )
            let teacherSummary: String = AssistToolRunner.sayingWhatWasReDated(
                classes: classesReDated, pagesTheyUse: pagesTheyUseReDated,
                noun: asked.located.course.configuration.classNoun,
                course: asked.located.course.code, section: asked.located.sectionNumber,
                anyDeclined: !leftAlone.isEmpty
            )
            var detail: String = summary
            detail += "\n\n" + AssistToolRunner.backedUpNote
            detail += "\n\n" + (await bringThePreviewUpToDate(
                for: asked.located.course, sectionNumber: asked.located.sectionNumber
            ))
            detail += "\n\n" + AssistWording.reDatingPublishedNothing
            let aboutTheWebsite: String = settledFromTheMenu ?? settledInTheWindow
            // The website goes in the SUMMARY beside the count of what moved:
            // it is the part a teacher has to answer, and `detail` is not shown
            // to them at all for a write.
            var said: String = teacherSummary
            // Pages the re-date could not date, named — and counted nowhere
            // above, since the counts are of dates written (#186, #343).
            if !leftAlone.isEmpty {
                let declined: String = AssistPublishPlan.sayingPagesWhoseNewDateCouldNotBeSet(
                    named: leftAlone, fromTheMenu: surface == .menu
                )
                said += said.isEmpty ? declined : " " + declined
                detail += "\n\n" + declined
                AssistToolRunner.notePagesLeftAsTheyWere(
                    leftAlone.count, act: ActivityTrail.reDatingAct(noun: asked.located.course.configuration.classNoun),
                    course: asked.located.course.code, section: asked.located.sectionNumber
                )
            }
            if aboutTheWebsite.isEmpty == false {
                said += "\n\n" + AssistToolRunner.aboutTheWebsiteForTheTeacher(
                    aboutTheWebsite, planned: planned, noun: asked.located.course.configuration.classNoun
                )
                detail += "\n\n" + aboutTheWebsite
            }
            detail += closing
            // Last, over or under what became of the website, never in its
            // place (#1175, ruling 223.4).
            return saying(
                FrontPageStillShows.from(
                    frontPage,
                    change: AssistToolRunner.reDateForTheFrontPage(isARollover: rolling, in: asked.located.course),
                    course: asked.located.course, sectionNumber: asked.located.sectionNumber
                ),
                after: AssistToolOutcome.wrote(said, detail: detail)
            )
        }
    }

    /// What became of the website, if anything did, then the front page: the
    /// whole answer where the dates were right already.
    private static func saying(
        _ aboutTheFrontPage: String, afterTheWebsite website: String, forTheModel websiteForTheModel: String
    ) -> AssistToolOutcome {
        if website.isEmpty {
            return AssistToolOutcome.wrote(aboutTheFrontPage, detail: aboutTheFrontPage)
        }
        return AssistToolOutcome.wrote(
            website + "\n\n" + aboutTheFrontPage, detail: websiteForTheModel + "\n\n" + aboutTheFrontPage
        )
    }

    /// Roll Over goes through the re-date's own path: which of the two the
    /// front page did not follow.
    private static func reDateForTheFrontPage(isARollover: Bool, in course: Course) -> FrontPageStillShows.Change {
        if isARollover {
            return .rolledOver(course: course.displayCode)
        }
        return .reDated(noun: course.configuration.classNoun)
    }

    /// The line a teacher reads after a re-date (#343). When every class was
    /// already on its day and only what they use moved, "Re-dated 0 classes"
    /// would read as nothing happening, so that case has its own sentence.
    ///
    /// **When no date at all was written** — a plan whose only moves hid an
    /// overflow class already on the last day, or were declined (#186) — the
    /// reply is the same sentence a plan that changes nothing gets,
    /// `AssistWording.everyPageIsAlreadyOnItsDay`, never "only the 0 pages"
    /// (the implementation review's F4). Except when a page was DECLINED: it
    /// is not on its day, so saying every page is would be the same kind of
    /// untruth #343 fixes; the reply is then the declined sentence alone
    /// (empty here, and the caller adds it).
    static func sayingWhatWasReDated(
        classes: Int, pagesTheyUse: Int, noun: ClassNoun,
        course: String, section: Int, anyDeclined: Bool
    ) -> String {
        if classes == 0 && pagesTheyUse == 0 {
            if anyDeclined {
                return ""
            }
            return AssistWording.everyPageIsAlreadyOnItsDay(course: course, section: section)
        }
        if classes == 0 {
            return AssistWording.reDatedOnlyPagesTheyUse(pagesTheyUse: pagesTheyUse, noun: noun)
        }
        return AssistWording.reDated(count: classes, pagesTheyUse: pagesTheyUse, noun: noun)
    }

    /// The whole question, in ONE place, because it is said from two.
    ///
    /// **Both halves or neither.** The question on its own would leave a
    /// teacher who ignores it believing the website was dealt with, and the
    /// two sentences that answer it are the only strings the matcher accepts —
    /// so a copy that drifts from `AssistCardCommand` invites a sentence the
    /// app then fails to understand. It is said by the write path, and — since
    /// issue #120 — by the plan twin as well, on the turn where the dates are
    /// already right and there is nothing to propose. Windows keeps the same
    /// single home, `AskingWhichWebsite()`.
    ///
    /// A club's teacher is asked about the new club (ruling 201); the model's
    /// copy is the ordinary one (#267).
    private static func askingWhichWebsite(noun: ClassNoun = .class) -> String {
        return AssistWording.rolloverWebsiteQuestion(for: noun) + "\n\n"
            + "Say “\(AssistCardCommand.rollOverOntoANewWebsite)” or "
            + "“\(AssistCardCommand.rollOverKeepingTheSameWebsite)”.\n\n"
            + AssistWording.rolloverWebsiteNotDecided
    }

    /// What a rollover says about the website, as the teacher reads it. Only
    /// the question takes the course's noun; every other sentence is the
    /// model's too.
    private static func aboutTheWebsiteForTheTeacher(
        _ said: String, planned: PlannedWebsite, noun: ClassNoun
    ) -> String {
        if planned.asksWhichWebsite {
            return askingWhichWebsite(noun: noun)
        }
        return said
    }

    /// Whether this call is a rollover at all — the one definition, shared by
    /// the plan twin and the write so they cannot answer it differently.
    ///
    /// **Any `website` at all counts, not only the two words that mean
    /// something.** Over MCP there is no card, so `website` alone has to be
    /// enough — and a model asked to say which website a teacher chose will
    /// sooner or later send "a new one" rather than "new". Reading only the
    /// two recognised words made that an ORDINARY re-date: no question, no
    /// error, and no mention of the website, on the one call that was plainly
    /// about the website. Treating any value as a rollover sends the question
    /// back instead, which is the answer a caller can act on. An ordinary
    /// re-date sets neither key and is untouched, which is what keeps a
    /// mid-semester snow day from ever being asked about abandoning the
    /// address students are reading right now.
    private func isARollover(_ arguments: [String: Any]) -> Bool {
        if text("rollover", in: arguments).lowercased() == "yes" {
            return true
        }
        // Only a STRING counts as an answer, and that is not fussiness: `text`
        // renders a number too, so a JSON `false` or `0` — an ordinary way for
        // a caller to spell "no website answer" — arrives here as "0", which
        // is not empty. Reading that as a rollover would ask a teacher
        // re-dating after a snow day whether to abandon the address their
        // students are reading right now, which is the one thing this must
        // never do. The schema says a string; anything else is not an answer.
        guard let answer = arguments["website"] as? String else {
            return false
        }
        // **What this costs, kept rather than fixed.** A model told to leave
        // the key out will sometimes send a PLACEHOLDER instead — "none",
        // "n/a" — which counts here, so an ordinary re-date picks up a website
        // question it should never have been asked, and reads two sentences
        // that are untrue of a mid-semester section. Nothing on disk changes.
        // The rule is still worth more: a real answer nobody recognised, read
        // silently as an ordinary re-date, changes the WRONG THING quietly,
        // which is the failure that has actually happened. The schema names
        // the consequence to narrow it, and only Claude Code can put free text
        // here, where a person reads every step. Windows has the identical
        // property from the identical rule; a narrower list of words nobody
        // means would drift apart on the two platforms within a release.
        return answer.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false
    }

    /// What settling the website PLANNED into a rollover's step (#899 U3b):
    /// nothing is written, said or left on the trail until the step is made
    /// (`finishTheWebsite`), so a refused step leaves no sentence that is
    /// untrue of the disk.
    struct PlannedWebsite {

        // MARK: - Stored properties

        /// What is said when nothing of the website is in the step: empty
        /// for an ordinary re-date, the question, the website kept, or a
        /// section that was not on one.
        var said: String = ""

        /// Whether `said` is the question which website, which a club's
        /// teacher reads in the club's words (ruling 201).
        var asksWhichWebsite: Bool = false

        /// The trail line for that case, written once the step is made.
        var note: (event: ActivityTrail.Event, line: String)? = nil

        /// The markers planned into the step, when the section was cut
        /// loose from a website.
        var release: DeployCommand.SiteRelease? = nil

        /// Why the rollover is refused before its step is made: the legacy
        /// Netlify marker could not be brought into the working folder
        /// (`DeployCommand.moveTheLegacyMarkerIn`), so nothing was changed.
        var refusedBeforeTheStep: (any Error)? = nil

        /// The legacy marker brought in from the built output before the
        /// step, put back if the step is then refused.
        var broughtIn: DeployCommand.LegacyMarkerBroughtIn? = nil

        /// The leftovers no deploy reads, set aside in the step when the
        /// section was on no website (`release` is then nil): their halves,
        /// for today's undo.
        var leftoverFiles: [AssistSavedFile] = []

        /// The file that names the next new website (#915), for today's undo.
        var addressFiles: [AssistSavedFile] = []

        /// Whether a short word has already named the next new website, so
        /// nobody is told that Plantoir will ask for the name.
        var isNamedByAWord: Bool = false

        /// What was chosen for each custom domain, and the course's settings
        /// as they are planned with it (#957); nil when nothing changes.
        var domains: [RollOverCustomDomain.Question] = []
        var settings: CourseConfiguration.PlannedWrite? = nil

        /// The deploys set for later planned to be removed, as targets.
        var schedules: [String] = []

        /// A deploy set for later whose files could not be read now, so it
        /// was not removed (said as not turned off).
        var aScheduleCouldNotBeRead: Bool = false
    }

    /// A rollover's ONE step, its deploys set for later reached through the
    /// runner's own launchd (never the real one under the suite).
    func rolloverStep(for course: Course, sectionNumber: Int) -> JournaledStep {
        let step: JournaledStep = JournaledStep(course: course, section: sectionNumber, maker: undoMaker("rollOver"))
        step.places = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: launchControl))
        return step
    }

    /// A rollover's step refused after the legacy marker was brought in
    /// from the built output, and the bring-in could not wholly be put back.
    /// The reply says the section was not rolled over and what stopped it
    /// (`didNotHappen`); where each record is now is Plantoir's own business,
    /// so it goes to the activity record alone (`lineForTheActivityRecord`,
    /// ruling 211.26I).
    struct RolloverStoppedAfterARecordMoved: Error, LocalizedError {

        // MARK: - Stored properties

        /// What the step was refused with, said first.
        let underlyingSaid: String

        /// The legacy marker, as a teacher would find it.
        let legacyName: String

        /// Where its bytes still are, as a teacher would find it, or nil
        /// when it is back in the built output.
        let placeName: String?

        /// Whether that place is the current record's (a deploy reads it
        /// there), or a leftover's (no deploy reads it).
        let isTheCurrentRecord: Bool

        /// The current record no deploy could read, and where it still is,
        /// set aside, as a teacher would find them; nil when it went back.
        let unreadable: (currentName: String, asideName: String)?

        // MARK: - Computed properties

        var errorDescription: String? {
            return underlyingSaid
        }

        /// `rollOverSheet.activityRecord.aRecordStillMoved`: where each
        /// record that could not be put back is now.
        var lineForTheActivityRecord: String {
            var moved: [String] = []
            if let placeName {
                if isTheCurrentRecord {
                    moved.append(RolloverStoppedAfterARecordMoved.recordStillMoved(legacy: legacyName, place: placeName))
                } else {
                    moved.append(RolloverStoppedAfterARecordMoved.leftoverStillMoved(legacy: legacyName, place: placeName))
                }
            }
            if let unreadable {
                moved.append(RolloverStoppedAfterARecordMoved.unreadableStillMoved(current: unreadable.currentName, aside: unreadable.asideName))
            }
            return RolloverStoppedAfterARecordMoved.activityRecordLine(moved: moved.joined(separator: " "))
        }

        // MARK: - Functions

        /// `rollOverSheet.activityRecord.aRecordStillMoved.line`.
        static func activityRecordLine(moved: String) -> String {
            return ActivityTrail.actionMetAnErrorLine(
                action: "Roll Over", step: RollOverLastStep.TrailWords.puttingTheRecordBack,
                about: nil, errorKind: nil, next: moved
            )
        }

        /// `aRecordStillMoved.record`.
        static func recordStillMoved(legacy: String, place: String) -> String {
            return "The website record “\(legacy)” is now at “\(place)”, where a deploy reads it; it names the same website."
        }

        /// `aRecordStillMoved.leftover`.
        static func leftoverStillMoved(legacy: String, place: String) -> String {
            return "The old website record “\(legacy)” is now at “\(place)”, where no deploy reads it."
        }

        /// `aRecordStillMoved.unreadable`.
        static func unreadableStillMoved(current: String, aside: String) -> String {
            return "The website record “\(current)”, which no deploy could read, is now at “\(aside)”, where no deploy reads it either."
        }

        /// `undo.wording.rolloverDidNotHappen` (ruling 217.6).
        static func didNotHappen(course: String, section: String, said: String) -> String {
            return "\(course) Section \(section) was not rolled over, and your pages are as they were. \(said)"
        }

        // MARK: - Initializer

        init(underlying: Error, broughtIn: DeployCommand.LegacyMarkerBroughtIn, stillMoved: DeployCommand.LegacyMarkerNotPutBack) {
            self.underlyingSaid = underlying.localizedDescription
            self.legacyName = broughtIn.legacyName
            if let recordStillAt = stillMoved.recordStillAt {
                self.placeName = DeployCommand.nameForTeacher(recordStillAt)
                self.isTheCurrentRecord = recordStillAt == broughtIn.currentURL
            } else {
                self.placeName = nil
                self.isTheCurrentRecord = false
            }
            if let unreadableStillAt = stillMoved.unreadableStillAt {
                self.unreadable = (
                    currentName: DeployCommand.nameForTeacher(broughtIn.currentURL),
                    asideName: DeployCommand.nameForTeacher(unreadableStillAt)
                )
            } else {
                self.unreadable = nil
            }
        }
    }

    /// What is said when a rollover's step did not go in: as any action's
    /// (`saidWhenTheStepStopped`), except when a record brought in from the
    /// built output could not be put back: "Nothing was changed" would not be
    /// true of it.
    private func saidWhenTheRolloverStopped(_ error: Error, what: String, course: Course, sectionNumber: Int) -> String {
        if error is RolloverStoppedAfterARecordMoved {
            return RolloverStoppedAfterARecordMoved.didNotHappen(
                course: course.displayCode, section: "\(sectionNumber)", said: error.localizedDescription
            )
        }
        // Before the record of published pages: a full disk is said wherever
        // it filled (rulings 222.1 and 222.15).
        if let whatToDo = SaveThatStopped.whatToDoAndAskAgain(error, workingFolder: course.workingFolderURL) {
            return RolloverStoppedAfterARecordMoved.didNotHappen(
                course: course.displayCode, section: "\(sectionNumber)", said: whatToDo
            )
        }
        if PublishedPagesRecord.couldNotBeUpdated(error, section: sectionNumber) {
            return AssistWording.rolloverCouldNotUpdateThePublishedPagesRecord
        }
        return saidWhenTheStepStopped(error, what: what, sectionNumber: sectionNumber)
    }

    /// The refusal of a rollover whose step did not go in: the sentence as
    /// any surface says it, and, for the menu's sheet, what stopped it
    /// (`RollOverLastStep.Stop`). `pages` are those it would have given a new
    /// date, none where no date changes.
    private func refusedWhenTheRolloverStopped(
        _ error: Error, what: AssistWording.PartWayWhat, course: Course, sectionNumber: Int, pages: [ReDatedPage]
    ) -> AssistToolOutcome {
        let said: String = saidWhenTheRolloverStopped(
            error, what: what.said(noun: .class), course: course, sectionNumber: sectionNumber
        )
        return AssistToolOutcome(
            summary: what.inTheCoursesWords(said, noun: course.configuration.classNoun), detail: said, shouldContinue: false,
            rollOverStoppedAt: RollOverLastStep.whatStopped(error, section: sectionNumber, pages: pages)
        )
    }

    /// Makes a rollover's step. A deploy set for later that cannot be
    /// removed is taken out of the step and the rest made without it, said
    /// as not turned off (as before U3b; the failure is reported, never
    /// swallowed). That retry is only ever after a step REFUSED whole
    /// (`JournaledStepError.refused`, nothing changed); a step left part way
    /// (`leftPartWay`) is never tried again, and is thrown for the caller
    /// to say as part way (`saidWhenTheStepStopped`). A legacy marker that
    /// could not be brought in refuses before anything is made. One that
    /// WAS brought in is put back when the step is then refused, so
    /// "Nothing was changed" is true; when it cannot be, the activity record
    /// keeps what moved (`RolloverStoppedAfterARecordMoved`). A step left part way or
    /// stopped by a kill leaves it where it is: the step's own `before`
    /// names it there, and recovery settles the step from that.
    func makeTheRolloverStep(_ step: JournaledStep, _ planned: PlannedWebsite) async throws -> ScheduledPublishOutcome {
        var outcome: ScheduledPublishOutcome = .noneWasSet
        if !planned.schedules.isEmpty {
            outcome = .turnedOff
        }
        if planned.aScheduleCouldNotBeRead {
            outcome = .couldNotTurnOff
        }
        if let refusal = planned.refusedBeforeTheStep {
            throw refusal
        }
        var tries: Int = 0
        while true {
            tries += 1
            do {
                try await step.makeTryingAgain()
                return outcome
            } catch JournaledStepError.refused(.couldNotWrite(let path, _, _), _)
                where path.hasPrefix(UndoOp.scheduledDeployFamily + ":") && tries <= planned.schedules.count {
                step.forgetExternal(path)
                outcome = .couldNotTurnOff
            } catch JournaledStepError.leftPartWay(let refusal, let fileName, let kept) {
                throw JournaledStepError.leftPartWay(refusal, fileName: fileName, keptOriginals: kept)
            } catch JournaledStepError.stoppedByATest {
                throw JournaledStepError.stoppedByATest
            } catch {
                guard let broughtIn = planned.broughtIn else {
                    throw error
                }
                guard let stillMoved = broughtIn.putBack() else {
                    throw error
                }
                let stopped: RolloverStoppedAfterARecordMoved = RolloverStoppedAfterARecordMoved(
                    underlying: error, broughtIn: broughtIn, stillMoved: stillMoved
                )
                ActivityTrail.note(
                    .actionMetAnError, stopped.lineForTheActivityRecord,
                    course: step.courseCode ?? "", section: step.section ?? 0
                )
                throw stopped
            }
        }
    }

    /// What a rollover will say about the website, and what it will do about
    /// it, PLANNED into the step.
    ///
    /// Says nothing for an ORDINARY re-date, which is three of the four
    /// phrasings that reach this tool — a snow day, a timetable that
    /// shifted. Those must never be asked about websites: answering "a new
    /// website" to a mid-semester re-date abandons the address students are
    /// reading right now. Only the rollover carries `rollover`.
    ///
    /// **The question is answered by SAYING one of two things, not by a sheet,
    /// and that is the whole design.** A sheet cannot appear for a request
    /// arriving over MCP — and `AssistToolSurface` actively tells a Claude Code
    /// session that "roll this section over to a new year" means this tool — so
    /// a sheet would leave that path silently pinned to last year's site while
    /// the write had already happened. Answering in words works identically in
    /// both clients, and the reply always states which of the two happened, so
    /// a question nobody answers is visible rather than silent.
    ///
    /// Section ▸ Roll Over… reads its own sentences where the
    /// window's speak as a conversation or say "website" of a folder (the
    /// plan review's amendments 12 and 13).
    func planTheWebsite(
        _ arguments: [String: Any],
        course: Course,
        sectionNumber: Int,
        into step: JournaledStep
    ) -> PlannedWebsite {
        var planned: PlannedWebsite = PlannedWebsite()
        let fromTheMenu: Bool = surface == .menu
        // Either the app's card phrasing said so, or a caller answered the
        // question outright. Over MCP there is no card, so `website` alone has
        // to be enough — otherwise the one surface that cannot show a sheet
        // also cannot roll a section over, which is the hole this design was
        // supposed to close.
        guard isARollover(arguments) else {
            return planned
        }
        let answer: String = websiteAnswer(arguments, Located(course: course, sectionNumber: sectionNumber))
        if answer == "same" {
            // Read before the step sets any record aside.
            let noWebsite = fromTheMenu ? nil : noWebsiteToKeep(course, sectionNumber: sectionNumber)
            planTheHostsNotInUseAside(course: course, sectionNumber: sectionNumber, into: step, planned: &planned)
            planAWordOffAHostNotInUseAway(
                located: Located(course: course, sectionNumber: sectionNumber), into: step, planned: &planned
            )
            if let noWebsite {
                planned.said = noWebsite.said
                planned.note = (event: noWebsite.event, line: noWebsite.line)
                return planned
            }
            if fromTheMenu {
                let kept: (said: String, line: String) = AssistToolRunner.menuSaysTheWebsiteIsKept(
                    course: course
                )
                planned.said = kept.said
                planned.note = (event: .sectionKeptItsWebsiteOnRollover, line: kept.line)
                return planned
            }
            planned.said = AssistWording.rolloverKeptTheSameWebsite
            planned.note = (event: .sectionKeptItsWebsiteOnRollover, line: RollOverLastStep.TrailWords.keptTheWebsite)
            return planned
        }
        guard answer == "new" else {
            // Asked, and NOT acted on.
            planned.said = AssistToolRunner.askingWhichWebsite()
            planned.asksWhichWebsite = true
            return planned
        }

        let located: Located = Located(course: course, sectionNumber: sectionNumber)
        if let asking = askingForAWord(arguments, located) {
            // Asked, and NOT acted on.
            planned.said = asking
            return planned
        }
        planTheAddress(wordOfTheRollover(arguments, located), located: located, into: step, planned: &planned)

        // Worked out before the records are set aside: afterwards the section
        // is on no website, and nothing would be asked about.
        if case .settled(let domains) = domainsOfTheRollover(arguments, located) {
            planned.domains = domains
        }
        let release: DeployCommand.SiteRelease
        do {
            let plannedRelease: DeployCommand.PlannedRelease = try DeployCommand.planSiteRelease(
                forSection: sectionNumber, in: course, into: step
            )
            release = plannedRelease.release
            planned.broughtIn = plannedRelease.broughtIn
        } catch {
            planned.refusedBeforeTheStep = error
            return planned
        }
        guard release.releasedAnything else {
            // Leftovers alone (a record no deploy reads) are not a website
            // the section was on: the true words are "had no website yet"
            // (the review of U3b's fixes, LOW 4).
            planned.leftoverFiles = release.savedFiles
            // Still pinned is NOT the same as never published, and telling a
            // teacher the wrong one of those is telling them the opposite of
            // the truth about the only fact this feature turns on.
            if release.somethingIsStillPinned || release.aRecordCouldNotBeRead {
                planned.said = couldNotStartANewWebsite(release, fromTheMenu: fromTheMenu)
                return planned
            }
            // From the menu the line says what is true of a course that also
            // deploys to a folder, or whose website a rollover set aside
            // before (the implementation review's M1); the window's is as it was.
            // They are true from an assistant too once a word has named the
            // next website.
            let saysTheMenusWords: Bool = fromTheMenu || planned.isNamedByAWord
            planned.note = (
                event: .sectionStartedANewWebsiteOnRollover,
                line: (saysTheMenusWords
                    ? "rolled the section over onto a new website — it was not on a website at the moment"
                    : "rolled the section over onto a new website — it had not been deployed anywhere yet")
                    + AssistToolRunner.wordForTheTrail(planned) + AssistToolRunner.domainsForTheTrail(planned.domains)
            )
            planned.said = saysTheMenusWords
                ? AssistWording.menuRollOverNotDeployedYet : AssistWording.rolloverHadNoWebsiteYet
            planTheDomains(course: course, sectionNumber: sectionNumber, into: step, planned: &planned)
            return planned
        }
        planned.release = release
        planTheDomains(course: course, sectionNumber: sectionNumber, into: step, planned: &planned)
        planScheduledPublishesOff(course: course, sectionNumber: sectionNumber, into: step, planned: &planned)
        return planned
    }

    /// The name the next new website gets on Cloudflare and on GitHub Pages
    /// (#669), planned into the rollover's step (#915): the chosen word's, or
    /// none, a word from an earlier rollover then going, unless it is still
    /// waiting to be used.
    private func planTheAddress(
        _ word: WordOfARollover, located: Located, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        var chosen: RollOverAddressWord.Question?
        if case .settled(let question?) = word {
            planned.isNamedByAWord = true
            chosen = question
        }
        let needed: RollOverAddressWord.Question? = RollOverFromTheMenu.wordQuestion(
            forSection: located.sectionNumber, in: located.course, today: today
        )
        for destinationType in RollOverAddressWord.destinationTypes {
            let url: URL = RollOverAddressWord.waitingURL(
                forSection: located.sectionNumber, in: located.course.directoryURL, destinationType: destinationType
            )
            let before: String? = try? String(contentsOf: url, encoding: .utf8)
            if let chosen, let name = chosen.name(on: destinationType) {
                let after: String = RollOverAddressWord.waitingText(word: chosen.word, name: name)
                if before != after {
                    step.write(after, to: url)
                    planned.addressFiles.append(AssistSavedFile(fileURL: url, before: before, after: after))
                }
                continue
            }
            if needed?.name(on: destinationType) == nil {
                planTheWaitingNameAway(at: url, holding: before, into: step, planned: &planned)
            }
        }
    }

    /// Off Cloudflare, the name goes when the address is kept too: its record
    /// is set aside, and a deploy to Cloudflare added back in a later year
    /// would otherwise go on with the old website by this name. So for GitHub
    /// Pages (#669).
    private func planAWordOffAHostNotInUseAway(
        located: Located, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        var typesInUse: [String] = []
        for destination in located.course.configuration.allDeployDestinations {
            typesInUse.append(destination.type)
        }
        for destinationType in RollOverAddressWord.destinationTypes where !typesInUse.contains(destinationType) {
            let url: URL = RollOverAddressWord.waitingURL(
                forSection: located.sectionNumber, in: located.course.directoryURL, destinationType: destinationType
            )
            planTheWaitingNameAway(
                at: url, holding: try? String(contentsOf: url, encoding: .utf8), into: step, planned: &planned
            )
        }
    }

    private func planTheWaitingNameAway(
        at url: URL, holding before: String?, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        guard let before else {
            return
        }
        step.remove(url)
        planned.addressFiles.append(AssistSavedFile(fileURL: url, before: before, after: nil))
    }

    /// The teacher's choice for each custom domain, planned into the
    /// rollover's step (#957). Settings that cannot be read stop the
    /// rollover: the choice is never dropped in silence.
    private func planTheDomains(
        course: Course, sectionNumber: Int, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        var somethingChanges: Bool = false
        for domain in planned.domains where domain.choice != .keep {
            somethingChanges = true
        }
        if !somethingChanges {
            return
        }
        let answers: [RollOverCustomDomain.Question] = planned.domains
        do {
            planned.settings = try course.configuration.planRecordOnDisk({ values in
                return RollOverCustomDomain.carryingOut(answers, forSection: sectionNumber, in: values)
            }, at: course.configFileURL, into: step)
        } catch {
            planned.refusedBeforeTheStep = error
        }
    }

    /// A rollover that keeps the website still sets aside the section's
    /// record of any host the course no longer deploys to (#960), so a
    /// deploy to that host, added back, does not go on with last year's
    /// website from its record.
    /// Kept for today's undo as the leftovers no deploy reads are.
    private func planTheHostsNotInUseAside(
        course: Course, sectionNumber: Int, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        do {
            let setAside: DeployCommand.PlannedRelease = try DeployCommand.planSiteRelease(
                forSection: sectionNumber, in: course, onlyHostsNotInUse: true, into: step
            )
            planned.leftoverFiles = setAside.release.savedFiles
            planned.broughtIn = setAside.broughtIn
        } catch {
            planned.refusedBeforeTheStep = error
        }
    }

    /// Says, records and leaves on the trail what the website part of a
    /// rollover's step did, once the step is MADE. `recordsItsOwnChange` is
    /// true for the window and an outside assistant, exactly as before #897
    /// (their second entry); Section ▸ Roll Over… passes false
    /// and takes the moved markers' halves into the rollover's one change
    /// (the plan review's amendment 10).
    func finishTheWebsite(
        _ planned: PlannedWebsite,
        course: Course,
        sectionNumber: Int,
        recordsItsOwnChange: Bool,
        schedule: ScheduledPublishOutcome
    ) -> (said: String, files: [AssistSavedFile]) {
        if let settings = planned.settings {
            // Every open copy of the settings follows the file.
            course.configuration.finishRecord(settings) { values in
                return RollOverCustomDomain.carryingOut(planned.domains, forSection: sectionNumber, in: values)
            }
        }
        guard let release = planned.release else {
            if let note = planned.note {
                ActivityTrail.note(note.event, note.line, course: course.code, section: sectionNumber)
            }
            if planned.leftoverFiles.isEmpty && planned.addressFiles.isEmpty {
                return (planned.said, [])
            }
            let movedAway: [AssistSavedFile] = AssistToolRunner.onlyTheHalvesMovedAway(planned.leftoverFiles)
                + planned.addressFiles
            if recordsItsOwnChange {
                history.record(AssistChange(
                    whatHappened: planned.isNamedByAWord
                        ? "started a new website for Section \(sectionNumber)"
                        : "set aside old website records no deploy reads for Section \(sectionNumber)",
                    courseCode: course.code,
                    sectionNumber: sectionNumber,
                    rebuildsThePreview: false,
                    files: movedAway
                ))
            }
            return (planned.said, movedAway)
        }
        let fromTheMenu: Bool = surface == .menu
        let movedAway: [AssistSavedFile] = AssistToolRunner.onlyTheHalvesMovedAway(release.savedFiles)
            + planned.addressFiles
        if recordsItsOwnChange {
            history.record(
                AssistChange(
                    whatHappened: "started a new website for Section \(sectionNumber)",
                    courseCode: course.code,
                    sectionNumber: sectionNumber,
                    // Nothing a build reads changed — the pages are untouched and
                    // the website this points at is only consulted when publishing.
                    rebuildsThePreview: false,
                    files: movedAway
                )
            )
        }

        // From the menu the last sentence is true on Cloudflare too, which
        // asks for no name (the Fable sweep's T1), and so it is from an
        // assistant once a word has named the website (#915); otherwise the
        // window's is as it was.
        var said: String = AssistWording.rolloverStartedANewWebsite
        if fromTheMenu || planned.isNamedByAWord {
            said = AssistWording.rolloverStartedANewWebsiteFromTheMenu(
                deploysToAFolder: RollOverFromTheMenu.deploysOnlyToAFolder(course)
            )
        }
        // Some destinations released and others not: say so, rather than
        // letting the success sentence stand for the whole section.
        if release.somethingIsStillPinned || release.aRecordCouldNotBeRead {
            said += "\n\n" + couldNotStartANewWebsite(release, fromTheMenu: fromTheMenu)
        }
        switch schedule {
        case .noneWasSet:
            break
        case .turnedOff:
            said += "\n\n" + AssistWording.rolloverTurnedOffTheScheduledPublish
        case .couldNotTurnOff:
            said += "\n\n" + AssistWording.rolloverCouldNotTurnOffTheScheduledPublish
        }
        ActivityTrail.note(
            .sectionStartedANewWebsiteOnRollover,
            RollOverLastStep.TrailWords.startedANewWebsite(keptAt: release.keptFiles) + AssistToolRunner.wordForTheTrail(planned)
            + AssistToolRunner.domainsForTheTrail(planned.domains),
            course: course.code, section: sectionNumber
        )
        return (said, movedAway)
    }

    /// That a word was chosen, for the trail: why the address is not the
    /// ordinary one.
    private static func wordForTheTrail(_ planned: PlannedWebsite) -> String {
        return planned.isNamedByAWord ? "; a short word in its address" : ""
    }

    /// What was chosen for each custom domain, for the trail: never the
    /// domain itself.
    private static func domainsForTheTrail(_ domains: [RollOverCustomDomain.Question]) -> String {
        var line: String = ""
        for domain in domains {
            line += "; the \(domain.service) custom domain: \(domain.choice.rawValue)"
        }
        return line
    }

    /// A rollover's in-memory change records only the half of each marker's move that
    /// left the marker's own place (`before` the marker, `after` nothing),
    /// never the kept copy's half (the implementation review's I1, measured
    /// there). Undo Last Change puts a marker back only where its place is
    /// still empty and never deletes a kept copy: with both halves recorded,
    /// a deploy between the rollover and the undo wrote a new marker in the
    /// place, the place's half was left alone, and the kept copy's half
    /// matched and was DELETED, so last year's website's only record went.
    /// An undo now leaves the kept copy beside the marker it put back, where
    /// nothing reads it (`releasedMarkerName`). The menu's rollover has done
    /// so since #897; an outside assistant's, whose own undo is still this
    /// list, since #959. The Undo list reverses a move as a pair
    /// (`UndoOpKind.moveApart`).
    static func onlyTheHalvesMovedAway(_ files: [AssistSavedFile]) -> [AssistSavedFile] {
        var movedAway: [AssistSavedFile] = []
        for file in files {
            if file.before != nil && file.after == nil {
                movedAway.append(file)
            }
        }
        return movedAway
    }

    /// What the menu says, and the line it leaves on the trail once the step
    /// is made, when a rollover keeps the section where it deploys: a folder
    /// is a folder (amendment 12, and the implementation review's M1 and
    /// M2), and anything else is the window's own sentence.
    static func menuSaysTheWebsiteIsKept(course: Course) -> (said: String, line: String) {
        if RollOverFromTheMenu.deploysOnlyToAFolder(course) {
            return (
                AssistWording.rolloverDeploysToAFolderFromTheMenu,
                "kept deploying the section to its folder when rolling it over"
            )
        }
        return (AssistWording.rolloverKeptTheSameWebsite, RollOverLastStep.TrailWords.keptTheWebsite)
    }

    /// The sentence for a marker that could not be read or moved: the
    /// window's, or the menu's without the first person (the plan review's
    /// amendment 13).
    private func couldNotStartANewWebsite(_ release: DeployCommand.SiteRelease, fromTheMenu: Bool) -> String {
        return AssistToolRunner.whatTheUnreleasedRecordsSay(release, fromTheMenu: fromTheMenu)
    }

    /// What a rollover says about the records it could not release (#899
    /// night-2): a record that exists but could not be read says it could
    /// not tell (`rolloverCouldNotTell`, Russell's words of 2026-12-12); a
    /// record that was read and could not be moved says a new website could
    /// not be started (`rolloverCouldNotStartANewWebsite`).
    /// When there are both, both are said, the unread one first.
    static func whatTheUnreleasedRecordsSay(_ release: DeployCommand.SiteRelease, fromTheMenu: Bool) -> String {
        var paragraphs: [String] = []
        if release.aRecordCouldNotBeRead {
            if fromTheMenu {
                paragraphs.append(AssistWording.rolloverCouldNotTellFromTheMenu)
            } else {
                paragraphs.append(AssistWording.rolloverCouldNotTell)
            }
        }
        if release.somethingIsStillPinned {
            if fromTheMenu {
                paragraphs.append(AssistWording.rolloverCouldNotStartANewWebsiteFromTheMenu)
            } else {
                paragraphs.append(AssistWording.rolloverCouldNotStartANewWebsite)
            }
        }
        return paragraphs.joined(separator: "\n\n")
    }

    /// Plans the publish that was set to happen on its own OFF, as one
    /// `external` op per job in the rollover's step (#899 U3b; #897 piece B,
    /// seam 2): undoing the rollover registers it again while its moment is
    /// still ahead, and otherwise leaves it off and says so (`UndoOp.standsApart`).
    ///
    /// **Not politeness — the alternative is a website nobody named going
    /// live.** A section cut loose has no agreed website to publish TO, and a
    /// scheduled run has nobody to ask: `runScheduled` re-checks WHETHER IT IS
    /// STILL THE DAY (since 2026-09-20) and nothing else — not what the site is
    /// called — and `deploy.py`'s name prompt returns its DEFAULT when there is
    /// no terminal rather than failing. So the overnight run would create
    /// `<code>-s<n>-<year>-<name>` and publish there, while the address the
    /// teacher's students actually read quietly stopped updating. Renaming a
    /// course turns scheduled publishes off for the same reason and says so.
    ///
    /// **Scoped to THIS working folder since 2026-09-20 (issue #236), and it
    /// was the one cancel path that was not.** It used to ask whether
    /// `plistURL` exists, which was a Mac-wide question: a label was the course
    /// code and the section number and nothing else (until #237). So a teacher holding last
    /// year's working folder and this year's, both with ICS3U section 1, with
    /// the live deploy in last year's, would roll section 1 over in THIS
    /// year's folder and have the OTHER folder's deploy deleted — and be told
    /// it had been turned off. That is the fault #236 exists to close, in the
    /// one place the fix first missed.
    ///
    /// Each job by its OWN label, read off disk (`ScheduledDeploy.agents`),
    /// which for a job set before #237 is not the label rebuilt from the
    /// course. launchd is reached through the runner's `launchControl` (the
    /// step's `places`), never the real `launchctl` under the suite: the
    /// fixture course is ICS3U, which is a course a teacher plausibly has.
    private func planScheduledPublishesOff(
        course: Course, sectionNumber: Int, into step: JournaledStep, planned: inout PlannedWebsite
    ) {
        for agent in scheduledDeploys(of: course, sectionNumber: sectionNumber) {
            let target: String = UndoScheduledDeploys.target(label: agent.label)
            switch step.places.read(target) {
            case .value(let value):
                step.setExternal(target, from: value, to: nil)
                planned.schedules.append(target)
            case .notSet:
                continue
            case .cannotTell:
                // Its files cannot be read now: left as it is, and said as
                // not turned off, which is true.
                planned.aScheduleCouldNotBeRead = true
            }
        }
    }

    /// What became of a publish that was set to happen on its own.
    enum ScheduledPublishOutcome {
        case noneWasSet
        case turnedOff
        case couldNotTurnOff
    }

    /// Sections this conversation has already had the explanation for.
    ///
    /// **Per conversation, not per folder.** Once a divergence — Windows
    /// remembered it on disk, so a teacher was told once ever — and no longer:
    /// they adopted this on 2026-09-09 when "what does publishing mean?"
    /// became a fixed phrasing there too, which made the caller a TEACHER
    /// asking a question rather than a model being reminded, and a file on
    /// disk meant the answer arrived once per working folder for ever. Here it
    /// lasts as long as the runner: one assistant window, or
    /// one `--mcp-stdio` session. The thing being prevented is a session that
    /// re-explains before every action, and a session cannot repeat itself
    /// after it has ended — while a mac session that DOES repeat it a week
    /// later is talking to a teacher who may well have forgotten. Writing a
    /// file to suppress a sentence is a bigger promise than the problem needs.
    private var sectionsToldWhatPublishingMeans: Set<String> = []

    /// What publishing and deploying mean, said once per section.
    private func explainPublishing(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }
        let key: String = "\(located.course.code)/\(located.sectionNumber)"
        if sectionsToldWhatPublishingMeans.contains(key) {
            let already: String = AssistWording.publishingAlreadyExplained(
                course: located.course.code, section: String(located.sectionNumber)
            )
            return AssistToolOutcome.read(already, detail: already)
        }
        sectionsToldWhatPublishingMeans.insert(key)
        return AssistToolOutcome.read(
            AssistWording.whatPublishingMeans,
            detail: AssistWording.whatPublishingMeans,
            showingTheTeacher: AssistWording.whatPublishingMeans
        )
    }

    /// A full copy of one course.
    private func backUpCourse(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let asked: String = text("course", in: arguments)
        // Matched the way every other tool here matches a course code, so a
        // teacher typing "ics3u" reaches the same course either way.
        var found: Course? = nil
        for candidate in coursesAsSavedNow
        where candidate.code.lowercased() == asked.lowercased() && found == nil {
            found = candidate
        }
        guard let course = found else {
            if asked.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                return AssistToolOutcome.couldNotRead(AssistWording.noCourseNamed)
            }
            return AssistToolOutcome.couldNotRead(AssistWording.noSuchCourse(asked, courses: courseCodesHere()))
        }
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return AssistToolOutcome.couldNotRead("No working folder is open.")
        }
        // **Attributed to the ASSISTANT, which takes a `section`.** Left to
        // default it is recorded as the teacher's, so the Backups list says
        // "made by you" about a copy they never made — and, worse, `pruneBackups`
        // skips anything that is not the assistant's, so a session told to back
        // up "before any bulk editing" would write a whole-course zip each time
        // and none of them would ever be cleared. `mostBackupsKept` exists
        // precisely to stop that.
        let section: Int = number("section", in: arguments) ?? 1
        do {
            // Every call a NEW copy, which is what this tool is for — so no
            // sharing with a copy under way, unlike the once-per-conversation
            // one. The same line in the window, and the same trail line.
            let backupURL: URL = try await savingACopy(
                of: course, forSection: section, coursesDirectoryURL: coursesDirectoryURL
            )
            let said: String = AssistWording.backedUpCourse(
                course: course.code, to: backupURL.lastPathComponent
            )
            return AssistToolOutcome.wrote(said, detail: said)
        } catch {
            return AssistToolOutcome.refused(
                "\(course.code) could not be backed up: \(error.localizedDescription)"
            )
        }
    }

    /// What making room part-way through a unit would do.
    private func planMakeRoomForClasses(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch roomPlan(arguments) {
        case .couldNot(let message, let teachersMessage):
            return AssistToolOutcome.couldNotRead(message, showingTheTeacher: teachersMessage ?? message)
        case .planned(let asked):
            // The ENGINE's own description, not a summary of it. It names
            // every rename from → to, the link count, every date move and
            // every problem — which is exactly what this tool's description
            // promises a teacher will be shown, and a hand-rolled count of
            // renames delivered none of it. The more dangerous tool was the
            // one showing less.
            //
            // Written twice: once with "class" for the model, and once in the
            // course's own noun for the card (#267), so a club changes
            // nothing the model is given.
            let noun: ClassNoun = asked.located.course.configuration.classNoun
            // The menu's sheet reads rows (#1151), and never offers a Make
            // Room that would do nothing: no room for the classes is an answer.
            if surface == .menu && asked.plan.changesNothing {
                return AssistToolOutcome.wrote(
                    asked.plan.describe(noun: noun), detail: asked.plan.describe(noun: .class)
                )
            }
            return AssistToolOutcome.planned(
                AssistWording.workedOutMakingRoom,
                plan: AssistToolRunner.makeRoomPlan(asked.plan, noun: .class),
                card: AssistToolRunner.makeRoomPlan(asked.plan, noun: noun, fromTheMenu: surface == .menu),
                reDateTable: surface == .menu ? asked.plan.tabulated(noun: noun) : nil
            )
        }
    }

    /// A make-room plan, in the words a teacher agrees to.
    private static func makeRoomPlan(_ plan: ClassInsertionPlan, noun: ClassNoun, fromTheMenu: Bool = false) -> String {
        var lines: [String] = [plan.describe(noun: noun)]
        lines.append("")
        lines.append("The new pages start hidden, so nothing changes on the site until you publish them.")
        return lines.joined(separator: "\n")
    }

    /// Make the room.
    ///
    /// **The undo caveat is the important half of the reply.** Once other
    /// classes have been renamed, taking this back page by page would leave a
    /// section half-renumbered — worse than not offering an undo at all — so
    /// nothing is recorded on the undo list and the teacher is told the backup
    /// is the way out. That is the same rule the duplicate path already lives
    /// by, said out loud here because this tool moves more pages than anything
    /// else on the surface.
    private func makeRoomForClasses(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch roomPlan(arguments) {
        case .couldNot(let message, let teachersMessage):
            return AssistToolOutcome.couldNotRead(message, showingTheTeacher: teachersMessage ?? message)
        case .planned(let asked):
            // **Said BEFORE anything is written, because the engine reports
            // both of these by returning a plan rather than by throwing.** A
            // plan that adds nothing satisfies `changesNothing`, so `apply`
            // answers "Nothing needed moving." and the `wouldNotFit` throw is
            // never reached — which produced "Made room for 1 class" over a
            // detail saying nothing moved, with the one actionable sentence
            // ("add 3 more class dates and ask again") thrown away.
            if asked.plan.added.isEmpty {
                let why: String = asked.plan.problems.joined(separator: " ")
                if why.isEmpty {
                    return AssistToolOutcome.refused("There is nothing to make room for there.")
                }
                // The teacher reads the course's noun; the model, the class form (#1027).
                let noun: ClassNoun = asked.located.course.configuration.classNoun
                return AssistToolOutcome.refused(
                    why,
                    showingTheTeacher: PlanProblem.sentences(asked.plan.plannedProblems, noun: noun).joined(separator: " ")
                )
            }

            let backedUp: Bool = await backUpOnceForThisConversation(
                asked.located.course, forSection: asked.located.sectionNumber
            )
            if !backedUp {
                return refusedWithoutABackup(asked.located.course, notDone: .nothingMoved)
            }
            // Held again to the plan after the copy (#351's plan/write gap).
            guard case .planned(let again) = roomPlan(arguments),
                  again.plan.description == asked.plan.description else {
                return changedWhileSavingACopy(asked.located)
            }
            let outcome: ClassChangeOutcome
            do {
                outcome = try await ClassInsertionPlanner.apply(
                    asked.plan, in: asked.located.course, by: undoMaker("makeRoomForClasses")
                )
            } catch {
                return refusedWhenTheSaveStopped(
                    error, change: .madeRoom(section: asked.located.sectionNumber), course: asked.located.course,
                    what: .theClassesYouMadeRoomAmong, sectionNumber: asked.located.sectionNumber
                )
            }
            // Written, with no undo entry (#531): counted, so the Section
            // menu's line says "carried out" — but only when a file WAS
            // written (ruling L5): every failed write is carried past.
            if outcome.wroteSomething {
                writesWithNoNewUndoEntry += 1
            }

            var detail: String = outcome.message
            // Keyed on renames OR moves. Gating on renames alone missed the
            // case that hurts most: making room in a short unit renames
            // nothing inside it and re-dates every class of every LATER unit,
            // so a teacher's whole year moved and the reply said nothing about
            // undo at all — while "undo that" answered "nothing to undo".
            if asked.plan.movesAnythingElse {
                detail += "\n\n" + AssistWording.otherClassesMoved
            }
            detail += "\n\n" + AssistToolRunner.backedUpNote
            var said: String = AssistWording.madeRoom(
                count: asked.count, at: asked.plan.positionTitle,
                noun: asked.located.course.configuration.classNoun
            )
            // The Section menu and the assistant's window show only this line,
            // so the pages that could not be dated or finished are said in it,
            // each in its own voice (#457 batch B's review, note 6; ruling
            // 223.11); the model reads them in `detail`.
            if surface == .menu {
                if !outcome.leftUndoneFromTheMenu.isEmpty {
                    said += " " + outcome.leftUndoneFromTheMenu
                }
            } else {
                said += outcome.leftUndoneToFollow()
            }
            return AssistToolOutcome.wrote(said, detail: detail)
        }
    }

    /// A plan, or the sentence saying why there is not one.
    private enum PlannedRoomOutcome {
        case planned(PlannedRoom)
        /// The model's sentence and, when it differs by the course's noun
        /// (#1027), the teacher's.
        case couldNot(String, forTheTeacher: String? = nil)
    }

    private struct PlannedRoom {
        let located: Located
        let plan: ClassInsertionPlan
        let unit: Int
        let atDay: Int
        let count: Int
    }

    /// Read the arguments and plan, or say why not.
    private func roomPlan(_ arguments: [String: Any]) -> PlannedRoomOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .couldNot(refusal(from: found).message)
        }
        let naming: ClassPageNaming = located.course.configuration.classPageNaming
        var unit: Int = 0
        var atDay: Int = 0
        if naming.isNumbered {
            // A numbered course (#267) has one number and no units, but the
            // tool's schema — frozen, because routing was measured against
            // it — still asks for `unit` and `atDay`. Which one a small model
            // fills for "make room at Week 5" is a routing question, so the
            // reading accepts either and refuses the one shape it cannot
            // read: two different numbers.
            guard let position = ClassInsertionPlanner.numberedPosition(
                unit: number("unit", in: arguments), atDay: number("atDay", in: arguments)
            ) else {
                return .couldNot(
                    "Which \(naming.word.lowercased()) should I make room at? Name one, like "
                    + "“\(naming.title(unit: 1, day: 3))”."
                )
            }
            unit = 1
            atDay = position
        } else {
            guard let askedUnit = number("unit", in: arguments) else {
                return .couldNot(
                    "Which \(located.course.configuration.unitWord.lowercased()) should I make room in?"
                )
            }
            guard let askedDay = number("atDay", in: arguments) else {
                return .couldNot(
                    AssistWording.whichDayShouldTheNewClassTake(),
                    forTheTeacher: AssistWording.whichDayShouldTheNewClassTake(
                        noun: located.course.configuration.classNoun
                    )
                )
            }
            unit = askedUnit
            atDay = askedDay
        }
        // One unless asked for more, matching what the teacher means by "make
        // room for a class".
        let count: Int = number("howMany", in: arguments) ?? 1

        do {
            let plan: ClassInsertionPlan = try ClassInsertionPlanner.plan(
                unit: unit, atDay: atDay, count: count,
                forSection: located.sectionNumber, in: located.course
            )
            return .planned(
                PlannedRoom(located: located, plan: plan, unit: unit, atDay: atDay, count: count)
            )
        } catch {
            askForTheTimetableIfDuplicatingNeedsIt(error, located: located)
            return .couldNot(
                error.localizedDescription,
                forTheTeacher: refusalForTheTeacher(error, course: located.course.code)
            )
        }
    }

    /// What `add_classes` and its plan ask when the unit or the count is
    /// missing, or nil when both are there (#865).
    ///
    /// Both are required by the schema, and an MCP caller can still leave
    /// one out. Without this, a missing `howMany` became 0 and a missing
    /// `unit` no number, and either sent the call down the "next class"
    /// path: a call to add days to Unit 4 planned ONE class after the last
    /// one in the section. Asked only once the course and section are found,
    /// so a call that is wrong about those hears that first.
    private func addClassesQuestion(_ arguments: [String: Any]) -> (forTheModel: String, forTheTeacher: String)? {
        guard case .success(let located) = locate(arguments) else {
            return nil
        }
        let noun: ClassNoun = located.course.configuration.classNoun
        if number("unit", in: arguments) == nil {
            return (AssistWording.addClassesNeedsAUnit(), AssistWording.addClassesNeedsAUnit(noun: noun))
        }
        guard let howMany = number("howMany", in: arguments), howMany > 0 else {
            return (AssistWording.addClassesNeedsACount(), AssistWording.addClassesNeedsACount(noun: noun))
        }
        return nil
    }

    /// `add_classes` said in the words the existing engine already speaks.
    ///
    /// The capability is not new — "add five more days to Unit 4" has reached
    /// `NextClassPlanner.plan(addingDays:toUnit:)` for as long as that card
    /// phrasing has existed — but it arrived through card-only keys the model
    /// was never shown. Rather than a second path to the same planner, which
    /// is how two behaviours drift apart, this renames the published arguments
    /// onto the ones the tested path reads.
    private func addClassesArguments(from arguments: [String: Any]) -> [String: Any] {
        var translated: [String: Any] = arguments
        translated["days"] = arguments["howMany"] ?? 0
        return translated
    }

    /// What this conversation has changed, newest first (#1244).
    private func listRecentChanges() -> AssistToolOutcome {
        var entries: [AssistRecentChanges.Entry] = []
        for change in history.changes {
            entries.append(AssistRecentChanges.Entry(
                time: AssistRecentChanges.clockTime(of: change.madeAt ?? Date()),
                description: change.description,
                fileCount: change.files.count
            ))
        }
        let said: String = AssistRecentChanges.said(entries)
        return AssistToolOutcome.read(said, detail: said)
    }

    private struct PlannedPageDates {

        // MARK: - Stored properties

        let located: Located
        let plan: PageDateSyncPlan
    }

    private func pageDatesPlan(_ arguments: [String: Any]) -> Result<PlannedPageDates, Error> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }
        do {
            let plan: PageDateSyncPlan = try PageDateSyncPlanner.plan(
                classesNamed: names("classes", in: arguments), forSection: located.sectionNumber,
                in: located.course, workspaceURL: workspace.workspaceURL
            )
            return .success(PlannedPageDates(located: located, plan: plan))
        } catch {
            return .failure(error)
        }
    }

    /// What bringing pages into date with their classes would do (#1244).
    private func planSyncPageDates(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch pageDatesPlan(arguments) {
        case .failure(let problem):
            return AssistToolOutcome.couldNotRead(problem.localizedDescription)
        case .success(let asked):
            let said: String = asked.plan.describe()
            return AssistToolOutcome.planned(said, plan: said)
        }
    }

    /// Bring the pages classes link to into date with them (#1244).
    private func syncPageDates(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch pageDatesPlan(arguments) {
        case .failure(let problem):
            return AssistToolOutcome.refused(problem.localizedDescription)
        case .success(let asked):
            if asked.plan.changesNothing {
                return AssistToolOutcome.wrote(
                    PageDateSyncPlanner.everyPageAlreadyMatches, detail: PageDateSyncPlanner.everyPageAlreadyMatches
                )
            }
            let course: Course = asked.located.course
            let section: Int = asked.located.sectionNumber
            let backedUp: Bool = await backUpOnceForThisConversation(course, forSection: section)
            if !backedUp {
                return refusedWithoutABackup(course, notDone: .noDatesChanged)
            }
            // Held again to the plan after the copy (#351's plan/write gap).
            guard case .success(let again) = pageDatesPlan(arguments),
                  again.plan.pages == asked.plan.pages else {
                return changedWhileSavingACopy(asked.located)
            }
            let applied: (change: AssistChange, moved: Int)
            do {
                applied = try await PageDateSyncPlanner.apply(again.plan, in: course, by: undoMaker("syncPageDates"))
            } catch {
                return AssistToolOutcome.refused(saidWhenAPageOfTheTeachersStopped(
                    error, what: "the pages’ dates", course: course, sectionNumber: section
                ))
            }
            history.record(applied.change)
            let said: String = PageDateSyncPlanner.said(
                moved: applied.moved, courseCode: course.code, sectionNumber: section
            )
            return AssistToolOutcome.wrote(said, detail: said)
        }
    }

    /// One block of a school's timetable, changing nothing (#1244).
    private func readTimetable(_ arguments: [String: Any]) async -> AssistToolOutcome {
        do {
            let timetable: SchoolTimetable = try await timetableBrought(by: arguments)
            return AssistToolOutcome.read(timetable.said, detail: timetable.said)
        } catch {
            return AssistToolOutcome.couldNotRead(error.localizedDescription)
        }
    }

    /// The block a call names in the timetable it brought, from the first day
    /// of class when it gives one.
    private func timetableBrought(by arguments: [String: Any]) async throws -> SchoolTimetable {
        let sheet: String = try await SchoolTimetable.sheetText(
            from: text("timetable", in: arguments), fetch: fetchATimetable
        )
        var startYear: Int = SchoolYear.startingYear(on: today)
        if let asked = number("startYear", in: arguments), asked > 0 {
            startYear = asked
        }
        let timetable: SchoolTimetable = try SchoolTimetable.read(
            csv: sheet, block: text("block", in: arguments), startYear: startYear
        )
        let firstDayText: String = text("firstDay", in: arguments)
        if firstDayText.isEmpty {
            return timetable
        }
        guard let firstDay = CalendarDay(text: firstDayText) else {
            throw AssistToolRefusal.unreadableDate(firstDayText, "firstDay")
        }
        return try timetable.from(firstDay)
    }

    /// Every course in this working folder, with what a caller needs to pick
    /// one: the code to pass back, the name a teacher would recognise it by,
    /// the sections it has, and where it publishes.
    ///
    /// **Sections and destination are here because leaving them out costs a
    /// round trip each.** A caller that knows only codes must call
    /// `check_section` to find out whether section 2 exists, and cannot warn a
    /// teacher that the course they just asked to publish goes somewhere they
    /// did not expect. Windows' version answers the same three things, so a
    /// Claude Code session sees the same shape on either platform.
    private func listCourses() -> AssistToolOutcome {
        // **The local window never lists a reference course.** `list_courses`
        // is MCP-only as a TOOL, but the app reaches it too: "what courses do
        // i have?" is matched in code by `AssistCardCommand.fixedShapes`, and
        // what comes back is shown to the teacher. Decision (d) says the
        // local assistant is told nothing about a reference course, so this is
        // where that is true rather than nearly true.
        var courses: [Course] = []
        for course in coursesAsSavedNow {
            if surface != .mcp && course.isKeptForReference {
                continue
            }
            courses.append(course)
        }
        guard courses.isEmpty == false else {
            return AssistToolOutcome.read(
                AssistWording.noCoursesYet, detail: AssistWording.noCoursesYet
            )
        }

        var lines: [String] = []
        for course in courses {
            var sections: [String] = []
            for number in course.sectionNumbers {
                sections.append(String(number))
            }
            let sectionList: String = sections.isEmpty
                ? "none yet"
                : sections.joined(separator: ", ")
            if course.isKeptForReference {
                // Everything a session needs to say "last year's ICS3U" and
                // then ADDRESS it: the name `locate` accepts, the real course
                // code, what the teacher reads when that differs (#1002), what
                // kind of course it is, and which year. Not a teacher surface,
                // so all of them can be shown at once.
                var shownName: String = ""
                if course.displayCode != course.realCode {
                    shownName = "  shown to the teacher as: \(course.displayCode)\n"
                }
                lines.append(
                    "\(course.code) — \(course.configuration.shownCourseName)\n"
                    + "  course code: \(course.realCode)\n"
                    + shownName
                    + "  kept for reference — never deployed"
                    + "\n  school year: \(AssistToolRunner.schoolYearText(of: course, today: readToday()))"
                    + "\n  sections: \(sectionList)"
                    + howITeachLine(for: course)
                )
                continue
            }
            lines.append(
                "\(course.code) — \(course.configuration.shownCourseName)\n"
                + "  sections: \(sectionList)\n"
                // EVERY place the course publishes to (#403), primary first then
                // each additional destination in the order saved — the same list
                // a deploy walks (`allDeployDestinations`) — named by TYPE and
                // joined "A, B and C", in the scheduled deploy card's words
                // (`planOpening.cardNaming`, #396). This used to name the primary
                // alone, so a course deploying to Netlify AND Cloudflare Pages
                // read "Netlify", and one set to a folder not chosen yet read
                // "Netlify" too. The app's own assistant window shows this line
                // when a teacher asks what courses they have, so it is a teacher
                // surface. Rejected: `deployPlan(...).descriptions` and
                // `DeployCommand.destinationDescription`, which name a folder by
                // its PATH — machinery on that surface, and BLANK for a folder
                // that has not been chosen yet, a state the product models on
                // purpose. Pinned by shared-rules.json →
                // scheduledDeployRefusals.planOpening.listCoursesLine.
                + "  deploys to: \(AssistToolRunner.everyDestination(of: course))"
                + howITeachLine(for: course)
            )
        }

        let said: String = lines.joined(separator: "\n")
        let summary: String = courses.count == 1
            ? "There is 1 course in this working folder."
            : "There are \(courses.count) courses in this working folder."
        return AssistToolOutcome.read(summary, detail: said, showingTheTeacher: said)
    }

    /// Whether a course has a How I Teach page, as one more `list_courses`
    /// line — to an MCP client ONLY (#209 plan review, item 1). The local
    /// window reaches `list_courses` through a phrase matched in code and
    /// shows the answer to the teacher, and the local assistant neither reads
    /// nor drafts the page, so a line there would be a suggestion that window
    /// cannot act on (`howITeachPage.listCoursesLine`).
    private func howITeachLine(for course: Course) -> String {
        if surface != .mcp {
            return ""
        }
        // Written means WORDS (#329): an empty page — Course Settings'
        // "Create and Open" makes one — is "not written yet".
        if HowITeachPage.writtenURL(for: course) != nil {
            return "\n" + AssistWording.howITeachListedAsWritten
        }
        return "\n" + AssistWording.howITeachListedAsNotWritten
    }

    /// The LIVE courses whose How I Teach page exists, by the name they are
    /// addressed by, sorted — for the MCP session briefing
    /// (`howITeachPage.briefingInInstructions`). Empty in most folders, and
    /// then the briefing says nothing about it at all.
    func coursesWithAHowITeachPage() -> [String] {
        var codes: [String] = []
        for course in coursesAsSavedNow where !course.isKeptForReference {
            if HowITeachPage.writtenURL(for: course) != nil {
                codes.append(course.code)
            }
        }
        codes.sort()
        return codes
    }

    /// One line per reference course, for the MCP session briefing: the name
    /// it is addressed by, its real course code, and the school year; and what
    /// the teacher reads, for a second copy (#1002).
    ///
    /// Public because the server builds the briefing and the runner is what
    /// knows the courses. Empty when there are none, which is most folders.
    func referenceCourseBriefingLines() -> [String] {
        var lines: [String] = []
        for course in coursesAsSavedNow where course.isKeptForReference {
            var line: String = "  \(course.code) — \(course.realCode), "
                + AssistToolRunner.schoolYearText(of: course, today: readToday())
            if course.displayCode != course.realCode {
                line += ", shown to the teacher as \(course.displayCode)"
            }
            lines.append(line)
        }
        return lines
    }

    /// "2025–26", or "Other" — the label a session repeats back to a teacher.
    static func schoolYearText(of course: Course, today: CalendarDay) -> String {
        guard let year = course.schoolYear(on: today) else {
            return SchoolYear.otherGroupName
        }
        return SchoolYear.label(forStartingYear: year)
    }

    private struct PlannedReDate {
        let located: Located
        let plan: SectionReDatePlan
    }

    /// The plan, on the class dates on file or on the timetable an outside
    /// assistant brought with the call. `needsATimetable` never falls back to
    /// the dates on file.
    private func reDatePlan(
        _ arguments: [String: Any], needsATimetable: Bool = false
    ) async -> Result<PlannedReDate, Error> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }
        do {
            var brought: SectionReDatePlanner.BroughtWithTheCall = SectionReDatePlanner.BroughtWithTheCall()
            brought.pages = names("pages", in: arguments)
            brought.meetings = meetingNumbers(in: arguments)
            brought.today = today
            if needsATimetable || !text("timetable", in: arguments).isEmpty {
                brought.timetable = try await timetableBrought(by: arguments)
            }
            let plan: SectionReDatePlan = try SectionReDatePlanner.plan(
                forSection: located.sectionNumber,
                in: located.course,
                workspaceURL: workspace.workspaceURL,
                bringing: brought
            )
            return .success(PlannedReDate(located: located, plan: plan))
        } catch {
            return .failure(error)
        }
    }

    /// The `meetings` of a call, however it was sent: a list of numbers, or
    /// text with commas between them.
    private func meetingNumbers(in arguments: [String: Any]) -> [Int] {
        var numbers: [Int] = []
        if let list = arguments["meetings"] as? [Any] {
            for entry in list {
                if let number = entry as? NSNumber {
                    numbers.append(number.intValue)
                }
            }
            return numbers
        }
        let separators: CharacterSet = CharacterSet(charactersIn: ",;\n ")
        for piece in text("meetings", in: arguments).components(separatedBy: separators) {
            if let number = Int(piece) {
                numbers.append(number)
            }
        }
        return numbers
    }

    /// Re-dating needs the schedule; it IS the schedule, applied.
    private func askForTheTimetableIfReDatingNeedsIt(_ problem: Error, _ arguments: [String: Any]) {
        guard case SectionReDatePlanner.Problem.noTimetable(let code, let number) = problem else {
            return
        }
        askForTheTimetable(
            courseCode: code, sectionNumber: number,
            because: AssistWording.datesToReDate(noun: noun(forCourse: code))
        )
    }

    private func addNextClass(_ arguments: [String: Any], actionKey: String = "addNextClass") async -> AssistToolOutcome {
        if let waiting = addClassWaitsForARename(arguments) {
            return waiting
        }
        // The Section menu's own duplicate and new unit (#897), read on
        // `.menu` only: every other surface goes on exactly as before.
        if let fromTheMenu = menuDuplicateAsked(arguments) {
            return await duplicateAsTheNextClassFromTheMenu(arguments, asked: fromTheMenu)
        }
        if let duplicated = await duplicateClassRequested(arguments) {
            return duplicated
        }
        switch nextClassPlan(arguments) {
        case .failure(let problem):
            askForTheTimetableIfThatIsWhatIsMissing(problem)
            return AssistToolOutcome.refused(
                problem.localizedDescription,
                showingTheTeacher: refusalForTheTeacher(problem, course: text("course", in: arguments))
            )
        case .success(let asked):
            if asked.plan.changesNothing {
                return AssistToolOutcome.wrote(
                    AssistWording.nothingNeededAddingThePageExists,
                    detail: asked.plan.description
                          + "\n\n" + AssistWording.nothingWasCreatedThePageIsThere
                )
            }

            let backedUp: Bool = await backUpOnceForThisConversation(
                asked.located.course, forSection: asked.located.sectionNumber
            )
            if !backedUp {
                return refusedWithoutABackup(asked.located.course, notDone: .noPagesCreated)
            }
            // Held again to the plan after the copy (#351's plan/write gap) —
            // and a course removed meanwhile is not locatable, so its section
            // folder is never made again by the apply.
            guard case .success(let again) = nextClassPlan(arguments),
                  again.plan.description == asked.plan.description else {
                return changedWhileSavingACopy(asked.located)
            }

            let outcome: ClassChangeOutcome
            do {
                // Checked a second time inside `apply`, immediately before the
                // file is written: Obsidian is open in the other window, and a
                // page can appear while the teacher is deciding.
                // The step's name: a new unit when one was asked for.
                var stepKey: String = actionKey
                if actionKey == "addNextClass" && text("unit", in: arguments).lowercased() == "next" {
                    stepKey = "addNextClassInANewUnit"
                }
                outcome = try await PlaceholderClassPlanner.apply(
                    asked.plan, in: asked.located.course, by: undoMaker(stepKey)
                )
            } catch {
                return refusedWhenTheSaveStopped(
                    error, change: .added(count: asked.plan.classes.count), course: asked.located.course,
                    nothing: "Nothing was created", what: .theClassesYouAskedFor, sectionNumber: asked.located.sectionNumber
                )
            }

            // Undoable, which it did not use to be. The undo list holds a
            // before-and-after copy of each file, and a created page has no
            // "before" — so it recorded nothing, and "Undo that" afterwards
            // said the conversation had changed nothing, which was a lie about
            // a page sitting in the teacher's folder. A created file is now
            // recorded with no `before` at all, and taking it back deletes it.
            var createdFiles: [AssistSavedFile] = []
            for url in outcome.created {
                guard let written = try? String(contentsOf: url, encoding: .utf8) else {
                    continue
                }
                createdFiles.append(AssistSavedFile(fileURL: url, before: nil, after: written))
            }
            if !createdFiles.isEmpty {
                history.record(AssistChange(
                    whatHappened: AssistToolRunner.namingClassesCreated(outcome.created, noun: .class),
                    whatHappenedForTheTeacher: AssistToolRunner.namingClassesCreated(
                        outcome.created, noun: asked.located.course.configuration.classNoun
                    ),
                    courseCode: asked.located.course.code,
                    sectionNumber: asked.located.sectionNumber,
                    // Matches what creating them did. The page arrives
                    // unpublished, so neither making it nor taking it away
                    // changes anything the preview shows.
                    rebuildsThePreview: false,
                    files: createdFiles
                ))
            }

            var detail: String = asked.plan.describe(noun: .class, afterwards: true) + "\n\nDone: \(outcome.message)"
            // No preview rebuild: the page starts hidden, so rebuilding
            // would take minutes to show exactly what is on screen already.
            detail += "\n\n" + AssistWording.previewNotRebuiltForAHiddenPage
            detail += "\n\n" + AssistWording.aCreatedPageCanBeTakenBack
            detail += "\n\n" + AssistToolRunner.backedUpNote

            var summary: String = AssistWording.addedTheNextPage(
                noun: asked.located.course.configuration.classNoun
            )
            if let created = asked.plan.classes.first {
                summary = AssistWording.addedThePageDated(created.title, on: created.date.text)
            }
            return AssistToolOutcome.wrote(summary, detail: detail)
        }
    }

    // MARK: - Pointing a page at the curriculum

    /// Read out every expectation, wording and all, and decide nothing.
    ///
    /// Which expectations fit a lesson is a judgement about MEANING. Handing
    /// back the full wording is what makes that judgement possible for whoever
    /// is driving; making it here would put a teacher's name to a claim they
    /// never agreed to.
    private func listCurriculumExpectations(_ arguments: [String: Any]) -> AssistToolOutcome {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return AssistToolOutcome.couldNotRead(refusal(from: found).message)
        }

        let all: [AssistCurriculumExpectation] = AssistCurriculumMentions.expectations(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        let filter: String = text("matching", in: arguments).trimmingCharacters(in: .whitespaces)

        var matching: [AssistCurriculumExpectation] = []
        for expectation in all {
            if filter.isEmpty
                || expectation.code.localizedCaseInsensitiveContains(filter)
                || expectation.text.localizedCaseInsensitiveContains(filter) {
                matching.append(expectation)
            }
        }

        if matching.isEmpty {
            var reason: String = AssistWording.noExpectationMatches(filter, course: located.course.code)
            if filter.isEmpty {
                reason = AssistWording.courseHasNoExpectations(located.course.code)
            }
            return AssistToolOutcome.read("Nothing matched in \(located.course.code).", detail: reason)
        }

        var lines: [String] = []
        for expectation in matching {
            lines.append("\(expectation.code)  \(expectation.text)")
        }
        let word: String = matching.count == 1 ? "expectation" : "expectations"
        return AssistToolOutcome.read(
            "Found \(matching.count) curriculum \(word) in \(located.course.code).",
            detail: lines.joined(separator: "\n")
        )
    }

    private struct PlannedMentions {
        let located: Located
        let plan: AssistCurriculumMentionsPlan
    }

    private func mentionsPlan(
        _ arguments: [String: Any]
    ) -> Result<PlannedMentions, AssistToolRefusal> {
        let found: Result<Located, AssistToolRefusal> = locate(arguments)
        guard case .success(let located) = found else {
            return .failure(refusal(from: found))
        }

        let title: String = text("page", in: arguments)
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: located.sectionNumber, in: located.course,
            workspaceURL: workspace.workspaceURL
        )
        guard let page = graph.page(titled: title) else {
            return .failure(.noSuchPage(title, located.course.code, located.sectionNumber))
        }
        // On its place inside the course, never the whole path: a working
        // folder may itself be called All Classes.
        if let place = UndoFolderPlaces.relativePath(of: page.fileURL, under: located.course.directoryURL),
           ClassFolder.isClassPage(relativePath: place, classFolders: ClassFolder.names(for: located.course)) {
            return .failure(.connectionsGoOnActivities)
        }
        let pageText: String
        do {
            pageText = try String(contentsOf: page.fileURL, encoding: .utf8)
        } catch {
            return .failure(.unreadablePage(page.displayTitle))
        }

        let plan: AssistCurriculumMentionsPlan = AssistCurriculumMentions.plan(
            codes: codes("codes", in: arguments),
            page: page,
            pageText: pageText,
            expectations: AssistCurriculumMentions.expectations(
                forSection: located.sectionNumber, in: located.course,
                workspaceURL: workspace.workspaceURL
            ),
            courseCode: located.course.code,
            sectionNumber: located.sectionNumber,
            courseForm: located.course.configuration.curriculumConnections
        )
        return .success(PlannedMentions(located: located, plan: plan))
    }

    private func planCurriculumMentions(_ arguments: [String: Any]) -> AssistToolOutcome {
        switch mentionsPlan(arguments) {
        case .failure(let refusal):
            return AssistToolOutcome.couldNotRead(refusal.message)
        case .success(let asked):
            return AssistToolOutcome.planned(
                asked.plan.changesNothing
                    ? "Nothing needs adding to “\(asked.plan.pageTitle)”."
                    : AssistWording.workedOutPointingAtExpectations(asked.plan.pageTitle),
                plan: asked.plan.describe()
            )
        }
    }

    private func addCurriculumMentions(_ arguments: [String: Any]) async -> AssistToolOutcome {
        switch mentionsPlan(arguments) {
        case .failure(let refusal):
            return AssistToolOutcome.refused(refusal.message)
        case .success(let asked):
            if asked.plan.changesNothing {
                return AssistToolOutcome.wrote(
                    "Nothing needed adding.",
                    detail: asked.plan.describe()
                          + "\n\nNothing was changed, because nothing needed to be."
                )
            }

            // Before anything is touched — but only the first time in a
            // conversation. The undo history covers the rest of it; the
            // backup outlives the conversation.
            let backedUp: Bool = await backUpOnceForThisConversation(
                asked.located.course, forSection: asked.located.sectionNumber
            )
            if !backedUp {
                return refusedWithoutABackup(asked.located.course, notDone: .pageNotChanged)
            }
            // Held again to the plan after the copy (#351's plan/write gap).
            guard case .success(let again) = mentionsPlan(arguments),
                  again.plan.describe() == asked.plan.describe() else {
                return changedWhileSavingACopy(asked.located)
            }

            let change: AssistChange
            do {
                change = try await AssistCurriculumMentions.apply(again.plan, by: undoMaker("addCurriculumMentions"))
            } catch {
                return AssistToolOutcome.refused(saidWhenAPageOfTheTeachersStopped(
                    error, what: "the curriculum mentions", course: asked.located.course,
                    sectionNumber: asked.located.sectionNumber
                ))
            }
            history.record(change)

            let summary: String = AssistWording.addedExpectations(
                AssistCurriculumMentions.codes(of: asked.plan.adding), to: asked.plan.pageTitle
            )
            var detail: String = asked.plan.describe() + "\n\nDone: \(summary)"
            detail += "\n\n"
            if !again.plan.hasBlockAlready {
                // Only of a connection made now: one that was there may have none.
                detail += AssistCurriculumMentions.wrappedInTheMarkers + " "
            }
            detail += AssistWording.lookThePageOverInPlantoir
            detail += "\n\n" + AssistToolRunner.backedUpNote
            detail += "\n\nThis changed the teacher's files. It did not put anything in front of students — "
                    + "deploying does that, and only when they ask."

            return AssistToolOutcome.wrote(summary, detail: detail)
        }
    }

    // MARK: - Finding the course and section

    // MARK: - Plantoir's guides (#1243), MCP only

    /// `read_guide`: one guide, or one part of a long one, out of the app's own copy.
    private func readGuide(_ arguments: [String: Any]) -> AssistToolOutcome {
        let answer: AssistGuides.Answer = AssistGuides.answer(
            forGuide: text("guide", in: arguments), part: AssistGuides.partAsked(arguments["part"]),
            in: ToolchainReadiness.bundledGuidanceURL
        )
        switch answer {
        case .guide(let guideText):
            return AssistToolOutcome.read(guideText, detail: guideText)
        case .notHandedOver(let reason):
            return AssistToolOutcome.couldNotRead(reason)
        }
    }

    // MARK: - Handouts and vocabulary sets (#1254), MCP only

    /// `typeset_pdf`: a `.tex` file in the folder for materials, made into a PDF.
    private func typesetPDF(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let folder: String = text("folder", in: arguments)
        let file: String = text("file", in: arguments)
        if let workspaceURL = workspace.workspaceURL,
           let reason = AssistMaterials.reasonNotToWrite(folder: folder, file: file, in: workspaceURL) {
            return AssistToolOutcome.couldNotRead(reason)
        }
        return await madeInTheBuilder { workspaceURL in
            return AssistMaterials.pdfArguments(folder: folder, file: file, in: workspaceURL)
        }
    }

    /// `picture_of_pdf_page`: one page of a PDF, as a picture to look at.
    private func pictureOfPDFPage(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let folder: String = text("folder", in: arguments)
        let file: String = text("file", in: arguments)
        let page: String = String(number("page", in: arguments) ?? 0)
        return await madeInTheBuilder { workspaceURL in
            return AssistMaterials.pictureArguments(folder: folder, file: file, page: page, in: workspaceURL)
        }
    }

    /// Nothing in a course changes, so this is never a write with a back-up
    /// or a step to undo.
    private func madeInTheBuilder(_ argumentsFor: (URL) -> [String]) async -> AssistToolOutcome {
        guard let workspaceURL = workspace.workspaceURL else {
            return AssistToolOutcome.couldNotRead(AssistToolRefusal.noWorkingFolder.message)
        }
        let launcherArguments: [String] = argumentsFor(workspaceURL)
        let answer: AssistMaterials.Answer = await materialsWork.run(arguments: launcherArguments, in: workspaceURL)
        if answer.succeeded {
            return AssistToolOutcome.read(answer.message, detail: answer.message)
        }
        return AssistToolOutcome.couldNotRead(answer.message)
    }

    // MARK: - The How I Teach page (#209), MCP only

    /// `read_how_i_teach`: the course's page, or — when there is none — where
    /// it would go and how to offer a draft.
    ///
    /// Works on a course kept for reference (it is read-only), because last
    /// year's page is evidence of how the course was taught.
    private func readHowITeach(_ arguments: [String: Any]) -> AssistToolOutcome {
        let course: Course
        switch locateCourse(arguments) {
        case .failure(let refusal):
            return AssistToolOutcome.couldNotRead(refusal.message)
        case .success(let found):
            course = found
        }

        guard let pageURL = HowITeachPage.existingURL(for: course) else {
            ActivityTrail.note(
                .howITeachPageRead,
                "\(course.code) · " + HowITeachPage.trailLineForARead(words: nil, cutShort: false)
            )
            let answer: String = AssistWording.howITeachMissing(course: course.code)
                + "\n\n" + AssistWording.howITeachDraftingBrief
            return AssistToolOutcome.read(answer, detail: answer)
        }
        guard let pageData = try? Data(contentsOf: pageURL), let pageText = HowITeachPage.text(of: pageData) else {
            return AssistToolOutcome.couldNotRead(AssistToolRefusal.unreadablePage(HowITeachPage.title).message)
        }
        // Started and never written (#329): Course Settings' "Create and
        // Open" makes a page with its settings and nothing else. Handed over
        // as nothing to keep to, with the way to offer a draft — never as the
        // teacher's account of their course.
        if !HowITeachPage.hasWords(pageText) {
            ActivityTrail.note(
                .howITeachPageRead,
                "\(course.code) · " + HowITeachPage.trailLineForARead(words: nil, cutShort: false, empty: true)
            )
            let answer: String = AssistWording.howITeachEmpty(course: course.code)
                + "\n\n" + AssistWording.howITeachDraftingBrief
            return AssistToolOutcome.read(answer, detail: answer)
        }

        let body: String = HowITeachPage.trimmed(HowITeachPage.body(of: pageText))
        let words: Int = HowITeachPage.wordCount(of: pageText)
        var shown: String = body
        var cutShort: Bool = false
        if body.count > HowITeachPage.mostCharacters {
            cutShort = true
            shown = String(body.prefix(HowITeachPage.mostCharacters)) + "\n\n"
                + AssistWording.howITeachCutShort(
                    course: course.code,
                    path: AssistSectionGraph.relativePath(of: pageURL, workspaceURL: workspace.workspaceURL)
                )
        }
        ActivityTrail.note(
            .howITeachPageRead,
            "\(course.code) · " + HowITeachPage.trailLineForARead(words: words, cutShort: cutShort)
        )
        let answer: String = AssistWording.howITeachRead(course: course.code, text: shown)
        return AssistToolOutcome.read(answer, detail: answer)
    }

    /// What a write of the page would do, worked out once for the plan and
    /// the write, so the plan refuses exactly what the write refuses
    /// (`howITeachPage.tools.planAndWriteAgree`).
    private struct PlannedHowITeach {
        let course: Course
        let text: String
        /// The page the teacher has, found by its real name — nil for a new one.
        let existingURL: URL?
        let existingText: String?
        let existingMark: String?
        /// The mark the caller passed, trimmed; empty when none.
        let replacing: String
        /// Whether the page there has WORDS (#329). A page without them is
        /// planned and written as a new one — no mark needed — with its
        /// settings block kept byte for byte.
        let existingIsWritten: Bool
    }

    private func howITeachPlan(_ arguments: [String: Any]) -> Result<PlannedHowITeach, AssistToolRefusal> {
        let course: Course
        switch locateCourse(arguments) {
        case .failure(let refusal):
            return .failure(refusal)
        case .success(let found):
            course = found
        }
        // The write is refused on a reference course by the gate every write
        // shares; the PLAN is read-only and so passes that gate, and must not
        // promise what the write will refuse.
        if course.isKeptForReference {
            return .failure(.keptForReference(course.displayCode))
        }

        let pageText: String = text("text", in: arguments)
        if pageText.isEmpty {
            return .failure(.notInThisBuild(AssistWording.howITeachNeedsWords))
        }
        if pageText.count > HowITeachPage.mostCharacters {
            return .failure(.notInThisBuild(AssistWording.howITeachTooLong))
        }
        if HowITeachPage.opensWithAFence(pageText) {
            return .failure(.notInThisBuild(AssistWording.howITeachCarriesNoSettings))
        }

        let replacing: String = text("replacing", in: arguments).lowercased()
        var existingText: String? = nil
        var existingMark: String? = nil
        let existingURL: URL? = HowITeachPage.existingURL(for: course)
        if let existingURL {
            guard let data = try? Data(contentsOf: existingURL),
                  let decoded = HowITeachPage.text(of: data) else {
                return .failure(.unreadablePage(HowITeachPage.title))
            }
            existingText = decoded
            existingMark = HowITeachPage.mark(of: data)
            if !replacing.isEmpty && replacing != existingMark {
                return .failure(.notInThisBuild(AssistWording.howITeachChangedSincePlanned(course: course.code)))
            }
        }
        var existingIsWritten: Bool = false
        if let existingText {
            existingIsWritten = HowITeachPage.hasWords(existingText)
        }
        return .success(PlannedHowITeach(
            course: course,
            text: pageText,
            existingURL: existingURL,
            existingText: existingText,
            existingMark: existingMark,
            replacing: replacing,
            existingIsWritten: existingIsWritten
        ))
    }

    /// `plan_write_how_i_teach`: where it would go, and whether it replaces
    /// the page the teacher has — with the mark the write then needs.
    private func planWriteHowITeach(_ arguments: [String: Any]) -> AssistToolOutcome {
        let planned: PlannedHowITeach
        switch howITeachPlan(arguments) {
        case .failure(let refusal):
            return AssistToolOutcome.couldNotRead(refusal.message)
        case .success(let found):
            planned = found
        }
        guard let existingURL = planned.existingURL,
              let existingText = planned.existingText,
              let existingMark = planned.existingMark,
              planned.existingIsWritten else {
            // A new page — or an EMPTY one (#329), which is saved into where
            // it already is, under the teacher's own spelling.
            let path: String = AssistSectionGraph.relativePath(
                of: planned.existingURL ?? HowITeachPage.newPageURL(for: planned.course),
                workspaceURL: workspace.workspaceURL
            )
            let plan: String = AssistWording.howITeachPlanCreates(course: planned.course.code, path: path)
            return AssistToolOutcome.planned(AssistWording.workedOutWhereHowITeachGoes, plan: plan)
        }
        let path: String = AssistSectionGraph.relativePath(of: existingURL, workspaceURL: workspace.workspaceURL)
        var changed: String = "at a time that could not be read"
        if let modified = (try? existingURL.resourceValues(forKeys: [.contentModificationDateKey]))?
            .contentModificationDate {
            changed = CalendarDay.today(modified).text
        }
        let plan: String = AssistWording.howITeachPlanReplaces(
            course: planned.course.code,
            path: path,
            words: String(HowITeachPage.wordCount(of: existingText)),
            changed: changed,
            mark: existingMark
        )
        return AssistToolOutcome.planned(AssistWording.workedOutReplacingHowITeach, plan: plan)
    }

    /// `write_how_i_teach`: save the page the teacher agreed to.
    ///
    /// Never replaces the teacher's page without the mark its plan gave;
    /// backs the course up first (once per conversation, as every write
    /// does); keeps a replaced page's settings block byte for byte; and
    /// records ONE undo entry that never touches a preview, because the page
    /// is never on the site.
    private func writeHowITeach(_ arguments: [String: Any]) async -> AssistToolOutcome {
        let planned: PlannedHowITeach
        switch howITeachPlan(arguments) {
        case .failure(let refusal):
            return AssistToolOutcome.refused(refusal.message)
        case .success(let found):
            planned = found
        }
        // Decided against the bytes read HERE, at the write (#329): a page
        // the teacher typed into in Obsidian after the plan is written, and
        // refused as it always was.
        if planned.existingIsWritten && planned.replacing.isEmpty {
            return AssistToolOutcome.refused(AssistWording.howITeachAlreadyWritten(course: planned.course.code))
        }

        let pageURL: URL = planned.existingURL ?? HowITeachPage.newPageURL(for: planned.course)
        let newText: String
        if let existingText = planned.existingText, HowITeachPage.settingsBlock(of: existingText) != nil {
            // Replaced — or an empty page filled — keeping its settings byte
            // for byte.
            newText = HowITeachPage.replacedPageText(existing: existingText, with: planned.text)
        } else if let existingText = planned.existingText, planned.existingIsWritten {
            // A written page with no settings is given none: the location is
            // the guarantee.
            newText = HowITeachPage.replacedPageText(existing: existingText, with: planned.text)
        } else {
            // A new page, or an empty one with no settings: written as new.
            newText = HowITeachPage.newPageText(planned.text)
        }

        // A backup and an undo entry both want a SECTION; the page belongs to
        // the course, so the lowest section stands in. The backup's name says
        // "before an assistant chat about Section 1" — accepted rather than
        // teaching the backup-name parser a new maker on both platforms
        // (#209 plan review, item 6); the zip holds the whole course.
        var sections: [Int] = planned.course.sectionNumbers
        sections.sort()
        let standInSection: Int = sections.first ?? 1
        let backedUp: Bool = await backUpOnceForThisConversation(planned.course, forSection: standInSection)
        guard backedUp, let backupURL = conversationBackups[planned.course.code] else {
            return refusedWithoutABackup(planned.course, notDone: .pageNotChanged)
        }

        // The copy is saved off the main actor (#351), and the teacher can be
        // typing in Obsidian while it runs: the page must still be the one
        // the plan read, or nothing is written.
        if howITeachPageMovedOn(since: planned) {
            return AssistToolOutcome.refused(AssistWording.howITeachChangedSincePlanned(course: planned.course.code))
        }

        // One step through the door (#899, U3), held by the course: the page
        // belongs to no section.
        let howITeachStep: JournaledStep = JournaledStep(
            course: planned.course, section: nil, maker: undoMaker("writeHowITeach"), holds: "course"
        )
        howITeachStep.write(newText, to: pageURL)
        var landing: UndoRaceLanding? = nil
        do {
            landing = try await howITeachStep.makeOffTheMainActor(settlingARace: true)
        } catch JournaledStepError.leftPartWay {
            // The page holds what another program has saved since, not the new
            // text (`UndoRaceOnOneFile` settles every other race), so nothing
            // of this write is in it.
            return AssistToolOutcome.refused(AssistWording.howITeachChangedSincePlanned(course: planned.course.code))
        } catch {
            return AssistToolOutcome.refused(saidWhenAPageOfTheTeachersStopped(
                howITeachStep.sayingWhenTheListHadNoRoom(error), nothing: "Nothing was saved",
                what: "the How I Teach page", course: planned.course, sectionNumber: standInSection
            ))
        }

        // `after` is the file as the undo will READ it back — Foundation's
        // reading drops a byte-order mark, and an `after` that kept one would
        // never match, so the undo would leave the page alone as "edited
        // since". `before` keeps it, so taking the change back restores it.
        let readBack: String = (try? String(contentsOf: pageURL, encoding: .utf8)) ?? newText
        let created: Bool = !planned.existingIsWritten
        history.record(AssistChange(
            whatHappened: created ? "wrote a new How I Teach page" : "replaced the How I Teach page",
            courseCode: planned.course.code,
            sectionNumber: standInSection,
            rebuildsThePreview: false,
            files: [AssistSavedFile(fileURL: pageURL, before: planned.existingText, after: readBack)],
            appliesToTheWholeCourse: true
        ))

        var wordsBefore: Int? = nil
        if let existingText = planned.existingText, planned.existingIsWritten {
            wordsBefore = HowITeachPage.wordCount(of: existingText)
        }
        ActivityTrail.note(
            .howITeachPageWritten,
            "\(planned.course.code) · " + HowITeachPage.trailLineForAWrite(
                wordsBefore: wordsBefore,
                wordsAfter: HowITeachPage.wordCount(of: newText),
                backupName: backupURL.lastPathComponent
            )
        )

        var saved: String = AssistWording.howITeachSaved(course: planned.course.code)
        if let landing {
            // Another program saved the page in the same instant (#1068).
            saved = AssistWording.howITeachAnotherChange
            for name in landing.namesKept {
                saved += " " + AssistWording.howITeachOtherVersionKept(kept: name)
            }
        }
        let detail: String = saved + "\n\n" + AssistToolRunner.backedUpNote
        return AssistToolOutcome.wrote(saved, detail: detail)
    }

    /// Whether the How I Teach page on disk is no longer the one a write
    /// planned from: a page has appeared where there was none, or the one
    /// there has other bytes. Read after the backup, which now runs off the
    /// main actor (#351) and can take a minute — long enough for a teacher
    /// to type into the page in Obsidian.
    private func howITeachPageMovedOn(since planned: PlannedHowITeach) -> Bool {
        let nowURL: URL? = HowITeachPage.existingURL(for: planned.course)
        guard let plannedURL = planned.existingURL else {
            return nowURL != nil
        }
        guard let nowURL, nowURL.lastPathComponent == plannedURL.lastPathComponent,
              let data = try? Data(contentsOf: nowURL) else {
            return true
        }
        return HowITeachPage.mark(of: data) != planned.existingMark
    }

    /// A course and section the model named, both found.
    private struct Located {
        let course: Course
        let sectionNumber: Int
    }

    /// The course the model named, found — the first half of `locate`, for
    /// the tools that take a course and no section (the How I Teach page,
    /// #209). `locate` calls it, so every other tool finds a course exactly
    /// as it always has.
    private func locateCourse(_ arguments: [String: Any]) -> Result<Course, AssistToolRefusal> {
        if workspace.workspaceURL == nil {
            return .failure(.noWorkingFolder)
        }

        let code: String = text("course", in: arguments).trimmingCharacters(in: .whitespaces)
        var course: Course? = nil
        for candidate in coursesAsSavedNow where candidate.code.lowercased() == code.lowercased() {
            course = candidate
        }
        // **A reference course is addressed by its FOLDER NAME and nothing
        // else.** A bare `ICS3U` resolves to the live ICS3U exactly as it
        // always has; if there is no live one and a reference course carries
        // that code, this REFUSES and names the candidates rather than
        // guessing. A session asked to read last year's material and handed
        // this year's would report on the wrong course and never know — and
        // the two deliberately show the same code, so the guess would be
        // right-looking every time.
        if course == nil {
            let candidates: [String] = referenceCoursesShowing(code: code)
            if !candidates.isEmpty {
                return .failure(.askedForACourseByItsCodeAlone(code, candidates))
            }
        }
        guard let course else {
            return .failure(.noSuchCourse(code, courses: courseCodesHere()))
        }
        return .success(course)
    }

    /// Every course in the working folder, each by the name a tool is called
    /// with, for the sentence about a course that is not here (ruling 283.1).
    private func courseCodesHere() -> [String] {
        var codes: [String] = []
        for course in coursesAsSavedNow {
            codes.append(course.code)
        }
        return codes
    }

    private func locate(_ arguments: [String: Any]) -> Result<Located, AssistToolRefusal> {
        let course: Course
        switch locateCourse(arguments) {
        case .failure(let refusal):
            return .failure(refusal)
        case .success(let found):
            course = found
        }

        var numbers: [Int] = course.sectionNumbers
        numbers.sort()
        if let asked = number("section", in: arguments) {
            for candidate in numbers where candidate == asked {
                return .success(Located(course: course, sectionNumber: candidate))
            }
            return .failure(.noSuchSection(course.code, asked, numbers))
        }
        // No section given. A course with exactly one section has only one
        // answer, so that is not a guess; anything else is, and is refused
        // by saying a section is needed and which ones there are (#865).
        // This used to refuse with `noSuchSection` and section 0, which told an
        // outside assistant that called without a section that the course
        // "has no Section 0": true, and no help, and it read as if the
        // section it never sent had been wrong.
        if numbers.count == 1, let only = numbers.first {
            return .success(Located(course: course, sectionNumber: only))
        }
        return .failure(.noSectionNamed(course.code, numbers))
    }

    /// The folder names of every reference course showing this code.
    ///
    /// Sorted, so the sentence a session reads is the same every time.
    private func referenceCoursesShowing(code: String) -> [String] {
        let wanted: String = code.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if wanted.isEmpty {
            return []
        }
        var result: [String] = []
        for candidate in coursesAsSavedNow where candidate.isKeptForReference {
            // The real code finds every copy of it, "ICS3U 2" too (#1002).
            let hasThatCode: Bool = candidate.realCode.lowercased() == wanted
            if hasThatCode || candidate.displayCode.lowercased() == wanted {
                result.append(candidate.code)
            }
        }
        result.sort()
        return result
    }

    private func refusal(from result: Result<Located, AssistToolRefusal>) -> AssistToolRefusal {
        switch result {
        case .failure(let refusal):
            return refusal
        case .success:
            return .noWorkingFolder
        }
    }

    /// One destination, named by TYPE rather than described: "a folder on
    /// this computer", "Cloudflare Pages", "GitHub Pages" or "Netlify". Never a path — a path
    /// is machinery here — and never blank for a folder not chosen yet.
    static func destinationName(of destination: CourseConfiguration.DeployDestination) -> String {
        if destination.type == "local_folder" {
            return "a folder on this computer"
        }
        if destination.type == "cloudflare_pages" {
            return "Cloudflare Pages"
        }
        if destination.type == "github_pages" {
            return "GitHub Pages"
        }
        return "Netlify"
    }

    /// Every place a course's site goes, primary first then each additional
    /// destination in the order saved, named by type and joined "A", "A and
    /// B", "A, B and C" — the scheduled deploy's approval card (#396). Each
    /// entry the file lists is named once, as the run deploys to each.
    static func everyDestination(of course: Course) -> String {
        var names: [String] = []
        for destination in course.configuration.allDeployDestinations {
            names.append(destinationName(of: destination))
        }
        return MultiDestinationDeployRunner.joinedWithAnd(names)
    }

    // MARK: - Reading the model's arguments

    /// The model sends numbers as numbers on a good day and as strings on
    /// another; both are read, because a dropped argument reads to a teacher as
    /// the assistant ignoring them.
    private func text(_ key: String, in arguments: [String: Any]) -> String {
        return AssistToolRunner.text(key, in: arguments)
    }

    /// The same reading, available before there is a runner to ask — the day
    /// of a call is settled by `AssistAgent` while the call is being made.
    private static func text(_ key: String, in arguments: [String: Any]) -> String {
        guard let value = arguments[key] else {
            return ""
        }
        if let string = value as? String {
            return string.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        if let number = value as? NSNumber {
            return number.stringValue
        }
        return ""
    }

    private func number(_ key: String, in arguments: [String: Any]) -> Int? {
        guard let value = arguments[key] else {
            return nil
        }
        if let number = value as? NSNumber {
            return number.intValue
        }
        if let string = value as? String {
            return Int(string.trimmingCharacters(in: .whitespaces))
        }
        return nil
    }

    // No `flag` reader lives here any more, and none should come back. The
    // last boolean on the surface was `includeLinked`, and reading a boolean
    // out of the model's arguments is how a verb gets inverted under pressure.

    /// A list of page names, however the model chose to send it.
    ///
    /// Semicolons, not commas: the class pages in these courses are called
    /// "Unit 2, Day 3", so a comma-separated list of them cuts every name in
    /// half. A JSON array is accepted too, because some builds send one whatever
    /// the schema says.
    private func names(_ key: String, in arguments: [String: Any]) -> [String] {
        var raw: [String] = []
        if let list = arguments[key] as? [Any] {
            for entry in list {
                if let string = entry as? String {
                    raw.append(string)
                }
            }
        } else if let string = arguments[key] as? String {
            for piece in string.components(separatedBy: CharacterSet(charactersIn: ";\n")) {
                raw.append(piece)
            }
        }

        var names: [String] = []
        for entry in raw {
            let tidied: String = entry.trimmingCharacters(in: .whitespacesAndNewlines)
            if !tidied.isEmpty {
                names.append(tidied)
            }
        }
        return names
    }

    /// A list of curriculum expectation codes, however the model chose to send
    /// it.
    ///
    /// Commas here, unlike the page lists, because `A1.1` has no comma in it
    /// and commas are what the Windows server's schema asks for. Semicolons and
    /// newlines are read too — a model that separated them another way still
    /// said exactly which expectations it meant.
    private func codes(_ key: String, in arguments: [String: Any]) -> [String] {
        var raw: [String] = []
        if let list = arguments[key] as? [Any] {
            for entry in list {
                if let string = entry as? String {
                    raw.append(string)
                }
            }
        } else if let string = arguments[key] as? String {
            for piece in string.components(separatedBy: CharacterSet(charactersIn: ",;\n")) {
                raw.append(piece)
            }
        }

        var found: [String] = []
        for entry in raw {
            let tidied: String = entry.trimmingCharacters(in: .whitespacesAndNewlines)
            if !tidied.isEmpty {
                found.append(tidied)
            }
        }
        return found
    }

    /// A list of dates, however the model chose to separate them.
    ///
    /// Deliberately forgiving about the SEPARATOR and not at all forgiving
    /// about the dates themselves. `2026-09-08` has no comma and no semicolon
    /// in it, so either can be read as a separator without risking a date being
    /// cut in half — and a whole year's timetable refused over a punctuation
    /// mark would cost a teacher the five minutes this is meant to save. What
    /// each piece MEANS is still read strictly, one form only, by
    /// `SectionTimetableStore`, which refuses a partial list whole.
    ///
    /// A space is NOT a separator, though a list of dates could be split on one
    /// safely enough. It is left out for the sake of the refusal: "next
    /// Tuesday" quoted back whole is something a teacher can correct, where
    /// "“next” and “Tuesday” aren't dates" reads like the tool misunderstanding
    /// them twice.
    private func days(_ key: String, in arguments: [String: Any]) -> [String] {
        var raw: [String] = []
        if let list = arguments[key] as? [Any] {
            for entry in list {
                if let string = entry as? String {
                    raw.append(string)
                }
            }
        } else if let string = arguments[key] as? String {
            let separators: CharacterSet = CharacterSet(charactersIn: ",;\n\t")
            for piece in string.components(separatedBy: separators) {
                raw.append(piece)
            }
        }

        var found: [String] = []
        for entry in raw {
            let tidied: String = entry.trimmingCharacters(in: .whitespacesAndNewlines)
            if !tidied.isEmpty {
                found.append(tidied)
            }
        }
        return found
    }

    /// The same arguments, with a relative day settled into the date it means.
    ///
    /// Called ONCE, where a call is created, so a word like "tomorrow" cannot
    /// resolve TWICE against two readings of the clock. Plan mode runs the
    /// `plan_` twin and then, on Go, the act, from one set of arguments: a
    /// word carried through would be read again at the second moment, so a
    /// plan shown at 23:59 and agreed to at 00:01 publishes a class the plan
    /// never described. Rare, silent, and a wrong day nobody would think to
    /// look for. Settling it here makes the plan and the act the same day by
    /// construction, which is what the frozen clock used to buy and what
    /// reading the clock afresh would otherwise have cost.
    ///
    /// **Which argument carries a day is asked of the TOOL, not of a list
    /// kept here.** Only a tool that declares `date` takes a class day —
    /// `publish_class_on` and its plan twin today, and whatever declares one
    /// next. `schedule_deploy`'s `when` is a MOMENT, a day and a time, and is
    /// excluded by construction rather than by being remembered. The card's
    /// own spelling `when` is settled for those same tools, because the eight
    /// fixed phrasings send it; it is not RENAMED, because `AssistCardCommand`
    /// is generated into the contract and both suites assert that key.
    ///
    /// **A MOMENT has its own settler beside this one**, added with the
    /// deploy-at-a-time family: `settlingTheDeployMoment`, which reads the
    /// tools that declare `when` and NOT `date`. The two divide the tool
    /// surface between them by construction rather than by agreement — a tool
    /// cannot be in both — so "which settler owns this argument" is answered by
    /// the schema and never by memory.
    ///
    /// A word this cannot read is left exactly as it arrived, so the sentence
    /// a teacher sees is still the runner's own refusal rather than a silent
    /// change of subject.
    ///
    /// **`AssistMCPServer` deliberately does not call this**, and is the only
    /// caller that makes a call and does not. Over stdio the twin and the act
    /// are two separate requests with nothing between them to settle at, so
    /// each resolves its own words against the clock as it is asked; the trade
    /// is argued in `documentation/10-local-ai-assistant.md` under "The mac's
    /// half". Anywhere a plan and an act share one arguments object, this must
    /// run first.
    static func settlingTheClassDay(in arguments: [String: Any],
                                    forTool definition: AssistToolDefinition,
                                    today: CalendarDay) -> [String: Any] {
        guard definition.parameters["date"] != nil else {
            return arguments
        }
        var settled: [String: Any] = arguments
        // BOTH keys, and the order of this list means nothing: each is read
        // from what arrived and written to the copy, so no key can settle
        // against another's answer. Which of the two a tool then USES is
        // `classPlan`'s decision, and it takes `date` first; settling both
        // means that decision is made the same way whether the words were
        // settled or not.
        for key in ["date", "when"] {
            let raw: String = AssistToolRunner.text(key, in: arguments)
            if raw.isEmpty {
                continue
            }
            guard let day = AssistToolRunner.day(named: raw, today: today) else {
                continue
            }
            settled[key] = day.text
        }
        return settled
    }

    /// The same arguments, with a bare clock time settled into the whole
    /// moment it means.
    ///
    /// The twin of `settlingTheClassDay`, for the tools that take a MOMENT:
    /// one that declares `when` and does not declare `date`. `schedule_deploy`
    /// and its plan twin are those two today, so `publish_class_on`'s
    /// day-shaped `when` is untouched by construction rather than by being
    /// remembered.
    ///
    /// **Called ONCE, where the call is made**, for the same reason the day is
    /// — the card holds these arguments while the teacher decides, and
    /// `approvePending` hands the very same object to `execute`. A clock time
    /// carried through would be read again against a clock that has moved, so
    /// a card shown at 06:29 and agreed to at 06:31 would schedule a different
    /// minute than the one it named. Settling here makes the moment on the
    /// card and the moment in the plist the same by construction.
    ///
    /// **It is idempotent**, which is what lets the caller settle before
    /// writing its trail line and then hand the settled call straight on:
    /// `"2026-09-20 06:30"` is not a bare time, so it is handed back untouched.
    ///
    /// Anything this cannot read is left exactly as it arrived, so a teacher
    /// still meets the runner's own refusal rather than a silent change of
    /// subject. `AssistMCPServer` deliberately calls neither settler — see the
    /// note above.
    static func settlingTheDeployMoment(in arguments: [String: Any],
                                        forTool definition: AssistToolDefinition,
                                        today: CalendarDay,
                                        now: Date,
                                        timeZone: TimeZone = TimeZone.current) -> [String: Any] {
        guard definition.parameters["when"] != nil, definition.parameters["date"] == nil else {
            return arguments
        }
        let raw: String = AssistToolRunner.text("when", in: arguments)
        if raw.isEmpty {
            return arguments
        }
        guard let moment = AssistToolRunner.momentText(
            forTimeOfDay: raw, today: today, now: now, timeZone: timeZone
        ) else {
            return arguments
        }
        var settled: [String: Any] = arguments
        settled["when"] = moment
        return settled
    }

    /// `"06:30"` → `"2026-09-20 06:30"`, and the same for `"today 06:30"` and
    /// `"tomorrow 06:30"`. Nil for anything else, including a moment that is
    /// already whole.
    ///
    /// **A bare time means the next such time, forwards, counting today while
    /// it is still to come.** That is word for word the rule
    /// `dayNamedByWeekday` already applies to a bare day word, one unit down,
    /// and it is the reading a person gives it: asked at nine in the morning
    /// for "6:30 am", a teacher means tomorrow.
    ///
    /// **The guess is never silent**, which is the reason it is allowed to be
    /// a guess at all. `schedule_deploy` waits for a button, and its card names
    /// the whole moment — weekday, date and time — before anything is written,
    /// so a teacher who meant this morning reads the day and presses Cancel.
    /// The alternative considered and rejected was "today at that time,
    /// always", which invents no rule but answers the shelf's own card with a
    /// refusal for most of the day.
    ///
    /// **An explicit day word is obeyed, even into the past.** "today 06:30"
    /// said at nine stays on today and meets `ScheduledDeploy`'s existing
    /// "…has already passed" refusal, in the teacher's own words. They named
    /// the day; the app does not move it for them.
    ///
    /// **What comes back is always a real instant, written the way
    /// `moment(named:)` reads it back** — see `text(ofMoment:timeZone:)`,
    /// which is where that is made true rather than merely intended, and what
    /// it costs on the morning the clocks go forward.
    ///
    /// The time zone is a parameter so a test can pin the answer; everything
    /// in the app passes the machine's own, which is the zone
    /// `moment(named:)` reads the settled text back in.
    static func momentText(forTimeOfDay raw: String,
                           today: CalendarDay,
                           now: Date,
                           timeZone: TimeZone = TimeZone.current) -> String? {
        var words: [String] = []
        for piece in raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
            .split(separator: " ") {
            words.append(String(piece))
        }
        var dayWord: String = ""
        if words.count == 2 {
            dayWord = words[0]
            words.removeFirst()
        }
        guard words.count == 1, AssistToolRunner.isAClockReading(words[0]) else {
            return nil
        }
        let time: String = words[0]

        switch dayWord {
        case "":
            guard let todayAt = AssistToolRunner.moment(
                on: today, atTimeOfDay: time, timeZone: timeZone
            ) else {
                return nil
            }
            if todayAt > now {
                return AssistToolRunner.text(ofMoment: todayAt, timeZone: timeZone)
            }
            return AssistToolRunner.text(
                ofTimeOfDay: time, onDayAfter: today, timeZone: timeZone
            )
        case "today":
            guard let todayAt = AssistToolRunner.moment(
                on: today, atTimeOfDay: time, timeZone: timeZone
            ) else {
                return nil
            }
            return AssistToolRunner.text(ofMoment: todayAt, timeZone: timeZone)
        case "tomorrow":
            return AssistToolRunner.text(
                ofTimeOfDay: time, onDayAfter: today, timeZone: timeZone
            )
        default:
            return nil
        }
    }

    /// The same, on the day after the one given.
    private static func text(ofTimeOfDay time: String,
                             onDayAfter today: CalendarDay,
                             timeZone: TimeZone) -> String? {
        guard let tomorrow = AssistToolRunner.shifting(today, byDays: 1),
              let moment = AssistToolRunner.moment(
                  on: tomorrow, atTimeOfDay: time, timeZone: timeZone
              ) else {
            return nil
        }
        return AssistToolRunner.text(ofMoment: moment, timeZone: timeZone)
    }

    /// A real instant, written the way `moment(named:)` reads it back.
    ///
    /// **Built from the INSTANT rather than by joining a day to a time**, and
    /// that is the whole of the difference on one night a year. On the morning
    /// the clocks go forward, 02:30 does not happen: joining the strings would
    /// hand back "2026-03-08 02:30", which is a wall time this Mac's calendar
    /// has no instant for — so `moment(named:)`, three strict `DateFormatter`
    /// patterns, reads it back as NOTHING. The consequences were all silent
    /// and all wrong: the trail line would drop its moment, the approval card
    /// would fall back to printing the raw text instead of "Sunday 8 March,
    /// 2:30 AM", and approving it would fail with the app quoting its own
    /// output back at the teacher as unreadable.
    ///
    /// `Calendar` moves a nonexistent wall time FORWARD to the instant the
    /// clocks jump to, so a teacher who asks for half two on that night is
    /// shown 3:30 AM on the card and can say no. That is the same standard the
    /// rest of this feature is held to: the app may choose, as long as it
    /// shows what it chose before anything happens.
    ///
    /// **Rejected: returning nil for a wall time that does not exist.** It is
    /// one line and it keeps the invariant too, but it answers a teacher who
    /// asked for a perfectly ordinary time with "I could not read that" — on
    /// the one night when the reason is a fact about their clock rather than
    /// about their sentence, and with nothing anywhere to explain it.
    private static func text(ofMoment moment: Date, timeZone: TimeZone) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = timeZone
        formatter.dateFormat = "yyyy-MM-dd HH:mm"
        return formatter.string(from: moment)
    }

    /// Whether the text is exactly `HH:mm` on a 24-hour clock.
    ///
    /// Deliberately narrow: this reads what `AssistCardCommand` writes, and a
    /// model that sends `"6:30"` still meets the runner's own refusal rather
    /// than having a day guessed onto a time nobody could read.
    static func isAClockReading(_ text: String) -> Bool {
        guard text.count == 5 else {
            return false
        }
        let characters: [Character] = Array(text)
        for position in 0..<5 {
            if position == 2 {
                if characters[position] != ":" {
                    return false
                }
            } else if !characters[position].isASCII || !characters[position].isNumber {
                return false
            }
        }
        guard let hour = Int(String(characters[0..<2])),
              let minute = Int(String(characters[3..<5])),
              hour <= 23, minute <= 59 else {
            return false
        }
        return true
    }

    /// A day and a time of day, as one instant in a given time zone.
    private static func moment(on day: CalendarDay,
                               atTimeOfDay time: String,
                               timeZone: TimeZone) -> Date? {
        let characters: [Character] = Array(time)
        guard AssistToolRunner.isAClockReading(time),
              let hour = Int(String(characters[0..<2])),
              let minute = Int(String(characters[3..<5])) else {
            return nil
        }
        var calendar: Calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        var components: DateComponents = DateComponents()
        components.year = day.year
        components.month = day.month
        components.day = day.day
        components.hour = hour
        components.minute = minute
        return calendar.date(from: components)
    }

    /// A day the teacher named: `2026-09-15`, or the handful of words the
    /// assistant window's fixed phrasings send straight through.
    static func day(named raw: String, today: CalendarDay) -> CalendarDay? {
        let tidied: String = raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        switch tidied {
        case "today":
            return today
        case "tomorrow":
            return shifting(today, byDays: 1)
        case "yesterday":
            return shifting(today, byDays: -1)
        default:
            if let named = AssistToolRunner.dayNamedByWeekday(tidied, from: today) {
                return named
            }
            return CalendarDay(text: raw)
        }
    }

    /// "monday" → the next Monday, counting today when today IS a Monday.
    ///
    /// **Resolved HERE rather than by the model**, which is the whole point of
    /// it existing. "Publish Monday's class" is one of the window's fixed
    /// phrasings, so the word "monday" arrives literally and never reaches the
    /// model — and a date worked out in code cannot be a date the model
    /// invented. The model can still do the conversion for a sentence a
    /// teacher phrases their own way; it is measured at 10/10 when it is told
    /// what today is, and this path does not depend on that.
    ///
    /// **Today counts as a match.** Asked on a Monday for "Monday's class", a
    /// teacher means the class they are about to teach, not the one a week
    /// away. The same reading a person would give it.
    ///
    /// Only forwards, within the next seven days. "Publish Monday's class" is
    /// said while preparing, and a teacher who means a class already taught
    /// has its Unit and Day in front of them and will say so.
    static func dayNamedByWeekday(_ lowercased: String, from today: CalendarDay) -> CalendarDay? {
        var wanted: String = lowercased
        // "monday's" and "monday" are the same request; the apostrophe belongs
        // to the phrasing, not to the day.
        for suffix in ["'s", "’s"] where wanted.hasSuffix(suffix) {
            wanted = String(wanted.dropLast(suffix.count))
        }
        var isAWeekday: Bool = false
        for name in ["monday", "tuesday", "wednesday", "thursday",
                     "friday", "saturday", "sunday"] where name == wanted {
            isAWeekday = true
        }
        if !isAWeekday {
            return nil
        }
        var candidate: CalendarDay = today
        for _ in 0...7 {
            if candidate.weekdayName.lowercased() == wanted {
                return candidate
            }
            guard let next = shifting(candidate, byDays: 1) else {
                return nil
            }
            candidate = next
        }
        return nil
    }

    /// A moment the teacher named: `2026-09-09 06:30`, in 24-hour time and in
    /// this Mac's own time zone.
    ///
    /// Deliberately strict about the FORM, and deliberately forgiving about the
    /// separator — a model that writes `T` between the date and the time has
    /// still said exactly which minute it meant, and refusing that would cost a
    /// teacher a scheduled deploy over a character.
    static func moment(named raw: String) -> Date? {
        let tidied: String = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if tidied.isEmpty {
            return nil
        }
        let patterns: [String] = ["yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm:ss"]
        for pattern in patterns {
            let formatter: DateFormatter = DateFormatter()
            formatter.locale = Locale(identifier: "en_US_POSIX")
            formatter.timeZone = TimeZone.current
            formatter.dateFormat = pattern
            if let moment = formatter.date(from: tidied) {
                return moment
            }
        }
        return nil
    }

    /// A day this many days along from another.
    static func shifting(_ day: CalendarDay, byDays offset: Int) -> CalendarDay? {
        var components: DateComponents = DateComponents()
        components.year = day.year
        components.month = day.month
        components.day = day.day
        guard let moment = CalendarDay.calendar.date(from: components),
              let moved = CalendarDay.calendar.date(byAdding: .day, value: offset, to: moment) else {
            return nil
        }
        let parts: DateComponents = CalendarDay.calendar.dateComponents(
            [.year, .month, .day], from: moved
        )
        guard let year = parts.year, let month = parts.month, let dayNumber = parts.day else {
            return nil
        }
        return CalendarDay(year: year, month: month, day: dayNumber)
    }

    // MARK: - How much to say

    /// A course runs to a couple of hundred pages — the sample course alone has
    /// 198, most of them curriculum expectations nobody is asking about.
    /// Returning all of them buries the answer and, for a small local model,
    /// fills the context before the question is even considered.
    static let mostPagesListed: Int = 60

    /// How many of each kind to name before summarising.
    static let mostListed: Int = 15

    /// How much of one page to hand back.
    static let mostCharactersRead: Int = 8000
}

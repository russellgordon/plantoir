import Foundation

/// How a run of the toolchain ended.
struct AssistSiteWorkResult {

    // MARK: - Stored properties

    let succeeded: Bool

    /// What happened, in words meant to be read to a teacher.
    let message: String

    /// Whether what stopped it was the DESTINATION — no deploy folder, no
    /// Cloudflare account — rather than anything that happened while running.
    ///
    /// The section window shows these as an alert, because they are the one
    /// kind of refusal a teacher can go and fix in course settings, and the
    /// button that raised it has no other voice. Everything else the window
    /// says through its console, which is already on screen.
    let isAboutTheDestination: Bool

    /// Whether what stopped it was ANOTHER program building or previewing the
    /// same course (#156). The message is then
    /// `AssistWording.courseIsBeingBuiltElsewhere`; `AssistToolRunner` swaps
    /// it for `courseIsBeingBuilt` when the one asking is an assistant working
    /// from another app, since the program building is the one it talks to.
    let wasBuiltElsewhere: Bool

    /// True when what refused it is a missing account or token (#1129): said
    /// in a conversation, and in a window by the banner, never by an alert.
    let isAboutAnAccount: Bool

    // MARK: - Initializer

    init(
        succeeded: Bool,
        message: String,
        isAboutTheDestination: Bool = false,
        isAboutAnAccount: Bool = false,
        wasBuiltElsewhere: Bool = false
    ) {
        self.succeeded = succeeded
        self.message = message
        self.isAboutTheDestination = isAboutTheDestination
        self.isAboutAnAccount = isAboutAnAccount
        self.wasBuiltElsewhere = wasBuiltElsewhere
    }

    // MARK: - Functions

    /// The refusal for a build another program is in the way of — raised as
    /// the window's alert (`isAboutTheDestination`, the flag the window reads
    /// for "say this in an alert", as the reference-course refusal uses it:
    /// the console has nothing to show, because nothing ran).
    static func builtElsewhere(course: Course) -> AssistSiteWorkResult {
        return AssistSiteWorkResult(
            succeeded: false,
            message: AssistWording.courseIsBeingBuiltElsewhere(course: course.displayCode),
            isAboutTheDestination: true,
            wasBuiltElsewhere: true
        )
    }

    /// A headless rebuild that did not build, read from the launcher's raw
    /// output (#471). The refusal for a section still being deployed, or any
    /// other reason `FailureExplainer` recognises, is said as the launcher's
    /// own sentence; otherwise the teacher is sent to the window to see
    /// why. Never `whereTheOutputIs`: nothing on this path has a window.
    ///
    /// Static, and taking the OUTPUT rather than a runner, so the test
    /// fixture's stub can hand it the contract's cases — the cross as it
    /// arrived included — and exercise exactly what the real path does.
    static func previewDidNotBuild(course: String, section: String, output: String) -> AssistSiteWorkResult {
        if let reason = FailureExplainer.explanation(in: output) {
            return AssistSiteWorkResult(
                succeeded: false,
                message: AssistWording.previewDidNotBuildBecause(course: course, section: section, reason: reason)
            )
        }
        return AssistSiteWorkResult(
            succeeded: false,
            message: AssistWording.previewDidNotBuildForACallerWithNoWindow(course: course, section: section)
        )
    }

    /// The answer to a rebuild that stopped at a folder Plantoir could not
    /// open (#870): a preview's words, although the run built as a deploy's.
    static func previewStopped(
        at folder: CourseFolderNotOpened, course: String, section: String
    ) -> AssistSiteWorkResult {
        return AssistSiteWorkResult(
            succeeded: false, message: folder.forAPreview().answer(course: course, section: section)
        )
    }
}

/// The two acts that leave Swift and run the toolchain: building a section's
/// preview, and putting it on the web.
///
/// A seam rather than a call, for two reasons. The app already owns this work
/// — a preview takes a port lease and a web view, a deploy narrates itself into
/// the section's console — so the window is entitled to hand the assistant its
/// own way of doing it. And a test must be able to exercise "publish tomorrow's
/// class" without starting Docker.
@MainActor
protocol AssistSiteWork {

    // MARK: - Functions

    /// `maker`: who the step of the folders the build found is made by
    /// (#899 U4d-5), the caller's `AssistToolRunner.undoMaker`.
    func rebuildPreview(course: Course, sectionNumber: Int, maker: UndoStepMaker) async -> AssistSiteWorkResult

    /// `maker`: who the deploy's step is made by (#1071 D3a), the caller's
    /// `AssistToolRunner.undoMaker`; an outside assistant's appends nothing.
    func deploy(course: Course, sectionNumber: Int, maker: UndoStepMaker) async -> AssistSiteWorkResult
}

/// The real thing: the same `preview.sh` and `deploy.sh` a teacher would run in
/// Terminal, through the same `ScriptRunner` the section's own buttons use.
///
/// The app never re-implements toolchain behaviour, and the assistant is not an
/// exception to that.
@MainActor
final class AssistToolchainWork: AssistSiteWork {

    // MARK: - Stored properties

    /// Read at call time rather than kept, so an assistant window whose folder
    /// changed under it refuses rather than working in the old one.
    private let workspace: WorkspaceModel

    /// The runner in use, so a caller can watch the output if it wants to.
    private(set) var runner: ScriptRunner = ScriptRunner()

    /// Runs a deploy against every one of the course's configured
    /// destinations — the same `MultiDestinationDeployRunner`
    /// `SectionDetailView.deployAndWait()` uses, so this headless path and
    /// the real Deploy button can never drift the way `DeployCommand.
    /// arguments` itself once warned against.
    private(set) var deployRunner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()

    /// Whether another program's SERVED preview of the course holds a deploy
    /// from here back. True for the in-app assistant (#156, unchanged);
    /// false for an outside assistant (#433, Russell 2026-10-03: "if the
    /// teacher asks Claude, Codex or GitHub Copilot to deploy, it should be allowed to go
    /// ahead, even if a preview is running"). Either way a site actually
    /// being BUILT elsewhere declines it.
    let aServedPreviewHoldsADeployBack: Bool

    // MARK: - Initializer

    init(workspace: WorkspaceModel, aServedPreviewHoldsADeployBack: Bool = true) {
        self.workspace = workspace
        self.aServedPreviewHoldsADeployBack = aServedPreviewHoldsADeployBack
    }

    // MARK: - Functions

    /// Builds the section's site.
    ///
    /// `--build-only`, deliberately. Serving the preview and putting it on
    /// screen is the section window's job: it holds the port lease and the web
    /// view, and a second server started behind its back would take a port it
    /// then could not have. So the assistant brings the built site up to date
    /// and tells the teacher where to look at it.
    func rebuildPreview(course: Course, sectionNumber: Int, maker: UndoStepMaker) async -> AssistSiteWorkResult {
        guard let workspaceURL = workspace.workspaceURL else {
            return AssistSiteWorkResult(
                succeeded: false, message: AssistToolRefusal.noWorkingFolder.message
            )
        }
        // Not while an Undo or Redo of this copy is moving the section
        // (#899 u7-12b): it waits the moment that lasts, then goes on.
        await CourseActivity.untilNoUndoMoveMeets(folderPath: workspaceURL.path, courseCode: course.code, section: sectionNumber)
        // Not while a copy of the course is being zipped (#351): a removal
        // waiting on that zip deletes the folder this would build from.
        if CourseActivity.courseIsBeingCopied(folderPath: workspaceURL.path, courseCode: course.code) {
            return AssistSiteWorkResult(
                succeeded: false, message: AssistWording.courseIsBeingCopied(course: course.code)
            )
        }
        // Nor while a folder of the course is being renamed (#899 U4b).
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspaceURL.path, courseCode: course.code) {
            return AssistSiteWorkResult(
                succeeded: false, message: CourseActivity.folderRenameIsUnderWay(course: course.code)
            )
        }

        // Recorded for ⌘Q (issue #232): the delegate cannot see this runner,
        // and a quit in the middle of it is a quit through a preview build.
        // Recorded HERE and not inside `ScriptRunner`, because a publish's own
        // `--build-only` wears the same launcher's name and is already counted
        // as the publish it belongs to. The `defer` covers every return below.
        // Its own claim (#812): a section window's start of the same section
        // holds another, and whichever ends first leaves the other recorded.
        let buildClaim: CourseActivity.PreviewBuildClaim = CourseActivity.beginPreviewBuildClaim(
            folderPath: workspaceURL.path, courseCode: course.code, sectionNumber: sectionNumber
        )
        defer {
            CourseActivity.endPreviewBuild(buildClaim)
        }

        // Taken, THEN checked (#156): the `build` lease is on disk from the
        // line above, and only a lease another program took before it counts,
        // so two that ask at once cannot both go ahead or both back off. The
        // backstop on this path, whatever the caller checked first.
        // Its own section only, since #835: the claim is this section's entry.
        if let holding = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: workspaceURL.path, courseCode: course.code, afterTaking: true, section: sectionNumber
        ) {
            WorkLeaseRegistry.noteDeclined(
                act: WorkLeaseRegistry.assistantsAct("rebuild"), courseCode: course.code,
                sectionNumber: sectionNumber, holding: holding
            )
            return AssistSiteWorkResult.builtElsewhere(course: course)
        }

        // A copy of the folder's tools the app itself started is waited
        // for, never refused (#476) — see `ToolchainReadiness.ensure`.
        await ToolchainReadiness.shared.waitUntilReady(workspaceURL)
        runner = ScriptRunner()
        runner.milestones = TaskMilestones.preview
        // The build reports the folders it found, the dates and the title
        // quotes instead of writing them, whole, in a file of this run's own
        // in the builds folder, and they land as one step of their own, Undo
        // Preview (#899 U4d-5, U4d-5b2, U4d-P2).
        let reportFile: URL = PreviewSettingsStep.newReportFile(forWorkingFolder: workspaceURL)
        runner.preflightReportFile = reportFile
        runner.whenPreflightReports = { reported in
            return PreviewSettingsStep.land(line: reported, file: reportFile, in: course, by: maker)
        }
        // `--non-interactive` (#378): nobody on this path can answer a
        // question, and one asked on a terminal nobody reads waits for ever
        // — inside the folder's workspace, where it held every later preview
        // back until the Mac was restarted.
        runner.run(
            scriptNamed: "preview.sh",
            // Not a deploy (#729): the launchers' guards say "already being
            // built", never "already being deployed", for this one.
            arguments: PreviewSettingsStep.appPreviewArguments(
                MultiDestinationDeployRunner.buildArguments(
                    courseCode: course.code, sectionNumber: sectionNumber, unattended: true, forADeploy: false
                ),
                reportFile: reportFile
            ),
            workingDirectory: workspaceURL
        )
        if let problem = runner.launchProblem {
            return AssistSiteWorkResult(succeeded: false, message: problem)
        }
        let built: Bool = await runner.waitUntilFinished()

        if !built {
            if runner.lastExitCode == 3 {
                return AssistSiteWorkResult(
                    succeeded: false,
                    message: AssistWording.previewBuildNeedsAnAnswer(
                        course: course.code, section: String(sectionNumber)
                    )
                )
            }
            // A folder that could not be opened is said in a preview's own
            // words (#870, ruling 211.4).
            if let folder = CourseFolderNotOpened.reading(theEndOf: runner) {
                return AssistSiteWorkResult.previewStopped(
                    at: folder, course: course.code, section: String(sectionNumber)
                )
            }
            // Read as the window reads it (`ScriptRunner.failureExplanation`),
            // and said without a pointer at a window this path has not got.
            return AssistSiteWorkResult.previewDidNotBuild(
                course: course.code, section: String(sectionNumber),
                output: runner.transcript.recentText(maximumCharacters: 8000)
            )
        }
        return AssistSiteWorkResult(
            succeeded: true,
            message: SiteHealthFinding.appending(
                to: AssistWording.rebuiltForACallerWithNoWindow(
                    course: course.code, section: String(sectionNumber)
                ),
                from: runner, courseDirectory: course.directoryURL
            )
        )
    }

    /// Publishes the section, building first when the built site is out of
    /// date — so what goes to students is always current.
    ///
    /// **This is the path for callers with no window.** Claude Code over MCP,
    /// and a deploy set for half six in the morning. When a section window IS
    /// open the assistant presses ITS Deploy instead, so the output lands in
    /// the console the teacher is looking at — `AssistToolRunner.deploySection`
    /// decides which, and this runs when nothing is on screen to press.
    func deploy(course: Course, sectionNumber: Int, maker: UndoStepMaker) async -> AssistSiteWorkResult {
        // The backstop on the headless path — what an MCP client and a
        // scheduled deploy take. The runner refuses first; this is here
        // because a deploy that reports success on a course kept for
        // reference is the worst direction this can fail in, and one guard in
        // one function is one edit away from being gone.
        if course.isKeptForReference {
            return AssistSiteWorkResult(
                succeeded: false,
                message: AssistWording.deployRefusedForAReferenceCourse(course: course.displayCode)
            )
        }
        guard let workspaceURL = workspace.workspaceURL else {
            return AssistSiteWorkResult(
                succeeded: false, message: AssistToolRefusal.noWorkingFolder.message
            )
        }
        // As in `rebuildPreview` (#476): the app's own copy of the folder's
        // tools is waited for, not refused. Before the wait for an Undo, so
        // that nothing is awaited between that wait and `beginPublish`: an
        // Undo could begin in the gap, and the deploy would build beside it.
        // The token store is asked here for the same reason (#1129).
        await ToolchainReadiness.shared.waitUntilReady(workspaceURL)
        await DeployTokenStates.shared.read(in: workspaceURL)
        // Not while an Undo or Redo of this copy is moving the section
        // (#899 u7-12b): it waits the moment that lasts, then goes on.
        // A recovery moving it holds the same lease (u7-10c), so this waits
        // for that too. Never `UndoLaunchRecovery.untilItHasRun()` here:
        // the assistant's server runs this, owes a recovery it never
        // starts, and would wait for good.
        await CourseActivity.untilNoUndoMoveMeets(folderPath: workspaceURL.path, courseCode: course.code, section: sectionNumber)
        if CourseActivity.courseIsBeingCopied(folderPath: workspaceURL.path, courseCode: course.code) {
            return AssistSiteWorkResult(
                succeeded: false,
                message: AssistWording.courseIsBeingCopied(course: course.code)
            )
        }
        // Nor while a folder of the course is being renamed (#899 U4b).
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspaceURL.path, courseCode: course.code) {
            return AssistSiteWorkResult(
                succeeded: false, message: CourseActivity.folderRenameIsUnderWay(course: course.code)
            )
        }
        if CourseActivity.busyDescription(folderPath: workspaceURL.path, courseCode: course.code) != nil {
            // A whole sentence, not the menu fragment `busyDescription`
            // returns. That string is written to sit under a greyed-out menu
            // item — "Available once preview completed" — and read out on its
            // own in a conversation it says nothing about what was asked for
            // or what to do about it. This refusal is the last word of a turn.
            return AssistSiteWorkResult(
                succeeded: false,
                message: AssistWording.courseIsBusy(course: course.code)
            )
        }

        // The one rule for a missing account or token (#1129), asked before
        // anything is built, of the answer read above.
        let destinations: [CourseConfiguration.DeployDestination] = course.configuration.allDeployDestinations
        if let need = DeployAccountNeed.first(
            destinations: destinations, accountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens
        ) {
            return AssistSiteWorkResult(
                succeeded: false, message: need.asText, isAboutTheDestination: true, isAboutAnAccount: true
            )
        }
        // `course` here is already the saved copy — #322's reading at the
        // call — so the deploy follows the file.
        CourseActivity.beginPublish(
            folderPath: workspaceURL.path, courseCode: course.code, sectionNumber: sectionNumber
        )
        defer {
            CourseActivity.endPublish(
                folderPath: workspaceURL.path, courseCode: course.code, sectionNumber: sectionNumber
            )
        }

        // The same take-then-check as the rebuild above (#156). Synchronous
        // from the busy check to here, so nothing of this process's own can
        // have started in between. An outside assistant's deploy asks only
        // about building (#433): a served preview does not hold it back.
        var asker: WorkLeaseFiles.Asker = .aBuild
        if !aServedPreviewHoldsADeployBack {
            asker = .anOutsideDeploy
        }
        if let holding = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: workspaceURL.path, courseCode: course.code, afterTaking: true, asker: asker,
            section: sectionNumber
        ) {
            WorkLeaseRegistry.noteDeclined(
                act: WorkLeaseRegistry.assistantsAct("deploy"), courseCode: course.code,
                sectionNumber: sectionNumber, holding: holding
            )
            return AssistSiteWorkResult.builtElsewhere(course: course)
        }

        // As the Deploy button does, once nothing can refuse the deploy and
        // before what to build is decided (#1175).
        FrontPageLeftBehind.putRight(forSection: sectionNumber, in: course)
        let buildReason: BuildFreshness.RebuildReason? = BuildFreshness.whyRebuild(course: course, sectionNumber: sectionNumber)

        // The same sequencer the Deploy button uses. Built separately
        // here once, this path sent a Cloudflare course to Netlify —
        // `--target` and `--account` were never passed, and `deploy.sh`
        // defaults to Netlify because every course written before
        // Cloudflare existed relies on that. Nothing failed; the site
        // simply went to the wrong web host.
        //
        // `unattended` (#378): nobody on this path can answer a question —
        // a site name, a surname, a token — so both legs run with
        // `--non-interactive` and a question refuses with exit 3, which
        // reaches the reply as `deployNeedsAnAnswer`. Before, the question
        // waited for ever on a terminal nobody read, and a session closed
        // meanwhile left it waiting inside the folder's workspace.
        deployRunner = MultiDestinationDeployRunner()
        await deployRunner.run(
            course: course,
            sectionNumber: sectionNumber,
            destinations: destinations,
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            workingDirectory: workspaceURL,
            buildReason: buildReason,
            unattended: true,
            maker: maker
        )

        if deployRunner.legs.first?.buildNeededAnAnswer == true {
            let message: String = AssistWording.deployNeedsAnAnswer(
                course: course.code, section: String(sectionNumber)
            )
            return AssistSiteWorkResult(succeeded: false, message: message)
        }

        // A build refused because the section was still being deployed
        // (#439) is said as itself here, not as "could not be built" — the
        // shared answer decides which.
        if let buildAnswer = MultiDestinationDeployRunner.answerWhenTheBuildDidNotFinish(
            course: course.code, section: String(sectionNumber), firstLeg: deployRunner.legs.first
        ) {
            // The findings travel even when the build failed: a missing
            // curriculum or Media folder is a likely CAUSE of the failure, and
            // over stdio there is no other way to mention it.
            var message: String = buildAnswer.message
            if let runner = deployRunner.legs.first?.runner {
                message = SiteHealthFinding.appending(to: message, from: runner, courseDirectory: course.directoryURL)
            }
            return AssistSiteWorkResult(succeeded: false, message: message)
        }

        let outcome: AssistSiteWorkResult = MultiDestinationDeployRunner.result(
            course: course.code,
            section: String(sectionNumber),
            destinationCount: destinations.count,
            outcome: deployRunner.outcome
        )
        var message: String = outcome.message
        // Taken from the FIRST leg: every destination publishes the same built
        // site, so a second leg only repeats the same findings.
        if let runner = deployRunner.legs.first?.runner {
            message = SiteHealthFinding.appending(to: message, from: runner, courseDirectory: course.directoryURL)
        }
        return AssistSiteWorkResult(
            succeeded: outcome.succeeded,
            message: message,
            isAboutTheDestination: outcome.isAboutTheDestination
        )
    }
}

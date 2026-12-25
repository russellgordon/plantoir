import Foundation

/// The APP's act of getting a section ready for the start of the year (#96);
/// Edit > Undo takes it back, through the step it wrote. The sheet calls
/// these; the MCP tools have their own path through `AssistToolRunner`, and the two share the planner, the writer
/// and the trail's words.
///
/// The order is load-bearing, and it is the plan's:
///
/// 1. re-plan from disk, and write NOTHING if the plan differs from the one on
///    screen — the teacher gets the new one to read instead;
/// 2. back the course up (`.teacher`'s: they pressed the button) and REFUSE if
///    that fails — the largest single write the app makes is not made without
///    a way back;
/// 3. stop the section's preview if it is running and nothing blocks a build,
///    and wait for it — a preview serving pages as they are rewritten serves a
///    half-changed site;
/// 4. write, as one step on the working folder's Undo list;
/// 5. write the trail line;
/// 6. start the preview again if it was running.
enum StartOfYearPreparation {

    // MARK: - Types

    /// How pressing Go ended.
    enum Outcome {

        /// Written. Carries what the sheet shows afterwards.
        case done(Done)

        /// The section changed after the plan on screen was made; nothing was
        /// written, and here is the plan as it stands now.
        case changedSinceShown(StartOfYearPlan)

        /// Nothing was written, and this sentence says why.
        case refused(String)

        /// A page could not be saved and every page was put back (#1068,
        /// drawing 26): the sheet says so and offers Try Again, which uses
        /// the copy this Go saved.
        case saveStopped(SaveThatStopped, copy: URL)

        /// The backup saved first could not be saved, so nothing was changed
        /// (ruling 222.2): the sheet says so and offers Try Again, which saves
        /// it afresh.
        case backupStopped(BackupStopped)

        /// Some pages were hidden and at least one could not be put back
        /// (#1068, drawing 26b), with the copy this Go saved.
        case leftPartWay(ChangeLeftPartWay, copy: URL)
    }

    struct Done {

        // MARK: - Stored properties

        let pagesWritten: Int
        let leftAlone: [String]
        let backupFileName: String

        /// Set when another program was building the course, so the preview
        /// was left as it was (#156).
        let previewNote: String?

        /// The front page that could not follow (#1175), said over the answer.
        let frontPageStillShows: FrontPageStillShows?
    }

    // MARK: - Functions

    /// Press Go.
    ///
    /// `backUp` is injectable so a test can make the backup fail or see why
    /// the copy is asked for; it is `CourseArchiver.backUpCourse` otherwise.
    /// The copy is Plantoir's own, saved before an action (785b-4).
    /// `copyAlreadySaved` is Try Again's (#1068): the copy the stopped Go
    /// saved, used while it is still there and the plan is the one shown.
    /// `copyToReplace` is one saved before another change finished: the new
    /// copy is saved in its place.
    /// `whenTheCopyIsSaved` is awaited once the copy is saved, before
    /// anything is planned again or written: a test holds a Go there.
    static func carryOut(
        shownFingerprint: String,
        forSection sectionNumber: Int,
        in course: Course,
        workspaceURL: URL,
        today: CalendarDay,
        copyAlreadySaved: URL? = nil,
        copyToReplace: URL? = nil,
        backUp: (Course, URL, BackupOccasion) async throws -> URL = { course, coursesDirectoryURL, occasion in
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
        },
        whenTheCopyIsSaved: () async -> Void = {}
    ) async -> Outcome {
        let folderPath: String = workspaceURL.path
        let scheduled: Date? = ScheduledDeploy.nextRun(
            courseCode: course.code, sectionNumber: sectionNumber, inWorkingFolder: workspaceURL
        )

        // 0. Not while a Rename folder holds the course (#1065), asked
        // before the deploy; nothing is re-planned, backed up or written.
        if CourseActivity.courseIsRenamingAFolder(folderPath: folderPath, courseCode: course.code) {
            noteNotDone("folderRenameUnderWay", course: course, section: sectionNumber)
            return .refused(CourseActivity.folderRenameIsUnderWay(course: course.displayCode))
        }

        // Not while the course is being deployed, by this app or another
        // program (#1152): the sheet may have been opened before the deploy
        // began (the review's L3).
        if CourseActivity.courseIsBeingDeployedAtThePress(folderPath: folderPath, courseCode: course.code) {
            noteNotDone("deployUnderWay", course: course, section: sectionNumber)
            return .refused(StartOfYearWording.deployUnderWay(course: course.displayCode))
        }

        // 1. Re-plan from disk.
        let planned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL,
            today: today, scheduledDeploy: scheduled
        )
        let plan: StartOfYearPlan
        switch planned {
        case .failure(let problem):
            noteNotDone(problem.trailReason, course: course, section: sectionNumber)
            return .refused(problem.sentence)
        case .success(let fresh):
            plan = fresh
        }
        if plan.fingerprint != shownFingerprint {
            noteNotDone("changedSinceShown", course: course, section: sectionNumber)
            return .changedSinceShown(plan)
        }
        if plan.changesNothing {
            noteNotDone("nothingToDo", course: course, section: sectionNumber)
            return .refused(StartOfYearWording.nothingToDo(
                first: plan.firstClass.displayTitle, nouns: plan.noun.plural
            ))
        }

        // 2. From here a quit waits for the whole of this Go, its copy
        // included (#912 pm-7; Russell, 2026-12-12, round 7 Q8), as it waits
        // for a Rename folder's swap: nothing is asked, not even about the
        // copy (`CourseActivity.copiesAQuitAsksAbout`), and the sheet's
        // wheel keeps turning. Ended on every way out.
        let run: CourseActivity.StartOfYearRunRecord = CourseActivity.beginStartOfYearRun(
            folderPath: course.workingFolderPath, courseCode: course.code
        )
        defer {
            CourseActivity.endStartOfYearRun(run)
        }

        // 2b. A backup, or nothing.
        let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses", isDirectory: true)
        let backupURL: URL
        if let copyAlreadySaved, FileManager.default.fileExists(atPath: copyAlreadySaved.path) {
            backupURL = copyAlreadySaved
        } else {
            do {
                backupURL = try await CourseArchiver.$copyToReplace.withValue(copyToReplace) {
                    return try await backUp(course, coursesDirectoryURL, .beforeAnAction)
                }
            } catch {
                noteNotDone("backupFailed", course: course, section: sectionNumber)
                return .backupStopped(BackupStopped(course: course.displayCode, notDone: .nothingChanged, error: error))
            }
        }
        await whenTheCopyIsSaved()

        // 2a. The zip runs off the main actor (#351) and can take a minute:
        // the teacher can edit a page in Obsidian meanwhile. Planned again
        // and held to what they were shown, as step 1 does, so nothing is
        // written from a plan the backup outlived.
        let replanned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL,
            today: today, scheduledDeploy: scheduled
        )
        if case .success(let afterTheBackup) = replanned, afterTheBackup.fingerprint != shownFingerprint {
            noteNotDone("changedSinceShown", course: course, section: sectionNumber)
            return .changedSinceShown(afterTheBackup)
        }
        if case .failure(let problem) = replanned {
            noteNotDone(problem.trailReason, course: course, section: sectionNumber)
            return .refused(problem.sentence)
        }

        // 3. Stop the preview, unless another program holds the course — its
        // build is not ours to end, and a preview stopped now could not be
        // started again (#156).
        let blocked: WorkLeaseFiles.Holding? = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: folderPath, courseCode: course.code, afterTaking: false
        )
        let controller: SectionWindowControllers.Controller? = SectionWindowControllers.shared.controller(
            folderPath: folderPath, courseCode: course.code, sectionNumber: sectionNumber
        )
        var wasRunning: Bool = false
        if blocked == nil, let controller, controller.isPreviewRunning() {
            wasRunning = true
            await controller.stopPreview()
        }

        // 4. Write, through the door (#899, U3), the list read off the main
        // actor first.
        await JournaledStep.readTheListAhead(forWorkingFolderAt: course.workingFolderURL)
        let applied: (change: AssistChange, leftAlone: [String], frontPage: SectionIndexPointer.Following)
        do {
            applied = try await StartOfYearPlanner.apply(plan, in: course)
        } catch {
            let asked: SaveThatStopped.Change = .madeReady(course: course.displayCode, section: sectionNumber)
            if var left = ChangeLeftPartWay.from(error, change: asked, course: course, section: sectionNumber) {
                ActivityTrail.note(
                    .startOfTheYearNotDone,
                    ActivityTrail.startOfYearStoppedPartWayLine(source: "app", backupFileName: backupURL.lastPathComponent),
                    course: course.code, section: sectionNumber
                )
                // The preview waits for the teacher's answer.
                left.previewWasStopped = wasRunning
                return .leftPartWay(left, copy: backupURL)
            }
            if wasRunning, let controller {
                controller.startPreview()
            }
            if ChangeLeftPartWay.isSomeOfItMade(error) {
                // The list could not be read again, so there is nothing to
                // put it right from here: only the fact.
                ActivityTrail.note(
                    .startOfTheYearNotDone,
                    ActivityTrail.startOfYearStoppedPartWayLine(source: "app", backupFileName: backupURL.lastPathComponent),
                    course: course.code, section: sectionNumber
                )
                return .refused(ChangeLeftPartWay.Wording.onlyPartlyReady(
                    course: course.displayCode, section: String(sectionNumber)
                ))
            }
            noteNotDone("writeFailed", course: course, section: sectionNumber)
            if let stopped = SaveThatStopped.from(
                error, change: asked,
                course: course.displayCode, workingFolder: workspaceURL
            ) {
                return .saveStopped(stopped, copy: backupURL)
            }
            // Stopped before the step: the title and that nothing was changed.
            return .saveStopped(SaveThatStopped(title: asked.title(noun: .class), row: nil), copy: backupURL)
        }

        // 5. The trail.
        ActivityTrail.note(
            .sectionMadeReadyForTheStartOfTheYear,
            ActivityTrail.sectionMadeReadyLine(
                source: "app",
                classes: plan.classChangeCount,
                otherPagesByReason: plan.otherChangesByReason,
                leftAsTheyWere: plan.publishPlan.noRoomForAKey.count + applied.leftAlone.count,
                backupFileName: backupURL.lastPathComponent,
                previewRebuilt: wasRunning,
                noun: course.configuration.classNoun
            ),
            course: course.code, section: sectionNumber
        )

        // 6. The preview back up, built from what is on disk now.
        if wasRunning, let controller {
            controller.startPreview()
        }

        var previewNote: String? = nil
        if blocked != nil {
            previewNote = AssistWording.courseIsBeingBuiltElsewhere(course: course.displayCode)
        }
        return .done(Done(
            pagesWritten: max(0, plan.changeCount - applied.leftAlone.count),
            leftAlone: applied.leftAlone,
            backupFileName: backupURL.lastPathComponent,
            previewNote: previewNote,
            frontPageStillShows: FrontPageStillShows.from(
                applied.frontPage, change: .madeReady(course: course.displayCode), course: course, sectionNumber: sectionNumber
            )
        ))
    }

    /// Try Again on a front page that could not follow (#1175): nothing but
    /// the front page is written, and no Undo step is made. Undo of Get Ready
    /// puts it back, as its step says. Nil once it is right; a running
    /// preview is then stopped and started again, as Go does, unless
    /// something is under way that would refuse the start.
    static func tryTheFrontPageAgain(_ behind: FrontPageStillShows, in course: Course) async -> FrontPageStillShows? {
        let folderPath: String = course.workingFolderPath
        SectionMenuActivity.begin(folderPath: folderPath, courseCode: course.code, sectionNumber: behind.sectionNumber)
        defer {
            SectionMenuActivity.end(folderPath: folderPath, courseCode: course.code, sectionNumber: behind.sectionNumber)
        }
        let frontPage: SectionIndexPointer.Following = SectionIndexPointer.repointIndex(
            forSection: behind.sectionNumber, in: course
        )
        SectionVerbs.noteRan(
            .getReadyForTheStartOfTheYear, ending: frontPage.savedFile == nil ? "changed nothing" : "carried out",
            counts: "the front page only", courseCode: course.code, sectionNumber: behind.sectionNumber,
            noun: course.configuration.classNoun
        )
        let blocked: WorkLeaseFiles.Holding? = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: folderPath, courseCode: course.code, afterTaking: false
        )
        // Asked as Go asks: a preview stopped now would not start again.
        let mustWait: Bool = CourseActivity.courseIsRenamingAFolder(folderPath: folderPath, courseCode: course.code)
            || CourseActivity.courseIsBeingDeployedAtThePress(folderPath: folderPath, courseCode: course.code)
            || CourseActivity.courseIsBeingCopied(folderPath: folderPath, courseCode: course.code)
        if frontPage.savedFile != nil, blocked == nil, !mustWait,
           let controller = SectionWindowControllers.shared.controller(
               folderPath: folderPath, courseCode: course.code, sectionNumber: behind.sectionNumber
           ), controller.isPreviewRunning() {
            await controller.stopPreview()
            controller.startPreview()
        }
        return FrontPageStillShows.from(
            frontPage, change: behind.change, course: course, sectionNumber: behind.sectionNumber
        )
    }

    // MARK: - Private helpers

    private static func noteNotDone(_ reason: String, course: Course, section: Int) {
        ActivityTrail.note(
            .startOfTheYearNotDone,
            ActivityTrail.startOfYearNotDoneLine(source: "app", reason: reason),
            course: course.code, section: section
        )
    }
}

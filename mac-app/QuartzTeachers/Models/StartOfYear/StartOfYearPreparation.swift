import Foundation

/// The APP's act of getting a section ready for the start of the year, and of
/// taking it back (#96). The sheet calls these; the MCP tools have their own
/// path through `AssistToolRunner`, and the two share the planner, the writer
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
/// 4. write;
/// 5. hold the undo;
/// 6. write the trail line;
/// 7. start the preview again if it was running.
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

        /// The door stopped PART WAY (#899, Russell's ruling of 2026-11-26):
        /// some pages went into draft and at least one could not be put
        /// back, so the section is neither as it was nor as planned. The
        /// sheet offers to restore the whole course from the backup made a
        /// moment before (`startOfYear.wording.stoppedPartWay`). A stop
        /// that changed nothing stays `refused(writeFailed)`.
        case stoppedPartWay(StoppedPartWay)
    }

    /// What the sheet needs to offer the restore after a part-way stop.
    struct StoppedPartWay {

        // MARK: - Stored properties

        let sectionNumber: Int

        /// The course's folder name, as the backup and the sidebar know it.
        let courseCode: String

        /// The course as a teacher reads it in a sentence.
        let courseDisplayCode: String

        /// The backup made before anything was written, as Restore from
        /// Backup… lists it: what Restore Course restores. Made with the
        /// outcome, so the offer is never shown without one (review 1, LOW 1).
        let backupItem: BackupItem

        /// Go stopped this section's preview before it wrote. It is not
        /// started again until the offer is answered (review 1, HIGH 1): a
        /// preview running would make the whole-course restore refuse the
        /// course as busy. Leave As It Is starts it again; Restore Course
        /// starts it again after the restore.
        let previewWasStopped: Bool

        /// The hidden names under which what a page held before is kept
        /// beside it (`JournaledStepError.leftPartWay`). Carried for the
        /// trail and the next piece; the sheet names no hidden file
        /// (Russell, 2026-11-26: "Way too technical.").
        let keptOriginals: [String]

        // MARK: - Computed properties

        var backupURL: URL {
            return backupItem.fileURL
        }

        var backupFileName: String {
            return backupItem.fileURL.lastPathComponent
        }
    }

    struct Done {

        // MARK: - Stored properties

        let pagesWritten: Int
        let leftAlone: [String]
        let backupFileName: String

        /// Set when another program was building the course, so the preview
        /// was left as it was (#156).
        let previewNote: String?
    }

    /// How an undo ended.
    struct Undone {

        // MARK: - Stored properties

        let putBack: Int
        let skipped: [URL]
    }

    // MARK: - Functions

    /// Press Go.
    ///
    /// `backUp` is injectable so a test can make the backup fail or see why
    /// the copy is asked for; it is `CourseArchiver.backUpCourse` otherwise.
    /// The copy is Plantoir's own, saved before an action (785b-4).
    /// `whenTheCopyIsSaved` is awaited once the copy is saved, before
    /// anything is planned again or written: a test holds a Go there.
    static func carryOut(
        shownFingerprint: String,
        forSection sectionNumber: Int,
        in course: Course,
        workspaceURL: URL,
        today: CalendarDay,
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

        // Not while this app is deploying the course: the sheet may have
        // been opened before the deploy began (the review's L3).
        if CourseActivity.coursePublishIsRunning(folderPath: folderPath, courseCode: course.code) {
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
        do {
            backupURL = try await backUp(course, coursesDirectoryURL, .beforeAnAction)
        } catch {
            noteNotDone("backupFailed", course: course, section: sectionNumber)
            return .refused(StartOfYearWording.backupFailed(course: course.displayCode))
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
        let applied: (change: AssistChange, leftAlone: [String])
        do {
            applied = try await StartOfYearPlanner.apply(plan, in: course)
        } catch JournaledStepError.leftPartWay(_, _, let keptOriginals) {
            // Part way: pages went into draft and could not all be put back.
            // Not "nothing was changed" on the trail, and the sheet offers
            // the backup (#899).
            ActivityTrail.note(
                .startOfTheYearNotDone,
                ActivityTrail.startOfYearStoppedPartWayLine(
                    source: "app", keptCount: keptOriginals.count, backupFileName: backupURL.lastPathComponent
                ),
                course: course.code, section: sectionNumber
            )
            // The backup as Restore from Backup… lists it. Go's own backup
            // name is always one `BackupItem.from` reads; if it ever were
            // not, the offer is not made, and the sheet says the sentence
            // that is true without it (the backup holds the course as it
            // was), with the preview started again as for any refusal.
            guard let backupItem = BackupItem.from(fileURL: backupURL, courseCode: course.code) else {
                if wasRunning, let controller {
                    controller.startPreview()
                }
                return .refused(StartOfYearWording.writeFailed(backup: backupURL.lastPathComponent))
            }
            // The preview is NOT started again here (review 1, HIGH 1): it
            // waits for the teacher's answer to the offer.
            return .stoppedPartWay(StoppedPartWay(
                sectionNumber: sectionNumber,
                courseCode: course.code,
                courseDisplayCode: course.displayCode,
                backupItem: backupItem,
                previewWasStopped: wasRunning && controller != nil,
                keptOriginals: keptOriginals
            ))
        } catch {
            noteNotDone("writeFailed", course: course, section: sectionNumber)
            if wasRunning, let controller {
                controller.startPreview()
            }
            return .refused(StartOfYearWording.writeFailed(backup: backupURL.lastPathComponent))
        }

        // 5. Hold the undo.
        StartOfYearUndoRegistry.shared.record(
            StartOfYearUndoRegistry.Entry(
                change: applied.change,
                backupFileName: backupURL.lastPathComponent,
                visibilityAfter: StartOfYearUndoRegistry.visibilitySnapshot(
                    forSection: sectionNumber, in: course, workspaceURL: workspaceURL
                ),
                scheduledDeploy: scheduled
            ),
            folderPath: folderPath, courseCode: course.code, sectionNumber: sectionNumber
        )

        // 6. The trail.
        ActivityTrail.note(
            .sectionMadeReadyForTheStartOfTheYear,
            ActivityTrail.sectionMadeReadyLine(
                source: "app",
                classes: plan.classChangeCount,
                otherPagesByReason: plan.otherChangesByReason,
                leftAsTheyWere: plan.publishPlan.noRoomForAKey.count + applied.leftAlone.count,
                backupFileName: backupURL.lastPathComponent,
                previewRebuilt: wasRunning
            ),
            course: course.code, section: sectionNumber
        )

        // 7. The preview back up, built from what is on disk now.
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
            previewNote: previewNote
        ))
    }

    /// The files an undo would put back, and the ones it would leave because
    /// they changed after the change was made — asked before the teacher
    /// agrees, so the undo sheet can list both.
    ///
    /// Sorted by the undo's own rule, `AssistUndoVerdict.of` (#555), so the
    /// sheet cannot call a page "left alone" that the undo then treats as
    /// back already. A file already as it was before the change is in
    /// neither list: the undo writes nothing to it and does not count it as
    /// put back, so the sheet's count and the finished undo's agree.
    static func whatAnUndoWouldDo(_ entry: StartOfYearUndoRegistry.Entry) -> (putBack: [URL], skipped: [URL]) {
        var putBack: [URL] = []
        var skipped: [URL] = []
        for file in entry.change.files {
            let verdict: AssistUndoVerdict = AssistUndoVerdict.of(file)
            if verdict == .putBack {
                putBack.append(file.fileURL)
            } else if verdict == .leftAlone {
                skipped.append(file.fileURL)
            }
        }
        return (putBack, skipped)
    }

    /// Take the held change back: stop the preview, put the files back by the
    /// assistant's own skip rule, write the trail line, start the preview.
    static func undo(
        _ entry: StartOfYearUndoRegistry.Entry,
        forSection sectionNumber: Int,
        in course: Course,
        workspaceURL: URL
    ) async -> Undone {
        let folderPath: String = workspaceURL.path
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

        let history: AssistChangeHistory = AssistChangeHistory()
        history.record(entry.change)
        let result: AssistUndoResult = history.undo()

        // Offered once. A partial undo is not offered again: the pages it put
        // back no longer match what the change left, so the section is no
        // longer the one the undo was made for, and the rest is the
        // backup's job — the sentence after it names the backup.
        StartOfYearUndoRegistry.shared.forget(
            folderPath: folderPath, courseCode: course.code, sectionNumber: sectionNumber
        )

        ActivityTrail.note(
            .startOfTheYearChangeUndone,
            ActivityTrail.startOfYearUndoneLine(
                source: "app", putBack: result.restored.count, leftAsTheyAre: result.skipped.count
            ),
            course: course.code, section: sectionNumber
        )

        if wasRunning, let controller {
            controller.startPreview()
        }
        return Undone(putBack: result.restored.count, skipped: result.skipped)
    }

    /// Leave As It Is, after a part-way stop: nothing is changed, and the
    /// preview Go stopped is started again, as it would have been (#899,
    /// review 1, HIGH 1). Called once: the sheet's model answers the offer
    /// only once.
    static func leaveAsItIs(_ stopped: StoppedPartWay, workspaceURL: URL) {
        guard stopped.previewWasStopped else {
            return
        }
        let controller: SectionWindowControllers.Controller? = SectionWindowControllers.shared.controller(
            folderPath: workspaceURL.path, courseCode: stopped.courseCode, sectionNumber: stopped.sectionNumber
        )
        if let controller, !controller.isPreviewRunning() {
            controller.startPreview()
        }
    }

    /// The sentence Restore Course is held back with while this app is
    /// deploying the course, or nil. A deploy cannot be stopped safely, so
    /// the restore waits for it: the existing busy sentence, which is true.
    static func deployHoldsTheRestore(_ stopped: StoppedPartWay, workspaceURL: URL) -> String? {
        guard CourseActivity.coursePublishIsRunning(folderPath: workspaceURL.path, courseCode: stopped.courseCode) else {
            return nil
        }
        return WholeCourseRestore.sentence(for: WholeCourseRestore.Refusal.busy, courseCode: stopped.courseCode, assistant: nil)
    }

    /// Restore Course, after a part-way stop (#899, review 1, HIGH 1, the
    /// director's decision 2): the course's running previews are stopped
    /// first, the way Go stops the section's own (a preview can always be
    /// started again, so nothing is asked); the whole-course restore runs,
    /// the one Restore from Backup… runs; then each preview stopped, Go's
    /// own included, is started again once, if the course as it now is
    /// still has that section. While another program holds the course
    /// nothing is stopped: the restore refuses that with its own sentence,
    /// and a preview stopped then could not be started again (#156).
    static func restoreCourse(
        _ stopped: StoppedPartWay,
        in course: Course,
        workspaceURL: URL,
        restore: (BackupItem) async -> Void
    ) async {
        let folderPath: String = workspaceURL.path
        var previewsToStart: [Int] = []
        if stopped.previewWasStopped {
            previewsToStart.append(stopped.sectionNumber)
        }
        let blocked: WorkLeaseFiles.Holding? = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: folderPath, courseCode: course.code, afterTaking: false
        )
        if blocked == nil {
            let showing: [Int] = SectionWindowControllers.shared.sectionsShowing(
                folderPath: folderPath, courseCode: course.code
            )
            for sectionNumber in showing {
                let controller: SectionWindowControllers.Controller? = SectionWindowControllers.shared.controller(
                    folderPath: folderPath, courseCode: course.code, sectionNumber: sectionNumber
                )
                if let controller, controller.isPreviewRunning() {
                    await controller.stopPreview()
                    if !previewsToStart.contains(sectionNumber) {
                        previewsToStart.append(sectionNumber)
                    }
                }
            }
        }

        await restore(stopped.backupItem)

        var sectionsNow: [Int] = course.sectionNumbers
        if let saved = try? course.asSavedNow() {
            sectionsNow = saved.sectionNumbers
        }
        for sectionNumber in previewsToStart {
            if !sectionsNow.contains(sectionNumber) {
                continue
            }
            let controller: SectionWindowControllers.Controller? = SectionWindowControllers.shared.controller(
                folderPath: folderPath, courseCode: course.code, sectionNumber: sectionNumber
            )
            if let controller, !controller.isPreviewRunning() {
                controller.startPreview()
            }
        }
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

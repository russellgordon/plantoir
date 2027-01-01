import Foundation

/// Renaming a course's word for a unit — "Unit" to "Module", say — after the
/// course is already in use.
///
/// The word is chosen when a course is made and the ready-made pages are
/// poured in it (`ClassPageTerm`, `scripts/class_pages.py`). Changing it
/// later means every class page's name, its frontmatter title and every
/// wikilink pointing at it, across every section and every shared folder —
/// which is `ClassInsertionPlanner`'s rename widened from one section to a
/// course, and the part that made it wait was not the count (a course holds
/// under a hundred class pages) but the lack of a way back. So:
///
/// * **The plan says what would happen before anything does**, and refuses
///   outright when a page already sits where a renamed page would go — the
///   alternative, skipping it, leaves two numbering schemes in one section.
/// * **Every page is read before any is touched.** A page that cannot be read
///   (an iCloud-evicted file, say) refuses the whole rename rather than being
///   skipped: the configuration would otherwise say "Module" while that page
///   still said "Unit", recognised by nothing — the exact silent failure
///   `unit_word` exists to prevent.
/// * **The whole rename is ONE step through the Undo door** (#899 U4d-3, in
///   `SpecialFolderRenamer.rename`'s shape): each page MOVED to its new name,
///   never copied and deleted, with its new text named at the new name; each
///   page whose links change written from the text read; `unit_word` set in
///   the same step. Whole or absent, so a rename no longer stops part way.
/// * **No record is written** (#899 u7-19, M0): the list's recovery settles
///   a stopped rename all or none. A record an older version left is read
///   the next time the sheet opens, believed only when the disk agrees, and
///   that rename is still finished by running it again with the same word.
/// * **The undo is renaming it back** — the operation is its own inverse — and
///   a backup of the whole course is saved first as the last resort. Restoring
///   that backup replaces every page, edits since included, which is why the
///   backup is the last resort and not the undo.
///
/// The word never touches a teacher's prose: "by the end of Unit 3" in a page
/// body, or a task called "Unit 2 Test", keeps its word — the 2026-09-01
/// decision that the rewrite runs only over content Plantoir ships. The
/// sentences are `UnitWordRenameWording`; the cases both suites run are in
/// `contracts/class-planning.json` → `renamingTheUnitWord`.
///
/// **The walking and moving run off the main actor**, like the folder
/// rename beside it: a course's pages are read three times over (the plan,
/// the pre-read, the links), and on an iCloud-backed vault an evicted page
/// downloads on read. Everything here therefore works from
/// `UnitWordRenameCourseFacts` — the five things it needs to know about a
/// course, copied out on the main actor — rather than from the course
/// itself. Only the backup (a subprocess) and the configuration's part of
/// the step (the observable model) stay on the main actor; the pages are
/// planned and the step is made off it (`carryOut`), and
/// `rename(_:in:coursesDirectoryURL:)` strings the pieces together for
/// callers that do not care.
nonisolated enum UnitWordRenamer {

    // MARK: - Stored properties

    /// A test's seam: called once every page the step changes has been read
    /// and before anything is handed to the step, the moment between a
    /// write planned from the bytes read (`plannedFrom:`) and one that reads
    /// its before when it is planned.
    nonisolated static let afterThePlanIsReadSeam: LockedValue<(@Sendable () -> Void)?> = LockedValue(nil)

    /// `afterThePlanIsReadSeam`'s value, read and written under its lock (#1094).
    nonisolated static var afterThePlanIsRead: (@Sendable () -> Void)? {
        get {
            return afterThePlanIsReadSeam.value
        }
        set {
            afterThePlanIsReadSeam.value = newValue
        }
    }

    // MARK: - Functions

    /// Why this word cannot replace the current one, or nil when it can.
    /// Pure, so the rules can be tested without a course on disk.
    ///
    /// A change of capitalisation alone IS a rename here — "unit" to "Unit"
    /// changes what every new class page is called — so only the identical
    /// word is refused as unchanged. The move that carries it out is safe on a
    /// case-insensitive volume because it is a move, not a copy and delete.
    ///
    /// `interruptedTarget` is the word a stopped rename was heading for. While
    /// one is under way, only THAT word is accepted: any other would plan from
    /// the old word alone, leave the pages already moved matching neither, and
    /// end with three words in one course.
    static func problem(renaming oldWord: String, to rawNewWord: String, interruptedTarget: String? = nil) -> String? {
        let newWord: String = rawNewWord.trimmingCharacters(in: .whitespaces)
        if let interruptedTarget {
            if newWord == interruptedTarget {
                return nil
            }
            return UnitWordRenameWording.problemMustFinishFirst(target: interruptedTarget)
        }
        if newWord.isEmpty {
            return UnitWordRenameWording.problemEmpty
        }
        if newWord == oldWord {
            return UnitWordRenameWording.problemUnchanged
        }
        return ClassPageTerm.problem(with: newWord)
    }

    /// What renaming would do. Changes nothing.
    static func plan(
        from oldWord: String,
        to rawNewWord: String,
        facts: UnitWordRenameCourseFacts
    ) -> UnitWordRenamePlan {
        let newWord: String = ClassPageTerm.cleaned(rawNewWord)
        let fileManager: FileManager = FileManager.default
        var renames: [UnitWordPageRename] = []
        var linkMap: [String: String] = [:]
        var problems: [String] = []
        var sectionsTouched: [Int] = []

        for page in classFolderPages(facts: facts) {
            if let numbers = UnitDay(pageTitle: page.title, naming: ClassPageNaming(word: oldWord, scheme: facts.scheme)) {
                let newTitle: String = UnitDay(
                    unit: numbers.unit, day: numbers.day,
                    naming: ClassPageNaming(word: newWord, scheme: facts.scheme)
                ).title
                linkMap[page.title] = newTitle
                if newTitle == page.title {
                    // Already exactly what it should be — a change of
                    // capitalisation being finished after a stop. Nothing to
                    // move; the old-word links above still need following.
                    continue
                }
                // Joined as Strings, so a word with an accent keeps the
                // bytes it was typed with (#899 U4d-0a, `UndoPlacePath`).
                let toURL: URL = UndoPlacePath.url(forPath: UndoPlacePath.join(
                    root: UndoPlacePath.parent(of: page.fileURL.path), relative: newTitle + ".md"
                ))
                // Something else already there refuses everything. On a
                // case-insensitive volume a destination differing from its
                // source only in case "exists" because it IS the source, so
                // the filesystem is asked whether the two are one file rather
                // than whether the names match.
                if fileManager.fileExists(atPath: toURL.path) && !isTheSameFile(page.fileURL, toURL) {
                    problems.append(UnitWordRenameWording.problemPageInTheWay(
                        courseCode: facts.code, sectionNumber: page.sectionNumber, name: newTitle
                    ))
                }
                renames.append(UnitWordPageRename(
                    sectionNumber: page.sectionNumber,
                    from: page.title, to: newTitle,
                    fromURL: page.fileURL, toURL: toURL
                ))
                if !sectionsTouched.contains(page.sectionNumber) {
                    sectionsTouched.append(page.sectionNumber)
                }
            } else if let numbers = UnitDay(pageTitle: page.title, naming: ClassPageNaming(word: newWord, scheme: facts.scheme)) {
                // Already under the new word — a rename that stopped part
                // way. Links to its OLD name still need following.
                let oldTitle: String = UnitDay(
                    unit: numbers.unit, day: numbers.day,
                    naming: ClassPageNaming(word: oldWord, scheme: facts.scheme)
                ).title
                linkMap[oldTitle] = page.title
            }
        }
        sectionsTouched.sort()

        if !problems.isEmpty {
            renames = []
            sectionsTouched = []
        }
        return UnitWordRenamePlan(
            courseCode: facts.code,
            from: oldWord,
            to: newWord,
            renames: renames,
            linkMap: linkMap,
            linksToRewrite: countLinks(to: linkMap, facts: facts),
            sectionsTouched: sectionsTouched,
            problems: problems
        )
    }

    /// What the sheet shows before a word has been typed: the pages that
    /// carry the current word, by section, and the links that point at them.
    /// The same walk the plan makes, without a destination to check.
    static func survey(facts: UnitWordRenameCourseFacts) -> UnitWordSurvey {
        var pages: Int = 0
        var sections: [Int] = []
        var names: [String: String] = [:]
        for page in classFolderPages(facts: facts) {
            if UnitDay(pageTitle: page.title, naming: ClassPageNaming(word: facts.currentWord, scheme: facts.scheme)) == nil {
                continue
            }
            pages += 1
            names[page.title] = page.title
            if !sections.contains(page.sectionNumber) {
                sections.append(page.sectionNumber)
            }
        }
        sections.sort()
        return UnitWordSurvey(pages: pages, sections: sections, links: countLinks(to: names, facts: facts))
    }

    /// Every page's text, read before anything moves. Forces an iCloud
    /// download while nothing has changed, and turns an unreadable page into
    /// a refusal rather than a gap.
    static func readEveryPage(of plan: UnitWordRenamePlan) throws -> [String] {
        var texts: [String] = []
        for rename in plan.renames {
            guard let text = try? String(contentsOf: rename.fromURL, encoding: .utf8) else {
                throw UnitWordRenameProblem(
                    sentence: UnitWordRenameWording.problemPageUnreadable(
                        courseCode: plan.courseCode, sectionNumber: rename.sectionNumber, name: rename.from
                    ),
                    pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
                )
            }
            texts.append(text)
        }
        return texts
    }

    /// The work itself, after the pages have been read and the backup made
    /// (#899 U4d-3): ONE step, in `SpecialFolderRenamer.rename`'s shape. Every
    /// page change is planned from what was read (`planPages`, off the main
    /// actor), `unit_word` by `planRecordOnDisk` in the same step (here, on
    /// the main actor, as `CourseSettingsView.renameFolder` plans it), and
    /// the step made off the main actor (`SpecialFolderRenamer.make`). Whole or absent: nothing on disk changes
    /// unless all of it does, so a rename can no longer stop part way.
    ///
    /// No record is written (#899 u7-19, M0): the list's recovery settles a
    /// stopped rename all or none. A record an older version left is
    /// cleared once the step is made.
    ///
    /// Throws `UnitWordRenameProblem`; its `changedTheCourse` is true only
    /// when the door left the step part way.
    @MainActor
    static func carryOut(
        _ plan: UnitWordRenamePlan,
        in course: Course,
        backupURL: URL,
        claim: CourseActivity.UnitWordRenameClaim? = nil
    ) async throws -> UnitWordRenameOutcome {
        // Every window and the assistant know a rename of the word is under
        // way from its `CourseActivity` claim (#899 u7-19b). The caller's
        // claim, taken before its plan, or this run's own, let go here.
        var ownClaim: CourseActivity.UnitWordRenameClaim? = nil
        if claim == nil {
            guard let taken = CourseActivity.beginUnitWordRename(
                folderPath: course.workingFolderPath, courseCode: course.code
            ) else {
                throw refusedWhileAnotherRenameRuns(course)
            }
            ownClaim = taken
        }
        defer {
            if let ownClaim {
                CourseActivity.endUnitWordRename(ownClaim)
            }
        }
        if let problem = plan.problems.first {
            throw UnitWordRenameProblem(sentence: problem, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false)
        }
        let courseFacts: UnitWordRenameCourseFacts = facts(for: course)
        let step: JournaledStep = JournaledStep(
            course: course, section: nil, maker: UndoStepMaker.sheet("renameUnitWord"), holds: "course"
        )

        // The pages, off the main actor: a course's pages are read again here,
        // and on an iCloud-backed vault an evicted page downloads on read.
        let pages: UnitWordPlannedPages = try await Task.detached(priority: .userInitiated) {
            return try UnitWordRenamer.planPages(plan, facts: courseFacts, into: step)
        }.value

        // The word, in the same step.
        let newWord: String = plan.to
        let change: ([String: Any]) -> [String: Any] = { values in
            var updated: [String: Any] = values
            updated["unit_word"] = newWord
            return updated
        }
        let plannedSettings: CourseConfiguration.PlannedWrite
        do {
            plannedSettings = try course.configuration.planRecordOnDisk(change, at: course.configFileURL, into: step)
        } catch {
            throw UnitWordRenameProblem(
                sentence: error.localizedDescription, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
            )
        }

        do {
            try await SpecialFolderRenamer.make(step)
        } catch let stopped as JournaledStepError {
            var leftPartWay: Bool = false
            if case .leftPartWay = stopped {
                leftPartWay = true
            }
            var sentence: String = stopped.localizedDescription
            if RefusedForAnotherChange.isAnotherChangeUnderWay(stopped) {
                sentence = RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(
                    course: course.displayCode, listIsBusy: RefusedForAnotherChange.listIsBusy(stopped)
                ))
            } else if !leftPartWay {
                noteNotRenamed(course, report: stopped)
                if let reason = whyNothingWasRenamed(stopped, step: step) {
                    throw UnitWordRenameProblem.nothingRenamed(because: reason)
                }
            }
            throw UnitWordRenameProblem(
                sentence: sentence, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: leftPartWay
            )
        } catch {
            throw UnitWordRenameProblem(
                sentence: error.localizedDescription, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
            )
        }
        course.configuration.finishRecord(plannedSettings, change)
        // A record an older version left of this course's word is stale
        // once the step has set `unit_word`.
        UnitWordRenamer.clearRenameRecord(courseDirectory: courseFacts.directoryURL)

        let outcome: UnitWordRenameOutcome = UnitWordRenameOutcome(
            pagesRenamed: pages.pagesRenamed,
            linksRewritten: pages.linksRewritten,
            sectionsTouched: plan.sectionsTouched,
            backupURL: backupURL
        )
        // After the step, from what landed (U4c-7), in today's words.
        ActivityTrail.note(.unitWordRenamed, renamedLine(courseCode: course.code, plan: plan, outcome: outcome))
        return outcome
    }

    /// Whether `stopped` is a place that could not be written to: a page, its
    /// folder, or the list the change is recorded in first. A page changed
    /// since the plan, or one that cannot be read just now, is not.
    static func couldNotBeWritten(_ stopped: JournaledStepError) -> Bool {
        switch stopped {
        case .refused(.couldNotWrite, _), .refused(.fileIsInUse, _), .couldNotRecordTheStep:
            return true
        default:
            return false
        }
    }

    /// Why a step that changed nothing could not be written: the disk was
    /// full, asked of the error and never of its words, or the place could not
    /// be written to. Nil for any other stop. The list says only that it could
    /// not take the step; the step knows whether that was for want of room.
    static func whyNothingWasRenamed(_ stopped: JournaledStepError, step: JournaledStep) -> UnitWordNotRenamed? {
        if case .couldNotRecordTheStep = stopped, step.theListHadNoRoom {
            return .theDiskIsFull
        }
        if FullDisk.isTheReason(for: stopped) {
            return .theDiskIsFull
        }
        if couldNotBeWritten(stopped) {
            return .theFolderCouldNotBeWritten
        }
        return nil
    }

    /// The computer's own report of a rename that changed nothing, for the
    /// activity record alone (ruling 211.25E).
    @MainActor
    static func noteNotRenamed(_ course: Course, report: Error) {
        ActivityTrail.note(
            .actionMetAnError,
            course.code + " · the word for a unit was not renamed: " + report.localizedDescription
        )
    }

    /// Plans every page change of the rename into `step`, from what is read
    /// here and nothing read later (#899 U4d-3). Each class page renamed is a
    /// `move` to its new name and, when its text changes (its title, and any
    /// link it holds to a renamed page), its new text named at the new name:
    /// the move carries the edit (`undoJournal.opKinds.wholeOps`). Each other
    /// page whose links change is a write planned from the bytes read. A page
    /// that cannot be read for its links is left out, as `SpecialFolderRenamer`'s
    /// relink leaves one out; a class page that cannot be read refuses the
    /// whole rename, as `readEveryPage` does.
    static func planPages(
        _ plan: UnitWordRenamePlan,
        facts: UnitWordRenameCourseFacts,
        into step: JournaledStep
    ) throws -> UnitWordPlannedPages {
        var oldNames: [String] = []
        for (oldName, _) in plan.linkMap {
            oldNames.append(oldName)
        }

        // 1. Read everything first: each class page that moves, then each
        //    other page that links at an old name.
        var movedReads: [Data] = []
        // Each page's text as Foundation reads it, without a byte-order mark:
        // kept, one would hide the settings from `settingTitle`, which would
        // give the page a second block (#1247).
        var movedTexts: [String] = []
        var movedPlaces: [String] = []
        for rename in plan.renames {
            guard let read = try? Data(contentsOf: rename.fromURL), let text = String(data: read, encoding: .utf8) else {
                throw UnitWordRenameProblem(
                    sentence: UnitWordRenameWording.problemPageUnreadable(
                        courseCode: plan.courseCode, sectionNumber: rename.sectionNumber, name: rename.from
                    ),
                    pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
                )
            }
            movedReads.append(read)
            movedTexts.append(text)
            movedPlaces.append(JournaledStep.key(of: rename.fromURL))
        }
        var linkPages: [UnitWordLinkPage] = []
        if !oldNames.isEmpty {
            for pageURL in SpecialFolderRenamer.markdownPages(in: facts.directoryURL) {
                if movedPlaces.contains(JournaledStep.key(of: pageURL)) {
                    continue
                }
                guard let read = try? Data(contentsOf: pageURL), let text = String(data: read, encoding: .utf8) else {
                    continue
                }
                if WikiLinkRewriter.countLinks(to: oldNames, in: text) == 0 {
                    continue
                }
                linkPages.append(UnitWordLinkPage(url: pageURL, read: read, text: text))
            }
        }
        afterThePlanIsRead?()

        // 2. Plan from what was read.
        var linksRewritten: Int = 0
        var asTheyCame: PagesAsTheyCameInAStep = PagesAsTheyCameInAStep(courseFolder: facts.directoryURL)
        for index in 0..<plan.renames.count {
            let rename: UnitWordPageRename = plan.renames[index]
            let read: Data = movedReads[index]
            let text: String = movedTexts[index]
            var updated: String = PageFrontmatter.settingTitle(in: text, to: rename.to)
            if !oldNames.isEmpty {
                let here: Int = WikiLinkRewriter.countLinks(to: oldNames, in: updated)
                let relinked: String = WikiLinkRewriter.rewriting(updated, renamedPages: plan.linkMap)
                if here > 0 && relinked != updated {
                    linksRewritten += here
                    updated = relinked
                }
            }
            if !step.move(rename.fromURL, to: rename.toURL) {
                throw UnitWordRenameProblem(
                    sentence: UnitWordRenameWording.problemPageUnreadable(
                        courseCode: plan.courseCode, sectionNumber: rename.sectionNumber, name: rename.from
                    ),
                    pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
                )
            }
            if updated != text {
                step.write(Data(updated.utf8), to: rename.toURL, plannedFrom: read)
                asTheyCame.changed(from: read, to: Data(updated.utf8))
            }
        }
        for page in linkPages {
            let updated: String = WikiLinkRewriter.rewriting(page.text, renamedPages: plan.linkMap)
            if updated == page.text {
                continue
            }
            linksRewritten += WikiLinkRewriter.countLinks(to: oldNames, in: page.text)
            step.write(Data(updated.utf8), to: page.url, plannedFrom: page.read)
            asTheyCame.changed(from: page.read, to: Data(updated.utf8))
        }
        asTheyCame.plan(into: step)
        return UnitWordPlannedPages(pagesRenamed: plan.renames.count, linksRewritten: linksRewritten)
    }

    /// The `unitWordRenamed` line for a whole rename, in today's words.
    static func renamedLine(courseCode: String, plan: UnitWordRenamePlan, outcome: UnitWordRenameOutcome) -> String {
        return "renamed the word for a unit in " + courseCode + " from " + plan.from + " to " + plan.to
            + " (" + String(outcome.pagesRenamed) + " class pages renamed, "
            + String(outcome.linksRewritten) + " links updated, backup "
            + outcome.backupURL.lastPathComponent + ")"
    }

    /// The `unitWordRenamed` line for a rename whose step the door left part
    /// way (`UnitWordRenameProblem.changedTheCourse`). It names no count of
    /// class pages: the door cannot say how far it got (ruled 2026-12-12,
    /// round 8, "may have stopped part way").
    static func stoppedLine(courseCode: String, from oldWord: String, to newWord: String, backupName: String, sentence: String) -> String {
        return "started renaming the word for a unit in " + courseCode + " from " + oldWord
            + " to " + newWord + " and may have stopped part way (backup " + backupName + ") — " + sentence
    }

    // MARK: - The whole thing, on the main actor

    /// The facts the walk needs, copied out of the course on the main actor
    /// so the walk can leave it.
    @MainActor
    static func facts(for course: Course) -> UnitWordRenameCourseFacts {
        return UnitWordRenameCourseFacts(
            code: course.code,
            directoryURL: course.directoryURL,
            sectionNumbers: course.sectionNumbers,
            classFolderNames: ClassFolder.names(for: course),
            currentWord: course.configuration.unitWord,
            scheme: course.configuration.classPageScheme
        )
    }

    @MainActor
    static func plan(from oldWord: String, to rawNewWord: String, in course: Course) -> UnitWordRenamePlan {
        return plan(from: oldWord, to: rawNewWord, facts: facts(for: course))
    }

    /// Read, back up, carry out — in that order, on the caller's actor except
    /// for the backup's zip, which leaves it like every zip (#351). The sheet
    /// does the same three steps itself so the walks can leave the main actor
    /// too; this is for tests and for callers that do not mind.
    @MainActor
    @discardableResult
    static func rename(
        _ plan: UnitWordRenamePlan,
        in course: Course,
        coursesDirectoryURL: URL
    ) async throws -> UnitWordRenameOutcome {
        // This renames every class page in every section. On a course kept
        // for reference it is refused rather than attempted: the sheet is not
        // offered, and this is what catches any other caller.
        if course.isKeptForReference {
            throw ReferenceCourseIsFrozen(displayCode: course.displayCode)
        }
        // The claim before the plan is read (#899 u7-19b), let go on every
        // way out.
        guard let claim = CourseActivity.beginUnitWordRename(
            folderPath: course.workingFolderPath, courseCode: course.code
        ) else {
            throw refusedWhileAnotherRenameRuns(course)
        }
        defer { CourseActivity.endUnitWordRename(claim) }
        _ = try readEveryPage(of: plan)
        if let problem = plan.problems.first {
            throw UnitWordRenameProblem(sentence: problem, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false)
        }
        let backupURL: URL = try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: coursesDirectoryURL, for: .beforeAnAction
        )
        return try await carryOut(plan, in: course, backupURL: backupURL, claim: claim)
    }

    /// The refusal of a Rename Unit Word while another is under way for the
    /// course, in any window: Round 15's sentence for the unit word.
    @MainActor
    static func refusedWhileAnotherRenameRuns(_ course: Course) -> UnitWordRenameProblem {
        return UnitWordRenameProblem(
            sentence: RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: course.displayCode, listIsBusy: false)),
            pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
        )
    }

    /// Why Add Class…, in a new unit or as a copy, waits now, or nil
    /// (#897, #899 u7-19b): a Rename Unit Word under way in any window (its
    /// `CourseActivity` claim), or one that stopped part way (its record, as
    /// the rename judges it, without clearing). Asked by the menu's runner.
    @MainActor
    static func addClassWaits(in course: Course) -> String? {
        if CourseActivity.anotherChangeHoldsTheCourse(folderPath: course.workingFolderPath, courseCode: course.code) {
            return RefusedForAnotherChange.said(RefusedForAnotherChange.addClass(
                noun: course.configuration.classNoun, count: 1, course: course.displayCode, listIsBusy: false
            ))
        }
        if interruptedRenameTarget(in: course, clearingAStaleRecord: false) != nil {
            return AssistWording.menuUnitWordRenameUnfinished(noun: course.configuration.classNoun)
        }
        return nil
    }

    @MainActor
    static func interruptedRenameTarget(in course: Course, clearingAStaleRecord: Bool = true) -> String? {
        return interruptedRenameTarget(facts: facts(for: course), clearingAStaleRecord: clearingAStaleRecord)
    }

    // MARK: - The record of a rename under way

    /// Where a rename records that it has started. Beside the folder
    /// renames' records under `courses/.internal/renames/`, with its own
    /// suffix so the two kinds never read each other.
    static func renameMarkerURL(courseDirectory: URL) -> URL {
        return courseDirectory
            .deletingLastPathComponent()
            .appendingPathComponent(".internal")
            .appendingPathComponent("renames")
            .appendingPathComponent(courseDirectory.lastPathComponent + ".unit-word.json")
    }

    static func recordRenameStarting(from oldWord: String, to newWord: String, courseDirectory: URL) throws {
        let marker: URL = renameMarkerURL(courseDirectory: courseDirectory)
        let note: [String: String] = ["from": oldWord, "to": newWord]
        try FileManager.default.createDirectory(
            at: marker.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        let data: Data = try JSONSerialization.data(withJSONObject: note, options: [.prettyPrinted])
        try data.write(to: marker, options: [.atomic])
    }

    static func clearRenameRecord(courseDirectory: URL) {
        try? FileManager.default.removeItem(at: renameMarkerURL(courseDirectory: courseDirectory))
    }

    /// The word a rename was heading for when it stopped, or nil.
    ///
    /// Asked when the sheet opens. The record has to agree with BOTH the
    /// configuration and the disk. A record whose `from` is no longer the
    /// course's word is stale — the configuration was written and only the
    /// clearing failed, or the word was edited by hand. A record with no
    /// class page SPELLED its `to` way describes a rename that moved nothing
    /// — or one a restored backup has undone — and "some class pages have the
    /// new word" would be false. Either is cleared rather than believed, so
    /// it cannot live forever and cannot prefill a word from another day.
    ///
    /// `clearingAStaleRecord: false` judges without clearing (#897a): Add
    /// Class… and Restore Section N ask from any window. The record says only
    /// that a rename an older version ran STOPPED part way (#899 u7-19, M0:
    /// this version writes none). That a rename is RUNNING, in any window, is
    /// its `CourseActivity` claim (#899 u7-19b), which those readers ask
    /// first. The rename sheet, which owns the record, keeps clearing as it always has.
    static func interruptedRenameTarget(
        facts: UnitWordRenameCourseFacts, clearingAStaleRecord: Bool = true
    ) -> String? {
        let marker: URL = renameMarkerURL(courseDirectory: facts.directoryURL)
        guard let data = try? Data(contentsOf: marker),
              let note = try? JSONSerialization.jsonObject(with: data) as? [String: String],
              let from = note["from"],
              let to = note["to"] else {
            return nil
        }
        if from != facts.currentWord || to.isEmpty || to == from {
            if clearingAStaleRecord {
                clearRenameRecord(courseDirectory: facts.directoryURL)
            }
            return nil
        }
        var somethingMoved: Bool = false
        for page in classFolderPages(facts: facts) {
            // A page SPELLED the new way: it parses under the new word and
            // begins with it, case-sensitively. Parsing alone is not enough —
            // the parser ignores case, so "Unit 1, Day 1" parses under "unit"
            // — and "does not begin with the old word" is wrong the other
            // way, because "Units 1, Day 1" begins with "Unit". Right for all
            // four shapes: a different word, a change of capitalisation, an
            // old word that is a prefix of the new, and the reverse.
            if UnitDay(pageTitle: page.title, naming: ClassPageNaming(word: to, scheme: facts.scheme)) != nil && page.title.hasPrefix(to) {
                somethingMoved = true
                break
            }
        }
        if !somethingMoved {
            if clearingAStaleRecord {
                clearRenameRecord(courseDirectory: facts.directoryURL)
            }
            return nil
        }
        return to
    }

    // MARK: - Private helpers

    /// Every page in every class folder of every section, `index.md` aside —
    /// the raw files, NOT `ClassPages.list`, which parses with the course's
    /// configured word and so, mid-rename, cannot see the pages already moved.
    private static func classFolderPages(facts: UnitWordRenameCourseFacts) -> [ClassFolderPage] {
        var pages: [ClassFolderPage] = []
        for sectionNumber in facts.sectionNumbers {
            for folderName in facts.classFolderNames {
                let folderURL: URL = facts.directoryURL
                    .appendingPathComponent("section\(sectionNumber)")
                    .appendingPathComponent(folderName)
                for pageURL in ClassPages.markdownPages(under: folderURL) {
                    if pageURL.lastPathComponent.lowercased() == "index.md" {
                        continue
                    }
                    pages.append(ClassFolderPage(
                        sectionNumber: sectionNumber,
                        title: pageURL.deletingPathExtension().lastPathComponent,
                        fileURL: pageURL
                    ))
                }
            }
        }
        return pages
    }

    /// How many links across the whole course point at any key of the map.
    private static func countLinks(to linkMap: [String: String], facts: UnitWordRenameCourseFacts) -> Int {
        if linkMap.isEmpty {
            return 0
        }
        var oldNames: [String] = []
        for (oldName, _) in linkMap {
            oldNames.append(oldName)
        }
        var total: Int = 0
        for pageURL in SpecialFolderRenamer.markdownPages(in: facts.directoryURL) {
            guard let text = try? String(contentsOf: pageURL, encoding: .utf8) else {
                continue
            }
            total += WikiLinkRewriter.countLinks(to: oldNames, in: text)
        }
        return total
    }

    /// Whether two paths name one file — by the filesystem's own identity,
    /// not by spelling, so a case-insensitive volume answers yes to "Unit 1,
    /// Day 1.md" and "unit 1, Day 1.md", and a case-sensitive one answers no.
    private static func isTheSameFile(_ first: URL, _ second: URL) -> Bool {
        let fileManager: FileManager = FileManager.default
        guard let firstAttributes = try? fileManager.attributesOfItem(atPath: first.path),
              let secondAttributes = try? fileManager.attributesOfItem(atPath: second.path),
              let firstNumber = firstAttributes[.systemFileNumber] as? Int,
              let secondNumber = secondAttributes[.systemFileNumber] as? Int,
              let firstDevice = firstAttributes[.systemNumber] as? Int,
              let secondDevice = secondAttributes[.systemNumber] as? Int else {
            return false
        }
        return firstNumber == secondNumber && firstDevice == secondDevice
    }
}

/// One page in a class folder, as the walk finds it.
private nonisolated struct ClassFolderPage {

    // MARK: - Stored properties

    let sectionNumber: Int
    let title: String
    let fileURL: URL

    // MARK: - Initializer

    init(sectionNumber: Int, title: String, fileURL: URL) {
        self.sectionNumber = sectionNumber
        self.title = title
        self.fileURL = fileURL
    }
}

/// What the walk needs to know about a course — copied out on the main
/// actor, so the walk can leave it.
nonisolated struct UnitWordRenameCourseFacts: Sendable {

    // MARK: - Stored properties

    let code: String
    let directoryURL: URL
    let sectionNumbers: [Int]
    let classFolderNames: [String]
    let currentWord: String

    /// The shape the course's pages take, so a rename reads "Week 3" as a
    /// page in a numbered course rather than passing it by (#267). No
    /// default: see `ClassPageNaming`.
    let scheme: ClassPageScheme

    // MARK: - Initializer

    init(
        code: String, directoryURL: URL, sectionNumbers: [Int], classFolderNames: [String],
        currentWord: String, scheme: ClassPageScheme
    ) {
        self.scheme = scheme
        self.code = code
        self.directoryURL = directoryURL
        self.sectionNumbers = sectionNumbers
        self.classFolderNames = classFolderNames
        self.currentWord = currentWord
    }
}

/// What the sheet shows before a word is typed.
nonisolated struct UnitWordSurvey: Sendable {

    // MARK: - Stored properties

    let pages: Int
    let sections: [Int]
    let links: Int

    // MARK: - Initializer

    init(pages: Int, sections: [Int], links: Int) {
        self.pages = pages
        self.sections = sections
        self.links = links
    }
}

/// One class page that changes name, and the file it becomes.
nonisolated struct UnitWordPageRename: Sendable {

    // MARK: - Stored properties

    let sectionNumber: Int
    let from: String
    let to: String
    let fromURL: URL
    let toURL: URL

    // MARK: - Initializer

    init(sectionNumber: Int, from: String, to: String, fromURL: URL, toURL: URL) {
        self.sectionNumber = sectionNumber
        self.from = from
        self.to = to
        self.fromURL = fromURL
        self.toURL = toURL
    }
}

/// What renaming the word would do. Nothing here has happened yet.
nonisolated struct UnitWordRenamePlan: Sendable {

    // MARK: - Stored properties

    let courseCode: String
    let from: String
    let to: String

    /// The pages that would be renamed. EMPTY when the plan is refused, so a
    /// refused plan can never be carried out by accident.
    let renames: [UnitWordPageRename]

    /// Old page name to new, for every page being renamed AND every page a
    /// stopped rename already moved — so links to either are followed.
    let linkMap: [String: String]

    let linksToRewrite: Int
    let sectionsTouched: [Int]

    /// Anything that REFUSES the rename. Empty means it can go ahead.
    let problems: [String]

    // MARK: - Computed properties

    var canProceed: Bool {
        return problems.isEmpty
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        from: String,
        to: String,
        renames: [UnitWordPageRename],
        linkMap: [String: String],
        linksToRewrite: Int,
        sectionsTouched: [Int],
        problems: [String]
    ) {
        self.courseCode = courseCode
        self.from = from
        self.to = to
        self.renames = renames
        self.linkMap = linkMap
        self.linksToRewrite = linksToRewrite
        self.sectionsTouched = sectionsTouched
        self.problems = problems
    }
}

/// What a rename actually did on disk.
nonisolated struct UnitWordRenameOutcome: Sendable {

    // MARK: - Stored properties

    let pagesRenamed: Int
    let linksRewritten: Int

    /// Pages whose links could not be followed because the page could not be
    /// written back. Zero in the ordinary case.
    let pagesNotWritten: Int

    let sectionsTouched: [Int]
    let backupURL: URL

    // MARK: - Initializer

    init(pagesRenamed: Int, linksRewritten: Int, pagesNotWritten: Int = 0, sectionsTouched: [Int], backupURL: URL) {
        self.pagesRenamed = pagesRenamed
        self.linksRewritten = linksRewritten
        self.pagesNotWritten = pagesNotWritten
        self.sectionsTouched = sectionsTouched
        self.backupURL = backupURL
    }
}

/// Something that stopped a rename, with how far it had got — because a
/// rename that stopped after forty pages is a different situation from one
/// that never started, and the teacher is told which.
nonisolated struct UnitWordRenameProblem: LocalizedError, Sendable {

    // MARK: - Stored properties

    let sentence: String
    let pagesRenamed: Int
    let linksRewritten: Int

    /// Whether anything in the COURSE is different from before — a page
    /// retitled, a page moved. The record under `.internal` does not count;
    /// it is cleared on its own the next time the sheet opens if nothing
    /// moved. The trail line is owed whenever this is true, which is not the
    /// same as whether a page was counted as renamed: the first page can be
    /// retitled and then fail to move.
    let changedTheCourse: Bool

    /// Why nothing was renamed, when a place could not be written: the sheet
    /// says it in the system's alert, with Try Again.
    var nothingRenamedBecause: UnitWordNotRenamed? = nil

    // MARK: - Computed properties

    var errorDescription: String? {
        return sentence
    }

    // MARK: - Initializer

    init(sentence: String, pagesRenamed: Int, linksRewritten: Int, changedTheCourse: Bool) {
        self.sentence = sentence
        self.pagesRenamed = pagesRenamed
        self.linksRewritten = linksRewritten
        self.changedTheCourse = changedTheCourse
    }

    // MARK: - Functions

    /// Nothing was renamed, because a place could not be written.
    static func nothingRenamed(because reason: UnitWordNotRenamed) -> UnitWordRenameProblem {
        var problem: UnitWordRenameProblem = UnitWordRenameProblem(
            sentence: reason.title + " " + reason.whatToDo,
            pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
        )
        problem.nothingRenamedBecause = reason
        return problem
    }
}

/// Why nothing was renamed when a place could not be written, and what the
/// alert says of it (rulings 211.25E and 224.3).
nonisolated enum UnitWordNotRenamed: Equatable, Sendable {
    case theDiskIsFull
    case theFolderCouldNotBeWritten

    // MARK: - Computed properties

    var title: String {
        switch self {
        case .theDiskIsFull:
            return UnitWordRenameWording.diskIsFullTitle
        case .theFolderCouldNotBeWritten:
            return UnitWordRenameWording.notRenamedTitle
        }
    }

    var whatToDo: String {
        switch self {
        case .theDiskIsFull:
            return UnitWordRenameWording.diskIsFullWhatToDo
        case .theFolderCouldNotBeWritten:
            return UnitWordRenameWording.notRenamedWhatToDo
        }
    }
}

/// What `UnitWordRenamer.planPages` planned into the step: the counts the
/// trail line and the sentence report once the step is made.
nonisolated struct UnitWordPlannedPages: Sendable {

    // MARK: - Stored properties

    let pagesRenamed: Int
    let linksRewritten: Int

    // MARK: - Initializer

    init(pagesRenamed: Int, linksRewritten: Int) {
        self.pagesRenamed = pagesRenamed
        self.linksRewritten = linksRewritten
    }
}

/// A page that is not renamed but links at a renamed one, as it was read:
/// its bytes are the step's `before` for it.
nonisolated struct UnitWordLinkPage {

    // MARK: - Stored properties

    let url: URL
    let read: Data
    let text: String

    // MARK: - Initializer

    init(url: URL, read: Data, text: String) {
        self.url = url
        self.read = read
        self.text = text
    }
}
